using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimNovelFramework
{
    // Reactions tab: event-driven reactive dialogue rules, alignment conditions, and cooldowns.
    public partial class Window_NovelEditor
    {
        private const float ReactionListRowHeight = 38f;
        private const float ReactionListRowStride = 42f;
        private const float ReactionSelectorBlockHeight = 56f;
        private const float ReactionDropdownSlotHeight = 36f;
        private const float ReactionLineLabelHeight = 24f;
        private const float ReactionLineAreaHeight = 72f;

        private void DrawReactionsTab(Rect rect)
        {
            Rect leftRect = new Rect(rect.x, rect.y, 280f, rect.height);
            Rect rightRect = new Rect(rect.x + 292f, rect.y, rect.width - 292f, rect.height);

            Widgets.DrawBoxSolidWithOutline(leftRect, PanelBgColor, PanelBorderColor, 1);
            Widgets.DrawBoxSolidWithOutline(rightRect, PanelBgColor, PanelBorderColor, 1);

            DrawReactionRuleListPanel(leftRect);

            List<NovelEventReactionRule> rules = GlobalNovelAuthoringStore.ReactionRules;
            if (rules.Count == 0) return;
            selectedRuleIndex = Mathf.Clamp(selectedRuleIndex, 0, rules.Count - 1);
            DrawReactionRuleInspectorPanel(rightRect, rules[selectedRuleIndex]);
        }

        private void DrawReactionRuleListPanel(Rect leftRect)
        {
            List<NovelEventReactionRule> rules = GlobalNovelAuthoringStore.ReactionRules;
            float btnW = Mathf.Max(0f, leftRect.width - 20f);
            if (AutoSizedWidgets.LocButton(new Vector2(leftRect.x + 10f, leftRect.y + 10f), "RimNovel.Editor.Reaction.NewRule", out _, height: UniformControlHeight, tipLocKey: "RimNovel.Editor.Reaction.NewRule", maxWidth: btnW))
            {
                rules.Add(new NovelEventReactionRule
                {
                    ruleId = $"Reaction_{rules.Count + 1}",
                    storyDefName = activeStoryDefName ?? string.Empty,
                    speakerName = "System",
                    lineText = "RimNovel.Editor.Reaction.DefaultLine".Translate()
                });
                selectedRuleIndex = rules.Count - 1;
            }

            Rect listOut = new Rect(leftRect.x + 8f, leftRect.y + 46f, leftRect.width - 16f, leftRect.height - 54f);
            Rect listView = new Rect(0f, 0f, listOut.width - 18f, Mathf.Max(listOut.height, rules.Count * ReactionListRowStride));
            Widgets.BeginScrollView(listOut, ref leftListScroll, listView);
            for (int i = 0; i < rules.Count; i++)
            {
                NovelEventReactionRule item = rules[i];
                Rect row = new Rect(0f, i * ReactionListRowStride, listView.width, ReactionListRowHeight);
                if (i == selectedRuleIndex) Widgets.DrawBoxSolid(row, SelectedListItemBgColor);
                if (Widgets.ButtonText(row, $"{item.ruleId}\n[{item.triggerType}]", drawBackground: false))
                    selectedRuleIndex = i;
                string ruleTip = "RimNovel.Editor.Reaction.RuleItem.Tip".Translate(item.ruleId ?? string.Empty, item.triggerType.ToString(), item.storyDefName ?? string.Empty);
                if (!ruleTip.NullOrEmpty()) TooltipHandler.TipRegion(row, ruleTip);
            }
            Widgets.EndScrollView();
        }

        private static float MeasureReactionRuleInspectorHeight(NovelEventReactionRule rule)
        {
            if (rule == null) return 0f;
            float labeledH = MeasureLabeledFieldHeight();
            float condDetailH = rule.conditionType switch
            {
                NovelReactionConditionType.AlignmentAbove or NovelReactionConditionType.AlignmentBelow or NovelReactionConditionType.AlignmentBetween => UniformRowStride,
                NovelReactionConditionType.StoryDefEquals => ReactionSelectorBlockHeight,
                _ => 0f
            };

            return UniformRowStride * 2f
                + labeledH * 3f
                + ReactionSelectorBlockHeight
                + ReactionDropdownSlotHeight * 2f
                + (rule.triggerType == NovelReactionTriggerType.OnIncidentFired ? labeledH : 0f)
                + condDetailH
                + ReactionLineLabelHeight
                + ReactionLineAreaHeight;
        }

        private static void DrawStorySelectorBlock(ref VerticalFlow flow, string labelKey, string currentDefName, Action<string> onSelect)
        {
            Rect slot = flow.Next(ReactionSelectorBlockHeight);
            AutoSizedWidgets.LocLabel(new Vector2(0f, slot.y), labelKey, height: 20f, tipLocKey: labelKey, isInlineLabel: true);

            List<string> allStoryDefs = GlobalNovelAuthoringStore.GetAllStoryDefNames();
            AutoSizedWidgets.LocDropdownButton(
                new Vector2(0f, slot.y + 20f),
                currentDefName.NullOrEmpty() ? "RimNovel.Editor.Common.SelectStory" : currentDefName,
                allStoryDefs.Count > 0
                    ? allStoryDefs.Select(d => new FloatMenuOption(d, () => onSelect?.Invoke(d)))
                    : new[] { new FloatMenuOption("RimNovel.Editor.Common.None".Translate(), null) },
                height: UniformControlHeight,
                tipLocKey: labelKey);
        }

        private static void DrawEnumDropdown<TEnum>(ref VerticalFlow flow, string valueKey, string tipKey, TEnum currentValue, Action<TEnum> onSelect) where TEnum : struct, Enum
        {
            Rect slot = flow.Next(ReactionDropdownSlotHeight);
            AutoSizedWidgets.LocDropdownButton(
                new Vector2(0f, slot.y),
                valueKey,
                Enum.GetValues<TEnum>().Select(val => new FloatMenuOption(valueKey.Translate(val.ToString()), () => onSelect(val))),
                height: UniformControlHeight,
                tipLocKey: tipKey,
                args: [currentValue.ToString()]);
        }

        private void DrawReactionRuleInspectorPanel(Rect rightRect, NovelEventReactionRule rule)
        {
            Rect formOut = new Rect(rightRect.x + 14f, rightRect.y + 12f, rightRect.width - 28f, rightRect.height - 24f);
            Rect formView = new Rect(0f, 0f, formOut.width - 18f, Mathf.Max(formOut.height, MeasureReactionRuleInspectorHeight(rule)));
            Widgets.BeginScrollView(formOut, ref rightFormScroll, formView);

            var flow = new VerticalFlow(0f, formView.width, startY: 0f, defaultSpacing: 0f);
            Rect topRow = flow.Next(UniformRowStride);
            Rect enabledChk = AutoSizedWidgets.LocCheckbox(new Vector2(0f, topRow.y), "RimNovel.Editor.Reaction.Enabled", ref rule.enabled, height: UniformFieldHeight, tipLocKey: "RimNovel.Editor.Reaction.Enabled");

            if (AutoSizedWidgets.LocButton(new Vector2(enabledChk.xMax + 12f, topRow.y), "RimNovel.Editor.Reaction.DeleteRule", out _, height: UniformFieldHeight, tipLocKey: "RimNovel.Editor.Reaction.DeleteRule"))
            {
                GlobalNovelAuthoringStore.ReactionRules.RemoveAt(selectedRuleIndex);
                selectedRuleIndex = Mathf.Clamp(selectedRuleIndex, 0, Math.Max(0, GlobalNovelAuthoringStore.ReactionRules.Count - 1));
                Widgets.EndScrollView();
                return;
            }

            flow.CurrentY = DrawLabeledField(0f, formView.width, flow.CurrentY, "RimNovel.Editor.Reaction.RuleId", "RimNovel.Editor.Reaction.RuleId", ref rule.ruleId);
            DrawStorySelectorBlock(ref flow, "RimNovel.Editor.Reaction.Story", rule.storyDefName, d => rule.storyDefName = d);
            DrawReactionTriggerAndCondition(ref flow, rule);
            DrawReactionCooldownAndResponse(ref flow, rule);

            Widgets.EndScrollView();
        }

        private static void DrawReactionTriggerAndCondition(ref VerticalFlow flow, NovelEventReactionRule rule)
        {
            DrawEnumDropdown(ref flow, "RimNovel.Editor.Reaction.TriggerValue", "RimNovel.Editor.Reaction.Trigger", rule.triggerType, val => rule.triggerType = val);

            if (rule.triggerType == NovelReactionTriggerType.OnIncidentFired)
            {
                Rect incSlot = flow.Next(MeasureLabeledFieldHeight());
                float incFieldY = incSlot.y + 20f;
                List<FloatMenuOption> incOptions = new List<FloatMenuOption> { new FloatMenuOption("RimNovel.Editor.Common.None".Translate(), () => rule.incidentDefNameFilter = string.Empty) }
                    .Concat(DefDatabase<IncidentDef>.AllDefsListForReading
                        .Where(d => d != null && !d.defName.NullOrEmpty())
                        .OrderBy(d => d.defName)
                        .Select(d => new FloatMenuOption(d.label.NullOrEmpty() ? d.defName : $"{d.defName} ({d.label})", () => rule.incidentDefNameFilter = d.defName)))
                    .ToList();

                Rect incPickRect = AutoSizedWidgets.LocDropdownButtonRight(
                    flow.Width, incFieldY,
                    rule.incidentDefNameFilter.NullOrEmpty() ? "RimNovel.Editor.Common.SelectIncident" : rule.incidentDefNameFilter,
                    incOptions, height: UniformFieldHeight, tipLocKey: "RimNovel.Editor.Common.SelectIncident");

                AutoSizedWidgets.LocLabel(new Vector2(0f, incSlot.y), "RimNovel.Editor.Reaction.IncidentFilter", height: 20f, tipLocKey: "RimNovel.Editor.Reaction.IncidentFilter", maxWidth: flow.Width);
                Rect incFieldRect = new Rect(0f, incFieldY, Mathf.Max(0f, incPickRect.x - 6f), UniformFieldHeight);
                rule.incidentDefNameFilter = Widgets.TextField(incFieldRect, rule.incidentDefNameFilter ?? string.Empty);
                TooltipHandler.TipRegion(incFieldRect, "RimNovel.Editor.Reaction.IncidentFilter".Translate());
            }

            DrawEnumDropdown(ref flow, "RimNovel.Editor.Reaction.ConditionValue", "RimNovel.Editor.Reaction.Condition", rule.conditionType, val => rule.conditionType = val);

            if (rule.conditionType is NovelReactionConditionType.AlignmentAbove or NovelReactionConditionType.AlignmentBelow or NovelReactionConditionType.AlignmentBetween)
            {
                Rect thSlot = flow.Next(UniformRowStride);
                const float thFieldW = 80f;
                Rect thALbl = AutoSizedWidgets.LocLabel(new Vector2(0f, thSlot.y), "RimNovel.Editor.Reaction.ThresholdA", height: 24f, tipLocKey: "RimNovel.Editor.Reaction.ThresholdA", isInlineLabel: true);
                Rect thARect = new Rect(thALbl.xMax + 4f, thSlot.y, thFieldW, 24f);
                float nextA = DrawClampedFloatField(thARect, rule.conditionThresholdA, "RimNovel.Editor.Reaction.ThresholdA", -100f, 100f);

                if (rule.conditionType == NovelReactionConditionType.AlignmentBetween)
                {
                    Rect thBLbl = AutoSizedWidgets.LocLabel(new Vector2(thARect.xMax + 16f, thSlot.y), "RimNovel.Editor.Reaction.ThresholdB", height: 24f, tipLocKey: "RimNovel.Editor.Reaction.ThresholdB", isInlineLabel: true);
                    float updatedB = DrawClampedFloatField(new Rect(thBLbl.xMax + 4f, thSlot.y, thFieldW, 24f), rule.conditionThresholdB, "RimNovel.Editor.Reaction.ThresholdB", -100f, 100f);

                    if (!Mathf.Approximately(nextA, rule.conditionThresholdA) && nextA > updatedB) updatedB = nextA;
                    else if (!Mathf.Approximately(updatedB, rule.conditionThresholdB) && updatedB < nextA) nextA = updatedB;

                    rule.conditionThresholdB = updatedB;
                }

                rule.conditionThresholdA = nextA;
            }
            else if (rule.conditionType == NovelReactionConditionType.StoryDefEquals)
            {
                DrawStorySelectorBlock(ref flow, "RimNovel.Editor.Reaction.RequiredStory", rule.requiredStoryDefName, d => rule.requiredStoryDefName = d);
            }
        }

        private static void DrawReactionCooldownAndResponse(ref VerticalFlow flow, NovelEventReactionRule rule)
        {
            Rect cdSlot = flow.Next(UniformRowStride);
            Rect cdLbl = AutoSizedWidgets.LocLabel(new Vector2(0f, cdSlot.y), "RimNovel.Editor.Reaction.CooldownDays", height: 24f, tipLocKey: "RimNovel.Editor.Reaction.CooldownDays", isInlineLabel: true);
            Rect cdFieldRect = new Rect(cdLbl.xMax + 4f, cdSlot.y, 70f, 24f);
            if (int.TryParse(Widgets.TextField(cdFieldRect, rule.cooldownDays.ToString()), out int parsedCd))
                rule.cooldownDays = Mathf.Max(0, parsedCd);
            TooltipHandler.TipRegion(cdFieldRect, "RimNovel.Editor.Reaction.CooldownDays".Translate());

            flow.CurrentY = DrawLabeledField(0f, flow.Width, flow.CurrentY, "RimNovel.Editor.Reaction.Speaker", "RimNovel.Editor.Reaction.Speaker", ref rule.speakerName);
            flow.CurrentY = DrawLabeledField(0f, flow.Width, flow.CurrentY, "RimNovel.Editor.Reaction.VoiceClip", "RimNovel.Editor.Reaction.VoiceClip", ref rule.voiceClipPath);

            Rect lineLabelSlot = flow.Next(ReactionLineLabelHeight);
            AutoSizedWidgets.LocLabel(new Vector2(lineLabelSlot.x, lineLabelSlot.y), "RimNovel.Editor.Reaction.Line", height: lineLabelSlot.height, tipLocKey: "RimNovel.Editor.Reaction.Line", maxWidth: lineLabelSlot.width);

            Rect lineAreaRect = flow.Next(ReactionLineAreaHeight);
            rule.lineText = Widgets.TextArea(lineAreaRect, rule.lineText);
            TooltipHandler.TipRegion(lineAreaRect, "RimNovel.Editor.Reaction.Line".Translate());
        }
    }
}
