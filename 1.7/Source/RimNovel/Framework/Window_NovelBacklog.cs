using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;

namespace RimNovelFramework
{
    public class Window_NovelBacklog : Window
    {
        private readonly Pawn target;
        private readonly string speakerOverride;
        private readonly List<NovelHistoryEntry> fallbackEntries;
        private Vector2 scrollPos;

        public override Vector2 InitialSize => new Vector2(880f, 620f);

        public Window_NovelBacklog(List<NovelHistoryEntry> entries, Pawn target = null, string speakerOverride = null)
        {
            this.target = target;
            this.speakerOverride = speakerOverride;
            fallbackEntries = entries ?? new List<NovelHistoryEntry>();
            forcePause = true;
            absorbInputAroundWindow = true;
            doCloseX = true;
        }

        public override void DoWindowContents(Rect inRect)
        {
            WorldComponent_NovelTracker tracker = Find.World?.GetComponent<WorldComponent_NovelTracker>();
            List<NovelHistoryEntry> items = tracker != null ? tracker.GetHistoryEntries(target) : fallbackEntries;

            string speakerName = !speakerOverride.NullOrEmpty()
                ? speakerOverride
                : (tracker?.GetStoryTargetDisplayName(target) ?? target?.LabelShort);

            string titleText = !speakerName.NullOrEmpty() ? $"Backlog - {speakerName}" : "Backlog";
            AutoSizedWidgets.LabelWithWidth(
                new Vector2(inRect.x, inRect.y),
                titleText,
                inRect.width,
                height: 36f,
                font: GameFont.Medium
            );

            Rect outRect = new Rect(inRect.x, inRect.y + 44f, inRect.width, inRect.height - 48f);
            float innerWidth = outRect.width - 20f;
            float textWidth = innerWidth - 14f;

            var dayGroups = items
                .GroupBy(e => e.daysPassed)
                .OrderByDescending(g => g.Key)
                .ToList();

            float totalHeight = dayGroups.Sum(g =>
                46f + g.Sum(item => Text.CalcHeight($"[{item.speaker}] {item.text}", textWidth) + 12f));

            Widgets.BeginScrollView(outRect, ref scrollPos, new Rect(0f, 0f, innerWidth, Mathf.Max(totalHeight, outRect.height)));
            DrawDayGroups(dayGroups, innerWidth, textWidth);
            Widgets.EndScrollView();
        }

        private static void DrawDayGroups(List<IGrouping<int, NovelHistoryEntry>> dayGroups, float innerWidth, float textWidth)
        {
            float y = 0f;
            foreach (IGrouping<int, NovelHistoryEntry> grp in dayGroups)
            {
                string sampleDate = grp.FirstOrDefault()?.dateLabel;
                string headerText = sampleDate.NullOrEmpty() ? $"Day {grp.Key}" : $"{sampleDate} (Day {grp.Key})";

                Rect headerRect = new Rect(0f, y, innerWidth, 28f);
                Widgets.DrawBoxSolid(headerRect, new Color(0.16f, 0.22f, 0.28f, 0.9f));
                GUI.color = new Color(0.55f, 0.85f, 1f);
                AutoSizedWidgets.LabelWithWidth(
                    new Vector2(headerRect.x + 10f, headerRect.y + 4f),
                    headerText,
                    headerRect.width - 20f,
                    height: 20f,
                    font: GameFont.Small
                );
                GUI.color = Color.white;
                y += 34f;

                foreach (NovelHistoryEntry item in grp)
                {
                    string line = $"[{item.speaker}] {item.text}";
                    float h = Text.CalcHeight(line, textWidth);
                    GUI.color = item.isChoice ? new Color(0.75f, 0.92f, 1f) : Color.white;
                    AutoSizedWidgets.LabelWithWidth(
                        new Vector2(14f, y),
                        line,
                        textWidth,
                        height: h,
                        font: GameFont.Small
                    );
                    GUI.color = Color.white;
                    y += h + 12f;
                }

                y += 12f;
            }
        }
    }
}
