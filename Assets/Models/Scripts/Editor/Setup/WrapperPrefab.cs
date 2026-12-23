using System;
using System.Collections.Generic;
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
        private const string _controllerProperty = "m_Controller";
        private const string _nameProperty = "m_Name";
        private const int _placeholderComponentCount = 3;
        private const int _namedAdditionCount = 5;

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
                UpdatePrefab(prefabPath, modelAsset, material, options, report);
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

            if (!CheckScripts(prefabAsset, prefabPath, report))
            {
                return false;
            }

            // A variant takes its model from its base prefab, where it cannot be replaced.
            if (PrefabUtility.GetPrefabAssetType(prefabAsset) == PrefabAssetType.Variant)
            {
                report.Fail($"'{prefabPath}' is a prefab variant, so its model cannot be replaced: give the " +
                            "prefab it is a variant of, or another prefab path");
                return false;
            }

            Transform model = FindModel(prefabAsset.transform);
            if (model == null
                && (prefabAsset.transform.childCount > 0 || prefabAsset.GetComponents<Component>().Length > 1))
            {
                report.Fail($"'{prefabPath}' is not a wrapper made by this package: it has no child " +
                            $"'{ModelChildName}' but holds other things");
                return false;
            }

            if (model != null && !IsModelInstance(model.gameObject) && !IsPlaceholder(model.gameObject)
                && !IsMissingModel(model.gameObject))
            {
                report.Fail($"'{prefabPath}' cannot take the model: its child '{ModelChildName}' is neither a model " +
                            "nor an untouched placeholder of this package; remove what was added to that child, or " +
                            "give another prefab path");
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

            if (!CheckScripts(prefabAsset, prefabPath, report))
            {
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

        private static void UpdatePrefab(string prefabPath, GameObject modelAsset, Material material,
            ModelSetupOptions options, ModelSetupReport report)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
            try
            {
                Transform model = FindModel(root.transform);
                if (model != null && IsInstanceOf(model.gameObject, modelAsset))
                {
                    UpdateModel(model.gameObject, modelAsset, material, options, report);
                }
                else
                {
                    ReplaceModel(root, model, modelAsset, material, options, report);
                }

                Save(root, prefabPath, report);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        // The instance stays, so that what was added to it and what refers into it stays too.
        private static void UpdateModel(GameObject model, GameObject modelAsset, Material material,
            ModelSetupOptions options, ModelSetupReport report)
        {
            bool hasAnimator = model.TryGetComponent(out Animator animator);

            // Before anything is set on the instance: writing the overrides back would undo it.
            if (!hasAnimator)
            {
                DropOrphanedController(model, report);
            }

            ConfigureModel(model, modelAsset, material, options);

            if (hasAnimator && animator.runtimeAnimatorController != null)
            {
                ReportKeptController(animator.runtimeAnimatorController, report);
            }
        }

        private static void ReplaceModel(GameObject root, Transform oldModel, GameObject modelAsset,
            Material material, ModelSetupOptions options, ModelSetupReport report)
        {
            RuntimeAnimatorController controller = null;
            if (oldModel != null)
            {
                if (IsMissingModel(oldModel.gameObject))
                {
                    controller = GetMissingModelController(oldModel.gameObject);
                    report.Warn("the file of the old model in the prefab is gone, so what had been added to that " +
                                "model could not be kept");
                }
                else if (oldModel.TryGetComponent(out Animator oldAnimator))
                {
                    controller = oldAnimator.runtimeAnimatorController;
                }

                if (IsModelInstance(oldModel.gameObject))
                {
                    WarnAboutAdditions(oldModel.gameObject, report);
                    report.Add($"prefab: the model of '{GetSourcePath(oldModel.gameObject)}' was replaced by that of " +
                               $"'{AssetDatabase.GetAssetPath(modelAsset)}', so references from the prefab into the " +
                               "old model are empty now");
                }

                Object.DestroyImmediate(oldModel.gameObject);
            }

            GameObject newModel = AddModel(root, modelAsset, material, options);
            if (controller == null)
            {
                return;
            }

            if (newModel.TryGetComponent(out Animator animator))
            {
                animator.runtimeAnimatorController = controller;
                ReportKeptController(controller, report);
            }
            else
            {
                ReportDroppedController(controller, report);
            }
        }

        private static GameObject AddModel(GameObject root, GameObject modelAsset, Material material,
            ModelSetupOptions options)
        {
            var model = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset, root.scene);
            model.name = ModelChildName;
            model.transform.SetParent(root.transform, false);
            model.transform.SetAsFirstSibling();
            ConfigureModel(model, modelAsset, material, options);
            return model;
        }

        private static void ConfigureModel(GameObject model, GameObject modelAsset, Material material,
            ModelSetupOptions options)
        {
            // Set from the asset each time, so that a repeated setup does not move the pivot further.
            Transform source = modelAsset.transform;
            model.transform.localPosition = source.localPosition - MeasurePivotPoint(modelAsset, model.scene, options);
            model.transform.localRotation = source.localRotation;
            model.transform.localScale = source.localScale;

            AssignMaterial(model, material);

            // An Animator that a person added to a prop keeps its setting.
            if (options.Kind == ModelKind.Character && model.TryGetComponent(out Animator animator))
            {
                animator.applyRootMotion = false;
            }
        }

        // On a fresh instance under an empty holder, so that nothing that was added to the prefab counts.
        private static Vector3 MeasurePivotPoint(GameObject modelAsset, Scene scene, ModelSetupOptions options)
        {
            GameObject holder = CreateObject(_holderName, scene);
            var model = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset, scene);
            model.transform.SetParent(holder.transform, false);
            Bounds bounds = ModelMeasurement.MeasureUnder(holder.transform).Bounds;
            Object.DestroyImmediate(holder);
            return GetPivotPoint(bounds, options);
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

        // Only the model's own renderers: what a person added under the model keeps its materials.
        private static void AssignMaterial(GameObject model, Material material)
        {
            foreach (Renderer renderer in model.GetComponentsInChildren<Renderer>(true))
            {
                Renderer source = PrefabUtility.GetCorrespondingObjectFromSource(renderer);
                if (source == null || PrefabUtility.GetNearestPrefabInstanceRoot(renderer.gameObject) != model)
                {
                    continue;
                }

                var materials = new Material[source.sharedMaterials.Length];
                Array.Fill(materials, material);
                renderer.sharedMaterials = materials;
            }
        }

        // Unity renames the child of a model file that is gone, so it is then found by its name override.
        private static Transform FindModel(Transform root)
        {
            Transform model = root.Find(ModelChildName);
            if (model != null)
            {
                return model;
            }

            foreach (Transform child in root)
            {
                if (IsMissingModel(child.gameObject))
                {
                    return child;
                }
            }

            return null;
        }

        // By the source that is gone and the name override without a target: Unity does not report the asset as
        // missing on a loaded prefab asset.
        private static bool IsMissingModel(GameObject model)
        {
            if (PrefabUtility.GetCorrespondingObjectFromSource(model) != null)
            {
                return false;
            }

            PropertyModification[] modifications = PrefabUtility.GetPropertyModifications(model);
            return modifications != null && Array.Exists(modifications,
                modification => modification.target == null
                                && modification.propertyPath == _nameProperty
                                && modification.value == ModelChildName);
        }

        private static RuntimeAnimatorController GetMissingModelController(GameObject model)
        {
            PropertyModification orphan = FindOrphanedController(PrefabUtility.GetPropertyModifications(model));
            return orphan?.objectReference as RuntimeAnimatorController;
        }

        private static PropertyModification FindOrphanedController(PropertyModification[] modifications)
        {
            return Array.Find(modifications,
                modification => modification.target == null
                                && modification.propertyPath == _controllerProperty
                                && modification.objectReference is RuntimeAnimatorController);
        }

        private static bool IsModelInstance(GameObject model)
        {
            return PrefabUtility.IsAnyPrefabInstanceRoot(model)
                   && AssetImporter.GetAtPath(GetSourcePath(model)) is ModelImporter;
        }

        private static bool IsInstanceOf(GameObject model, GameObject modelAsset)
        {
            return PrefabUtility.IsAnyPrefabInstanceRoot(model)
                   && GetSourcePath(model) == AssetDatabase.GetAssetPath(modelAsset);
        }

        private static string GetSourcePath(GameObject model)
        {
            return AssetDatabase.GetAssetPath(PrefabUtility.GetCorrespondingObjectFromSource(model));
        }

        // What CreatePlaceholder makes, and nothing that was added to it.
        private static bool IsPlaceholder(GameObject model)
        {
            return !PrefabUtility.IsPartOfPrefabInstance(model)
                   && model.transform.childCount == 0
                   && model.GetComponents<Component>().Length == _placeholderComponentCount
                   && model.TryGetComponent(out MeshRenderer _)
                   && model.TryGetComponent(out MeshFilter meshFilter)
                   && meshFilter.sharedMesh == Resources.GetBuiltinResource<Mesh>(_cubeMeshName);
        }

        private static void ReportKeptController(RuntimeAnimatorController controller, ModelSetupReport report)
        {
            report.Add($"prefab: the model keeps the animator controller '{controller.name}'");
        }

        // The controller stays behind as an override without a target when a reimport takes the Animator away.
        private static void DropOrphanedController(GameObject model, ModelSetupReport report)
        {
            PropertyModification[] modifications = PrefabUtility.GetPropertyModifications(model);
            PropertyModification orphan = FindOrphanedController(modifications);
            if (orphan == null)
            {
                return;
            }

            ReportDroppedController((RuntimeAnimatorController)orphan.objectReference, report);
            PrefabUtility.SetPropertyModifications(model,
                Array.FindAll(modifications, modification => modification != orphan));
        }

        private static void ReportDroppedController(RuntimeAnimatorController controller, ModelSetupReport report)
        {
            report.Add("prefab: the model has no Animator any more, so the animator controller " +
                       $"'{controller.name}' was dropped with it");
        }

        private static void WarnAboutAdditions(GameObject model, ModelSetupReport report)
        {
            var names = new List<string>();
            foreach (AddedGameObject added in PrefabUtility.GetAddedGameObjects(model))
            {
                names.Add($"'{added.instanceGameObject.name}'");
            }

            foreach (AddedComponent added in PrefabUtility.GetAddedComponents(model))
            {
                names.Add($"{added.instanceComponent.GetType().Name} on '{added.instanceComponent.name}'");
            }

            if (names.Count == 0)
            {
                return;
            }

            int namedCount = Mathf.Min(names.Count, _namedAdditionCount);
            string list = string.Join(", ", names.GetRange(0, namedCount));
            if (names.Count > namedCount)
            {
                list += $" and {names.Count - namedCount} more";
            }

            report.Warn($"what had been added to the old model in the prefab went with it: {list}");
        }

        private static bool CheckScripts(GameObject prefabAsset, string prefabPath, ModelSetupReport report)
        {
            foreach (Transform transform in prefabAsset.GetComponentsInChildren<Transform>(true))
            {
                if (GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(transform.gameObject) > 0)
                {
                    report.Fail($"'{prefabPath}' has a missing script on '{transform.name}', so Unity will not save " +
                                "it: remove that component or bring its script back first");
                    return false;
                }
            }

            return true;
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
            if (prefabPath == null
                || !prefabPath.StartsWith(_assetsPrefix, StringComparison.Ordinal)
                || !prefabPath.EndsWith(_prefabExtension, StringComparison.OrdinalIgnoreCase)
                || prefabPath.Contains("\\")
                || prefabPath.Contains("/../")
                || Path.GetFileNameWithoutExtension(prefabPath).Length == 0)
            {
                report.Fail($"the prefab path must start with {_assetsPrefix} and end in {_prefabExtension}, not " +
                            $"'{prefabPath}'");
                return false;
            }

            foreach (string part in prefabPath.Split('/'))
            {
                if (!ModelFiles.IsImportedName(part))
                {
                    report.Fail($"the prefab path '{prefabPath}' has a part '{part}' that Unity does not import");
                    return false;
                }
            }

            return true;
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
