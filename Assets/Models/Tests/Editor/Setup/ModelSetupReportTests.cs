using System;
using System.IO;
using System.Text;
using NUnit.Framework;

namespace AngryKoala.Models.Tests
{
    public sealed class ModelSetupReportTests
    {
        private string _folderPath;

        [SetUp]
        public void SetUp()
        {
            _folderPath = Path.Combine(Path.GetTempPath(), $"ModelsReportTests_{Guid.NewGuid():N}");
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_folderPath))
            {
                Directory.Delete(_folderPath, recursive: true);
            }
        }

        [Test]
        public void ToText_Completed_EndsWithTheDoneLineAfterLinesAndWarnings()
        {
            var report = new ModelSetupReport();
            report.Warn("two materials");
            report.Add("model: Assets/Crate.fbx");
            report.Add("size: 1.000 x 1.000 x 1.000 m");
            report.Complete("Crate set up");

            Assert.That(report.Succeeded, Is.True);
            Assert.That(report.Failure, Is.Null);
            Assert.That(report.Summary, Is.EqualTo("Crate set up"));
            Assert.That(report.ToText(), Is.EqualTo("model: Assets/Crate.fbx\nsize: 1.000 x 1.000 x 1.000 m\n" +
                                                    "warning: two materials\nRESULT: DONE Crate set up"));
        }

        [Test]
        public void Fail_CalledTwiceThenCompleted_KeepsTheFirstFailure()
        {
            var report = new ModelSetupReport();

            report.Fail("no model at 'Assets/A.fbx'");
            report.Fail("something later");
            report.Complete("A set up");

            Assert.That(report.Succeeded, Is.False);
            Assert.That(report.Failure, Is.EqualTo("no model at 'Assets/A.fbx'"));
            Assert.That(report.ToText(), Is.EqualTo("RESULT: FAILED no model at 'Assets/A.fbx'"));
        }

        [Test]
        public void ToText_TextsWithLineBreaks_KeepsOneResultLineAndLineFeedsOnly()
        {
            var report = new ModelSetupReport();
            report.Add("outline: baked\r\nmeshes: 2\r\n");
            report.Warn("first\r\nsecond");
            report.Fail("unexpected\nerror");

            Assert.That(report.ToText(), Is.EqualTo("outline: baked\nmeshes: 2\nwarning: first second\n" +
                                                    "RESULT: FAILED unexpected error"));
        }

        [Test]
        public void AddClip_AndCopiedPath_AreListedInOrder()
        {
            var report = new ModelSetupReport();

            report.AddClip(new ClipReport("idle", 1.5f, 30f, isHumanMotion: true, isLooping: false,
                ClipFlags.Loop, firstFrame: 1f, lastFrame: 46f, speed: 1.5f));
            report.AddCopiedPath("Assets/A.fbx");
            report.AddCopiedPath("Assets/A.fbm/A_basecolor.png");

            Assert.That(report.Clips, Has.Count.EqualTo(1));
            Assert.That(report.Clips[0].Name, Is.EqualTo("idle"));
            Assert.That(report.Clips[0].Length, Is.EqualTo(1.5f));
            Assert.That(report.Clips[0].FrameRate, Is.EqualTo(30f));
            Assert.That(report.Clips[0].IsHumanMotion, Is.True);
            Assert.That(report.Clips[0].IsLooping, Is.False);
            Assert.That(report.Clips[0].Flags, Is.EqualTo(ClipFlags.Loop));
            Assert.That(report.Clips[0].FirstFrame, Is.EqualTo(1f));
            Assert.That(report.Clips[0].LastFrame, Is.EqualTo(46f));
            Assert.That(report.Clips[0].Speed, Is.EqualTo(1.5f));
            Assert.That(report.CopiedPaths,
                Is.EqualTo(new[] { "Assets/A.fbx", "Assets/A.fbm/A_basecolor.png" }));
        }

        [Test]
        public void WriteTo_MissingFolder_WritesUtf8WithoutBomAndLineFeedsOnly()
        {
            var report = new ModelSetupReport();
            report.Add("model: Assets/Crate.fbx\r\nmeshes: 1");
            report.Complete("Crate set up");
            string filePath = Path.Combine(_folderPath, "Reports", "crate.txt");

            report.WriteTo(filePath);

            byte[] bytes = File.ReadAllBytes(filePath);
            Assert.That(bytes[0], Is.EqualTo((byte)'m'));
            Assert.That(bytes, Has.No.Member((byte)'\r'));
            string[] lines = Encoding.UTF8.GetString(bytes).Split('\n');
            Assert.That(lines, Has.Length.EqualTo(3));
            Assert.That(lines[lines.Length - 1], Is.EqualTo("RESULT: DONE Crate set up"));
        }
    }
}
