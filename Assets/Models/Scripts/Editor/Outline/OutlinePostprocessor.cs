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

        /// <summary>
        /// What the last bake left out or could not do well. Empty after a bake without a problem.
        /// </summary>
        public static IReadOnlyList<string> LastWarnings => _lastWarnings;

        private static readonly List<string> _lastWarnings = new();

        private const uint _version = 2; // Raise whenever the baked output changes; this re-imports every model.

        public override uint GetVersion() => _version;

        // So that what an earlier bake said is not taken for what the next one says.
        internal static void ClearLast()
        {
            LastReport = string.Empty;
            _lastWarnings.Clear();
        }

        private void OnPostprocessModel(GameObject root)
        {
            if (!ImporterUserData.TryGet(assetImporter.userData, UserDataKey, out string settingsText))
            {
                return;
            }

            ClearLast();

            if (!OutlineBakeSettings.TryParse(settingsText, out OutlineBakeSettings settings, out string error))
            {
                LastReport = $"outline bake of {assetPath} skipped, bad settings: {error}";
                _lastWarnings.Add(LastReport);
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
                _lastWarnings.Add(message);
                context.LogImportError(message);
            }

            foreach (string warning in warnings)
            {
                _lastWarnings.Add(warning);
                context.LogImportWarning(warning);
            }

            LastReport = report.ToString();
        }

        // One target per distinct mesh under root, in the space root stands in.
        internal static List<OutlineBakeTarget> CollectTargets(GameObject root, List<string> warnings)
        {
            var targets = new List<OutlineBakeTarget>();
            var meshes = new HashSet<Mesh>();

            foreach (MeshFilter meshFilter in root.GetComponentsInChildren<MeshFilter>(true))
            {
                CollectTarget(meshFilter.transform, meshFilter.sharedMesh, targets, meshes, warnings);
            }

            foreach (SkinnedMeshRenderer skinnedRenderer in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                CollectTarget(skinnedRenderer.transform, skinnedRenderer.sharedMesh, targets, meshes, warnings);
            }

            return targets;
        }

        private static void CollectTarget(Transform meshTransform, Mesh mesh, List<OutlineBakeTarget> targets,
            HashSet<Mesh> meshes, List<string> warnings)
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

            // During import the root has no parent, so this keeps the root's own rotation and scale: a file with a
            // single mesh puts those of the mesh node there, and the width has to be measured at the size shown.
            targets.Add(new OutlineBakeTarget(mesh, meshTransform.localToWorldMatrix));
        }
    }
}
