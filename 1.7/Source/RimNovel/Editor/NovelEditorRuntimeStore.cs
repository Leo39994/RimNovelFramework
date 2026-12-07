using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimNovelFramework
{
    // Save-scoped runtime bridge exposing global authoring data, target assignments, and event reactions
    public class NovelEditorRuntimeStore : IExposable
    {
        // --- Authoring & Compiled Def Accessors ---

        public List<NovelEditorCharacterProfile> profiles => GlobalNovelAuthoringStore.Profiles;
        public List<NovelEditorNode> nodes => GlobalNovelAuthoringStore.Nodes;
        public List<NovelEventReactionRule> reactionRules => GlobalNovelAuthoringStore.ReactionRules;
        public List<NovelTargetAssignment> targetAssignments => GlobalNovelAuthoringStore.TargetAssignments;
        public Dictionary<string, NovelDialogueDef> compiledDefs => GlobalNovelAuthoringStore.CompiledDefs;
        public Dictionary<string, NovelStoryDef> compiledStoryDefs => GlobalNovelAuthoringStore.CompiledStoryDefs;

        // --- Persistence & Def Lookup ---

        public void ExposeData()
        {
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                GlobalNovelAuthoringStore.LoadFromDisk();
                GlobalNovelAuthoringStore.EnsureProfilesForAllNodeStoryDefs();
                GlobalNovelAuthoringStore.CompileAllToRuntimeDefs(logWarnings: false);
                ApplyTargetsToWorldPawns();
            }
        }

        public NovelStoryDef GetCompiledStoryDef(string storyDefName)
        {
            if (storyDefName.NullOrEmpty()) return null;
            if (compiledStoryDefs.TryGetValue(storyDefName, out NovelStoryDef compiled) && compiled != null)
                return compiled;

            return DefDatabase<NovelStoryDef>.GetNamedSilentFail(storyDefName);
        }

        public NovelDialogueDef GetCompiledDef(string defName)
        {
            if (defName.NullOrEmpty()) return null;
            return compiledDefs.TryGetValue(defName, out NovelDialogueDef compiled) && compiled != null
                ? compiled
                : DefDatabase<NovelDialogueDef>.GetNamedSilentFail(defName);
        }

        // Compiled editor defs override XML defs with the same defName at runtime
        public IEnumerable<NovelDialogueDef> GetAllEffectiveDefs()
        {
            var merged = new Dictionary<string, NovelDialogueDef>();
            foreach (NovelDialogueDef def in DefDatabase<NovelDialogueDef>.AllDefsListForReading)
            {
                if (def != null && !def.defName.NullOrEmpty())
                    merged[def.defName] = def;
            }
            foreach (var kv in compiledDefs)
            {
                if (kv.Value != null && !kv.Key.NullOrEmpty())
                    merged[kv.Key] = kv.Value;
            }
            return merged.Values;
        }

        // --- Target Assignments ---

        // Resolves target assignment priority: SpecificPawn > PawnKind > RaceThingDef
        public NovelTargetAssignment ResolveAssignmentForPawn(Pawn pawn)
        {
            if (pawn == null || targetAssignments.Count == 0) return null;

            NovelTargetAssignment specific = targetAssignments.FirstOrDefault(a =>
                a.enabled && a.scope == NovelAssignmentScope.SpecificPawn && !a.storyDefName.NullOrEmpty() && a.targetDefOrThingId == pawn.ThingID);
            if (specific != null) return specific;

            string kindName = pawn.kindDef?.defName;
            if (!kindName.NullOrEmpty())
            {
                NovelTargetAssignment byKind = targetAssignments.FirstOrDefault(a =>
                    a.enabled && a.scope == NovelAssignmentScope.PawnKind && !a.storyDefName.NullOrEmpty() && a.targetDefOrThingId == kindName);
                if (byKind != null) return byKind;
            }

            string raceName = pawn.def?.defName;
            if (!raceName.NullOrEmpty())
            {
                NovelTargetAssignment byRace = targetAssignments.FirstOrDefault(a =>
                    a.enabled && a.scope == NovelAssignmentScope.RaceThingDef && !a.storyDefName.NullOrEmpty() && a.targetDefOrThingId == raceName);
                if (byRace != null) return byRace;
            }

            return null;
        }

        // Initializes alignment state on spawned map pawns that match active target assignments
        public void ApplyTargetsToWorldPawns(WorldComponent_NovelTracker tracker = null)
        {
            tracker ??= Find.World?.GetComponent<WorldComponent_NovelTracker>();
            if (tracker == null || Find.Maps == null) return;

            foreach (Map map in Find.Maps)
            {
                IEnumerable<Pawn> pawns = map.mapPawns?.AllPawnsSpawned;
                if (pawns == null) continue;

                foreach (Pawn pawn in pawns)
                {
                    NovelTargetAssignment assignment = ResolveAssignmentForPawn(pawn);
                    if (assignment == null) continue;

                    float storyDefault = GetCompiledStoryDef(assignment.storyDefName)?.defaultAlignment ?? assignment.defaultAlignment;
                    float _ = tracker.GetAlignment(pawn, storyDefault);
                }
            }
        }

        // --- XML Def Importer ---

        // Imports XML NovelStoryDefs and NovelDialogueDefs into editable authoring collections
        public void ImportExistingDefsIntoEditor(string filterStoryDefName = null)
        {
            ImportStoryDefs(filterStoryDefName);
            ImportDialogueDefs(filterStoryDefName);
        }

        private void ImportStoryDefs(string filterStoryDefName)
        {
            foreach (NovelStoryDef storyDef in DefDatabase<NovelStoryDef>.AllDefsListForReading)
            {
                if (storyDef == null || storyDef.defName.NullOrEmpty()) continue;
                if (!filterStoryDefName.NullOrEmpty() && storyDef.defName != filterStoryDefName) continue;

                NovelEditorCharacterProfile prof = GlobalNovelAuthoringStore.GetOrCreateProfile(storyDef.defName);
                if (prof == null) continue;

                if (!storyDef.fixedName.NullOrEmpty())
                    prof.fixedName = storyDef.fixedName;
                else if (!storyDef.label.NullOrEmpty() && prof.fixedName.NullOrEmpty())
                    prof.fixedName = storyDef.label;

                if (!storyDef.alignmentLabelKey.NullOrEmpty())
                    prof.alignmentLabel = storyDef.alignmentLabelKey;
                if (!storyDef.negativeTierKey.NullOrEmpty())
                    prof.negativeTierLabel = storyDef.negativeTierKey;
                if (!storyDef.neutralTierKey.NullOrEmpty())
                    prof.neutralTierLabel = storyDef.neutralTierKey;
                if (!storyDef.positiveTierKey.NullOrEmpty())
                    prof.positiveTierLabel = storyDef.positiveTierKey;

                prof.negativeThreshold = storyDef.negativeThreshold;
                prof.positiveThreshold = storyDef.positiveThreshold;
                prof.casualCooldownDays = Math.Max(0, storyDef.casualCooldownDays);

                if (storyDef.initialFlags != null)
                {
                    prof.initialFlags ??= new List<string>();
                    foreach (string flag in storyDef.initialFlags)
                    {
                        if (!flag.NullOrEmpty() && !prof.initialFlags.Contains(flag))
                            prof.initialFlags.Add(flag);
                    }
                }

                if (!storyDef.defaultPortraitPath.NullOrEmpty())
                    prof.defaultPortraitPath = storyDef.defaultPortraitPath;
                if (!storyDef.negativePortraitPath.NullOrEmpty())
                    prof.negativePortraitPath = storyDef.negativePortraitPath;
                if (!storyDef.positivePortraitPath.NullOrEmpty())
                    prof.positivePortraitPath = storyDef.positivePortraitPath;

                ImportStoryDefTargetAssignments(storyDef);
            }
        }

        // Converts XML raceThingDefs, pawnKindDefs, and specificPawnThingID into editable target assignments
        private void ImportStoryDefTargetAssignments(NovelStoryDef storyDef)
        {
            if (storyDef.raceThingDefs != null)
            {
                foreach (ThingDef raceDef in storyDef.raceThingDefs)
                {
                    if (raceDef == null || raceDef.defName.NullOrEmpty()) continue;
                    string label = raceDef.LabelCap.NullOrEmpty() ? raceDef.defName : raceDef.LabelCap.ToString();
                    EnsureImportedTargetAssignment(
                        storyDef.defName,
                        NovelAssignmentScope.RaceThingDef,
                        raceDef.defName,
                        label,
                        storyDef.defaultAlignment,
                        storyDef.syncAcrossPawns);
                }
            }

            if (storyDef.pawnKindDefs != null)
            {
                foreach (PawnKindDef kindDef in storyDef.pawnKindDefs)
                {
                    if (kindDef == null || kindDef.defName.NullOrEmpty()) continue;
                    string label = kindDef.LabelCap.NullOrEmpty() ? kindDef.defName : kindDef.LabelCap.ToString();
                    EnsureImportedTargetAssignment(
                        storyDef.defName,
                        NovelAssignmentScope.PawnKind,
                        kindDef.defName,
                        label,
                        storyDef.defaultAlignment,
                        storyDef.syncAcrossPawns);
                }
            }

            if (!storyDef.specificPawnThingID.NullOrEmpty())
            {
                string pawnId = storyDef.specificPawnThingID.Trim();
                EnsureImportedTargetAssignment(
                    storyDef.defName,
                    NovelAssignmentScope.SpecificPawn,
                    pawnId,
                    pawnId,
                    storyDef.defaultAlignment,
                    storyDef.syncAcrossPawns);
            }
        }

        private void EnsureImportedTargetAssignment(
            string storyDefName,
            NovelAssignmentScope scope,
            string targetId,
            string labelSnapshot,
            float defaultAlignment,
            bool syncAcrossPawns)
        {
            if (storyDefName.NullOrEmpty() || targetId.NullOrEmpty()) return;

            bool exists = GlobalNovelAuthoringStore.TargetAssignments.Any(a =>
                a != null &&
                a.storyDefName == storyDefName &&
                a.scope == scope &&
                string.Equals(a.targetDefOrThingId, targetId, StringComparison.OrdinalIgnoreCase));

            if (exists) return;

            GlobalNovelAuthoringStore.TargetAssignments.Add(new NovelTargetAssignment
            {
                assignmentId = $"Imported_{storyDefName}_{scope}_{GlobalNovelAuthoringStore.TargetAssignments.Count + 1}",
                storyDefName = storyDefName,
                scope = scope,
                targetDefOrThingId = targetId,
                targetLabelSnapshot = labelSnapshot ?? targetId,
                defaultAlignment = defaultAlignment,
                syncStoryAcrossPawns = syncAcrossPawns,
                enabled = true
            });
        }

        private void ImportDialogueDefs(string filterStoryDefName)
        {
            foreach (NovelDialogueDef def in DefDatabase<NovelDialogueDef>.AllDefsListForReading)
            {
                if (def == null || def.storyDefName.NullOrEmpty()) continue;
                if (!filterStoryDefName.NullOrEmpty() && def.storyDefName != filterStoryDefName) continue;
                if (nodes.Any(n => n.defName == def.defName)) continue;

                GlobalNovelAuthoringStore.GetOrCreateProfile(def.storyDefName);

                int storyNodeCount = nodes.Count(n => n.storyDefName == def.storyDefName);
                var node = new NovelEditorNode
                {
                    defName = def.defName,
                    storyDefName = def.storyDefName,
                    nodeRole = GlobalNovelAuthoringStore.CloneRoleConfig(def.nodeRole),
                    flagGate = new NovelFlagGate
                    {
                        requiredFlag = def.requiredDialogueFlag ?? string.Empty,
                        forbiddenFlag = def.forbiddenDialogueFlag ?? string.Empty
                    },
                    portraitPath = def.portraitPath ?? string.Empty,
                    negativePortraitPath = def.negativePortraitPath ?? string.Empty,
                    positivePortraitPath = def.positivePortraitPath ?? string.Empty,
                    voiceClipPath = def.voiceClipPath ?? string.Empty,
                    dialogueText = def.dialogueTextKey.NullOrEmpty()
                        ? string.Empty
                        : def.dialogueTextKey.Translate().ToString(),
                    webPosition = new Vector2(48f + storyNodeCount * 275f, 48f)
                };

                foreach (NovelDialogueOption opt in def.options ?? Enumerable.Empty<NovelDialogueOption>())
                {
                    if (opt == null) continue;
                    bool isBackAction = opt.action is BackAction;
                    node.options.Add(new NovelEditorOption
                    {
                        optionText = opt.optionTextKey.NullOrEmpty()
                            ? string.Empty
                            : opt.optionTextKey.Translate().ToString(),
                        alignmentDelta = opt.alignmentDelta,
                        requiredAlignmentRange = opt.requiredAlignmentRange,
                        flagGate = new NovelFlagGate
                        {
                            requiredFlag = opt.requiredDialogueFlag ?? string.Empty,
                            forbiddenFlag = opt.forbiddenDialogueFlag ?? string.Empty
                        },
                        setDialogueFlag = opt.setDialogueFlag ?? string.Empty,
                        clearDialogueFlag = opt.clearDialogueFlag ?? string.Empty,
                        iconPath = opt.iconPath ?? string.Empty,
                        incidentDefName = isBackAction ? string.Empty : (opt.incidentDefName ?? string.Empty),
                        questScriptDefName = isBackAction ? string.Empty : (opt.questScriptDefName ?? string.Empty),
                        action = GlobalNovelAuthoringStore.CloneOptionAction(opt.action),
                        consumeCasualCooldown = !isBackAction && opt.consumeCasualCooldown
                    });
                }

                nodes.Add(node);
            }
        }

        // --- Event Reactions & Incident Dispatch ---

        // Evaluates matching reaction rules against trigger filters, cooldowns, and alignment/story conditions
        public void EvaluateEventReactions(
            WorldComponent_NovelTracker tracker,
            NovelReactionTriggerType triggerType,
            Pawn relatedPawn = null,
            string incidentDefName = null)
        {
            if (tracker == null || reactionRules.Count == 0) return;

            int today = GenDate.DaysPassed;
            string pawnStoryDefName = relatedPawn != null
                ? tracker.FindStoryDef(relatedPawn)?.defName
                : null;

            foreach (NovelEventReactionRule rule in reactionRules)
            {
                if (rule == null || !rule.enabled || rule.triggerType != triggerType) continue;

                if (triggerType == NovelReactionTriggerType.OnIncidentFired &&
                    !rule.incidentDefNameFilter.NullOrEmpty() &&
                    !string.Equals(rule.incidentDefNameFilter, incidentDefName, StringComparison.OrdinalIgnoreCase))
                    continue;

                if (today - rule.lastTriggeredDay < Mathf.Max(0, rule.cooldownDays))
                    continue;

                string evalStoryDef = !rule.requiredStoryDefName.NullOrEmpty() ? rule.requiredStoryDefName : rule.storyDefName;
                if (!evalStoryDef.NullOrEmpty() && (pawnStoryDefName.NullOrEmpty() || evalStoryDef != pawnStoryDefName))
                    continue;

                float alignment = relatedPawn != null ? tracker.GetAlignment(relatedPawn) : 0f;
                if (!PassesCondition(rule, alignment, pawnStoryDefName))
                    continue;

                rule.lastTriggeredDay = today;
                string speaker = rule.speakerName.NullOrEmpty()
                    ? (relatedPawn?.LabelShort ?? "System")
                    : rule.speakerName;

                EmitReactionLineImmediate(tracker, relatedPawn, speaker, rule.lineText);
            }
        }

        private bool PassesCondition(NovelEventReactionRule rule, float alignment, string pawnStoryDefName)
        {
            return rule.conditionType switch
            {
                NovelReactionConditionType.None => true,
                NovelReactionConditionType.AlignmentAbove => alignment > rule.conditionThresholdA,
                NovelReactionConditionType.AlignmentBelow => alignment < rule.conditionThresholdA,
                NovelReactionConditionType.AlignmentBetween => alignment >= rule.conditionThresholdA && alignment <= rule.conditionThresholdB,
                NovelReactionConditionType.StoryDefEquals => !rule.requiredStoryDefName.NullOrEmpty() && pawnStoryDefName == rule.requiredStoryDefName,
                _ => true
            };
        }

        private static void EmitReactionLineImmediate(
            WorldComponent_NovelTracker tracker,
            Pawn relatedPawn,
            string speakerName,
            string lineText)
        {
            if (lineText.NullOrEmpty()) return;

            string speaker = speakerName.NullOrEmpty()
                ? (relatedPawn?.LabelShort ?? "System")
                : speakerName;

            LookTargets lookTargets = relatedPawn != null
                ? new LookTargets(relatedPawn)
                : (Find.CurrentMap != null
                    ? new LookTargets(Find.CurrentMap.Center, Find.CurrentMap)
                    : LookTargets.Invalid);

            Messages.Message($"[{speaker}] {lineText}", lookTargets, MessageTypeDefOf.NeutralEvent, false);
            tracker.RecordHistoryEntry(relatedPawn, speaker, lineText);
        }

        public static void FireIncidentAtTarget(Pawn target, string incidentDefName)
        {
            if (incidentDefName.NullOrEmpty()) return;

            IncidentDef incidentDef = DefDatabase<IncidentDef>.GetNamedSilentFail(incidentDefName);
            if (incidentDef == null)
            {
                Log.Error($"[RimNovelFramework] IncidentDef '{incidentDefName}' not found.");
                return;
            }

            IIncidentTarget incidentTarget = target?.MapHeld
                                            ?? (IIncidentTarget)Find.CurrentMap
                                            ?? Find.World;

            if (incidentTarget == null)
            {
                Log.Error($"[RimNovelFramework] No valid IIncidentTarget found to fire incident '{incidentDefName}'.");
                return;
            }

            IncidentParms parms = StorytellerUtility.DefaultParmsNow(incidentDef.category, incidentTarget);
            if (!incidentDef.Worker.TryExecute(parms))
                Log.Warning($"[RimNovelFramework] Incident '{incidentDefName}' TryExecute returned false.");
        }
    }
}
