using System.Collections.Generic;
using Verse;
using Verse.AI;

namespace RimNovelFramework
{
    // Walks initiator pawn next to target pawn and opens the visual novel window
    public class JobDriver_TalkWithPawn : JobDriver
    {
        private Pawn TargetPawn => job.GetTarget(TargetIndex.A).Thing as Pawn;

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(job.targetA, job, 1, -1, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedOrNull(TargetIndex.A);
            this.FailOn(() => TargetPawn == null || TargetPawn.Dead || TargetPawn.Downed);

            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);

            Toil talk = ToilMaker.MakeToil("MakeNewToils");
            talk.initAction = delegate
            {
                Pawn actor = talk.actor;
                Pawn target = TargetPawn;
                if (actor == null || target == null) return;

                var tracker = Find.World?.GetComponent<WorldComponent_NovelTracker>();
                NovelDialogueDef dialogue = tracker?.ConsumeJobDialogue(job.loadID) ?? tracker?.GetStartDialogueForPawn(target);
                if (dialogue != null)
                {
                    Find.WindowStack.Add(new Window_NovelDialogue(actor, target, dialogue));
                }
                else
                {
                    NovelStoryDef story = tracker?.FindStoryDef(target);
                    string speakerLabel = tracker?.GetStoryTargetDisplayName(target) ?? target.LabelShort;
                    Log.Error($"[RimNovelFramework] No start dialogue found for story '{story?.defName ?? "<none>"}' on pawn '{speakerLabel}'.");
                }
            };
            yield return talk;
        }
    }
}
