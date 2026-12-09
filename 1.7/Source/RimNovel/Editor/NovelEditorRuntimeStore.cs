using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimNovelFramework
{
    public class NovelEditorRuntimeStore : IExposable
    {
        public void ExposeData()
        {
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                GlobalNovelAuthoringStore.LoadFromDisk();
                GlobalNovelAuthoringStore.EnsureStoryDefsForAllNodes();
                GlobalNovelAuthoringStore.CompileAllToRuntimeDefs(logWarnings: false);
                ApplyTargetsToWorldPawns();
            }
        }

        // --- Def Lookup & Pawn Sync ---

        public NovelStoryDef GetCompiledStoryDef(string storyDefName) =>
            storyDefName.NullOrEmpty()
                ? null
                : (GlobalNovelAuthoringStore.CompiledStoryDefs.TryGetValue(storyDefName, out NovelStoryDef s) && s != null
                    ? s
                    : DefDatabase<NovelStoryDef>.GetNamedSilentFail(storyDefName));

        public NovelDialogueDef GetCompiledDialogueDef(string defName) =>
            defName.NullOrEmpty()
                ? null
                : (GlobalNovelAuthoringStore.CompiledDialogueDefs.TryGetValue(defName, out NovelDialogueDef d) && d != null
                    ? d
                    : DefDatabase<NovelDialogueDef>.GetNamedSilentFail(defName));

        public IEnumerable<NovelDialogueDef> GetAllEffectiveDefs()
        {
            var merged = new Dictionary<string, NovelDialogueDef>();
            foreach (NovelDialogueDef def in DefDatabase<NovelDialogueDef>.AllDefsListForReading)
                if (def != null && !def.defName.NullOrEmpty()) merged[def.defName] = def;
            foreach (var kv in GlobalNovelAuthoringStore.CompiledDialogueDefs)
                if (kv.Value != null && !kv.Key.NullOrEmpty()) merged[kv.Key] = kv.Value;
            return merged.Values;
        }

        public void ApplyTargetsToWorldPawns(WorldComponent_NovelTracker tracker = null)
        {
            tracker ??= Find.World?.GetComponent<WorldComponent_NovelTracker>();
            if (tracker == null || Find.Maps == null) return;

            foreach (Map map in Find.Maps)
            {
                foreach (Pawn pawn in map.mapPawns?.AllPawnsSpawned ?? Enumerable.Empty<Pawn>())
                {
                    NovelStoryDef story = tracker.FindStoryDef(pawn);
                    if (story == null) continue;

                    float storyDefault = GetCompiledStoryDef(story.defName)?.initialAlignment ?? story.initialAlignment;
                    tracker.GetAlignment(pawn, storyDefault);
                }
            }
        }

        // --- XML Def Importer ---

        public void ImportExistingDefsIntoEditor(string filterStoryDefName = null, bool overwriteExisting = true)
        {
            string filter = filterStoryDefName?.Trim();

            foreach (NovelStoryDef s in DefDatabase<NovelStoryDef>.AllDefsListForReading)
            {
                if (s == null || s.defName.NullOrEmpty()) continue;
                if (!MatchesFilter(s.defName, filter)) continue;
                UpsertImportedItem(GlobalNovelAuthoringStore.StoryDefs, s, x => x?.defName, overwriteExisting);
            }

            foreach (NovelDialogueDef d in DefDatabase<NovelDialogueDef>.AllDefsListForReading)
            {
                if (d == null || d.defName.NullOrEmpty() || d.storyDefName.NullOrEmpty()) continue;
                if (!MatchesFilter(d.storyDefName, filter)) continue;

                NovelEditorNode existingNode = GlobalNovelAuthoringStore.Nodes.FirstOrDefault(n => n?.dialogue?.defName == d.defName);
                if (existingNode != null)
                {
                    if (overwriteExisting) existingNode.dialogue = d;
                    continue;
                }

                GlobalNovelAuthoringStore.GetOrCreateStoryDef(d.storyDefName);
                int count = GlobalNovelAuthoringStore.Nodes.Count(n => n?.dialogue?.storyDefName == d.storyDefName);
                GlobalNovelAuthoringStore.Nodes.Add(new NovelEditorNode
                {
                    webPosition = new Vector2(48f + count * 275f, 48f),
                    dialogue = d
                });
            }

            foreach (NovelGreetingPoolDef g in DefDatabase<NovelGreetingPoolDef>.AllDefsListForReading)
            {
                if (g == null || g.defName.NullOrEmpty() || g.storyDefName.NullOrEmpty()) continue;
                if (!MatchesFilter(g.storyDefName, filter)) continue;
                GlobalNovelAuthoringStore.GetOrCreateStoryDef(g.storyDefName);
                UpsertImportedItem(GlobalNovelAuthoringStore.GreetingPools, g, x => x?.defName, overwriteExisting);
            }
        }

        private static bool MatchesFilter(string candidate, string filter) =>
            filter.NullOrEmpty() || string.Equals(candidate, filter, StringComparison.Ordinal);

        private static void UpsertImportedItem<T>(List<T> list, T item, Func<T, string> getKey, bool overwriteExisting)
        {
            string key = getKey(item);
            int idx = list.FindIndex(x => x != null && getKey(x) == key);
            if (idx >= 0)
            {
                if (overwriteExisting) list[idx] = item;
            }
            else
            {
                list.Add(item);
            }
        }

        // --- Reactions & Incidents ---

        public void EvaluateEventReactions(
            WorldComponent_NovelTracker tracker,
            NovelReactionTriggerType triggerType,
            Pawn relatedPawn = null,
            string incidentDefName = null)
        {
            if (tracker == null || GlobalNovelAuthoringStore.ReactionRules.Count == 0) return;

            int today = GenDate.DaysPassed;
            string pawnStory = relatedPawn != null ? tracker.FindStoryDef(relatedPawn)?.defName : null;
            float alignment = relatedPawn != null ? tracker.GetAlignment(relatedPawn) : 0f;

            foreach (NovelEventReactionRule rule in GlobalNovelAuthoringStore.ReactionRules)
            {
                if (!MatchesReactionRule(rule, triggerType, incidentDefName, today, pawnStory, alignment))
                    continue;

                rule.lastTriggeredDay = today;
                string speaker = rule.speakerName.NullOrEmpty() ? (relatedPawn?.LabelShort ?? "System") : rule.speakerName;
                LookTargets targets = relatedPawn != null
                    ? new LookTargets(relatedPawn)
                    : (Find.CurrentMap != null ? new LookTargets(Find.CurrentMap.Center, Find.CurrentMap) : LookTargets.Invalid);

                Messages.Message($"[{speaker}] {rule.lineText}", targets, MessageTypeDefOf.NeutralEvent, false);
                tracker.RecordHistoryEntry(relatedPawn, speaker, rule.lineText);
            }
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

            IIncidentTarget incidentTarget = target?.MapHeld ?? (IIncidentTarget)Find.CurrentMap ?? Find.World;
            if (incidentTarget == null)
            {
                Log.Error($"[RimNovelFramework] No valid IIncidentTarget found to fire incident '{incidentDefName}'.");
                return;
            }

            IncidentParms parms = StorytellerUtility.DefaultParmsNow(incidentDef.category, incidentTarget);
            if (!incidentDef.Worker.TryExecute(parms))
                Log.Warning($"[RimNovelFramework] Incident '{incidentDefName}' TryExecute returned false.");
        }

        private static bool MatchesReactionRule(
            NovelEventReactionRule rule,
            NovelReactionTriggerType triggerType,
            string incidentDefName,
            int today,
            string pawnStory,
            float alignment)
        {
            if (rule == null || !rule.enabled || rule.lineText.NullOrEmpty() || rule.triggerType != triggerType)
                return false;

            if (triggerType == NovelReactionTriggerType.OnIncidentFired &&
                !rule.incidentDefNameFilter.NullOrEmpty() &&
                !string.Equals(rule.incidentDefNameFilter, incidentDefName, StringComparison.OrdinalIgnoreCase))
                return false;

            if (today - rule.lastTriggeredDay < Mathf.Max(0, rule.cooldownDays))
                return false;

            string expectedStory = !rule.requiredStoryDefName.NullOrEmpty() ? rule.requiredStoryDefName : rule.storyDefName;
            if (!expectedStory.NullOrEmpty() && (pawnStory.NullOrEmpty() || expectedStory != pawnStory))
                return false;

            return rule.conditionType switch
            {
                NovelReactionConditionType.None => true,
                NovelReactionConditionType.AlignmentAbove => alignment > rule.conditionThresholdA,
                NovelReactionConditionType.AlignmentBelow => alignment < rule.conditionThresholdA,
                NovelReactionConditionType.AlignmentBetween => alignment >= rule.conditionThresholdA && alignment <= rule.conditionThresholdB,
                NovelReactionConditionType.StoryDefEquals => !rule.requiredStoryDefName.NullOrEmpty() && pawnStory == rule.requiredStoryDefName,
                _ => true
            };
        }
    }
}
