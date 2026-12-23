using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace AngryKoala.Models.Tests
{
    public sealed class OutlinePostprocessorTests
    {
        private readonly List<Object> _createdObjects = new();

        private TestAssets _testAssets;

        private const float _scaleTolerance = 0.01f;
        private const float _matrixTolerance = 0.0001f;

        // Far wider than a real line, so that the parts of the small fixture are thin against it.
        private const float _wideReferenceWidth = 0.5f;

        [SetUp]
        public void SetUp()
        {
            _testAssets = new TestAssets();
        }

        [TearDown]
        public void TearDown()
        {
            foreach (Object createdObject in _createdObjects)
            {
                Object.DestroyImmediate(createdObject);
            }

            _createdObjects.Clear();
            _testAssets.Dispose();
            TestAssets.AssertNoneLeft();
        }

        [TestCase("Crate.fbx", 1)]
        [TestCase("Figure.fbx", 1)]
        [TestCase("TwoParts.fbx", 2)]
        public void Import_OutlinePartWrittenAndRemoved_AddsAndRemovesTheChannel(string fixtureName, int meshCount)
        {
            string path = _testAssets.Copy(fixtureName);
            AssertNoOutlineData(path, meshCount);

            Reimport(path, ImporterUserData.Set(string.Empty, OutlinePostprocessor.UserDataKey,
                new OutlineBakeSettings().ToText()));

            foreach (Mesh mesh in LoadMeshes(path))
            {
                Assert.That(mesh.HasVertexAttribute(VertexAttribute.TexCoord3), Is.True, mesh.name);
                Assert.That(mesh.GetVertexAttributeDimension(VertexAttribute.TexCoord3), Is.EqualTo(4), mesh.name);
                Assert.That(TestMeshes.GetOutlineData(mesh).Count, Is.EqualTo(mesh.vertexCount), mesh.name);
                foreach (Vector4 value in TestMeshes.GetOutlineData(mesh))
                {
                    Assert.That(value.w, Is.LessThan(0f), mesh.name);
                }

                Assert.That(OutlinePostprocessor.LastReport, Does.Contain($"mesh '{mesh.name}': "));
            }

            Assert.That(OutlinePostprocessor.LastReport, Does.Contain($"outline bake of {path}"));
            Assert.That(OutlinePostprocessor.LastReport, Does.Contain("all baked meshes: "));
            Assert.That(OutlinePostprocessor.LastWarnings, Is.Empty);

            Reimport(path, ImporterUserData.Remove(AssetImporter.GetAtPath(path).userData,
                OutlinePostprocessor.UserDataKey));

            AssertNoOutlineData(path, meshCount);
        }

        [Test]
        public void Import_TwoParts_BakesTheScaledPartAtItsRealSize()
        {
            string path = _testAssets.Copy("TwoParts.fbx");
            var settings = new OutlineBakeSettings { ReferenceWidth = _wideReferenceWidth };

            Reimport(path,
                ImporterUserData.Set(string.Empty, OutlinePostprocessor.UserDataKey, settings.ToText()));

            List<Mesh> meshes = LoadMeshes(path);
            Assert.That(meshes, Has.Count.EqualTo(2));
            List<float> first = GetSortedScales(meshes[0]);
            List<float> second = GetSortedScales(meshes[1]);
            Assert.That(first[0], Is.LessThan(1f));
            Assert.That(second.Count, Is.EqualTo(first.Count));
            for (int index = 0; index < first.Count; index++)
            {
                Assert.That(second[index], Is.EqualTo(first[index]).Within(_scaleTolerance), $"scale {index}");
            }
        }

        [Test]
        public void Import_BadSettings_BakesNothing()
        {
            string path = _testAssets.Copy("Crate.fbx");

            Reimport(path, ImporterUserData.Set(string.Empty, OutlinePostprocessor.UserDataKey, "width=-1"));

            Assert.That(OutlinePostprocessor.LastReport, Does.Contain("bad settings: width must be"));
            Assert.That(OutlinePostprocessor.LastWarnings, Has.Some.Contains("bad settings: width must be"));
            AssertNoOutlineData(path, 1);
        }

        [Test]
        public void Import_OtherTextInUserData_IsKept()
        {
            string path = _testAssets.Copy("Crate.fbx");
            string userData = ImporterUserData.Set("other text", OutlinePostprocessor.UserDataKey,
                new OutlineBakeSettings().ToText());

            Reimport(path, userData);

            Assert.That(AssetImporter.GetAtPath(path).userData, Is.EqualTo(userData));
            Assert.That(LoadMeshes(path)[0].HasVertexAttribute(VertexAttribute.TexCoord3), Is.True);
        }

        [Test]
        public void CollectTargets_ScaledRoot_KeepsTheScaleOfTheRoot()
        {
            GameObject root = CreateMeshObject("Root", CreateBox(Vector3.one));
            root.transform.localScale = Vector3.one * 2f;

            List<OutlineBakeTarget> targets = OutlinePostprocessor.CollectTargets(root, new List<string>());

            Assert.That(targets, Has.Count.EqualTo(1));
            AssertSameMatrix(targets[0].MeshToModel, Matrix4x4.Scale(Vector3.one * 2f));
        }

        [Test]
        public void CollectTargets_TurnedAndMovedChild_GivesItsWorldMatrix()
        {
            GameObject root = CreateMeshObject("Root", null);
            root.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
            GameObject child = CreateMeshObject("Child", CreateBox(Vector3.one));
            child.transform.SetParent(root.transform, false);
            child.transform.localPosition = new Vector3(0.2f, -0.3f, 0.4f);
            child.transform.localRotation = Quaternion.Euler(10f, 20f, 30f);

            List<OutlineBakeTarget> targets = OutlinePostprocessor.CollectTargets(root, new List<string>());

            Assert.That(targets, Has.Count.EqualTo(1));
            AssertSameMatrix(targets[0].MeshToModel, child.transform.localToWorldMatrix);
        }

        [Test]
        public void CollectTargets_HalfSizeMeshUnderDoubleRoot_BakesTheSameWidthScales()
        {
            var size = new Vector3(0.4f, 0.006f, 0.4f);
            Mesh whole = CreateBox(size);
            Mesh half = CreateBox(size * 0.5f);
            GameObject wholeRoot = CreateMeshObject("Whole", whole);
            GameObject halfRoot = CreateMeshObject("Half", half);
            halfRoot.transform.localScale = Vector3.one * 2f;

            Bake(wholeRoot);
            Bake(halfRoot);

            List<float> expected = GetSortedScales(whole);
            List<float> actual = GetSortedScales(half);
            Assert.That(expected[0], Is.LessThan(1f));
            Assert.That(actual.Count, Is.EqualTo(expected.Count));
            for (int index = 0; index < expected.Count; index++)
            {
                Assert.That(actual[index], Is.EqualTo(expected[index]).Within(_scaleTolerance), $"scale {index}");
            }
        }

        private Mesh CreateBox(Vector3 size)
        {
            Mesh mesh = TestMeshes.CreateBox(size, Vector3.zero);
            _createdObjects.Add(mesh);
            return mesh;
        }

        private GameObject CreateMeshObject(string name, Mesh mesh)
        {
            var gameObject = new GameObject(name) { hideFlags = HideFlags.HideAndDontSave };
            _createdObjects.Add(gameObject);
            if (mesh != null)
            {
                gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            }

            return gameObject;
        }

        private static void Bake(GameObject root)
        {
            var warnings = new List<string>();
            OutlineBaker.Bake(OutlinePostprocessor.CollectTargets(root, warnings), new OutlineBakeSettings(),
                warnings);
            Assert.That(warnings, Is.Empty);
        }

        private static void AssertSameMatrix(Matrix4x4 actual, Matrix4x4 expected)
        {
            for (int element = 0; element < 16; element++)
            {
                Assert.That(actual[element], Is.EqualTo(expected[element]).Within(_matrixTolerance),
                    $"element {element}");
            }
        }

        private static void Reimport(string path, string userData)
        {
            AssetImporter importer = AssetImporter.GetAtPath(path);
            importer.userData = userData;
            EditorUtility.SetDirty(importer);
            OutlinePostprocessor.LastReport = string.Empty;
            importer.SaveAndReimport();
        }

        private static List<Mesh> LoadMeshes(string path)
        {
            var meshes = new List<Mesh>();
            foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(path))
            {
                if (asset is Mesh mesh)
                {
                    meshes.Add(mesh);
                }
            }

            return meshes;
        }

        private static void AssertNoOutlineData(string path, int meshCount)
        {
            List<Mesh> meshes = LoadMeshes(path);
            Assert.That(meshes, Has.Count.EqualTo(meshCount));
            foreach (Mesh mesh in meshes)
            {
                Assert.That(mesh.HasVertexAttribute(VertexAttribute.TexCoord3), Is.False, mesh.name);
            }
        }

        private static List<float> GetSortedScales(Mesh mesh)
        {
            var scales = new List<float>();
            foreach (Vector4 value in TestMeshes.GetOutlineData(mesh))
            {
                scales.Add(-value.w);
            }

            scales.Sort();
            return scales;
        }
    }
}
