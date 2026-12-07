using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.QuestGen;
using UnityEngine;
using Verse;

namespace RimNovelFramework
{
    // Main visual novel dialogue window handling portraits, branching choices, flags, quests, and session history
    public class Window_VisualNovel : Window
    {
        // Snapshot of dialogue state used to restore history and cooldowns when navigating back
        private struct NovelNavigationFrame
        {
            public NovelDialogueDef dialogueDef;
            public int sessionHistoryCountAtEntry;
            public bool casualCooldownStateAtEntry;
        }

        // --- Theme & Layout Constants ---

        private static readonly Color PanelBgColor = new Color(0.08f, 0.11f, 0.14f, 0.96f);
        private static readonly Color PanelBorderColor = new Color(0.24f, 0.31f, 0.38f, 0.95f);
        private static readonly Color OptionCardBgColor = new Color(0.13f, 0.16f, 0.20f, 0.92f);
        private static readonly Color OptionCardBorderColor = new Color(0.32f, 0.39f, 0.47f, 0.85f);
        private static readonly Color OptionHoverColor = new Color(0.19f, 0.25f, 0.33f, 0.98f);
        private static readonly Color OptionHoverBorderColor = new Color(0.55f, 0.67f, 0.80f, 1f);

        // --- Context & Active Dialogue State ---

        private readonly Pawn initiator;
        private readonly Pawn target;
        private readonly WorldComponent_NovelTracker tracker;
        private readonly int initialTrackerHistoryCount;

        private NovelDialogueDef currentDef;
        private NovelDialogueDef activeStoryEntryDef;

        private readonly Stack<NovelNavigationFrame> navigationStack = new Stack<NovelNavigationFrame>();
        private readonly List<NovelHistoryEntry> sessionHistory = new List<NovelHistoryEntry>();
        private Vector2 dialogueScrollPos;
        private Vector2 optionsScrollPos;

        private bool pendingCasualCooldownOnFinish = false;
        private bool completedNormally = false;
        private bool isClosing = false;

        private string cachedGreeting;
        private string lastPickedGreetingText;

        public override Vector2 InitialSize => new Vector2(1240f, 820f);

        public Window_VisualNovel(Pawn initiator, Pawn target, NovelDialogueDef startDef)
        {
            this.initiator = initiator;
            this.target = target;
            currentDef = startDef;
            tracker = Find.World.GetComponent<WorldComponent_NovelTracker>();
            initialTrackerHistoryCount = tracker?.GetHistoryCount() ?? 0;

            if (startDef != null && startDef.nodeRole is StoryEntryRole)
                activeStoryEntryDef = startDef;

            RefreshGreetingCache();
            RecordCurrentDialogueHistory();

            forcePause = true;
            absorbInputAroundWindow = true;
            closeOnClickedOutside = false;
            doCloseX = true;
            doWindowBackground = false;
            drawShadow = true;
        }

        // --- Window Lifecycle ---

        public override void PreClose()
        {
            isClosing = true;
            if (!completedNormally && tracker != null)
            {
                tracker.TrimHistoryToCount(initialTrackerHistoryCount);
                sessionHistory.Clear();
            }
            base.PreClose();
        }

        private void CloseWindow(bool finishedNormally)
        {
            completedNormally = finishedNormally;
            isClosing = true;
            if (!completedNormally && tracker != null)
            {
                tracker.TrimHistoryToCount(initialTrackerHistoryCount);
                sessionHistory.Clear();
            }
            Close(false);
        }

        // --- Main Rendering & UI Sections ---

        public override void DoWindowContents(Rect inRect)
        {
            if (isClosing) return;

            NovelStoryDef story = tracker?.FindStoryDef(target, currentDef);
            if (story == null || currentDef == null || tracker == null)
            {
                CloseWindow(false);
                return;
            }

            float currentVal = tracker.GetAlignment(target);
            NovelAlignmentTier currentTier = tracker.GetAlignmentTier(target);
            string speakerTitle = ResolveSpeakerName(currentDef);
            string formattedText = FormatDialogueText(currentDef);

            float portraitHeight = inRect.height * 0.48f;
            float portraitWidth = inRect.width * 0.54f;
            Rect portraitRect = new Rect(
                inRect.x + (inRect.width - portraitWidth) * 0.5f,
                inRect.y - 16f,
                portraitWidth,
                portraitHeight
            );

            Texture2D activePortrait = currentDef.GetPortrait(currentTier);
            if (activePortrait != null)
                GUI.DrawTexture(portraitRect, activePortrait, ScaleMode.ScaleToFit);

            float dialogueBoxY = inRect.y + portraitHeight * 0.72f;
            float dialogueBoxHeight = Mathf.Max(136f, inRect.height * 0.195f);
            Rect dialogueBoxRect = new Rect(inRect.x + 24f, dialogueBoxY, inRect.width - 48f, dialogueBoxHeight);

            DrawAlignmentBadge(dialogueBoxRect, dialogueBoxY, currentVal, currentTier);
            DrawDialogueBox(dialogueBoxRect, formattedText);

            float optionsTopY = dialogueBoxRect.yMax + 12f;
            float optionsHeight = Mathf.Max(185f, inRect.yMax - optionsTopY - 8f);
            Rect optionsPanelRect = new Rect(dialogueBoxRect.x, optionsTopY, dialogueBoxRect.width, optionsHeight);

            DrawOptionsPanel(optionsPanelRect, currentVal, speakerTitle);

            if (isClosing) return;

            DrawSpeakerNameTag(dialogueBoxRect, dialogueBoxY, speakerTitle);
        }

        private void DrawAlignmentBadge(Rect dialogueBoxRect, float dialogueBoxY, float currentVal, NovelAlignmentTier currentTier)
        {
            string alignmentName = tracker.GetStoryAlignmentLabel(target, currentDef);
            string tierLabel = tracker.GetStoryTierLabel(target, currentTier, currentDef);

            Rect alignBadgeRect = new Rect(dialogueBoxRect.xMax - 375f, dialogueBoxY - 30f, 375f, 24f);
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.MiddleRight;
            GUI.color = GetTierColor(currentTier);

            string badgeText = "RimNovel.UI_AlignmentLabeled".CanTranslate()
                ? "RimNovel.UI_AlignmentLabeled".Translate(alignmentName, currentVal.ToString("F0"), tierLabel).ToString()
                : $"{alignmentName}: {currentVal:F0} ({tierLabel})";

            Widgets.Label(alignBadgeRect, badgeText);
            GUI.color = Color.white;
            Text.Anchor = TextAnchor.UpperLeft;
        }

        // Renders dialogue body text inside a scrollable area so long lines never clip
        private void DrawDialogueBox(Rect dialogueBoxRect, string formattedText)
        {
            Widgets.DrawBoxSolidWithOutline(dialogueBoxRect, PanelBgColor, PanelBorderColor, 2);

            GameFont prevFont = Text.Font;
            TextAnchor prevAnchor = Text.Anchor;
            Text.Font = GameFont.Medium;
            Text.Anchor = TextAnchor.UpperLeft;
            GUI.color = Color.white;

            const float horizontalPad = 26f;
            const float topPad = 18f;
            const float bottomPad = 16f;
            const float scrollbarAllowance = 22f;

            Rect scrollOutRect = new Rect(
                dialogueBoxRect.x + horizontalPad,
                dialogueBoxRect.y + topPad,
                Mathf.Max(60f, dialogueBoxRect.width - horizontalPad * 2f),
                Mathf.Max(28f, dialogueBoxRect.height - topPad - bottomPad)
            );

            string safeText = formattedText ?? string.Empty;
            float estimatedTextWidth = Mathf.Max(40f, scrollOutRect.width - scrollbarAllowance);
            float estimatedTextHeight = Text.CalcHeight(safeText, estimatedTextWidth);
            bool needsScroll = estimatedTextHeight > scrollOutRect.height;

            float innerWidth = needsScroll ? Mathf.Max(40f, scrollOutRect.width - scrollbarAllowance) : scrollOutRect.width;
            float contentHeight = Mathf.Max(scrollOutRect.height, Text.CalcHeight(safeText, innerWidth));
            Rect scrollViewRect = new Rect(0f, 0f, innerWidth, contentHeight);

            Widgets.BeginScrollView(scrollOutRect, ref dialogueScrollPos, scrollViewRect);
            Widgets.Label(new Rect(0f, 0f, innerWidth, contentHeight), safeText);
            Widgets.EndScrollView();

            Text.Font = prevFont;
            Text.Anchor = prevAnchor;
        }

        private void DrawOptionsPanel(Rect optionsPanelRect, float currentVal, string speakerTitle)
        {
            Widgets.DrawBoxSolidWithOutline(optionsPanelRect, PanelBgColor, PanelBorderColor, 2);

            const float footerHeight = 46f;
            Rect listOutRect = new Rect(
                optionsPanelRect.x + 14f,
                optionsPanelRect.y + 12f,
                optionsPanelRect.width - 28f,
                Mathf.Max(80f, optionsPanelRect.height - footerHeight - 16f)
            );

            List<NovelDialogueOption> allOptions = BuildActiveOptionsForCurrentNode();

            Text.Font = GameFont.Small;
            if (allOptions.NullOrEmpty())
            {
                DrawEndDialogueButton(listOutRect);
            }
            else
            {
                DrawScrollableOptionRows(listOutRect, allOptions, currentVal);
            }

            if (isClosing) return;

            float footerBtnY = optionsPanelRect.yMax - 38f;
            Rect backlogBtnRect = new Rect(optionsPanelRect.x + 16f, footerBtnY, 112f, 30f);
            if (Widgets.ButtonText(backlogBtnRect, "Backlog"))
                Find.WindowStack.Add(new Window_NovelBacklog(tracker.GetHistoryEntries(target), target, speakerTitle));
        }

        private void DrawEndDialogueButton(Rect listOutRect)
        {
            Rect endBtnRect = new Rect(listOutRect.x + 6f, listOutRect.y + 4f, listOutRect.width - 12f, 38f);
            if (!Widgets.ButtonText(endBtnRect, "RimNovel.UI_EndDialogue".Translate())) return;

            if (pendingCasualCooldownOnFinish)
            {
                tracker.RecordCasualChat(target);
                pendingCasualCooldownOnFinish = false;
            }
            CloseWindow(true);
        }

        // Renders dialogue choices as individual bordered cards with wrapped left-aligned text and right-aligned icons
        private void DrawScrollableOptionRows(Rect listOutRect, List<NovelDialogueOption> allOptions, float currentVal)
        {
            const float minCardHeight = 48f;
            const float cardVerticalPad = 16f;
            const float cardSpacing = 8f;
            const float horizontalPad = 18f;
            const float iconSize = 28f;
            const float iconGap = 16f;
            const float scrollbarAllowance = 22f;

            float estimatedInnerWidth = Mathf.Max(120f, listOutRect.width - scrollbarAllowance);
            float totalEstimatedHeight = 0f;
            for (int i = 0; i < allOptions.Count; i++)
            {
                NovelDialogueOption opt = allOptions[i];
                string label = ResolveOptionLabel(opt);
                bool hasIcon = opt.GetIcon() != null;
                float textWidth = Mathf.Max(40f, estimatedInnerWidth - horizontalPad * 2f - (hasIcon ? iconSize + iconGap : 0f));
                float cardH = Mathf.Max(minCardHeight, Text.CalcHeight(label, textWidth) + cardVerticalPad);
                totalEstimatedHeight += cardH + cardSpacing;
            }

            bool needsScroll = totalEstimatedHeight > listOutRect.height;
            float innerWidth = needsScroll ? listOutRect.width - scrollbarAllowance : listOutRect.width;
            Rect listViewRect = new Rect(0f, 0f, innerWidth, Mathf.Max(totalEstimatedHeight, listOutRect.height));

            Widgets.BeginScrollView(listOutRect, ref optionsScrollPos, listViewRect);

            float curOptY = 0f;
            Color disabledBgColor = new Color(0.06f, 0.08f, 0.10f, 0.72f);
            Color disabledBorderColor = new Color(0.18f, 0.21f, 0.25f, 0.65f);
            Color disabledTextColor = new Color(0.46f, 0.50f, 0.55f, 0.75f);
            Color disabledIconColor = new Color(1f, 1f, 1f, 0.35f);

            TextAnchor prevAnchor = Text.Anchor;
            Text.Anchor = TextAnchor.MiddleLeft;

            for (int i = 0; i < allOptions.Count; i++)
            {
                NovelDialogueOption opt = allOptions[i];
                bool isAvailable = opt.requiredAlignmentRange.Includes(currentVal) &&
                                   tracker.MatchesDialogueFlags(target, opt.requiredDialogueFlag, opt.forbiddenDialogueFlag);
                string optLabel = ResolveOptionLabel(opt);
                Texture2D optionIcon = opt.GetIcon();

                float reservedIconSpace = optionIcon != null ? iconSize + iconGap : 0f;
                float textAreaWidth = Mathf.Max(40f, innerWidth - horizontalPad * 2f - reservedIconSpace);
                float textHeight = Text.CalcHeight(optLabel, textAreaWidth);
                float cardHeight = Mathf.Max(minCardHeight, textHeight + cardVerticalPad);

                Rect cardRect = new Rect(0f, curOptY, innerWidth, cardHeight);
                bool isHovered = isAvailable && Mouse.IsOver(cardRect);

                Color bgCol = !isAvailable
                    ? disabledBgColor
                    : (isHovered ? OptionHoverColor : OptionCardBgColor);
                Color borderCol = !isAvailable
                    ? disabledBorderColor
                    : (isHovered ? OptionHoverBorderColor : OptionCardBorderColor);

                Widgets.DrawBoxSolidWithOutline(cardRect, bgCol, borderCol, 1);

                float drawnTextHeight = Mathf.Max(24f, textHeight);
                Rect textRect = new Rect(
                    cardRect.x + horizontalPad,
                    cardRect.y + (cardHeight - drawnTextHeight) * 0.5f,
                    textAreaWidth,
                    drawnTextHeight
                );

                GUI.color = isAvailable
                    ? (opt.action is BackAction ? new Color(0.94f, 0.84f, 0.48f) : Color.white)
                    : disabledTextColor;
                Widgets.Label(textRect, optLabel);

                if (optionIcon != null)
                {
                    Rect iconRect = new Rect(
                        cardRect.xMax - horizontalPad - iconSize,
                        cardRect.y + (cardHeight - iconSize) * 0.5f,
                        iconSize,
                        iconSize
                    );
                    GUI.color = isAvailable ? Color.white : disabledIconColor;
                    GUI.DrawTexture(iconRect, optionIcon, ScaleMode.ScaleToFit);
                }

                GUI.color = Color.white;

                if (isAvailable && Widgets.ButtonInvisible(cardRect))
                {
                    HandleOptionSelected(opt, optLabel);
                    break;
                }

                curOptY += cardHeight + cardSpacing;
            }

            Text.Anchor = prevAnchor;
            Widgets.EndScrollView();
        }

        private static string ResolveOptionLabel(NovelDialogueOption opt)
        {
            if (opt == null || opt.optionTextKey.NullOrEmpty())
                return "RimNovel.UI_Continue".Translate().ToString();

            return opt.optionTextKey.CanTranslate()
                ? opt.optionTextKey.Translate().ToString()
                : opt.optionTextKey;
        }

        private void DrawSpeakerNameTag(Rect dialogueBoxRect, float dialogueBoxY, string speakerTitle)
        {
            Rect nameTagRect = new Rect(dialogueBoxRect.x + 20f, dialogueBoxY - 44f, 270f, 46f);
            Widgets.DrawBoxSolidWithOutline(nameTagRect, PanelBgColor, PanelBorderColor, 2);

            Text.Font = GameFont.Medium;
            Text.Anchor = TextAnchor.MiddleLeft;
            GUI.color = Color.white;
            Widgets.Label(
                new Rect(nameTagRect.x + 18f, nameTagRect.y + 2f, nameTagRect.width - 28f, nameTagRect.height - 4f),
                speakerTitle
            );
            Text.Anchor = TextAnchor.UpperLeft;
        }

        // --- Option Resolution & Side Effects ---

        // Combines static node options with dynamically unlocked StoryEntry nodes inserted at the top of RootHub
        private List<NovelDialogueOption> BuildActiveOptionsForCurrentNode()
        {
            var list = new List<NovelDialogueOption>();
            if (currentDef?.options != null)
                list.AddRange(currentDef.options.Where(o => o != null));

            if (currentDef?.nodeRole is RootHubRole && tracker != null)
            {
                var existingTargets = new HashSet<string>(
                    list.Select(o => o.action as GoToNodeAction)
                        .Where(a => a != null && !a.nextDialogueDefName.NullOrEmpty())
                        .Select(a => a.nextDialogueDefName)
                );

                var storyOptions = new List<NovelDialogueOption>();
                foreach (NovelDialogueDef entryDef in tracker.GetUnlockedStoryEntriesForPawn(target))
                {
                    if (entryDef == null || entryDef.defName.NullOrEmpty() || existingTargets.Contains(entryDef.defName))
                        continue;

                    string entryLabel = !entryDef.label.NullOrEmpty()
                        ? entryDef.label.CapitalizeFirst()
                        : entryDef.defName;

                    FloatRange entryRange = (entryDef.nodeRole as StoryEntryRole)?.requiredAlignmentRange ?? new FloatRange(-100f, 100f);

                    storyOptions.Add(new NovelDialogueOption
                    {
                        optionTextKey = $"[Story] {entryLabel}",
                        action = new GoToNodeAction { nextDialogueDefName = entryDef.defName },
                        requiredAlignmentRange = entryRange,
                        requiredDialogueFlag = entryDef.requiredDialogueFlag,
                        forbiddenDialogueFlag = entryDef.forbiddenDialogueFlag
                    });
                    existingTargets.Add(entryDef.defName);
                }

                if (storyOptions.Count > 0)
                    list.InsertRange(0, storyOptions);
            }

            return list;
        }

        private void HandleOptionSelected(NovelDialogueOption opt, string recordedOptionLabel)
        {
            dialogueScrollPos = Vector2.zero;
            optionsScrollPos = Vector2.zero;

            if (opt.action is BackAction)
            {
                HandleBackOptionSelected();
                return;
            }

            NovelStoryDef story = tracker?.FindStoryDef(target, currentDef);
            if (story == null) return;

            int historyIndexBeforeChoice = sessionHistory.Count;
            NovelHistoryEntry choiceEntry = tracker.RecordChoiceEntry(target, initiator?.LabelShort, recordedOptionLabel);
            if (choiceEntry != null && !sessionHistory.Contains(choiceEntry))
                sessionHistory.Add(choiceEntry);

            if (opt.action is StartTopicAction startTopicAction)
            {
                if (!tracker.CanCasualChatToday(target))
                {
                    Messages.Message("RimNovel.Msg_CasualCooldownActive".Translate(), MessageTypeDefOf.RejectInput, false);
                    RollbackSessionHistoryTo(historyIndexBeforeChoice);
                    return;
                }

                string topicName = NovelTopicCategoryHelper.Normalize(startTopicAction.topicCategory);
                NovelDialogueDef topicDialogue = tracker.GetDialogueByTopic(target, topicName)
                                                ?? tracker.GetRandomCasualDialogue(target);
                if (topicDialogue != null)
                {
                    ApplySideEffects(opt);
                    pendingCasualCooldownOnFinish = true;
                    NavigateTo(topicDialogue, historyIndexBeforeChoice);
                    return;
                }

                Log.Error($"[RimNovelFramework] StartTopicAction found no CasualEntry for story '{story.defName}' and category '{topicName}'.");
                RollbackSessionHistoryTo(historyIndexBeforeChoice);
                return;
            }

            ApplySideEffects(opt);

            if (opt.action is GoToNodeAction goToNodeAction && !goToNodeAction.nextDialogueDefName.NullOrEmpty())
            {
                NovelDialogueDef nextDef = tracker.EditorStore?.GetCompiledDef(goToNodeAction.nextDialogueDefName);
                if (nextDef != null)
                {
                    NavigateTo(nextDef, historyIndexBeforeChoice);
                    return;
                }
            }

            if (pendingCasualCooldownOnFinish || opt.consumeCasualCooldown)
            {
                tracker.RecordCasualChat(target);
                pendingCasualCooldownOnFinish = false;
            }

            CloseWindow(true);
        }

        private void ApplySideEffects(NovelDialogueOption opt)
        {
            if (!opt.setDialogueFlag.NullOrEmpty())
                tracker.SetDialogueFlag(target, opt.setDialogueFlag);

            if (!opt.clearDialogueFlag.NullOrEmpty())
                tracker.ClearDialogueFlag(target, opt.clearDialogueFlag);

            if (opt.alignmentDelta != 0f)
            {
                tracker.ModifyAlignment(target, opt.alignmentDelta);
                float updatedVal = tracker.GetAlignment(target);
                string signedDelta = opt.alignmentDelta > 0f ? $"+{opt.alignmentDelta:0}" : $"{opt.alignmentDelta:0}";
                MessageTypeDef msgType = opt.alignmentDelta > 0f ? MessageTypeDefOf.PositiveEvent : MessageTypeDefOf.NeutralEvent;
                string targetLabel = ResolveSpeakerName(currentDef);

                Messages.Message(
                    "RimNovel.Msg_AlignmentChanged".Translate(targetLabel, signedDelta, updatedVal.ToString("F0")),
                    target,
                    msgType,
                    false
                );
            }

            if (!opt.incidentDefName.NullOrEmpty())
                TryFireIncident(opt.incidentDefName);

            if (!opt.questScriptDefName.NullOrEmpty())
                TryGenerateQuest(opt.questScriptDefName);
        }

        private void TryFireIncident(string defName)
        {
            if (defName.NullOrEmpty()) return;

            IncidentDef incidentDef = DefDatabase<IncidentDef>.GetNamedSilentFail(defName);
            if (incidentDef == null)
            {
                Log.Error($"[RimNovelFramework] IncidentDef '{defName}' not found.");
                return;
            }

            IIncidentTarget incidentTarget = ResolveIncidentTarget();
            if (incidentTarget == null)
            {
                Log.Error($"[RimNovelFramework] No valid IIncidentTarget found to fire incident '{defName}'.");
                return;
            }

            IncidentParms parms = StorytellerUtility.DefaultParmsNow(incidentDef.category, incidentTarget);
            if (!incidentDef.Worker.TryExecute(parms))
                Log.Warning($"[RimNovelFramework] Incident '{defName}' TryExecute returned false.");
        }

        // Generates and activates a quest while tracking owner story entry state
        private void TryGenerateQuest(string questScriptDefName)
        {
            if (questScriptDefName.NullOrEmpty()) return;

            NovelDialogueDef ownerEntry = activeStoryEntryDef ?? (currentDef?.nodeRole is StoryEntryRole ? currentDef : null);
            if (ownerEntry != null && tracker != null)
                tracker.RegisterStoryEntryPossibleQuest(target, ownerEntry.defName, questScriptDefName);

            QuestScriptDef questScriptDef = DefDatabase<QuestScriptDef>.GetNamedSilentFail(questScriptDefName);
            if (questScriptDef == null)
            {
                Log.Error($"[RimNovelFramework] QuestScriptDef '{questScriptDefName}' not found.");
                return;
            }

            if (Find.QuestManager == null)
            {
                Log.Error($"[RimNovelFramework] QuestManager unavailable when generating quest '{questScriptDefName}'.");
                return;
            }

            IIncidentTarget incidentTarget = ResolveIncidentTarget();
            if (incidentTarget == null)
            {
                Log.Error($"[RimNovelFramework] No valid IIncidentTarget found when generating quest '{questScriptDefName}'.");
                return;
            }

            Slate slate = new Slate();
            slate.Set("points", StorytellerUtility.DefaultThreatPointsNow(incidentTarget));
            if (target != null)
                slate.Set("asker", target);

            if (!questScriptDef.CanRun(slate, incidentTarget))
            {
                Log.Warning($"[RimNovelFramework] QuestScriptDef '{questScriptDefName}' CanRun returned false.");
                return;
            }

            Quest quest = QuestUtility.GenerateQuestAndMakeAvailable(questScriptDef, slate);
            if (quest == null)
            {
                Log.Warning($"[RimNovelFramework] Failed to generate Quest for '{questScriptDefName}'.");
                return;
            }

            if (ownerEntry != null && tracker != null)
                tracker.SetStoryEntryOutcomeState(target, ownerEntry.defName, StoryEntryQuestOutcomeState.Ongoing);

            if (questScriptDef.sendAvailableLetter)
                QuestUtility.SendLetterQuestAvailable(quest);
        }

        private IIncidentTarget ResolveIncidentTarget() =>
            target?.MapHeld
            ?? initiator?.MapHeld
            ?? (IIncidentTarget)Find.CurrentMap
            ?? Find.World;

        // --- Navigation & Session History ---

        private void NavigateTo(NovelDialogueDef nextDef, int? snapshotCount = null)
        {
            if (nextDef == null) return;

            if (nextDef.nodeRole is StoryEntryRole)
                activeStoryEntryDef = nextDef;

            if (currentDef != null)
            {
                navigationStack.Push(new NovelNavigationFrame
                {
                    dialogueDef = currentDef,
                    sessionHistoryCountAtEntry = snapshotCount ?? sessionHistory.Count,
                    casualCooldownStateAtEntry = pendingCasualCooldownOnFinish
                });
            }

            currentDef = nextDef;
            dialogueScrollPos = Vector2.zero;
            optionsScrollPos = Vector2.zero;
            RefreshGreetingCache();
            RecordCurrentDialogueHistory();
        }

        private void HandleBackOptionSelected()
        {
            dialogueScrollPos = Vector2.zero;
            optionsScrollPos = Vector2.zero;

            if (navigationStack.Count > 0)
            {
                NovelNavigationFrame prevFrame = navigationStack.Pop();
                int trimmedTargetCount = Math.Max(0, prevFrame.sessionHistoryCountAtEntry - 1);
                RollbackSessionHistoryTo(trimmedTargetCount);
                currentDef = prevFrame.dialogueDef;
                pendingCasualCooldownOnFinish = prevFrame.casualCooldownStateAtEntry;
                RefreshGreetingCache();
                RecordCurrentDialogueHistory();
            }
            else
            {
                CloseWindow(true);
            }
        }

        private void RecordCurrentDialogueHistory()
        {
            if (currentDef == null || tracker == null) return;
            string speakerTitle = ResolveSpeakerName(currentDef);
            NovelHistoryEntry recorded = tracker.RecordHistoryEntry(target, speakerTitle, FormatDialogueText(currentDef));
            if (recorded != null && !sessionHistory.Contains(recorded))
                sessionHistory.Add(recorded);
        }

        // Trims uncommitted session history entries from both local session state and tracker
        private void RollbackSessionHistoryTo(int targetCount)
        {
            if (targetCount < 0) targetCount = 0;
            if (targetCount >= sessionHistory.Count) return;

            var removedEntries = new List<NovelHistoryEntry>();
            for (int i = sessionHistory.Count - 1; i >= targetCount; i--)
            {
                removedEntries.Add(sessionHistory[i]);
                sessionHistory.RemoveAt(i);
            }
            tracker?.RemoveHistoryEntries(removedEntries);
        }

        // --- Text Formatting & Helpers ---

        private string ResolveSpeakerName(NovelDialogueDef def = null)
        {
            NovelDialogueDef contextDef = def ?? currentDef;
            if (tracker != null)
                return tracker.GetTargetDisplayName(target, contextDef);

            return target?.LabelShort ?? "RimNovel.UI_DefaultTarget".Translate().ToString();
        }

        // Resolves a fresh greeting line for the current node and substitutes context tokens
        private void RefreshGreetingCache()
        {
            float alignment = tracker?.GetAlignment(target) ?? 0f;
            NovelStoryDef story = tracker?.FindStoryDef(target, currentDef);

            string rawGreeting = NovelGreetingResolver.PickGreeting(story?.defName, alignment, ref lastPickedGreetingText);
            cachedGreeting = ApplyContextPlaceholders(rawGreeting);
        }

        private string FormatDialogueText(NovelDialogueDef def)
        {
            if (def == null) return string.Empty;

            if (cachedGreeting == null)
                RefreshGreetingCache();

            string rawText = def.dialogueTextKey.NullOrEmpty()
                ? string.Empty
                : def.dialogueTextKey.Translate().ToString();

            return ApplyContextPlaceholders(rawText.Replace("{GREETING}", cachedGreeting ?? string.Empty));
        }

        // Replaces speaker names and live map telemetry placeholders directly from target map
        private string ApplyContextPlaceholders(string text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;

            string initiatorName = initiator?.LabelShort ?? "RimNovel.UI_DefaultInitiator".Translate().ToString();
            string targetName = ResolveSpeakerName(currentDef);

            Map map = target?.MapHeld ?? target?.Map ?? Find.CurrentMap;
            string weather = map?.weatherManager?.curWeather?.LabelCap.ToString() ?? "None";
            IntVec3 cell = (target != null && target.Spawned && target.Map == map) ? target.Position : (map?.Center ?? IntVec3.Zero);
            float tmp = map != null ? GenTemperature.GetTemperatureForCell(cell, map) : 0f;
            int steel = map?.resourceCounter?.GetCount(ThingDefOf.Steel) ?? 0;
            float foods = map?.resourceCounter?.TotalHumanEdibleNutrition ?? 0f;

            return text
                .Replace("{PAWN}", initiatorName)
                .Replace("{TARGET}", targetName)
                .Replace("{Settlement_Weather}", weather)
                .Replace("{Settlement_Tmp}", tmp.ToString("0.#"))
                .Replace("{Settlement_Steel}", steel.ToString())
                .Replace("{Settlement_Foods}", foods.ToString("0.#"));
        }

        private Color GetTierColor(NovelAlignmentTier tier)
        {
            return tier switch
            {
                NovelAlignmentTier.Negative => ColorLibrary.RedReadable,
                NovelAlignmentTier.Neutral => new Color(0f, 0.75f, 1f),
                NovelAlignmentTier.Positive => Color.green,
                _ => Color.white,
            };
        }
    }

    // Displays recorded dialogue and player choice history grouped in reverse chronological day order
    public class Window_NovelBacklog : Window
    {
        private readonly Pawn targetPawn;
        private readonly string displaySpeakerName;
        private List<NovelHistoryEntry> entries;
        private Vector2 scrollPos;

        public override Vector2 InitialSize => new Vector2(880f, 620f);

        public Window_NovelBacklog(List<NovelHistoryEntry> entries, Pawn targetPawn = null, string displaySpeakerName = null)
        {
            this.targetPawn = targetPawn;
            this.displaySpeakerName = displaySpeakerName;
            this.entries = entries ?? new List<NovelHistoryEntry>();
            forcePause = true;
            absorbInputAroundWindow = true;
            doCloseX = true;
        }

        public override void DoWindowContents(Rect inRect)
        {
            WorldComponent_NovelTracker tracker = Find.World?.GetComponent<WorldComponent_NovelTracker>();
            entries = tracker != null ? tracker.GetHistoryEntries(targetPawn) : entries;

            string resolvedName = !displaySpeakerName.NullOrEmpty()
                ? displaySpeakerName
                : (tracker?.GetTargetDisplayName(targetPawn) ?? targetPawn?.LabelShort);

            Text.Font = GameFont.Medium;
            string title = !resolvedName.NullOrEmpty() ? $"Backlog - {resolvedName}" : "Backlog";
            Widgets.Label(new Rect(inRect.x, inRect.y, inRect.width, 36f), title);
            Text.Font = GameFont.Small;

            Rect outRect = new Rect(inRect.x, inRect.y + 44f, inRect.width, inRect.height - 48f);
            float innerWidth = outRect.width - 20f;

            var dayGroups = entries
                .GroupBy(e => e.daysPassed)
                .OrderByDescending(g => g.Key)
                .ToList();

            float totalHeight = CalculateBacklogHeight(dayGroups, innerWidth);
            Rect viewRect = new Rect(0f, 0f, innerWidth, Mathf.Max(totalHeight, outRect.height));

            Widgets.BeginScrollView(outRect, ref scrollPos, viewRect);
            DrawBacklogGroups(dayGroups, innerWidth);
            Widgets.EndScrollView();
        }

        private static float CalculateBacklogHeight(List<IGrouping<int, NovelHistoryEntry>> dayGroups, float innerWidth)
        {
            float totalHeight = 0f;
            foreach (var grp in dayGroups)
            {
                totalHeight += 32f;
                foreach (NovelHistoryEntry item in grp)
                {
                    string line = $"[{item.speaker}] {item.text}";
                    totalHeight += Text.CalcHeight(line, innerWidth - 14f) + 12f;
                }
                totalHeight += 12f;
            }
            return totalHeight;
        }

        private static void DrawBacklogGroups(List<IGrouping<int, NovelHistoryEntry>> dayGroups, float innerWidth)
        {
            float y = 0f;
            foreach (var grp in dayGroups)
            {
                string sampleDate = grp.FirstOrDefault()?.dateLabel;
                string headerText = sampleDate.NullOrEmpty() ? $"Day {grp.Key}" : $"{sampleDate} (Day {grp.Key})";

                Rect headerRect = new Rect(0f, y, innerWidth, 28f);
                Widgets.DrawBoxSolid(headerRect, new Color(0.16f, 0.22f, 0.28f, 0.9f));
                GUI.color = new Color(0.55f, 0.85f, 1f);
                Text.Font = GameFont.Small;
                Widgets.Label(new Rect(headerRect.x + 10f, headerRect.y + 4f, headerRect.width - 20f, 20f), headerText);
                GUI.color = Color.white;
                y += 34f;

                foreach (NovelHistoryEntry item in grp)
                {
                    string line = $"[{item.speaker}] {item.text}";
                    float h = Text.CalcHeight(line, innerWidth - 14f);
                    GUI.color = item.isChoice ? new Color(0.75f, 0.92f, 1f) : Color.white;
                    Widgets.Label(new Rect(14f, y, innerWidth - 14f, h), line);
                    GUI.color = Color.white;
                    y += h + 12f;
                }

                y += 12f;
            }
        }
    }
}
