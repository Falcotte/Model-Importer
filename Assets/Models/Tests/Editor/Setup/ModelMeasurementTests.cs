using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace AngryKoala.Models.Tests
{
    public sealed class ModelMeasurementTests
    {
        private TestAssets _testAssets;

        private const float _tolerance = 0.001f;
        private const float _crateDepthOffset = 0.03f;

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

        [TestCase("Crate.fbx", 0.8f, 0.6f, 1.06f, 1, 24, 0, 1)]
        [TestCase("CrateYUp.fbx", 0.8f, 0.6f, 1.06f, 1, 24, 0, 1)]
        [TestCase("Figure.fbx", 0.94f, 1f, 0.16f, 1, 180, 22, 1)]
        [TestCase("TwoParts.fbx", 0.82f, 0.6f, 0.4f, 2, 24, 0, 2)]
        public void Measure_Fixture_MatchesTheReadme(string fixtureName, float width, float height, float depth,
            int meshCount, int triangleCount, int boneCount, int materialSlotCount)
        {
            ModelMeasurement.Result result = ModelMeasurement.Measure(Load(fixtureName));

            Assert.That(result.Bounds.size.x, Is.EqualTo(width).Within(_tolerance), "width");
            Assert.That(result.Bounds.size.y, Is.EqualTo(height).Within(_tolerance), "height");
            Assert.That(result.Bounds.size.z, Is.EqualTo(depth).Within(_tolerance), "depth");
            Assert.That(result.Bounds.min.y, Is.EqualTo(0f).Within(_tolerance), "bottom");
            Assert.That(result.MeshCount, Is.EqualTo(meshCount), "meshes");
            Assert.That(result.VertexCount, Is.GreaterThan(0), "vertices");
            Assert.That(result.TriangleCount, Is.EqualTo(triangleCount), "triangles");
            Assert.That(result.BoneCount, Is.EqualTo(boneCount), "bones");
            Assert.That(result.MaterialSlotCount, Is.EqualTo(materialSlotCount), "material slots");
        }

        [Test]
        public void Measure_CrateAndCrateYUp_MeasureTheSameSize()
        {
            Vector3 zUpSize = ModelMeasurement.Measure(Load("Crate.fbx")).Bounds.size;
            Vector3 yUpSize = ModelMeasurement.Measure(Load("CrateYUp.fbx")).Bounds.size;

            Assert.That(Vector3.Distance(zUpSize, yUpSize), Is.LessThan(_tolerance));
        }

        [TestCase("Crate.fbx", _crateDepthOffset)]
        [TestCase("CrateYUp.fbx", 0f)]
        public void Measure_Crate_CentreIsOffTheOriginAsTheReadmeSays(string fixtureName, float depthOffset)
        {
            Bounds bounds = ModelMeasurement.Measure(Load(fixtureName)).Bounds;

            Assert.That(Mathf.Abs(bounds.center.x), Is.LessThan(_tolerance));
            Assert.That(Mathf.Abs(bounds.center.z), Is.EqualTo(depthOffset).Within(_tolerance));
        }

        // The pose of a skinned mesh comes from its bones, so scaling everything above it has to scale the result
        // once and not twice.
        [Test]
        public void MeasureUnder_ScaledSkinnedModel_IsScaledOnce()
        {
            GameObject modelAsset = Load("Figure.fbx");
            Assert.That(modelAsset.GetComponentInChildren<SkinnedMeshRenderer>(), Is.Not.Null);

            var root = new GameObject("Root") { hideFlags = HideFlags.HideAndDontSave };
            var scaler = new GameObject("Scaler") { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                scaler.transform.SetParent(root.transform, false);
                scaler.transform.localScale = Vector3.one * 2f;
                Object.Instantiate(modelAsset, scaler.transform, false);

                Vector3 size = ModelMeasurement.MeasureUnder(root.transform).Bounds.size;

                Assert.That(size.x, Is.EqualTo(1.88f).Within(_tolerance), "width");
                Assert.That(size.y, Is.EqualTo(2f).Within(_tolerance), "height");
                Assert.That(size.z, Is.EqualTo(0.32f).Within(_tolerance), "depth");
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        [TestCase("Crate.fbx")]
        [TestCase("Figure.fbx")]
        public void Measure_Fixture_LeavesNothingBehind(string fixtureName)
        {
            GameObject modelAsset = Load(fixtureName);
            int gameObjectCount = Resources.FindObjectsOfTypeAll<GameObject>().Length;
            int meshCount = Resources.FindObjectsOfTypeAll<Mesh>().Length;

            ModelMeasurement.Measure(modelAsset);

            Assert.That(Resources.FindObjectsOfTypeAll<GameObject>().Length, Is.EqualTo(gameObjectCount));
            Assert.That(Resources.FindObjectsOfTypeAll<Mesh>().Length, Is.EqualTo(meshCount));
        }

        private GameObject Load(string fixtureName)
        {
            var modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(_testAssets.Copy(fixtureName));
            Assert.That(modelAsset, Is.Not.Null, fixtureName);
            return modelAsset;
        }
    }
}
