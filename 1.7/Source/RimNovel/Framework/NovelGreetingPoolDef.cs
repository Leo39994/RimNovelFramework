using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Verse;

namespace RimNovelFramework
{
    // --- Data Models ---

    // Single greeting line gated by an alignment range
    public class NovelGreetingEntry : IExposable
    {
        public string textKey = string.Empty;
        public FloatRange alignmentRange = new FloatRange(-100f, 100f);

        public void ExposeData()
        {
            Scribe_Values.Look(ref textKey, "textKey", string.Empty);
            Scribe_Values.Look(ref alignmentRange, "alignmentRange", new FloatRange(-100f, 100f));
        }
    }

    // Story-scoped pool of greeting entries loaded from XML or created in the editor
    public class NovelGreetingPoolDef : Def, IExposable
    {
        public string storyDefName = string.Empty;
        public List<NovelGreetingEntry> greetings = new List<NovelGreetingEntry>();

        public void ExposeData()
        {
            Scribe_Values.Look(ref defName, "defName");
            Scribe_Values.Look(ref label, "label");
            Scribe_Values.Look(ref storyDefName, "storyDefName", string.Empty);
            Scribe_Collections.Look(ref greetings, "greetings", LookMode.Deep);
        }

        // Validates story reference and alignment range bounds at load time
        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string err in base.ConfigErrors())
                yield return err;

            if (storyDefName.NullOrEmpty())
                yield return $"[RimNovelFramework] NovelGreetingPoolDef '{defName}' has empty <storyDefName>.";
            else if (DefDatabase<NovelStoryDef>.GetNamedSilentFail(storyDefName) == null)
                yield return $"[RimNovelFramework] NovelGreetingPoolDef '{defName}' references missing NovelStoryDef '{storyDefName}'.";

            if (greetings == null) yield break;

            for (int i = 0; i < greetings.Count; i++)
            {
                NovelGreetingEntry entry = greetings[i];
                if (entry != null && entry.alignmentRange.min > entry.alignmentRange.max)
                    yield return $"[RimNovelFramework] NovelGreetingPoolDef '{defName}' greeting[{i}] has invalid alignmentRange ({entry.alignmentRange}).";
            }
        }
    }

    // --- Runtime Selection ---

    // Picks a random greeting matching storyDefName and alignment without repeating the last line
    public static class NovelGreetingResolver
    {
        private static readonly string[] DefaultFallbackGreetings =
        {
            "{TARGET} nods to {PAWN}.",
            "{TARGET} looks toward {PAWN} and waits.",
            "{PAWN} catches up with {TARGET}."
        };

        public static string PickGreeting(string storyDefName, float alignment, ref string lastPickedText)
        {
            List<string> candidates = CollectMatchingGreetings(storyDefName, alignment);
            if (candidates.Count == 0)
                candidates.AddRange(DefaultFallbackGreetings);

            string previousText = lastPickedText;
            List<string> filtered = candidates.Count > 1
                ? candidates.Where(c => c != previousText).ToList()
                : candidates;

            string chosen = (filtered.Count > 0 ? filtered : candidates).RandomElement();
            lastPickedText = chosen;
            return chosen;
        }

        // Collects translated or raw greeting texts from editor pools and XML Defs matching the story and alignment
        private static List<string> CollectMatchingGreetings(string storyDefName, float alignment)
        {
            var candidates = new List<string>();
            if (storyDefName.NullOrEmpty()) return candidates;

            IEnumerable<NovelGreetingPoolDef> allPools =
                (GlobalNovelAuthoringStore.GreetingPools ?? Enumerable.Empty<NovelGreetingPoolDef>())
                .Concat(DefDatabase<NovelGreetingPoolDef>.AllDefsListForReading ?? Enumerable.Empty<NovelGreetingPoolDef>());

            foreach (NovelGreetingPoolDef pool in allPools)
            {
                if (pool?.greetings == null || pool.storyDefName != storyDefName)
                    continue;

                foreach (NovelGreetingEntry entry in pool.greetings)
                {
                    if (entry != null && !entry.textKey.NullOrEmpty() && entry.alignmentRange.Includes(alignment))
                        candidates.Add(entry.textKey.CanTranslate() ? entry.textKey.Translate().ToString() : entry.textKey);
                }
            }

            return candidates;
        }
    }

    // --- XML Export ---

    // Serializes NovelGreetingPoolDef instances to XML files under GreetingPools
    public static class NovelGreetingPoolExporter
    {
        public static string GetGreetingPoolsExportDirectory()
        {
            string dir = Path.Combine(NovelXmlExporter.GetExportDirectoryPath(), "GreetingPools");
            Directory.CreateDirectory(dir);
            return dir;
        }

        public static string ExportPoolToFile(NovelGreetingPoolDef pool)
        {
            if (pool == null) throw new ArgumentNullException(nameof(pool));

            string safeDefName = NovelXmlExporter.SanitizeFileName(pool.defName, "CustomGreetingPool");
            string filePath = Path.Combine(GetGreetingPoolsExportDirectory(), $"{safeDefName}.xml");
            File.WriteAllText(filePath, BuildXmlForPool(pool), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
            return filePath;
        }

        public static int ExportAllPoolsToFiles(IEnumerable<NovelGreetingPoolDef> pools)
        {
            if (pools == null) return 0;

            int count = 0;
            foreach (NovelGreetingPoolDef pool in pools)
            {
                if (pool == null) continue;
                ExportPoolToFile(pool);
                count++;
            }
            return count;
        }

        // Builds a standalone RimWorld Defs XML document for a greeting pool
        public static string BuildXmlForPool(NovelGreetingPoolDef pool)
        {
            string effectiveDefName = string.IsNullOrWhiteSpace(pool.defName) ? "CustomGreetingPool" : pool.defName.Trim();
            string effectiveLabel = string.IsNullOrWhiteSpace(pool.label) ? effectiveDefName : pool.label.Trim();
            string effectiveStoryDefName = string.IsNullOrWhiteSpace(pool.storyDefName) ? string.Empty : pool.storyDefName.Trim();

            var sb = new StringBuilder();
            sb.AppendLine("<?xml version=\"1.0\" encoding=\"utf-8\" ?>");
            sb.AppendLine("<Defs>");
            sb.AppendLine("  <RimNovelFramework.NovelGreetingPoolDef>");
            sb.AppendLine($"    <defName>{NovelXmlExporter.EscapeXml(effectiveDefName)}</defName>");
            sb.AppendLine($"    <label>{NovelXmlExporter.EscapeXml(effectiveLabel)}</label>");
            sb.AppendLine($"    <storyDefName>{NovelXmlExporter.EscapeXml(effectiveStoryDefName)}</storyDefName>");
            AppendGreetingsXml(sb, pool.greetings);
            sb.AppendLine("  </RimNovelFramework.NovelGreetingPoolDef>");
            sb.AppendLine("</Defs>");
            return sb.ToString();
        }

        private static void AppendGreetingsXml(StringBuilder sb, List<NovelGreetingEntry> greetings)
        {
            if (greetings == null || greetings.Count == 0) return;

            sb.AppendLine("    <greetings>");
            foreach (NovelGreetingEntry entry in greetings)
            {
                if (entry == null) continue;
                sb.AppendLine("      <li>");
                sb.AppendLine($"        <textKey>{NovelXmlExporter.EscapeXml(entry.textKey ?? string.Empty)}</textKey>");
                sb.AppendLine($"        <alignmentRange>{entry.alignmentRange.min:0.##}~{entry.alignmentRange.max:0.##}</alignmentRange>");
                sb.AppendLine("      </li>");
            }
            sb.AppendLine("    </greetings>");
        }
    }
}
