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
        private const float CharacterListRowHeight = 34f;
        private const float CharacterListRowStride = 38f;
        private const float CharacterPortraitSlotStride = 60f;
        private const float CharacterSectionHeaderHeight = 24f;
        private const float CharacterSubHeaderHeight = 22f;
        private const float CharacterInputRowHeight = 32f;
        private const float CharacterListItemHeight = 30f;
        private const float CharacterTopStoryBlockHeight = 56f;
        private const float GreetingPoolBoxPadding = 10f;
        private const float GreetingPoolRowHeight = 32f;
        private const float GreetingPoolEntryStride = 38f;

        private int selectedGreetingPoolIndex;

        private string specificPawnThingIdBuf = string.Empty;
        private string raceThingDefInputBuf = string.Empty;
        private string pawnKindDefInputBuf = string.Empty;
        private string flagInputBuf = string.Empty;

        private string poolDefNameBuf = string.Empty;
        private string poolStoryDefBuf = string.Empty;
        private string greetingTextBuf = string.Empty;
        private FloatRange greetingRangeBuf = new FloatRange(-100f, 100f);

        // --- Tab & Profile Form ---

        private void DrawCharactersTab(Rect rect)
        {
            Rect leftRect = new Rect(rect.x, rect.y, 280f, rect.height);
            Rect rightRect = new Rect(rect.x + 292f, rect.y, rect.width - 292f, rect.height);

            Widgets.DrawBoxSolidWithOutline(leftRect, PanelBgColor, PanelBorderColor, 1);
            Widgets.DrawBoxSolidWithOutline(rightRect, PanelBgColor, PanelBorderColor, 1);

            List<NovelStoryDef> stories = GlobalNovelAuthoringStore.StoryDefs;
            DrawCharacterProfileList(leftRect, stories);
            if (stories.Count == 0) return;

            selectedStoryIndex = Mathf.Clamp(selectedStoryIndex, 0, stories.Count - 1);
            NovelStoryDef story = stories[selectedStoryIndex];
            story.specificPawnThingID ??= new List<string>();
            story.raceThingDefs ??= new List<ThingDef>();
            story.pawnKindDefs ??= new List<PawnKindDef>();
            story.initialFlags ??= new List<string>();

            Rect formOut = new Rect(rightRect.x + 14f, rightRect.y + 12f, rightRect.width - 28f, rightRect.height - 24f);
            Rect formView = new Rect(0f, 0f, formOut.width - 18f, Mathf.Max(formOut.height, MeasureCharactersProfileHeight(story, GlobalNovelAuthoringStore.GreetingPools)));
            Widgets.BeginScrollView(formOut, ref rightFormScroll, formView);

            var flow = new VerticalFlow(0f, formView.width, startY: 0f, defaultSpacing: 0f);
            if (!DrawProfileTopStoryRow(ref flow, stories, story)) { Widgets.EndScrollView(); return; }

            flow.CurrentY = DrawLabeledField(0f, formView.width, flow.CurrentY, "RimNovel.Editor.Character.FixedName", "RimNovel.Editor.Character.FixedName", ref story.fixedName);

            flow.CurrentY = DrawItemListSection(
                0f, formView.width, flow.CurrentY, "RimNovel.Editor.Character.SpecificPawnThingID",
                ref specificPawnThingIdBuf, story.specificPawnThingID, s => s,
                "RimNovel.Editor.Common.SelectPawn", DrawSpecificPawnThingIdMenuRight,
                id => { if (!story.specificPawnThingID.Contains(id)) story.specificPawnThingID.Add(id); },
                item => story.specificPawnThingID.Remove(item));

            flow.CurrentY = DrawItemListSection(
                0f, formView.width, flow.CurrentY, "RimNovel.Editor.Character.RaceThingDefs",
                ref raceThingDefInputBuf, story.raceThingDefs.Where(r => r != null && !r.defName.NullOrEmpty()), r => r.defName,
                "RimNovel.Editor.Common.SelectRace",
                (rx, ry, lbl, cb) => DrawDefPickerAddMenuRight(rx, ry, lbl, "RimNovel.Editor.Character.RaceThingDefs", story.raceThingDefs, d => d.race != null, cb),
                name => { ThingDef td = DefDatabase<ThingDef>.GetNamedSilentFail(name); if (td != null && !story.raceThingDefs.Contains(td)) story.raceThingDefs.Add(td); },
                race => story.raceThingDefs.Remove(race));

            flow.CurrentY = DrawItemListSection(
                0f, formView.width, flow.CurrentY, "RimNovel.Editor.Character.PawnKindDefs",
                ref pawnKindDefInputBuf, story.pawnKindDefs.Where(k => k != null && !k.defName.NullOrEmpty()), k => k.defName,
                "RimNovel.Editor.Common.SelectPawnKind",
                (rx, ry, lbl, cb) => DrawDefPickerAddMenuRight(rx, ry, lbl, "RimNovel.Editor.Character.PawnKindDefs", story.pawnKindDefs, null, cb),
                name => { PawnKindDef pk = DefDatabase<PawnKindDef>.GetNamedSilentFail(name); if (pk != null && !story.pawnKindDefs.Contains(pk)) story.pawnKindDefs.Add(pk); },
                kind => story.pawnKindDefs.Remove(kind));

            flow.CurrentY = DrawLabeledField(0f, formView.width, flow.CurrentY, "RimNovel.Editor.Character.AlignmentLabel", "RimNovel.Editor.Character.AlignmentLabel", ref story.alignmentLabel);
            flow.CurrentY = DrawLabeledField(0f, formView.width, flow.CurrentY, "RimNovel.Editor.Character.LowAlignmentLabel", "RimNovel.Editor.Character.LowAlignmentLabel", ref story.lowAlignmentLabel);
            flow.CurrentY = DrawLabeledField(0f, formView.width, flow.CurrentY, "RimNovel.Editor.Character.MidAlignmentLabel", "RimNovel.Editor.Character.MidAlignmentLabel", ref story.midAlignmentLabel);
            flow.CurrentY = DrawLabeledField(0f, formView.width, flow.CurrentY, "RimNovel.Editor.Character.HighAlignmentLabel", "RimNovel.Editor.Character.HighAlignmentLabel", ref story.highAlignmentLabel);
            flow.CurrentY = DrawAlignmentAndCooldownRows(flow.CurrentY, story);

            flow.CurrentY = DrawItemListSection(
                0f, formView.width, flow.CurrentY, "RimNovel.Editor.Character.InitialFlags",
                ref flagInputBuf, story.initialFlags, f => f,
                null, null,
                flag => { if (!story.initialFlags.Contains(flag)) story.initialFlags.Add(flag); },
                item => story.initialFlags.Remove(item));

            flow.Space(10f);
            AutoSizedWidgets.LocLabel(new Vector2(0f, flow.CurrentY), "RimNovel.Editor.Character.PortraitPool", height: CharacterSectionHeaderHeight, tipLocKey: "RimNovel.Editor.Character.PortraitPool", isInlineLabel: true);
            flow.Space(CharacterSectionHeaderHeight + 2f);

            DrawPortraitAssetRow(0f, formView.width, flow.CurrentY, "RimNovel.Editor.Character.PortraitDefault", "RimNovel.Editor.Character.PortraitDefault", story.defaultPortraitPath, null, val => story.defaultPortraitPath = val);
            flow.Space(CharacterPortraitSlotStride);
            DrawPortraitAssetRow(0f, formView.width, flow.CurrentY, "RimNovel.Editor.Character.PortraitLow", "RimNovel.Editor.Character.PortraitLow", story.lowAlignmentPortraitPath, null, val => story.lowAlignmentPortraitPath = val);
            flow.Space(CharacterPortraitSlotStride);
            DrawPortraitAssetRow(0f, formView.width, flow.CurrentY, "RimNovel.Editor.Character.PortraitHigh", "RimNovel.Editor.Character.PortraitHigh", story.highAlignmentPortraitPath, null, val => story.highAlignmentPortraitPath = val);
            flow.Space(CharacterPortraitSlotStride + 14f);

            Widgets.DrawLineHorizontal(0f, flow.CurrentY, formView.width);
            flow.Space(12f);

            DrawGreetingPoolsSection(formView.width, flow.CurrentY, story.defName);
            Widgets.EndScrollView();
        }

        private static Rect DrawStoryDefDropdown(Vector2 pos, string currentDefName, string tipKey, Action<string> onSelect, bool rightAligned = false, float height = UniformFieldHeight)
        {
            List<string> allStoryDefs = GlobalNovelAuthoringStore.GetAllStoryDefNames();
            string label = currentDefName.NullOrEmpty() ? "RimNovel.Editor.Common.SelectStory" : currentDefName;
            IEnumerable<FloatMenuOption> opts = allStoryDefs.Count > 0
                ? allStoryDefs.Select(d => new FloatMenuOption(d, () => onSelect?.Invoke(d)))
                : new[] { new FloatMenuOption("RimNovel.Editor.Common.None".Translate(), null) };

            return rightAligned
                ? AutoSizedWidgets.LocDropdownButtonRight(pos.x, pos.y, label, opts, height, tipKey)
                : AutoSizedWidgets.LocDropdownButton(pos, label, opts, height, tipKey);
        }

        private void DrawCharacterProfileList(Rect leftRect, List<NovelStoryDef> stories)
        {
            float btnW = Mathf.Max(0f, leftRect.width - 20f);
            if (AutoSizedWidgets.LocButton(new Vector2(leftRect.x + 10f, leftRect.y + 10f), "RimNovel.Editor.Character.NewProfile", out _, height: UniformControlHeight, tipLocKey: "RimNovel.Editor.Character.NewProfile", maxWidth: btnW))
            {
                string nextName = $"CustomStory_{stories.Count + 1}";
                stories.Add(new NovelStoryDef { defName = nextName, label = nextName, fixedName = "RimNovel.Editor.Character.DefaultDisplayName".Translate() });
                selectedStoryIndex = stories.Count - 1;
                poolStoryDefBuf = nextName;
                SwitchActiveStoryDefName(nextName);
                GlobalNovelAuthoringStore.SaveToDisk();
            }

            Rect listOut = new Rect(leftRect.x + 8f, leftRect.y + 46f, leftRect.width - 16f, leftRect.height - 54f);
            Rect listView = new Rect(0f, 0f, listOut.width - 18f, Mathf.Max(listOut.height, stories.Count * CharacterListRowStride));
            Widgets.BeginScrollView(listOut, ref leftListScroll, listView);
            for (int i = 0; i < stories.Count; i++)
            {
                NovelStoryDef s = stories[i];
                if (s == null) continue;
                Rect row = new Rect(0f, i * CharacterListRowStride, listView.width, CharacterListRowHeight);
                if (i == selectedStoryIndex) Widgets.DrawBoxSolid(row, SelectedListItemBgColor);
                string labelName = s.fixedName.NullOrEmpty() ? "RimNovel.Editor.Character.UnnamedTag".Translate().ToString() : s.fixedName;
                if (Widgets.ButtonText(row, string.IsNullOrEmpty(s.defName) ? labelName : $"{labelName} [{s.defName}]", drawBackground: false))
                {
                    selectedStoryIndex = i;
                    if (!s.defName.NullOrEmpty()) { poolStoryDefBuf = s.defName; SwitchActiveStoryDefName(s.defName); }
                }
                ApplyOptionalTip(row, "RimNovel.Editor.Character.ProfileItem");
            }
            Widgets.EndScrollView();
        }

        private bool DrawProfileTopStoryRow(ref VerticalFlow flow, List<NovelStoryDef> stories, NovelStoryDef story)
        {
            Rect topStoryRow = flow.Next(52f);
            float controlY = topStoryRow.y + 20f;
            AutoSizedWidgets.LocLabel(new Vector2(0f, topStoryRow.y), "RimNovel.Editor.Character.Story", height: 20f, tipLocKey: "RimNovel.Editor.Character.Story", isInlineLabel: true);

            Rect storyDropdownRect = DrawStoryDefDropdown(new Vector2(0f, controlY), story.defName, "RimNovel.Editor.Character.Story", d =>
            {
                story.defName = d;
                poolStoryDefBuf = d;
                SwitchActiveStoryDefName(d);
            });

            if (stories.Count > 1 && AutoSizedWidgets.LocButton(new Vector2(storyDropdownRect.xMax + 8f, controlY), "RimNovel.Editor.Character.DeleteProfile", out _, height: UniformFieldHeight, tipLocKey: "RimNovel.Editor.Character.DeleteProfile"))
            {
                string removedDefName = story.defName;
                stories.RemoveAt(selectedStoryIndex);
                selectedStoryIndex = Mathf.Clamp(selectedStoryIndex, 0, Math.Max(0, stories.Count - 1));
                if (!removedDefName.NullOrEmpty() && activeStoryDefName == removedDefName) activeStoryDefName = string.Empty;
                EnsureActiveStoryDefName();
                GlobalNovelAuthoringStore.SaveToDisk();
                return false;
            }

            flow.Space(4f);
            return true;
        }

        private static float DrawAlignmentAndCooldownRows(float y, NovelStoryDef story)
        {
            const float numFieldW = 72f;
            float curX = 0f;

            Rect initLbl = AutoSizedWidgets.LocLabel(new Vector2(curX, y + 2f), "RimNovel.Editor.Character.InitialAlignment", height: 22f, isInlineLabel: true);
            story.initialAlignment = DrawClampedFloatField(new Rect(initLbl.xMax + 4f, y, numFieldW, UniformFieldHeight), story.initialAlignment, "RimNovel.Editor.Character.InitialAlignment", -100f, 100f);

            curX = initLbl.xMax + 4f + numFieldW + 14f;
            Rect lowLbl = AutoSizedWidgets.LocLabel(new Vector2(curX, y + 2f), "RimNovel.Editor.Character.LowAlignmentMax", height: 22f, isInlineLabel: true);
            float nextLowMax = DrawClampedFloatField(new Rect(lowLbl.xMax + 4f, y, numFieldW, UniformFieldHeight), story.lowAlignmentMax, "RimNovel.Editor.Character.LowAlignmentMax", -100f, 100f);

            curX = lowLbl.xMax + 4f + numFieldW + 14f;
            Rect highLbl = AutoSizedWidgets.LocLabel(new Vector2(curX, y + 2f), "RimNovel.Editor.Character.HighAlignmentMin", height: 22f, isInlineLabel: true);
            float nextHighMin = DrawClampedFloatField(new Rect(highLbl.xMax + 4f, y, numFieldW, UniformFieldHeight), story.highAlignmentMin, "RimNovel.Editor.Character.HighAlignmentMin", -100f, 100f);

            if (!Mathf.Approximately(nextLowMax, story.lowAlignmentMax) && nextLowMax > nextHighMin) nextHighMin = nextLowMax;
            else if (!Mathf.Approximately(nextHighMin, story.highAlignmentMin) && nextHighMin < nextLowMax) nextLowMax = nextHighMin;

            story.lowAlignmentMax = nextLowMax;
            story.highAlignmentMin = nextHighMin;
            y += UniformRowStride;

            Rect cdLbl = AutoSizedWidgets.LocLabel(new Vector2(0f, y + 2f), "RimNovel.Editor.Character.CasualCooldown", height: 22f, isInlineLabel: true);
            float cdFieldX = cdLbl.xMax + 4f;
            if (int.TryParse(Widgets.TextField(new Rect(cdFieldX, y, numFieldW, UniformFieldHeight), Math.Max(0, story.casualCooldownDays).ToString())?.Trim(), out int parsedCd))
                story.casualCooldownDays = Math.Max(0, parsedCd);

            AutoSizedWidgets.LocCheckbox(new Vector2(cdFieldX + numFieldW + 14f, y), "RimNovel.Editor.Character.SyncAcrossPawns", ref story.syncAcrossPawns, height: UniformFieldHeight, tipLocKey: "RimNovel.Editor.Character.SyncAcrossPawns");
            return y + UniformRowStride;
        }

        // --- Height & Section Helpers ---

        private static float MeasureStringListSectionHeight(int itemCount) =>
            CharacterSectionHeaderHeight + CharacterInputRowHeight + Mathf.Max(0, itemCount) * CharacterListItemHeight + 4f;

        private static float MeasureGreetingPoolBoxHeight(NovelGreetingPoolDef pool) =>
            pool == null ? 0f : GreetingPoolBoxPadding * 2f + GreetingPoolRowHeight + UniformRowStride * 2f + (pool.greetings?.Count ?? 0) * GreetingPoolEntryStride;

        private float MeasureCharactersProfileHeight(NovelStoryDef story, List<NovelGreetingPoolDef> pools)
        {
            int poolCount = pools?.Count ?? 0;
            float labeledFieldH = MeasureLabeledFieldHeight();
            int activePoolIdx = Mathf.Clamp(selectedGreetingPoolIndex, 0, Math.Max(0, poolCount - 1));

            return MeasureStackHeight(new[]
            {
                CharacterTopStoryBlockHeight,
                labeledFieldH,
                MeasureStringListSectionHeight(story?.specificPawnThingID?.Count ?? 0),
                MeasureStringListSectionHeight(story?.raceThingDefs?.Count(r => r != null && !r.defName.NullOrEmpty()) ?? 0),
                MeasureStringListSectionHeight(story?.pawnKindDefs?.Count(k => k != null && !k.defName.NullOrEmpty()) ?? 0),
                labeledFieldH * 4f,
                UniformRowStride * 2f,
                MeasureStringListSectionHeight(story?.initialFlags?.Count ?? 0),
                36f,
                CharacterPortraitSlotStride * 3f,
                114f,
                poolCount > 0 ? CharacterSubHeaderHeight + poolCount * CharacterInputRowHeight + 6f : CharacterInputRowHeight - 2f,
                poolCount > 0 ? MeasureGreetingPoolBoxHeight(pools[activePoolIdx]) + 8f : 0f
            });
        }

        private static Rect DrawSpecificPawnThingIdMenuRight(float rightX, float y, string btnLabel, Action<string> onPicked)
        {
            var seen = new HashSet<string>();
            var candidates = new List<Pawn>();
            void AddPawn(Pawn p) { if (p != null && !p.ThingID.NullOrEmpty() && seen.Add(p.ThingID)) candidates.Add(p); }

            if (Current.ProgramState == ProgramState.Playing && Find.Maps != null)
                foreach (Map map in Find.Maps)
                    foreach (Pawn p in map?.mapPawns?.AllPawnsSpawned ?? Enumerable.Empty<Pawn>())
                        AddPawn(p);

            if (Find.World?.worldPawns != null)
                foreach (Pawn p in Find.World.worldPawns.AllPawnsAliveOrDead)
                    AddPawn(p);

            return AutoSizedWidgets.LocDropdownButtonRight(
                rightX, y, btnLabel,
                candidates.OrderBy(p => p.ThingID, StringComparer.Ordinal)
                    .Select(p => new FloatMenuOption(p.LabelShort.NullOrEmpty() ? p.ThingID : $"{p.ThingID} ({p.LabelShort})", () => onPicked?.Invoke(p.ThingID))),
                height: UniformFieldHeight, tipLocKey: "RimNovel.Editor.Character.SpecificPawnThingID");
        }

        private static Rect DrawDefPickerAddMenuRight<TDef>(float rightX, float y, string btnLabel, string tipKey, List<TDef> targetList, Func<TDef, bool> filter, Action<string> onPicked) where TDef : Def
        {
            if (targetList == null) return new Rect(rightX, y, 0f, UniformFieldHeight);
            return AutoSizedWidgets.LocDropdownButtonRight(
                rightX, y, btnLabel,
                DefDatabase<TDef>.AllDefsListForReading.Where(d => d != null && !d.defName.NullOrEmpty() && (filter == null || filter(d))).OrderBy(d => d.defName)
                    .Select(def => new FloatMenuOption(def.label.NullOrEmpty() ? def.defName : $"{def.defName} ({def.label})", () =>
                    {
                        if (!targetList.Contains(def)) { targetList.Add(def); onPicked?.Invoke(def.defName); }
                    })),
                height: UniformFieldHeight, tipLocKey: tipKey);
        }

        private static float DrawItemListSection<T>(
            float x, float width, float y, string sectionKey, ref string buffer,
            IEnumerable<T> items, Func<T, string> getDisplayText,
            string pickMenuLabel, Func<float, float, string, Action<string>, Rect> onPickMenu,
            Action<string> onAdd, Action<T> onRemove)
        {
            string currentBuffer = buffer ?? string.Empty;
            void TryAdd(string raw)
            {
                string trimmed = raw?.Trim();
                if (trimmed.NullOrEmpty()) return;
                onAdd?.Invoke(trimmed);
                currentBuffer = string.Empty;
            }

            var secFlow = new VerticalFlow(x, width, y, defaultSpacing: 0f);
            Rect headerSlot = secFlow.Next(CharacterSectionHeaderHeight);
            AutoSizedWidgets.LocLabel(new Vector2(headerSlot.x, headerSlot.y), sectionKey, height: headerSlot.height, tipLocKey: sectionKey, isInlineLabel: false);

            Rect inputRow = secFlow.Next(CharacterInputRowHeight);
            float rightCursor = x + width;
            if (AutoSizedWidgets.LocButtonRight(rightCursor, inputRow.y, "RimNovel.Editor.Common.Add", out Rect addBtnRect, height: UniformFieldHeight))
                TryAdd(currentBuffer);
            rightCursor = addBtnRect.x - 6f;

            if (onPickMenu != null)
                rightCursor = onPickMenu(rightCursor, inputRow.y, pickMenuLabel ?? "RimNovel.Editor.Common.None", TryAdd).x - 6f;

            Rect inpRect = new Rect(x, inputRow.y, Mathf.Max(0f, rightCursor - x), UniformFieldHeight);
            currentBuffer = Widgets.TextField(inpRect, currentBuffer);
            TooltipHandler.TipRegion(inpRect, sectionKey.Translate());

            foreach (T item in items.Reverse().ToList())
            {
                Rect itemSlot = secFlow.Next(CharacterListItemHeight);
                Rect row = new Rect(x, itemSlot.y, width, UniformFieldHeight);
                Widgets.DrawBoxSolid(row, SubRowBgColor);
                bool removed = AutoSizedWidgets.LocButtonRight(row.xMax - 4f, row.y + 1f, "RimNovel.Editor.Common.Remove", out Rect rmRect, height: 24f);
                AutoSizedWidgets.LabelWithWidth(new Vector2(row.x + 8f, row.y + 3f), getDisplayText(item) ?? string.Empty, Mathf.Max(0f, rmRect.x - 4f - (row.x + 8f)), height: 20f);
                if (removed) onRemove?.Invoke(item);
            }

            buffer = currentBuffer;
            secFlow.Space(4f);
            return secFlow.CurrentY;
        }

        // --- Greeting Pools ---

        private static void ExportPoolAndNotify(NovelGreetingPoolDef pool)
        {
            string exportedPath = NovelGreetingPoolExporter.ExportPoolToFile(pool);
            GlobalNovelAuthoringStore.SaveToDisk();
            Messages.Message("RimNovel.Editor.Character.PoolExportedMessage".Translate(pool?.defName ?? string.Empty, exportedPath), MessageTypeDefOf.TaskCompletion, false);
        }

        private static NovelGreetingPoolDef CreateAndExportGreetingPool(string rawDefName, string rawStoryDefName)
        {
            string cleanStoryDef = rawStoryDefName?.Trim() ?? string.Empty;
            string baseName = string.IsNullOrWhiteSpace(rawDefName)
                ? $"{(cleanStoryDef.NullOrEmpty() ? "Story" : cleanStoryDef)}_GreetingPool_{GlobalNovelAuthoringStore.GreetingPools.Count + 1}"
                : SanitizeSegment(rawDefName.Trim());

            string uniqueDefName = baseName;
            int suffix = 1;
            while (GlobalNovelAuthoringStore.GreetingPools.Any(p => p != null && string.Equals(p.defName, uniqueDefName, StringComparison.OrdinalIgnoreCase)) ||
                   DefDatabase<NovelGreetingPoolDef>.GetNamedSilentFail(uniqueDefName) != null)
                uniqueDefName = $"{baseName}_{suffix++}";

            var pool = new NovelGreetingPoolDef
            {
                defName = uniqueDefName,
                label = uniqueDefName,
                storyDefName = cleanStoryDef,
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
            ExportPoolAndNotify(pool);
            return pool;
        }

        private static void DrawGreetingRowControls(Rect rowRect, ref string greetingText, ref FloatRange rangeValue, string actionLocKey, Action onAction)
        {
            const float rangeW = 144f, gap = 6f;
            if (AutoSizedWidgets.LocButtonRight(rowRect.xMax - 4f, rowRect.y + 4f, actionLocKey, out Rect actionRect, height: 24f, tipLocKey: actionLocKey))
                onAction?.Invoke();

            float rangeX = actionRect.x - gap - rangeW;
            Rect rangeRect = new Rect(rangeX, rowRect.y + 4f, rangeW, 24f);
            rangeValue = DrawFloatRangeRow(rangeX, rowRect.y + 4f, 0f, string.Empty, rangeValue);
            TooltipHandler.TipRegion(rangeRect, "RimNovel.Editor.Character.GreetingRange".Translate());

            float textX = rowRect.x + 6f;
            Rect textRect = new Rect(textX, rowRect.y + 3f, Mathf.Max(0f, rangeX - gap - textX), UniformFieldHeight);
            greetingText = Widgets.TextField(textRect, greetingText ?? string.Empty);
            ApplyOptionalTip(textRect, "RimNovel.Editor.Character.GreetingText");
        }

        private float DrawGreetingPoolsSection(float width, float y, string profileStoryDefName)
        {
            List<NovelGreetingPoolDef> pools = GlobalNovelAuthoringStore.GreetingPools;
            if (string.IsNullOrWhiteSpace(poolStoryDefBuf)) poolStoryDefBuf = profileStoryDefName?.Trim() ?? string.Empty;

            var secFlow = new VerticalFlow(0f, width, y, defaultSpacing: 0f);
            AutoSizedWidgets.LocLabel(new Vector2(0f, secFlow.CurrentY), "RimNovel.Editor.Character.GreetingPools", height: 26f, tipLocKey: "RimNovel.Editor.Character.GreetingPools", isInlineLabel: false, font: GameFont.Medium);
            secFlow.Space(30f);

            DrawCreateGreetingPoolBar(ref secFlow, width, pools);

            if (pools.Count == 0)
            {
                AutoSizedWidgets.LocLabel(new Vector2(0f, secFlow.CurrentY), "RimNovel.Editor.Character.NoPools", height: CharacterSectionHeaderHeight, tipLocKey: "RimNovel.Editor.Character.CreatePool", isInlineLabel: true);
                secFlow.Space(30f);
                return secFlow.CurrentY;
            }

            DrawGreetingPoolSelector(ref secFlow, width, pools);
            NovelGreetingPoolDef pool = pools[selectedGreetingPoolIndex];
            if (pool == null) return secFlow.CurrentY;
            pool.greetings ??= new List<NovelGreetingEntry>();

            secFlow.Space(6f);
            Rect boxRect = secFlow.Next(MeasureGreetingPoolBoxHeight(pool), spacingAfter: 8f);
            DrawActiveGreetingPoolBox(boxRect, pools, pool);
            return boxRect.yMax + 8f;
        }

        private void DrawCreateGreetingPoolBar(ref VerticalFlow secFlow, float width, List<NovelGreetingPoolDef> pools)
        {
            const float gap = 6f;
            Rect subHeaderSlot = secFlow.Next(CharacterSubHeaderHeight);
            AutoSizedWidgets.LocLabel(new Vector2(subHeaderSlot.x, subHeaderSlot.y), "RimNovel.Editor.Character.CreatePool", height: subHeaderSlot.height, tipLocKey: "RimNovel.Editor.Character.CreatePool", isInlineLabel: false);

            Rect createRow = secFlow.Next(36f);
            if (AutoSizedWidgets.LocButtonRight(width, createRow.y, "RimNovel.Editor.Character.CreateAndExportPool", out Rect createBtnRect, height: UniformControlHeight, tipLocKey: "RimNovel.Editor.Character.CreateAndExportPool"))
            {
                selectedGreetingPoolIndex = Mathf.Max(0, pools.IndexOf(CreateAndExportGreetingPool(poolDefNameBuf, poolStoryDefBuf)));
                poolDefNameBuf = string.Empty;
            }

            Rect storyPickRect = DrawStoryDefDropdown(new Vector2(createBtnRect.x - gap, createRow.y), poolStoryDefBuf, "RimNovel.Editor.Character.NewPoolStory", d => poolStoryDefBuf = d, rightAligned: true, height: UniformControlHeight);
            Rect newPoolDefRect = new Rect(0f, createRow.y, Mathf.Max(0f, storyPickRect.x - gap), UniformControlHeight);
            poolDefNameBuf = Widgets.TextField(newPoolDefRect, poolDefNameBuf);
            ApplyOptionalTip(newPoolDefRect, "RimNovel.Editor.Character.NewPoolDefName");
        }

        private void DrawGreetingPoolSelector(ref VerticalFlow secFlow, float width, List<NovelGreetingPoolDef> pools)
        {
            selectedGreetingPoolIndex = Mathf.Clamp(selectedGreetingPoolIndex, 0, pools.Count - 1);
            Rect subHeaderSlot = secFlow.Next(CharacterSubHeaderHeight);
            AutoSizedWidgets.LocLabel(new Vector2(subHeaderSlot.x, subHeaderSlot.y), "RimNovel.Editor.Character.SelectPool", height: subHeaderSlot.height, tipLocKey: "RimNovel.Editor.Character.SelectPool", isInlineLabel: false);

            string selectPoolTip = "RimNovel.Editor.Character.SelectPool".Translate();
            for (int i = 0; i < pools.Count; i++)
            {
                NovelGreetingPoolDef p = pools[i];
                if (p == null) continue;
                Rect selectorSlot = secFlow.Next(CharacterInputRowHeight);
                Rect selectorRect = new Rect(0f, selectorSlot.y, width, UniformControlHeight);
                if (i == selectedGreetingPoolIndex) Widgets.DrawBoxSolid(selectorRect, SelectedListItemBgColor);
                if (Widgets.ButtonText(selectorRect, "RimNovel.Editor.Character.PoolSummary".Translate(p.defName ?? string.Empty, p.storyDefName ?? string.Empty, (p.greetings?.Count ?? 0).ToString()), drawBackground: false))
                    selectedGreetingPoolIndex = i;
                TooltipHandler.TipRegion(selectorRect, selectPoolTip);
            }
        }

        private bool DrawActiveGreetingPoolBox(Rect boxRect, List<NovelGreetingPoolDef> pools, NovelGreetingPoolDef pool)
        {
            Widgets.DrawBoxSolidWithOutline(boxRect, new Color(0.11f, 0.14f, 0.18f, 0.92f), new Color(0.26f, 0.34f, 0.42f), 1);

            float contentX = boxRect.x + GreetingPoolBoxPadding;
            float contentW = Mathf.Max(0f, boxRect.width - GreetingPoolBoxPadding * 2f);
            var boxFlow = new VerticalFlow(contentX, contentW, boxRect.y + GreetingPoolBoxPadding, defaultSpacing: 0f);

            Rect defRow = boxFlow.Next(GreetingPoolRowHeight);
            if (AutoSizedWidgets.LocButtonRight(contentX + contentW, defRow.y, "RimNovel.Editor.Common.Delete", out Rect delPoolRect, height: 24f, tipLocKey: "RimNovel.Editor.Character.DeletePool"))
            {
                pools.RemoveAt(selectedGreetingPoolIndex);
                selectedGreetingPoolIndex = Mathf.Clamp(selectedGreetingPoolIndex, 0, Math.Max(0, pools.Count - 1));
                GlobalNovelAuthoringStore.SaveToDisk();
                return false;
            }

            if (AutoSizedWidgets.LocButtonRight(delPoolRect.x - 6f, defRow.y, "RimNovel.Editor.Character.ExportPool", out Rect expPoolRect, height: 24f, tipLocKey: "RimNovel.Editor.Character.ExportPool"))
                ExportPoolAndNotify(pool);

            Rect poolDefLbl = AutoSizedWidgets.LocLabel(new Vector2(contentX, defRow.y), "RimNovel.Editor.Character.PoolDefName", height: 24f, tipLocKey: "RimNovel.Editor.Character.PoolDefName", isInlineLabel: true);
            float poolDefInpX = poolDefLbl.xMax + 4f;
            Rect poolDefFieldRect = new Rect(poolDefInpX, defRow.y, Mathf.Max(0f, expPoolRect.x - 6f - poolDefInpX), 24f);
            pool.defName = Widgets.TextField(poolDefFieldRect, pool.defName ?? string.Empty);
            TooltipHandler.TipRegion(poolDefFieldRect, "RimNovel.Editor.Character.PoolDefName".Translate());

            Rect metaRow = boxFlow.Next(UniformRowStride);
            Rect poolStoryLbl = AutoSizedWidgets.LocLabel(new Vector2(contentX, metaRow.y + 2f), "RimNovel.Editor.Character.PoolStory", height: 22f, tipLocKey: "RimNovel.Editor.Character.PoolStory", isInlineLabel: true);
            Rect poolStoryMenuRect = DrawStoryDefDropdown(new Vector2(poolStoryLbl.xMax + 4f, metaRow.y), pool.storyDefName, "RimNovel.Editor.Character.PoolStory", d => pool.storyDefName = d);

            Rect poolLbl = AutoSizedWidgets.LocLabel(new Vector2(poolStoryMenuRect.xMax + 12f, metaRow.y + 2f), "RimNovel.Editor.Character.PoolLabel", height: 22f, tipLocKey: "RimNovel.Editor.Character.PoolLabel", isInlineLabel: true);
            float poolLblInpX = poolLbl.xMax + 4f;
            Rect poolLabelFieldRect = new Rect(poolLblInpX, metaRow.y, Mathf.Max(0f, contentX + contentW - poolLblInpX), UniformFieldHeight);
            pool.label = Widgets.TextField(poolLabelFieldRect, pool.label ?? string.Empty);
            TooltipHandler.TipRegion(poolLabelFieldRect, "RimNovel.Editor.Character.PoolLabel".Translate());

            DrawGreetingRowControls(boxFlow.Next(UniformRowStride), ref greetingTextBuf, ref greetingRangeBuf, "RimNovel.Editor.Common.Add", () =>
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
                if (pool.greetings[gIdx] == null) { pool.greetings.RemoveAt(gIdx); continue; }
                Rect entrySlot = boxFlow.Next(GreetingPoolEntryStride);
                Rect rowRect = new Rect(contentX, entrySlot.y, contentW, GreetingPoolRowHeight);
                Widgets.DrawBoxSolid(rowRect, DarkNestedRowBgColor);
                int capturedIdx = gIdx;
                DrawGreetingRowControls(rowRect, ref pool.greetings[gIdx].textKey, ref pool.greetings[gIdx].alignmentRange, "RimNovel.Editor.Common.Remove", () => pool.greetings.RemoveAt(capturedIdx));
            }

            return true;
        }
    }
}
