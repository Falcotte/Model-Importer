using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace AngryKoala.Models.Tests
{
    /// <summary>
    /// A character for tests: set up from the building blocks (import settings, material and wrapper prefab), and
    /// what Unity holds of its skeleton.
    /// </summary>
    internal static class TestCharacter
    {
        public const string LowerLegBone = "LeftLeg";
        public const float StaleBoneFactor = 1.5f;

        /// <summary>
        /// Returns the path of the wrapper prefab. A size of 0 keeps the size of the file.
        /// </summary>
        public static string SetUp(string modelPath, float size = 0f)
        {
            var options = new ModelSetupOptions { Kind = ModelKind.Character, Look = ModelLook.Lit, Size = size };
            var report = new ModelSetupReport();
            var importer = (ModelImporter)AssetImporter.GetAtPath(modelPath);
            var modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);

            ModelImportSettings.Apply(importer, options, ModelMeasurement.Measure(modelAsset), report);
            importer.SaveAndReimport();
            Material material = ModelMaterialBuilder.Build(modelPath, options, report);
            string prefabPath = WrapperPrefab.GetDefaultPath(modelPath);
            WrapperPrefab.SetModel(prefabPath, modelPath, material, options, report);

            Assert.That(report.Succeeded, Is.True, report.Failure);
            return prefabPath;
        }

        /// <summary>
        /// The height of a bone above its parent in the skeleton that the model's own avatar was built from.
        /// </summary>
        public static float GetAvatarBoneHeight(string modelPath, string boneName)
        {
            return GetBoneHeight(AvatarSetup.LoadAvatar(modelPath).humanDescription.skeleton, boneName);
        }

        /// <summary>
        /// The same in the skeleton that the importer holds, which is all a file with a copied avatar has.
        /// </summary>
        public static float GetStoredBoneHeight(string modelPath, string boneName)
        {
            return GetBoneHeight(GetImporter(modelPath).humanDescription.skeleton, boneName);
        }

        /// <summary>
        /// Moves a bone in the skeleton that Unity stored for a model and imports the model again. That leaves it as
        /// under a regenerated file: with a stored skeleton that is not the file's.
        /// </summary>
        public static void MoveStoredBone(string modelPath, string boneName, float factor)
        {
            ModelImporter importer = GetImporter(modelPath);
            HumanDescription description = importer.humanDescription;
            SkeletonBone[] skeleton = description.skeleton;
            int index = Array.FindIndex(skeleton, bone => bone.name == boneName);
            skeleton[index].position *= factor;
            description.skeleton = skeleton;
            importer.humanDescription = description;
            EditorUtility.SetDirty(importer);
            importer.SaveAndReimport();
        }

        /// <summary>
        /// Leaves the model's importer as a later editor session finds it: without the bone mapping that an import
        /// keeps in memory. Nothing is saved.
        /// </summary>
        public static void ForgetBoneMapping(string modelPath)
        {
            ModelImporter importer = GetImporter(modelPath);
            HumanDescription description = importer.humanDescription;
            description.human = Array.Empty<HumanBone>();
            description.skeleton = Array.Empty<SkeletonBone>();
            importer.humanDescription = description;
        }

        private static float GetBoneHeight(IReadOnlyList<SkeletonBone> skeleton, string boneName)
        {
            return skeleton.Single(bone => bone.name == boneName).position.y;
        }

        private static ModelImporter GetImporter(string modelPath)
        {
            return (ModelImporter)AssetImporter.GetAtPath(modelPath);
        }
    }
}
