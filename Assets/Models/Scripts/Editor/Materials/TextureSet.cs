using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;

namespace AngryKoala.Models
{
    /// <summary>
    /// The textures of a model, found by the end of their file names. A path is null when there is none.
    /// </summary>
    internal sealed class TextureSet
    {
        public string BaseColorPath { get; private set; }
        public string NormalPath { get; private set; }
        public string MetallicPath { get; private set; }
        public string RoughnessPath { get; private set; }
        public string MetallicSmoothnessPath { get; private set; }

        private const string _baseColorSuffix = "_basecolor";
        private const string _normalSuffix = "_normal";
        private const string _metallicSuffix = "_metallic";
        private const string _roughnessSuffix = "_roughness";
        private const string _metallicSmoothnessSuffix = "_metallicsmoothness";
        private const string _textureFolderExtension = ".fbm";
        private const string _texturesFolderName = "Textures";
        private const string _textureFilter = "t:Texture2D";

        public static TextureSet Find(string modelPath, ModelSetupReport report)
        {
            if (modelPath == null)
            {
                throw new ArgumentNullException(nameof(modelPath));
            }

            if (report == null)
            {
                throw new ArgumentNullException(nameof(report));
            }

            string modelFolder = GetFolder(modelPath);
            string modelName = Path.GetFileNameWithoutExtension(modelPath);
            var folders = new List<List<string>>
            {
                ListTextures($"{modelFolder}/{modelName}{_textureFolderExtension}"),
                ListTextures(modelFolder),
                ListTextures($"{modelFolder}/{_texturesFolderName}")
            };

            var textures = new TextureSet
            {
                BaseColorPath = FindRole(folders, _baseColorSuffix, null, report),
                NormalPath = FindRole(folders, _normalSuffix, null, report),
                MetallicPath = FindRole(folders, _metallicSuffix, null, report),
                RoughnessPath = FindRole(folders, _roughnessSuffix, null, report)
            };

            string packedPath = MetallicSmoothnessPacker.GetPath(modelPath);
            bool canPack = textures.MetallicPath != null && textures.RoughnessPath != null;

            // A picture the packer wrote is only of use to its own model, and only when it cannot be packed anew.
            textures.MetallicSmoothnessPath = FindRole(folders, _metallicSmoothnessSuffix,
                path => MetallicSmoothnessPacker.IsPacked(path)
                        && (canPack || !string.Equals(path, packedPath, StringComparison.OrdinalIgnoreCase)),
                report);

            return textures;
        }

        private static string FindRole(List<List<string>> folders, string suffix, Predicate<string> isLeftOut,
            ModelSetupReport report)
        {
            foreach (List<string> folder in folders)
            {
                List<string> candidates = folder.FindAll(path =>
                    Path.GetFileNameWithoutExtension(path).EndsWith(suffix, StringComparison.OrdinalIgnoreCase)
                    && (isLeftOut == null || !isLeftOut(path)));

                if (candidates.Count == 0)
                {
                    continue;
                }

                if (candidates.Count > 1)
                {
                    report.Warn($"several textures end in {suffix}, '{candidates[0]}' is used: " +
                                $"'{string.Join("', '", candidates)}'");
                }

                return candidates[0];
            }

            return null;
        }

        // The textures that lie in the folder itself, in path order.
        private static List<string> ListTextures(string folder)
        {
            var paths = new List<string>();
            if (!AssetDatabase.IsValidFolder(folder))
            {
                return paths;
            }

            foreach (string guid in AssetDatabase.FindAssets(_textureFilter, new[] { folder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (string.Equals(GetFolder(path), folder, StringComparison.OrdinalIgnoreCase)
                    && !paths.Contains(path))
                {
                    paths.Add(path);
                }
            }

            paths.Sort(StringComparer.Ordinal);
            return paths;
        }

        private static string GetFolder(string assetPath)
        {
            return Path.GetDirectoryName(assetPath)?.Replace('\\', '/');
        }
    }
}
