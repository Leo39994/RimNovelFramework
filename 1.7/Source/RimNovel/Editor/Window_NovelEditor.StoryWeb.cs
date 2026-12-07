using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimNovelFramework
{
    // StoryWeb tab: node graph canvas, zoom/pan, quest edges, and flow auto-layout
    public partial class Window_NovelEditor
    {
        // Represents a cross-node link from a quest-spawning option to a StoryEntry unlocked by that quest
        private struct StoryWebQuestEdge
        {
            public NovelEditorNode SourceNode;
            public int OptionIndex;
            public NovelEditorNode TargetEntryNode;
            public string QuestDefName;
        }

        // --- Palette, Zoom, Pan & Click State ---

        private static readonly Color StoryWebIncidentColor = new Color(1f, 0.72f, 0.25f, 0.9f);
        private static readonly Color StoryWebQuestColor = new Color(0.36f, 0.90f, 0.58f, 0.92f);
        private static readonly Color StoryWebDefaultLinkColor = new Color(0.35f, 0.78f, 1f, 0.85f);
        private static readonly Color StoryWebDefaultBorderColor = new Color(0.28f, 0.35f, 0.42f);
        private static readonly Color StoryWebSelectedBorderColor = new Color(0.45f, 0.82f, 1f);

        private const float MinStoryWebZoom = 0.45f;
        private const float MaxStoryWebZoom = 1.0f;
        private const float StoryWebZoomStep = 0.05f;
        private const float StoryWebDoubleClickInterval = 0.35f;

        private float storyWebZoom = 1f;
        private float targetStoryWebZoom = 1f;

        private bool isPanningStoryWeb = false;
        private Vector2 panLastMousePos;

        private int lastClickedWebNodeGlobalIndex = -1;
        private float lastWebNodeClickRealtime = -999f;

        // --- Tab & Canvas Rendering ---

        private void DrawStoryWebTab(Rect rect)
        {
            DrawStoryBar(new Rect(rect.x, rect.y, rect.width, 32f));
            DrawWebToolbar(new Rect(rect.x, rect.y + 36f, rect.width, 32f));

            const float baseCardW = 228f;
            const float baseCardH = 142f;

            Rect canvasOut = new Rect(rect.x, rect.y + 74f, rect.width, rect.height - 76f);
            HandleZoomAndPanInput(canvasOut);

            List<NovelEditorNode> storyNodes = GetActiveStoryNodes();
            float z = storyWebZoom;
            float maxX = storyNodes.Count == 0 ? canvasOut.width : Mathf.Max(canvasOut.width, (storyNodes.Max(n => n.webPosition.x) + baseCardW + 72f) * z);
            float maxY = storyNodes.Count == 0 ? canvasOut.height : Mathf.Max(canvasOut.height, (storyNodes.Max(n => n.webPosition.y) + baseCardH + 48f) * z);
            Rect canvasView = new Rect(0f, 0f, maxX, maxY);

            storyWebScroll.x = Mathf.Clamp(storyWebScroll.x, 0f, Mathf.Max(0f, canvasView.width - canvasOut.width));
            storyWebScroll.y = Mathf.Clamp(storyWebScroll.y, 0f, Mathf.Max(0f, canvasView.height - canvasOut.height));

            Widgets.DrawBoxSolidWithOutline(canvasOut, new Color(0.06f, 0.08f, 0.11f, 0.96f), new Color(0.22f, 0.28f, 0.35f), 1);
            Widgets.BeginScrollView(canvasOut, ref storyWebScroll, canvasView);

            DrawGraphEdges(storyNodes, baseCardW, baseCardH, z);

            if (Event.current.type == EventType.MouseDrag && draggingNodeGlobalIndex >= 0 && draggingNodeGlobalIndex < GlobalNovelAuthoringStore.Nodes.Count)
            {
                Vector2 nextPos = (Event.current.mousePosition / z) - dragOffset;
                GlobalNovelAuthoringStore.Nodes[draggingNodeGlobalIndex].webPosition = new Vector2(Mathf.Max(12f, nextPos.x), Mathf.Max(12f, nextPos.y));
                Event.current.Use();
            }
            else if (Event.current.type == EventType.MouseUp)
            {
                draggingNodeGlobalIndex = -1;
            }

            selectedNodeIndex = storyNodes.Count == 0 ? 0 : Mathf.Clamp(selectedNodeIndex, 0, storyNodes.Count - 1);

            for (int i = 0; i < storyNodes.Count; i++)
            {
                if (DrawAndHandleNodeCard(storyNodes[i], i, baseCardW, baseCardH, z))
                {
                    Widgets.EndScrollView();
                    return;
                }
            }

            Widgets.EndScrollView();
        }

        private void DrawStoryBar(Rect storyBar)
        {
            float tx = storyBar.x;

            float storyLblW = MeasureLocWidth("RimNovel.Editor_StoryWeb_StoryDef", minWidth: 70f, maxWidth: 150f, extraPadding: 8f);
            NovelEditorTranslate.LabelWithTip(new Rect(tx, storyBar.y + 5f, storyLblW, 22f), "RimNovel.Editor_StoryWeb_StoryDef", "RimNovel.Editor_StoryWeb_StoryDef_Tip");
            tx += storyLblW + 4f;

            List<string> allStoryDefs = GlobalNovelAuthoringStore.GetAllStoryDefNames();
            string currentStoryLabel = activeStoryDefName.NullOrEmpty() ? NovelEditorTranslate.T("RimNovel.Editor_Common_SelectStoryDef") : activeStoryDefName;
            float storySelectW = MeasureTextWidth(currentStoryLabel + " ▾", minWidth: 160f, maxWidth: 280f, extraPadding: 26f);
            Rect storySelectBtnRect = new Rect(tx, storyBar.y, storySelectW, 28f);
            ShowFloatMenu(storySelectBtnRect, currentStoryLabel, allStoryDefs.Select(d => { string c = d; return new FloatMenuOption(c, () => SwitchActiveStoryDefName(c)); }));
            NovelEditorTranslate.Tip(storySelectBtnRect, "RimNovel.Editor_StoryWeb_StoryDef_Tip");
            tx += storySelectW + 8f;

            float createStoryW = MeasureLocWidth("RimNovel.Editor_StoryWeb_CreateDef", minWidth: 105f, maxWidth: 180f, extraPadding: 20f);
            if (NovelEditorTranslate.ButtonWithTip(new Rect(tx, storyBar.y, createStoryW, 28f), "RimNovel.Editor_StoryWeb_CreateDef", "RimNovel.Editor_StoryWeb_CreateDef_Tip"))
            {
                Find.WindowStack.Add(new Window_StoryDefNameInputDialog(
                    NovelEditorTranslate.T("RimNovel.Editor_StoryWeb_CreateDefPrompt"),
                    string.Empty,
                    created =>
                    {
                        SwitchActiveStoryDefName(created);
                        GlobalNovelAuthoringStore.SaveToDisk();
                        Messages.Message(NovelEditorTranslate.T("RimNovel.Editor_StoryWeb_DefCreatedMessage", created), MessageTypeDefOf.TaskCompletion, false);
                    },
                    "RimNovel.Editor_StoryWeb_CreateDef_Tip"));
            }
            tx += createStoryW + 8f;

            float renameStoryW = MeasureLocWidth("RimNovel.Editor_StoryWeb_RenameDef", minWidth: 105f, maxWidth: 180f, extraPadding: 20f);
            if (!activeStoryDefName.NullOrEmpty() &&
                NovelEditorTranslate.ButtonWithTip(new Rect(tx, storyBar.y, renameStoryW, 28f), "RimNovel.Editor_StoryWeb_RenameDef", "RimNovel.Editor_StoryWeb_RenameDef_Tip"))
            {
                string currentStory = activeStoryDefName;
                Find.WindowStack.Add(new Window_StoryDefNameInputDialog(
                    NovelEditorTranslate.T("RimNovel.Editor_StoryWeb_RenameDefPrompt", currentStory),
                    currentStory,
                    targetName =>
                    {
                        if (targetName != currentStory)
                        {
                            GlobalNovelAuthoringStore.RenameStoryDefName(currentStory, targetName);
                            SwitchActiveStoryDefName(targetName);
                            GlobalNovelAuthoringStore.SaveToDisk();
                            Messages.Message(NovelEditorTranslate.T("RimNovel.Editor_StoryWeb_DefRenamedMessage", targetName), MessageTypeDefOf.TaskCompletion, false);
                        }
                    },
                    "RimNovel.Editor_StoryWeb_RenameDef_Tip"));
            }
            tx += renameStoryW + 8f;

            float deleteStoryW = MeasureLocWidth("RimNovel.Editor_StoryWeb_DeleteDef", minWidth: 105f, maxWidth: 180f, extraPadding: 20f);
            if (!activeStoryDefName.NullOrEmpty() &&
                NovelEditorTranslate.ButtonWithTip(new Rect(tx, storyBar.y, deleteStoryW, 28f), "RimNovel.Editor_StoryWeb_DeleteDef", "RimNovel.Editor_StoryWeb_DeleteDef_Tip"))
            {
                RequestDeleteStoryDefName(activeStoryDefName);
                return;
            }

            float editDlgW = MeasureLocWidth("RimNovel.Editor_StoryWeb_EditDialogues", minWidth: 155f, maxWidth: 250f, extraPadding: 22f);
            if (NovelEditorTranslate.ButtonWithTip(new Rect(storyBar.xMax - editDlgW, storyBar.y, editDlgW, 28f), "RimNovel.Editor_StoryWeb_EditDialogues", "RimNovel.Editor_StoryWeb_EditDialogues_Tip"))
                activeTab = NovelEditorTab.Dialogues;
        }

        private void DrawWebToolbar(Rect toolbar)
        {
            float curBtnX = toolbar.x;
            List<NovelEditorNode> storyNodes = GetActiveStoryNodes();

            float addSubW = MeasureLocWidth("RimNovel.Editor_StoryWeb_AddNode", minWidth: 145f, maxWidth: 240f, extraPadding: 22f);
            if (!activeStoryDefName.NullOrEmpty() &&
                NovelEditorTranslate.ButtonWithTip(new Rect(curBtnX, toolbar.y, addSubW, 28f), "RimNovel.Editor_StoryWeb_AddNode", "RimNovel.Editor_StoryWeb_AddNode_Tip"))
            {
                float startX = storyNodes.Count == 0 ? 48f : storyNodes.Max(n => n.webPosition.x) + 275f;
                float startY = storyNodes.Count == 0 ? 48f : storyNodes.First().webPosition.y;
                NovelNodeRole initialRole = storyNodes.Count == 0 ? NovelNodeRole.RootHub : NovelNodeRole.SubNode;

                GlobalNovelAuthoringStore.Nodes.Add(new NovelEditorNode
                {
                    defName = $"{activeStoryDefName}_Node_{storyNodes.Count + 1}",
                    storyDefName = activeStoryDefName,
                    nodeRole = CreateNodeRoleConfig(initialRole),
                    webPosition = new Vector2(startX, startY)
                });
                storyNodes = GetActiveStoryNodes();
                selectedNodeIndex = storyNodes.Count - 1;
            }
            curBtnX += addSubW + 8f;

            float autoSortW = MeasureLocWidth("RimNovel.Editor_StoryWeb_AutoSort", minWidth: 180f, maxWidth: 280f, extraPadding: 22f);
            if (NovelEditorTranslate.ButtonWithTip(new Rect(curBtnX, toolbar.y, autoSortW, 28f), "RimNovel.Editor_StoryWeb_AutoSort", "RimNovel.Editor_StoryWeb_AutoSort_Tip"))
                ApplyRelevanceAndFlowLayoutForStory(activeStoryDefName);
            curBtnX += autoSortW + 8f;

            if (targetStoryWebZoom < 0.999f || storyWebZoom < 0.999f)
            {
                int zoomPct = Mathf.RoundToInt(targetStoryWebZoom * 100f);
                float resetZoomW = MeasureLocWidth("RimNovel.Editor_StoryWeb_ResetZoom", minWidth: 120f, maxWidth: 200f, extraPadding: 22f, new NamedArgument[] { zoomPct.ToString() });
                if (NovelEditorTranslate.ButtonWithTip(new Rect(curBtnX, toolbar.y, resetZoomW, 28f), "RimNovel.Editor_StoryWeb_ResetZoom", "RimNovel.Editor_StoryWeb_ResetZoom_Tip", new NamedArgument[] { zoomPct.ToString() }))
                    targetStoryWebZoom = 1f;
                curBtnX += resetZoomW + 8f;
            }

            if (linkingFromNodeGlobalIndex >= 0 && linkingFromNodeGlobalIndex < GlobalNovelAuthoringStore.Nodes.Count)
            {
                NovelEditorNode src = GlobalNovelAuthoringStore.Nodes[linkingFromNodeGlobalIndex];
                if (src.storyDefName != activeStoryDefName)
                {
                    linkingFromNodeGlobalIndex = -1;
                    linkingFromOptionIndex = 0;
                }
                else
                {
                    float cancelLinkW = MeasureLocWidth("RimNovel.Editor_Common_Cancel", minWidth: 95f, maxWidth: 150f, extraPadding: 20f);
                    float linkLblW = MeasureLocWidth("RimNovel.Editor_StoryWeb_LinkingFrom", minWidth: 180f, maxWidth: Mathf.Max(180f, toolbar.xMax - cancelLinkW - 10f - curBtnX), extraPadding: 8f, src.defName ?? string.Empty);
                    NovelEditorTranslate.LabelWithTip(new Rect(curBtnX, toolbar.y + 4f, linkLblW, 24f), "RimNovel.Editor_StoryWeb_LinkingFrom", "RimNovel.Editor_StoryWeb_LinkingFrom_Tip", src.defName ?? string.Empty);
                    if (NovelEditorTranslate.ButtonWithTip(new Rect(toolbar.xMax - cancelLinkW, toolbar.y, cancelLinkW, 28f), "RimNovel.Editor_Common_Cancel", "RimNovel.Editor_StoryWeb_CancelLink_Tip"))
                    {
                        linkingFromNodeGlobalIndex = -1;
                        linkingFromOptionIndex = 0;
                    }
                }
            }
            else
            {
                float hintW = MeasureLocWidth("RimNovel.Editor_StoryWeb_ControlsHint", minWidth: 220f, maxWidth: Mathf.Max(220f, toolbar.xMax - curBtnX - 8f), extraPadding: 8f);
                NovelEditorTranslate.LabelWithTip(new Rect(toolbar.xMax - hintW, toolbar.y + 5f, hintW, 22f), "RimNovel.Editor_StoryWeb_ControlsHint", "RimNovel.Editor_StoryWeb_ControlsHint_Tip");
            }
        }

        // Smoothly interpolates Ctrl/Cmd+Wheel zoom anchored around the cursor and supports middle/Shift drag panning
        private void HandleZoomAndPanInput(Rect canvasOut)
        {
            Event ev = Event.current;

            if (ev.type == EventType.ScrollWheel && (ev.control || ev.command) && canvasOut.Contains(ev.mousePosition) && !Mathf.Approximately(ev.delta.y, 0f))
            {
                float direction = ev.delta.y < 0f ? 1f : -1f;
                targetStoryWebZoom = Mathf.Clamp(targetStoryWebZoom + direction * StoryWebZoomStep, MinStoryWebZoom, MaxStoryWebZoom);
                ev.Use();
            }

            if (ev.type == EventType.Repaint && !Mathf.Approximately(storyWebZoom, targetStoryWebZoom))
            {
                float oldZoom = storyWebZoom;
                float nextZoom = Mathf.MoveTowards(oldZoom, targetStoryWebZoom, Time.unscaledDeltaTime * 3.2f);
                if (Mathf.Abs(nextZoom - targetStoryWebZoom) < 0.002f)
                    nextZoom = targetStoryWebZoom;

                if (!Mathf.Approximately(oldZoom, nextZoom))
                {
                    Vector2 anchorLocal = canvasOut.Contains(ev.mousePosition) ? (ev.mousePosition - canvasOut.position) : (canvasOut.size * 0.5f);
                    Vector2 logicalAnchor = (storyWebScroll + anchorLocal) / oldZoom;
                    storyWebZoom = nextZoom;
                    storyWebScroll = logicalAnchor * nextZoom - anchorLocal;
                }
            }

            if (ev.type == EventType.MouseDown && canvasOut.Contains(ev.mousePosition) && (ev.button == 2 || (ev.button == 0 && ev.shift)))
            {
                isPanningStoryWeb = true;
                panLastMousePos = ev.mousePosition;
                ev.Use();
            }
            else if (ev.type == EventType.MouseDrag && isPanningStoryWeb)
            {
                storyWebScroll -= ev.mousePosition - panLastMousePos;
                panLastMousePos = ev.mousePosition;
                ev.Use();
            }
            else if (ev.type == EventType.MouseUp && isPanningStoryWeb)
            {
                isPanningStoryWeb = false;
                ev.Use();
            }
        }

        // Draws GoToNodeAction links and quest-prerequisite edges between StoryWeb cards
        private void DrawGraphEdges(List<NovelEditorNode> storyNodes, float baseCardW, float baseCardH, float z)
        {
            var storyDefToNode = new Dictionary<string, NovelEditorNode>();
            foreach (NovelEditorNode n in storyNodes)
                if (!n.defName.NullOrEmpty())
                    storyDefToNode[n.defName] = n;

            float scaledCardW = baseCardW * z;
            float scaledCardH = baseCardH * z;

            for (int i = 0; i < storyNodes.Count; i++)
            {
                NovelEditorNode src = storyNodes[i];
                for (int o = 0; o < src.options.Count; o++)
                {
                    NovelEditorOption opt = src.options[o];
                    if (opt?.action is not GoToNodeAction goToAction) continue;
                    string nextName = goToAction.nextDialogueDefName;
                    if (!nextName.NullOrEmpty() && storyDefToNode.TryGetValue(nextName, out NovelEditorNode dst))
                    {
                        float offsetSpread = (o - (src.options.Count - 1) * 0.5f) * 7f * z;
                        Vector2 srcOrigin = ScalePoint(src.webPosition, z);
                        Vector2 dstOrigin = ScalePoint(dst.webPosition, z);
                        Vector2 startPos = new Vector2(srcOrigin.x + scaledCardW, srcOrigin.y + scaledCardH * 0.45f + offsetSpread);
                        Vector2 endPos = new Vector2(dstOrigin.x, dstOrigin.y + scaledCardH * 0.45f + offsetSpread);
                        Color lineColor = !opt.incidentDefName.NullOrEmpty() ? StoryWebIncidentColor : StoryWebDefaultLinkColor;
                        Widgets.DrawLine(startPos, endPos, lineColor, Mathf.Max(1.2f, 2f * z));
                    }
                }
            }

            List<StoryWebQuestEdge> questEdges = BuildQuestLinkEdgesForStory(storyNodes);
            foreach (StoryWebQuestEdge edge in questEdges)
            {
                NovelEditorNode src = edge.SourceNode;
                NovelEditorNode dst = edge.TargetEntryNode;
                int optCount = Mathf.Max(1, src.options.Count);
                float offsetSpread = (edge.OptionIndex - (optCount - 1) * 0.5f) * 7f * z;

                Vector2 srcOrigin = ScalePoint(src.webPosition, z);
                Vector2 dstOrigin = ScalePoint(dst.webPosition, z);
                Vector2 startPos = new Vector2(srcOrigin.x + scaledCardW, srcOrigin.y + scaledCardH * 0.58f + offsetSpread);
                Vector2 endPos = new Vector2(dstOrigin.x, dstOrigin.y + scaledCardH * 0.30f);

                Widgets.DrawLine(startPos, endPos, StoryWebQuestColor, Mathf.Max(1.2f, 2.2f * z));

                if (z >= 0.65f)
                {
                    Vector2 mid = (startPos + endPos) * 0.5f;
                    float badgeW = MeasureTextWidth(NovelEditorTranslate.T("RimNovel.Editor_StoryWeb_QuestEdgeBadge", edge.QuestDefName), minWidth: 96f, maxWidth: 220f, extraPadding: 14f, GameFont.Tiny) * z;
                    Rect badgeRect = new Rect(mid.x - badgeW * 0.5f, mid.y - 10f * z, badgeW, 20f * z);
                    Widgets.DrawBoxSolidWithOutline(badgeRect, new Color(0.07f, 0.16f, 0.12f, 0.94f), StoryWebQuestColor, 1);
                    Text.Font = GameFont.Tiny;
                    Text.Anchor = TextAnchor.MiddleCenter;
                    Widgets.Label(badgeRect, NovelEditorTranslate.T("RimNovel.Editor_StoryWeb_QuestEdgeBadge", edge.QuestDefName));
                    Text.Anchor = TextAnchor.UpperLeft;
                    Text.Font = GameFont.Small;
                    NovelEditorTranslate.Tip(badgeRect, "RimNovel.Editor_StoryWeb_QuestEdge_Tip", edge.QuestDefName);
                }
            }
        }

        // Returns true if double-clicking a node immediately switches tabs and requires early scroll-view exit
        private bool DrawAndHandleNodeCard(NovelEditorNode node, int nodeIndex, float baseCardW, float baseCardH, float z)
        {
            int globalIdx = GlobalNovelAuthoringStore.Nodes.IndexOf(node);
            Rect cardRect = ScaleRect(new Rect(node.webPosition.x, node.webPosition.y, baseCardW, baseCardH), z);
            Rect connectBtn = new Rect(cardRect.x + 8f * z, cardRect.yMax - 54f * z, cardRect.width - 16f * z, 22f * z);
            Rect unlinkBtn = new Rect(cardRect.x + 8f * z, cardRect.yMax - 28f * z, cardRect.width - 16f * z, 22f * z);

            if (!isPanningStoryWeb &&
                Event.current.type == EventType.MouseDown &&
                Event.current.button == 0 &&
                !Event.current.shift &&
                cardRect.Contains(Event.current.mousePosition) &&
                !connectBtn.Contains(Event.current.mousePosition) &&
                !unlinkBtn.Contains(Event.current.mousePosition))
            {
                float now = Time.realtimeSinceStartup;
                bool isDoubleClick = Event.current.clickCount >= 2 ||
                                     (lastClickedWebNodeGlobalIndex == globalIdx && (now - lastWebNodeClickRealtime) <= StoryWebDoubleClickInterval);

                selectedNodeIndex = nodeIndex;
                lastClickedWebNodeGlobalIndex = globalIdx;
                lastWebNodeClickRealtime = now;

                if (isDoubleClick)
                {
                    lastClickedWebNodeGlobalIndex = -1;
                    lastWebNodeClickRealtime = -999f;
                    Event.current.Use();
                    NavigateToDialogueNode(node);
                    return true;
                }

                draggingNodeGlobalIndex = globalIdx;
                dragOffset = (Event.current.mousePosition / z) - node.webPosition;
                Event.current.Use();
            }

            bool isSelected = nodeIndex == selectedNodeIndex;
            DrawStoryWebNodeCard(cardRect, node, isSelected, z);

            NovelEditorTranslate.Tip(cardRect, "RimNovel.Editor_StoryWeb_NodeCard_Tip", node.defName ?? string.Empty, (node.nodeRole?.Kind ?? NovelNodeRole.SubNode).ToString(), (node.options?.Count ?? 0).ToString());

            GameFont prevFont = Text.Font;
            if (z < 0.72f) Text.Font = GameFont.Tiny;

            Widgets.Label(new Rect(cardRect.x + 8f * z, cardRect.y + 6f * z, cardRect.width - 16f * z, 20f * z), node.defName);
            Widgets.Label(new Rect(cardRect.x + 8f * z, cardRect.y + 24f * z, cardRect.width - 16f * z, 18f * z), NovelEditorTranslate.T("RimNovel.Editor_StoryWeb_CardRole", (node.nodeRole?.Kind ?? NovelNodeRole.SubNode).ToString()));

            string preview = node.dialogueText ?? string.Empty;
            if (preview.Length > 52) preview = preview.Substring(0, 52) + "...";
            Widgets.Label(new Rect(cardRect.x + 8f * z, cardRect.y + 43f * z, cardRect.width - 16f * z, 38f * z), preview);

            if (linkingFromNodeGlobalIndex >= 0 && linkingFromNodeGlobalIndex != globalIdx)
            {
                if (Widgets.ButtonText(connectBtn, NovelEditorTranslate.T("RimNovel.Editor_StoryWeb_LinkHere")))
                {
                    NovelEditorNode src = GlobalNovelAuthoringStore.Nodes[linkingFromNodeGlobalIndex];
                    src.options.Add(new NovelEditorOption
                    {
                        optionText = NovelEditorTranslate.T("RimNovel.Editor_StoryWeb_NewOptionName", (src.options.Count + 1).ToString()),
                        action = new GoToNodeAction { nextDialogueDefName = node.defName }
                    });
                    linkingFromOptionIndex = src.options.Count - 1;
                }
                NovelEditorTranslate.Tip(connectBtn, "RimNovel.Editor_StoryWeb_LinkHere_Tip", node.defName ?? string.Empty);
            }
            else
            {
                if (Widgets.ButtonText(connectBtn, NovelEditorTranslate.T("RimNovel.Editor_StoryWeb_LinkOut")))
                {
                    selectedNodeIndex = nodeIndex;
                    linkingFromNodeGlobalIndex = globalIdx;
                    linkingFromOptionIndex = node.options.Count;
                }
                NovelEditorTranslate.Tip(connectBtn, "RimNovel.Editor_StoryWeb_LinkOut_Tip");
            }

            List<GoToNodeAction> linkedActions = node.options
                .Select(opt => opt?.action as GoToNodeAction)
                .Where(a => a != null && !a.nextDialogueDefName.NullOrEmpty())
                .ToList();

            string unlinkLabel = linkedActions.Count > 0
                ? $"{NovelEditorTranslate.T("RimNovel.Editor_StoryWeb_UnlinkCount", linkedActions.Count.ToString())} ▾"
                : NovelEditorTranslate.T("RimNovel.Editor_StoryWeb_UnlinkNone");

            if (Widgets.ButtonText(unlinkBtn, unlinkLabel))
            {
                if (linkedActions.Count == 1)
                {
                    linkedActions[0].nextDialogueDefName = string.Empty;
                }
                else if (linkedActions.Count > 1)
                {
                    Find.WindowStack.Add(new FloatMenu(linkedActions.Select(targetAct =>
                    {
                        GoToNodeAction c = targetAct;
                        return new FloatMenuOption(c.nextDialogueDefName, () => c.nextDialogueDefName = string.Empty);
                    }).ToList()));
                }
            }
            NovelEditorTranslate.Tip(unlinkBtn, "RimNovel.Editor_StoryWeb_Unlink_Tip");

            Text.Font = prevFont;
            return false;
        }

        private static void DrawStoryWebNodeCard(Rect cardRect, NovelEditorNode node, bool isSelected, float zoom)
        {
            bool hasIncident = node?.options != null && node.options.Any(o => o != null && !o.incidentDefName.NullOrEmpty());
            bool hasQuest = node?.options != null && node.options.Any(o => o != null && !o.questScriptDefName.NullOrEmpty());

            Color fillColor = isSelected
                ? new Color(0.16f, 0.25f, 0.36f, 0.96f)
                : new Color(0.11f, 0.14f, 0.18f, 0.95f);

            Widgets.DrawBoxSolid(cardRect, fillColor);

            int borderThickness = Mathf.Max(2, Mathf.RoundToInt(2f * zoom));

            if (hasIncident && hasQuest)
            {
                DrawDualSplitBorder(cardRect, StoryWebIncidentColor, StoryWebQuestColor, borderThickness);
                if (isSelected)
                {
                    Rect outerSel = new Rect(cardRect.x - 2f, cardRect.y - 2f, cardRect.width + 4f, cardRect.height + 4f);
                    DrawSolidRectOutline(outerSel, StoryWebSelectedBorderColor, 1);
                }
            }
            else
            {
                Color singleColor = isSelected
                    ? StoryWebSelectedBorderColor
                    : (hasIncident ? StoryWebIncidentColor : (hasQuest ? StoryWebQuestColor : StoryWebDefaultBorderColor));
                DrawSolidRectOutline(cardRect, singleColor, borderThickness);
            }
        }

        // Top-left = incident color, bottom-right = quest color
        private static void DrawDualSplitBorder(Rect cardRect, Color incidentColor, Color questColor, int thickness)
        {
            float t = Mathf.Max(1f, thickness);
            float midX = cardRect.center.x;
            float midY = cardRect.center.y;
            float leftW = Mathf.Max(0f, midX - cardRect.x);
            float rightW = Mathf.Max(0f, cardRect.xMax - midX);
            float topH = Mathf.Max(0f, midY - cardRect.y);
            float bottomH = Mathf.Max(0f, cardRect.yMax - midY);

            Widgets.DrawBoxSolid(new Rect(cardRect.x, cardRect.y, leftW, t), incidentColor);
            Widgets.DrawBoxSolid(new Rect(midX, cardRect.y, rightW, t), questColor);
            Widgets.DrawBoxSolid(new Rect(cardRect.x, cardRect.yMax - t, leftW, t), incidentColor);
            Widgets.DrawBoxSolid(new Rect(midX, cardRect.yMax - t, rightW, t), questColor);
            Widgets.DrawBoxSolid(new Rect(cardRect.x, cardRect.y, t, topH), incidentColor);
            Widgets.DrawBoxSolid(new Rect(cardRect.x, midY, t, bottomH), questColor);
            Widgets.DrawBoxSolid(new Rect(cardRect.xMax - t, cardRect.y, t, topH), incidentColor);
            Widgets.DrawBoxSolid(new Rect(cardRect.xMax - t, midY, t, bottomH), questColor);
        }

        private static void DrawSolidRectOutline(Rect rect, Color color, int thickness)
        {
            float t = Mathf.Max(1f, thickness);
            float innerH = Mathf.Max(0f, rect.height - t * 2f);

            Widgets.DrawBoxSolid(new Rect(rect.x, rect.y, rect.width, t), color);
            Widgets.DrawBoxSolid(new Rect(rect.x, rect.yMax - t, rect.width, t), color);
            Widgets.DrawBoxSolid(new Rect(rect.x, rect.y + t, t, innerH), color);
            Widgets.DrawBoxSolid(new Rect(rect.xMax - t, rect.y + t, t, innerH), color);
        }

        // --- Navigation, Quest Edges & Auto-Layout ---

        private void NavigateToDialogueNode(NovelEditorNode targetNode)
        {
            if (targetNode == null) return;

            if (!targetNode.storyDefName.NullOrEmpty() && targetNode.storyDefName != activeStoryDefName)
                SwitchActiveStoryDefName(targetNode.storyDefName);

            dialogueRoleFilter = null;
            dialogueSearchQuery = string.Empty;
            draggingNodeGlobalIndex = -1;
            linkingFromNodeGlobalIndex = -1;
            linkingFromOptionIndex = 0;

            int idx = GetActiveStoryNodes().IndexOf(targetNode);
            selectedNodeIndex = idx >= 0 ? idx : 0;
            rightFormScroll = Vector2.zero;
            activeTab = NovelEditorTab.Dialogues;
        }

        // Matches options that spawn a quest against StoryEntry nodes requiring that completed quest
        private List<StoryWebQuestEdge> BuildQuestLinkEdgesForStory(List<NovelEditorNode> storyNodes)
        {
            var edges = new List<StoryWebQuestEdge>();
            if (storyNodes == null || storyNodes.Count == 0) return edges;

            var questSpawners = new List<(NovelEditorNode src, int optIndex, string questDef)>();
            foreach (NovelEditorNode src in storyNodes)
            {
                if (src?.options == null) continue;
                for (int o = 0; o < src.options.Count; o++)
                {
                    NovelEditorOption opt = src.options[o];
                    if (opt != null && !opt.questScriptDefName.NullOrEmpty())
                        questSpawners.Add((src, o, opt.questScriptDefName.Trim()));
                }
            }

            if (questSpawners.Count == 0) return edges;

            foreach (NovelEditorNode dst in storyNodes)
            {
                if (dst?.nodeRole is not StoryEntryRole storyRole) continue;
                foreach (string reqQuest in storyRole.requiredCompletedQuests ?? Enumerable.Empty<string>())
                {
                    if (reqQuest.NullOrEmpty()) continue;
                    string trimmedReq = reqQuest.Trim();

                    foreach (var spawner in questSpawners)
                    {
                        if (spawner.src == dst) continue;
                        if (!string.Equals(spawner.questDef, trimmedReq, StringComparison.OrdinalIgnoreCase)) continue;

                        edges.Add(new StoryWebQuestEdge
                        {
                            SourceNode = spawner.src,
                            OptionIndex = spawner.optIndex,
                            TargetEntryNode = dst,
                            QuestDefName = trimmedReq
                        });
                    }
                }
            }

            return edges;
        }

        // Lays out nodes into connected clusters and depth columns
        private void ApplyRelevanceAndFlowLayoutForStory(string storyDefName)
        {
            if (storyDefName.NullOrEmpty()) return;
            List<NovelEditorNode> storyNodes = GlobalNovelAuthoringStore.Nodes.Where(n => n != null && n.storyDefName == storyDefName).ToList();
            if (storyNodes.Count == 0) return;

            const float startX = 48f;
            const float startY = 48f;
            const float colStepX = 278f;
            const float rowStepY = 160f;
            const float clusterGapY = 40f;

            var byDefName = storyNodes
                .Where(n => !n.defName.NullOrEmpty())
                .GroupBy(n => n.defName)
                .ToDictionary(g => g.Key, g => g.First());

            var outgoing = new Dictionary<string, HashSet<string>>();
            var incoming = new Dictionary<string, HashSet<string>>();
            var undirectedAdj = new Dictionary<NovelEditorNode, HashSet<NovelEditorNode>>();

            foreach (NovelEditorNode n in storyNodes)
            {
                undirectedAdj[n] = new HashSet<NovelEditorNode>();
                if (!n.defName.NullOrEmpty())
                {
                    outgoing[n.defName] = new HashSet<string>();
                    incoming[n.defName] = new HashSet<string>();
                }
            }

            var directedPairs = new List<(NovelEditorNode src, NovelEditorNode dst)>();
            void AddEdge(NovelEditorNode src, NovelEditorNode dst)
            {
                directedPairs.Add((src, dst));
                undirectedAdj[src].Add(dst);
                undirectedAdj[dst].Add(src);
                if (!src.defName.NullOrEmpty() && !dst.defName.NullOrEmpty())
                {
                    outgoing[src.defName].Add(dst.defName);
                    incoming[dst.defName].Add(src.defName);
                }
            }

            foreach (NovelEditorNode src in storyNodes)
            {
                foreach (NovelEditorOption opt in src.options)
                {
                    if (opt?.action is GoToNodeAction goToAction &&
                        !goToAction.nextDialogueDefName.NullOrEmpty() &&
                        byDefName.TryGetValue(goToAction.nextDialogueDefName, out NovelEditorNode dst))
                    {
                        AddEdge(src, dst);
                    }
                }
            }

            foreach (StoryWebQuestEdge qEdge in BuildQuestLinkEdgesForStory(storyNodes))
                AddEdge(qEdge.SourceNode, qEdge.TargetEntryNode);

            var depthMap = storyNodes.ToDictionary(n => n, _ => 0);
            for (int iter = 0; iter < storyNodes.Count; iter++)
            {
                bool changed = false;
                foreach (var pair in directedPairs)
                {
                    int nextDepth = depthMap[pair.src] + 1;
                    if (nextDepth > depthMap[pair.dst])
                    {
                        depthMap[pair.dst] = nextDepth;
                        changed = true;
                    }
                }
                if (!changed) break;
            }

            var visited = new HashSet<NovelEditorNode>();
            var clusters = new List<List<NovelEditorNode>>();

            foreach (NovelEditorNode seed in storyNodes.OrderBy(n => depthMap[n]).ThenBy(n => n.defName))
            {
                if (!visited.Add(seed)) continue;
                var component = new List<NovelEditorNode>();
                var queue = new Queue<NovelEditorNode>();
                queue.Enqueue(seed);

                while (queue.Count > 0)
                {
                    NovelEditorNode cur = queue.Dequeue();
                    component.Add(cur);
                    foreach (NovelEditorNode neighbor in undirectedAdj[cur])
                        if (visited.Add(neighbor))
                            queue.Enqueue(neighbor);
                }

                clusters.Add(component);
            }

            float currentBandTopY = startY;
            foreach (List<NovelEditorNode> cluster in clusters.OrderBy(c => c.Min(n => depthMap[n])).ThenByDescending(c => c.Count))
            {
                var laneMap = new Dictionary<NovelEditorNode, int>();
                int nextFreeLane = 0;

                foreach (NovelEditorNode node in cluster.OrderBy(n => depthMap[n]).ThenBy(n => n.nodeRole?.Kind ?? NovelNodeRole.SubNode).ThenBy(n => n.defName))
                {
                    string name = node.defName ?? string.Empty;
                    int chosenLane = -1;

                    if (incoming.TryGetValue(name, out HashSet<string> parents) && parents.Count > 0)
                    {
                        NovelEditorNode firstParent = parents.Where(byDefName.ContainsKey).Select(p => byDefName[p]).FirstOrDefault();
                        if (firstParent != null)
                        {
                            List<NovelEditorNode> siblings = outgoing.TryGetValue(firstParent.defName ?? string.Empty, out HashSet<string> sOut)
                                ? sOut.Where(byDefName.ContainsKey).Select(d => byDefName[d]).OrderBy(d => d.defName).ToList()
                                : new List<NovelEditorNode>();

                            int branchSlot = siblings.IndexOf(node);
                            if (laneMap.TryGetValue(firstParent, out int parentLane))
                            {
                                int candidateLane = parentLane + Mathf.Max(0, branchSlot);
                                bool laneTakenInCol = cluster.Any(k => k != node && depthMap[k] == depthMap[node] && laneMap.TryGetValue(k, out int kl) && kl == candidateLane);
                                if (!laneTakenInCol)
                                    chosenLane = candidateLane;
                            }
                        }
                    }

                    if (chosenLane < 0)
                    {
                        var occupiedLanesInCol = new HashSet<int>(
                            cluster.Where(other => other != node && depthMap[other] == depthMap[node] && laneMap.ContainsKey(other))
                                   .Select(other => laneMap[other]));

                        int candidate = 0;
                        while (occupiedLanesInCol.Contains(candidate))
                            candidate++;

                        chosenLane = candidate;
                        if (candidate >= nextFreeLane)
                            nextFreeLane = candidate + 1;
                    }

                    laneMap[node] = chosenLane;
                    node.webPosition = new Vector2(startX + depthMap[node] * colStepX, currentBandTopY + chosenLane * rowStepY);
                }

                int usedRows = laneMap.Count > 0 ? laneMap.Values.Max() + 1 : 1;
                currentBandTopY += usedRows * rowStepY + clusterGapY;
            }
        }

        private static Rect ScaleRect(Rect r, float zoom) => new Rect(r.x * zoom, r.y * zoom, r.width * zoom, r.height * zoom);
        private static Vector2 ScalePoint(Vector2 p, float zoom) => new Vector2(p.x * zoom, p.y * zoom);
    }
}
