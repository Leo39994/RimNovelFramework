using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;

namespace RimNovelFramework
{
    /// <summary>
    /// Reusable IMGUI widget helpers that dynamically measure text (or localization keys)
    /// to size controls automatically, with min/max clamping and optional tooltips.
    /// </summary>
    public static class AutoSizedWidgets
    {
        public const string TipSuffix = ".Tip";

        public const float DefaultMinWidth = 25f;
        public const float DefaultMaxWidth = 999f;
        public const float DefaultTextPadding = 16f;
        public const float ArrowOrSymbolPadding = 32f;
        public const float CheckboxBoxSize = 24f;
        public const float CheckboxGap = 6f;

        // --- Measure ---

        /// <summary>
        /// Computes a clamped single-line width for plain text (buttons, inline labels, dropdowns).
        /// </summary>
        public static float MeasureWidth(
            string text,
            bool hasArrowOrSymbol = false,
            bool isInlineLabel = false,
            float minWidth = DefaultMinWidth,
            float maxWidth = DefaultMaxWidth,
            GameFont? font = null)
        {
            GameFont prevFont = Text.Font;
            if (font.HasValue) Text.Font = font.Value;
            try
            {
                float measured = Text.CalcSize(text ?? string.Empty).x + (hasArrowOrSymbol ? ArrowOrSymbolPadding : DefaultTextPadding);
                if (isInlineLabel && !hasArrowOrSymbol)
                    measured = Mathf.Max(0f, measured - (DefaultTextPadding - 2f));
                return Mathf.Clamp(measured, minWidth, maxWidth);
            }
            finally
            {
                if (font.HasValue) Text.Font = prevFont;
            }
        }

        /// <summary>
        /// Computes a clamped width for a translated localization key.
        /// </summary>
        public static float MeasureLocWidth(
            string locKey,
            bool hasArrowOrSymbol = false,
            bool isInlineLabel = false,
            float minWidth = DefaultMinWidth,
            float maxWidth = DefaultMaxWidth,
            GameFont? font = null,
            params NamedArgument[] args) =>
            MeasureWidth(ResolveLoc(locKey, args), hasArrowOrSymbol, isInlineLabel, minWidth, maxWidth, font);

        /// <summary>
        /// Computes the maximum clamped width across multiple localization keys.
        /// </summary>
        public static float MeasureMaxLocWidth(
            IEnumerable<string> locKeys,
            bool hasArrowOrSymbol = false,
            bool isInlineLabel = false,
            float minWidth = DefaultMinWidth,
            float maxWidth = DefaultMaxWidth,
            GameFont? font = null) =>
            locKeys == null
                ? minWidth
                : Mathf.Clamp(
                    locKeys.DefaultIfEmpty(string.Empty).Max(k => MeasureLocWidth(k, hasArrowOrSymbol, isInlineLabel, minWidth, maxWidth, font)),
                    minWidth,
                    maxWidth);

        /// <summary>
        /// Computes the total width required for a checkbox box plus its label text.
        /// </summary>
        public static float MeasureCheckboxWidth(
            string text,
            float minWidth = DefaultMinWidth,
            float maxWidth = DefaultMaxWidth,
            GameFont? font = null) =>
            Mathf.Clamp(
                CheckboxBoxSize + CheckboxGap + MeasureWidth(text, hasArrowOrSymbol: false, isInlineLabel: true, minWidth, maxWidth, font),
                minWidth,
                maxWidth);

        /// <summary>
        /// Computes the total width required for a checkbox with a localized label.
        /// </summary>
        public static float MeasureLocCheckboxWidth(
            string locKey,
            float minWidth = DefaultMinWidth,
            float maxWidth = DefaultMaxWidth,
            GameFont? font = null,
            params NamedArgument[] args) =>
            MeasureCheckboxWidth(ResolveLoc(locKey, args), minWidth, maxWidth, font);

        // --- Label ---

        /// <summary>
        /// Draws a label sized to a localized string and returns the resulting Rect.
        /// </summary>
        public static Rect LocLabel(
            Vector2 pos,
            string locKey,
            float height = 22f,
            string tipLocKey = null,
            bool isInlineLabel = true,
            float minWidth = DefaultMinWidth,
            float maxWidth = DefaultMaxWidth,
            GameFont? font = null,
            params NamedArgument[] args)
        {
            string safeText = ResolveLoc(locKey, args);
            return LabelWithWidth(
                pos,
                safeText,
                MeasureWidth(safeText, hasArrowOrSymbol: false, isInlineLabel, minWidth, maxWidth, font),
                height,
                ResolveTipLoc(tipLocKey, args),
                font);
        }

        /// <summary>
        /// Draws a label with an explicit width (for example, after clamping to available space) and optional tooltip.
        /// </summary>
        public static Rect LabelWithWidth(
            Vector2 pos,
            string text,
            float width,
            float height = 22f,
            string tipText = null,
            GameFont? font = null)
        {
            GameFont prevFont = Text.Font;
            if (font.HasValue) Text.Font = font.Value;
            try
            {
                Rect rect = new Rect(pos.x, pos.y, Mathf.Max(0f, width), Mathf.Max(0f, height));
                Widgets.Label(rect, text ?? string.Empty);
                if (!tipText.NullOrEmpty())
                    TooltipHandler.TipRegion(rect, tipText);
                return rect;
            }
            finally
            {
                if (font.HasValue) Text.Font = prevFont;
            }
        }

        // --- Checkbox ---

        /// <summary>
        /// Draws a checkbox with a localized label and returns the resulting Rect.
        /// </summary>
        public static Rect LocCheckbox(
            Vector2 pos,
            string locKey,
            ref bool checkOn,
            float height = 26f,
            string tipLocKey = null,
            bool disabled = false,
            float minWidth = DefaultMinWidth,
            float maxWidth = DefaultMaxWidth,
            GameFont? font = null,
            params NamedArgument[] args)
        {
            string safeLabel = ResolveLoc(locKey, args);
            return CheckboxWithWidth(
                pos,
                safeLabel,
                ref checkOn,
                MeasureCheckboxWidth(safeLabel, minWidth, maxWidth, font),
                height,
                ResolveTipLoc(tipLocKey, args),
                disabled,
                font);
        }

        /// <summary>
        /// Draws a labeled checkbox with an explicit width and optional tooltip.
        /// </summary>
        public static Rect CheckboxWithWidth(
            Vector2 pos,
            string label,
            ref bool checkOn,
            float width,
            float height = 26f,
            string tipText = null,
            bool disabled = false,
            GameFont? font = null)
        {
            GameFont prevFont = Text.Font;
            if (font.HasValue) Text.Font = font.Value;
            try
            {
                Rect rect = new Rect(pos.x, pos.y, Mathf.Max(0f, width), Mathf.Max(0f, height));
                Widgets.CheckboxLabeled(rect, label ?? string.Empty, ref checkOn, disabled);
                if (!tipText.NullOrEmpty())
                    TooltipHandler.TipRegion(rect, tipText);
                return rect;
            }
            finally
            {
                if (font.HasValue) Text.Font = prevFont;
            }
        }

        // --- Button ---

        /// <summary>
        /// Draws a button sized to a localized label without returning the Rect.
        /// </summary>
        public static bool LocButton(
            Vector2 pos,
            string locKey,
            float height = 28f,
            string tipLocKey = null,
            bool hasArrowOrSymbol = false,
            float minWidth = DefaultMinWidth,
            float maxWidth = DefaultMaxWidth,
            GameFont? font = null,
            params NamedArgument[] args) =>
            LocButton(pos, locKey, out _, height, tipLocKey, hasArrowOrSymbol, minWidth, maxWidth, font, args);

        /// <summary>
        /// Draws a button sized to a localized label and outputs the resulting Rect.
        /// </summary>
        public static bool LocButton(
            Vector2 pos,
            string locKey,
            out Rect usedRect,
            float height = 28f,
            string tipLocKey = null,
            bool hasArrowOrSymbol = false,
            float minWidth = DefaultMinWidth,
            float maxWidth = DefaultMaxWidth,
            GameFont? font = null,
            params NamedArgument[] args)
        {
            string safeText = ResolveLoc(locKey, args);
            return ButtonWithWidth(
                pos,
                safeText,
                MeasureWidth(safeText, hasArrowOrSymbol, isInlineLabel: false, minWidth, maxWidth, font),
                height,
                out usedRect,
                ResolveTipLoc(tipLocKey, args),
                font);
        }

        /// <summary>
        /// Draws a right-aligned button sized to a localized label and outputs the resulting Rect.
        /// </summary>
        public static bool LocButtonRight(
            float rightX,
            float y,
            string locKey,
            out Rect usedRect,
            float height = 28f,
            string tipLocKey = null,
            bool hasArrowOrSymbol = false,
            float minWidth = DefaultMinWidth,
            float maxWidth = DefaultMaxWidth,
            GameFont? font = null,
            params NamedArgument[] args)
        {
            string safeText = ResolveLoc(locKey, args);
            float width = MeasureWidth(safeText, hasArrowOrSymbol, isInlineLabel: false, minWidth, maxWidth, font);
            return ButtonWithWidth(
                new Vector2(rightX - width, y),
                safeText,
                width,
                height,
                out usedRect,
                ResolveTipLoc(tipLocKey, args),
                font);
        }

        /// <summary>
        /// Draws a button with an explicit width and optional tooltip.
        /// </summary>
        public static bool ButtonWithWidth(
            Vector2 pos,
            string text,
            float width,
            float height,
            out Rect usedRect,
            string tipText = null,
            GameFont? font = null)
        {
            GameFont prevFont = Text.Font;
            if (font.HasValue) Text.Font = font.Value;
            try
            {
                usedRect = new Rect(pos.x, pos.y, Mathf.Max(0f, width), Mathf.Max(0f, height));
                bool clicked = Widgets.ButtonText(usedRect, text ?? string.Empty);
                if (!tipText.NullOrEmpty())
                    TooltipHandler.TipRegion(usedRect, tipText);
                return clicked;
            }
            finally
            {
                if (font.HasValue) Text.Font = prevFont;
            }
        }

        // --- Dropdown / FloatMenu Button ---

        /// <summary>
        /// Draws a FloatMenu trigger button sized to a localized current label plus an arrow suffix.
        /// </summary>
        public static Rect LocDropdownButton(
            Vector2 pos,
            string locKey,
            IEnumerable<FloatMenuOption> options,
            float height = 28f,
            string tipLocKey = null,
            string arrowSuffix = " ▾",
            float minWidth = DefaultMinWidth,
            float maxWidth = DefaultMaxWidth,
            GameFont? font = null,
            params NamedArgument[] args) =>
            DropdownButton(
                pos,
                ResolveLoc(locKey, args),
                options,
                height,
                ResolveTipLoc(tipLocKey, args),
                arrowSuffix,
                minWidth,
                maxWidth,
                font);

        /// <summary>
        /// Draws a right-aligned FloatMenu trigger button sized to a localized current label plus an arrow suffix.
        /// </summary>
        public static Rect LocDropdownButtonRight(
            float rightX,
            float y,
            string locKey,
            IEnumerable<FloatMenuOption> options,
            float height = 28f,
            string tipLocKey = null,
            string arrowSuffix = " ▾",
            float minWidth = DefaultMinWidth,
            float maxWidth = DefaultMaxWidth,
            GameFont? font = null,
            params NamedArgument[] args)
        {
            string resolved = ResolveLoc(locKey, args);
            string displayText = $"{resolved ?? string.Empty}{arrowSuffix}";
            float width = MeasureWidth(displayText, hasArrowOrSymbol: true, isInlineLabel: false, minWidth, maxWidth, font);
            return DropdownButton(
                new Vector2(rightX - width, y),
                resolved,
                options,
                height,
                ResolveTipLoc(tipLocKey, args),
                arrowSuffix,
                minWidth,
                maxWidth,
                font);
        }

        /// <summary>
        /// Draws a FloatMenu trigger button sized to the current label plus an arrow suffix.
        /// </summary>
        public static Rect DropdownButton(
            Vector2 pos,
            string text,
            IEnumerable<FloatMenuOption> options,
            float height = 28f,
            string tipText = null,
            string arrowSuffix = " ▾",
            float minWidth = DefaultMinWidth,
            float maxWidth = DefaultMaxWidth,
            GameFont? font = null)
        {
            string displayText = $"{text ?? string.Empty}{arrowSuffix}";
            float width = MeasureWidth(displayText, hasArrowOrSymbol: true, isInlineLabel: false, minWidth, maxWidth, font);
            if (ButtonWithWidth(pos, displayText, width, height, out Rect rect, tipText, font) && options != null)
            {
                List<FloatMenuOption> list = options.ToList();
                if (list.Count > 0)
                    Find.WindowStack.Add(new FloatMenu(list));
            }
            return rect;
        }

        // --- Helpers ---

        private static string ResolveLoc(string key, params NamedArgument[] args)
        {
            if (key.NullOrEmpty()) return string.Empty;
            if (!key.CanTranslate()) return key;
            return args is { Length: > 0 } ? key.Translate(args).ToString() : key.Translate().ToString();
        }

        private static string ResolveTipLoc(string tipLocKey, params NamedArgument[] args)
        {
            if (tipLocKey.NullOrEmpty()) return null;

            string tipKey = tipLocKey.EndsWith(TipSuffix) ? tipLocKey : tipLocKey + TipSuffix;
            if (!tipKey.CanTranslate()) return null;

            string resolved = ResolveLoc(tipKey, args);
            return resolved.NullOrEmpty() ? null : resolved;
        }
    }
}
