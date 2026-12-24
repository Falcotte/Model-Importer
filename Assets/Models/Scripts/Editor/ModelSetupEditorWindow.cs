using System.IO;
using UnityEditor;
using UnityEngine;

namespace AngryKoala.Models
{
    /// <summary>
    /// The window a person sets models up with. Each button calls the matching method of <see cref="ModelSetup"/>.
    /// </summary>
    public sealed class ModelSetupEditorWindow : EditorWindow
    {
        [SerializeField] private GameObject _model;

        internal GameObject Model
        {
            get => _model;
            set => ChooseModel(value);
        }

        [SerializeField] private ModelKind _kind;

        internal ModelKind Kind
        {
            get => _kind;
            set => _kind = value;
        }

        [SerializeField] private ModelLook _look;

        internal ModelLook Look
        {
            get => _look;
            set => _look = value;
        }

        [SerializeField] private bool _setsSize;

        internal bool SetsSize
        {
            get => _setsSize;
            set => _setsSize = value;
        }

        [SerializeField] private float _size = 1f;

        internal float Size
        {
            get => _size;
            set => _size = value;
        }

        [SerializeField] private SizeAxis _sizeAxis;

        internal SizeAxis SizeAxis
        {
            get => _sizeAxis;
            set => _sizeAxis = value;
        }

        [SerializeField] private ModelPivot _pivot;

        internal ModelPivot Pivot
        {
            get => _pivot;
            set => _pivot = value;
        }

        [SerializeField] private Vector3 _pivotPoint;

        internal Vector3 PivotPoint
        {
            get => _pivotPoint;
            set => _pivotPoint = value;
        }

        [SerializeField] private float _outlineWidth = ModelSetupOptions.DefaultOutlineWidth;

        internal float OutlineWidth
        {
            get => _outlineWidth;
            set => _outlineWidth = value;
        }

        [SerializeField] private Texture2D _baseColor;

        internal Texture2D BaseColor
        {
            get => _baseColor;
            set => _baseColor = value;
        }

        [SerializeField] private GameObject _prefab;

        internal GameObject Prefab
        {
            get => _prefab;
            set => _prefab = value;
        }

        [SerializeField] private GameObject _clipModel;

        internal GameObject ClipModel
        {
            get => _clipModel;
            set => ChooseClipModel(value);
        }

        [SerializeField] private string _clipOptionsText = string.Empty;

        internal string ClipOptionsText
        {
            get => _clipOptionsText;
            set => _clipOptionsText = value;
        }

        [SerializeField] private string _placeholderPath = "Assets/Placeholder.prefab";

        internal string PlaceholderPath
        {
            get => _placeholderPath;
            set => _placeholderPath = value;
        }

        [SerializeField] private Vector3 _placeholderSize = Vector3.one;

        internal Vector3 PlaceholderSize
        {
            get => _placeholderSize;
            set => _placeholderSize = value;
        }

        [SerializeField] private string _reportText = string.Empty;
        internal string ReportText => _reportText;

        // Kept to tell text that was filled in from a clips file from text that a person typed.
        [SerializeField] private string _filledClipOptionsText = string.Empty;

        [SerializeField] private bool _isModelSectionOpen = true;
        [SerializeField] private bool _isClipSectionOpen;
        [SerializeField] private bool _isPlaceholderSectionOpen;

        // What the last setup of the chosen model used and cannot be loaded now.
        internal string MissingPathNotice
        {
            get
            {
                if (!TryGetStoredOptions(out ModelSetupOptions options))
                {
                    return string.Empty;
                }

                string baseColorNotice = _baseColor == null && IsGone<Texture2D>(options.BaseColorPath)
                    ? $"The base colour texture of the last setup is gone: '{options.BaseColorPath}'. \"Set up " +
                      "model\" will use the texture found by name."
                    : string.Empty;
                string prefabNotice = _prefab == null && IsGone<GameObject>(options.PrefabPath)
                    ? $"The prefab of the last setup is gone: '{options.PrefabPath}'. \"Set up model\" will use the " +
                      "prefab beside the model, under its name, and make it if there is none."
                    : string.Empty;
                string separator = baseColorNotice.Length > 0 && prefabNotice.Length > 0 ? "\n" : string.Empty;
                return baseColorNotice + separator + prefabNotice;
            }
        }

        private Vector2 _scrollPosition;
        private Vector2 _reportScrollPosition;

        private GUIStyle _sectionStyle;
        private GUIStyle _reportStyle;
        private GUIContent _modelSectionContent;
        private GUIContent _clipSectionContent;
        private GUIContent _placeholderSectionContent;
        private GUIContent _modelContent;
        private GUIContent _kindContent;
        private GUIContent _lookContent;
        private GUIContent _setsSizeContent;
        private GUIContent _sizeContent;
        private GUIContent _sizeAxisContent;
        private GUIContent _pivotContent;
        private GUIContent _pivotPointContent;
        private GUIContent _outlineWidthContent;
        private GUIContent _baseColorContent;
        private GUIContent _prefabContent;
        private GUIContent _setUpModelContent;
        private GUIContent _clipModelContent;
        private GUIContent _clipOptionsContent;
        private GUIContent _setUpClipsContent;
        private GUIContent _placeholderPathContent;
        private GUIContent _placeholderSizeContent;
        private GUIContent _createPlaceholderContent;
        private GUIContent _copyContent;
        private GUIContent _reportContent;
        private GUIContent _reportTextContent;

        private const string _title = "Model Setup";
        private const float _reportHeight = 220f;
        private const float _reportMargin = 30f;

        [MenuItem("Angry Koala/Models/Model Setup")]
        private static void Open()
        {
            bool wasOpen = HasOpenInstances<ModelSetupEditorWindow>();
            var window = GetWindow<ModelSetupEditorWindow>(_title);
            if (!wasOpen && Selection.activeObject is GameObject selected && IsModel(selected))
            {
                window.Model = selected;
            }
        }

        // Values that the window does not show for the other choices stay at their defaults.
        internal ModelSetupOptions BuildOptions()
        {
            var options = new ModelSetupOptions { Kind = _kind, Look = _look, Pivot = _pivot };

            if (_setsSize)
            {
                options.Size = _size;
                options.SizeAxis = _sizeAxis;
            }

            if (_pivot == ModelPivot.Custom)
            {
                options.PivotPoint = _pivotPoint;
            }

            if (_look == ModelLook.Cel)
            {
                options.OutlineWidth = _outlineWidth;
            }

            if (_baseColor != null)
            {
                options.BaseColorPath = AssetDatabase.GetAssetPath(_baseColor);
            }

            if (_prefab != null)
            {
                options.PrefabPath = AssetDatabase.GetAssetPath(_prefab);
            }

            return options;
        }

        internal ModelSetupReport RunModelSetup()
        {
            string problem = GetModelProblem();
            return Show(problem != null
                ? CreateFailedReport(problem)
                : ModelSetup.SetUp(AssetDatabase.GetAssetPath(_model), BuildOptions()));
        }

        internal ModelSetupReport RunClipSetup()
        {
            string problem = GetClipProblem();
            if (problem != null)
            {
                return Show(CreateFailedReport(problem));
            }

            if (!ClipOptions.TryParse(_clipOptionsText, out ClipOptions options, out string error))
            {
                return Show(CreateFailedReport($"clip options: {error}"));
            }

            string avatarModelPath = _model != null ? AssetDatabase.GetAssetPath(_model) : null;
            ModelSetupReport report = ModelSetup.SetUpClips(AssetDatabase.GetAssetPath(_clipModel), avatarModelPath,
                options, GetClipPrefabPath());

            // Only text that is stored with that clips file now may give way to another file's text.
            if (report.Succeeded && IsStoredWithClipModel(options))
            {
                _filledClipOptionsText = _clipOptionsText;
            }

            return Show(report);
        }

        internal ModelSetupReport RunPlaceholder()
        {
            string problem = GetPlaceholderProblem();
            return Show(problem != null
                ? CreateFailedReport(problem)
                : ModelSetup.CreatePlaceholder(_placeholderPath.Trim(), _placeholderSize));
        }

        private void ChooseModel(GameObject model)
        {
            if (_model == model)
            {
                return;
            }

            _model = model;

            // These belong to one model; left over from another they would change its prefab.
            _baseColor = null;
            _prefab = null;
            FillFromModel();
        }

        private void ChooseClipModel(GameObject clipModel)
        {
            if (_clipModel == clipModel)
            {
                return;
            }

            _clipModel = clipModel;
            FillFromClipModel();
        }

        // The clip options the file was set up with last, or none, unless that would throw away typed text.
        private void FillFromClipModel()
        {
            if ((!string.IsNullOrEmpty(_clipOptionsText) && _clipOptionsText != _filledClipOptionsText)
                || _clipModel == null)
            {
                return;
            }

            string text = string.Empty;
            if (AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(_clipModel)) is ModelImporter importer
                && ImporterUserData.TryGet(importer.userData, ClipSetup.OptionsUserDataKey, out string storedText))
            {
                text = storedText;
            }

            _clipOptionsText = text;
            _filledClipOptionsText = text;
        }

        // What the model was set up with last, if it was.
        private void FillFromModel()
        {
            if (!TryGetStoredOptions(out ModelSetupOptions options))
            {
                return;
            }

            _kind = options.Kind;
            _look = options.Look;
            _setsSize = options.Size > 0f;
            if (_setsSize)
            {
                _size = options.Size;
            }

            _sizeAxis = options.SizeAxis;
            _pivot = options.Pivot;
            _pivotPoint = options.PivotPoint;
            _outlineWidth = options.OutlineWidth;

            if (!string.IsNullOrEmpty(options.BaseColorPath))
            {
                _baseColor = AssetDatabase.LoadAssetAtPath<Texture2D>(options.BaseColorPath);
            }

            if (!string.IsNullOrEmpty(options.PrefabPath))
            {
                _prefab = AssetDatabase.LoadAssetAtPath<GameObject>(options.PrefabPath);
            }
        }

        private bool TryGetStoredOptions(out ModelSetupOptions options)
        {
            options = null;
            return _model != null
                   && AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(_model)) is ModelImporter importer
                   && ImporterUserData.TryGet(importer.userData, ModelSetup.OptionsUserDataKey, out string text)
                   && ModelSetupOptions.TryParse(text, out options, out _);
        }

        private static bool IsGone<T>(string assetPath) where T : Object
        {
            return !string.IsNullOrEmpty(assetPath) && AssetDatabase.LoadAssetAtPath<T>(assetPath) == null;
        }

        private string GetModelProblem()
        {
            if (_model == null)
            {
                return "Choose a model first.";
            }

            if (!IsModel(_model))
            {
                return "The model has to be a model file, such as an FBX.";
            }

            return _setsSize && !(_size > 0f) ? "Set size is on: give a size above 0." : null;
        }

        private string GetClipProblem()
        {
            return _clipModel == null ? "Choose a clips model first." : null;
        }

        private string GetPlaceholderProblem()
        {
            return string.IsNullOrWhiteSpace(_placeholderPath) ? "Give the path of the new prefab." : null;
        }

        // The prefab of the model section, or else the one the model has at its default path.
        private string GetClipPrefabPath()
        {
            if (_prefab != null)
            {
                return AssetDatabase.GetAssetPath(_prefab);
            }

            if (_model == null)
            {
                return null;
            }

            string defaultPath = WrapperPrefab.GetDefaultPath(AssetDatabase.GetAssetPath(_model));
            return File.Exists(defaultPath) ? defaultPath : null;
        }

        private bool IsStoredWithClipModel(ClipOptions options)
        {
            return AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(_clipModel)) is ModelImporter importer
                   && ImporterUserData.TryGet(importer.userData, ClipSetup.OptionsUserDataKey, out string storedText)
                   && storedText == options.ToText();
        }

        private ModelSetupReport Show(ModelSetupReport report)
        {
            _reportText = report.ToText();
            _reportScrollPosition = Vector2.zero;
            Repaint();
            return report;
        }

        private static ModelSetupReport CreateFailedReport(string failure)
        {
            var report = new ModelSetupReport();
            report.Fail(failure);
            return report;
        }

        private static bool IsModel(GameObject asset)
        {
            return AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(asset)) is ModelImporter;
        }

        private void OnGUI()
        {
            EnsureStyles();
            EnsureContents();

            _scrollPosition = EditorGUILayout.BeginScrollView(_scrollPosition);
            DrawModelSection();
            DrawClipSection();
            DrawPlaceholderSection();
            DrawReport();
            EditorGUILayout.EndScrollView();
        }

        private void DrawModelSection()
        {
            _isModelSectionOpen =
                EditorGUILayout.Foldout(_isModelSectionOpen, _modelSectionContent, true, _sectionStyle);
            if (!_isModelSectionOpen)
            {
                return;
            }

            EditorGUI.BeginChangeCheck();
            var model = (GameObject)EditorGUILayout.ObjectField(_modelContent, _model, typeof(GameObject), false);
            if (EditorGUI.EndChangeCheck())
            {
                Model = model;
            }

            _kind = (ModelKind)EditorGUILayout.EnumPopup(_kindContent, _kind);
            _look = (ModelLook)EditorGUILayout.EnumPopup(_lookContent, _look);

            _setsSize = EditorGUILayout.Toggle(_setsSizeContent, _setsSize);
            if (_setsSize)
            {
                _size = EditorGUILayout.FloatField(_sizeContent, _size);
                _sizeAxis = (SizeAxis)EditorGUILayout.EnumPopup(_sizeAxisContent, _sizeAxis);
            }

            _pivot = (ModelPivot)EditorGUILayout.EnumPopup(_pivotContent, _pivot);
            if (_pivot == ModelPivot.Custom)
            {
                _pivotPoint = EditorGUILayout.Vector3Field(_pivotPointContent, _pivotPoint);
            }

            if (_look == ModelLook.Cel)
            {
                _outlineWidth = EditorGUILayout.FloatField(_outlineWidthContent, _outlineWidth);
            }

            _baseColor = (Texture2D)EditorGUILayout.ObjectField(_baseColorContent, _baseColor, typeof(Texture2D),
                false, GUILayout.Height(EditorGUIUtility.singleLineHeight));
            _prefab = (GameObject)EditorGUILayout.ObjectField(_prefabContent, _prefab, typeof(GameObject), false);

            string missingPathNotice = MissingPathNotice;
            if (missingPathNotice.Length > 0)
            {
                EditorGUILayout.HelpBox(missingPathNotice, MessageType.Warning);
            }

            if (DrawButton(_setUpModelContent, GetModelProblem()))
            {
                RunModelSetup();
                // The setup imported assets in the middle of the layout.
                GUIUtility.ExitGUI();
            }
        }

        private void DrawClipSection()
        {
            _isClipSectionOpen =
                EditorGUILayout.Foldout(_isClipSectionOpen, _clipSectionContent, true, _sectionStyle);
            if (!_isClipSectionOpen)
            {
                return;
            }

            EditorGUI.BeginChangeCheck();
            var clipModel = (GameObject)EditorGUILayout.ObjectField(_clipModelContent, _clipModel, typeof(GameObject),
                false);
            if (EditorGUI.EndChangeCheck())
            {
                ClipModel = clipModel;
            }

            _clipOptionsText = EditorGUILayout.TextField(_clipOptionsContent, _clipOptionsText);

            if (DrawButton(_setUpClipsContent, GetClipProblem()))
            {
                RunClipSetup();
                GUIUtility.ExitGUI();
            }
        }

        private void DrawPlaceholderSection()
        {
            _isPlaceholderSectionOpen = EditorGUILayout.Foldout(_isPlaceholderSectionOpen,
                _placeholderSectionContent, true, _sectionStyle);
            if (!_isPlaceholderSectionOpen)
            {
                return;
            }

            _placeholderPath = EditorGUILayout.TextField(_placeholderPathContent, _placeholderPath);
            _placeholderSize = EditorGUILayout.Vector3Field(_placeholderSizeContent, _placeholderSize);

            if (DrawButton(_createPlaceholderContent, GetPlaceholderProblem()))
            {
                RunPlaceholder();
                GUIUtility.ExitGUI();
            }
        }

        private void DrawReport()
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField(_reportContent, EditorStyles.boldLabel);

            using (new EditorGUI.DisabledScope(string.IsNullOrEmpty(_reportText)))
            {
                if (GUILayout.Button(_copyContent))
                {
                    EditorGUIUtility.systemCopyBuffer = _reportText;
                }
            }

            _reportScrollPosition =
                EditorGUILayout.BeginScrollView(_reportScrollPosition, GUILayout.Height(_reportHeight));
            if (_reportTextContent == null || _reportTextContent.text != _reportText)
            {
                _reportTextContent = new GUIContent(_reportText);
            }

            float height = _reportStyle.CalcHeight(_reportTextContent, position.width - _reportMargin);
            EditorGUILayout.SelectableLabel(_reportText, _reportStyle, GUILayout.Height(height));
            EditorGUILayout.EndScrollView();
        }

        private static bool DrawButton(GUIContent content, string problem)
        {
            if (problem != null)
            {
                EditorGUILayout.HelpBox(problem, MessageType.Info);
            }

            using (new EditorGUI.DisabledScope(problem != null))
            {
                return GUILayout.Button(content);
            }
        }

        private void EnsureStyles()
        {
            _sectionStyle ??= new GUIStyle(EditorStyles.foldout) { fontStyle = FontStyle.Bold };
            _reportStyle ??= new GUIStyle(EditorStyles.textArea) { wordWrap = true };
        }

        private void EnsureContents()
        {
            _modelSectionContent ??= new GUIContent("Model");
            _clipSectionContent ??= new GUIContent("Clips",
                "Animation clips. Uses the model and the prefab of the Model section.");
            _placeholderSectionContent ??= new GUIContent("Placeholder",
                "A box prefab to build with before the model is there.");

            _modelContent ??= new GUIContent("Model", "The model file to set up.");
            _kindContent ??= new GUIContent("Kind", "A character gets a Humanoid avatar.");
            _lookContent ??= new GUIContent("Look", "Lit: URP Lit. Cel: toon shader with an outline.");
            _setsSizeContent ??= new GUIContent("Set size", "Off keeps the size of the file.");
            _sizeContent ??= new GUIContent("Size (m)", "The size in metres, along the size axis.");
            _sizeAxisContent ??= new GUIContent("Size axis",
                "Which measure the size is: height, width, depth or the largest of the three.");
            _pivotContent ??= new GUIContent("Pivot",
                "Where the prefab's origin is. Keep: the file's own origin. Bottom, Centre and Top: of the " +
                "model's bounds. Custom: a point of your own.");
            _pivotPointContent ??= new GUIContent("Pivot point (m)",
                "Measured from the file's own origin, at the final size.");
            _outlineWidthContent ??= new GUIContent("Outline width (m)",
                "In metres, so 0.008 is 8 mm. 0 gives no outline.");
            _baseColorContent ??= new GUIContent("Base colour override",
                "Optional. Used instead of the base colour texture found by name, such as a flat picture for a " +
                "cel character.");
            _prefabContent ??= new GUIContent("Prefab",
                "Optional. An existing wrapper prefab to put the model into. Empty: a prefab beside the model, " +
                "under its name.");
            _setUpModelContent ??= new GUIContent("Set up model");

            _clipModelContent ??= new GUIContent("Clips model", "The model file that holds the animation clips.");
            _clipOptionsContent ??= new GUIContent("Clip options",
                "clip=flag,key:value|clip=flag|clip, for example idle=loop|walk=loop,inPlace. Flags: loop, " +
                "inPlace, blend, centred. Values: from:<frame> and to:<frame> keep only that part of the take, " +
                "speed:<number> is the speed of the clip's state. A clip that is not listed gets no flag.");
            _setUpClipsContent ??= new GUIContent("Set up clips");

            _placeholderPathContent ??= new GUIContent("Prefab path",
                "Starts with Assets/ and ends in .prefab. An existing prefab is never replaced.");
            _placeholderSizeContent ??= new GUIContent("Size (m)", "Width, height and depth in metres.");
            _createPlaceholderContent ??= new GUIContent("Create placeholder");

            _reportContent ??= new GUIContent("Report");
            _copyContent ??= new GUIContent("Copy", "Copies the whole report to the clipboard.");
        }
    }
}
