using System;
using UnityEngine;
using Verse;

namespace RimNovelFramework
{
    // Thin localization and tooltip helpers for Window_NovelEditor UI controls
    public static class NovelEditorTranslate
    {
        public const string Prefix = "RimNovel.Editor_";

        // --- Key Resolution & Localization ---

        private static string ResolveKey(string key) =>
            key.NullOrEmpty()
                ? string.Empty
                : (key.StartsWith(Prefix, StringComparison.Ordinal) ? key : Prefix + key);

        public static string T(string key)
        {
            string fullKey = ResolveKey(key);
            return fullKey.NullOrEmpty() ? string.Empty : fullKey.Translate();
        }

        public static string T(string key, params NamedArgument[] args)
        {
            string fullKey = ResolveKey(key);
            return fullKey.NullOrEmpty() ? string.Empty : fullKey.Translate(args);
        }

        // --- Tooltip & Composite Widget Helpers ---

        public static void Tip(Rect rect, string tipKey, params NamedArgument[] args)
        {
            string text = args != null && args.Length > 0 ? T(tipKey, args) : T(tipKey);
            if (!text.NullOrEmpty())
                TooltipHandler.TipRegion(rect, text);
        }

        public static void LabelWithTip(Rect rect, string labelKey, string tipKey, params NamedArgument[] labelArgs)
        {
            string text = labelArgs != null && labelArgs.Length > 0 ? T(labelKey, labelArgs) : T(labelKey);
            Widgets.Label(rect, text);
            Tip(rect, tipKey);
        }

        public static void CheckboxWithTip(Rect rect, string labelKey, string tipKey, ref bool value)
        {
            Widgets.CheckboxLabeled(rect, T(labelKey), ref value);
            Tip(rect, tipKey);
        }

        public static bool ButtonWithTip(Rect rect, string labelKey, string tipKey, bool drawBackground = true)
        {
            bool clicked = Widgets.ButtonText(rect, T(labelKey), drawBackground: drawBackground);
            Tip(rect, tipKey);
            return clicked;
        }

        public static bool ButtonWithTip(Rect rect, string labelKey, string tipKey, NamedArgument[] labelArgs, NamedArgument[] tipArgs = null, bool drawBackground = true)
        {
            bool clicked = Widgets.ButtonText(rect, T(labelKey, labelArgs), drawBackground: drawBackground);
            Tip(rect, tipKey, tipArgs ?? Array.Empty<NamedArgument>());
            return clicked;
        }
    }
}
