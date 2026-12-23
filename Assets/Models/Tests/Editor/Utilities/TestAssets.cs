using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Compilation;
using PackageInfo = UnityEditor.PackageManager.PackageInfo;

namespace AngryKoala.Models.Tests
{
    /// <summary>
    /// A temporary folder under Assets that fixtures are copied into, deleted again by Dispose.
    /// </summary>
    internal sealed class TestAssets : IDisposable
    {
        public string Folder { get; }

        /// <summary>
        /// The full path of the fixtures on disk, which Unity does not import.
        /// </summary>
        public static string FixturesFolder => Path.GetFullPath(FindFixturesFolder());

        private const string _assetsFolder = "Assets";
        private const string _folderPrefix = "__ModelsTests_";
        private const string _packagesPrefix = "Packages/";
        private const string _testAssemblyName = "AngryKoala.Models.Tests.Editor";
        private const string _fixturesFolderName = "Fixtures~";
        private const string _modelExtension = ".fbx";
        private const string _textureFolderExtension = ".fbm";

        public TestAssets()
        {
            int number = 1;
            while (Directory.Exists($"{_assetsFolder}/{_folderPrefix}{number}"))
            {
                number++;
            }

            string folderName = _folderPrefix + number;
            AssetDatabase.CreateFolder(_assetsFolder, folderName);
            Folder = $"{_assetsFolder}/{folderName}";
        }

        public static void AssertNoneLeft()
        {
            Assert.That(Directory.GetDirectories(_assetsFolder, _folderPrefix + "*"), Is.Empty,
                "temporary test folders were left in Assets");
        }

        public string Copy(string fixtureName)
        {
            return CopyAll(fixtureName)[0];
        }

        // All files are copied before the one refresh, so that a model is imported with its textures there.
        public IReadOnlyList<string> CopyAll(params string[] fixtureNames)
        {
            string fixturesFolder = FindFixturesFolder();
            var assetPaths = new List<string>(fixtureNames.Length);

            foreach (string fixtureName in fixtureNames)
            {
                File.Copy(Path.Combine(fixturesFolder, fixtureName), $"{Folder}/{fixtureName}");
                assetPaths.Add($"{Folder}/{fixtureName}");

                if (string.Equals(Path.GetExtension(fixtureName), _modelExtension, StringComparison.OrdinalIgnoreCase))
                {
                    CopyTextureFolder(fixturesFolder, Path.ChangeExtension(fixtureName, _textureFolderExtension));
                }
            }

            AssetDatabase.Refresh();
            return assetPaths;
        }

        public void Dispose()
        {
            AssetDatabase.DeleteAsset(Folder);
            AssetDatabase.Refresh();
        }

        private void CopyTextureFolder(string fixturesFolder, string folderName)
        {
            string source = Path.Combine(fixturesFolder, folderName);
            if (!Directory.Exists(source))
            {
                return;
            }

            Directory.CreateDirectory($"{Folder}/{folderName}");
            foreach (string file in Directory.GetFiles(source))
            {
                File.Copy(file, $"{Folder}/{folderName}/{Path.GetFileName(file)}");
            }
        }

        private static string FindFixturesFolder()
        {
            string definitionPath =
                CompilationPipeline.GetAssemblyDefinitionFilePathFromAssemblyName(_testAssemblyName);

            if (definitionPath.StartsWith(_packagesPrefix, StringComparison.Ordinal))
            {
                PackageInfo package = PackageInfo.FindForAssetPath(definitionPath);
                definitionPath = package.resolvedPath + definitionPath.Substring(package.assetPath.Length);
            }

            return Path.Combine(Path.GetDirectoryName(definitionPath), _fixturesFolderName);
        }
    }
}
