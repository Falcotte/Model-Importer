using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace AngryKoala.Models
{
    /// <summary>
    /// The prefab that code and scenes refer to: an empty root with the model as its one child, which hides the
    /// rotation and scale a model file comes in with.
    /// </summary>
    public static class WrapperPrefab
    {
        public const string ModelChildName = "Model";

        private const string _assetsPrefix = "Assets/";
        private const string _prefabExtension = ".prefab";
        private const string _holderName = "PivotMeasurement";
        private const string _cubeMeshName = "Cube.fbx";
        private const string _builtinMaterialName = "Default-Diffuse.mat";

        public static string GetDefaultPath(string modelPath)
        {
            if (modelPath == null)
            {
                throw new ArgumentNullException(nameof(modelPath));
            }

            return $"{GetFolder(modelPath)}/{Path.GetFileNameWithoutExtension(modelPath)}{_prefabExtension}";
        }

        internal static void CreatePlaceholder(string prefabPath, Vector3 size, ModelSetupReport report)
        {
            if (report == null)
            {
                throw new ArgumentNullException(nameof(report));
            }

            if (!CheckPath(prefabPath, report))
            {
                return;
            }

            if (!IsAboveZero(size.x) || !IsAboveZero(size.y) || !IsAboveZero(size.z))
            {
                report.Fail("every part of the size must be above 0, not " +
                            $"{KeyValueText.FormatNumber(size.x)} x {KeyValueText.FormatNumber(size.y)} x " +
                            $"{KeyValueText.FormatNumber(size.z)}");
                return;
            }

            if (File.Exists(prefabPath))
            {
                report.Fail($"'{prefabPath}' exists already, a placeholder never replaces anything");
                return;
            }

            EnsureFolder(GetFolder(prefabPath));

            Scene scene = EditorSceneManager.NewPreviewScene();
            try
            {
                GameObject root = CreateObject(Path.GetFileNameWithoutExtension(prefabPath), scene);
                GameObject model = CreateObject(ModelChildName, scene);
                model.transform.SetParent(root.transform, false);
                model.transform.localScale = size;
                model.transform.localPosition = Vector3.up * (size.y * 0.5f);
                model.AddComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>(_cubeMeshName);
                model.AddComponent<MeshRenderer>().sharedMaterial = GetDefaultMaterial();

                Save(root, prefabPath, report);
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        internal static void SetModel(string prefabPath, string modelPath, Material material,
            ModelSetupOptions options, ModelSetupReport report)
        {
            if (material == null)
            {
                throw new ArgumentNullException(nameof(material));
            }

            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            if (report == null)
            {
                throw new ArgumentNullException(nameof(report));
            }

            if (!CheckModelTarget(prefabPath, report))
            {
                return;
            }

            var modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
            if (modelAsset == null)
            {
                report.Fail($"no model at '{modelPath}'");
                return;
            }

            if (File.Exists(prefabPath))
            {
                ReplaceModel(prefabPath, modelAsset, material, options, report);
                return;
            }

            EnsureFolder(GetFolder(prefabPath));

            Scene scene = EditorSceneManager.NewPreviewScene();
            try
            {
                GameObject root = CreateObject(Path.GetFileNameWithoutExtension(prefabPath), scene);
                AddModel(root, modelAsset, material, options);
                Save(root, prefabPath, report);
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        internal static void SetController(string prefabPath, RuntimeAnimatorController controller,
            ModelSetupReport report)
        {
            if (controller == null)
            {
                throw new ArgumentNullException(nameof(controller));
            }

            if (report == null)
            {
                throw new ArgumentNullException(nameof(report));
            }

            if (!CheckControllerTarget(prefabPath, report))
            {
                return;
            }

            GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
            try
            {
                var animator = root.transform.Find(ModelChildName).GetComponent<Animator>();
                animator.runtimeAnimatorController = controller;
                Save(root, prefabPath, report);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        /// <summary>
        /// Returns false after <see cref="ModelSetupReport.Fail"/> when a model cannot be put into a prefab at the
        /// path. Changes nothing, so it can be asked before anything else is changed.
        /// </summary>
        internal static bool CheckModelTarget(string prefabPath, ModelSetupReport report)
        {
            if (report == null)
            {
                throw new ArgumentNullException(nameof(report));
            }

            if (!CheckPath(prefabPath, report))
            {
                return false;
            }

            if (!File.Exists(prefabPath))
            {
                return true;
            }

            var prefabAsset = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (prefabAsset == null)
            {
                report.Fail($"'{prefabPath}' cannot be loaded as a prefab");
                return false;
            }

            // A variant takes its model from its base prefab, where it cannot be replaced.
            if (PrefabUtility.GetPrefabAssetType(prefabAsset) == PrefabAssetType.Variant)
            {
                report.Fail($"'{prefabPath}' is a prefab variant, so its model cannot be replaced: give the " +
                            "prefab it is a variant of, or another prefab path");
                return false;
            }

            if (prefabAsset.transform.Find(ModelChildName) == null
                && (prefabAsset.transform.childCount > 0 || prefabAsset.GetComponents<Component>().Length > 1))
            {
                report.Fail($"'{prefabPath}' is not a wrapper made by this package: it has no child " +
                            $"'{ModelChildName}' but holds other things");
                return false;
            }

            return true;
        }

        /// <summary>
        /// Returns false after <see cref="ModelSetupReport.Fail"/> when there is no prefab there that can take a
        /// controller. Changes nothing, so it can be asked before anything else is changed.
        /// </summary>
        internal static bool CheckControllerTarget(string prefabPath, ModelSetupReport report)
        {
            if (report == null)
            {
                throw new ArgumentNullException(nameof(report));
            }

            if (!CheckPath(prefabPath, report))
            {
                return false;
            }

            if (!File.Exists(prefabPath))
            {
                report.Fail($"no prefab at '{prefabPath}'");
                return false;
            }

            var prefabAsset = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (prefabAsset == null)
            {
                report.Fail($"'{prefabPath}' cannot be loaded as a prefab");
                return false;
            }

            Transform model = prefabAsset.transform.Find(ModelChildName);
            if (model == null || !model.TryGetComponent(out Animator _))
            {
                report.Fail($"'{prefabPath}' has no Animator on a child '{ModelChildName}', so it cannot take a " +
                            "controller: set its model up as a character first");
                return false;
            }

            return true;
        }

        private static void ReplaceModel(string prefabPath, GameObject modelAsset, Material material,
            ModelSetupOptions options, ModelSetupReport report)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
            try
            {
                Transform model = root.transform.Find(ModelChildName);
                RuntimeAnimatorController controller = null;
                if (model != null)
                {
                    if (model.TryGetComponent(out Animator oldAnimator))
                    {
                        controller = oldAnimator.runtimeAnimatorController;
                    }

                    Object.DestroyImmediate(model.gameObject);
                }

                GameObject newModel = AddModel(root, modelAsset, material, options);
                if (controller != null && newModel.TryGetComponent(out Animator animator))
                {
                    animator.runtimeAnimatorController = controller;
                    report.Add($"prefab: the model keeps the animator controller '{controller.name}'");
                }

                Save(root, prefabPath, report);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static GameObject AddModel(GameObject root, GameObject modelAsset, Material material,
            ModelSetupOptions options)
        {
            // Measured under an empty holder, so that what else the root holds does not count.
            GameObject holder = CreateObject(_holderName, root.scene);
            var model = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset, root.scene);
            model.name = ModelChildName;
            model.transform.SetParent(holder.transform, false);
            Bounds bounds = ModelMeasurement.MeasureUnder(holder.transform).Bounds;

            model.transform.SetParent(root.transform, false);
            model.transform.SetAsFirstSibling();
            Object.DestroyImmediate(holder);

            if (options.Pivot != ModelPivot.Keep)
            {
                model.transform.localPosition -= GetPivotPoint(bounds, options);
            }

            AssignMaterial(model, material);

            if (options.Kind == ModelKind.Character && model.TryGetComponent(out Animator animator))
            {
                animator.applyRootMotion = false;
            }

            return model;
        }

        private static Vector3 GetPivotPoint(Bounds bounds, ModelSetupOptions options)
        {
            return options.Pivot switch
            {
                ModelPivot.Bottom => new Vector3(bounds.center.x, bounds.min.y, bounds.center.z),
                ModelPivot.Centre => bounds.center,
                ModelPivot.Top => new Vector3(bounds.center.x, bounds.max.y, bounds.center.z),
                ModelPivot.Custom => options.PivotPoint,
                _ => Vector3.zero
            };
        }

        private static void AssignMaterial(GameObject model, Material material)
        {
            foreach (Renderer renderer in model.GetComponentsInChildren<Renderer>(true))
            {
                var materials = new Material[renderer.sharedMaterials.Length];
                Array.Fill(materials, material);
                renderer.sharedMaterials = materials;
            }
        }

        // In a preview scene, so that nothing shows in or marks the open scene.
        private static GameObject CreateObject(string name, Scene scene)
        {
            var gameObject = new GameObject(name);
            SceneManager.MoveGameObjectToScene(gameObject, scene);
            return gameObject;
        }

        private static Material GetDefaultMaterial()
        {
            RenderPipelineAsset renderPipeline = GraphicsSettings.currentRenderPipeline;
            if (renderPipeline != null && renderPipeline.defaultMaterial != null)
            {
                return renderPipeline.defaultMaterial;
            }

            return AssetDatabase.GetBuiltinExtraResource<Material>(_builtinMaterialName);
        }

        private static void Save(GameObject root, string prefabPath, ModelSetupReport report)
        {
            PrefabUtility.SaveAsPrefabAsset(root, prefabPath, out bool isSaved);
            if (!isSaved)
            {
                report.Fail($"the prefab could not be saved at '{prefabPath}'");
                return;
            }

            report.PrefabPath = prefabPath;
        }

        private static bool CheckPath(string prefabPath, ModelSetupReport report)
        {
            if (prefabPath != null
                && prefabPath.StartsWith(_assetsPrefix, StringComparison.Ordinal)
                && prefabPath.EndsWith(_prefabExtension, StringComparison.OrdinalIgnoreCase)
                && !prefabPath.Contains("\\")
                && !prefabPath.Contains("/../")
                && Path.GetFileNameWithoutExtension(prefabPath).Length > 0)
            {
                return true;
            }

            report.Fail($"the prefab path must start with {_assetsPrefix} and end in {_prefabExtension}, not " +
                        $"'{prefabPath}'");
            return false;
        }

        private static bool IsAboveZero(float value)
        {
            return value > 0f && !float.IsInfinity(value);
        }

        private static void EnsureFolder(string folderPath)
        {
            if (AssetDatabase.IsValidFolder(folderPath))
            {
                return;
            }

            string parent = GetFolder(folderPath);
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(folderPath));
        }

        private static string GetFolder(string assetPath)
        {
            return Path.GetDirectoryName(assetPath)?.Replace('\\', '/');
        }
    }
}
