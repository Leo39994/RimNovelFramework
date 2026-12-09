using System;
using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace RimNovelFramework
{
    // Dialogues tab (Cards): collapsible dialogue line cards, dialogue option cards, and drag-reorder helpers.
    public partial class Window_NovelEditor
    {
        // --- Dialogue Lines Section & Card ---

        private float DrawDialogueLinesSection(float formWidth, float y, List<NovelDialogueLine> lines, NovelStoryDef matchingStory)
        {
            var sectionFlow = new VerticalFlow(0f, formWidth, y, defaultSpacing: UniformDialogueSectionGap);
            float addLineBtnW = MeasureLocWidth("RimNovel.Editor.Common.Add", minWidth: 72f, maxWidth: 130f, extraPadding: 18f);
            NovelEditorTranslate.LabelWithTip(new Rect(0f, sectionFlow.CurrentY + 2f, Mathf.Max(100f, formWidth - addLineBtnW - 10f), 22f), "RimNovel.Editor.Dialogue.Line", "RimNovel.Editor.Dialogue.Line");

            if (NovelEditorTranslate.ButtonWithTip(new Rect(formWidth - addLineBtnW, sectionFlow.CurrentY, addLineBtnW, UniformDialogueFieldHeight), "RimNovel.Editor.Common.Add", "RimNovel.Editor.Dialogue.Line"))
            {
                lines.Add(new NovelDialogueLine());
                draggingLineIndex = -1;
                draggingLineDropIndex = -1;
            }

            sectionFlow.Space(UniformDialogueRowStride);
            float cardsStartY = sectionFlow.CurrentY;
            var lineBoxes = new List<Rect>(lines.Count);
            for (int i = 0; i < lines.Count; i++)
                lineBoxes.Add(sectionFlow.Next(GetLineCardHeight(lines[i], expandedLineIndices.Contains(i))));

            Event ev = Event.current;
            Vector2 localMouse = ev.mousePosition;
            UpdateDragReorder(lines, lineBoxes, ev, localMouse, ref draggingLineIndex, ref draggingLineDropIndex, MoveLine);

            for (int i = 0; i < lines.Count; i++)
                if (!DrawDialogueLineCard(lines, matchingStory, i, lineBoxes[i], ev, localMouse)) break;

            if (draggingLineIndex >= 0 && draggingLineIndex < lines.Count && draggingLineDropIndex >= 0)
            {
                float indicatorY = draggingLineDropIndex < lineBoxes.Count
                    ? lineBoxes[draggingLineDropIndex].y - 3f
                    : (lineBoxes.Count > 0 ? lineBoxes[lineBoxes.Count - 1].yMax + 2f : cardsStartY);
                Widgets.DrawBoxSolid(new Rect(0f, indicatorY, formWidth, 4f), new Color(0.45f, 0.80f, 1f, 0.95f));

                string previewText = lines[draggingLineIndex]?.textKey ?? string.Empty;
                if (previewText.Length > 48) previewText = previewText.Substring(0, 48) + "...";
                Rect ghostRect = new Rect(0f, localMouse.y - draggingLinePointerOffset.y, formWidth, 38f);
                Widgets.DrawBoxSolidWithOutline(ghostRect, new Color(0.20f, 0.34f, 0.48f, 0.92f), new Color(0.60f, 0.85f, 1f, 1f), 1);
                Widgets.Label(new Rect(ghostRect.x + 12f, ghostRect.y + 8f, ghostRect.width - 24f, 22f), $"#{draggingLineIndex + 1}  {previewText}");
            }

            sectionFlow.Space(UniformDialogueSectionGap);
            return sectionFlow.CurrentY;
        }

        private bool DrawDialogueLineCard(List<NovelDialogueLine> lines, NovelStoryDef matchingStory, int i, Rect cardRect, Event ev, Vector2 localMouse)
        {
            NovelDialogueLine line = lines[i];
            bool isExpanded = expandedLineIndices.Contains(i);
            bool isDraggingThis = i == draggingLineIndex;

            Widgets.DrawBoxSolidWithOutline(
                cardRect,
                isDraggingThis ? new Color(0.16f, 0.24f, 0.34f, 0.65f) : new Color(0.12f, 0.15f, 0.19f, 0.9f),
                isDraggingThis ? new Color(0.45f, 0.72f, 0.98f, 0.95f) : new Color(0.26f, 0.33f, 0.41f, 1f),
                isDraggingThis ? 2 : 1);

            float cx = cardRect.x + 8f;
            float cw = cardRect.width - 16f;
            var cardFlow = new VerticalFlow(cx, cw, cardRect.y + CardPaddingTop, defaultSpacing: CardRowGap);

            Rect headerRect = cardFlow.Next(LineHeaderHeight);
            Rect dragHandleRect = new Rect(headerRect.x, headerRect.y, 24f, LineHeaderHeight);
            Widgets.DrawBoxSolidWithOutline(dragHandleRect, new Color(0.18f, 0.22f, 0.28f, 0.95f), new Color(0.35f, 0.43f, 0.52f), 1);
            Widgets.Label(new Rect(dragHandleRect.x + 5f, dragHandleRect.y + 1f, 16f, 20f), "≡");
            NovelEditorTranslate.Tip(dragHandleRect, "RimNovel.Editor.Dialogue.LineDrag");

            if (ev.type == EventType.MouseDown && ev.button == 0 && dragHandleRect.Contains(localMouse))
            {
                draggingLineIndex = i;
                draggingLineDropIndex = i;
                draggingLinePointerOffset = localMouse - cardRect.position;
                ev.Use();
            }

            string idxText = $"#{i + 1}";
            string foldLabel = isExpanded ? "▾ Details" : "▸ Details";
            float idxLblW = MeasureTextWidth(idxText, minWidth: 34f, maxWidth: 76f, extraPadding: 6f);
            float foldBtnW = MeasureTextWidth(foldLabel, minWidth: 76f, maxWidth: 130f, extraPadding: 16f);
            float rmBtnW = MeasureLocWidth("RimNovel.Editor.Common.Remove", minWidth: 64f, maxWidth: 115f, extraPadding: 16f);

            float idxX = dragHandleRect.xMax + 6f;
            Widgets.Label(new Rect(idxX, headerRect.y + 2f, idxLblW, 20f), idxText);

            if (Widgets.ButtonText(new Rect(idxX + idxLblW + 4f, headerRect.y, foldBtnW, LineHeaderHeight), foldLabel))
            {
                if (isExpanded) expandedLineIndices.Remove(i);
                else expandedLineIndices.Add(i);
            }

            if (Widgets.ButtonText(new Rect(headerRect.xMax - rmBtnW, headerRect.y, rmBtnW, LineHeaderHeight), NovelEditorTranslate.T("RimNovel.Editor.Common.Remove")))
            {
                if (draggingLineIndex == i) { draggingLineIndex = -1; draggingLineDropIndex = -1; }
                lines.RemoveAt(i);
                // Reset fold indices after removal to avoid stale index mapping.
                expandedLineIndices.Clear();
                return false;
            }

            Rect lineTextRect = cardFlow.Next(UniformDialogueFieldHeight);
            line.textKey = Widgets.TextField(lineTextRect, line.textKey ?? string.Empty);
            NovelEditorTranslate.Tip(lineTextRect, "RimNovel.Editor.Dialogue.LineText");

            if (isExpanded)
                DrawExpandedLineDetails(ref cardFlow, cx, cw, line, matchingStory);

            return true;
        }

        private void DrawExpandedLineDetails(ref VerticalFlow cardFlow, float cx, float cw, NovelDialogueLine line, NovelStoryDef matchingStory)
        {
            Rect speakerOverrideRow = cardFlow.Next(UniformDialogueFieldHeight);
            const float rowGap = 10f;
            float fixedLblW = MeasureLocWidth("RimNovel.Editor.Dialogue.FixedName", minWidth: 74f, maxWidth: 150f, extraPadding: 8f);
            float overrideFixedChkW = MeasureLocWidth("RimNovel.Editor.Dialogue.OverrideFixedName", minWidth: 145f, maxWidth: 240f, extraPadding: 28f);

            float fixedFieldX = speakerOverrideRow.x + fixedLblW + 4f;
            float fixedFieldW = Mathf.Max(80f, speakerOverrideRow.xMax - overrideFixedChkW - rowGap - fixedFieldX);

            NovelEditorTranslate.LabelWithTip(new Rect(speakerOverrideRow.x, speakerOverrideRow.y + 3f, fixedLblW, 20f), "RimNovel.Editor.Dialogue.FixedName", "RimNovel.Editor.Dialogue.FixedName");
            Rect fixedFieldRect = new Rect(fixedFieldX, speakerOverrideRow.y, fixedFieldW, UniformDialogueFieldHeight);
            line.fixedName = Widgets.TextField(fixedFieldRect, line.fixedName ?? string.Empty);
            NovelEditorTranslate.Tip(fixedFieldRect, "RimNovel.Editor.Dialogue.FixedName");

            float overrideFixedX = speakerOverrideRow.xMax - overrideFixedChkW;
            Rect overrideFixedRect = new Rect(overrideFixedX, speakerOverrideRow.y, overrideFixedChkW, UniformDialogueFieldHeight);
            NovelEditorTranslate.CheckboxWithTip(overrideFixedRect, "RimNovel.Editor.Dialogue.OverrideFixedName", "RimNovel.Editor.Dialogue.OverrideFixedName", ref line.overrideFixedName);

            Rect condRow = cardFlow.Next(UniformDialogueFieldHeight);
            EditorLineConditionKind condKind = GetLineConditionKind(line.condition);
            float condLblW = MeasureLocWidth("RimNovel.Editor.Dialogue.LineCondition", minWidth: 72f, maxWidth: 150f, extraPadding: 8f);
            float condBtnW = MeasureTextWidth(NovelEditorTranslate.T("RimNovel.Editor.Dialogue.LineConditionValue", condKind.ToString()) + " ▾", minWidth: 150f, maxWidth: 250f, extraPadding: 24f);

            NovelEditorTranslate.LabelWithTip(new Rect(condRow.x, condRow.y + 3f, condLblW, 20f), "RimNovel.Editor.Dialogue.LineCondition", "RimNovel.Editor.Dialogue.LineCondition");
            Rect condBtnRect = new Rect(condRow.x + condLblW + 4f, condRow.y, condBtnW, UniformDialogueFieldHeight);
            OpenEnumFloatMenu(condBtnRect, condKind, val => { if (GetLineConditionKind(line.condition) != val) line.condition = CreateLineCondition(val, line.condition); }, val => NovelEditorTranslate.T("RimNovel.Editor.Dialogue.LineConditionValue", val.ToString()));
            NovelEditorTranslate.Tip(condBtnRect, "RimNovel.Editor.Dialogue.LineCondition");

            float detailX = condBtnRect.xMax + 12f;
            if (line.condition is LineAlignmentRange rangeCond)
            {
                float rangeLblW = MeasureLocWidth("RimNovel.Editor.Dialogue.ReqRange", minWidth: 74f, maxWidth: 150f, extraPadding: 8f);
                Rect rangeRect = new Rect(detailX, condRow.y, Mathf.Max(140f, condRow.xMax - detailX), UniformDialogueFieldHeight);
                rangeCond.range = DrawFloatRangeRow(detailX, condRow.y, rangeLblW, NovelEditorTranslate.T("RimNovel.Editor.Dialogue.ReqRange"), rangeCond.range);
                NovelEditorTranslate.Tip(rangeRect, "RimNovel.Editor.Dialogue.LineAlignmentRange");
            }
            else if (line.condition is LineAlignmentTier tierCond)
            {
                float tierLblW = MeasureLocWidth("RimNovel.Editor.Dialogue.LineTier", minWidth: 74f, maxWidth: 150f, extraPadding: 8f);
                float tierBtnW = Mathf.Max(110f, condRow.xMax - (detailX + tierLblW + 4f));
                NovelEditorTranslate.LabelWithTip(new Rect(detailX, condRow.y + 3f, tierLblW, 20f), "RimNovel.Editor.Dialogue.LineTier", "RimNovel.Editor.Dialogue.LineTier");
                Rect tierBtnRect = new Rect(detailX + tierLblW + 4f, condRow.y, tierBtnW, UniformDialogueFieldHeight);
                OpenEnumFloatMenu(tierBtnRect, tierCond.tier, chosenTier => tierCond.tier = chosenTier);
                NovelEditorTranslate.Tip(tierBtnRect, "RimNovel.Editor.Dialogue.LineTier");
            }

            Rect audioShakeRow = cardFlow.Next(AudioShakeBlockHeight);
            float colW = (cw - 20f) / 3f;

            NovelEditorTranslate.LabelWithTip(new Rect(cx, audioShakeRow.y, colW, 18f), "RimNovel.Editor.Dialogue.VoiceClip", "RimNovel.Editor.Dialogue.VoiceClip");
            line.voiceClipPath = Widgets.TextField(new Rect(cx, audioShakeRow.y + 18f, colW, UniformDialogueFieldHeight), line.voiceClipPath ?? string.Empty);

            NovelEditorTranslate.LabelWithTip(new Rect(cx + colW + 10f, audioShakeRow.y, colW, 18f), "RimNovel.Editor.Dialogue.ShakeIntensity", "RimNovel.Editor.Dialogue.ShakeIntensity");
            line.portraitShakeIntensity = DrawClampedFloatField(new Rect(cx + colW + 10f, audioShakeRow.y + 18f, colW, UniformDialogueFieldHeight), line.portraitShakeIntensity, "RimNovel.Editor.Dialogue.ShakeIntensity", 0f);

            NovelEditorTranslate.LabelWithTip(new Rect(cx + (colW + 10f) * 2f, audioShakeRow.y, colW, 18f), "RimNovel.Editor.Dialogue.ShakeDuration", "RimNovel.Editor.Dialogue.ShakeDuration");
            line.portraitShakeDuration = DrawClampedFloatField(new Rect(cx + (colW + 10f) * 2f, audioShakeRow.y + 18f, colW, UniformDialogueFieldHeight), line.portraitShakeDuration, "RimNovel.Editor.Dialogue.ShakeDuration", 0f);

            line.portraitPath = DrawPortraitImportRow(cx, cw, cardFlow.Next(PortraitRowBlockHeight).y, "RimNovel.Editor.Dialogue.PortraitDefault", "RimNovel.Editor.Dialogue.PortraitDefault", line.portraitPath, "Default", matchingStory, val => line.portraitPath = val);
            line.lowAlignmentPortraitPath = DrawPortraitImportRow(cx, cw, cardFlow.Next(PortraitRowBlockHeight).y, "RimNovel.Editor.Dialogue.PortraitLow", "RimNovel.Editor.Dialogue.PortraitLow", line.lowAlignmentPortraitPath, "Low", matchingStory, val => line.lowAlignmentPortraitPath = val);
            line.highAlignmentPortraitPath = DrawPortraitImportRow(cx, cw, cardFlow.Next(PortraitRowBlockHeight).y, "RimNovel.Editor.Dialogue.PortraitHigh", "RimNovel.Editor.Dialogue.PortraitHigh", line.highAlignmentPortraitPath, "High", matchingStory, val => line.highAlignmentPortraitPath = val);

            Rect portraitOverrideRow = cardFlow.Next(UniformDialogueFieldHeight);
            float overridePortraitChkW = MeasureLocWidth("RimNovel.Editor.Dialogue.OverridePortraitPath", minWidth: 150f, maxWidth: 260f, extraPadding: 28f);
            Rect overridePortraitRect = new Rect(cx, portraitOverrideRow.y, Mathf.Min(cw, overridePortraitChkW), UniformDialogueFieldHeight);
            NovelEditorTranslate.CheckboxWithTip(overridePortraitRect, "RimNovel.Editor.Dialogue.OverridePortraitPath", "RimNovel.Editor.Dialogue.OverridePortraitPath", ref line.overridePortraitPath);
        }

        // --- Node Options List & Card ---

        private void DrawNodeOptionsList(float formWidth, float optionsStartY, NovelDialogueDef dlg)
        {
            List<NovelDialogueOption> options = dlg.options;
            var optBoxes = new List<Rect>(options.Count);
            var optFlow = new VerticalFlow(0f, formWidth, optionsStartY, defaultSpacing: UniformDialogueSectionGap);
            for (int i = 0; i < options.Count; i++)
                optBoxes.Add(optFlow.Next(GetOptionCardHeight(options[i])));

            Event ev = Event.current;
            Vector2 localMouse = ev.mousePosition;
            UpdateDragReorder(options, optBoxes, ev, localMouse, ref draggingOptionIndex, ref draggingOptionDropIndex, MoveOption);

            for (int i = 0; i < options.Count; i++)
                if (!DrawOptionCard(options, i, optBoxes[i], ev, localMouse)) break;

            if (draggingOptionIndex >= 0 && draggingOptionIndex < options.Count && draggingOptionDropIndex >= 0)
            {
                float indicatorY = draggingOptionDropIndex < optBoxes.Count
                    ? optBoxes[draggingOptionDropIndex].y - 4f
                    : (optBoxes.Count > 0 ? optBoxes[optBoxes.Count - 1].yMax + 2f : optionsStartY);
                Widgets.DrawBoxSolid(new Rect(0f, indicatorY, formWidth, 4f), new Color(0.45f, 0.80f, 1f, 0.95f));

                NovelDialogueOption draggedOpt = options[draggingOptionIndex];
                Rect ghostRect = new Rect(0f, localMouse.y - draggingOptionPointerOffset.y, formWidth, 40f);
                Widgets.DrawBoxSolidWithOutline(ghostRect, new Color(0.20f, 0.34f, 0.48f, 0.92f), new Color(0.60f, 0.85f, 1f, 1f), 1);
                Widgets.Label(new Rect(ghostRect.x + 12f, ghostRect.y + 9f, ghostRect.width - 24f, 22f), NovelEditorTranslate.T("RimNovel.Editor.Dialogue.MovingOption", (draggingOptionIndex + 1).ToString(), draggedOpt.textKey ?? string.Empty));
            }
        }

        private bool DrawOptionCard(List<NovelDialogueOption> options, int i, Rect optBox, Event ev, Vector2 localMouse)
        {
            NovelDialogueOption opt = options[i];
            EditorOptionActionKind currentActionKind = GetOptionActionKind(opt.action);
            bool isBackAction = currentActionKind == EditorOptionActionKind.Back;
            bool isDraggingThis = i == draggingOptionIndex;

            Widgets.DrawBoxSolidWithOutline(
                optBox,
                isDraggingThis ? new Color(0.16f, 0.24f, 0.34f, 0.65f) : new Color(0.12f, 0.15f, 0.19f, 0.9f),
                isDraggingThis ? new Color(0.45f, 0.72f, 0.98f, 0.95f) : new Color(0.26f, 0.33f, 0.41f, 1f),
                isDraggingThis ? 2 : 1);

            float row1Y = optBox.y + CardPaddingTop;
            float row2Y = row1Y + UniformDialogueFieldHeight + CardRowGap;
            float row3Y = row2Y + UniformDialogueFieldHeight + CardRowGap;

            Rect dragHandleRect = new Rect(optBox.x + 8f, row1Y, 26f, UniformDialogueFieldHeight);
            Widgets.DrawBoxSolidWithOutline(dragHandleRect, new Color(0.18f, 0.22f, 0.28f, 0.95f), new Color(0.35f, 0.43f, 0.52f), 1);
            Widgets.Label(new Rect(dragHandleRect.x + 6f, dragHandleRect.y + 3f, 16f, 20f), "≡");
            NovelEditorTranslate.Tip(dragHandleRect, "RimNovel.Editor.Dialogue.OptionDrag");

            if (ev.type == EventType.MouseDown && ev.button == 0 && dragHandleRect.Contains(localMouse))
            {
                draggingOptionIndex = i;
                draggingOptionDropIndex = i;
                draggingOptionPointerOffset = localMouse - optBox.position;
                ev.Use();
            }

            float optLblW = MeasureLocWidth("RimNovel.Editor.Dialogue.OptionLabel", minWidth: 58f, maxWidth: 140f, extraPadding: 8f, (i + 1).ToString());
            float optRmBtnW = MeasureLocWidth("RimNovel.Editor.Common.Remove", minWidth: 66f, maxWidth: 115f, extraPadding: 18f);
            float optLblX = dragHandleRect.xMax + 6f;
            float optTxtX = optLblX + optLblW + 4f;
            float optTxtW = Mathf.Max(80f, optBox.xMax - 12f - optRmBtnW - optTxtX);

            NovelEditorTranslate.LabelWithTip(new Rect(optLblX, row1Y + 3f, optLblW, 20f), "RimNovel.Editor.Dialogue.OptionLabel", "RimNovel.Editor.Dialogue.OptionLabel", (i + 1).ToString());
            Rect optTextRect = new Rect(optTxtX, row1Y, optTxtW, UniformDialogueFieldHeight);
            opt.textKey = Widgets.TextField(optTextRect, opt.textKey);
            NovelEditorTranslate.Tip(optTextRect, "RimNovel.Editor.Dialogue.OptionLabel");

            if (NovelEditorTranslate.ButtonWithTip(new Rect(optBox.xMax - optRmBtnW - 8f, row1Y, optRmBtnW, UniformDialogueFieldHeight), "RimNovel.Editor.Common.Remove", "RimNovel.Editor.Dialogue.RemoveOption"))
            {
                if (draggingOptionIndex == i) { draggingOptionIndex = -1; draggingOptionDropIndex = -1; }
                options.RemoveAt(i);
                return false;
            }

            float deltaLblW = MeasureLocWidth("RimNovel.Editor.Dialogue.AlignmentDelta", minWidth: 96f, maxWidth: 180f, extraPadding: 8f);
            const float deltaFieldW = 70f;
            float deltaX = optBox.x + 10f;
            float deltaFieldX = deltaX + deltaLblW + 4f;
            float actionBtnX = deltaFieldX + deltaFieldW + 12f;
            float actionBtnW = MeasureTextWidth(NovelEditorTranslate.T("RimNovel.Editor.Dialogue.ActionValue", currentActionKind.ToString()) + " ▾", minWidth: 150f, maxWidth: 250f, extraPadding: 24f);

            NovelEditorTranslate.LabelWithTip(new Rect(deltaX, row2Y + 3f, deltaLblW, 20f), "RimNovel.Editor.Dialogue.AlignmentDelta", "RimNovel.Editor.Dialogue.AlignmentDelta");
            opt.alignmentChange = DrawClampedFloatField(new Rect(deltaFieldX, row2Y, deltaFieldW, UniformDialogueFieldHeight), opt.alignmentChange, "RimNovel.Editor.Dialogue.AlignmentDelta", -100f, 100f);

            Rect actionBtnRect = new Rect(actionBtnX, row2Y, actionBtnW, UniformDialogueFieldHeight);
            OpenEnumFloatMenu(actionBtnRect, currentActionKind, val => ApplyOptionActionKind(opt, val), val => NovelEditorTranslate.T("RimNovel.Editor.Dialogue.ActionValue", val.ToString()));
            NovelEditorTranslate.Tip(actionBtnRect, "RimNovel.Editor.Dialogue.Action");

            if (isBackAction)
            {
                DrawOptionIconRow(optBox, row3Y, ref opt.iconPath);
                return true;
            }

            DrawOptionActionTarget(optBox, row2Y, actionBtnRect.xMax + 10f, opt);

            float row4Y = row3Y + UniformDialogueFieldHeight + CardRowGap;
            float row5Y = row4Y + UniformDialogueFieldHeight + CardRowGap;
            float row6Y = row5Y + UniformDialogueFieldHeight + CardRowGap;
            float row7Y = row6Y + UniformDialogueFieldHeight + CardRowGap;
            float row8Y = row7Y + OptionIconRowHeight + CardRowGap;

            float sharedRowLblW = Mathf.Max(
                MeasureLocWidth("RimNovel.Editor.Dialogue.IncidentDef", minWidth: 90f, maxWidth: 170f, extraPadding: 8f),
                MeasureLocWidth("RimNovel.Editor.Dialogue.QuestDef", minWidth: 90f, maxWidth: 170f, extraPadding: 8f));

            string incDisplayText = opt.incidentDefName.NullOrEmpty() ? NovelEditorTranslate.T("RimNovel.Editor.Common.SelectIncident") : opt.incidentDefName;
            string questDisplayText = opt.questScriptDefName.NullOrEmpty() ? NovelEditorTranslate.T("RimNovel.Editor.Common.SelectQuest") : opt.questScriptDefName;

            float maxPickerAllowedW = Mathf.Max(160f, (optBox.width - 20f - sharedRowLblW - 4f) * 0.62f);
            float sharedPickerW = Mathf.Max(
                MeasureTextWidth(incDisplayText + " ▾", minWidth: 150f, maxWidth: maxPickerAllowedW, extraPadding: 26f),
                MeasureTextWidth(questDisplayText + " ▾", minWidth: 150f, maxWidth: maxPickerAllowedW, extraPadding: 26f));

            const float sharedGap = 6f;
            float sharedFieldX = optBox.x + 10f + sharedRowLblW + 4f;
            float sharedFieldW = Mathf.Max(90f, optBox.width - 20f - sharedRowLblW - 4f - sharedPickerW - sharedGap);

            NovelEditorTranslate.LabelWithTip(new Rect(optBox.x + 10f, row3Y + 3f, sharedRowLblW, 20f), "RimNovel.Editor.Dialogue.IncidentDef", "RimNovel.Editor.Dialogue.IncidentDef");
            Rect incFieldRect = new Rect(sharedFieldX, row3Y, sharedFieldW, UniformDialogueFieldHeight);
            opt.incidentDefName = Widgets.TextField(incFieldRect, opt.incidentDefName ?? string.Empty);
            NovelEditorTranslate.Tip(incFieldRect, "RimNovel.Editor.Dialogue.IncidentDef");

            Rect incMenuRect = new Rect(incFieldRect.xMax + sharedGap, row3Y, sharedPickerW, UniformDialogueFieldHeight);
            OpenIncidentDefFloatMenu(incMenuRect, opt.incidentDefName, chosenInc => opt.incidentDefName = chosenInc);
            NovelEditorTranslate.Tip(incMenuRect, "RimNovel.Editor.Common.SelectIncident");

            NovelEditorTranslate.LabelWithTip(new Rect(optBox.x + 10f, row4Y + 3f, sharedRowLblW, 20f), "RimNovel.Editor.Dialogue.QuestDef", "RimNovel.Editor.Dialogue.QuestDef");
            Rect questFieldRect = new Rect(sharedFieldX, row4Y, sharedFieldW, UniformDialogueFieldHeight);
            opt.questScriptDefName = Widgets.TextField(questFieldRect, opt.questScriptDefName ?? string.Empty);
            NovelEditorTranslate.Tip(questFieldRect, "RimNovel.Editor.Dialogue.QuestDef");

            Rect questPickRect = new Rect(questFieldRect.xMax + sharedGap, row4Y, sharedPickerW, UniformDialogueFieldHeight);
            OpenQuestScriptDefFloatMenu(questPickRect, opt.questScriptDefName, chosenQuest => { if (chosenQuest != null) opt.questScriptDefName = chosenQuest.defName; });
            NovelEditorTranslate.Tip(questPickRect, "RimNovel.Editor.Common.SelectQuest");

            DrawOptionFlagPairRow(
                optBox, row5Y,
                "RimNovel.Editor.Dialogue.ReqFlag", ref opt.requiredDialogueFlag,
                "RimNovel.Editor.Dialogue.ForbiddenFlag", ref opt.forbiddenDialogueFlag);

            DrawOptionFlagPairRow(
                optBox, row6Y,
                "RimNovel.Editor.Dialogue.SetFlag", ref opt.setDialogueFlag,
                "RimNovel.Editor.Dialogue.ClearFlag", ref opt.clearDialogueFlag);

            DrawOptionIconRow(optBox, row7Y, ref opt.iconPath);

            float dailyChkW = MeasureLocWidth("RimNovel.Editor.Dialogue.ConsumeDailyChat", minWidth: 150f, maxWidth: 250f, extraPadding: 28f);
            float reqRangeLblW = MeasureLocWidth("RimNovel.Editor.Dialogue.ReqRange", minWidth: 74f, maxWidth: 150f, extraPadding: 8f);
            float reqRangeX = optBox.x + 10f + dailyChkW + 14f;
            Rect reqRangeRect = new Rect(reqRangeX, row8Y, reqRangeLblW + 140f, UniformDialogueFieldHeight);

            NovelEditorTranslate.CheckboxWithTip(new Rect(optBox.x + 10f, row8Y, dailyChkW, UniformDialogueFieldHeight), "RimNovel.Editor.Dialogue.ConsumeDailyChat", "RimNovel.Editor.Dialogue.ConsumeDailyChat", ref opt.consumeCasualCooldown);
            opt.alignmentRange = DrawFloatRangeRow(reqRangeX, row8Y, reqRangeLblW, NovelEditorTranslate.T("RimNovel.Editor.Dialogue.ReqRange"), opt.alignmentRange);
            NovelEditorTranslate.Tip(reqRangeRect, "RimNovel.Editor.Dialogue.ReqRange");

            return true;
        }

        private void DrawOptionActionTarget(Rect optBox, float rowY, float afterActionX, NovelDialogueOption opt)
        {
            if (opt.action is GoToNodeAction goToAction)
            {
                float nextLblW = MeasureLocWidth("RimNovel.Editor.Dialogue.NextNode", minWidth: 74f, maxWidth: 150f, extraPadding: 8f);
                float nextBtnX = afterActionX + nextLblW + 4f;
                float nextBtnW = Mathf.Max(90f, optBox.xMax - 10f - nextBtnX);

                NovelEditorTranslate.LabelWithTip(new Rect(afterActionX, rowY + 3f, nextLblW, 20f), "RimNovel.Editor.Dialogue.NextNode", "RimNovel.Editor.Dialogue.NextNode");
                Rect nextMenuRect = new Rect(nextBtnX, rowY, nextBtnW, UniformDialogueFieldHeight);
                OpenNextNodeFloatMenu(nextMenuRect, activeStoryDefName, goToAction.nextDialogueDefName, chosenNext => goToAction.nextDialogueDefName = chosenNext);
                NovelEditorTranslate.Tip(nextMenuRect, "RimNovel.Editor.Dialogue.NextNode");
            }
            else if (opt.action is StartTopicAction startTopicAction)
            {
                float topicLblW = MeasureLocWidth("RimNovel.Editor.Dialogue.Topic", minWidth: 46f, maxWidth: 130f, extraPadding: 8f);
                float topicMenuW = MeasureLocWidth("RimNovel.Editor.Dialogue.TopicsMenu", minWidth: 96f, maxWidth: 170f, extraPadding: 24f);
                float topicFieldX = afterActionX + topicLblW + 4f;
                float optTopicW = Mathf.Max(80f, optBox.xMax - 10f - topicMenuW - 6f - topicFieldX);

                NovelEditorTranslate.LabelWithTip(new Rect(afterActionX, rowY + 3f, topicLblW, 20f), "RimNovel.Editor.Dialogue.Topic", "RimNovel.Editor.Dialogue.StartTopic");
                Rect optTopicFieldRect = new Rect(topicFieldX, rowY, optTopicW, UniformDialogueFieldHeight);
                startTopicAction.topicCategory = Widgets.TextField(optTopicFieldRect, startTopicAction.topicCategory ?? string.Empty);
                NovelEditorTranslate.Tip(optTopicFieldRect, "RimNovel.Editor.Dialogue.StartTopic");

                Rect optTopicMenuRect = new Rect(optTopicFieldRect.xMax + 6f, rowY, topicMenuW, UniformDialogueFieldHeight);
                OpenExistingTopicFloatMenu(optTopicMenuRect, activeStoryDefName, chosenTopic => startTopicAction.topicCategory = chosenTopic);
                NovelEditorTranslate.Tip(optTopicMenuRect, "RimNovel.Editor.Dialogue.TopicsMenu");
            }
        }

        private static void DrawOptionFlagPairRow(
            Rect optBox,
            float rowY,
            string leftKey,
            ref string leftFlag,
            string rightKey,
            ref string rightFlag)
        {
            float leftLblW = MeasureLocWidth(leftKey, minWidth: 74f, maxWidth: 160f, extraPadding: 8f);
            float rightLblW = MeasureLocWidth(rightKey, minWidth: 78f, maxWidth: 160f, extraPadding: 8f);
            const float flagPairGap = 14f;
            float flagPairHalfW = Mathf.Max(140f, (optBox.width - 20f - flagPairGap) * 0.5f);

            float leftInpX = optBox.x + 10f + leftLblW + 4f;
            float leftInpW = Mathf.Max(70f, flagPairHalfW - leftLblW - 4f);
            NovelEditorTranslate.LabelWithTip(new Rect(optBox.x + 10f, rowY + 3f, leftLblW, 20f), leftKey, leftKey);
            Rect leftRect = new Rect(leftInpX, rowY, leftInpW, UniformDialogueFieldHeight);
            leftFlag = Widgets.TextField(leftRect, leftFlag ?? string.Empty);
            NovelEditorTranslate.Tip(leftRect, leftKey);

            float rightLblX = optBox.x + 10f + flagPairHalfW + flagPairGap;
            float rightInpX = rightLblX + rightLblW + 4f;
            float rightInpW = Mathf.Max(70f, optBox.xMax - 10f - rightInpX);
            NovelEditorTranslate.LabelWithTip(new Rect(rightLblX, rowY + 3f, rightLblW, 20f), rightKey, rightKey);
            Rect rightRect = new Rect(rightInpX, rowY, rightInpW, UniformDialogueFieldHeight);
            rightFlag = Widgets.TextField(rightRect, rightFlag ?? string.Empty);
            NovelEditorTranslate.Tip(rightRect, rightKey);
        }

        private static void DrawOptionIconRow(Rect optBox, float rowY, ref string iconPath)
        {
            const float thumbSize = OptionIconRowHeight - 2f;
            float thumbY = rowY + (OptionIconRowHeight - thumbSize) * 0.5f;
            Rect thumbRect = new Rect(optBox.x + 10f, thumbY, thumbSize, thumbSize);

            string currentPath = iconPath ?? string.Empty;
            Texture2D tex = !currentPath.NullOrEmpty() ? ContentFinder<Texture2D>.Get(currentPath, false) : null;
            if (tex != null)
            {
                GUI.DrawTexture(thumbRect, tex, ScaleMode.ScaleToFit);
            }
            else
            {
                Widgets.DrawBoxSolidWithOutline(thumbRect, new Color(0.07f, 0.09f, 0.12f, 0.9f), new Color(0.24f, 0.30f, 0.36f, 0.85f), 1);
            }

            float contentX = thumbRect.xMax + 8f;
            float iconLblW = MeasureLocWidth("RimNovel.Editor.Dialogue.IconPath", minWidth: 82f, maxWidth: 160f, extraPadding: 8f);
            float iconInpX = contentX + iconLblW + 4f;
            float fieldY = rowY + (OptionIconRowHeight - UniformDialogueFieldHeight) * 0.5f;

            NovelEditorTranslate.LabelWithTip(new Rect(contentX, fieldY + 3f, iconLblW, 20f), "RimNovel.Editor.Dialogue.IconPath", "RimNovel.Editor.Dialogue.IconPath");
            Rect iconFieldRect = new Rect(iconInpX, fieldY, Mathf.Max(110f, optBox.xMax - 10f - iconInpX), UniformDialogueFieldHeight);
            iconPath = Widgets.TextField(iconFieldRect, currentPath);
            NovelEditorTranslate.Tip(iconFieldRect, "RimNovel.Editor.Dialogue.IconPath");
        }

        // --- Drag Reorder Helpers ---

        private static void UpdateDragReorder<T>(List<T> items, List<Rect> boxes, Event ev, Vector2 localMouse, ref int draggingIndex, ref int draggingDropIndex, Action<List<T>, int, int> onMove)
        {
            if (draggingIndex < 0 || draggingIndex >= items.Count) return;

            int dropIdx = items.Count;
            for (int i = 0; i < boxes.Count; i++)
                if (localMouse.y < boxes[i].center.y) { dropIdx = i; break; }
            draggingDropIndex = dropIdx;

            if (ev.type == EventType.MouseDrag && ev.button == 0) ev.Use();
            else if (ev.type == EventType.MouseUp && ev.button == 0)
            {
                int sourceIdx = draggingIndex;
                int targetIdx = draggingDropIndex > sourceIdx ? draggingDropIndex - 1 : draggingDropIndex;
                draggingIndex = -1;
                draggingDropIndex = -1;
                ev.Use();
                if (sourceIdx != targetIdx) onMove(items, sourceIdx, targetIdx);
            }
        }

        private static void MoveOption(List<NovelDialogueOption> options, int fromIndex, int toIndex)
        {
            if (options == null || fromIndex < 0 || fromIndex >= options.Count) return;
            int target = Mathf.Clamp(toIndex, 0, options.Count - 1);
            if (fromIndex == target) return;
            NovelDialogueOption item = options[fromIndex];
            options.RemoveAt(fromIndex);
            options.Insert(target, item);
        }

        private void MoveLine(List<NovelDialogueLine> lines, int fromIndex, int toIndex)
        {
            if (lines == null || fromIndex < 0 || fromIndex >= lines.Count) return;
            int target = Mathf.Clamp(toIndex, 0, lines.Count - 1);
            if (fromIndex == target) return;
            NovelDialogueLine item = lines[fromIndex];
            lines.RemoveAt(fromIndex);
            lines.Insert(target, item);

            if (expandedLineIndices.Count > 0)
            {
                var remapped = new HashSet<int>();
                foreach (int oldIdx in expandedLineIndices)
                {
                    if (oldIdx < 0 || oldIdx > lines.Count) continue;
                    int mapped = oldIdx == fromIndex
                        ? target
                        : (fromIndex < target && oldIdx > fromIndex && oldIdx <= target ? oldIdx - 1
                        : (target < fromIndex && oldIdx >= target && oldIdx < fromIndex ? oldIdx + 1 : oldIdx));
                    remapped.Add(mapped);
                }
                expandedLineIndices.Clear();
                foreach (int idx in remapped) expandedLineIndices.Add(idx);
            }
        }
    }
}
