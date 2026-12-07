using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;
using Verse;

namespace RimNovelFramework
{
    // Dialogues tab: dialogue node authoring, quest gates, portraits, and drag-reorderable options
    public partial class Window_NovelEditor
    {
        private enum EditorOptionActionKind
        {
            GoToNode, StartTopic, Back
        }

        // --- Option Drag-and-Drop State ---

        // Index of the option being dragged, and insertion slot index before removal (-1 when idle)
        private int draggingOptionIndex = -1;
        private int draggingOptionDropIndex = -1;
        private Vector2 draggingOptionPointerOffset;

        // --- Role & Option Action Factories ---

        // Instantiates the role config object corresponding to the selected role kind
        private static NovelNodeRoleConfig CreateNodeRoleConfig(NovelNodeRole role) => role switch
        {
            NovelNodeRole.RootHub => new RootHubRole(),
            NovelNodeRole.CasualEntry => new CasualEntryRole(),
            NovelNodeRole.StoryEntry => new StoryEntryRole(),
            _ => new SubNodeRole()
        };

        private static EditorOptionActionKind GetOptionActionKind(NovelOptionAction action) => action switch
        {
            StartTopicAction => EditorOptionActionKind.StartTopic,
            BackAction => EditorOptionActionKind.Back,
            _ => EditorOptionActionKind.GoToNode
        };

        // Preserves compatible parameters when switching an option between GoToNode, StartTopic, and Back
        private static NovelOptionAction CreateOptionAction(EditorOptionActionKind kind, NovelOptionAction previous) => kind switch
        {
            EditorOptionActionKind.StartTopic => new StartTopicAction
            {
                topicCategory = previous is StartTopicAction prevTopic ? NovelTopicCategoryHelper.Normalize(prevTopic.topicCategory) : string.Empty
            },
            EditorOptionActionKind.Back => new BackAction(),
            _ => new GoToNodeAction
            {
                nextDialogueDefName = previous is GoToNodeAction prevGoTo ? (prevGoTo.nextDialogueDefName ?? string.Empty) : string.Empty
            }
        };

        // --- Numeric, Range & Topic Helpers ---

        private static float ParseClampFloat(string raw, float current, float minBound, float maxBound)
        {
            if (float.TryParse(raw?.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ||
                float.TryParse(raw?.Trim(), NumberStyles.Float, CultureInfo.CurrentCulture, out v))
            {
                return Mathf.Clamp(v, minBound, maxBound);
            }
            return current;
        }

        private static FloatRange DrawFloatRangeRow(float x, float y, float labelWidth, string labelText, FloatRange range)
        {
            float minVal = Mathf.Clamp(range.min, -100f, 100f);
            float maxVal = Mathf.Clamp(range.max, minVal, 100f);

            Widgets.Label(new Rect(x, y + 2f, labelWidth, 22f), labelText);

            float minX = x + labelWidth + 4f;
            const float fieldW = 58f;
            const float tildeW = 16f;
            float maxX = minX + fieldW + tildeW;

            Rect minRect = new Rect(minX, y, fieldW, 24f);
            string minStr = Widgets.TextField(minRect, minVal.ToString("0.##", CultureInfo.InvariantCulture));
            NovelEditorTranslate.Tip(minRect, "RimNovel.Editor_Common_RangeMin_Tip");

            Widgets.Label(new Rect(minX + fieldW + 2f, y + 2f, tildeW, 20f), "~");

            Rect maxRect = new Rect(maxX, y, fieldW, 24f);
            string maxStr = Widgets.TextField(maxRect, maxVal.ToString("0.##", CultureInfo.InvariantCulture));
            NovelEditorTranslate.Tip(maxRect, "RimNovel.Editor_Common_RangeMax_Tip");

            minVal = ParseClampFloat(minStr, minVal, -100f, maxVal);
            maxVal = ParseClampFloat(maxStr, maxVal, minVal, 100f);
            return new FloatRange(minVal, maxVal);
        }

        private static void CollectTopic(HashSet<string> target, string raw)
        {
            string norm = NovelTopicCategoryHelper.Normalize(raw);
            if (!NovelTopicCategoryHelper.IsUnspecified(norm))
                target.Add(norm);
        }

        // Aggregates non-empty topic categories from both unsaved editor nodes and loaded XML Defs
        private List<string> CollectKnownTopicCategories()
        {
            var topics = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (NovelEditorNode n in GlobalNovelAuthoringStore.Nodes)
            {
                if (n == null) continue;
                if (n.nodeRole is CasualEntryRole casual)
                    CollectTopic(topics, casual.topicCategory);
                foreach (NovelEditorOption opt in n.options ?? Enumerable.Empty<NovelEditorOption>())
                    if (opt?.action is StartTopicAction startTopic)
                        CollectTopic(topics, startTopic.topicCategory);
            }

            foreach (NovelDialogueDef def in DefDatabase<NovelDialogueDef>.AllDefsListForReading)
            {
                if (def == null) continue;
                if (def.nodeRole is CasualEntryRole casual)
                    CollectTopic(topics, casual.topicCategory);
                foreach (NovelDialogueOption opt in def.options ?? Enumerable.Empty<NovelDialogueOption>())
                    if (opt?.action is StartTopicAction startTopic)
                        CollectTopic(topics, startTopic.topicCategory);
            }

            return topics.OrderBy(t => t, StringComparer.OrdinalIgnoreCase).ToList();
        }

        private void OpenExistingTopicFloatMenu(Rect buttonRect, Action<string> onSelected)
        {
            List<string> knownTopics = CollectKnownTopicCategories();
            IEnumerable<FloatMenuOption> menu = knownTopics.Count == 0
                ? new[] { new FloatMenuOption(NovelEditorTranslate.T("RimNovel.Editor_Dialogues_NoExistingTopics"), null) }
                : knownTopics.Select(topic => { string c = topic; return new FloatMenuOption(c, () => onSelected?.Invoke(c)); });
            ShowFloatMenu(buttonRect, NovelEditorTranslate.T("RimNovel.Editor_Dialogues_TopicsMenu"), menu);
        }

        private static void MoveOption(List<NovelEditorOption> options, int fromIndex, int toIndex)
        {
            if (options == null || fromIndex < 0 || fromIndex >= options.Count) return;
            int target = Mathf.Clamp(toIndex, 0, options.Count - 1);
            if (fromIndex == target) return;

            NovelEditorOption item = options[fromIndex];
            options.RemoveAt(fromIndex);
            options.Insert(target, item);
        }

        private static float GetOptionCardHeight(bool isBackAction) => isBackAction ? 104f : 230f;

        // --- Dialogues Tab & Panels ---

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
                Rect emptyRect = new Rect(rightRect.x + 20f, rightRect.y + 20f, rightRect.width - 40f, 40f);
                Widgets.Label(emptyRect, NovelEditorTranslate.T("RimNovel.Editor_Dialogues_NoMatchingNodes", activeStoryDefName ?? string.Empty));
                NovelEditorTranslate.Tip(emptyRect, "RimNovel.Editor_Dialogues_NoMatchingNodes_Tip");
                return;
            }

            DrawDialogueNodeInspectorPanel(rightRect, filteredNodes);
        }

        private List<NovelEditorNode> DrawDialogueNodeListPanel(Rect leftRect, List<NovelEditorNode> allStoryNodes, List<NovelEditorNode> filteredNodes)
        {
            NovelEditorTranslate.LabelWithTip(new Rect(leftRect.x + 10f, leftRect.y + 8f, leftRect.width - 20f, 22f), "RimNovel.Editor_Dialogues_ActiveStoryDef", "RimNovel.Editor_Dialogues_ActiveStoryDef_Tip", activeStoryDefName ?? string.Empty);

            NovelNodeRole defaultNewRole = dialogueRoleFilter ?? (allStoryNodes.Count == 0 ? NovelNodeRole.RootHub : NovelNodeRole.SubNode);
            if (NovelEditorTranslate.ButtonWithTip(
                new Rect(leftRect.x + 10f, leftRect.y + 32f, leftRect.width - 20f, 26f),
                "RimNovel.Editor_Dialogues_NewDialogue",
                "RimNovel.Editor_Dialogues_NewDialogue_Tip",
                new NamedArgument[] { activeStoryDefName ?? string.Empty },
                new NamedArgument[] { activeStoryDefName ?? string.Empty, defaultNewRole.ToString() }))
            {
                float nextX = allStoryNodes.Count == 0 ? 48f : allStoryNodes.Max(n => n.webPosition.x) + 278f;
                float nextY = allStoryNodes.Count == 0 ? 48f : allStoryNodes.First().webPosition.y;
                string storyPrefix = activeStoryDefName.NullOrEmpty() ? "Story" : activeStoryDefName;

                var created = new NovelEditorNode
                {
                    defName = $"{storyPrefix}_Dialogue_{allStoryNodes.Count + 1}",
                    storyDefName = activeStoryDefName ?? string.Empty,
                    nodeRole = CreateNodeRoleConfig(defaultNewRole),
                    webPosition = new Vector2(nextX, nextY)
                };
                GlobalNovelAuthoringStore.Nodes.Add(created);
                filteredNodes = GetFilteredDialogueNodes();
                selectedNodeIndex = Mathf.Max(0, filteredNodes.IndexOf(created));
                draggingOptionIndex = -1;
                draggingOptionDropIndex = -1;
            }

            string roleFilterValue = dialogueRoleFilter.HasValue ? dialogueRoleFilter.Value.ToString() : NovelEditorTranslate.T("RimNovel.Editor_Dialogues_RoleAllTypes");
            Rect roleFilterBtnRect = new Rect(leftRect.x + 10f, leftRect.y + 62f, leftRect.width - 20f, 26f);
            var roleMenu = new List<FloatMenuOption>
            {
                new FloatMenuOption(NovelEditorTranslate.T("RimNovel.Editor_Dialogues_RoleAllTypes"), () => { dialogueRoleFilter = null; selectedNodeIndex = 0; })
            };
            foreach (NovelNodeRole roleVal in Enum.GetValues(typeof(NovelNodeRole)))
            {
                NovelNodeRole capturedRole = roleVal;
                roleMenu.Add(new FloatMenuOption(capturedRole.ToString(), () => { dialogueRoleFilter = capturedRole; selectedNodeIndex = 0; }));
            }
            ShowFloatMenu(roleFilterBtnRect, NovelEditorTranslate.T("RimNovel.Editor_Dialogues_RoleFilter", roleFilterValue), roleMenu);
            NovelEditorTranslate.Tip(roleFilterBtnRect, "RimNovel.Editor_Dialogues_RoleFilter_Tip");

            float clearBtnW = dialogueSearchQuery.NullOrEmpty()
                ? 0f
                : MeasureLocWidth("RimNovel.Editor_Common_Clear", minWidth: 48f, maxWidth: 96f, extraPadding: 14f);
            Rect searchRect = new Rect(
                leftRect.x + 10f,
                leftRect.y + 92f,
                leftRect.width - 20f - (clearBtnW > 0f ? clearBtnW + 6f : 0f),
                26f);
            string updatedSearch = Widgets.TextField(searchRect, dialogueSearchQuery ?? string.Empty);
            NovelEditorTranslate.Tip(searchRect, "RimNovel.Editor_Dialogues_Search_Tip");
            if (updatedSearch != dialogueSearchQuery)
            {
                dialogueSearchQuery = updatedSearch;
                selectedNodeIndex = 0;
            }

            if (clearBtnW > 0f &&
                NovelEditorTranslate.ButtonWithTip(new Rect(leftRect.xMax - 10f - clearBtnW, leftRect.y + 92f, clearBtnW, 26f), "RimNovel.Editor_Common_Clear", "RimNovel.Editor_Dialogues_ClearSearch_Tip"))
            {
                dialogueSearchQuery = string.Empty;
                selectedNodeIndex = 0;
            }

            filteredNodes = GetFilteredDialogueNodes();

            Rect listOut = new Rect(leftRect.x + 8f, leftRect.y + 124f, leftRect.width - 16f, leftRect.height - 132f);
            Rect listView = new Rect(0f, 0f, listOut.width - 18f, Mathf.Max(listOut.height, filteredNodes.Count * 42f));
            Widgets.BeginScrollView(listOut, ref leftListScroll, listView);
            for (int i = 0; i < filteredNodes.Count; i++)
            {
                NovelEditorNode n = filteredNodes[i];
                Rect row = new Rect(0f, i * 42f, listView.width, 38f);
                if (i == selectedNodeIndex)
                    Widgets.DrawBoxSolid(row, new Color(0.18f, 0.30f, 0.42f, 0.85f));
                if (Widgets.ButtonText(row, $"{n.defName}\n[{n.nodeRole.Kind}]", drawBackground: false))
                {
                    selectedNodeIndex = i;
                    draggingOptionIndex = -1;
                    draggingOptionDropIndex = -1;
                }
                NovelEditorTranslate.Tip(row, "RimNovel.Editor_Dialogues_NodeListItem_Tip", n.defName ?? string.Empty, (n.nodeRole?.Kind ?? NovelNodeRole.SubNode).ToString(), (n.options?.Count ?? 0).ToString());
            }
            Widgets.EndScrollView();

            return filteredNodes;
        }

        private void DrawDialogueNodeInspectorPanel(Rect rightRect, List<NovelEditorNode> filteredNodes)
        {
            selectedNodeIndex = Mathf.Clamp(selectedNodeIndex, 0, filteredNodes.Count - 1);
            NovelEditorNode node = filteredNodes[selectedNodeIndex];
            node.nodeRole ??= new SubNodeRole();
            node.flagGate ??= new NovelFlagGate();
            node.options ??= new List<NovelEditorOption>();
            NovelNodeRole currentRoleKind = node.nodeRole.Kind;

            if (draggingOptionIndex >= node.options.Count)
            {
                draggingOptionIndex = -1;
                draggingOptionDropIndex = -1;
            }

            foreach (NovelEditorOption opt in node.options)
            {
                if (opt != null)
                    opt.flagGate ??= new NovelFlagGate();
            }

            NovelEditorCharacterProfile matchingProfile = GlobalNovelAuthoringStore.Profiles.FirstOrDefault(p => p.storyDefName == activeStoryDefName);

            float storyEntryExtraHeight = node.nodeRole is StoryEntryRole storyMeasure
                ? 245f + (storyMeasure.requiredCompletedQuests.Count + storyMeasure.candidateSpawnQuests.Count) * 32f
                : 0f;
            float entryRangeExtraHeight = (node.nodeRole is CasualEntryRole or StoryEntryRole) ? 34f : 0f;

            float totalOptionsHeight = node.options.Sum(o => GetOptionCardHeight(GetOptionActionKind(o?.action) == EditorOptionActionKind.Back) + 10f);
            float contentHeight = 666f + storyEntryExtraHeight + entryRangeExtraHeight + totalOptionsHeight;
            Rect formOut = new Rect(rightRect.x + 14f, rightRect.y + 12f, rightRect.width - 28f, rightRect.height - 24f);
            Rect formView = new Rect(0f, 0f, formOut.width - 18f, Mathf.Max(formOut.height, contentHeight));
            Widgets.BeginScrollView(formOut, ref rightFormScroll, formView);

            float y = 0f;
            float changeStoryBtnW = MeasureLocWidth("RimNovel.Editor_Dialogues_ChangeDefInWeb", minWidth: 140f, maxWidth: 240f, extraPadding: 20f);
            NovelEditorTranslate.LabelWithTip(new Rect(0f, y, Mathf.Max(100f, formView.width - changeStoryBtnW - 10f), 24f), "RimNovel.Editor_Dialogues_LockedStoryDef", "RimNovel.Editor_Dialogues_LockedStoryDef_Tip", activeStoryDefName ?? string.Empty);
            if (NovelEditorTranslate.ButtonWithTip(new Rect(formView.width - changeStoryBtnW, y, changeStoryBtnW, 24f), "RimNovel.Editor_Dialogues_ChangeDefInWeb", "RimNovel.Editor_Dialogues_ChangeDefInWeb_Tip"))
                activeTab = NovelEditorTab.StoryWeb;
            y += 32f;

            y = DrawLabeledField(0f, formView.width, y, "RimNovel.Editor_Dialogues_DefName", "RimNovel.Editor_Dialogues_DefName_Tip", ref node.defName);

            float roleBtnW = MeasureTextWidth(
                NovelEditorTranslate.T("RimNovel.Editor_Dialogues_RoleValue", currentRoleKind.ToString()) + " ▾",
                minWidth: 180f,
                maxWidth: 280f,
                extraPadding: 24f);
            Rect roleBtnRect = new Rect(0f, y, roleBtnW, 26f);
            OpenEnumFloatMenu<NovelNodeRole>(roleBtnRect, currentRoleKind, val => { if (node.nodeRole.Kind != val) node.nodeRole = CreateNodeRoleConfig(val); }, val => NovelEditorTranslate.T("RimNovel.Editor_Dialogues_RoleValue", val.ToString()));
            NovelEditorTranslate.Tip(roleBtnRect, "RimNovel.Editor_Dialogues_Role_Tip");

            if (node.nodeRole is CasualEntryRole casualRole)
            {
                float topicLblW = MeasureLocWidth("RimNovel.Editor_Dialogues_Topic", minWidth: 48f, maxWidth: 120f, extraPadding: 8f);
                float topicMenuW = MeasureLocWidth("RimNovel.Editor_Dialogues_TopicsMenu", minWidth: 110f, maxWidth: 180f, extraPadding: 26f);
                float topicX = roleBtnRect.xMax + 10f;
                float casualTopicW = Mathf.Max(100f, formView.width - topicX - topicLblW - topicMenuW - 14f);

                NovelEditorTranslate.LabelWithTip(new Rect(topicX, y + 2f, topicLblW, 22f), "RimNovel.Editor_Dialogues_Topic", "RimNovel.Editor_Dialogues_Topic_Tip");
                Rect topicInputRect = new Rect(topicX + topicLblW + 4f, y, casualTopicW, 26f);
                casualRole.topicCategory = Widgets.TextField(topicInputRect, casualRole.topicCategory ?? string.Empty);
                NovelEditorTranslate.Tip(topicInputRect, "RimNovel.Editor_Dialogues_Topic_Tip");

                Rect topicMenuRect = new Rect(topicInputRect.xMax + 6f, y, topicMenuW, 26f);
                OpenExistingTopicFloatMenu(topicMenuRect, chosenTopic => casualRole.topicCategory = chosenTopic);
                NovelEditorTranslate.Tip(topicMenuRect, "RimNovel.Editor_Dialogues_TopicsMenu_Tip");
            }
            y += 34f;

            if (node.nodeRole is CasualEntryRole casualEntryRange)
            {
                float rangeLblW = MeasureLocWidth("RimNovel.Editor_Dialogues_EntryAlignmentRange", minWidth: 140f, maxWidth: 240f, extraPadding: 10f);
                Rect rangeRect = new Rect(0f, y, rangeLblW + 150f, 26f);
                casualEntryRange.requiredAlignmentRange = DrawFloatRangeRow(0f, y, rangeLblW, NovelEditorTranslate.T("RimNovel.Editor_Dialogues_EntryAlignmentRange"), casualEntryRange.requiredAlignmentRange);
                NovelEditorTranslate.Tip(rangeRect, "RimNovel.Editor_Dialogues_EntryAlignmentRange_Tip");
                y += 34f;
            }
            else if (node.nodeRole is StoryEntryRole storyEntryRange)
            {
                float rangeLblW = MeasureLocWidth("RimNovel.Editor_Dialogues_EntryAlignmentRange", minWidth: 140f, maxWidth: 240f, extraPadding: 10f);
                Rect rangeRect = new Rect(0f, y, rangeLblW + 150f, 26f);
                storyEntryRange.requiredAlignmentRange = DrawFloatRangeRow(0f, y, rangeLblW, NovelEditorTranslate.T("RimNovel.Editor_Dialogues_EntryAlignmentRange"), storyEntryRange.requiredAlignmentRange);
                NovelEditorTranslate.Tip(rangeRect, "RimNovel.Editor_Dialogues_EntryAlignmentRange_Tip");
                y += 34f;
            }

            if (node.nodeRole is StoryEntryRole entryCfg)
            {
                y = DrawStoryEntryGateBox(formView.width, y, entryCfg);
            }

            float halfW = (formView.width - 12f) * 0.5f;
            NovelEditorTranslate.LabelWithTip(new Rect(0f, y, halfW, 20f), "RimNovel.Editor_Dialogues_ReqDialogueFlag", "RimNovel.Editor_Dialogues_ReqDialogueFlag_Tip");
            Rect reqFlagFieldRect = new Rect(0f, y + 20f, halfW, 26f);
            node.flagGate.requiredFlag = Widgets.TextField(reqFlagFieldRect, node.flagGate.requiredFlag ?? string.Empty);
            NovelEditorTranslate.Tip(reqFlagFieldRect, "RimNovel.Editor_Dialogues_ReqDialogueFlag_Tip");

            NovelEditorTranslate.LabelWithTip(new Rect(halfW + 12f, y, halfW, 20f), "RimNovel.Editor_Dialogues_ForbidDialogueFlag", "RimNovel.Editor_Dialogues_ForbidDialogueFlag_Tip");
            Rect forbidFlagFieldRect = new Rect(halfW + 12f, y + 20f, halfW, 26f);
            node.flagGate.forbiddenFlag = Widgets.TextField(forbidFlagFieldRect, node.flagGate.forbiddenFlag ?? string.Empty);
            NovelEditorTranslate.Tip(forbidFlagFieldRect, "RimNovel.Editor_Dialogues_ForbidDialogueFlag_Tip");
            y += 54f;

            node.portraitPath = DrawPortraitImportRow(0f, formView.width, y, "RimNovel.Editor_Dialogues_DefaultPortrait", "RimNovel.Editor_Dialogues_DefaultPortrait_Tip", node.portraitPath, activeStoryDefName, "Default", matchingProfile, val => node.portraitPath = val);
            y += 54f;

            node.negativePortraitPath = DrawPortraitImportRow(0f, formView.width, y, "RimNovel.Editor_Dialogues_NegativePortrait", "RimNovel.Editor_Dialogues_NegativePortrait_Tip", node.negativePortraitPath, activeStoryDefName, "Negative", matchingProfile, val => node.negativePortraitPath = val);
            y += 54f;

            node.positivePortraitPath = DrawPortraitImportRow(0f, formView.width, y, "RimNovel.Editor_Dialogues_PositivePortrait", "RimNovel.Editor_Dialogues_PositivePortrait_Tip", node.positivePortraitPath, activeStoryDefName, "Positive", matchingProfile, val => node.positivePortraitPath = val);
            y += 54f;

            y = DrawLabeledField(0f, formView.width, y, "RimNovel.Editor_Dialogues_VoiceClip", "RimNovel.Editor_Dialogues_VoiceClip_Tip", ref node.voiceClipPath);

            NovelEditorTranslate.LabelWithTip(new Rect(0f, y, formView.width, 22f), "RimNovel.Editor_Dialogues_DialogueLine", "RimNovel.Editor_Dialogues_DialogueLine_Tip");
            y += 24f;

            Rect lineAreaRect = new Rect(0f, y, formView.width, 72f);
            node.dialogueText = Widgets.TextArea(lineAreaRect, node.dialogueText);
            NovelEditorTranslate.Tip(lineAreaRect, "RimNovel.Editor_Dialogues_DialogueLine_Tip");
            y += 82f;

            float addOptBtnW = MeasureLocWidth("RimNovel.Editor_Dialogues_AddOption", minWidth: 140f, maxWidth: 240f, extraPadding: 22f);
            float delNodeBtnW = MeasureLocWidth("RimNovel.Editor_Dialogues_DeleteNode", minWidth: 120f, maxWidth: 220f, extraPadding: 22f);

            if (NovelEditorTranslate.ButtonWithTip(new Rect(0f, y, addOptBtnW, 28f), "RimNovel.Editor_Dialogues_AddOption", "RimNovel.Editor_Dialogues_AddOption_Tip"))
            {
                node.options.Add(new NovelEditorOption
                {
                    optionText = NovelEditorTranslate.T("RimNovel.Editor_Dialogues_DefaultOptionText"),
                    action = new GoToNodeAction(),
                    flagGate = new NovelFlagGate()
                });
            }

            if (NovelEditorTranslate.ButtonWithTip(new Rect(addOptBtnW + 12f, y, delNodeBtnW, 28f), "RimNovel.Editor_Dialogues_DeleteNode", "RimNovel.Editor_Dialogues_DeleteNode_Tip"))
            {
                GlobalNovelAuthoringStore.Nodes.Remove(node);
                selectedNodeIndex = Mathf.Clamp(selectedNodeIndex, 0, Math.Max(0, filteredNodes.Count - 2));
                draggingOptionIndex = -1;
                draggingOptionDropIndex = -1;
                Widgets.EndScrollView();
                return;
            }
            y += 38f;

            DrawNodeOptionsList(formView.width, y, node, filteredNodes);

            Widgets.EndScrollView();
        }

        // --- StoryEntry Quest Gates ---

        private float DrawStoryEntryGateBox(float formWidth, float y, StoryEntryRole entryCfg)
        {
            float gateHeight = 230f + (entryCfg.requiredCompletedQuests.Count + entryCfg.candidateSpawnQuests.Count) * 32f;
            Rect gateBox = new Rect(0f, y, formWidth, gateHeight);
            Widgets.DrawBoxSolidWithOutline(gateBox, new Color(0.11f, 0.15f, 0.20f, 0.92f), new Color(0.32f, 0.52f, 0.72f), 1);

            float gx = gateBox.x + 10f;
            float gw = gateBox.width - 20f;
            float gy = gateBox.y + 8f;

            float logicBtnW = MeasureLocWidth("RimNovel.Editor_Dialogues_LogicAnd", minWidth: 145f, maxWidth: 220f, extraPadding: 26f);
            NovelEditorTranslate.LabelWithTip(new Rect(gx, gy, Mathf.Max(100f, gw - logicBtnW - 10f), 22f), "RimNovel.Editor_Dialogues_PrereqQuests", "RimNovel.Editor_Dialogues_PrereqQuests_Tip");
            Rect logicBtnRect = new Rect(gx + gw - logicBtnW, gy, logicBtnW, 24f);
            OpenEnumFloatMenu<StoryEntryPrerequisiteLogic>(logicBtnRect, entryCfg.prerequisiteLogic, val => entryCfg.prerequisiteLogic = val, val => val == StoryEntryPrerequisiteLogic.Or ? NovelEditorTranslate.T("RimNovel.Editor_Dialogues_LogicOr") : NovelEditorTranslate.T("RimNovel.Editor_Dialogues_LogicAnd"));
            NovelEditorTranslate.Tip(logicBtnRect, "RimNovel.Editor_Dialogues_PrereqLogic_Tip");
            gy += 26f;

            gy = DrawQuestListSection(
                gx, gw, gy,
                "RimNovel.Editor_Dialogues_PrereqQuests",
                "RimNovel.Editor_Dialogues_PrereqQuests_Tip",
                "RimNovel.Editor_Dialogues_PrereqQuestItem",
                "RimNovel.Editor_Dialogues_AddPrereqQuest_Tip",
                new Color(0.08f, 0.10f, 0.13f, 0.85f),
                newPrerequisiteQuestBuffer,
                val => newPrerequisiteQuestBuffer = val,
                entryCfg.requiredCompletedQuests);

            gy += 4f;

            gy = DrawQuestListSection(
                gx, gw, gy,
                "RimNovel.Editor_Dialogues_CandidateQuests",
                "RimNovel.Editor_Dialogues_CandidateQuests_Tip",
                "RimNovel.Editor_Dialogues_CandidateQuestItem",
                "RimNovel.Editor_Dialogues_AddCandidateQuest_Tip",
                new Color(0.08f, 0.12f, 0.16f, 0.85f),
                newCandidateQuestBuffer,
                val => newCandidateQuestBuffer = val,
                entryCfg.candidateSpawnQuests);

            const float daysFieldW = 70f;
            float startDaysLblW = MeasureLocWidth("RimNovel.Editor_Dialogues_MinDaysSinceStart", minWidth: 120f, maxWidth: 220f, extraPadding: 8f);
            float daysLblW = MeasureLocWidth("RimNovel.Editor_Dialogues_MinDaysSinceSuccess", minWidth: 160f, maxWidth: 260f, extraPadding: 8f);
            float allowFailedW = MeasureLocWidth("RimNovel.Editor_Dialogues_AllowWhenQuestFailed", minWidth: 140f, maxWidth: 230f, extraPadding: 28f);
            float repeatableW = MeasureLocWidth("RimNovel.Editor_Dialogues_AllowRepeatable", minWidth: 120f, maxWidth: 200f, extraPadding: 28f);

            NovelEditorTranslate.LabelWithTip(new Rect(gx, gy + 2f, startDaysLblW, 24f), "RimNovel.Editor_Dialogues_MinDaysSinceStart", "RimNovel.Editor_Dialogues_MinDaysSinceStart_Tip");
            Rect startDaysFieldRect = new Rect(gx + startDaysLblW + 4f, gy + 2f, daysFieldW, 24f);
            string startDaysStr = Widgets.TextField(startDaysFieldRect, entryCfg.conditionMinDaysSinceStart.ToString("0.##", CultureInfo.InvariantCulture));
            NovelEditorTranslate.Tip(startDaysFieldRect, "RimNovel.Editor_Dialogues_MinDaysSinceStart_Tip");
            entryCfg.conditionMinDaysSinceStart = ParseClampFloat(startDaysStr, entryCfg.conditionMinDaysSinceStart, 0f, float.MaxValue);
            gy += 30f;

            NovelEditorTranslate.LabelWithTip(new Rect(gx, gy + 2f, daysLblW, 24f), "RimNovel.Editor_Dialogues_MinDaysSinceSuccess", "RimNovel.Editor_Dialogues_MinDaysSinceSuccess_Tip");
            Rect daysFieldRect = new Rect(gx + daysLblW + 4f, gy + 2f, daysFieldW, 24f);
            string daysStr = Widgets.TextField(daysFieldRect, entryCfg.minDaysSinceQuestSuccess.ToString("0.##", CultureInfo.InvariantCulture));
            NovelEditorTranslate.Tip(daysFieldRect, "RimNovel.Editor_Dialogues_MinDaysSinceSuccess_Tip");
            entryCfg.minDaysSinceQuestSuccess = ParseClampFloat(daysStr, entryCfg.minDaysSinceQuestSuccess, 0f, float.MaxValue);

            float chk1X = daysFieldRect.xMax + 14f;
            NovelEditorTranslate.CheckboxWithTip(new Rect(chk1X, gy + 2f, allowFailedW, 24f), "RimNovel.Editor_Dialogues_AllowWhenQuestFailed", "RimNovel.Editor_Dialogues_AllowWhenQuestFailed_Tip", ref entryCfg.allowWhenQuestFailed);
            NovelEditorTranslate.CheckboxWithTip(new Rect(chk1X + allowFailedW + 10f, gy + 2f, repeatableW, 24f), "RimNovel.Editor_Dialogues_AllowRepeatable", "RimNovel.Editor_Dialogues_AllowRepeatable_Tip", ref entryCfg.allowRepeatable);

            return y + gateHeight + 10f;
        }

        // Draws an input + QuestScriptDef picker + add button and removable quest rows
        private float DrawQuestListSection(
            float gx,
            float gw,
            float gy,
            string titleKey,
            string tipKey,
            string itemKey,
            string addTipKey,
            Color rowColor,
            string buffer,
            Action<string> onBufferChanged,
            List<string> items)
        {
            NovelEditorTranslate.LabelWithTip(new Rect(gx, gy, gw, 22f), titleKey, tipKey);
            gy += 24f;

            string currentBuffer = buffer ?? string.Empty;
            string pickDisplay = currentBuffer.NullOrEmpty()
                ? NovelEditorTranslate.T("RimNovel.Editor_Common_SelectQuestScriptDef")
                : currentBuffer;
            float addBtnW = MeasureLocWidth("RimNovel.Editor_Common_Add", minWidth: 68f, maxWidth: 120f, extraPadding: 20f);
            const float gap = 6f;
            float maxPickW = Mathf.Max(160f, (gw - addBtnW - gap * 2f) * 0.62f);
            float pickBtnW = MeasureTextWidth(pickDisplay + " ▾", minWidth: 150f, maxWidth: maxPickW, extraPadding: 26f);
            float inputW = Mathf.Max(90f, gw - pickBtnW - addBtnW - gap * 2f);

            Rect inputRect = new Rect(gx, gy, inputW, 26f);
            string editedBuffer = Widgets.TextField(inputRect, currentBuffer);
            NovelEditorTranslate.Tip(inputRect, tipKey);
            if (editedBuffer != currentBuffer)
            {
                currentBuffer = editedBuffer;
                onBufferChanged?.Invoke(currentBuffer);
            }

            Rect pickRect = new Rect(gx + inputW + gap, gy, pickBtnW, 26f);
            OpenQuestScriptDefFloatMenu(pickRect, currentBuffer, chosenQuest =>
            {
                if (!chosenQuest.NullOrEmpty())
                {
                    onBufferChanged?.Invoke(chosenQuest);
                    GUIUtility.keyboardControl = 0;
                    GUI.changed = true;
                }
            });
            NovelEditorTranslate.Tip(pickRect, "RimNovel.Editor_Common_QuestPicker_Tip");

            if (NovelEditorTranslate.ButtonWithTip(new Rect(gx + inputW + gap + pickBtnW + gap, gy, addBtnW, 26f), "RimNovel.Editor_Common_Add", addTipKey))
            {
                string candidate = currentBuffer.Trim();
                if (!candidate.NullOrEmpty() && !items.Contains(candidate))
                {
                    items.Add(candidate);
                    onBufferChanged?.Invoke(string.Empty);
                }
            }
            gy += 32f;

            for (int i = items.Count - 1; i >= 0; i--)
            {
                Rect rowRect = new Rect(gx, gy, gw, 26f);
                Widgets.DrawBoxSolid(rowRect, rowColor);
                float rmBtnW = MeasureLocWidth("RimNovel.Editor_Common_Remove", minWidth: 66f, maxWidth: 110f, extraPadding: 18f);
                Rect lblRect = new Rect(rowRect.x + 8f, rowRect.y + 3f, Mathf.Max(80f, rowRect.width - rmBtnW - 16f), 20f);
                Widgets.Label(lblRect, NovelEditorTranslate.T(itemKey, items[i] ?? string.Empty));
                NovelEditorTranslate.Tip(lblRect, tipKey);

                if (NovelEditorTranslate.ButtonWithTip(new Rect(rowRect.xMax - rmBtnW - 4f, rowRect.y + 1f, rmBtnW, 24f), "RimNovel.Editor_Common_Remove", "RimNovel.Editor_Dialogues_RemoveQuest_Tip"))
                    items.RemoveAt(i);
                gy += 32f;
            }

            return gy;
        }

        // --- Options List, Drag Reordering & Option Cards ---

        private void DrawNodeOptionsList(float formWidth, float optionsStartY, NovelEditorNode node, List<NovelEditorNode> filteredNodes)
        {
            var optBoxes = new List<Rect>(node.options.Count);
            float cursorY = optionsStartY;
            for (int i = 0; i < node.options.Count; i++)
            {
                bool optIsBack = GetOptionActionKind(node.options[i]?.action) == EditorOptionActionKind.Back;
                float h = GetOptionCardHeight(optIsBack);
                optBoxes.Add(new Rect(0f, cursorY, formWidth, h));
                cursorY += h + 10f;
            }

            Event ev = Event.current;
            Vector2 localMouse = ev.mousePosition;

            UpdateOptionDragReorder(node.options, optBoxes, ev, localMouse);

            for (int i = 0; i < node.options.Count; i++)
            {
                if (!DrawOptionCard(node, filteredNodes, i, optBoxes[i], ev, localMouse))
                    break;
            }

            if (draggingOptionIndex >= 0 && draggingOptionIndex < node.options.Count && draggingOptionDropIndex >= 0)
            {
                float indicatorY = draggingOptionDropIndex < optBoxes.Count
                    ? optBoxes[draggingOptionDropIndex].y - 5f
                    : (optBoxes.Count > 0 ? optBoxes[optBoxes.Count - 1].yMax + 3f : optionsStartY);
                Widgets.DrawBoxSolid(new Rect(0f, indicatorY, formWidth, 4f), new Color(0.45f, 0.80f, 1f, 0.95f));

                NovelEditorOption draggedOpt = node.options[draggingOptionIndex];
                Rect ghostRect = new Rect(0f, localMouse.y - draggingOptionPointerOffset.y, formWidth, 42f);
                Widgets.DrawBoxSolidWithOutline(ghostRect, new Color(0.20f, 0.34f, 0.48f, 0.92f), new Color(0.60f, 0.85f, 1f, 1f), 1);
                Widgets.Label(new Rect(ghostRect.x + 12f, ghostRect.y + 10f, ghostRect.width - 24f, 22f), NovelEditorTranslate.T("RimNovel.Editor_Dialogues_MovingOption", (draggingOptionIndex + 1).ToString(), draggedOpt.optionText ?? string.Empty));
            }
        }

        // Computes insertion slot from pointer vertical center and commits option reordering on mouse release
        private void UpdateOptionDragReorder(List<NovelEditorOption> options, List<Rect> optBoxes, Event ev, Vector2 localMouse)
        {
            if (draggingOptionIndex < 0 || draggingOptionIndex >= options.Count) return;

            int dropIdx = options.Count;
            for (int i = 0; i < optBoxes.Count; i++)
            {
                if (localMouse.y < optBoxes[i].center.y)
                {
                    dropIdx = i;
                    break;
                }
            }
            draggingOptionDropIndex = dropIdx;

            if (ev.type == EventType.MouseDrag && ev.button == 0)
            {
                ev.Use();
            }
            else if (ev.type == EventType.MouseUp && ev.button == 0)
            {
                int sourceIdx = draggingOptionIndex;
                int targetIdx = draggingOptionDropIndex > sourceIdx ? draggingOptionDropIndex - 1 : draggingOptionDropIndex;
                draggingOptionIndex = -1;
                draggingOptionDropIndex = -1;
                ev.Use();

                if (sourceIdx != targetIdx)
                    MoveOption(options, sourceIdx, targetIdx);
            }
        }

        // Returns false if the option list was mutated mid-loop (such as removing an option) and iteration must stop
        private bool DrawOptionCard(NovelEditorNode node, List<NovelEditorNode> filteredNodes, int i, Rect optBox, Event ev, Vector2 localMouse)
        {
            NovelEditorOption opt = node.options[i];
            EditorOptionActionKind currentActionKind = GetOptionActionKind(opt.action);
            bool isBackAction = currentActionKind == EditorOptionActionKind.Back;

            bool isDraggingThis = i == draggingOptionIndex;

            Widgets.DrawBoxSolidWithOutline(
                optBox,
                isDraggingThis ? new Color(0.16f, 0.24f, 0.34f, 0.65f) : new Color(0.12f, 0.15f, 0.19f, 0.9f),
                isDraggingThis ? new Color(0.45f, 0.72f, 0.98f, 0.95f) : new Color(0.26f, 0.33f, 0.41f, 1f),
                isDraggingThis ? 2 : 1);

            Rect dragHandleRect = new Rect(optBox.x + 8f, optBox.y + 8f, 26f, 24f);
            Widgets.DrawBoxSolidWithOutline(dragHandleRect, new Color(0.18f, 0.22f, 0.28f, 0.95f), new Color(0.35f, 0.43f, 0.52f), 1);
            Widgets.Label(new Rect(dragHandleRect.x + 6f, dragHandleRect.y + 2f, 16f, 20f), "≡");
            NovelEditorTranslate.Tip(dragHandleRect, "RimNovel.Editor_Dialogues_OptionDrag_Tip");

            if (ev.type == EventType.MouseDown && ev.button == 0 && dragHandleRect.Contains(localMouse))
            {
                draggingOptionIndex = i;
                draggingOptionDropIndex = i;
                draggingOptionPointerOffset = localMouse - optBox.position;
                ev.Use();
            }

            float optLblW = MeasureLocWidth("RimNovel.Editor_Dialogues_OptionLabel", minWidth: 58f, maxWidth: 120f, extraPadding: 8f, (i + 1).ToString());
            float optRmBtnW = MeasureLocWidth("RimNovel.Editor_Common_Remove", minWidth: 66f, maxWidth: 110f, extraPadding: 18f);
            float optLblX = dragHandleRect.xMax + 6f;
            float optTxtX = optLblX + optLblW + 4f;
            float optTxtW = Mathf.Max(80f, optBox.xMax - 12f - optRmBtnW - optTxtX);

            NovelEditorTranslate.LabelWithTip(new Rect(optLblX, optBox.y + 8f, optLblW, 24f), "RimNovel.Editor_Dialogues_OptionLabel", "RimNovel.Editor_Dialogues_OptionText_Tip", (i + 1).ToString());
            Rect optTextRect = new Rect(optTxtX, optBox.y + 8f, optTxtW, 24f);
            opt.optionText = Widgets.TextField(optTextRect, opt.optionText);
            NovelEditorTranslate.Tip(optTextRect, "RimNovel.Editor_Dialogues_OptionText_Tip");

            if (NovelEditorTranslate.ButtonWithTip(new Rect(optBox.xMax - optRmBtnW - 8f, optBox.y + 8f, optRmBtnW, 24f), "RimNovel.Editor_Common_Remove", "RimNovel.Editor_Dialogues_RemoveOption_Tip"))
            {
                if (draggingOptionIndex == i)
                {
                    draggingOptionIndex = -1;
                    draggingOptionDropIndex = -1;
                }
                node.options.RemoveAt(i);
                return false;
            }

            float deltaLblW = MeasureLocWidth("RimNovel.Editor_Dialogues_AlignmentDelta", minWidth: 96f, maxWidth: 170f, extraPadding: 8f);
            const float deltaFieldW = 70f;
            float deltaX = optBox.x + 10f;
            float deltaFieldX = deltaX + deltaLblW + 4f;
            float actionBtnX = deltaFieldX + deltaFieldW + 12f;
            float actionBtnW = MeasureTextWidth(
                NovelEditorTranslate.T("RimNovel.Editor_Dialogues_ActionValue", currentActionKind.ToString()) + " ▾",
                minWidth: 150f,
                maxWidth: 240f,
                extraPadding: 24f);

            NovelEditorTranslate.LabelWithTip(new Rect(deltaX, optBox.y + 38f, deltaLblW, 24f), "RimNovel.Editor_Dialogues_AlignmentDelta", "RimNovel.Editor_Dialogues_AlignmentDelta_Tip");
            Rect deltaFieldRect = new Rect(deltaFieldX, optBox.y + 38f, deltaFieldW, 24f);
            string deltaStr = Widgets.TextField(deltaFieldRect, opt.alignmentDelta.ToString("0.##", CultureInfo.InvariantCulture));
            NovelEditorTranslate.Tip(deltaFieldRect, "RimNovel.Editor_Dialogues_AlignmentDelta_Tip");
            opt.alignmentDelta = ParseClampFloat(deltaStr, opt.alignmentDelta, -100f, 100f);

            Rect actionBtnRect = new Rect(actionBtnX, optBox.y + 38f, actionBtnW, 24f);
            OpenEnumFloatMenu<EditorOptionActionKind>(actionBtnRect, currentActionKind, val => opt.action = CreateOptionAction(val, opt.action), val => NovelEditorTranslate.T("RimNovel.Editor_Dialogues_ActionValue", val.ToString()));
            NovelEditorTranslate.Tip(actionBtnRect, "RimNovel.Editor_Dialogues_Action_Tip");

            if (!isBackAction)
            {
                float afterActionX = actionBtnRect.xMax + 10f;
                if (opt.action is GoToNodeAction goToAction)
                {
                    float nextLblW = MeasureLocWidth("RimNovel.Editor_Dialogues_NextNode", minWidth: 74f, maxWidth: 140f, extraPadding: 8f);
                    float nextBtnX = afterActionX + nextLblW + 4f;
                    float nextBtnW = Mathf.Max(90f, optBox.xMax - 10f - nextBtnX);

                    NovelEditorTranslate.LabelWithTip(new Rect(afterActionX, optBox.y + 38f, nextLblW, 24f), "RimNovel.Editor_Dialogues_NextNode", "RimNovel.Editor_Dialogues_NextNode_Tip");
                    Rect nextMenuRect = new Rect(nextBtnX, optBox.y + 38f, nextBtnW, 24f);
                    OpenNextNodeFloatMenu(nextMenuRect, activeStoryDefName, goToAction.nextDialogueDefName, chosenNext => goToAction.nextDialogueDefName = chosenNext);
                    NovelEditorTranslate.Tip(nextMenuRect, "RimNovel.Editor_Dialogues_NextNode_Tip");
                }
                else if (opt.action is StartTopicAction startTopicAction)
                {
                    float topicLblW = MeasureLocWidth("RimNovel.Editor_Dialogues_Topic", minWidth: 46f, maxWidth: 110f, extraPadding: 8f);
                    float topicMenuW = MeasureLocWidth("RimNovel.Editor_Dialogues_TopicsMenu", minWidth: 96f, maxWidth: 150f, extraPadding: 24f);
                    float topicFieldX = afterActionX + topicLblW + 4f;
                    float optTopicW = Mathf.Max(80f, optBox.xMax - 10f - topicMenuW - 6f - topicFieldX);

                    NovelEditorTranslate.LabelWithTip(new Rect(afterActionX, optBox.y + 40f, topicLblW, 20f), "RimNovel.Editor_Dialogues_Topic", "RimNovel.Editor_Dialogues_StartTopic_Tip");
                    Rect optTopicFieldRect = new Rect(topicFieldX, optBox.y + 38f, optTopicW, 24f);
                    startTopicAction.topicCategory = Widgets.TextField(optTopicFieldRect, startTopicAction.topicCategory ?? string.Empty);
                    NovelEditorTranslate.Tip(optTopicFieldRect, "RimNovel.Editor_Dialogues_StartTopic_Tip");

                    Rect optTopicMenuRect = new Rect(optTopicFieldRect.xMax + 6f, optBox.y + 38f, topicMenuW, 24f);
                    OpenExistingTopicFloatMenu(optTopicMenuRect, chosenTopic => startTopicAction.topicCategory = chosenTopic);
                    NovelEditorTranslate.Tip(optTopicMenuRect, "RimNovel.Editor_Dialogues_TopicsMenu_Tip");
                }

                // Equal dynamic width for Incident and Quest picker buttons based on current selection text
                float sharedRowLblW = Mathf.Max(
                    MeasureLocWidth("RimNovel.Editor_Dialogues_IncidentDef", minWidth: 90f, maxWidth: 150f, extraPadding: 8f),
                    MeasureLocWidth("RimNovel.Editor_Dialogues_QuestDef", minWidth: 90f, maxWidth: 150f, extraPadding: 8f));

                string incDisplayText = opt.incidentDefName.NullOrEmpty()
                    ? NovelEditorTranslate.T("RimNovel.Editor_Common_SelectIncidentDef")
                    : opt.incidentDefName;
                string questDisplayText = opt.questScriptDefName.NullOrEmpty()
                    ? NovelEditorTranslate.T("RimNovel.Editor_Common_SelectQuestScriptDef")
                    : opt.questScriptDefName;

                float maxPickerAllowedW = Mathf.Max(160f, (optBox.width - 20f - sharedRowLblW - 4f) * 0.62f);
                float sharedPickerW = Mathf.Max(
                    MeasureTextWidth(incDisplayText + " ▾", minWidth: 150f, maxWidth: maxPickerAllowedW, extraPadding: 26f),
                    MeasureTextWidth(questDisplayText + " ▾", minWidth: 150f, maxWidth: maxPickerAllowedW, extraPadding: 26f));

                const float sharedGap = 6f;
                float sharedFieldX = optBox.x + 10f + sharedRowLblW + 4f;
                float sharedFieldW = Mathf.Max(90f, optBox.width - 20f - sharedRowLblW - 4f - sharedPickerW - sharedGap);

                NovelEditorTranslate.LabelWithTip(new Rect(optBox.x + 10f, optBox.y + 70f, sharedRowLblW, 24f), "RimNovel.Editor_Dialogues_IncidentDef", "RimNovel.Editor_Dialogues_IncidentDef_Tip");
                Rect incFieldRect = new Rect(sharedFieldX, optBox.y + 70f, sharedFieldW, 24f);
                opt.incidentDefName = Widgets.TextField(incFieldRect, opt.incidentDefName ?? string.Empty);
                NovelEditorTranslate.Tip(incFieldRect, "RimNovel.Editor_Dialogues_IncidentDef_Tip");

                Rect incMenuRect = new Rect(incFieldRect.xMax + sharedGap, optBox.y + 70f, sharedPickerW, 24f);
                OpenIncidentDefFloatMenu(incMenuRect, opt.incidentDefName, chosenInc => opt.incidentDefName = chosenInc);
                NovelEditorTranslate.Tip(incMenuRect, "RimNovel.Editor_Common_IncidentPicker_Tip");

                NovelEditorTranslate.LabelWithTip(new Rect(optBox.x + 10f, optBox.y + 102f, sharedRowLblW, 24f), "RimNovel.Editor_Dialogues_QuestDef", "RimNovel.Editor_Dialogues_QuestDef_Tip");
                Rect questFieldRect = new Rect(sharedFieldX, optBox.y + 102f, sharedFieldW, 24f);
                opt.questScriptDefName = Widgets.TextField(questFieldRect, opt.questScriptDefName ?? string.Empty);
                NovelEditorTranslate.Tip(questFieldRect, "RimNovel.Editor_Dialogues_QuestDef_Tip");

                Rect questPickRect = new Rect(questFieldRect.xMax + sharedGap, optBox.y + 102f, sharedPickerW, 24f);
                OpenQuestScriptDefFloatMenu(questPickRect, opt.questScriptDefName, chosenQuest => opt.questScriptDefName = chosenQuest);
                NovelEditorTranslate.Tip(questPickRect, "RimNovel.Editor_Common_QuestPicker_Tip");

                float setFlagLblW = MeasureLocWidth("RimNovel.Editor_Dialogues_SetFlag", minWidth: 70f, maxWidth: 120f, extraPadding: 8f);
                float clrFlagLblW = MeasureLocWidth("RimNovel.Editor_Dialogues_ClearFlag", minWidth: 75f, maxWidth: 125f, extraPadding: 8f);
                float reqFlagLblW = MeasureLocWidth("RimNovel.Editor_Dialogues_ReqFlag", minWidth: 68f, maxWidth: 115f, extraPadding: 8f);
                float flagRowW = optBox.width - 20f;
                float flagColW = Mathf.Max(140f, (flagRowW - (setFlagLblW + clrFlagLblW + reqFlagLblW + 28f)) / 3f);

                float f1LblX = optBox.x + 10f;
                float f1InpX = f1LblX + setFlagLblW + 4f;
                float f2LblX = f1InpX + flagColW + 10f;
                float f2InpX = f2LblX + clrFlagLblW + 4f;
                float f3LblX = f2InpX + flagColW + 10f;
                float f3InpX = f3LblX + reqFlagLblW + 4f;

                NovelEditorTranslate.LabelWithTip(new Rect(f1LblX, optBox.y + 134f, setFlagLblW, 24f), "RimNovel.Editor_Dialogues_SetFlag", "RimNovel.Editor_Dialogues_SetFlag_Tip");
                Rect setFlagFieldRect = new Rect(f1InpX, optBox.y + 134f, flagColW, 24f);
                opt.setDialogueFlag = Widgets.TextField(setFlagFieldRect, opt.setDialogueFlag ?? string.Empty);
                NovelEditorTranslate.Tip(setFlagFieldRect, "RimNovel.Editor_Dialogues_SetFlag_Tip");

                NovelEditorTranslate.LabelWithTip(new Rect(f2LblX, optBox.y + 134f, clrFlagLblW, 24f), "RimNovel.Editor_Dialogues_ClearFlag", "RimNovel.Editor_Dialogues_ClearFlag_Tip");
                Rect clrFlagFieldRect = new Rect(f2InpX, optBox.y + 134f, flagColW, 24f);
                opt.clearDialogueFlag = Widgets.TextField(clrFlagFieldRect, opt.clearDialogueFlag ?? string.Empty);
                NovelEditorTranslate.Tip(clrFlagFieldRect, "RimNovel.Editor_Dialogues_ClearFlag_Tip");

                NovelEditorTranslate.LabelWithTip(new Rect(f3LblX, optBox.y + 134f, reqFlagLblW, 24f), "RimNovel.Editor_Dialogues_ReqFlag", "RimNovel.Editor_Dialogues_ReqFlag_Tip");
                Rect optReqFlagRect = new Rect(f3InpX, optBox.y + 134f, Mathf.Max(80f, optBox.xMax - 10f - f3InpX), 24f);
                opt.flagGate.requiredFlag = Widgets.TextField(optReqFlagRect, opt.flagGate.requiredFlag ?? string.Empty);
                NovelEditorTranslate.Tip(optReqFlagRect, "RimNovel.Editor_Dialogues_ReqFlag_Tip");

                float iconLblW = MeasureLocWidth("RimNovel.Editor_Dialogues_IconPath", minWidth: 82f, maxWidth: 140f, extraPadding: 8f);
                float iconInpX = optBox.x + 10f + iconLblW + 4f;
                float iconFieldW = Mathf.Max(110f, optBox.xMax - 10f - iconInpX);

                NovelEditorTranslate.LabelWithTip(new Rect(optBox.x + 10f, optBox.y + 166f, iconLblW, 24f), "RimNovel.Editor_Dialogues_IconPath", "RimNovel.Editor_Dialogues_IconPath_Tip");
                Rect iconFieldRect = new Rect(iconInpX, optBox.y + 166f, iconFieldW, 24f);
                opt.iconPath = Widgets.TextField(iconFieldRect, opt.iconPath ?? string.Empty);
                NovelEditorTranslate.Tip(iconFieldRect, "RimNovel.Editor_Dialogues_IconPath_Tip");

                float dailyChkW = MeasureLocWidth("RimNovel.Editor_Dialogues_ConsumeDailyChat", minWidth: 150f, maxWidth: 230f, extraPadding: 28f);
                float reqRangeLblW = MeasureLocWidth("RimNovel.Editor_Dialogues_ReqRange", minWidth: 74f, maxWidth: 130f, extraPadding: 8f);
                float reqRangeX = optBox.x + 10f + dailyChkW + 14f;
                Rect reqRangeRect = new Rect(reqRangeX, optBox.y + 198f, reqRangeLblW + 140f, 24f);

                NovelEditorTranslate.CheckboxWithTip(new Rect(optBox.x + 10f, optBox.y + 198f, dailyChkW, 24f), "RimNovel.Editor_Dialogues_ConsumeDailyChat", "RimNovel.Editor_Dialogues_ConsumeDailyChat_Tip", ref opt.consumeCasualCooldown);
                opt.requiredAlignmentRange = DrawFloatRangeRow(reqRangeX, optBox.y + 198f, reqRangeLblW, NovelEditorTranslate.T("RimNovel.Editor_Dialogues_ReqRange"), opt.requiredAlignmentRange);
                NovelEditorTranslate.Tip(reqRangeRect, "RimNovel.Editor_Dialogues_ReqRange_Tip");
            }
            else
            {
                // Back action hides non-back fields while keeping Icon Path label visible; card stays 104px tall
                float backIconLblW = MeasureLocWidth("RimNovel.Editor_Dialogues_IconPath", minWidth: 82f, maxWidth: 140f, extraPadding: 8f);
                float backIconInpX = optBox.x + 10f + backIconLblW + 4f;
                float backIconW = Mathf.Max(110f, optBox.xMax - 10f - backIconInpX);

                NovelEditorTranslate.LabelWithTip(new Rect(optBox.x + 10f, optBox.y + 70f, backIconLblW, 24f), "RimNovel.Editor_Dialogues_IconPath", "RimNovel.Editor_Dialogues_IconPath_Tip");
                Rect compactIconRect = new Rect(backIconInpX, optBox.y + 70f, backIconW, 24f);
                opt.iconPath = Widgets.TextField(compactIconRect, opt.iconPath ?? string.Empty);
                NovelEditorTranslate.Tip(compactIconRect, "RimNovel.Editor_Dialogues_IconPath_Tip");
            }

            return true;
        }
    }
}
