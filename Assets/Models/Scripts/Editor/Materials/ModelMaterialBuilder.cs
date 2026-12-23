using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace AngryKoala.Models
{
    /// <summary>
    /// Makes the material of a model. A material that is there already is changed in place, so that references to
    /// it and the values not set here are kept.
    /// </summary>
    internal static class ModelMaterialBuilder
    {
        private const string _assetsPrefix = "Assets/";
        private const string _materialExtension = ".mat";
        private const string _nothing = "none";
        private const float _centimetresPerMetre = 100f;

        /// <summary>
        /// Returns false after <see cref="ModelSetupReport.Fail"/> when the material cannot be made. Changes
        /// nothing, so it can be asked before anything else is changed.
        /// </summary>
        public static bool CheckInputs(string modelPath, ModelSetupOptions options, ModelSetupReport report)
        {
            if (modelPath == null)
            {
                throw new ArgumentNullException(nameof(modelPath));
            }

            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            if (report == null)
            {
                throw new ArgumentNullException(nameof(report));
            }

            string shaderName = GetShaderName(options);
            if (Shader.Find(shaderName) == null)
            {
                string source = options.Look == ModelLook.Cel
                    ? "the Shaders folder of this package"
                    : "the Universal RP package";
                report.Fail($"the shader '{shaderName}' is not found, it comes with {source}");
                return false;
            }

            if (!string.IsNullOrEmpty(options.BaseColorPath) && !IsProjectTexture(options.BaseColorPath))
            {
                report.Fail($"baseColor: no texture under {_assetsPrefix} at '{options.BaseColorPath}'");
                return false;
            }

            // Creating would replace whatever else is there.
            string materialPath = GetMaterialPath(modelPath);
            if (File.Exists(materialPath) && AssetDatabase.LoadAssetAtPath<Material>(materialPath) == null)
            {
                report.Fail($"'{materialPath}' is there but is not a material that can be loaded");
                return false;
            }

            return true;
        }

        /// <summary>
        /// Returns null after <see cref="ModelSetupReport.Fail"/>.
        /// </summary>
        public static Material Build(string modelPath, ModelSetupOptions options, ModelSetupReport report)
        {
            if (modelPath == null)
            {
                throw new ArgumentNullException(nameof(modelPath));
            }

            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            if (report == null)
            {
                throw new ArgumentNullException(nameof(report));
            }

            if (!CheckInputs(modelPath, options, report))
            {
                return null;
            }

            bool isCel = options.Look == ModelLook.Cel;
            string shaderName = GetShaderName(options);
            Shader shader = Shader.Find(shaderName);

            TextureSet textures = TextureSet.Find(modelPath, report);
            string baseColorPath = string.IsNullOrEmpty(options.BaseColorPath)
                ? textures.BaseColorPath
                : options.BaseColorPath;

            if (baseColorPath == null)
            {
                report.Warn("no base colour texture is found, the material is left without one");
            }

            Material material = LoadOrCreate(modelPath, shader);

            material.SetTexture(ModelShaders.BaseMapId, LoadTexture(baseColorPath));

            string normalPath = null;
            string packedPath = null;
            if (isCel)
            {
                material.SetFloat(ModelShaders.OutlineWidthId, options.OutlineWidth * _centimetresPerMetre);
            }
            else
            {
                normalPath = textures.NormalPath;
                SetNormalMap(material, normalPath);
                packedPath = GetPackedPath(modelPath, textures, report);
                SetMetallicSmoothness(material, packedPath);
            }

            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssetIfDirty(material);

            report.Add($"textures: base colour '{baseColorPath ?? _nothing}', normal '{normalPath ?? _nothing}', " +
                       $"metallic and smoothness '{packedPath ?? _nothing}'");
            report.MaterialPath = AssetDatabase.GetAssetPath(material);
            report.Add($"material: {report.MaterialPath}, shader {shaderName}");
            return material;
        }

        private static bool IsProjectTexture(string path)
        {
            return path.StartsWith(_assetsPrefix, StringComparison.Ordinal) && LoadTexture(path) != null;
        }

        private static string GetShaderName(ModelSetupOptions options)
        {
            return options.Look == ModelLook.Cel ? ModelShaders.ToonOutlineName : ModelShaders.LitName;
        }

        private static string GetMaterialPath(string modelPath)
        {
            string folder = Path.GetDirectoryName(modelPath)?.Replace('\\', '/');
            return $"{folder}/{Path.GetFileNameWithoutExtension(modelPath)}{_materialExtension}";
        }

        private static Material LoadOrCreate(string modelPath, Shader shader)
        {
            string materialPath = GetMaterialPath(modelPath);
            var material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if (material != null)
            {
                if (material.shader != shader)
                {
                    material.shader = shader;
                }

                return material;
            }

            material = new Material(shader);
            AssetDatabase.CreateAsset(material, materialPath);
            return material;
        }

        private static void SetNormalMap(Material material, string normalPath)
        {
            if (normalPath == null)
            {
                material.SetTexture(ModelShaders.BumpMapId, null);
                material.DisableKeyword(ModelShaders.NormalMapKeyword);
                return;
            }

            if (AssetImporter.GetAtPath(normalPath) is TextureImporter importer
                && importer.textureType != TextureImporterType.NormalMap)
            {
                importer.textureType = TextureImporterType.NormalMap;
                importer.SaveAndReimport();
            }

            material.SetTexture(ModelShaders.BumpMapId, LoadTexture(normalPath));
            material.EnableKeyword(ModelShaders.NormalMapKeyword);
        }

        private static string GetPackedPath(string modelPath, TextureSet textures, ModelSetupReport report)
        {
            if (textures.MetallicSmoothnessPath != null)
            {
                return textures.MetallicSmoothnessPath;
            }

            if (textures.MetallicPath == null || textures.RoughnessPath == null)
            {
                return null;
            }

            return MetallicSmoothnessPacker.Pack(modelPath, textures.MetallicPath, textures.RoughnessPath, report);
        }

        private static void SetMetallicSmoothness(Material material, string packedPath)
        {
            if (packedPath == null)
            {
                // The values of 1 that went with a map would leave the whole model shiny metal without it. Unity
                // may have dropped the keyword already when the map was deleted, so the values are looked at too.
                if (material.IsKeywordEnabled(ModelShaders.MetallicGlossMapKeyword)
                    || (material.GetFloat(ModelShaders.MetallicId) == 1f
                        && material.GetFloat(ModelShaders.SmoothnessId) == 1f))
                {
                    ResetToDefault(material, ModelShaders.MetallicId);
                    ResetToDefault(material, ModelShaders.SmoothnessId);
                }

                material.SetTexture(ModelShaders.MetallicGlossMapId, null);
                material.DisableKeyword(ModelShaders.MetallicGlossMapKeyword);
                return;
            }

            if (AssetImporter.GetAtPath(packedPath) is TextureImporter importer
                && (importer.sRGBTexture || importer.alphaIsTransparency))
            {
                importer.sRGBTexture = false;
                importer.alphaIsTransparency = false;
                importer.SaveAndReimport();
            }

            material.SetTexture(ModelShaders.MetallicGlossMapId, LoadTexture(packedPath));
            material.EnableKeyword(ModelShaders.MetallicGlossMapKeyword);
            material.SetFloat(ModelShaders.MetallicId, 1f);
            material.SetFloat(ModelShaders.SmoothnessId, 1f);
        }

        private static void ResetToDefault(Material material, int propertyId)
        {
            Shader shader = material.shader;
            for (int index = 0; index < shader.GetPropertyCount(); index++)
            {
                if (shader.GetPropertyNameId(index) == propertyId)
                {
                    material.SetFloat(propertyId, shader.GetPropertyDefaultFloatValue(index));
                    return;
                }
            }
        }

        private static Texture2D LoadTexture(string path)
        {
            return path == null ? null : AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
    }
}
