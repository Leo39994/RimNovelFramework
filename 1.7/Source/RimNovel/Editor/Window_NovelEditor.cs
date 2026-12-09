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

        public Window_StoryDefNameInputDialog(
            string promptTitle,
            string initialValue,
            Action<string> onConfirm,
            string promptTipKey = "RimNovel.Editor.Dialog.CreateStory")
        {
            this.promptTitle = promptTitle;
            this.promptTipKey = promptTipKey;
            this.inputBuffer = initialValue ?? string.Empty;
            this.onConfirm = onConfirm;

            forcePause = true;
            absorbInputAroundWindow = true;
            closeOnClickedOutside = true;
            doCloseX = true;
            doWindowBackground = true;
            drawShadow = true;
        }

        public override void DoWindowContents(Rect inRect)
        {
            Rect titleRect = new Rect(inRect.x, inRect.y + 4f, inRect.width, 26f);
            Widgets.Label(titleRect, promptTitle);
            NovelEditorTranslate.Tip(titleRect, promptTipKey);

            GUI.SetNextControlName("StoryDefNameInputField");
            Rect inputRect = new Rect(inRect.x, inRect.y + 38f, inRect.width, 30f);
            inputBuffer = Widgets.TextField(inputRect, inputBuffer);
            NovelEditorTranslate.Tip(inputRect, promptTipKey);

            if (!focusedInitially)
            {
                focusedInitially = true;
                UI.FocusControl("StoryDefNameInputField", this);
            }

            if (Event.current.type == EventType.KeyDown &&
                (Event.current.keyCode == KeyCode.Return || Event.current.keyCode == KeyCode.KeypadEnter))
            {
                Event.current.Use();
                ConfirmAndClose();
                return;
            }

            float btnWidth = Window_NovelEditor.MeasureLocWidth("RimNovel.Editor.Common.Confirm", minWidth: 105f, maxWidth: 180f, extraPadding: 24f);
            float cancelWidth = Window_NovelEditor.MeasureLocWidth("RimNovel.Editor.Common.Cancel", minWidth: 105f, maxWidth: 180f, extraPadding: 24f);
            Rect confirmRect = new Rect(inRect.xMax - btnWidth - cancelWidth - 10f, inRect.yMax - 34f, btnWidth, 30f);
            if (NovelEditorTranslate.ButtonWithTip(confirmRect, "RimNovel.Editor.Common.Confirm", "RimNovel.Editor.Common.Confirm"))
                ConfirmAndClose();

            Rect cancelRect = new Rect(inRect.xMax - cancelWidth, inRect.yMax - 34f, cancelWidth, 30f);
            if (NovelEditorTranslate.ButtonWithTip(cancelRect, "RimNovel.Editor.Common.Cancel", "RimNovel.Editor.Common.Cancel"))
                Close();
        }

        private void ConfirmAndClose()
        {
            if (submitted) return;
            string trimmed = inputBuffer?.Trim();
            if (string.IsNullOrEmpty(trimmed))
            {
                Messages.Message(NovelEditorTranslate.T("RimNovel.Editor.Dialog.EmptyStoryWarning"), MessageTypeDefOf.RejectInput, false);
                return;
            }

            submitted = true;
            onConfirm?.Invoke(trimmed);
            Close();
        }
    }

    public class Window_ConfirmStoryDefDeleteDialog : Window
    {
        private readonly string storyDefName;
        private readonly int nodeCount;
        private readonly int storyCount;
        private readonly int ruleCount;
        private readonly Action onConfirmed;

        public override Vector2 InitialSize => new Vector2(450f, 210f);

        public Window_ConfirmStoryDefDeleteDialog(string storyDefName, int nodeCount, int storyCount, int ruleCount, Action onConfirmed)
        {
            this.storyDefName = storyDefName;
            this.nodeCount = nodeCount;
            this.storyCount = storyCount;
            this.ruleCount = ruleCount;
            this.onConfirmed = onConfirmed;

            forcePause = true;
            absorbInputAroundWindow = true;
            closeOnClickedOutside = true;
            doCloseX = true;
            doWindowBackground = true;
            drawShadow = true;
        }

        public override void DoWindowContents(Rect inRect)
        {
            Rect titleRect = new Rect(inRect.x, inRect.y + 4f, inRect.width, 28f);
            Widgets.Label(titleRect, NovelEditorTranslate.T("RimNovel.Editor.Dialog.ConfirmDeleteTitle", storyDefName ?? string.Empty));
            NovelEditorTranslate.Tip(titleRect, "RimNovel.Editor.Dialog.DeleteStory");

            Rect bodyRect = new Rect(inRect.x, inRect.y + 38f, inRect.width, 72f);
            Widgets.Label(
                bodyRect,
                NovelEditorTranslate.T(
                    "RimNovel.Editor.Dialog.ConfirmDeleteBody",
                    storyDefName ?? string.Empty,
                    nodeCount.ToString(),
                    storyCount.ToString(),
                    ruleCount.ToString()));
            NovelEditorTranslate.Tip(bodyRect, "RimNovel.Editor.Dialog.DeleteStory");

            float deleteWidth = Window_NovelEditor.MeasureLocWidth("RimNovel.Editor.Common.Delete", minWidth: 110f, maxWidth: 180f, extraPadding: 24f);
            float cancelWidth = Window_NovelEditor.MeasureLocWidth("RimNovel.Editor.Common.Cancel", minWidth: 110f, maxWidth: 180f, extraPadding: 24f);
            Rect deleteRect = new Rect(inRect.xMax - deleteWidth - cancelWidth - 10f, inRect.yMax - 34f, deleteWidth, 30f);
            if (NovelEditorTranslate.ButtonWithTip(deleteRect, "RimNovel.Editor.Common.Delete", "RimNovel.Editor.Dialog.DeleteStory"))
            {
                Close();
                onConfirmed?.Invoke();
            }

            Rect cancelRect = new Rect(inRect.xMax - cancelWidth, inRect.yMax - 34f, cancelWidth, 30f);
            if (NovelEditorTranslate.ButtonWithTip(cancelRect, "RimNovel.Editor.Common.Cancel", "RimNovel.Editor.Common.Cancel"))
                Close();
        }
    }

    // --- Main Editor Window ---

    public partial class Window_NovelEditor : Window
    {
        private const float UniformFieldHeight = 26f;
        private const float UniformControlHeight = 28f;
        private const float UniformFieldSpacing = 8f;
        private const float LabeledFieldLabelHeight = 20f;
        private const float PortraitImportFieldOffsetY = 20f;

        private readonly WorldComponent_NovelTracker tracker;

        private NovelEditorTab activeTab = NovelEditorTab.StoryWeb;
        private string activeStoryDefName = string.Empty;

        private int selectedStoryIndex = 0;
        private int selectedNodeIndex = 0;
        private int selectedRuleIndex = 0;

        private NovelNodeKind? dialogueNodeKindFilter = null;
        private string dialogueSearchQuery = string.Empty;

        private string prereqSucceedQuestBuf = string.Empty;
        private string prereqFailQuestBuf = string.Empty;
        private string blockQuestBuf = string.Empty;

        private Vector2 leftListScroll;
        private Vector2 rightFormScroll;
        private Vector2 storyWebScroll;

        private int draggingNodeGlobalIndex = -1;
        private Vector2 dragOffset;
        private int linkingFromNodeGlobalIndex = -1;
        private int linkingFromOptionIndex = 0;

        public override Vector2 InitialSize => new Vector2(1260f, 780f);

        public Window_NovelEditor()
        {
            tracker = Find.World?.GetComponent<WorldComponent_NovelTracker>();
            GlobalNovelAuthoringStore.LoadFromDisk();
            GlobalNovelAuthoringStore.SeedDefaultsIfEmpty();
            EnsureActiveStoryDefName();

            forcePause = true;
            absorbInputAroundWindow = true;
            closeOnClickedOutside = false;
            doCloseX = true;
            doWindowBackground = true;
            drawShadow = true;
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
            DrawTabStrip(rect, out float rightX, out float actionY);
            DrawShellActions(rightX, actionY);
        }

        private void DrawTabStrip(Rect rect, out float rightX, out float actionY)
        {
            NovelEditorTab[] tabs =
            {
                NovelEditorTab.StoryWeb, NovelEditorTab.Dialogues, NovelEditorTab.Characters, NovelEditorTab.Reactions
            };
            string[] tabKeys =
            {
                "RimNovel.Editor.Tab.Web", "RimNovel.Editor.Tab.Dialogues", "RimNovel.Editor.Tab.Characters", "RimNovel.Editor.Tab.Reactions"
            };
            const float tabBarHeight = 32f;
            float baseLineY = rect.y + tabBarHeight;
            Widgets.DrawLineHorizontal(rect.x, baseLineY - 1f, rect.width);

            float curX = rect.x;
            for (int i = 0; i < tabs.Length; i++)
            {
                float tabWidth = MeasureLocWidth(tabKeys[i], minWidth: 110f, maxWidth: 220f, extraPadding: 28f);
                bool isSel = activeTab == tabs[i];
                Rect tabRect = isSel
                    ? new Rect(curX, rect.y - 2f, tabWidth, tabBarHeight + 2f)
                    : new Rect(curX, rect.y + 2f, tabWidth, tabBarHeight - 2f);

                Color fillColor = isSel
                    ? new Color(0.16f, 0.21f, 0.27f, 1f)
                    : (Mouse.IsOver(tabRect) ? new Color(0.13f, 0.16f, 0.20f, 0.9f) : new Color(0.08f, 0.10f, 0.13f, 0.75f));
                Color borderColor = isSel
                    ? new Color(0.45f, 0.56f, 0.68f, 1f)
                    : new Color(0.24f, 0.30f, 0.36f, 0.85f);

                Widgets.DrawBoxSolidWithOutline(tabRect, fillColor, borderColor, 1);
                if (isSel)
                    Widgets.DrawBoxSolid(new Rect(tabRect.x + 1f, baseLineY - 2f, tabRect.width - 2f, 3f), fillColor);

                TextAnchor prevAnchor = Text.Anchor;
                GameFont prevFont = Text.Font;
                Text.Anchor = TextAnchor.MiddleCenter;
                Text.Font = GameFont.Small;
                Widgets.Label(new Rect(tabRect.x + 4f, tabRect.y, tabRect.width - 8f, tabRect.height), NovelEditorTranslate.T(tabKeys[i]));
                Text.Anchor = prevAnchor;
                Text.Font = prevFont;

                NovelEditorTranslate.Tip(tabRect, tabKeys[i]);
                if (Widgets.ButtonInvisible(tabRect))
                    activeTab = tabs[i];

                curX += tabWidth + 2f;
            }

            rightX = rect.xMax;
            actionY = rect.y + 2f;
        }

        private void DrawShellActions(float rightX, float actionY)
        {
            float exportBtnW = MeasureLocWidth("RimNovel.Editor.Shell.ExportXml", minWidth: 110f, maxWidth: 180f, extraPadding: 22f);
            rightX -= exportBtnW;
            if (NovelEditorTranslate.ButtonWithTip(new Rect(rightX, actionY, exportBtnW, UniformControlHeight), "RimNovel.Editor.Shell.ExportXml", "RimNovel.Editor.Shell.ExportXml"))
            {
                if (!activeStoryDefName.NullOrEmpty())
                {
                    string exportedPath = GlobalNovelAuthoringStore.ExportStoryPackageToXml(activeStoryDefName, includeGreetingPools: true);
                    GlobalNovelAuthoringStore.SaveToDisk();
                    int nodeCount = GlobalNovelAuthoringStore.GetNodesForStory(activeStoryDefName).Count;
                    Messages.Message($"Exported {nodeCount} node(s) for '{activeStoryDefName}' to:\n{exportedPath}", MessageTypeDefOf.TaskCompletion, false);
                }
            }

            float syncBtnW = MeasureLocWidth("RimNovel.Editor.Shell.SaveAndSync", minWidth: 120f, maxWidth: 190f, extraPadding: 22f);
            rightX -= syncBtnW + 6f;
            if (NovelEditorTranslate.ButtonWithTip(new Rect(rightX, actionY, syncBtnW, UniformControlHeight), "RimNovel.Editor.Shell.SaveAndSync", "RimNovel.Editor.Shell.SaveAndSync"))
            {
                GlobalNovelAuthoringStore.CompileAllToRuntimeDefs(logWarnings: true);
                GlobalNovelAuthoringStore.SaveToDisk();
                if (tracker?.EditorStore != null)
                {
                    tracker.EditorStore.ApplyTargetsToWorldPawns(tracker);
                    Messages.Message(NovelEditorTranslate.T("RimNovel.Editor.Shell.SavedAndSyncedMessage"), MessageTypeDefOf.PositiveEvent, false);
                }
                else
                {
                    Messages.Message(NovelEditorTranslate.T("RimNovel.Editor.Shell.SavedGlobalMessage"), MessageTypeDefOf.PositiveEvent, false);
                }
            }

            float importBtnW = MeasureLocWidth("RimNovel.Editor.Shell.ImportXml", minWidth: 120f, maxWidth: 190f, extraPadding: 22f);
            rightX -= importBtnW + 6f;
            if (NovelEditorTranslate.ButtonWithTip(new Rect(rightX, actionY, importBtnW, UniformControlHeight), "RimNovel.Editor.Shell.ImportXml", "RimNovel.Editor.Shell.ImportXml"))
            {
                int beforeNodeCount = GlobalNovelAuthoringStore.Nodes.Count;
                int beforeStoryCount = GlobalNovelAuthoringStore.StoryDefs.Count;

                var importer = tracker?.EditorStore ?? new NovelEditorRuntimeStore();
                importer.ImportExistingDefsIntoEditor(filterStoryDefName: null, overwriteExisting: true);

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
                    ApplyFlowLayoutForStory(storyId);

                int importedNodes = Math.Max(0, GlobalNovelAuthoringStore.Nodes.Count - beforeNodeCount);
                int importedStories = Math.Max(0, GlobalNovelAuthoringStore.StoryDefs.Count - beforeStoryCount);
                Messages.Message($"{NovelEditorTranslate.T("RimNovel.Editor.Shell.ImportedDefsMessage")} (+{importedStories} Stories, +{importedNodes} Nodes)", MessageTypeDefOf.NeutralEvent, false);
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
                if (!activeStoryDefName.NullOrEmpty())
                    GlobalNovelAuthoringStore.GetOrCreateStoryDef(activeStoryDefName);
                ResetInteractionState();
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
            ResetInteractionState();

            int storyIdx = GlobalNovelAuthoringStore.StoryDefs.FindIndex(s => s != null && s.defName == storyDefName);
            if (storyIdx >= 0) selectedStoryIndex = storyIdx;
        }

        private void ResetInteractionState()
        {
            draggingNodeGlobalIndex = -1;
            linkingFromNodeGlobalIndex = -1;
            linkingFromOptionIndex = 0;
        }

        private void RequestDeleteStoryDefName(string storyDefToDelete)
        {
            if (storyDefToDelete.NullOrEmpty()) return;

            int nodeCount = GlobalNovelAuthoringStore.Nodes.Count(n => n?.dialogue != null && n.dialogue.storyDefName == storyDefToDelete);
            int storyCount = GlobalNovelAuthoringStore.StoryDefs.Count(s => s != null && s.defName == storyDefToDelete);
            int ruleCount = GlobalNovelAuthoringStore.ReactionRules.Count(r => r != null && r.storyDefName == storyDefToDelete);

            Find.WindowStack.Add(new Window_ConfirmStoryDefDeleteDialog(
                storyDefToDelete, nodeCount, storyCount, ruleCount, () => DeleteStoryDefAndCleanupReferences(storyDefToDelete)));
        }

        private void DeleteStoryDefAndCleanupReferences(string storyDefToDelete)
        {
            if (storyDefToDelete.NullOrEmpty()) return;

            GlobalNovelAuthoringStore.DeleteStoryDefCompletely(storyDefToDelete);
            activeStoryDefName = GlobalNovelAuthoringStore.GetAllStoryDefNames().FirstOrDefault() ?? string.Empty;
            if (!activeStoryDefName.NullOrEmpty())
                SwitchActiveStoryDefName(activeStoryDefName);
            GlobalNovelAuthoringStore.SaveToDisk();

            Messages.Message(NovelEditorTranslate.T("RimNovel.Editor.Dialog.StoryDeletedMessage", storyDefToDelete, activeStoryDefName), MessageTypeDefOf.TaskCompletion, false);
        }

        private List<NovelEditorNode> GetActiveStoryNodes()
        {
            EnsureActiveStoryDefName();
            if (activeStoryDefName.NullOrEmpty()) return new List<NovelEditorNode>();
            return GlobalNovelAuthoringStore.Nodes.Where(n => n?.dialogue != null && n.dialogue.storyDefName == activeStoryDefName).ToList();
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

        // --- Dropdown & FloatMenu Helpers ---

        private static void ShowFloatMenu(Rect buttonRect, string buttonLabel, IEnumerable<FloatMenuOption> options)
        {
            if (!Widgets.ButtonText(buttonRect, $"{buttonLabel} ▾")) return;
            List<FloatMenuOption> list = options.ToList();
            if (list.Count > 0) Find.WindowStack.Add(new FloatMenu(list));
        }

        private static void OpenEnumFloatMenu<TEnum>(Rect buttonRect, TEnum currentValue, Action<TEnum> onSelected, Func<TEnum, string> labelFormatter = null)
            where TEnum : struct, Enum
        {
            string baseLabel = labelFormatter != null ? labelFormatter(currentValue) : currentValue.ToString();
            IEnumerable<FloatMenuOption> options = Enum.GetValues(typeof(TEnum)).Cast<TEnum>().Select(item =>
            {
                TEnum captured = item;
                string text = labelFormatter != null ? labelFormatter(captured) : captured.ToString();
                return new FloatMenuOption(text, () => onSelected(captured));
            });
            ShowFloatMenu(buttonRect, baseLabel, options);
        }

        private static void OpenStoryDefFloatMenu(Rect buttonRect, string currentStoryDefName, Action<string> onSelected)
        {
            string display = currentStoryDefName.NullOrEmpty() ? NovelEditorTranslate.T("RimNovel.Editor.Common.SelectStory") : currentStoryDefName;
            List<string> allStoryDefs = GlobalNovelAuthoringStore.GetAllStoryDefNames();
            IEnumerable<FloatMenuOption> options = allStoryDefs.Count > 0
                ? allStoryDefs.Select(d => { string c = d; return new FloatMenuOption(c, () => onSelected(c)); })
                : new[] { new FloatMenuOption(NovelEditorTranslate.T("RimNovel.Editor.Common.None"), null) };
            ShowFloatMenu(buttonRect, display, options);
        }

        private static void OpenNextNodeFloatMenu(Rect buttonRect, string storyDefName, string currentNextDefName, Action<string> onSelected)
        {
            string display = currentNextDefName.NullOrEmpty() ? NovelEditorTranslate.T("RimNovel.Editor.Common.None") : currentNextDefName;
            var options = new List<FloatMenuOption>
            {
                new FloatMenuOption(NovelEditorTranslate.T("RimNovel.Editor.Common.None"), () => onSelected(string.Empty))
            };
            foreach (string def in GlobalNovelAuthoringStore.Nodes
                .Where(n => n?.dialogue != null && (storyDefName.NullOrEmpty() || n.dialogue.storyDefName == storyDefName) && !n.dialogue.defName.NullOrEmpty())
                .Select(n => n.dialogue.defName)
                .Distinct()
                .OrderBy(d => d))
            {
                string captured = def;
                options.Add(new FloatMenuOption(captured, () => onSelected(captured)));
            }
            ShowFloatMenu(buttonRect, display, options);
        }

        private static void OpenDefFloatMenu<TDef>(
            Rect buttonRect,
            string currentDefName,
            string placeholderKey,
            bool includeClearOption,
            Action<TDef> onSelected) where TDef : Def
        {
            string display = currentDefName.NullOrEmpty() ? NovelEditorTranslate.T(placeholderKey) : currentDefName;
            var options = new List<FloatMenuOption>();
            if (includeClearOption)
                options.Add(new FloatMenuOption(NovelEditorTranslate.T("RimNovel.Editor.Common.None"), () => onSelected(null)));

            foreach (TDef def in DefDatabase<TDef>.AllDefsListForReading
                .Where(d => d != null && !d.defName.NullOrEmpty())
                .OrderBy(d => d.defName))
            {
                TDef c = def;
                string label = c.label.NullOrEmpty() ? c.defName : $"{c.defName} ({c.label})";
                options.Add(new FloatMenuOption(label, () => onSelected(c)));
            }

            if (options.Count == 0)
                options.Add(new FloatMenuOption(NovelEditorTranslate.T("RimNovel.Editor.Common.None"), null));

            ShowFloatMenu(buttonRect, display, options);
        }

        private static void OpenIncidentDefFloatMenu(Rect buttonRect, string currentIncidentDefName, Action<string> onSelected) =>
            OpenDefFloatMenu<IncidentDef>(buttonRect, currentIncidentDefName, "RimNovel.Editor.Common.SelectIncident", includeClearOption: true, d => onSelected(d?.defName ?? string.Empty));

        private static void OpenQuestScriptDefFloatMenu(Rect buttonRect, string currentQuestDefName, Action<QuestScriptDef> onSelected) =>
            OpenDefFloatMenu<QuestScriptDef>(buttonRect, currentQuestDefName, "RimNovel.Editor.Common.SelectQuest", includeClearOption: false, onSelected);

        // --- Portrait & File Helpers ---

        internal static string SanitizeSegment(string raw, string fallback = "Item")
        {
            if (string.IsNullOrWhiteSpace(raw)) return fallback;
            char[] invalid = Path.GetInvalidFileNameChars();
            string cleaned = new string(raw.Trim().Select(ch => invalid.Contains(ch) ? '_' : ch).ToArray());
            return string.IsNullOrWhiteSpace(cleaned) ? fallback : cleaned;
        }

        // Resolves portrait path by alignment variant ("Low", "High", or default).
        private static string GetStoryPortrait(NovelStoryDef story, string variantSuffix) =>
            story == null
                ? string.Empty
                : string.Equals(variantSuffix, "Low", StringComparison.OrdinalIgnoreCase) ? (story.lowAlignmentPortraitPath ?? string.Empty)
                : string.Equals(variantSuffix, "High", StringComparison.OrdinalIgnoreCase) ? (story.highAlignmentPortraitPath ?? string.Empty)
                : (story.defaultPortraitPath ?? string.Empty);

        // Updates portrait path for the requested alignment variant.
        private static void SetStoryPortrait(NovelStoryDef story, string variantSuffix, string path)
        {
            if (story == null) return;
            string clean = path ?? string.Empty;
            if (string.Equals(variantSuffix, "Low", StringComparison.OrdinalIgnoreCase)) story.lowAlignmentPortraitPath = clean;
            else if (string.Equals(variantSuffix, "High", StringComparison.OrdinalIgnoreCase)) story.highAlignmentPortraitPath = clean;
            else story.defaultPortraitPath = clean;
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
                X = x; Width = width; CurrentY = startY; DefaultSpacing = defaultSpacing;
            }

            public Rect Next(float height, float? spacingAfter = null)
            {
                var rect = new Rect(X, CurrentY, Width, height);
                CurrentY += height + (spacingAfter ?? DefaultSpacing);
                return rect;
            }

            public void Space(float height)
            {
                if (height > 0f) CurrentY += height;
            }
        }

        internal static float MeasureDynamicStackHeight(
            IEnumerable<float> itemHeights,
            float spacing = 6f,
            float headerHeight = 0f,
            float footerHeight = 0f,
            float minHeight = 0f)
        {
            float total = headerHeight + footerHeight;
            if (itemHeights != null)
                foreach (float h in itemHeights)
                    if (h > 0f) total += h + spacing;
            return Mathf.Max(minHeight, total);
        }

        internal static float MeasureLabeledFieldHeight() =>
            LabeledFieldLabelHeight + UniformFieldHeight + UniformFieldSpacing;

        internal static float MeasurePortraitImportRowHeight() =>
            PortraitImportFieldOffsetY + UniformFieldHeight;

        internal static float MeasureDropdownArrowButtonWidth(float minWidth = 34f, float maxWidth = 64f, float extraPadding = 14f) =>
            MeasureTextWidth("▾", minWidth, maxWidth, extraPadding);

        internal static float MeasureTextWidth(string text, float minWidth = 0f, float maxWidth = float.MaxValue, float extraPadding = 16f, GameFont? font = null)
        {
            GameFont prevFont = Text.Font;
            if (font.HasValue) Text.Font = font.Value;
            float measured = Text.CalcSize(text ?? string.Empty).x + extraPadding;
            if (font.HasValue) Text.Font = prevFont;
            return Mathf.Clamp(measured, minWidth, maxWidth);
        }

        internal static float MeasureLocWidth(string key, float minWidth = 0f, float maxWidth = float.MaxValue, float extraPadding = 16f, params NamedArgument[] args)
        {
            string text = args != null && args.Length > 0 ? NovelEditorTranslate.T(key, args) : NovelEditorTranslate.T(key);
            return MeasureTextWidth(text, minWidth, maxWidth, extraPadding);
        }

        private static float DrawClampedFloatField(Rect rect, float current, string tipKey, float minBound = float.NegativeInfinity, float maxBound = float.PositiveInfinity)
        {
            string raw = Widgets.TextField(rect, current.ToString("0.##", CultureInfo.InvariantCulture));
            NovelEditorTranslate.Tip(rect, tipKey);
            if (float.TryParse(raw?.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float parsed) ||
                float.TryParse(raw?.Trim(), NumberStyles.Float, CultureInfo.CurrentCulture, out parsed))
                return Mathf.Clamp(parsed, minBound, maxBound);
            return current;
        }

        private static float DrawLabeledField(float x, float width, float y, string labelKey, string tipKey, ref string value)
        {
            var flow = new VerticalFlow(x, width, y, defaultSpacing: 0f);
            NovelEditorTranslate.LabelWithTip(flow.Next(LabeledFieldLabelHeight), labelKey, tipKey);
            Rect fieldRect = flow.Next(UniformFieldHeight, spacingAfter: UniformFieldSpacing);
            value = Widgets.TextField(fieldRect, value ?? string.Empty);
            NovelEditorTranslate.Tip(fieldRect, tipKey);
            return flow.CurrentY;
        }

        private static string DrawPortraitImportRow(
            float x,
            float width,
            float y,
            string labelKey,
            string tipKey,
            string currentPortraitPath,
            string variantSuffix,
            NovelStoryDef matchingStory,
            Action<string> onAssign)
        {
            const float rowH = PortraitRowBlockHeight;
            const float thumbSize = 48f;
            const float gap = 6f;

            float poolBtnWidth = MeasureLocWidth("RimNovel.Editor.Common.FromPortraitPool", minWidth: 116f, maxWidth: 165f, extraPadding: 26f);

            var crossVariantOptions = new List<FloatMenuOption>();
            if (matchingStory != null)
            {
                string[] variants = { "Default", "Low", "High" };
                foreach (string v in variants)
                {
                    string p = GetStoryPortrait(matchingStory, v);
                    if (!p.NullOrEmpty())
                    {
                        string capturedPath = p;
                        string optionLabel = $"[{v}] {capturedPath}";
                        crossVariantOptions.Add(new FloatMenuOption(optionLabel, () => onAssign?.Invoke(capturedPath)));
                    }
                }
            }

            bool hasAnyStoryPortrait = crossVariantOptions.Count > 0;
            float reservedRight = hasAnyStoryPortrait ? poolBtnWidth + gap : 0f;

            float thumbY = y + (rowH - thumbSize) * 0.5f;
            Rect thumbRect = new Rect(x, thumbY, thumbSize, thumbSize);
            string activeTexPath = currentPortraitPath ?? string.Empty;
            Texture2D tex = !activeTexPath.NullOrEmpty() ? ContentFinder<Texture2D>.Get(activeTexPath, false) : null;
            if (tex != null)
            {
                GUI.DrawTexture(thumbRect, tex, ScaleMode.ScaleToFit);
            }
            else
            {
                Widgets.DrawBoxSolidWithOutline(thumbRect, new Color(0.07f, 0.09f, 0.12f, 0.9f), new Color(0.24f, 0.30f, 0.36f, 0.85f), 1);
            }

            float contentX = thumbRect.xMax + 8f;
            float contentW = Mathf.Max(100f, (x + width) - contentX);

            NovelEditorTranslate.LabelWithTip(new Rect(contentX, y, contentW, PortraitImportFieldOffsetY), labelKey, tipKey);

            float fieldY = y + PortraitImportFieldOffsetY;
            Rect fieldRect = new Rect(contentX, fieldY, Mathf.Max(80f, contentW - reservedRight), UniformFieldHeight);
            string edited = Widgets.TextField(fieldRect, activeTexPath);
            NovelEditorTranslate.Tip(fieldRect, tipKey);

            if (edited != activeTexPath)
            {
                onAssign?.Invoke(edited);
                currentPortraitPath = edited;
            }

            if (hasAnyStoryPortrait)
            {
                Rect poolBtnRect = new Rect(contentX + contentW - poolBtnWidth, fieldY, poolBtnWidth, UniformFieldHeight);
                ShowFloatMenu(poolBtnRect, NovelEditorTranslate.T("RimNovel.Editor.Common.FromPortraitPool"), crossVariantOptions);
                NovelEditorTranslate.Tip(poolBtnRect, "RimNovel.Editor.Common.FromPortraitPool");
            }

            return currentPortraitPath;
        }
    }
}
