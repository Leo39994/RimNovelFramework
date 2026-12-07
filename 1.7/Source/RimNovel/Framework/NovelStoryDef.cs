using System.Collections.Generic;
using Verse;

namespace RimNovelFramework
{
    // Storyline definition mapping target pawns, alignment tiers, cooldowns, and initial dialogue state
    public class NovelStoryDef : Def
    {
        public string fixedName;

        // Target scopes matched when no specific Pawn ThingID overrides them
        public List<ThingDef> raceThingDefs = new List<ThingDef>();
        public List<PawnKindDef> pawnKindDefs = new List<PawnKindDef>();
        public string specificPawnThingID;

        public string alignmentLabelKey;
        public string negativeTierKey;
        public string neutralTierKey;
        public string positiveTierKey;

        public float defaultAlignment = 0f;
        public float negativeThreshold = -30f;
        public float positiveThreshold = 30f;

        public bool syncAcrossPawns = false;
        public int casualCooldownDays = 1;
        public List<string> initialFlags = new List<string>();

        public string defaultPortraitPath;
        public string negativePortraitPath;
        public string positivePortraitPath;

        // Checks specific Pawn override first, then PawnKindDef and race ThingDef
        public bool MatchesPawn(Pawn pawn)
        {
            if (pawn == null) return false;
            if (!specificPawnThingID.NullOrEmpty() && pawn.ThingID == specificPawnThingID) return true;
            if (pawnKindDefs != null && pawn.kindDef != null && pawnKindDefs.Contains(pawn.kindDef)) return true;
            if (raceThingDefs != null && pawn.def != null && raceThingDefs.Contains(pawn.def)) return true;
            return false;
        }

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string err in base.ConfigErrors())
                yield return err;

            if (defName.NullOrEmpty())
                yield return "[RimNovelFramework] NovelStoryDef is missing required <defName>.";

            if (negativeThreshold >= positiveThreshold)
                yield return $"[RimNovelFramework] NovelStoryDef '{defName}' has invalid thresholds ({negativeThreshold} >= {positiveThreshold}).";

            if (casualCooldownDays < 0)
                yield return $"[RimNovelFramework] NovelStoryDef '{defName}' has negative casualCooldownDays ({casualCooldownDays}).";

            if (raceThingDefs != null)
            {
                foreach (ThingDef race in raceThingDefs)
                {
                    if (race != null && !race.defName.NullOrEmpty() && DefDatabase<ThingDef>.GetNamedSilentFail(race.defName) == null)
                        yield return $"[RimNovelFramework] NovelStoryDef '{defName}' references invalid raceThingDef '{race.defName}'.";
                }
            }

            if (pawnKindDefs != null)
            {
                foreach (PawnKindDef kind in pawnKindDefs)
                {
                    if (kind != null && !kind.defName.NullOrEmpty() && DefDatabase<PawnKindDef>.GetNamedSilentFail(kind.defName) == null)
                        yield return $"[RimNovelFramework] NovelStoryDef '{defName}' references invalid pawnKindDef '{kind.defName}'.";
                }
            }
        }
    }
}
