using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.TestTools;

namespace AngryKoala.Models.Tests
{
    public sealed class ToonOutlineShaderTests
    {
        private TestAssets _testAssets;

        private const string _outlinePassName = "Outline";
        private const string _brokenName = "Angry Koala/Models/Tests/Broken Toon Outline";

        // A line inside a fragment function, so that only the HLSL compiler can tell that it is wrong.
        private const string _soundLine = "half3 color = albedo.rgb * tone * lightColor;";
        private const string _brokenLine = "half3 color = albedo.rgb * tone * undeclaredValue;";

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
        public void ToonOutline_EveryPass_CompilesWithoutAnError()
        {
            Shader shader = Shader.Find(ModelShaders.ToonOutlineName);

            Assert.That(shader, Is.Not.Null);
            Assert.That(FindProblems(shader), Is.Empty);
        }

        [Test]
        public void ToonOutline_Material_HasTheOutlinePassAndTheBuildersProperties()
        {
            var material = new Material(Shader.Find(ModelShaders.ToonOutlineName));
            try
            {
                Assert.That(material.FindPass(_outlinePassName), Is.GreaterThanOrEqualTo(0));
                Assert.That(material.HasProperty(ModelShaders.BaseMapId), Is.True, "_BaseMap");
                Assert.That(material.HasProperty(ModelShaders.OutlineWidthId), Is.True, "_OutlineWidth");
            }
            finally
            {
                Object.DestroyImmediate(material);
            }
        }

        [Test]
        public void FindProblems_ShaderWithABrokenHlslLine_ReportsIt()
        {
            string sourcePath = AssetDatabase.GetAssetPath(Shader.Find(ModelShaders.ToonOutlineName));
            string text = File.ReadAllText(FileUtil.GetPhysicalPath(sourcePath));
            Assert.That(text, Does.Contain(_soundLine));
            string brokenPath = $"{_testAssets.Folder}/Broken.shader";
            File.WriteAllText(brokenPath,
                text.Replace(ModelShaders.ToonOutlineName, _brokenName).Replace(_soundLine, _brokenLine));
            List<string> problems;

            // Unity logs the error as often as it compiles the broken variant.
            LogAssert.ignoreFailingMessages = true;
            try
            {
                AssetDatabase.ImportAsset(brokenPath);
                problems = FindProblems(AssetDatabase.LoadAssetAtPath<Shader>(brokenPath));
            }
            finally
            {
                LogAssert.ignoreFailingMessages = false;
            }

            Assert.That(problems, Has.Some.Contains("undeclaredValue"));
        }

        // Every pass is compiled first, so that an error in a shader function is there to be read.
        private static List<string> FindProblems(Shader shader)
        {
            var material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            bool wasCompilingAsync = ShaderUtil.allowAsyncCompilation;
            ShaderUtil.allowAsyncCompilation = false;
            try
            {
                for (int pass = 0; pass < material.passCount; pass++)
                {
                    ShaderUtil.CompilePass(material, pass, true);
                }
            }
            finally
            {
                ShaderUtil.allowAsyncCompilation = wasCompilingAsync;
                Object.DestroyImmediate(material);
            }

            var problems = new List<string>();
            if (!shader.isSupported)
            {
                problems.Add("the shader is not supported");
            }

            if (ShaderUtil.ShaderHasError(shader))
            {
                problems.Add("the shader has an error");
            }

            foreach (ShaderMessage message in ShaderUtil.GetShaderMessages(shader))
            {
                if (message.severity == ShaderCompilerMessageSeverity.Error)
                {
                    problems.Add(message.message);
                }
            }

            return problems;
        }
    }
}
