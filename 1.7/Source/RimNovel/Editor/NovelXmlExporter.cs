using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Verse;

namespace RimNovelFramework
{
    // Exports editor dialogue nodes and NovelStoryDef definitions into RimWorld XML files
    public static class NovelXmlExporter
    {
        // --- File & Directory Export ---

        public static string GetExportDirectoryPath()
        {
            string exportDir = Path.Combine(
                GenFilePaths.SaveDataFolderPath,
                "RimNovelFramework",
                "ExportedDefs");
            if (!Directory.Exists(exportDir))
                Directory.CreateDirectory(exportDir);
            return exportDir;
        }

        // Groups valid editor nodes by storyDefName and writes one XML Def file per story
        public static string ExportNodesByStoryDefToFiles(IEnumerable<NovelEditorNode> sourceNodes)
        {
            string exportDir = GetExportDirectoryPath();
            List<NovelEditorNode> validNodes = (sourceNodes ?? Enumerable.Empty<NovelEditorNode>())
                .Where(n => n != null && !n.defName.NullOrEmpty() && !n.storyDefName.NullOrEmpty())
                .ToList();

            var grouped = validNodes.GroupBy(n => n.storyDefName.Trim());

            int fileCount = 0;
            foreach (var group in grouped)
            {
                NovelEditorCharacterProfile profile = GlobalNovelAuthoringStore.Profiles
                    .FirstOrDefault(p => p != null && p.storyDefName == group.Key);
                NovelTargetAssignment assignment = GlobalNovelAuthoringStore.TargetAssignments
                    .FirstOrDefault(a => a != null && a.enabled && a.storyDefName == group.Key);

                string safeStoryDefName = SanitizeFileName(group.Key);
                string filePath = Path.Combine(exportDir, $"{safeStoryDefName}.xml");
                File.WriteAllText(
                    filePath,
                    BuildXmlForNodes(group, profile: profile, assignment: assignment),
                    new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
                fileCount++;
            }

            return $"Exported {validNodes.Count} nodes across {fileCount} NovelStoryDef file(s) to:\n{exportDir}";
        }

        // --- XML Document & StoryDef Serialization ---

        public static string BuildXmlForNodes(
            IEnumerable<NovelEditorNode> targetNodes,
            bool includeZeroAlignmentDelta = false,
            NovelEditorCharacterProfile profile = null,
            NovelTargetAssignment assignment = null)
        {
            var sb = new StringBuilder();
            sb.AppendLine("<Defs>");
            AppendStoryDefXml(sb, profile, assignment);

            int index = 0;
            foreach (NovelEditorNode node in targetNodes ?? Enumerable.Empty<NovelEditorNode>())
            {
                if (node == null) continue;
                index++;
                AppendNodeXml(sb, node, index, includeZeroAlignmentDelta);
            }
            sb.AppendLine("</Defs>");
            return sb.ToString();
        }

        // Serializes a character profile and its matching target assignments into a NovelStoryDef XML element
        private static void AppendStoryDefXml(StringBuilder sb, NovelEditorCharacterProfile profile, NovelTargetAssignment assignment)
        {
            if (profile == null || profile.storyDefName.NullOrEmpty()) return;

            string storyDefName = profile.storyDefName.Trim();
            string label = !profile.fixedName.NullOrEmpty() ? profile.fixedName.Trim() : storyDefName;
            List<string> initialFlags = (profile.initialFlags ?? new List<string>())
                .Where(f => !f.NullOrEmpty())
                .Select(f => f.Trim())
                .Distinct()
                .ToList();

            List<NovelTargetAssignment> matchingAssignments = GlobalNovelAuthoringStore.TargetAssignments
                .Where(a => a != null && a.enabled && a.storyDefName == storyDefName && !a.targetDefOrThingId.NullOrEmpty())
                .ToList();

            if (assignment != null && assignment.enabled && !assignment.targetDefOrThingId.NullOrEmpty() && !matchingAssignments.Contains(assignment))
                matchingAssignments.Add(assignment);

            List<string> raceDefs = matchingAssignments
                .Where(a => a.scope == NovelAssignmentScope.RaceThingDef)
                .Select(a => a.targetDefOrThingId.Trim())
                .Distinct()
                .ToList();

            List<string> kindDefs = matchingAssignments
                .Where(a => a.scope == NovelAssignmentScope.PawnKind)
                .Select(a => a.targetDefOrThingId.Trim())
                .Distinct()
                .ToList();

            string specificPawnId = matchingAssignments
                .FirstOrDefault(a => a.scope == NovelAssignmentScope.SpecificPawn)?.targetDefOrThingId?.Trim();

            sb.AppendLine("  <RimNovelFramework.NovelStoryDef>");
            sb.AppendLine($"    <defName>{EscapeXml(storyDefName)}</defName>");
            sb.AppendLine($"    <label>{EscapeXml(label)}</label>");

            if (!profile.fixedName.NullOrEmpty())
                sb.AppendLine($"    <fixedName>{EscapeXml(profile.fixedName)}</fixedName>");

            if (raceDefs.Count > 0)
            {
                sb.AppendLine("    <raceThingDefs>");
                foreach (string r in raceDefs)
                    sb.AppendLine($"      <li>{EscapeXml(r)}</li>");
                sb.AppendLine("    </raceThingDefs>");
            }

            if (kindDefs.Count > 0)
            {
                sb.AppendLine("    <pawnKindDefs>");
                foreach (string k in kindDefs)
                    sb.AppendLine($"      <li>{EscapeXml(k)}</li>");
                sb.AppendLine("    </pawnKindDefs>");
            }

            if (!specificPawnId.NullOrEmpty())
                sb.AppendLine($"    <specificPawnThingID>{EscapeXml(specificPawnId)}</specificPawnThingID>");

            if (!profile.alignmentLabel.NullOrEmpty())
                sb.AppendLine($"    <alignmentLabelKey>{EscapeXml(profile.alignmentLabel)}</alignmentLabelKey>");
            if (!profile.negativeTierLabel.NullOrEmpty())
                sb.AppendLine($"    <negativeTierKey>{EscapeXml(profile.negativeTierLabel)}</negativeTierKey>");
            if (!profile.neutralTierLabel.NullOrEmpty())
                sb.AppendLine($"    <neutralTierKey>{EscapeXml(profile.neutralTierLabel)}</neutralTierKey>");
            if (!profile.positiveTierLabel.NullOrEmpty())
                sb.AppendLine($"    <positiveTierKey>{EscapeXml(profile.positiveTierLabel)}</positiveTierKey>");

            sb.AppendLine($"    <defaultAlignment>{(assignment?.defaultAlignment ?? 0f):0.##}</defaultAlignment>");
            sb.AppendLine($"    <negativeThreshold>{profile.negativeThreshold:0.##}</negativeThreshold>");
            sb.AppendLine($"    <positiveThreshold>{profile.positiveThreshold:0.##}</positiveThreshold>");
            sb.AppendLine($"    <syncAcrossPawns>{((assignment?.syncStoryAcrossPawns ?? false) ? "true" : "false")}</syncAcrossPawns>");
            sb.AppendLine($"    <casualCooldownDays>{Math.Max(0, profile.casualCooldownDays)}</casualCooldownDays>");

            if (!profile.defaultPortraitPath.NullOrEmpty())
                sb.AppendLine($"    <defaultPortraitPath>{EscapeXml(profile.defaultPortraitPath)}</defaultPortraitPath>");
            if (!profile.negativePortraitPath.NullOrEmpty())
                sb.AppendLine($"    <negativePortraitPath>{EscapeXml(profile.negativePortraitPath)}</negativePortraitPath>");
            if (!profile.positivePortraitPath.NullOrEmpty())
                sb.AppendLine($"    <positivePortraitPath>{EscapeXml(profile.positivePortraitPath)}</positivePortraitPath>");

            if (initialFlags.Count > 0)
            {
                sb.AppendLine("    <initialFlags>");
                foreach (string flag in initialFlags)
                    sb.AppendLine($"      <li>{EscapeXml(flag)}</li>");
                sb.AppendLine("    </initialFlags>");
            }

            sb.AppendLine("  </RimNovelFramework.NovelStoryDef>");
        }

        // --- DialogueNode, Role & Action Serialization ---

        private static void AppendNodeXml(StringBuilder sb, NovelEditorNode node, int fallbackIndex, bool includeZeroAlignmentDelta)
        {
            if (node == null) return;

            string effectiveDefName = node.defName.NullOrEmpty()
                ? $"{node.storyDefName}_Unnamed_{fallbackIndex}"
                : node.defName;
            NovelFlagGate nodeGate = node.flagGate ?? new NovelFlagGate();

            sb.AppendLine("  <RimNovelFramework.NovelDialogueDef>");
            sb.AppendLine($"    <defName>{EscapeXml(effectiveDefName)}</defName>");
            sb.AppendLine($"    <label>{EscapeXml(effectiveDefName)}</label>");
            sb.AppendLine($"    <storyDefName>{EscapeXml(node.storyDefName)}</storyDefName>");
            AppendRoleXml(sb, node.nodeRole, "    ");

            if (!nodeGate.requiredFlag.NullOrEmpty())
                sb.AppendLine($"    <requiredDialogueFlag>{EscapeXml(nodeGate.requiredFlag)}</requiredDialogueFlag>");
            if (!nodeGate.forbiddenFlag.NullOrEmpty())
                sb.AppendLine($"    <forbiddenDialogueFlag>{EscapeXml(nodeGate.forbiddenFlag)}</forbiddenDialogueFlag>");
            if (!node.portraitPath.NullOrEmpty())
                sb.AppendLine($"    <portraitPath>{EscapeXml(node.portraitPath)}</portraitPath>");
            if (!node.negativePortraitPath.NullOrEmpty())
                sb.AppendLine($"    <negativePortraitPath>{EscapeXml(node.negativePortraitPath)}</negativePortraitPath>");
            if (!node.positivePortraitPath.NullOrEmpty())
                sb.AppendLine($"    <positivePortraitPath>{EscapeXml(node.positivePortraitPath)}</positivePortraitPath>");
            if (!node.voiceClipPath.NullOrEmpty())
                sb.AppendLine($"    <voiceClipPath>{EscapeXml(node.voiceClipPath)}</voiceClipPath>");

            sb.AppendLine($"    <dialogueTextKey>{EscapeXml(node.dialogueText)}</dialogueTextKey>");

            if (node.options != null && node.options.Count > 0)
            {
                sb.AppendLine("    <options>");
                foreach (NovelEditorOption opt in node.options)
                {
                    if (opt == null) continue;
                    AppendOptionXml(sb, opt, includeZeroAlignmentDelta);
                }
                sb.AppendLine("    </options>");
            }

            sb.AppendLine("  </RimNovelFramework.NovelDialogueDef>");
        }

        private static void AppendOptionXml(StringBuilder sb, NovelEditorOption opt, bool includeZeroAlignmentDelta)
        {
            NovelFlagGate optGate = opt.flagGate ?? new NovelFlagGate();
            bool isBackAction = opt.action is BackAction;

            sb.AppendLine("      <li>");
            sb.AppendLine($"        <optionTextKey>{EscapeXml(opt.optionText)}</optionTextKey>");
            if (!opt.iconPath.NullOrEmpty())
                sb.AppendLine($"        <iconPath>{EscapeXml(opt.iconPath)}</iconPath>");

            if (includeZeroAlignmentDelta || opt.alignmentDelta != 0f)
                sb.AppendLine($"        <alignmentDelta>{opt.alignmentDelta:0.##}</alignmentDelta>");

            sb.AppendLine($"        <requiredAlignmentRange>{FormatRange(opt.requiredAlignmentRange)}</requiredAlignmentRange>");
            if (!optGate.requiredFlag.NullOrEmpty())
                sb.AppendLine($"        <requiredDialogueFlag>{EscapeXml(optGate.requiredFlag)}</requiredDialogueFlag>");
            if (!optGate.forbiddenFlag.NullOrEmpty())
                sb.AppendLine($"        <forbiddenDialogueFlag>{EscapeXml(optGate.forbiddenFlag)}</forbiddenDialogueFlag>");
            if (!opt.setDialogueFlag.NullOrEmpty())
                sb.AppendLine($"        <setDialogueFlag>{EscapeXml(opt.setDialogueFlag)}</setDialogueFlag>");
            if (!opt.clearDialogueFlag.NullOrEmpty())
                sb.AppendLine($"        <clearDialogueFlag>{EscapeXml(opt.clearDialogueFlag)}</clearDialogueFlag>");

            AppendActionXml(sb, opt.action, "        ");

            if (!isBackAction)
            {
                if (!opt.incidentDefName.NullOrEmpty())
                    sb.AppendLine($"        <incidentDefName>{EscapeXml(opt.incidentDefName)}</incidentDefName>");
                if (!opt.questScriptDefName.NullOrEmpty())
                    sb.AppendLine($"        <questScriptDefName>{EscapeXml(opt.questScriptDefName)}</questScriptDefName>");
                if (opt.consumeCasualCooldown)
                    sb.AppendLine("        <consumeCasualCooldown>true</consumeCasualCooldown>");
            }

            sb.AppendLine("      </li>");
        }

        // Serializes polymorphic NovelNodeRoleConfig subclasses with RimWorld XML Class attributes
        private static void AppendRoleXml(StringBuilder sb, NovelNodeRoleConfig roleCfg, string indent)
        {
            NovelNodeRoleConfig effectiveRole = roleCfg ?? new SubNodeRole();
            string typeName = effectiveRole.GetType().FullName;

            if (effectiveRole is CasualEntryRole casual)
            {
                string category = NovelTopicCategoryHelper.Normalize(casual.topicCategory);
                sb.AppendLine($"{indent}<nodeRole Class=\"{EscapeXml(typeName)}\">");
                if (!NovelTopicCategoryHelper.IsUnspecified(category))
                    sb.AppendLine($"{indent}  <topicCategory>{EscapeXml(category)}</topicCategory>");
                sb.AppendLine($"{indent}  <requiredAlignmentRange>{FormatRange(casual.requiredAlignmentRange)}</requiredAlignmentRange>");
                sb.AppendLine($"{indent}</nodeRole>");
                return;
            }

            if (effectiveRole is StoryEntryRole story)
            {
                sb.AppendLine($"{indent}<nodeRole Class=\"{EscapeXml(typeName)}\">");
                sb.AppendLine($"{indent}  <requiredAlignmentRange>{FormatRange(story.requiredAlignmentRange)}</requiredAlignmentRange>");
                if (story.conditionMinDaysSinceStart > 0f)
                    sb.AppendLine($"{indent}  <conditionMinDaysSinceStart>{story.conditionMinDaysSinceStart}</conditionMinDaysSinceStart>");
                if (story.requiredCompletedQuests.Count > 0)
                {
                    sb.AppendLine($"{indent}  <requiredCompletedQuests>");
                    foreach (string qDef in story.requiredCompletedQuests.Where(q => !q.NullOrEmpty()))
                        sb.AppendLine($"{indent}    <li>{EscapeXml(qDef)}</li>");
                    sb.AppendLine($"{indent}  </requiredCompletedQuests>");
                }
                sb.AppendLine($"{indent}  <prerequisiteLogic>{EscapeXml(story.prerequisiteLogic.ToString())}</prerequisiteLogic>");
                if (story.candidateSpawnQuests.Count > 0)
                {
                    sb.AppendLine($"{indent}  <candidateSpawnQuests>");
                    foreach (string qDef in story.candidateSpawnQuests.Where(q => !q.NullOrEmpty()))
                        sb.AppendLine($"{indent}    <li>{EscapeXml(qDef)}</li>");
                    sb.AppendLine($"{indent}  </candidateSpawnQuests>");
                }
                if (story.minDaysSinceQuestSuccess > 0f)
                    sb.AppendLine($"{indent}  <minDaysSinceQuestSuccess>{story.minDaysSinceQuestSuccess}</minDaysSinceQuestSuccess>");
                if (story.allowWhenQuestFailed)
                    sb.AppendLine($"{indent}  <allowWhenQuestFailed>true</allowWhenQuestFailed>");
                if (story.allowRepeatable)
                    sb.AppendLine($"{indent}  <allowRepeatable>true</allowRepeatable>");
                sb.AppendLine($"{indent}</nodeRole>");
                return;
            }

            sb.AppendLine($"{indent}<nodeRole Class=\"{EscapeXml(typeName)}\" />");
        }

        private static void AppendActionXml(StringBuilder sb, NovelOptionAction action, string indent)
        {
            if (action == null) return;

            string typeName = action.GetType().FullName;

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
                string topic = NovelTopicCategoryHelper.Normalize(startTopic.topicCategory);
                if (!NovelTopicCategoryHelper.IsUnspecified(topic))
                {
                    sb.AppendLine($"{indent}<action Class=\"{EscapeXml(typeName)}\">");
                    sb.AppendLine($"{indent}  <topicCategory>{EscapeXml(topic)}</topicCategory>");
                    sb.AppendLine($"{indent}</action>");
                    return;
                }
            }

            sb.AppendLine($"{indent}<action Class=\"{EscapeXml(typeName)}\" />");
        }

        // --- Formatting & Sanitization Helpers ---

        private static string FormatRange(FloatRange range) => $"{range.min:0.##}~{range.max:0.##}";

        internal static string SanitizeFileName(string name, string fallback = "Default")
        {
            if (string.IsNullOrWhiteSpace(name)) return fallback;
            foreach (char c in Path.GetInvalidFileNameChars())
                name = name.Replace(c, '_');
            return string.IsNullOrWhiteSpace(name) ? fallback : name.Trim();
        }

        internal static string EscapeXml(string s) =>
            string.IsNullOrEmpty(s) ? string.Empty : s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");
    }
}
