using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimNovelFramework
{
    // Dialogues tab (Core): constants, state, node list, node metadata inspector, quest entry gates, and layout helpers.
    public partial class Window_NovelEditor
    {
        private const float DialogueListRowHeight = 36f;
        private const float DialogueListRowStride = 40f;
        private const float DialogueRowStride = 30f;

        private const float CardPaddingTop = 6f;
        private const float CardPaddingBottom = 6f;
        private const float LineHeaderHeight = 22f;
        private const float AudioShakeBlockHeight = 44f;
        private const float OptionIconRowHeight = 34f;

        private enum EditorOptionActionKind { GoToNode, StartTopic, Back }
        private enum EditorLineConditionKind { None, AlignmentRange, AlignmentTier }

        private int draggingLineIndex = -1;
        private int draggingLineDropIndex = -1;
        private Vector2 draggingLinePointerOffset;

        private int draggingOptionIndex = -1;
        private int draggingOptionDropIndex = -1;
        private Vector2 draggingOptionPointerOffset;

        private readonly HashSet<int> expandedLineIndices = new HashSet<int>();
        private NovelEditorNode trackedLinesNode;

        // --- Node & Action/Condition Factories ---

        private static NovelNode CreateNodeKind(NovelNodeKind kind) => kind switch
        {
            NovelNodeKind.RootHub => new RootHub(),
            NovelNodeKind.CasualEntryNode => new CasualEntryNode(),
            NovelNodeKind.QuestEntryNode => new QuestEntryNode(),
            _ => new SubNode()
        };

        private static EditorOptionActionKind GetOptionActionKind(NovelOptionAction action) => action switch
        {
            StartTopicAction => EditorOptionActionKind.StartTopic,
            BackAction => EditorOptionActionKind.Back,
            _ => EditorOptionActionKind.GoToNode
        };

        private static void ApplyOptionActionKind(NovelDialogueOption opt, EditorOptionActionKind kind)
        {
            if (opt == null || GetOptionActionKind(opt.action) == kind) return;

            opt.action = kind switch
            {
                EditorOptionActionKind.StartTopic => new StartTopicAction
                {
                    topicCategory = opt.action is StartTopicAction prevTopic ? TopicCategoryHelper.Normalize(prevTopic.topicCategory) : string.Empty
                },
                EditorOptionActionKind.Back => new BackAction(),
                _ => new GoToNodeAction
                {
                    nextDialogueDefName = opt.action is GoToNodeAction prevGoTo ? (prevGoTo.nextDialogueDefName ?? string.Empty) : string.Empty
                }
            };

            if (kind == EditorOptionActionKind.Back)
            {
                opt.requiredDialogueFlag = opt.forbiddenDialogueFlag = opt.setDialogueFlag = opt.clearDialogueFlag = string.Empty;
                opt.incidentDefName = opt.questScriptDefName = string.Empty;
                opt.consumeCasualCooldown = false;
            }
        }

        private static EditorLineConditionKind GetLineConditionKind(NovelLineCondition condition) => condition switch
        {
            LineAlignmentRange => EditorLineConditionKind.AlignmentRange,
            LineAlignmentTier => EditorLineConditionKind.AlignmentTier,
            _ => EditorLineConditionKind.None
        };

        private static NovelLineCondition CreateLineCondition(EditorLineConditionKind kind, NovelLineCondition previous) => kind switch
        {
            EditorLineConditionKind.AlignmentRange => new LineAlignmentRange { range = previous is LineAlignmentRange prevRange ? prevRange.range : new FloatRange(-100f, 100f) },
            EditorLineConditionKind.AlignmentTier => new LineAlignmentTier { tier = previous is LineAlignmentTier prevTier ? prevTier.tier : default },
            _ => null
        };

        private static List<NovelDialogueLine> EnsureNodeLines(NovelEditorNode node)
        {
            node.dialogue ??= new NovelDialogueDef();
            node.dialogue.lines ??= new List<NovelDialogueLine>();
            for (int i = 0; i < node.dialogue.lines.Count; i++)
                node.dialogue.lines[i] ??= new NovelDialogueLine();
            return node.dialogue.lines;
        }

        private static string GetFirstLinePreview(NovelEditorNode node)
        {
            string text = node?.dialogue?.lines?.FirstOrDefault()?.textKey ?? string.Empty;
            return text.Length > 52 ? string.Concat(text.AsSpan(0, 52), "...") : text;
        }

        private static bool NodeLinesContain(NovelEditorNode node, string keyword)
        {
            if (node?.dialogue?.lines == null || keyword.NullOrEmpty()) return false;
            return node.dialogue.lines.Any(line => line != null && new[]
            {
                line.textKey, line.fixedName, line.voiceClipPath, line.portraitPath, line.lowAlignmentPortraitPath, line.highAlignmentPortraitPath
            }.Any(s => !s.NullOrEmpty() && s.Contains(keyword, StringComparison.OrdinalIgnoreCase)));
        }

        private static float GetLineCardHeight(NovelDialogueLine line, bool isExpanded)
        {
            var rows = new List<float> { LineHeaderHeight, UniformFieldHeight };
            if (isExpanded && line != null)
            {
                rows.AddRange(new[] { UniformFieldHeight, UniformFieldHeight, UniformFieldHeight, UniformFieldHeight });
                if (!line.hidePortrait) rows.AddRange(new[] { AudioShakeBlockHeight, PortraitRowBlockHeight, PortraitRowBlockHeight, PortraitRowBlockHeight });
            }
            return CardPaddingTop + MeasureStackHeight(rows, UniformCardRowGap) + CardPaddingBottom;
        }

        private static float GetOptionCardHeight(NovelDialogueOption opt)
        {
            bool isBack = GetOptionActionKind(opt?.action) == EditorOptionActionKind.Back;
            var rows = new List<float> { UniformFieldHeight, UniformFieldHeight, isBack ? OptionIconRowHeight : UniformFieldHeight };
            if (!isBack) rows.AddRange(new[] { UniformFieldHeight, AudioShakeBlockHeight, AudioShakeBlockHeight, OptionIconRowHeight, UniformFieldHeight });
            return CardPaddingTop + MeasureStackHeight(rows, UniformCardRowGap) + CardPaddingBottom;
        }

        // --- Tab & Left/Right Panels ---

        private void DrawDialoguesTab(Rect rect)
        {
            List<NovelEditorNode> allStoryNodes = GetActiveStoryNodes();
            Rect leftRect = new Rect(rect.x, rect.y, 290f, rect.height);
            Rect rightRect = new Rect(rect.x + 302f, rect.y, rect.width - 302f, rect.height);

            Widgets.DrawBoxSolidWithOutline(leftRect, PanelBgColor, PanelBorderColor, 1);
            Widgets.DrawBoxSolidWithOutline(rightRect, PanelBgColor, PanelBorderColor, 1);

            List<NovelEditorNode> filteredNodes = DrawDialogueNodeListPanel(leftRect, allStoryNodes, GetFilteredDialogueNodes());
            if (filteredNodes.Count == 0)
            {
                AutoSizedWidgets.LocLabel(new Vector2(rightRect.x + 20f, rightRect.y + 20f), "RimNovel.Editor.Dialogue.NoMatchingNodes", height: 36f, tipLocKey: "RimNovel.Editor.Dialogue.NoMatchingNodes", maxWidth: rightRect.width - 40f, args: [activeStoryDefName ?? string.Empty]);
                return;
            }

            DrawDialogueNodeInspectorPanel(rightRect, filteredNodes);
        }

        private void ClearDialogueDragState() =>
            draggingOptionIndex = draggingOptionDropIndex = draggingLineIndex = draggingLineDropIndex = -1;

        private List<NovelEditorNode> DrawDialogueNodeListPanel(Rect leftRect, List<NovelEditorNode> allStoryNodes, List<NovelEditorNode> filteredNodes)
        {
            float innerW = Mathf.Max(0f, leftRect.width - 20f);
            float curY = leftRect.y + 8f;
            AutoSizedWidgets.LocLabel(new Vector2(leftRect.x + 10f, curY), "RimNovel.Editor.Dialogue.ActiveStory", height: 22f, tipLocKey: "RimNovel.Editor.Dialogue.ActiveStory", maxWidth: innerW, args: [activeStoryDefName ?? string.Empty]);
            curY += 24f;

            NovelNodeKind defaultNewKind = dialogueNodeKindFilter ?? (allStoryNodes.Count == 0 ? NovelNodeKind.RootHub : NovelNodeKind.SubNode);
            if (AutoSizedWidgets.LocButton(new Vector2(leftRect.x + 10f, curY), "RimNovel.Editor.Dialogue.NewNode", out _, height: UniformFieldHeight, tipLocKey: "RimNovel.Editor.Dialogue.NewNode", minWidth: innerW, maxWidth: innerW, args: [activeStoryDefName ?? string.Empty, defaultNewKind.ToString()]))
            {
                NovelEditorNode created = CreateStoryNode(activeStoryDefName, $"{(activeStoryDefName.NullOrEmpty() ? "Story" : activeStoryDefName)}_Dialogue_{allStoryNodes.Count + 1}", defaultNewKind, allStoryNodes, colStep: 278f);
                filteredNodes = GetFilteredDialogueNodes();
                selectedNodeIndex = Mathf.Max(0, filteredNodes.IndexOf(created));
                ClearDialogueDragState();
                expandedLineIndices.Clear();
            }
            curY += DialogueRowStride;

            var nodeKindMenu = new List<FloatMenuOption> { new FloatMenuOption("RimNovel.Editor.Dialogue.NodeKindAllTypes".Translate(), () => { dialogueNodeKindFilter = null; selectedNodeIndex = 0; }) };
            foreach (NovelNodeKind kindVal in Enum.GetValues<NovelNodeKind>())
                nodeKindMenu.Add(new FloatMenuOption(kindVal.ToString(), () => { dialogueNodeKindFilter = kindVal; selectedNodeIndex = 0; }));

            AutoSizedWidgets.LocDropdownButton(
                new Vector2(leftRect.x + 10f, curY), "RimNovel.Editor.Dialogue.KindFilter", nodeKindMenu,
                height: UniformFieldHeight, tipLocKey: "RimNovel.Editor.Dialogue.KindFilter", minWidth: innerW, maxWidth: innerW,
                args: [dialogueNodeKindFilter.HasValue ? dialogueNodeKindFilter.Value.ToString() : "RimNovel.Editor.Dialogue.NodeKindAllTypes".Translate().ToString()]);
            curY += DialogueRowStride;

            bool hasSearchQuery = !dialogueSearchQuery.NullOrEmpty();
            float searchMaxX = leftRect.xMax - 10f;
            Rect clearRect = default;
            if (hasSearchQuery && AutoSizedWidgets.LocButtonRight(leftRect.xMax - 10f, curY, "RimNovel.Editor.Common.Clear", out clearRect, height: UniformFieldHeight, tipLocKey: "RimNovel.Editor.Dialogue.ClearSearch"))
            {
                dialogueSearchQuery = string.Empty;
                selectedNodeIndex = 0;
            }
            else if (hasSearchQuery)
            {
                searchMaxX = clearRect.x - 6f;
            }

            Rect searchRect = new Rect(leftRect.x + 10f, curY, Mathf.Max(0f, searchMaxX - (leftRect.x + 10f)), UniformFieldHeight);
            string updatedSearch = Widgets.TextField(searchRect, dialogueSearchQuery ?? string.Empty);
            ApplyOptionalTip(searchRect, "RimNovel.Editor.Dialogue.Search");
            if (updatedSearch != dialogueSearchQuery) { dialogueSearchQuery = updatedSearch; selectedNodeIndex = 0; }
            curY += DialogueRowStride + 2f;

            filteredNodes = GetFilteredDialogueNodes();
            Rect listOut = new Rect(leftRect.x + 8f, curY, leftRect.width - 16f, Mathf.Max(40f, leftRect.yMax - curY - 8f));
            Rect listView = new Rect(0f, 0f, listOut.width - 18f, Mathf.Max(listOut.height, filteredNodes.Count * DialogueListRowStride));
            Widgets.BeginScrollView(listOut, ref leftListScroll, listView);
            for (int i = 0; i < filteredNodes.Count; i++)
            {
                NovelDialogueDef dlg = filteredNodes[i].dialogue;
                Rect row = new Rect(0f, i * DialogueListRowStride, listView.width, DialogueListRowHeight);
                if (i == selectedNodeIndex) Widgets.DrawBoxSolid(row, SelectedListItemBgColor);
                NovelNodeKind k = dlg.nodeKind?.Kind ?? NovelNodeKind.SubNode;
                if (Widgets.ButtonText(row, $"{dlg.defName}\n[{k}]", drawBackground: false)) { selectedNodeIndex = i; ClearDialogueDragState(); }
                ApplyOptionalTip(row, "RimNovel.Editor.Dialogue.NodeItem");
            }
            Widgets.EndScrollView();
            return filteredNodes;
        }

        // --- Node Inspector & Quest Gate ---

        private float MeasureInspectorContentHeight(NovelDialogueDef dlg, NovelEditorNode node)
        {
            float kindBlockHeight = dlg.nodeKind switch
            {
                QuestEntryNode qMeasure => DialogueRowStride * 3f + MeasureQuestEntryGateBoxHeight(qMeasure),
                CasualEntryNode => DialogueRowStride * 3f,
                _ => DialogueRowStride
            };

            return DialogueRowStride + MeasureLabeledFieldHeight() + kindBlockHeight + MeasureDialogueLinesSectionHeight(node) +
                   (UniformControlHeight + UniformSectionGap) + MeasureStackHeight(dlg.options.Select(GetOptionCardHeight), UniformSectionGap) + CardPaddingBottom + 2f;
        }

        private void DrawDialogueNodeInspectorPanel(Rect rightRect, List<NovelEditorNode> filteredNodes)
        {
            selectedNodeIndex = Mathf.Clamp(selectedNodeIndex, 0, filteredNodes.Count - 1);
            NovelEditorNode node = filteredNodes[selectedNodeIndex];
            NovelDialogueDef dlg = node.dialogue ??= new NovelDialogueDef();
            dlg.nodeKind ??= new SubNode();
            dlg.options ??= new List<NovelDialogueOption>();
            List<NovelDialogueLine> lines = EnsureNodeLines(node);

            if (!ReferenceEquals(trackedLinesNode, node))
            {
                trackedLinesNode = node;
                expandedLineIndices.Clear();
                ClearDialogueDragState();
            }

            if (draggingOptionIndex >= dlg.options.Count) draggingOptionIndex = draggingOptionDropIndex = -1;
            if (draggingLineIndex >= lines.Count) draggingLineIndex = draggingLineDropIndex = -1;

            Rect formOut = new Rect(rightRect.x + 14f, rightRect.y + 12f, rightRect.width - 28f, rightRect.height - 24f);
            Rect formView = new Rect(0f, 0f, formOut.width - 18f, Mathf.Max(formOut.height, MeasureInspectorContentHeight(dlg, node)));
            Widgets.BeginScrollView(formOut, ref rightFormScroll, formView);

            var flow = new VerticalFlow(0f, formView.width, startY: 0f, defaultSpacing: 0f);
            if (!DrawInspectorHeaderRow(ref flow, formView.width, node, filteredNodes)) { Widgets.EndScrollView(); return; }

            flow.CurrentY = DrawLabeledField(0f, formView.width, flow.CurrentY, "RimNovel.Editor.Dialogue.DefName", "RimNovel.Editor.Dialogue.DefName", ref dlg.defName);
            if (dlg.label.NullOrEmpty()) dlg.label = dlg.defName;

            flow.CurrentY = DrawNodeKindBlock(formView.width, flow.CurrentY, dlg, dlg.storyDefName.NullOrEmpty() ? (activeStoryDefName ?? string.Empty) : dlg.storyDefName);
            flow.CurrentY = DrawDialogueLinesSection(formView.width, flow.CurrentY, lines, GlobalNovelAuthoringStore.StoryDefs.FirstOrDefault(s => s?.defName == activeStoryDefName));

            Rect optActionRow = flow.Next(UniformControlHeight + UniformSectionGap);
            if (AutoSizedWidgets.LocButton(new Vector2(0f, optActionRow.y), "RimNovel.Editor.Dialogue.AddOption", out _, height: UniformControlHeight, tipLocKey: "RimNovel.Editor.Dialogue.AddOption"))
            {
                dlg.options.Add(new NovelDialogueOption { textKey = "RimNovel.Editor.Dialogue.DefaultOptionText".Translate(), action = new GoToNodeAction() });
            }

            DrawNodeOptionsList(formView.width, flow.CurrentY, dlg);
            Widgets.EndScrollView();
        }

        private bool DrawInspectorHeaderRow(ref VerticalFlow flow, float formWidth, NovelEditorNode node, List<NovelEditorNode> filteredNodes)
        {
            Rect storyRow = flow.Next(DialogueRowStride);
            if (AutoSizedWidgets.LocButtonRight(formWidth, storyRow.y, "RimNovel.Editor.Dialogue.DeleteNode", out Rect delNodeRect, height: UniformFieldHeight, tipLocKey: "RimNovel.Editor.Dialogue.DeleteNode"))
            {
                GlobalNovelAuthoringStore.Nodes.Remove(node);
                selectedNodeIndex = Mathf.Clamp(selectedNodeIndex, 0, Math.Max(0, filteredNodes.Count - 2));
                ClearDialogueDragState();
                expandedLineIndices.Clear();
                GlobalNovelAuthoringStore.SaveToDisk();
                return false;
            }

            if (AutoSizedWidgets.LocButtonRight(delNodeRect.x - 8f, storyRow.y, "RimNovel.Editor.Dialogue.ChangeDefInWeb", out Rect changeStoryRect, height: UniformFieldHeight, tipLocKey: "RimNovel.Editor.Dialogue.ChangeDefInWeb"))
                activeTab = NovelEditorTab.StoryWeb;

            float maxW = Mathf.Max(0f, changeStoryRect.x - 10f);
            AutoSizedWidgets.LocLabel(new Vector2(storyRow.x, storyRow.y + 2f), "RimNovel.Editor.Dialogue.LockedStory", height: 22f, tipLocKey: "RimNovel.Editor.Dialogue.LockedStory", maxWidth: maxW, args: [activeStoryDefName ?? string.Empty]);
            return true;
        }

        private float DrawNodeKindBlock(float formWidth, float kindRowY, NovelDialogueDef dlg, string nodeStoryDef)
        {
            NovelNodeKind currentNodeKind = dlg.nodeKind.Kind;
            Rect nodeKindBtnRect = AutoSizedWidgets.LocDropdownButton(
                new Vector2(0f, kindRowY), "RimNovel.Editor.Dialogue.NodeKindValue",
                Enum.GetValues<NovelNodeKind>().Select(val => new FloatMenuOption("RimNovel.Editor.Dialogue.NodeKindValue".Translate(val.ToString()), () =>
                {
                    if (dlg.nodeKind.Kind != val) dlg.nodeKind = CreateNodeKind(val);
                })),
                height: UniformFieldHeight, tipLocKey: "RimNovel.Editor.Dialogue.NodeKind", args: [currentNodeKind.ToString()]);

            if (dlg.nodeKind is CasualEntryNode casualNodeKind)
            {
                List<string> knownTopics = CollectKnownTopicCategories(nodeStoryDef);
                Rect topicMenuRect = AutoSizedWidgets.LocDropdownButtonRight(
                    formWidth, kindRowY, "RimNovel.Editor.Dialogue.TopicsMenu",
                    knownTopics.Count == 0
                        ? new[] { new FloatMenuOption("RimNovel.Editor.Dialogue.NoExistingTopics".Translate(), null) }
                        : knownTopics.Select(topic => new FloatMenuOption(topic, () => casualNodeKind.topicCategory = topic)),
                    height: UniformFieldHeight, tipLocKey: "RimNovel.Editor.Dialogue.TopicsMenu");

                Rect topicLbl = AutoSizedWidgets.LocLabel(new Vector2(nodeKindBtnRect.xMax + 10f, kindRowY + 2f), "RimNovel.Editor.Dialogue.Topic", height: 22f, tipLocKey: "RimNovel.Editor.Dialogue.Topic", isInlineLabel: true);
                float topicInputX = topicLbl.xMax + 4f;
                Rect topicInputRect = new Rect(topicInputX, kindRowY, Mathf.Max(0f, topicMenuRect.x - 6f - topicInputX), UniformFieldHeight);
                casualNodeKind.topicCategory = Widgets.TextField(topicInputRect, casualNodeKind.topicCategory ?? string.Empty);
                TooltipHandler.TipRegion(topicInputRect, "RimNovel.Editor.Dialogue.Topic".Translate());

                float cy = kindRowY + DialogueRowStride;
                Rect rangeRect = new Rect(0f, cy, formWidth, UniformFieldHeight);
                casualNodeKind.alignmentRange = DrawFloatRangeRow(0f, cy, 0f, "RimNovel.Editor.Dialogue.EntryRange", casualNodeKind.alignmentRange);
                ApplyOptionalTip(rangeRect, "RimNovel.Editor.Dialogue.EntryRange");
                cy += DialogueRowStride;

                DrawEntryFlagRow(formWidth, cy, ref casualNodeKind.requiredDialogueFlag, ref casualNodeKind.forbiddenDialogueFlag);
                return cy + DialogueRowStride;
            }

            if (dlg.nodeKind is QuestEntryNode questNodeKind)
            {
                float cy = kindRowY + DialogueRowStride;
                Rect rangeRect = new Rect(0f, cy, formWidth, UniformFieldHeight);
                questNodeKind.alignmentRange = DrawFloatRangeRow(0f, cy, 0f, "RimNovel.Editor.Dialogue.EntryRange", questNodeKind.alignmentRange);
                ApplyOptionalTip(rangeRect, "RimNovel.Editor.Dialogue.EntryRange");
                cy += DialogueRowStride;

                DrawEntryFlagRow(formWidth, cy, ref questNodeKind.requiredDialogueFlag, ref questNodeKind.forbiddenDialogueFlag);
                return DrawQuestEntryGateBox(formWidth, cy + DialogueRowStride, questNodeKind);
            }

            return kindRowY + DialogueRowStride;
        }

        private float DrawQuestEntryGateBox(float formWidth, float y, QuestEntryNode entryCfg)
        {
            entryCfg.prerequisiteSucceedQuests ??= new List<QuestScriptDef>();
            entryCfg.prerequisiteFailQuests ??= new List<QuestScriptDef>();
            entryCfg.blockIfActiveQuests ??= new List<QuestScriptDef>();

            Rect gateBox = new Rect(0f, y, formWidth, MeasureQuestEntryGateBoxHeight(entryCfg));
            Widgets.DrawBoxSolidWithOutline(gateBox, new Color(0.11f, 0.15f, 0.20f, 0.92f), new Color(0.32f, 0.52f, 0.72f), 1);

            float gx = gateBox.x + 10f;
            float gw = Mathf.Max(0f, gateBox.width - 20f);
            var gateFlow = new VerticalFlow(gx, gw, gateBox.y + 8f, defaultSpacing: 0f);
            float sharedPrereqLabelW = Mathf.Max(
                Mathf.Min(gw * 0.55f, AutoSizedWidgets.MeasureLocWidth("RimNovel.Editor.Dialogue.PrereqSucceedQuests", isInlineLabel: true)),
                Mathf.Min(gw * 0.55f, AutoSizedWidgets.MeasureLocWidth("RimNovel.Editor.Dialogue.PrereqFailQuests", isInlineLabel: true)));

            gateFlow.CurrentY = DrawQuestDefListSection(gx, gw, gateFlow.CurrentY, "RimNovel.Editor.Dialogue.PrereqSucceedQuests", DarkNestedRowBgColor, prereqSucceedQuestBuf, v => prereqSucceedQuestBuf = v, entryCfg.prerequisiteSucceedQuests, sharedPrereqLabelW, 8f, entryCfg.prerequisiteSucceedQuestsLogic, val => entryCfg.prerequisiteSucceedQuestsLogic = val);
            gateFlow.CurrentY = DrawQuestDefListSection(gx, gw, gateFlow.CurrentY, "RimNovel.Editor.Dialogue.PrereqFailQuests", DarkNestedRowBgColor, prereqFailQuestBuf, v => prereqFailQuestBuf = v, entryCfg.prerequisiteFailQuests, sharedPrereqLabelW, 8f, entryCfg.prerequisiteFailQuestsLogic, val => entryCfg.prerequisiteFailQuestsLogic = val);
            gateFlow.CurrentY = DrawQuestDefListSection(gx, gw, gateFlow.CurrentY, "RimNovel.Editor.Dialogue.CandidateQuests", DarkNestedRowBgColor, blockQuestBuf, v => blockQuestBuf = v, entryCfg.blockIfActiveQuests);
            DrawQuestGateTimingAndRegrantRows(gx, gateFlow.CurrentY, entryCfg);

            return gateBox.yMax + UniformSectionGap + 2f;
        }

        private static void DrawQuestGateTimingAndRegrantRows(float gx, float y, QuestEntryNode entryCfg)
        {
            const float daysFieldW = 70f;
            Rect startDaysLbl = AutoSizedWidgets.LocLabel(new Vector2(gx, y + 3f), "RimNovel.Editor.Dialogue.MinDaysSinceStart", height: 20f, tipLocKey: "RimNovel.Editor.Dialogue.MinDaysSinceStart", isInlineLabel: true);
            float startFieldX = startDaysLbl.xMax + 4f;
            entryCfg.conditionMinDaysSinceStart = DrawClampedFloatField(new Rect(startFieldX, y, daysFieldW, UniformFieldHeight), entryCfg.conditionMinDaysSinceStart, "RimNovel.Editor.Dialogue.MinDaysSinceStart", 0f);

            float endX = startFieldX + daysFieldW + 16f;
            Rect endDaysLbl = AutoSizedWidgets.LocLabel(new Vector2(endX, y + 3f), "RimNovel.Editor.Dialogue.MinDaysSinceQuestEnd", height: 20f, tipLocKey: "RimNovel.Editor.Dialogue.MinDaysSinceQuestEnd", isInlineLabel: true);
            entryCfg.conditionMinDaysSincePreQuestsEnd = DrawClampedFloatField(new Rect(endDaysLbl.xMax + 4f, y, daysFieldW, UniformFieldHeight), entryCfg.conditionMinDaysSincePreQuestsEnd, "RimNovel.Editor.Dialogue.MinDaysSinceQuestEnd", 0f);
            y += DialogueRowStride;

            float unifiedGrantChkW = Mathf.Max(AutoSizedWidgets.MeasureLocCheckboxWidth("RimNovel.Editor.Dialogue.GrantAgainOnFailure"), AutoSizedWidgets.MeasureLocCheckboxWidth("RimNovel.Editor.Dialogue.GrantAgainOnSuccess"));
            float inputStartX = gx + unifiedGrantChkW + 12f;

            AutoSizedWidgets.LocCheckbox(new Vector2(gx, y), "RimNovel.Editor.Dialogue.GrantAgainOnFailure", ref entryCfg.grantAgainIfActiveQuestsOnFailure, height: UniformFieldHeight, tipLocKey: "RimNovel.Editor.Dialogue.GrantAgainOnFailure", maxWidth: unifiedGrantChkW);
            if (entryCfg.grantAgainIfActiveQuestsOnFailure)
                entryCfg.daysUntilGrantAgainOnFailure = DrawFloatRangeRow(inputStartX, y, 0f, "RimNovel.Editor.Dialogue.DaysUntilGrantAgain", entryCfg.daysUntilGrantAgainOnFailure);
            y += DialogueRowStride;

            AutoSizedWidgets.LocCheckbox(new Vector2(gx, y), "RimNovel.Editor.Dialogue.GrantAgainOnSuccess", ref entryCfg.grantAgainIfActiveQuestsOnSuccess, height: UniformFieldHeight, tipLocKey: "RimNovel.Editor.Dialogue.GrantAgainOnSuccess", maxWidth: unifiedGrantChkW);
            if (entryCfg.grantAgainIfActiveQuestsOnSuccess)
                entryCfg.daysUntilGrantAgainOnSuccess = DrawFloatRangeRow(inputStartX, y, 0f, "RimNovel.Editor.Dialogue.DaysUntilGrantAgain", entryCfg.daysUntilGrantAgainOnSuccess);
        }

        private static float DrawQuestDefListSection(
            float gx, float gw, float gy, string tipKey, Color rowColor,
            string buffer, Action<string> setBuffer, List<QuestScriptDef> items,
            float? logicLabelWidth = null, float logicGap = 0f,
            QuestEntryNodePrerequisiteLogic logicValue = QuestEntryNodePrerequisiteLogic.And,
            Action<QuestEntryNodePrerequisiteLogic> setLogicValue = null)
        {
            var flow = new VerticalFlow(gx, gw, gy, defaultSpacing: 0f);
            if (logicLabelWidth.HasValue)
            {
                Rect titleRow = flow.Next(DialogueRowStride);
                AutoSizedWidgets.LocLabel(new Vector2(gx, titleRow.y + 3f), tipKey, height: 20f, tipLocKey: tipKey, maxWidth: logicLabelWidth.Value);
                AutoSizedWidgets.LocDropdownButton(
                    new Vector2(gx + logicLabelWidth.Value + logicGap, titleRow.y),
                    logicValue == QuestEntryNodePrerequisiteLogic.Or ? "RimNovel.Editor.Dialogue.LogicOr" : "RimNovel.Editor.Dialogue.LogicAnd",
                    new[]
                    {
                        new FloatMenuOption("RimNovel.Editor.Dialogue.LogicAnd".Translate(), () => setLogicValue?.Invoke(QuestEntryNodePrerequisiteLogic.And)),
                        new FloatMenuOption("RimNovel.Editor.Dialogue.LogicOr".Translate(), () => setLogicValue?.Invoke(QuestEntryNodePrerequisiteLogic.Or))
                    },
                    height: UniformFieldHeight, tipLocKey: "RimNovel.Editor.Dialogue.PrereqLogic", maxWidth: Mathf.Max(0f, gw - logicLabelWidth.Value - logicGap));
            }
            else
            {
                Rect titleSlot = flow.Next(24f);
                AutoSizedWidgets.LocLabel(new Vector2(gx, titleSlot.y), tipKey, height: titleSlot.height, tipLocKey: tipKey, maxWidth: gw);
            }

            string currentBuffer = buffer ?? string.Empty;
            Rect inputRow = flow.Next(DialogueRowStride);
            if (AutoSizedWidgets.LocButtonRight(gx + gw, inputRow.y, "RimNovel.Editor.Common.Add", out Rect addBtnRect, height: UniformFieldHeight, tipLocKey: tipKey))
            {
                QuestScriptDef qDef = DefDatabase<QuestScriptDef>.GetNamedSilentFail(currentBuffer.Trim());
                if (qDef != null && !items.Contains(qDef))
                {
                    items.Add(qDef);
                    setBuffer?.Invoke(string.Empty);
                    GUIUtility.keyboardControl = 0;
                }
            }

            List<FloatMenuOption> questMenu = DefDatabase<QuestScriptDef>.AllDefsListForReading
                .Where(d => d != null && !d.defName.NullOrEmpty()).OrderBy(d => d.defName)
                .Select(def => new FloatMenuOption(def.label.NullOrEmpty() ? def.defName : $"{def.defName} ({def.label})", () =>
                {
                    setBuffer?.Invoke(def.defName);
                    GUIUtility.keyboardControl = 0;
                    GUI.changed = true;
                })).ToList();

            Rect pickBtnRect = AutoSizedWidgets.LocDropdownButtonRight(addBtnRect.x - 6f, inputRow.y, currentBuffer.NullOrEmpty() ? "RimNovel.Editor.Common.SelectQuest" : currentBuffer, questMenu, height: UniformFieldHeight, tipLocKey: "RimNovel.Editor.Common.SelectQuest");
            string editedBuffer = Widgets.TextField(new Rect(gx, inputRow.y, Mathf.Max(0f, pickBtnRect.x - 6f - gx), UniformFieldHeight), currentBuffer);
            if (editedBuffer != currentBuffer) setBuffer?.Invoke(editedBuffer);

            for (int i = items.Count - 1; i >= 0; i--)
            {
                Rect itemSlot = flow.Next(DialogueRowStride);
                Rect rowRect = new Rect(gx, itemSlot.y, gw, UniformFieldHeight);
                Widgets.DrawBoxSolid(rowRect, rowColor);
                if (AutoSizedWidgets.LocButtonRight(rowRect.xMax - 4f, rowRect.y + 1f, "RimNovel.Editor.Common.Remove", out Rect rmBtnRect, height: UniformFieldHeight - 2f, tipLocKey: "RimNovel.Editor.Dialogue.RemoveQuest"))
                    items.RemoveAt(i);
                AutoSizedWidgets.LabelWithWidth(new Vector2(rowRect.x + 8f, rowRect.y + 3f), items[i]?.defName ?? string.Empty, Mathf.Max(0f, rmBtnRect.x - 4f - (rowRect.x + 8f)), height: 20f);
            }

            return flow.CurrentY;
        }

        // --- Measurement & Field Helpers ---

        private static float MeasureQuestDefListSectionHeight(int itemCount, bool hasLogicRow = false) =>
            (hasLogicRow ? DialogueRowStride : 24f) + DialogueRowStride + Mathf.Max(0, itemCount) * DialogueRowStride;

        private static float MeasureQuestEntryGateBoxHeight(QuestEntryNode q) => q == null ? 0f : 8f +
            MeasureQuestDefListSectionHeight(q.prerequisiteSucceedQuests?.Count ?? 0, hasLogicRow: true) +
            MeasureQuestDefListSectionHeight(q.prerequisiteFailQuests?.Count ?? 0, hasLogicRow: true) +
            MeasureQuestDefListSectionHeight(q.blockIfActiveQuests?.Count ?? 0, hasLogicRow: false) +
            DialogueRowStride * 3f;

        private float MeasureDialogueLinesSectionHeight(NovelEditorNode node)
        {
            List<NovelDialogueLine> lines = EnsureNodeLines(node);
            return DialogueRowStride + UniformSectionGap * 2f + MeasureStackHeight(lines.Select((line, idx) => GetLineCardHeight(line, expandedLineIndices.Contains(idx))), UniformSectionGap);
        }

        private static FloatRange DrawFloatRangeRow(float x, float y, float labelWidth, string labelText, FloatRange range, float minLabelWidth = AutoSizedWidgets.DefaultMinWidth)
        {
            float minVal = Mathf.Clamp(range.min, -100f, 100f);
            float maxVal = Mathf.Clamp(range.max, minVal, 100f);

            float minX = x;
            if (!labelText.NullOrEmpty())
                minX = AutoSizedWidgets.LocLabel(new Vector2(x, y + 3f), labelText, height: 20f, isInlineLabel: true, minWidth: minLabelWidth).xMax + 4f;
            else if (labelWidth > 0f)
                minX = x + labelWidth + 4f;

            const float fieldW = 58f, tildeW = 16f;
            minVal = DrawClampedFloatField(new Rect(minX, y, fieldW, UniformFieldHeight), minVal, "RimNovel.Editor.Common.RangeMin", -100f, maxVal);
            AutoSizedWidgets.LabelWithWidth(new Vector2(minX + fieldW + 2f, y + 3f), "~", tildeW, height: 20f);
            maxVal = DrawClampedFloatField(new Rect(minX + fieldW + tildeW, y, fieldW, UniformFieldHeight), maxVal, "RimNovel.Editor.Common.RangeMax", minVal, 100f);
            return new FloatRange(minVal, maxVal);
        }

        private static void DrawEntryFlagRow(float width, float y, ref string requiredFlag, ref string forbiddenFlag)
        {
            float halfW = (width - 12f) * 0.5f;
            Rect reqLbl = AutoSizedWidgets.LocLabel(new Vector2(0f, y + 3f), "RimNovel.Editor.Dialogue.EntryReqFlag", height: 20f, tipLocKey: "RimNovel.Editor.Dialogue.EntryReqFlag", isInlineLabel: true);
            Rect reqFlagRect = new Rect(reqLbl.xMax + 4f, y, Mathf.Max(0f, halfW - (reqLbl.xMax + 4f)), UniformFieldHeight);
            requiredFlag = Widgets.TextField(reqFlagRect, requiredFlag ?? string.Empty);
            TooltipHandler.TipRegion(reqFlagRect, "RimNovel.Editor.Dialogue.EntryReqFlag".Translate());

            float rightColX = halfW + 12f;
            Rect forbLbl = AutoSizedWidgets.LocLabel(new Vector2(rightColX, y + 3f), "RimNovel.Editor.Dialogue.EntryForbiddenFlag", height: 20f, tipLocKey: "RimNovel.Editor.Dialogue.EntryForbiddenFlag", isInlineLabel: true);
            Rect forbFlagRect = new Rect(forbLbl.xMax + 4f, y, Mathf.Max(0f, width - (forbLbl.xMax + 4f)), UniformFieldHeight);
            forbiddenFlag = Widgets.TextField(forbFlagRect, forbiddenFlag ?? string.Empty);
            TooltipHandler.TipRegion(forbFlagRect, "RimNovel.Editor.Dialogue.EntryForbiddenFlag".Translate());
        }

        private static void AddNormalizedTopic(ISet<string> target, string rawTopic)
        {
            string normalized = TopicCategoryHelper.Normalize(rawTopic);
            if (!string.IsNullOrEmpty(normalized)) target.Add(normalized);
        }

        // Collects normalized topic categories across authoring nodes and compiled runtime defs.
        private static List<string> CollectKnownTopicCategories(string storyDefName)
        {
            var topics = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool filterByStory = !storyDefName.NullOrEmpty();

            foreach (NovelDialogueDef dlg in GlobalNovelAuthoringStore.Nodes.Select(n => n?.dialogue).Concat(DefDatabase<NovelDialogueDef>.AllDefsListForReading))
            {
                if (dlg == null) continue;
                if (filterByStory && !string.Equals(dlg.storyDefName?.Trim(), storyDefName.Trim(), StringComparison.OrdinalIgnoreCase)) continue;

                if (dlg.nodeKind is CasualEntryNode casual) AddNormalizedTopic(topics, casual.topicCategory);
                foreach (NovelDialogueOption opt in dlg.options ?? Enumerable.Empty<NovelDialogueOption>())
                    if (opt?.action is StartTopicAction st) AddNormalizedTopic(topics, st.topicCategory);
            }

            return topics.OrderBy(t => t, StringComparer.OrdinalIgnoreCase).ToList();
        }
    }
}
