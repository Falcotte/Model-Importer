using System.IO;
using UnityEngine;

namespace AngryKoala.Models.Tests
{
    /// <summary>
    /// Writes pictures of one colour into a temporary folder. The caller refreshes the asset database.
    /// </summary>
    internal static class TestTextures
    {
        public static void Write(string assetPath, int size, byte value)
        {
            var pixels = new Color32[size * size];
            for (int index = 0; index < pixels.Length; index++)
            {
                pixels[index] = new Color32(value, value, value, 255);
            }

            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false, true);
            texture.SetPixels32(pixels);
            Directory.CreateDirectory(Path.GetDirectoryName(assetPath));
            File.WriteAllBytes(assetPath, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
        }

        public static Color32 ReadFirstPixel(string assetPath)
        {
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
            texture.LoadImage(File.ReadAllBytes(assetPath));
            Color32 pixel = texture.GetPixels32()[0];
            Object.DestroyImmediate(texture);
            return pixel;
        }
    }
}
