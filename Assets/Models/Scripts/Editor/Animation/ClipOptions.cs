using System;
using System.Collections.Generic;

namespace AngryKoala.Models
{
    /// <summary>
    /// The flags of each clip of a model. As text: "clip=flag,flag|clip=flag|clip" with the flags loop, inPlace,
    /// blend and centred. A clip that is not listed gets no flag.
    /// </summary>
    public sealed class ClipOptions
    {
        public IReadOnlyList<string> ClipNames => _clipNames;

        private readonly List<string> _clipNames = new();
        private readonly Dictionary<string, ClipFlags> _flagsByClip = new(StringComparer.Ordinal);

        private const char _clipSeparator = '|';
        private const char _flagsSeparator = '=';
        private const char _flagSeparator = ',';
        private const string _loopFlag = "loop";
        private const string _inPlaceFlag = "inPlace";
        private const string _blendFlag = "blend";
        private const string _centredFlag = "centred";
        private const string _centeredFlag = "centered";

        private static readonly char[] _reservedCharacters = { _clipSeparator, _flagsSeparator };

        public bool TryGetFlags(string clipName, out ClipFlags flags)
        {
            if (clipName == null)
            {
                flags = ClipFlags.None;
                return false;
            }

            return _flagsByClip.TryGetValue(clipName, out flags);
        }

        /// <summary>
        /// Throws for a name that the text form cannot hold: empty, with '|' or '=', or with a space at either end.
        /// </summary>
        public void Set(string clipName, ClipFlags flags)
        {
            if (clipName == null)
            {
                throw new ArgumentNullException(nameof(clipName));
            }

            if (clipName.Length == 0 || clipName != clipName.Trim()
                || clipName.IndexOfAny(_reservedCharacters) >= 0)
            {
                throw new ArgumentException(
                    $"a clip name may not be empty, hold '|' or '=', or start or end with a space: '{clipName}'",
                    nameof(clipName));
            }

            if (!_flagsByClip.ContainsKey(clipName))
            {
                _clipNames.Add(clipName);
            }

            _flagsByClip[clipName] = flags;
        }

        public static bool TryParse(string text, out ClipOptions options, out string error)
        {
            options = null;
            var parsed = new ClipOptions();

            foreach (string entry in (text ?? string.Empty).Split(_clipSeparator))
            {
                if (string.IsNullOrWhiteSpace(entry))
                {
                    continue;
                }

                if (!parsed.TryApply(entry, out error))
                {
                    return false;
                }
            }

            options = parsed;
            error = null;
            return true;
        }

        public string ToText()
        {
            var entries = new List<string>(_clipNames.Count);
            foreach (string clipName in _clipNames)
            {
                string flagsText = GetFlagsText(_flagsByClip[clipName]);
                entries.Add(flagsText.Length == 0 ? clipName : $"{clipName}{_flagsSeparator}{flagsText}");
            }

            return string.Join(_clipSeparator.ToString(), entries);
        }

        private bool TryApply(string entry, out string error)
        {
            string[] parts = entry.Split(_flagsSeparator);
            if (parts.Length > 2)
            {
                error = $"not 'clip=flag,flag': '{entry}'";
                return false;
            }

            string clipName = parts[0].Trim();
            if (clipName.Length == 0)
            {
                error = $"empty clip name in '{entry}'";
                return false;
            }

            if (_flagsByClip.ContainsKey(clipName))
            {
                error = $"the clip '{clipName}' is listed twice";
                return false;
            }

            var flags = ClipFlags.None;
            if (parts.Length == 2)
            {
                foreach (string flagText in parts[1].Split(_flagSeparator))
                {
                    string flagName = flagText.Trim();
                    if (flagName.Length == 0)
                    {
                        continue;
                    }

                    if (!TryParseFlag(flagName, out ClipFlags flag))
                    {
                        error = $"unknown flag '{flagName}' in '{entry}', use {_loopFlag}, {_inPlaceFlag}, " +
                                $"{_blendFlag} or {_centredFlag}";
                        return false;
                    }

                    flags |= flag;
                }
            }

            Set(clipName, flags);
            error = null;
            return true;
        }

        private static bool TryParseFlag(string flagName, out ClipFlags flag)
        {
            flag = flagName switch
            {
                _loopFlag => ClipFlags.Loop,
                _inPlaceFlag => ClipFlags.InPlace,
                _blendFlag => ClipFlags.Blend,
                _centredFlag => ClipFlags.Centred,
                _centeredFlag => ClipFlags.Centred,
                _ => ClipFlags.None
            };

            return flag != ClipFlags.None;
        }

        internal static string GetFlagsText(ClipFlags flags)
        {
            var names = new List<string>();
            if ((flags & ClipFlags.Loop) != 0)
            {
                names.Add(_loopFlag);
            }

            if ((flags & ClipFlags.InPlace) != 0)
            {
                names.Add(_inPlaceFlag);
            }

            if ((flags & ClipFlags.Blend) != 0)
            {
                names.Add(_blendFlag);
            }

            if ((flags & ClipFlags.Centred) != 0)
            {
                names.Add(_centredFlag);
            }

            return string.Join(_flagSeparator.ToString(), names);
        }
    }
}
