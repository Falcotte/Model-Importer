using System;
using System.Collections.Generic;
using System.Globalization;

namespace AngryKoala.Models
{
    internal static class KeyValueText
    {
        private const char _entrySeparator = ';';
        private const char _valueSeparator = '=';
        private const string _roundTripFormat = "R";

        public static bool TryParse(string text, out List<KeyValuePair<string, string>> entries, out string error)
        {
            entries = null;
            var parsed = new List<KeyValuePair<string, string>>();
            var keys = new HashSet<string>(StringComparer.Ordinal);

            foreach (string entry in (text ?? string.Empty).Split(_entrySeparator))
            {
                if (string.IsNullOrWhiteSpace(entry))
                {
                    continue;
                }

                int separatorIndex = entry.IndexOf(_valueSeparator);
                if (separatorIndex < 0)
                {
                    error = $"'{entry.Trim()}' is not of the form key=value";
                    return false;
                }

                string key = entry.Substring(0, separatorIndex).Trim();
                if (key.Length == 0)
                {
                    error = $"'{entry.Trim()}' has no key before the '='";
                    return false;
                }

                if (!keys.Add(key))
                {
                    error = $"the key '{key}' is given twice";
                    return false;
                }

                string value = entry.Substring(separatorIndex + 1).Trim();
                parsed.Add(new KeyValuePair<string, string>(key, value));
            }

            entries = parsed;
            error = null;
            return true;
        }

        public static bool TryParseNumber(string text, out float value)
        {
            return float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                   && !float.IsNaN(value) && !float.IsInfinity(value);
        }

        public static string FormatNumber(float value)
        {
            return value.ToString(_roundTripFormat, CultureInfo.InvariantCulture);
        }
    }
}
