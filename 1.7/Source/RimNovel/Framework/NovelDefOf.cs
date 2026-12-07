using RimWorld;
using Verse;

namespace RimNovelFramework
{
    [DefOf]
    public static class NovelJobDefOf
    {
        public static JobDef RimNovel_TalkWithPawn;

        static NovelJobDefOf()
        {
            DefOfHelper.EnsureInitializedInCtor(typeof(NovelJobDefOf));
        }
    }
}
