using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace RimNovelFramework
{
    public enum QuestEntryState { None, Ongoing, Ended }

    public class NovelPortraitOverrideSet : IExposable
    {
        public string defaultPortraitPath;
        public string lowAlignmentPortraitPath;
        public string highAlignmentPortraitPath;

        public NovelPortraitOverrideSet() { }

        public NovelPortraitOverrideSet(NovelPortraitOverrideSet other)
        {
            if (other == null) return;
            defaultPortraitPath = other.defaultPortraitPath;
            lowAlignmentPortraitPath = other.lowAlignmentPortraitPath;
            highAlignmentPortraitPath = other.highAlignmentPortraitPath;
        }

        public bool HasAnyPath =>
            !defaultPortraitPath.NullOrEmpty() ||
            !lowAlignmentPortraitPath.NullOrEmpty() ||
            !highAlignmentPortraitPath.NullOrEmpty();

        public string GetPathForTier(AlignmentTier tier) => tier switch
        {
            AlignmentTier.Low => !lowAlignmentPortraitPath.NullOrEmpty() ? lowAlignmentPortraitPath : defaultPortraitPath,
            AlignmentTier.High => !highAlignmentPortraitPath.NullOrEmpty() ? highAlignmentPortraitPath : defaultPortraitPath,
            _ => defaultPortraitPath
        };

        public void ExposeData()
        {
            Scribe_Values.Look(ref defaultPortraitPath, "defaultPortraitPath");
            Scribe_Values.Look(ref lowAlignmentPortraitPath, "lowAlignmentPortraitPath");
            Scribe_Values.Look(ref highAlignmentPortraitPath, "highAlignmentPortraitPath");
        }
    }

    public class NovelHistoryEntry : IExposable
    {
        public string targetThingID;
        public int daysPassed;
        public string dateLabel;
        public string speaker;
        public string text;
        public bool isChoice;

        public void ExposeData()
        {
            Scribe_Values.Look(ref targetThingID, "targetThingID");
            Scribe_Values.Look(ref daysPassed, "daysPassed");
            Scribe_Values.Look(ref dateLabel, "dateLabel");
            Scribe_Values.Look(ref speaker, "speaker");
            Scribe_Values.Look(ref text, "text");
            Scribe_Values.Look(ref isChoice, "isChoice");
        }
    }

    public class NovelDailyRandomCache : IExposable
    {
        public int day = -1;
        public string dialogueDefName;

        public void ExposeData()
        {
            Scribe_Values.Look(ref day, "day", -1);
            Scribe_Values.Look(ref dialogueDefName, "dialogueDefName");
        }
    }

    public class NovelQuestCompletionRecord : IExposable
    {
        public string questScriptDefName = string.Empty;
        public int succeededAtTick = -1;
        public int failedAtTick = -1;
        public bool everSucceeded;
        public bool everFailed;

        public void ExposeData()
        {
            Scribe_Values.Look(ref questScriptDefName, "questScriptDefName", string.Empty);
            Scribe_Values.Look(ref succeededAtTick, "succeededAtTick", -1);
            Scribe_Values.Look(ref failedAtTick, "failedAtTick", -1);
            Scribe_Values.Look(ref everSucceeded, "everSucceeded");
            Scribe_Values.Look(ref everFailed, "everFailed");
        }
    }

    public class WorldComponent_NovelTracker : WorldComponent
    {
        private const int QuestCheckIntervalTicks = GenDate.TicksPerHour * 3;

        public List<NovelHistoryEntry> historyEntries = new List<NovelHistoryEntry>();
        public NovelEditorRuntimeStore EditorStore { get; private set; } = new NovelEditorRuntimeStore();

        private Dictionary<string, float> alignments = new Dictionary<string, float>();
        private Dictionary<string, string> overrideFixedNames = new Dictionary<string, string>();
        private Dictionary<string, NovelPortraitOverrideSet> overridePortraitSets = new Dictionary<string, NovelPortraitOverrideSet>();
        private Dictionary<string, int> lastCasualDays = new Dictionary<string, int>();
        private Dictionary<string, NovelDailyRandomCache> dailyCasualCache = new Dictionary<string, NovelDailyRandomCache>();
        private Dictionary<string, List<string>> scopeFlags = new Dictionary<string, List<string>>();
        private Dictionary<string, NovelQuestCompletionRecord> questRecords = new Dictionary<string, NovelQuestCompletionRecord>();
        private Dictionary<string, List<string>> trackedNodeQuests = new Dictionary<string, List<string>>();
        private Dictionary<string, QuestEntryState> questEntryStates = new Dictionary<string, QuestEntryState>();
        private Dictionary<int, NovelDialogueDef> pendingJobDialogues = new Dictionary<int, NovelDialogueDef>();

        private readonly Dictionary<string, float> regrantCooldownDaysCache = new Dictionary<string, float>();
        private readonly Dictionary<string, List<NovelDialogueDef>> unlockedQuestCacheByScope = new Dictionary<string, List<NovelDialogueDef>>();
        private int lastQuestCheckTick = int.MinValue;

        public WorldComponent_NovelTracker(World world) : base(world) { }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(ref alignments, "alignments", LookMode.Value, LookMode.Value);
            Scribe_Collections.Look(ref overrideFixedNames, "overrideFixedNames", LookMode.Value, LookMode.Value);
            Scribe_Collections.Look(ref overridePortraitSets, "overridePortraitSets", LookMode.Value, LookMode.Deep);
            Scribe_Collections.Look(ref lastCasualDays, "lastCasualDays", LookMode.Value, LookMode.Value);
            Scribe_Collections.Look(ref dailyCasualCache, "dailyCasualCache", LookMode.Value, LookMode.Deep);
            Scribe_Collections.Look(ref scopeFlags, "scopeFlags", LookMode.Value, LookMode.Value);
            Scribe_Collections.Look(ref questRecords, "questRecords", LookMode.Value, LookMode.Deep);
            Scribe_Collections.Look(ref trackedNodeQuests, "trackedNodeQuests", LookMode.Value, LookMode.Value);
            Scribe_Collections.Look(ref questEntryStates, "questEntryStates", LookMode.Value, LookMode.Value);
            Scribe_Collections.Look(ref pendingJobDialogues, "pendingJobDialogues", LookMode.Value, LookMode.Def);
            Scribe_Collections.Look(ref historyEntries, "historyEntries", LookMode.Deep);

            NovelEditorRuntimeStore store = EditorStore;
            Scribe_Deep.Look(ref store, "editorStore");
            EditorStore = store;
        }

        public override void WorldComponentTick()
        {
            base.WorldComponentTick();
            int nowTick = Find.TickManager?.TicksGame ?? 0;
            if (lastQuestCheckTick == int.MinValue || (nowTick - lastQuestCheckTick) >= QuestCheckIntervalTicks)
                RefreshQuestEvaluations(nowTick);
        }

        // --- Story Scope, Overrides, Alignment & Flags ---

        public NovelStoryDef FindStoryDef(Pawn pawn, NovelDialogueDef activeDialogue = null)
        {
            Dictionary<string, NovelStoryDef> merged = GetMergedStoryDefs();
            if (!activeDialogue?.storyDefName.NullOrEmpty() == true && merged.TryGetValue(activeDialogue.storyDefName, out NovelStoryDef byName))
                return byName;

            return pawn == null ? null : merged.Values.FirstOrDefault(s => s.MatchesPawn(pawn));
        }

        public string GetStoryScopeKey(Pawn pawn)
        {
            if (pawn == null) return string.Empty;
            NovelStoryDef story = FindStoryDef(pawn);
            if (story == null || story.defName.NullOrEmpty()) return pawn.ThingID ?? string.Empty;
            return story.syncAcrossPawns ? $"Story:{story.defName}" : (pawn.ThingID ?? string.Empty);
        }

        public string GetOverrideFixedName(Pawn target, NovelDialogueDef activeDialogue = null, bool fallbackToStoryFixedName = true)
        {
            string key = GetStoryScopeKey(target);
            if (!key.NullOrEmpty() && overrideFixedNames != null &&
                overrideFixedNames.TryGetValue(key, out string name) && !name.NullOrEmpty())
                return name;

            return fallbackToStoryFixedName ? FindStoryDef(target, activeDialogue)?.fixedName : null;
        }

        public void SetOverrideFixedName(Pawn target, string name)
        {
            string key = GetStoryScopeKey(target);
            if (key.NullOrEmpty()) return;
            overrideFixedNames ??= new Dictionary<string, string>();
            if (name.NullOrEmpty()) overrideFixedNames.Remove(key);
            else overrideFixedNames[key] = name;
        }

        public NovelPortraitOverrideSet GetStoredOverridePortraitSet(Pawn target)
        {
            string key = GetStoryScopeKey(target);
            if (key.NullOrEmpty() || overridePortraitSets == null) return null;
            return overridePortraitSets.TryGetValue(key, out NovelPortraitOverrideSet set) && set != null
                ? new NovelPortraitOverrideSet(set)
                : null;
        }

        public void SetStoredOverridePortraitSet(Pawn target, NovelPortraitOverrideSet overrideSet)
        {
            string key = GetStoryScopeKey(target);
            if (key.NullOrEmpty()) return;
            overridePortraitSets ??= new Dictionary<string, NovelPortraitOverrideSet>();
            if (overrideSet == null || !overrideSet.HasAnyPath) overridePortraitSets.Remove(key);
            else overridePortraitSets[key] = new NovelPortraitOverrideSet(overrideSet);
        }

        public string ResolveDefaultPortraitPath(Pawn target, AlignmentTier tier, NovelDialogueDef activeDialogue = null)
        {
            NovelStoryDef story = FindStoryDef(target, activeDialogue);
            NovelPortraitOverrideSet storedSet = GetStoredOverridePortraitSet(target);

            string storyDefault = story?.defaultPortraitPath;
            string storyLow = !story?.lowAlignmentPortraitPath.NullOrEmpty() == true ? story.lowAlignmentPortraitPath : storyDefault;
            string storyHigh = !story?.highAlignmentPortraitPath.NullOrEmpty() == true ? story.highAlignmentPortraitPath : storyDefault;

            if (storedSet == null)
            {
                return tier switch
                {
                    AlignmentTier.Low => storyLow,
                    AlignmentTier.High => storyHigh,
                    _ => storyDefault
                };
            }

            // Stored portrait overrides take priority per alignment tier before falling back to story defaults.
            string overriddenDefault = !storedSet.defaultPortraitPath.NullOrEmpty() ? storedSet.defaultPortraitPath : storyDefault;
            return tier switch
            {
                AlignmentTier.Low => !storedSet.lowAlignmentPortraitPath.NullOrEmpty()
                    ? storedSet.lowAlignmentPortraitPath
                    : (!story?.lowAlignmentPortraitPath.NullOrEmpty() == true ? story.lowAlignmentPortraitPath : overriddenDefault),
                AlignmentTier.High => !storedSet.highAlignmentPortraitPath.NullOrEmpty()
                    ? storedSet.highAlignmentPortraitPath
                    : (!story?.highAlignmentPortraitPath.NullOrEmpty() == true ? story.highAlignmentPortraitPath : overriddenDefault),
                _ => overriddenDefault
            };
        }

        public string GetStoryTargetDisplayName(Pawn target, NovelDialogueDef activeDialogue = null)
        {
            string overridden = GetOverrideFixedName(target, activeDialogue);
            if (!overridden.NullOrEmpty()) return overridden;
            if (!target?.LabelShort.NullOrEmpty() == true) return target.LabelShort;
            return "RimNovel.UI_DefaultTarget".Translate().ToString();
        }

        internal static bool MatchesStoryDef(NovelDialogueDef def, string storyDefName)
        {
            if (def == null || storyDefName.NullOrEmpty()) return false;
            if (def.storyDefName.NullOrEmpty())
            {
                Log.Error($"[RimNovelFramework] NovelDialogueDef '{def.defName}' has empty storyDefName.");
                return false;
            }
            return def.storyDefName == storyDefName;
        }

        public float GetAlignment(Pawn pawn, float defaultValue = 0f)
        {
            string key = GetStoryScopeKey(pawn);
            if (key.NullOrEmpty()) return defaultValue;
            if (!alignments.TryGetValue(key, out float val))
                alignments[key] = val = FindStoryDef(pawn)?.initialAlignment ?? defaultValue;
            return val;
        }

        public void ModifyAlignment(Pawn pawn, float delta)
        {
            string key = GetStoryScopeKey(pawn);
            if (Mathf.Approximately(delta, 0f) || key.NullOrEmpty()) return;
            alignments[key] = Mathf.Clamp(GetAlignment(pawn) + delta, -100f, 100f);
        }

        public AlignmentTier GetAlignmentTier(Pawn pawn)
        {
            float val = GetAlignment(pawn);
            NovelStoryDef story = FindStoryDef(pawn);
            if (val < (story?.lowAlignmentMax ?? -30f)) return AlignmentTier.Low;
            if (val > (story?.highAlignmentMin ?? 30f)) return AlignmentTier.High;
            return AlignmentTier.Mid;
        }

        public string GetStoryAlignmentLabel(Pawn target, NovelDialogueDef activeDialogue = null)
        {
            string key = FindStoryDef(target, activeDialogue)?.alignmentLabel;
            if (!key.NullOrEmpty()) return key.CanTranslate() ? key.Translate().ToString() : key;
            string fallbackKey = "RimNovel.UI_AlignmentName".CanTranslate() ? "RimNovel.UI_AlignmentName" : "RimNovel.UI_AlignmentLabel";
            return fallbackKey.Translate().ToString();
        }

        public string GetStoryAlignmentTierLabel(Pawn target, AlignmentTier tier, NovelDialogueDef activeDialogue = null)
        {
            if (tier == AlignmentTier.Any) return "RimNovel.Alignment_Any".Translate().ToString();
            NovelStoryDef story = FindStoryDef(target, activeDialogue);
            string label = tier switch
            {
                AlignmentTier.Low => story?.lowAlignmentLabel,
                AlignmentTier.Mid => story?.midAlignmentLabel,
                AlignmentTier.High => story?.highAlignmentLabel,
                _ => null
            };
            if (!label.NullOrEmpty()) return label.CanTranslate() ? label.Translate().ToString() : label;
            string fallback = tier switch
            {
                AlignmentTier.Low => "RimNovel.Alignment_Low",
                AlignmentTier.Mid => "RimNovel.Alignment_Mid",
                AlignmentTier.High => "RimNovel.Alignment_High",
                _ => "RimNovel.Tier_Any"
            };
            return fallback.Translate().ToString();
        }

        public bool HasDialogueFlag(Pawn pawn, string flag) => !flag.NullOrEmpty() && (GetOrInitFlags(pawn)?.Contains(flag) ?? false);

        public void SetDialogueFlag(Pawn pawn, string flag)
        {
            if (flag.NullOrEmpty()) return;
            List<string> list = GetOrInitFlags(pawn);
            if (list != null && !list.Contains(flag)) list.Add(flag);
        }

        public void ClearDialogueFlag(Pawn pawn, string flag)
        {
            if (!flag.NullOrEmpty()) GetOrInitFlags(pawn)?.Remove(flag);
        }

        private static Dictionary<string, NovelStoryDef> GetMergedStoryDefs()
        {
            var merged = new Dictionary<string, NovelStoryDef>();
            foreach (NovelStoryDef def in DefDatabase<NovelStoryDef>.AllDefsListForReading)
                if (!def?.defName.NullOrEmpty() == true) merged[def.defName] = def;
            foreach (var kv in GlobalNovelAuthoringStore.CompiledStoryDefs)
                if (!kv.Value?.defName.NullOrEmpty() == true) merged[kv.Value.defName] = kv.Value;
            return merged;
        }

        private List<string> GetOrInitFlags(Pawn pawn)
        {
            string key = GetStoryScopeKey(pawn);
            if (key.NullOrEmpty()) return null;
            if (!scopeFlags.TryGetValue(key, out List<string> list) || list == null)
            {
                list = new List<string>();
                if (FindStoryDef(pawn)?.initialFlags is { } initFlags)
                    foreach (string f in initFlags)
                        if (!f.NullOrEmpty() && !list.Contains(f)) list.Add(f);
                scopeFlags[key] = list;
            }
            return list;
        }

        // --- Casual Chat & Dialogue Lookup ---

        public bool CanCasualChatToday(Pawn pawn)
        {
            string key = GetStoryScopeKey(pawn);
            if (key.NullOrEmpty()) return false;
            int cooldown = FindStoryDef(pawn)?.casualCooldownDays ?? 1;
            return cooldown <= 0 || !lastCasualDays.TryGetValue(key, out int lastDay) || (GenDate.DaysPassed - lastDay) >= cooldown;
        }

        public void RecordCasualChat(Pawn pawn)
        {
            string key = GetStoryScopeKey(pawn);
            if (!key.NullOrEmpty()) lastCasualDays[key] = GenDate.DaysPassed;
        }

        public NovelOverheadState GetOverheadState(Pawn pawn) =>
            (pawn == null || pawn.Dead || pawn.Downed || !pawn.Spawned)
                ? NovelOverheadState.None
                : (CanCasualChatToday(pawn) ? NovelOverheadState.CasualOrSide : NovelOverheadState.None);

        public NovelDialogueDef GetStartDialogueForPawn(Pawn target)
        {
            NovelStoryDef story = FindStoryDef(target);
            return story == null || story.defName.NullOrEmpty()
                ? null
                : QueryStoryDefs(story.defName, d => d.nodeKind is RootHub).FirstOrDefault();
        }

        public NovelDialogueDef GetRandomCasualDialogue(Pawn target, string topicFilter)
        {
            if (target == null) return null;
            NovelStoryDef story = FindStoryDef(target);
            if (story == null || story.defName.NullOrEmpty()) return null;

            string normTopic = topicFilter == null ? null : TopicCategoryHelper.Normalize(topicFilter);
            if (normTopic != null && string.IsNullOrWhiteSpace(normTopic)) return null;

            int today = GenDate.DaysPassed;
            float alignment = GetAlignment(target);
            string scope = GetStoryScopeKey(target);
            string cacheKey = normTopic == null ? $"{scope}_CasualPool_{story.defName}" : $"{scope}_Topic_{story.defName}_{normTopic}";

            bool MatchesCasual(NovelDialogueDef d) =>
                d?.nodeKind is CasualEntryNode casual &&
                casual.MatchesCandidate(story.defName, alignment, normTopic, flag => HasDialogueFlag(target, flag));

            if (dailyCasualCache.TryGetValue(cacheKey, out NovelDailyRandomCache cached) &&
                cached?.day == today && !cached.dialogueDefName.NullOrEmpty())
            {
                NovelDialogueDef cachedDef = EditorStore.GetCompiledDialogueDef(cached.dialogueDefName);
                if (cachedDef != null && MatchesStoryDef(cachedDef, story.defName) && MatchesCasual(cachedDef))
                    return cachedDef;
            }

            List<NovelDialogueDef> candidates = QueryStoryDefs(story.defName, MatchesCasual).ToList();
            if (candidates.NullOrEmpty()) return null;

            NovelDialogueDef picked = candidates.RandomElement();
            dailyCasualCache[cacheKey] = new NovelDailyRandomCache { day = today, dialogueDefName = picked.defName };
            return picked;
        }

        private IEnumerable<NovelDialogueDef> QueryStoryDefs(string storyDefName, Func<NovelDialogueDef, bool> predicate) =>
            EditorStore.GetAllEffectiveDefs().Where(d => MatchesStoryDef(d, storyDefName) && predicate(d));

        // --- Quest Entries & Regrant Cooldowns ---

        public void RefreshQuestEvaluations(int? currentTick = null)
        {
            int nowTick = currentTick ?? (Find.TickManager?.TicksGame ?? 0);
            lastQuestCheckTick = nowTick;
            unlockedQuestCacheByScope.Clear();
            if (Find.Maps == null) return;

            var visitedScopes = new HashSet<string>();
            foreach (Map map in Find.Maps)
            {
                foreach (Pawn pawn in map.mapPawns?.AllPawnsSpawned ?? Enumerable.Empty<Pawn>())
                {
                    if (pawn == null || pawn.Dead || pawn.Downed) continue;
                    NovelStoryDef story = FindStoryDef(pawn);
                    if (story == null || story.defName.NullOrEmpty()) continue;
                    string scope = GetStoryScopeKey(pawn);
                    if (visitedScopes.Add(scope))
                        unlockedQuestCacheByScope[scope] = EvaluateUnlockedQuests(pawn, story.defName, nowTick);
                }
            }
        }

        public QuestEntryState GetQuestEntryState(Pawn target, string dialogueDefName) =>
            target == null || dialogueDefName.NullOrEmpty()
                ? QuestEntryState.None
                : (questEntryStates.TryGetValue(BuildQuestEntryKey(target, dialogueDefName), out QuestEntryState st) ? st : QuestEntryState.None);

        public void SetQuestEntryState(Pawn target, string dialogueDefName, QuestEntryState state)
        {
            if (target != null && !dialogueDefName.NullOrEmpty())
                questEntryStates[BuildQuestEntryKey(target, dialogueDefName)] = state;
        }

        public void TrackNodeQuest(Pawn target, string dialogueDefName, string questScriptDefName)
        {
            if (target == null || dialogueDefName.NullOrEmpty() || questScriptDefName.NullOrEmpty()) return;
            string key = BuildQuestEntryKey(target, dialogueDefName);
            if (!trackedNodeQuests.TryGetValue(key, out List<string> list) || list == null)
                trackedNodeQuests[key] = list = new List<string>();
            if (!list.Contains(questScriptDefName)) list.Add(questScriptDefName);
        }

        public HashSet<string> GetBlockingQuests(Pawn target, NovelDialogueDef def)
        {
            var result = new HashSet<string>();
            if (def == null) return result;

            if (def.nodeKind is QuestEntryNode { blockIfActiveQuests: { } blocked })
                foreach (QuestScriptDef q in blocked)
                    if (!q?.defName.NullOrEmpty() == true) result.Add(q.defName);

            if (def.options != null)
                foreach (NovelDialogueOption opt in def.options)
                    if (!opt?.questScriptDefName.NullOrEmpty() == true) result.Add(opt.questScriptDefName);

            if (target != null && !def.defName.NullOrEmpty() &&
                trackedNodeQuests.TryGetValue(BuildQuestEntryKey(target, def.defName), out List<string> list) && list != null)
                foreach (string q in list)
                    if (!q.NullOrEmpty()) result.Add(q);

            return result;
        }

        public static bool HasActiveQuest(IEnumerable<string> questScriptDefNames)
        {
            if (questScriptDefNames == null || Find.QuestManager?.QuestsListForReading == null) return false;
            var set = new HashSet<string>(questScriptDefNames.Where(q => !q.NullOrEmpty()));
            return set.Count > 0 && Find.QuestManager.QuestsListForReading.Any(q =>
                q != null && !q.Historical && q.root != null && set.Contains(q.root.defName));
        }

        public void RecordQuestOutcome(Quest quest, QuestEndOutcome outcome)
        {
            if (quest?.root?.defName.NullOrEmpty() != false) return;
            bool isSuccess = outcome == QuestEndOutcome.Success;
            bool isFail = outcome == QuestEndOutcome.Fail || outcome == QuestEndOutcome.InvalidPreAcceptance;
            if (!isSuccess && !isFail) return;

            string defName = quest.root.defName;
            int nowTick = Find.TickManager?.TicksGame ?? 0;
            if (!questRecords.TryGetValue(defName, out NovelQuestCompletionRecord rec) || rec == null)
                questRecords[defName] = rec = new NovelQuestCompletionRecord { questScriptDefName = defName };

            if (isSuccess) { rec.everSucceeded = true; rec.succeededAtTick = nowTick; }
            else { rec.everFailed = true; rec.failedAtTick = nowTick; }

            foreach (var kv in trackedNodeQuests)
                if (kv.Value?.Contains(defName) == true && !HasActiveQuest(kv.Value))
                    questEntryStates[kv.Key] = QuestEntryState.Ended;

            unlockedQuestCacheByScope.Clear();
        }

        public bool CanUnlockQuestEntry(Pawn target, NovelDialogueDef def, int? currentTick = null)
        {
            if (target == null || def?.nodeKind is not QuestEntryNode questNode) return false;

            int nowTick = currentTick ?? (Find.TickManager?.TicksGame ?? 0);
            HashSet<string> blocking = GetBlockingQuests(target, def);
            bool hasActiveBlockingQuest = blocking.Count > 0 && HasActiveQuest(blocking);
            bool cooldownSatisfied = IsRegrantCooldownSatisfied(GetStoryScopeKey(target), questNode, blocking, hasActiveBlockingQuest, nowTick);

            return questNode.CanUnlock(
                daysPassed: GenDate.DaysPassed,
                nowTick: nowTick,
                alignment: GetAlignment(target),
                hasActiveBlockingQuest: hasActiveBlockingQuest,
                hasFlag: flag => HasDialogueFlag(target, flag),
                tryGetQuestEndedTick: TryGetQuestEndedTick,
                isBlockingQuestCooldownSatisfied: cooldownSatisfied);
        }

        public List<NovelDialogueDef> GetUnlockedQuestEntriesForPawn(Pawn target)
        {
            if (target == null) return new List<NovelDialogueDef>();
            NovelStoryDef story = FindStoryDef(target);
            if (story == null || story.defName.NullOrEmpty()) return new List<NovelDialogueDef>();

            int nowTick = Find.TickManager?.TicksGame ?? 0;
            if (lastQuestCheckTick == int.MinValue || (nowTick - lastQuestCheckTick) >= QuestCheckIntervalTicks)
                RefreshQuestEvaluations(nowTick);

            string scope = GetStoryScopeKey(target);
            if (unlockedQuestCacheByScope.TryGetValue(scope, out List<NovelDialogueDef> cached))
                return cached;

            List<NovelDialogueDef> evaluated = EvaluateUnlockedQuests(target, story.defName, nowTick);
            unlockedQuestCacheByScope[scope] = evaluated;
            return evaluated;
        }

        private string BuildQuestEntryKey(Pawn target, string dialogueDefName) =>
            $"{GetStoryScopeKey(target)}::{dialogueDefName}";

        private List<NovelDialogueDef> EvaluateUnlockedQuests(Pawn target, string storyDefName, int nowTick) =>
            QueryStoryDefs(storyDefName, d => d?.nodeKind is QuestEntryNode && CanUnlockQuestEntry(target, d, nowTick)).ToList();

        private bool IsRegrantCooldownSatisfied(
            string scopeKey,
            QuestEntryNode questNode,
            IEnumerable<string> blockingQuestDefNames,
            bool hasActiveBlockingQuest,
            int nowTick)
        {
            if (questNode == null || blockingQuestDefNames == null || hasActiveBlockingQuest) return true;

            foreach (string qDefName in blockingQuestDefNames)
            {
                if (qDefName.NullOrEmpty() || !questRecords.TryGetValue(qDefName, out NovelQuestCompletionRecord rec) || rec == null)
                    continue;

                bool hasSucc = rec.everSucceeded && rec.succeededAtTick >= 0;
                bool hasFail = rec.everFailed && rec.failedAtTick >= 0;
                if (!hasSucc && !hasFail) continue;

                // Evaluate whichever outcome happened most recently.
                bool latestIsSuccess = hasSucc && (!hasFail || rec.succeededAtTick >= rec.failedAtTick);
                bool allow = latestIsSuccess ? questNode.grantAgainIfActiveQuestsOnSuccess : questNode.grantAgainIfActiveQuestsOnFailure;
                if (!allow) return false;

                int endedTick = latestIsSuccess ? rec.succeededAtTick : rec.failedAtTick;
                FloatRange range = latestIsSuccess ? questNode.daysUntilGrantAgainOnSuccess : questNode.daysUntilGrantAgainOnFailure;
                string outcomeTag = latestIsSuccess ? "Succ" : "Fail";
                string key = $"{scopeKey}::{qDefName}::{outcomeTag}::{endedTick}";

                int waitTicks = Mathf.RoundToInt(GetOrRollRegrantDays(key, range) * GenDate.TicksPerDay);
                if ((nowTick - endedTick) < waitTicks) return false;
            }

            return true;
        }

        private float GetOrRollRegrantDays(string cacheKey, FloatRange range)
        {
            float min = Mathf.Max(0f, range.min);
            float max = Mathf.Max(min, range.max);
            if (Mathf.Approximately(min, max)) return min;

            if (!regrantCooldownDaysCache.TryGetValue(cacheKey, out float days))
            {
                days = Rand.RangeInclusive(Mathf.FloorToInt(min), Mathf.CeilToInt(max));
                regrantCooldownDaysCache[cacheKey] = days;
            }
            return days;
        }

        private (bool found, int endedTick) TryGetQuestEndedTick(string questScriptDefName, bool requireSuccess)
        {
            if (questScriptDefName.NullOrEmpty()) return (false, -1);

            if (questRecords.TryGetValue(questScriptDefName, out NovelQuestCompletionRecord rec) && rec != null)
            {
                if (requireSuccess && rec.everSucceeded && rec.succeededAtTick >= 0) return (true, rec.succeededAtTick);
                if (!requireSuccess && rec.everFailed && rec.failedAtTick >= 0) return (true, rec.failedAtTick);
            }

            QuestState targetState = requireSuccess ? QuestState.EndedSuccess : QuestState.EndedFailed;
            Quest q = Find.QuestManager?.QuestsListForReading?.FirstOrDefault(x => x != null && x.root?.defName == questScriptDefName && x.State == targetState);
            if (q == null) return (false, -1);

            int endedTick = q.cleanupTick > 0 ? q.cleanupTick : (Find.TickManager?.TicksGame ?? 0);
            questRecords[questScriptDefName] = new NovelQuestCompletionRecord
            {
                questScriptDefName = questScriptDefName,
                everSucceeded = requireSuccess,
                succeededAtTick = requireSuccess ? endedTick : -1,
                everFailed = !requireSuccess,
                failedAtTick = !requireSuccess ? endedTick : -1
            };
            return (true, endedTick);
        }

        // --- Job Handoff & Dialogue History ---

        public void RegisterJobTalk(int jobLoadID, NovelDialogueDef dialogue)
        {
            if (jobLoadID >= 0 && dialogue != null) pendingJobDialogues[jobLoadID] = dialogue;
        }

        public NovelDialogueDef ConsumeJobDialogue(int jobLoadID)
        {
            if (!pendingJobDialogues.TryGetValue(jobLoadID, out NovelDialogueDef dialogue)) return null;
            pendingJobDialogues.Remove(jobLoadID);
            return dialogue;
        }

        public List<NovelHistoryEntry> GetHistoryEntries(Pawn targetFilter = null) =>
            targetFilter == null ? historyEntries : historyEntries.Where(e => e.targetThingID == targetFilter.ThingID).ToList();

        public NovelHistoryEntry RecordHistoryEntry(Pawn target, string speaker, string text)
        {
            if (text.NullOrEmpty()) return null;
            string targetId = target?.ThingID ?? string.Empty;
            string safeSpeaker = speaker ?? string.Empty;
            int days = GenDate.DaysPassed;

            NovelHistoryEntry last = historyEntries.LastOrDefault();
            if (last != null && !last.isChoice && last.targetThingID == targetId &&
                last.daysPassed == days && last.speaker == safeSpeaker && last.text == text)
                return null;

            return AppendHistoryEntry(targetId, safeSpeaker, text, isChoice: false, target);
        }

        public NovelHistoryEntry RecordChoiceEntry(Pawn target, string initiatorName, string optionLabel) =>
            optionLabel.NullOrEmpty()
                ? null
                : AppendHistoryEntry(target?.ThingID ?? string.Empty, initiatorName.NullOrEmpty() ? "Player" : initiatorName, $"▶ {optionLabel}", isChoice: true, target);

        public void TrimHistoryToCount(int targetCount)
        {
            int clamped = Mathf.Max(0, targetCount);
            if (clamped < historyEntries.Count)
                historyEntries.RemoveRange(clamped, historyEntries.Count - clamped);
        }

        public void RemoveHistoryEntries(IEnumerable<NovelHistoryEntry> entriesToRemove)
        {
            if (entriesToRemove == null) return;
            var set = new HashSet<NovelHistoryEntry>(entriesToRemove);
            if (set.Count > 0) historyEntries.RemoveAll(e => set.Contains(e));
        }

        private NovelHistoryEntry AppendHistoryEntry(string targetId, string speaker, string text, bool isChoice, Pawn target)
        {
            long ticksAbs = Find.TickManager?.TicksAbs ?? 0L;
            Map map = target?.Map ?? Find.CurrentMap;
            Vector2 loc = map != null ? Find.WorldGrid.LongLatOf(map.Tile) : Vector2.zero;

            var entry = new NovelHistoryEntry
            {
                targetThingID = targetId,
                daysPassed = GenDate.DaysPassed,
                dateLabel = GenDate.DateReadoutStringAt(ticksAbs, loc),
                speaker = speaker,
                text = text,
                isChoice = isChoice
            };
            historyEntries.Add(entry);
            return entry;
        }
    }
}
