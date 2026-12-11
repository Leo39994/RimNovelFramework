using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Verse;

namespace RimNovelFramework
{
    // Session cache and editor state store; XML Defs remain the authoritative schema.
    public static class GlobalNovelAuthoringStore
    {
        public static List<NovelStoryDef> StoryDefs = new List<NovelStoryDef>();
        public static List<NovelEditorNode> Nodes = new List<NovelEditorNode>();
        public static List<NovelGreetingPoolDef> GreetingPools = new List<NovelGreetingPoolDef>();
        public static List<NovelEventReactionRule> ReactionRules = new List<NovelEventReactionRule>();

        public static Dictionary<string, NovelStoryDef> CompiledStoryDefs = new Dictionary<string, NovelStoryDef>();
        public static Dictionary<string, NovelDialogueDef> CompiledDialogueDefs = new Dictionary<string, NovelDialogueDef>();

        private static List<string> persistedStoryDefNames = new List<string>();
        private static List<string> persistedGreetingPoolDefNames = new List<string>();

        // --- Persistence & Seeding ---

        public static void LoadFromDisk()
        {
            string path = GetStorageFilePath();
            if (File.Exists(path))
            {
                try
                {
                    Scribe.loader.InitLoading(path);
                    try { LookCollections(); }
                    finally { Scribe.loader.FinalizeLoading(); }
                }
                catch (Exception ex)
                {
                    Log.Warning($"[RimNovelFramework] Failed loading global story library: {ex.Message}");
                }
            }

            Normalize();
            SeedDefaultsIfEmpty();
            EnsureStoryDefsForAllNodes();
            CompileAllToRuntimeDefs(logWarnings: false);
        }

        public static void SaveToDisk()
        {
            try
            {
                Normalize();
                EnsureStoryDefsForAllNodes();
                CompileAllToRuntimeDefs(logWarnings: false);

                string path = GetStorageFilePath();
                Scribe.saver.InitSaving(path, "RimNovelGlobalLibrary");
                try { LookCollections(); }
                finally { Scribe.saver.FinalizeSaving(); }
            }
            catch (Exception ex)
            {
                Log.Error($"[RimNovelFramework] Failed saving global story library: {ex.Message}");
            }
        }

        public static void SeedDefaultsIfEmpty()
        {
            Normalize();
            const string defaultStory = "DefaultStory";
            if (StoryDefs.Count == 0)
            {
                StoryDefs.Add(new NovelStoryDef
                {
                    defName = defaultStory,
                    label = defaultStory,
                    alignmentLabel = "RimNovel.Alignment_Label",
                    lowAlignmentLabel = "RimNovel.Alignment_Low",
                    midAlignmentLabel = "RimNovel.Alignment_Mid",
                    highAlignmentLabel = "RimNovel.Alignment_High",
                    lowAlignmentMax = -30f,
                    highAlignmentMin = 30f,
                    casualCooldownDays = 1
                });
            }
            if (GreetingPools.Count == 0)
            {
                GreetingPools.Add(new NovelGreetingPoolDef
                {
                    defName = $"{defaultStory}_DefaultGreetings",
                    label = "Default Greetings",
                    storyDefName = defaultStory,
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
            if (ReactionRules.Count == 0)
            {
                ReactionRules.Add(new NovelEventReactionRule
                {
                    ruleId = "Reaction_Incident_Default",
                    storyDefName = defaultStory,
                    enabled = true,
                    triggerType = NovelReactionTriggerType.OnIncidentFired,
                    conditionType = NovelReactionConditionType.None,
                    cooldownDays = 1,
                    speakerName = "System",
                    lineText = "External event detected in sector. Logging telemetry."
                });
            }
        }

        private static string GetStorageFilePath()
        {
            string dir = Path.Combine(GenFilePaths.SaveDataFolderPath, "RimNovelFramework", "GlobalStories");
            Directory.CreateDirectory(dir);
            return Path.Combine(dir, "GlobalStoryLibrary.xml");
        }

        private static void LookCollections()
        {
            if (Scribe.mode == LoadSaveMode.Saving)
            {
                persistedStoryDefNames = CollectDistinctDefNames(StoryDefs, s => s?.defName);
                persistedGreetingPoolDefNames = CollectDistinctDefNames(GreetingPools, g => g?.defName);
            }

            Scribe_Collections.Look(ref persistedStoryDefNames, "storyDefNames", LookMode.Value);
            Scribe_Collections.Look(ref persistedGreetingPoolDefNames, "greetingPoolDefNames", LookMode.Value);
            Scribe_Collections.Look(ref Nodes, "nodes", LookMode.Deep);
            Scribe_Collections.Look(ref ReactionRules, "reactionRules", LookMode.Deep);

            if (Scribe.mode == LoadSaveMode.LoadingVars || Scribe.mode == LoadSaveMode.PostLoadInit)
                ResolveLoadedReferences();
        }

        private static void ResolveLoadedReferences()
        {
            StoryDefs = new List<NovelStoryDef>();
            foreach (string name in persistedStoryDefNames ?? Enumerable.Empty<string>())
            {
                if (name.NullOrEmpty()) continue;
                NovelStoryDef story = DefDatabase<NovelStoryDef>.GetNamedSilentFail(name)
                    ?? new NovelStoryDef { defName = name, label = name };
                StoryDefs.Add(story);
            }

            GreetingPools = new List<NovelGreetingPoolDef>();
            foreach (string poolName in persistedGreetingPoolDefNames ?? Enumerable.Empty<string>())
            {
                if (poolName.NullOrEmpty()) continue;
                NovelGreetingPoolDef pool = DefDatabase<NovelGreetingPoolDef>.GetNamedSilentFail(poolName);
                if (pool != null) GreetingPools.Add(pool);
            }

            foreach (NovelEditorNode node in Nodes ?? Enumerable.Empty<NovelEditorNode>())
            {
                if (node == null) continue;
                node.dialogue ??= new NovelDialogueDef();

                if (!node.dialogue.defName.NullOrEmpty())
                {
                    NovelDialogueDef dbDef = DefDatabase<NovelDialogueDef>.GetNamedSilentFail(node.dialogue.defName);
                    if (dbDef != null)
                    {
                        bool hasPersistedContent = !node.dialogue.storyDefName.NullOrEmpty()
                            || (node.dialogue.lines != null && node.dialogue.lines.Count > 0)
                            || (node.dialogue.options != null && node.dialogue.options.Count > 0);
                        if (!hasPersistedContent)
                            node.dialogue = dbDef;
                    }
                }

                node.SyncDialogueReference(node.dialogue);
            }
        }

        // --- StoryDef & Node Management ---

        public static List<string> GetAllStoryDefNames() =>
            StoryDefs.Select(s => s?.defName)
                .Concat(Nodes.Select(n => n?.dialogue?.storyDefName))
                .Concat(GreetingPools.Select(g => g?.storyDefName))
                .Concat(DefDatabase<NovelStoryDef>.AllDefsListForReading.Select(s => s?.defName))
                .Where(d => !d.NullOrEmpty())
                .Distinct()
                .ToList();

        public static List<NovelEditorNode> GetNodesForStory(string storyDefName)
        {
            string target = storyDefName?.Trim();
            if (string.IsNullOrEmpty(target)) return new List<NovelEditorNode>();
            return Nodes
                .Where(n => n?.dialogue != null && string.Equals(n.dialogue.storyDefName?.Trim(), target, StringComparison.Ordinal))
                .ToList();
        }

        public static NovelStoryDef GetOrCreateStoryDef(string storyDefName)
        {
            string clean = storyDefName?.Trim();
            if (clean.NullOrEmpty()) return null;

            NovelStoryDef story = StoryDefs.FirstOrDefault(s => s != null && s.defName == clean);
            if (story == null)
            {
                story = DefDatabase<NovelStoryDef>.GetNamedSilentFail(clean)
                    ?? new NovelStoryDef { defName = clean, label = clean };
                StoryDefs.Add(story);
            }

            EnsureStoryLists(story);
            return story;
        }

        public static void EnsureStoryDefsForAllNodes()
        {
            foreach (string storyName in Nodes.Select(n => n?.dialogue?.storyDefName).Where(s => !s.NullOrEmpty()).Distinct())
                if (!StoryDefs.Any(s => s != null && s.defName == storyName))
                    StoryDefs.Add(new NovelStoryDef { defName = storyName, label = storyName });
        }

        public static void RenameStoryDefName(string oldDefName, string rawNewDefName)
        {
            string newDefName = rawNewDefName?.Trim();
            if (oldDefName.NullOrEmpty() || string.IsNullOrEmpty(newDefName) || oldDefName == newDefName) return;

            bool targetExists = StoryDefs.Any(s => s != null && s.defName == newDefName);
            for (int i = StoryDefs.Count - 1; i >= 0; i--)
            {
                if (StoryDefs[i]?.defName != oldDefName) continue;
                if (targetExists) StoryDefs.RemoveAt(i);
                else
                {
                    StoryDefs[i].defName = newDefName;
                    if (StoryDefs[i].fixedName.NullOrEmpty())
                        StoryDefs[i].label = newDefName;
                }
            }

            foreach (NovelEditorNode n in Nodes.Where(x => x?.dialogue?.storyDefName == oldDefName))
                n.dialogue.storyDefName = newDefName;
            foreach (NovelGreetingPoolDef g in GreetingPools.Where(x => x != null && x.storyDefName == oldDefName))
                g.storyDefName = newDefName;
            foreach (NovelEventReactionRule r in ReactionRules)
            {
                if (r.storyDefName == oldDefName) r.storyDefName = newDefName;
                if (r.requiredStoryDefName == oldDefName) r.requiredStoryDefName = newDefName;
            }

            CompileAllToRuntimeDefs(logWarnings: false);
        }

        public static void DeleteStoryDefCompletely(string storyDefToDelete)
        {
            if (storyDefToDelete.NullOrEmpty()) return;

            Nodes.RemoveAll(n => n?.dialogue != null && n.dialogue.storyDefName == storyDefToDelete);
            StoryDefs.RemoveAll(s => s != null && s.defName == storyDefToDelete);
            GreetingPools.RemoveAll(g => g != null && g.storyDefName == storyDefToDelete);
            ReactionRules.RemoveAll(r => r != null && r.storyDefName == storyDefToDelete);

            foreach (NovelEventReactionRule r in ReactionRules)
                if (r != null && r.requiredStoryDefName == storyDefToDelete)
                    r.requiredStoryDefName = string.Empty;

            SeedDefaultsIfEmpty();
            EnsureStoryDefsForAllNodes();
            CompileAllToRuntimeDefs(logWarnings: false);
        }

        // --- Export & Runtime Compilation ---

        public static string ExportStoryPackageToXml(string storyDefName, bool includeGreetingPools = true)
        {
            string target = storyDefName?.Trim();
            if (string.IsNullOrEmpty(target)) return string.Empty;

            Normalize();
            EnsureStoryDefsForAllNodes();
            CompileAllToRuntimeDefs(logWarnings: false);

            NovelStoryDef story = StoryDefs.FirstOrDefault(s => s != null && s.defName == target)
                ?? DefDatabase<NovelStoryDef>.GetNamedSilentFail(target);
            List<NovelEditorNode> storyNodes = GetNodesForStory(target);

            string storyFilePath = Path.Combine(NovelXmlExporter.GetExportDirectoryPath(), $"{NovelXmlExporter.SanitizeFileName(target)}.xml");
            File.WriteAllText(storyFilePath, NovelXmlExporter.BuildXmlForNodes(storyNodes, story: story), new UTF8Encoding(true));

            if (includeGreetingPools)
            {
                IEnumerable<NovelGreetingPoolDef> matchedPools = GreetingPools
                    .Where(p => p != null && string.Equals(p.storyDefName?.Trim(), target, StringComparison.Ordinal));
                NovelGreetingPoolExporter.ExportAllPoolsToFiles(matchedPools);
            }

            return storyFilePath;
        }

        public static void CompileAllToRuntimeDefs(bool logWarnings = true)
        {
            Normalize();
            CompiledStoryDefs.Clear();
            foreach (NovelStoryDef story in StoryDefs)
            {
                if (story == null) continue;
                string name = story.defName?.Trim();
                if (name.NullOrEmpty())
                {
                    if (logWarnings)
                        Log.Warning("[RimNovelFramework] Skipped compiling a StoryDef with empty defName.");
                    continue;
                }
                NormalizeStory(story, strictCleanup: true);
                CompiledStoryDefs[name] = story;
            }

            CompiledDialogueDefs.Clear();
            foreach (NovelEditorNode node in Nodes)
            {
                NovelDialogueDef d = node?.dialogue;
                if (d == null || d.defName.NullOrEmpty() || d.storyDefName.NullOrEmpty())
                {
                    if (logWarnings)
                        Log.Warning("[RimNovelFramework] Skipped compiling an editor node with empty defName or storyDefName.");
                    continue;
                }
                NormalizeDialogue(d, trimFields: false);
                node.SyncDialogueReference(d);
                CompiledDialogueDefs[d.defName] = d;
            }
        }

        private static void Normalize()
        {
            StoryDefs ??= new List<NovelStoryDef>();
            Nodes ??= new List<NovelEditorNode>();
            GreetingPools ??= new List<NovelGreetingPoolDef>();
            ReactionRules ??= new List<NovelEventReactionRule>();
            CompiledStoryDefs ??= new Dictionary<string, NovelStoryDef>();
            CompiledDialogueDefs ??= new Dictionary<string, NovelDialogueDef>();
            persistedStoryDefNames ??= new List<string>();
            persistedGreetingPoolDefNames ??= new List<string>();

            foreach (NovelStoryDef s in StoryDefs)
                if (s != null) NormalizeStory(s, strictCleanup: false);

            foreach (NovelEditorNode n in Nodes)
            {
                if (n == null) continue;
                n.dialogue ??= new NovelDialogueDef();
                NormalizeDialogue(n.dialogue, trimFields: true);
            }

            foreach (NovelGreetingPoolDef g in GreetingPools)
                g?.greetings ??= new List<NovelGreetingEntry>();
        }

        private static void NormalizeStory(NovelStoryDef story, bool strictCleanup)
        {
            string trimmedName = story.defName?.Trim();
            if (!trimmedName.NullOrEmpty()) story.defName = trimmedName;
            story.fixedName = story.fixedName?.Trim();
            story.defaultPortraitPath = story.defaultPortraitPath?.Trim();
            story.lowAlignmentPortraitPath = story.lowAlignmentPortraitPath?.Trim();
            story.highAlignmentPortraitPath = story.highAlignmentPortraitPath?.Trim();
            EnsureStoryLists(story);

            if (!strictCleanup) return;
            story.specificPawnThingID = story.specificPawnThingID
                .Where(id => !id.NullOrEmpty())
                .Select(id => id.Trim())
                .Where(id => !string.IsNullOrEmpty(id))
                .Distinct()
                .ToList();
            story.raceThingDefs = story.raceThingDefs.Where(r => r != null).Distinct().ToList();
            story.pawnKindDefs = story.pawnKindDefs.Where(k => k != null).Distinct().ToList();
            story.casualCooldownDays = Math.Max(0, story.casualCooldownDays);
            story.initialFlags = story.initialFlags
                .Where(f => !f.NullOrEmpty())
                .Select(f => f.Trim())
                .Distinct()
                .ToList();
        }

        private static void NormalizeDialogue(NovelDialogueDef dialogue, bool trimFields)
        {
            if (string.IsNullOrWhiteSpace(dialogue.label) && !dialogue.defName.NullOrEmpty())
                dialogue.label = dialogue.defName;
            dialogue.nodeKind ??= new SubNode();
            dialogue.lines ??= new List<NovelDialogueLine>();
            dialogue.options ??= new List<NovelDialogueOption>();

            if (!trimFields) return;

            foreach (NovelDialogueLine line in dialogue.lines)
            {
                if (line == null) continue;
                line.fixedName = line.fixedName?.Trim();
                line.portraitPath = line.portraitPath?.Trim();
                line.lowAlignmentPortraitPath = line.lowAlignmentPortraitPath?.Trim();
                line.highAlignmentPortraitPath = line.highAlignmentPortraitPath?.Trim();
            }
        }

        private static void EnsureStoryLists(NovelStoryDef story)
        {
            story.specificPawnThingID ??= new List<string>();
            story.raceThingDefs ??= new List<ThingDef>();
            story.pawnKindDefs ??= new List<PawnKindDef>();
            story.initialFlags ??= new List<string>();
        }

        private static List<string> CollectDistinctDefNames<T>(IEnumerable<T> source, Func<T, string> selector) =>
            (source ?? Enumerable.Empty<T>())
                .Select(selector)
                .Where(d => !d.NullOrEmpty())
                .Distinct()
                .ToList();
    }
}
