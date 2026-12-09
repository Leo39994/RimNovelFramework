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
        private const float UniformDialogueListRowHeight = 36f;
        private const float UniformDialogueListRowStride = 40f;
        private const float UniformDialogueFieldHeight = 26f;
        private const float UniformDialogueRowStride = 30f;
        private const float UniformDialogueSectionGap = 6f;

        private const float CardPaddingTop = 6f;
        private const float CardPaddingBottom = 6f;
        private const float CardRowGap = 4f;
        private const float LineHeaderHeight = 22f;
        private const float AudioShakeBlockHeight = 44f;
        private const float PortraitRowBlockHeight = 54f;
        private const float OptionIconRowHeight = 34f;
        private const int OptionCommonRowCount = 3;
        private const int OptionNonBackExtraRowCount = 5;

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

        private static NovelOptionAction CreateOptionAction(EditorOptionActionKind kind, NovelOptionAction previous) => kind switch
        {
            EditorOptionActionKind.StartTopic => new StartTopicAction
            {
                topicCategory = previous is StartTopicAction prevTopic ? TopicCategoryHelper.Normalize(prevTopic.topicCategory) : string.Empty
            },
            EditorOptionActionKind.Back => new BackAction(),
            _ => new GoToNodeAction
            {
                nextDialogueDefName = previous is GoToNodeAction prevGoTo ? (prevGoTo.nextDialogueDefName ?? string.Empty) : string.Empty
            }
        };

        private static void ApplyOptionActionKind(NovelDialogueOption opt, EditorOptionActionKind kind)
        {
            if (opt == null || GetOptionActionKind(opt.action) == kind) return;

            opt.action = CreateOptionAction(kind, opt.action);
            // Back options return immediately and should not carry forward quest/incident/flag side effects.
            if (kind == EditorOptionActionKind.Back)
            {
                opt.requiredDialogueFlag = string.Empty;
                opt.forbiddenDialogueFlag = string.Empty;
                opt.setDialogueFlag = string.Empty;
                opt.clearDialogueFlag = string.Empty;
                opt.incidentDefName = string.Empty;
                opt.questScriptDefName = string.Empty;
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
            EditorLineConditionKind.AlignmentRange => new LineAlignmentRange
            {
                range = previous is LineAlignmentRange prevRange ? prevRange.range : new FloatRange(-100f, 100f)
            },
            EditorLineConditionKind.AlignmentTier => new LineAlignmentTier
            {
                tier = previous is LineAlignmentTier prevTier ? prevTier.tier : default
            },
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
            if (node?.dialogue?.lines == null || node.dialogue.lines.Count == 0) return string.Empty;
            string text = node.dialogue.lines[0]?.textKey ?? string.Empty;
            return text.Length > 52 ? text.Substring(0, 52) + "..." : text;
        }

        private static bool NodeLinesContain(NovelEditorNode node, string keyword)
        {
            if (node?.dialogue?.lines == null || keyword.NullOrEmpty()) return false;
            return node.dialogue.lines.Any(line =>
                line != null &&
                ((!line.textKey.NullOrEmpty() && line.textKey.Contains(keyword, StringComparison.OrdinalIgnoreCase)) ||
                 (!line.fixedName.NullOrEmpty() && line.fixedName.Contains(keyword, StringComparison.OrdinalIgnoreCase)) ||
                 (!line.voiceClipPath.NullOrEmpty() && line.voiceClipPath.Contains(keyword, StringComparison.OrdinalIgnoreCase)) ||
                 (!line.portraitPath.NullOrEmpty() && line.portraitPath.Contains(keyword, StringComparison.OrdinalIgnoreCase)) ||
                 (!line.lowAlignmentPortraitPath.NullOrEmpty() && line.lowAlignmentPortraitPath.Contains(keyword, StringComparison.OrdinalIgnoreCase)) ||
                 (!line.highAlignmentPortraitPath.NullOrEmpty() && line.highAlignmentPortraitPath.Contains(keyword, StringComparison.OrdinalIgnoreCase))));
        }

        private static float SumItemsWithSpacing(IEnumerable<float> heights, float spacing)
        {
            if (heights == null) return 0f;
            float total = 0f;
            int count = 0;
            foreach (float h in heights)
            {
                if (h <= 0f) continue;
                if (count > 0) total += spacing;
                total += h;
                count++;
            }
            return total;
        }

        private static float GetOptionCardHeight(NovelDialogueOption opt)
        {
            bool isBackAction = GetOptionActionKind(opt?.action) == EditorOptionActionKind.Back;
            var rows = new List<float>
            {
                UniformDialogueFieldHeight,
                UniformDialogueFieldHeight,
                isBackAction ? OptionIconRowHeight : UniformDialogueFieldHeight
            };

            if (!isBackAction)
            {
                for (int i = 0; i < 4; i++)
                    rows.Add(UniformDialogueFieldHeight);
                rows.Add(OptionIconRowHeight);
                rows.Add(UniformDialogueFieldHeight);
            }

            float rowsHeight = SumItemsWithSpacing(rows, CardRowGap);
            return CardPaddingTop + rowsHeight + CardPaddingBottom;
        }

        private static float GetLineCardHeight(NovelDialogueLine line, bool isExpanded)
        {
            var rows = new List<float>
            {
                LineHeaderHeight,
                UniformDialogueFieldHeight
            };

            if (isExpanded && line != null)
            {
                rows.Add(UniformDialogueFieldHeight);
                rows.Add(UniformDialogueFieldHeight);
                rows.Add(AudioShakeBlockHeight);
                rows.Add(PortraitRowBlockHeight);
                rows.Add(PortraitRowBlockHeight);
                rows.Add(PortraitRowBlockHeight);
                rows.Add(UniformDialogueFieldHeight);
            }

            float rowsHeight = SumItemsWithSpacing(rows, CardRowGap);
            return CardPaddingTop + rowsHeight + CardPaddingBottom;
        }

        // --- Tab & Left/Right Panels ---

        private void DrawDialoguesTab(Rect rect)
        {
            List<NovelEditorNode> allStoryNodes = GetActiveStoryNodes();
            List<NovelEditorNode> filteredNodes = GetFilteredDialogueNodes();

            Rect leftRect = new Rect(rect.x, rect.y, 290f, rect.height);
            Rect rightRect = new Rect(rect.x + 302f, rect.y, rect.width - 302f, rect.height);

            Widgets.DrawBoxSolidWithOutline(leftRect, new Color(0.09f, 0.11f, 0.14f, 0.9f), new Color(0.22f, 0.28f, 0.35f), 1);
            Widgets.DrawBoxSolidWithOutline(rightRect, new Color(0.09f, 0.11f, 0.14f, 0.9f), new Color(0.22f, 0.28f, 0.35f), 1);

            filteredNodes = DrawDialogueNodeListPanel(leftRect, allStoryNodes, filteredNodes);

            if (filteredNodes.Count == 0)
            {
                Rect emptyRect = new Rect(rightRect.x + 20f, rightRect.y + 20f, rightRect.width - 40f, 36f);
                Widgets.Label(emptyRect, NovelEditorTranslate.T("RimNovel.Editor.Dialogue.NoMatchingNodes", activeStoryDefName ?? string.Empty));
                NovelEditorTranslate.Tip(emptyRect, "RimNovel.Editor.Dialogue.NoMatchingNodes");
                return;
            }

            DrawDialogueNodeInspectorPanel(rightRect, filteredNodes);
        }

        private void ClearDialogueDragState()
        {
            draggingOptionIndex = -1;
            draggingOptionDropIndex = -1;
            draggingLineIndex = -1;
            draggingLineDropIndex = -1;
        }

        private List<NovelEditorNode> DrawDialogueNodeListPanel(Rect leftRect, List<NovelEditorNode> allStoryNodes, List<NovelEditorNode> filteredNodes)
        {
            float curY = leftRect.y + 8f;
            NovelEditorTranslate.LabelWithTip(new Rect(leftRect.x + 10f, curY, leftRect.width - 20f, 22f), "RimNovel.Editor.Dialogue.ActiveStory", "RimNovel.Editor.Dialogue.ActiveStory", activeStoryDefName ?? string.Empty);
            curY += 24f;

            NovelNodeKind defaultNewKind = dialogueNodeKindFilter ?? (allStoryNodes.Count == 0 ? NovelNodeKind.RootHub : NovelNodeKind.SubNode);
            if (NovelEditorTranslate.ButtonWithTip(
                new Rect(leftRect.x + 10f, curY, leftRect.width - 20f, UniformDialogueFieldHeight),
                "RimNovel.Editor.Dialogue.NewNode",
                "RimNovel.Editor.Dialogue.NewNode",
                new NamedArgument[] { activeStoryDefName ?? string.Empty },
                new NamedArgument[] { activeStoryDefName ?? string.Empty, defaultNewKind.ToString() }))
            {
                string storyPrefix = activeStoryDefName.NullOrEmpty() ? "Story" : activeStoryDefName;
                NovelEditorNode created = CreateStoryNode(activeStoryDefName, $"{storyPrefix}_Dialogue_{allStoryNodes.Count + 1}", defaultNewKind, allStoryNodes, colStep: 278f);
                filteredNodes = GetFilteredDialogueNodes();
                selectedNodeIndex = Mathf.Max(0, filteredNodes.IndexOf(created));
                ClearDialogueDragState();
                expandedLineIndices.Clear();
            }
            curY += UniformDialogueRowStride;

            string nodeKindFilterValue = dialogueNodeKindFilter.HasValue ? dialogueNodeKindFilter.Value.ToString() : NovelEditorTranslate.T("RimNovel.Editor.Dialogue.NodeKindAllTypes");
            Rect nodeKindFilterBtnRect = new Rect(leftRect.x + 10f, curY, leftRect.width - 20f, UniformDialogueFieldHeight);
            var nodeKindMenu = new List<FloatMenuOption>
            {
                new FloatMenuOption(NovelEditorTranslate.T("RimNovel.Editor.Dialogue.NodeKindAllTypes"), () => { dialogueNodeKindFilter = null; selectedNodeIndex = 0; })
            };
            foreach (NovelNodeKind kindVal in Enum.GetValues(typeof(NovelNodeKind)))
            {
                NovelNodeKind capturedKind = kindVal;
                nodeKindMenu.Add(new FloatMenuOption(capturedKind.ToString(), () => { dialogueNodeKindFilter = capturedKind; selectedNodeIndex = 0; }));
            }
            ShowFloatMenu(nodeKindFilterBtnRect, NovelEditorTranslate.T("RimNovel.Editor.Dialogue.KindFilter", nodeKindFilterValue), nodeKindMenu);
            NovelEditorTranslate.Tip(nodeKindFilterBtnRect, "RimNovel.Editor.Dialogue.KindFilter");
            curY += UniformDialogueRowStride;

            float clearBtnW = dialogueSearchQuery.NullOrEmpty() ? 0f : MeasureLocWidth("RimNovel.Editor.Common.Clear", minWidth: 48f, maxWidth: 110f, extraPadding: 16f);
            Rect searchRect = new Rect(leftRect.x + 10f, curY, leftRect.width - 20f - (clearBtnW > 0f ? clearBtnW + 6f : 0f), UniformDialogueFieldHeight);
            string updatedSearch = Widgets.TextField(searchRect, dialogueSearchQuery ?? string.Empty);
            NovelEditorTranslate.Tip(searchRect, "RimNovel.Editor.Dialogue.Search");
            if (updatedSearch != dialogueSearchQuery)
            {
                dialogueSearchQuery = updatedSearch;
                selectedNodeIndex = 0;
            }

            if (clearBtnW > 0f &&
                NovelEditorTranslate.ButtonWithTip(new Rect(leftRect.xMax - 10f - clearBtnW, curY, clearBtnW, UniformDialogueFieldHeight), "RimNovel.Editor.Common.Clear", "RimNovel.Editor.Dialogue.ClearSearch"))
            {
                dialogueSearchQuery = string.Empty;
                selectedNodeIndex = 0;
            }
            curY += UniformDialogueRowStride + 2f;

            filteredNodes = GetFilteredDialogueNodes();

            Rect listOut = new Rect(leftRect.x + 8f, curY, leftRect.width - 16f, Mathf.Max(40f, leftRect.yMax - curY - 8f));
            Rect listView = new Rect(0f, 0f, listOut.width - 18f, Mathf.Max(listOut.height, filteredNodes.Count * UniformDialogueListRowStride));
            Widgets.BeginScrollView(listOut, ref leftListScroll, listView);
            for (int i = 0; i < filteredNodes.Count; i++)
            {
                NovelDialogueDef dlg = filteredNodes[i].dialogue;
                Rect row = new Rect(0f, i * UniformDialogueListRowStride, listView.width, UniformDialogueListRowHeight);
                if (i == selectedNodeIndex) Widgets.DrawBoxSolid(row, new Color(0.18f, 0.30f, 0.42f, 0.85f));
                NovelNodeKind k = dlg.nodeKind?.Kind ?? NovelNodeKind.SubNode;
                if (Widgets.ButtonText(row, $"{dlg.defName}\n[{k}]", drawBackground: false))
                {
                    selectedNodeIndex = i;
                    ClearDialogueDragState();
                }
                NovelEditorTranslate.Tip(row, "RimNovel.Editor.Dialogue.NodeItem", dlg.defName ?? string.Empty, k.ToString(), (dlg.options?.Count ?? 0).ToString());
            }
            Widgets.EndScrollView();

            return filteredNodes;
        }

        // --- Node Inspector & Quest Gate ---

        private float MeasureInspectorContentHeight(NovelDialogueDef dlg, NovelEditorNode node)
        {
            float kindBlockHeight = dlg.nodeKind switch
            {
                QuestEntryNode qMeasure => UniformDialogueRowStride * 3f + MeasureQuestEntryGateBoxHeight(qMeasure),
                CasualEntryNode => UniformDialogueRowStride * 3f,
                _ => UniformDialogueRowStride
            };

            float linesHeight = MeasureDialogueLinesSectionHeight(node);
            float addOptionRowHeight = UniformControlHeight + UniformDialogueSectionGap;
            float totalOptionsHeight = SumItemsWithSpacing(dlg.options.Select(GetOptionCardHeight), UniformDialogueSectionGap);

            return UniformDialogueRowStride
                + MeasureLabeledFieldHeight()
                + kindBlockHeight
                + linesHeight
                + addOptionRowHeight
                + totalOptionsHeight
                + CardPaddingBottom
                + 2f;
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

            if (draggingOptionIndex >= dlg.options.Count) { draggingOptionIndex = -1; draggingOptionDropIndex = -1; }
            if (draggingLineIndex >= lines.Count) { draggingLineIndex = -1; draggingLineDropIndex = -1; }

            string nodeStoryDef = !dlg.storyDefName.NullOrEmpty() ? dlg.storyDefName : (activeStoryDefName ?? string.Empty);
            NovelStoryDef matchingStory = GlobalNovelAuthoringStore.StoryDefs.FirstOrDefault(s => s != null && s.defName == activeStoryDefName);

            float contentHeight = MeasureInspectorContentHeight(dlg, node);

            Rect formOut = new Rect(rightRect.x + 14f, rightRect.y + 12f, rightRect.width - 28f, rightRect.height - 24f);
            Rect formView = new Rect(0f, 0f, formOut.width - 18f, Mathf.Max(formOut.height, contentHeight));
            Widgets.BeginScrollView(formOut, ref rightFormScroll, formView);

            var flow = new VerticalFlow(0f, formView.width, startY: 0f, defaultSpacing: 0f);

            if (!DrawInspectorHeaderRow(ref flow, formView.width, node, filteredNodes))
            {
                Widgets.EndScrollView();
                return;
            }

            flow.CurrentY = DrawLabeledField(0f, formView.width, flow.CurrentY, "RimNovel.Editor.Dialogue.DefName", "RimNovel.Editor.Dialogue.DefName", ref dlg.defName);
            if (dlg.label.NullOrEmpty()) dlg.label = dlg.defName;

            flow.CurrentY = DrawNodeKindBlock(formView.width, flow.CurrentY, dlg, nodeStoryDef);
            flow.CurrentY = DrawDialogueLinesSection(formView.width, flow.CurrentY, lines, matchingStory);

            float addOptionRowHeight = UniformControlHeight + UniformDialogueSectionGap;
            Rect optActionRow = flow.Next(addOptionRowHeight);
            float addOptBtnW = MeasureLocWidth("RimNovel.Editor.Dialogue.AddOption", minWidth: 140f, maxWidth: 260f, extraPadding: 22f);
            if (NovelEditorTranslate.ButtonWithTip(new Rect(0f, optActionRow.y, addOptBtnW, UniformControlHeight), "RimNovel.Editor.Dialogue.AddOption", "RimNovel.Editor.Dialogue.AddOption"))
            {
                dlg.options.Add(new NovelDialogueOption
                {
                    textKey = NovelEditorTranslate.T("RimNovel.Editor.Dialogue.DefaultOptionText"),
                    action = new GoToNodeAction()
                });
            }

            DrawNodeOptionsList(formView.width, flow.CurrentY, dlg);
            Widgets.EndScrollView();
        }

        private bool DrawInspectorHeaderRow(ref VerticalFlow flow, float formWidth, NovelEditorNode node, List<NovelEditorNode> filteredNodes)
        {
            Rect storyRow = flow.Next(UniformDialogueRowStride);
            float delNodeBtnW = MeasureLocWidth("RimNovel.Editor.Dialogue.DeleteNode", minWidth: 110f, maxWidth: 210f, extraPadding: 20f);
            float changeStoryBtnW = MeasureLocWidth("RimNovel.Editor.Dialogue.ChangeDefInWeb", minWidth: 130f, maxWidth: 240f, extraPadding: 18f);
            const float topGap = 8f;
            float delNodeX = formWidth - delNodeBtnW;
            float changeStoryX = delNodeX - topGap - changeStoryBtnW;

            NovelEditorTranslate.LabelWithTip(new Rect(storyRow.x, storyRow.y + 2f, Mathf.Max(100f, changeStoryX - 10f), 22f), "RimNovel.Editor.Dialogue.LockedStory", "RimNovel.Editor.Dialogue.LockedStory", activeStoryDefName ?? string.Empty);

            if (NovelEditorTranslate.ButtonWithTip(new Rect(changeStoryX, storyRow.y, changeStoryBtnW, UniformDialogueFieldHeight), "RimNovel.Editor.Dialogue.ChangeDefInWeb", "RimNovel.Editor.Dialogue.ChangeDefInWeb"))
                activeTab = NovelEditorTab.StoryWeb;

            if (NovelEditorTranslate.ButtonWithTip(new Rect(delNodeX, storyRow.y, delNodeBtnW, UniformDialogueFieldHeight), "RimNovel.Editor.Dialogue.DeleteNode", "RimNovel.Editor.Dialogue.DeleteNode"))
            {
                GlobalNovelAuthoringStore.Nodes.Remove(node);
                selectedNodeIndex = Mathf.Clamp(selectedNodeIndex, 0, Math.Max(0, filteredNodes.Count - 2));
                ClearDialogueDragState();
                expandedLineIndices.Clear();
                GlobalNovelAuthoringStore.SaveToDisk();
                return false;
            }

            return true;
        }

        private float DrawNodeKindBlock(float formWidth, float kindRowY, NovelDialogueDef dlg, string nodeStoryDef)
        {
            NovelNodeKind currentNodeKind = dlg.nodeKind.Kind;
            float nodeKindBtnW = MeasureTextWidth(NovelEditorTranslate.T("RimNovel.Editor.Dialogue.NodeKindValue", currentNodeKind.ToString()) + " ▾", minWidth: 180f, maxWidth: 300f, extraPadding: 24f);
            Rect nodeKindBtnRect = new Rect(0f, kindRowY, nodeKindBtnW, UniformDialogueFieldHeight);
            OpenEnumFloatMenu(nodeKindBtnRect, currentNodeKind, val => { if (dlg.nodeKind.Kind != val) dlg.nodeKind = CreateNodeKind(val); }, val => NovelEditorTranslate.T("RimNovel.Editor.Dialogue.NodeKindValue", val.ToString()));
            NovelEditorTranslate.Tip(nodeKindBtnRect, "RimNovel.Editor.Dialogue.NodeKind");

            if (dlg.nodeKind is CasualEntryNode casualNodeKind)
            {
                float topicLblW = MeasureLocWidth("RimNovel.Editor.Dialogue.Topic", minWidth: 48f, maxWidth: 140f, extraPadding: 8f);
                float topicMenuW = MeasureLocWidth("RimNovel.Editor.Dialogue.TopicsMenu", minWidth: 110f, maxWidth: 200f, extraPadding: 26f);
                float topicX = nodeKindBtnRect.xMax + 10f;
                float casualTopicW = Mathf.Max(100f, formWidth - topicX - topicLblW - topicMenuW - 14f);

                NovelEditorTranslate.LabelWithTip(new Rect(topicX, kindRowY + 2f, topicLblW, 22f), "RimNovel.Editor.Dialogue.Topic", "RimNovel.Editor.Dialogue.Topic");
                Rect topicInputRect = new Rect(topicX + topicLblW + 4f, kindRowY, casualTopicW, UniformDialogueFieldHeight);
                casualNodeKind.topicCategory = Widgets.TextField(topicInputRect, casualNodeKind.topicCategory ?? string.Empty);
                NovelEditorTranslate.Tip(topicInputRect, "RimNovel.Editor.Dialogue.Topic");

                Rect topicMenuRect = new Rect(topicInputRect.xMax + 6f, kindRowY, topicMenuW, UniformDialogueFieldHeight);
                OpenExistingTopicFloatMenu(topicMenuRect, nodeStoryDef, chosenTopic => casualNodeKind.topicCategory = chosenTopic);
                NovelEditorTranslate.Tip(topicMenuRect, "RimNovel.Editor.Dialogue.TopicsMenu");

                float cy = kindRowY + UniformDialogueRowStride;
                float rangeLblW = MeasureLocWidth("RimNovel.Editor.Dialogue.EntryRange", minWidth: 140f, maxWidth: 260f, extraPadding: 10f);
                Rect rangeRect = new Rect(0f, cy, rangeLblW + 150f, UniformDialogueFieldHeight);
                casualNodeKind.alignmentRange = DrawFloatRangeRow(0f, cy, rangeLblW, NovelEditorTranslate.T("RimNovel.Editor.Dialogue.EntryRange"), casualNodeKind.alignmentRange);
                NovelEditorTranslate.Tip(rangeRect, "RimNovel.Editor.Dialogue.EntryRange");
                cy += UniformDialogueRowStride;

                DrawEntryFlagRow(formWidth, cy, ref casualNodeKind.requiredDialogueFlag, ref casualNodeKind.forbiddenDialogueFlag);
                return cy + UniformDialogueRowStride;
            }

            if (dlg.nodeKind is QuestEntryNode questNodeKind)
            {
                float cy = kindRowY + UniformDialogueRowStride;
                float rangeLblW = MeasureLocWidth("RimNovel.Editor.Dialogue.EntryRange", minWidth: 140f, maxWidth: 260f, extraPadding: 10f);
                Rect rangeRect = new Rect(0f, cy, rangeLblW + 150f, UniformDialogueFieldHeight);
                questNodeKind.alignmentRange = DrawFloatRangeRow(0f, cy, rangeLblW, NovelEditorTranslate.T("RimNovel.Editor.Dialogue.EntryRange"), questNodeKind.alignmentRange);
                NovelEditorTranslate.Tip(rangeRect, "RimNovel.Editor.Dialogue.EntryRange");
                cy += UniformDialogueRowStride;

                DrawEntryFlagRow(formWidth, cy, ref questNodeKind.requiredDialogueFlag, ref questNodeKind.forbiddenDialogueFlag);
                return DrawQuestEntryGateBox(formWidth, cy + UniformDialogueRowStride, questNodeKind);
            }

            return kindRowY + UniformDialogueRowStride;
        }

        private float DrawQuestEntryGateBox(float formWidth, float y, QuestEntryNode entryCfg)
        {
            entryCfg.prerequisiteSucceedQuests ??= new List<QuestScriptDef>();
            entryCfg.prerequisiteFailQuests ??= new List<QuestScriptDef>();
            entryCfg.blockIfActiveQuests ??= new List<QuestScriptDef>();

            Rect gateBox = new Rect(0f, y, formWidth, MeasureQuestEntryGateBoxHeight(entryCfg));
            Widgets.DrawBoxSolidWithOutline(gateBox, new Color(0.11f, 0.15f, 0.20f, 0.92f), new Color(0.32f, 0.52f, 0.72f), 1);

            float gx = gateBox.x + 10f;
            float gw = gateBox.width - 20f;
            var gateFlow = new VerticalFlow(gx, gw, gateBox.y + 8f, defaultSpacing: 0f);

            const float logicGap = 8f;
            float maxLabelW = gw * 0.55f;
            float succeedLabelW = MeasureLocWidth("RimNovel.Editor.Dialogue.PrereqQuests", minWidth: 80f, maxWidth: maxLabelW, extraPadding: 8f);
            float failLabelW = MeasureLocWidth("RimNovel.Editor.Dialogue.PrereqFailQuests", minWidth: 80f, maxWidth: maxLabelW, extraPadding: 8f);
            float sharedPrereqLabelW = Mathf.Max(succeedLabelW, failLabelW);

            gateFlow.CurrentY = DrawQuestDefListSectionWithLogic(
                gx, gw, gateFlow.CurrentY,
                "RimNovel.Editor.Dialogue.PrereqQuests", "RimNovel.Editor.Dialogue.PrereqQuests",
                sharedPrereqLabelW, logicGap, new Color(0.08f, 0.10f, 0.13f, 0.85f),
                prereqSucceedQuestBuf, v => prereqSucceedQuestBuf = v,
                entryCfg.prerequisiteSucceedQuests, entryCfg.prerequisiteSucceedQuestsLogic,
                val => entryCfg.prerequisiteSucceedQuestsLogic = val);

            gateFlow.CurrentY = DrawQuestDefListSectionWithLogic(
                gx, gw, gateFlow.CurrentY,
                "RimNovel.Editor.Dialogue.PrereqFailQuests", "RimNovel.Editor.Dialogue.PrereqQuests",
                sharedPrereqLabelW, logicGap, new Color(0.14f, 0.09f, 0.10f, 0.85f),
                prereqFailQuestBuf, v => prereqFailQuestBuf = v,
                entryCfg.prerequisiteFailQuests, entryCfg.prerequisiteFailQuestsLogic,
                val => entryCfg.prerequisiteFailQuestsLogic = val);

            gateFlow.CurrentY = DrawQuestDefListSection(
                gx, gw, gateFlow.CurrentY,
                "RimNovel.Editor.Dialogue.CandidateQuests", "RimNovel.Editor.Dialogue.CandidateQuests",
                new Color(0.08f, 0.12f, 0.16f, 0.85f),
                blockQuestBuf, v => blockQuestBuf = v,
                entryCfg.blockIfActiveQuests);

            gateFlow.CurrentY = DrawQuestGateTimingAndRegrantRows(gx, gateFlow.CurrentY, entryCfg);
            return gateBox.yMax + UniformDialogueSectionGap + 2f;
        }

        private static float DrawQuestGateTimingAndRegrantRows(float gx, float y, QuestEntryNode entryCfg)
        {
            const float daysFieldW = 70f;
            float startDaysLblW = MeasureLocWidth("RimNovel.Editor.Dialogue.MinDaysSinceStart", minWidth: 120f, maxWidth: 240f, extraPadding: 8f);
            float endDaysLblW = MeasureLocWidth("RimNovel.Editor.Dialogue.MinDaysSinceQuestEnd", minWidth: 140f, maxWidth: 260f, extraPadding: 8f);

            NovelEditorTranslate.LabelWithTip(new Rect(gx, y + 3f, startDaysLblW, 20f), "RimNovel.Editor.Dialogue.MinDaysSinceStart", "RimNovel.Editor.Dialogue.MinDaysSinceStart");
            entryCfg.conditionMinDaysSinceStart = DrawClampedFloatField(new Rect(gx + startDaysLblW + 4f, y, daysFieldW, UniformDialogueFieldHeight), entryCfg.conditionMinDaysSinceStart, "RimNovel.Editor.Dialogue.MinDaysSinceStart", 0f);

            float endX = gx + startDaysLblW + daysFieldW + 16f;
            NovelEditorTranslate.LabelWithTip(new Rect(endX, y + 3f, endDaysLblW, 20f), "RimNovel.Editor.Dialogue.MinDaysSinceQuestEnd", "RimNovel.Editor.Dialogue.MinDaysSinceQuestEnd");
            entryCfg.conditionMinDaysSincePreQuestsEnd = DrawClampedFloatField(new Rect(endX + endDaysLblW + 4f, y, daysFieldW, UniformDialogueFieldHeight), entryCfg.conditionMinDaysSincePreQuestsEnd, "RimNovel.Editor.Dialogue.MinDaysSinceQuestEnd", 0f);
            y += UniformDialogueRowStride;

            float failChkW = MeasureLocWidth("RimNovel.Editor.Dialogue.GrantAgainOnFailure", minWidth: 145f, maxWidth: 240f, extraPadding: 28f);
            float succChkW = MeasureLocWidth("RimNovel.Editor.Dialogue.GrantAgainOnSuccess", minWidth: 145f, maxWidth: 240f, extraPadding: 28f);
            float unifiedGrantChkW = Mathf.Max(failChkW, succChkW);
            float rangeLblW = MeasureLocWidth("RimNovel.Editor.Dialogue.DaysUntilGrantAgain", minWidth: 96f, maxWidth: 180f, extraPadding: 8f);
            float inputStartX = gx + unifiedGrantChkW + 12f;

            NovelEditorTranslate.CheckboxWithTip(new Rect(gx, y, unifiedGrantChkW, UniformDialogueFieldHeight), "RimNovel.Editor.Dialogue.GrantAgainOnFailure", "RimNovel.Editor.Dialogue.GrantAgainOnFailure", ref entryCfg.grantAgainIfActiveQuestsOnFailure);
            if (entryCfg.grantAgainIfActiveQuestsOnFailure)
                entryCfg.daysUntilGrantAgainOnFailure = DrawFloatRangeRow(inputStartX, y, rangeLblW, NovelEditorTranslate.T("RimNovel.Editor.Dialogue.DaysUntilGrantAgain"), entryCfg.daysUntilGrantAgainOnFailure);
            y += UniformDialogueRowStride;

            NovelEditorTranslate.CheckboxWithTip(new Rect(gx, y, unifiedGrantChkW, UniformDialogueFieldHeight), "RimNovel.Editor.Dialogue.GrantAgainOnSuccess", "RimNovel.Editor.Dialogue.GrantAgainOnSuccess", ref entryCfg.grantAgainIfActiveQuestsOnSuccess);
            if (entryCfg.grantAgainIfActiveQuestsOnSuccess)
                entryCfg.daysUntilGrantAgainOnSuccess = DrawFloatRangeRow(inputStartX, y, rangeLblW, NovelEditorTranslate.T("RimNovel.Editor.Dialogue.DaysUntilGrantAgain"), entryCfg.daysUntilGrantAgainOnSuccess);

            return y + UniformDialogueRowStride;
        }

        private static float DrawQuestDefListSectionWithLogic(
            float gx,
            float gw,
            float gy,
            string titleKey,
            string tipKey,
            float labelWidth,
            float gap,
            Color rowColor,
            string buffer,
            Action<string> setBuffer,
            List<QuestScriptDef> items,
            QuestEntryNodePrerequisiteLogic logicValue,
            Action<QuestEntryNodePrerequisiteLogic> setLogicValue)
        {
            var headerFlow = new VerticalFlow(gx, gw, gy, defaultSpacing: 0f);
            Rect titleRow = headerFlow.Next(UniformDialogueRowStride);

            float logicBtnW = Mathf.Max(80f, gw - labelWidth - gap);

            NovelEditorTranslate.LabelWithTip(new Rect(gx, titleRow.y + 3f, labelWidth, 20f), titleKey, tipKey);
            Rect logicBtnRect = new Rect(gx + labelWidth + gap, titleRow.y, logicBtnW, UniformDialogueFieldHeight);
            OpenEnumFloatMenu(
                logicBtnRect,
                logicValue,
                val => setLogicValue?.Invoke(val),
                val => val == QuestEntryNodePrerequisiteLogic.Or
                    ? NovelEditorTranslate.T("RimNovel.Editor.Dialogue.LogicOr")
                    : NovelEditorTranslate.T("RimNovel.Editor.Dialogue.LogicAnd"));
            NovelEditorTranslate.Tip(logicBtnRect, "RimNovel.Editor.Dialogue.PrereqLogic");

            return DrawQuestDefListItemsSection(gx, gw, headerFlow.CurrentY, tipKey, rowColor, buffer, setBuffer, items);
        }

        private static float DrawQuestDefListSection(float gx, float gw, float gy, string titleKey, string tipKey, Color rowColor, string buffer, Action<string> setBuffer, List<QuestScriptDef> items)
        {
            var listFlow = new VerticalFlow(gx, gw, gy, defaultSpacing: 0f);
            NovelEditorTranslate.LabelWithTip(listFlow.Next(24f), titleKey, tipKey);
            return DrawQuestDefListItemsSection(gx, gw, listFlow.CurrentY, tipKey, rowColor, buffer, setBuffer, items);
        }

        private static float DrawQuestDefListItemsSection(float gx, float gw, float gy, string tipKey, Color rowColor, string buffer, Action<string> setBuffer, List<QuestScriptDef> items)
        {
            var listFlow = new VerticalFlow(gx, gw, gy, defaultSpacing: 0f);

            string currentBuffer = buffer ?? string.Empty;
            string pickDisplay = currentBuffer.NullOrEmpty() ? NovelEditorTranslate.T("RimNovel.Editor.Common.SelectQuest") : currentBuffer;
            float addBtnW = MeasureLocWidth("RimNovel.Editor.Common.Add", minWidth: 68f, maxWidth: 130f, extraPadding: 20f);
            const float gap = 6f;
            float maxPickW = Mathf.Max(160f, (gw - addBtnW - gap * 2f) * 0.62f);
            float pickBtnW = MeasureTextWidth(pickDisplay + " ▾", minWidth: 150f, maxWidth: maxPickW, extraPadding: 26f);
            float inputW = Mathf.Max(90f, gw - pickBtnW - addBtnW - gap * 2f);

            Rect inputRow = listFlow.Next(UniformDialogueRowStride);
            string editedBuffer = Widgets.TextField(new Rect(gx, inputRow.y, inputW, UniformDialogueFieldHeight), currentBuffer);
            if (editedBuffer != currentBuffer) { currentBuffer = editedBuffer; setBuffer?.Invoke(currentBuffer); }

            OpenQuestScriptDefFloatMenu(new Rect(gx + inputW + gap, inputRow.y, pickBtnW, UniformDialogueFieldHeight), currentBuffer, chosenQuest =>
            {
                if (chosenQuest != null && !chosenQuest.defName.NullOrEmpty())
                {
                    setBuffer?.Invoke(chosenQuest.defName);
                    GUIUtility.keyboardControl = 0;
                    GUI.changed = true;
                }
            });

            if (NovelEditorTranslate.ButtonWithTip(new Rect(gx + inputW + gap + pickBtnW + gap, inputRow.y, addBtnW, UniformDialogueFieldHeight), "RimNovel.Editor.Common.Add", tipKey))
            {
                QuestScriptDef qDef = DefDatabase<QuestScriptDef>.GetNamedSilentFail(currentBuffer.Trim());
                if (qDef != null && !items.Contains(qDef))
                {
                    items.Add(qDef);
                    setBuffer?.Invoke(string.Empty);
                    GUIUtility.keyboardControl = 0;
                }
            }

            for (int i = items.Count - 1; i >= 0; i--)
            {
                Rect itemSlot = listFlow.Next(UniformDialogueRowStride);
                Rect rowRect = new Rect(gx, itemSlot.y, gw, UniformDialogueFieldHeight);
                Widgets.DrawBoxSolid(rowRect, rowColor);
                float rmBtnW = MeasureLocWidth("RimNovel.Editor.Common.Remove", minWidth: 66f, maxWidth: 115f, extraPadding: 18f);
                Widgets.Label(new Rect(rowRect.x + 8f, rowRect.y + 3f, Mathf.Max(80f, rowRect.width - rmBtnW - 16f), 20f), items[i]?.defName ?? string.Empty);
                if (NovelEditorTranslate.ButtonWithTip(new Rect(rowRect.xMax - rmBtnW - 4f, rowRect.y + 1f, rmBtnW, UniformDialogueFieldHeight - 2f), "RimNovel.Editor.Common.Remove", "RimNovel.Editor.Dialogue.RemoveQuest"))
                    items.RemoveAt(i);
            }

            return listFlow.CurrentY;
        }

        // --- Measurement & Field Helpers ---

        private static float MeasureQuestDefListWithLogicSectionHeight(int itemCount) =>
            UniformDialogueRowStride + UniformDialogueRowStride + Mathf.Max(0, itemCount) * UniformDialogueRowStride;

        private static float MeasureQuestDefListSectionHeight(int itemCount) =>
            24f + UniformDialogueRowStride + Mathf.Max(0, itemCount) * UniformDialogueRowStride;

        private static float MeasureQuestEntryGateBoxHeight(QuestEntryNode q)
        {
            if (q == null) return 0f;
            float innerHeight =
                MeasureQuestDefListWithLogicSectionHeight(q.prerequisiteSucceedQuests?.Count ?? 0) +
                MeasureQuestDefListWithLogicSectionHeight(q.prerequisiteFailQuests?.Count ?? 0) +
                MeasureQuestDefListSectionHeight(q.blockIfActiveQuests?.Count ?? 0) +
                UniformDialogueRowStride * 3f;
            return 4f + innerHeight + 4f;
        }

        private float MeasureDialogueLinesSectionHeight(NovelEditorNode node)
        {
            List<NovelDialogueLine> lines = EnsureNodeLines(node);
            float headerBlock = UniformDialogueRowStride + UniformDialogueSectionGap;
            float cardsHeight = SumItemsWithSpacing(
                lines.Select((line, idx) => GetLineCardHeight(line, expandedLineIndices.Contains(idx))),
                UniformDialogueSectionGap);
            return headerBlock + cardsHeight + UniformDialogueSectionGap;
        }

        private static FloatRange DrawFloatRangeRow(float x, float y, float labelWidth, string labelText, FloatRange range)
        {
            float minVal = Mathf.Clamp(range.min, -100f, 100f);
            float maxVal = Mathf.Clamp(range.max, minVal, 100f);

            float actualLabelW = MeasureTextWidth(labelText, minWidth: labelWidth, maxWidth: Mathf.Max(labelWidth, 260f), extraPadding: 4f);
            Widgets.Label(new Rect(x, y + 3f, actualLabelW, 20f), labelText);

            float minX = x + actualLabelW + 4f;
            const float fieldW = 58f;
            const float tildeW = 16f;
            float maxX = minX + fieldW + tildeW;

            minVal = DrawClampedFloatField(new Rect(minX, y, fieldW, UniformDialogueFieldHeight), minVal, "RimNovel.Editor.Common.RangeMin", -100f, maxVal);
            Widgets.Label(new Rect(minX + fieldW + 2f, y + 3f, tildeW, 20f), "~");
            maxVal = DrawClampedFloatField(new Rect(maxX, y, fieldW, UniformDialogueFieldHeight), maxVal, "RimNovel.Editor.Common.RangeMax", minVal, 100f);
            return new FloatRange(minVal, maxVal);
        }

        private static void DrawEntryFlagRow(float width, float y, ref string requiredFlag, ref string forbiddenFlag)
        {
            float halfW = (width - 12f) * 0.5f;
            float reqLblW = MeasureLocWidth("RimNovel.Editor.Dialogue.EntryReqFlag", minWidth: 78f, maxWidth: 160f, extraPadding: 8f);
            float forbLblW = MeasureLocWidth("RimNovel.Editor.Dialogue.EntryForbiddenFlag", minWidth: 78f, maxWidth: 160f, extraPadding: 8f);

            NovelEditorTranslate.LabelWithTip(new Rect(0f, y + 3f, reqLblW, 20f), "RimNovel.Editor.Dialogue.EntryReqFlag", "RimNovel.Editor.Dialogue.EntryReqFlag");
            Rect reqFlagRect = new Rect(reqLblW + 4f, y, Mathf.Max(60f, halfW - reqLblW - 4f), UniformDialogueFieldHeight);
            requiredFlag = Widgets.TextField(reqFlagRect, requiredFlag ?? string.Empty);
            NovelEditorTranslate.Tip(reqFlagRect, "RimNovel.Editor.Dialogue.EntryReqFlag");

            float rightColX = halfW + 12f;
            NovelEditorTranslate.LabelWithTip(new Rect(rightColX, y + 3f, forbLblW, 20f), "RimNovel.Editor.Dialogue.EntryForbiddenFlag", "RimNovel.Editor.Dialogue.EntryForbiddenFlag");
            Rect forbFlagRect = new Rect(rightColX + forbLblW + 4f, y, Mathf.Max(60f, halfW - forbLblW - 4f), UniformDialogueFieldHeight);
            forbiddenFlag = Widgets.TextField(forbFlagRect, forbiddenFlag ?? string.Empty);
            NovelEditorTranslate.Tip(forbFlagRect, "RimNovel.Editor.Dialogue.EntryForbiddenFlag");
        }

        private static bool MatchesStoryDefName(string candidateStoryDefName, string targetStoryDefName) =>
            targetStoryDefName.NullOrEmpty() || string.Equals(candidateStoryDefName?.Trim(), targetStoryDefName.Trim(), StringComparison.OrdinalIgnoreCase);

        private static void AddNormalizedTopic(ISet<string> target, string rawTopic)
        {
            string normalized = TopicCategoryHelper.Normalize(rawTopic);
            if (!string.IsNullOrEmpty(normalized)) target.Add(normalized);
        }

        // Collects normalized topic categories across authoring nodes and compiled runtime defs.
        private static List<string> CollectKnownTopicCategories(string storyDefName)
        {
            var topics = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            IEnumerable<NovelDialogueDef> allDialogues = GlobalNovelAuthoringStore.Nodes
                .Select(n => n?.dialogue)
                .Concat(DefDatabase<NovelDialogueDef>.AllDefsListForReading)
                .Where(d => d != null && MatchesStoryDefName(d.storyDefName, storyDefName));

            foreach (NovelDialogueDef dlg in allDialogues)
            {
                if (dlg.nodeKind is CasualEntryNode casual) AddNormalizedTopic(topics, casual.topicCategory);
                foreach (NovelDialogueOption opt in dlg.options ?? Enumerable.Empty<NovelDialogueOption>())
                    if (opt?.action is StartTopicAction st) AddNormalizedTopic(topics, st.topicCategory);
            }

            return topics.OrderBy(t => t, StringComparer.OrdinalIgnoreCase).ToList();
        }

        private void OpenExistingTopicFloatMenu(Rect buttonRect, string storyDefName, Action<string> onSelected)
        {
            List<string> knownTopics = CollectKnownTopicCategories(storyDefName);
            IEnumerable<FloatMenuOption> menu = knownTopics.Count == 0
                ? new[] { new FloatMenuOption(NovelEditorTranslate.T("RimNovel.Editor.Dialogue.NoExistingTopics"), null) }
                : knownTopics.Select(topic => { string c = topic; return new FloatMenuOption(c, () => onSelected?.Invoke(c)); });
            ShowFloatMenu(buttonRect, NovelEditorTranslate.T("RimNovel.Editor.Dialogue.TopicsMenu"), menu);
        }
    }
}
