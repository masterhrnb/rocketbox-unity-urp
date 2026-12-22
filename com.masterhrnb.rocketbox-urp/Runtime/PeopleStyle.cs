using UnityEngine;

namespace RocketboxUrp
{
    /// <summary>
    /// Look rules for generated people: height ranges per role and how hair is tinted.
    /// Assign <see cref="Current"/> before creating people (for example in a bootstrap script).
    /// </summary>
    public sealed class PeopleStyle
    {
        /// <summary>Height range in meters (lo, hi).</summary>
        public struct Range
        {
            public float lo, hi;
            public Range(float lo, float hi) { this.lo = lo; this.hi = hi; }
        }

        public Range child = new(1.24f, 1.40f);
        public Range studentMale = new(1.68f, 1.82f);
        public Range studentFemale = new(1.58f, 1.70f);
        public Range elderlyMale = new(1.66f, 1.78f);
        public Range elderlyFemale = new(1.56f, 1.68f);
        public Range adultMale = new(1.70f, 1.86f);
        public Range adultFemale = new(1.60f, 1.74f);

        /// <summary>
        /// false: hair keeps its original color with small variations (works with untouched textures).
        /// true: pick black / dark brown / brown multipliers. Use this with hair that was darkened by
        /// the optional recolor step (prepare_rocketbox.py --example-recolor); on light hair it looks wrong.
        /// </summary>
        public bool dyeHair;

        /// <summary>Probability of brown hair for young roles when dyeHair is true.</summary>
        public float brownHairChance = 0.12f;

        /// <summary>Probability of dark brown hair when dyeHair is true.</summary>
        public float darkBrownHairChance = 0.28f;

        /// <summary>Default: heights around the original Rocketbox bodies, hair color untouched.</summary>
        public static PeopleStyle Default => new();

        /// <summary>
        /// Example used for a Japanese street scene: shorter heights and black / dark brown hair.
        /// Pair it with prepare_rocketbox.py --example-recolor.
        /// </summary>
        public static PeopleStyle JapanExample => new()
        {
            child = new(1.24f, 1.40f),
            studentMale = new(1.65f, 1.74f),
            studentFemale = new(1.55f, 1.62f),
            elderlyMale = new(1.60f, 1.69f),
            elderlyFemale = new(1.50f, 1.57f),
            adultMale = new(1.66f, 1.78f),
            adultFemale = new(1.60f, 1.66f),
            dyeHair = true,
        };

        /// <summary>The style PersonLook uses.</summary>
        public static PeopleStyle Current = Default;

        public Range HeightFor(PersonKind kind, bool female) => kind switch
        {
            PersonKind.Child => child,
            PersonKind.Student => female ? studentFemale : studentMale,
            PersonKind.Elderly => female ? elderlyFemale : elderlyMale,
            _ => female ? adultFemale : adultMale,
        };

        public int PickHair(PersonKind kind, bool grayHair, System.Random rnd)
        {
            if (grayHair) return PeoplePalette.HairGrayFirst + rnd.Next(PeoplePalette.HairGrayCount);
            if (!dyeHair) return PeoplePalette.HairNeutralFirst + rnd.Next(PeoplePalette.HairNeutralCount);
            double r = rnd.NextDouble();
            bool young = kind is PersonKind.Student or PersonKind.Adult;
            if (young && r < brownHairChance) return PeoplePalette.HairBrownFirst + rnd.Next(PeoplePalette.HairBrownCount);
            if (r < brownHairChance + darkBrownHairChance) return PeoplePalette.HairDarkBrownFirst + rnd.Next(PeoplePalette.HairDarkBrownCount);
            return PeoplePalette.HairNeutralFirst + rnd.Next(PeoplePalette.HairNeutralCount);
        }

        /// <summary>Random height within the role's range, as a scale factor for a body of the given height.</summary>
        public float ScaleFor(PersonKind kind, bool female, float bodyHeight, System.Random rnd)
        {
            var range = HeightFor(kind, female);
            return Mathf.Lerp(range.lo, range.hi, (float)rnd.NextDouble()) / Mathf.Max(0.5f, bodyHeight);
        }
    }
}
