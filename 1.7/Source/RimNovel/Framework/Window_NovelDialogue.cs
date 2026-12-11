using System;
using System.Collections.Generic;
using System.Linq;
using LudeonTK;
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
        private const float DefaultCharsPerSecond = 33f;
        private const float AutoAdvanceDelaySeconds = 1.0f;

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

        // --- Voice Playback State ---
        private GameObject voiceAudioObject;
        private AudioSource voiceAudioSource;
        private bool wasVoicePlayingLastFrame;

        // --- Session State ---
        private NovelDialogueDef activeQuestEntryNodeDef;
        private bool pendingCasualCooldownOnFinish;
        private bool worldStateDirty;
        private bool completedNormally;
        private bool isClosing;
        protected bool hasOverriddenFixedNameInWindow;
        protected bool hasOverriddenPortraitSetInWindow;

        private Vector2 dialogueScrollPos;
        private Vector2 optionsScrollPos;
        private string cachedGreeting;
        private string lastGreetingText;

        private bool HasMoreLines => activeLines != null && activeLines.Count > 0 && currentLineIndex < activeLines.Count - 1;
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
            initialStoredPortraitSet = tracker?.GetOverridePortrait(target);

            if (startDef?.nodeKind is QuestEntryNode) activeQuestEntryNodeDef = startDef;

            EnsureVoiceAudioSource();
            tracker?.RefreshQuestEvaluations();
            UpdateGreetingCache();
            RebuildActiveLines(resetIndex: true, recordHistory: true);

            forcePause = true;
            absorbInputAroundWindow = true;
            closeOnClickedOutside = false;
            doCloseX = false;
            doWindowBackground = false;
            drawShadow = false;
            draggable = false;
            preventCameraMotion = true;
            HideOtherUiOnOpen();
        }

        private void HideOtherUiOnOpen()
        {
            Find.MainTabsRoot?.EscapeCurrentTab(playSound: false);
            if (Find.WindowStack?.Windows == null) return;
            foreach (Window w in Find.WindowStack.Windows
                .Where(w => w != null && w != this && w is not EditWindow_Log
                    && w.GetType().Name.IndexOf("Letter", StringComparison.OrdinalIgnoreCase) < 0)
                .ToList())
                Find.WindowStack.TryRemove(w, doCloseSound: false);
        }

        // --- Window Lifecycle & Main Render ---

        protected override void SetInitialSizeAndPosition() =>
            windowRect = new Rect(0f, 0f, UI.screenWidth, UI.screenHeight);

        public override void PreClose()
        {
            isClosing = true;
            DestroyVoiceAudioObject();

            if (!completedNormally && tracker != null)
            {
                tracker.TrimHistoryToCount(initialTrackerHistoryCount);
                sessionHistory.Clear();
                tracker.SetOverrideFixedName(target, initialStoredFixedName);
                tracker.SetOverridePortrait(target, initialStoredPortraitSet);
                hasOverriddenFixedNameInWindow = false;
                hasOverriddenPortraitSetInWindow = false;
            }
            base.PreClose();
        }

        public override void DoWindowContents(Rect inRect)
        {
            if (isClosing) return;

            NovelStoryDef story = tracker?.FindStoryDef(target, currentDef);
            if (story == null || currentDef == null || tracker == null) { BeginClose(false); return; }

            if (activeLines.Count == 0 && currentDef.lines?.Count > 0)
                RebuildActiveLines(resetIndex: true, recordHistory: false);

            float boxWidth = Mathf.Min(1320f, inRect.width * 0.80f);
            float boxHeight = Mathf.Clamp(inRect.height * 0.27f, 220f, 300f);
            Rect boxRect = new Rect(inRect.x + (inRect.width - boxWidth) * 0.5f, inRect.yMax - boxHeight - 44f, boxWidth, boxHeight);

            NovelDialogueLine line = GetCurrentLine();
            AlignmentTier tier = tracker.GetAlignmentTier(target);
            float alignment = tracker.GetAlignment(target);
            string speaker = ResolveActiveSpeakerName(line);
            string fullText = ResolveLineText(line);

            DrawPortrait(inRect, boxRect, ResolveActivePortrait(story, line, tier), line);
            DrawDialogueFrame(boxRect);
            DrawNameBoxAndAlignment(boxRect, speaker, alignment, tier);
            DrawTextBoxAndOptions(boxRect, fullText, GetTypewriterVisibleText(fullText), alignment, speaker, line);
            DrawClickToContinueIndicator(boxRect);
        }

        private void BeginClose(bool finishedNormally)
        {
            completedNormally = finishedNormally;
            isClosing = true;
            StopVoicePlayback();
            if (worldStateDirty || finishedNormally) tracker?.RefreshQuestEvaluations();
            Close(false);
        }

        // --- Voice Playback ---

        private void EnsureVoiceAudioSource()
        {
            if (voiceAudioSource != null) return;
            voiceAudioObject = new GameObject("RimNovel_VoicePlayer") { hideFlags = HideFlags.HideAndDontSave };
            voiceAudioSource = voiceAudioObject.AddComponent<AudioSource>();
            voiceAudioSource.playOnAwake = false;
            voiceAudioSource.loop = false;
            voiceAudioSource.spatialBlend = 0f;
        }

        private void PlayVoiceForLine(NovelDialogueLine line)
        {
            StopVoicePlayback();
            if (line == null || line.voiceClipPath.NullOrEmpty()) return;

            EnsureVoiceAudioSource();
            voiceAudioSource.clip = ContentFinder<AudioClip>.Get(line.voiceClipPath, false);
            if (voiceAudioSource.clip == null)
            {
                Log.Warning($"[RimNovelFramework] Voice AudioClip not found at path '{line.voiceClipPath}'.");
                return;
            }
            voiceAudioSource.Play();
            wasVoicePlayingLastFrame = true;
        }

        private void StopVoicePlayback()
        {
            wasVoicePlayingLastFrame = false;
            if (voiceAudioSource == null) return;
            if (voiceAudioSource.isPlaying) voiceAudioSource.Stop();
            voiceAudioSource.clip = null;
        }

        private void DestroyVoiceAudioObject()
        {
            StopVoicePlayback();
            if (voiceAudioObject == null) return;
            UnityEngine.Object.Destroy(voiceAudioObject);
            voiceAudioObject = null;
            voiceAudioSource = null;
        }

        private bool IsVoicePlaying() => voiceAudioSource != null && voiceAudioSource.clip != null && voiceAudioSource.isPlaying;

        private bool IsOptionRevealReady() =>
            typewriterCompleted && !IsVoicePlaying() && !HasMoreLines
            && Time.realtimeSinceStartup - lineCompletedRealtime >= AutoAdvanceDelaySeconds;

        // --- Visual & Layout Drawing ---

        private Texture2D ResolveActivePortrait(NovelStoryDef story, NovelDialogueLine line, AlignmentTier tier)
        {
            if (line?.hidePortrait == true) return null;
            string specificPath = tier switch
            {
                AlignmentTier.Low   => line?.lowAlignmentPortraitPath,
                AlignmentTier.High  => line?.highAlignmentPortraitPath,
                _                   => line?.portraitPath
            };
            return LoadTextureOrNull(specificPath)
                ?? LoadTextureOrNull(tracker?.ResolveDefaultPortraitPath(target, tier, currentDef))
                ?? line?.GetPortrait(tier)
                ?? story?.GetDefaultPortrait();
        }

        private static Texture2D LoadTextureOrNull(string path) =>
            path.NullOrEmpty() ? null : ContentFinder<Texture2D>.Get(path, false);

        private void DrawPortrait(Rect inRect, Rect dialogueBoxRect, Texture2D activePortrait, NovelDialogueLine line)
        {
            if (line?.hidePortrait == true || activePortrait == null) return;
            float height = inRect.height * 0.72f;
            float width = height * (activePortrait.height > 0f ? (float)activePortrait.width / activePortrait.height : 1f);
            Rect portraitRect = new Rect(inRect.x + (inRect.width - width) * 0.5f, dialogueBoxRect.y - height + 140f, width, height);

            if (line != null && line.portraitShakeIntensity > 0f)
            {
                float elapsed = Mathf.Max(0f, Time.realtimeSinceStartup - lineStartRealtime);
                if (line.portraitShakeDuration <= 0f || elapsed < line.portraitShakeDuration)
                {
                    float amp = line.portraitShakeIntensity * (line.portraitShakeDuration > 0f ? Mathf.Clamp01(1f - elapsed / line.portraitShakeDuration) : 1f);
                    portraitRect.x += (Mathf.PerlinNoise(elapsed * 28f, 1.37f) * 2f - 1f) * amp;
                    portraitRect.y += (Mathf.PerlinNoise(elapsed * 28f, 7.91f) * 2f - 1f) * amp;
                }
            }
            GUI.DrawTexture(portraitRect, activePortrait, ScaleMode.ScaleToFit);
        }

        private static void DrawDialogueFrame(Rect rect)
        {
            Widgets.DrawBoxSolid(new Rect(rect.x + 4f, rect.y + 4f, rect.width, rect.height), DialogueAssets.DropShadowColor);
            GUI.DrawTexture(rect, DialogueAssets.DialogueBoxGradientTex, ScaleMode.StretchToFill);
            Color prevColor = GUI.color;
            GUI.color = DialogueAssets.FrameBorderColor;
            Widgets.DrawBox(rect, thickness: 2);
            GUI.color = prevColor;
        }

        private void DrawNameBoxAndAlignment(Rect dialogueBoxRect, string activeSpeakerName, float currentAlignment, AlignmentTier currentTier)
        {
            Widgets.DrawBoxSolid(new Rect(dialogueBoxRect.x, dialogueBoxRect.y, dialogueBoxRect.width, 5f), DialogueAssets.TopAccentColor);

            GameFont prevFont = Text.Font;
            TextAnchor prevAnchor = Text.Anchor;
            bool prevWordWrap = Text.WordWrap;
            Color prevColor = GUI.color;

            string alignLabel = tracker.GetStoryAlignmentLabel(target, currentDef);
            string tierLabel = tracker.GetStoryAlignmentTierLabel(target, currentTier, currentDef);
            string badgeText = "RimNovel.UI_AlignmentLabeled".CanTranslate()
                ? "RimNovel.UI_AlignmentLabeled".Translate(alignLabel, currentAlignment.ToString("F0"), tierLabel).ToString()
                : $"{alignLabel}: {currentAlignment:F0} ({tierLabel})";

            Text.Font = GameFont.Small;
            Text.WordWrap = false;
            float alignmentWidth = AutoSizedWidgets.MeasureWidth(badgeText, isInlineLabel: true, minWidth: 100f, maxWidth: 500f, font: GameFont.Small);
            Rect alignmentRect = new Rect(dialogueBoxRect.xMax - alignmentWidth, dialogueBoxRect.y - 30f, alignmentWidth, 24f);

            Text.Font = GameFont.Medium;
            string safeSpeaker = activeSpeakerName ?? string.Empty;
            float nameBoxWidth = Mathf.Clamp(
                AutoSizedWidgets.MeasureWidth(safeSpeaker, isInlineLabel: true, maxWidth: float.MaxValue, font: GameFont.Medium) + 63f,
                250f,
                Mathf.Max(250f, alignmentRect.x - (dialogueBoxRect.x + 30f) - 15f));

            Rect plateRect = new Rect(dialogueBoxRect.x + 30f, dialogueBoxRect.y - 25f, nameBoxWidth, 45f);
            Widgets.DrawBoxSolid(new Rect(plateRect.x + 3f, plateRect.y + 3f, plateRect.width, plateRect.height), DialogueAssets.DropShadowColor);
            Widgets.DrawBoxSolid(plateRect, DialogueAssets.NameBoxBgColor);
            GUI.color = DialogueAssets.NameBoxBorderColor;
            Widgets.DrawBox(plateRect, thickness: 1);

            GUI.color = Color.white;
            Text.Anchor = TextAnchor.MiddleLeft;
            AutoSizedWidgets.LabelWithWidth(new Vector2(plateRect.x + 20f, plateRect.y + 1f), $"<b>{safeSpeaker}</b>", plateRect.width - 30f, height: plateRect.height - 2f, font: GameFont.Medium);

            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.MiddleRight;
            GUI.color = currentTier switch
            {
                AlignmentTier.Low   => ColorLibrary.RedReadable,
                AlignmentTier.Mid   => new Color(0f, 0.75f, 1f),
                AlignmentTier.High  => Color.green,
                _                   => Color.white
            };
            AutoSizedWidgets.LabelWithWidth(new Vector2(alignmentRect.x, alignmentRect.y), badgeText, alignmentRect.width, height: alignmentRect.height, font: GameFont.Small);

            GUI.color = prevColor;
            Text.WordWrap = prevWordWrap;
            Text.Anchor = prevAnchor;
            Text.Font = prevFont;
        }

        private void DrawTextBoxAndOptions(Rect dialogueBoxRect, string fullFormattedText, string visibleText, float currentAlignment, string activeSpeakerName, NovelDialogueLine currentLine)
        {
            const float innerTopPad = 30f, innerBottomPad = 14f, sidePad = 28f, columnGap = 24f, footerHeight = 32f;
            float contentTop = dialogueBoxRect.y + innerTopPad;
            float contentHeight = dialogueBoxRect.height - innerTopPad - innerBottomPad;
            float usableWidth = dialogueBoxRect.width - sidePad * 2f;

            UpdateAutoAdvance();
            if (isClosing) return;

            bool showSplit = IsOptionRevealReady();
            float leftWidth = showSplit ? usableWidth * 0.56f : usableWidth;
            Rect leftCol = new Rect(dialogueBoxRect.x + sidePad, contentTop, leftWidth, contentHeight);
            Rect rightCol = new Rect(leftCol.xMax + columnGap, contentTop, showSplit ? usableWidth - leftWidth - columnGap : 0f, contentHeight);

            if (showSplit)
                Widgets.DrawBoxSolid(new Rect(leftCol.xMax + columnGap * 0.5f, contentTop + 4f, 1f, contentHeight - 8f), DialogueAssets.DividerLineColor);

            Rect textOutRect = new Rect(leftCol.x, leftCol.y, leftCol.width, Mathf.Max(40f, leftCol.height - footerHeight - 8f));
            DrawScrollableTextbox(textOutRect, fullFormattedText, visibleText);

            if (Widgets.ButtonInvisible(textOutRect))
            {
                if (!typewriterCompleted) { MarkTypewriterCompleted(); return; }
                if (HasMoreLines) { AdvanceToNextLine(); return; }
            }

            DrawFooterControls(leftCol.x, leftCol.yMax - footerHeight, footerHeight, activeSpeakerName, currentLine);
            if (isClosing || !showSplit) return;

            List<NovelDialogueOption> options = BuildActiveOptionsForCurrentNode();
            Text.Font = GameFont.Small;
            if (options.NullOrEmpty())
            {
                if (DrawActionButton(new Rect(rightCol.x, rightCol.y, rightCol.width, 42f), "RimNovel.UI_EndDialogue".Translate()))
                {
                    if (pendingCasualCooldownOnFinish) { tracker?.RecordCasualChat(target); pendingCasualCooldownOnFinish = false; }
                    BeginClose(true);
                }
            }
            else
                DrawScrollableOptionRows(rightCol, options, currentAlignment);
        }

        private void DrawScrollableTextbox(Rect scrollOutRect, string fullLayoutText, string visibleText)
        {
            GameFont prevFont = Text.Font;
            TextAnchor prevAnchor = Text.Anchor;
            Text.Font = GameFont.Medium;
            Text.Anchor = TextAnchor.UpperLeft;
            GUI.color = Color.white;

            string layoutRef = fullLayoutText ?? string.Empty;
            float shrunkW = Mathf.Max(40f, scrollOutRect.width - 20f);
            float innerWidth = Text.CalcHeight(layoutRef, shrunkW) > scrollOutRect.height ? shrunkW : scrollOutRect.width;
            float contentHeight = Mathf.Max(scrollOutRect.height, Text.CalcHeight(layoutRef, innerWidth));

            Widgets.BeginScrollView(scrollOutRect, ref dialogueScrollPos, new Rect(0f, 0f, innerWidth, contentHeight));
            AutoSizedWidgets.LabelWithWidth(Vector2.zero, visibleText ?? string.Empty, innerWidth, height: contentHeight, font: GameFont.Medium);
            Widgets.EndScrollView();

            Text.Font = prevFont;
            Text.Anchor = prevAnchor;
        }

        private static string TranslateOrFallback(string key, string fallback) =>
            key.CanTranslate() ? key.Translate().ToString() : fallback;

        private void DrawFooterControls(float startX, float footerY, float height, string activeSpeakerName, NovelDialogueLine currentLine)
        {
            Text.Font = GameFont.Small;
            float curX = startX;

            bool DrawFooterBtn(string label, bool active = false)
            {
                Rect btnRect = new Rect(curX, footerY, AutoSizedWidgets.MeasureWidth(label, minWidth: 100f, font: GameFont.Small), height);
                curX = btnRect.xMax + 10f;
                return DrawActionButton(btnRect, label, active);
            }

            if (DrawFooterBtn(TranslateOrFallback("RimNovel.UI_Backlog", "Backlog")))
            {
                bool useStoryName = currentLine != null && !currentLine.fixedName.NullOrEmpty();
                Find.WindowStack.Add(new Window_NovelBacklog(
                    tracker.GetHistoryEntries(target),
                    target,
                    useStoryName ? tracker.GetStoryTargetDisplayName(target, currentDef) : activeSpeakerName));
            }

            if (DrawFooterBtn(TranslateOrFallback("RimNovel.UI_Skip", "Skip"), skipModeEnabled))
            {
                skipModeEnabled = !skipModeEnabled;
                if (skipModeEnabled) MarkTypewriterCompleted();
            }

            if (DrawFooterBtn(TranslateOrFallback("RimNovel.UI_Auto", "Auto"), autoAdvanceEnabled))
            {
                autoAdvanceEnabled = !autoAdvanceEnabled;
                if (autoAdvanceEnabled && typewriterCompleted && !IsVoicePlaying())
                    lineCompletedRealtime = Time.realtimeSinceStartup;
            }

            if (DrawFooterBtn("CloseButton".Translate().ToString()))
                BeginClose(false);
        }

        private void DrawScrollableOptionRows(Rect listOutRect, List<NovelDialogueOption> allOptions, float currentAlignment)
        {
            const float minCardH = 42f, cardPadV = 14f, cardGap = 7f, padH = 14f, iconSize = 24f, iconGap = 12f, scrollPad = 20f;

            float estWidth = Mathf.Max(120f, listOutRect.width - scrollPad);
            float estTotalH = allOptions.Sum(opt =>
            {
                float textW = Mathf.Max(40f, estWidth - padH * 2f - (opt.GetIcon() != null ? iconSize + iconGap : 0f));
                return Mathf.Max(minCardH, Text.CalcHeight(ResolveOptionLabel(opt), textW) + cardPadV) + cardGap;
            });

            float innerWidth = estTotalH > listOutRect.height ? listOutRect.width - scrollPad : listOutRect.width;
            Widgets.BeginScrollView(listOutRect, ref optionsScrollPos, new Rect(0f, 0f, innerWidth, Mathf.Max(estTotalH, listOutRect.height)));

            float curY = 0f;
            TextAnchor prevAnchor = Text.Anchor;
            Text.Anchor = TextAnchor.MiddleLeft;

            for (int i = 0; i < allOptions.Count; i++)
            {
                NovelDialogueOption opt = allOptions[i];
                bool available = IsOptionAvailable(opt, currentAlignment);
                string label = ResolveOptionLabel(opt);
                Texture2D icon = opt.GetIcon();

                float textW = Mathf.Max(40f, innerWidth - padH * 2f - (icon != null ? iconSize + iconGap : 0f));
                float textH = Text.CalcHeight(label, textW);
                float cardH = Mathf.Max(minCardH, textH + cardPadV);

                Rect cardRect = new Rect(0f, curY, innerWidth, cardH);
                bool hovered = available && Mouse.IsOver(cardRect);
                (Color bgColor, Color borderColor, Color textColor) = !available
                    ? (DialogueAssets.DisabledCardBgColor, DialogueAssets.DisabledCardBorderColor, DialogueAssets.DisabledTextColor)
                    : (hovered ? DialogueAssets.OptionHoverColor : DialogueAssets.OptionCardBgColor,
                       hovered ? DialogueAssets.OptionHoverBorderColor : DialogueAssets.OptionCardBorderColor,
                       opt.action is BackAction ? DialogueAssets.BackOptionTextColor : Color.white);
                Widgets.DrawBoxSolidWithOutline(cardRect, bgColor, borderColor, 1);

                float drawnH = Mathf.Max(22f, textH);
                GUI.color = textColor;
                AutoSizedWidgets.LabelWithWidth(new Vector2(cardRect.x + padH, cardRect.y + (cardH - drawnH) * 0.5f), label, textW, height: drawnH, font: GameFont.Small);

                if (icon != null)
                {
                    GUI.color = available ? Color.white : DialogueAssets.DisabledIconColor;
                    GUI.DrawTexture(new Rect(cardRect.xMax - padH - iconSize, cardRect.y + (cardH - iconSize) * 0.5f, iconSize, iconSize), icon, ScaleMode.ScaleToFit);
                }

                GUI.color = Color.white;
                if (available && Widgets.ButtonInvisible(cardRect)) { HandleOptionSelected(opt, label); break; }
                curY += cardH + cardGap;
            }

            Text.Anchor = prevAnchor;
            Widgets.EndScrollView();
        }

        private bool IsOptionAvailable(NovelDialogueOption opt, float currentAlignment) =>
            opt.alignmentRange.Includes(currentAlignment)
            && (opt.requiredDialogueFlag.NullOrEmpty() || tracker.HasDialogueFlag(target, opt.requiredDialogueFlag))
            && (opt.forbiddenDialogueFlag.NullOrEmpty() || !tracker.HasDialogueFlag(target, opt.forbiddenDialogueFlag));

        private static bool DrawActionButton(Rect rect, string label, bool active = false)
        {
            bool hovered = Mouse.IsOver(rect);
            Color bg = active
                ? (hovered ? DialogueAssets.OptionHoverColor : new Color(0.20f, 0.36f, 0.52f, 0.95f))
                : (hovered ? DialogueAssets.OptionHoverColor : DialogueAssets.OptionCardBgColor);
            Widgets.DrawBoxSolid(rect, bg);

            Color prevColor = GUI.color;
            TextAnchor prevAnchor = Text.Anchor;
            GUI.color = (active || hovered) ? DialogueAssets.OptionHoverBorderColor : DialogueAssets.NameBoxBorderColor;
            Widgets.DrawBox(rect, thickness: 1);

            GUI.color = active ? new Color(0.75f, 0.95f, 1f) : Color.white;
            Text.Anchor = TextAnchor.MiddleCenter;
            AutoSizedWidgets.LabelWithWidth(new Vector2(rect.x, rect.y), label, rect.width, height: rect.height, font: GameFont.Small);

            Text.Anchor = prevAnchor;
            GUI.color = prevColor;
            return Widgets.ButtonInvisible(rect);
        }

        private void DrawClickToContinueIndicator(Rect dialogueBoxRect)
        {
            if (!typewriterCompleted || isClosing || !HasMoreLines) return;

            GameFont prevFont = Text.Font;
            TextAnchor prevAnchor = Text.Anchor;
            Color prevColor = GUI.color;

            Text.Font = GameFont.Medium;
            float size = Mathf.Max(Text.LineHeight, AutoSizedWidgets.MeasureWidth("▾", isInlineLabel: true, maxWidth: float.MaxValue, font: GameFont.Medium));
            Rect indicatorRect = new Rect(
                dialogueBoxRect.xMax - size - 22f,
                dialogueBoxRect.yMax - size - 14f + Mathf.Sin(Time.realtimeSinceStartup * 6.5f) * 3.5f,
                size,
                size);

            Text.Anchor = TextAnchor.MiddleCenter;
            GUI.color = new Color(0.85f, 0.95f, 1f, 0.95f);
            AutoSizedWidgets.LabelWithWidth(new Vector2(indicatorRect.x, indicatorRect.y), "▾", indicatorRect.width, height: indicatorRect.height, font: GameFont.Medium);

            GUI.color = prevColor;
            Text.Anchor = prevAnchor;
            Text.Font = prevFont;
        }

        // --- Line Progression & Override Persistence ---

        private void RebuildActiveLines(bool resetIndex, bool recordHistory)
        {
            activeLines = currentDef?.GetMatchingLines(tracker?.GetAlignment(target) ?? 0f, tracker?.GetAlignmentTier(target) ?? AlignmentTier.Mid) ?? new List<NovelDialogueLine>();
            currentLineIndex = (resetIndex || activeLines.Count == 0) ? 0 : Mathf.Min(currentLineIndex, activeLines.Count - 1);
            ActivateCurrentLineState(recordHistory);
        }

        private void ActivateCurrentLineState(bool recordHistory)
        {
            ApplyCurrentLineGlobalOverrides();
            NovelDialogueLine line = GetCurrentLine();
            ResetTypewriterForCurrentLine(ResolveLineText(line));
            PlayVoiceForLine(line);
            if (recordHistory) RecordCurrentLineHistory(line);
        }

        private void ApplyCurrentLineGlobalOverrides()
        {
            NovelDialogueLine line = GetCurrentLine();
            if (line == null || tracker == null) return;

            bool nameOverridden = line.overrideFixedName && !line.fixedName.NullOrEmpty();
            if (nameOverridden)
            {
                tracker.SetOverrideFixedName(target, line.fixedName);
                hasOverriddenFixedNameInWindow = true;
                worldStateDirty = true;
            }

            bool portraitOverridden = line.overridePortraitPath
                && (!line.portraitPath.NullOrEmpty() || !line.lowAlignmentPortraitPath.NullOrEmpty() || !line.highAlignmentPortraitPath.NullOrEmpty());
            if (portraitOverridden)
            {
                NovelPortraitOverrideSet nextSet = tracker.GetOverridePortrait(target) ?? new NovelPortraitOverrideSet();
                if (!line.portraitPath.NullOrEmpty()) nextSet.defaultPortraitPath = line.portraitPath;
                if (!line.lowAlignmentPortraitPath.NullOrEmpty()) nextSet.lowAlignmentPortraitPath = line.lowAlignmentPortraitPath;
                if (!line.highAlignmentPortraitPath.NullOrEmpty()) nextSet.highAlignmentPortraitPath = line.highAlignmentPortraitPath;
                tracker.SetOverridePortrait(target, nextSet);
                hasOverriddenPortraitSetInWindow = true;
                worldStateDirty = true;
            }

            if ((nameOverridden || portraitOverridden) && navigationStack.Count > 0)
            {
                NavigationFrame top = navigationStack.Pop();
                if (nameOverridden) top.fixedNameOverriddenSinceEntry = true;
                if (portraitOverridden) top.portraitSetOverriddenSinceEntry = true;
                navigationStack.Push(top);
            }
        }

        private NovelDialogueLine GetCurrentLine() =>
            (activeLines == null || activeLines.Count == 0) ? null : activeLines[Mathf.Clamp(currentLineIndex, 0, activeLines.Count - 1)];

        private void AdvanceToNextLine()
        {
            if (!HasMoreLines) return;
            StopVoicePlayback();
            currentLineIndex++;
            dialogueScrollPos = Vector2.zero;
            ActivateCurrentLineState(recordHistory: true);
        }

        // --- Typewriter & Auto-Advance ---

        private void ResetTypewriterForCurrentLine(string fullText)
        {
            float now = Time.realtimeSinceStartup;
            lineStartRealtime = now;
            typewriterCompleted = skipModeEnabled || string.IsNullOrEmpty(fullText);
            lineCompletedRealtime = typewriterCompleted ? now : 0f;
        }

        private string GetTypewriterVisibleText(string fullText)
        {
            if (string.IsNullOrEmpty(fullText)) { MarkTypewriterCompleted(); return string.Empty; }
            if (typewriterCompleted || skipModeEnabled) { MarkTypewriterCompleted(); return fullText; }

            int visibleCount = Mathf.FloorToInt(Mathf.Max(0f, Time.realtimeSinceStartup - lineStartRealtime) * DefaultCharsPerSecond);
            if (visibleCount >= fullText.Length) { MarkTypewriterCompleted(); return fullText; }
            return fullText.Substring(0, visibleCount);
        }

        private void MarkTypewriterCompleted()
        {
            if (typewriterCompleted) return;
            typewriterCompleted = true;
            lineCompletedRealtime = Time.realtimeSinceStartup;
        }

        private void UpdateAutoAdvance()
        {
            bool playingNow = IsVoicePlaying();
            if (wasVoicePlayingLastFrame && !playingNow && typewriterCompleted)
                lineCompletedRealtime = Time.realtimeSinceStartup;
            wasVoicePlayingLastFrame = playingNow;

            if (typewriterCompleted && autoAdvanceEnabled && !playingNow && HasMoreLines
                && Time.realtimeSinceStartup - lineCompletedRealtime >= AutoAdvanceDelaySeconds)
                AdvanceToNextLine();
        }

        // --- Navigation, Side Effects & History ---

        private List<NovelDialogueOption> BuildActiveOptionsForCurrentNode()
        {
            var list = currentDef?.options?.Where(o => o != null).ToList() ?? new List<NovelDialogueOption>();
            if (currentDef?.nodeKind is RootHub && tracker != null)
            {
                var existingTargets = new HashSet<string>(
                    list.Select(o => o.action as GoToNodeAction)
                        .Where(a => a != null && !a.nextDialogueDefName.NullOrEmpty())
                        .Select(a => a.nextDialogueDefName));

                var questOptions = tracker.GetUnlockedQuestEntriesForPawn(target)
                    .Where(d => d?.nodeKind is QuestEntryNode && !d.defName.NullOrEmpty() && existingTargets.Add(d.defName))
                    .Select(d => ((QuestEntryNode)d.nodeKind).BuildRootHubOption(d))
                    .ToList();

                if (questOptions.Count > 0) list.InsertRange(0, questOptions);
            }
            return list;
        }

        private void HandleOptionSelected(NovelDialogueOption opt, string recordedOptionLabel)
        {
            StopVoicePlayback();
            dialogueScrollPos = Vector2.zero;
            optionsScrollPos = Vector2.zero;

            if (opt.action is BackAction) { HandleBackOptionSelected(); return; }

            NovelStoryDef story = tracker?.FindStoryDef(target, currentDef);
            if (story == null) return;

            int historyIndexBeforeChoice = sessionHistory.Count;
            NovelHistoryEntry choiceEntry = tracker.RecordChoiceEntry(target, initiator?.LabelShort, recordedOptionLabel);
            if (choiceEntry != null && !sessionHistory.Contains(choiceEntry)) sessionHistory.Add(choiceEntry);

            if (opt.action is StartTopicAction startTopicAction)
            {
                if (!tracker.CanCasualChatToday(target))
                {
                    Messages.Message("RimNovel.Msg_CasualCooldownActive".Translate(), MessageTypeDefOf.RejectInput, false);
                    RestoreSessionHistoryTo(historyIndexBeforeChoice);
                    return;
                }

                string topicName = TopicCategoryHelper.Normalize(startTopicAction.topicCategory);
                NovelDialogueDef topicDialogue = tracker.GetRandomCasualDialogue(target, topicName) ?? tracker.GetRandomCasualDialogue(target, null);
                if (topicDialogue != null)
                {
                    ApplySideEffects(opt);
                    pendingCasualCooldownOnFinish = true;
                    NavigateTo(topicDialogue, historyIndexBeforeChoice);
                    return;
                }

                Log.Error($"[RimNovelFramework] StartTopicAction found no CasualEntry for story '{story.defName}' and category '{topicName}'.");
                RestoreSessionHistoryTo(historyIndexBeforeChoice);
                return;
            }

            ApplySideEffects(opt);

            if (opt.action is GoToNodeAction goToNodeAction && !goToNodeAction.nextDialogueDefName.NullOrEmpty())
            {
                NovelDialogueDef nextDef = tracker.EditorStore?.GetCompiledDialogueDef(goToNodeAction.nextDialogueDefName);
                if (nextDef != null) { NavigateTo(nextDef, historyIndexBeforeChoice); return; }
            }

            if (pendingCasualCooldownOnFinish || opt.consumeCasualCooldown) tracker.RecordCasualChat(target);
            pendingCasualCooldownOnFinish = false;
            BeginClose(true);
        }

        private void HandleBackOptionSelected()
        {
            StopVoicePlayback();
            dialogueScrollPos = Vector2.zero;
            optionsScrollPos = Vector2.zero;

            if (navigationStack.Count == 0) { BeginClose(true); return; }

            NavigationFrame prevFrame = navigationStack.Pop();
            RestoreSessionHistoryTo(Mathf.Max(0, prevFrame.sessionHistoryCountAtEntry - 1));
            currentDef = prevFrame.dialogueDef;
            pendingCasualCooldownOnFinish = prevFrame.casualCooldownStateAtEntry;

            if (prevFrame.fixedNameOverriddenSinceEntry) tracker?.SetOverrideFixedName(target, prevFrame.previousFixedNameAtEntry);
            if (prevFrame.portraitSetOverriddenSinceEntry) tracker?.SetOverridePortrait(target, prevFrame.previousPortraitSetAtEntry);

            UpdateGreetingCache();
            RebuildActiveLines(resetIndex: false, recordHistory: false);
            currentLineIndex = Mathf.Clamp(prevFrame.lineIndexAtEntry, 0, Mathf.Max(0, activeLines.Count - 1));
            ActivateCurrentLineState(recordHistory: true);
        }

        private void NavigateTo(NovelDialogueDef nextDef, int? snapshotCount = null)
        {
            if (nextDef == null) return;
            StopVoicePlayback();
            if (nextDef.nodeKind is QuestEntryNode) activeQuestEntryNodeDef = nextDef;

            if (currentDef != null)
            {
                navigationStack.Push(new NavigationFrame
                {
                    dialogueDef = currentDef,
                    lineIndexAtEntry = currentLineIndex,
                    sessionHistoryCountAtEntry = snapshotCount ?? sessionHistory.Count,
                    casualCooldownStateAtEntry = pendingCasualCooldownOnFinish,
                    previousFixedNameAtEntry = tracker?.GetOverrideFixedName(target, currentDef, fallbackToStoryFixedName: false),
                    previousPortraitSetAtEntry = tracker?.GetOverridePortrait(target)
                });
            }

            currentDef = nextDef;
            dialogueScrollPos = Vector2.zero;
            optionsScrollPos = Vector2.zero;
            UpdateGreetingCache();
            RebuildActiveLines(resetIndex: true, recordHistory: true);
        }

        private void ApplySideEffects(NovelDialogueOption opt)
        {
            bool flagChanged = (!opt.setDialogueFlag.NullOrEmpty() && tracker.SetDialogueFlag(target, opt.setDialogueFlag))
                | (!opt.clearDialogueFlag.NullOrEmpty() && tracker.ClearDialogueFlag(target, opt.clearDialogueFlag));

            if (flagChanged)
            {
                worldStateDirty = true;
                string speakerName = tracker.GetStoryTargetDisplayName(target, currentDef);
                string msg = "RimNovel.Msg_ChoiceRemembered".CanTranslate()
                    ? "RimNovel.Msg_ChoiceRemembered".Translate(speakerName).ToString()
                    : $"{speakerName} remembered your choice.";
                Messages.Message(msg, target, MessageTypeDefOf.NeutralEvent, false);
            }

            if (opt.alignmentChange != 0f)
            {
                tracker.ModifyAlignment(target, opt.alignmentChange);
                worldStateDirty = true;
                Messages.Message(
                    "RimNovel.Msg_AlignmentChanged".Translate(
                        tracker.GetStoryTargetDisplayName(target, currentDef),
                        opt.alignmentChange > 0f ? $"+{opt.alignmentChange:0}" : $"{opt.alignmentChange:0}",
                        tracker.GetAlignment(target).ToString("F0")),
                    target,
                    opt.alignmentChange > 0f ? MessageTypeDefOf.PositiveEvent : MessageTypeDefOf.NeutralEvent,
                    false);
            }

            if (!opt.incidentDefName.NullOrEmpty()) { TryFireIncident(opt.incidentDefName); worldStateDirty = true; }
            if (!opt.questScriptDefName.NullOrEmpty()) { TryGenerateQuest(opt.questScriptDefName); worldStateDirty = true; }
        }

        private IIncidentTarget ResolveIncidentTarget() =>
            target?.MapHeld ?? initiator?.MapHeld ?? Find.CurrentMap ?? (IIncidentTarget)Find.World;

        private void TryFireIncident(string defName)
        {
            IncidentDef incidentDef = DefDatabase<IncidentDef>.GetNamedSilentFail(defName);
            if (incidentDef == null) { Log.Error($"[RimNovelFramework] IncidentDef '{defName}' not found."); return; }

            IIncidentTarget incidentTarget = ResolveIncidentTarget();
            if (incidentTarget == null) { Log.Error($"[RimNovelFramework] No valid IIncidentTarget found to fire incident '{defName}'."); return; }

            if (!incidentDef.Worker.TryExecute(StorytellerUtility.DefaultParmsNow(incidentDef.category, incidentTarget)))
                Log.Warning($"[RimNovelFramework] Incident '{defName}' TryExecute returned false.");
        }

        private void TryGenerateQuest(string questScriptDefName)
        {
            NovelDialogueDef ownerEntry = activeQuestEntryNodeDef ?? (currentDef?.nodeKind is QuestEntryNode ? currentDef : null);
            if (ownerEntry != null) tracker?.TrackNodeQuest(target, ownerEntry.defName, questScriptDefName);

            QuestScriptDef questScriptDef = DefDatabase<QuestScriptDef>.GetNamedSilentFail(questScriptDefName);
            if (questScriptDef == null) { Log.Error($"[RimNovelFramework] QuestScriptDef '{questScriptDefName}' not found."); return; }
            if (Find.QuestManager == null) { Log.Error($"[RimNovelFramework] QuestManager unavailable when generating quest '{questScriptDefName}'."); return; }

            IIncidentTarget incidentTarget = ResolveIncidentTarget();
            if (incidentTarget == null) { Log.Error($"[RimNovelFramework] No valid IIncidentTarget found when generating quest '{questScriptDefName}'."); return; }

            Slate slate = new Slate();
            slate.Set("points", StorytellerUtility.DefaultThreatPointsNow(incidentTarget));
            if (target != null) slate.Set("asker", target);

            if (!questScriptDef.CanRun(slate, incidentTarget)) { Log.Warning($"[RimNovelFramework] QuestScriptDef '{questScriptDefName}' CanRun returned false."); return; }

            Quest quest = QuestUtility.GenerateQuestAndMakeAvailable(questScriptDef, slate);
            if (quest == null) { Log.Warning($"[RimNovelFramework] Failed to generate Quest for '{questScriptDefName}'."); return; }

            if (ownerEntry != null) tracker?.SetQuestEntryState(target, ownerEntry.defName, QuestEntryState.Ongoing);
            if (questScriptDef.sendAvailableLetter) QuestUtility.SendLetterQuestAvailable(quest);
        }

        private void RecordCurrentLineHistory(NovelDialogueLine line)
        {
            if (currentDef == null || tracker == null) return;
            NovelHistoryEntry recorded = tracker.RecordHistoryEntry(target, ResolveActiveSpeakerName(line), ResolveLineText(line));
            if (recorded != null && !sessionHistory.Contains(recorded)) sessionHistory.Add(recorded);
        }

        private void RestoreSessionHistoryTo(int targetCount)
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

        private string ResolveActiveSpeakerName(NovelDialogueLine line) =>
            line != null && !line.fixedName.NullOrEmpty() ? line.fixedName
            : tracker != null ? tracker.GetStoryTargetDisplayName(target, currentDef)
            : !target?.LabelShort.NullOrEmpty() == true ? target.LabelShort
            : "RimNovel.UI_DefaultTarget".Translate().ToString();

        private static string ResolveOptionLabel(NovelDialogueOption opt) =>
            opt == null || opt.textKey.NullOrEmpty()
                ? "RimNovel.UI_Continue".Translate().ToString()
                : TranslateOrFallback(opt.textKey, opt.textKey);

        private void UpdateGreetingCache() =>
            cachedGreeting = ApplyContextPlaceholders(
                NovelGreetingResolver.PickGreeting(tracker?.FindStoryDef(target, currentDef)?.defName, tracker?.GetAlignment(target) ?? 0f, ref lastGreetingText),
                GetCurrentLine());

        private string ResolveLineText(NovelDialogueLine line)
        {
            if (line == null) return string.Empty;
            if (cachedGreeting == null) UpdateGreetingCache();
            string raw = line.textKey.NullOrEmpty() ? string.Empty : line.textKey.Translate().ToString();
            return ApplyContextPlaceholders(raw.Replace("{GREETING}", cachedGreeting ?? string.Empty), line);
        }

        private string ApplyContextPlaceholders(string text, NovelDialogueLine line = null)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            Map map = target?.MapHeld ?? target?.Map ?? Find.CurrentMap;
            IntVec3 cell = (target != null && target.Spawned && target.Map == map) ? target.Position : (map?.Center ?? IntVec3.Zero);

            return text
                .Replace("{PAWN}", initiator?.LabelShort ?? "RimNovel.UI_DefaultInitiator".Translate().ToString())
                .Replace("{TARGET}", ResolveActiveSpeakerName(line))
                .Replace("{Settlement_Weather}", map?.weatherManager?.curWeather?.LabelCap.ToString() ?? "None")
                .Replace("{Settlement_Tmp}", (map != null ? GenTemperature.GetTemperatureForCell(cell, map) : 0f).ToString("0.#"))
                .Replace("{Settlement_Steel}", (map?.resourceCounter?.GetCount(ThingDefOf.Steel) ?? 0).ToString())
                .Replace("{Settlement_Foods}", (map?.resourceCounter?.TotalHumanEdibleNutrition ?? 0f).ToString("0.#"));
        }
    }
}
