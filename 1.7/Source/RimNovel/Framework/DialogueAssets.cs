using UnityEngine;
using Verse;

namespace RimNovelFramework
{
    [StaticConstructorOnStartup]
    public static class DialogueAssets
    {
        // --- Tactical Sci-Fi Color Palette ---
        public static readonly Color TopAccentColor = new Color(0.48f, 0.62f, 0.76f, 1f);
        public static readonly Color FrameBorderColor = new Color(0.42f, 0.54f, 0.67f, 0.95f);
        public static readonly Color BoxTopBgColor = new Color(0.07f, 0.09f, 0.11f, 0.88f);
        public static readonly Color BoxBottomBgColor = new Color(0.17f, 0.23f, 0.29f, 0.90f);
        public static readonly Color NameplateBgColor = new Color(0.09f, 0.11f, 0.13f, 0.96f);
        public static readonly Color NameplateBorderColor = new Color(0.30f, 0.37f, 0.44f, 0.95f);
        public static readonly Color DropShadowColor = new Color(0f, 0f, 0f, 0.45f);
        public static readonly Color OptionCardBgColor = new Color(0.11f, 0.14f, 0.18f, 0.90f);
        public static readonly Color OptionCardBorderColor = new Color(0.28f, 0.35f, 0.43f, 0.85f);
        public static readonly Color OptionHoverColor = new Color(0.19f, 0.25f, 0.33f, 0.96f);
        public static readonly Color OptionHoverBorderColor = new Color(0.55f, 0.67f, 0.80f, 1f);
        public static readonly Color DisabledCardBgColor = new Color(0.06f, 0.08f, 0.10f, 0.72f);
        public static readonly Color DisabledCardBorderColor = new Color(0.18f, 0.21f, 0.25f, 0.65f);
        public static readonly Color DisabledTextColor = new Color(0.46f, 0.50f, 0.55f, 0.75f);
        public static readonly Color DisabledIconColor = new Color(1f, 1f, 1f, 0.35f);
        public static readonly Color BackOptionTextColor = new Color(0.94f, 0.84f, 0.48f, 1f);
        public static readonly Color DividerLineColor = new Color(0.30f, 0.38f, 0.47f, 0.55f);

        // --- Pre-generated Procedural Textures ---
        public static readonly Texture2D DialogueBoxGradientTex = CreateVerticalGradientTexture(
            BoxTopBgColor,
            BoxBottomBgColor,
            height: 64
        );

        private static Texture2D CreateVerticalGradientTexture(Color topColor, Color bottomColor, int height)
        {
            var tex = new Texture2D(1, height, TextureFormat.ARGB32, mipChain: false)
            {
                name = "RimNovel_DialogueBoxGradient",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            // Unity Texture2D.SetPixel: y = 0 is bottom, y = height - 1 is top
            for (int y = 0; y < height; y++)
            {
                float t = y / (float)(height - 1);
                tex.SetPixel(0, y, Color.Lerp(bottomColor, topColor, t));
            }
            tex.Apply();
            return tex;
        }
    }
}
