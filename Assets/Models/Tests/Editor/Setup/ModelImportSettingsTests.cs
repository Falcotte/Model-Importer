using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace AngryKoala.Models.Tests
{
    public sealed class ModelImportSettingsTests
    {
        private TestAssets _testAssets;

        private const float _sizeTolerance = 0.001f;
        private const float _scaleTolerance = 0.0001f;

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
        public void Apply_Prop_ImportsNoAnimationMaterialsCamerasOrLights()
        {
            string path = _testAssets.Copy("Crate.fbx");

            ModelImporter importer = SetUpModel(path, CreateOptions(ModelKind.Prop));

            Assert.That(importer.animationType, Is.EqualTo(ModelImporterAnimationType.None));
            Assert.That(importer.importAnimation, Is.False);
            Assert.That(importer.materialImportMode, Is.EqualTo(ModelImporterMaterialImportMode.None));
            Assert.That(importer.importCameras, Is.False);
            Assert.That(importer.importLights, Is.False);
            Assert.That(importer.importVisibility, Is.False);
            Assert.That(importer.globalScale, Is.EqualTo(1f));
        }

        [Test]
        public void Apply_Character_AsksForAHumanAvatarAndLeavesAnimationImportAlone()
        {
            string path = _testAssets.Copy("Figure.fbx");
            bool importedAnimation = ((ModelImporter)AssetImporter.GetAtPath(path)).importAnimation;

            ModelImporter importer = SetUpModel(path, CreateOptions(ModelKind.Character));

            Assert.That(importer.animationType, Is.EqualTo(ModelImporterAnimationType.Human));
            Assert.That(importer.avatarSetup, Is.EqualTo(ModelImporterAvatarSetup.CreateFromThisModel));
            Assert.That(importer.importAnimation, Is.EqualTo(importedAnimation));
            Assert.That(importer.materialImportMode, Is.EqualTo(ModelImporterMaterialImportMode.None));
        }

        [Test]
        public void Apply_Size_ScalesTheCharacterToThatHeight()
        {
            string path = _testAssets.Copy("Figure.fbx");
            ModelSetupOptions options = CreateOptions(ModelKind.Character);
            options.Size = 1.2f;

            ModelImporter importer = SetUpModel(path, options);

            Assert.That(importer.globalScale, Is.EqualTo(1.2f).Within(_scaleTolerance));
            Assert.That(Measure(path).Bounds.size.y, Is.EqualTo(1.2f).Within(_sizeTolerance));
        }

        [TestCase(SizeAxis.Width, 0.8f)]
        [TestCase(SizeAxis.Height, 0.6f)]
        [TestCase(SizeAxis.Depth, 1.06f)]
        [TestCase(SizeAxis.Largest, 1.06f)]
        public void Apply_SizeAlongAnAxis_ScalesByThatMeasure(SizeAxis sizeAxis, float measure)
        {
            string path = _testAssets.Copy("Crate.fbx");
            ModelSetupOptions options = CreateOptions(ModelKind.Prop);
            options.Size = 2f;
            options.SizeAxis = sizeAxis;

            ModelImporter importer = SetUpModel(path, options);

            Assert.That(importer.globalScale, Is.EqualTo(2f / measure).Within(_scaleTolerance));
        }

        [Test]
        public void Apply_SameOptionsAgain_LeavesTheScale()
        {
            string path = _testAssets.Copy("Crate.fbx");
            ModelSetupOptions options = CreateOptions(ModelKind.Prop);
            options.Size = 1.7f;
            float first = SetUpModel(path, options).globalScale;

            float second = SetUpModel(path, options).globalScale;

            Assert.That(second, Is.EqualTo(first));
        }

        [Test]
        public void Apply_CharacterResized_KeepsAHumanAvatar()
        {
            string path = _testAssets.Copy("Figure.fbx");
            ModelSetupOptions options = CreateOptions(ModelKind.Character);
            options.Size = 1.2f;
            SetUpModel(path, options);
            options.Size = 2.4f;

            SetUpModel(path, options);

            Avatar avatar = AvatarSetup.LoadAvatar(path);
            Assert.That(avatar.isValid, Is.True);
            Assert.That(avatar.isHuman, Is.True);
            Assert.That(Measure(path).Bounds.size.y, Is.EqualTo(2.4f).Within(_sizeTolerance));
        }

        [Test]
        public void Apply_ModelThatMeasuresNothing_FailsAndChangesNothing()
        {
            string path = _testAssets.Copy("Crate.fbx");
            var importer = (ModelImporter)AssetImporter.GetAtPath(path);
            ModelImporterAnimationType animationType = importer.animationType;
            ModelSetupOptions options = CreateOptions(ModelKind.Prop);
            options.Size = 1f;
            var report = new ModelSetupReport();

            bool isApplied = ModelImportSettings.Apply(importer, options, default, report);

            Assert.That(isApplied, Is.False);
            Assert.That(report.Failure, Does.Contain("measures 0"));
            Assert.That(importer.animationType, Is.EqualTo(animationType));
            Assert.That(importer.globalScale, Is.EqualTo(1f));
        }

        private static ModelSetupOptions CreateOptions(ModelKind kind)
        {
            return new ModelSetupOptions { Kind = kind, Look = ModelLook.Lit };
        }

        private static ModelMeasurement.Result Measure(string path)
        {
            return ModelMeasurement.Measure(AssetDatabase.LoadAssetAtPath<GameObject>(path));
        }

        private static ModelImporter SetUpModel(string path, ModelSetupOptions options)
        {
            var importer = (ModelImporter)AssetImporter.GetAtPath(path);
            var report = new ModelSetupReport();
            Assert.That(ModelImportSettings.Apply(importer, options, Measure(path), report), Is.True,
                report.Failure);
            importer.SaveAndReimport();
            return (ModelImporter)AssetImporter.GetAtPath(path);
        }
    }
}
