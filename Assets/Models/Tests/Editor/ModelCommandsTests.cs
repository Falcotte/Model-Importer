using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace AngryKoala.Models.Tests
{
    public sealed class ModelCommandsTests
    {
        private TestAssets _testAssets;
        private string _reportFolder;
        private bool _wasSceneDirty;

        private const string _typeName = "AngryKoala.Models.ModelCommands";
        private const string _done = "RESULT: DONE ";
        private const string _failed = "RESULT: FAILED ";

        [SetUp]
        public void SetUp()
        {
            _testAssets = new TestAssets();
            _reportFolder = Path.Combine(Path.GetTempPath(), $"ModelCommandsTests_{Guid.NewGuid():N}");
            _wasSceneDirty = SceneManager.GetActiveScene().isDirty;
        }

        [TearDown]
        public void TearDown()
        {
            _testAssets.Dispose();
            if (Directory.Exists(_reportFolder))
            {
                Directory.Delete(_reportFolder, true);
            }

            TestAssets.AssertNoneLeft();
            Assert.That(SceneManager.GetActiveScene().isDirty, Is.EqualTo(_wasSceneDirty));
        }

        [Test]
        public void SetUpModel_GoodText_EndsInDone()
        {
            string path = _testAssets.Copy("Crate.fbx");

            string text = ModelCommands.SetUpModel(path, "kind=prop;look=lit", null);

            Assert.That(GetLastLine(text), Does.StartWith(_done + "Crate set up as prop"));
        }

        [Test]
        public void SetUpClips_GoodText_EndsInDone()
        {
            IReadOnlyList<string> paths = _testAssets.CopyAll("Figure.fbx", "FigureClips.fbx");
            ModelCommands.SetUpModel(paths[0], "kind=character;look=lit", null);

            string text = ModelCommands.SetUpClips(paths[1], paths[0], "idle=loop|walk=loop,inPlace",
                $"{_testAssets.Folder}/Figure.prefab", null);

            Assert.That(GetLastLine(text), Does.StartWith(_done), text);
            Assert.That(text, Does.Contain("flags loop,inPlace"));
        }

        [Test]
        public void SetUpClips_FramesAndSpeed_ReportsThemAndEndsInDone()
        {
            string path = _testAssets.Copy("FigureClips.fbx");
            ModelImporterClipAnimation take = GetTake(path, "walk");
            float from = take.firstFrame + 5f;
            float to = take.lastFrame - 10f;

            string text = ModelCommands.SetUpClips(path, null,
                FormattableString.Invariant($"walk=from:{from},to:{to},speed:1.5"), null, null);

            Assert.That(GetLastLine(text), Does.StartWith(_done), text);
            Assert.That(text, Does.Contain(FormattableString.Invariant(
                $"frames {from} to {to} of the take's {take.firstFrame} to {take.lastFrame}, speed 1.5")));
        }

        [Test]
        public void SetUpClips_FramesOutsideTheTake_EndsInFailed()
        {
            string path = _testAssets.Copy("FigureClips.fbx");
            ModelImporterClipAnimation take = GetTake(path, "walk");

            string text = ModelCommands.SetUpClips(path, null,
                FormattableString.Invariant($"walk=to:{take.lastFrame + 10f}"), null, null);

            Assert.That(GetLastLine(text), Does.StartWith(_failed).And.Contain("the clip 'walk' cannot keep frames"));
        }

        [Test]
        public void CreatePlaceholder_GoodText_EndsInDone()
        {
            string prefabPath = $"{_testAssets.Folder}/Stand.prefab";

            string text = ModelCommands.CreatePlaceholder(prefabPath, "1, 2.5, 3", null);

            Assert.That(GetLastLine(text), Does.StartWith(_done));
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            Assert.That(ModelMeasurement.Measure(prefab).Bounds.size, Is.EqualTo(new Vector3(1f, 2.5f, 3f)));
        }

        [Test]
        public void CopyIntoProject_GoodText_EndsInDone()
        {
            string source = Path.Combine(TestAssets.FixturesFolder, "Crate.fbx");

            string text = ModelCommands.CopyIntoProject(source, _testAssets.Folder, "Box", null);

            Assert.That(GetLastLine(text), Does.StartWith(_done));
            Assert.That(File.Exists($"{_testAssets.Folder}/Box.fbx"), Is.True);
        }

        [Test]
        public void SetUpModel_BadOptions_FailsNamingTheProblem()
        {
            string text = ModelCommands.SetUpModel("Assets/Box.fbx", "kind=prop;look=shiny", null);

            Assert.That(GetLastLine(text), Does.StartWith(_failed).And.Contain("look must be lit or cel"));
        }

        [Test]
        public void SetUpClips_BadClipOptions_FailsNamingTheProblem()
        {
            string text = ModelCommands.SetUpClips("Assets/Box.fbx", null, "walk=fast", null, null);

            Assert.That(GetLastLine(text), Does.StartWith(_failed).And.Contain("unknown flag 'fast'"));
        }

        [TestCase("1,2")]
        [TestCase("1,2,0")]
        [TestCase("1,2,x")]
        [TestCase("")]
        [TestCase(null)]
        public void CreatePlaceholder_BadSize_FailsNamingIt(string size)
        {
            string prefabPath = $"{_testAssets.Folder}/Stand.prefab";

            string text = ModelCommands.CreatePlaceholder(prefabPath, size, null);

            Assert.That(GetLastLine(text), Does.StartWith(_failed).And.Contain("size must be x,y,z"));
            Assert.That(File.Exists(prefabPath), Is.False);
        }

        [TestCase(null)]
        [TestCase("")]
        public void Methods_MissingArguments_FailWithoutThrowing(string missing)
        {
            var texts = new[]
            {
                ModelCommands.SetUpModel(missing, missing, missing),
                ModelCommands.SetUpModel("Assets/Box.fbx", missing, missing),
                ModelCommands.SetUpClips(missing, missing, missing, missing, missing),
                ModelCommands.CreatePlaceholder(missing, missing, missing),
                ModelCommands.CopyIntoProject(missing, missing, missing, missing),
                ModelCommands.CopyIntoProject("Box.fbx", missing, missing, missing)
            };

            foreach (string text in texts)
            {
                Assert.That(GetLastLine(text), Does.StartWith(_failed));
                Assert.That(text, Does.Not.Contain("unexpected error"));
            }
        }

        [Test]
        public void SetUpModel_ReportPathInAFolderThatIsNotThere_WritesTheReturnedText()
        {
            string path = _testAssets.Copy("Crate.fbx");
            string reportPath = Path.Combine(_reportFolder, "Sub", "report.txt");

            string text = ModelCommands.SetUpModel(path, "kind=prop;look=lit", reportPath);

            Assert.That(File.ReadAllBytes(reportPath), Is.EqualTo(new UTF8Encoding(false).GetBytes(text)));
            Assert.That(text, Does.Contain("\n").And.Not.Contain("\r"));
        }

        [Test]
        public void SetUpModel_FailureWithAReportPath_WritesItToo()
        {
            string reportPath = Path.Combine(_reportFolder, "report.txt");

            string text = ModelCommands.SetUpModel("Assets/Box.fbx", "nonsense", reportPath);

            Assert.That(File.ReadAllText(reportPath), Is.EqualTo(text));
            Assert.That(text, Does.StartWith(_failed));
        }

        [Test]
        public void SetUpModel_ReportPathThatCannotBeWritten_StillGivesTheResult()
        {
            string path = _testAssets.Copy("Crate.fbx");
            Directory.CreateDirectory(_reportFolder);

            string text = ModelCommands.SetUpModel(path, "kind=prop;look=lit", _reportFolder);

            Assert.That(text, Does.Contain("warning: the report could not be written"));
            Assert.That(GetLastLine(text), Does.StartWith(_done));
        }

        // The way an agent calls them: by full name, with text only.
        [Test]
        public void Methods_CalledByName_TakeAndReturnTextOnly()
        {
            Type type = typeof(ModelCommands).Assembly.GetType(_typeName);
            Assert.That(type, Is.Not.Null);
            MethodInfo[] methods = type.GetMethods(BindingFlags.Public | BindingFlags.Static);

            Assert.That(methods.Select(method => $"{method.Name} {method.GetParameters().Length}"),
                Is.EquivalentTo(new[]
                {
                    "SetUpModel 3", "SetUpClips 5", "CreatePlaceholder 3", "CopyIntoProject 4"
                }));
            foreach (MethodInfo method in methods)
            {
                Assert.That(method.ReturnType, Is.EqualTo(typeof(string)), method.Name);
                Assert.That(method.GetParameters().Select(parameter => parameter.ParameterType),
                    Has.All.EqualTo(typeof(string)), method.Name);
            }

            string path = _testAssets.Copy("Crate.fbx");
            var text = (string)type.GetMethod("SetUpModel")
                .Invoke(null, new object[] { path, "kind=prop;look=lit", null });

            Assert.That(GetLastLine(text), Does.StartWith(_done));
        }

        private static ModelImporterClipAnimation GetTake(string path, string clipName)
        {
            var importer = (ModelImporter)AssetImporter.GetAtPath(path);
            return importer.defaultClipAnimations.Single(entry => entry.name == clipName);
        }

        private static string GetLastLine(string text)
        {
            return text.Split('\n').Last();
        }
    }
}
