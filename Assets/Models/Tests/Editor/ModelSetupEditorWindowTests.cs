using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace AngryKoala.Models.Tests
{
    public sealed class ModelSetupEditorWindowTests
    {
        private TestAssets _testAssets;
        private ModelSetupEditorWindow _window;
        private bool _wasSceneDirty;

        [SetUp]
        public void SetUp()
        {
            _testAssets = new TestAssets();
            _window = ScriptableObject.CreateInstance<ModelSetupEditorWindow>();
            _wasSceneDirty = SceneManager.GetActiveScene().isDirty;
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_window);
            _testAssets.Dispose();
            TestAssets.AssertNoneLeft();
            Assert.That(SceneManager.GetActiveScene().isDirty, Is.EqualTo(_wasSceneDirty));
        }

        [Test]
        public void BuildOptions_NewWindow_IsALitPropAtTheFilesSize()
        {
            Assert.That(_window.BuildOptions().ToText(), Is.EqualTo("kind=prop;look=lit"));
        }

        [Test]
        public void BuildOptions_KindLookAndSize_FollowTheFields()
        {
            _window.Kind = ModelKind.Character;
            _window.Look = ModelLook.Cel;
            _window.SetsSize = true;
            _window.Size = 1.8f;
            _window.SizeAxis = SizeAxis.Largest;

            Assert.That(_window.BuildOptions().ToText(),
                Is.EqualTo("kind=character;look=cel;size=1.8;sizeAxis=largest"));

            _window.SetsSize = false;

            Assert.That(_window.BuildOptions().ToText(), Is.EqualTo("kind=character;look=cel"));
        }

        [TestCase(ModelPivot.Keep, "kind=prop;look=lit")]
        [TestCase(ModelPivot.Bottom, "kind=prop;look=lit;pivot=bottom")]
        [TestCase(ModelPivot.Centre, "kind=prop;look=lit;pivot=centre")]
        [TestCase(ModelPivot.Top, "kind=prop;look=lit;pivot=top")]
        [TestCase(ModelPivot.Custom, "kind=prop;look=lit;pivot=1,2,3")]
        public void BuildOptions_Pivot_TakesThePointOnlyWhenCustom(ModelPivot pivot, string expected)
        {
            _window.Pivot = pivot;
            _window.PivotPoint = new Vector3(1f, 2f, 3f);

            Assert.That(_window.BuildOptions().ToText(), Is.EqualTo(expected));
        }

        [Test]
        public void BuildOptions_OutlineWidth_CountsOnlyForCel()
        {
            _window.OutlineWidth = 0.02f;

            Assert.That(_window.BuildOptions().OutlineWidth, Is.EqualTo(ModelSetupOptions.DefaultOutlineWidth));
            Assert.That(_window.BuildOptions().TryValidate(out string error), Is.True, error);

            _window.Look = ModelLook.Cel;

            Assert.That(_window.BuildOptions().OutlineWidth, Is.EqualTo(0.02f));
        }

        [Test]
        public void BuildOptions_BaseColourAndPrefab_AreTheirAssetPaths()
        {
            _testAssets.Copy("Crate.fbx");
            string texturePath = $"{_testAssets.Folder}/Crate.fbm/crate_basecolor.png";
            string prefabPath = $"{_testAssets.Folder}/Stand.prefab";
            ModelSetup.CreatePlaceholder(prefabPath, Vector3.one);
            _window.BaseColor = AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath);
            _window.Prefab = Load(prefabPath);

            ModelSetupOptions options = _window.BuildOptions();

            Assert.That(options.BaseColorPath, Is.EqualTo(texturePath));
            Assert.That(options.PrefabPath, Is.EqualTo(prefabPath));
        }

        [Test]
        public void Model_WithASetupPart_FillsTheFieldsFromIt()
        {
            string path = _testAssets.Copy("Crate.fbx");
            string texturePath = $"{_testAssets.Folder}/Crate.fbm/crate_basecolor.png";
            string optionsText = "kind=prop;look=cel;size=2;sizeAxis=width;pivot=1,2,3;outlineWidth=0.02;" +
                                 $"baseColor={texturePath}";
            SetUserData(path, ImporterUserData.Set(string.Empty, ModelSetup.OptionsUserDataKey, optionsText));

            _window.Model = Load(path);

            Assert.That(_window.BuildOptions().ToText(), Is.EqualTo(optionsText));
        }

        [Test]
        public void Model_Changed_DropsThePrefabAndBaseColourOfTheOtherOne()
        {
            string cratePath = _testAssets.Copy("Crate.fbx");
            string figurePath = _testAssets.Copy("Figure.fbx");
            _window.Model = Load(cratePath);
            _window.Kind = ModelKind.Character;
            _window.Prefab = Load(cratePath);
            _window.BaseColor =
                AssetDatabase.LoadAssetAtPath<Texture2D>($"{_testAssets.Folder}/Crate.fbm/crate_basecolor.png");

            _window.Model = Load(figurePath);

            Assert.That(_window.Prefab, Is.Null);
            Assert.That(_window.BaseColor, Is.Null);
            Assert.That(_window.Kind, Is.EqualTo(ModelKind.Character));
        }

        [Test]
        public void Model_StoredPathsThatAreGone_ShowsWhatWillBeDoneInstead()
        {
            string path = _testAssets.Copy("Crate.fbx");
            string texturePath = $"{_testAssets.Folder}/Gone.png";
            string prefabPath = $"{_testAssets.Folder}/Gone.prefab";
            SetUserData(path, ImporterUserData.Set(string.Empty, ModelSetup.OptionsUserDataKey,
                $"kind=prop;look=lit;baseColor={texturePath};prefab={prefabPath}"));

            _window.Model = Load(path);

            Assert.That(_window.MissingPathNotice, Does.Contain($"'{texturePath}'").And.Contain("found by name"));
            Assert.That(_window.MissingPathNotice, Does.Contain($"'{prefabPath}'").And.Contain("beside the model"));

            _window.Prefab = Load(path);

            Assert.That(_window.MissingPathNotice, Does.Not.Contain("Gone.prefab").And.Contain("Gone.png"));

            _window.Model = null;

            Assert.That(_window.MissingPathNotice, Is.Empty);
        }

        [Test]
        public void RunModelSetup_AfterAMissingPath_DropsTheNotice()
        {
            string path = _testAssets.Copy("Crate.fbx");
            SetUserData(path, ImporterUserData.Set(string.Empty, ModelSetup.OptionsUserDataKey,
                $"kind=prop;look=lit;prefab={_testAssets.Folder}/Gone.prefab"));
            _window.Model = Load(path);
            Assert.That(_window.MissingPathNotice, Is.Not.Empty);

            ModelSetupReport report = _window.RunModelSetup();

            Assert.That(report.Succeeded, Is.True, report.Failure);
            Assert.That(_window.MissingPathNotice, Is.Empty);
        }

        [Test]
        public void ClipModel_WithAClipsPart_FillsTheClipOptionsUnlessTextWasTyped()
        {
            IReadOnlyList<string> paths = _testAssets.CopyAll("FigureClips.fbx", "Figure.fbx", "Crate.fbx");
            SetUserData(paths[0], ImporterUserData.Set(string.Empty, ClipSetup.OptionsUserDataKey, "walk=loop"));
            SetUserData(paths[1], ImporterUserData.Set(string.Empty, ClipSetup.OptionsUserDataKey, "idle=loop"));

            _window.ClipModel = Load(paths[0]);

            Assert.That(_window.ClipOptionsText, Is.EqualTo("walk=loop"));

            _window.ClipModel = Load(paths[1]);

            Assert.That(_window.ClipOptionsText, Is.EqualTo("idle=loop"));

            _window.ClipModel = Load(paths[2]);

            Assert.That(_window.ClipOptionsText, Is.Empty);

            _window.ClipOptionsText = "walk=inPlace";
            _window.ClipModel = Load(paths[0]);

            Assert.That(_window.ClipOptionsText, Is.EqualTo("walk=inPlace"));

            _window.ClipModel = Load(paths[2]);

            Assert.That(_window.ClipOptionsText, Is.EqualTo("walk=inPlace"));

            _window.ClipOptionsText = string.Empty;
            _window.ClipModel = Load(paths[1]);

            Assert.That(_window.ClipOptionsText, Is.EqualTo("idle=loop"));
        }

        [Test]
        public void ClipModel_ChosenAfterTheClipsWereSetUp_ReplacesTheTypedText()
        {
            IReadOnlyList<string> paths = _testAssets.CopyAll("FigureClips.fbx", "Figure.fbx");
            SetUserData(paths[1], ImporterUserData.Set(string.Empty, ClipSetup.OptionsUserDataKey, "idle=loop"));
            _window.ClipModel = Load(paths[0]);
            _window.ClipOptionsText = "walk=inPlace";

            ModelSetupReport report = _window.RunClipSetup();
            _window.ClipModel = Load(paths[1]);

            Assert.That(report.Succeeded, Is.True, report.Failure);
            Assert.That(_window.ClipOptionsText, Is.EqualTo("idle=loop"));
        }

        // The stored text is written in another order than the typed one.
        [Test]
        public void ClipModel_ChosenAfterARunWithValues_ReplacesTheTypedText()
        {
            IReadOnlyList<string> paths = _testAssets.CopyAll("FigureClips.fbx", "Figure.fbx");
            SetUserData(paths[1], ImporterUserData.Set(string.Empty, ClipSetup.OptionsUserDataKey, "idle=loop"));
            var importer = (ModelImporter)AssetImporter.GetAtPath(paths[0]);
            float from = importer.defaultClipAnimations.Single(take => take.name == "walk").firstFrame + 5f;
            _window.ClipModel = Load(paths[0]);
            _window.ClipOptionsText = FormattableString.Invariant($"walk=speed:1.50,from:{from},loop");

            ModelSetupReport report = _window.RunClipSetup();
            _window.ClipModel = Load(paths[1]);

            Assert.That(report.Succeeded, Is.True, report.Failure);
            Assert.That(_window.ClipOptionsText, Is.EqualTo("idle=loop"));
        }

        [Test]
        public void ClipModel_ChosenAfterARunThatCouldNotStoreItsText_KeepsTheTypedText()
        {
            IReadOnlyList<string> paths = _testAssets.CopyAll("FigureClips.fbx", "Figure.fbx");
            SetUserData(paths[1], ImporterUserData.Set(string.Empty, ClipSetup.OptionsUserDataKey, "idle=loop"));
            _window.ClipModel = Load(paths[0]);
            _window.ClipOptionsText = "walk[1]=loop";

            ModelSetupReport report = _window.RunClipSetup();
            _window.ClipModel = Load(paths[1]);

            Assert.That(report.Succeeded, Is.True, report.Failure);
            Assert.That(report.Warnings, Has.Some.Contain("not stored with the clips file"));
            Assert.That(_window.ClipOptionsText, Is.EqualTo("walk[1]=loop"));
        }

        [Test]
        public void MissingPathNotice_FilesDeletedAndBroughtBack_FollowsThem()
        {
            string path = _testAssets.Copy("Crate.fbx");
            string texturePath = $"{_testAssets.Folder}/Flat.png";
            string prefabPath = $"{_testAssets.Folder}/Stand.prefab";
            TestTextures.Write(texturePath, 4, 100);
            AssetDatabase.Refresh();
            ModelSetup.CreatePlaceholder(prefabPath, Vector3.one);
            SetUserData(path, ImporterUserData.Set(string.Empty, ModelSetup.OptionsUserDataKey,
                $"kind=prop;look=lit;baseColor={texturePath};prefab={prefabPath}"));
            _window.Model = Load(path);
            Assert.That(_window.MissingPathNotice, Is.Empty);

            AssetDatabase.DeleteAsset(texturePath);
            AssetDatabase.DeleteAsset(prefabPath);

            Assert.That(_window.MissingPathNotice, Does.Contain($"'{texturePath}'").And.Contain($"'{prefabPath}'"));

            TestTextures.Write(texturePath, 4, 100);
            AssetDatabase.Refresh();
            ModelSetup.CreatePlaceholder(prefabPath, Vector3.one);

            Assert.That(_window.MissingPathNotice, Is.Empty);
        }

        [Test]
        public void RunModelSetup_Prop_SetsItUp()
        {
            _window.Model = Load(_testAssets.Copy("Crate.fbx"));

            ModelSetupReport report = _window.RunModelSetup();

            Assert.That(report.Succeeded, Is.True, report.Failure);
            Assert.That(GetLastLine(), Does.StartWith("RESULT: DONE "));
            Assert.That(Load($"{_testAssets.Folder}/Crate.prefab"), Is.Not.Null);
        }

        [Test]
        public void RunClipSetup_AfterTheModel_GivesItsPrefabTheController()
        {
            IReadOnlyList<string> paths = _testAssets.CopyAll("Figure.fbx", "FigureClips.fbx");
            _window.Model = Load(paths[0]);
            _window.Kind = ModelKind.Character;
            _window.RunModelSetup();
            _window.ClipModel = Load(paths[1]);
            _window.ClipOptionsText = "idle=loop|walk=loop";

            ModelSetupReport report = _window.RunClipSetup();

            Assert.That(report.Succeeded, Is.True, report.Failure);
            Assert.That(GetLastLine(), Does.StartWith("RESULT: DONE "));
            var animator = Load($"{_testAssets.Folder}/Figure.prefab").GetComponentInChildren<Animator>();
            Assert.That(animator.runtimeAnimatorController, Is.Not.Null);
        }

        [Test]
        public void RunClipSetup_BadClipOptions_GivesAFailedReport()
        {
            _window.ClipModel = Load(_testAssets.Copy("FigureClips.fbx"));
            _window.ClipOptionsText = "walk=fast";

            _window.RunClipSetup();

            Assert.That(GetLastLine(), Does.StartWith("RESULT: FAILED clip options: "));
        }

        [Test]
        public void RunPlaceholder_Path_CreatesIt()
        {
            _window.PlaceholderPath = $"{_testAssets.Folder}/Stand.prefab";
            _window.PlaceholderSize = new Vector3(1f, 2f, 3f);

            ModelSetupReport report = _window.RunPlaceholder();

            Assert.That(report.Succeeded, Is.True, report.Failure);
            Assert.That(GetLastLine(), Does.StartWith("RESULT: DONE "));
            Assert.That(Load(_window.PlaceholderPath), Is.Not.Null);
        }

        [Test]
        public void Run_WithoutInputs_GivesFailedReports()
        {
            _window.PlaceholderPath = " ";

            Assert.That(_window.RunModelSetup().Failure, Does.Contain("Choose a model"));
            Assert.That(_window.RunClipSetup().Failure, Does.Contain("Choose a clips model"));
            Assert.That(_window.RunPlaceholder().Failure, Does.Contain("path"));
            Assert.That(GetLastLine(), Does.StartWith("RESULT: FAILED "));
        }

        [Test]
        public void RunModelSetup_SizeOfZero_FailsAndKeepsTheModel()
        {
            string path = _testAssets.Copy("Crate.fbx");
            _window.Model = Load(path);
            _window.SetsSize = true;
            _window.Size = 0f;

            ModelSetupReport report = _window.RunModelSetup();

            Assert.That(report.Failure, Does.Contain("above 0"));
            Assert.That(Load($"{_testAssets.Folder}/Crate.prefab"), Is.Null);
        }

        private string GetLastLine()
        {
            return _window.ReportText.Split('\n').Last();
        }

        private static void SetUserData(string path, string userData)
        {
            AssetImporter importer = AssetImporter.GetAtPath(path);
            importer.userData = userData;
            EditorUtility.SetDirty(importer);
            importer.SaveAndReimport();
        }

        private static GameObject Load(string path)
        {
            return AssetDatabase.LoadAssetAtPath<GameObject>(path);
        }
    }
}
