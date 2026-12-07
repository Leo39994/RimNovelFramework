using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Verse;

namespace RimNovelFramework
{
    // Global save-independent authoring storage for editor nodes, profiles, target assignments, and compiled runtime defs
    public static class GlobalNovelAuthoringStore
    {
        // --- Authoring Collections ---

        public static List<NovelEditorCharacterProfile> Profiles = new List<NovelEditorCharacterProfile>();
        public static List<NovelEditorNode> Nodes = new List<NovelEditorNode>();
        public static List<NovelEventReactionRule> ReactionRules = new List<NovelEventReactionRule>();
        public static List<NovelTargetAssignment> TargetAssignments = new List<NovelTargetAssignment>();
        public static List<NovelGreetingPoolDef> GreetingPools = new List<NovelGreetingPoolDef>();

        // In-memory compiled runtime Defs used by active gameplay without mutating XML DefDatabase
        public static Dictionary<string, NovelDialogueDef> CompiledDefs = new Dictionary<string, NovelDialogueDef>();
        public static Dictionary<string, NovelStoryDef> CompiledStoryDefs = new Dictionary<string, NovelStoryDef>();

        // --- Disk Persistence & Initialization ---

        private static string GetGlobalStorageFilePath()
        {
            string dir = Path.Combine(
                GenFilePaths.SaveDataFolderPath,
                "RimNovelFramework",
                "GlobalStories");
            if (!Directory.Exists(dir))
                Directory.CreateDirectory(dir);
            return Path.Combine(dir, "GlobalStoryLibrary.xml");
        }

        private static void EnsureCollectionsNotNull()
        {
            Profiles ??= new List<NovelEditorCharacterProfile>();
            Nodes ??= new List<NovelEditorNode>();
            ReactionRules ??= new List<NovelEventReactionRule>();
            TargetAssignments ??= new List<NovelTargetAssignment>();
            GreetingPools ??= new List<NovelGreetingPoolDef>();
            CompiledDefs ??= new Dictionary<string, NovelDialogueDef>();
            CompiledStoryDefs ??= new Dictionary<string, NovelStoryDef>();

            foreach (NovelEditorCharacterProfile p in Profiles)
            {
                if (p == null) continue;
                p.initialFlags ??= new List<string>();
            }
        }

        // Shares Scribe collection keys between LoadFromDisk and SaveToDisk
        private static void LookAuthoringCollections()
        {
            Scribe_Collections.Look(ref Profiles, "profiles", LookMode.Deep);
            Scribe_Collections.Look(ref Nodes, "nodes", LookMode.Deep);
            Scribe_Collections.Look(ref ReactionRules, "reactionRules", LookMode.Deep);
            Scribe_Collections.Look(ref TargetAssignments, "targetAssignments", LookMode.Deep);
            Scribe_Collections.Look(ref GreetingPools, "greetingPools", LookMode.Deep);
        }

        public static void LoadFromDisk()
        {
            string path = GetGlobalStorageFilePath();
            if (!File.Exists(path))
            {
                EnsureCollectionsNotNull();
                SeedDefaultsIfEmpty();
                CompileStoryDefsToRuntime(logWarnings: false);
                return;
            }

            try
            {
                Scribe.loader.InitLoading(path);
                try
                {
                    LookAuthoringCollections();
                }
                finally
                {
                    Scribe.loader.FinalizeLoading();
                }

                EnsureCollectionsNotNull();
                SeedDefaultsIfEmpty();
                EnsureProfilesForAllNodeStoryDefs();
                CompileAllToRuntimeDefs(logWarnings: false);
            }
            catch (Exception ex)
            {
                Log.Warning($"[RimNovelFramework] Failed loading global story library: {ex.Message}");
                EnsureCollectionsNotNull();
                SeedDefaultsIfEmpty();
                CompileStoryDefsToRuntime(logWarnings: false);
            }
        }

        public static void SaveToDisk()
        {
            try
            {
                EnsureCollectionsNotNull();
                EnsureProfilesForAllNodeStoryDefs();
                CompileAllToRuntimeDefs(logWarnings: false);

                string path = GetGlobalStorageFilePath();
                Scribe.saver.InitSaving(path, "RimNovelGlobalLibrary");
                try
                {
                    LookAuthoringCollections();
                }
                finally
                {
                    Scribe.saver.FinalizeSaving();
                }
            }
            catch (Exception ex)
            {
                Log.Error($"[RimNovelFramework] Failed saving global story library: {ex.Message}");
            }
        }

        public static void SeedDefaultsIfEmpty()
        {
            EnsureCollectionsNotNull();

            const string defaultStoryDefName = "DefaultStory";

            if (Profiles.Count == 0)
            {
                Profiles.Add(new NovelEditorCharacterProfile
                {
                    storyDefName = defaultStoryDefName,
                    fixedName = string.Empty,
                    alignmentLabel = "RimNovel.Tier_Any",
                    negativeTierLabel = "RimNovel.Tier_Negative",
                    neutralTierLabel = "RimNovel.Tier_Neutral",
                    positiveTierLabel = "RimNovel.Tier_Positive",
                    negativeThreshold = -30f,
                    positiveThreshold = 30f,
                    casualCooldownDays = 1,
                    initialFlags = new List<string>()
                });
            }

            if (ReactionRules.Count == 0)
            {
                ReactionRules.Add(new NovelEventReactionRule
                {
                    ruleId = "Reaction_Incident_Default",
                    storyDefName = defaultStoryDefName,
                    enabled = true,
                    triggerType = NovelReactionTriggerType.OnIncidentFired,
                    incidentDefNameFilter = string.Empty,
                    conditionType = NovelReactionConditionType.None,
                    cooldownDays = 1,
                    speakerName = "System",
                    lineText = "External event detected in sector. Logging telemetry."
                });
            }

            if (GreetingPools.Count == 0)
            {
                GreetingPools.Add(new NovelGreetingPoolDef
                {
                    defName = $"{defaultStoryDefName}_DefaultGreetings",
                    label = "Default Greetings",
                    storyDefName = defaultStoryDefName,
                    greetings = new List<NovelGreetingEntry>
                    {
                        new NovelGreetingEntry
                        {
                            textKey = "{TARGET} observes {PAWN} calmly under {Settlement_Weather} ({Settlement_Tmp}°C).",
                            alignmentRange = new FloatRange(-100f, 100f)
                        }
                    }
                });
            }
        }

        // --- StoryDef Queries & Refactoring ---

        public static List<string> GetAllStoryDefNames()
        {
            return Profiles
                .Select(p => p?.storyDefName)
                .Concat(Nodes.Select(n => n?.storyDefName))
                .Concat(GreetingPools.Select(g => g?.storyDefName))
                .Concat(TargetAssignments.Select(a => a?.storyDefName))
                .Concat(DefDatabase<NovelStoryDef>.AllDefsListForReading.Select(s => s?.defName))
                .Where(d => !d.NullOrEmpty())
                .Distinct()
                .ToList();
        }

        public static NovelEditorCharacterProfile GetOrCreateProfile(string storyDefName)
        {
            string cleanDefName = storyDefName?.Trim();
            if (cleanDefName.NullOrEmpty()) return null;

            NovelEditorCharacterProfile profile = Profiles.FirstOrDefault(p => p.storyDefName == cleanDefName);
            if (profile == null)
            {
                profile = new NovelEditorCharacterProfile
                {
                    storyDefName = cleanDefName
                };
                Profiles.Add(profile);
            }
            profile.initialFlags ??= new List<string>();
            return profile;
        }

        public static void EnsureProfilesForAllNodeStoryDefs()
        {
            foreach (NovelEditorNode node in Nodes)
            {
                if (node == null || node.storyDefName.NullOrEmpty()) continue;
                if (!Profiles.Any(p => p.storyDefName == node.storyDefName))
                {
                    Profiles.Add(new NovelEditorCharacterProfile
                    {
                        storyDefName = node.storyDefName
                    });
                }
            }
        }

        // Propagates a storyDefName rename across profiles, nodes, reaction rules, assignments, and greeting pools
        public static void RenameStoryDefName(string oldDefName, string rawNewDefName)
        {
            string newDefName = rawNewDefName?.Trim();
            if (oldDefName.NullOrEmpty() || string.IsNullOrEmpty(newDefName) || oldDefName == newDefName) return;

            bool targetExists = Profiles.Any(p => p.storyDefName == newDefName);
            for (int i = Profiles.Count - 1; i >= 0; i--)
            {
                if (Profiles[i].storyDefName != oldDefName) continue;
                if (targetExists)
                    Profiles.RemoveAt(i);
                else
                    Profiles[i].storyDefName = newDefName;
            }

            foreach (NovelEditorNode n in Nodes.Where(x => x.storyDefName == oldDefName))
                n.storyDefName = newDefName;

            foreach (NovelEventReactionRule r in ReactionRules.Where(x => x.storyDefName == oldDefName))
                r.storyDefName = newDefName;

            foreach (NovelEventReactionRule r in ReactionRules.Where(x => x.requiredStoryDefName == oldDefName))
                r.requiredStoryDefName = newDefName;

            foreach (NovelTargetAssignment a in TargetAssignments.Where(x => x.storyDefName == oldDefName))
                a.storyDefName = newDefName;

            foreach (NovelGreetingPoolDef g in GreetingPools.Where(x => x.storyDefName == oldDefName))
                g.storyDefName = newDefName;

            CompileAllToRuntimeDefs(logWarnings: false);
        }

        // --- Cloning Helpers ---

        // Deep-clones node role configs so runtime Defs do not share mutable editor references
        public static NovelNodeRoleConfig CloneRoleConfig(NovelNodeRoleConfig source)
        {
            return source switch
            {
                RootHubRole => new RootHubRole(),
                CasualEntryRole casual => new CasualEntryRole
                {
                    topicCategory = NovelTopicCategoryHelper.Normalize(casual.topicCategory),
                    requiredAlignmentRange = casual.requiredAlignmentRange
                },
                StoryEntryRole story => new StoryEntryRole
                {
                    requiredAlignmentRange = story.requiredAlignmentRange,
                    conditionMinDaysSinceStart = story.conditionMinDaysSinceStart,
                    requiredCompletedQuests = new List<string>(story.requiredCompletedQuests ?? new List<string>()),
                    prerequisiteLogic = story.prerequisiteLogic,
                    candidateSpawnQuests = new List<string>(story.candidateSpawnQuests ?? new List<string>()),
                    minDaysSinceQuestSuccess = story.minDaysSinceQuestSuccess,
                    allowRepeatable = story.allowRepeatable,
                    allowWhenQuestFailed = story.allowWhenQuestFailed
                },
                _ => new SubNodeRole()
            };
        }

        public static NovelOptionAction CloneOptionAction(NovelOptionAction source)
        {
            return source switch
            {
                GoToNodeAction goTo => new GoToNodeAction { nextDialogueDefName = goTo.nextDialogueDefName ?? string.Empty },
                StartTopicAction startTopic => new StartTopicAction { topicCategory = NovelTopicCategoryHelper.Normalize(startTopic.topicCategory) },
                BackAction => new BackAction(),
                _ => new GoToNodeAction()
            };
        }

        // --- Runtime Def Compilation ---

        // Compiles editor nodes and character profiles into runtime defs without mutating XML DefDatabase
        public static void CompileAllToRuntimeDefs(bool logWarnings = true)
        {
            EnsureCollectionsNotNull();
            CompiledDefs.Clear();

            foreach (NovelEditorNode node in Nodes)
            {
                if (node == null || node.defName.NullOrEmpty() || node.storyDefName.NullOrEmpty())
                {
                    if (logWarnings)
                        Log.Warning("[RimNovelFramework] Skipped compiling an editor node with empty defName or storyDefName.");
                    continue;
                }

                NovelEditorCharacterProfile profile = Profiles.FirstOrDefault(p => p.storyDefName == node.storyDefName);

                NovelDialogueDef targetDef = DefDatabase<NovelDialogueDef>.GetNamedSilentFail(node.defName)
                    ?? new NovelDialogueDef
                    {
                        defName = node.defName,
                        label = node.defName
                    };

                NovelFlagGate srcGate = node.flagGate ?? new NovelFlagGate();

                targetDef.storyDefName = node.storyDefName;
                targetDef.nodeRole = CloneRoleConfig(node.nodeRole);
                targetDef.requiredDialogueFlag = srcGate.requiredFlag;
                targetDef.forbiddenDialogueFlag = srcGate.forbiddenFlag;
                targetDef.portraitPath = !node.portraitPath.NullOrEmpty()
                    ? node.portraitPath
                    : profile?.defaultPortraitPath;
                targetDef.negativePortraitPath = !node.negativePortraitPath.NullOrEmpty()
                    ? node.negativePortraitPath
                    : profile?.negativePortraitPath;
                targetDef.positivePortraitPath = !node.positivePortraitPath.NullOrEmpty()
                    ? node.positivePortraitPath
                    : profile?.positivePortraitPath;
                targetDef.voiceClipPath = node.voiceClipPath;
                targetDef.dialogueTextKey = node.dialogueText;
                targetDef.options = BuildCompiledOptions(node.options);

                CompiledDefs[node.defName] = targetDef;
            }

            CompileStoryDefsToRuntime(logWarnings);
        }

        private static List<NovelDialogueOption> BuildCompiledOptions(List<NovelEditorOption> sourceOptions)
        {
            var result = new List<NovelDialogueOption>();
            foreach (NovelEditorOption opt in sourceOptions ?? Enumerable.Empty<NovelEditorOption>())
            {
                if (opt == null) continue;

                NovelFlagGate optGate = opt.flagGate ?? new NovelFlagGate();
                result.Add(new NovelDialogueOption
                {
                    optionTextKey = opt.optionText,
                    alignmentDelta = opt.alignmentDelta,
                    requiredAlignmentRange = opt.requiredAlignmentRange,
                    requiredDialogueFlag = optGate.requiredFlag,
                    forbiddenDialogueFlag = optGate.forbiddenFlag,
                    setDialogueFlag = opt.setDialogueFlag,
                    clearDialogueFlag = opt.clearDialogueFlag,
                    iconPath = opt.iconPath,
                    incidentDefName = opt.incidentDefName,
                    questScriptDefName = opt.questScriptDefName,
                    action = CloneOptionAction(opt.action),
                    consumeCasualCooldown = opt.consumeCasualCooldown
                });
            }
            return result;
        }

        // Compiles character profiles and target assignments into runtime NovelStoryDef instances
        public static void CompileStoryDefsToRuntime(bool logWarnings = true)
        {
            EnsureCollectionsNotNull();
            CompiledStoryDefs.Clear();

            foreach (NovelEditorCharacterProfile profile in Profiles)
            {
                if (profile == null) continue;
                string storyId = profile.storyDefName?.Trim();
                if (storyId.NullOrEmpty())
                {
                    if (logWarnings)
                        Log.Warning("[RimNovelFramework] Skipped compiling a profile with empty storyDefName into NovelStoryDef.");
                    continue;
                }

                string resolvedLabel = !profile.fixedName.NullOrEmpty() ? profile.fixedName.Trim() : storyId;
                NovelStoryDef targetStoryDef = DefDatabase<NovelStoryDef>.GetNamedSilentFail(storyId)
                    ?? new NovelStoryDef
                    {
                        defName = storyId,
                        label = resolvedLabel
                    };

                targetStoryDef.label = resolvedLabel;

                List<NovelTargetAssignment> storyAssignments = TargetAssignments
                    .Where(a => a != null && a.enabled && a.storyDefName == storyId && !a.targetDefOrThingId.NullOrEmpty())
                    .ToList();
                NovelTargetAssignment primaryAssignment = storyAssignments.FirstOrDefault();

                targetStoryDef.fixedName = profile.fixedName ?? string.Empty;
                targetStoryDef.raceThingDefs = ResolveTargetRaces(storyAssignments, storyId, logWarnings);
                targetStoryDef.pawnKindDefs = ResolveTargetPawnKinds(storyAssignments, storyId, logWarnings);
                targetStoryDef.specificPawnThingID = storyAssignments
                    .FirstOrDefault(a => a.scope == NovelAssignmentScope.SpecificPawn)?.targetDefOrThingId?.Trim()
                    ?? string.Empty;
                targetStoryDef.alignmentLabelKey = profile.alignmentLabel ?? string.Empty;
                targetStoryDef.negativeTierKey = profile.negativeTierLabel ?? string.Empty;
                targetStoryDef.neutralTierKey = profile.neutralTierLabel ?? string.Empty;
                targetStoryDef.positiveTierKey = profile.positiveTierLabel ?? string.Empty;
                targetStoryDef.defaultAlignment = primaryAssignment?.defaultAlignment ?? 0f;
                targetStoryDef.negativeThreshold = profile.negativeThreshold;
                targetStoryDef.positiveThreshold = profile.positiveThreshold;
                targetStoryDef.syncAcrossPawns = primaryAssignment?.syncStoryAcrossPawns ?? false;
                targetStoryDef.casualCooldownDays = Math.Max(0, profile.casualCooldownDays);
                targetStoryDef.defaultPortraitPath = profile.defaultPortraitPath ?? string.Empty;
                targetStoryDef.negativePortraitPath = profile.negativePortraitPath ?? string.Empty;
                targetStoryDef.positivePortraitPath = profile.positivePortraitPath ?? string.Empty;
                targetStoryDef.initialFlags = new List<string>(
                    (profile.initialFlags ?? new List<string>()).Where(f => !f.NullOrEmpty()).Select(f => f.Trim()).Distinct());

                CompiledStoryDefs[storyId] = targetStoryDef;
            }
        }

        private static List<ThingDef> ResolveTargetRaces(List<NovelTargetAssignment> assignments, string storyId, bool logWarnings)
        {
            var raceDefs = new List<ThingDef>();
            foreach (string raceDefName in assignments
                .Where(a => a.scope == NovelAssignmentScope.RaceThingDef)
                .Select(a => a.targetDefOrThingId.Trim())
                .Distinct())
            {
                ThingDef td = DefDatabase<ThingDef>.GetNamedSilentFail(raceDefName);
                if (td != null)
                    raceDefs.Add(td);
                else if (logWarnings)
                    Log.Warning($"[RimNovelFramework] Compiled story '{storyId}' could not resolve ThingDef '{raceDefName}'.");
            }
            return raceDefs;
        }

        private static List<PawnKindDef> ResolveTargetPawnKinds(List<NovelTargetAssignment> assignments, string storyId, bool logWarnings)
        {
            var kindDefs = new List<PawnKindDef>();
            foreach (string kindDefName in assignments
                .Where(a => a.scope == NovelAssignmentScope.PawnKind)
                .Select(a => a.targetDefOrThingId.Trim())
                .Distinct())
            {
                PawnKindDef pk = DefDatabase<PawnKindDef>.GetNamedSilentFail(kindDefName);
                if (pk != null)
                    kindDefs.Add(pk);
                else if (logWarnings)
                    Log.Warning($"[RimNovelFramework] Compiled story '{storyId}' could not resolve PawnKindDef '{kindDefName}'.");
            }
            return kindDefs;
        }
    }
}
