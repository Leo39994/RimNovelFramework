using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Verse;

namespace RimNovelFramework
{
    public static class NovelXmlExporter
    {
        private static readonly UTF8Encoding Utf8WithBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true);

        public static string GetExportDirectoryPath()
        {
            string exportDir = Path.Combine(GenFilePaths.SaveDataFolderPath, "RimNovelFramework", "ExportedDefs");
            Directory.CreateDirectory(exportDir);
            return exportDir;
        }

        public static string ExportStoryToFile(string storyDefName, IEnumerable<NovelEditorNode> storyNodes, NovelStoryDef story = null)
        {
            string cleanStory = storyDefName?.Trim();
            string filePath = Path.Combine(GetExportDirectoryPath(), $"{SanitizeFileName(cleanStory, "DefaultStory")}.xml");
            WriteXmlFile(filePath, BuildXmlForNodes(storyNodes, story: story));
            return filePath;
        }

        public static string ExportNodesByStoryDefToFiles(IEnumerable<NovelEditorNode> sourceNodes)
        {
            string exportDir = GetExportDirectoryPath();
            List<NovelEditorNode> validNodes = (sourceNodes ?? Enumerable.Empty<NovelEditorNode>())
                .Where(n => n?.dialogue != null && !n.dialogue.defName.NullOrEmpty() && !n.dialogue.storyDefName.NullOrEmpty())
                .ToList();

            int fileCount = 0;
            foreach (var group in validNodes.GroupBy(n => n.dialogue.storyDefName.Trim()))
            {
                NovelStoryDef story = GlobalNovelAuthoringStore.StoryDefs.FirstOrDefault(s => s != null && s.defName == group.Key);
                string filePath = Path.Combine(exportDir, $"{SanitizeFileName(group.Key)}.xml");
                WriteXmlFile(filePath, BuildXmlForNodes(group, story: story));
                fileCount++;
            }

            return $"Exported {validNodes.Count} nodes across {fileCount} NovelStoryDef file(s) to:\n{exportDir}";
        }

        public static string BuildXmlForNodes(
            IEnumerable<NovelEditorNode> targetNodes,
            bool includeZeroAlignmentChange = false,
            NovelStoryDef story = null)
        {
            var sb = new StringBuilder();
            sb.AppendLine("<Defs>");
            AppendStoryDefXml(sb, story);

            int idx = 0;
            foreach (NovelEditorNode node in targetNodes ?? Enumerable.Empty<NovelEditorNode>())
            {
                if (node?.dialogue == null) continue;
                AppendNodeXml(sb, node.dialogue, ++idx, includeZeroAlignmentChange);
            }

            sb.AppendLine("</Defs>");
            return sb.ToString();
        }

        internal static string SanitizeFileName(string name, string fallback = "Default")
        {
            if (string.IsNullOrWhiteSpace(name)) return fallback;
            foreach (char c in Path.GetInvalidFileNameChars())
                name = name.Replace(c, '_');
            return string.IsNullOrWhiteSpace(name) ? fallback : name.Trim();
        }

        internal static string EscapeXml(string s) =>
            string.IsNullOrEmpty(s)
                ? string.Empty
                : s.Replace("&", "&amp;")
                   .Replace("<", "&lt;")
                   .Replace(">", "&gt;")
                   .Replace("\"", "&quot;")
                   .Replace("'", "&apos;");

        private static void WriteXmlFile(string filePath, string xmlContent) =>
            File.WriteAllText(filePath, xmlContent, Utf8WithBom);

        // Order matches Def + NovelStoryDef fields
        private static void AppendStoryDefXml(StringBuilder sb, NovelStoryDef story)
        {
            if (story == null || story.defName.NullOrEmpty()) return;

            string storyDefName = story.defName.Trim();
            string fixedName = story.fixedName?.Trim();
            List<string> specificPawnThingIds = CleanDistinctStrings(story.specificPawnThingID);
            List<string> raceDefs = CleanDistinctDefNames(story.raceThingDefs);
            List<string> kindDefs = CleanDistinctDefNames(story.pawnKindDefs);
            List<string> initialFlags = CleanDistinctStrings(story.initialFlags);

            sb.AppendLine("  <RimNovelFramework.NovelStoryDef>");
            sb.AppendLine($"    <defName>{EscapeXml(storyDefName)}</defName>");
            AppendOptionalElement(sb, "fixedName", fixedName, "    ");

            AppendListXml(sb, "specificPawnThingID", specificPawnThingIds, "    ");
            AppendListXml(sb, "raceThingDefs", raceDefs, "    ");
            AppendListXml(sb, "pawnKindDefs", kindDefs, "    ");

            AppendOptionalElement(sb, "alignmentLabel", story.alignmentLabel, "    ");
            AppendOptionalElement(sb, "lowAlignmentLabel", story.lowAlignmentLabel, "    ");
            AppendOptionalElement(sb, "midAlignmentLabel", story.midAlignmentLabel, "    ");
            AppendOptionalElement(sb, "highAlignmentLabel", story.highAlignmentLabel, "    ");

            sb.AppendLine($"    <initialAlignment>{story.initialAlignment:0.##}</initialAlignment>");
            sb.AppendLine($"    <lowAlignmentMax>{story.lowAlignmentMax:0.##}</lowAlignmentMax>");
            sb.AppendLine($"    <highAlignmentMin>{story.highAlignmentMin:0.##}</highAlignmentMin>");

            sb.AppendLine($"    <syncAcrossPawns>{(story.syncAcrossPawns ? "true" : "false")}</syncAcrossPawns>");
            sb.AppendLine($"    <casualCooldownDays>{Math.Max(0, story.casualCooldownDays)}</casualCooldownDays>");
            AppendListXml(sb, "initialFlags", initialFlags, "    ");

            AppendOptionalElement(sb, "defaultPortraitPath", story.defaultPortraitPath?.Trim(), "    ");
            AppendOptionalElement(sb, "lowAlignmentPortraitPath", story.lowAlignmentPortraitPath?.Trim(), "    ");
            AppendOptionalElement(sb, "highAlignmentPortraitPath", story.highAlignmentPortraitPath?.Trim(), "    ");
            sb.AppendLine("  </RimNovelFramework.NovelStoryDef>");
        }

        // Order matches Def + NovelDialogueDef fields
        private static void AppendNodeXml(StringBuilder sb, NovelDialogueDef dialogue, int unnamedNodeIndex, bool includeZeroAlignmentChange)
        {
            string effectiveDefName = dialogue.defName.NullOrEmpty() ? $"{dialogue.storyDefName}_Unnamed_{unnamedNodeIndex}" : dialogue.defName;

            sb.AppendLine("  <RimNovelFramework.NovelDialogueDef>");
            sb.AppendLine($"    <defName>{EscapeXml(effectiveDefName)}</defName>");
            sb.AppendLine($"    <label>{EscapeXml(effectiveDefName)}</label>");
            sb.AppendLine($"    <storyDefName>{EscapeXml(dialogue.storyDefName)}</storyDefName>");

            AppendNodeKindXml(sb, dialogue.nodeKind, "    ");
            AppendLinesXml(sb, dialogue.lines, "    ");

            if (dialogue.options != null && dialogue.options.Count > 0)
            {
                sb.AppendLine("    <options>");
                foreach (NovelDialogueOption opt in dialogue.options)
                    if (opt != null) AppendOptionXml(sb, opt, includeZeroAlignmentChange);
                sb.AppendLine("    </options>");
            }

            sb.AppendLine("  </RimNovelFramework.NovelDialogueDef>");
        }

        // Order matches CasualEntryNode / QuestEntryNode fields
        private static void AppendNodeKindXml(StringBuilder sb, NovelNode nodeKind, string indent)
        {
            NovelNode effective = nodeKind ?? new SubNode();
            string typeName = effective.GetType().FullName;
            if (effective is CasualEntryNode casual)
            {
                string category = TopicCategoryHelper.Normalize(casual.topicCategory);
                sb.AppendLine($"{indent}<nodeKind Class=\"{EscapeXml(typeName)}\">");
                if (!string.IsNullOrWhiteSpace(category))
                    AppendOptionalElement(sb, "topicCategory", category, indent + "  ");
                AppendRangeElement(sb, "alignmentRange", casual.alignmentRange, indent + "  ");
                AppendOptionalElement(sb, "requiredDialogueFlag", casual.requiredDialogueFlag, indent + "  ");
                AppendOptionalElement(sb, "forbiddenDialogueFlag", casual.forbiddenDialogueFlag, indent + "  ");
                sb.AppendLine($"{indent}</nodeKind>");
                return;
            }
            if (effective is QuestEntryNode q)
            {
                sb.AppendLine($"{indent}<nodeKind Class=\"{EscapeXml(typeName)}\">");
                AppendRangeElement(sb, "alignmentRange", q.alignmentRange, indent + "  ");
                AppendOptionalElement(sb, "requiredDialogueFlag", q.requiredDialogueFlag, indent + "  ");
                AppendOptionalElement(sb, "forbiddenDialogueFlag", q.forbiddenDialogueFlag, indent + "  ");
                sb.AppendLine($"{indent}  <prerequisiteSucceedQuestsLogic>{EscapeXml(q.prerequisiteSucceedQuestsLogic.ToString())}</prerequisiteSucceedQuestsLogic>");
                AppendListXml(sb, "prerequisiteSucceedQuests", CleanDistinctDefNames(q.prerequisiteSucceedQuests), indent + "  ");
                sb.AppendLine($"{indent}  <prerequisiteFailQuestsLogic>{EscapeXml(q.prerequisiteFailQuestsLogic.ToString())}</prerequisiteFailQuestsLogic>");
                AppendListXml(sb, "prerequisiteFailQuests", CleanDistinctDefNames(q.prerequisiteFailQuests), indent + "  ");
                if (q.conditionMinDaysSinceStart > 0f)
                    sb.AppendLine($"{indent}  <conditionMinDaysSinceStart>{q.conditionMinDaysSinceStart:0.##}</conditionMinDaysSinceStart>");
                if (q.conditionMinDaysSincePreQuestsEnd > 0f)
                    sb.AppendLine($"{indent}  <conditionMinDaysSincePreQuestsEnd>{q.conditionMinDaysSincePreQuestsEnd:0.##}</conditionMinDaysSincePreQuestsEnd>");
                AppendListXml(sb, "blockIfActiveQuests", CleanDistinctDefNames(q.blockIfActiveQuests), indent + "  ");
                sb.AppendLine($"{indent}  <grantAgainIfActiveQuestsOnFailure>{(q.grantAgainIfActiveQuestsOnFailure ? "true" : "false")}</grantAgainIfActiveQuestsOnFailure>");
                AppendRangeElement(sb, "daysUntilGrantAgainOnFailure", q.daysUntilGrantAgainOnFailure, indent + "  ");
                sb.AppendLine($"{indent}  <grantAgainIfActiveQuestsOnSuccess>{(q.grantAgainIfActiveQuestsOnSuccess ? "true" : "false")}</grantAgainIfActiveQuestsOnSuccess>");
                AppendRangeElement(sb, "daysUntilGrantAgainOnSuccess", q.daysUntilGrantAgainOnSuccess, indent + "  ");
                sb.AppendLine($"{indent}</nodeKind>");
                return;
            }
            sb.AppendLine($"{indent}<nodeKind Class=\"{EscapeXml(typeName)}\" />");
        }

        // Order matches NovelDialogueLine fields
        private static void AppendLinesXml(StringBuilder sb, IEnumerable<NovelDialogueLine> lines, string indent)
        {
            List<NovelDialogueLine> valid = lines?.Where(l => l != null).ToList();
            if (valid == null || valid.Count == 0) return;

            sb.AppendLine($"{indent}<lines>");
            foreach (NovelDialogueLine line in valid)
            {
                sb.AppendLine($"{indent}  <li>");
                sb.AppendLine($"{indent}    <textKey>{EscapeXml(line.textKey ?? string.Empty)}</textKey>");
                AppendOptionalElement(sb, "fixedName", line.fixedName?.Trim(), indent + "    ");
                if (line.overrideFixedName)
                    sb.AppendLine($"{indent}    <overrideFixedName>true</overrideFixedName>");
                if (line.hidePortrait)
                {
                    sb.AppendLine($"{indent}    <hidePortrait>true</hidePortrait>");
                }
                else
                {
                    AppendOptionalElement(sb, "portraitPath", line.portraitPath?.Trim(), indent + "    ");
                    AppendOptionalElement(sb, "lowAlignmentPortraitPath", line.lowAlignmentPortraitPath?.Trim(), indent + "    ");
                    AppendOptionalElement(sb, "highAlignmentPortraitPath", line.highAlignmentPortraitPath?.Trim(), indent + "    ");
                    if (line.overridePortraitPath)
                        sb.AppendLine($"{indent}    <overridePortraitPath>true</overridePortraitPath>");
                    if (line.portraitShakeIntensity > 0f)
                    {
                        sb.AppendLine($"{indent}    <portraitShakeIntensity>{line.portraitShakeIntensity.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)}</portraitShakeIntensity>");
                        sb.AppendLine($"{indent}    <portraitShakeDuration>{line.portraitShakeDuration.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)}</portraitShakeDuration>");
                    }
                }
                AppendOptionalElement(sb, "voiceClipPath", line.voiceClipPath, indent + "    ");
                AppendLineConditionXml(sb, line.condition, indent + "    ");
                sb.AppendLine($"{indent}  </li>");
            }
            sb.AppendLine($"{indent}</lines>");
        }

        private static void AppendLineConditionXml(StringBuilder sb, NovelLineCondition condition, string indent)
        {
            if (condition == null) return;
            string typeName = condition.GetType().FullName;
            if (condition is LineAlignmentRange rangeCond)
            {
                sb.AppendLine($"{indent}<condition Class=\"{EscapeXml(typeName)}\">");
                AppendRangeElement(sb, "range", rangeCond.range, indent + "  ");
                sb.AppendLine($"{indent}</condition>");
            }
            else if (condition is LineAlignmentTier tierCond)
            {
                sb.AppendLine($"{indent}<condition Class=\"{EscapeXml(typeName)}\">");
                sb.AppendLine($"{indent}  <tier>{EscapeXml(tierCond.tier.ToString())}</tier>");
                sb.AppendLine($"{indent}</condition>");
            }
        }

        // Order matches NovelDialogueOption fields
        private static void AppendOptionXml(StringBuilder sb, NovelDialogueOption opt, bool includeZeroAlignmentChange)
        {
            bool isBackAction = opt.action is BackAction;
            sb.AppendLine("      <li>");
            sb.AppendLine($"        <textKey>{EscapeXml(opt.textKey)}</textKey>");

            if (includeZeroAlignmentChange || opt.alignmentChange != 0f)
                sb.AppendLine($"        <alignmentChange>{opt.alignmentChange:0.##}</alignmentChange>");
            // BackAction only exports display text, optional alignment delta, and icon.
            if (isBackAction)
            {
                AppendOptionalElement(sb, "iconPath", opt.iconPath, "        ");
                AppendActionXml(sb, opt.action, "        ");
                sb.AppendLine("      </li>");
                return;
            }

            AppendRangeElement(sb, "alignmentRange", opt.alignmentRange, "        ");
            AppendOptionalElement(sb, "requiredDialogueFlag", opt.requiredDialogueFlag, "        ");
            AppendOptionalElement(sb, "forbiddenDialogueFlag", opt.forbiddenDialogueFlag, "        ");
            AppendOptionalElement(sb, "setDialogueFlag", opt.setDialogueFlag, "        ");
            AppendOptionalElement(sb, "clearDialogueFlag", opt.clearDialogueFlag, "        ");
            AppendOptionalElement(sb, "iconPath", opt.iconPath, "        ");
            AppendOptionalElement(sb, "incidentDefName", opt.incidentDefName, "        ");
            AppendOptionalElement(sb, "questScriptDefName", opt.questScriptDefName, "        ");
            AppendActionXml(sb, opt.action, "        ");
            if (opt.consumeCasualCooldown)
                sb.AppendLine("        <consumeCasualCooldown>true</consumeCasualCooldown>");

            sb.AppendLine("      </li>");
        }

        private static void AppendActionXml(StringBuilder sb, NovelOptionAction action, string indent)
        {
            if (action == null) return;
            string typeName = action.GetType().FullName;
            // Skip exporting <action> when jump target or topic category is unset.
            if (action is GoToNodeAction goTo)
            {
                if (goTo.nextDialogueDefName.NullOrEmpty()) return;
                sb.AppendLine($"{indent}<action Class=\"{EscapeXml(typeName)}\">");
                sb.AppendLine($"{indent}  <nextDialogueDefName>{EscapeXml(goTo.nextDialogueDefName)}</nextDialogueDefName>");
                sb.AppendLine($"{indent}</action>");
                return;
            }
            if (action is StartTopicAction startTopic)
            {
                string topic = TopicCategoryHelper.Normalize(startTopic.topicCategory);
                if (string.IsNullOrWhiteSpace(topic)) return;
                sb.AppendLine($"{indent}<action Class=\"{EscapeXml(typeName)}\">");
                sb.AppendLine($"{indent}  <topicCategory>{EscapeXml(topic)}</topicCategory>");
                sb.AppendLine($"{indent}</action>");
                return;
            }
            sb.AppendLine($"{indent}<action Class=\"{EscapeXml(typeName)}\" />");
        }

        private static void AppendOptionalElement(StringBuilder sb, string tagName, string value, string indent)
        {
            if (!value.NullOrEmpty()) sb.AppendLine($"{indent}<{tagName}>{EscapeXml(value)}</{tagName}>");
        }

        private static void AppendRangeElement(StringBuilder sb, string tagName, FloatRange range, string indent) =>
            sb.AppendLine($"{indent}<{tagName}>{range.min:0.##}~{range.max:0.##}</{tagName}>");

        private static void AppendListXml(StringBuilder sb, string tagName, IEnumerable<string> items, string indent)
        {
            List<string> list = items?.Where(x => !x.NullOrEmpty()).ToList();
            if (list == null || list.Count == 0) return;

            sb.AppendLine($"{indent}<{tagName}>");
            foreach (string item in list) sb.AppendLine($"{indent}  <li>{EscapeXml(item)}</li>");
            sb.AppendLine($"{indent}</{tagName}>");
        }

        private static List<string> CleanDistinctStrings(IEnumerable<string> rawItems) =>
            (rawItems ?? Enumerable.Empty<string>())
                .Where(s => !s.NullOrEmpty())
                .Select(s => s.Trim())
                .Where(s => !string.IsNullOrEmpty(s))
                .Distinct()
                .ToList();

        private static List<string> CleanDistinctDefNames<TDef>(IEnumerable<TDef> defs) where TDef : Def =>
            (defs ?? Enumerable.Empty<TDef>())
                .Where(d => d != null && !d.defName.NullOrEmpty())
                .Select(d => d.defName.Trim())
                .Distinct()
                .ToList();
    }
}
