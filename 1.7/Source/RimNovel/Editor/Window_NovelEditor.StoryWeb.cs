using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimNovelFramework
{
    // StoryWeb tab: node graph canvas with editing controls.
    public partial class Window_NovelEditor
    {
        private StoryWebViewportState storyWebView = StoryWebViewportState.CreateDefault();
        private int draggingNodeGlobalIndex = -1;
        private Vector2 dragOffset;
        private int linkingFromNodeGlobalIndex = -1;

        private void DrawStoryWebTab(Rect rect)
        {
            DrawStoryBar(new Rect(rect.x, rect.y, rect.width, 32f));
            DrawStoryWebToolbar(new Rect(rect.x, rect.y + 36f, rect.width, 32f));

            Rect canvasOut = new Rect(rect.x, rect.y + 74f, rect.width, rect.height - 76f);
            StoryWebUtility.DrawStoryWebBox(
                canvasOut,
                GetActiveStoryNodes(),
                ref storyWebView,
                ref selectedNodeIndex,
                UpdateNodeDragState,
                DrawAndHandleEditorNodeCard);
        }

        private void CommitStoryAction(string storyName, string msgKey)
        {
            SwitchActiveStoryDefName(storyName);
            GlobalNovelAuthoringStore.SaveToDisk();
            Messages.Message(msgKey.Translate(storyName), MessageTypeDefOf.TaskCompletion, false);
        }

        private void DrawStoryBar(Rect storyBar)
        {
            if (AutoSizedWidgets.LocButtonRight(storyBar.xMax, storyBar.y, "RimNovel.Editor.Web.EditDialogues", out _, height: UniformControlHeight, tipLocKey: "RimNovel.Editor.Web.EditDialogues"))
                activeTab = NovelEditorTab.Dialogues;

            Rect storyLbl = AutoSizedWidgets.LocLabel(new Vector2(storyBar.x, storyBar.y + 5f), "RimNovel.Editor.Web.Story", height: 22f, tipLocKey: "RimNovel.Editor.Web.Story", isInlineLabel: true);
            Rect selectBtn = AutoSizedWidgets.LocDropdownButton(
                new Vector2(storyLbl.xMax + 4f, storyBar.y),
                activeStoryDefName.NullOrEmpty() ? "RimNovel.Editor.Common.SelectStory" : activeStoryDefName,
                GlobalNovelAuthoringStore.GetAllStoryDefNames().Select(d => new FloatMenuOption(d, () => SwitchActiveStoryDefName(d))),
                height: UniformControlHeight,
                tipLocKey: "RimNovel.Editor.Web.Story");

            if (AutoSizedWidgets.LocButton(new Vector2(selectBtn.xMax + 8f, storyBar.y), "RimNovel.Editor.Web.CreateStory", out Rect createBtn, height: UniformControlHeight, tipLocKey: "RimNovel.Editor.Web.CreateStory"))
            {
                Find.WindowStack.Add(new Window_StoryDefNameInputDialog(
                    "RimNovel.Editor.Dialog.CreateStory".Translate(), string.Empty,
                    created => CommitStoryAction(created, "RimNovel.Editor.Web.StoryCreatedMessage"),
                    "RimNovel.Editor.Dialog.CreateStory"));
            }

            if (activeStoryDefName.NullOrEmpty()) return;

            if (AutoSizedWidgets.LocButton(new Vector2(createBtn.xMax + 8f, storyBar.y), "RimNovel.Editor.Web.RenameStory", out Rect renameBtn, height: UniformControlHeight, tipLocKey: "RimNovel.Editor.Web.RenameStory"))
            {
                Find.WindowStack.Add(new Window_StoryDefNameInputDialog(
                    "RimNovel.Editor.Dialog.RenameStory".Translate(activeStoryDefName), activeStoryDefName,
                    targetName =>
                    {
                        if (targetName != activeStoryDefName)
                        {
                            GlobalNovelAuthoringStore.RenameStoryDefName(activeStoryDefName, targetName);
                            CommitStoryAction(targetName, "RimNovel.Editor.Web.StoryRenamedMessage");
                        }
                    },
                    "RimNovel.Editor.Dialog.RenameStory"));
            }

            if (AutoSizedWidgets.LocButton(new Vector2(renameBtn.xMax + 8f, storyBar.y), "RimNovel.Editor.Web.DeleteStory", out _, height: UniformControlHeight, tipLocKey: "RimNovel.Editor.Web.DeleteStory"))
                RequestDeleteStoryDefName(activeStoryDefName);
        }

        private void DrawStoryWebToolbar(Rect toolbar)
        {
            float curX = toolbar.x;
            List<NovelEditorNode> storyNodes = GetActiveStoryNodes();

            Rect addBtn = default;
            if (!activeStoryDefName.NullOrEmpty() && AutoSizedWidgets.LocButton(new Vector2(curX, toolbar.y), "RimNovel.Editor.Web.AddNode", out addBtn, height: UniformControlHeight, tipLocKey: "RimNovel.Editor.Web.AddNode"))
            {
                CreateStoryNode(activeStoryDefName, $"{activeStoryDefName}_Node_{storyNodes.Count + 1}", storyNodes.Count == 0 ? NovelNodeKind.RootHub : NovelNodeKind.SubNode, storyNodes);
                selectedNodeIndex = GetActiveStoryNodes().Count - 1;
                curX = addBtn.xMax + 8f;
            }
            else if (!activeStoryDefName.NullOrEmpty())
            {
                curX = addBtn.xMax + 8f;
            }

            if (AutoSizedWidgets.LocButton(new Vector2(curX, toolbar.y), "RimNovel.Editor.Web.AutoSort", out Rect sortBtn, height: UniformControlHeight, tipLocKey: "RimNovel.Editor.Web.AutoSort"))
                StoryWebUtility.ApplyFlowLayout(activeStoryDefName);
            curX = sortBtn.xMax + 8f;

            if (storyWebView.TargetZoom < 0.999f || storyWebView.Zoom < 0.999f)
            {
                string zoomStr = Mathf.RoundToInt(storyWebView.TargetZoom * 100f).ToString();
                if (AutoSizedWidgets.LocButton(new Vector2(curX, toolbar.y), "RimNovel.Editor.Web.ResetZoom", out Rect resetBtn, height: UniformControlHeight, tipLocKey: "RimNovel.Editor.Web.ResetZoom", args: [zoomStr]))
                    storyWebView.TargetZoom = 1f;
                curX = resetBtn.xMax + 8f;
            }

            if (linkingFromNodeGlobalIndex >= 0 && linkingFromNodeGlobalIndex < GlobalNovelAuthoringStore.Nodes.Count)
            {
                NovelEditorNode src = GlobalNovelAuthoringStore.Nodes[linkingFromNodeGlobalIndex];
                if (src?.dialogue == null || src.dialogue.storyDefName != activeStoryDefName) { ResetInteractionState(); return; }

                if (AutoSizedWidgets.LocButtonRight(toolbar.xMax, toolbar.y, "RimNovel.Editor.Common.Cancel", out Rect cancelBtn, height: UniformControlHeight, tipLocKey: "RimNovel.Editor.Web.CancelLink"))
                    ResetInteractionState();

                float w = Mathf.Max(0f, cancelBtn.x - 10f - curX);
                AutoSizedWidgets.LocLabel(new Vector2(curX, toolbar.y + 4f), "RimNovel.Editor.Web.LinkingFrom", height: 24f, tipLocKey: "RimNovel.Editor.Web.LinkingFrom", isInlineLabel: true, maxWidth: w, args: [src.dialogue.defName ?? string.Empty]);
                return;
            }

            float hintW = Mathf.Max(0f, toolbar.xMax - curX - 8f);
            AutoSizedWidgets.LocLabel(new Vector2(toolbar.xMax - hintW, toolbar.y + 5f), "RimNovel.Editor.Web.ControlsHint", height: 22f, tipLocKey: "RimNovel.Editor.Web.ControlsHint", isInlineLabel: true, maxWidth: hintW);
        }

        private void ResetInteractionState()
        {
            draggingNodeGlobalIndex = -1;
            linkingFromNodeGlobalIndex = -1;
        }

        private void UpdateNodeDragState()
        {
            Event ev = Event.current;
            if (ev.type == EventType.MouseDrag && draggingNodeGlobalIndex >= 0 && draggingNodeGlobalIndex < GlobalNovelAuthoringStore.Nodes.Count)
            {
                Vector2 nextPos = (ev.mousePosition / storyWebView.Zoom) - dragOffset;
                GlobalNovelAuthoringStore.Nodes[draggingNodeGlobalIndex].webPosition = new Vector2(Mathf.Max(12f, nextPos.x), Mathf.Max(12f, nextPos.y));
                ev.Use();
            }
            else if (ev.type == EventType.MouseUp)
            {
                draggingNodeGlobalIndex = -1;
            }
        }

        private static void DrawNodeCardLabel(float x, float y, float w, float h, string textOrKey, GameFont? font, params NamedArgument[] args)
        {
            if (args != null && args.Length > 0)
                AutoSizedWidgets.LocLabel(new Vector2(x, y), textOrKey, height: h, maxWidth: w, font: font, args: args);
            else
                AutoSizedWidgets.LabelWithWidth(new Vector2(x, y), textOrKey, w, height: h, font: font);
        }

        private bool DrawAndHandleEditorNodeCard(NovelEditorNode node, int storyNodeIndex)
        {
            float z = storyWebView.Zoom;
            Event ev = Event.current;
            node.dialogue.options ??= new List<NovelDialogueOption>();

            int globalIdx = GlobalNovelAuthoringStore.Nodes.IndexOf(node);
            Rect cardRect = new Rect(node.webPosition.x * z, node.webPosition.y * z, StoryWebUtility.BaseCardWidth * z, StoryWebUtility.BaseCardHeight * z);
            Rect connectBtn = new Rect(cardRect.x + 8f * z, cardRect.yMax - 54f * z, cardRect.width - 16f * z, 22f * z);
            Rect unlinkBtn = new Rect(cardRect.x + 8f * z, cardRect.yMax - 28f * z, cardRect.width - 16f * z, 22f * z);

            if (!connectBtn.Contains(ev.mousePosition) && !unlinkBtn.Contains(ev.mousePosition) &&
                StoryWebUtility.DetectCardClick(cardRect, storyNodeIndex, globalIdx, ref selectedNodeIndex, ref storyWebView, out bool isDoubleClick))
            {
                ev.Use();
                if (isDoubleClick) { NavigateToDialogueNode(node); return true; }
                draggingNodeGlobalIndex = globalIdx;
                dragOffset = (ev.mousePosition / z) - node.webPosition;
            }

            bool isSelected = storyNodeIndex == selectedNodeIndex;
            int borderThick = Mathf.Max(2, Mathf.RoundToInt(2f * z));
            bool hasIncident = node.dialogue.options.Any(o => o != null && !o.incidentDefName.NullOrEmpty());
            bool hasQuest = node.dialogue.options.Any(o => o != null && !o.questScriptDefName.NullOrEmpty());

            Widgets.DrawBoxSolid(cardRect, isSelected ? StoryWebUtility.SelectedCardBgColor : StoryWebUtility.CardBgColor);
            if (hasIncident && hasQuest)
            {
                StoryWebUtility.DrawDualSplitOutline(cardRect, StoryWebUtility.IncidentLinkColor, StoryWebUtility.QuestLinkColor, borderThick);
                if (isSelected) StoryWebUtility.DrawRectOutline(new Rect(cardRect.x - 2f, cardRect.y - 2f, cardRect.width + 4f, cardRect.height + 4f), StoryWebUtility.SelectedBorderColor, 1);
            }
            else
            {
                Color bCol = isSelected ? StoryWebUtility.SelectedBorderColor
                    : hasQuest ? StoryWebUtility.QuestLinkColor
                    : hasIncident ? StoryWebUtility.IncidentLinkColor
                    : StoryWebUtility.DefaultBorderColor;
                StoryWebUtility.DrawRectOutline(cardRect, bCol, borderThick);
            }

            NovelNodeKind kind = node.dialogue.nodeKind?.Kind ?? NovelNodeKind.SubNode;
            TooltipHandler.TipRegion(cardRect, "RimNovel.Editor.Web.NodeCard.Tip".Translate(node.dialogue.defName ?? string.Empty, kind.ToString(), node.dialogue.options.Count.ToString()));

            GameFont? cardFont = z < 0.72f ? GameFont.Tiny : null;
            float innerW = cardRect.width - 16f * z;
            float innerX = cardRect.x + 8f * z;

            DrawNodeCardLabel(innerX, cardRect.y + 6f * z, innerW, 20f * z, node.dialogue.defName, cardFont);
            DrawNodeCardLabel(innerX, cardRect.y + 24f * z, innerW, 18f * z, "RimNovel.Editor.Web.CardRole", cardFont, kind.ToString());
            DrawNodeCardLabel(innerX, cardRect.y + 43f * z, innerW, 38f * z, GetFirstLinePreview(node), cardFont);

            if (linkingFromNodeGlobalIndex >= 0 && linkingFromNodeGlobalIndex != globalIdx)
            {
                if (AutoSizedWidgets.LocButton(new Vector2(connectBtn.x, connectBtn.y), "RimNovel.Editor.Web.LinkHere", out _, height: connectBtn.height, tipLocKey: "RimNovel.Editor.Web.LinkHere", minWidth: connectBtn.width, maxWidth: connectBtn.width, font: cardFont))
                {
                    NovelEditorNode src = GlobalNovelAuthoringStore.Nodes[linkingFromNodeGlobalIndex];
                    src.dialogue.options ??= new List<NovelDialogueOption>();
                    src.dialogue.options.Add(new NovelDialogueOption
                    {
                        textKey = "RimNovel.Editor.Web.NewOptionName".Translate((src.dialogue.options.Count + 1).ToString()),
                        action = new GoToNodeAction { nextDialogueDefName = node.dialogue.defName }
                    });
                }
            }
            else if (AutoSizedWidgets.LocButton(new Vector2(connectBtn.x, connectBtn.y), "RimNovel.Editor.Web.LinkOut", out _, height: connectBtn.height, tipLocKey: "RimNovel.Editor.Web.LinkOut", minWidth: connectBtn.width, maxWidth: connectBtn.width, font: cardFont))
            {
                selectedNodeIndex = storyNodeIndex;
                linkingFromNodeGlobalIndex = globalIdx;
            }

            List<GoToNodeAction> linkedActions = node.dialogue.options.Select(opt => opt?.action as GoToNodeAction).Where(a => a != null && !a.nextDialogueDefName.NullOrEmpty()).ToList();
            string unlinkLabel = linkedActions.Count > 0 ? $"{"RimNovel.Editor.Web.UnlinkCount".Translate(linkedActions.Count.ToString())} ▾" : "RimNovel.Editor.Web.UnlinkNone".Translate().ToString();
            if (AutoSizedWidgets.ButtonWithWidth(new Vector2(unlinkBtn.x, unlinkBtn.y), unlinkLabel, unlinkBtn.width, unlinkBtn.height, out _, tipText: "RimNovel.Editor.Web.Unlink.Tip", font: cardFont))
            {
                if (linkedActions.Count == 1) linkedActions[0].nextDialogueDefName = string.Empty;
                else if (linkedActions.Count > 1)
                    Find.WindowStack.Add(new FloatMenu(linkedActions.Select(act => new FloatMenuOption(act.nextDialogueDefName, () => act.nextDialogueDefName = string.Empty)).ToList()));
            }

            return false;
        }

        private static NovelEditorNode CreateStoryNode(string storyDefName, string defName, NovelNodeKind kind, List<NovelEditorNode> existingStoryNodes, float colStep = 275f)
        {
            var created = new NovelEditorNode
            {
                webPosition = new Vector2(
                    existingStoryNodes.Count == 0 ? 48f : existingStoryNodes.Max(n => n.webPosition.x) + colStep,
                    existingStoryNodes.Count == 0 ? 48f : existingStoryNodes.First().webPosition.y),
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

            int foundIdx = GetActiveStoryNodes().IndexOf(targetNode);
            selectedNodeIndex = foundIdx >= 0 ? foundIdx : 0;
            rightFormScroll = Vector2.zero;
            activeTab = NovelEditorTab.Dialogues;
        }
    }
}
