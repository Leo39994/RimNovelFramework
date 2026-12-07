using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace RimNovelFramework
{
    public enum NovelReactionTriggerType
    {
        OnIncidentFired, ColonistDied, MechanitorInjured, MechGestated
    }

    public enum NovelReactionConditionType
    {
        None, AlignmentAbove, AlignmentBelow, AlignmentBetween, StoryDefEquals
    }

    public enum NovelAssignmentScope
    {
        PawnKind, RaceThingDef, SpecificPawn
    }

    // --- Shared Gates & Story / Target Models ---

    // Dialogue flag gates shared by dialogue nodes and options
    public class NovelFlagGate : IExposable
    {
        public string requiredFlag = string.Empty;
        public string forbiddenFlag = string.Empty;

        public void ExposeData()
        {
            Scribe_Values.Look(ref requiredFlag, "requiredFlag", string.Empty);
            Scribe_Values.Look(ref forbiddenFlag, "forbiddenFlag", string.Empty);
        }
    }

    // Story identity, fixed name, alignment thresholds/tier keys, cooldown, initial flags, and tier portraits
    public class NovelEditorCharacterProfile : IExposable
    {
        // Story identity and display labels
        public string storyDefName = string.Empty;
        public string fixedName = string.Empty;
        public string alignmentLabel = string.Empty;
        public string negativeTierLabel = string.Empty;
        public string neutralTierLabel = string.Empty;
        public string positiveTierLabel = string.Empty;

        // Alignment thresholds, chat cooldown, and initial flags
        public float negativeThreshold = -30f;
        public float positiveThreshold = 30f;
        public int casualCooldownDays = 1;
        public List<string> initialFlags = new List<string>();

        // Alignment-tiered portrait asset paths
        public string defaultPortraitPath = string.Empty;
        public string negativePortraitPath = string.Empty;
        public string positivePortraitPath = string.Empty;

        public void ExposeData()
        {
            Scribe_Values.Look(ref storyDefName, "storyDefName", string.Empty);
            Scribe_Values.Look(ref fixedName, "fixedName", string.Empty);
            Scribe_Values.Look(ref alignmentLabel, "alignmentLabel", string.Empty);
            Scribe_Values.Look(ref negativeTierLabel, "negativeTierLabel", string.Empty);
            Scribe_Values.Look(ref neutralTierLabel, "neutralTierLabel", string.Empty);
            Scribe_Values.Look(ref positiveTierLabel, "positiveTierLabel", string.Empty);
            Scribe_Values.Look(ref negativeThreshold, "negativeThreshold", -30f);
            Scribe_Values.Look(ref positiveThreshold, "positiveThreshold", 30f);
            Scribe_Values.Look(ref casualCooldownDays, "casualCooldownDays", 1);
            Scribe_Collections.Look(ref initialFlags, "initialFlags", LookMode.Value);
            Scribe_Values.Look(ref defaultPortraitPath, "defaultPortraitPath", string.Empty);
            Scribe_Values.Look(ref negativePortraitPath, "negativePortraitPath", string.Empty);
            Scribe_Values.Look(ref positivePortraitPath, "positivePortraitPath", string.Empty);
        }
    }

    // Assigns a NovelStoryDef.defName, default alignment, and sync behavior to pawns, PawnKinds, or race ThingDefs
    public class NovelTargetAssignment : IExposable
    {
        public string assignmentId = string.Empty;
        public string storyDefName = string.Empty;
        public NovelAssignmentScope scope = NovelAssignmentScope.PawnKind;
        public string targetDefOrThingId = string.Empty;
        public string targetLabelSnapshot = string.Empty;
        public float defaultAlignment = 0f;
        public bool syncStoryAcrossPawns = false;
        public bool enabled = true;

        public void ExposeData()
        {
            Scribe_Values.Look(ref assignmentId, "assignmentId", string.Empty);
            Scribe_Values.Look(ref storyDefName, "storyDefName", string.Empty);
            Scribe_Values.Look(ref scope, "scope", NovelAssignmentScope.PawnKind);
            Scribe_Values.Look(ref targetDefOrThingId, "targetDefOrThingId", string.Empty);
            Scribe_Values.Look(ref targetLabelSnapshot, "targetLabelSnapshot", string.Empty);
            Scribe_Values.Look(ref defaultAlignment, "defaultAlignment", 0f);
            Scribe_Values.Look(ref syncStoryAcrossPawns, "syncStoryAcrossPawns", false);
            Scribe_Values.Look(ref enabled, "enabled", true);
        }
    }

    // --- Dialogue Node & Option Models ---

    // Authoring representation of a selectable dialogue response and its gating/side-effect rules
    public class NovelEditorOption : IExposable
    {
        public string optionText = string.Empty;
        public NovelOptionAction action = new GoToNodeAction();

        // Conditions required for the option to be selectable
        public FloatRange requiredAlignmentRange = new FloatRange(-100f, 100f);
        public NovelFlagGate flagGate = new NovelFlagGate();

        // State mutations and gameplay triggers applied on selection
        public float alignmentDelta = 0f;
        public string setDialogueFlag = string.Empty;
        public string clearDialogueFlag = string.Empty;
        public string incidentDefName = string.Empty;
        public string questScriptDefName = string.Empty;
        public bool consumeCasualCooldown = false;

        public string iconPath = string.Empty;

        public void ExposeData()
        {
            Scribe_Values.Look(ref optionText, "optionText", string.Empty);
            Scribe_Deep.Look(ref action, "action");
            Scribe_Values.Look(ref requiredAlignmentRange, "requiredAlignmentRange", new FloatRange(-100f, 100f));
            Scribe_Deep.Look(ref flagGate, "flagGate");
            Scribe_Values.Look(ref alignmentDelta, "alignmentDelta", 0f);
            Scribe_Values.Look(ref setDialogueFlag, "setDialogueFlag", string.Empty);
            Scribe_Values.Look(ref clearDialogueFlag, "clearDialogueFlag", string.Empty);
            Scribe_Values.Look(ref incidentDefName, "incidentDefName", string.Empty);
            Scribe_Values.Look(ref questScriptDefName, "questScriptDefName", string.Empty);
            Scribe_Values.Look(ref consumeCasualCooldown, "consumeCasualCooldown", false);
            Scribe_Values.Look(ref iconPath, "iconPath", string.Empty);
        }
    }

    // Authoring representation of a dialogue graph node including role config, text, portraits, and outgoing options
    public class NovelEditorNode : IExposable
    {
        public string defName = string.Empty;
        public string storyDefName = string.Empty;
        public NovelNodeRoleConfig nodeRole = new SubNodeRole();
        public NovelFlagGate flagGate = new NovelFlagGate();

        public string dialogueText = string.Empty;
        public List<NovelEditorOption> options = new List<NovelEditorOption>();

        // Visuals, audio, and node-graph canvas coordinates
        public string portraitPath = string.Empty;
        public string negativePortraitPath = string.Empty;
        public string positivePortraitPath = string.Empty;
        public string voiceClipPath = string.Empty;
        public Vector2 webPosition = new Vector2(48f, 48f);

        public void ExposeData()
        {
            Scribe_Values.Look(ref defName, "defName", string.Empty);
            Scribe_Values.Look(ref storyDefName, "storyDefName", string.Empty);
            Scribe_Deep.Look(ref nodeRole, "nodeRole");
            Scribe_Deep.Look(ref flagGate, "flagGate");
            Scribe_Values.Look(ref dialogueText, "dialogueText", string.Empty);
            Scribe_Collections.Look(ref options, "options", LookMode.Deep);
            Scribe_Values.Look(ref portraitPath, "portraitPath", string.Empty);
            Scribe_Values.Look(ref negativePortraitPath, "negativePortraitPath", string.Empty);
            Scribe_Values.Look(ref positivePortraitPath, "positivePortraitPath", string.Empty);
            Scribe_Values.Look(ref voiceClipPath, "voiceClipPath", string.Empty);
            Scribe_Values.Look(ref webPosition, "webPosition", new Vector2(48f, 48f));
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
