using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimNovelFramework
{
    // Dialogues tab (Cards): collapsible dialogue line cards, dialogue option cards, and drag-reorder helpers.
    public partial class Window_NovelEditor
    {
        private static readonly string[] AudioExtensions = [".ogg", ".wav", ".mp3", ".aiff", ".aif"];

        private GameObject previewAudioObject;
        private AudioSource previewAudioSource;
        private string previewPlayingPath;
        private AudioClip cachedPreviewClip;
        private string cachedPreviewKey;

        private void DestroyPreviewAudio()
        {
            StopEditorVoicePreview();
            if (cachedPreviewClip != null)
            {
                UnityEngine.Object.Destroy(cachedPreviewClip);
                cachedPreviewClip = null;
                cachedPreviewKey = null;
            }
            if (previewAudioObject != null)
            {
                UnityEngine.Object.Destroy(previewAudioObject);
                previewAudioObject = null;
                previewAudioSource = null;
            }
        }

        public override void PreClose()
        {
            DestroyPreviewAudio();
            base.PreClose();
        }

        private void StopEditorVoicePreview()
        {
            previewPlayingPath = null;
            if (previewAudioSource == null) return;
            if (previewAudioSource.isPlaying) previewAudioSource.Stop();
            previewAudioSource.clip = null;
        }

        private bool IsPreviewingPath(string path) =>
            !path.NullOrEmpty() && previewAudioSource != null && previewAudioSource.isPlaying
            && string.Equals(previewPlayingPath, path, StringComparison.OrdinalIgnoreCase);

        private AudioClip ResolvePreviewAudioClip(string voiceClipPath)
        {
            AudioClip directClip = ContentFinder<AudioClip>.Get(voiceClipPath, false);
            if (directClip != null) return directClip;

            string relNoExt = NormalizeAssetRelativePath(voiceClipPath, "Voice/");
            if (relNoExt.NullOrEmpty()) return null;

            string cacheKey = $"Voice:{relNoExt}";
            if (cachedPreviewClip != null && string.Equals(cachedPreviewKey, cacheKey, StringComparison.OrdinalIgnoreCase))
                return cachedPreviewClip;

            string relOs = relNoExt.Replace('/', Path.DirectorySeparatorChar);
            foreach (ModContentPack mod in LoadedModManager.RunningMods)
            {
                if (mod?.RootDir.NullOrEmpty() != false) continue;
                string voiceBase = Path.Combine(mod.RootDir, "Voice", relOs);
                foreach (string ext in AudioExtensions)
                {
                    string fullPath = voiceBase + ext;
                    if (!File.Exists(fullPath)) continue;

                    using var req = UnityEngine.Networking.UnityWebRequestMultimedia.GetAudioClip(new Uri(fullPath).AbsoluteUri, AudioType.UNKNOWN);
                    req.SendWebRequest();
                    while (!req.isDone) { }
                    if (req.result == UnityEngine.Networking.UnityWebRequest.Result.Success)
                    {
                        if (cachedPreviewClip != null) UnityEngine.Object.Destroy(cachedPreviewClip);
                        cachedPreviewClip = UnityEngine.Networking.DownloadHandlerAudioClip.GetContent(req);
                        cachedPreviewKey = cacheKey;
                        if (cachedPreviewClip != null) return cachedPreviewClip;
                    }
                }
            }

            return ContentFinder<AudioClip>.Get(relNoExt, false);
        }

        private void ToggleEditorVoicePreview(string voiceClipPath)
        {
            if (voiceClipPath.NullOrEmpty())
            {
                Messages.Message("Voice path is empty.", MessageTypeDefOf.RejectInput, false);
                return;
            }
            if (IsPreviewingPath(voiceClipPath)) { StopEditorVoicePreview(); return; }

            StopEditorVoicePreview();
            if (previewAudioSource == null)
            {
                previewAudioObject = new GameObject("RimNovel_EditorVoicePreview") { hideFlags = HideFlags.HideAndDontSave };
                previewAudioSource = previewAudioObject.AddComponent<AudioSource>();
                previewAudioSource.playOnAwake = false;
                previewAudioSource.loop = false;
                previewAudioSource.spatialBlend = 0f;
            }

            AudioClip clip = ResolvePreviewAudioClip(voiceClipPath);
            if (clip == null)
            {
                Messages.Message($"AudioClip not found: '{voiceClipPath}'", MessageTypeDefOf.RejectInput, false);
                return;
            }

            previewAudioSource.clip = clip;
            previewAudioSource.Play();
            previewPlayingPath = voiceClipPath;
        }

        private static Rect DrawVoiceClipDropdownRight(float rightX, float y, float height, Action<string> onSelected)
        {
            var soundPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string relWithExt in EnumerateModSubfolderFiles("Sounds", f => AudioExtensions.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase)))
            {
                string withoutExt = Path.ChangeExtension(relWithExt.Trim('/'), null) ?? relWithExt;
                if (withoutExt.Split(['/'], StringSplitOptions.RemoveEmptyEntries).Any(seg => string.Equals(seg, "Voice", StringComparison.OrdinalIgnoreCase)))
                    soundPaths.Add(relWithExt);
            }

            List<string> sorted = soundPaths.OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToList();
            List<FloatMenuOption> options = sorted.Count == 0
                ? [new FloatMenuOption("(No audio files found in Voice folders under Sounds/)", null)]
                : sorted.Select(soundPath => new FloatMenuOption(soundPath, () => onSelected?.Invoke(Path.ChangeExtension(soundPath, null)?.Replace('\\', '/') ?? soundPath))).ToList();

            return AutoSizedWidgets.LocDropdownButtonRight(rightX, y, "Voice", options, height);
        }

        private static void DrawDragOverlay(float formWidth, float fallbackY, List<Rect> boxes, int dragIdx, int dropIdx, float pointerOffsetY, string ghostText, float ghostHeight)
        {
            if (dragIdx < 0 || dropIdx < 0) return;
            float indicatorY = dropIdx < boxes.Count ? boxes[dropIdx].y - 3f : (boxes.Count > 0 ? boxes[boxes.Count - 1].yMax + 2f : fallbackY);
            Widgets.DrawBoxSolid(new Rect(0f, indicatorY, formWidth, 4f), DragInsertLineColor);

            Rect ghostRect = new Rect(0f, Event.current.mousePosition.y - pointerOffsetY, formWidth, ghostHeight);
            Widgets.DrawBoxSolidWithOutline(ghostRect, DragGhostBgColor, DragGhostBorderColor, 1);
            AutoSizedWidgets.LabelWithWidth(new Vector2(ghostRect.x + 12f, ghostRect.y + (ghostHeight - 22f) * 0.5f), ghostText, Mathf.Max(0f, ghostRect.width - 24f), height: 22f);
        }

        private static void DrawLabeledTextFieldRightButton(float x, float rightX, float y, string labelKey, ref string value, string btnKey, Action onBtnClick)
        {
            Rect btnRect = AutoSizedWidgets.LocDropdownButtonRight(rightX, y, btnKey, null, height: UniformFieldHeight, tipLocKey: btnKey);
            if (Widgets.ButtonInvisible(btnRect)) onBtnClick?.Invoke();
            Rect lbl = AutoSizedWidgets.LocLabel(new Vector2(x, y + 3f), labelKey, height: 20f, tipLocKey: labelKey, isInlineLabel: true);
            float fieldX = lbl.xMax + 4f;
            Rect fieldRect = new Rect(fieldX, y, Mathf.Max(0f, btnRect.x - 6f - fieldX), UniformFieldHeight);
            value = Widgets.TextField(fieldRect, value ?? string.Empty);
            ApplyOptionalTip(fieldRect, labelKey);
        }

        // --- Dialogue Lines Section & Card ---

        private float DrawDialogueLinesSection(float formWidth, float y, List<NovelDialogueLine> lines, NovelStoryDef matchingStory)
        {
            var sectionFlow = new VerticalFlow(0f, formWidth, y, defaultSpacing: UniformSectionGap);
            if (AutoSizedWidgets.LocButtonRight(formWidth, sectionFlow.CurrentY, "RimNovel.Editor.Common.Add", out Rect addBtnRect, height: UniformFieldHeight, tipLocKey: "RimNovel.Editor.Dialogue.Line"))
            {
                lines.Add(new NovelDialogueLine());
                draggingLineIndex = draggingLineDropIndex = -1;
            }

            AutoSizedWidgets.LocLabel(new Vector2(0f, sectionFlow.CurrentY + 2f), "RimNovel.Editor.Dialogue.Line", height: 22f, tipLocKey: "RimNovel.Editor.Dialogue.Line", maxWidth: Mathf.Max(0f, addBtnRect.x - 10f));
            sectionFlow.Space(DialogueRowStride);

            float cardsStartY = sectionFlow.CurrentY;
            List<Rect> lineBoxes = lines.Select((l, idx) => sectionFlow.Next(GetLineCardHeight(l, expandedLineIndices.Contains(idx)))).ToList();
            UpdateDragReorder(lines, lineBoxes, ref draggingLineIndex, ref draggingLineDropIndex, MoveLine);

            for (int i = 0; i < lines.Count; i++)
                if (!DrawDialogueLineCard(lines, matchingStory, i, lineBoxes[i])) break;

            if (draggingLineIndex >= 0 && draggingLineIndex < lines.Count)
            {
                string previewText = lines[draggingLineIndex]?.textKey ?? string.Empty;
                if (previewText.Length > 48) previewText = previewText.Substring(0, 48) + "...";
                DrawDragOverlay(formWidth, cardsStartY, lineBoxes, draggingLineIndex, draggingLineDropIndex, draggingLinePointerOffset.y, $"#{draggingLineIndex + 1}  {previewText}", 38f);
            }

            sectionFlow.Space(UniformSectionGap);
            return sectionFlow.CurrentY;
        }

        private bool DrawDialogueLineCard(List<NovelDialogueLine> lines, NovelStoryDef matchingStory, int i, Rect cardRect)
        {
            NovelDialogueLine line = lines[i];
            bool isExpanded = expandedLineIndices.Contains(i);
            bool isDraggingThis = i == draggingLineIndex;
            Event ev = Event.current;

            Widgets.DrawBoxSolidWithOutline(cardRect, isDraggingThis ? DragCardBgColor : CardBgColor, isDraggingThis ? DragCardBorderColor : CardBorderColor, isDraggingThis ? 2 : 1);

            float cx = cardRect.x + 8f;
            float cw = cardRect.width - 16f;
            var cardFlow = new VerticalFlow(cx, cw, cardRect.y + CardPaddingTop, defaultSpacing: UniformCardRowGap);

            Rect headerRect = cardFlow.Next(LineHeaderHeight);
            if (AutoSizedWidgets.LocButtonRight(headerRect.xMax, headerRect.y, "RimNovel.Editor.Common.Remove", out Rect rmBtnRect, height: LineHeaderHeight))
            {
                if (draggingLineIndex == i) draggingLineIndex = draggingLineDropIndex = -1;
                lines.RemoveAt(i);
                expandedLineIndices.Clear();
                return false;
            }

            Rect dragHandleRect = new Rect(headerRect.x, headerRect.y, 24f, LineHeaderHeight);
            Widgets.DrawBoxSolidWithOutline(dragHandleRect, DragHandleBgColor, DragHandleBorderColor, 1);
            AutoSizedWidgets.LocLabel(new Vector2(dragHandleRect.x + 5f, dragHandleRect.y + 1f), "≡", height: 20f, tipLocKey: "RimNovel.Editor.Dialogue.LineDrag", maxWidth: 18f);
            if (ev.type == EventType.MouseDown && ev.button == 0 && dragHandleRect.Contains(ev.mousePosition))
            {
                draggingLineIndex = draggingLineDropIndex = i;
                draggingLinePointerOffset = ev.mousePosition - cardRect.position;
                ev.Use();
            }

            string idxText = $"#{i + 1}";
            float idxLblW = AutoSizedWidgets.MeasureWidth(idxText, hasArrowOrSymbol: true);
            float idxX = dragHandleRect.xMax + 6f;
            AutoSizedWidgets.LabelWithWidth(new Vector2(idxX, headerRect.y + 2f), idxText, idxLblW, height: 20f);

            string foldLabel = isExpanded ? "▾ Details" : "▸ Details";
            float foldX = idxX + idxLblW + 4f;
            if (AutoSizedWidgets.ButtonWithWidth(new Vector2(foldX, headerRect.y), foldLabel, Mathf.Max(0f, Mathf.Min(AutoSizedWidgets.MeasureWidth(foldLabel, hasArrowOrSymbol: true), rmBtnRect.x - 6f - foldX)), LineHeaderHeight, out _))
            {
                if (isExpanded) expandedLineIndices.Remove(i);
                else expandedLineIndices.Add(i);
            }

            Rect lineTextRect = cardFlow.Next(UniformFieldHeight);
            line.textKey = Widgets.TextField(lineTextRect, line.textKey ?? string.Empty);
            ApplyOptionalTip(lineTextRect, "RimNovel.Editor.Dialogue.LineText");

            if (isExpanded) DrawExpandedLineDetails(ref cardFlow, cx, cw, line, matchingStory);
            return true;
        }

        private void DrawExpandedLineDetails(ref VerticalFlow cardFlow, float cx, float cw, NovelDialogueLine line, NovelStoryDef matchingStory)
        {
            Rect speakerOverrideRow = cardFlow.Next(UniformFieldHeight);
            float overrideFixedChkW = AutoSizedWidgets.MeasureLocCheckboxWidth("RimNovel.Editor.Dialogue.OverrideFixedName");
            float overrideFixedX = speakerOverrideRow.xMax - overrideFixedChkW;
            AutoSizedWidgets.LocCheckbox(new Vector2(overrideFixedX, speakerOverrideRow.y), "RimNovel.Editor.Dialogue.OverrideFixedName", ref line.overrideFixedName, height: UniformFieldHeight, tipLocKey: "RimNovel.Editor.Dialogue.OverrideFixedName", maxWidth: overrideFixedChkW);

            Rect fixedLbl = AutoSizedWidgets.LocLabel(new Vector2(speakerOverrideRow.x, speakerOverrideRow.y + 3f), "RimNovel.Editor.Dialogue.FixedName", height: 20f, tipLocKey: "RimNovel.Editor.Dialogue.FixedName", isInlineLabel: true);
            Rect fixedFieldRect = new Rect(fixedLbl.xMax + 4f, speakerOverrideRow.y, Mathf.Max(0f, overrideFixedX - 10f - (fixedLbl.xMax + 4f)), UniformFieldHeight);
            line.fixedName = Widgets.TextField(fixedFieldRect, line.fixedName ?? string.Empty);
            TooltipHandler.TipRegion(fixedFieldRect, "RimNovel.Editor.Dialogue.FixedName".Translate());

            Rect condRow = cardFlow.Next(UniformFieldHeight);
            EditorLineConditionKind condKind = GetLineConditionKind(line.condition);
            Rect condLbl = AutoSizedWidgets.LocLabel(new Vector2(condRow.x, condRow.y + 3f), "RimNovel.Editor.Dialogue.LineCondition", height: 20f, tipLocKey: "RimNovel.Editor.Dialogue.LineCondition", isInlineLabel: true);
            Rect condBtnRect = AutoSizedWidgets.LocDropdownButton(
                new Vector2(condLbl.xMax + 4f, condRow.y),
                "RimNovel.Editor.Dialogue.LineConditionValue",
                Enum.GetValues<EditorLineConditionKind>().Select(val => new FloatMenuOption("RimNovel.Editor.Dialogue.LineConditionValue".Translate(val.ToString()), () =>
                {
                    if (GetLineConditionKind(line.condition) != val) line.condition = CreateLineCondition(val, line.condition);
                })),
                height: UniformFieldHeight, tipLocKey: "RimNovel.Editor.Dialogue.LineCondition", args: [condKind.ToString()]);

            float detailX = condBtnRect.xMax + 12f;
            if (line.condition is LineAlignmentRange rangeCond)
            {
                Rect rangeRect = new Rect(detailX, condRow.y, Mathf.Max(0f, condRow.xMax - detailX), UniformFieldHeight);
                rangeCond.range = DrawFloatRangeRow(detailX, condRow.y, 0f, "RimNovel.Editor.Dialogue.ReqRange", rangeCond.range);
                ApplyOptionalTip(rangeRect, "RimNovel.Editor.Dialogue.LineAlignmentRange");
            }
            else if (line.condition is LineAlignmentTier tierCond)
            {
                Rect tierLbl = AutoSizedWidgets.LocLabel(new Vector2(detailX, condRow.y + 3f), "RimNovel.Editor.Dialogue.LineTier", height: 20f, tipLocKey: "RimNovel.Editor.Dialogue.LineTier", isInlineLabel: true);
                AutoSizedWidgets.LocDropdownButton(
                    new Vector2(tierLbl.xMax + 4f, condRow.y), tierCond.tier.ToString(),
                    Enum.GetValues<AlignmentTier>().Select(t => new FloatMenuOption(t.ToString(), () => tierCond.tier = t)),
                    height: UniformFieldHeight, tipLocKey: "RimNovel.Editor.Dialogue.LineTier", maxWidth: Mathf.Max(0f, condRow.xMax - (tierLbl.xMax + 4f)));
            }

            Rect voiceRow = cardFlow.Next(UniformFieldHeight);
            string currentVoicePath = line.voiceClipPath ?? string.Empty;
            const float previewBtnW = 68f, itemGap = 6f;

            Rect soundsBtnRect = DrawVoiceClipDropdownRight(voiceRow.xMax, voiceRow.y, UniformFieldHeight, chosenPath => line.voiceClipPath = chosenPath ?? string.Empty);
            if (AutoSizedWidgets.ButtonWithWidth(new Vector2(cx, voiceRow.y), IsPreviewingPath(currentVoicePath) ? "■ Stop" : "▶ Play", previewBtnW, UniformFieldHeight, out _))
                ToggleEditorVoicePreview(currentVoicePath);

            Rect voiceLbl = AutoSizedWidgets.LocLabel(new Vector2(cx + previewBtnW + itemGap, voiceRow.y + 3f), "RimNovel.Editor.Dialogue.VoiceClip", height: 20f, tipLocKey: "RimNovel.Editor.Dialogue.VoiceClip", isInlineLabel: true);
            float voiceFieldX = voiceLbl.xMax + 4f;
            Rect voiceFieldRect = new Rect(voiceFieldX, voiceRow.y, Mathf.Max(0f, soundsBtnRect.x - itemGap - voiceFieldX), UniformFieldHeight);
            line.voiceClipPath = Widgets.TextField(voiceFieldRect, currentVoicePath);
            TooltipHandler.TipRegion(voiceFieldRect, "RimNovel.Editor.Dialogue.VoiceClip".Translate());

            Rect portraitFlagsRow = cardFlow.Next(UniformFieldHeight);
            float hideChkW = Mathf.Min(cw, AutoSizedWidgets.MeasureLocCheckboxWidth("RimNovel.Editor.Dialogue.HidePortrait", maxWidth: cw));
            AutoSizedWidgets.LocCheckbox(new Vector2(cx, portraitFlagsRow.y), "RimNovel.Editor.Dialogue.HidePortrait", ref line.hidePortrait, height: UniformFieldHeight, tipLocKey: "RimNovel.Editor.Dialogue.HidePortrait");
            if (line.hidePortrait) return;

            float overrideX = cx + hideChkW + 14f;
            if (portraitFlagsRow.xMax > overrideX)
                AutoSizedWidgets.LocCheckbox(new Vector2(overrideX, portraitFlagsRow.y), "RimNovel.Editor.Dialogue.OverridePortraitPath", ref line.overridePortraitPath, height: UniformFieldHeight, tipLocKey: "RimNovel.Editor.Dialogue.OverridePortraitPath");

            Rect shakeRow = cardFlow.Next(AudioShakeBlockHeight);
            float shakeColW = (cw - 10f) * 0.5f;
            AutoSizedWidgets.LocLabel(new Vector2(cx, shakeRow.y), "RimNovel.Editor.Dialogue.ShakeIntensity", height: 18f, tipLocKey: "RimNovel.Editor.Dialogue.ShakeIntensity", maxWidth: shakeColW);
            line.portraitShakeIntensity = DrawClampedFloatField(new Rect(cx, shakeRow.y + 18f, shakeColW, UniformFieldHeight), line.portraitShakeIntensity, "RimNovel.Editor.Dialogue.ShakeIntensity", 0f);

            AutoSizedWidgets.LocLabel(new Vector2(cx + shakeColW + 10f, shakeRow.y), "RimNovel.Editor.Dialogue.ShakeDuration", height: 18f, tipLocKey: "RimNovel.Editor.Dialogue.ShakeDuration", maxWidth: shakeColW);
            line.portraitShakeDuration = DrawClampedFloatField(new Rect(cx + shakeColW + 10f, shakeRow.y + 18f, shakeColW, UniformFieldHeight), line.portraitShakeDuration, "RimNovel.Editor.Dialogue.ShakeDuration", 0f);

            DrawPortraitAssetRow(cx, cw, cardFlow.Next(PortraitRowBlockHeight).y, "RimNovel.Editor.Dialogue.PortraitDefault", "RimNovel.Editor.Dialogue.PortraitDefault", line.portraitPath, matchingStory, val => line.portraitPath = val);
            DrawPortraitAssetRow(cx, cw, cardFlow.Next(PortraitRowBlockHeight).y, "RimNovel.Editor.Dialogue.PortraitLow", "RimNovel.Editor.Dialogue.PortraitLow", line.lowAlignmentPortraitPath, matchingStory, val => line.lowAlignmentPortraitPath = val);
            DrawPortraitAssetRow(cx, cw, cardFlow.Next(PortraitRowBlockHeight).y, "RimNovel.Editor.Dialogue.PortraitHigh", "RimNovel.Editor.Dialogue.PortraitHigh", line.highAlignmentPortraitPath, matchingStory, val => line.highAlignmentPortraitPath = val);
        }

        // --- Node Options List & Card ---

        private void DrawNodeOptionsList(float formWidth, float optionsStartY, NovelDialogueDef dlg)
        {
            List<NovelDialogueOption> options = dlg.options;
            var optFlow = new VerticalFlow(0f, formWidth, optionsStartY, defaultSpacing: UniformSectionGap);
            List<Rect> optBoxes = options.Select(o => optFlow.Next(GetOptionCardHeight(o))).ToList();
            UpdateDragReorder(options, optBoxes, ref draggingOptionIndex, ref draggingOptionDropIndex, MoveItem);

            for (int i = 0; i < options.Count; i++)
                if (!DrawOptionCard(options, i, optBoxes[i])) break;

            if (draggingOptionIndex >= 0 && draggingOptionIndex < options.Count)
            {
                string optTitle = "RimNovel.Editor.Dialogue.MovingOption".Translate((draggingOptionIndex + 1).ToString(), options[draggingOptionIndex]?.textKey ?? string.Empty).ToString();
                DrawDragOverlay(formWidth, optionsStartY, optBoxes, draggingOptionIndex, draggingOptionDropIndex, draggingOptionPointerOffset.y, optTitle, 40f);
            }
        }

        private bool DrawOptionCard(List<NovelDialogueOption> options, int i, Rect optBox)
        {
            NovelDialogueOption opt = options[i];
            EditorOptionActionKind currentActionKind = GetOptionActionKind(opt.action);
            bool isDraggingThis = i == draggingOptionIndex;
            Event ev = Event.current;

            Widgets.DrawBoxSolidWithOutline(optBox, isDraggingThis ? DragCardBgColor : CardBgColor, isDraggingThis ? DragCardBorderColor : CardBorderColor, isDraggingThis ? 2 : 1);

            float row1Y = optBox.y + CardPaddingTop;
            float row2Y = row1Y + UniformFieldHeight + UniformCardRowGap;
            float row3Y = row2Y + UniformFieldHeight + UniformCardRowGap;

            if (AutoSizedWidgets.LocButtonRight(optBox.xMax - 8f, row1Y, "RimNovel.Editor.Common.Remove", out Rect optRmBtnRect, height: UniformFieldHeight, tipLocKey: "RimNovel.Editor.Dialogue.RemoveOption"))
            {
                if (draggingOptionIndex == i) draggingOptionIndex = draggingOptionDropIndex = -1;
                options.RemoveAt(i);
                return false;
            }

            Rect dragHandleRect = new Rect(optBox.x + 8f, row1Y, 26f, UniformFieldHeight);
            Widgets.DrawBoxSolidWithOutline(dragHandleRect, DragHandleBgColor, DragHandleBorderColor, 1);
            AutoSizedWidgets.LocLabel(new Vector2(dragHandleRect.x + 6f, row1Y + 3f), "≡", height: 20f, tipLocKey: "RimNovel.Editor.Dialogue.OptionDrag", maxWidth: 18f);
            if (ev.type == EventType.MouseDown && ev.button == 0 && dragHandleRect.Contains(ev.mousePosition))
            {
                draggingOptionIndex = draggingOptionDropIndex = i;
                draggingOptionPointerOffset = ev.mousePosition - optBox.position;
                ev.Use();
            }

            string idxArg = (i + 1).ToString();
            Rect optLbl = AutoSizedWidgets.LocLabel(new Vector2(dragHandleRect.xMax + 6f, row1Y + 3f), "RimNovel.Editor.Dialogue.OptionLabel", height: 20f, tipLocKey: "RimNovel.Editor.Dialogue.OptionLabel", isInlineLabel: true, args: [idxArg]);
            Rect optTextRect = new Rect(optLbl.xMax + 4f, row1Y, Mathf.Max(0f, optRmBtnRect.x - 4f - (optLbl.xMax + 4f)), UniformFieldHeight);
            opt.textKey = Widgets.TextField(optTextRect, opt.textKey);
            TooltipHandler.TipRegion(optTextRect, "RimNovel.Editor.Dialogue.OptionLabel".Translate(idxArg));

            float alignLblMinW = AutoSizedWidgets.MeasureMaxLocWidth(["RimNovel.Editor.Dialogue.AlignmentDelta", "RimNovel.Editor.Dialogue.ReqRange"], isInlineLabel: true);
            const float deltaFieldW = 70f;
            Rect deltaLbl = AutoSizedWidgets.LocLabel(new Vector2(optBox.x + 10f, row2Y + 3f), "RimNovel.Editor.Dialogue.AlignmentDelta", height: 20f, tipLocKey: "RimNovel.Editor.Dialogue.AlignmentDelta", isInlineLabel: true, minWidth: alignLblMinW);
            float deltaFieldX = deltaLbl.xMax + 4f;
            opt.alignmentChange = DrawClampedFloatField(new Rect(deltaFieldX, row2Y, deltaFieldW, UniformFieldHeight), opt.alignmentChange, "RimNovel.Editor.Dialogue.AlignmentDelta", -100f, 100f);

            Rect actionBtnRect = AutoSizedWidgets.LocDropdownButton(
                new Vector2(deltaFieldX + deltaFieldW + 12f, row2Y),
                "RimNovel.Editor.Dialogue.ActionValue",
                Enum.GetValues<EditorOptionActionKind>().Select(val => new FloatMenuOption("RimNovel.Editor.Dialogue.ActionValue".Translate(val.ToString()), () => ApplyOptionActionKind(opt, val))),
                height: UniformFieldHeight, tipLocKey: "RimNovel.Editor.Dialogue.Action", args: [currentActionKind.ToString()]);

            if (currentActionKind == EditorOptionActionKind.Back)
            {
                DrawOptionIconRow(optBox, row3Y, ref opt.iconPath);
                return true;
            }

            DrawOptionActionTarget(optBox, row2Y, actionBtnRect.xMax + 10f, opt);

            float row4Y = row3Y + UniformFieldHeight + UniformCardRowGap;
            float row5Y = row4Y + AudioShakeBlockHeight + UniformCardRowGap;
            float row6Y = row5Y + AudioShakeBlockHeight + UniformCardRowGap;
            float row7Y = row6Y + OptionIconRowHeight + UniformCardRowGap;
            float row8Y = row7Y + UniformFieldHeight + UniformCardRowGap;
            float row9Y = row8Y + UniformFieldHeight + UniformCardRowGap;

            const float rangeFieldW = 58f, rangeTildeW = 16f;
            float rangeSpanW = alignLblMinW + 4f + rangeFieldW + rangeTildeW + rangeFieldW;
            Rect reqRangeRect = new Rect(optBox.x + 10f, row3Y, rangeSpanW, UniformFieldHeight);
            opt.alignmentRange = DrawFloatRangeRow(optBox.x + 10f, row3Y, 0f, "RimNovel.Editor.Dialogue.ReqRange", opt.alignmentRange, alignLblMinW);
            ApplyOptionalTip(reqRangeRect, "RimNovel.Editor.Dialogue.ReqRange");

            float dailyChkX = reqRangeRect.xMax + 14f;
            AutoSizedWidgets.LocCheckbox(new Vector2(dailyChkX, row3Y), "RimNovel.Editor.Dialogue.ConsumeDailyChat", ref opt.consumeCasualCooldown, height: UniformFieldHeight, tipLocKey: "RimNovel.Editor.Dialogue.ConsumeDailyChat", maxWidth: Mathf.Max(0f, optBox.xMax - 10f - dailyChkX));

            DrawOptionFlagPairRow(optBox, row4Y, "RimNovel.Editor.Dialogue.ReqFlag", ref opt.requiredDialogueFlag, "RimNovel.Editor.Dialogue.ForbiddenFlag", ref opt.forbiddenDialogueFlag);
            DrawOptionFlagPairRow(optBox, row5Y, "RimNovel.Editor.Dialogue.SetFlag", ref opt.setDialogueFlag, "RimNovel.Editor.Dialogue.ClearFlag", ref opt.clearDialogueFlag);
            DrawOptionIconRow(optBox, row6Y, ref opt.iconPath);

            float incQuestLblMinW = AutoSizedWidgets.MeasureMaxLocWidth(["RimNovel.Editor.Dialogue.IncidentDef", "RimNovel.Editor.Dialogue.QuestDef"], isInlineLabel: true);
            float incQuestBtnMinW = AutoSizedWidgets.MeasureMaxLocWidth(["RimNovel.Editor.Common.SelectIncident", "RimNovel.Editor.Common.SelectQuest"], hasArrowOrSymbol: true);
            Rect DrawDefBtn(float rowY, string currentDef, string placeholderKey, List<FloatMenuOption> options)
            {
                bool empty = currentDef.NullOrEmpty();
                string label = empty ? placeholderKey.Translate().ToString() : currentDef;
                string text = $"{label} ▾";
                float w = empty
                    ? incQuestBtnMinW
                    : Mathf.Max(incQuestBtnMinW, AutoSizedWidgets.MeasureWidth(text, hasArrowOrSymbol: true, minWidth: incQuestBtnMinW));
                string tip = (placeholderKey + ".Tip").CanTranslate() ? (placeholderKey + ".Tip").Translate().ToString() : null;
                if (AutoSizedWidgets.ButtonWithWidth(new Vector2(optBox.xMax - 10f - w, rowY), text, w, UniformFieldHeight, out Rect r, tip) && options is { Count: > 0 })
                    Find.WindowStack.Add(new FloatMenu(options));
                return r;
            }

            List<FloatMenuOption> incOptions = new List<FloatMenuOption> { new FloatMenuOption("RimNovel.Editor.Common.None".Translate(), () => opt.incidentDefName = string.Empty) }
                .Concat(DefDatabase<IncidentDef>.AllDefsListForReading.Where(d => d != null && !d.defName.NullOrEmpty()).OrderBy(d => d.defName)
                    .Select(d => new FloatMenuOption(d.label.NullOrEmpty() ? d.defName : $"{d.defName} ({d.label})", () => opt.incidentDefName = d.defName)))
                .ToList();
            Rect incBtnRect = DrawDefBtn(row7Y, opt.incidentDefName, "RimNovel.Editor.Common.SelectIncident", incOptions);
            Rect incLbl = AutoSizedWidgets.LocLabel(new Vector2(optBox.x + 10f, row7Y + 3f), "RimNovel.Editor.Dialogue.IncidentDef", height: 20f, tipLocKey: "RimNovel.Editor.Dialogue.IncidentDef", isInlineLabel: true, minWidth: incQuestLblMinW);
            Rect incFieldRect = new Rect(incLbl.xMax + 4f, row7Y, Mathf.Max(0f, incBtnRect.x - 6f - (incLbl.xMax + 4f)), UniformFieldHeight);
            opt.incidentDefName = Widgets.TextField(incFieldRect, opt.incidentDefName ?? string.Empty);
            TooltipHandler.TipRegion(incFieldRect, "RimNovel.Editor.Dialogue.IncidentDef".Translate());

            List<FloatMenuOption> questOptions = DefDatabase<QuestScriptDef>.AllDefsListForReading.Where(d => d != null && !d.defName.NullOrEmpty()).OrderBy(d => d.defName)
                .Select(def => new FloatMenuOption(def.label.NullOrEmpty() ? def.defName : $"{def.defName} ({def.label})", () => opt.questScriptDefName = def.defName))
                .ToList();
            Rect questBtnRect = DrawDefBtn(row8Y, opt.questScriptDefName, "RimNovel.Editor.Common.SelectQuest", questOptions);
            Rect questLbl = AutoSizedWidgets.LocLabel(new Vector2(optBox.x + 10f, row8Y + 3f), "RimNovel.Editor.Dialogue.QuestDef", height: 20f, tipLocKey: "RimNovel.Editor.Dialogue.QuestDef", isInlineLabel: true, minWidth: incQuestLblMinW);
            Rect questFieldRect = new Rect(questLbl.xMax + 4f, row8Y, Mathf.Max(0f, questBtnRect.x - 6f - (questLbl.xMax + 4f)), UniformFieldHeight);
            opt.questScriptDefName = Widgets.TextField(questFieldRect, opt.questScriptDefName ?? string.Empty);
            TooltipHandler.TipRegion(questFieldRect, "RimNovel.Editor.Dialogue.QuestDef".Translate());

            return true;
        }

        private void DrawOptionActionTarget(Rect optBox, float rowY, float afterActionX, NovelDialogueOption opt)
        {
            if (opt.action is GoToNodeAction goToAction)
            {
                Rect nextLbl = AutoSizedWidgets.LocLabel(new Vector2(afterActionX, rowY + 3f), "RimNovel.Editor.Dialogue.NextNode", height: 20f, tipLocKey: "RimNovel.Editor.Dialogue.NextNode", isInlineLabel: true);
                List<FloatMenuOption> options = new List<FloatMenuOption> { new FloatMenuOption("RimNovel.Editor.Common.None".Translate(), () => goToAction.nextDialogueDefName = string.Empty) }
                    .Concat(GlobalNovelAuthoringStore.Nodes
                        .Where(n => n?.dialogue != null && !n.dialogue.defName.NullOrEmpty() && (activeStoryDefName.NullOrEmpty() || n.dialogue.storyDefName == activeStoryDefName))
                        .Select(n => n.dialogue.defName).Distinct().OrderBy(d => d)
                        .Select(def => new FloatMenuOption(def, () => goToAction.nextDialogueDefName = def)))
                    .ToList();

                AutoSizedWidgets.LocDropdownButton(
                    new Vector2(nextLbl.xMax + 4f, rowY),
                    goToAction.nextDialogueDefName.NullOrEmpty() ? "RimNovel.Editor.Common.None" : goToAction.nextDialogueDefName,
                    options, height: UniformFieldHeight, tipLocKey: "RimNovel.Editor.Dialogue.NextNode", maxWidth: Mathf.Max(0f, optBox.xMax - 10f - (nextLbl.xMax + 4f)));
            }
            else if (opt.action is StartTopicAction startTopicAction)
            {
                List<string> knownTopics = CollectKnownTopicCategories(activeStoryDefName);
                Rect topicMenuRect = AutoSizedWidgets.LocDropdownButtonRight(
                    optBox.xMax - 10f, rowY, "RimNovel.Editor.Dialogue.TopicsMenu",
                    knownTopics.Count == 0
                        ? [new FloatMenuOption("RimNovel.Editor.Dialogue.NoExistingTopics".Translate(), null)]
                        : knownTopics.Select(topic => new FloatMenuOption(topic, () => startTopicAction.topicCategory = topic)),
                    height: UniformFieldHeight, tipLocKey: "RimNovel.Editor.Dialogue.TopicsMenu");

                Rect topicLbl = AutoSizedWidgets.LocLabel(new Vector2(afterActionX, rowY + 3f), "RimNovel.Editor.Dialogue.StartTopic", height: 20f, tipLocKey: "RimNovel.Editor.Dialogue.StartTopic", isInlineLabel: true);
                Rect optTopicFieldRect = new Rect(topicLbl.xMax + 4f, rowY, Mathf.Max(0f, topicMenuRect.x - 6f - (topicLbl.xMax + 4f)), UniformFieldHeight);
                startTopicAction.topicCategory = Widgets.TextField(optTopicFieldRect, startTopicAction.topicCategory ?? string.Empty);
                TooltipHandler.TipRegion(optTopicFieldRect, "RimNovel.Editor.Dialogue.StartTopic".Translate());
            }
        }

        private static void DrawOptionFlagPairRow(Rect optBox, float rowY, string leftKey, ref string leftFlag, string rightKey, ref string rightFlag)
        {
            float leftX = optBox.x + 10f;
            float colW = (optBox.width - 30f) * 0.5f;
            float rightX = optBox.xMax - 10f - colW;

            AutoSizedWidgets.LocLabel(new Vector2(leftX, rowY), leftKey, height: 18f, tipLocKey: leftKey, maxWidth: colW);
            Rect leftRect = new Rect(leftX, rowY + 18f, colW, UniformFieldHeight);
            leftFlag = Widgets.TextField(leftRect, leftFlag ?? string.Empty);
            TooltipHandler.TipRegion(leftRect, leftKey.Translate());

            AutoSizedWidgets.LocLabel(new Vector2(rightX, rowY), rightKey, height: 18f, tipLocKey: rightKey, maxWidth: colW);
            Rect rightRect = new Rect(rightX, rowY + 18f, colW, UniformFieldHeight);
            rightFlag = Widgets.TextField(rightRect, rightFlag ?? string.Empty);
            TooltipHandler.TipRegion(rightRect, rightKey.Translate());
        }

        private static void DrawOptionIconRow(Rect optBox, float rowY, ref string iconPath)
        {
            const float thumbSize = OptionIconRowHeight - 2f;
            Rect thumbRect = new Rect(optBox.x + 10f, rowY + (OptionIconRowHeight - thumbSize) * 0.5f, thumbSize, thumbSize);
            string currentPath = iconPath ?? string.Empty;
            Texture2D tex = currentPath.NullOrEmpty() ? null : ContentFinder<Texture2D>.Get(currentPath, false);
            if (tex != null) GUI.DrawTexture(thumbRect, tex, ScaleMode.ScaleToFit);
            else Widgets.DrawBoxSolidWithOutline(thumbRect, new Color(0.07f, 0.09f, 0.12f, 0.9f), new Color(0.24f, 0.30f, 0.36f, 0.85f), 1);

            float fieldY = rowY + (OptionIconRowHeight - UniformFieldHeight) * 0.5f;
            Rect iconLbl = AutoSizedWidgets.LocLabel(new Vector2(thumbRect.xMax + 8f, fieldY + 3f), "RimNovel.Editor.Dialogue.IconPath", height: 20f, tipLocKey: "RimNovel.Editor.Dialogue.IconPath", isInlineLabel: true);
            Rect iconFieldRect = new Rect(iconLbl.xMax + 4f, fieldY, Mathf.Max(0f, optBox.xMax - 10f - (iconLbl.xMax + 4f)), UniformFieldHeight);
            iconPath = Widgets.TextField(iconFieldRect, currentPath);
            TooltipHandler.TipRegion(iconFieldRect, "RimNovel.Editor.Dialogue.IconPath".Translate());
        }

        // --- Drag Reorder Helpers ---

        private static void UpdateDragReorder<T>(List<T> items, List<Rect> boxes, ref int draggingIndex, ref int draggingDropIndex, Action<List<T>, int, int> onMove)
        {
            if (draggingIndex < 0 || draggingIndex >= items.Count) return;

            Event ev = Event.current;
            int dropIdx = items.Count;
            for (int i = 0; i < boxes.Count; i++)
                if (ev.mousePosition.y < boxes[i].center.y) { dropIdx = i; break; }
            draggingDropIndex = dropIdx;

            if (ev.type == EventType.MouseDrag && ev.button == 0) { ev.Use(); return; }
            if (ev.type == EventType.MouseUp && ev.button == 0)
            {
                int sourceIdx = draggingIndex;
                int targetIdx = draggingDropIndex > sourceIdx ? draggingDropIndex - 1 : draggingDropIndex;
                draggingIndex = draggingDropIndex = -1;
                ev.Use();
                if (sourceIdx != targetIdx) onMove(items, sourceIdx, targetIdx);
            }
        }

        private static void MoveItem<T>(List<T> items, int fromIndex, int toIndex)
        {
            if (items == null || fromIndex < 0 || fromIndex >= items.Count) return;
            int target = Mathf.Clamp(toIndex, 0, items.Count - 1);
            if (fromIndex == target) return;
            T item = items[fromIndex];
            items.RemoveAt(fromIndex);
            items.Insert(target, item);
        }

        private void MoveLine(List<NovelDialogueLine> lines, int fromIndex, int toIndex)
        {
            if (lines == null || fromIndex < 0 || fromIndex >= lines.Count) return;
            int target = Mathf.Clamp(toIndex, 0, lines.Count - 1);
            if (fromIndex == target) return;
            MoveItem(lines, fromIndex, target);

            if (expandedLineIndices.Count == 0) return;
            List<int> remapped = expandedLineIndices
                .Where(oldIdx => oldIdx >= 0 && oldIdx <= lines.Count)
                .Select(oldIdx => oldIdx == fromIndex ? target
                    : (fromIndex < target && oldIdx > fromIndex && oldIdx <= target) ? oldIdx - 1
                    : (target < fromIndex && oldIdx >= target && oldIdx < fromIndex) ? oldIdx + 1
                    : oldIdx)
                .Distinct()
                .ToList();
            expandedLineIndices.Clear();
            foreach (int idx in remapped) expandedLineIndices.Add(idx);
        }
    }
}
