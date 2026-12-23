using System;
using System.Collections.Generic;
using UnityEngine;

namespace AngryKoala.Models
{
    /// <summary>
    /// How a model is set up. As text: "kind=character;look=cel;size=1.8".
    /// </summary>
    public sealed class ModelSetupOptions
    {
        public const float DefaultOutlineWidth = 0.008f;

        public ModelKind Kind { get; set; }
        public ModelLook Look { get; set; }

        /// <summary>
        /// In metres along <see cref="SizeAxis"/>. Zero keeps the file's size.
        /// </summary>
        public float Size { get; set; }

        public SizeAxis SizeAxis { get; set; } = SizeAxis.Height;
        public ModelPivot Pivot { get; set; } = ModelPivot.Keep;

        /// <summary>
        /// Used when <see cref="Pivot"/> is Custom: a point measured from the file's own origin at the final size.
        /// </summary>
        public Vector3 PivotPoint { get; set; }

        public float OutlineWidth { get; set; } = DefaultOutlineWidth;
        public string BaseColorPath { get; set; }
        public string PrefabPath { get; set; }

        private const string _kindKey = "kind";
        private const string _lookKey = "look";
        private const string _sizeKey = "size";
        private const string _sizeAxisKey = "sizeAxis";
        private const string _pivotKey = "pivot";
        private const string _outlineWidthKey = "outlineWidth";
        private const string _baseColorKey = "baseColor";
        private const string _prefabKey = "prefab";
        private const string _propValue = "prop";
        private const string _characterValue = "character";
        private const string _litValue = "lit";
        private const string _celValue = "cel";
        private const string _heightValue = "height";
        private const string _widthValue = "width";
        private const string _depthValue = "depth";
        private const string _largestValue = "largest";
        private const string _bottomValue = "bottom";
        private const string _centreValue = "centre";
        private const string _centerValue = "center";
        private const string _topValue = "top";
        private const char _pointSeparator = ',';
        private const int _pointNumberCount = 3;
        private const string _prefabExtension = ".prefab";

        private const string _sizeAxisWithoutSize =
            "sizeAxis is given without size: add size in metres or leave sizeAxis out";

        private const string _outlineWidthWithoutCel =
            "outlineWidth is only for look=cel: leave it out or give look=cel";

        private static readonly char[] _unwritableCharacters = { ';', '[', ']' };

        public static bool TryParse(string text, out ModelSetupOptions options, out string error)
        {
            options = null;
            if (!KeyValueText.TryParse(text, out List<KeyValuePair<string, string>> entries, out error))
            {
                return false;
            }

            var parsed = new ModelSetupOptions();
            var givenKeys = new HashSet<string>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, string> entry in entries)
            {
                if (!parsed.TryApply(entry.Key, entry.Value, out error))
                {
                    return false;
                }

                givenKeys.Add(entry.Key);
            }

            if (!givenKeys.Contains(_kindKey))
            {
                error = $"kind is missing: give kind={_propValue} or kind={_characterValue}";
                return false;
            }

            if (!givenKeys.Contains(_lookKey))
            {
                error = $"look is missing: give look={_litValue} or look={_celValue}";
                return false;
            }

            if (givenKeys.Contains(_sizeAxisKey) && !givenKeys.Contains(_sizeKey))
            {
                error = _sizeAxisWithoutSize;
                return false;
            }

            if (givenKeys.Contains(_outlineWidthKey) && parsed.Look != ModelLook.Cel)
            {
                error = _outlineWidthWithoutCel;
                return false;
            }

            if (!parsed.TryValidate(out error))
            {
                return false;
            }

            options = parsed;
            return true;
        }

        public bool TryValidate(out string error)
        {
            if (!Enum.IsDefined(typeof(ModelKind), Kind))
            {
                error = $"{_kindKey} has the unknown value {(int)Kind}";
                return false;
            }

            if (!Enum.IsDefined(typeof(ModelLook), Look))
            {
                error = $"{_lookKey} has the unknown value {(int)Look}";
                return false;
            }

            if (!Enum.IsDefined(typeof(SizeAxis), SizeAxis))
            {
                error = $"{_sizeAxisKey} has the unknown value {(int)SizeAxis}";
                return false;
            }

            if (!Enum.IsDefined(typeof(ModelPivot), Pivot))
            {
                error = $"{_pivotKey} has the unknown value {(int)Pivot}";
                return false;
            }

            if (!IsFinite(Size) || Size < 0f)
            {
                error = $"{_sizeKey} must be a number above 0, or 0 to keep the file's size";
                return false;
            }

            if (Size == 0f && SizeAxis != SizeAxis.Height)
            {
                error = _sizeAxisWithoutSize;
                return false;
            }

            if (Pivot == ModelPivot.Custom
                && (!IsFinite(PivotPoint.x) || !IsFinite(PivotPoint.y) || !IsFinite(PivotPoint.z)))
            {
                error = $"the {_pivotKey} point must hold finite numbers";
                return false;
            }

            if (!IsFinite(OutlineWidth) || OutlineWidth < 0f)
            {
                error = $"{_outlineWidthKey} must be a number of 0 or above";
                return false;
            }

            if (Look != ModelLook.Cel && OutlineWidth != DefaultOutlineWidth)
            {
                error = _outlineWidthWithoutCel;
                return false;
            }

            if (!TryValidatePath(_baseColorKey, BaseColorPath, out error)
                || !TryValidatePath(_prefabKey, PrefabPath, out error))
            {
                return false;
            }

            if (!string.IsNullOrEmpty(PrefabPath)
                && !PrefabPath.EndsWith(_prefabExtension, StringComparison.OrdinalIgnoreCase))
            {
                error = $"{_prefabKey} must end in {_prefabExtension}, not '{PrefabPath}'";
                return false;
            }

            error = null;
            return true;
        }

        public string ToText()
        {
            var entries = new List<string>
            {
                $"{_kindKey}={(Kind == ModelKind.Character ? _characterValue : _propValue)}",
                $"{_lookKey}={(Look == ModelLook.Cel ? _celValue : _litValue)}"
            };

            if (Size != 0f)
            {
                entries.Add($"{_sizeKey}={KeyValueText.FormatNumber(Size)}");
            }

            if (SizeAxis != SizeAxis.Height)
            {
                entries.Add($"{_sizeAxisKey}={GetSizeAxisValue()}");
            }

            if (Pivot != ModelPivot.Keep)
            {
                entries.Add($"{_pivotKey}={GetPivotValue()}");
            }

            if (OutlineWidth != DefaultOutlineWidth)
            {
                entries.Add($"{_outlineWidthKey}={KeyValueText.FormatNumber(OutlineWidth)}");
            }

            if (!string.IsNullOrEmpty(BaseColorPath))
            {
                entries.Add($"{_baseColorKey}={BaseColorPath}");
            }

            if (!string.IsNullOrEmpty(PrefabPath))
            {
                entries.Add($"{_prefabKey}={PrefabPath}");
            }

            return string.Join(";", entries);
        }

        private bool TryApply(string key, string value, out string error)
        {
            error = null;
            switch (key)
            {
                case _kindKey:
                    return TryApplyKind(value, out error);
                case _lookKey:
                    return TryApplyLook(value, out error);
                case _sizeKey:
                    if (!KeyValueText.TryParseNumber(value, out float size) || size <= 0f)
                    {
                        error = $"{key} must be a number above 0, not '{value}'";
                        return false;
                    }

                    Size = size;
                    return true;
                case _sizeAxisKey:
                    return TryApplySizeAxis(value, out error);
                case _pivotKey:
                    return TryApplyPivot(value, out error);
                case _outlineWidthKey:
                    if (!KeyValueText.TryParseNumber(value, out float outlineWidth) || outlineWidth < 0f)
                    {
                        error = $"{key} must be a number of 0 or above, not '{value}'";
                        return false;
                    }

                    OutlineWidth = outlineWidth;
                    return true;
                case _baseColorKey:
                    if (value.Length == 0)
                    {
                        error = $"{key} is empty: give the asset path of a texture or leave it out";
                        return false;
                    }

                    BaseColorPath = value;
                    return true;
                case _prefabKey:
                    if (value.Length == 0)
                    {
                        error = $"{key} is empty: give an asset path ending in {_prefabExtension} or leave it out";
                        return false;
                    }

                    PrefabPath = value;
                    return true;
                default:
                    error = $"unknown key '{key}'";
                    return false;
            }
        }

        private bool TryApplyKind(string value, out string error)
        {
            error = null;
            switch (value)
            {
                case _propValue:
                    Kind = ModelKind.Prop;
                    return true;
                case _characterValue:
                    Kind = ModelKind.Character;
                    return true;
                default:
                    error = $"{_kindKey} must be {_propValue} or {_characterValue}, not '{value}'";
                    return false;
            }
        }

        private bool TryApplyLook(string value, out string error)
        {
            error = null;
            switch (value)
            {
                case _litValue:
                    Look = ModelLook.Lit;
                    return true;
                case _celValue:
                    Look = ModelLook.Cel;
                    return true;
                default:
                    error = $"{_lookKey} must be {_litValue} or {_celValue}, not '{value}'";
                    return false;
            }
        }

        private bool TryApplySizeAxis(string value, out string error)
        {
            error = null;
            switch (value)
            {
                case _heightValue:
                    SizeAxis = SizeAxis.Height;
                    return true;
                case _widthValue:
                    SizeAxis = SizeAxis.Width;
                    return true;
                case _depthValue:
                    SizeAxis = SizeAxis.Depth;
                    return true;
                case _largestValue:
                    SizeAxis = SizeAxis.Largest;
                    return true;
                default:
                    error = $"{_sizeAxisKey} must be {_heightValue}, {_widthValue}, {_depthValue} or " +
                            $"{_largestValue}, not '{value}'";
                    return false;
            }
        }

        private bool TryApplyPivot(string value, out string error)
        {
            error = null;
            switch (value)
            {
                case _bottomValue:
                    Pivot = ModelPivot.Bottom;
                    return true;
                case _centreValue:
                case _centerValue:
                    Pivot = ModelPivot.Centre;
                    return true;
                case _topValue:
                    Pivot = ModelPivot.Top;
                    return true;
            }

            if (!TryParsePoint(value, out Vector3 point))
            {
                error = $"{_pivotKey} must be {_bottomValue}, {_centreValue}, {_topValue} or x,y,z in metres, " +
                        $"not '{value}'";
                return false;
            }

            Pivot = ModelPivot.Custom;
            PivotPoint = point;
            return true;
        }

        private string GetSizeAxisValue()
        {
            return SizeAxis switch
            {
                SizeAxis.Width => _widthValue,
                SizeAxis.Depth => _depthValue,
                SizeAxis.Largest => _largestValue,
                _ => _heightValue
            };
        }

        private string GetPivotValue()
        {
            return Pivot switch
            {
                ModelPivot.Bottom => _bottomValue,
                ModelPivot.Centre => _centreValue,
                ModelPivot.Top => _topValue,
                _ => string.Join(_pointSeparator.ToString(), KeyValueText.FormatNumber(PivotPoint.x),
                    KeyValueText.FormatNumber(PivotPoint.y), KeyValueText.FormatNumber(PivotPoint.z))
            };
        }

        private static bool TryParsePoint(string text, out Vector3 point)
        {
            point = default;
            string[] numbers = text.Split(_pointSeparator);
            if (numbers.Length != _pointNumberCount
                || !KeyValueText.TryParseNumber(numbers[0], out float x)
                || !KeyValueText.TryParseNumber(numbers[1], out float y)
                || !KeyValueText.TryParseNumber(numbers[2], out float z))
            {
                return false;
            }

            point = new Vector3(x, y, z);
            return true;
        }

        private static bool TryValidatePath(string key, string path, out string error)
        {
            error = null;
            if (string.IsNullOrEmpty(path))
            {
                return true;
            }

            if (path.IndexOfAny(_unwritableCharacters) >= 0)
            {
                error = $"{key} may not hold ';', '[' or ']': '{path}'";
                return false;
            }

            if (path != path.Trim())
            {
                error = $"{key} may not start or end with a space: '{path}'";
                return false;
            }

            return true;
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }
}
