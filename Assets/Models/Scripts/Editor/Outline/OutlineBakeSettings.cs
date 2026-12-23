using System.Collections.Generic;
using System.Globalization;

namespace AngryKoala.Models
{
    /// <summary>
    /// How the outline data of a model is baked. Kept as text in the model importer's user data, so that every
    /// re-import bakes the same again.
    /// </summary>
    public sealed class OutlineBakeSettings
    {
        /// <summary>
        /// The outline width the model is meant to have, in the units of its mesh. These are metres for a mesh that
        /// is imported at its real size.
        /// </summary>
        public float ReferenceWidth { get; set; } = 0.008f;

        /// <summary>
        /// The line may be this share of how thick the model is behind a vertex. Zero turns the test off, but
        /// settings text must hold a value above zero.
        /// </summary>
        public float ThicknessFactor { get; set; } = 0.6f;

        /// <summary>
        /// The line may be this share of the free space in front of a vertex. Zero turns the test off, but
        /// settings text must hold a value above zero.
        /// </summary>
        public float ClearanceFactor { get; set; } = 0.4f;

        public float SmallestScale { get; set; } = 0.15f;
        public int SmoothingPasses { get; set; } = 2;

        private const string _referenceWidthKey = "width";
        private const string _thicknessFactorKey = "thickness";
        private const string _clearanceFactorKey = "clearance";
        private const string _smallestScaleKey = "floor";
        private const string _smoothingPassesKey = "smooth";
        private const int _largestSmoothingPasses = 16;

        public static bool TryParse(string text, out OutlineBakeSettings settings, out string error)
        {
            settings = null;
            if (!KeyValueText.TryParse(text, out List<KeyValuePair<string, string>> entries, out error))
            {
                return false;
            }

            var parsed = new OutlineBakeSettings();
            foreach (KeyValuePair<string, string> entry in entries)
            {
                if (!parsed.TryApply(entry.Key, entry.Value, out error))
                {
                    return false;
                }
            }

            settings = parsed;
            return true;
        }

        public string ToText()
        {
            return $"{_referenceWidthKey}={KeyValueText.FormatNumber(ReferenceWidth)};" +
                   $"{_thicknessFactorKey}={KeyValueText.FormatNumber(ThicknessFactor)};" +
                   $"{_clearanceFactorKey}={KeyValueText.FormatNumber(ClearanceFactor)};" +
                   $"{_smallestScaleKey}={KeyValueText.FormatNumber(SmallestScale)};" +
                   $"{_smoothingPassesKey}={SmoothingPasses.ToString(CultureInfo.InvariantCulture)}";
        }

        private bool TryApply(string key, string valueText, out string error)
        {
            error = null;
            switch (key)
            {
                case _referenceWidthKey:
                    if (!KeyValueText.TryParseNumber(valueText, out float referenceWidth) || referenceWidth <= 0f)
                    {
                        error = $"{key} must be a number above 0, not '{valueText}'";
                        return false;
                    }

                    ReferenceWidth = referenceWidth;
                    return true;
                case _thicknessFactorKey:
                    if (!KeyValueText.TryParseNumber(valueText, out float thicknessFactor) || thicknessFactor <= 0f)
                    {
                        error = $"{key} must be a number above 0, not '{valueText}'";
                        return false;
                    }

                    ThicknessFactor = thicknessFactor;
                    return true;
                case _clearanceFactorKey:
                    if (!KeyValueText.TryParseNumber(valueText, out float clearanceFactor) || clearanceFactor <= 0f)
                    {
                        error = $"{key} must be a number above 0, not '{valueText}'";
                        return false;
                    }

                    ClearanceFactor = clearanceFactor;
                    return true;
                case _smallestScaleKey:
                    if (!KeyValueText.TryParseNumber(valueText, out float smallestScale) || smallestScale < 0f
                        || smallestScale > 1f)
                    {
                        error = $"{key} must be a number from 0 to 1, not '{valueText}'";
                        return false;
                    }

                    SmallestScale = smallestScale;
                    return true;
                case _smoothingPassesKey:
                    if (!int.TryParse(valueText, NumberStyles.Integer, CultureInfo.InvariantCulture,
                            out int smoothingPasses)
                        || smoothingPasses < 0 || smoothingPasses > _largestSmoothingPasses)
                    {
                        error = $"{key} must be a whole number from 0 to {_largestSmoothingPasses}, not " +
                                $"'{valueText}'";
                        return false;
                    }

                    SmoothingPasses = smoothingPasses;
                    return true;
                default:
                    error = $"unknown key '{key}'";
                    return false;
            }
        }
    }
}
