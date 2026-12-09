using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimNovelFramework
{
    // StoryWeb tab: node graph canvas, zoom/pan, quest edges, and flow auto-layout.
    public partial class Window_NovelEditor
    {
        private struct StoryWebQuestEdge
        {
            public NovelEditorNode SourceNode;
            public int OptionIndex;
            public NovelEditorNode TargetEntryNode;
            public string QuestDefName;
        }

        private static readonly Color StoryWebIncidentColor = new Color(1f, 0.72f, 0.25f, 0.9f);
        private static readonly Color StoryWebQuestColor = new Color(0.36f, 0.90f, 0.58f, 0.92f);
        private static readonly Color StoryWebDefaultLinkColor = new Color(0.35f, 0.78f, 1f, 0.85f);
        private static readonly Color StoryWebDefaultBorderColor = new Color(0.28f, 0.35f, 0.42f);
        private static readonly Color StoryWebSelectedBorderColor = new Color(0.45f, 0.82f, 1f);

        private const float MinStoryWebZoom = 0.45f;
        private const float MaxStoryWebZoom = 1.0f;
        private const float StoryWebZoomStep = 0.05f;
        private const float StoryWebDoubleClickInterval = 0.35f;
        private const float StoryWebBaseCardWidth = 228f;
        private const float StoryWebBaseCardHeight = 142f;

        private float storyWebZoom = 1f;
        private float targetStoryWebZoom = 1f;

        private bool isPanningStoryWeb = false;
        private Vector2 panLastMousePos;

        private int lastClickedWebNodeGlobalIndex = -1;
        private float lastWebNodeClickRealtime = -999f;

        // --- Tab & Bars ---

        private void DrawStoryWebTab(Rect rect)
        {
            DrawStoryBar(new Rect(rect.x, rect.y, rect.width, 32f));
            DrawWebToolbar(new Rect(rect.x, rect.y + 36f, rect.width, 32f));

            Rect canvasOut = new Rect(rect.x, rect.y + 74f, rect.width, rect.height - 76f);
            HandleZoomAndPanInput(canvasOut);

            List<NovelEditorNode> storyNodes = GetActiveStoryNodes();
            float z = storyWebZoom;
            float maxX = storyNodes.Count == 0
                ? canvasOut.width
                : Mathf.Max(canvasOut.width, (storyNodes.Max(n => n.webPosition.x) + StoryWebBaseCardWidth + 72f) * z);
            float maxY = storyNodes.Count == 0
                ? canvasOut.height
                : Mathf.Max(canvasOut.height, (storyNodes.Max(n => n.webPosition.y) + StoryWebBaseCardHeight + 48f) * z);
            Rect canvasView = new Rect(0f, 0f, maxX, maxY);

            storyWebScroll.x = Mathf.Clamp(storyWebScroll.x, 0f, Mathf.Max(0f, canvasView.width - canvasOut.width));
            storyWebScroll.y = Mathf.Clamp(storyWebScroll.y, 0f, Mathf.Max(0f, canvasView.height - canvasOut.height));

            Widgets.DrawBoxSolidWithOutline(canvasOut, new Color(0.06f, 0.08f, 0.11f, 0.96f), new Color(0.22f, 0.28f, 0.35f), 1);
            Widgets.BeginScrollView(canvasOut, ref storyWebScroll, canvasView);

            DrawGraphEdges(storyNodes, StoryWebBaseCardWidth, StoryWebBaseCardHeight, z);
            UpdateNodeDragState(z);

            selectedNodeIndex = storyNodes.Count == 0 ? 0 : Mathf.Clamp(selectedNodeIndex, 0, storyNodes.Count - 1);

            for (int i = 0; i < storyNodes.Count; i++)
            {
                if (DrawAndHandleNodeCard(storyNodes[i], i, StoryWebBaseCardWidth, StoryWebBaseCardHeight, z))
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

            float storyLblW = MeasureLocWidth("RimNovel.Editor.Web.Story", minWidth: 70f, maxWidth: 150f, extraPadding: 8f);
            NovelEditorTranslate.LabelWithTip(new Rect(tx, storyBar.y + 5f, storyLblW, 22f), "RimNovel.Editor.Web.Story", "RimNovel.Editor.Web.Story");
            tx += storyLblW + 4f;

            List<string> allStoryDefs = GlobalNovelAuthoringStore.GetAllStoryDefNames();
            string currentStoryLabel = activeStoryDefName.NullOrEmpty() ? NovelEditorTranslate.T("RimNovel.Editor.Common.SelectStory") : activeStoryDefName;
            float storySelectW = MeasureTextWidth(currentStoryLabel + " ▾", minWidth: 160f, maxWidth: 280f, extraPadding: 26f);
            Rect storySelectBtnRect = new Rect(tx, storyBar.y, storySelectW, UniformControlHeight);
            ShowFloatMenu(storySelectBtnRect, currentStoryLabel, allStoryDefs.Select(d => { string c = d; return new FloatMenuOption(c, () => SwitchActiveStoryDefName(c)); }));
            NovelEditorTranslate.Tip(storySelectBtnRect, "RimNovel.Editor.Web.Story");
            tx += storySelectW + 8f;

            float createStoryW = MeasureLocWidth("RimNovel.Editor.Web.CreateStory", minWidth: 105f, maxWidth: 180f, extraPadding: 20f);
            if (NovelEditorTranslate.ButtonWithTip(new Rect(tx, storyBar.y, createStoryW, UniformControlHeight), "RimNovel.Editor.Web.CreateStory", "RimNovel.Editor.Web.CreateStory"))
            {
                Find.WindowStack.Add(new Window_StoryDefNameInputDialog(
                    NovelEditorTranslate.T("RimNovel.Editor.Dialog.CreateStory"),
                    string.Empty,
                    created =>
                    {
                        SwitchActiveStoryDefName(created);
                        GlobalNovelAuthoringStore.SaveToDisk();
                        Messages.Message(NovelEditorTranslate.T("RimNovel.Editor.Web.StoryCreatedMessage", created), MessageTypeDefOf.TaskCompletion, false);
                    },
                    "RimNovel.Editor.Dialog.CreateStory"));
            }
            tx += createStoryW + 8f;

            float renameStoryW = MeasureLocWidth("RimNovel.Editor.Web.RenameStory", minWidth: 105f, maxWidth: 180f, extraPadding: 20f);
            if (!activeStoryDefName.NullOrEmpty() &&
                NovelEditorTranslate.ButtonWithTip(new Rect(tx, storyBar.y, renameStoryW, UniformControlHeight), "RimNovel.Editor.Web.RenameStory", "RimNovel.Editor.Web.RenameStory"))
            {
                string currentStory = activeStoryDefName;
                Find.WindowStack.Add(new Window_StoryDefNameInputDialog(
                    NovelEditorTranslate.T("RimNovel.Editor.Dialog.RenameStory", currentStory),
                    currentStory,
                    targetName =>
                    {
                        if (targetName != currentStory)
                        {
                            GlobalNovelAuthoringStore.RenameStoryDefName(currentStory, targetName);
                            SwitchActiveStoryDefName(targetName);
                            GlobalNovelAuthoringStore.SaveToDisk();
                            Messages.Message(NovelEditorTranslate.T("RimNovel.Editor.Web.StoryRenamedMessage", targetName), MessageTypeDefOf.TaskCompletion, false);
                        }
                    },
                    "RimNovel.Editor.Dialog.RenameStory"));
            }
            tx += renameStoryW + 8f;

            float deleteStoryW = MeasureLocWidth("RimNovel.Editor.Web.DeleteStory", minWidth: 105f, maxWidth: 180f, extraPadding: 20f);
            if (!activeStoryDefName.NullOrEmpty() &&
                NovelEditorTranslate.ButtonWithTip(new Rect(tx, storyBar.y, deleteStoryW, UniformControlHeight), "RimNovel.Editor.Web.DeleteStory", "RimNovel.Editor.Web.DeleteStory"))
            {
                RequestDeleteStoryDefName(activeStoryDefName);
                return;
            }

            float editDlgW = MeasureLocWidth("RimNovel.Editor.Web.EditDialogues", minWidth: 155f, maxWidth: 250f, extraPadding: 22f);
            if (NovelEditorTranslate.ButtonWithTip(new Rect(storyBar.xMax - editDlgW, storyBar.y, editDlgW, UniformControlHeight), "RimNovel.Editor.Web.EditDialogues", "RimNovel.Editor.Web.EditDialogues"))
                activeTab = NovelEditorTab.Dialogues;
        }

        private void DrawWebToolbar(Rect toolbar)
        {
            float curBtnX = toolbar.x;
            List<NovelEditorNode> storyNodes = GetActiveStoryNodes();

            float addSubW = MeasureLocWidth("RimNovel.Editor.Web.AddNode", minWidth: 145f, maxWidth: 240f, extraPadding: 22f);
            if (!activeStoryDefName.NullOrEmpty() &&
                NovelEditorTranslate.ButtonWithTip(new Rect(curBtnX, toolbar.y, addSubW, UniformControlHeight), "RimNovel.Editor.Web.AddNode", "RimNovel.Editor.Web.AddNode"))
            {
                NovelNodeKind initialKind = storyNodes.Count == 0 ? NovelNodeKind.RootHub : NovelNodeKind.SubNode;
                string defName = $"{activeStoryDefName}_Node_{storyNodes.Count + 1}";
                CreateStoryNode(activeStoryDefName, defName, initialKind, storyNodes);
                storyNodes = GetActiveStoryNodes();
                selectedNodeIndex = storyNodes.Count - 1;
            }
            curBtnX += addSubW + 8f;

            float autoSortW = MeasureLocWidth("RimNovel.Editor.Web.AutoSort", minWidth: 180f, maxWidth: 280f, extraPadding: 22f);
            if (NovelEditorTranslate.ButtonWithTip(new Rect(curBtnX, toolbar.y, autoSortW, UniformControlHeight), "RimNovel.Editor.Web.AutoSort", "RimNovel.Editor.Web.AutoSort"))
                ApplyFlowLayoutForStory(activeStoryDefName);
            curBtnX += autoSortW + 8f;

            if (targetStoryWebZoom < 0.999f || storyWebZoom < 0.999f)
            {
                int zoomPct = Mathf.RoundToInt(targetStoryWebZoom * 100f);
                float resetZoomW = MeasureLocWidth("RimNovel.Editor.Web.ResetZoom", minWidth: 120f, maxWidth: 200f, extraPadding: 22f, new NamedArgument[] { zoomPct.ToString() });
                if (NovelEditorTranslate.ButtonWithTip(new Rect(curBtnX, toolbar.y, resetZoomW, UniformControlHeight), "RimNovel.Editor.Web.ResetZoom", "RimNovel.Editor.Web.ResetZoom", new NamedArgument[] { zoomPct.ToString() }))
                    targetStoryWebZoom = 1f;
                curBtnX += resetZoomW + 8f;
            }

            if (linkingFromNodeGlobalIndex >= 0 && linkingFromNodeGlobalIndex < GlobalNovelAuthoringStore.Nodes.Count)
            {
                NovelEditorNode src = GlobalNovelAuthoringStore.Nodes[linkingFromNodeGlobalIndex];
                if (src?.dialogue == null || src.dialogue.storyDefName != activeStoryDefName)
                {
                    linkingFromNodeGlobalIndex = -1;
                    linkingFromOptionIndex = 0;
                }
                else
                {
                    float cancelLinkW = MeasureLocWidth("RimNovel.Editor.Common.Cancel", minWidth: 95f, maxWidth: 150f, extraPadding: 20f);
                    float linkLblW = MeasureLocWidth("RimNovel.Editor.Web.LinkingFrom", minWidth: 180f, maxWidth: Mathf.Max(180f, toolbar.xMax - cancelLinkW - 10f - curBtnX), extraPadding: 8f, src.dialogue.defName ?? string.Empty);
                    NovelEditorTranslate.LabelWithTip(new Rect(curBtnX, toolbar.y + 4f, linkLblW, 24f), "RimNovel.Editor.Web.LinkingFrom", "RimNovel.Editor.Web.LinkingFrom", src.dialogue.defName ?? string.Empty);
                    if (NovelEditorTranslate.ButtonWithTip(new Rect(toolbar.xMax - cancelLinkW, toolbar.y, cancelLinkW, UniformControlHeight), "RimNovel.Editor.Common.Cancel", "RimNovel.Editor.Web.CancelLink"))
                    {
                        linkingFromNodeGlobalIndex = -1;
                        linkingFromOptionIndex = 0;
                    }
                }
            }
            else
            {
                float hintW = MeasureLocWidth("RimNovel.Editor.Web.ControlsHint", minWidth: 220f, maxWidth: Mathf.Max(220f, toolbar.xMax - curBtnX - 8f), extraPadding: 8f);
                NovelEditorTranslate.LabelWithTip(new Rect(toolbar.xMax - hintW, toolbar.y + 5f, hintW, 22f), "RimNovel.Editor.Web.ControlsHint", "RimNovel.Editor.Web.ControlsHint");
            }
        }

        // --- Zoom & Pan ---

        private void HandleZoomAndPanInput(Rect canvasOut)
        {
            Event ev = Event.current;

            if (ev.type == EventType.ScrollWheel && (ev.control || ev.command) && canvasOut.Contains(ev.mousePosition) && !Mathf.Approximately(ev.delta.y, 0f))
            {
                float direction = ev.delta.y < 0f ? 1f : -1f;
                targetStoryWebZoom = Mathf.Clamp(targetStoryWebZoom + direction * StoryWebZoomStep, MinStoryWebZoom, MaxStoryWebZoom);
                ev.Use();
            }

            // Smoothly interpolate zoom while keeping the cursor or canvas center anchored in logical space.
            if (ev.type == EventType.Repaint && !Mathf.Approximately(storyWebZoom, targetStoryWebZoom))
            {
                float oldZoom = storyWebZoom;
                float nextZoom = Mathf.MoveTowards(oldZoom, targetStoryWebZoom, Time.unscaledDeltaTime * 3.2f);
                if (Mathf.Abs(nextZoom - targetStoryWebZoom) < 0.002f) nextZoom = targetStoryWebZoom;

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

        private void UpdateNodeDragState(float zoom)
        {
            if (Event.current.type == EventType.MouseDrag && draggingNodeGlobalIndex >= 0 && draggingNodeGlobalIndex < GlobalNovelAuthoringStore.Nodes.Count)
            {
                Vector2 nextPos = (Event.current.mousePosition / zoom) - dragOffset;
                GlobalNovelAuthoringStore.Nodes[draggingNodeGlobalIndex].webPosition = new Vector2(Mathf.Max(12f, nextPos.x), Mathf.Max(12f, nextPos.y));
                Event.current.Use();
            }
            else if (Event.current.type == EventType.MouseUp)
            {
                draggingNodeGlobalIndex = -1;
            }
        }

        // --- Edges & Node Cards ---

        private static float GetEdgeFanOffset(int index, int totalCount, float zoom) =>
            (index - (totalCount - 1) * 0.5f) * 7f * zoom;

        private void DrawGraphEdges(List<NovelEditorNode> storyNodes, float baseCardW, float baseCardH, float z)
        {
            var nodeByDialogueDefName = new Dictionary<string, NovelEditorNode>();
            foreach (NovelEditorNode n in storyNodes)
            {
                if (!n.dialogue.defName.NullOrEmpty())
                    nodeByDialogueDefName[n.dialogue.defName] = n;
            }

            float scaledCardW = baseCardW * z;
            float scaledCardH = baseCardH * z;
            float flowStrokeW = Mathf.Max(1.2f, 2f * z);

            for (int i = 0; i < storyNodes.Count; i++)
            {
                NovelEditorNode src = storyNodes[i];
                List<NovelDialogueOption> srcOptions = src.dialogue.options;
                if (srcOptions == null) continue;

                for (int o = 0; o < srcOptions.Count; o++)
                {
                    NovelDialogueOption opt = srcOptions[o];
                    if (opt?.action is not GoToNodeAction goToAction) continue;
                    string nextName = goToAction.nextDialogueDefName;
                    if (!nextName.NullOrEmpty() && nodeByDialogueDefName.TryGetValue(nextName, out NovelEditorNode dst))
                    {
                        float offsetSpread = GetEdgeFanOffset(o, srcOptions.Count, z);
                        Vector2 startPos = new Vector2(src.webPosition.x * z + scaledCardW, src.webPosition.y * z + scaledCardH * 0.45f + offsetSpread);
                        Vector2 endPos = new Vector2(dst.webPosition.x * z, dst.webPosition.y * z + scaledCardH * 0.45f + offsetSpread);
                        Color lineColor = !opt.incidentDefName.NullOrEmpty() ? StoryWebIncidentColor : StoryWebDefaultLinkColor;
                        Widgets.DrawLine(startPos, endPos, lineColor, flowStrokeW);
                    }
                }
            }

            foreach (StoryWebQuestEdge edge in BuildQuestLinkEdgesForStory(storyNodes))
            {
                NovelEditorNode src = edge.SourceNode;
                NovelEditorNode dst = edge.TargetEntryNode;
                int optCount = Mathf.Max(1, src.dialogue.options?.Count ?? 1);
                float offsetSpread = GetEdgeFanOffset(edge.OptionIndex, optCount, z);

                Vector2 startPos = new Vector2(src.webPosition.x * z + scaledCardW, src.webPosition.y * z + scaledCardH * 0.58f + offsetSpread);
                Vector2 endPos = new Vector2(dst.webPosition.x * z, dst.webPosition.y * z + scaledCardH * 0.30f);

                Widgets.DrawLine(startPos, endPos, StoryWebQuestColor, Mathf.Max(1.2f, 2.2f * z));

                if (z >= 0.65f)
                    DrawQuestEdgeBadge(startPos, endPos, edge.QuestDefName, z);
            }
        }

        private static void DrawQuestEdgeBadge(Vector2 startPos, Vector2 endPos, string questDefName, float zoom)
        {
            Vector2 mid = (startPos + endPos) * 0.5f;
            string badgeText = NovelEditorTranslate.T("RimNovel.Editor.Web.QuestEdgeBadge", questDefName);
            float badgeW = MeasureTextWidth(badgeText, minWidth: 96f, maxWidth: 220f, extraPadding: 14f, GameFont.Tiny) * zoom;
            Rect badgeRect = new Rect(mid.x - badgeW * 0.5f, mid.y - 10f * zoom, badgeW, 20f * zoom);
            Widgets.DrawBoxSolidWithOutline(badgeRect, new Color(0.07f, 0.16f, 0.12f, 0.94f), StoryWebQuestColor, 1);

            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.MiddleCenter;
            Widgets.Label(badgeRect, badgeText);
            Text.Anchor = TextAnchor.UpperLeft;
            Text.Font = GameFont.Small;
            NovelEditorTranslate.Tip(badgeRect, "RimNovel.Editor.Web.QuestEdge", questDefName);
        }

        private bool DrawAndHandleNodeCard(NovelEditorNode node, int storyNodeIndex, float baseCardW, float baseCardH, float z)
        {
            NovelDialogueDef dlg = node.dialogue;
            dlg.options ??= new List<NovelDialogueOption>();

            int globalIdx = GlobalNovelAuthoringStore.Nodes.IndexOf(node);
            Rect cardRect = new Rect(node.webPosition.x * z, node.webPosition.y * z, baseCardW * z, baseCardH * z);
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

                selectedNodeIndex = storyNodeIndex;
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

            bool isSelected = storyNodeIndex == selectedNodeIndex;
            DrawStoryWebNodeCard(cardRect, dlg, isSelected, z);

            NovelNodeKind nodeKind = dlg.nodeKind?.Kind ?? NovelNodeKind.SubNode;
            NovelEditorTranslate.Tip(cardRect, "RimNovel.Editor.Web.NodeCard", dlg.defName ?? string.Empty, nodeKind.ToString(), dlg.options.Count.ToString());

            GameFont prevFont = Text.Font;
            if (z < 0.72f) Text.Font = GameFont.Tiny;

            Widgets.Label(new Rect(cardRect.x + 8f * z, cardRect.y + 6f * z, cardRect.width - 16f * z, 20f * z), dlg.defName);
            Widgets.Label(new Rect(cardRect.x + 8f * z, cardRect.y + 24f * z, cardRect.width - 16f * z, 18f * z), NovelEditorTranslate.T("RimNovel.Editor.Web.CardRole", nodeKind.ToString()));
            Widgets.Label(new Rect(cardRect.x + 8f * z, cardRect.y + 43f * z, cardRect.width - 16f * z, 38f * z), GetFirstLinePreview(node));

            if (linkingFromNodeGlobalIndex >= 0 && linkingFromNodeGlobalIndex != globalIdx)
            {
                if (Widgets.ButtonText(connectBtn, NovelEditorTranslate.T("RimNovel.Editor.Web.LinkHere")))
                {
                    NovelEditorNode src = GlobalNovelAuthoringStore.Nodes[linkingFromNodeGlobalIndex];
                    src.dialogue.options ??= new List<NovelDialogueOption>();
                    src.dialogue.options.Add(new NovelDialogueOption
                    {
                        textKey = NovelEditorTranslate.T("RimNovel.Editor.Web.NewOptionName", (src.dialogue.options.Count + 1).ToString()),
                        action = new GoToNodeAction { nextDialogueDefName = dlg.defName }
                    });
                    linkingFromOptionIndex = src.dialogue.options.Count - 1;
                }
                NovelEditorTranslate.Tip(connectBtn, "RimNovel.Editor.Web.LinkHere", dlg.defName ?? string.Empty);
            }
            else
            {
                if (Widgets.ButtonText(connectBtn, NovelEditorTranslate.T("RimNovel.Editor.Web.LinkOut")))
                {
                    selectedNodeIndex = storyNodeIndex;
                    linkingFromNodeGlobalIndex = globalIdx;
                    linkingFromOptionIndex = dlg.options.Count;
                }
                NovelEditorTranslate.Tip(connectBtn, "RimNovel.Editor.Web.LinkOut");
            }

            List<GoToNodeAction> linkedActions = dlg.options
                .Select(opt => opt?.action as GoToNodeAction)
                .Where(a => a != null && !a.nextDialogueDefName.NullOrEmpty())
                .ToList();

            string unlinkLabel = linkedActions.Count > 0
                ? $"{NovelEditorTranslate.T("RimNovel.Editor.Web.UnlinkCount", linkedActions.Count.ToString())} ▾"
                : NovelEditorTranslate.T("RimNovel.Editor.Web.UnlinkNone");

            if (Widgets.ButtonText(unlinkBtn, unlinkLabel))
            {
                if (linkedActions.Count == 1) linkedActions[0].nextDialogueDefName = string.Empty;
                else if (linkedActions.Count > 1)
                    Find.WindowStack.Add(new FloatMenu(linkedActions.Select(act => new FloatMenuOption(act.nextDialogueDefName, () => act.nextDialogueDefName = string.Empty)).ToList()));
            }
            NovelEditorTranslate.Tip(unlinkBtn, "RimNovel.Editor.Web.Unlink");

            Text.Font = prevFont;
            return false;
        }

        private static void DrawStoryWebNodeCard(Rect cardRect, NovelDialogueDef dlg, bool isSelected, float zoom)
        {
            bool hasIncident = dlg?.options != null && dlg.options.Any(o => o != null && !o.incidentDefName.NullOrEmpty());
            bool hasQuest = dlg?.options != null && dlg.options.Any(o => o != null && !o.questScriptDefName.NullOrEmpty());

            Color fillColor = isSelected
                ? new Color(0.16f, 0.25f, 0.36f, 0.96f)
                : new Color(0.11f, 0.14f, 0.18f, 0.95f);

            Widgets.DrawBoxSolid(cardRect, fillColor);
            int borderThickness = Mathf.Max(2, Mathf.RoundToInt(2f * zoom));

            if (hasIncident && hasQuest)
            {
                DrawDualSplitBorder(cardRect, StoryWebIncidentColor, StoryWebQuestColor, borderThickness);
                if (isSelected)
                    DrawSolidRectOutline(new Rect(cardRect.x - 2f, cardRect.y - 2f, cardRect.width + 4f, cardRect.height + 4f), StoryWebSelectedBorderColor, 1);
            }
            else
            {
                Color singleColor = isSelected
                    ? StoryWebSelectedBorderColor
                    : (hasIncident ? StoryWebIncidentColor : (hasQuest ? StoryWebQuestColor : StoryWebDefaultBorderColor));
                DrawSolidRectOutline(cardRect, singleColor, borderThickness);
            }
        }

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

        private static NovelEditorNode CreateStoryNode(string storyDefName, string defName, NovelNodeKind kind, List<NovelEditorNode> existingStoryNodes, float colStep = 275f)
        {
            float x = existingStoryNodes.Count == 0 ? 48f : existingStoryNodes.Max(n => n.webPosition.x) + colStep;
            float y = existingStoryNodes.Count == 0 ? 48f : existingStoryNodes.First().webPosition.y;
            var created = new NovelEditorNode
            {
                webPosition = new Vector2(x, y),
                dialogue = new NovelDialogueDef
                {
                    defName = defName,
                    label = defName,
                    storyDefName = storyDefName ?? string.Empty,
                    nodeKind = CreateNodeKind(kind),
                    lines = new List<NovelDialogueLine> { new NovelDialogueLine() }
                }
            };
            GlobalNovelAuthoringStore.Nodes.Add(created);
            return created;
        }

        private void NavigateToDialogueNode(NovelEditorNode targetNode)
        {
            if (targetNode?.dialogue == null) return;
            if (!targetNode.dialogue.storyDefName.NullOrEmpty() && targetNode.dialogue.storyDefName != activeStoryDefName)
                SwitchActiveStoryDefName(targetNode.dialogue.storyDefName);

            dialogueNodeKindFilter = null;
            dialogueSearchQuery = string.Empty;
            ResetInteractionState();

            int idx = GetActiveStoryNodes().IndexOf(targetNode);
            selectedNodeIndex = idx >= 0 ? idx : 0;
            rightFormScroll = Vector2.zero;
            activeTab = NovelEditorTab.Dialogues;
        }

        private List<StoryWebQuestEdge> BuildQuestLinkEdgesForStory(List<NovelEditorNode> storyNodes)
        {
            var edges = new List<StoryWebQuestEdge>();
            if (storyNodes == null || storyNodes.Count == 0) return edges;

            var questSpawners = new List<(NovelEditorNode src, int optIndex, string questDef)>();
            foreach (NovelEditorNode src in storyNodes)
            {
                List<NovelDialogueOption> opts = src?.dialogue?.options;
                if (opts == null) continue;
                for (int o = 0; o < opts.Count; o++)
                {
                    NovelDialogueOption opt = opts[o];
                    if (opt != null && !opt.questScriptDefName.NullOrEmpty())
                        questSpawners.Add((src, o, opt.questScriptDefName.Trim()));
                }
            }

            if (questSpawners.Count == 0) return edges;

            foreach (NovelEditorNode dst in storyNodes)
            {
                if (dst?.dialogue?.nodeKind is not QuestEntryNode questRole) continue;
                foreach (QuestScriptDef reqQuest in questRole.prerequisiteSucceedQuests ?? Enumerable.Empty<QuestScriptDef>())
                {
                    if (reqQuest?.defName.NullOrEmpty() != false) continue;
                    string trimmedReq = reqQuest.defName.Trim();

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

        private void ApplyFlowLayoutForStory(string storyDefName)
        {
            if (storyDefName.NullOrEmpty()) return;
            List<NovelEditorNode> storyNodes = GlobalNovelAuthoringStore.GetNodesForStory(storyDefName);
            if (storyNodes.Count == 0) return;

            const float startX = 48f;
            const float startY = 48f;
            const float colStepX = 278f;
            const float rowStepY = 160f;
            const float clusterGapY = 40f;

            var byDefName = storyNodes
                .Where(n => !n.dialogue.defName.NullOrEmpty())
                .GroupBy(n => n.dialogue.defName)
                .ToDictionary(g => g.Key, g => g.First());

            var outgoing = new Dictionary<string, HashSet<string>>();
            var incoming = new Dictionary<string, HashSet<string>>();
            var undirectedAdj = new Dictionary<NovelEditorNode, HashSet<NovelEditorNode>>();

            foreach (NovelEditorNode n in storyNodes)
            {
                undirectedAdj[n] = new HashSet<NovelEditorNode>();
                string defName = n.dialogue.defName;
                if (!defName.NullOrEmpty())
                {
                    outgoing[defName] = new HashSet<string>();
                    incoming[defName] = new HashSet<string>();
                }
            }

            var directedPairs = new List<(NovelEditorNode src, NovelEditorNode dst, bool isQuestEdge)>();
            void AddEdge(NovelEditorNode src, NovelEditorNode dst, bool isQuestEdge)
            {
                directedPairs.Add((src, dst, isQuestEdge));
                undirectedAdj[src].Add(dst);
                undirectedAdj[dst].Add(src);
                string srcName = src.dialogue.defName;
                string dstName = dst.dialogue.defName;
                if (!srcName.NullOrEmpty() && !dstName.NullOrEmpty())
                {
                    outgoing[srcName].Add(dstName);
                    incoming[dstName].Add(srcName);
                }
            }

            foreach (NovelEditorNode src in storyNodes)
                foreach (NovelDialogueOption opt in src.dialogue.options ?? Enumerable.Empty<NovelDialogueOption>())
                    if (opt?.action is GoToNodeAction goToAction &&
                        !goToAction.nextDialogueDefName.NullOrEmpty() &&
                        byDefName.TryGetValue(goToAction.nextDialogueDefName, out NovelEditorNode dst))
                        AddEdge(src, dst, isQuestEdge: false);

            foreach (StoryWebQuestEdge qEdge in BuildQuestLinkEdgesForStory(storyNodes))
                AddEdge(qEdge.SourceNode, qEdge.TargetEntryNode, isQuestEdge: true);

            // Relax step/depth forward to handle cycles safely with bounded iterations.
            var stepMap = storyNodes.ToDictionary(n => n, _ => 0);
            var depthMap = storyNodes.ToDictionary(n => n, _ => 0);
            for (int iter = 0; iter < storyNodes.Count; iter++)
            {
                bool changed = false;
                foreach (var pair in directedPairs)
                {
                    int nextStep = stepMap[pair.src] + (pair.isQuestEdge ? 2 : 1);
                    if (nextStep > stepMap[pair.dst])
                    {
                        stepMap[pair.dst] = nextStep;
                        depthMap[pair.dst] = depthMap[pair.src] + 1;
                        changed = true;
                    }
                }
                if (!changed) break;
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
                    foreach (NovelEditorNode neighbor in undirectedAdj[cur])
                        if (visited.Add(neighbor)) queue.Enqueue(neighbor);
                }

                clusters.Add(component);
            }

            float currentBandTopY = startY;
            foreach (List<NovelEditorNode> cluster in clusters.OrderBy(c => c.Min(n => stepMap[n])).ThenByDescending(c => c.Count))
            {
                var laneMap = new Dictionary<NovelEditorNode, int>();
                int nextFreeLane = 0;

                foreach (NovelEditorNode node in cluster.OrderBy(n => stepMap[n]).ThenBy(n => n.dialogue.nodeKind?.Kind ?? NovelNodeKind.SubNode).ThenBy(n => n.dialogue.defName))
                {
                    string name = node.dialogue.defName ?? string.Empty;
                    int chosenLane = -1;

                    if (incoming.TryGetValue(name, out HashSet<string> parents) && parents.Count > 0)
                    {
                        NovelEditorNode firstParent = parents.Where(byDefName.ContainsKey).Select(p => byDefName[p]).FirstOrDefault();
                        if (firstParent != null)
                        {
                            List<NovelEditorNode> siblings = outgoing.TryGetValue(firstParent.dialogue.defName ?? string.Empty, out HashSet<string> sOut)
                                ? sOut.Where(byDefName.ContainsKey).Select(d => byDefName[d]).OrderBy(d => d.dialogue.defName).ToList()
                                : new List<NovelEditorNode>();

                            int branchSlot = siblings.IndexOf(node);
                            if (laneMap.TryGetValue(firstParent, out int parentLane))
                            {
                                int candidateLane = parentLane + Mathf.Max(0, branchSlot);
                                bool laneTakenInCol = cluster.Any(k => k != node && depthMap[k] == depthMap[node] && laneMap.TryGetValue(k, out int kl) && kl == candidateLane);
                                if (!laneTakenInCol) chosenLane = candidateLane;
                            }
                        }
                    }

                    if (chosenLane < 0)
                    {
                        var occupiedLanesInCol = new HashSet<int>(
                            cluster.Where(other => other != node && depthMap[other] == depthMap[node] && laneMap.ContainsKey(other))
                                   .Select(other => laneMap[other]));

                        int candidate = 0;
                        while (occupiedLanesInCol.Contains(candidate)) candidate++;

                        chosenLane = candidate;
                        if (candidate >= nextFreeLane) nextFreeLane = candidate + 1;
                    }

                    laneMap[node] = chosenLane;
                    node.webPosition = new Vector2(startX + stepMap[node] * colStepX, currentBandTopY + chosenLane * rowStepY);
                }

                int usedRows = laneMap.Count > 0 ? laneMap.Values.Max() + 1 : 1;
                currentBandTopY += usedRows * rowStepY + clusterGapY;
            }
        }
    }
}
