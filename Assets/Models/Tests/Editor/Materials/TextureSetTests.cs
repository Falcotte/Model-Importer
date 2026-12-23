using NUnit.Framework;
using UnityEditor;

namespace AngryKoala.Models.Tests
{
    public sealed class TextureSetTests
    {
        private TestAssets _testAssets;
        private ModelSetupReport _report;

        private const int _pictureSize = 4;
        private const byte _pictureValue = 100;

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
        public void Find_Crate_FindsTheTexturesInTheFbmFolder()
        {
            string path = _testAssets.Copy("Crate.fbx");
            string folder = $"{_testAssets.Folder}/Crate.fbm";

            TextureSet textures = TextureSet.Find(path, _report);

            Assert.That(textures.BaseColorPath, Is.EqualTo($"{folder}/crate_basecolor.png"));
            Assert.That(textures.NormalPath, Is.EqualTo($"{folder}/crate_normal.png"));
            Assert.That(textures.MetallicPath, Is.EqualTo($"{folder}/crate_metallic.png"));
            Assert.That(textures.RoughnessPath, Is.EqualTo($"{folder}/crate_roughness.png"));
            Assert.That(textures.MetallicSmoothnessPath, Is.Null);
            Assert.That(_report.Warnings, Is.Empty);
        }

        [Test]
        public void Find_SuffixInOtherCase_IsFound()
        {
            Write("Thing_BaseColor.png", "Thing_NORMAL.png", "Thing_MetallicSmoothness.png");

            TextureSet textures = Find();

            Assert.That(textures.BaseColorPath, Is.EqualTo(PathOf("Thing_BaseColor.png")));
            Assert.That(textures.NormalPath, Is.EqualTo(PathOf("Thing_NORMAL.png")));
            Assert.That(textures.MetallicSmoothnessPath, Is.EqualTo(PathOf("Thing_MetallicSmoothness.png")));
            Assert.That(textures.MetallicPath, Is.Null);
        }

        [Test]
        public void Find_SeveralFolders_TakesEachRoleFromTheFirstThatHasIt()
        {
            Write("Model.fbm/a_basecolor.png", "a_basecolor.png", "a_normal.png", "Textures/a_basecolor.png",
                "Textures/a_normal.png", "Textures/a_metallic.png", "Other/a_roughness.png");

            TextureSet textures = Find();

            Assert.That(textures.BaseColorPath, Is.EqualTo(PathOf("Model.fbm/a_basecolor.png")));
            Assert.That(textures.NormalPath, Is.EqualTo(PathOf("a_normal.png")));
            Assert.That(textures.MetallicPath, Is.EqualTo(PathOf("Textures/a_metallic.png")));
            Assert.That(textures.RoughnessPath, Is.Null);
            Assert.That(_report.Warnings, Is.Empty);
        }

        [Test]
        public void Find_PictureEndingInRm_IsIgnored()
        {
            Write("a_rm.png");

            TextureSet textures = Find();

            Assert.That(textures.BaseColorPath, Is.Null);
            Assert.That(textures.NormalPath, Is.Null);
            Assert.That(textures.MetallicPath, Is.Null);
            Assert.That(textures.RoughnessPath, Is.Null);
            Assert.That(textures.MetallicSmoothnessPath, Is.Null);
        }

        [Test]
        public void Find_TwoCandidates_TakesTheFirstByPathAndWarns()
        {
            Write("b_basecolor.png", "a_basecolor.png");

            TextureSet textures = Find();

            Assert.That(textures.BaseColorPath, Is.EqualTo(PathOf("a_basecolor.png")));
            Assert.That(_report.Warnings, Has.Count.EqualTo(1));
            Assert.That(_report.Warnings[0], Does.Contain("a_basecolor.png").And.Contain("b_basecolor.png"));
        }

        [Test]
        public void Find_PictureAnotherModelPacked_IsIgnored()
        {
            Write("Other_metallic.png", "Other_roughness.png");
            MetallicSmoothnessPacker.Pack(PathOf("Other.fbx"), PathOf("Other_metallic.png"),
                PathOf("Other_roughness.png"), _report);

            TextureSet textures = Find();

            Assert.That(textures.MetallicSmoothnessPath, Is.Null);
        }

        private TextureSet Find()
        {
            return TextureSet.Find(PathOf("Model.fbx"), _report);
        }

        private string PathOf(string relativePath)
        {
            return $"{_testAssets.Folder}/{relativePath}";
        }

        private void Write(params string[] relativePaths)
        {
            foreach (string relativePath in relativePaths)
            {
                TestTextures.Write(PathOf(relativePath), _pictureSize, _pictureValue);
            }

            AssetDatabase.Refresh();
        }
    }
}
