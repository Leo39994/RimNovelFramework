using System;
using UnityEngine;
using Verse;

namespace RimNovelFramework
{
    // Localization and tooltip helpers for Window_NovelEditor.
    public static class NovelEditorTranslate
    {
        public const string Prefix = "RimNovel.Editor.";
        public const string TipSuffix = ".Tip";

        public static string NormalizeKey(string key)
        {
            if (key.NullOrEmpty()) return string.Empty;
            return key.StartsWith(Prefix, StringComparison.Ordinal) ? key : Prefix + key;
        }

        public static string ToTipKey(string key)
        {
            if (key.NullOrEmpty()) return string.Empty;
            string fullKey = NormalizeKey(key);
            return fullKey.EndsWith(TipSuffix, StringComparison.Ordinal) ? fullKey : fullKey + TipSuffix;
        }

        public static string T(string key) => ResolveText(key, null);

        public static string T(string key, params NamedArgument[] args) => ResolveText(key, args);

        public static void Tip(Rect rect, string tipKey, params NamedArgument[] args)
        {
            string resolvedTipKey = ToTipKey(tipKey);
            if (resolvedTipKey.NullOrEmpty()) return;
            string text = ResolveText(resolvedTipKey, args);
            if (!text.NullOrEmpty())
                TooltipHandler.TipRegion(rect, text);
        }

        public static void LabelWithTip(Rect rect, string labelKey, string tipKey, params NamedArgument[] labelArgs)
        {
            Widgets.Label(rect, ResolveText(labelKey, labelArgs));
            Tip(rect, tipKey);
        }

        public static void CheckboxWithTip(Rect rect, string labelKey, string tipKey, ref bool value)
        {
            Widgets.CheckboxLabeled(rect, T(labelKey), ref value);
            Tip(rect, tipKey);
        }

        public static bool ButtonWithTip(Rect rect, string labelKey, string tipKey, bool drawBackground = true) =>
            ButtonWithTip(rect, labelKey, tipKey, null, null, drawBackground);

        public static bool ButtonWithTip(Rect rect, string labelKey, string tipKey, NamedArgument[] labelArgs, NamedArgument[] tipArgs = null, bool drawBackground = true)
        {
            bool clicked = Widgets.ButtonText(rect, ResolveText(labelKey, labelArgs), drawBackground: drawBackground);
            Tip(rect, tipKey, tipArgs);
            return clicked;
        }

        private static string ResolveText(string key, NamedArgument[] args)
        {
            string fullKey = NormalizeKey(key);
            if (fullKey.NullOrEmpty()) return string.Empty;
            return args != null && args.Length > 0 ? fullKey.Translate(args) : fullKey.Translate();
        }
    }
}
