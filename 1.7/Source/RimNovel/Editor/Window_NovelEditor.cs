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
    public enum NovelEditorTab
    {
        StoryWeb, Dialogues, Characters, Reactions
    }

    // --- Modal Dialogs ---

    // Prompt dialog for entering or renaming a StoryDef name with keyboard Enter support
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
            string promptTipKey = "RimNovel.Editor_StoryWeb_DefInput_Tip")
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

            bool enterPressed = Event.current.type == EventType.KeyDown &&
                                (Event.current.keyCode == KeyCode.Return || Event.current.keyCode == KeyCode.KeypadEnter);
            if (enterPressed)
            {
                Event.current.Use();
                ConfirmAndClose();
                return;
            }

            float btnWidth = Window_NovelEditor.MeasureLocWidth("RimNovel.Editor_Common_Confirm", minWidth: 105f, maxWidth: 180f, extraPadding: 24f);
            float cancelWidth = Window_NovelEditor.MeasureLocWidth("RimNovel.Editor_Common_Cancel", minWidth: 105f, maxWidth: 180f, extraPadding: 24f);
            Rect confirmRect = new Rect(inRect.xMax - btnWidth - cancelWidth - 10f, inRect.yMax - 34f, btnWidth, 30f);
            if (NovelEditorTranslate.ButtonWithTip(confirmRect, "RimNovel.Editor_Common_Confirm", "RimNovel.Editor_Common_Confirm_Tip"))
                ConfirmAndClose();

            Rect cancelRect = new Rect(inRect.xMax - cancelWidth, inRect.yMax - 34f, cancelWidth, 30f);
            if (NovelEditorTranslate.ButtonWithTip(cancelRect, "RimNovel.Editor_Common_Cancel", "RimNovel.Editor_Common_Cancel_Tip"))
                Close();
        }

        private void ConfirmAndClose()
        {
            if (submitted) return;
            string trimmed = inputBuffer?.Trim();
            if (string.IsNullOrEmpty(trimmed))
            {
                Messages.Message(NovelEditorTranslate.T("RimNovel.Editor_StoryWeb_EmptyDefWarning"), MessageTypeDefOf.RejectInput, false);
                return;
            }

            submitted = true;
            onConfirm?.Invoke(trimmed);
            Close();
        }
    }

    // Confirmation dialog summarizing affected nodes, profiles, and reaction rules before deleting a StoryDef
    public class Window_ConfirmStoryDefDeleteDialog : Window
    {
        private readonly string storyDefName;
        private readonly int nodeCount;
        private readonly int profileCount;
        private readonly int ruleCount;
        private readonly Action onConfirmed;

        public override Vector2 InitialSize => new Vector2(450f, 210f);

        public Window_ConfirmStoryDefDeleteDialog(string storyDefName, int nodeCount, int profileCount, int ruleCount, Action onConfirmed)
        {
            this.storyDefName = storyDefName;
            this.nodeCount = nodeCount;
            this.profileCount = profileCount;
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
            Widgets.Label(titleRect, NovelEditorTranslate.T("RimNovel.Editor_StoryWeb_ConfirmDeleteTitle", storyDefName ?? string.Empty));
            NovelEditorTranslate.Tip(titleRect, "RimNovel.Editor_StoryWeb_ConfirmDelete_Tip");

            Rect bodyRect = new Rect(inRect.x, inRect.y + 38f, inRect.width, 72f);
            Widgets.Label(
                bodyRect,
                NovelEditorTranslate.T(
                    "RimNovel.Editor_StoryWeb_ConfirmDeleteBody",
                    storyDefName ?? string.Empty,
                    nodeCount.ToString(),
                    profileCount.ToString(),
                    ruleCount.ToString())
            );
            NovelEditorTranslate.Tip(bodyRect, "RimNovel.Editor_StoryWeb_ConfirmDelete_Tip");

            float deleteWidth = Window_NovelEditor.MeasureLocWidth("RimNovel.Editor_Common_Delete", minWidth: 110f, maxWidth: 180f, extraPadding: 24f);
            float cancelWidth = Window_NovelEditor.MeasureLocWidth("RimNovel.Editor_Common_Cancel", minWidth: 110f, maxWidth: 180f, extraPadding: 24f);
            Rect deleteRect = new Rect(inRect.xMax - deleteWidth - cancelWidth - 10f, inRect.yMax - 34f, deleteWidth, 30f);
            if (NovelEditorTranslate.ButtonWithTip(deleteRect, "RimNovel.Editor_Common_Delete", "RimNovel.Editor_StoryWeb_ConfirmDelete_Tip"))
            {
                Close();
                onConfirmed?.Invoke();
            }

            Rect cancelRect = new Rect(inRect.xMax - cancelWidth, inRect.yMax - 34f, cancelWidth, 30f);
            if (NovelEditorTranslate.ButtonWithTip(cancelRect, "RimNovel.Editor_Common_Cancel", "RimNovel.Editor_Common_Cancel_Tip"))
                Close();
        }
    }

    // --- Main Editor Window ---

    // Main multi-tab visual novel authoring window
    public partial class Window_NovelEditor : Window
    {
        // --- Core State & Selection ---

        private readonly WorldComponent_NovelTracker tracker;

        private NovelEditorTab activeTab = NovelEditorTab.StoryWeb;
        private string activeStoryDefName = string.Empty;

        private int selectedProfileIndex = 0;
        private int selectedNodeIndex = 0;
        private int selectedRuleIndex = 0;

        // --- Filters & Temporary Input Buffers ---

        private NovelNodeRole? dialogueRoleFilter = null;
        private string dialogueSearchQuery = string.Empty;

        private string newPrerequisiteQuestBuffer = string.Empty;
        private string newCandidateQuestBuffer = string.Empty;

        // --- Scroll & Graph Canvas Interaction State ---

        private Vector2 leftListScroll;
        private Vector2 rightFormScroll;
        private Vector2 storyWebScroll;

        // Global node index currently being dragged or linked on the StoryWeb canvas (-1 when inactive)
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

        // --- Window Rendering & Top Bar ---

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

        // Renders tab navigation buttons on the left and global Import/Save/Export actions on the right
        private void DrawTopBar(Rect rect)
        {
            NovelEditorTab[] tabs =
            {
                NovelEditorTab.StoryWeb,
                NovelEditorTab.Dialogues,
                NovelEditorTab.Characters,
                NovelEditorTab.Reactions
            };
            string[] tabLabelKeys =
            {
                "RimNovel.Editor_Tab_StoryWeb",
                "RimNovel.Editor_Tab_Dialogues",
                "RimNovel.Editor_Tab_Characters",
                "RimNovel.Editor_Tab_Reactions"
            };
            string[] tabTipKeys =
            {
                "RimNovel.Editor_Tab_StoryWeb_Tip",
                "RimNovel.Editor_Tab_Dialogues_Tip",
                "RimNovel.Editor_Tab_Characters_Tip",
                "RimNovel.Editor_Tab_Reactions_Tip"
            };

            const float tabBarHeight = 32f;
            float baseLineY = rect.y + tabBarHeight;
            Widgets.DrawLineHorizontal(rect.x, baseLineY - 1f, rect.width);

            float curX = rect.x;
            for (int i = 0; i < tabs.Length; i++)
            {
                float tabWidth = MeasureLocWidth(tabLabelKeys[i], minWidth: 110f, maxWidth: 220f, extraPadding: 28f);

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

                string label = NovelEditorTranslate.T(tabLabelKeys[i]);
                TextAnchor prevAnchor = Text.Anchor;
                GameFont prevFont = Text.Font;
                Text.Anchor = TextAnchor.MiddleCenter;
                Text.Font = GameFont.Small;
                Widgets.Label(new Rect(tabRect.x + 4f, tabRect.y, tabRect.width - 8f, tabRect.height), label);
                Text.Anchor = prevAnchor;
                Text.Font = prevFont;

                NovelEditorTranslate.Tip(tabRect, tabTipKeys[i]);
                if (Widgets.ButtonInvisible(tabRect))
                    activeTab = tabs[i];

                curX += tabWidth + 2f;
            }

            float rightX = rect.xMax;
            float actionY = rect.y + 2f;
            const float actionH = 28f;

            float exportBtnW = MeasureLocWidth("RimNovel.Editor_TopBar_ExportXml", minWidth: 110f, maxWidth: 180f, extraPadding: 22f);
            rightX -= exportBtnW;
            if (NovelEditorTranslate.ButtonWithTip(new Rect(rightX, actionY, exportBtnW, actionH), "RimNovel.Editor_TopBar_ExportXml", "RimNovel.Editor_TopBar_ExportXml_Tip"))
            {
                GlobalNovelAuthoringStore.CompileAllToRuntimeDefs(logWarnings: false);
                GlobalNovelAuthoringStore.SaveToDisk();
                List<NovelEditorNode> targetNodes = GlobalNovelAuthoringStore.Nodes.Where(n => n != null && n.storyDefName == activeStoryDefName).ToList();
                string exportSummary = NovelXmlExporter.ExportNodesByStoryDefToFiles(targetNodes);
                Messages.Message(exportSummary, MessageTypeDefOf.TaskCompletion, false);
            }

            float syncBtnW = MeasureLocWidth("RimNovel.Editor_TopBar_SaveAndSync", minWidth: 120f, maxWidth: 190f, extraPadding: 22f);
            rightX -= syncBtnW + 6f;
            if (NovelEditorTranslate.ButtonWithTip(new Rect(rightX, actionY, syncBtnW, actionH), "RimNovel.Editor_TopBar_SaveAndSync", "RimNovel.Editor_TopBar_SaveAndSync_Tip"))
            {
                GlobalNovelAuthoringStore.CompileAllToRuntimeDefs(logWarnings: true);
                GlobalNovelAuthoringStore.SaveToDisk();
                if (tracker?.EditorStore != null)
                {
                    tracker.EditorStore.ApplyTargetsToWorldPawns(tracker);
                    Messages.Message(NovelEditorTranslate.T("RimNovel.Editor_TopBar_SavedAndSyncedMessage"), MessageTypeDefOf.PositiveEvent, false);
                }
                else
                {
                    Messages.Message(NovelEditorTranslate.T("RimNovel.Editor_TopBar_SavedGlobalMessage"), MessageTypeDefOf.PositiveEvent, false);
                }
            }

            float importBtnW = MeasureLocWidth("RimNovel.Editor_TopBar_ImportXmlDefs", minWidth: 120f, maxWidth: 190f, extraPadding: 22f);
            rightX -= importBtnW + 6f;
            if (NovelEditorTranslate.ButtonWithTip(new Rect(rightX, actionY, importBtnW, actionH), "RimNovel.Editor_TopBar_ImportXmlDefs", "RimNovel.Editor_TopBar_ImportXmlDefs_Tip"))
            {
                tracker?.EditorStore?.ImportExistingDefsIntoEditor();
                EnsureActiveStoryDefName();
                foreach (string storyId in GlobalNovelAuthoringStore.GetAllStoryDefNames())
                    ApplyRelevanceAndFlowLayoutForStory(storyId);
                Messages.Message(NovelEditorTranslate.T("RimNovel.Editor_TopBar_ImportedDefsMessage"), MessageTypeDefOf.NeutralEvent, false);
            }
        }

        // --- Story Selection, Deletion & Node Queries ---

        private void EnsureActiveStoryDefName()
        {
            GlobalNovelAuthoringStore.SeedDefaultsIfEmpty();
            GlobalNovelAuthoringStore.EnsureProfilesForAllNodeStoryDefs();

            List<string> allStoryDefs = GlobalNovelAuthoringStore.GetAllStoryDefNames();
            if (activeStoryDefName.NullOrEmpty() || !allStoryDefs.Contains(activeStoryDefName))
            {
                activeStoryDefName = allStoryDefs.FirstOrDefault() ?? string.Empty;
                if (!activeStoryDefName.NullOrEmpty())
                    GlobalNovelAuthoringStore.GetOrCreateProfile(activeStoryDefName);
                selectedNodeIndex = 0;
                linkingFromNodeGlobalIndex = -1;
                draggingNodeGlobalIndex = -1;
            }
        }

        private void SwitchActiveStoryDefName(string storyDefName)
        {
            if (storyDefName.NullOrEmpty()) return;
            GlobalNovelAuthoringStore.GetOrCreateProfile(storyDefName);
            activeStoryDefName = storyDefName;
            selectedNodeIndex = 0;
            dialogueRoleFilter = null;
            dialogueSearchQuery = string.Empty;
            linkingFromNodeGlobalIndex = -1;
            linkingFromOptionIndex = 0;
            draggingNodeGlobalIndex = -1;

            int profIdx = GlobalNovelAuthoringStore.Profiles.FindIndex(p => p.storyDefName == storyDefName);
            if (profIdx >= 0) selectedProfileIndex = profIdx;
        }

        private void RequestDeleteStoryDefName(string storyDefToDelete)
        {
            if (storyDefToDelete.NullOrEmpty()) return;

            int nodeCount = GlobalNovelAuthoringStore.Nodes.Count(n => n != null && n.storyDefName == storyDefToDelete);
            int profileCount = GlobalNovelAuthoringStore.Profiles.Count(p => p != null && p.storyDefName == storyDefToDelete);
            int ruleCount = GlobalNovelAuthoringStore.ReactionRules.Count(r => r != null && r.storyDefName == storyDefToDelete);

            Find.WindowStack.Add(new Window_ConfirmStoryDefDeleteDialog(
                storyDefToDelete, nodeCount, profileCount, ruleCount, () => DeleteStoryDefName(storyDefToDelete)));
        }

        // Removes all authoring entries for a storyDefName and clears dangling references in rules and assignments
        private void DeleteStoryDefName(string storyDefToDelete)
        {
            if (storyDefToDelete.NullOrEmpty()) return;

            GlobalNovelAuthoringStore.Nodes.RemoveAll(n => n != null && n.storyDefName == storyDefToDelete);
            GlobalNovelAuthoringStore.Profiles.RemoveAll(p => p != null && p.storyDefName == storyDefToDelete);
            GlobalNovelAuthoringStore.ReactionRules.RemoveAll(r => r != null && r.storyDefName == storyDefToDelete);

            foreach (NovelEventReactionRule r in GlobalNovelAuthoringStore.ReactionRules)
            {
                if (r != null && r.requiredStoryDefName == storyDefToDelete)
                    r.requiredStoryDefName = string.Empty;
            }

            foreach (NovelTargetAssignment a in GlobalNovelAuthoringStore.TargetAssignments)
            {
                if (a != null && a.storyDefName == storyDefToDelete)
                    a.storyDefName = string.Empty;
            }

            GlobalNovelAuthoringStore.SeedDefaultsIfEmpty();
            activeStoryDefName = GlobalNovelAuthoringStore.GetAllStoryDefNames().FirstOrDefault() ?? string.Empty;
            if (!activeStoryDefName.NullOrEmpty())
                SwitchActiveStoryDefName(activeStoryDefName);
            GlobalNovelAuthoringStore.SaveToDisk();

            Messages.Message(
                NovelEditorTranslate.T("RimNovel.Editor_StoryWeb_DefDeletedMessage", storyDefToDelete, activeStoryDefName),
                MessageTypeDefOf.TaskCompletion,
                false);
        }

        private List<NovelEditorNode> GetActiveStoryNodes()
        {
            EnsureActiveStoryDefName();
            if (activeStoryDefName.NullOrEmpty()) return new List<NovelEditorNode>();
            return GlobalNovelAuthoringStore.Nodes.Where(n => n != null && n.storyDefName == activeStoryDefName).ToList();
        }

        private List<NovelEditorNode> GetFilteredDialogueNodes()
        {
            IEnumerable<NovelEditorNode> query = GetActiveStoryNodes();

            if (dialogueRoleFilter.HasValue)
                query = query.Where(n => (n.nodeRole?.Kind ?? NovelNodeRole.SubNode) == dialogueRoleFilter.Value);

            if (!dialogueSearchQuery.NullOrEmpty())
            {
                string kw = dialogueSearchQuery.Trim();
                query = query.Where(n =>
                    (!n.defName.NullOrEmpty() && n.defName.Contains(kw, StringComparison.OrdinalIgnoreCase)) ||
                    (!n.dialogueText.NullOrEmpty() && n.dialogueText.Contains(kw, StringComparison.OrdinalIgnoreCase)) ||
                    (n.nodeRole?.Kind ?? NovelNodeRole.SubNode).ToString().Contains(kw, StringComparison.OrdinalIgnoreCase));
            }

            return query.ToList();
        }

        // --- Dropdown & FloatMenu Helpers ---

        // Draws a dropdown button and opens a FloatMenu when clicked
        private static void ShowFloatMenu(Rect buttonRect, string buttonLabel, IEnumerable<FloatMenuOption> options)
        {
            if (!Widgets.ButtonText(buttonRect, $"{buttonLabel} ▾")) return;
            List<FloatMenuOption> list = options.ToList();
            if (list.Count > 0)
                Find.WindowStack.Add(new FloatMenu(list));
        }

        private void OpenEnumFloatMenu<TEnum>(Rect buttonRect, TEnum currentValue, Action<TEnum> onSelected, Func<TEnum, string> labelFormatter = null)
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

        private void OpenStoryDefFloatMenu(Rect buttonRect, string currentStoryDefName, Action<string> onSelected)
        {
            string display = currentStoryDefName.NullOrEmpty() ? NovelEditorTranslate.T("RimNovel.Editor_Common_SelectStoryDef") : currentStoryDefName;
            List<string> allStoryDefs = GlobalNovelAuthoringStore.GetAllStoryDefNames();
            IEnumerable<FloatMenuOption> options = allStoryDefs.Count > 0
                ? allStoryDefs.Select(d => { string c = d; return new FloatMenuOption(c, () => onSelected(c)); })
                : new[] { new FloatMenuOption(NovelEditorTranslate.T("RimNovel.Editor_Common_NoStoryDefAvailable"), null) };
            ShowFloatMenu(buttonRect, display, options);
        }

        private void OpenNextNodeFloatMenu(Rect buttonRect, string storyDefName, string currentNextDefName, Action<string> onSelected)
        {
            string display = currentNextDefName.NullOrEmpty() ? NovelEditorTranslate.T("RimNovel.Editor_Common_None") : currentNextDefName;
            var options = new List<FloatMenuOption>
            {
                new FloatMenuOption(NovelEditorTranslate.T("RimNovel.Editor_Common_NoneClear"), () => onSelected(string.Empty))
            };
            foreach (string def in GlobalNovelAuthoringStore.Nodes
                .Where(n => n != null && (storyDefName.NullOrEmpty() || n.storyDefName == storyDefName) && !n.defName.NullOrEmpty())
                .Select(n => n.defName)
                .Distinct()
                .OrderBy(d => d))
            {
                string captured = def;
                options.Add(new FloatMenuOption(captured, () => onSelected(captured)));
            }
            ShowFloatMenu(buttonRect, display, options);
        }

        private void OpenIncidentDefFloatMenu(Rect buttonRect, string currentIncidentDefName, Action<string> onSelected)
        {
            string display = currentIncidentDefName.NullOrEmpty()
                ? NovelEditorTranslate.T("RimNovel.Editor_Common_SelectIncidentDef")
                : currentIncidentDefName;

            var options = new List<FloatMenuOption>
            {
                new FloatMenuOption(NovelEditorTranslate.T("RimNovel.Editor_Common_NoneClear"), () => onSelected(string.Empty))
            };

            List<IncidentDef> defs = DefDatabase<IncidentDef>.AllDefsListForReading
                .Where(d => d != null && !d.defName.NullOrEmpty())
                .OrderBy(d => d.defName)
                .ToList();

            foreach (IncidentDef def in defs)
            {
                IncidentDef c = def;
                string label = c.label.NullOrEmpty() ? c.defName : $"{c.defName} ({c.label})";
                options.Add(new FloatMenuOption(label, () => onSelected(c.defName)));
            }

            ShowFloatMenu(buttonRect, display, options);
        }

        private void OpenQuestScriptDefFloatMenu(Rect buttonRect, string currentQuestDefName, Action<string> onSelected)
        {
            string display = currentQuestDefName.NullOrEmpty() ? NovelEditorTranslate.T("RimNovel.Editor_Common_SelectQuestScriptDef") : currentQuestDefName;
            List<QuestScriptDef> defs = DefDatabase<QuestScriptDef>.AllDefsListForReading
                .Where(q => q != null && !q.defName.NullOrEmpty())
                .OrderBy(q => q.defName)
                .ToList();
            IEnumerable<FloatMenuOption> options = defs.Count > 0
                ? defs.Select(q =>
                {
                    QuestScriptDef c = q;
                    string label = c.label.NullOrEmpty() ? c.defName : $"{c.defName} ({c.label})";
                    return new FloatMenuOption(label, () => onSelected(c.defName));
                })
                : new[] { new FloatMenuOption(NovelEditorTranslate.T("RimNovel.Editor_Common_NoQuestScriptDef"), null) };
            ShowFloatMenu(buttonRect, display, options);
        }

        // --- Portrait Path Helpers ---

        private static string SanitizePathSegment(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "Item";
            char[] invalid = Path.GetInvalidFileNameChars();
            string cleaned = new string(raw.Trim().Select(ch => invalid.Contains(ch) ? '_' : ch).ToArray());
            return string.IsNullOrWhiteSpace(cleaned) ? "Item" : cleaned;
        }

        private string GetProfilePortraitForVariant(NovelEditorCharacterProfile profile, string variantSuffix)
        {
            if (profile == null) return string.Empty;
            if (string.Equals(variantSuffix, "Negative", StringComparison.OrdinalIgnoreCase))
                return profile.negativePortraitPath ?? string.Empty;
            if (string.Equals(variantSuffix, "Positive", StringComparison.OrdinalIgnoreCase))
                return profile.positivePortraitPath ?? string.Empty;
            return profile.defaultPortraitPath ?? string.Empty;
        }

        private void SetProfilePortraitForVariant(NovelEditorCharacterProfile profile, string variantSuffix, string path)
        {
            if (profile == null) return;
            string clean = path ?? string.Empty;
            if (string.Equals(variantSuffix, "Negative", StringComparison.OrdinalIgnoreCase))
                profile.negativePortraitPath = clean;
            else if (string.Equals(variantSuffix, "Positive", StringComparison.OrdinalIgnoreCase))
                profile.positivePortraitPath = clean;
            else
                profile.defaultPortraitPath = clean;
        }

        // --- Measurement & Form Field Helpers ---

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

        private static float DrawFloatField(Rect rect, float current, string tipKey, float minBound = float.NegativeInfinity)
        {
            string raw = Widgets.TextField(rect, current.ToString("0.##", CultureInfo.InvariantCulture));
            NovelEditorTranslate.Tip(rect, tipKey);
            if (float.TryParse(raw?.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float parsed) ||
                float.TryParse(raw?.Trim(), NumberStyles.Float, CultureInfo.CurrentCulture, out parsed))
            {
                return Mathf.Max(minBound, parsed);
            }
            return current;
        }

        private static float DrawLabeledField(float x, float width, float y, string labelKey, string tipKey, ref string value)
        {
            NovelEditorTranslate.LabelWithTip(new Rect(x, y, width, 20f), labelKey, tipKey);
            Rect fieldRect = new Rect(x, y + 20f, width, 26f);
            value = Widgets.TextField(fieldRect, value ?? string.Empty);
            NovelEditorTranslate.Tip(fieldRect, tipKey);
            return y + 54f;
        }

        private string DrawPortraitImportRow(
            float x,
            float width,
            float y,
            string labelKey,
            string tipKey,
            string currentValue,
            string storyDefName,
            string variantSuffix,
            NovelEditorCharacterProfile matchingProfile,
            Action<string> onAssign)
        {
            float poolBtnWidth = MeasureLocWidth("RimNovel.Editor_Common_FromPool", minWidth: 116f, maxWidth: 165f, extraPadding: 26f);
            const float gap = 6f;

            string profileVariantPath = GetProfilePortraitForVariant(matchingProfile, variantSuffix);
            bool hasProfilePortrait = matchingProfile != null && !profileVariantPath.NullOrEmpty();
            float reservedRight = hasProfilePortrait ? poolBtnWidth + gap : 0f;

            NovelEditorTranslate.LabelWithTip(new Rect(x, y, width, 20f), labelKey, tipKey);

            Rect fieldRect = new Rect(x, y + 20f, Mathf.Max(80f, width - reservedRight), 26f);
            string edited = Widgets.TextField(fieldRect, currentValue ?? string.Empty);
            NovelEditorTranslate.Tip(fieldRect, tipKey);

            if (edited != (currentValue ?? string.Empty))
            {
                onAssign?.Invoke(edited);
                currentValue = edited;
            }

            if (hasProfilePortrait)
            {
                Rect poolBtnRect = new Rect(x + width - poolBtnWidth, y + 20f, poolBtnWidth, 26f);
                var poolOpts = new[] { new FloatMenuOption(profileVariantPath, () => onAssign?.Invoke(profileVariantPath)) };
                ShowFloatMenu(poolBtnRect, NovelEditorTranslate.T("RimNovel.Editor_Common_FromPool"), poolOpts);
                NovelEditorTranslate.Tip(poolBtnRect, "RimNovel.Editor_Common_FromPool_Tip");
            }

            return currentValue;
        }
    }
}
