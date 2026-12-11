using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimNovelFramework
{
    // Dev-only read-only node graph viewer: double-click opens dialogue immediately.
    public class Window_DevStoryWeb : Window
    {
        private readonly Pawn initiator;
        private readonly Pawn target;
        private readonly string storyDefName;

        private StoryWebViewportState view = StoryWebViewportState.CreateDefault();
        private int selectedStoryNodeIndex;

        public override Vector2 InitialSize => new Vector2(1200f, 740f);

        public Window_DevStoryWeb(Pawn initiator, Pawn target, string storyDefName)
        {
            this.initiator = initiator;
            this.target = target;
            this.storyDefName = storyDefName ?? string.Empty;

            forcePause = true;
            absorbInputAroundWindow = true;
            closeOnClickedOutside = false;
            doCloseX = true;
            doWindowBackground = true;
            drawShadow = true;

            GlobalNovelAuthoringStore.LoadFromDisk();
            GlobalNovelAuthoringStore.SeedDefaultsIfEmpty();
            GlobalNovelAuthoringStore.EnsureStoryDefsForAllNodes();
            if (!this.storyDefName.NullOrEmpty())
                StoryWebUtility.ApplyFlowLayout(this.storyDefName);
        }

        public override void DoWindowContents(Rect inRect)
        {
            if (!Prefs.DevMode || target == null || storyDefName.NullOrEmpty()) { Close(); return; }

            var storyNodes = GlobalNovelAuthoringStore.GetNodesForStory(storyDefName);
            string targetName = Find.World?.GetComponent<WorldComponent_NovelTracker>()?.GetStoryTargetDisplayName(target) ?? target.LabelShort;
            Widgets.Label(new Rect(inRect.x, inRect.y, inRect.width, 30f), $"[Dev Read-Only] Story: <b>{storyDefName}</b> | Target: <b>{targetName}</b> | Double-click a node to start dialogue.");

            Rect canvasOut = new Rect(inRect.x, inRect.y + 36f, inRect.width, inRect.height - 38f);
            StoryWebUtility.DrawStoryWebBox(canvasOut, storyNodes, ref view, ref selectedStoryNodeIndex, null, DrawReadOnlyNodeCard);
        }

        private bool DrawReadOnlyNodeCard(NovelEditorNode node, int storyNodeIndex)
        {
            float z = view.Zoom;
            bool isSelected = storyNodeIndex == selectedStoryNodeIndex;
            Rect cardRect = new Rect(node.webPosition.x * z, node.webPosition.y * z, StoryWebUtility.BaseCardWidth * z, StoryWebUtility.BaseCardHeight * z);

            if (StoryWebUtility.DetectCardClick(cardRect, storyNodeIndex, GlobalNovelAuthoringStore.Nodes.IndexOf(node), ref selectedStoryNodeIndex, ref view, out bool isDoubleClick))
            {
                Event.current.Use();
                if (isDoubleClick && node?.dialogue != null && target != null)
                {
                    Close(doCloseSound: false);
                    Find.WindowStack.Add(new Window_NovelDialogue(initiator, target, node.dialogue));
                    return true;
                }
            }

            Widgets.DrawBoxSolidWithOutline(
                cardRect,
                isSelected ? StoryWebUtility.SelectedCardBgColor : StoryWebUtility.CardBgColor,
                isSelected ? StoryWebUtility.SelectedBorderColor : StoryWebUtility.DefaultBorderColor,
                isSelected ? 2 : 1);

            NovelNodeKind kind = node.dialogue.nodeKind?.Kind ?? NovelNodeKind.SubNode;
            string topicInfo = node.dialogue.nodeKind is CasualEntryNode casual
                ? $" | Topic: {(casual.topicCategory.NullOrEmpty() ? "(None)" : casual.topicCategory.Trim())}"
                : string.Empty;

            float innerX = cardRect.x + 8f * z;
            float innerW = cardRect.width - 16f * z;
            string preview = node.dialogue.lines?.FirstOrDefault()?.textKey ?? string.Empty;
            if (preview.CanTranslate()) preview = preview.Translate().ToString();

            GameFont prevFont = Text.Font;
            Text.Font = z < 0.72f ? GameFont.Tiny : GameFont.Small;
            Widgets.Label(new Rect(innerX, cardRect.y + 6f * z, innerW, 20f * z), $"<b>{node.dialogue.defName}</b>");
            Widgets.Label(new Rect(innerX, cardRect.y + 26f * z, innerW, 18f * z), $"Kind: {kind}{topicInfo}");
            Widgets.Label(new Rect(innerX, cardRect.y + 48f * z, innerW, 56f * z), preview);
            Text.Font = prevFont;

            TooltipHandler.TipRegion(cardRect, $"{node.dialogue.defName} ({kind}{topicInfo})\nDouble-click to start dialogue.");
            return false;
        }
    }
}
