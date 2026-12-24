using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace AngryKoala.Models.Tests
{
    public sealed class AvatarSetupTests
    {
        private TestAssets _testAssets;

        // The human bones Unity needs for a Humanoid avatar.
        private const int _requiredHumanBoneCount = 15;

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
        public void Describe_Character_ReportsAValidHumanAvatar()
        {
            string path = _testAssets.Copy("Figure.fbx");
            SetUpModel(path, ModelKind.Character);
            var report = new ModelSetupReport();

            AvatarSetup.Describe(path, report);

            Assert.That(report.HasAvatar, Is.True);
            Assert.That(report.IsAvatarValid, Is.True);
            Assert.That(report.IsAvatarHuman, Is.True);
            Assert.That(report.HumanBoneCount, Is.GreaterThanOrEqualTo(_requiredHumanBoneCount));
            Assert.That(report.Lines, Has.Count.EqualTo(1));
            Assert.That(report.Lines[0], Does.StartWith("avatar: ").And.Contain("human True"));
        }

        [Test]
        public void Describe_CharacterInALaterSession_StillCountsItsHumanBones()
        {
            string path = _testAssets.Copy("Figure.fbx");
            SetUpModel(path, ModelKind.Character);
            TestCharacter.ForgetBoneMapping(path);
            var report = new ModelSetupReport();

            AvatarSetup.Describe(path, report);

            Assert.That(report.HumanBoneCount, Is.GreaterThanOrEqualTo(_requiredHumanBoneCount));
        }

        [Test]
        public void Describe_Prop_ReportsNone()
        {
            string path = _testAssets.Copy("Crate.fbx");
            SetUpModel(path, ModelKind.Prop);
            var report = new ModelSetupReport();

            AvatarSetup.Describe(path, report);

            Assert.That(AvatarSetup.LoadAvatar(path), Is.Null);
            Assert.That(report.HasAvatar, Is.False);
            Assert.That(report.HumanBoneCount, Is.Zero);
            Assert.That(report.Lines, Is.EqualTo(new[] { "avatar: none" }));
        }

        private static void SetUpModel(string path, ModelKind kind)
        {
            var importer = (ModelImporter)AssetImporter.GetAtPath(path);
            var options = new ModelSetupOptions { Kind = kind, Look = ModelLook.Lit };
            ModelImportSettings.Apply(importer, options,
                ModelMeasurement.Measure(AssetDatabase.LoadAssetAtPath<GameObject>(path)), new ModelSetupReport());
            importer.SaveAndReimport();
        }
    }
}
