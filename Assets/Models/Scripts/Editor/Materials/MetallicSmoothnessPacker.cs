using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace AngryKoala.Models
{
    /// <summary>
    /// Packs a metallic and a roughness picture into the one texture that URP Lit reads: metallic from the red
    /// channel and smoothness from the alpha channel.
    /// </summary>
    internal static class MetallicSmoothnessPacker
    {
        // Marks a picture as written here, so that it is packed anew rather than taken for one that was delivered.
        private const string _userDataKey = "Packed";
        private const string _fileSuffix = "_MetallicSmoothness.png";
        private const byte _fullChannelValue = byte.MaxValue;

        public static string GetPath(string modelPath)
        {
            string folder = Path.GetDirectoryName(modelPath)?.Replace('\\', '/');
            return $"{folder}/{Path.GetFileNameWithoutExtension(modelPath)}{_fileSuffix}";
        }

        public static bool IsPacked(string texturePath)
        {
            AssetImporter importer = AssetImporter.GetAtPath(texturePath);
            return importer != null && ImporterUserData.TryGet(importer.userData, _userDataKey, out _);
        }

        /// <summary>
        /// Returns the path of the packed texture, or null after a warning.
        /// </summary>
        public static string Pack(string modelPath, string metallicPath, string roughnessPath,
            ModelSetupReport report)
        {
            var metallic = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
            var roughness = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);

            try
            {
                if (!TryLoad(metallic, metallicPath, report) || !TryLoad(roughness, roughnessPath, report))
                {
                    return null;
                }

                if (metallic.width != roughness.width || metallic.height != roughness.height)
                {
                    report.Warn($"metallic and roughness are not packed, their sizes differ " +
                                $"({metallic.width} x {metallic.height} against {roughness.width} x " +
                                $"{roughness.height})");
                    return null;
                }

                string packedPath = GetPath(modelPath);
                Write(packedPath, metallic, roughness);
                SetImportSettings(packedPath, Path.GetFileNameWithoutExtension(modelPath));
                return packedPath;
            }
            finally
            {
                Object.DestroyImmediate(metallic);
                Object.DestroyImmediate(roughness);
            }
        }

        private static bool TryLoad(Texture2D texture, string assetPath, ModelSetupReport report)
        {
            if (texture.LoadImage(File.ReadAllBytes(Path.GetFullPath(assetPath))))
            {
                return true;
            }

            report.Warn($"metallic and roughness are not packed, '{assetPath}' cannot be read: only PNG and JPG can");
            return false;
        }

        private static void Write(string packedPath, Texture2D metallic, Texture2D roughness)
        {
            Color32[] metallicPixels = metallic.GetPixels32();
            Color32[] roughnessPixels = roughness.GetPixels32();
            var packedPixels = new Color32[metallicPixels.Length];

            for (int index = 0; index < packedPixels.Length; index++)
            {
                packedPixels[index] = new Color32(metallicPixels[index].r, _fullChannelValue, 0,
                    (byte)(_fullChannelValue - roughnessPixels[index].r));
            }

            var packed = new Texture2D(metallic.width, metallic.height, TextureFormat.RGBA32, false, true);
            try
            {
                packed.SetPixels32(packedPixels);
                File.WriteAllBytes(Path.GetFullPath(packedPath), packed.EncodeToPNG());
            }
            finally
            {
                Object.DestroyImmediate(packed);
            }

            AssetDatabase.ImportAsset(packedPath);
        }

        private static void SetImportSettings(string packedPath, string modelName)
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(packedPath);
            string userData = importer.userData;

            // The name is for a person reading the meta file; user data may not hold brackets.
            string markedUserData = ImporterUserData.Set(userData, _userDataKey,
                modelName.Replace("[", string.Empty).Replace("]", string.Empty));

            if (!importer.sRGBTexture && !importer.alphaIsTransparency
                && string.Equals(userData, markedUserData, StringComparison.Ordinal))
            {
                return;
            }

            importer.sRGBTexture = false;
            importer.alphaIsTransparency = false;
            importer.userData = markedUserData;
            EditorUtility.SetDirty(importer);
            importer.SaveAndReimport();
        }
    }
}
