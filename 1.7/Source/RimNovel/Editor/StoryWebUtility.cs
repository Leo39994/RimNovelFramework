using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimNovelFramework
{
    internal struct StoryWebCasualNodeEdge
    {
        public NovelEditorNode SourceNode;
        public int OptionIndex;
        public NovelEditorNode TargetEntryNode;
        public string OptionTopic;
        public string EntryTopic;
        public bool IsMatch;
    }

    internal struct StoryWebQuestNodeEdge
    {
        public NovelEditorNode SourceNode;
        public int OptionIndex;
        public NovelEditorNode TargetEntryNode;
        public string QuestDefName;
    }

    internal struct StoryWebViewportState
    {
        public float Zoom;
        public float TargetZoom;
        public Vector2 Scroll;
        public bool IsPanning;
        public Vector2 PanLastMousePos;
        public int LastClickedGlobalIndex;
        public float LastClickRealtime;

        public static StoryWebViewportState CreateDefault() => new StoryWebViewportState
        {
            Zoom = 1f,
            TargetZoom = 1f,
            LastClickedGlobalIndex = -1,
            LastClickRealtime = -999f
        };
    }

    internal static class StoryWebUtility
    {
        internal const float MinZoom = 0.45f;
        internal const float MaxZoom = 1.0f;
        internal const float ZoomStep = 0.05f;
        internal const float DoubleClickInterval = 0.35f;
        internal const float BaseCardWidth = 228f;
        internal const float BaseCardHeight = 142f;

        internal static readonly Color StoryWebBoxBgColor = new Color(0.06f, 0.08f, 0.11f, 0.96f);
        internal static readonly Color StoryWebBoxBorderColor = new Color(0.22f, 0.28f, 0.35f);
        internal static readonly Color DefaultLinkColor = new Color(0.35f, 0.78f, 1f, 0.85f);
        internal static readonly Color IncidentLinkColor = new Color(1f, 0.72f, 0.25f, 0.9f);
        internal static readonly Color QuestLinkColor = new Color(0.36f, 0.90f, 0.58f, 0.92f);
        internal static readonly Color TopicMismatchColor = Color.indianRed;
        internal static readonly Color CardBgColor = new Color(0.11f, 0.14f, 0.18f, 0.95f);
        internal static readonly Color SelectedCardBgColor = new Color(0.16f, 0.25f, 0.36f, 0.96f);
        internal static readonly Color SelectedBorderColor = new Color(0.45f, 0.82f, 1f);
        internal static readonly Color DefaultBorderColor = new Color(0.28f, 0.35f, 0.42f);

        private static IEnumerable<(NovelEditorNode src, int optIndex, NovelDialogueOption opt)> EnumerateOptions(IEnumerable<NovelEditorNode> storyNodes)
        {
            if (storyNodes == null) yield break;
            foreach (NovelEditorNode src in storyNodes)
            {
                List<NovelDialogueOption> opts = src?.dialogue?.options;
                if (opts == null) continue;
                for (int o = 0; o < opts.Count; o++)
                {
                    if (opts[o] != null)
                        yield return (src, o, opts[o]);
                }
            }
        }

        internal static Rect ComputeCanvasView(Rect canvasOut, List<NovelEditorNode> storyNodes, float zoom)
        {
            if (storyNodes == null || storyNodes.Count == 0)
                return new Rect(0f, 0f, canvasOut.width, canvasOut.height);

            float maxX = float.NegativeInfinity;
            float maxY = float.NegativeInfinity;
            foreach (NovelEditorNode n in storyNodes)
            {
                if (n.webPosition.x > maxX) maxX = n.webPosition.x;
                if (n.webPosition.y > maxY) maxY = n.webPosition.y;
            }

            return new Rect(
                0f,
                0f,
                Mathf.Max(canvasOut.width, (maxX + BaseCardWidth + 72f) * zoom),
                Mathf.Max(canvasOut.height, (maxY + BaseCardHeight + 48f) * zoom));
        }

        internal static void ClampScroll(ref Vector2 scroll, Rect canvasOut, Rect canvasView)
        {
            scroll.x = Mathf.Clamp(scroll.x, 0f, Mathf.Max(0f, canvasView.width - canvasOut.width));
            scroll.y = Mathf.Clamp(scroll.y, 0f, Mathf.Max(0f, canvasView.height - canvasOut.height));
        }

        internal static void HandleZoomAndPan(Rect canvasOut, ref StoryWebViewportState state)
        {
            Event ev = Event.current;
            if ((ev.control || ev.command) && ev.type == EventType.ScrollWheel && canvasOut.Contains(ev.mousePosition) && !Mathf.Approximately(ev.delta.y, 0f))
            {
                state.TargetZoom = Mathf.Clamp(state.TargetZoom + (ev.delta.y < 0f ? 1f : -1f) * ZoomStep, MinZoom, MaxZoom);
                ev.Use();
            }

            if (ev.type == EventType.Repaint && !Mathf.Approximately(state.Zoom, state.TargetZoom))
            {
                float oldZoom = state.Zoom;
                float nextZoom = Mathf.MoveTowards(oldZoom, state.TargetZoom, Time.unscaledDeltaTime * 3.2f);
                if (Mathf.Abs(nextZoom - state.TargetZoom) < 0.002f) nextZoom = state.TargetZoom;

                if (!Mathf.Approximately(oldZoom, nextZoom))
                {
                    Vector2 anchor = canvasOut.Contains(ev.mousePosition) ? (ev.mousePosition - canvasOut.position) : (canvasOut.size * 0.5f);
                    state.Zoom = nextZoom;
                    state.Scroll = ((state.Scroll + anchor) / oldZoom) * nextZoom - anchor;
                }
            }

            bool panStart = ev.button == 2 || (ev.button == 0 && ev.shift);
            if (ev.type == EventType.MouseDown && canvasOut.Contains(ev.mousePosition) && panStart)
            {
                state.IsPanning = true;
                state.PanLastMousePos = ev.mousePosition;
                ev.Use();
            }
            else if (ev.type == EventType.MouseDrag && state.IsPanning)
            {
                state.Scroll -= ev.mousePosition - state.PanLastMousePos;
                state.PanLastMousePos = ev.mousePosition;
                ev.Use();
            }
            else if (ev.type == EventType.MouseUp && state.IsPanning)
            {
                state.IsPanning = false;
                ev.Use();
            }
        }

        internal static void DrawStoryWebBox(
            Rect canvasOut,
            List<NovelEditorNode> storyNodes,
            ref StoryWebViewportState state,
            ref int selectedIndex,
            Action beforeCards,
            Func<NovelEditorNode, int, bool> drawCard)
        {
            HandleZoomAndPan(canvasOut, ref state);

            Rect canvasView = ComputeCanvasView(canvasOut, storyNodes, state.Zoom);
            ClampScroll(ref state.Scroll, canvasOut, canvasView);

            Widgets.DrawBoxSolidWithOutline(canvasOut, StoryWebBoxBgColor, StoryWebBoxBorderColor, 1);
            Widgets.BeginScrollView(canvasOut, ref state.Scroll, canvasView);

            DrawGraphEdges(storyNodes, state.Zoom);
            beforeCards?.Invoke();

            int count = storyNodes?.Count ?? 0;
            selectedIndex = count == 0 ? 0 : Mathf.Clamp(selectedIndex, 0, count - 1);
            for (int i = 0; i < count; i++)
            {
                if (drawCard(storyNodes[i], i))
                {
                    Widgets.EndScrollView();
                    return;
                }
            }

            Widgets.EndScrollView();
        }

        internal static float GetEdgeFanOffset(int index, int totalCount, float zoom) =>
            (index - (totalCount - 1) * 0.5f) * 7f * zoom;

        internal static List<StoryWebCasualNodeEdge> BuildCasualNodeEdges(List<NovelEditorNode> storyNodes)
        {
            var edges = new List<StoryWebCasualNodeEdge>();
            if (storyNodes == null || storyNodes.Count == 0) return edges;

            List<NovelEditorNode> casualEntries = storyNodes.Where(n => n?.dialogue?.nodeKind is CasualEntryNode).ToList();
            if (casualEntries.Count == 0) return edges;

            foreach (var (src, o, opt) in EnumerateOptions(storyNodes))
            {
                if (opt.action is not StartTopicAction startTopic) continue;

                string rawOpt = startTopic.topicCategory?.Trim() ?? string.Empty;
                string normOpt = TopicCategoryHelper.Normalize(rawOpt);
                List<NovelEditorNode> matched = normOpt.NullOrEmpty()
                    ? casualEntries
                    : casualEntries.Where(n => TopicCategoryHelper.AreEqual(normOpt, ((CasualEntryNode)n.dialogue.nodeKind).topicCategory)).ToList();

                bool isMatch = normOpt.NullOrEmpty() || matched.Count > 0;
                List<NovelEditorNode> targets = matched.Count > 0 ? matched : casualEntries;
                string optLabel = normOpt.NullOrEmpty() ? "(Any)" : rawOpt;

                foreach (NovelEditorNode entry in targets)
                {
                    string rawEntry = ((CasualEntryNode)entry.dialogue.nodeKind).topicCategory?.Trim() ?? string.Empty;
                    edges.Add(new StoryWebCasualNodeEdge
                    {
                        SourceNode = src,
                        OptionIndex = o,
                        TargetEntryNode = entry,
                        OptionTopic = optLabel,
                        EntryTopic = rawEntry.NullOrEmpty() ? "(None)" : rawEntry,
                        IsMatch = isMatch
                    });
                }
            }
            return edges;
        }

        internal static List<StoryWebQuestNodeEdge> BuildQuestNodeEdges(List<NovelEditorNode> storyNodes)
        {
            var edges = new List<StoryWebQuestNodeEdge>();
            if (storyNodes == null || storyNodes.Count == 0) return edges;

            var spawners = EnumerateOptions(storyNodes)
                .Where(x => !x.opt.questScriptDefName.NullOrEmpty())
                .Select(x => (x.src, x.optIndex, questDef: x.opt.questScriptDefName.Trim()))
                .ToList();
            if (spawners.Count == 0) return edges;

            foreach (NovelEditorNode dst in storyNodes)
            {
                if (dst?.dialogue?.nodeKind is not QuestEntryNode questRole) continue;
                foreach (QuestScriptDef reqQuest in questRole.prerequisiteSucceedQuests ?? Enumerable.Empty<QuestScriptDef>())
                {
                    if (reqQuest?.defName.NullOrEmpty() != false) continue;
                    string reqName = reqQuest.defName.Trim();
                    foreach (var spawner in spawners)
                    {
                        if (spawner.src != dst && string.Equals(spawner.questDef, reqName, StringComparison.OrdinalIgnoreCase))
                        {
                            edges.Add(new StoryWebQuestNodeEdge
                            {
                                SourceNode = spawner.src,
                                OptionIndex = spawner.optIndex,
                                TargetEntryNode = dst,
                                QuestDefName = reqName
                            });
                        }
                    }
                }
            }
            return edges;
        }

        internal static void DrawGraphEdges(List<NovelEditorNode> storyNodes, float zoom)
        {
            if (storyNodes == null || storyNodes.Count == 0) return;

            var nodeByDefName = new Dictionary<string, NovelEditorNode>();
            foreach (NovelEditorNode n in storyNodes)
            {
                string def = n?.dialogue?.defName;
                if (!def.NullOrEmpty() && !nodeByDefName.ContainsKey(def))
                    nodeByDefName[def] = n;
            }

            float cw = BaseCardWidth * zoom;
            float ch = BaseCardHeight * zoom;
            float linkW = Mathf.Max(1.2f, 2f * zoom);
            float specialW = Mathf.Max(1.2f, 2.2f * zoom);

            foreach (var (src, o, opt) in EnumerateOptions(storyNodes))
            {
                if (opt.action is GoToNodeAction goTo && !goTo.nextDialogueDefName.NullOrEmpty() &&
                    nodeByDefName.TryGetValue(goTo.nextDialogueDefName, out NovelEditorNode dst))
                {
                    float spread = GetEdgeFanOffset(o, src.dialogue.options.Count, zoom);
                    Widgets.DrawLine(
                        new Vector2(src.webPosition.x * zoom + cw, src.webPosition.y * zoom + ch * 0.45f + spread),
                        new Vector2(dst.webPosition.x * zoom, dst.webPosition.y * zoom + ch * 0.45f + spread),
                        !opt.incidentDefName.NullOrEmpty() ? IncidentLinkColor : DefaultLinkColor,
                        linkW);
                }
            }

            foreach (StoryWebCasualNodeEdge tEdge in BuildCasualNodeEdges(storyNodes))
            {
                float spread = GetEdgeFanOffset(tEdge.OptionIndex, Mathf.Max(1, tEdge.SourceNode.dialogue.options?.Count ?? 1), zoom);
                Vector2 startPos = new Vector2(tEdge.SourceNode.webPosition.x * zoom + cw, tEdge.SourceNode.webPosition.y * zoom + ch * 0.72f + spread);
                Vector2 endPos = new Vector2(tEdge.TargetEntryNode.webPosition.x * zoom, tEdge.TargetEntryNode.webPosition.y * zoom + ch * 0.55f);
                Color lineColor = tEdge.IsMatch ? QuestLinkColor : TopicMismatchColor;
                Widgets.DrawLine(startPos, endPos, lineColor, specialW);
                if (zoom >= 0.65f)
                {
                    string label = tEdge.IsMatch ? $"Topic: {tEdge.EntryTopic}" : $"Topic Mismatch ({tEdge.OptionTopic} != {tEdge.EntryTopic})";
                    DrawEdgeBadge((startPos + endPos) * 0.5f, label, new Color(0.08f, 0.11f, 0.14f, 0.94f), lineColor, zoom);
                }
            }

            foreach (StoryWebQuestNodeEdge edge in BuildQuestNodeEdges(storyNodes))
            {
                float spread = GetEdgeFanOffset(edge.OptionIndex, Mathf.Max(1, edge.SourceNode.dialogue.options?.Count ?? 1), zoom);
                Vector2 startPos = new Vector2(edge.SourceNode.webPosition.x * zoom + cw, edge.SourceNode.webPosition.y * zoom + ch * 0.58f + spread);
                Vector2 endPos = new Vector2(edge.TargetEntryNode.webPosition.x * zoom, edge.TargetEntryNode.webPosition.y * zoom + ch * 0.30f);
                Widgets.DrawLine(startPos, endPos, QuestLinkColor, specialW);
                if (zoom >= 0.65f)
                {
                    string label = "RimNovel.Editor.Web.QuestEdgeBadge".Translate(edge.QuestDefName ?? string.Empty).ToString();
                    DrawEdgeBadge((startPos + endPos) * 0.5f, label, new Color(0.07f, 0.16f, 0.12f, 0.94f), QuestLinkColor, zoom);
                }
            }
        }

        internal static void DrawRectOutline(Rect r, Color col, int thickness)
        {
            float t = Mathf.Max(1f, thickness);
            float innerH = Mathf.Max(0f, r.height - t * 2f);
            Widgets.DrawBoxSolid(new Rect(r.x, r.y, r.width, t), col);
            Widgets.DrawBoxSolid(new Rect(r.x, r.yMax - t, r.width, t), col);
            Widgets.DrawBoxSolid(new Rect(r.x, r.y + t, t, innerH), col);
            Widgets.DrawBoxSolid(new Rect(r.xMax - t, r.y + t, t, innerH), col);
        }

        internal static void DrawDualSplitOutline(Rect r, Color colA, Color colB, int thickness)
        {
            float t = Mathf.Max(1f, thickness);
            float midX = r.center.x, midY = r.center.y;
            float leftW = Mathf.Max(0f, midX - r.x), rightW = Mathf.Max(0f, r.xMax - midX);
            float topH = Mathf.Max(0f, midY - r.y), bottomH = Mathf.Max(0f, r.yMax - midY);

            Widgets.DrawBoxSolid(new Rect(r.x, r.y, leftW, t), colA);
            Widgets.DrawBoxSolid(new Rect(midX, r.y, rightW, t), colB);
            Widgets.DrawBoxSolid(new Rect(r.x, r.yMax - t, leftW, t), colA);
            Widgets.DrawBoxSolid(new Rect(midX, r.yMax - t, rightW, t), colB);
            Widgets.DrawBoxSolid(new Rect(r.x, r.y, t, topH), colA);
            Widgets.DrawBoxSolid(new Rect(r.x, midY, t, bottomH), colB);
            Widgets.DrawBoxSolid(new Rect(r.xMax - t, r.y, t, topH), colA);
            Widgets.DrawBoxSolid(new Rect(r.xMax - t, midY, t, bottomH), colB);
        }

        private static void DrawEdgeBadge(Vector2 mid, string label, Color bgColor, Color borderAndTextColor, float zoom)
        {
            GameFont prevFont = Text.Font;
            TextAnchor prevAnchor = Text.Anchor;
            Color prevColor = GUI.color;

            Text.Font = GameFont.Tiny;
            float badgeW = Mathf.Max(84f * zoom, Text.CalcSize(label).x * zoom + 12f * zoom);
            Rect badgeRect = new Rect(mid.x - badgeW * 0.5f, mid.y - 10f * zoom, badgeW, 20f * zoom);
            Widgets.DrawBoxSolidWithOutline(badgeRect, bgColor, borderAndTextColor, 1);

            Text.Anchor = TextAnchor.MiddleCenter;
            GUI.color = borderAndTextColor;
            Widgets.Label(badgeRect, label);

            GUI.color = prevColor;
            Text.Font = prevFont;
            Text.Anchor = prevAnchor;
        }

        internal static bool DetectCardClick(Rect cardRect, int storyNodeIndex, int globalIdx, ref int selectedIndex, ref StoryWebViewportState state, out bool isDoubleClick)
        {
            isDoubleClick = false;
            if (state.IsPanning || Event.current.type != EventType.MouseDown || Event.current.button != 0 || Event.current.shift || !cardRect.Contains(Event.current.mousePosition))
                return false;

            float now = Time.realtimeSinceStartup;
            isDoubleClick = Event.current.clickCount >= 2 ||
                (state.LastClickedGlobalIndex == globalIdx && (now - state.LastClickRealtime) <= DoubleClickInterval);

            selectedIndex = storyNodeIndex;
            state.LastClickedGlobalIndex = globalIdx;
            state.LastClickRealtime = now;
            if (isDoubleClick)
            {
                state.LastClickedGlobalIndex = -1;
                state.LastClickRealtime = -999f;
            }
            return true;
        }

        internal static void ApplyFlowLayout(string storyDefName)
        {
            if (storyDefName.NullOrEmpty()) return;
            List<NovelEditorNode> storyNodes = GlobalNovelAuthoringStore.GetNodesForStory(storyDefName);
            if (storyNodes.Count == 0) return;

            const float startX = 48f, startY = 48f, colStepX = 278f, rowStepY = 160f, clusterGapY = 40f;
            var byDefName = new Dictionary<string, NovelEditorNode>();
            var outgoing = new Dictionary<string, HashSet<string>>();
            var incoming = new Dictionary<string, HashSet<string>>();
            var undirectedAdj = new Dictionary<NovelEditorNode, HashSet<NovelEditorNode>>();

            foreach (NovelEditorNode n in storyNodes)
            {
                undirectedAdj[n] = new HashSet<NovelEditorNode>();
                string def = n.dialogue.defName;
                if (!def.NullOrEmpty())
                {
                    if (!byDefName.ContainsKey(def)) byDefName[def] = n;
                    outgoing[def] = new HashSet<string>();
                    incoming[def] = new HashSet<string>();
                }
            }

            var directedPairs = new List<(NovelEditorNode src, NovelEditorNode dst, int stepDelta)>();
            void AddEdge(NovelEditorNode src, NovelEditorNode dst, int stepDelta)
            {
                if (src == null || dst == null) return;
                directedPairs.Add((src, dst, stepDelta));
                undirectedAdj[src].Add(dst);
                undirectedAdj[dst].Add(src);
                string sDef = src.dialogue.defName, dDef = dst.dialogue.defName;
                if (!sDef.NullOrEmpty() && !dDef.NullOrEmpty())
                {
                    outgoing[sDef].Add(dDef);
                    incoming[dDef].Add(sDef);
                }
            }

            foreach (var (src, _, opt) in EnumerateOptions(storyNodes))
                if (opt.action is GoToNodeAction goTo && !goTo.nextDialogueDefName.NullOrEmpty() && byDefName.TryGetValue(goTo.nextDialogueDefName, out NovelEditorNode dst))
                    AddEdge(src, dst, 1);

            foreach (StoryWebCasualNodeEdge cEdge in BuildCasualNodeEdges(storyNodes))
                AddEdge(cEdge.SourceNode, cEdge.TargetEntryNode, 2);

            foreach (StoryWebQuestNodeEdge qEdge in BuildQuestNodeEdges(storyNodes))
                AddEdge(qEdge.SourceNode, qEdge.TargetEntryNode, 2);

            var stepMap = storyNodes.ToDictionary(n => n, _ => 0);
            var depthMap = storyNodes.ToDictionary(n => n, _ => 0);

            for (int iter = 0; iter < storyNodes.Count; iter++)
            {
                bool changed = false;
                foreach (var (src, dst, stepDelta) in directedPairs)
                {
                    if (src == dst) continue;
                    bool isMutualBack = depthMap[src] > depthMap[dst] && directedPairs.Any(r => r.src == dst && r.dst == src);
                    if (isMutualBack) continue;

                    if (stepMap[src] + stepDelta > stepMap[dst]) { stepMap[dst] = stepMap[src] + stepDelta; changed = true; }
                    if (depthMap[src] + 1 > depthMap[dst]) { depthMap[dst] = depthMap[src] + 1; changed = true; }
                }
                if (!changed) break;
            }

            var cycleLeader = new Dictionary<NovelEditorNode, NovelEditorNode>();
            foreach (List<NovelEditorNode> group in FindStronglyConnectedCycles(storyNodes, directedPairs))
            {
                NovelEditorNode leader = group.OrderBy(n => depthMap[n]).ThenBy(n => n.dialogue.defName).First();
                int sharedDepth = group.Max(n => depthMap[n]);
                int sharedStep = group.Max(n => stepMap[n]);
                foreach (NovelEditorNode member in group)
                {
                    cycleLeader[member] = leader;
                    depthMap[member] = sharedDepth;
                    stepMap[member] = sharedStep;
                }
            }

            var visited = new HashSet<NovelEditorNode>();
            var clusters = new List<List<NovelEditorNode>>();
            foreach (NovelEditorNode seed in storyNodes.OrderBy(n => stepMap[n]).ThenBy(n => n.dialogue.defName))
            {
                if (!visited.Add(seed)) continue;
                var component = new List<NovelEditorNode>();
                var queue = new Queue<NovelEditorNode>();
                queue.Enqueue(seed);
                while (queue.Count > 0)
                {
                    NovelEditorNode cur = queue.Dequeue();
                    component.Add(cur);
                    foreach (NovelEditorNode nb in undirectedAdj[cur])
                        if (visited.Add(nb)) queue.Enqueue(nb);
                }
                clusters.Add(component);
            }

            float currentBandTopY = startY;
            foreach (List<NovelEditorNode> cluster in clusters.OrderBy(c => c.Min(n => stepMap[n])).ThenByDescending(c => c.Count))
            {
                var laneMap = new Dictionary<NovelEditorNode, int>();
                var ordered = cluster
                    .OrderBy(n => depthMap[n])
                    .ThenBy(n => stepMap[n])
                    .ThenBy(n => n.dialogue.nodeKind?.Kind ?? NovelNodeKind.SubNode)
                    .ThenBy(n => n.dialogue.defName);

                foreach (NovelEditorNode node in ordered)
                {
                    int chosenLane = -1;
                    if (cycleLeader.TryGetValue(node, out NovelEditorNode leader))
                        chosenLane = cluster
                            .Where(o => o != node && cycleLeader.TryGetValue(o, out NovelEditorNode ol) && ol == leader && laneMap.ContainsKey(o))
                            .Select(o => laneMap[o])
                            .FirstOrDefault(-1);

                    if (chosenLane < 0 && incoming.TryGetValue(node.dialogue.defName ?? string.Empty, out HashSet<string> parents) && parents.Count > 0)
                    {
                        NovelEditorNode deepestParent = parents.Where(byDefName.ContainsKey).Select(p => byDefName[p])
                            .OrderByDescending(p => depthMap[p]).ThenBy(p => p.dialogue.defName).FirstOrDefault();

                        if (deepestParent != null && laneMap.TryGetValue(deepestParent, out int parentLane))
                        {
                            List<NovelEditorNode> siblings = outgoing.TryGetValue(deepestParent.dialogue.defName ?? string.Empty, out HashSet<string> sOut)
                                ? sOut.Where(byDefName.ContainsKey).Select(d => byDefName[d]).OrderBy(d => d.dialogue.defName).ToList()
                                : new List<NovelEditorNode>();

                            int candidateLane = parentLane + Mathf.Max(0, siblings.IndexOf(node));
                            if (!cluster.Any(k => k != node && depthMap[k] == depthMap[node] && laneMap.TryGetValue(k, out int kl) && kl == candidateLane))
                                chosenLane = candidateLane;
                        }
                    }

                    if (chosenLane < 0)
                    {
                        var occupied = new HashSet<int>(cluster.Where(o => o != node && depthMap[o] == depthMap[node] && laneMap.ContainsKey(o)).Select(o => laneMap[o]));
                        chosenLane = 0;
                        while (occupied.Contains(chosenLane)) chosenLane++;
                    }

                    laneMap[node] = chosenLane;
                    node.webPosition = new Vector2(startX + stepMap[node] * colStepX, currentBandTopY + chosenLane * rowStepY);
                }

                currentBandTopY += (laneMap.Count > 0 ? laneMap.Values.Max() + 1 : 1) * rowStepY + clusterGapY;
            }
        }

        private static List<List<NovelEditorNode>> FindStronglyConnectedCycles(
            List<NovelEditorNode> nodes,
            List<(NovelEditorNode src, NovelEditorNode dst, int stepDelta)> edges)
        {
            var adj = nodes.ToDictionary(n => n, _ => new List<NovelEditorNode>());
            foreach (var (src, dst, _) in edges)
                if (src != dst && adj.TryGetValue(src, out List<NovelEditorNode> value) && adj.ContainsKey(dst))
                    value.Add(dst);

            int index = 0;
            var indices = new Dictionary<NovelEditorNode, int>();
            var lowlink = new Dictionary<NovelEditorNode, int>();
            var onStack = new HashSet<NovelEditorNode>();
            var stack = new Stack<NovelEditorNode>();
            var cycles = new List<List<NovelEditorNode>>();

            void StrongConnect(NovelEditorNode v)
            {
                indices[v] = lowlink[v] = index++;
                stack.Push(v);
                onStack.Add(v);

                foreach (NovelEditorNode w in adj[v])
                {
                    if (!indices.TryGetValue(w, out int value)) { StrongConnect(w); lowlink[v] = Mathf.Min(lowlink[v], lowlink[w]); }
                    else if (onStack.Contains(w)) lowlink[v] = Mathf.Min(lowlink[v], value);
                }

                if (lowlink[v] == indices[v])
                {
                    var scc = new List<NovelEditorNode>();
                    NovelEditorNode w;
                    do { w = stack.Pop(); onStack.Remove(w); scc.Add(w); } while (w != v);
                    if (scc.Count > 1) cycles.Add(scc);
                }
            }

            foreach (NovelEditorNode n in nodes)
                if (!indices.ContainsKey(n)) StrongConnect(n);

            return cycles;
        }
    }
}
