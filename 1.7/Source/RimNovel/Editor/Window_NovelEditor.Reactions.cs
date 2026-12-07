using UnityEngine;
using Verse;

namespace RimNovelFramework
{
    // Reactions tab: event-driven reactive dialogue rules, alignment conditions, and cooldowns
    public partial class Window_NovelEditor
    {
        // --- Reactions Tab & Panels ---

        private void DrawReactionsTab(Rect rect)
        {
            Rect leftRect = new Rect(rect.x, rect.y, 280f, rect.height);
            Rect rightRect = new Rect(rect.x + 292f, rect.y, rect.width - 292f, rect.height);

            Widgets.DrawBoxSolidWithOutline(leftRect, new Color(0.09f, 0.11f, 0.14f, 0.9f), new Color(0.22f, 0.28f, 0.35f), 1);
            Widgets.DrawBoxSolidWithOutline(rightRect, new Color(0.09f, 0.11f, 0.14f, 0.9f), new Color(0.22f, 0.28f, 0.35f), 1);

            DrawReactionRuleListPanel(leftRect);

            if (GlobalNovelAuthoringStore.ReactionRules.Count == 0) return;

            selectedRuleIndex = Mathf.Clamp(selectedRuleIndex, 0, GlobalNovelAuthoringStore.ReactionRules.Count - 1);
            DrawReactionRuleInspectorPanel(rightRect, GlobalNovelAuthoringStore.ReactionRules[selectedRuleIndex]);
        }

        private void DrawReactionRuleListPanel(Rect leftRect)
        {
            if (NovelEditorTranslate.ButtonWithTip(new Rect(leftRect.x + 10f, leftRect.y + 10f, leftRect.width - 20f, 28f), "RimNovel.Editor_Reactions_NewRule", "RimNovel.Editor_Reactions_NewRule_Tip"))
            {
                GlobalNovelAuthoringStore.ReactionRules.Add(new NovelEventReactionRule
                {
                    ruleId = $"Reaction_{GlobalNovelAuthoringStore.ReactionRules.Count + 1}",
                    storyDefName = activeStoryDefName ?? string.Empty,
                    speakerName = "System",
                    lineText = NovelEditorTranslate.T("RimNovel.Editor_Reactions_DefaultLine")
                });
                selectedRuleIndex = GlobalNovelAuthoringStore.ReactionRules.Count - 1;
            }

            Rect listOut = new Rect(leftRect.x + 8f, leftRect.y + 46f, leftRect.width - 16f, leftRect.height - 54f);
            Rect listView = new Rect(0f, 0f, listOut.width - 18f, Mathf.Max(listOut.height, GlobalNovelAuthoringStore.ReactionRules.Count * 42f));
            Widgets.BeginScrollView(listOut, ref leftListScroll, listView);
            for (int i = 0; i < GlobalNovelAuthoringStore.ReactionRules.Count; i++)
            {
                NovelEventReactionRule r = GlobalNovelAuthoringStore.ReactionRules[i];
                Rect row = new Rect(0f, i * 42f, listView.width, 38f);
                if (i == selectedRuleIndex)
                    Widgets.DrawBoxSolid(row, new Color(0.18f, 0.30f, 0.42f, 0.85f));
                if (Widgets.ButtonText(row, $"{r.ruleId}\n[{r.triggerType}]", drawBackground: false))
                    selectedRuleIndex = i;
                NovelEditorTranslate.Tip(row, "RimNovel.Editor_Reactions_ListItem_Tip", r.ruleId ?? string.Empty, r.triggerType.ToString(), r.storyDefName ?? string.Empty);
            }
            Widgets.EndScrollView();
        }

        // Renders trigger, condition, cooldown, and speaker/line fields for the selected reaction rule
        private void DrawReactionRuleInspectorPanel(Rect rightRect, NovelEventReactionRule rule)
        {
            Rect formOut = new Rect(rightRect.x + 14f, rightRect.y + 12f, rightRect.width - 28f, rightRect.height - 24f);
            Rect formView = new Rect(0f, 0f, formOut.width - 18f, Mathf.Max(formOut.height, 560f));
            Widgets.BeginScrollView(formOut, ref rightFormScroll, formView);

            float y = 0f;
            float enabledChkW = MeasureLocWidth("RimNovel.Editor_Reactions_RuleEnabled", minWidth: 140f, maxWidth: 220f, extraPadding: 28f);
            float delRuleW = MeasureLocWidth("RimNovel.Editor_Reactions_DeleteRule", minWidth: 120f, maxWidth: 200f, extraPadding: 22f);

            NovelEditorTranslate.CheckboxWithTip(new Rect(0f, y, enabledChkW, 26f), "RimNovel.Editor_Reactions_RuleEnabled", "RimNovel.Editor_Reactions_RuleEnabled_Tip", ref rule.enabled);

            if (NovelEditorTranslate.ButtonWithTip(new Rect(enabledChkW + 12f, y, delRuleW, 26f), "RimNovel.Editor_Reactions_DeleteRule", "RimNovel.Editor_Reactions_DeleteRule_Tip"))
            {
                GlobalNovelAuthoringStore.ReactionRules.RemoveAt(selectedRuleIndex);
                selectedRuleIndex = Mathf.Clamp(selectedRuleIndex, 0, Mathf.Max(0, GlobalNovelAuthoringStore.ReactionRules.Count - 1));
                Widgets.EndScrollView();
                return;
            }
            y += 34f;

            y = DrawLabeledField(0f, formView.width, y, "RimNovel.Editor_Reactions_RuleId", "RimNovel.Editor_Reactions_RuleId_Tip", ref rule.ruleId);

            float ruleStoryLblW = MeasureLocWidth("RimNovel.Editor_Reactions_StoryDef", minWidth: 120f, maxWidth: formView.width, extraPadding: 8f);
            NovelEditorTranslate.LabelWithTip(new Rect(0f, y, ruleStoryLblW, 20f), "RimNovel.Editor_Reactions_StoryDef", "RimNovel.Editor_Reactions_StoryDef_Tip");
            float ruleStoryMenuW = MeasureTextWidth((rule.storyDefName.NullOrEmpty() ? NovelEditorTranslate.T("RimNovel.Editor_Common_SelectStoryDef") : rule.storyDefName) + " ▾", minWidth: 180f, maxWidth: 320f, extraPadding: 26f);
            Rect storyMenuRect = new Rect(0f, y + 20f, ruleStoryMenuW, 28f);
            OpenStoryDefFloatMenu(storyMenuRect, rule.storyDefName, chosenStory => rule.storyDefName = chosenStory);
            NovelEditorTranslate.Tip(storyMenuRect, "RimNovel.Editor_Reactions_StoryDef_Tip");
            y += 56f;

            float trigBtnW = MeasureTextWidth(NovelEditorTranslate.T("RimNovel.Editor_Reactions_TriggerValue", rule.triggerType.ToString()) + " ▾", minWidth: 200f, maxWidth: 340f, extraPadding: 26f);
            Rect trigBtnRect = new Rect(0f, y, trigBtnW, 28f);
            OpenEnumFloatMenu<NovelReactionTriggerType>(trigBtnRect, rule.triggerType, val => rule.triggerType = val, val => NovelEditorTranslate.T("RimNovel.Editor_Reactions_TriggerValue", val.ToString()));
            NovelEditorTranslate.Tip(trigBtnRect, "RimNovel.Editor_Reactions_Trigger_Tip");
            y += 36f;

            if (rule.triggerType == NovelReactionTriggerType.OnIncidentFired)
            {
                string incPickDisplay = rule.incidentDefNameFilter.NullOrEmpty()
                    ? NovelEditorTranslate.T("RimNovel.Editor_Common_SelectIncidentDef")
                    : rule.incidentDefNameFilter;
                const float gap = 6f;
                float maxIncPickW = Mathf.Max(160f, (formView.width - gap) * 0.62f);
                float incPickW = MeasureTextWidth(incPickDisplay + " ▾", minWidth: 150f, maxWidth: maxIncPickW, extraPadding: 26f);
                float incW = Mathf.Max(90f, formView.width - incPickW - gap);
                Rect incFieldRect = new Rect(0f, y + 20f, incW, 26f);
                rule.incidentDefNameFilter = Widgets.TextField(incFieldRect, rule.incidentDefNameFilter ?? string.Empty);
                NovelEditorTranslate.Tip(incFieldRect, "RimNovel.Editor_Reactions_IncidentFilter_Tip");

                Rect incPickRect = new Rect(incFieldRect.xMax + gap, y + 20f, incPickW, 26f);
                OpenIncidentDefFloatMenu(incPickRect, rule.incidentDefNameFilter, chosenInc => rule.incidentDefNameFilter = chosenInc);
                NovelEditorTranslate.Tip(incPickRect, "RimNovel.Editor_Common_IncidentPicker_Tip");
                y += 54f;
            }

            float condBtnW = MeasureTextWidth(NovelEditorTranslate.T("RimNovel.Editor_Reactions_ConditionValue", rule.conditionType.ToString()) + " ▾", minWidth: 210f, maxWidth: 360f, extraPadding: 26f);
            Rect condBtnRect = new Rect(0f, y, condBtnW, 28f);
            OpenEnumFloatMenu<NovelReactionConditionType>(condBtnRect, rule.conditionType, val => rule.conditionType = val, val => NovelEditorTranslate.T("RimNovel.Editor_Reactions_ConditionValue", val.ToString()));
            NovelEditorTranslate.Tip(condBtnRect, "RimNovel.Editor_Reactions_Condition_Tip");
            y += 36f;

            // Condition-specific parameters: alignment thresholds or required StoryDef
            if (rule.conditionType == NovelReactionConditionType.AlignmentAbove ||
                rule.conditionType == NovelReactionConditionType.AlignmentBelow ||
                rule.conditionType == NovelReactionConditionType.AlignmentBetween)
            {
                float thALblW = MeasureLocWidth("RimNovel.Editor_Reactions_ThresholdA", minWidth: 110f, maxWidth: 200f, extraPadding: 8f);
                const float thFieldW = 80f;
                NovelEditorTranslate.LabelWithTip(new Rect(0f, y, thALblW, 24f), "RimNovel.Editor_Reactions_ThresholdA", "RimNovel.Editor_Reactions_ThresholdA_Tip");
                Rect thARect = new Rect(thALblW + 6f, y, thFieldW, 24f);
                rule.conditionThresholdA = DrawFloatField(thARect, rule.conditionThresholdA, "RimNovel.Editor_Reactions_ThresholdA_Tip");

                if (rule.conditionType == NovelReactionConditionType.AlignmentBetween)
                {
                    float thBX = thARect.xMax + 16f;
                    float thBLblW = MeasureLocWidth("RimNovel.Editor_Reactions_ThresholdB", minWidth: 110f, maxWidth: 200f, extraPadding: 8f);
                    NovelEditorTranslate.LabelWithTip(new Rect(thBX, y, thBLblW, 24f), "RimNovel.Editor_Reactions_ThresholdB", "RimNovel.Editor_Reactions_ThresholdB_Tip");
                    rule.conditionThresholdB = DrawFloatField(new Rect(thBX + thBLblW + 6f, y, thFieldW, 24f), rule.conditionThresholdB, "RimNovel.Editor_Reactions_ThresholdB_Tip");
                }
                y += 34f;
            }
            else if (rule.conditionType == NovelReactionConditionType.StoryDefEquals)
            {
                float reqStoryLblW = MeasureLocWidth("RimNovel.Editor_Reactions_RequiredStoryDef", minWidth: 140f, maxWidth: formView.width, extraPadding: 8f);
                NovelEditorTranslate.LabelWithTip(new Rect(0f, y, reqStoryLblW, 20f), "RimNovel.Editor_Reactions_RequiredStoryDef", "RimNovel.Editor_Reactions_RequiredStoryDef_Tip");
                float reqStoryMenuW = MeasureTextWidth((rule.requiredStoryDefName.NullOrEmpty() ? NovelEditorTranslate.T("RimNovel.Editor_Common_SelectStoryDef") : rule.requiredStoryDefName) + " ▾", minWidth: 180f, maxWidth: 320f, extraPadding: 26f);
                Rect reqStoryMenuRect = new Rect(0f, y + 20f, reqStoryMenuW, 28f);
                OpenStoryDefFloatMenu(reqStoryMenuRect, rule.requiredStoryDefName, chosenStory => rule.requiredStoryDefName = chosenStory);
                NovelEditorTranslate.Tip(reqStoryMenuRect, "RimNovel.Editor_Reactions_RequiredStoryDef_Tip");
                y += 56f;
            }

            float cdLblW = MeasureLocWidth("RimNovel.Editor_Reactions_CooldownDays", minWidth: 110f, maxWidth: 200f, extraPadding: 8f);
            NovelEditorTranslate.LabelWithTip(new Rect(0f, y, cdLblW, 24f), "RimNovel.Editor_Reactions_CooldownDays", "RimNovel.Editor_Reactions_CooldownDays_Tip");
            Rect cdFieldRect = new Rect(cdLblW + 6f, y, 70f, 24f);
            string cdStr = Widgets.TextField(cdFieldRect, rule.cooldownDays.ToString());
            NovelEditorTranslate.Tip(cdFieldRect, "RimNovel.Editor_Reactions_CooldownDays_Tip");
            if (int.TryParse(cdStr, out int parsedCd)) rule.cooldownDays = Mathf.Max(0, parsedCd);
            y += 34f;

            y = DrawLabeledField(0f, formView.width, y, "RimNovel.Editor_Reactions_SpeakerName", "RimNovel.Editor_Reactions_SpeakerName_Tip", ref rule.speakerName);
            y = DrawLabeledField(0f, formView.width, y, "RimNovel.Editor_Reactions_VoiceClip", "RimNovel.Editor_Reactions_VoiceClip_Tip", ref rule.voiceClipPath);

            float lineLblW = MeasureLocWidth("RimNovel.Editor_Reactions_ReactionLine", minWidth: 120f, maxWidth: formView.width, extraPadding: 8f);
            NovelEditorTranslate.LabelWithTip(new Rect(0f, y, lineLblW, 22f), "RimNovel.Editor_Reactions_ReactionLine", "RimNovel.Editor_Reactions_ReactionLine_Tip");
            y += 24f;

            Rect lineAreaRect = new Rect(0f, y, formView.width, 72f);
            rule.lineText = Widgets.TextArea(lineAreaRect, rule.lineText);
            NovelEditorTranslate.Tip(lineAreaRect, "RimNovel.Editor_Reactions_ReactionLine_Tip");

            Widgets.EndScrollView();
        }
    }
}
