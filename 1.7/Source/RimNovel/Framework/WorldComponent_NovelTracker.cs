using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace RimNovelFramework
{
    // Tracks whether quests linked to a StoryEntry node are currently active or have concluded
    public enum StoryEntryQuestOutcomeState
    {
        None, Ongoing, Ended
    }

    // --- Serializable Records & Caches ---

    // Single dialogue line or player choice recorded for the backlog UI
    public class NovelHistoryEntry : IExposable
    {
        public string targetThingID;
        public int daysPassed;
        public string dateLabel;
        public string speaker;
        public string text;
        public bool isChoice = false;

        public void ExposeData()
        {
            Scribe_Values.Look(ref targetThingID, "targetThingID");
            Scribe_Values.Look(ref daysPassed, "daysPassed", 0);
            Scribe_Values.Look(ref dateLabel, "dateLabel");
            Scribe_Values.Look(ref speaker, "speaker");
            Scribe_Values.Look(ref text, "text");
            Scribe_Values.Look(ref isChoice, "isChoice", false);
        }
    }

    // Caches the picked CasualEntry defName for a given day and scope so daily chats stay consistent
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

    // Persists quest success/failure timestamps across save/load cycles for cooldown checks
    public class NovelQuestCompletionRecord : IExposable
    {
        public string questScriptDefName = string.Empty;
        public int succeededAtTick = -1;
        public int failedAtTick = -1;
        public bool everSucceeded = false;
        public bool everFailed = false;

        public void ExposeData()
        {
            Scribe_Values.Look(ref questScriptDefName, "questScriptDefName", string.Empty);
            Scribe_Values.Look(ref succeededAtTick, "succeededAtTick", -1);
            Scribe_Values.Look(ref failedAtTick, "failedAtTick", -1);
            Scribe_Values.Look(ref everSucceeded, "everSucceeded", false);
            Scribe_Values.Look(ref everFailed, "everFailed", false);
        }
    }

    // --- World Tracker ---

    // Central save-state tracker for alignments, dialogue flags, quest progression, and dialogue history
    public class WorldComponent_NovelTracker : WorldComponent
    {
        // --- Tracked State & Editor Store ---

        private Dictionary<string, float> pawnAlignments = new Dictionary<string, float>();
        private Dictionary<string, int> lastCasualChatDay = new Dictionary<string, int>();
        private Dictionary<string, NovelDailyRandomCache> dailyRandomDialogues = new Dictionary<string, NovelDailyRandomCache>();

        // Keyed by story scope key so flags can be isolated per pawn or shared across synced pawns
        private Dictionary<string, List<string>> scopeDialogueFlags = new Dictionary<string, List<string>>();

        private Dictionary<string, NovelQuestCompletionRecord> questCompletionRecords = new Dictionary<string, NovelQuestCompletionRecord>();

        // Keyed as "<scopeKey>::<dialogueDefName>" to track quests spawned or candidates per StoryEntry
        private Dictionary<string, List<string>> storyEntryPossibleSpawnQuests = new Dictionary<string, List<string>>();
        private Dictionary<string, StoryEntryQuestOutcomeState> storyEntryOutcomeState = new Dictionary<string, StoryEntryQuestOutcomeState>();

        // Transient handshake map linking active talk job loadIDs to their target dialogue Def
        private Dictionary<int, NovelDialogueDef> pendingJobDialogues = new Dictionary<int, NovelDialogueDef>();

        private List<NovelHistoryEntry> historyEntries = new List<NovelHistoryEntry>();

        public NovelEditorRuntimeStore EditorStore { get; private set; } = new NovelEditorRuntimeStore();

        public WorldComponent_NovelTracker(World world) : base(world) { }

        // --- Story Resolution & Scope Keys ---

        // Merges XML NovelStoryDefs with runtime-compiled editor StoryDefs, preferring editor overrides by defName
        private IEnumerable<NovelStoryDef> GetAllStoryDefs()
        {
            var dict = new Dictionary<string, NovelStoryDef>();

            foreach (NovelStoryDef def in DefDatabase<NovelStoryDef>.AllDefsListForReading)
            {
                if (def != null && !def.defName.NullOrEmpty())
                    dict[def.defName] = def;
            }

            if (EditorStore?.compiledStoryDefs != null)
            {
                foreach (var kv in EditorStore.compiledStoryDefs)
                {
                    if (kv.Value != null && !kv.Value.defName.NullOrEmpty())
                        dict[kv.Value.defName] = kv.Value;
                }
            }

            return dict.Values;
        }

        // Resolves NovelStoryDef by activeDialogue.storyDefName, or by PawnKindDef > RaceThingDef > specificPawnThingID
        public NovelStoryDef FindStoryDef(Pawn pawn, NovelDialogueDef activeDialogue = null)
        {
            List<NovelStoryDef> allStories = GetAllStoryDefs().ToList();

            if (!activeDialogue?.storyDefName.NullOrEmpty() == true)
            {
                NovelStoryDef byDefName = allStories.FirstOrDefault(s => s != null && s.defName == activeDialogue.storyDefName);
                if (byDefName != null) return byDefName;
            }

            if (pawn == null) return null;

            if (pawn.kindDef != null)
            {
                NovelStoryDef byKind = allStories.FirstOrDefault(s =>
                    s != null && !s.defName.NullOrEmpty() &&
                    s.pawnKindDefs != null && s.pawnKindDefs.Contains(pawn.kindDef));
                if (byKind != null) return byKind;
            }

            if (pawn.def != null)
            {
                NovelStoryDef byRace = allStories.FirstOrDefault(s =>
                    s != null && !s.defName.NullOrEmpty() &&
                    s.raceThingDefs != null && s.raceThingDefs.Contains(pawn.def));
                if (byRace != null) return byRace;
            }

            if (!pawn.ThingID.NullOrEmpty())
            {
                NovelStoryDef bySpecificPawn = allStories.FirstOrDefault(s =>
                    s != null && !s.defName.NullOrEmpty() &&
                    !s.specificPawnThingID.NullOrEmpty() && s.specificPawnThingID == pawn.ThingID);
                if (bySpecificPawn != null) return bySpecificPawn;
            }

            return null;
        }

        // Applies NovelStoryDef.fixedName when present; otherwise falls back to pawn LabelShort
        public string GetTargetDisplayName(Pawn target, NovelDialogueDef activeDialogue = null)
        {
            NovelStoryDef story = FindStoryDef(target, activeDialogue);
            if (!story?.fixedName.NullOrEmpty() == true)
                return story.fixedName;

            if (target != null && !target.LabelShort.NullOrEmpty())
                return target.LabelShort;

            return "RimNovel.UI_DefaultTarget".Translate().ToString();
        }

        // Returns shared Story key when syncAcrossPawns is enabled, otherwise pawn ThingID
        public string GetStoryScopeKey(Pawn pawn)
        {
            if (pawn == null) return string.Empty;
            NovelStoryDef story = FindStoryDef(pawn);
            if (story == null || story.defName.NullOrEmpty())
                return pawn.ThingID ?? string.Empty;

            return story.syncAcrossPawns ? $"Story:{story.defName}" : (pawn.ThingID ?? string.Empty);
        }

        internal bool MatchesStoryDef(NovelDialogueDef def, string storyDefName)
        {
            if (def == null || storyDefName.NullOrEmpty()) return false;
            if (def.storyDefName.NullOrEmpty())
            {
                Log.Error($"[RimNovelFramework] NovelDialogueDef '{def.defName}' has empty storyDefName.");
                return false;
            }
            return def.storyDefName == storyDefName;
        }

        // --- Alignment, Labels & Cooldowns ---

        public float GetAlignment(Pawn pawn, float defaultValue = 0f)
        {
            string key = GetStoryScopeKey(pawn);
            if (key.NullOrEmpty()) return defaultValue;

            if (!pawnAlignments.TryGetValue(key, out float val))
            {
                val = FindStoryDef(pawn)?.defaultAlignment ?? defaultValue;
                pawnAlignments[key] = val;
            }
            return val;
        }

        public void ModifyAlignment(Pawn pawn, float delta)
        {
            string key = GetStoryScopeKey(pawn);
            if (Mathf.Approximately(delta, 0f) || key.NullOrEmpty()) return;
            pawnAlignments[key] = Mathf.Clamp(GetAlignment(pawn) + delta, -100f, 100f);
        }

        public NovelAlignmentTier GetAlignmentTier(Pawn pawn)
        {
            float val = GetAlignment(pawn);
            NovelStoryDef story = FindStoryDef(pawn);
            float neg = story?.negativeThreshold ?? -30f;
            float pos = story?.positiveThreshold ?? 30f;

            if (val < neg) return NovelAlignmentTier.Negative;
            if (val > pos) return NovelAlignmentTier.Positive;
            return NovelAlignmentTier.Neutral;
        }

        public string GetStoryAlignmentLabel(Pawn target, NovelDialogueDef activeDialogue = null)
        {
            string key = FindStoryDef(target, activeDialogue)?.alignmentLabelKey;
            if (!key.NullOrEmpty() && key.CanTranslate())
                return key.Translate().ToString();

            return "RimNovel.UI_AlignmentName".CanTranslate()
                ? "RimNovel.UI_AlignmentName".Translate().ToString()
                : "RimNovel.UI_AlignmentLabel".Translate().ToString();
        }

        public string GetStoryTierLabel(Pawn target, NovelAlignmentTier tier, NovelDialogueDef activeDialogue = null)
        {
            if (tier == NovelAlignmentTier.Any)
                return "RimNovel.Tier_Any".Translate().ToString();

            NovelStoryDef story = FindStoryDef(target, activeDialogue);
            string key = tier switch
            {
                NovelAlignmentTier.Negative => story?.negativeTierKey,
                NovelAlignmentTier.Neutral => story?.neutralTierKey,
                NovelAlignmentTier.Positive => story?.positiveTierKey,
                _ => null
            };

            if (!key.NullOrEmpty() && key.CanTranslate())
                return key.Translate().ToString();

            string fallback = tier switch
            {
                NovelAlignmentTier.Negative => "RimNovel.Tier_Negative",
                NovelAlignmentTier.Neutral => "RimNovel.Tier_Neutral",
                NovelAlignmentTier.Positive => "RimNovel.Tier_Positive",
                _ => "RimNovel.Tier_Any"
            };
            return fallback.Translate().ToString();
        }

        public bool CanCasualChatToday(Pawn pawn)
        {
            string key = GetStoryScopeKey(pawn);
            if (key.NullOrEmpty()) return false;

            int cooldown = FindStoryDef(pawn)?.casualCooldownDays ?? 1;
            if (cooldown <= 0) return true;

            return !lastCasualChatDay.TryGetValue(key, out int lastDay) || (GenDate.DaysPassed - lastDay) >= cooldown;
        }

        public void RecordCasualChat(Pawn pawn)
        {
            string key = GetStoryScopeKey(pawn);
            if (!key.NullOrEmpty())
                lastCasualChatDay[key] = GenDate.DaysPassed;
        }

        public NovelOverheadState GetOverheadState(Pawn pawn)
        {
            if (pawn == null || pawn.Dead || pawn.Downed || !pawn.Spawned)
                return NovelOverheadState.None;

            return CanCasualChatToday(pawn) ? NovelOverheadState.CasualOrSide : NovelOverheadState.None;
        }

        // --- Dialogue Flags ---

        // Lazily initializes a scope's flag list using initialFlags from its matched NovelStoryDef
        private List<string> GetOrInitFlags(Pawn pawn)
        {
            string key = GetStoryScopeKey(pawn);
            if (key.NullOrEmpty()) return null;

            if (!scopeDialogueFlags.TryGetValue(key, out List<string> list) || list == null)
            {
                list = new List<string>();
                NovelStoryDef story = FindStoryDef(pawn);
                if (story?.initialFlags != null)
                {
                    foreach (string f in story.initialFlags)
                        if (!f.NullOrEmpty() && !list.Contains(f)) list.Add(f);
                }
                scopeDialogueFlags[key] = list;
            }
            return list;
        }

        public bool HasDialogueFlag(Pawn pawn, string flag)
        {
            if (flag.NullOrEmpty()) return false;
            List<string> list = GetOrInitFlags(pawn);
            return list != null && list.Contains(flag);
        }

        public void SetDialogueFlag(Pawn pawn, string flag)
        {
            if (flag.NullOrEmpty()) return;
            List<string> list = GetOrInitFlags(pawn);
            if (list != null && !list.Contains(flag)) list.Add(flag);
        }

        public void ClearDialogueFlag(Pawn pawn, string flag)
        {
            if (flag.NullOrEmpty()) return;
            GetOrInitFlags(pawn)?.Remove(flag);
        }

        public bool MatchesDialogueFlags(Pawn pawn, string requiredFlag, string forbiddenFlag)
        {
            if (!requiredFlag.NullOrEmpty() && !HasDialogueFlag(pawn, requiredFlag)) return false;
            if (!forbiddenFlag.NullOrEmpty() && HasDialogueFlag(pawn, forbiddenFlag)) return false;
            return true;
        }

        // --- Story Entry Quest Prerequisites & Lifecycle ---

        public void RegisterStoryEntryPossibleQuest(Pawn target, string dialogueDefName, string questScriptDefName)
        {
            if (target == null || dialogueDefName.NullOrEmpty() || questScriptDefName.NullOrEmpty()) return;
            string key = $"{GetStoryScopeKey(target)}::{dialogueDefName}";
            if (!storyEntryPossibleSpawnQuests.TryGetValue(key, out List<string> list) || list == null)
                storyEntryPossibleSpawnQuests[key] = list = new List<string>();
            if (!list.Contains(questScriptDefName))
                list.Add(questScriptDefName);
        }

        public HashSet<string> GetPossibleSpawnQuestsForStoryEntry(Pawn target, NovelDialogueDef def)
        {
            var result = new HashSet<string>();
            if (def == null) return result;

            if (def.nodeRole is StoryEntryRole entryRole && entryRole.candidateSpawnQuests != null)
            {
                foreach (string q in entryRole.candidateSpawnQuests)
                    if (!q.NullOrEmpty()) result.Add(q);
            }

            if (def.options != null)
            {
                foreach (NovelDialogueOption opt in def.options)
                    if (opt != null && !opt.questScriptDefName.NullOrEmpty()) result.Add(opt.questScriptDefName);
            }

            if (target != null && !def.defName.NullOrEmpty() &&
                storyEntryPossibleSpawnQuests.TryGetValue($"{GetStoryScopeKey(target)}::{def.defName}", out List<string> list) && list != null)
            {
                foreach (string q in list)
                    if (!q.NullOrEmpty()) result.Add(q);
            }

            return result;
        }

        public bool HasAnyActiveQuestScript(IEnumerable<string> questScriptDefNames)
        {
            if (questScriptDefNames == null || Find.QuestManager?.QuestsListForReading == null) return false;
            var nameSet = new HashSet<string>(questScriptDefNames.Where(q => !q.NullOrEmpty()));
            if (nameSet.Count == 0) return false;

            return Find.QuestManager.QuestsListForReading.Any(q =>
                q != null && !q.Historical && q.root != null && nameSet.Contains(q.root.defName));
        }

        // Updates quest completion timestamps and marks linked StoryEntries ended once no related quest remains active
        public void RecordQuestOutcome(Quest quest, QuestEndOutcome outcome)
        {
            if (quest?.root == null || quest.root.defName.NullOrEmpty()) return;

            bool isSuccess = outcome == QuestEndOutcome.Success;
            bool isFail = outcome == QuestEndOutcome.Fail || outcome == QuestEndOutcome.InvalidPreAcceptance;
            if (!isSuccess && !isFail) return;

            string defName = quest.root.defName;
            int nowTick = Find.TickManager?.TicksGame ?? 0;

            if (!questCompletionRecords.TryGetValue(defName, out NovelQuestCompletionRecord rec) || rec == null)
                questCompletionRecords[defName] = rec = new NovelQuestCompletionRecord { questScriptDefName = defName };

            if (isSuccess) { rec.everSucceeded = true; rec.succeededAtTick = nowTick; }
            else { rec.everFailed = true; rec.failedAtTick = nowTick; }

            foreach (var kv in storyEntryPossibleSpawnQuests)
            {
                if (kv.Value != null && kv.Value.Contains(defName) && !HasAnyActiveQuestScript(kv.Value))
                    storyEntryOutcomeState[kv.Key] = StoryEntryQuestOutcomeState.Ended;
            }
        }

        // Checks whether a quest finished at least minDaysSinceSuccess ago, falling back to historical QuestManager state
        public bool HasCompletedQuestElapsedDays(string questScriptDefName, float minDaysSinceSuccess, bool allowWhenQuestFailed = false)
        {
            if (questScriptDefName.NullOrEmpty()) return false;

            int nowTick = Find.TickManager?.TicksGame ?? 0;
            int minTicks = Mathf.Max(0, Mathf.RoundToInt(Mathf.Max(0f, minDaysSinceSuccess) * GenDate.TicksPerDay));

            if (questCompletionRecords.TryGetValue(questScriptDefName, out NovelQuestCompletionRecord rec) && rec != null)
            {
                if (rec.everSucceeded && rec.succeededAtTick >= 0) return (nowTick - rec.succeededAtTick) >= minTicks;
                if (allowWhenQuestFailed && rec.everFailed && rec.failedAtTick >= 0) return (nowTick - rec.failedAtTick) >= minTicks;
            }

            if (Find.QuestManager?.QuestsListForReading != null)
            {
                Quest matched = Find.QuestManager.QuestsListForReading.FirstOrDefault(q =>
                    q != null && q.root?.defName == questScriptDefName &&
                    (q.State == QuestState.EndedSuccess || (allowWhenQuestFailed && q.State == QuestState.EndedFailed)));
                if (matched != null)
                {
                    int recordedTick = matched.cleanupTick > 0 ? matched.cleanupTick : nowTick;
                    questCompletionRecords[questScriptDefName] = new NovelQuestCompletionRecord
                    {
                        questScriptDefName = questScriptDefName,
                        everSucceeded = matched.State == QuestState.EndedSuccess,
                        succeededAtTick = matched.State == QuestState.EndedSuccess ? recordedTick : -1,
                        everFailed = matched.State == QuestState.EndedFailed,
                        failedAtTick = matched.State == QuestState.EndedFailed ? recordedTick : -1
                    };
                    return (nowTick - recordedTick) >= minTicks;
                }
            }

            return false;
        }

        public StoryEntryQuestOutcomeState GetStoryEntryOutcomeState(Pawn target, string dialogueDefName) =>
            target == null || dialogueDefName.NullOrEmpty()
                ? StoryEntryQuestOutcomeState.None
                : (storyEntryOutcomeState.TryGetValue($"{GetStoryScopeKey(target)}::{dialogueDefName}", out StoryEntryQuestOutcomeState st) ? st : StoryEntryQuestOutcomeState.None);

        public void SetStoryEntryOutcomeState(Pawn target, string dialogueDefName, StoryEntryQuestOutcomeState state)
        {
            if (target != null && !dialogueDefName.NullOrEmpty())
                storyEntryOutcomeState[$"{GetStoryScopeKey(target)}::{dialogueDefName}"] = state;
        }

        // Evaluates start day, active quest locks, repeatability, alignment, flags, and prerequisite quest logic
        public bool CanUnlockStoryEntry(Pawn target, NovelDialogueDef def)
        {
            if (target == null || def == null || def.nodeRole is not StoryEntryRole entryRole) return false;

            if (entryRole.conditionMinDaysSinceStart > 0f && GenDate.DaysPassed < entryRole.conditionMinDaysSinceStart)
                return false;

            HashSet<string> possibleQuests = GetPossibleSpawnQuestsForStoryEntry(target, def);
            if (possibleQuests.Count > 0 && HasAnyActiveQuestScript(possibleQuests)) return false;

            if (GetStoryEntryOutcomeState(target, def.defName) == StoryEntryQuestOutcomeState.Ended && !entryRole.allowRepeatable)
                return false;

            if (!entryRole.requiredAlignmentRange.Includes(GetAlignment(target))) return false;
            if (!MatchesDialogueFlags(target, def.requiredDialogueFlag, def.forbiddenDialogueFlag)) return false;

            if (entryRole.HasAnyPrerequisiteQuest())
            {
                List<string> questDefs = entryRole.requiredCompletedQuests.Where(q => !q.NullOrEmpty()).Distinct().ToList();
                bool matched = entryRole.prerequisiteLogic == StoryEntryPrerequisiteLogic.Or
                    ? questDefs.Any(q => HasCompletedQuestElapsedDays(q, entryRole.minDaysSinceQuestSuccess, entryRole.allowWhenQuestFailed))
                    : questDefs.All(q => HasCompletedQuestElapsedDays(q, entryRole.minDaysSinceQuestSuccess, entryRole.allowWhenQuestFailed));
                if (!matched) return false;
            }
            else if (entryRole.minDaysSinceQuestSuccess > 0f)
            {
                return false;
            }

            return true;
        }

        public List<NovelDialogueDef> GetUnlockedStoryEntriesForPawn(Pawn target)
        {
            if (target == null) return new List<NovelDialogueDef>();
            NovelStoryDef story = FindStoryDef(target);
            if (story == null || story.defName.NullOrEmpty()) return new List<NovelDialogueDef>();

            return EditorStore.GetAllEffectiveDefs()
                .Where(d => d != null && d.nodeRole is StoryEntryRole && MatchesStoryDef(d, story.defName) && CanUnlockStoryEntry(target, d))
                .ToList();
        }

        // --- Dialogue Lookup & Daily Pool Caching ---

        public NovelDialogueDef GetStartDialogueForPawn(Pawn target)
        {
            NovelStoryDef story = FindStoryDef(target);
            if (story == null || story.defName.NullOrEmpty()) return null;

            List<NovelDialogueDef> allDefs = EditorStore.GetAllEffectiveDefs().ToList();

            return allDefs.FirstOrDefault(d => d.nodeRole is RootHubRole && d.storyDefName == story.defName && MatchesDialogueFlags(target, d.requiredDialogueFlag, d.forbiddenDialogueFlag))
                   ?? allDefs.FirstOrDefault(d => d.nodeRole is RootHubRole && d.storyDefName == story.defName);
        }

        // Reuses today's cached CasualEntry when still valid for current alignment and flags, otherwise picks a new one
        private NovelDialogueDef ResolveDailyRandomDialogue(
            Pawn target,
            string cacheScope,
            Func<float, List<NovelDialogueDef>> candidateSelector)
        {
            if (target == null) return null;
            NovelStoryDef story = FindStoryDef(target);
            if (story == null || story.defName.NullOrEmpty()) return null;

            string scopeKey = GetStoryScopeKey(target);
            int today = GenDate.DaysPassed;
            float alignment = GetAlignment(target);
            string cacheKey = $"{scopeKey}_{cacheScope}";

            if (dailyRandomDialogues.TryGetValue(cacheKey, out NovelDailyRandomCache cached) &&
                cached != null && cached.day == today && !cached.dialogueDefName.NullOrEmpty())
            {
                NovelDialogueDef cachedDef = EditorStore.GetCompiledDef(cached.dialogueDefName);
                if (cachedDef != null && cachedDef.nodeRole is CasualEntryRole casual &&
                    MatchesStoryDef(cachedDef, story.defName) &&
                    casual.requiredAlignmentRange.Includes(alignment) &&
                    MatchesDialogueFlags(target, cachedDef.requiredDialogueFlag, cachedDef.forbiddenDialogueFlag))
                {
                    return cachedDef;
                }
            }

            List<NovelDialogueDef> candidates = candidateSelector(alignment);
            if (candidates.NullOrEmpty()) return null;

            NovelDialogueDef picked = candidates.RandomElement();
            dailyRandomDialogues[cacheKey] = new NovelDailyRandomCache { day = today, dialogueDefName = picked.defName };
            return picked;
        }

        public NovelDialogueDef GetDialogueByTopic(Pawn target, string category)
        {
            string normCat = NovelTopicCategoryHelper.Normalize(category);
            if (target == null || NovelTopicCategoryHelper.IsUnspecified(normCat)) return null;
            NovelStoryDef story = FindStoryDef(target);
            if (story == null || story.defName.NullOrEmpty()) return null;

            return ResolveDailyRandomDialogue(target, $"Topic_{story.defName}_{normCat}", alignment =>
                EditorStore.GetAllEffectiveDefs()
                    .Where(d => d.nodeRole is CasualEntryRole casual &&
                               casual.requiredAlignmentRange.Includes(alignment) &&
                               NovelTopicCategoryHelper.AreEqual(casual.topicCategory, normCat) &&
                               MatchesStoryDef(d, story.defName) &&
                               MatchesDialogueFlags(target, d.requiredDialogueFlag, d.forbiddenDialogueFlag))
                    .ToList());
        }

        public NovelDialogueDef GetRandomCasualDialogue(Pawn target)
        {
            if (target == null) return null;
            NovelStoryDef story = FindStoryDef(target);
            if (story == null || story.defName.NullOrEmpty()) return null;

            return ResolveDailyRandomDialogue(target, $"CasualPool_{story.defName}", alignment =>
                EditorStore.GetAllEffectiveDefs()
                    .Where(d => d.nodeRole is CasualEntryRole casual &&
                               casual.requiredAlignmentRange.Includes(alignment) &&
                               MatchesStoryDef(d, story.defName) &&
                               MatchesDialogueFlags(target, d.requiredDialogueFlag, d.forbiddenDialogueFlag))
                    .ToList());
        }

        // --- Job Handshake & Dialogue History ---

        public void RegisterJobTalk(int jobLoadID, NovelDialogueDef dialogue)
        {
            if (jobLoadID >= 0 && dialogue != null)
                pendingJobDialogues[jobLoadID] = dialogue;
        }

        public NovelDialogueDef ConsumeJobDialogue(int jobLoadID)
        {
            if (pendingJobDialogues.TryGetValue(jobLoadID, out NovelDialogueDef dialogue))
            {
                pendingJobDialogues.Remove(jobLoadID);
                return dialogue;
            }
            return null;
        }

        private void StampGameDate(Pawn target, out int daysPassed, out string dateLabel)
        {
            daysPassed = GenDate.DaysPassed;
            long ticksAbs = Find.TickManager?.TicksAbs ?? 0L;
            Map map = target?.Map ?? Find.CurrentMap;
            Vector2 loc = map != null ? Find.WorldGrid.LongLatOf(map.Tile) : Vector2.zero;
            dateLabel = GenDate.DateReadoutStringAt(ticksAbs, loc);
        }

        public int GetHistoryCount() => historyEntries.Count;

        public void TrimHistoryToCount(int targetCount)
        {
            if (targetCount < 0) targetCount = 0;
            if (targetCount < historyEntries.Count)
                historyEntries.RemoveRange(targetCount, historyEntries.Count - targetCount);
        }

        public NovelHistoryEntry RecordHistoryEntry(Pawn target, string speaker, string text)
        {
            if (text.NullOrEmpty()) return null;

            StampGameDate(target, out int daysPassed, out string dateLabel);
            string targetId = target?.ThingID ?? string.Empty;
            string safeSpeaker = speaker ?? string.Empty;

            NovelHistoryEntry last = historyEntries.LastOrDefault();
            if (last != null && !last.isChoice && last.targetThingID == targetId &&
                last.daysPassed == daysPassed && last.speaker == safeSpeaker && last.text == text)
            {
                return null;
            }

            var entry = new NovelHistoryEntry
            {
                targetThingID = targetId,
                daysPassed = daysPassed,
                dateLabel = dateLabel,
                speaker = safeSpeaker,
                text = text,
                isChoice = false
            };
            historyEntries.Add(entry);
            return entry;
        }

        public NovelHistoryEntry RecordChoiceEntry(Pawn target, string initiatorName, string optionLabel)
        {
            if (optionLabel.NullOrEmpty()) return null;

            StampGameDate(target, out int daysPassed, out string dateLabel);
            var entry = new NovelHistoryEntry
            {
                targetThingID = target?.ThingID ?? string.Empty,
                daysPassed = daysPassed,
                dateLabel = dateLabel,
                speaker = initiatorName.NullOrEmpty() ? "Player" : initiatorName,
                text = $"▶ {optionLabel}",
                isChoice = true
            };
            historyEntries.Add(entry);
            return entry;
        }

        public void RemoveHistoryEntries(IEnumerable<NovelHistoryEntry> entriesToRemove)
        {
            if (entriesToRemove == null) return;
            var set = new HashSet<NovelHistoryEntry>(entriesToRemove);
            if (set.Count > 0)
                historyEntries.RemoveAll(e => set.Contains(e));
        }

        public List<NovelHistoryEntry> GetHistoryEntries(Pawn targetFilter = null) =>
            targetFilter == null ? historyEntries : historyEntries.Where(e => e.targetThingID == targetFilter.ThingID).ToList();

        // --- Persistence ---

        public override void ExposeData()
        {
            base.ExposeData();

            Scribe_Collections.Look(ref pawnAlignments, "pawnAlignments", LookMode.Value, LookMode.Value);
            Scribe_Collections.Look(ref lastCasualChatDay, "lastCasualChatDay", LookMode.Value, LookMode.Value);
            Scribe_Collections.Look(ref dailyRandomDialogues, "dailyRandomDialogues", LookMode.Value, LookMode.Deep);
            Scribe_Collections.Look(ref scopeDialogueFlags, "scopeDialogueFlags", LookMode.Value, LookMode.Value);
            Scribe_Collections.Look(ref questCompletionRecords, "questCompletionRecords", LookMode.Value, LookMode.Deep);
            Scribe_Collections.Look(ref storyEntryPossibleSpawnQuests, "storyEntryPossibleSpawnQuests", LookMode.Value, LookMode.Value);
            Scribe_Collections.Look(ref storyEntryOutcomeState, "storyEntryOutcomeState", LookMode.Value, LookMode.Value);
            Scribe_Collections.Look(ref pendingJobDialogues, "pendingJobDialogues", LookMode.Value, LookMode.Def);
            Scribe_Collections.Look(ref historyEntries, "historyEntries", LookMode.Deep);

            NovelEditorRuntimeStore editorStore = EditorStore;
            Scribe_Deep.Look(ref editorStore, "editorStore");
            EditorStore = editorStore;
        }
    }
}
