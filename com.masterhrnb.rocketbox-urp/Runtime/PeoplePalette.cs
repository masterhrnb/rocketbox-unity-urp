using UnityEngine;

namespace RocketboxUrp
{
    /// <summary>
    /// 16x16 color table used to tint hair and clothes through the URP Lit detail map
    /// (the detail albedo is multiplied by 2 where the detail mask is set).
    /// Each texel v (linear) is "multiplier / 2"; 0.5 leaves the color unchanged.
    /// Indices 0-15 are hair, 16-255 are clothes. RocketboxSetup writes the texture from this table.
    /// </summary>
    public static class PeoplePalette
    {
        public const int Size = 16;
        public const int HairCount = 16;
        public const int ClothFirst = 16;
        public const int ClothCount = Size * Size - ClothFirst;

        // Hair multipliers. 0-2 stay close to the original color; 3-7 lighten towards brown
        // (meant for hair darkened by the optional recolor step); 8-10 are for gray hair.
        public const int HairNeutralFirst = 0, HairNeutralCount = 3;
        public const int HairDarkBrownFirst = 3, HairDarkBrownCount = 3;
        public const int HairBrownFirst = 6, HairBrownCount = 2;
        public const int HairGrayFirst = 8, HairGrayCount = 3;

        static readonly Color[] HairFactors =
        {
            new(1.00f, 1.00f, 1.00f), new(0.80f, 0.80f, 0.82f), new(1.10f, 1.04f, 1.00f),
            new(1.55f, 1.30f, 1.10f), new(1.80f, 1.45f, 1.15f), new(1.45f, 1.28f, 1.15f),
            new(2.40f, 1.85f, 1.35f), new(2.10f, 1.55f, 1.15f),
            new(0.92f, 0.92f, 0.94f), new(1.05f, 1.05f, 1.05f), new(1.15f, 1.13f, 1.10f),
            Color.white, Color.white, Color.white, Color.white, Color.white,
        };

        // Clothing hues (muted). multiplier = lerp(1, hue, strength) * brightness
        static readonly Color[] ClothHues =
        {
            new(0.55f, 0.62f, 0.85f), // navy
            new(0.72f, 0.72f, 0.74f), // gray
            new(1.15f, 1.00f, 0.80f), // beige
            new(0.80f, 0.90f, 0.62f), // olive
            new(1.05f, 0.82f, 0.65f), // brown
            new(0.62f, 0.85f, 0.75f), // dark green
            new(1.00f, 0.70f, 0.72f), // burgundy
            new(1.05f, 1.05f, 1.02f), // off-white
            new(0.78f, 0.82f, 1.00f), // light blue
            new(0.95f, 0.88f, 1.00f), // lavender
        };

        /// <summary>Hair multiplier (linear color).</summary>
        public static Color HairFactor(int index) => HairFactors[Mathf.Clamp(index, 0, HairCount - 1)];

        /// <summary>Clothing multiplier (linear color). index is 0..ClothCount-1. Deterministic.</summary>
        public static Color ClothFactor(int index)
        {
            var r = new System.Random(9173 + index * 31);
            var hue = ClothHues[index % ClothHues.Length];
            float strength = 0.15f + (float)r.NextDouble() * 0.55f;
            float bright = 0.70f + (float)r.NextDouble() * 0.45f;
            var c = Color.Lerp(Color.white, hue, strength) * bright;
            c.a = 1f;
            return c;
        }

        /// <summary>All texels (value = multiplier / 2), from bottom-left, row by row.</summary>
        public static Color[] Pixels()
        {
            var px = new Color[Size * Size];
            for (int i = 0; i < px.Length; i++)
            {
                var f = i < ClothFirst ? HairFactor(i) : ClothFactor(i - ClothFirst);
                px[i] = new Color(Mathf.Clamp01(f.r * 0.5f), Mathf.Clamp01(f.g * 0.5f), Mathf.Clamp01(f.b * 0.5f), 1f);
            }
            return px;
        }

        /// <summary>UV of the texel center (goes into the zw of the detail map _ST; xy is 0).</summary>
        public static Vector2 Uv(int index) => new(((index % Size) + 0.5f) / Size, ((index / Size) + 0.5f) / Size);
    }
}
