using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace RimNovelFramework
{
    // Injects dialogue option into right-click FloatMenu on bound Pawns without requiring ThingComp
    [HarmonyPatch(typeof(Pawn), nameof(Pawn.GetFloatMenuOptions))]
    public static class Patch_Pawn_GetFloatMenuOptions
    {
        public static void Postfix(Pawn __instance, Pawn selPawn, ref IEnumerable<FloatMenuOption> __result)
        {
            if (__instance == null || selPawn == null || selPawn == __instance || selPawn.Dead || selPawn.Downed)
                return;

            var tracker = Find.World?.GetComponent<WorldComponent_NovelTracker>();
            NovelStoryDef story = tracker?.FindStoryDef(__instance);
            if (story == null) return;

            NovelDialogueDef startDef = tracker.GetStartDialogueForPawn(__instance);
            if (startDef == null) return;

            string displayName = tracker.GetStoryTargetDisplayName(__instance, startDef);
            var options = new List<FloatMenuOption>
            {
                new FloatMenuOption("RimNovel.Float_StartDialogue".Translate(displayName),
                () => GiveTalkJob(selPawn, __instance, startDef))
            };
            if (Prefs.DevMode)
            {
                options.Add(new FloatMenuOption(
                    $"[Dev] Open Node Graph ({displayName})",
                    () => Find.WindowStack.Add(new Window_DevStoryWeb(selPawn, __instance, story.defName))));
            }
            __result = (__result ?? []).Concat(options);
        }

        public static void GiveTalkJob(Pawn actor, Pawn target, NovelDialogueDef dialogue)
        {
            if (actor == null || target == null || dialogue == null || NovelJobDefOf.RimNovel_TalkWithPawn == null)
                return;

            Job job = JobMaker.MakeJob(NovelJobDefOf.RimNovel_TalkWithPawn, target);
            Find.World?.GetComponent<WorldComponent_NovelTracker>()?.RegisterJobTalk(job.loadID, dialogue);
            actor.jobs?.TryTakeOrderedJob(job, JobTag.Misc);
        }
    }

    // Renders dialogue status icon above bound Pawns alongside PawnHeadOverlays status effects
    [HarmonyPatch(typeof(PawnHeadOverlays), nameof(PawnHeadOverlays.RenderStatusOverlays))]
    public static class Patch_PawnHeadOverlays_RenderStatusOverlays
    {
        private static readonly FieldInfo PawnField =
            AccessTools.Field(typeof(PawnHeadOverlays), "pawn");

        public static void Postfix(PawnHeadOverlays __instance, Vector3 offset, Quaternion quat, Mesh headMesh)
        {
            if (__instance == null || PawnField == null)
                return;

            if (PawnField.GetValue(__instance) is not Pawn pawn || !pawn.Spawned)
                return;

            var tracker = Find.World?.GetComponent<WorldComponent_NovelTracker>();
            if (tracker?.FindStoryDef(pawn) == null)
                return;

            NovelPawnOverlayDrawer.RenderPawnOverlay(pawn, tracker.GetOverheadState(pawn));
        }
    }
}
