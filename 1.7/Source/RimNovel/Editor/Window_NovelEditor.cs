using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimNovelFramework
{
    public enum NovelEditorTab { StoryWeb, Dialogues, Characters, Reactions }

    // --- Modal Dialogs ---

    public class Window_StoryDefNameInputDialog : Window
    {
        private readonly string promptTitle;
        private readonly string promptTipKey;
        private readonly Action<string> onConfirm;
        private string inputBuffer;
        private bool submitted;
        private bool focusedInitially;

        public override Vector2 InitialSize => new Vector2(420f, 175f);

        public Window_StoryDefNameInputDialog(string promptTitle, string initialValue, Action<string> onConfirm, string promptTipKey = "RimNovel.Editor.Dialog.CreateStory")
        {
            this.promptTitle = promptTitle;
            this.promptTipKey = promptTipKey;
            inputBuffer = initialValue ?? string.Empty;
            this.onConfirm = onConfirm;
            Window_NovelEditor.ConfigureModalWindow(this);
        }

        public override void DoWindowContents(Rect inRect)
        {
            AutoSizedWidgets.LocLabel(new Vector2(inRect.x, inRect.y + 4f), promptTitle, height: 26f, tipLocKey: promptTipKey, maxWidth: inRect.width);
            GUI.SetNextControlName("StoryDefNameInputField");
            Rect inputRect = new Rect(inRect.x, inRect.y + 38f, inRect.width, 30f);
            inputBuffer = Widgets.TextField(inputRect, inputBuffer);
            Window_NovelEditor.ApplyOptionalTip(inputRect, promptTipKey);

            if (!focusedInitially)
            {
                focusedInitially = true;
                UI.FocusControl("StoryDefNameInputField", this);
            }

            if (Event.current.type == EventType.KeyDown && (Event.current.keyCode == KeyCode.Return || Event.current.keyCode == KeyCode.KeypadEnter))
            {
                Event.current.Use();
                ConfirmAndClose();
                return;
            }

            Window_NovelEditor.DrawDialogCancelConfirmRow(inRect, () => Close(), "RimNovel.Editor.Common.Confirm", promptTipKey, ConfirmAndClose);
        }

        private void ConfirmAndClose()
        {
            if (submitted) return;
            string trimmed = inputBuffer?.Trim();
            if (string.IsNullOrEmpty(trimmed))
            {
                Messages.Message("RimNovel.Editor.Dialog.EmptyStoryWarning".Translate(), MessageTypeDefOf.RejectInput, false);
                return;
            }
            submitted = true;
            onConfirm?.Invoke(trimmed);
            Close();
        }
    }

    public class Window_StoryDefDeleteDialog : Window
    {
        private readonly string storyDefName;
        private readonly int nodeCount;
        private readonly int storyCount;
        private readonly int ruleCount;
        private readonly Action onConfirmed;

        public override Vector2 InitialSize => new Vector2(450f, 210f);

        public Window_StoryDefDeleteDialog(string storyDefName, int nodeCount, int storyCount, int ruleCount, Action onConfirmed)
        {
            this.storyDefName = storyDefName;
            this.nodeCount = nodeCount;
            this.storyCount = storyCount;
            this.ruleCount = ruleCount;
            this.onConfirmed = onConfirmed;
            Window_NovelEditor.ConfigureModalWindow(this);
        }

        public override void DoWindowContents(Rect inRect)
        {
            string safeName = storyDefName ?? string.Empty;
            AutoSizedWidgets.LocLabel(new Vector2(inRect.x, inRect.y + 4f), "RimNovel.Editor.Dialog.ConfirmDeleteTitle", height: 28f, tipLocKey: "RimNovel.Editor.Dialog.DeleteStory", maxWidth: inRect.width, args: [safeName]);
            AutoSizedWidgets.LocLabel(new Vector2(inRect.x, inRect.y + 38f), "RimNovel.Editor.Dialog.ConfirmDeleteBody", height: 72f, tipLocKey: "RimNovel.Editor.Dialog.DeleteStory", maxWidth: inRect.width, args: [safeName, nodeCount.ToString(), storyCount.ToString(), ruleCount.ToString()]);
            Window_NovelEditor.DrawDialogCancelConfirmRow(inRect, () => Close(), "RimNovel.Editor.Common.Delete", "RimNovel.Editor.Dialog.DeleteStory", () =>
            {
                Close();
                onConfirmed?.Invoke();
            });
        }
    }

    // --- Main Editor Window ---

    public partial class Window_NovelEditor : Window
    {
        // --- Shared Colors ---
        internal static readonly Color PanelBgColor = new Color(0.09f, 0.11f, 0.14f, 0.9f);
        internal static readonly Color PanelBorderColor = new Color(0.22f, 0.28f, 0.35f);
        internal static readonly Color CardBgColor = new Color(0.12f, 0.15f, 0.19f, 0.9f);
        internal static readonly Color CardBorderColor = new Color(0.26f, 0.33f, 0.41f, 1f);
        internal static readonly Color SelectedListItemBgColor = new Color(0.18f, 0.30f, 0.42f, 0.85f);
        internal static readonly Color SubRowBgColor = new Color(0.12f, 0.15f, 0.19f, 0.85f);
        internal static readonly Color DarkNestedRowBgColor = new Color(0.08f, 0.10f, 0.13f, 0.85f);
        internal static readonly Color DragHandleBgColor = new Color(0.18f, 0.22f, 0.28f, 0.95f);
        internal static readonly Color DragHandleBorderColor = new Color(0.35f, 0.43f, 0.52f);
        internal static readonly Color DragCardBgColor = new Color(0.16f, 0.24f, 0.34f, 0.65f);
        internal static readonly Color DragCardBorderColor = new Color(0.45f, 0.72f, 0.98f, 0.95f);
        internal static readonly Color DragInsertLineColor = new Color(0.45f, 0.80f, 1f, 0.95f);
        internal static readonly Color DragGhostBgColor = new Color(0.20f, 0.34f, 0.48f, 0.92f);
        internal static readonly Color DragGhostBorderColor = new Color(0.60f, 0.85f, 1f, 1f);
        internal static readonly Color InvalidFieldBorderColor = new Color(0.90f, 0.25f, 0.25f, 0.95f);

        // --- Shared Layout & Measurement Constants ---
        internal const float UniformFieldHeight = 26f;
        internal const float UniformControlHeight = 28f;
        internal const float UniformRowStride = 34f;
        internal const float UniformFieldSpacing = 8f;
        internal const float UniformSectionGap = 6f;
        internal const float UniformCardRowGap = 4f;
        internal const float LabeledFieldLabelHeight = 20f;
        internal const float PortraitImportFieldOffsetY = 20f;
        internal const float PortraitRowBlockHeight = 54f;
        internal const float PortraitThumbSize = 48f;

        internal const float LabeledFieldBlockHeight = LabeledFieldLabelHeight + UniformFieldHeight;
        internal const float PortraitImportBlockHeight = PortraitImportFieldOffsetY + UniformFieldHeight;

        private readonly WorldComponent_NovelTracker tracker;

        private NovelEditorTab activeTab = NovelEditorTab.StoryWeb;
        private string activeStoryDefName = string.Empty;

        private int selectedStoryIndex;
        private int selectedNodeIndex;
        private int selectedRuleIndex;

        private NovelNodeKind? dialogueNodeKindFilter;
        private string dialogueSearchQuery = string.Empty;

        private string prereqSucceedQuestBuf = string.Empty;
        private string prereqFailQuestBuf = string.Empty;
        private string blockQuestBuf = string.Empty;

        private Vector2 leftListScroll;
        private Vector2 rightFormScroll;

        public override Vector2 InitialSize => new Vector2(1260f, 780f);

        public Window_NovelEditor()
        {
            tracker = Find.World?.GetComponent<WorldComponent_NovelTracker>();
            GlobalNovelAuthoringStore.LoadFromDisk();
            GlobalNovelAuthoringStore.SeedDefaultsIfEmpty();
            EnsureActiveStoryDefName();
            ConfigureModalWindow(this);
            closeOnClickedOutside = false;
        }

        internal static void ConfigureModalWindow(Window window)
        {
            window.forcePause = true;
            window.absorbInputAroundWindow = true;
            window.closeOnClickedOutside = true;
            window.doCloseX = true;
            window.doWindowBackground = true;
            window.drawShadow = true;
        }

        internal static void ApplyOptionalTip(Rect rect, string tipKey)
        {
            if (tipKey.NullOrEmpty()) return;
            string resolved = tipKey.EndsWith(".Tip", StringComparison.Ordinal) ? tipKey : tipKey + ".Tip";
            if (!resolved.Translate().NullOrEmpty())
                TooltipHandler.TipRegion(rect, resolved.Translate());
        }

        internal static void DrawDialogCancelConfirmRow(Rect inRect, Action onCancel, string confirmKey, string confirmTipKey, Action onConfirm)
        {
            float y = inRect.yMax - 34f;
            if (AutoSizedWidgets.LocButtonRight(inRect.xMax, y, "RimNovel.Editor.Common.Cancel", out Rect cancelRect, height: 30f, tipLocKey: "RimNovel.Editor.Common.Cancel"))
                onCancel?.Invoke();
            if (AutoSizedWidgets.LocButtonRight(cancelRect.x - 10f, y, confirmKey, out _, height: 30f, tipLocKey: confirmTipKey))
                onConfirm?.Invoke();
        }

        public override void DoWindowContents(Rect inRect)
        {
            GlobalNovelAuthoringStore.SeedDefaultsIfEmpty();
            EnsureActiveStoryDefName();
            DrawTopBar(new Rect(inRect.x, inRect.y, inRect.width, 34f));

            Rect bodyRect = new Rect(inRect.x, inRect.y + 42f, inRect.width, inRect.height - 44f);
            switch (activeTab)
            {
                case NovelEditorTab.StoryWeb: DrawStoryWebTab(bodyRect); break;
                case NovelEditorTab.Dialogues: DrawDialoguesTab(bodyRect); break;
                case NovelEditorTab.Characters: DrawCharactersTab(bodyRect); break;
                case NovelEditorTab.Reactions: DrawReactionsTab(bodyRect); break;
            }
        }

        private void DrawTopBar(Rect rect)
        {
            NovelEditorTab[] tabs = [NovelEditorTab.StoryWeb, NovelEditorTab.Dialogues, NovelEditorTab.Characters, NovelEditorTab.Reactions];
            string[] tabKeys = ["RimNovel.Editor.Tab.Web", "RimNovel.Editor.Tab.Dialogues", "RimNovel.Editor.Tab.Characters", "RimNovel.Editor.Tab.Reactions"];
            const float tabBarHeight = 32f;
            float baseLineY = rect.y + tabBarHeight;
            Widgets.DrawLineHorizontal(rect.x, baseLineY - 1f, rect.width);

            float minTabWidth = AutoSizedWidgets.MeasureMaxLocWidth(tabKeys, font: GameFont.Small);
            float curX = rect.x;
            for (int i = 0; i < tabs.Length; i++)
            {
                bool isSel = activeTab == tabs[i];
                Rect tabRect = isSel
                    ? new Rect(curX, rect.y - 2f, minTabWidth, tabBarHeight + 2f)
                    : new Rect(curX, rect.y + 2f, minTabWidth, tabBarHeight - 2f);

                Color fillColor = isSel
                    ? new Color(0.15f, 0.20f, 0.25f, 1f)
                    : (Mouse.IsOver(tabRect) ? new Color(0.15f, 0.15f, 0.20f, 0.9f) : new Color(0.10f, 0.10f, 0.15f, 0.75f));
                Color borderColor = isSel
                    ? new Color(0.45f, 0.55f, 0.70f, 1f)
                    : new Color(0.25f, 0.30f, 0.35f, 0.85f);

                Widgets.DrawBoxSolidWithOutline(tabRect, fillColor, borderColor, 1);
                if (isSel) Widgets.DrawBoxSolid(new Rect(tabRect.x + 1f, baseLineY - 2f, tabRect.width - 2f, 3f), fillColor);

                TextAnchor prevAnchor = Text.Anchor;
                GameFont prevFont = Text.Font;
                Text.Anchor = TextAnchor.MiddleCenter;
                Text.Font = GameFont.Small;
                Widgets.Label(tabRect, tabKeys[i].Translate());
                Text.Font = prevFont;
                Text.Anchor = prevAnchor;

                ApplyOptionalTip(tabRect, tabKeys[i]);
                if (Widgets.ButtonInvisible(tabRect)) activeTab = tabs[i];
                curX += minTabWidth + 2f;
            }

            DrawShellActions(rect.xMax, rect.y + 2f);
        }

        private void DrawShellActions(float rightX, float actionY)
        {
            float minShellWidth = AutoSizedWidgets.MeasureMaxLocWidth(["RimNovel.Editor.Shell.ExportXml", "RimNovel.Editor.Shell.SaveAndSync", "RimNovel.Editor.Shell.ImportXml"]);
            if (AutoSizedWidgets.LocButtonRight(rightX, actionY, "RimNovel.Editor.Shell.ExportXml", out Rect exportRect, height: UniformControlHeight, tipLocKey: "RimNovel.Editor.Shell.ExportXml", minWidth: minShellWidth) && !activeStoryDefName.NullOrEmpty())
            {
                string exportedPath = GlobalNovelAuthoringStore.ExportStoryPackageToXml(activeStoryDefName, includeGreetingPools: true);
                GlobalNovelAuthoringStore.SaveToDisk();
                Messages.Message($"Exported {GlobalNovelAuthoringStore.GetNodesForStory(activeStoryDefName).Count} node(s) for '{activeStoryDefName}' to:\n{exportedPath}", MessageTypeDefOf.TaskCompletion, false);
            }
            if (AutoSizedWidgets.LocButtonRight(exportRect.x - 6f, actionY, "RimNovel.Editor.Shell.SaveAndSync", out Rect saveRect, height: UniformControlHeight, tipLocKey: "RimNovel.Editor.Shell.SaveAndSync", minWidth: minShellWidth))
            {
                GlobalNovelAuthoringStore.CompileAllToRuntimeDefs(logWarnings: true);
                GlobalNovelAuthoringStore.SaveToDisk();
                if (tracker?.EditorStore != null)
                {
                    tracker.EditorStore.ApplyTargetsToWorldPawns(tracker);
                    Messages.Message("RimNovel.Editor.Shell.SavedAndSyncedMessage".Translate(), MessageTypeDefOf.PositiveEvent, false);
                }
                else
                {
                    Messages.Message("RimNovel.Editor.Shell.SavedGlobalMessage".Translate(), MessageTypeDefOf.PositiveEvent, false);
                }
            }
            if (AutoSizedWidgets.LocButtonRight(saveRect.x - 6f, actionY, "RimNovel.Editor.Shell.ImportXml", out _, height: UniformControlHeight, tipLocKey: "RimNovel.Editor.Shell.ImportXml", minWidth: minShellWidth))
            {
                int beforeNodes = GlobalNovelAuthoringStore.Nodes.Count;
                int beforeStories = GlobalNovelAuthoringStore.StoryDefs.Count;

                (tracker?.EditorStore ?? new NovelEditorRuntimeStore()).ImportExistingDefsIntoEditor(filterStoryDefName: null, overwriteExisting: true);
                GlobalNovelAuthoringStore.EnsureStoryDefsForAllNodes();
                GlobalNovelAuthoringStore.CompileAllToRuntimeDefs(logWarnings: false);
                GlobalNovelAuthoringStore.SaveToDisk();

                if (activeStoryDefName.NullOrEmpty())
                {
                    string firstStory = GlobalNovelAuthoringStore.GetAllStoryDefNames().FirstOrDefault();
                    if (!firstStory.NullOrEmpty()) SwitchActiveStoryDefName(firstStory);
                }

                EnsureActiveStoryDefName();
                foreach (string storyId in GlobalNovelAuthoringStore.GetAllStoryDefNames())
                    StoryWebUtility.ApplyFlowLayout(storyId);

                Messages.Message($"{ "RimNovel.Editor.Shell.ImportedDefsMessage".Translate() } (+{Math.Max(0, GlobalNovelAuthoringStore.StoryDefs.Count - beforeStories)} Stories, +{Math.Max(0, GlobalNovelAuthoringStore.Nodes.Count - beforeNodes)} Nodes)", MessageTypeDefOf.NeutralEvent, false);
            }
        }

        // --- Story Selection, Deletion & Node Queries ---

        private void EnsureActiveStoryDefName()
        {
            GlobalNovelAuthoringStore.SeedDefaultsIfEmpty();
            GlobalNovelAuthoringStore.EnsureStoryDefsForAllNodes();

            List<string> allStoryDefs = GlobalNovelAuthoringStore.GetAllStoryDefNames();
            if (activeStoryDefName.NullOrEmpty() || !allStoryDefs.Contains(activeStoryDefName))
            {
                activeStoryDefName = allStoryDefs.FirstOrDefault() ?? string.Empty;
                if (!activeStoryDefName.NullOrEmpty()) GlobalNovelAuthoringStore.GetOrCreateStoryDef(activeStoryDefName);
                draggingNodeGlobalIndex = -1;
                linkingFromNodeGlobalIndex = -1;
                selectedNodeIndex = 0;
            }
        }

        private void SwitchActiveStoryDefName(string storyDefName)
        {
            if (storyDefName.NullOrEmpty()) return;
            GlobalNovelAuthoringStore.GetOrCreateStoryDef(storyDefName);
            activeStoryDefName = storyDefName;
            selectedNodeIndex = 0;
            dialogueNodeKindFilter = null;
            dialogueSearchQuery = string.Empty;
            draggingNodeGlobalIndex = -1;
            linkingFromNodeGlobalIndex = -1;

            int foundStoryIdx = GlobalNovelAuthoringStore.StoryDefs.FindIndex(s => s?.defName == storyDefName);
            if (foundStoryIdx >= 0) selectedStoryIndex = foundStoryIdx;
        }

        private void RequestDeleteStoryDefName(string storyDefToDelete)
        {
            if (storyDefToDelete.NullOrEmpty()) return;
            Find.WindowStack.Add(new Window_StoryDefDeleteDialog(
                storyDefToDelete,
                GlobalNovelAuthoringStore.Nodes.Count(n => n?.dialogue?.storyDefName == storyDefToDelete),
                GlobalNovelAuthoringStore.StoryDefs.Count(s => s?.defName == storyDefToDelete),
                GlobalNovelAuthoringStore.ReactionRules.Count(r => r?.storyDefName == storyDefToDelete),
                () =>
                {
                    GlobalNovelAuthoringStore.DeleteStoryDefCompletely(storyDefToDelete);
                    activeStoryDefName = GlobalNovelAuthoringStore.GetAllStoryDefNames().FirstOrDefault() ?? string.Empty;
                    if (!activeStoryDefName.NullOrEmpty()) SwitchActiveStoryDefName(activeStoryDefName);
                    GlobalNovelAuthoringStore.SaveToDisk();
                    Messages.Message("RimNovel.Editor.Dialog.StoryDeletedMessage".Translate(storyDefToDelete, activeStoryDefName), MessageTypeDefOf.TaskCompletion, false);
                }));
        }

        private List<NovelEditorNode> GetActiveStoryNodes()
        {
            EnsureActiveStoryDefName();
            return activeStoryDefName.NullOrEmpty()
                ? []
                : GlobalNovelAuthoringStore.Nodes.Where(n => n?.dialogue?.storyDefName == activeStoryDefName).ToList();
        }

        private List<NovelEditorNode> GetFilteredDialogueNodes()
        {
            IEnumerable<NovelEditorNode> query = GetActiveStoryNodes();
            if (dialogueNodeKindFilter.HasValue)
                query = query.Where(n => (n.dialogue.nodeKind?.Kind ?? NovelNodeKind.SubNode) == dialogueNodeKindFilter.Value);

            if (!dialogueSearchQuery.NullOrEmpty())
            {
                string kw = dialogueSearchQuery.Trim();
                query = query.Where(n =>
                    (!n.dialogue.defName.NullOrEmpty() && n.dialogue.defName.Contains(kw, StringComparison.OrdinalIgnoreCase)) ||
                    NodeLinesContain(n, kw) ||
                    (n.dialogue.nodeKind?.Kind ?? NovelNodeKind.SubNode).ToString().Contains(kw, StringComparison.OrdinalIgnoreCase));
            }
            return query.ToList();
        }

        // --- Layout, Measurement & Field Helpers ---

        internal struct VerticalFlow
        {
            public float X { get; }
            public float Width { get; }
            public float CurrentY { get; set; }
            public float DefaultSpacing { get; }

            public VerticalFlow(float x, float width, float startY = 0f, float defaultSpacing = 6f)
            {
                X = x;
                Width = width;
                CurrentY = startY;
                DefaultSpacing = defaultSpacing;
            }

            public Rect Next(float height, float? spacingAfter = null)
            {
                float safeHeight = Mathf.Max(0f, height);
                var rect = new Rect(X, CurrentY, Width, safeHeight);
                CurrentY += safeHeight + Mathf.Max(0f, spacingAfter ?? DefaultSpacing);
                return rect;
            }

            public void Space(float height) { if (height > 0f) CurrentY += height; }

            public void LabeledTextField(string labelKey, string tipKey, ref string value, float fieldHeight = UniformFieldHeight, float? spacingAfter = null)
            {
                Rect labelSlot = Next(LabeledFieldLabelHeight, 0f);
                AutoSizedWidgets.LocLabel(new Vector2(labelSlot.x, labelSlot.y), labelKey, height: labelSlot.height, tipLocKey: tipKey, maxWidth: labelSlot.width);
                Rect fieldRect = Next(fieldHeight, spacingAfter ?? UniformFieldSpacing);
                value = Widgets.TextField(fieldRect, value ?? string.Empty);
                if (!tipKey.NullOrEmpty()) TooltipHandler.TipRegion(fieldRect, tipKey.Translate());
            }
        }

        internal static float MeasureStackHeight(IEnumerable<float> itemHeights, float spacing = 0f, float extraHeight = 0f)
        {
            float total = Mathf.Max(0f, extraHeight);
            if (itemHeights == null) return total;
            int count = 0;
            foreach (float h in itemHeights)
            {
                if (h <= 0f) continue;
                if (count++ > 0) total += Mathf.Max(0f, spacing);
                total += h;
            }
            return Mathf.Max(0f, total);
        }

        internal static float MeasureDynamicStackHeight(IEnumerable<float> itemHeights, float spacing = 6f, float headerHeight = 0f, float footerHeight = 0f, float minHeight = 0f)
        {
            float total = Mathf.Max(0f, headerHeight) + Mathf.Max(0f, footerHeight);
            if (itemHeights != null)
                foreach (float h in itemHeights)
                    if (h > 0f) total += h + Mathf.Max(0f, spacing);
            return Mathf.Max(Mathf.Max(0f, minHeight), total);
        }

        internal static float MeasureLabeledFieldHeight() => LabeledFieldBlockHeight + UniformFieldSpacing;

        internal static float MeasurePortraitImportRowHeight() => PortraitImportBlockHeight;

        private static float DrawClampedFloatField(Rect rect, float current, string tipKey, float minBound = float.NegativeInfinity, float maxBound = float.PositiveInfinity)
        {
            string raw = Widgets.TextField(rect, current.ToString("0.##", CultureInfo.InvariantCulture));
            ApplyOptionalTip(rect, tipKey);
            if (float.TryParse(raw?.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float v)) return Mathf.Clamp(v, minBound, maxBound);
            if (float.TryParse(raw?.Trim(), NumberStyles.Float, CultureInfo.CurrentCulture, out v)) return Mathf.Clamp(v, minBound, maxBound);
            return current;
        }

        private static float DrawLabeledField(float x, float width, float y, string labelKey, string tipKey, ref string value)
        {
            var flow = new VerticalFlow(x, width, y, defaultSpacing: 0f);
            flow.LabeledTextField(labelKey, tipKey, ref value, UniformFieldHeight, UniformFieldSpacing);
            return flow.CurrentY;
        }

        // --- Shared Asset Path & Portrait Helpers ---

        internal static string SanitizeSegment(string raw, string fallback = "Item")
        {
            if (string.IsNullOrWhiteSpace(raw)) return fallback;
            string cleaned = new string(raw.Trim().Select(ch => Path.GetInvalidFileNameChars().Contains(ch) ? '_' : ch).ToArray());
            return string.IsNullOrWhiteSpace(cleaned) ? fallback : cleaned;
        }

        private static string NormalizeAssetRelativePath(string rawPath, string folderPrefix = null)
        {
            if (rawPath.NullOrEmpty()) return string.Empty;
            string p = rawPath.Trim().Replace('\\', '/').TrimStart('/');
            if (!folderPrefix.NullOrEmpty() && p.StartsWith(folderPrefix, StringComparison.OrdinalIgnoreCase))
                p = p.Substring(folderPrefix.Length);
            return Path.ChangeExtension(p, null) ?? string.Empty;
        }

        private static IEnumerable<string> EnumerateModSubfolderFiles(string subFolder, Func<string, bool> fileFilter = null)
        {
            foreach (ModContentPack mod in LoadedModManager.RunningMods)
            {
                if (mod?.RootDir.NullOrEmpty() != false) continue;
                string root = Path.Combine(mod.RootDir, subFolder);
                if (!Directory.Exists(root)) continue;

                string normalizedRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
                foreach (string file in Directory.EnumerateFiles(root, "*.*", SearchOption.AllDirectories))
                {
                    if (fileFilter != null && !fileFilter(file)) continue;
                    string fullFile = Path.GetFullPath(file);
                    if (!fullFile.StartsWith(normalizedRoot, StringComparison.OrdinalIgnoreCase)) continue;
                    string rel = fullFile.Substring(normalizedRoot.Length).Replace('\\', '/');
                    if (!rel.NullOrEmpty()) yield return rel;
                }
            }
        }

        private static void DrawPortraitAssetRow(float x, float width, float y, string labelKey, string tipKey, string currentPortraitPath, NovelStoryDef matchingStory, Action<string> onAssign)
        {
            List<string> heroArtPaths = EnumerateModSubfolderFiles("HeroArt")
                .Select(rel => Path.ChangeExtension(rel, null)?.Replace('\\', '/'))
                .Where(p => !p.NullOrEmpty() && ContentFinder<Texture2D>.Get(p, false) != null)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
                .ToList();

            List<FloatMenuOption> heroArtOptions = heroArtPaths.Count == 0
                ? [new FloatMenuOption("(No images found in HeroArt/)", null)]
                : heroArtPaths.Select(artPath => new FloatMenuOption($"HeroArt/{artPath}", () => onAssign?.Invoke(artPath))).ToList();

            var crossVariantOptions = new List<FloatMenuOption>();
            if (matchingStory != null)
            {
                foreach ((string variant, string portraitPath) in new[]
                {
                    ("Default", matchingStory.defaultPortraitPath),
                    ("Low", matchingStory.lowAlignmentPortraitPath),
                    ("High", matchingStory.highAlignmentPortraitPath)
                })
                {
                    if (!portraitPath.NullOrEmpty())
                        crossVariantOptions.Add(new FloatMenuOption($"[{variant}] {portraitPath}", () => onAssign?.Invoke(portraitPath)));
                }
            }

            const float thumbGap = 8f, buttonGap = 6f;
            Rect thumbRect = new Rect(x, y + (PortraitRowBlockHeight - PortraitThumbSize) * 0.5f, PortraitThumbSize, PortraitThumbSize);
            string activeTexPath = currentPortraitPath ?? string.Empty;
            Texture2D tex = activeTexPath.NullOrEmpty() ? null : ContentFinder<Texture2D>.Get(activeTexPath, false);
            if (tex != null) GUI.DrawTexture(thumbRect, tex, ScaleMode.ScaleToFit);
            else Widgets.DrawBoxSolidWithOutline(thumbRect, new Color(0.05f, 0.10f, 0.10f, 0.9f), new Color(0.25f, 0.30f, 0.35f, 0.85f), 1);

            float contentX = thumbRect.xMax + thumbGap;
            float rowRightX = x + width;
            float fieldY = y + PortraitImportFieldOffsetY;

            AutoSizedWidgets.LocLabel(new Vector2(contentX, y), labelKey, height: PortraitImportFieldOffsetY, tipLocKey: tipKey, isInlineLabel: false, maxWidth: Mathf.Max(0f, rowRightX - contentX));

            float rightCursor = rowRightX;
            Rect heroArtBtnRect = AutoSizedWidgets.LocDropdownButtonRight(rightCursor, fieldY, "HeroArt", heroArtOptions, height: UniformFieldHeight, tipLocKey: "HeroArt");
            rightCursor = heroArtBtnRect.x - buttonGap;

            if (crossVariantOptions.Count > 0)
            {
                Rect poolBtnRect = AutoSizedWidgets.LocDropdownButtonRight(rightCursor, fieldY, "RimNovel.Editor.Common.FromPortraitPool", crossVariantOptions, height: UniformFieldHeight, tipLocKey: "RimNovel.Editor.Common.FromPortraitPool");
                rightCursor = poolBtnRect.x - buttonGap;
            }

            Rect fieldRect = new Rect(contentX, fieldY, Mathf.Max(0f, rightCursor - contentX), UniformFieldHeight);
            string edited = Widgets.TextField(fieldRect, activeTexPath);

            string normPortrait = NormalizeAssetRelativePath(activeTexPath, "HeroArt/");
            bool isValid = activeTexPath.NullOrEmpty() || (!normPortrait.NullOrEmpty() && ContentFinder<Texture2D>.Get(normPortrait, false) != null);
            if (!isValid) Widgets.DrawBoxSolidWithOutline(fieldRect, Color.clear, InvalidFieldBorderColor, 1);

            TooltipHandler.TipRegion(fieldRect, tipKey.Translate());
            if (!string.Equals(edited, activeTexPath, StringComparison.Ordinal))
                onAssign?.Invoke(edited);
        }
    }
}
