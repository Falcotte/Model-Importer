using System;
using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace AngryKoala.Models
{
    /// <summary>
    /// Bakes the outline data into the meshes of every model whose importer carries outline bake settings in its
    /// user data. Doing it during import keeps the data when the model is imported again.
    /// </summary>
    internal sealed class OutlinePostprocessor : AssetPostprocessor
    {
        public const string UserDataKey = "Outline";

        public static string LastReport { get; internal set; } = string.Empty;

        private const uint _version = 1; // Raise whenever the baked output changes; this re-imports every model.

        public override uint GetVersion() => _version;

        private void OnPostprocessModel(GameObject root)
        {
            if (!ImporterUserData.TryGet(assetImporter.userData, UserDataKey, out string settingsText))
            {
                return;
            }

            LastReport = string.Empty;

            if (!OutlineBakeSettings.TryParse(settingsText, out OutlineBakeSettings settings, out string error))
            {
                LastReport = $"outline bake of {assetPath} skipped, bad settings: {error}";
                context.LogImportWarning(LastReport);
                return;
            }

            var report = new StringBuilder();
            report.AppendLine($"outline bake of {assetPath} with '{settings.ToText()}'");
            var warnings = new List<string>();

            try
            {
                List<OutlineBakeTarget> targets = CollectTargets(root, warnings);
                report.Append(OutlineBaker.Bake(targets, settings, warnings));
            }
            catch (Exception exception)
            {
                string message = $"outline bake of {assetPath} failed: {exception.Message}";
                report.AppendLine(message);
                context.LogImportError(message);
            }

            foreach (string warning in warnings)
            {
                context.LogImportWarning(warning);
            }

            LastReport = report.ToString();
        }

        private static List<OutlineBakeTarget> CollectTargets(GameObject root, List<string> warnings)
        {
            var targets = new List<OutlineBakeTarget>();
            var meshes = new HashSet<Mesh>();

            foreach (MeshFilter meshFilter in root.GetComponentsInChildren<MeshFilter>(true))
            {
                CollectTarget(root, meshFilter.transform, meshFilter.sharedMesh, targets, meshes, warnings);
            }

            foreach (SkinnedMeshRenderer skinnedRenderer in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                CollectTarget(root, skinnedRenderer.transform, skinnedRenderer.sharedMesh, targets, meshes, warnings);
            }

            return targets;
        }

        private static void CollectTarget(GameObject root, Transform meshTransform, Mesh mesh,
            List<OutlineBakeTarget> targets, HashSet<Mesh> meshes, List<string> warnings)
        {
            if (mesh == null)
            {
                return;
            }

            if (!meshes.Add(mesh))
            {
                warnings.Add($"mesh '{mesh.name}': several objects use it; its outline is baked for the first one");
                return;
            }

            Matrix4x4 meshToModel = root.transform.worldToLocalMatrix * meshTransform.localToWorldMatrix;
            targets.Add(new OutlineBakeTarget(mesh, meshToModel));
        }
    }
}
