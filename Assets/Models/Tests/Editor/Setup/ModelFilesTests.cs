using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace AngryKoala.Models.Tests
{
    public sealed class ModelFilesTests
    {
        private TestAssets _testAssets;
        private ModelSetupReport _report;
        private string _temporaryFolder;
        private string _fixtures;

        private const string _temporaryFolderPrefix = "AngryKoalaModelsTests_";

        [SetUp]
        public void SetUp()
        {
            _testAssets = new TestAssets();
            _report = new ModelSetupReport();
            _temporaryFolder = Path.Combine(Path.GetTempPath(), _temporaryFolderPrefix + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_temporaryFolder);
            _fixtures = DescribeFixtures();
        }

        [TearDown]
        public void TearDown()
        {
            _testAssets.Dispose();
            Directory.Delete(_temporaryFolder, true);
            TestAssets.AssertNoneLeft();
            Assert.That(Directory.GetDirectories(Path.GetTempPath(), _temporaryFolderPrefix + "*"), Is.Empty);
            Assert.That(DescribeFixtures(), Is.EqualTo(_fixtures));
        }

        [Test]
        public void Copy_ModelWithTextureFolder_ImportsBoth()
        {
            string target = $"{_testAssets.Folder}/Deep/Deeper";

            Copy(Fixture("Crate.fbx"), target, null);

            AssertDone();
            Assert.That(_report.CopiedPaths, Is.EqualTo(new[]
            {
                $"{target}/Crate.fbx",
                $"{target}/Crate.fbm/crate_basecolor.png",
                $"{target}/Crate.fbm/crate_metallic.png",
                $"{target}/Crate.fbm/crate_normal.png",
                $"{target}/Crate.fbm/crate_roughness.png"
            }));
            Assert.That(_report.ModelPath, Is.EqualTo($"{target}/Crate.fbx"));
            Assert.That(AssetImporter.GetAtPath(_report.ModelPath), Is.InstanceOf<ModelImporter>());
            Assert.That(AssetDatabase.LoadAssetAtPath<GameObject>(_report.ModelPath), Is.Not.Null);
            foreach (string path in _report.CopiedPaths.Skip(1))
            {
                Assert.That(AssetDatabase.LoadAssetAtPath<Texture2D>(path), Is.Not.Null, path);
            }
        }

        [Test]
        public void Copy_NewName_RenamesTheFileAndItsFolder()
        {
            Copy(Fixture("Crate.fbx"), _testAssets.Folder, "Box");

            AssertDone();
            Assert.That(_report.CopiedPaths[0], Is.EqualTo($"{_testAssets.Folder}/Box.fbx"));
            Assert.That(_report.CopiedPaths.Skip(1),
                Has.All.StartsWith($"{_testAssets.Folder}/Box.fbm/crate_"));
            Assert.That(AssetDatabase.LoadAssetAtPath<GameObject>($"{_testAssets.Folder}/Box.fbx"), Is.Not.Null);
            Assert.That(Directory.Exists($"{_testAssets.Folder}/Crate.fbm"), Is.False);
        }

        [Test]
        public void Copy_Twice_SkipsWhatIsThere()
        {
            Copy(Fixture("Crate.fbx"), _testAssets.Folder, null);
            List<string> paths = _report.CopiedPaths.ToList();
            List<DateTime> writeTimes = paths.Select(File.GetLastWriteTimeUtc).ToList();
            List<string> guids = paths.Select(path => AssetDatabase.AssetPathToGUID(path)).ToList();
            _report = new ModelSetupReport();

            Copy(Fixture("Crate.fbx"), _testAssets.Folder, null);

            AssertDone();
            Assert.That(_report.CopiedPaths, Is.EqualTo(paths));
            Assert.That(_report.Lines, Has.All.StartsWith("already there with the same bytes: "));
            Assert.That(_report.Summary, Does.StartWith("0 files copied"));
            Assert.That(paths.Select(File.GetLastWriteTimeUtc), Is.EqualTo(writeTimes));
            Assert.That(paths.Select(path => AssetDatabase.AssetPathToGUID(path)), Is.EqualTo(guids));
        }

        [Test]
        public void Copy_OtherBytesAtOneTarget_CopiesNothing()
        {
            string otherPath = $"{_testAssets.Folder}/Crate.fbm/crate_roughness.png";
            Directory.CreateDirectory($"{_testAssets.Folder}/Crate.fbm");
            File.Copy(Fixture("Crate.fbm/crate_basecolor.png"), otherPath);

            Copy(Fixture("Crate.fbx"), _testAssets.Folder, null);

            Assert.That(_report.Failure, Does.Contain($"'{otherPath}'"));
            Assert.That(_report.CopiedPaths, Is.Empty);
            Assert.That(File.Exists($"{_testAssets.Folder}/Crate.fbx"), Is.False);
            Assert.That(Directory.GetFiles($"{_testAssets.Folder}/Crate.fbm", "*.png").Length, Is.EqualTo(1));
            Assert.That(File.ReadAllBytes(otherPath),
                Is.EqualTo(File.ReadAllBytes(Fixture("Crate.fbm/crate_basecolor.png"))));
        }

        [Test]
        public void Copy_Picture_IsCopiedAlone()
        {
            string source = CreateTemporaryFile("hero.v2.png", "Crate.fbm/crate_basecolor.png");
            CreateTemporaryFile("hero.v2.fbm/other.png", "Crate.fbm/crate_normal.png");

            Copy(source, _testAssets.Folder, null);

            AssertDone();
            Assert.That(_report.CopiedPaths, Is.EqualTo(new[] { $"{_testAssets.Folder}/hero.v2.png" }));
            Assert.That(_report.ModelPath, Is.Null);
            Assert.That(Directory.Exists($"{_testAssets.Folder}/hero.v2.fbm"), Is.False);
        }

        [Test]
        public void Copy_MetaFileInTheTextureFolder_IsNotCopied()
        {
            string source = CreateTemporaryFile("Crate.fbx", "Crate.fbx");
            CreateTemporaryFile("Crate.fbm/crate_basecolor.png", "Crate.fbm/crate_basecolor.png");
            string metaPath = Path.Combine(_temporaryFolder, "Crate.fbm/crate_basecolor.png.meta");
            File.WriteAllText(metaPath, "fileFormatVersion: 2");

            Copy(source, _testAssets.Folder, null);

            AssertDone();
            Assert.That(_report.CopiedPaths, Is.EqualTo(new[]
            {
                $"{_testAssets.Folder}/Crate.fbx",
                $"{_testAssets.Folder}/Crate.fbm/crate_basecolor.png"
            }));
        }

        [Test]
        public void Copy_SourceElsewhereInTheProject_IsCopied()
        {
            string source = _testAssets.Copy("Crate.fbx");

            Copy(source, $"{_testAssets.Folder}/Other", null);

            AssertDone();
            Assert.That(_report.CopiedPaths.Count, Is.EqualTo(5));
            Assert.That(AssetDatabase.LoadAssetAtPath<GameObject>(_report.ModelPath), Is.Not.Null);
        }

        [Test]
        public void Copy_SourceInTheTargetPlace_Fails()
        {
            string source = _testAssets.Copy("Crate.fbx");

            Copy(Path.GetFullPath(source), _testAssets.Folder, null);

            Assert.That(_report.Failure, Does.Contain("in the target place already"));
            Assert.That(_report.CopiedPaths, Is.Empty);
        }

        [TestCase("Nothing.fbx")]
        [TestCase("")]
        [TestCase(null)]
        public void Copy_MissingSource_Fails(string fileName)
        {
            string source = string.IsNullOrEmpty(fileName) ? fileName : Path.Combine(_temporaryFolder, fileName);

            Copy(source, _testAssets.Folder, null);

            Assert.That(_report.Failure, Does.StartWith("no file at"));
        }

        [TestCase("Elsewhere/__ModelsNever", "must start with Assets/")]
        [TestCase("Assets", "must start with Assets/")]
        [TestCase(null, "must start with Assets/")]
        [TestCase("Assets/../__ModelsNever", "not a folder Unity imports")]
        [TestCase("Assets/__ModelsNever~", "not a folder Unity imports")]
        [TestCase("Packages/com.example/__ModelsNever", "read-only")]
        public void Copy_WrongTargetFolder_Fails(string targetFolder, string expected)
        {
            Copy(Fixture("Crate.fbx"), targetFolder, null);

            Assert.That(_report.Failure, Does.Contain(expected));
            Assert.That(_report.CopiedPaths, Is.Empty);
            Assert.That(Directory.Exists("Elsewhere/__ModelsNever"), Is.False);
            Assert.That(Directory.Exists("__ModelsNever"), Is.False);
            Assert.That(Directory.Exists("Assets/__ModelsNever~"), Is.False);
            Assert.That(Directory.Exists("Packages/com.example"), Is.False);
        }

        [TestCase("Sub/Box")]
        [TestCase("Sub\\Box")]
        [TestCase("Box.fbx")]
        [TestCase(".Box")]
        public void Copy_WrongNewName_Fails(string newName)
        {
            string target = $"{_testAssets.Folder}/Target";

            Copy(Fixture("Crate.fbx"), target, newName);

            Assert.That(_report.Succeeded, Is.False);
            Assert.That(Directory.Exists(target), Is.False);
        }

        private void Copy(string sourceFilePath, string targetFolder, string newName)
        {
            ModelFiles.Copy(sourceFilePath, targetFolder, newName, _report);
        }

        private void AssertDone()
        {
            Assert.That(_report.Succeeded, Is.True, _report.Failure);
            Assert.That(_report.Summary, Is.Not.Empty);
        }

        private string CreateTemporaryFile(string relativePath, string fixtureName)
        {
            string path = Path.Combine(_temporaryFolder, relativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.Copy(Fixture(fixtureName), path);
            return path;
        }

        private static string Fixture(string name)
        {
            return Path.Combine(TestAssets.FixturesFolder, name);
        }

        // Every fixture file with its size and time of writing.
        private static string DescribeFixtures()
        {
            var text = new StringBuilder();
            foreach (string path in Directory.GetFiles(TestAssets.FixturesFolder, "*", SearchOption.AllDirectories))
            {
                var file = new FileInfo(path);
                text.AppendLine($"{path} {file.Length} {file.LastWriteTimeUtc.Ticks}");
            }

            return text.ToString();
        }
    }
}
