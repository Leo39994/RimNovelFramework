using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace RimNovelFramework
{
    public enum NovelReactionTriggerType { OnIncidentFired, ColonistDied, MechanitorInjured, MechGestated }
    public enum NovelReactionConditionType { None, AlignmentAbove, AlignmentBelow, AlignmentBetween, StoryDefEquals }

    public class NovelEditorNode : IExposable
    {
        public Vector2 webPosition = new Vector2(48f, 48f);

        // Runtime Def reference; persisted field-by-field in ExposeData because Def is not IExposable.
        public NovelDialogueDef dialogue = new NovelDialogueDef();

        public void SyncDialogueReference(NovelDialogueDef resolvedDialogue)
        {
            if (resolvedDialogue != null) dialogue = resolvedDialogue;
            else dialogue ??= new NovelDialogueDef();
            EnsureDialogueDefaults(dialogue);
        }

        // Field serialization order strictly matches NovelDialogueDef.cs
        public void ExposeData()
        {
            Scribe_Values.Look(ref webPosition, "webPosition", new Vector2(48f, 48f));

            dialogue ??= new NovelDialogueDef();
            Scribe_Values.Look(ref dialogue.defName, "dialogueDefName", string.Empty);
            Scribe_Values.Look(ref dialogue.label, "dialogueLabel", string.Empty);
            Scribe_Values.Look(ref dialogue.storyDefName, "storyDefName", string.Empty);
            Scribe_Deep.Look(ref dialogue.nodeKind, "nodeKind");
            Scribe_Collections.Look(ref dialogue.lines, "lines", LookMode.Deep);
            Scribe_Collections.Look(ref dialogue.options, "options", LookMode.Deep);

            if (Scribe.mode == LoadSaveMode.LoadingVars || Scribe.mode == LoadSaveMode.PostLoadInit)
                EnsureDialogueDefaults(dialogue);
        }

        private static void EnsureDialogueDefaults(NovelDialogueDef target)
        {
            target.nodeKind ??= new SubNode();
            target.lines ??= new List<NovelDialogueLine>();
            target.options ??= new List<NovelDialogueOption>();
        }
    }

    // --- Event Reaction Model ---

    // Reactive dialogue lines triggered by game events with cooldowns and conditions
    public class NovelEventReactionRule : IExposable
    {
        public string ruleId = string.Empty;
        public string storyDefName = string.Empty;
        public bool enabled = true;

        // Event trigger and optional incident filter
        public NovelReactionTriggerType triggerType = NovelReactionTriggerType.OnIncidentFired;
        public string incidentDefNameFilter = string.Empty;

        // Evaluation conditions and story dependency
        public NovelReactionConditionType conditionType = NovelReactionConditionType.None;
        public float conditionThresholdA = 0f;
        public float conditionThresholdB = 0f;
        public string requiredStoryDefName = string.Empty;

        // Cooldown configuration and runtime trigger tracking
        public int cooldownDays = 1;
        public int lastTriggeredDay = -9999;

        // Output line presentation
        public string speakerName = string.Empty;
        public string lineText = string.Empty;
        public string portraitPath = string.Empty;
        public string voiceClipPath = string.Empty;

        public void ExposeData()
        {
            Scribe_Values.Look(ref ruleId, "ruleId", string.Empty);
            Scribe_Values.Look(ref storyDefName, "storyDefName", string.Empty);
            Scribe_Values.Look(ref enabled, "enabled", true);
            Scribe_Values.Look(ref triggerType, "triggerType", NovelReactionTriggerType.OnIncidentFired);
            Scribe_Values.Look(ref incidentDefNameFilter, "incidentDefNameFilter", string.Empty);
            Scribe_Values.Look(ref conditionType, "conditionType", NovelReactionConditionType.None);
            Scribe_Values.Look(ref conditionThresholdA, "conditionThresholdA", 0f);
            Scribe_Values.Look(ref conditionThresholdB, "conditionThresholdB", 0f);
            Scribe_Values.Look(ref requiredStoryDefName, "requiredStoryDefName", string.Empty);
            Scribe_Values.Look(ref cooldownDays, "cooldownDays", 1);
            Scribe_Values.Look(ref lastTriggeredDay, "lastTriggeredDay", -9999);
            Scribe_Values.Look(ref speakerName, "speakerName", string.Empty);
            Scribe_Values.Look(ref lineText, "lineText", string.Empty);
            Scribe_Values.Look(ref portraitPath, "portraitPath", string.Empty);
            Scribe_Values.Look(ref voiceClipPath, "voiceClipPath", string.Empty);
        }
    }
}
