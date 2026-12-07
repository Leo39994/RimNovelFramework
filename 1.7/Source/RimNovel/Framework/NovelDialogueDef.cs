using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimNovelFramework
{
    public enum NovelAlignmentTier
    {
        Any, Negative, Neutral, Positive
    }

    public enum NovelOverheadState
    {
        None, CasualOrSide, MainStory
    }

    public enum NovelNodeRole
    {
        SubNode, StoryEntry, CasualEntry, RootHub
    }

    public enum StoryEntryPrerequisiteLogic
    {
        And, Or
    }

    public static class NovelTopicCategoryHelper
    {
        public static string Normalize(string rawCategory) =>
            string.IsNullOrWhiteSpace(rawCategory) ? string.Empty : rawCategory.Trim();

        public static bool IsUnspecified(string category) =>
            string.IsNullOrWhiteSpace(category);

        public static bool AreEqual(string a, string b)
        {
            string normA = Normalize(a);
            string normB = Normalize(b);
            return !string.IsNullOrEmpty(normA) && string.Equals(normA, normB, StringComparison.OrdinalIgnoreCase);
        }
    }

    // Polymorphic node role configs serialized via XML Class attribute
    public abstract class NovelNodeRoleConfig : IExposable
    {
        public abstract NovelNodeRole Kind { get; }
        public virtual void ExposeData() { }
    }

    public sealed class SubNodeRole : NovelNodeRoleConfig
    {
        public override NovelNodeRole Kind => NovelNodeRole.SubNode;
    }

    public sealed class RootHubRole : NovelNodeRoleConfig
    {
        public override NovelNodeRole Kind => NovelNodeRole.RootHub;
    }

    public sealed class CasualEntryRole : NovelNodeRoleConfig
    {
        public override NovelNodeRole Kind => NovelNodeRole.CasualEntry;

        public string topicCategory = string.Empty;
        public FloatRange requiredAlignmentRange = new FloatRange(-100f, 100f);

        public override void ExposeData()
        {
            Scribe_Values.Look(ref topicCategory, "topicCategory", string.Empty);
            Scribe_Values.Look(ref requiredAlignmentRange, "requiredAlignmentRange", new FloatRange(-100f, 100f));
        }
    }

    public sealed class StoryEntryRole : NovelNodeRoleConfig
    {
        public override NovelNodeRole Kind => NovelNodeRole.StoryEntry;

        public FloatRange requiredAlignmentRange = new FloatRange(-100f, 100f);
        public float conditionMinDaysSinceStart = 0f;
        public List<string> requiredCompletedQuests = new List<string>();
        public StoryEntryPrerequisiteLogic prerequisiteLogic = StoryEntryPrerequisiteLogic.And;
        public List<string> candidateSpawnQuests = new List<string>();
        public float minDaysSinceQuestSuccess = 0f;
        public bool allowRepeatable = false;
        public bool allowWhenQuestFailed = false;

        public bool HasAnyPrerequisiteQuest() =>
            requiredCompletedQuests != null && requiredCompletedQuests.Exists(q => !q.NullOrEmpty());

        public override void ExposeData()
        {
            Scribe_Values.Look(ref requiredAlignmentRange, "requiredAlignmentRange", new FloatRange(-100f, 100f));
            Scribe_Values.Look(ref conditionMinDaysSinceStart, "conditionMinDaysSinceStart", 0f);
            Scribe_Collections.Look(ref requiredCompletedQuests, "requiredCompletedQuests", LookMode.Value);
            Scribe_Values.Look(ref prerequisiteLogic, "prerequisiteLogic", StoryEntryPrerequisiteLogic.And);
            Scribe_Collections.Look(ref candidateSpawnQuests, "candidateSpawnQuests", LookMode.Value);
            Scribe_Values.Look(ref minDaysSinceQuestSuccess, "minDaysSinceQuestSuccess", 0f);
            Scribe_Values.Look(ref allowRepeatable, "allowRepeatable", false);
            Scribe_Values.Look(ref allowWhenQuestFailed, "allowWhenQuestFailed", false);
        }
    }

    // Polymorphic option actions executed on dialogue choice
    public abstract class NovelOptionAction : IExposable
    {
        public virtual void ExposeData() { }
    }

    public sealed class GoToNodeAction : NovelOptionAction
    {
        public string nextDialogueDefName = string.Empty;

        public override void ExposeData()
        {
            Scribe_Values.Look(ref nextDialogueDefName, "nextDialogueDefName", string.Empty);
        }
    }

    public sealed class StartTopicAction : NovelOptionAction
    {
        public string topicCategory = string.Empty;

        public override void ExposeData()
        {
            Scribe_Values.Look(ref topicCategory, "topicCategory", string.Empty);
        }
    }

    public sealed class BackAction : NovelOptionAction { }

    public class NovelDialogueOption : IExposable
    {
        public string optionTextKey;
        public float alignmentDelta = 0f;
        public FloatRange requiredAlignmentRange = new FloatRange(-100f, 100f);

        public string requiredDialogueFlag;
        public string forbiddenDialogueFlag;
        public string setDialogueFlag;
        public string clearDialogueFlag;

        public string iconPath;
        public string incidentDefName;
        public string questScriptDefName;
        public NovelOptionAction action;
        public bool consumeCasualCooldown = false;

        [Unsaved] private bool iconResolved = false;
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
            Scribe_Values.Look(ref optionTextKey, "optionTextKey");
            Scribe_Values.Look(ref alignmentDelta, "alignmentDelta", 0f);
            Scribe_Values.Look(ref requiredAlignmentRange, "requiredAlignmentRange", new FloatRange(-100f, 100f));
            Scribe_Values.Look(ref requiredDialogueFlag, "requiredDialogueFlag");
            Scribe_Values.Look(ref forbiddenDialogueFlag, "forbiddenDialogueFlag");
            Scribe_Values.Look(ref setDialogueFlag, "setDialogueFlag");
            Scribe_Values.Look(ref clearDialogueFlag, "clearDialogueFlag");
            Scribe_Values.Look(ref iconPath, "iconPath");
            Scribe_Values.Look(ref incidentDefName, "incidentDefName");
            Scribe_Values.Look(ref questScriptDefName, "questScriptDefName");
            Scribe_Deep.Look(ref action, "action");
            Scribe_Values.Look(ref consumeCasualCooldown, "consumeCasualCooldown", false);
        }
    }

    public class NovelDialogueDef : Def
    {
        public string storyDefName;
        public NovelNodeRoleConfig nodeRole = new SubNodeRole();

        public string requiredDialogueFlag;
        public string forbiddenDialogueFlag;

        public string portraitPath;
        public string negativePortraitPath;
        public string positivePortraitPath;
        public string voiceClipPath;

        public string dialogueTextKey;
        public List<NovelDialogueOption> options = new List<NovelDialogueOption>();

        [Unsaved] private Texture2D cachedDefaultPortrait;
        [Unsaved] private Texture2D cachedNegativePortrait;
        [Unsaved] private Texture2D cachedPositivePortrait;

        public Texture2D GetPortrait(NovelAlignmentTier tier)
        {
            if (tier == NovelAlignmentTier.Negative && !negativePortraitPath.NullOrEmpty())
            {
                cachedNegativePortrait ??= ContentFinder<Texture2D>.Get(negativePortraitPath, false);
                if (cachedNegativePortrait != null) return cachedNegativePortrait;
            }
            else if (tier == NovelAlignmentTier.Positive && !positivePortraitPath.NullOrEmpty())
            {
                cachedPositivePortrait ??= ContentFinder<Texture2D>.Get(positivePortraitPath, false);
                if (cachedPositivePortrait != null) return cachedPositivePortrait;
            }

            if (cachedDefaultPortrait == null && !portraitPath.NullOrEmpty())
                cachedDefaultPortrait = ContentFinder<Texture2D>.Get(portraitPath, false);

            return cachedDefaultPortrait;
        }

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string err in base.ConfigErrors())
                yield return err;

            if (storyDefName.NullOrEmpty())
                yield return $"[RimNovelFramework] NovelDialogueDef '{defName}' is missing required <storyDefName>.";
            else if (DefDatabase<NovelStoryDef>.GetNamedSilentFail(storyDefName) == null)
                yield return $"[RimNovelFramework] NovelDialogueDef '{defName}' references missing NovelStoryDef '{storyDefName}'.";

            if (nodeRole == null)
            {
                yield return $"[RimNovelFramework] NovelDialogueDef '{defName}' has null <nodeRole>.";
            }
            else if (nodeRole is CasualEntryRole casualRole)
            {
                if (NovelTopicCategoryHelper.IsUnspecified(casualRole.topicCategory))
                    yield return $"[RimNovelFramework] NovelDialogueDef '{defName}' has CasualEntry role but topicCategory is empty.";
                if (casualRole.requiredAlignmentRange.min > casualRole.requiredAlignmentRange.max)
                    yield return $"[RimNovelFramework] CasualEntry '{defName}' has invalid requiredAlignmentRange ({casualRole.requiredAlignmentRange}).";
            }
            else if (nodeRole is StoryEntryRole entryRole)
            {
                if (entryRole.requiredAlignmentRange.min > entryRole.requiredAlignmentRange.max)
                    yield return $"[RimNovelFramework] StoryEntry '{defName}' has invalid requiredAlignmentRange ({entryRole.requiredAlignmentRange}).";
                if (entryRole.conditionMinDaysSinceStart < 0f)
                    yield return $"[RimNovelFramework] StoryEntry '{defName}' has negative conditionMinDaysSinceStart ({entryRole.conditionMinDaysSinceStart}).";
                if (entryRole.minDaysSinceQuestSuccess < 0f)
                    yield return $"[RimNovelFramework] StoryEntry '{defName}' has negative minDaysSinceQuestSuccess ({entryRole.minDaysSinceQuestSuccess}).";

                foreach (string qDefName in entryRole.requiredCompletedQuests)
                {
                    if (!qDefName.NullOrEmpty() && DefDatabase<QuestScriptDef>.GetNamedSilentFail(qDefName) == null)
                        yield return $"[RimNovelFramework] StoryEntry '{defName}' references missing prerequisite QuestScriptDef '{qDefName}'.";
                }
                foreach (string qDefName in entryRole.candidateSpawnQuests)
                {
                    if (!qDefName.NullOrEmpty() && DefDatabase<QuestScriptDef>.GetNamedSilentFail(qDefName) == null)
                        yield return $"[RimNovelFramework] StoryEntry '{defName}' references missing candidate spawn QuestScriptDef '{qDefName}'.";
                }
            }

            for (int i = 0; i < options.Count; i++)
            {
                NovelDialogueOption opt = options[i];
                if (opt == null) continue;

                if (opt.requiredAlignmentRange.min > opt.requiredAlignmentRange.max)
                    yield return $"[RimNovelFramework] '{defName}' option[{indexOr(i)}] has invalid requiredAlignmentRange ({opt.requiredAlignmentRange}).";

                if (!opt.incidentDefName.NullOrEmpty() && DefDatabase<IncidentDef>.GetNamedSilentFail(opt.incidentDefName) == null)
                    yield return $"[RimNovelFramework] '{defName}' option[{i}] references missing incidentDefName '{opt.incidentDefName}'.";

                if (!opt.questScriptDefName.NullOrEmpty() && DefDatabase<QuestScriptDef>.GetNamedSilentFail(opt.questScriptDefName) == null)
                    yield return $"[RimNovelFramework] '{defName}' option[{i}] references missing questScriptDefName '{opt.questScriptDefName}'.";

                if (opt.action is GoToNodeAction goToAction)
                {
                    if (goToAction.nextDialogueDefName.NullOrEmpty())
                        yield return $"[RimNovelFramework] '{defName}' option[{i}] uses GoToNodeAction with empty nextDialogueDefName.";
                    else if (DefDatabase<NovelDialogueDef>.GetNamedSilentFail(goToAction.nextDialogueDefName) == null)
                        yield return $"[RimNovelFramework] '{defName}' option[{i}] references missing nextDialogueDefName '{goToAction.nextDialogueDefName}'.";
                }
                else if (opt.action is StartTopicAction startTopicAction && NovelTopicCategoryHelper.IsUnspecified(startTopicAction.topicCategory))
                {
                    yield return $"[RimNovelFramework] '{defName}' option[{i}] uses StartTopicAction with empty topicCategory.";
                }
            }
        }

        private static string indexOr(int i) => i.ToString();
    }
}
