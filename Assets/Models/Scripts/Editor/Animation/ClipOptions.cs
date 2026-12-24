using System;
using System.Collections.Generic;

namespace AngryKoala.Models
{
    /// <summary>
    /// The flags and values of each clip of a model. As text: "clip=flag,key:value|clip=flag|clip" with the flags
    /// loop, inPlace, blend and centred and the values from, to and speed. A clip that is not listed gets no flag and
    /// no value.
    /// </summary>
    public sealed class ClipOptions
    {
        public IReadOnlyList<string> ClipNames => _clipNames;

        private readonly List<string> _clipNames = new();
        private readonly Dictionary<string, Entry> _entriesByClip = new(StringComparer.Ordinal);

        private const char _clipSeparator = '|';
        private const char _flagsSeparator = '=';
        private const char _flagSeparator = ',';
        private const char _valueSeparator = ':';
        private const string _loopFlag = "loop";
        private const string _inPlaceFlag = "inPlace";
        private const string _blendFlag = "blend";
        private const string _centredFlag = "centred";
        private const string _centeredFlag = "centered";
        private const string _firstFrameKey = "from";
        private const string _lastFrameKey = "to";
        private const string _speedKey = "speed";

        private static readonly char[] _reservedCharacters = { _clipSeparator, _flagsSeparator };

        public bool TryGetFlags(string clipName, out ClipFlags flags)
        {
            bool isListed = TryGetEntry(clipName, out Entry entry);
            flags = isListed ? entry.Flags : ClipFlags.None;
            return isListed;
        }

        public bool TryGetFirstFrame(string clipName, out float firstFrame)
        {
            float? value = TryGetEntry(clipName, out Entry entry) ? entry.FirstFrame : null;
            firstFrame = value.GetValueOrDefault();
            return value.HasValue;
        }

        public bool TryGetLastFrame(string clipName, out float lastFrame)
        {
            float? value = TryGetEntry(clipName, out Entry entry) ? entry.LastFrame : null;
            lastFrame = value.GetValueOrDefault();
            return value.HasValue;
        }

        public bool TryGetSpeed(string clipName, out float speed)
        {
            float? value = TryGetEntry(clipName, out Entry entry) ? entry.Speed : null;
            speed = value.GetValueOrDefault();
            return value.HasValue;
        }

        /// <summary>
        /// Throws for a name that the text form cannot hold: empty, with '|' or '=', or with a space at either end.
        /// </summary>
        public void Set(string clipName, ClipFlags flags)
        {
            CheckClipName(clipName);
            GetOrAddEntry(clipName).Flags = flags;
        }

        /// <summary>
        /// Null takes a frame away. Throws for a name as <see cref="Set"/> does, for a frame that is not finite, a
        /// first frame below 0 and a last frame that is not above the first.
        /// </summary>
        public void SetFrames(string clipName, float? firstFrame, float? lastFrame)
        {
            CheckClipName(clipName);
            string problem = GetFramesProblem(firstFrame, lastFrame);
            if (problem != null)
            {
                throw new ArgumentException($"{problem}: '{clipName}'");
            }

            // Taking a value away from a clip that is not listed does not list it.
            if (!firstFrame.HasValue && !lastFrame.HasValue && !_entriesByClip.ContainsKey(clipName))
            {
                return;
            }

            Entry entry = GetOrAddEntry(clipName);
            entry.FirstFrame = firstFrame;
            entry.LastFrame = lastFrame;
        }

        /// <summary>
        /// Null takes the speed away. Throws for a name as <see cref="Set"/> does, and for a speed that is not finite
        /// or not above 0.
        /// </summary>
        public void SetSpeed(string clipName, float? speed)
        {
            CheckClipName(clipName);
            string problem = GetSpeedProblem(speed);
            if (problem != null)
            {
                throw new ArgumentException($"{problem}: '{clipName}'", nameof(speed));
            }

            if (!speed.HasValue && !_entriesByClip.ContainsKey(clipName))
            {
                return;
            }

            GetOrAddEntry(clipName).Speed = speed;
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
                string entryText = GetEntryText(_entriesByClip[clipName]);
                entries.Add(entryText.Length == 0 ? clipName : $"{clipName}{_flagsSeparator}{entryText}");
            }

            return string.Join(_clipSeparator.ToString(), entries);
        }

        private bool TryApply(string entry, out string error)
        {
            string[] parts = entry.Split(_flagsSeparator);
            if (parts.Length > 2)
            {
                error = $"not 'clip=flag,key:value': '{entry}'";
                return false;
            }

            string clipName = parts[0].Trim();
            if (clipName.Length == 0)
            {
                error = $"empty clip name in '{entry}'";
                return false;
            }

            if (_entriesByClip.ContainsKey(clipName))
            {
                error = $"the clip '{clipName}' is listed twice";
                return false;
            }

            var flags = ClipFlags.None;
            var values = new Dictionary<string, float>(StringComparer.Ordinal);
            if (parts.Length == 2)
            {
                foreach (string partText in parts[1].Split(_flagSeparator))
                {
                    string part = partText.Trim();
                    if (part.Length == 0)
                    {
                        continue;
                    }

                    if (part.IndexOf(_valueSeparator) >= 0)
                    {
                        if (!TryParseValue(part, entry, values, out error))
                        {
                            return false;
                        }

                        continue;
                    }

                    if (!TryParseFlag(part, out ClipFlags flag))
                    {
                        error = $"unknown flag '{part}' in '{entry}', use {_loopFlag}, {_inPlaceFlag}, " +
                                $"{_blendFlag} or {_centredFlag}";
                        return false;
                    }

                    flags |= flag;
                }
            }

            float? firstFrame = GetValue(values, _firstFrameKey);
            float? lastFrame = GetValue(values, _lastFrameKey);
            float? speed = GetValue(values, _speedKey);
            string problem = GetFramesProblem(firstFrame, lastFrame) ?? GetSpeedProblem(speed);
            if (problem != null)
            {
                error = $"{problem} in '{entry}'";
                return false;
            }

            Set(clipName, flags);
            SetFrames(clipName, firstFrame, lastFrame);
            SetSpeed(clipName, speed);
            error = null;
            return true;
        }

        private static bool TryParseValue(string part, string entry, Dictionary<string, float> values,
            out string error)
        {
            int separatorIndex = part.IndexOf(_valueSeparator);
            string key = part.Substring(0, separatorIndex).Trim();
            string valueText = part.Substring(separatorIndex + 1).Trim();

            if (key != _firstFrameKey && key != _lastFrameKey && key != _speedKey)
            {
                error = $"unknown key '{key}' in '{entry}', use {_firstFrameKey}, {_lastFrameKey} or {_speedKey}";
                return false;
            }

            if (values.ContainsKey(key))
            {
                error = $"the key '{key}' is given twice in '{entry}'";
                return false;
            }

            if (!KeyValueText.TryParseNumber(valueText, out float value))
            {
                error = $"'{key}' is not a finite number in '{entry}': '{valueText}'";
                return false;
            }

            values.Add(key, value);
            error = null;
            return true;
        }

        private static float? GetValue(Dictionary<string, float> values, string key)
        {
            return values.TryGetValue(key, out float value) ? value : null;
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

        private static string GetEntryText(Entry entry)
        {
            var parts = new List<string>();
            string flagsText = GetFlagsText(entry.Flags);
            if (flagsText.Length > 0)
            {
                parts.Add(flagsText);
            }

            AddValueText(parts, _firstFrameKey, entry.FirstFrame);
            AddValueText(parts, _lastFrameKey, entry.LastFrame);
            AddValueText(parts, _speedKey, entry.Speed);
            return string.Join(_flagSeparator.ToString(), parts);
        }

        private static void AddValueText(List<string> parts, string key, float? value)
        {
            if (value.HasValue)
            {
                parts.Add($"{key}{_valueSeparator}{KeyValueText.FormatNumber(value.Value)}");
            }
        }

        private static string GetFramesProblem(float? firstFrame, float? lastFrame)
        {
            if (!IsFinite(firstFrame) || !IsFinite(lastFrame))
            {
                return $"'{_firstFrameKey}' and '{_lastFrameKey}' have to be finite numbers";
            }

            if (firstFrame < 0f)
            {
                return $"'{_firstFrameKey}' may not be below 0";
            }

            return lastFrame <= firstFrame ? $"'{_lastFrameKey}' has to be above '{_firstFrameKey}'" : null;
        }

        private static string GetSpeedProblem(float? speed)
        {
            if (!IsFinite(speed))
            {
                return $"'{_speedKey}' has to be a finite number";
            }

            return speed <= 0f ? $"'{_speedKey}' has to be above 0" : null;
        }

        // Null means that no value was given, which is allowed.
        private static bool IsFinite(float? value)
        {
            return !value.HasValue || (!float.IsNaN(value.Value) && !float.IsInfinity(value.Value));
        }

        private static void CheckClipName(string clipName)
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
        }

        private bool TryGetEntry(string clipName, out Entry entry)
        {
            entry = null;
            return clipName != null && _entriesByClip.TryGetValue(clipName, out entry);
        }

        private Entry GetOrAddEntry(string clipName)
        {
            if (!_entriesByClip.TryGetValue(clipName, out Entry entry))
            {
                entry = new Entry();
                _entriesByClip.Add(clipName, entry);
                _clipNames.Add(clipName);
            }

            return entry;
        }

        private sealed class Entry
        {
            public ClipFlags Flags { get; set; }
            public float? FirstFrame { get; set; }
            public float? LastFrame { get; set; }
            public float? Speed { get; set; }
        }
    }
}
