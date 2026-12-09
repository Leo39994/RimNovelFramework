using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimNovelFramework
{
    // Characters tab: edits NovelStoryDef entries, flags, portraits, and greeting pools.
    public partial class Window_NovelEditor
    {
        private const float UniformCharacterListRowHeight = 34f;
        private const float UniformCharacterListRowStride = 38f;
        private const float UniformCharacterFormRowHeight = 26f;
        private const float UniformCharacterFormRowStride = 34f;
        private const float UniformCharacterPortraitSlotHeight = 54f;
        private const float UniformCharacterPortraitSlotStride = 60f;
        private const float CharacterSectionHeaderHeight = 24f;
        private const float CharacterSubHeaderHeight = 22f;
        private const float CharacterInputRowHeight = 32f;
        private const float CharacterListItemHeight = 30f;
        private const float CharacterTopStoryBlockHeight = 56f;
        private const float CharacterPortraitThumbSize = 48f;
        private const float GreetingPoolBoxPadding = 10f;
        private const float GreetingPoolRowHeight = 32f;
        private const float GreetingPoolRowStride = 34f;
        private const float GreetingPoolEntryStride = 38f;

        private int selectedGreetingPoolIndex = 0;

        private string flagInputBuf = string.Empty;
        private string raceDefInputBuf = string.Empty;
        private string pawnKindDefInputBuf = string.Empty;

        private string poolDefNameBuf = string.Empty;
        private string poolStoryDefBuf = string.Empty;
        private string greetingTextBuf = string.Empty;
        private FloatRange greetingRangeBuf = new FloatRange(-100f, 100f);

        // --- Tab & Profile Form ---

        private void DrawCharactersTab(Rect rect)
        {
            Rect leftRect = new Rect(rect.x, rect.y, 280f, rect.height);
            Rect rightRect = new Rect(rect.x + 292f, rect.y, rect.width - 292f, rect.height);

            Widgets.DrawBoxSolidWithOutline(leftRect, new Color(0.09f, 0.11f, 0.14f, 0.9f), new Color(0.22f, 0.28f, 0.35f), 1);
            Widgets.DrawBoxSolidWithOutline(rightRect, new Color(0.09f, 0.11f, 0.14f, 0.9f), new Color(0.22f, 0.28f, 0.35f), 1);

            List<NovelStoryDef> stories = GlobalNovelAuthoringStore.StoryDefs;
            DrawCharacterProfileList(leftRect, stories);

            if (stories.Count == 0) return;
            selectedStoryIndex = Mathf.Clamp(selectedStoryIndex, 0, stories.Count - 1);
            NovelStoryDef story = stories[selectedStoryIndex];
            story.initialFlags ??= new List<string>();
            story.raceThingDefs ??= new List<ThingDef>();
            story.pawnKindDefs ??= new List<PawnKindDef>();

            List<string> raceNames = story.raceThingDefs.Where(r => r != null && !r.defName.NullOrEmpty()).Select(r => r.defName).ToList();
            List<string> kindNames = story.pawnKindDefs.Where(k => k != null && !k.defName.NullOrEmpty()).Select(k => k.defName).ToList();

            List<NovelGreetingPoolDef> pools = GlobalNovelAuthoringStore.GreetingPools;
            selectedGreetingPoolIndex = pools.Count > 0 ? Mathf.Clamp(selectedGreetingPoolIndex, 0, pools.Count - 1) : 0;
            NovelGreetingPoolDef activePool = pools.Count > 0 ? pools[selectedGreetingPoolIndex] : null;

            float estimatedHeight = MeasureCharactersProfileHeight(raceNames.Count, kindNames.Count, story.initialFlags.Count, pools, activePool);
            Rect formOut = new Rect(rightRect.x + 14f, rightRect.y + 12f, rightRect.width - 28f, rightRect.height - 24f);
            Rect formView = new Rect(0f, 0f, formOut.width - 18f, Mathf.Max(formOut.height, estimatedHeight));
            Widgets.BeginScrollView(formOut, ref rightFormScroll, formView);

            var flow = new VerticalFlow(0f, formView.width, startY: 0f, defaultSpacing: 0f);

            if (!DrawProfileTopStoryRow(ref flow, formView.width, stories, story))
            {
                Widgets.EndScrollView();
                return;
            }

            flow.CurrentY = DrawLabeledField(0f, formView.width, flow.CurrentY, "RimNovel.Editor.Character.FixedName", "RimNovel.Editor.Character.FixedName", ref story.fixedName);
            flow.CurrentY = DrawSpecificPawnThingIdField(0f, formView.width, flow.CurrentY, ref story.specificPawnThingID);

            flow.CurrentY = DrawStringList(
                0f, formView.width, flow.CurrentY,
                "RimNovel.Editor.Character.RaceThingDefs", "RimNovel.Editor.Character.RaceThingDefs",
                ref raceDefInputBuf, raceNames,
                onPickMenu: (btnRect, btnLabel, cb) => DrawDefPickerAddMenu(btnRect, btnLabel, "RimNovel.Editor.Character.RaceThingDefs", story.raceThingDefs, d => d.race != null, cb),
                getPickMenuLabel: () => NovelEditorTranslate.T("RimNovel.Editor.Common.SelectRace"),
                onAdd: name => { ThingDef td = DefDatabase<ThingDef>.GetNamedSilentFail(name); if (td != null && !story.raceThingDefs.Contains(td)) story.raceThingDefs.Add(td); },
                onRemove: idx => { string target = raceNames[idx]; story.raceThingDefs.RemoveAll(r => r != null && r.defName == target); });

            flow.CurrentY = DrawStringList(
                0f, formView.width, flow.CurrentY,
                "RimNovel.Editor.Character.PawnKindDefs", "RimNovel.Editor.Character.PawnKindDefs",
                ref pawnKindDefInputBuf, kindNames,
                onPickMenu: (btnRect, btnLabel, cb) => DrawDefPickerAddMenu(btnRect, btnLabel, "RimNovel.Editor.Character.PawnKindDefs", story.pawnKindDefs, null, cb),
                getPickMenuLabel: () => NovelEditorTranslate.T("RimNovel.Editor.Common.SelectPawnKind"),
                onAdd: name => { PawnKindDef pk = DefDatabase<PawnKindDef>.GetNamedSilentFail(name); if (pk != null && !story.pawnKindDefs.Contains(pk)) story.pawnKindDefs.Add(pk); },
                onRemove: idx => { string target = kindNames[idx]; story.pawnKindDefs.RemoveAll(k => k != null && k.defName == target); });

            flow.CurrentY = DrawLabeledField(0f, formView.width, flow.CurrentY, "RimNovel.Editor.Character.AlignmentLabel", "RimNovel.Editor.Character.AlignmentLabel", ref story.alignmentLabel);
            flow.CurrentY = DrawLabeledField(0f, formView.width, flow.CurrentY, "RimNovel.Editor.Character.LowAlignmentLabel", "RimNovel.Editor.Character.LowAlignmentLabel", ref story.lowAlignmentLabel);
            flow.CurrentY = DrawLabeledField(0f, formView.width, flow.CurrentY, "RimNovel.Editor.Character.MidAlignmentLabel", "RimNovel.Editor.Character.MidAlignmentLabel", ref story.midAlignmentLabel);
            flow.CurrentY = DrawLabeledField(0f, formView.width, flow.CurrentY, "RimNovel.Editor.Character.HighAlignmentLabel", "RimNovel.Editor.Character.HighAlignmentLabel", ref story.highAlignmentLabel);

            flow.CurrentY = DrawAlignmentAndCooldownRows(0f, formView.width, flow.CurrentY, story);

            flow.CurrentY = DrawStringList(
                0f, formView.width, flow.CurrentY,
                "RimNovel.Editor.Character.InitialFlags", "RimNovel.Editor.Character.InitialFlags",
                ref flagInputBuf, story.initialFlags,
                onPickMenu: null,
                onAdd: flag => { if (!story.initialFlags.Contains(flag)) story.initialFlags.Add(flag); },
                onRemove: idx => story.initialFlags.RemoveAt(idx));

            flow.Space(10f);
            float portraitPoolTitleW = MeasureLocWidth("RimNovel.Editor.Character.PortraitPool", minWidth: 140f, maxWidth: formView.width, extraPadding: 8f);
            NovelEditorTranslate.LabelWithTip(new Rect(0f, flow.CurrentY, portraitPoolTitleW, CharacterSectionHeaderHeight), "RimNovel.Editor.Character.PortraitPool", "RimNovel.Editor.Character.PortraitPool");
            flow.Space(CharacterSectionHeaderHeight + 2f);

            flow.CurrentY = DrawPortraitSlotRow(0f, formView.width, flow.CurrentY, "Default", NovelEditorTranslate.T("RimNovel.Editor.Character.PortraitDefault"), story);
            flow.CurrentY = DrawPortraitSlotRow(0f, formView.width, flow.CurrentY, "Low", NovelEditorTranslate.T("RimNovel.Editor.Character.PortraitLow"), story);
            flow.CurrentY = DrawPortraitSlotRow(0f, formView.width, flow.CurrentY, "High", NovelEditorTranslate.T("RimNovel.Editor.Character.PortraitHigh"), story);

            flow.Space(14f);
            Widgets.DrawLineHorizontal(0f, flow.CurrentY, formView.width);
            flow.Space(12f);

            flow.CurrentY = DrawGreetingPoolsSection(0f, formView.width, flow.CurrentY, story.defName);

            Widgets.EndScrollView();
        }

        private void DrawCharacterProfileList(Rect leftRect, List<NovelStoryDef> stories)
        {
            if (NovelEditorTranslate.ButtonWithTip(
                new Rect(leftRect.x + 10f, leftRect.y + 10f, leftRect.width - 20f, UniformControlHeight),
                "RimNovel.Editor.Character.NewProfile",
                "RimNovel.Editor.Character.NewProfile"))
            {
                string nextStoryDef = $"CustomStory_{stories.Count + 1}";
                stories.Add(new NovelStoryDef
                {
                    defName = nextStoryDef,
                    label = nextStoryDef,
                    fixedName = NovelEditorTranslate.T("RimNovel.Editor.Character.DefaultDisplayName")
                });
                selectedStoryIndex = stories.Count - 1;
                poolStoryDefBuf = nextStoryDef;
                SwitchActiveStoryDefName(nextStoryDef);
                GlobalNovelAuthoringStore.SaveToDisk();
            }

            Rect listOut = new Rect(leftRect.x + 8f, leftRect.y + 46f, leftRect.width - 16f, leftRect.height - 54f);
            Rect listView = new Rect(0f, 0f, listOut.width - 18f, Mathf.Max(listOut.height, stories.Count * UniformCharacterListRowStride));
            Widgets.BeginScrollView(listOut, ref leftListScroll, listView);
            for (int i = 0; i < stories.Count; i++)
            {
                NovelStoryDef s = stories[i];
                if (s == null) continue;
                Rect row = new Rect(0f, i * UniformCharacterListRowStride, listView.width, UniformCharacterListRowHeight);
                if (i == selectedStoryIndex) Widgets.DrawBoxSolid(row, new Color(0.18f, 0.30f, 0.42f, 0.85f));
                string labelName = !s.fixedName.NullOrEmpty() ? s.fixedName : NovelEditorTranslate.T("RimNovel.Editor.Character.UnnamedTag");
                string title = string.IsNullOrEmpty(s.defName) ? labelName : $"{labelName} [{s.defName}]";
                if (Widgets.ButtonText(row, title, drawBackground: false))
                {
                    selectedStoryIndex = i;
                    if (!s.defName.NullOrEmpty())
                    {
                        poolStoryDefBuf = s.defName;
                        SwitchActiveStoryDefName(s.defName);
                    }
                }
                NovelEditorTranslate.Tip(row, "RimNovel.Editor.Character.ProfileItem", labelName, s.defName ?? string.Empty, "3");
            }
            Widgets.EndScrollView();
        }

        private bool DrawProfileTopStoryRow(ref VerticalFlow flow, float formWidth, List<NovelStoryDef> stories, NovelStoryDef story)
        {
            Rect topStoryRow = flow.Next(52f);
            float storyLblW = MeasureLocWidth("RimNovel.Editor.Character.Story", minWidth: 120f, maxWidth: formWidth, extraPadding: 8f);
            NovelEditorTranslate.LabelWithTip(new Rect(0f, topStoryRow.y, storyLblW, 20f), "RimNovel.Editor.Character.Story", "RimNovel.Editor.Character.Story");
            float storyMenuW = MeasureTextWidth((story.defName.NullOrEmpty() ? NovelEditorTranslate.T("RimNovel.Editor.Common.SelectStory") : story.defName) + " ▾", minWidth: 180f, maxWidth: 320f, extraPadding: 26f);
            Rect storyMenuRect = new Rect(0f, topStoryRow.y + 20f, storyMenuW, UniformControlHeight);
            OpenStoryDefFloatMenu(storyMenuRect, story.defName, chosenStory =>
            {
                story.defName = chosenStory;
                poolStoryDefBuf = chosenStory;
                SwitchActiveStoryDefName(chosenStory);
            });
            NovelEditorTranslate.Tip(storyMenuRect, "RimNovel.Editor.Character.Story");

            if (stories.Count > 1)
            {
                float delStoryW = MeasureLocWidth("RimNovel.Editor.Character.DeleteProfile", minWidth: 130f, maxWidth: 220f, extraPadding: 20f);
                if (NovelEditorTranslate.ButtonWithTip(new Rect(formWidth - delStoryW, topStoryRow.y + 20f, delStoryW, UniformControlHeight), "RimNovel.Editor.Character.DeleteProfile", "RimNovel.Editor.Character.DeleteProfile"))
                {
                    string removedDefName = story.defName;
                    stories.RemoveAt(selectedStoryIndex);
                    selectedStoryIndex = Mathf.Clamp(selectedStoryIndex, 0, Math.Max(0, stories.Count - 1));
                    if (!removedDefName.NullOrEmpty() && activeStoryDefName == removedDefName)
                        activeStoryDefName = string.Empty;
                    EnsureActiveStoryDefName();
                    GlobalNovelAuthoringStore.SaveToDisk();
                    return false;
                }
            }

            flow.Space(4f);
            return true;
        }

        private static float DrawAlignmentAndCooldownRows(float x, float width, float y, NovelStoryDef story)
        {
            const float numFieldW = 72f;
            float initAlignLblW = MeasureLocWidth("RimNovel.Editor.Character.InitialAlignment", minWidth: 110f, maxWidth: 180f, extraPadding: 6f);
            float lowThLblW = MeasureLocWidth("RimNovel.Editor.Character.LowAlignmentMax", minWidth: 110f, maxWidth: 180f, extraPadding: 6f);
            float highThLblW = MeasureLocWidth("RimNovel.Editor.Character.HighAlignmentMin", minWidth: 110f, maxWidth: 180f, extraPadding: 6f);

            float curX = x;
            Widgets.Label(new Rect(curX, y + 2f, initAlignLblW, 22f), NovelEditorTranslate.T("RimNovel.Editor.Character.InitialAlignment"));
            curX += initAlignLblW + 4f;
            story.initialAlignment = DrawClampedFloatField(new Rect(curX, y, numFieldW, UniformCharacterFormRowHeight), story.initialAlignment, "RimNovel.Editor.Character.InitialAlignment", -100f, 100f);
            curX += numFieldW + 14f;

            Widgets.Label(new Rect(curX, y + 2f, lowThLblW, 22f), NovelEditorTranslate.T("RimNovel.Editor.Character.LowAlignmentMax"));
            curX += lowThLblW + 4f;
            float nextLowMax = DrawClampedFloatField(new Rect(curX, y, numFieldW, UniformCharacterFormRowHeight), story.lowAlignmentMax, "RimNovel.Editor.Character.LowAlignmentMax", -100f, 100f);
            curX += numFieldW + 14f;

            Widgets.Label(new Rect(curX, y + 2f, highThLblW, 22f), NovelEditorTranslate.T("RimNovel.Editor.Character.HighAlignmentMin"));
            curX += highThLblW + 4f;
            float nextHighMin = DrawClampedFloatField(new Rect(curX, y, numFieldW, UniformCharacterFormRowHeight), story.highAlignmentMin, "RimNovel.Editor.Character.HighAlignmentMin", -100f, 100f);

            // Prevent low/high alignment thresholds from crossing when one bound moves.
            if (!Mathf.Approximately(nextLowMax, story.lowAlignmentMax) && nextLowMax > nextHighMin)
                nextHighMin = nextLowMax;
            else if (!Mathf.Approximately(nextHighMin, story.highAlignmentMin) && nextHighMin < nextLowMax)
                nextLowMax = nextHighMin;

            story.lowAlignmentMax = nextLowMax;
            story.highAlignmentMin = nextHighMin;
            y += UniformCharacterFormRowStride;

            float cdLblW = MeasureLocWidth("RimNovel.Editor.Character.CasualCooldown", minWidth: 120f, maxWidth: 190f, extraPadding: 6f);
            float profSyncW = MeasureLocWidth("RimNovel.Editor.Character.SyncAcrossPawns", minWidth: 150f, maxWidth: 240f, extraPadding: 26f);
            Widgets.Label(new Rect(x, y + 2f, cdLblW, 22f), NovelEditorTranslate.T("RimNovel.Editor.Character.CasualCooldown"));
            string cdRaw = Widgets.TextField(new Rect(x + cdLblW + 4f, y, numFieldW, UniformCharacterFormRowHeight), Math.Max(0, story.casualCooldownDays).ToString());
            if (int.TryParse(cdRaw?.Trim(), out int parsedCd)) story.casualCooldownDays = Math.Max(0, parsedCd);
            NovelEditorTranslate.CheckboxWithTip(new Rect(x + cdLblW + numFieldW + 18f, y, profSyncW, UniformCharacterFormRowHeight), "RimNovel.Editor.Character.SyncAcrossPawns", "RimNovel.Editor.Character.SyncAcrossPawns", ref story.syncAcrossPawns);

            return y + UniformCharacterFormRowStride;
        }

        // --- Height & Section Helpers ---

        private static float MeasureStringListSectionHeight(int itemCount) =>
            MeasureDynamicStackHeight(
                Enumerable.Repeat(CharacterListItemHeight, Mathf.Max(0, itemCount)),
                spacing: 0f,
                headerHeight: CharacterSectionHeaderHeight + CharacterInputRowHeight,
                footerHeight: 4f);

        private static float MeasureGreetingPoolBoxHeight(NovelGreetingPoolDef pool)
        {
            if (pool == null) return 0f;
            int greetingCount = pool.greetings?.Count ?? 0;
            return MeasureDynamicStackHeight(
                new[]
                {
                    GreetingPoolRowHeight,
                    GreetingPoolRowStride,
                    GreetingPoolRowStride,
                    greetingCount * GreetingPoolEntryStride
                },
                spacing: 0f,
                headerHeight: GreetingPoolBoxPadding,
                footerHeight: GreetingPoolBoxPadding);
        }

        private static float MeasureCharactersProfileHeight(int raceCount, int kindCount, int flagCount, List<NovelGreetingPoolDef> pools, NovelGreetingPoolDef activePool)
        {
            float labeledFieldH = MeasureLabeledFieldHeight();
            float poolListH = pools != null && pools.Count > 0
                ? CharacterSubHeaderHeight + pools.Count * CharacterInputRowHeight + 6f
                : CharacterInputRowHeight - 2f;
            float activePoolBoxH = pools != null && pools.Count > 0 ? MeasureGreetingPoolBoxHeight(activePool) + 8f : 0f;

            return MeasureDynamicStackHeight(new[]
            {
                CharacterTopStoryBlockHeight,
                labeledFieldH,
                CharacterTopStoryBlockHeight,
                MeasureStringListSectionHeight(raceCount),
                MeasureStringListSectionHeight(kindCount),
                labeledFieldH * 4f,
                UniformCharacterFormRowStride,
                UniformCharacterFormRowStride,
                MeasureStringListSectionHeight(flagCount),
                36f,
                UniformCharacterPortraitSlotStride * 3f,
                26f,
                52f,
                36f,
                poolListH,
                activePoolBoxH
            }, spacing: 0f);
        }

        private static void DrawDefPickerAddMenu<TDef>(
            Rect btnRect,
            string btnLabel,
            string tipKey,
            List<TDef> targetList,
            Func<TDef, bool> filter,
            Action<string> onPicked) where TDef : Def
        {
            if (targetList == null) return;
            ShowFloatMenu(
                btnRect,
                btnLabel,
                DefDatabase<TDef>.AllDefsListForReading
                    .Where(d => d != null && !d.defName.NullOrEmpty() && (filter == null || filter(d)))
                    .OrderBy(d => d.defName)
                    .Select(def =>
                    {
                        TDef captured = def;
                        string itemLabel = captured.label.NullOrEmpty() ? captured.defName : $"{captured.defName} ({captured.label})";
                        return new FloatMenuOption(itemLabel, () =>
                        {
                            if (!targetList.Contains(captured))
                            {
                                targetList.Add(captured);
                                onPicked?.Invoke(captured.defName);
                            }
                        });
                    }));
            NovelEditorTranslate.Tip(btnRect, tipKey);
        }

        private float DrawSpecificPawnThingIdField(float x, float width, float y, ref string specificPawnThingID)
        {
            NovelEditorTranslate.LabelWithTip(new Rect(x, y, width, 20f), "RimNovel.Editor.Character.SpecificPawnThingID", "RimNovel.Editor.Character.SpecificPawnThingID");
            y += 22f;

            float menuBtnW = MeasureDropdownArrowButtonWidth(minWidth: 42f, maxWidth: 64f, extraPadding: 14f);
            const float gap = 6f;
            Rect fieldRect = new Rect(x, y, Mathf.Max(120f, width - menuBtnW - gap), UniformCharacterFormRowHeight);
            specificPawnThingID = Widgets.TextField(fieldRect, specificPawnThingID ?? string.Empty);
            NovelEditorTranslate.Tip(fieldRect, "RimNovel.Editor.Character.SpecificPawnThingID");

            Rect menuBtnRect = new Rect(fieldRect.xMax + gap, y, menuBtnW, UniformCharacterFormRowHeight);
            if (Widgets.ButtonText(menuBtnRect, "▾"))
            {
                var seen = new HashSet<string>();
                var candidates = new List<Pawn>();
                void AddPawn(Pawn p) { if (p != null && !p.ThingID.NullOrEmpty() && seen.Add(p.ThingID)) candidates.Add(p); }

                if (Current.ProgramState == ProgramState.Playing && Find.Maps != null)
                    foreach (Map map in Find.Maps)
                        foreach (Pawn p in map?.mapPawns?.AllPawnsSpawned ?? Enumerable.Empty<Pawn>())
                            AddPawn(p);

                if (Find.WorldPawns != null)
                    foreach (Pawn p in Find.WorldPawns.AllPawnsAliveOrDead)
                        AddPawn(p);

                var menuItems = new List<FloatMenuOption>
                {
                    new FloatMenuOption(NovelEditorTranslate.T("RimNovel.Editor.Common.Clear"), () =>
                    {
                        NovelStoryDef activeStory = GetSelectedStorySafe();
                        if (activeStory != null) activeStory.specificPawnThingID = string.Empty;
                    })
                };

                foreach (Pawn p in candidates.OrderBy(p => p.ThingID, StringComparer.Ordinal))
                {
                    string thingId = p.ThingID;
                    string label = !p.LabelShort.NullOrEmpty() ? $"{thingId} ({p.LabelShort})" : thingId;
                    menuItems.Add(new FloatMenuOption(label, () =>
                    {
                        NovelStoryDef activeStory = GetSelectedStorySafe();
                        if (activeStory != null) activeStory.specificPawnThingID = thingId;
                    }));
                }

                Find.WindowStack.Add(new FloatMenu(menuItems));
            }
            NovelEditorTranslate.Tip(menuBtnRect, "RimNovel.Editor.Character.SpecificPawnThingID");

            return y + UniformCharacterFormRowStride;
        }

        private NovelStoryDef GetSelectedStorySafe()
        {
            List<NovelStoryDef> stories = GlobalNovelAuthoringStore.StoryDefs;
            if (stories == null || stories.Count == 0) return null;
            return stories[Mathf.Clamp(selectedStoryIndex, 0, stories.Count - 1)];
        }

        private static float DrawStringList(
            float x,
            float width,
            float y,
            string labelKey,
            string tipKey,
            ref string buffer,
            List<string> items,
            Action<Rect, string, Action<string>> onPickMenu,
            Action<string> onAdd,
            Action<int> onRemove,
            Func<string> getPickMenuLabel = null)
        {
            items ??= new List<string>();
            string currentBuffer = buffer ?? string.Empty;

            var secFlow = new VerticalFlow(x, width, y, defaultSpacing: 0f);
            NovelEditorTranslate.LabelWithTip(secFlow.Next(CharacterSectionHeaderHeight), labelKey, tipKey);

            bool hasPickMenu = onPickMenu != null;
            string pickLabel = hasPickMenu ? (getPickMenuLabel?.Invoke() ?? NovelEditorTranslate.T("RimNovel.Editor.Common.None")) : string.Empty;
            float addW = MeasureLocWidth("RimNovel.Editor.Common.Add", minWidth: 68f, maxWidth: 110f, extraPadding: 18f);
            float menuBtnW = hasPickMenu
                ? MeasureTextWidth($"{pickLabel} ▾", minWidth: 72f, maxWidth: 220f, extraPadding: 24f)
                : 0f;
            const float gap = 6f;
            float reservedRight = addW + gap + (hasPickMenu ? menuBtnW + gap : 0f);

            Rect inputRow = secFlow.Next(CharacterInputRowHeight);
            Rect inpRect = new Rect(x, inputRow.y, Mathf.Max(120f, width - reservedRight), UniformCharacterFormRowHeight);
            currentBuffer = Widgets.TextField(inpRect, currentBuffer);
            NovelEditorTranslate.Tip(inpRect, tipKey);

            float nextX = inpRect.xMax + gap;
            if (hasPickMenu)
            {
                Rect menuBtnRect = new Rect(nextX, inputRow.y, menuBtnW, UniformCharacterFormRowHeight);
                onPickMenu(menuBtnRect, pickLabel, picked =>
                {
                    string trimmedPicked = picked?.Trim();
                    if (!trimmedPicked.NullOrEmpty() && !items.Contains(trimmedPicked))
                    {
                        onAdd?.Invoke(trimmedPicked);
                        currentBuffer = string.Empty;
                    }
                });
                NovelEditorTranslate.Tip(menuBtnRect, tipKey);
                nextX = menuBtnRect.xMax + gap;
            }

            if (Widgets.ButtonText(new Rect(nextX, inputRow.y, addW, UniformCharacterFormRowHeight), NovelEditorTranslate.T("RimNovel.Editor.Common.Add")))
            {
                string trimmed = currentBuffer.Trim();
                if (!trimmed.NullOrEmpty() && !items.Contains(trimmed))
                {
                    onAdd?.Invoke(trimmed);
                    currentBuffer = string.Empty;
                }
            }

            for (int i = items.Count - 1; i >= 0; i--)
            {
                Rect itemSlot = secFlow.Next(CharacterListItemHeight);
                Rect row = new Rect(x, itemSlot.y, width, UniformCharacterFormRowHeight);
                Widgets.DrawBoxSolid(row, new Color(0.12f, 0.15f, 0.19f, 0.85f));
                float rmW = MeasureLocWidth("RimNovel.Editor.Common.Remove", minWidth: 66f, maxWidth: 110f, extraPadding: 16f);
                Widgets.Label(new Rect(row.x + 8f, row.y + 3f, Mathf.Max(80f, row.width - rmW - 16f), 20f), items[i] ?? string.Empty);
                if (Widgets.ButtonText(new Rect(row.xMax - rmW - 4f, row.y + 1f, rmW, 24f), NovelEditorTranslate.T("RimNovel.Editor.Common.Remove")))
                    onRemove?.Invoke(i);
            }

            buffer = currentBuffer;
            secFlow.Space(4f);
            return secFlow.CurrentY;
        }

        private static float DrawPortraitSlotRow(float x, float width, float y, string variantSuffix, string labelText, NovelStoryDef story)
        {
            const float rowH = UniformCharacterPortraitSlotHeight;
            Rect itemRect = new Rect(x, y, width, rowH);
            Widgets.DrawBoxSolid(itemRect, new Color(0.12f, 0.15f, 0.19f, 0.85f));

            string currentPath = GetStoryPortrait(story, variantSuffix);
            Texture2D tex = !currentPath.NullOrEmpty() ? ContentFinder<Texture2D>.Get(currentPath, false) : null;
            float thumbOffsetY = (rowH - CharacterPortraitThumbSize) * 0.5f;
            Rect thumbRect = new Rect(itemRect.x + 6f, itemRect.y + thumbOffsetY, CharacterPortraitThumbSize, CharacterPortraitThumbSize);
            if (tex != null) GUI.DrawTexture(thumbRect, tex, ScaleMode.ScaleToFit);
            else Widgets.DrawBoxSolid(thumbRect, new Color(0.07f, 0.09f, 0.12f, 0.9f));

            float clearW = MeasureLocWidth("RimNovel.Editor.Common.Remove", minWidth: 64f, maxWidth: 100f, extraPadding: 14f);
            const float gap = 6f;
            float clearX = itemRect.xMax - 8f - clearW;
            float contentX = thumbRect.xMax + 8f;
            float contentW = Mathf.Max(120f, clearX - gap - contentX);

            Widgets.Label(new Rect(contentX, itemRect.y + 4f, contentW, 20f), labelText);
            string editedPath = Widgets.TextField(new Rect(contentX, itemRect.y + 25f, contentW, 24f), currentPath);
            if (!string.Equals(editedPath, currentPath, StringComparison.Ordinal))
                SetStoryPortrait(story, variantSuffix, editedPath);

            float clearBtnY = itemRect.y + (rowH - UniformControlHeight) * 0.5f;
            if (Widgets.ButtonText(new Rect(clearX, clearBtnY, clearW, UniformControlHeight), NovelEditorTranslate.T("RimNovel.Editor.Common.Remove")))
                SetStoryPortrait(story, variantSuffix, string.Empty);

            return y + UniformCharacterPortraitSlotStride;
        }

        // --- Greeting Pools ---

        private static NovelGreetingPoolDef CreateAndExportGreetingPool(string rawDefName, string rawStoryDefName)
        {
            string cleanStoryDef = rawStoryDefName?.Trim();
            string baseName = string.IsNullOrWhiteSpace(rawDefName)
                ? $"{(cleanStoryDef.NullOrEmpty() ? "Story" : cleanStoryDef)}_GreetingPool_{GlobalNovelAuthoringStore.GreetingPools.Count + 1}"
                : SanitizeSegment(rawDefName.Trim());

            string uniqueDefName = baseName;
            int suffix = 1;
            while (GlobalNovelAuthoringStore.GreetingPools.Any(p => p != null && string.Equals(p.defName, uniqueDefName, StringComparison.OrdinalIgnoreCase)) ||
                   DefDatabase<NovelGreetingPoolDef>.GetNamedSilentFail(uniqueDefName) != null)
            {
                uniqueDefName = $"{baseName}_{suffix++}";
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
            if (!cleanStoryDef.NullOrEmpty()) GlobalNovelAuthoringStore.GetOrCreateStoryDef(cleanStoryDef);
            string exportedPath = NovelGreetingPoolExporter.ExportPoolToFile(pool);
            GlobalNovelAuthoringStore.SaveToDisk();

            Messages.Message(NovelEditorTranslate.T("RimNovel.Editor.Character.PoolExportedMessage", uniqueDefName, exportedPath), MessageTypeDefOf.TaskCompletion, false);
            return pool;
        }

        private static void DrawGreetingRowControls(Rect rowRect, ref string greetingText, ref FloatRange rangeValue, string actionLabelKey, string actionTipKey, Action onAction)
        {
            float actionW = MeasureLocWidth(actionLabelKey, minWidth: 68f, maxWidth: 120f, extraPadding: 18f);
            const float rangeW = 144f;
            const float gap = 5f;
            float textW = Mathf.Max(120f, rowRect.width - rangeW - actionW - gap * 2f - 12f);

            Rect textRect = new Rect(rowRect.x + 6f, rowRect.y + 3f, textW, UniformCharacterFormRowHeight);
            greetingText = Widgets.TextField(textRect, greetingText ?? string.Empty);
            NovelEditorTranslate.Tip(textRect, "RimNovel.Editor.Character.GreetingText");

            float rangeX = rowRect.x + 12f + textW;
            Rect rangeRect = new Rect(rangeX, rowRect.y + 4f, rangeW, 24f);
            rangeValue = DrawFloatRangeRow(rangeX, rowRect.y + 4f, 0f, string.Empty, rangeValue);
            NovelEditorTranslate.Tip(rangeRect, "RimNovel.Editor.Character.GreetingRange");

            if (NovelEditorTranslate.ButtonWithTip(new Rect(rowRect.xMax - actionW - 4f, rowRect.y + 4f, actionW, 24f), actionLabelKey, actionTipKey))
                onAction?.Invoke();
        }

        private float DrawGreetingPoolsSection(float x, float width, float y, string profileStoryDefName)
        {
            List<NovelGreetingPoolDef> pools = GlobalNovelAuthoringStore.GreetingPools;
            if (string.IsNullOrWhiteSpace(poolStoryDefBuf))
                poolStoryDefBuf = profileStoryDefName?.Trim() ?? string.Empty;

            var secFlow = new VerticalFlow(x, width, y, defaultSpacing: 0f);

            Text.Font = GameFont.Medium;
            float titleW = MeasureTextWidth(NovelEditorTranslate.T("RimNovel.Editor.Character.GreetingPools"), minWidth: 160f, maxWidth: width, extraPadding: 10f, font: GameFont.Medium);
            NovelEditorTranslate.LabelWithTip(new Rect(x, secFlow.CurrentY, titleW, 26f), "RimNovel.Editor.Character.GreetingPools", "RimNovel.Editor.Character.GreetingPools");
            Text.Font = GameFont.Small;
            secFlow.Space(30f);

            DrawCreateGreetingPoolBar(ref secFlow, x, width, pools);

            if (pools.Count == 0)
            {
                float noPoolsW = MeasureLocWidth("RimNovel.Editor.Character.NoPools", minWidth: 140f, maxWidth: width, extraPadding: 8f);
                NovelEditorTranslate.LabelWithTip(new Rect(x, secFlow.CurrentY, noPoolsW, CharacterSectionHeaderHeight), "RimNovel.Editor.Character.NoPools", "RimNovel.Editor.Character.CreatePool");
                secFlow.Space(30f);
                return secFlow.CurrentY;
            }

            DrawGreetingPoolSelector(ref secFlow, x, width, pools);

            NovelGreetingPoolDef pool = pools[selectedGreetingPoolIndex];
            if (pool == null) return secFlow.CurrentY;
            pool.greetings ??= new List<NovelGreetingEntry>();

            secFlow.Space(6f);
            Rect boxRect = secFlow.Next(MeasureGreetingPoolBoxHeight(pool), spacingAfter: 8f);
            if (!DrawActiveGreetingPoolBox(boxRect, pools, pool))
                return boxRect.yMax + 8f;

            return boxRect.yMax + 8f;
        }

        private void DrawCreateGreetingPoolBar(ref VerticalFlow secFlow, float x, float width, List<NovelGreetingPoolDef> pools)
        {
            float createLblW = MeasureLocWidth("RimNovel.Editor.Character.CreatePool", minWidth: 160f, maxWidth: width, extraPadding: 8f);
            NovelEditorTranslate.LabelWithTip(secFlow.Next(CharacterSubHeaderHeight), "RimNovel.Editor.Character.CreatePool", "RimNovel.Editor.Character.CreatePool");

            float createBtnW = MeasureLocWidth("RimNovel.Editor.Character.CreateAndExportPool", minWidth: 190f, maxWidth: 280f, extraPadding: 24f);
            float storyPickBtnW = MeasureTextWidth((poolStoryDefBuf.NullOrEmpty() ? NovelEditorTranslate.T("RimNovel.Editor.Common.SelectStory") : poolStoryDefBuf) + " ▾", minWidth: 155f, maxWidth: 240f, extraPadding: 26f);
            const float gap = 6f;
            float defNameW = Mathf.Max(140f, width - createBtnW - storyPickBtnW - gap * 2f);

            Rect createRow = secFlow.Next(36f);
            Rect newPoolDefRect = new Rect(x, createRow.y, defNameW, UniformControlHeight);
            poolDefNameBuf = Widgets.TextField(newPoolDefRect, poolDefNameBuf);
            NovelEditorTranslate.Tip(newPoolDefRect, "RimNovel.Editor.Character.NewPoolDefName");

            Rect newPoolStoryRect = new Rect(newPoolDefRect.xMax + gap, createRow.y, storyPickBtnW, UniformControlHeight);
            OpenStoryDefFloatMenu(newPoolStoryRect, poolStoryDefBuf, chosenStory => poolStoryDefBuf = chosenStory);
            NovelEditorTranslate.Tip(newPoolStoryRect, "RimNovel.Editor.Character.NewPoolStory");

            if (NovelEditorTranslate.ButtonWithTip(new Rect(newPoolStoryRect.xMax + gap, createRow.y, createBtnW, UniformControlHeight), "RimNovel.Editor.Character.CreateAndExportPool", "RimNovel.Editor.Character.CreateAndExportPool"))
            {
                NovelGreetingPoolDef created = CreateAndExportGreetingPool(poolDefNameBuf, poolStoryDefBuf);
                selectedGreetingPoolIndex = Mathf.Max(0, pools.IndexOf(created));
                poolDefNameBuf = string.Empty;
            }
        }

        private void DrawGreetingPoolSelector(ref VerticalFlow secFlow, float x, float width, List<NovelGreetingPoolDef> pools)
        {
            selectedGreetingPoolIndex = Mathf.Clamp(selectedGreetingPoolIndex, 0, pools.Count - 1);
            float selPoolLblW = MeasureLocWidth("RimNovel.Editor.Character.SelectPool", minWidth: 120f, maxWidth: width, extraPadding: 8f);
            NovelEditorTranslate.LabelWithTip(secFlow.Next(CharacterSubHeaderHeight), "RimNovel.Editor.Character.SelectPool", "RimNovel.Editor.Character.SelectPool");

            for (int i = 0; i < pools.Count; i++)
            {
                NovelGreetingPoolDef p = pools[i];
                if (p == null) continue;
                Rect selectorSlot = secFlow.Next(CharacterInputRowHeight);
                Rect selectorRect = new Rect(x, selectorSlot.y, width, UniformControlHeight);
                if (i == selectedGreetingPoolIndex) Widgets.DrawBoxSolid(selectorRect, new Color(0.18f, 0.30f, 0.42f, 0.85f));
                string poolSummary = NovelEditorTranslate.T("RimNovel.Editor.Character.PoolSummary", p.defName ?? string.Empty, p.storyDefName ?? string.Empty, (p.greetings?.Count ?? 0).ToString());
                if (Widgets.ButtonText(selectorRect, poolSummary, drawBackground: false)) selectedGreetingPoolIndex = i;
                NovelEditorTranslate.Tip(selectorRect, "RimNovel.Editor.Character.SelectPool");
            }
        }

        private bool DrawActiveGreetingPoolBox(Rect boxRect, List<NovelGreetingPoolDef> pools, NovelGreetingPoolDef pool)
        {
            Widgets.DrawBoxSolidWithOutline(boxRect, new Color(0.11f, 0.14f, 0.18f, 0.92f), new Color(0.26f, 0.34f, 0.42f), 1);

            float bx = boxRect.x + GreetingPoolBoxPadding;
            float bw = boxRect.width - GreetingPoolBoxPadding * 2f;
            var boxFlow = new VerticalFlow(bx, bw, boxRect.y + GreetingPoolBoxPadding, defaultSpacing: 0f);

            Rect defRow = boxFlow.Next(GreetingPoolRowHeight);
            float poolDefLblW = MeasureLocWidth("RimNovel.Editor.Character.PoolDefName", minWidth: 85f, maxWidth: 150f, extraPadding: 8f);
            float exportPoolW = MeasureLocWidth("RimNovel.Editor.Character.ExportPool", minWidth: 120f, maxWidth: 185f, extraPadding: 22f);
            float delPoolW = MeasureLocWidth("RimNovel.Editor.Common.Delete", minWidth: 78f, maxWidth: 125f, extraPadding: 18f);

            NovelEditorTranslate.LabelWithTip(new Rect(bx, defRow.y, poolDefLblW, 24f), "RimNovel.Editor.Character.PoolDefName", "RimNovel.Editor.Character.PoolDefName");
            float delPoolX = bx + bw - delPoolW;
            float expPoolX = delPoolX - 6f - exportPoolW;
            float poolDefInpX = bx + poolDefLblW + 4f;
            Rect poolDefFieldRect = new Rect(poolDefInpX, defRow.y, Mathf.Max(110f, expPoolX - 6f - poolDefInpX), 24f);
            pool.defName = Widgets.TextField(poolDefFieldRect, pool.defName ?? string.Empty);
            NovelEditorTranslate.Tip(poolDefFieldRect, "RimNovel.Editor.Character.PoolDefName");

            if (NovelEditorTranslate.ButtonWithTip(new Rect(expPoolX, defRow.y, exportPoolW, 24f), "RimNovel.Editor.Character.ExportPool", "RimNovel.Editor.Character.ExportPool"))
            {
                string exportedPath = NovelGreetingPoolExporter.ExportPoolToFile(pool);
                GlobalNovelAuthoringStore.SaveToDisk();
                Messages.Message(NovelEditorTranslate.T("RimNovel.Editor.Character.PoolExportedMessage", pool.defName ?? string.Empty, exportedPath), MessageTypeDefOf.TaskCompletion, false);
            }

            if (NovelEditorTranslate.ButtonWithTip(new Rect(delPoolX, defRow.y, delPoolW, 24f), "RimNovel.Editor.Common.Delete", "RimNovel.Editor.Character.DeletePool"))
            {
                pools.RemoveAt(selectedGreetingPoolIndex);
                selectedGreetingPoolIndex = Mathf.Clamp(selectedGreetingPoolIndex, 0, Math.Max(0, pools.Count - 1));
                GlobalNovelAuthoringStore.SaveToDisk();
                return false;
            }

            Rect metaRow = boxFlow.Next(GreetingPoolRowStride);
            float poolStoryLblW = MeasureLocWidth("RimNovel.Editor.Character.PoolStory", minWidth: 70f, maxWidth: 130f, extraPadding: 8f);
            float poolStoryMenuW = MeasureTextWidth((pool.storyDefName.NullOrEmpty() ? NovelEditorTranslate.T("RimNovel.Editor.Common.SelectStory") : pool.storyDefName) + " ▾", minWidth: 150f, maxWidth: 240f, extraPadding: 26f);
            float poolLblW = MeasureLocWidth("RimNovel.Editor.Character.PoolLabel", minWidth: 48f, maxWidth: 110f, extraPadding: 8f);

            NovelEditorTranslate.LabelWithTip(new Rect(bx, metaRow.y + 2f, poolStoryLblW, 22f), "RimNovel.Editor.Character.PoolStory", "RimNovel.Editor.Character.PoolStory");
            Rect poolStoryMenuRect = new Rect(bx + poolStoryLblW + 4f, metaRow.y, poolStoryMenuW, UniformCharacterFormRowHeight);
            OpenStoryDefFloatMenu(poolStoryMenuRect, pool.storyDefName, chosenStory => pool.storyDefName = chosenStory);
            NovelEditorTranslate.Tip(poolStoryMenuRect, "RimNovel.Editor.Character.PoolStory");

            float poolLblX = poolStoryMenuRect.xMax + 12f;
            float poolLblInpX = poolLblX + poolLblW + 4f;
            NovelEditorTranslate.LabelWithTip(new Rect(poolLblX, metaRow.y + 2f, poolLblW, 22f), "RimNovel.Editor.Character.PoolLabel", "RimNovel.Editor.Character.PoolLabel");
            Rect poolLabelFieldRect = new Rect(poolLblInpX, metaRow.y, Mathf.Max(100f, bx + bw - poolLblInpX), UniformCharacterFormRowHeight);
            pool.label = Widgets.TextField(poolLabelFieldRect, pool.label ?? string.Empty);
            NovelEditorTranslate.Tip(poolLabelFieldRect, "RimNovel.Editor.Character.PoolLabel");

            DrawGreetingRowControls(boxFlow.Next(GreetingPoolRowStride), ref greetingTextBuf, ref greetingRangeBuf, "RimNovel.Editor.Common.Add", "RimNovel.Editor.Character.AddGreeting", () =>
            {
                string greeting = greetingTextBuf?.Trim();
                if (!greeting.NullOrEmpty())
                {
                    pool.greetings.Add(new NovelGreetingEntry { textKey = greeting, alignmentRange = greetingRangeBuf });
                    greetingTextBuf = string.Empty;
                }
            });

            for (int gIdx = pool.greetings.Count - 1; gIdx >= 0; gIdx--)
            {
                NovelGreetingEntry entry = pool.greetings[gIdx];
                if (entry == null) { pool.greetings.RemoveAt(gIdx); continue; }

                Rect entrySlot = boxFlow.Next(GreetingPoolEntryStride);
                Rect rowRect = new Rect(bx, entrySlot.y, bw, GreetingPoolRowHeight);
                Widgets.DrawBoxSolid(rowRect, new Color(0.08f, 0.10f, 0.13f, 0.85f));
                string entryText = entry.textKey ?? string.Empty;
                FloatRange entryRange = entry.alignmentRange;
                int capturedIdx = gIdx;
                DrawGreetingRowControls(rowRect, ref entryText, ref entryRange, "RimNovel.Editor.Common.Remove", "RimNovel.Editor.Character.RemoveGreeting", () => pool.greetings.RemoveAt(capturedIdx));
                entry.textKey = entryText;
                entry.alignmentRange = entryRange;
            }

            return true;
        }
    }
}
