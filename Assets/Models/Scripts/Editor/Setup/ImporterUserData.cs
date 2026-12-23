using System;

namespace AngryKoala.Models
{
    /// <summary>
    /// The package's texts in AssetImporter.userData. Each text is one part of the form
    /// [AngryKoala.Models.Key:text], so that whatever else the field holds is left as it is.
    /// </summary>
    internal static class ImporterUserData
    {
        private const string _partPrefix = "[AngryKoala.Models.";
        private const char _keySuffix = ':';
        private const char _partOpening = '[';
        private const char _partClosing = ']';

        private static readonly char[] _partBrackets = { _partOpening, _partClosing };

        public static bool TryGet(string userData, string key, out string text)
        {
            if (!TryFindPart(userData, key, out int start, out int length))
            {
                text = null;
                return false;
            }

            int headerLength = GetHeader(key).Length;
            text = userData.Substring(start + headerLength, length - headerLength - 1);
            return true;
        }

        public static string Set(string userData, string key, string text)
        {
            if (text == null)
            {
                throw new ArgumentNullException(nameof(text));
            }

            if (text.IndexOfAny(_partBrackets) >= 0)
            {
                throw new ArgumentException($"the text may not hold '[' or ']': '{text}'", nameof(text));
            }

            string part = GetHeader(key) + text + _partClosing;
            if (!TryFindPart(userData, key, out int start, out int length))
            {
                return userData + part;
            }

            return userData.Substring(0, start) + part + userData.Substring(start + length);
        }

        public static string Remove(string userData, string key)
        {
            if (!TryFindPart(userData, key, out int start, out int length))
            {
                return userData ?? string.Empty;
            }

            return userData.Remove(start, length);
        }

        private static string GetHeader(string key)
        {
            return _partPrefix + key + _keySuffix;
        }

        private static bool TryFindPart(string userData, string key, out int start, out int length)
        {
            start = 0;
            length = 0;
            if (string.IsNullOrEmpty(userData))
            {
                return false;
            }

            string header = GetHeader(key);
            int headerIndex = userData.IndexOf(header, StringComparison.Ordinal);
            while (headerIndex >= 0)
            {
                int textStart = headerIndex + header.Length;
                int bracketIndex = userData.IndexOfAny(_partBrackets, textStart);
                if (bracketIndex >= 0 && userData[bracketIndex] == _partClosing)
                {
                    start = headerIndex;
                    length = bracketIndex - headerIndex + 1;
                    return true;
                }

                headerIndex = userData.IndexOf(header, textStart, StringComparison.Ordinal);
            }

            return false;
        }
    }
}
