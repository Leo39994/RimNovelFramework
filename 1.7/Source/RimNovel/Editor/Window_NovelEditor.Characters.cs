using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimNovelFramework
{
    // Characters tab: NovelStoryDef identity/thresholds/tier keys, target assignments, initial flags, tier portraits, and greeting pool definitions
    public partial class Window_NovelEditor
    {
        // --- Selection Indices & Temporary Input Buffers ---

        private int selectedAssignmentIndex = 0;
        private int selectedGreetingPoolIndex = 0;

        private string newInitialFlagBuffer = string.Empty;

        // Buffers for creating a new greeting pool and appending a greeting entry row
        private string newGreetingPoolDefNameBuffer = string.Empty;
        private string newGreetingPoolStoryDefBuffer = string.Empty;
        private string newGreetingTextKeyBuffer = string.Empty;
        private FloatRange newGreetingRangeBuffer = new FloatRange(-100f, 100f);

        // --- Characters Tab & Profile Form ---

        private void DrawCharactersTab(Rect rect)
        {
            Rect leftRect = new Rect(rect.x, rect.y, 280f, rect.height);
            Rect rightRect = new Rect(rect.x + 292f, rect.y, rect.width - 292f, rect.height);

            Widgets.DrawBoxSolidWithOutline(leftRect, new Color(0.09f, 0.11f, 0.14f, 0.9f), new Color(0.22f, 0.28f, 0.35f), 1);
            Widgets.DrawBoxSolidWithOutline(rightRect, new Color(0.09f, 0.11f, 0.14f, 0.9f), new Color(0.22f, 0.28f, 0.35f), 1);

            if (NovelEditorTranslate.ButtonWithTip(new Rect(leftRect.x + 10f, leftRect.y + 10f, leftRect.width - 20f, 28f), "RimNovel.Editor_Characters_NewProfile", "RimNovel.Editor_Characters_NewProfile_Tip"))
            {
                string nextStoryDef = $"CustomStory_{GlobalNovelAuthoringStore.Profiles.Count + 1}";
                GlobalNovelAuthoringStore.Profiles.Add(new NovelEditorCharacterProfile
                {
                    storyDefName = nextStoryDef,
                    fixedName = NovelEditorTranslate.T("RimNovel.Editor_Characters_DefaultDisplayName")
                });
                selectedProfileIndex = GlobalNovelAuthoringStore.Profiles.Count - 1;
                newGreetingPoolStoryDefBuffer = nextStoryDef;
                SwitchActiveStoryDefName(nextStoryDef);
            }

            Rect listOut = new Rect(leftRect.x + 8f, leftRect.y + 46f, leftRect.width - 16f, leftRect.height - 54f);
            Rect listView = new Rect(0f, 0f, listOut.width - 18f, Mathf.Max(listOut.height, GlobalNovelAuthoringStore.Profiles.Count * 38f));
            Widgets.BeginScrollView(listOut, ref leftListScroll, listView);
            for (int i = 0; i < GlobalNovelAuthoringStore.Profiles.Count; i++)
            {
                NovelEditorCharacterProfile p = GlobalNovelAuthoringStore.Profiles[i];
                Rect row = new Rect(0f, i * 38f, listView.width, 34f);
                if (i == selectedProfileIndex)
                    Widgets.DrawBoxSolid(row, new Color(0.18f, 0.30f, 0.42f, 0.85f));
                string labelName = !p.fixedName.NullOrEmpty() ? p.fixedName : NovelEditorTranslate.T("RimNovel.Editor_Characters_UnnamedTag");
                string title = string.IsNullOrEmpty(p.storyDefName)
                    ? labelName
                    : $"{labelName} [{p.storyDefName}]";
                if (Widgets.ButtonText(row, title, drawBackground: false))
                {
                    selectedProfileIndex = i;
                    if (!p.storyDefName.NullOrEmpty())
                    {
                        newGreetingPoolStoryDefBuffer = p.storyDefName;
                        SwitchActiveStoryDefName(p.storyDefName);
                    }
                }
                NovelEditorTranslate.Tip(row, "RimNovel.Editor_Characters_ListItem_Tip", labelName, p.storyDefName ?? string.Empty, "3");
            }
            Widgets.EndScrollView();

            if (GlobalNovelAuthoringStore.Profiles.Count == 0) return;
            selectedProfileIndex = Mathf.Clamp(selectedProfileIndex, 0, GlobalNovelAuthoringStore.Profiles.Count - 1);
            NovelEditorCharacterProfile profile = GlobalNovelAuthoringStore.Profiles[selectedProfileIndex];
            profile.initialFlags ??= new List<string>();

            List<NovelGreetingPoolDef> pools = GlobalNovelAuthoringStore.GreetingPools;
            selectedGreetingPoolIndex = pools.Count > 0 ? Mathf.Clamp(selectedGreetingPoolIndex, 0, pools.Count - 1) : 0;
            int activePoolEntryCount = pools.Count > 0 ? (pools[selectedGreetingPoolIndex]?.greetings?.Count ?? 0) : 0;
            int assignmentCount = GlobalNovelAuthoringStore.TargetAssignments.Count;

            float estimatedHeight = 1560f
                + profile.initialFlags.Count * 30f
                + assignmentCount * 32f
                + pools.Count * 34f
                + activePoolEntryCount * 42f;
            Rect formOut = new Rect(rightRect.x + 14f, rightRect.y + 12f, rightRect.width - 28f, rightRect.height - 24f);
            Rect formView = new Rect(0f, 0f, formOut.width - 18f, Mathf.Max(formOut.height, estimatedHeight));
            Widgets.BeginScrollView(formOut, ref rightFormScroll, formView);

            float y = 0f;
            float storyLblW = MeasureLocWidth("RimNovel.Editor_Characters_StoryDef", minWidth: 120f, maxWidth: formView.width, extraPadding: 8f);
            NovelEditorTranslate.LabelWithTip(new Rect(0f, y, storyLblW, 20f), "RimNovel.Editor_Characters_StoryDef", "RimNovel.Editor_Characters_StoryDef_Tip");
            float storyMenuW = MeasureTextWidth((profile.storyDefName.NullOrEmpty() ? NovelEditorTranslate.T("RimNovel.Editor_Common_SelectStoryDef") : profile.storyDefName) + " ▾", minWidth: 180f, maxWidth: 320f, extraPadding: 26f);
            Rect storyMenuRect = new Rect(0f, y + 20f, storyMenuW, 28f);
            OpenStoryDefFloatMenu(storyMenuRect, profile.storyDefName, chosenStory =>
            {
                profile.storyDefName = chosenStory;
                newGreetingPoolStoryDefBuffer = chosenStory;
                SwitchActiveStoryDefName(chosenStory);
            });
            NovelEditorTranslate.Tip(storyMenuRect, "RimNovel.Editor_Characters_StoryDef_Tip");
            y += 56f;

            y = DrawLabeledField(0f, formView.width, y, "RimNovel.Editor_StoryDef_FixedName", "RimNovel.Editor_StoryDef_FixedName_Tip", ref profile.fixedName);
            y = DrawLabeledField(0f, formView.width, y, "RimNovel.Editor_StoryDef_AlignmentLabelKey", "RimNovel.Editor_StoryDef_AlignmentLabelKey_Tip", ref profile.alignmentLabel);
            y = DrawLabeledField(0f, formView.width, y, "RimNovel.Editor_StoryDef_NegativeTierKey", "RimNovel.Editor_StoryDef_NegativeTierKey_Tip", ref profile.negativeTierLabel);
            y = DrawLabeledField(0f, formView.width, y, "RimNovel.Editor_StoryDef_NeutralTierKey", "RimNovel.Editor_StoryDef_NeutralTierKey_Tip", ref profile.neutralTierLabel);
            y = DrawLabeledField(0f, formView.width, y, "RimNovel.Editor_StoryDef_PositiveTierKey", "RimNovel.Editor_StoryDef_PositiveTierKey_Tip", ref profile.positiveTierLabel);

            // Thresholds & Casual Cooldown row
            const float numFieldW = 72f;
            float negThLblW = MeasureLocWidth("RimNovel.Editor_Characters_NegThresholdLabel", minWidth: 110f, maxWidth: 180f, extraPadding: 6f);
            float posThLblW = MeasureLocWidth("RimNovel.Editor_Characters_PosThresholdLabel", minWidth: 110f, maxWidth: 180f, extraPadding: 6f);
            float cdLblW = MeasureLocWidth("RimNovel.Editor_Characters_CasualCooldownLabel", minWidth: 120f, maxWidth: 190f, extraPadding: 6f);

            float curX = 0f;
            Widgets.Label(new Rect(curX, y + 2f, negThLblW, 22f), NovelEditorTranslate.T("RimNovel.Editor_Characters_NegThresholdLabel"));
            curX += negThLblW + 4f;
            profile.negativeThreshold = DrawFloatField(new Rect(curX, y, numFieldW, 24f), profile.negativeThreshold, "RimNovel.Editor_StoryDef_NegativeThreshold_Tip", -100f);
            curX += numFieldW + 14f;

            Widgets.Label(new Rect(curX, y + 2f, posThLblW, 22f), NovelEditorTranslate.T("RimNovel.Editor_Characters_PosThresholdLabel"));
            curX += posThLblW + 4f;
            profile.positiveThreshold = DrawFloatField(new Rect(curX, y, numFieldW, 24f), profile.positiveThreshold, "RimNovel.Editor_StoryDef_PositiveThreshold_Tip", -100f);
            curX += numFieldW + 14f;

            Widgets.Label(new Rect(curX, y + 2f, cdLblW, 22f), NovelEditorTranslate.T("RimNovel.Editor_Characters_CasualCooldownLabel"));
            curX += cdLblW + 4f;
            string cdRaw = Widgets.TextField(new Rect(curX, y, numFieldW, 24f), Math.Max(0, profile.casualCooldownDays).ToString());
            if (int.TryParse(cdRaw?.Trim(), out int parsedCd))
                profile.casualCooldownDays = Math.Max(0, parsedCd);
            y += 34f;

            // Target Assignments section merged from former Targets tab
            y += 6f;
            Widgets.DrawLineHorizontal(0f, y, formView.width);
            y += 12f;
            y = DrawTargetAssignmentsSection(0f, formView.width, y, profile.storyDefName);

            // Initial Flags section
            Widgets.Label(new Rect(0f, y, formView.width, 22f), NovelEditorTranslate.T("RimNovel.Editor_Characters_InitialFlagsLabel"));
            y += 24f;

            float addFlagW = MeasureLocWidth("RimNovel.Editor_Common_Add", minWidth: 68f, maxWidth: 110f, extraPadding: 18f);
            Rect flagInpRect = new Rect(0f, y, Mathf.Max(120f, formView.width - addFlagW - 6f), 26f);
            newInitialFlagBuffer = Widgets.TextField(flagInpRect, newInitialFlagBuffer ?? string.Empty);
            if (Widgets.ButtonText(new Rect(flagInpRect.xMax + 6f, y, addFlagW, 26f), NovelEditorTranslate.T("RimNovel.Editor_Common_Add")))
            {
                string trimmedFlag = newInitialFlagBuffer?.Trim();
                if (!trimmedFlag.NullOrEmpty() && !profile.initialFlags.Contains(trimmedFlag))
                {
                    profile.initialFlags.Add(trimmedFlag);
                    newInitialFlagBuffer = string.Empty;
                }
            }
            y += 32f;

            for (int fIdx = profile.initialFlags.Count - 1; fIdx >= 0; fIdx--)
            {
                Rect fRow = new Rect(0f, y, formView.width, 26f);
                Widgets.DrawBoxSolid(fRow, new Color(0.12f, 0.15f, 0.19f, 0.85f));
                float rmFlagW = MeasureLocWidth("RimNovel.Editor_Common_Remove", minWidth: 66f, maxWidth: 110f, extraPadding: 16f);
                Widgets.Label(new Rect(fRow.x + 8f, fRow.y + 3f, Mathf.Max(80f, fRow.width - rmFlagW - 16f), 20f), profile.initialFlags[fIdx] ?? string.Empty);
                if (Widgets.ButtonText(new Rect(fRow.xMax - rmFlagW - 4f, fRow.y + 1f, rmFlagW, 24f), NovelEditorTranslate.T("RimNovel.Editor_Common_Remove")))
                    profile.initialFlags.RemoveAt(fIdx);
                y += 30f;
            }

            y += 10f;
            float poolTitleW = MeasureLocWidth("RimNovel.Editor_Characters_PortraitPool", minWidth: 140f, maxWidth: formView.width, extraPadding: 8f);
            NovelEditorTranslate.LabelWithTip(new Rect(0f, y, poolTitleW, 24f), "RimNovel.Editor_Characters_PortraitPool", "RimNovel.Editor_Characters_PortraitPool_Tip");
            y += 26f;

            y = DrawPortraitSlotRow(0f, formView.width, y, "Default", NovelEditorTranslate.T("RimNovel.Editor_Characters_PortraitDefaultLabel"), profile);
            y = DrawPortraitSlotRow(0f, formView.width, y, "Negative", NovelEditorTranslate.T("RimNovel.Editor_Characters_PortraitNegativeLabel"), profile);
            y = DrawPortraitSlotRow(0f, formView.width, y, "Positive", NovelEditorTranslate.T("RimNovel.Editor_Characters_PortraitPositiveLabel"), profile);

            y += 14f;
            Widgets.DrawLineHorizontal(0f, y, formView.width);
            y += 12f;

            y = DrawGreetingPoolsSection(0f, formView.width, y, profile.storyDefName);

            if (GlobalNovelAuthoringStore.Profiles.Count > 1)
            {
                float delProfileW = MeasureLocWidth("RimNovel.Editor_Characters_DeleteProfile", minWidth: 140f, maxWidth: 230f, extraPadding: 22f);
                if (NovelEditorTranslate.ButtonWithTip(new Rect(0f, y + 12f, delProfileW, 28f), "RimNovel.Editor_Characters_DeleteProfile", "RimNovel.Editor_Characters_DeleteProfile_Tip"))
                {
                    GlobalNovelAuthoringStore.Profiles.RemoveAt(selectedProfileIndex);
                    selectedProfileIndex = Mathf.Clamp(selectedProfileIndex, 0, Math.Max(0, GlobalNovelAuthoringStore.Profiles.Count - 1));
                    EnsureActiveStoryDefName();
                }
            }

            Widgets.EndScrollView();
        }

        // --- Target Assignments ---

        private float DrawTargetAssignmentsSection(float x, float width, float y, string profileStoryDefName)
        {
            List<NovelTargetAssignment> assignments = GlobalNovelAuthoringStore.TargetAssignments;
            string currentStory = profileStoryDefName?.Trim() ?? string.Empty;

            float titleW = MeasureTextWidth(NovelEditorTranslate.T("RimNovel.Editor_Characters_TargetAssignmentsTitle"), minWidth: 160f, maxWidth: width, extraPadding: 10f, font: GameFont.Medium);
            Text.Font = GameFont.Medium;
            NovelEditorTranslate.LabelWithTip(new Rect(x, y, titleW, 26f), "RimNovel.Editor_Characters_TargetAssignmentsTitle", "RimNovel.Editor_Characters_TargetAssignmentsTitle_Tip");
            Text.Font = GameFont.Small;
            y += 30f;

            float addAssignW = MeasureLocWidth("RimNovel.Editor_Characters_NewTargetAssignment", minWidth: 150f, maxWidth: 250f, extraPadding: 22f);
            if (NovelEditorTranslate.ButtonWithTip(new Rect(x, y, addAssignW, 28f), "RimNovel.Editor_Characters_NewTargetAssignment", "RimNovel.Editor_Characters_NewTargetAssignment_Tip"))
            {
                assignments.Add(new NovelTargetAssignment
                {
                    assignmentId = $"Target_{assignments.Count + 1}",
                    scope = NovelAssignmentScope.PawnKind,
                    targetDefOrThingId = "Colonist",
                    targetLabelSnapshot = "Colonist",
                    storyDefName = currentStory
                });
                selectedAssignmentIndex = assignments.Count - 1;
            }
            y += 34f;

            if (assignments.Count == 0)
            {
                float emptyW = MeasureLocWidth("RimNovel.Editor_Characters_NoTargetAssignments", minWidth: 160f, maxWidth: width, extraPadding: 8f);
                NovelEditorTranslate.LabelWithTip(new Rect(x, y, emptyW, 24f), "RimNovel.Editor_Characters_NoTargetAssignments", "RimNovel.Editor_Characters_NewTargetAssignment_Tip");
                return y + 30f;
            }

            selectedAssignmentIndex = Mathf.Clamp(selectedAssignmentIndex, 0, assignments.Count - 1);

            for (int i = 0; i < assignments.Count; i++)
            {
                NovelTargetAssignment a = assignments[i];
                if (a == null) continue;
                Rect itemRect = new Rect(x, y, width, 28f);
                if (i == selectedAssignmentIndex)
                    Widgets.DrawBoxSolid(itemRect, new Color(0.18f, 0.30f, 0.42f, 0.85f));
                string stateLabel = NovelEditorTranslate.T(
                    a.enabled ? "RimNovel.Editor_Characters_StateEnabled" : "RimNovel.Editor_Characters_StateDisabled");
                string summary = NovelEditorTranslate.T(
                    "RimNovel.Editor_Characters_TargetSummary",
                    a.scope.ToString(),
                    a.targetLabelSnapshot ?? a.targetDefOrThingId ?? string.Empty,
                    a.storyDefName ?? string.Empty,
                    stateLabel);
                if (Widgets.ButtonText(itemRect, summary, drawBackground: false))
                    selectedAssignmentIndex = i;
                NovelEditorTranslate.Tip(itemRect, "RimNovel.Editor_Characters_TargetListItem_Tip", a.assignmentId ?? string.Empty, a.scope.ToString(), a.targetDefOrThingId ?? string.Empty, a.storyDefName ?? string.Empty);
                y += 32f;
            }

            NovelTargetAssignment activeAssign = assignments[selectedAssignmentIndex];
            if (activeAssign == null) return y;

            y += 4f;
            const float detailBoxH = 228f;
            Rect boxRect = new Rect(x, y, width, detailBoxH);
            Widgets.DrawBoxSolidWithOutline(boxRect, new Color(0.11f, 0.14f, 0.18f, 0.92f), new Color(0.26f, 0.34f, 0.42f), 1);

            float bx = boxRect.x + 10f;
            float bw = boxRect.width - 20f;
            float by = boxRect.y + 8f;

            float enabledW = MeasureLocWidth("RimNovel.Editor_Characters_TargetEnabled", minWidth: 110f, maxWidth: 180f, extraPadding: 26f);
            float syncW = MeasureLocWidth("RimNovel.Editor_Characters_SyncStoryAcrossPawns", minWidth: 150f, maxWidth: 240f, extraPadding: 26f);
            float delAssignW = MeasureLocWidth("RimNovel.Editor_Common_Delete", minWidth: 78f, maxWidth: 125f, extraPadding: 18f);

            NovelEditorTranslate.CheckboxWithTip(new Rect(bx, by, enabledW, 24f), "RimNovel.Editor_Characters_TargetEnabled", "RimNovel.Editor_Characters_TargetEnabled_Tip", ref activeAssign.enabled);
            NovelEditorTranslate.CheckboxWithTip(new Rect(bx + enabledW + 12f, by, syncW, 24f), "RimNovel.Editor_Characters_SyncStoryAcrossPawns", "RimNovel.Editor_Characters_SyncStoryAcrossPawns_Tip", ref activeAssign.syncStoryAcrossPawns);

            if (NovelEditorTranslate.ButtonWithTip(new Rect(bx + bw - delAssignW, by, delAssignW, 24f), "RimNovel.Editor_Common_Delete", "RimNovel.Editor_Characters_DeleteTargetAssignment_Tip"))
            {
                assignments.RemoveAt(selectedAssignmentIndex);
                selectedAssignmentIndex = Mathf.Clamp(selectedAssignmentIndex, 0, Math.Max(0, assignments.Count - 1));
                return boxRect.yMax + 8f;
            }
            by += 32f;

            float scopeBtnW = MeasureTextWidth(NovelEditorTranslate.T("RimNovel.Editor_Characters_AssignmentScopeValue", activeAssign.scope.ToString()) + " ▾", minWidth: 180f, maxWidth: 300f, extraPadding: 24f);
            Rect scopeRect = new Rect(bx, by, scopeBtnW, 26f);
            OpenEnumFloatMenu<NovelAssignmentScope>(scopeRect, activeAssign.scope, val => activeAssign.scope = val, val => NovelEditorTranslate.T("RimNovel.Editor_Characters_AssignmentScopeValue", val.ToString()));
            NovelEditorTranslate.Tip(scopeRect, "RimNovel.Editor_Characters_AssignmentScope_Tip");

            string pickerKey = activeAssign.scope == NovelAssignmentScope.PawnKind
                ? "RimNovel.Editor_Characters_SelectPawnKind"
                : activeAssign.scope == NovelAssignmentScope.RaceThingDef
                    ? "RimNovel.Editor_Characters_SelectRaceThingDef"
                    : "RimNovel.Editor_Characters_SelectSpawnedPawn";
            float pickerW = MeasureLocWidth(pickerKey, minWidth: 170f, maxWidth: Mathf.Max(170f, bx + bw - scopeRect.xMax - 8f), extraPadding: 22f);
            Rect pickerRect = new Rect(bx + bw - pickerW, by, pickerW, 26f);

            // Adapts the target picker menu to PawnKindDef, race ThingDef, or currently spawned map Pawns
            if (activeAssign.scope == NovelAssignmentScope.PawnKind)
            {
                DrawTargetScopePickerButton(
                    pickerRect,
                    "RimNovel.Editor_Characters_SelectPawnKind",
                    "RimNovel.Editor_Characters_SelectPawnKind_Tip",
                    DefDatabase<PawnKindDef>.AllDefsListForReading.Where(k => k?.race != null).OrderBy(k => k.defName),
                    k => k.defName,
                    k => k.LabelCap.NullOrEmpty() ? k.defName : k.LabelCap.ToString(),
                    activeAssign);
            }
            else if (activeAssign.scope == NovelAssignmentScope.RaceThingDef)
            {
                DrawTargetScopePickerButton(
                    pickerRect,
                    "RimNovel.Editor_Characters_SelectRaceThingDef",
                    "RimNovel.Editor_Characters_SelectRaceThingDef_Tip",
                    DefDatabase<ThingDef>.AllDefsListForReading.Where(t => t?.race != null).OrderBy(t => t.defName),
                    t => t.defName,
                    t => t.LabelCap.NullOrEmpty() ? t.defName : t.LabelCap.ToString(),
                    activeAssign);
            }
            else
            {
                List<Pawn> worldPawns = (Find.CurrentMap?.mapPawns?.AllPawnsSpawned ?? Enumerable.Empty<Pawn>()).ToList();
                if (NovelEditorTranslate.ButtonWithTip(pickerRect, "RimNovel.Editor_Characters_SelectSpawnedPawn", "RimNovel.Editor_Characters_SelectSpawnedPawn_Tip"))
                {
                    if (worldPawns.Count == 0)
                        Messages.Message(NovelEditorTranslate.T("RimNovel.Editor_Characters_NoSpawnedPawns"), MessageTypeDefOf.RejectInput, false);
                    else
                        Find.WindowStack.Add(new FloatMenu(worldPawns.Select(p =>
                        {
                            Pawn c = p;
                            return new FloatMenuOption($"{c.LabelShort} ({c.kindDef?.defName})", () =>
                            {
                                activeAssign.targetDefOrThingId = c.ThingID;
                                activeAssign.targetLabelSnapshot = c.LabelShort;
                            });
                        }).ToList()));
                }
            }
            by += 34f;

            float targetIdLblW = MeasureLocWidth("RimNovel.Editor_Characters_TargetId", minWidth: 90f, maxWidth: 150f, extraPadding: 8f);
            float assignStoryLblW = MeasureLocWidth("RimNovel.Editor_Characters_AssignmentStoryDef", minWidth: 95f, maxWidth: 150f, extraPadding: 8f);
            float storyMenuW = MeasureTextWidth((activeAssign.storyDefName.NullOrEmpty() ? NovelEditorTranslate.T("RimNovel.Editor_Common_SelectStoryDef") : activeAssign.storyDefName) + " ▾", minWidth: 140f, maxWidth: 220f, extraPadding: 24f);
            float idInpX = bx + targetIdLblW + 4f;
            float storyLblX = bx + bw - assignStoryLblW - storyMenuW - 14f;
            float idInpW = Mathf.Max(90f, storyLblX - 8f - idInpX);

            NovelEditorTranslate.LabelWithTip(new Rect(bx, by + 2f, targetIdLblW, 22f), "RimNovel.Editor_Characters_TargetId", "RimNovel.Editor_Characters_TargetId_Tip");
            Rect targetIdRect = new Rect(idInpX, by, idInpW, 26f);
            activeAssign.targetDefOrThingId = Widgets.TextField(targetIdRect, activeAssign.targetDefOrThingId ?? string.Empty);
            NovelEditorTranslate.Tip(targetIdRect, "RimNovel.Editor_Characters_TargetId_Tip");

            NovelEditorTranslate.LabelWithTip(new Rect(storyLblX, by + 2f, assignStoryLblW, 22f), "RimNovel.Editor_Characters_AssignmentStoryDef", "RimNovel.Editor_Characters_AssignmentStoryDef_Tip");
            Rect assignStoryRect = new Rect(storyLblX + assignStoryLblW + 4f, by, storyMenuW, 26f);
            OpenStoryDefFloatMenu(assignStoryRect, activeAssign.storyDefName, chosenStory => activeAssign.storyDefName = chosenStory);
            NovelEditorTranslate.Tip(assignStoryRect, "RimNovel.Editor_Characters_AssignmentStoryDef_Tip");
            by += 34f;

            float alignLblW = MeasureLocWidth("RimNovel.Editor_Characters_InitialAlignment", minWidth: 140f, maxWidth: 230f, extraPadding: 8f, activeAssign.defaultAlignment.ToString("F0"));
            NovelEditorTranslate.LabelWithTip(new Rect(bx, by + 2f, alignLblW, 24f), "RimNovel.Editor_Characters_InitialAlignment", "RimNovel.Editor_Characters_InitialAlignment_Tip", activeAssign.defaultAlignment.ToString("F0"));
            float sliderX = bx + alignLblW + 10f;
            Rect alignSliderRect = new Rect(sliderX, by + 5f, Mathf.Max(140f, Mathf.Min(260f, bx + bw - sliderX)), 20f);
            activeAssign.defaultAlignment = Widgets.HorizontalSlider(alignSliderRect, activeAssign.defaultAlignment, -100f, 100f);
            NovelEditorTranslate.Tip(alignSliderRect, "RimNovel.Editor_Characters_InitialAlignment_Tip");
            by += 36f;

            float applyBtnW = MeasureLocWidth("RimNovel.Editor_Characters_ApplyTargetsNow", minWidth: 170f, maxWidth: 270f, extraPadding: 24f);
            if (NovelEditorTranslate.ButtonWithTip(new Rect(bx, by, applyBtnW, 28f), "RimNovel.Editor_Characters_ApplyTargetsNow", "RimNovel.Editor_Characters_ApplyTargetsNow_Tip"))
            {
                GlobalNovelAuthoringStore.SaveToDisk();
                if (tracker?.EditorStore != null)
                {
                    tracker.EditorStore.ApplyTargetsToWorldPawns(tracker);
                    Messages.Message(
                        NovelEditorTranslate.T("RimNovel.Editor_Characters_TargetsAppliedMessage", activeAssign.targetLabelSnapshot ?? string.Empty, activeAssign.storyDefName ?? string.Empty),
                        MessageTypeDefOf.PositiveEvent,
                        false);
                }
                else
                {
                    Messages.Message(NovelEditorTranslate.T("RimNovel.Editor_Characters_TargetsSavedMessage"), MessageTypeDefOf.NeutralEvent, false);
                }
            }

            return boxRect.yMax + 10f;
        }

        private void DrawTargetScopePickerButton<TDef>(
            Rect buttonRect,
            string labelKey,
            string tipKey,
            IEnumerable<TDef> defs,
            Func<TDef, string> idSelector,
            Func<TDef, string> labelSelector,
            NovelTargetAssignment assignment)
        {
            if (!NovelEditorTranslate.ButtonWithTip(buttonRect, labelKey, tipKey)) return;
            List<FloatMenuOption> menu = defs.Take(60).Select(item =>
            {
                string id = idSelector(item);
                string label = labelSelector(item);
                return new FloatMenuOption(id, () =>
                {
                    assignment.targetDefOrThingId = id;
                    assignment.targetLabelSnapshot = label;
                });
            }).ToList();
            if (menu.Count > 0)
                Find.WindowStack.Add(new FloatMenu(menu));
        }

        // --- Portraits & Greeting Pools ---

        private float DrawPortraitSlotRow(
            float x,
            float width,
            float y,
            string variantSuffix,
            string labelText,
            NovelEditorCharacterProfile profile)
        {
            const float rowH = 54f;
            Rect itemRect = new Rect(x, y, width, rowH);
            Widgets.DrawBoxSolid(itemRect, new Color(0.12f, 0.15f, 0.19f, 0.85f));

            string currentPath = GetProfilePortraitForVariant(profile, variantSuffix);
            Texture2D tex = !currentPath.NullOrEmpty() ? ContentFinder<Texture2D>.Get(currentPath, false) : null;
            if (tex != null)
                GUI.DrawTexture(new Rect(itemRect.x + 6f, itemRect.y + 3f, 48f, 48f), tex, ScaleMode.ScaleToFit);
            else
                Widgets.DrawBoxSolid(new Rect(itemRect.x + 6f, itemRect.y + 3f, 48f, 48f), new Color(0.07f, 0.09f, 0.12f, 0.9f));

            float clearW = MeasureLocWidth("RimNovel.Editor_Common_Remove", minWidth: 64f, maxWidth: 100f, extraPadding: 14f);
            const float gap = 6f;

            float rightX = itemRect.xMax - 8f;
            float clearX = rightX - clearW;
            float contentX = itemRect.x + 62f;
            float contentW = Mathf.Max(120f, clearX - gap - contentX);

            Widgets.Label(new Rect(contentX, itemRect.y + 4f, contentW, 20f), labelText);
            string editedPath = Widgets.TextField(new Rect(contentX, itemRect.y + 25f, contentW, 24f), currentPath);
            if (!string.Equals(editedPath, currentPath, StringComparison.Ordinal))
                SetProfilePortraitForVariant(profile, variantSuffix, editedPath);

            if (Widgets.ButtonText(new Rect(clearX, itemRect.y + 13f, clearW, 28f), NovelEditorTranslate.T("RimNovel.Editor_Common_Remove")))
                SetProfilePortraitForVariant(profile, variantSuffix, string.Empty);

            return y + rowH + 6f;
        }

        // Creates a unique NovelGreetingPoolDef with a default template entry, exports its XML, and persists authoring state
        private NovelGreetingPoolDef CreateAndExportGreetingPool(string rawDefName, string rawStoryDefName)
        {
            string cleanStoryDef = rawStoryDefName?.Trim();
            string baseName = string.IsNullOrWhiteSpace(rawDefName)
                ? $"{(cleanStoryDef.NullOrEmpty() ? "Story" : cleanStoryDef)}_GreetingPool_{GlobalNovelAuthoringStore.GreetingPools.Count + 1}"
                : SanitizePathSegment(rawDefName.Trim());

            string uniqueDefName = baseName;
            int suffix = 1;
            while (GlobalNovelAuthoringStore.GreetingPools.Any(p => p != null && string.Equals(p.defName, uniqueDefName, StringComparison.OrdinalIgnoreCase)) ||
                   DefDatabase<NovelGreetingPoolDef>.GetNamedSilentFail(uniqueDefName) != null)
            {
                uniqueDefName = $"{baseName}_{suffix}";
                suffix++;
            }

            var pool = new NovelGreetingPoolDef
            {
                defName = uniqueDefName,
                label = uniqueDefName,
                storyDefName = cleanStoryDef ?? string.Empty,
                greetings = new List<NovelGreetingEntry>
                {
                    new NovelGreetingEntry
                    {
                        textKey = "{TARGET} greets {PAWN}. Weather: {Settlement_Weather}, Temp: {Settlement_Tmp}°C.",
                        alignmentRange = new FloatRange(-100f, 100f)
                    }
                }
            };

            GlobalNovelAuthoringStore.GreetingPools.Add(pool);
            if (!cleanStoryDef.NullOrEmpty())
                GlobalNovelAuthoringStore.GetOrCreateProfile(cleanStoryDef);
            string exportedPath = NovelGreetingPoolExporter.ExportPoolToFile(pool);
            GlobalNovelAuthoringStore.SaveToDisk();

            Messages.Message(NovelEditorTranslate.T("RimNovel.Editor_Characters_PoolExportedMessage", uniqueDefName, exportedPath), MessageTypeDefOf.TaskCompletion, false);
            return pool;
        }

        // Draws a greeting text + alignment range row shared by the new-entry bar and existing entries
        private static void DrawGreetingRowControls(Rect rowRect, ref string textValue, ref FloatRange rangeValue, string actionLabelKey, string actionTipKey, Action onAction)
        {
            float actionW = MeasureLocWidth(actionLabelKey, minWidth: 68f, maxWidth: 120f, extraPadding: 18f);
            const float rangeW = 144f;
            const float gap = 5f;
            float textW = Mathf.Max(120f, rowRect.width - rangeW - actionW - gap * 2f - 12f);

            Rect textRect = new Rect(rowRect.x + 6f, rowRect.y + 3f, textW, 26f);
            textValue = Widgets.TextField(textRect, textValue ?? string.Empty);
            NovelEditorTranslate.Tip(textRect, "RimNovel.Editor_Characters_GreetingText_Tip");

            float rangeX = rowRect.x + 12f + textW;
            Rect rangeRect = new Rect(rangeX, rowRect.y + 4f, rangeW, 24f);
            rangeValue = DrawFloatRangeRow(rangeX, rowRect.y + 4f, 0f, string.Empty, rangeValue);
            NovelEditorTranslate.Tip(rangeRect, "RimNovel.Editor_Characters_GreetingRange_Tip");

            if (NovelEditorTranslate.ButtonWithTip(new Rect(rowRect.xMax - actionW - 4f, rowRect.y + 4f, actionW, 24f), actionLabelKey, actionTipKey))
                onAction?.Invoke();
        }

        private float DrawGreetingPoolsSection(float x, float width, float y, string profileStoryDefName)
        {
            List<NovelGreetingPoolDef> pools = GlobalNovelAuthoringStore.GreetingPools;
            if (string.IsNullOrWhiteSpace(newGreetingPoolStoryDefBuffer))
                newGreetingPoolStoryDefBuffer = profileStoryDefName?.Trim() ?? string.Empty;

            float titleW = MeasureTextWidth(NovelEditorTranslate.T("RimNovel.Editor_Characters_GreetingPoolsTitle"), minWidth: 160f, maxWidth: width, extraPadding: 10f, font: GameFont.Medium);
            Text.Font = GameFont.Medium;
            NovelEditorTranslate.LabelWithTip(new Rect(x, y, titleW, 26f), "RimNovel.Editor_Characters_GreetingPoolsTitle", "RimNovel.Editor_Characters_GreetingPoolsTitle_Tip");
            Text.Font = GameFont.Small;
            y += 30f;

            float createLblW = MeasureLocWidth("RimNovel.Editor_Characters_CreatePoolLabel", minWidth: 160f, maxWidth: width, extraPadding: 8f);
            NovelEditorTranslate.LabelWithTip(new Rect(x, y, createLblW, 20f), "RimNovel.Editor_Characters_CreatePoolLabel", "RimNovel.Editor_Characters_CreatePoolLabel_Tip");
            y += 22f;

            float createBtnW = MeasureLocWidth("RimNovel.Editor_Characters_CreateAndExportPool", minWidth: 190f, maxWidth: 280f, extraPadding: 24f);
            float storyPickBtnW = MeasureTextWidth((newGreetingPoolStoryDefBuffer.NullOrEmpty() ? NovelEditorTranslate.T("RimNovel.Editor_Common_SelectStoryDef") : newGreetingPoolStoryDefBuffer) + " ▾", minWidth: 155f, maxWidth: 240f, extraPadding: 26f);
            const float gap = 6f;
            float defNameW = Mathf.Max(140f, width - createBtnW - storyPickBtnW - gap * 2f);

            Rect newPoolDefRect = new Rect(x, y, defNameW, 28f);
            newGreetingPoolDefNameBuffer = Widgets.TextField(newPoolDefRect, newGreetingPoolDefNameBuffer);
            NovelEditorTranslate.Tip(newPoolDefRect, "RimNovel.Editor_Characters_NewPoolDefName_Tip");

            Rect newPoolStoryRect = new Rect(newPoolDefRect.xMax + gap, y, storyPickBtnW, 28f);
            OpenStoryDefFloatMenu(newPoolStoryRect, newGreetingPoolStoryDefBuffer, chosenStory => newGreetingPoolStoryDefBuffer = chosenStory);
            NovelEditorTranslate.Tip(newPoolStoryRect, "RimNovel.Editor_Characters_NewPoolStoryDef_Tip");

            if (NovelEditorTranslate.ButtonWithTip(new Rect(newPoolStoryRect.xMax + gap, y, createBtnW, 28f), "RimNovel.Editor_Characters_CreateAndExportPool", "RimNovel.Editor_Characters_CreateAndExportPool_Tip"))
            {
                NovelGreetingPoolDef created = CreateAndExportGreetingPool(newGreetingPoolDefNameBuffer, newGreetingPoolStoryDefBuffer);
                selectedGreetingPoolIndex = Mathf.Max(0, pools.IndexOf(created));
                newGreetingPoolDefNameBuffer = string.Empty;
            }
            y += 36f;

            if (pools.Count == 0)
            {
                float noPoolsW = MeasureLocWidth("RimNovel.Editor_Characters_NoPools", minWidth: 140f, maxWidth: width, extraPadding: 8f);
                NovelEditorTranslate.LabelWithTip(new Rect(x, y, noPoolsW, 24f), "RimNovel.Editor_Characters_NoPools", "RimNovel.Editor_Characters_CreatePoolLabel_Tip");
                return y + 30f;
            }

            selectedGreetingPoolIndex = Mathf.Clamp(selectedGreetingPoolIndex, 0, pools.Count - 1);
            float selPoolLblW = MeasureLocWidth("RimNovel.Editor_Characters_SelectPool", minWidth: 120f, maxWidth: width, extraPadding: 8f);
            NovelEditorTranslate.LabelWithTip(new Rect(x, y, selPoolLblW, 20f), "RimNovel.Editor_Characters_SelectPool", "RimNovel.Editor_Characters_SelectPool_Tip");
            y += 22f;

            for (int i = 0; i < pools.Count; i++)
            {
                NovelGreetingPoolDef p = pools[i];
                if (p == null) continue;
                Rect selectorRect = new Rect(x, y, width, 28f);
                if (i == selectedGreetingPoolIndex)
                    Widgets.DrawBoxSolid(selectorRect, new Color(0.18f, 0.30f, 0.42f, 0.85f));
                string poolSummary = NovelEditorTranslate.T("RimNovel.Editor_Characters_PoolSummary", p.defName ?? string.Empty, p.storyDefName ?? string.Empty, (p.greetings?.Count ?? 0).ToString());
                if (Widgets.ButtonText(selectorRect, poolSummary, drawBackground: false))
                    selectedGreetingPoolIndex = i;
                NovelEditorTranslate.Tip(selectorRect, "RimNovel.Editor_Characters_SelectPool_Tip");
                y += 32f;
            }

            NovelGreetingPoolDef pool = pools[selectedGreetingPoolIndex];
            if (pool == null) return y;
            pool.greetings ??= new List<NovelGreetingEntry>();

            y += 6f;
            Rect boxRect = new Rect(x, y, width, 160f + pool.greetings.Count * 38f);
            Widgets.DrawBoxSolidWithOutline(boxRect, new Color(0.11f, 0.14f, 0.18f, 0.92f), new Color(0.26f, 0.34f, 0.42f), 1);

            float bx = boxRect.x + 10f;
            float bw = boxRect.width - 20f;
            float by = boxRect.y + 10f;

            float poolDefLblW = MeasureLocWidth("RimNovel.Editor_Characters_PoolDefName", minWidth: 85f, maxWidth: 150f, extraPadding: 8f);
            float exportPoolW = MeasureLocWidth("RimNovel.Editor_Characters_ExportPoolXml", minWidth: 120f, maxWidth: 185f, extraPadding: 22f);
            float delPoolW = MeasureLocWidth("RimNovel.Editor_Common_Delete", minWidth: 78f, maxWidth: 125f, extraPadding: 18f);

            NovelEditorTranslate.LabelWithTip(new Rect(bx, by, poolDefLblW, 24f), "RimNovel.Editor_Characters_PoolDefName", "RimNovel.Editor_Characters_PoolDefName_Tip");
            float delPoolX = bx + bw - delPoolW;
            float expPoolX = delPoolX - 6f - exportPoolW;
            float poolDefInpX = bx + poolDefLblW + 4f;
            Rect poolDefFieldRect = new Rect(poolDefInpX, by, Mathf.Max(110f, expPoolX - 6f - poolDefInpX), 24f);
            pool.defName = Widgets.TextField(poolDefFieldRect, pool.defName ?? string.Empty);
            NovelEditorTranslate.Tip(poolDefFieldRect, "RimNovel.Editor_Characters_PoolDefName_Tip");

            if (NovelEditorTranslate.ButtonWithTip(new Rect(expPoolX, by, exportPoolW, 24f), "RimNovel.Editor_Characters_ExportPoolXml", "RimNovel.Editor_Characters_ExportPoolXml_Tip"))
            {
                string exportedPath = NovelGreetingPoolExporter.ExportPoolToFile(pool);
                GlobalNovelAuthoringStore.SaveToDisk();
                Messages.Message(NovelEditorTranslate.T("RimNovel.Editor_Characters_PoolExportedMessage", pool.defName ?? string.Empty, exportedPath), MessageTypeDefOf.TaskCompletion, false);
            }

            if (NovelEditorTranslate.ButtonWithTip(new Rect(delPoolX, by, delPoolW, 24f), "RimNovel.Editor_Common_Delete", "RimNovel.Editor_Characters_DeletePool_Tip"))
            {
                pools.RemoveAt(selectedGreetingPoolIndex);
                selectedGreetingPoolIndex = Mathf.Clamp(selectedGreetingPoolIndex, 0, Math.Max(0, pools.Count - 1));
                GlobalNovelAuthoringStore.SaveToDisk();
                return boxRect.yMax + 8f;
            }
            by += 32f;

            float poolStoryLblW = MeasureLocWidth("RimNovel.Editor_Characters_PoolStoryDef", minWidth: 70f, maxWidth: 130f, extraPadding: 8f);
            float poolStoryMenuW = MeasureTextWidth((pool.storyDefName.NullOrEmpty() ? NovelEditorTranslate.T("RimNovel.Editor_Common_SelectStoryDef") : pool.storyDefName) + " ▾", minWidth: 150f, maxWidth: 240f, extraPadding: 26f);
            float poolLblW = MeasureLocWidth("RimNovel.Editor_Characters_PoolLabel", minWidth: 48f, maxWidth: 110f, extraPadding: 8f);

            NovelEditorTranslate.LabelWithTip(new Rect(bx, by + 2f, poolStoryLblW, 22f), "RimNovel.Editor_Characters_PoolStoryDef", "RimNovel.Editor_Characters_PoolStoryDef_Tip");
            Rect poolStoryMenuRect = new Rect(bx + poolStoryLblW + 4f, by, poolStoryMenuW, 26f);
            OpenStoryDefFloatMenu(poolStoryMenuRect, pool.storyDefName, chosenStory => pool.storyDefName = chosenStory);
            NovelEditorTranslate.Tip(poolStoryMenuRect, "RimNovel.Editor_Characters_PoolStoryDef_Tip");

            float poolLblX = poolStoryMenuRect.xMax + 12f;
            float poolLblInpX = poolLblX + poolLblW + 4f;
            NovelEditorTranslate.LabelWithTip(new Rect(poolLblX, by + 2f, poolLblW, 22f), "RimNovel.Editor_Characters_PoolLabel", "RimNovel.Editor_Characters_PoolLabel_Tip");
            Rect poolLabelFieldRect = new Rect(poolLblInpX, by, Mathf.Max(100f, bx + bw - poolLblInpX), 26f);
            pool.label = Widgets.TextField(poolLabelFieldRect, pool.label ?? string.Empty);
            NovelEditorTranslate.Tip(poolLabelFieldRect, "RimNovel.Editor_Characters_PoolLabel_Tip");
            by += 34f;

            DrawGreetingRowControls(new Rect(bx, by, bw, 32f), ref newGreetingTextKeyBuffer, ref newGreetingRangeBuffer, "RimNovel.Editor_Common_Add", "RimNovel.Editor_Characters_AddGreeting_Tip", () =>
            {
                string key = newGreetingTextKeyBuffer?.Trim();
                if (!key.NullOrEmpty())
                {
                    pool.greetings.Add(new NovelGreetingEntry { textKey = key, alignmentRange = newGreetingRangeBuffer });
                    newGreetingTextKeyBuffer = string.Empty;
                }
            });
            by += 34f;

            for (int gIdx = pool.greetings.Count - 1; gIdx >= 0; gIdx--)
            {
                NovelGreetingEntry entry = pool.greetings[gIdx];
                if (entry == null)
                {
                    pool.greetings.RemoveAt(gIdx);
                    continue;
                }

                Rect rowRect = new Rect(bx, by, bw, 32f);
                Widgets.DrawBoxSolid(rowRect, new Color(0.08f, 0.10f, 0.13f, 0.85f));
                string entryText = entry.textKey ?? string.Empty;
                FloatRange entryRange = entry.alignmentRange;
                int capturedIdx = gIdx;
                DrawGreetingRowControls(rowRect, ref entryText, ref entryRange, "RimNovel.Editor_Common_Remove", "RimNovel.Editor_Characters_RemoveGreeting_Tip", () => pool.greetings.RemoveAt(capturedIdx));
                entry.textKey = entryText;
                entry.alignmentRange = entryRange;
                by += 38f;
            }

            return boxRect.yMax + 8f;
        }
    }
}
