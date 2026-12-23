using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace AngryKoala.Models.Tests
{
    public sealed class MetallicSmoothnessPackerTests
    {
        private TestAssets _testAssets;
        private ModelSetupReport _report;

        [SetUp]
        public void SetUp()
        {
            _testAssets = new TestAssets();
            _report = new ModelSetupReport();
        }

        [TearDown]
        public void TearDown()
        {
            _testAssets.Dispose();
            TestAssets.AssertNoneLeft();
        }

        [Test]
        public void Pack_Crate_PutsMetallicInRedAndSmoothnessInAlpha()
        {
            string path = _testAssets.Copy("Crate.fbx");
            string folder = $"{_testAssets.Folder}/Crate.fbm";

            string packedPath = MetallicSmoothnessPacker.Pack(path, $"{folder}/crate_metallic.png",
                $"{folder}/crate_roughness.png", _report);

            Assert.That(packedPath, Is.EqualTo($"{_testAssets.Folder}/Crate_MetallicSmoothness.png"));
            Color32 pixel = TestTextures.ReadFirstPixel(packedPath);
            Assert.That(pixel.r, Is.EqualTo(51).Within(1));
            Assert.That(pixel.a, Is.EqualTo(51).Within(1));
            var importer = (TextureImporter)AssetImporter.GetAtPath(packedPath);
            Assert.That(importer.sRGBTexture, Is.False);
            Assert.That(importer.alphaIsTransparency, Is.False);
            Assert.That(MetallicSmoothnessPacker.IsPacked(packedPath), Is.True);
            Assert.That(_report.Warnings, Is.Empty);
        }

        [Test]
        public void Pack_SizesDiffer_WarnsAndWritesNothing()
        {
            string metallicPath = $"{_testAssets.Folder}/a_metallic.png";
            string roughnessPath = $"{_testAssets.Folder}/a_roughness.png";
            TestTextures.Write(metallicPath, 4, 10);
            TestTextures.Write(roughnessPath, 8, 10);
            AssetDatabase.Refresh();
            string modelPath = $"{_testAssets.Folder}/a.fbx";

            string packedPath = MetallicSmoothnessPacker.Pack(modelPath, metallicPath, roughnessPath, _report);

            Assert.That(packedPath, Is.Null);
            Assert.That(File.Exists(MetallicSmoothnessPacker.GetPath(modelPath)), Is.False);
            Assert.That(_report.Warnings, Has.Count.EqualTo(1));
            Assert.That(_report.Warnings[0], Does.Contain("sizes differ"));
        }
    }
}
