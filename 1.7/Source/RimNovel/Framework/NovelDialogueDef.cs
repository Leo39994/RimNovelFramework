using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimNovelFramework
{
    public enum NovelNodeKind { SubNode, RootHub, CasualEntryNode, QuestEntryNode }
    public enum QuestEntryNodePrerequisiteLogic { And, Or }

    // --- Dialogue Definition, Line & Option ---

    public class NovelDialogueDef : Def
    {
        public string storyDefName;
        public NovelNode nodeKind = new SubNode();
        public List<NovelDialogueLine> lines = new List<NovelDialogueLine>();
        public List<NovelDialogueOption> options = new List<NovelDialogueOption>();

        public List<NovelDialogueLine> GetMatchingLines(float alignment, AlignmentTier tier)
        {
            if (lines == null) return new List<NovelDialogueLine>();
            return lines.Where(l =>
            {
                if (l == null) return false;
                if (l.condition == null) return true;
                return l.condition.Matches(alignment, tier);
            }).ToList();
        }

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string err in base.ConfigErrors())
                yield return err;

            if (storyDefName.NullOrEmpty())
                yield return $"[RimNovelFramework] NovelDialogueDef '{defName}' is missing required <storyDefName>.";
            else if (DefDatabase<NovelStoryDef>.GetNamedSilentFail(storyDefName) == null)
                yield return $"[RimNovelFramework] NovelDialogueDef '{defName}' references missing NovelStoryDef '{storyDefName}'.";

            foreach (string err in ValidateNodeKind())
                yield return err;

            foreach (string err in ValidateLines())
                yield return err;

            foreach (string err in ValidateOptions())
                yield return err;
        }

        private IEnumerable<string> ValidateNodeKind()
        {
            if (nodeKind == null)
            {
                yield return $"[RimNovelFramework] NovelDialogueDef '{defName}' has null <nodeKind>.";
                yield break;
            }

            if (nodeKind is CasualEntryNode casualNode)
            {
                if (string.IsNullOrWhiteSpace(casualNode.topicCategory))
                    yield return $"[RimNovelFramework] NovelDialogueDef '{defName}' has CasualEntryNode kind but topicCategory is empty.";
                if (casualNode.alignmentRange.min > casualNode.alignmentRange.max)
                    yield return $"[RimNovelFramework] CasualEntryNode '{defName}' has invalid alignmentRange ({casualNode.alignmentRange}).";
            }
            else if (nodeKind is QuestEntryNode questNode)
            {
                if (questNode.alignmentRange.min > questNode.alignmentRange.max)
                    yield return $"[RimNovelFramework] QuestEntryNode '{defName}' has invalid alignmentRange ({questNode.alignmentRange}).";
                if (questNode.conditionMinDaysSinceStart < 0f)
                    yield return $"[RimNovelFramework] QuestEntryNode '{defName}' has negative conditionMinDaysSinceStart ({questNode.conditionMinDaysSinceStart}).";
                if (questNode.conditionMinDaysSincePreQuestsEnd < 0f)
                    yield return $"[RimNovelFramework] QuestEntryNode '{defName}' has negative conditionMinDaysSincePreQuestsEnd ({questNode.conditionMinDaysSincePreQuestsEnd}).";
                if (questNode.daysUntilGrantAgainOnFailure.min > questNode.daysUntilGrantAgainOnFailure.max)
                    yield return $"[RimNovelFramework] QuestEntryNode '{defName}' has invalid daysUntilGrantAgainOnFailure ({questNode.daysUntilGrantAgainOnFailure}).";
                if (questNode.daysUntilGrantAgainOnSuccess.min > questNode.daysUntilGrantAgainOnSuccess.max)
                    yield return $"[RimNovelFramework] QuestEntryNode '{defName}' has invalid daysUntilGrantAgainOnSuccess ({questNode.daysUntilGrantAgainOnSuccess}).";
            }
        }

        private IEnumerable<string> ValidateLines()
        {
            if (lines == null) yield break;
            for (int i = 0; i < lines.Count; i++)
            {
                if (lines[i] == null) continue;
                if (lines[i].portraitShakeIntensity < 0f)
                    yield return $"[RimNovelFramework] '{defName}' line[{i}] has negative portraitShakeIntensity ({lines[i].portraitShakeIntensity}).";
                if (lines[i].portraitShakeDuration < 0f)
                    yield return $"[RimNovelFramework] '{defName}' line[{i}] has negative portraitShakeDuration ({lines[i].portraitShakeDuration}).";
                if (lines[i].condition is LineAlignmentRange rangeCond && rangeCond.range.min > rangeCond.range.max)
                    yield return $"[RimNovelFramework] '{defName}' line[{i}] has invalid range ({rangeCond.range}).";
            }
        }

        private IEnumerable<string> ValidateOptions()
        {
            if (options == null) yield break;
            for (int i = 0; i < options.Count; i++)
            {
                if (options[i] == null) continue;
                if (options[i].alignmentRange.min > options[i].alignmentRange.max)
                    yield return $"[RimNovelFramework] '{defName}' option[{i}] has invalid alignmentRange ({options[i].alignmentRange}).";
                if (!options[i].incidentDefName.NullOrEmpty() && DefDatabase<IncidentDef>.GetNamedSilentFail(options[i].incidentDefName) == null)
                    yield return $"[RimNovelFramework] '{defName}' option[{i}] references missing incidentDefName '{options[i].incidentDefName}'.";
                if (!options[i].questScriptDefName.NullOrEmpty() && DefDatabase<QuestScriptDef>.GetNamedSilentFail(options[i].questScriptDefName) == null)
                    yield return $"[RimNovelFramework] '{defName}' option[{i}] references missing questScriptDefName '{options[i].questScriptDefName}'.";

                if (options[i].action is GoToNodeAction goToAction)
                {
                    if (goToAction.nextDialogueDefName.NullOrEmpty())
                        yield return $"[RimNovelFramework] '{defName}' option[{i}] uses GoToNodeAction with empty nextDialogueDefName.";
                    else if (DefDatabase<NovelDialogueDef>.GetNamedSilentFail(goToAction.nextDialogueDefName) == null)
                        yield return $"[RimNovelFramework] '{defName}' option[{i}] references missing nextDialogueDefName '{goToAction.nextDialogueDefName}'.";
                }
                else if (options[i].action is StartTopicAction startTopicAction && string.IsNullOrWhiteSpace(startTopicAction.topicCategory))
                {
                    yield return $"[RimNovelFramework] '{defName}' option[{i}] uses StartTopicAction with empty topicCategory.";
                }
            }
        }
    }

    public class NovelDialogueLine : IExposable
    {
        public string textKey = string.Empty;
        public string fixedName;
        public bool overrideFixedName;
        public bool hidePortrait;
        public bool overridePortraitPath;
        public string portraitPath;
        public string lowAlignmentPortraitPath;
        public string highAlignmentPortraitPath;
        public float portraitShakeIntensity;
        public float portraitShakeDuration = 0.35f;
        public string voiceClipPath;
        public NovelLineCondition condition;

        [Unsaved] private Texture2D cachedDefaultPortrait;
        [Unsaved] private Texture2D cachedLowAlignmentPortrait;
        [Unsaved] private Texture2D cachedHighAlignmentPortrait;

        public Texture2D GetPortrait(AlignmentTier tier)
        {
            if (tier == AlignmentTier.Low && !lowAlignmentPortraitPath.NullOrEmpty())
            {
                cachedLowAlignmentPortrait ??= ContentFinder<Texture2D>.Get(lowAlignmentPortraitPath, false);
                if (cachedLowAlignmentPortrait != null) return cachedLowAlignmentPortrait;
            }
            else if (tier == AlignmentTier.High && !highAlignmentPortraitPath.NullOrEmpty())
            {
                cachedHighAlignmentPortrait ??= ContentFinder<Texture2D>.Get(highAlignmentPortraitPath, false);
                if (cachedHighAlignmentPortrait != null) return cachedHighAlignmentPortrait;
            }

            if (cachedDefaultPortrait == null && !portraitPath.NullOrEmpty())
                cachedDefaultPortrait = ContentFinder<Texture2D>.Get(portraitPath, false);

            return cachedDefaultPortrait;
        }

        public void ExposeData()
        {
            Scribe_Values.Look(ref textKey, "textKey", string.Empty);
            Scribe_Values.Look(ref fixedName, "fixedName");
            Scribe_Values.Look(ref overrideFixedName, "overrideFixedName", false);
            Scribe_Values.Look(ref hidePortrait, "hidePortrait", false);
            Scribe_Values.Look(ref portraitPath, "portraitPath");
            Scribe_Values.Look(ref lowAlignmentPortraitPath, "lowAlignmentPortraitPath");
            Scribe_Values.Look(ref highAlignmentPortraitPath, "highAlignmentPortraitPath");
            Scribe_Values.Look(ref overridePortraitPath, "overridePortraitPath", false);
            Scribe_Values.Look(ref portraitShakeIntensity, "portraitShakeIntensity");
            Scribe_Values.Look(ref portraitShakeDuration, "portraitShakeDuration", 0.35f);
            Scribe_Values.Look(ref voiceClipPath, "voiceClipPath");
            Scribe_Deep.Look(ref condition, "condition");
        }
    }

    public class NovelDialogueOption : IExposable
    {
        public string textKey;
        public float alignmentChange;
        public FloatRange alignmentRange = new FloatRange(-100f, 100f);
        public string requiredDialogueFlag;
        public string forbiddenDialogueFlag;
        public string setDialogueFlag;
        public string clearDialogueFlag;
        public string iconPath;
        public string incidentDefName;
        public string questScriptDefName;
        public NovelOptionAction action;
        public bool consumeCasualCooldown;

        [Unsaved] private bool iconResolved;
        [Unsaved] private Texture2D cachedIcon;

        public Texture2D GetIcon()
        {
            if (!iconResolved)
            {
                iconResolved = true;
                if (!iconPath.NullOrEmpty())
                {
                    cachedIcon = ContentFinder<Texture2D>.Get(iconPath, false);
                    if (cachedIcon == null)
                        Log.Warning($"[RimNovelFramework] Icon not found at path '{iconPath}'.");
                }
            }
            return cachedIcon;
        }

        public void ExposeData()
        {
            Scribe_Values.Look(ref textKey, "textKey");
            Scribe_Values.Look(ref alignmentChange, "alignmentChange");
            Scribe_Values.Look(ref alignmentRange, "alignmentRange", new FloatRange(-100f, 100f));
            Scribe_Values.Look(ref requiredDialogueFlag, "requiredDialogueFlag");
            Scribe_Values.Look(ref forbiddenDialogueFlag, "forbiddenDialogueFlag");
            Scribe_Values.Look(ref setDialogueFlag, "setDialogueFlag");
            Scribe_Values.Look(ref clearDialogueFlag, "clearDialogueFlag");
            Scribe_Values.Look(ref iconPath, "iconPath");
            Scribe_Values.Look(ref incidentDefName, "incidentDefName");
            Scribe_Values.Look(ref questScriptDefName, "questScriptDefName");
            Scribe_Deep.Look(ref action, "action");
            Scribe_Values.Look(ref consumeCasualCooldown, "consumeCasualCooldown");
        }
    }

    // --- Dialogue Nodes ---

    public abstract class NovelNode : IExposable
    {
        public abstract NovelNodeKind Kind { get; }
        public virtual void ExposeData() { }

        protected static bool MatchesFlags(Func<string, bool> hasFlag, string requiredFlag, string forbiddenFlag)
        {
            if (!string.IsNullOrEmpty(requiredFlag))
            {
                if (!(hasFlag?.Invoke(requiredFlag) ?? false))
                    return false;
            }
            if (!string.IsNullOrEmpty(forbiddenFlag))
            {
                if (hasFlag?.Invoke(forbiddenFlag) ?? false)
                    return false;
            }
            return true;
        }
    }

    public sealed class SubNode : NovelNode
    {
        public override NovelNodeKind Kind => NovelNodeKind.SubNode;
    }

    public sealed class RootHub : NovelNode
    {
        public override NovelNodeKind Kind => NovelNodeKind.RootHub;
    }

    public sealed class CasualEntryNode : NovelNode
    {
        public string topicCategory = string.Empty;
        public FloatRange alignmentRange = new FloatRange(-100f, 100f);
        public string requiredDialogueFlag;
        public string forbiddenDialogueFlag;

        public override NovelNodeKind Kind => NovelNodeKind.CasualEntryNode;

        public bool MatchesCandidate(string storyDefName, float alignment, string topicFilter, Func<string, bool> hasFlag)
        {
            if (string.IsNullOrEmpty(storyDefName)) return false;
            if (!alignmentRange.Includes(alignment)) return false;
            if (topicFilter != null)
            {
                if (!TopicCategoryHelper.AreEqual(topicCategory, topicFilter))
                    return false;
            }
            return MatchesFlags(hasFlag, requiredDialogueFlag, forbiddenDialogueFlag);
        }

        public override void ExposeData()
        {
            Scribe_Values.Look(ref topicCategory, "topicCategory", string.Empty);
            Scribe_Values.Look(ref alignmentRange, "alignmentRange", new FloatRange(-100f, 100f));
            Scribe_Values.Look(ref requiredDialogueFlag, "requiredDialogueFlag");
            Scribe_Values.Look(ref forbiddenDialogueFlag, "forbiddenDialogueFlag");
        }
    }

    public sealed class QuestEntryNode : NovelNode
    {
        public FloatRange alignmentRange = new FloatRange(-100f, 100f);
        public string requiredDialogueFlag;
        public string forbiddenDialogueFlag;
        public QuestEntryNodePrerequisiteLogic prerequisiteSucceedQuestsLogic = QuestEntryNodePrerequisiteLogic.And;
        public List<QuestScriptDef> prerequisiteSucceedQuests;
        public QuestEntryNodePrerequisiteLogic prerequisiteFailQuestsLogic = QuestEntryNodePrerequisiteLogic.And;
        public List<QuestScriptDef> prerequisiteFailQuests;
        public float conditionMinDaysSinceStart;
        public float conditionMinDaysSincePreQuestsEnd;
        public List<QuestScriptDef> blockIfActiveQuests;
        public bool grantAgainIfActiveQuestsOnFailure = true;
        public FloatRange daysUntilGrantAgainOnFailure = new FloatRange(1, 2);
        public bool grantAgainIfActiveQuestsOnSuccess;
        public FloatRange daysUntilGrantAgainOnSuccess = new FloatRange(1, 2);

        public override NovelNodeKind Kind => NovelNodeKind.QuestEntryNode;

        public bool HasPrerequisiteQuests(bool? requireSuccess = null)
        {
            if (requireSuccess == true) return prerequisiteSucceedQuests?.Exists(q => q != null) == true;
            if (requireSuccess == false) return prerequisiteFailQuests?.Exists(q => q != null) == true;
            if (HasPrerequisiteQuests(true)) return true;
            return HasPrerequisiteQuests(false);
        }

        public NovelDialogueOption BuildRootHubOption(NovelDialogueDef ownerDef) => new NovelDialogueOption
        {
            textKey = $"[Quest] {(!ownerDef.label.NullOrEmpty() ? ownerDef.label.CapitalizeFirst() : ownerDef.defName)}",
            action = new GoToNodeAction { nextDialogueDefName = ownerDef.defName },
            alignmentRange = alignmentRange,
            requiredDialogueFlag = requiredDialogueFlag,
            forbiddenDialogueFlag = forbiddenDialogueFlag
        };

        public bool CanUnlock(
            int daysPassed,
            int nowTick,
            float alignment,
            bool hasActiveBlockingQuest,
            Func<string, bool> hasFlag,
            Func<string, bool, (bool found, int endedTick)> tryGetQuestEndedTick,
            bool isBlockingQuestCooldownSatisfied = true)
        {
            if (hasActiveBlockingQuest) return false;
            if (!isBlockingQuestCooldownSatisfied) return false;
            if (!alignmentRange.Includes(alignment)) return false;
            if (!MatchesFlags(hasFlag, requiredDialogueFlag, forbiddenDialogueFlag)) return false;

            if (conditionMinDaysSinceStart > 0f && daysPassed < conditionMinDaysSinceStart)
                return false;

            bool hasSucceed = HasPrerequisiteQuests(true);
            bool hasFail = HasPrerequisiteQuests(false);
            if (!hasSucceed && !hasFail)
                return conditionMinDaysSincePreQuestsEnd <= 0f;

            int resolvedEndTick = -1;
            if (hasSucceed)
            {
                if (!TryEvaluateGroup(prerequisiteSucceedQuests, prerequisiteSucceedQuestsLogic, true, tryGetQuestEndedTick, out int sTick))
                    return false;
                resolvedEndTick = Mathf.Max(resolvedEndTick, sTick);
            }
            if (hasFail)
            {
                if (!TryEvaluateGroup(prerequisiteFailQuests, prerequisiteFailQuestsLogic, false, tryGetQuestEndedTick, out int fTick))
                    return false;
                resolvedEndTick = Mathf.Max(resolvedEndTick, fTick);
            }

            if (conditionMinDaysSincePreQuestsEnd <= 0f) return true;
            if (resolvedEndTick < 0) return false;

            return (nowTick - resolvedEndTick) >= Mathf.RoundToInt(conditionMinDaysSincePreQuestsEnd * GenDate.TicksPerDay);
        }

        private static bool TryEvaluateGroup(
            IEnumerable<QuestScriptDef> quests,
            QuestEntryNodePrerequisiteLogic logic,
            bool requireSuccess,
            Func<string, bool, (bool found, int endedTick)> tryGetQuestEndedTick,
            out int groupEndTick)
        {
            groupEndTick = -1;
            if (tryGetQuestEndedTick == null) return false;

            List<string> defNames = (quests ?? Enumerable.Empty<QuestScriptDef>())
                .Where(q => !q?.defName.NullOrEmpty() == true)
                .Select(q => q.defName)
                .Distinct()
                .ToList();
            if (defNames.Count == 0) return false;

            var ticks = new List<int>();
            foreach (string defName in defNames)
            {
                (bool found, int endedTick) = tryGetQuestEndedTick(defName, requireSuccess);
                if (found) ticks.Add(endedTick);
                else if (logic == QuestEntryNodePrerequisiteLogic.And) return false;
            }

            if (ticks.Count == 0) return false;
            // AND requires the latest completion to satisfy elapsed days; OR uses the earliest qualifying end tick.
            groupEndTick = logic == QuestEntryNodePrerequisiteLogic.Or ? ticks.Min() : ticks.Max();
            return true;
        }

        public override void ExposeData()
        {
            Scribe_Values.Look(ref alignmentRange, "alignmentRange", new FloatRange(-100f, 100f));
            Scribe_Values.Look(ref requiredDialogueFlag, "requiredDialogueFlag");
            Scribe_Values.Look(ref forbiddenDialogueFlag, "forbiddenDialogueFlag");
            Scribe_Values.Look(ref prerequisiteSucceedQuestsLogic, "prerequisiteSucceedQuestsLogic", QuestEntryNodePrerequisiteLogic.And);
            Scribe_Collections.Look(ref prerequisiteSucceedQuests, "prerequisiteSucceedQuests", LookMode.Def);
            Scribe_Values.Look(ref prerequisiteFailQuestsLogic, "prerequisiteFailQuestsLogic", QuestEntryNodePrerequisiteLogic.And);
            Scribe_Collections.Look(ref prerequisiteFailQuests, "prerequisiteFailQuests", LookMode.Def);
            Scribe_Values.Look(ref conditionMinDaysSinceStart, "conditionMinDaysSinceStart");
            Scribe_Values.Look(ref conditionMinDaysSincePreQuestsEnd, "conditionMinDaysSincePreQuestsEnd");
            Scribe_Collections.Look(ref blockIfActiveQuests, "blockIfActiveQuests", LookMode.Def);
            Scribe_Values.Look(ref grantAgainIfActiveQuestsOnFailure, "grantAgainIfActiveQuestsOnFailure", true);
            Scribe_Values.Look(ref daysUntilGrantAgainOnFailure, "daysUntilGrantAgainOnFailure", new FloatRange(1, 2));
            Scribe_Values.Look(ref grantAgainIfActiveQuestsOnSuccess, "grantAgainIfActiveQuestsOnSuccess");
            Scribe_Values.Look(ref daysUntilGrantAgainOnSuccess, "daysUntilGrantAgainOnSuccess", new FloatRange(1, 2));
        }
    }

    // --- Line Conditions & Option Actions ---

    public abstract class NovelLineCondition : IExposable
    {
        public abstract bool Matches(float alignment, AlignmentTier tier);

        public NovelLineCondition ConvertTo(Type targetType, float alignment, AlignmentTier tier)
        {
            if (targetType == null) return this;
            if (targetType == GetType()) return this;
            if (targetType == typeof(LineAlignmentRange))
            {
                return new LineAlignmentRange
                {
                    range = new FloatRange(
                        Mathf.Max(-100f, Mathf.Clamp(alignment, -100f, 100f) - 20f),
                        Mathf.Min(100f, Mathf.Clamp(alignment, -100f, 100f) + 20f))
                };
            }
            return targetType == typeof(LineAlignmentTier) ? new LineAlignmentTier { tier = tier } : null;
        }

        public virtual void ExposeData() { }
    }

    public sealed class LineAlignmentRange : NovelLineCondition
    {
        public FloatRange range = new FloatRange(-100f, 100f);
        public override bool Matches(float alignment, AlignmentTier tier) => range.Includes(alignment);
        public override void ExposeData() => Scribe_Values.Look(ref range, "range", new FloatRange(-100f, 100f));
    }

    public sealed class LineAlignmentTier : NovelLineCondition
    {
        public AlignmentTier tier = AlignmentTier.Any;
        public override bool Matches(float alignment, AlignmentTier tier)
        {
            if (this.tier == AlignmentTier.Any) return true;
            return this.tier == tier;
        }
        public override void ExposeData() => Scribe_Values.Look(ref tier, "tier", AlignmentTier.Any);
    }

    public abstract class NovelOptionAction : IExposable
    {
        public virtual void ExposeData() { }
    }

    public sealed class GoToNodeAction : NovelOptionAction
    {
        public string nextDialogueDefName = string.Empty;
        public override void ExposeData() => Scribe_Values.Look(ref nextDialogueDefName, "nextDialogueDefName", string.Empty);
    }

    public sealed class StartTopicAction : NovelOptionAction
    {
        public string topicCategory = string.Empty;
        public override void ExposeData() => Scribe_Values.Look(ref topicCategory, "topicCategory", string.Empty);
    }

    public sealed class BackAction : NovelOptionAction { }

    // --- Helpers ---

    public static class TopicCategoryHelper
    {
        public static string Normalize(string rawCategory) =>
            string.IsNullOrWhiteSpace(rawCategory) ? string.Empty : rawCategory.Trim();

        public static bool AreEqual(string a, string b)
        {
            if (string.IsNullOrEmpty(Normalize(a))) return false;
            return string.Equals(Normalize(a), Normalize(b), StringComparison.OrdinalIgnoreCase);
        }
    }
}
