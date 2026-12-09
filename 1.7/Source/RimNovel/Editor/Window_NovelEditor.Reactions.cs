using UnityEngine;
using Verse;

namespace RimNovelFramework
{
    // Reactions tab: event-driven reactive dialogue rules, alignment conditions, and cooldowns.
    public partial class Window_NovelEditor
    {
        private const float UniformReactionListRowHeight = 38f;
        private const float UniformReactionListRowStride = 42f;
        private const float UniformReactionControlHeight = 28f;
        private const float ReactionTopRowHeight = 34f;
        private const float ReactionSelectorBlockHeight = 56f;
        private const float ReactionDropdownSlotHeight = 36f;
        private const float ReactionInlineRowHeight = 34f;
        private const float ReactionLineLabelHeight = 24f;
        private const float ReactionLineAreaHeight = 72f;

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
            if (NovelEditorTranslate.ButtonWithTip(
                new Rect(leftRect.x + 10f, leftRect.y + 10f, leftRect.width - 20f, UniformReactionControlHeight),
                "RimNovel.Editor.Reaction.NewRule",
                "RimNovel.Editor.Reaction.NewRule"))
            {
                GlobalNovelAuthoringStore.ReactionRules.Add(new NovelEventReactionRule
                {
                    ruleId = $"Reaction_{GlobalNovelAuthoringStore.ReactionRules.Count + 1}",
                    storyDefName = activeStoryDefName ?? string.Empty,
                    speakerName = "System",
                    lineText = NovelEditorTranslate.T("RimNovel.Editor.Reaction.DefaultLine")
                });
                selectedRuleIndex = GlobalNovelAuthoringStore.ReactionRules.Count - 1;
            }

            Rect listOut = new Rect(leftRect.x + 8f, leftRect.y + 46f, leftRect.width - 16f, leftRect.height - 54f);
            Rect listView = new Rect(0f, 0f, listOut.width - 18f, Mathf.Max(listOut.height, GlobalNovelAuthoringStore.ReactionRules.Count * UniformReactionListRowStride));
            Widgets.BeginScrollView(listOut, ref leftListScroll, listView);
            for (int i = 0; i < GlobalNovelAuthoringStore.ReactionRules.Count; i++)
            {
                NovelEventReactionRule r = GlobalNovelAuthoringStore.ReactionRules[i];
                Rect row = new Rect(0f, i * UniformReactionListRowStride, listView.width, UniformReactionListRowHeight);
                if (i == selectedRuleIndex) Widgets.DrawBoxSolid(row, new Color(0.18f, 0.30f, 0.42f, 0.85f));
                if (Widgets.ButtonText(row, $"{r.ruleId}\n[{r.triggerType}]", drawBackground: false)) selectedRuleIndex = i;
                NovelEditorTranslate.Tip(row, "RimNovel.Editor.Reaction.RuleItem", r.ruleId ?? string.Empty, r.triggerType.ToString(), r.storyDefName ?? string.Empty);
            }
            Widgets.EndScrollView();
        }

        private static float GetReactionConditionDetailHeight(NovelEventReactionRule rule)
        {
            if (rule == null) return 0f;
            return rule.conditionType switch
            {
                NovelReactionConditionType.AlignmentAbove or
                NovelReactionConditionType.AlignmentBelow or
                NovelReactionConditionType.AlignmentBetween => ReactionInlineRowHeight,
                NovelReactionConditionType.StoryDefEquals => ReactionSelectorBlockHeight,
                _ => 0f
            };
        }

        private static float MeasureReactionRuleInspectorHeight(NovelEventReactionRule rule)
        {
            if (rule == null) return 0f;
            float labeledFieldH = MeasureLabeledFieldHeight();
            float incidentFilterH = rule.triggerType == NovelReactionTriggerType.OnIncidentFired ? labeledFieldH : 0f;
            float condDetailH = GetReactionConditionDetailHeight(rule);

            return MeasureDynamicStackHeight(new[]
            {
                ReactionTopRowHeight,
                labeledFieldH,
                ReactionSelectorBlockHeight,
                ReactionDropdownSlotHeight,
                incidentFilterH,
                ReactionDropdownSlotHeight,
                condDetailH,
                ReactionInlineRowHeight,
                labeledFieldH,
                labeledFieldH,
                ReactionLineLabelHeight + ReactionLineAreaHeight
            }, spacing: 0f);
        }

        private void DrawReactionRuleInspectorPanel(Rect rightRect, NovelEventReactionRule rule)
        {
            Rect formOut = new Rect(rightRect.x + 14f, rightRect.y + 12f, rightRect.width - 28f, rightRect.height - 24f);
            Rect formView = new Rect(0f, 0f, formOut.width - 18f, Mathf.Max(formOut.height, MeasureReactionRuleInspectorHeight(rule)));
            Widgets.BeginScrollView(formOut, ref rightFormScroll, formView);

            var flow = new VerticalFlow(0f, formView.width, startY: 0f, defaultSpacing: 0f);

            if (!DrawReactionTopRow(ref flow, rule))
            {
                Widgets.EndScrollView();
                return;
            }

            flow.CurrentY = DrawLabeledField(0f, formView.width, flow.CurrentY, "RimNovel.Editor.Reaction.RuleId", "RimNovel.Editor.Reaction.RuleId", ref rule.ruleId);

            Rect ruleStorySlot = flow.Next(ReactionSelectorBlockHeight);
            float ruleStoryLblW = MeasureLocWidth("RimNovel.Editor.Reaction.Story", minWidth: 120f, maxWidth: formView.width, extraPadding: 8f);
            NovelEditorTranslate.LabelWithTip(new Rect(0f, ruleStorySlot.y, ruleStoryLblW, 20f), "RimNovel.Editor.Reaction.Story", "RimNovel.Editor.Reaction.Story");
            float ruleStoryMenuW = MeasureTextWidth((rule.storyDefName.NullOrEmpty() ? NovelEditorTranslate.T("RimNovel.Editor.Common.SelectStory") : rule.storyDefName) + " ▾", minWidth: 180f, maxWidth: 320f, extraPadding: 26f);
            Rect storyMenuRect = new Rect(0f, ruleStorySlot.y + 20f, ruleStoryMenuW, UniformReactionControlHeight);
            OpenStoryDefFloatMenu(storyMenuRect, rule.storyDefName, chosenStory => rule.storyDefName = chosenStory);
            NovelEditorTranslate.Tip(storyMenuRect, "RimNovel.Editor.Reaction.Story");

            DrawReactionTriggerAndCondition(ref flow, formView.width, rule);
            DrawReactionCooldownAndResponse(ref flow, formView.width, rule);

            Widgets.EndScrollView();
        }

        private bool DrawReactionTopRow(ref VerticalFlow flow, NovelEventReactionRule rule)
        {
            Rect topActionRow = flow.Next(ReactionTopRowHeight);
            float enabledChkW = MeasureLocWidth("RimNovel.Editor.Reaction.Enabled", minWidth: 140f, maxWidth: 220f, extraPadding: 28f);
            float delRuleW = MeasureLocWidth("RimNovel.Editor.Reaction.DeleteRule", minWidth: 120f, maxWidth: 200f, extraPadding: 22f);

            NovelEditorTranslate.CheckboxWithTip(new Rect(0f, topActionRow.y, enabledChkW, UniformFieldHeight), "RimNovel.Editor.Reaction.Enabled", "RimNovel.Editor.Reaction.Enabled", ref rule.enabled);

            if (NovelEditorTranslate.ButtonWithTip(new Rect(enabledChkW + 12f, topActionRow.y, delRuleW, UniformFieldHeight), "RimNovel.Editor.Reaction.DeleteRule", "RimNovel.Editor.Reaction.DeleteRule"))
            {
                GlobalNovelAuthoringStore.ReactionRules.RemoveAt(selectedRuleIndex);
                selectedRuleIndex = Mathf.Clamp(selectedRuleIndex, 0, Mathf.Max(0, GlobalNovelAuthoringStore.ReactionRules.Count - 1));
                return false;
            }

            return true;
        }

        private static void DrawReactionTriggerAndCondition(ref VerticalFlow flow, float formWidth, NovelEventReactionRule rule)
        {
            Rect trigSlot = flow.Next(ReactionDropdownSlotHeight);
            float trigBtnW = MeasureTextWidth(NovelEditorTranslate.T("RimNovel.Editor.Reaction.TriggerValue", rule.triggerType.ToString()) + " ▾", minWidth: 200f, maxWidth: 340f, extraPadding: 26f);
            Rect trigBtnRect = new Rect(0f, trigSlot.y, trigBtnW, UniformReactionControlHeight);
            OpenEnumFloatMenu(trigBtnRect, rule.triggerType, val => rule.triggerType = val, val => NovelEditorTranslate.T("RimNovel.Editor.Reaction.TriggerValue", val.ToString()));
            NovelEditorTranslate.Tip(trigBtnRect, "RimNovel.Editor.Reaction.Trigger");

            if (rule.triggerType == NovelReactionTriggerType.OnIncidentFired)
            {
                Rect incSlot = flow.Next(MeasureLabeledFieldHeight());
                string incPickDisplay = rule.incidentDefNameFilter.NullOrEmpty() ? NovelEditorTranslate.T("RimNovel.Editor.Common.SelectIncident") : rule.incidentDefNameFilter;
                const float gap = 6f;
                float incPickW = MeasureTextWidth(incPickDisplay + " ▾", minWidth: 150f, maxWidth: Mathf.Max(160f, (formWidth - gap) * 0.62f), extraPadding: 26f);
                Rect incFieldRect = new Rect(0f, incSlot.y + 20f, Mathf.Max(90f, formWidth - incPickW - gap), UniformFieldHeight);
                rule.incidentDefNameFilter = Widgets.TextField(incFieldRect, rule.incidentDefNameFilter ?? string.Empty);
                NovelEditorTranslate.Tip(incFieldRect, "RimNovel.Editor.Reaction.IncidentFilter");

                Rect incPickRect = new Rect(incFieldRect.xMax + gap, incSlot.y + 20f, incPickW, UniformFieldHeight);
                OpenIncidentDefFloatMenu(incPickRect, rule.incidentDefNameFilter, chosenInc => rule.incidentDefNameFilter = chosenInc);
                NovelEditorTranslate.Tip(incPickRect, "RimNovel.Editor.Common.SelectIncident");
            }

            Rect condSlot = flow.Next(ReactionDropdownSlotHeight);
            float condBtnW = MeasureTextWidth(NovelEditorTranslate.T("RimNovel.Editor.Reaction.ConditionValue", rule.conditionType.ToString()) + " ▾", minWidth: 210f, maxWidth: 360f, extraPadding: 26f);
            Rect condBtnRect = new Rect(0f, condSlot.y, condBtnW, UniformReactionControlHeight);
            OpenEnumFloatMenu(condBtnRect, rule.conditionType, val => rule.conditionType = val, val => NovelEditorTranslate.T("RimNovel.Editor.Reaction.ConditionValue", val.ToString()));
            NovelEditorTranslate.Tip(condBtnRect, "RimNovel.Editor.Reaction.Condition");

            if (rule.conditionType == NovelReactionConditionType.AlignmentAbove ||
                rule.conditionType == NovelReactionConditionType.AlignmentBelow ||
                rule.conditionType == NovelReactionConditionType.AlignmentBetween)
            {
                Rect thSlot = flow.Next(ReactionInlineRowHeight);
                float thALblW = MeasureLocWidth("RimNovel.Editor.Reaction.ThresholdA", minWidth: 110f, maxWidth: 200f, extraPadding: 8f);
                const float thFieldW = 80f;
                NovelEditorTranslate.LabelWithTip(new Rect(0f, thSlot.y, thALblW, 24f), "RimNovel.Editor.Reaction.ThresholdA", "RimNovel.Editor.Reaction.ThresholdA");
                Rect thARect = new Rect(thALblW + 6f, thSlot.y, thFieldW, 24f);
                float nextA = DrawClampedFloatField(thARect, rule.conditionThresholdA, "RimNovel.Editor.Reaction.ThresholdA", -100f, 100f);

                if (rule.conditionType == NovelReactionConditionType.AlignmentBetween)
                {
                    float thBX = thARect.xMax + 16f;
                    float thBLblW = MeasureLocWidth("RimNovel.Editor.Reaction.ThresholdB", minWidth: 110f, maxWidth: 200f, extraPadding: 8f);
                    NovelEditorTranslate.LabelWithTip(new Rect(thBX, thSlot.y, thBLblW, 24f), "RimNovel.Editor.Reaction.ThresholdB", "RimNovel.Editor.Reaction.ThresholdB");
                    float nextB = DrawClampedFloatField(new Rect(thBX + thBLblW + 6f, thSlot.y, thFieldW, 24f), rule.conditionThresholdB, "RimNovel.Editor.Reaction.ThresholdB", -100f, 100f);

                    // Keep range thresholds non-inverted when either bound is edited.
                    if (!Mathf.Approximately(nextA, rule.conditionThresholdA) && nextA > nextB)
                        nextB = nextA;
                    else if (!Mathf.Approximately(nextB, rule.conditionThresholdB) && nextB < nextA)
                        nextA = nextB;

                    rule.conditionThresholdB = nextB;
                }

                rule.conditionThresholdA = nextA;
            }
            else if (rule.conditionType == NovelReactionConditionType.StoryDefEquals)
            {
                Rect reqStorySlot = flow.Next(ReactionSelectorBlockHeight);
                float reqStoryLblW = MeasureLocWidth("RimNovel.Editor.Reaction.RequiredStory", minWidth: 140f, maxWidth: formWidth, extraPadding: 8f);
                NovelEditorTranslate.LabelWithTip(new Rect(0f, reqStorySlot.y, reqStoryLblW, 20f), "RimNovel.Editor.Reaction.RequiredStory", "RimNovel.Editor.Reaction.RequiredStory");
                float reqStoryMenuW = MeasureTextWidth((rule.requiredStoryDefName.NullOrEmpty() ? NovelEditorTranslate.T("RimNovel.Editor.Common.SelectStory") : rule.requiredStoryDefName) + " ▾", minWidth: 180f, maxWidth: 320f, extraPadding: 26f);
                Rect reqStoryMenuRect = new Rect(0f, reqStorySlot.y + 20f, reqStoryMenuW, UniformReactionControlHeight);
                OpenStoryDefFloatMenu(reqStoryMenuRect, rule.requiredStoryDefName, chosenStory => rule.requiredStoryDefName = chosenStory);
                NovelEditorTranslate.Tip(reqStoryMenuRect, "RimNovel.Editor.Reaction.RequiredStory");
            }
        }

        private static void DrawReactionCooldownAndResponse(ref VerticalFlow flow, float formWidth, NovelEventReactionRule rule)
        {
            Rect cdSlot = flow.Next(ReactionInlineRowHeight);
            float cdLblW = MeasureLocWidth("RimNovel.Editor.Reaction.CooldownDays", minWidth: 110f, maxWidth: 200f, extraPadding: 8f);
            NovelEditorTranslate.LabelWithTip(new Rect(0f, cdSlot.y, cdLblW, 24f), "RimNovel.Editor.Reaction.CooldownDays", "RimNovel.Editor.Reaction.CooldownDays");
            Rect cdFieldRect = new Rect(cdLblW + 6f, cdSlot.y, 70f, 24f);
            string cdStr = Widgets.TextField(cdFieldRect, rule.cooldownDays.ToString());
            NovelEditorTranslate.Tip(cdFieldRect, "RimNovel.Editor.Reaction.CooldownDays");
            if (int.TryParse(cdStr, out int parsedCd)) rule.cooldownDays = Mathf.Max(0, parsedCd);

            flow.CurrentY = DrawLabeledField(0f, formWidth, flow.CurrentY, "RimNovel.Editor.Reaction.Speaker", "RimNovel.Editor.Reaction.Speaker", ref rule.speakerName);
            flow.CurrentY = DrawLabeledField(0f, formWidth, flow.CurrentY, "RimNovel.Editor.Reaction.VoiceClip", "RimNovel.Editor.Reaction.VoiceClip", ref rule.voiceClipPath);

            NovelEditorTranslate.LabelWithTip(flow.Next(ReactionLineLabelHeight), "RimNovel.Editor.Reaction.Line", "RimNovel.Editor.Reaction.Line");

            Rect lineAreaRect = flow.Next(ReactionLineAreaHeight);
            rule.lineText = Widgets.TextArea(lineAreaRect, rule.lineText);
            NovelEditorTranslate.Tip(lineAreaRect, "RimNovel.Editor.Reaction.Line");
        }
    }
}
