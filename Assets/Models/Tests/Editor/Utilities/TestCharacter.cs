using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace AngryKoala.Models.Tests
{
    /// <summary>
    /// Sets a model up as a character from the building blocks: import settings, material and wrapper prefab.
    /// </summary>
    internal static class TestCharacter
    {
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
    }
}
