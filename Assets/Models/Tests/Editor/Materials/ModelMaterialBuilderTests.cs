using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace AngryKoala.Models.Tests
{
    public sealed class ModelMaterialBuilderTests
    {
        private TestAssets _testAssets;

        private const float _valueTolerance = 0.0001f;
        private const string _shadeColorProperty = "_ShadeColor";

        private const string _packageTexturePath =
            "Packages/com.unity.render-pipelines.universal/Textures/BlueNoise64/L/LDR_LLL1_0.png";

        [SetUp]
        public void SetUp()
        {
            _testAssets = new TestAssets();
        }

        [TearDown]
        public void TearDown()
        {
            _testAssets.Dispose();
            TestAssets.AssertNoneLeft();
        }

        [Test]
        public void Build_Lit_MakesAUrpLitMaterialWithEveryMap()
        {
            string path = _testAssets.Copy("Crate.fbx");
            var report = new ModelSetupReport();

            Material material = ModelMaterialBuilder.Build(path, CreateOptions(ModelLook.Lit), report);

            string folder = $"{_testAssets.Folder}/Crate.fbm";
            string packedPath = $"{_testAssets.Folder}/Crate_MetallicSmoothness.png";
            Assert.That(report.Succeeded, Is.True, report.Failure);
            Assert.That(report.Warnings, Is.Empty);
            Assert.That(report.MaterialPath, Is.EqualTo($"{_testAssets.Folder}/Crate.mat"));
            Assert.That(AssetDatabase.GetAssetPath(material), Is.EqualTo(report.MaterialPath));
            Assert.That(material.shader.name, Is.EqualTo(ModelShaders.LitName));
            AssertTexture(material, ModelShaders.BaseMapId, $"{folder}/crate_basecolor.png");
            AssertTexture(material, ModelShaders.BumpMapId, $"{folder}/crate_normal.png");
            AssertTexture(material, ModelShaders.MetallicGlossMapId, packedPath);
            Assert.That(((TextureImporter)AssetImporter.GetAtPath($"{folder}/crate_normal.png")).textureType,
                Is.EqualTo(TextureImporterType.NormalMap));
            Assert.That(((TextureImporter)AssetImporter.GetAtPath(packedPath)).sRGBTexture, Is.False);
            Assert.That(material.IsKeywordEnabled(ModelShaders.NormalMapKeyword), Is.True);
            Assert.That(material.IsKeywordEnabled(ModelShaders.MetallicGlossMapKeyword), Is.True);
            Assert.That(material.GetFloat(ModelShaders.MetallicId), Is.EqualTo(1f));
            Assert.That(material.GetFloat(ModelShaders.SmoothnessId), Is.EqualTo(1f));
        }

        [Test]
        public void Build_Cel_MakesAToonMaterialWithTheWidthInCentimetres()
        {
            string path = _testAssets.Copy("Figure.fbx");
            ModelSetupOptions options = CreateOptions(ModelLook.Cel);
            options.OutlineWidth = 0.012f;

            Material material = ModelMaterialBuilder.Build(path, options, new ModelSetupReport());

            Assert.That(material.shader.name, Is.EqualTo(ModelShaders.ToonOutlineName));
            AssertTexture(material, ModelShaders.BaseMapId, $"{_testAssets.Folder}/Figure.fbm/figure_basecolor.png");
            Assert.That(material.GetFloat(ModelShaders.OutlineWidthId), Is.EqualTo(1.2f).Within(_valueTolerance));
        }

        [Test]
        public void Build_Twice_KeepsTheAssetAndTheValuesItDoesNotOwn()
        {
            string path = _testAssets.Copy("Figure.fbx");
            ModelSetupOptions options = CreateOptions(ModelLook.Cel);
            Material first = ModelMaterialBuilder.Build(path, options, new ModelSetupReport());
            string guid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(first));
            first.SetColor(_shadeColorProperty, Color.red);
            EditorUtility.SetDirty(first);
            AssetDatabase.SaveAssetIfDirty(first);

            Material second = ModelMaterialBuilder.Build(path, options, new ModelSetupReport());

            Assert.That(second, Is.EqualTo(first));
            Assert.That(AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(second)), Is.EqualTo(guid));
            Assert.That(second.GetColor(_shadeColorProperty), Is.EqualTo(Color.red));
        }

        [Test]
        public void Build_OtherLook_ChangesTheShaderOfTheSameAsset()
        {
            string path = _testAssets.Copy("Crate.fbx");
            Material cel = ModelMaterialBuilder.Build(path, CreateOptions(ModelLook.Cel), new ModelSetupReport());
            string guid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(cel));

            Material lit = ModelMaterialBuilder.Build(path, CreateOptions(ModelLook.Lit), new ModelSetupReport());

            Assert.That(lit.shader.name, Is.EqualTo(ModelShaders.LitName));
            Assert.That(AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(lit)), Is.EqualTo(guid));
        }

        [Test]
        public void Build_BaseColorGiven_UsesItInsteadOfTheFoundOne()
        {
            string path = _testAssets.Copy("Crate.fbx");
            string flatPath = $"{_testAssets.Folder}/flat.png";
            TestTextures.Write(flatPath, 4, 200);
            AssetDatabase.Refresh();
            ModelSetupOptions options = CreateOptions(ModelLook.Cel);
            options.BaseColorPath = flatPath;

            Material material = ModelMaterialBuilder.Build(path, options, new ModelSetupReport());

            AssertTexture(material, ModelShaders.BaseMapId, flatPath);
        }

        [TestCase("Assets/no_such_picture.png")]
        [TestCase("Assets/Models/package.json")]
        [TestCase(_packageTexturePath)]
        public void Build_BaseColorWithoutAProjectTexture_Fails(string baseColorPath)
        {
            string path = _testAssets.Copy("Crate.fbx");
            ModelSetupOptions options = CreateOptions(ModelLook.Lit);
            options.BaseColorPath = baseColorPath;
            if (baseColorPath == _packageTexturePath)
            {
                // The case is only of use while there is a texture there, so that being outside Assets is what fails.
                Assert.That(AssetDatabase.LoadAssetAtPath<Texture2D>(baseColorPath), Is.Not.Null);
            }
            var report = new ModelSetupReport();

            Material material = ModelMaterialBuilder.Build(path, options, report);

            Assert.That(material, Is.Null);
            Assert.That(report.Failure, Does.Contain(baseColorPath));
            Assert.That(AssetDatabase.LoadAssetAtPath<Material>($"{_testAssets.Folder}/Crate.mat"), Is.Null);
        }

        [TestCase(ModelLook.Lit)]
        [TestCase(ModelLook.Cel)]
        public void Build_ModelWithoutTextures_MakesAMaterialAndWarns(ModelLook look)
        {
            string path = _testAssets.Copy("TwoParts.fbx");
            var report = new ModelSetupReport();

            Material material = ModelMaterialBuilder.Build(path, CreateOptions(look), report);

            Assert.That(material, Is.Not.Null);
            Assert.That(report.Succeeded, Is.True, report.Failure);
            Assert.That(material.GetTexture(ModelShaders.BaseMapId), Is.Null);
            Assert.That(report.Warnings, Has.Count.EqualTo(1));
            Assert.That(report.Warnings[0], Does.Contain("no base colour"));
        }

        [Test]
        public void Build_AgainWithOtherRoughness_PacksAnew()
        {
            string path = _testAssets.Copy("Crate.fbx");
            string packedPath = $"{_testAssets.Folder}/Crate_MetallicSmoothness.png";
            ModelMaterialBuilder.Build(path, CreateOptions(ModelLook.Lit), new ModelSetupReport());
            TestTextures.Write($"{_testAssets.Folder}/Crate.fbm/crate_roughness.png", 64, 100);
            AssetDatabase.Refresh();
            var report = new ModelSetupReport();

            Material material = ModelMaterialBuilder.Build(path, CreateOptions(ModelLook.Lit), report);

            Assert.That(report.Warnings, Is.Empty);
            AssertTexture(material, ModelShaders.MetallicGlossMapId, packedPath);
            Assert.That(TestTextures.ReadFirstPixel(packedPath).a, Is.EqualTo(155).Within(1));
        }

        [Test]
        public void Build_AgainWithoutTheSources_KeepsThePackedPicture()
        {
            string path = _testAssets.Copy("Crate.fbx");
            string packedPath = $"{_testAssets.Folder}/Crate_MetallicSmoothness.png";
            ModelMaterialBuilder.Build(path, CreateOptions(ModelLook.Lit), new ModelSetupReport());
            AssetDatabase.DeleteAsset($"{_testAssets.Folder}/Crate.fbm/crate_roughness.png");

            Material material = ModelMaterialBuilder.Build(path, CreateOptions(ModelLook.Lit), new ModelSetupReport());

            AssertTexture(material, ModelShaders.MetallicGlossMapId, packedPath);
        }

        [TestCase("Crate.fbm/own_MetallicSmoothness.png")]
        [TestCase("Crate_MetallicSmoothness.png")]
        public void Build_DeliveredPackedPicture_IsUsedAsItIs(string relativePath)
        {
            string path = _testAssets.Copy("Crate.fbx");
            string deliveredPath = $"{_testAssets.Folder}/{relativePath}";
            TestTextures.Write(deliveredPath, 4, 77);
            AssetDatabase.Refresh();

            Material material = ModelMaterialBuilder.Build(path, CreateOptions(ModelLook.Lit), new ModelSetupReport());

            AssertTexture(material, ModelShaders.MetallicGlossMapId, deliveredPath);
            Assert.That(TestTextures.ReadFirstPixel(deliveredPath).r, Is.EqualTo(77));
            Assert.That(((TextureImporter)AssetImporter.GetAtPath(deliveredPath)).sRGBTexture, Is.False);
        }

        [Test]
        public void Build_AgainWithoutAnyMaps_ClearsThem()
        {
            string path = _testAssets.Copy("Crate.fbx");
            ModelMaterialBuilder.Build(path, CreateOptions(ModelLook.Lit), new ModelSetupReport());
            AssetDatabase.DeleteAsset($"{_testAssets.Folder}/Crate.fbm");
            AssetDatabase.DeleteAsset($"{_testAssets.Folder}/Crate_MetallicSmoothness.png");

            Material material = ModelMaterialBuilder.Build(path, CreateOptions(ModelLook.Lit), new ModelSetupReport());

            Assert.That(material.GetTexture(ModelShaders.BaseMapId), Is.Null);
            Assert.That(material.GetTexture(ModelShaders.BumpMapId), Is.Null);
            Assert.That(material.GetTexture(ModelShaders.MetallicGlossMapId), Is.Null);
            Assert.That(material.IsKeywordEnabled(ModelShaders.NormalMapKeyword), Is.False);
            Assert.That(material.IsKeywordEnabled(ModelShaders.MetallicGlossMapKeyword), Is.False);
            Assert.That(material.GetFloat(ModelShaders.MetallicId), Is.EqualTo(0f));
        }

        private static ModelSetupOptions CreateOptions(ModelLook look)
        {
            return new ModelSetupOptions { Kind = ModelKind.Prop, Look = look };
        }

        private static void AssertTexture(Material material, int propertyId, string path)
        {
            Assert.That(AssetDatabase.GetAssetPath(material.GetTexture(propertyId)), Is.EqualTo(path));
        }
    }
}
