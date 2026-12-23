using System;
using System.Globalization;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace AngryKoala.Models
{
    /// <summary>
    /// Turns the files of a model into a prefab a game can use. Every method returns a report and fails in it
    /// instead of throwing; only a required argument that is null throws.
    /// </summary>
    public static class ModelSetup
    {
        internal const string OptionsUserDataKey = "Setup";

        private const string _assetsPrefix = "Assets/";
        private const string _packagesPrefix = "Packages/";
        private const string _numberFormat = "0.###";
        private const int _numberDecimals = 3;
        private const float _pivotOffsetShare = 0.01f;

        public static ModelSetupReport SetUp(string modelPath, ModelSetupOptions options)
        {
            if (modelPath == null)
            {
                throw new ArgumentNullException(nameof(modelPath));
            }

            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            return CreateReport(report => SetUpModel(modelPath, options, report));
        }

        /// <summary>
        /// Without an avatar model the clips file makes its own avatar; without a prefab path no prefab gets the
        /// controller.
        /// </summary>
        public static ModelSetupReport SetUpClips(string clipModelPath, string avatarModelPath, ClipOptions options,
            string prefabPath)
        {
            if (clipModelPath == null)
            {
                throw new ArgumentNullException(nameof(clipModelPath));
            }

            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            return CreateReport(report => ClipSetup.Run(clipModelPath, avatarModelPath, options, prefabPath, report));
        }

        /// <summary>
        /// A wrapper prefab with a box of the given size in metres, to build with before the model is there.
        /// </summary>
        public static ModelSetupReport CreatePlaceholder(string prefabPath, Vector3 size)
        {
            if (prefabPath == null)
            {
                throw new ArgumentNullException(nameof(prefabPath));
            }

            return CreateReport(report => CreatePlaceholderPrefab(prefabPath, size, report));
        }

        /// <summary>
        /// Copies a file from anywhere on disk into a folder under Assets, with the textures folder of a model.
        /// </summary>
        public static ModelSetupReport CopyIntoProject(string sourceFilePath, string targetFolder, string newName)
        {
            if (sourceFilePath == null)
            {
                throw new ArgumentNullException(nameof(sourceFilePath));
            }

            if (targetFolder == null)
            {
                throw new ArgumentNullException(nameof(targetFolder));
            }

            return CreateReport(report => ModelFiles.Copy(sourceFilePath, targetFolder, newName, report));
        }

        private static ModelSetupReport CreateReport(Action<ModelSetupReport> run)
        {
            var report = new ModelSetupReport();
            try
            {
                run.Invoke(report);
            }
            catch (Exception exception)
            {
                report.Fail($"unexpected error ({exception.GetType().Name}: {exception.Message})");
                Debug.LogException(exception);
            }

            return report;
        }

        private static void CreatePlaceholderPrefab(string prefabPath, Vector3 size, ModelSetupReport report)
        {
            WrapperPrefab.CreatePlaceholder(prefabPath, size, report);
            if (!report.Succeeded)
            {
                return;
            }

            report.Size = size;
            string sizeText = $"{Format(size.x)} x {Format(size.y)} x {Format(size.z)} m";
            report.Add($"prefab: {prefabPath}, a placeholder of {sizeText} (width, height, depth)");
            report.Complete($"placeholder of {sizeText} made, prefab {prefabPath}");
        }

        private static void SetUpModel(string modelPath, ModelSetupOptions options, ModelSetupReport report)
        {
            if (!TryGetImporter(modelPath, report, out ModelImporter importer))
            {
                return;
            }

            if (!options.TryValidate(out string error))
            {
                report.Fail(error);
                return;
            }

            string prefabPath = string.IsNullOrEmpty(options.PrefabPath)
                ? WrapperPrefab.GetDefaultPath(modelPath)
                : options.PrefabPath;

            if (!ModelMaterialBuilder.CheckInputs(modelPath, options, report)
                || !WrapperPrefab.CheckModelTarget(prefabPath, report))
            {
                return;
            }

            var modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
            ModelMeasurement.Result measuredBefore =
                modelAsset != null ? ModelMeasurement.Measure(modelAsset) : default;
            if (measuredBefore.MeshCount == 0)
            {
                report.Fail($"the model holds no mesh: '{modelPath}'");
                return;
            }

            float scaleBefore = importer.globalScale;
            if (!ModelImportSettings.Apply(importer, options, measuredBefore, report))
            {
                return;
            }

            report.ModelPath = modelPath;
            ApplyUserData(importer, options, report);

            // Emptied first, so that the report of an earlier bake is not taken for that of this one.
            OutlinePostprocessor.ClearLast();
            EditorUtility.SetDirty(importer);
            importer.SaveAndReimport();

            importer = (ModelImporter)AssetImporter.GetAtPath(modelPath);
            modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
            ModelMeasurement.Result measured = ModelMeasurement.Measure(modelAsset);
            DescribeModel(modelPath, importer, measured, report);
            AvatarSetup.Describe(modelPath, importer, report);

            // Before anything is written, so that a model that cannot be a character leaves the prefab as it was.
            if (options.Kind == ModelKind.Character
                && !(report.HasAvatar && report.IsAvatarValid && report.IsAvatarHuman))
            {
                report.Fail($"'{modelPath}' has no valid human avatar, so it cannot be used as a character; the " +
                            "model's import settings were changed and stay changed, no material or prefab was " +
                            "written. A prefab that already holds this model now shows it with the changed import " +
                            "settings: setting the model up again with options that work puts that right, with " +
                            "its size given, because a setup without a size keeps the scale it finds (the model " +
                            $"was {KeyValueText.FormatNumber(measuredBefore.Bounds.size.y)} m high before this run)");
                return;
            }

            Material material = ModelMaterialBuilder.Build(modelPath, options, report);
            if (material == null)
            {
                return;
            }

            WrapperPrefab.SetModel(prefabPath, modelPath, material, options, report);
            if (!report.Succeeded)
            {
                return;
            }

            DescribeOutline(options, report);

            Transform prefabModel = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath).transform
                .Find(WrapperPrefab.ModelChildName);

            // From the model as measured and where the child stands: what was added under the child does not count.
            Bounds bounds = measured.Bounds;
            bounds.center += prefabModel.localPosition - modelAsset.transform.localPosition;
            DescribePivot(bounds, options, report);
            report.Add($"prefab: {prefabPath}");

            WarnAboutModel(modelAsset, importer, options, report);
            WarnAboutKeptController(prefabModel, scaleBefore, importer.globalScale, report);

            string kind = options.Kind.ToString().ToLowerInvariant();
            string look = options.Look.ToString().ToLowerInvariant();
            report.Complete($"{Path.GetFileNameWithoutExtension(modelPath)} set up as {kind}, look {look}, " +
                            $"{Format(report.Size.y)} m high, prefab {prefabPath}");
        }

        private static bool TryGetImporter(string modelPath, ModelSetupReport report, out ModelImporter importer)
        {
            importer = null;
            if (modelPath.StartsWith(_packagesPrefix, StringComparison.Ordinal))
            {
                report.Fail($"'{modelPath}' is inside a package, which is read-only: copy it under Assets first");
                return false;
            }

            if (modelPath.StartsWith(_assetsPrefix, StringComparison.Ordinal))
            {
                importer = AssetImporter.GetAtPath(modelPath) as ModelImporter;
            }

            if (importer == null)
            {
                report.Fail($"no model at '{modelPath}'");
                return false;
            }

            return true;
        }

        // The options of this setup and, for a cel model with a line, what the outline bake reads during import.
        private static void ApplyUserData(ModelImporter importer, ModelSetupOptions options, ModelSetupReport report)
        {
            string userData = ImporterUserData.Set(importer.userData, OptionsUserDataKey, options.ToText());

            if (options.Look == ModelLook.Cel && options.OutlineWidth > 0f)
            {
                OutlineBakeSettings settings = GetBakeSettings(userData, report);
                settings.ReferenceWidth = options.OutlineWidth;
                userData = ImporterUserData.Set(userData, OutlinePostprocessor.UserDataKey, settings.ToText());
            }
            else
            {
                userData = ImporterUserData.Remove(userData, OutlinePostprocessor.UserDataKey);
            }

            importer.userData = userData;
        }

        private static OutlineBakeSettings GetBakeSettings(string userData, ModelSetupReport report)
        {
            if (!ImporterUserData.TryGet(userData, OutlinePostprocessor.UserDataKey, out string text))
            {
                return new OutlineBakeSettings();
            }

            if (OutlineBakeSettings.TryParse(text, out OutlineBakeSettings settings, out string error))
            {
                return settings;
            }

            report.Warn($"the outline settings of the model could not be read, the defaults are used: {error}");
            return new OutlineBakeSettings();
        }

        private static void DescribeModel(string modelPath, ModelImporter importer, ModelMeasurement.Result measured,
            ModelSetupReport report)
        {
            Vector3 size = measured.Bounds.size;
            report.Size = size;
            report.ImportScale = importer.globalScale;
            report.MeshCount = measured.MeshCount;
            report.VertexCount = measured.VertexCount;
            report.TriangleCount = measured.TriangleCount;
            report.BoneCount = measured.BoneCount;
            report.MaterialSlotCount = measured.MaterialSlotCount;

            report.Add($"model: {modelPath}");
            report.Add($"import: globalScale {Format(importer.globalScale)}, animation type {importer.animationType}");
            report.Add($"size: {Format(size.x)} x {Format(size.y)} x {Format(size.z)} m (width, height, depth)");
            report.Add($"meshes: {measured.MeshCount}");
            report.Add($"vertices: {measured.VertexCount}");
            report.Add($"triangles: {measured.TriangleCount}");
            report.Add($"bones: {measured.BoneCount}");
            report.Add($"material slots: {measured.MaterialSlotCount}");
        }

        private static void DescribeOutline(ModelSetupOptions options, ModelSetupReport report)
        {
            if (options.Look != ModelLook.Cel || options.OutlineWidth <= 0f)
            {
                report.Add("outline: none");
                return;
            }

            string[] lines = OutlinePostprocessor.LastReport.Split(new[] { '\r', '\n' },
                StringSplitOptions.RemoveEmptyEntries);
            if (lines.Length == 0)
            {
                report.Add("outline: no bake report");
                report.Warn("the import gave no outline bake report, so the outline may not be baked");
                return;
            }

            foreach (string line in lines)
            {
                report.Add($"outline: {line}");
            }

            // A mesh left out or a bake that went wrong still ends in a set up model, so it has to stand out.
            foreach (string warning in OutlinePostprocessor.LastWarnings)
            {
                report.Warn($"outline: {warning}");
            }
        }

        private static void DescribePivot(Bounds bounds, ModelSetupOptions options, ModelSetupReport report)
        {
            var bottomCentre = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
            Vector3 origin = -bottomCentre;

            report.Add($"pivot: the prefab's origin is at {Format(origin.x)}, {Format(origin.y)}, " +
                       $"{Format(origin.z)} m (x, y, z) from the bottom centre of the bounds");

            float largestMeasure = Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z);
            if (options.Pivot == ModelPivot.Keep && origin.magnitude > largestMeasure * _pivotOffsetShare)
            {
                report.Warn($"the file's origin, which is the pivot, is {Format(origin.magnitude)} m from the " +
                            "bottom centre of the bounds: give pivot=bottom to have it there");
            }
        }

        private static void WarnAboutModel(GameObject modelAsset, ModelImporter importer, ModelSetupOptions options,
            ModelSetupReport report)
        {
            if (Array.Exists(modelAsset.GetComponentsInChildren<Renderer>(true),
                    renderer => renderer.sharedMaterials.Length > 1))
            {
                report.Warn("the model has more than one material slot, all of them get the one material");
            }

            if (options.Look == ModelLook.Cel && importer.meshCompression != ModelImporterMeshCompression.Off)
            {
                report.Warn($"mesh compression is {importer.meshCompression}, which can spoil the outline data: " +
                            "set it to Off");
            }
        }

        // Only a controller that was there before can be on the model: the prefab keeps it when it replaces it.
        private static void WarnAboutKeptController(Transform prefabModel, float scaleBefore, float scale,
            ModelSetupReport report)
        {
            if (!Mathf.Approximately(scaleBefore, scale)
                && prefabModel.TryGetComponent(out Animator animator)
                && animator.runtimeAnimatorController != null)
            {
                report.Warn($"the model's scale changed and the prefab keeps the animator controller " +
                            $"'{animator.runtimeAnimatorController.name}': set the clips file up again so that it " +
                            "takes the new scale");
            }
        }

        // Adding zero turns the minus zero that rounding can leave into zero.
        private static string Format(float value)
        {
            double rounded = Math.Round(value, _numberDecimals) + 0d;
            return rounded.ToString(_numberFormat, CultureInfo.InvariantCulture);
        }
    }
}
