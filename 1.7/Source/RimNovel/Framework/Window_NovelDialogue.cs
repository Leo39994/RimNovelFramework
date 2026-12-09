using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.QuestGen;
using UnityEngine;
using Verse;

namespace RimNovelFramework
{
    public class Window_NovelDialogue : Window
    {
        private struct NavigationFrame
        {
            public NovelDialogueDef dialogueDef;
            public int lineIndexAtEntry;
            public int sessionHistoryCountAtEntry;
            public bool casualCooldownStateAtEntry;
            public string previousFixedNameAtEntry;
            public NovelPortraitOverrideSet previousPortraitSetAtEntry;
            public bool fixedNameOverriddenSinceEntry;
            public bool portraitSetOverriddenSinceEntry;
        }

        // TODO: Move playback timing constants to ModSettings in a future pass.
        private const float DefaultCharsPerSecond = 38f;
        private const float AutoAdvanceDelaySeconds = 1.1f;

        private readonly Pawn initiator;
        private readonly Pawn target;
        private readonly WorldComponent_NovelTracker tracker;
        private readonly int initialTrackerHistoryCount;
        private readonly string initialStoredFixedName;
        private readonly NovelPortraitOverrideSet initialStoredPortraitSet;

        private readonly Stack<NavigationFrame> navigationStack = new Stack<NavigationFrame>();
        private readonly List<NovelHistoryEntry> sessionHistory = new List<NovelHistoryEntry>();

        private NovelDialogueDef currentDef;
        private List<NovelDialogueLine> activeLines = new List<NovelDialogueLine>();
        private int currentLineIndex;
        private float lineStartRealtime;
        private float lineCompletedRealtime;

        private bool typewriterCompleted;
        private bool skipModeEnabled;
        private bool autoAdvanceEnabled;

        // --- Session State ---
        private NovelDialogueDef activeQuestEntryNodeDef;
        private bool pendingCasualCooldownOnFinish;
        private bool mutatedWorldState;
        private bool completedNormally;
        private bool isClosing;
        protected bool fixedNameOverriddenInWindow;
        protected bool portraitSetOverriddenInWindow;

        private Vector2 dialogueScrollPos;
        private Vector2 optionsScrollPos;
        private string cachedGreeting;
        private string previousGreetingText;

        public override Vector2 InitialSize => new Vector2(UI.screenWidth, UI.screenHeight);
        protected override float Margin => 0f;

        public Window_NovelDialogue(Pawn initiator, Pawn target, NovelDialogueDef startDef)
        {
            this.initiator = initiator;
            this.target = target;
            currentDef = startDef;
            tracker = Find.World?.GetComponent<WorldComponent_NovelTracker>();
            initialTrackerHistoryCount = tracker?.historyEntries.Count ?? 0;
            initialStoredFixedName = tracker?.GetOverrideFixedName(target, currentDef, fallbackToStoryFixedName: false);
            initialStoredPortraitSet = tracker?.GetStoredOverridePortraitSet(target);

            if (startDef?.nodeKind is QuestEntryNode)
                activeQuestEntryNodeDef = startDef;

            tracker?.RefreshQuestEvaluations();
            RefreshGreetingCache();
            RebuildActiveLines(resetIndex: true, recordHistory: true);

            forcePause = true;
            absorbInputAroundWindow = true;
            closeOnClickedOutside = false;
            doCloseX = false;
            doWindowBackground = false;
            drawShadow = false;
            draggable = false;
            preventCameraMotion = true;
        }

        // --- Window Lifecycle & Main Render ---

        protected override void SetInitialSizeAndPosition() =>
            windowRect = new Rect(0f, 0f, UI.screenWidth, UI.screenHeight);

        public override void PreClose()
        {
            isClosing = true;
            // Roll back uncommitted history and overrides when closed early or cancelled.
            if (!completedNormally && tracker != null)
            {
                tracker.TrimHistoryToCount(initialTrackerHistoryCount);
                sessionHistory.Clear();
                RestoreStoredOverrides(initialStoredFixedName, initialStoredPortraitSet);
                fixedNameOverriddenInWindow = false;
                portraitSetOverriddenInWindow = false;
            }
            base.PreClose();
        }

        public override void DoWindowContents(Rect inRect)
        {
            if (isClosing) return;

            NovelStoryDef story = tracker?.FindStoryDef(target, currentDef);
            if (story == null || currentDef == null || tracker == null)
            {
                BeginClose(false);
                return;
            }

            float currentVal = tracker.GetAlignment(target);
            AlignmentTier currentTier = tracker.GetAlignmentTier(target);

            if (activeLines.Count == 0 && currentDef.lines?.Count > 0)
                RebuildActiveLines(resetIndex: true, recordHistory: false);

            NovelDialogueLine currentLine = GetCurrentLine();
            Texture2D activePortrait = ResolveActivePortrait(story, currentLine, currentTier);
            string activeSpeakerName = ResolveActiveSpeakerName(currentLine);
            string fullFormattedText = FormatLineText(currentLine);
            string visibleText = GetTypewriterVisibleText(fullFormattedText);

            float boxWidth = Mathf.Min(1320f, inRect.width * 0.80f);
            float boxHeight = Mathf.Clamp(inRect.height * 0.27f, 220f, 300f);
            Rect dialogueBoxRect = new Rect(
                inRect.x + (inRect.width - boxWidth) * 0.5f,
                inRect.yMax - boxHeight - 44f,
                boxWidth,
                boxHeight
            );

            DrawPortraitLayer(inRect, dialogueBoxRect, activePortrait, currentLine);
            DrawDialogueFrame(dialogueBoxRect);
            DrawNameplateAndBadge(dialogueBoxRect, activeSpeakerName, currentVal, currentTier);
            DrawContentAndOptions(dialogueBoxRect, fullFormattedText, visibleText, currentVal, activeSpeakerName, currentLine);
        }

        private void BeginClose(bool finishedNormally)
        {
            completedNormally = finishedNormally;
            isClosing = true;
            if (mutatedWorldState || finishedNormally)
                tracker?.RefreshQuestEvaluations();
            Close(false);
        }

        // --- Visual & Layout Drawing ---

        private Texture2D ResolveActivePortrait(NovelStoryDef story, NovelDialogueLine line, AlignmentTier tier)
        {
            string lineSpecificPath = tier switch
            {
                AlignmentTier.Low => !line?.lowAlignmentPortraitPath.NullOrEmpty() == true ? line.lowAlignmentPortraitPath : null,
                AlignmentTier.High => !line?.highAlignmentPortraitPath.NullOrEmpty() == true ? line.highAlignmentPortraitPath : null,
                _ => !line?.portraitPath.NullOrEmpty() == true ? line.portraitPath : null
            };

            Texture2D lineTex = TryLoadTexture(lineSpecificPath);
            if (lineTex != null) return lineTex;

            Texture2D resolvedTex = TryLoadTexture(tracker?.ResolveDefaultPortraitPath(target, tier, currentDef));
            return resolvedTex ?? line?.GetPortrait(tier) ?? story?.GetDefaultPortrait();
        }

        private static Texture2D TryLoadTexture(string path) =>
            path.NullOrEmpty() ? null : ContentFinder<Texture2D>.Get(path, false);

        private void DrawPortraitLayer(Rect inRect, Rect dialogueBoxRect, Texture2D activePortrait, NovelDialogueLine line)
        {
            if (activePortrait == null) return;

            float portraitHeight = inRect.height * 0.72f;
            float aspect = activePortrait.height > 0f ? (float)activePortrait.width / activePortrait.height : 1f;
            float portraitWidth = portraitHeight * aspect;

            Rect portraitRect = new Rect(
                inRect.x + (inRect.width - portraitWidth) * 0.5f,
                dialogueBoxRect.y - portraitHeight + 140f,
                portraitWidth,
                portraitHeight
            );

            if (line != null && line.portraitShakeIntensity > 0f)
            {
                float elapsed = Mathf.Max(0f, Time.realtimeSinceStartup - lineStartRealtime);
                float duration = line.portraitShakeDuration;
                if (duration <= 0f || elapsed < duration)
                {
                    float falloff = duration > 0f ? Mathf.Clamp01(1f - elapsed / duration) : 1f;
                    float amp = line.portraitShakeIntensity * falloff;
                    float t = elapsed * 28f;
                    portraitRect.x += (Mathf.PerlinNoise(t, 1.37f) * 2f - 1f) * amp;
                    portraitRect.y += (Mathf.PerlinNoise(t, 7.91f) * 2f - 1f) * amp;
                }
            }

            GUI.DrawTexture(portraitRect, activePortrait, ScaleMode.ScaleToFit);
        }

        private static void DrawDialogueFrame(Rect dialogueBoxRect)
        {
            Widgets.DrawBoxSolid(
                new Rect(dialogueBoxRect.x + 4f, dialogueBoxRect.y + 4f, dialogueBoxRect.width, dialogueBoxRect.height),
                DialogueAssets.DropShadowColor
            );
            GUI.DrawTexture(dialogueBoxRect, DialogueAssets.DialogueBoxGradientTex, ScaleMode.StretchToFill);

            Color prevColor = GUI.color;
            GUI.color = DialogueAssets.FrameBorderColor;
            Widgets.DrawBox(dialogueBoxRect, thickness: 2);
            GUI.color = prevColor;
        }

        private void DrawNameplateAndBadge(Rect dialogueBoxRect, string activeSpeakerName, float currentVal, AlignmentTier currentTier)
        {
            Widgets.DrawBoxSolid(
                new Rect(dialogueBoxRect.x, dialogueBoxRect.y, dialogueBoxRect.width, 5f),
                DialogueAssets.TopAccentColor
            );

            GameFont prevFont = Text.Font;
            TextAnchor prevAnchor = Text.Anchor;
            Color prevColor = GUI.color;
            Text.Font = GameFont.Medium;

            string safeSpeaker = activeSpeakerName ?? string.Empty;
            float plateWidth = Mathf.Max(260f, Text.CalcSize(safeSpeaker).x + 52f);
            Rect nameplateRect = new Rect(dialogueBoxRect.x + 28f, dialogueBoxRect.y - 26f, plateWidth, 46f);

            Widgets.DrawBoxSolid(
                new Rect(nameplateRect.x + 3f, nameplateRect.y + 3f, nameplateRect.width, nameplateRect.height),
                DialogueAssets.DropShadowColor
            );
            Widgets.DrawBoxSolid(nameplateRect, DialogueAssets.NameplateBgColor);
            GUI.color = DialogueAssets.NameplateBorderColor;
            Widgets.DrawBox(nameplateRect, thickness: 1);

            GUI.color = Color.white;
            Text.Anchor = TextAnchor.MiddleLeft;
            Widgets.Label(
                new Rect(nameplateRect.x + 20f, nameplateRect.y + 1f, nameplateRect.width - 30f, nameplateRect.height - 2f),
                $"<b>{safeSpeaker}</b>"
            );

            string alignmentName = tracker.GetStoryAlignmentLabel(target, currentDef);
            string tierLabel = tracker.GetStoryAlignmentTierLabel(target, currentTier, currentDef);
            Rect alignBadgeRect = new Rect(dialogueBoxRect.xMax - 380f, dialogueBoxRect.y - 28f, 380f, 24f);
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.MiddleRight;
            GUI.color = currentTier switch
            {
                AlignmentTier.Low => ColorLibrary.RedReadable,
                AlignmentTier.Mid => new Color(0f, 0.75f, 1f),
                AlignmentTier.High => Color.green,
                _ => Color.white,
            };

            string badgeText = "RimNovel.UI_AlignmentLabeled".CanTranslate()
                ? "RimNovel.UI_AlignmentLabeled".Translate(alignmentName, currentVal.ToString("F0"), tierLabel).ToString()
                : $"{alignmentName}: {currentVal:F0} ({tierLabel})";
            Widgets.Label(alignBadgeRect, badgeText);

            GUI.color = prevColor;
            Text.Anchor = prevAnchor;
            Text.Font = prevFont;
        }

        private void DrawContentAndOptions(Rect dialogueBoxRect, string fullFormattedText, string visibleText, float currentVal, string activeSpeakerName, NovelDialogueLine currentLine)
        {
            const float innerTopPad = 30f;
            const float innerBottomPad = 14f;
            const float sidePad = 28f;
            const float columnGap = 24f;
            const float footerHeight = 32f;

            float contentTop = dialogueBoxRect.y + innerTopPad;
            float contentHeight = dialogueBoxRect.height - innerTopPad - innerBottomPad;
            float usableWidth = dialogueBoxRect.width - sidePad * 2f;

            bool hasMoreLines = HasMoreLinesInSequence();
            bool showSingleColumnDialogue = hasMoreLines || !typewriterCompleted;

            float leftWidth = showSingleColumnDialogue ? usableWidth : usableWidth * 0.56f;
            float rightWidth = showSingleColumnDialogue ? 0f : usableWidth - leftWidth - columnGap;

            Rect leftColumnRect = new Rect(dialogueBoxRect.x + sidePad, contentTop, leftWidth, contentHeight);
            Rect rightColumnRect = new Rect(leftColumnRect.xMax + columnGap, contentTop, rightWidth, contentHeight);

            if (!showSingleColumnDialogue)
            {
                Widgets.DrawBoxSolid(
                    new Rect(leftColumnRect.xMax + columnGap * 0.5f, contentTop + 4f, 1f, contentHeight - 8f),
                    DialogueAssets.DividerLineColor
                );
            }

            Rect textOutRect = new Rect(
                leftColumnRect.x,
                leftColumnRect.y,
                leftColumnRect.width,
                Mathf.Max(40f, leftColumnRect.height - footerHeight - 8f)
            );
            DrawScrollableDialogueText(textOutRect, fullFormattedText, visibleText);

            if (Widgets.ButtonInvisible(textOutRect))
            {
                if (!typewriterCompleted) { MarkTypewriterCompleted(); return; }
                if (hasMoreLines) { AdvanceToNextLine(); return; }
            }

            DrawFooterControls(leftColumnRect.x, leftColumnRect.yMax - footerHeight, footerHeight, activeSpeakerName, currentLine);
            if (isClosing) return;

            EvaluateAutoAdvance();
            if (isClosing) return;

            hasMoreLines = HasMoreLinesInSequence();
            if (hasMoreLines || !typewriterCompleted) return;

            List<NovelDialogueOption> allOptions = BuildActiveOptionsForCurrentNode();
            Text.Font = GameFont.Small;
            if (allOptions.NullOrEmpty()) DrawEndDialogueButton(rightColumnRect);
            else DrawScrollableOptionRows(rightColumnRect, allOptions, currentVal);
        }

        private void DrawScrollableDialogueText(Rect scrollOutRect, string fullLayoutText, string visibleText)
        {
            GameFont prevFont = Text.Font;
            TextAnchor prevAnchor = Text.Anchor;
            Text.Font = GameFont.Medium;
            Text.Anchor = TextAnchor.UpperLeft;
            GUI.color = Color.white;

            const float scrollbarAllowance = 20f;
            string layoutRef = fullLayoutText ?? string.Empty;
            string safeVisible = visibleText ?? string.Empty;
            bool needsScroll = Text.CalcHeight(layoutRef, Mathf.Max(40f, scrollOutRect.width - scrollbarAllowance)) > scrollOutRect.height;
            float innerWidth = needsScroll ? Mathf.Max(40f, scrollOutRect.width - scrollbarAllowance) : scrollOutRect.width;
            float contentHeight = Mathf.Max(scrollOutRect.height, Text.CalcHeight(layoutRef, innerWidth));

            Widgets.BeginScrollView(scrollOutRect, ref dialogueScrollPos, new Rect(0f, 0f, innerWidth, contentHeight));
            Widgets.Label(new Rect(0f, 0f, innerWidth, contentHeight), safeVisible);
            Widgets.EndScrollView();

            Text.Font = prevFont;
            Text.Anchor = prevAnchor;
        }

        private void DrawFooterControls(float startX, float footerY, float height, string activeSpeakerName, NovelDialogueLine currentLine)
        {
            Text.Font = GameFont.Small;
            float curX = startX;

            Rect backlogBtnRect = new Rect(curX, footerY, 108f, height);
            if (DrawActionButton(backlogBtnRect, "Backlog", active: false))
            {
                string backlogSpeaker = (currentLine != null && !currentLine.fixedName.NullOrEmpty())
                    ? tracker.GetStoryTargetDisplayName(target, currentDef)
                    : activeSpeakerName;
                Find.WindowStack.Add(new Window_NovelBacklog(tracker.GetHistoryEntries(target), target, backlogSpeaker));
            }
            curX = backlogBtnRect.xMax + 10f;

            string skipLabel = "RimNovel.UI_Skip".CanTranslate() ? "RimNovel.UI_Skip".Translate().ToString() : "Skip";
            Rect skipBtnRect = new Rect(curX, footerY, 84f, height);
            if (DrawActionButton(skipBtnRect, skipLabel, active: skipModeEnabled))
            {
                skipModeEnabled = !skipModeEnabled;
                if (skipModeEnabled) MarkTypewriterCompleted();
            }
            curX = skipBtnRect.xMax + 10f;

            string autoLabel = "RimNovel.UI_Auto".CanTranslate() ? "RimNovel.UI_Auto".Translate().ToString() : "Auto";
            Rect autoBtnRect = new Rect(curX, footerY, 84f, height);
            if (DrawActionButton(autoBtnRect, autoLabel, active: autoAdvanceEnabled))
            {
                autoAdvanceEnabled = !autoAdvanceEnabled;
                if (autoAdvanceEnabled && typewriterCompleted)
                    lineCompletedRealtime = Time.realtimeSinceStartup;
            }
            curX = autoBtnRect.xMax + 10f;

            Rect closeBtnRect = new Rect(curX, footerY, 96f, height);
            if (DrawActionButton(closeBtnRect, "CloseButton".Translate(), active: false))
                BeginClose(false);
        }

        private void DrawEndDialogueButton(Rect listOutRect)
        {
            if (!DrawActionButton(new Rect(listOutRect.x, listOutRect.y, listOutRect.width, 42f), "RimNovel.UI_EndDialogue".Translate(), active: false))
                return;

            FlushPendingCasualCooldown();
            BeginClose(true);
        }

        private static bool DrawActionButton(Rect rect, string label, bool active = false)
        {
            bool hovered = Mouse.IsOver(rect);
            Color bg = active
                ? (hovered ? DialogueAssets.OptionHoverColor : new Color(0.20f, 0.36f, 0.52f, 0.95f))
                : (hovered ? DialogueAssets.OptionHoverColor : DialogueAssets.OptionCardBgColor);
            Color border = (active || hovered) ? DialogueAssets.OptionHoverBorderColor : DialogueAssets.NameplateBorderColor;

            Widgets.DrawBoxSolid(rect, bg);

            Color prevColor = GUI.color;
            GUI.color = border;
            Widgets.DrawBox(rect, thickness: 1);

            GUI.color = active ? new Color(0.75f, 0.95f, 1f) : Color.white;
            TextAnchor prevAnchor = Text.Anchor;
            Text.Anchor = TextAnchor.MiddleCenter;
            Widgets.Label(rect, label);
            Text.Anchor = prevAnchor;
            GUI.color = prevColor;

            return Widgets.ButtonInvisible(rect);
        }

        private void DrawScrollableOptionRows(Rect listOutRect, List<NovelDialogueOption> allOptions, float currentVal)
        {
            const float minCardHeight = 42f;
            const float cardVerticalPad = 14f;
            const float cardSpacing = 7f;
            const float horizontalPad = 14f;
            const float iconSize = 24f;
            const float iconGap = 12f;
            const float scrollbarAllowance = 20f;

            float estimatedInnerWidth = Mathf.Max(120f, listOutRect.width - scrollbarAllowance);
            float totalEstimatedHeight = 0f;
            for (int i = 0; i < allOptions.Count; i++)
            {
                NovelDialogueOption opt = allOptions[i];
                string label = ResolveOptionLabel(opt);
                float reserved = opt.GetIcon() != null ? iconSize + iconGap : 0f;
                float textWidth = Mathf.Max(40f, estimatedInnerWidth - horizontalPad * 2f - reserved);
                totalEstimatedHeight += Mathf.Max(minCardHeight, Text.CalcHeight(label, textWidth) + cardVerticalPad) + cardSpacing;
            }

            bool needsScroll = totalEstimatedHeight > listOutRect.height;
            float innerWidth = needsScroll ? listOutRect.width - scrollbarAllowance : listOutRect.width;

            Widgets.BeginScrollView(listOutRect, ref optionsScrollPos, new Rect(0f, 0f, innerWidth, Mathf.Max(totalEstimatedHeight, listOutRect.height)));

            float curOptY = 0f;
            TextAnchor prevAnchor = Text.Anchor;
            Text.Anchor = TextAnchor.MiddleLeft;

            for (int i = 0; i < allOptions.Count; i++)
            {
                NovelDialogueOption opt = allOptions[i];
                bool isAvailable = IsOptionAvailable(opt, currentVal);
                string optLabel = ResolveOptionLabel(opt);
                Texture2D optionIcon = opt.GetIcon();

                float reservedIconSpace = optionIcon != null ? iconSize + iconGap : 0f;
                float textAreaWidth = Mathf.Max(40f, innerWidth - horizontalPad * 2f - reservedIconSpace);
                float textHeight = Text.CalcHeight(optLabel, textAreaWidth);
                float cardHeight = Mathf.Max(minCardHeight, textHeight + cardVerticalPad);

                Rect cardRect = new Rect(0f, curOptY, innerWidth, cardHeight);
                bool isHovered = isAvailable && Mouse.IsOver(cardRect);

                (Color bgColor, Color borderColor, Color textColor) = GetOptionCardStyle(opt, isAvailable, isHovered);
                Widgets.DrawBoxSolidWithOutline(cardRect, bgColor, borderColor, 1);

                float drawnTextHeight = Mathf.Max(22f, textHeight);
                Rect textRect = new Rect(cardRect.x + horizontalPad, cardRect.y + (cardHeight - drawnTextHeight) * 0.5f, textAreaWidth, drawnTextHeight);
                GUI.color = textColor;
                Widgets.Label(textRect, optLabel);

                if (optionIcon != null)
                {
                    Rect iconRect = new Rect(cardRect.xMax - horizontalPad - iconSize, cardRect.y + (cardHeight - iconSize) * 0.5f, iconSize, iconSize);
                    GUI.color = isAvailable ? Color.white : DialogueAssets.DisabledIconColor;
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

        private bool IsOptionAvailable(NovelDialogueOption opt, float currentAlignment) =>
            opt.alignmentRange.Includes(currentAlignment) &&
            (opt.requiredDialogueFlag.NullOrEmpty() || tracker.HasDialogueFlag(target, opt.requiredDialogueFlag)) &&
            (opt.forbiddenDialogueFlag.NullOrEmpty() || !tracker.HasDialogueFlag(target, opt.forbiddenDialogueFlag));

        private static (Color bg, Color border, Color text) GetOptionCardStyle(NovelDialogueOption opt, bool isAvailable, bool isHovered)
        {
            if (!isAvailable)
                return (DialogueAssets.DisabledCardBgColor, DialogueAssets.DisabledCardBorderColor, DialogueAssets.DisabledTextColor);

            Color bg = isHovered ? DialogueAssets.OptionHoverColor : DialogueAssets.OptionCardBgColor;
            Color border = isHovered ? DialogueAssets.OptionHoverBorderColor : DialogueAssets.OptionCardBorderColor;
            Color text = opt.action is BackAction ? DialogueAssets.BackOptionTextColor : Color.white;
            return (bg, border, text);
        }

        // --- Line Progression & Override Persistence ---

        private bool HasMoreLinesInSequence() =>
            activeLines != null && activeLines.Count > 0 && currentLineIndex < activeLines.Count - 1;

        private NovelDialogueLine GetCurrentLine() =>
            (activeLines == null || activeLines.Count == 0)
                ? null
                : activeLines[Mathf.Clamp(currentLineIndex, 0, activeLines.Count - 1)];

        private void RebuildActiveLines(bool resetIndex, bool recordHistory)
        {
            float alignment = tracker?.GetAlignment(target) ?? 0f;
            AlignmentTier tier = tracker?.GetAlignmentTier(target) ?? AlignmentTier.Mid;

            activeLines = currentDef?.GetMatchingLines(alignment, tier) ?? new List<NovelDialogueLine>();
            if (resetIndex || activeLines.Count == 0) currentLineIndex = 0;
            else if (currentLineIndex >= activeLines.Count) currentLineIndex = activeLines.Count - 1;

            ActivateCurrentLineState(recordHistory);
        }

        private void AdvanceToNextLine()
        {
            if (!HasMoreLinesInSequence()) return;
            currentLineIndex++;
            dialogueScrollPos = Vector2.zero;
            ActivateCurrentLineState(recordHistory: true);
        }

        private void ActivateCurrentLineState(bool recordHistory)
        {
            ApplyCurrentLineGlobalOverrides();
            NovelDialogueLine currentLine = GetCurrentLine();
            ResetTypewriterForCurrentLine(FormatLineText(currentLine));
            if (recordHistory) RecordCurrentLineHistory(currentLine);
        }

        private void ApplyCurrentLineGlobalOverrides()
        {
            NovelDialogueLine line = GetCurrentLine();
            if (line == null || tracker == null) return;

            if (line.overrideFixedName && !line.fixedName.NullOrEmpty())
            {
                tracker.SetOverrideFixedName(target, line.fixedName);
                fixedNameOverriddenInWindow = true;
                mutatedWorldState = true;
                UpdateTopNavigationFrame(markFixedName: true, markPortrait: false);
            }

            if (!line.overridePortraitPath) return;

            bool hasAnyLinePortrait = !line.portraitPath.NullOrEmpty() ||
                                      !line.lowAlignmentPortraitPath.NullOrEmpty() ||
                                      !line.highAlignmentPortraitPath.NullOrEmpty();
            if (!hasAnyLinePortrait) return;

            NovelPortraitOverrideSet nextSet = tracker.GetStoredOverridePortraitSet(target) ?? new NovelPortraitOverrideSet();
            if (!line.portraitPath.NullOrEmpty()) nextSet.defaultPortraitPath = line.portraitPath;
            if (!line.lowAlignmentPortraitPath.NullOrEmpty()) nextSet.lowAlignmentPortraitPath = line.lowAlignmentPortraitPath;
            if (!line.highAlignmentPortraitPath.NullOrEmpty()) nextSet.highAlignmentPortraitPath = line.highAlignmentPortraitPath;

            tracker.SetStoredOverridePortraitSet(target, nextSet);
            portraitSetOverriddenInWindow = true;
            mutatedWorldState = true;
            UpdateTopNavigationFrame(markFixedName: false, markPortrait: true);
        }

        private void UpdateTopNavigationFrame(bool markFixedName, bool markPortrait)
        {
            if (navigationStack.Count == 0) return;
            NavigationFrame top = navigationStack.Pop();
            if (markFixedName) top.fixedNameOverriddenSinceEntry = true;
            if (markPortrait) top.portraitSetOverriddenSinceEntry = true;
            navigationStack.Push(top);
        }

        private void RestoreStoredOverrides(string fixedName, NovelPortraitOverrideSet portraitSet)
        {
            if (tracker == null) return;
            tracker.SetOverrideFixedName(target, fixedName);
            tracker.SetStoredOverridePortraitSet(target, portraitSet);
        }

        // --- Typewriter & Auto-Advance ---

        private void ResetTypewriterForCurrentLine(string fullText)
        {
            float now = Time.realtimeSinceStartup;
            lineStartRealtime = now;
            bool done = skipModeEnabled || string.IsNullOrEmpty(fullText);
            typewriterCompleted = done;
            lineCompletedRealtime = done ? now : 0f;
        }

        private void MarkTypewriterCompleted()
        {
            if (typewriterCompleted) return;
            typewriterCompleted = true;
            lineCompletedRealtime = Time.realtimeSinceStartup;
        }

        private string GetTypewriterVisibleText(string fullText)
        {
            if (string.IsNullOrEmpty(fullText))
            {
                MarkTypewriterCompleted();
                return string.Empty;
            }
            if (typewriterCompleted || skipModeEnabled)
            {
                MarkTypewriterCompleted();
                return fullText;
            }

            int visibleCount = Mathf.FloorToInt(Mathf.Max(0f, Time.realtimeSinceStartup - lineStartRealtime) * DefaultCharsPerSecond);
            if (visibleCount >= fullText.Length)
            {
                MarkTypewriterCompleted();
                return fullText;
            }
            return fullText.Substring(0, visibleCount);
        }

        private void EvaluateAutoAdvance()
        {
            if (!autoAdvanceEnabled || !typewriterCompleted || !HasMoreLinesInSequence()) return;
            if (Time.realtimeSinceStartup - lineCompletedRealtime >= AutoAdvanceDelaySeconds)
                AdvanceToNextLine();
        }

        // --- Navigation, Side Effects & History ---

        private List<NovelDialogueOption> BuildActiveOptionsForCurrentNode()
        {
            var list = new List<NovelDialogueOption>();
            if (currentDef?.options != null)
                list.AddRange(currentDef.options.Where(o => o != null));

            if (currentDef?.nodeKind is RootHub && tracker != null)
            {
                var existingTargets = new HashSet<string>(
                    list.Select(o => o.action as GoToNodeAction)
                        .Where(a => a != null && !a.nextDialogueDefName.NullOrEmpty())
                        .Select(a => a.nextDialogueDefName)
                );

                var questEntryOptions = new List<NovelDialogueOption>();
                foreach (NovelDialogueDef entryDef in tracker.GetUnlockedQuestEntriesForPawn(target))
                {
                    if (entryDef?.nodeKind is not QuestEntryNode questNode ||
                        entryDef.defName.NullOrEmpty() ||
                        existingTargets.Contains(entryDef.defName))
                        continue;

                    questEntryOptions.Add(questNode.BuildRootHubOption(entryDef));
                    existingTargets.Add(entryDef.defName);
                }

                if (questEntryOptions.Count > 0)
                    list.InsertRange(0, questEntryOptions);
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

                string topicName = TopicCategoryHelper.Normalize(startTopicAction.topicCategory);
                NovelDialogueDef topicDialogue = tracker.GetRandomCasualDialogue(target, topicName)
                                                ?? tracker.GetRandomCasualDialogue(target, null);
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
                NovelDialogueDef nextDef = tracker.EditorStore?.GetCompiledDialogueDef(goToNodeAction.nextDialogueDefName);
                if (nextDef != null)
                {
                    NavigateTo(nextDef, historyIndexBeforeChoice);
                    return;
                }
            }

            if (pendingCasualCooldownOnFinish || opt.consumeCasualCooldown)
                tracker.RecordCasualChat(target);
            pendingCasualCooldownOnFinish = false;

            BeginClose(true);
        }

        private void FlushPendingCasualCooldown()
        {
            if (!pendingCasualCooldownOnFinish) return;
            tracker?.RecordCasualChat(target);
            pendingCasualCooldownOnFinish = false;
        }

        private void NavigateTo(NovelDialogueDef nextDef, int? snapshotCount = null)
        {
            if (nextDef == null) return;
            if (nextDef.nodeKind is QuestEntryNode)
                activeQuestEntryNodeDef = nextDef;

            if (currentDef != null)
            {
                navigationStack.Push(new NavigationFrame
                {
                    dialogueDef = currentDef,
                    lineIndexAtEntry = currentLineIndex,
                    sessionHistoryCountAtEntry = snapshotCount ?? sessionHistory.Count,
                    casualCooldownStateAtEntry = pendingCasualCooldownOnFinish,
                    previousFixedNameAtEntry = tracker?.GetOverrideFixedName(target, currentDef, fallbackToStoryFixedName: false),
                    previousPortraitSetAtEntry = tracker?.GetStoredOverridePortraitSet(target)
                });
            }

            currentDef = nextDef;
            dialogueScrollPos = Vector2.zero;
            optionsScrollPos = Vector2.zero;
            RefreshGreetingCache();
            RebuildActiveLines(resetIndex: true, recordHistory: true);
        }

        private void HandleBackOptionSelected()
        {
            dialogueScrollPos = Vector2.zero;
            optionsScrollPos = Vector2.zero;

            if (navigationStack.Count == 0)
            {
                BeginClose(true);
                return;
            }

            NavigationFrame prevFrame = navigationStack.Pop();
            RollbackSessionHistoryTo(Mathf.Max(0, prevFrame.sessionHistoryCountAtEntry - 1));
            currentDef = prevFrame.dialogueDef;
            pendingCasualCooldownOnFinish = prevFrame.casualCooldownStateAtEntry;

            // Revert only overrides introduced after entering the popped frame.
            if (prevFrame.fixedNameOverriddenSinceEntry)
                tracker?.SetOverrideFixedName(target, prevFrame.previousFixedNameAtEntry);
            if (prevFrame.portraitSetOverriddenSinceEntry)
                tracker?.SetStoredOverridePortraitSet(target, prevFrame.previousPortraitSetAtEntry);

            RefreshGreetingCache();
            RebuildActiveLines(resetIndex: false, recordHistory: false);
            currentLineIndex = Mathf.Clamp(prevFrame.lineIndexAtEntry, 0, Mathf.Max(0, activeLines.Count - 1));
            ActivateCurrentLineState(recordHistory: true);
        }

        private void ApplySideEffects(NovelDialogueOption opt)
        {
            if (!opt.setDialogueFlag.NullOrEmpty())
            {
                tracker.SetDialogueFlag(target, opt.setDialogueFlag);
                mutatedWorldState = true;
            }
            if (!opt.clearDialogueFlag.NullOrEmpty())
            {
                tracker.ClearDialogueFlag(target, opt.clearDialogueFlag);
                mutatedWorldState = true;
            }

            if (opt.alignmentChange != 0f)
            {
                tracker.ModifyAlignment(target, opt.alignmentChange);
                mutatedWorldState = true;
                float updatedVal = tracker.GetAlignment(target);
                string signedDelta = opt.alignmentChange > 0f ? $"+{opt.alignmentChange:0}" : $"{opt.alignmentChange:0}";
                MessageTypeDef msgType = opt.alignmentChange > 0f ? MessageTypeDefOf.PositiveEvent : MessageTypeDefOf.NeutralEvent;
                Messages.Message(
                    "RimNovel.Msg_AlignmentChanged".Translate(tracker.GetStoryTargetDisplayName(target, currentDef), signedDelta, updatedVal.ToString("F0")),
                    target,
                    msgType,
                    false
                );
            }

            if (!opt.incidentDefName.NullOrEmpty())
            {
                TryFireIncident(opt.incidentDefName);
                mutatedWorldState = true;
            }
            if (!opt.questScriptDefName.NullOrEmpty())
            {
                TryGenerateQuest(opt.questScriptDefName);
                mutatedWorldState = true;
            }
        }

        private void TryFireIncident(string defName)
        {
            IncidentDef incidentDef = DefDatabase<IncidentDef>.GetNamedSilentFail(defName);
            if (incidentDef == null)
            {
                Log.Error($"[RimNovelFramework] IncidentDef '{defName}' not found.");
                return;
            }

            IIncidentTarget incidentTarget = target?.MapHeld ?? initiator?.MapHeld ?? (IIncidentTarget)Find.CurrentMap ?? Find.World;
            if (incidentTarget == null)
            {
                Log.Error($"[RimNovelFramework] No valid IIncidentTarget found to fire incident '{defName}'.");
                return;
            }

            IncidentParms parms = StorytellerUtility.DefaultParmsNow(incidentDef.category, incidentTarget);
            if (!incidentDef.Worker.TryExecute(parms))
                Log.Warning($"[RimNovelFramework] Incident '{defName}' TryExecute returned false.");
        }

        private void TryGenerateQuest(string questScriptDefName)
        {
            NovelDialogueDef ownerEntry = activeQuestEntryNodeDef ?? (currentDef?.nodeKind is QuestEntryNode ? currentDef : null);
            if (ownerEntry != null && tracker != null)
                tracker.TrackNodeQuest(target, ownerEntry.defName, questScriptDefName);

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

            IIncidentTarget incidentTarget = target?.MapHeld ?? initiator?.MapHeld ?? (IIncidentTarget)Find.CurrentMap ?? Find.World;
            if (incidentTarget == null)
            {
                Log.Error($"[RimNovelFramework] No valid IIncidentTarget found when generating quest '{questScriptDefName}'.");
                return;
            }

            Slate slate = new Slate();
            slate.Set("points", StorytellerUtility.DefaultThreatPointsNow(incidentTarget));
            if (target != null) slate.Set("asker", target);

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
                tracker.SetQuestEntryState(target, ownerEntry.defName, QuestEntryState.Ongoing);

            if (questScriptDef.sendAvailableLetter)
                QuestUtility.SendLetterQuestAvailable(quest);
        }

        private void RecordCurrentLineHistory(NovelDialogueLine line)
        {
            if (currentDef == null || tracker == null) return;
            NovelHistoryEntry recorded = tracker.RecordHistoryEntry(target, ResolveActiveSpeakerName(line), FormatLineText(line));
            if (recorded != null && !sessionHistory.Contains(recorded))
                sessionHistory.Add(recorded);
        }

        private void RollbackSessionHistoryTo(int targetCount)
        {
            targetCount = Mathf.Max(0, targetCount);
            if (targetCount >= sessionHistory.Count) return;

            var removedEntries = new List<NovelHistoryEntry>();
            for (int i = sessionHistory.Count - 1; i >= targetCount; i--)
            {
                removedEntries.Add(sessionHistory[i]);
                sessionHistory.RemoveAt(i);
            }
            tracker?.RemoveHistoryEntries(removedEntries);
        }

        // --- Text Formatting & Placeholders ---

        private string ResolveActiveSpeakerName(NovelDialogueLine line)
        {
            if (line != null && !line.fixedName.NullOrEmpty())
                return line.fixedName;

            if (tracker != null)
                return tracker.GetStoryTargetDisplayName(target, currentDef);

            if (!target?.LabelShort.NullOrEmpty() == true)
                return target.LabelShort;

            return "RimNovel.UI_DefaultTarget".Translate().ToString();
        }

        private static string ResolveOptionLabel(NovelDialogueOption opt) =>
            (opt == null || opt.textKey.NullOrEmpty())
                ? "RimNovel.UI_Continue".Translate().ToString()
                : (opt.textKey.CanTranslate() ? opt.textKey.Translate().ToString() : opt.textKey);

        private void RefreshGreetingCache()
        {
            float alignment = tracker?.GetAlignment(target) ?? 0f;
            NovelStoryDef story = tracker?.FindStoryDef(target, currentDef);
            string rawGreeting = NovelGreetingResolver.PickGreeting(story?.defName, alignment, ref previousGreetingText);
            cachedGreeting = ApplyContextPlaceholders(rawGreeting, GetCurrentLine());
        }

        private string FormatLineText(NovelDialogueLine line)
        {
            if (line == null) return string.Empty;
            if (cachedGreeting == null) RefreshGreetingCache();

            string rawText = line.textKey.NullOrEmpty() ? string.Empty : line.textKey.Translate().ToString();
            return ApplyContextPlaceholders(rawText.Replace("{GREETING}", cachedGreeting ?? string.Empty), line);
        }

        private string ApplyContextPlaceholders(string text, NovelDialogueLine line = null)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;

            string initiatorName = initiator?.LabelShort ?? "RimNovel.UI_DefaultInitiator".Translate().ToString();
            string targetName = ResolveActiveSpeakerName(line);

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
    }
}
