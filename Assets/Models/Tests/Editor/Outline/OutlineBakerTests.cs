using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;

namespace AngryKoala.Models.Tests
{
    public sealed class OutlineBakerTests
    {
        private readonly List<Mesh> _meshes = new();
        private readonly List<string> _warnings = new();

        private const float _angleTolerance = 0.5f;
        private const float _valueTolerance = 0.0001f;
        private const int _halfOfTheFaces = 3;
        private const int _gridQuadsPerSide = 225; // 101250 triangles, so two grids are over the limit of 200000.

        // Off centre and with unequal sides, so that no corner lies on the edge of a weld cell.
        private static readonly Vector3 _boxSize = new(0.3f, 0.5f, 0.7f);
        private static readonly Vector3 _boxCentre = new(0.11f, 0.07f, 0.13f);

        [SetUp]
        public void SetUp()
        {
            _warnings.Clear();
        }

        [TearDown]
        public void TearDown()
        {
            foreach (Mesh mesh in _meshes)
            {
                Object.DestroyImmediate(mesh);
            }

            _meshes.Clear();
        }

        [Test]
        public void Bake_Box_WritesFourComponentsForEveryVertex()
        {
            Mesh mesh = CreateBox(_boxSize, _boxCentre);

            Bake(mesh);

            Assert.That(mesh.GetVertexAttributeDimension(VertexAttribute.TexCoord3), Is.EqualTo(4));
            List<Vector4> data = TestMeshes.GetOutlineData(mesh);
            Assert.That(data.Count, Is.EqualTo(mesh.vertexCount));

            // w is minus the width scale. The baker holds the scale to at most 1 and writes at least 0.001, so
            // that w is never zero.
            foreach (Vector4 value in data)
            {
                Assert.That(value.w, Is.LessThan(0f));
                Assert.That(value.w, Is.GreaterThanOrEqualTo(-1f));
            }

            Assert.That(_warnings, Is.Empty);
        }

        [Test]
        public void Bake_Box_GivesVerticesAtOnePositionTheSameDirection()
        {
            Mesh mesh = CreateBox(_boxSize, _boxCentre);

            Bake(mesh);

            AssertCornerDirections(mesh, Matrix4x4.identity);
        }

        [TestCase(0f, 0f, 0f, 0f, 0f, 0f, 1f, 1f, 1f)]
        [TestCase(-90f, 0f, 0f, 0f, 0f, 0f, 1f, 1f, 1f)]
        [TestCase(30f, 45f, 10f, 0f, 0f, 0f, 1f, 1f, 1f)]
        [TestCase(0f, 0f, 0f, 0.2f, -0.1f, 0.05f, 1f, 1f, 1f)]
        [TestCase(0f, 0f, 0f, 0f, 0f, 0f, 2f, 2f, 2f)]
        [TestCase(20f, -35f, 50f, 0.2f, -0.1f, 0.05f, 2f, 2f, 2f)]
        [TestCase(0f, 0f, 0f, 0f, 0f, 0f, -1f, 1f, 1f)]
        [TestCase(20f, -35f, 50f, 0.2f, -0.1f, 0.05f, 2f, 2f, -2f)]
        public void Bake_BoxCutIntoTwoMeshes_GivesBothTheSameDirections(float angleX, float angleY, float angleZ,
            float moveX, float moveY, float moveZ, float scaleX, float scaleY, float scaleZ)
        {
            Matrix4x4 meshToModel = Matrix4x4.TRS(new Vector3(moveX, moveY, moveZ),
                Quaternion.Euler(angleX, angleY, angleZ), new Vector3(scaleX, scaleY, scaleZ));
            Mesh first = Track(TestMeshes.CreateBoxFaces(_boxSize, _boxCentre, 0, _halfOfTheFaces,
                Matrix4x4.identity));
            Mesh second = Track(TestMeshes.CreateBoxFaces(_boxSize, _boxCentre, _halfOfTheFaces, _halfOfTheFaces,
                meshToModel));

            Bake(new OutlineBakeTarget(first, Matrix4x4.identity), new OutlineBakeTarget(second, meshToModel));

            AssertCornerDirections(first, Matrix4x4.identity);
            AssertCornerDirections(second, meshToModel);
            Assert.That(_warnings, Is.Empty);
        }

        // For a box the vertex's own tangent, bitangent and normal are at right angles, so the expected values are
        // the corner direction measured along each, with no transforming at all.
        [Test]
        public void Bake_IdentityMatrix_EncodesTheMeshAsItIs()
        {
            Mesh mesh = CreateBox(_boxSize, _boxCentre);

            Bake(mesh);

            List<Vector4> data = TestMeshes.GetOutlineData(mesh);
            for (int vertex = 0; vertex < mesh.vertexCount; vertex++)
            {
                Vector3 expected = GetCornerDirection(mesh.vertices[vertex]);
                Vector3 normal = mesh.normals[vertex];
                Vector3 tangent = mesh.tangents[vertex];
                Vector3 bitangent = Vector3.Cross(normal, tangent) * mesh.tangents[vertex].w;

                Assert.That(data[vertex].x, Is.EqualTo(Vector3.Dot(expected, tangent)).Within(_valueTolerance));
                Assert.That(data[vertex].y, Is.EqualTo(Vector3.Dot(expected, bitangent)).Within(_valueTolerance));
                Assert.That(data[vertex].z, Is.EqualTo(Vector3.Dot(expected, normal)).Within(_valueTolerance));
            }
        }

        // What a matrix that should be the identity comes out as when it is worked out from others.
        [Test]
        public void Bake_MatrixOffTheIdentityByRounding_BakesExactlyAsTheIdentity()
        {
            Mesh exact = CreateBox(_boxSize, _boxCentre);
            Mesh rounded = CreateBox(_boxSize, _boxCentre);
            Matrix4x4 nearlyIdentity = Matrix4x4.identity;
            nearlyIdentity.m01 = 1e-7f;
            nearlyIdentity.m13 = 1e-7f;

            Bake(exact);
            Bake(new OutlineBakeTarget(rounded, nearlyIdentity));

            List<Vector4> expected = TestMeshes.GetOutlineData(exact);
            List<Vector4> actual = TestMeshes.GetOutlineData(rounded);
            for (int vertex = 0; vertex < expected.Count; vertex++)
            {
                Assert.That(actual[vertex].Equals(expected[vertex]), Is.True, $"vertex {vertex}");
            }
        }

        [Test]
        public void Bake_MeshWithUVChannel3_LeavesItAndBakesTheOther()
        {
            Mesh taken = CreateBox(_boxSize, _boxCentre);
            var existing = new List<Vector2>(new Vector2[taken.vertexCount]);
            taken.SetUVs(OutlineBaker.OutlineChannel, existing);
            Mesh free = CreateBox(_boxSize, _boxCentre + Vector3.right * 3f);

            Bake(new OutlineBakeTarget(taken, Matrix4x4.identity), new OutlineBakeTarget(free, Matrix4x4.identity));

            Assert.That(taken.GetVertexAttributeDimension(VertexAttribute.TexCoord3), Is.EqualTo(2));
            Assert.That(free.HasVertexAttribute(VertexAttribute.TexCoord3), Is.True);
            Assert.That(_warnings, Has.Count.EqualTo(1));
            Assert.That(_warnings[0], Does.Contain("already holds data"));
        }

        [Test]
        public void Bake_MeshWithoutNormals_LeavesItAndBakesTheOther()
        {
            Mesh bare = CreateBox(_boxSize, _boxCentre);
            bare.normals = null;
            Mesh whole = CreateBox(_boxSize, _boxCentre + Vector3.right * 3f);

            Bake(new OutlineBakeTarget(bare, Matrix4x4.identity), new OutlineBakeTarget(whole, Matrix4x4.identity));

            Assert.That(bare.HasVertexAttribute(VertexAttribute.TexCoord3), Is.False);
            Assert.That(whole.HasVertexAttribute(VertexAttribute.TexCoord3), Is.True);
            Assert.That(_warnings, Has.Count.EqualTo(1));
            Assert.That(_warnings[0], Does.Contain("no normals"));
        }

        [Test]
        public void Bake_MeshWithoutTangents_WritesTheWidthScaleOnly()
        {
            Mesh mesh = CreateBox(_boxSize, _boxCentre);
            mesh.tangents = null;

            Bake(mesh);

            foreach (Vector4 value in TestMeshes.GetOutlineData(mesh))
            {
                Assert.That((Vector3)value, Is.EqualTo(Vector3.zero));
                Assert.That(value.w, Is.LessThan(0f));
            }

            Assert.That(_warnings, Has.Count.EqualTo(1));
            Assert.That(_warnings[0], Does.Contain("no tangents"));
        }

        [Test]
        public void Bake_TooManyTrianglesInAll_BakesNothing()
        {
            Mesh first = Track(TestMeshes.CreateGrid(_gridQuadsPerSide));
            Mesh second = Track(TestMeshes.CreateGrid(_gridQuadsPerSide));

            string report = Bake(new OutlineBakeTarget(first, Matrix4x4.identity),
                new OutlineBakeTarget(second, Matrix4x4.Translate(Vector3.up)));

            Assert.That(first.HasVertexAttribute(VertexAttribute.TexCoord3), Is.False);
            Assert.That(second.HasVertexAttribute(VertexAttribute.TexCoord3), Is.False);
            Assert.That(_warnings, Has.Count.EqualTo(1));
            Assert.That(_warnings[0], Does.Contain("202500 triangles in all"));
            Assert.That(report, Does.Contain("202500 triangles in all"));
        }

        [Test]
        public void Bake_UnevenScale_Warns()
        {
            Mesh mesh = CreateBox(_boxSize, _boxCentre);

            Bake(new OutlineBakeTarget(mesh, Matrix4x4.Scale(new Vector3(1f, 2f, 1f))));

            Assert.That(mesh.HasVertexAttribute(VertexAttribute.TexCoord3), Is.True);
            Assert.That(_warnings, Has.Count.EqualTo(1));
            Assert.That(_warnings[0], Does.Contain("different amounts"));
        }

        [Test]
        public void Bake_ThinSlab_ScalesTheWidthDown()
        {
            Mesh mesh = CreateBox(new Vector3(1f, 0.004f, 1f), Vector3.zero);

            Bake(mesh);

            foreach (Vector4 value in TestMeshes.GetOutlineData(mesh))
            {
                Assert.That(-value.w, Is.LessThan(1f));
            }
        }

        [Test]
        public void Bake_BigCube_KeepsTheFullWidth()
        {
            Mesh mesh = CreateBox(Vector3.one, _boxCentre);

            Bake(mesh);

            foreach (Vector4 value in TestMeshes.GetOutlineData(mesh))
            {
                Assert.That(value.w, Is.EqualTo(-1f));
            }
        }

        [Test]
        public void Bake_SmallBoxCloseOverAPlate_MeasuresTheRoomBetweenTheMeshes()
        {
            var plateSize = new Vector3(2f, 0.1f, 2f);
            var plateCentre = new Vector3(0f, -0.05f, 0f);
            Vector3 boxSize = Vector3.one * 0.1f;
            Matrix4x4 boxToModel = Matrix4x4.Translate(new Vector3(0.03f, 0.054f, 0.07f));
            Mesh alone = CreateBox(boxSize, Vector3.zero);
            Mesh together = CreateBox(boxSize, Vector3.zero);
            Mesh plate = CreateBox(plateSize, plateCentre);

            Bake(new OutlineBakeTarget(alone, boxToModel));
            Bake(new OutlineBakeTarget(together, boxToModel), new OutlineBakeTarget(plate, Matrix4x4.identity));

            Assert.That(GetSmallestScale(alone), Is.EqualTo(1f));
            Assert.That(GetSmallestScale(together), Is.LessThan(1f));
        }

        [Test]
        public void Bake_InsideOutBox_BakesTheSameAsTheOrdinaryBox()
        {
            Mesh ordinary = CreateBox(_boxSize, _boxCentre);
            Mesh insideOut = CreateBox(_boxSize, _boxCentre);
            TurnTrianglesRound(insideOut);

            Bake(ordinary);
            Bake(insideOut);

            List<Vector4> expected = TestMeshes.GetOutlineData(ordinary);
            List<Vector4> actual = TestMeshes.GetOutlineData(insideOut);
            for (int vertex = 0; vertex < expected.Count; vertex++)
            {
                Assert.That(Vector4.Distance(actual[vertex], expected[vertex]), Is.LessThan(_valueTolerance),
                    $"vertex {vertex}");
            }
        }

        [Test]
        public void Bake_OrdinaryAndInsideOutBox_GivesBothOutwardDirections()
        {
            Vector3 otherCentre = _boxCentre + Vector3.right * 3f;
            Mesh ordinary = CreateBox(_boxSize, _boxCentre);
            Mesh insideOut = CreateBox(_boxSize, otherCentre);
            TurnTrianglesRound(insideOut);

            Bake(new OutlineBakeTarget(ordinary, Matrix4x4.identity),
                new OutlineBakeTarget(insideOut, Matrix4x4.identity));

            AssertCornerDirections(ordinary, Matrix4x4.identity);
            AssertCornerDirections(insideOut, Matrix4x4.identity, otherCentre);
        }

        // Half a side of a cube centred on the origin lies close to the boundary between two weld cells, so the
        // rounding of a matrix is enough to put one position into either.
        [TestCase(30f, 45f, 10f, 1.3f, -0.9f, 1.1f)]
        [TestCase(20f, -35f, 50f, 2.7f, 3.1f, -2.9f)]
        [TestCase(75f, 5f, -40f, -3.3f, 2.2f, 3.7f)]
        [TestCase(-15f, 110f, 65f, 2.1f, -3.6f, -2.4f)]
        public void Bake_CentredCubeCutIntoTwoMeshes_SharesTheDirectionsAtTheSeam(float angleX, float angleY,
            float angleZ, float moveX, float moveY, float moveZ)
        {
            Matrix4x4 meshToModel = Matrix4x4.TRS(new Vector3(moveX, moveY, moveZ),
                Quaternion.Euler(angleX, angleY, angleZ), Vector3.one);
            Mesh first = Track(TestMeshes.CreateBoxFaces(Vector3.one, Vector3.zero, 0, _halfOfTheFaces,
                Matrix4x4.identity));
            Mesh second = Track(TestMeshes.CreateBoxFaces(Vector3.one, Vector3.zero, _halfOfTheFaces,
                _halfOfTheFaces, meshToModel));

            Bake(new OutlineBakeTarget(first, Matrix4x4.identity), new OutlineBakeTarget(second, meshToModel));

            AssertCornerDirections(first, Matrix4x4.identity, Vector3.zero);
            AssertCornerDirections(second, meshToModel, Vector3.zero);
        }

        private Mesh CreateBox(Vector3 size, Vector3 centre)
        {
            return Track(TestMeshes.CreateBox(size, centre));
        }

        private Mesh Track(Mesh mesh)
        {
            _meshes.Add(mesh);
            return mesh;
        }

        private string Bake(Mesh mesh)
        {
            return Bake(new OutlineBakeTarget(mesh, Matrix4x4.identity));
        }

        private string Bake(params OutlineBakeTarget[] targets)
        {
            return OutlineBaker.Bake(targets, new OutlineBakeSettings(), _warnings);
        }

        private static void TurnTrianglesRound(Mesh mesh)
        {
            int[] triangles = mesh.triangles;
            for (int index = 0; index < triangles.Length; index += 3)
            {
                (triangles[index + 1], triangles[index + 2]) = (triangles[index + 2], triangles[index + 1]);
            }

            mesh.triangles = triangles;
        }

        private static Vector3 GetCornerDirection(Vector3 modelPosition)
        {
            return GetCornerDirection(modelPosition, _boxCentre);
        }

        // The direction at a corner of a box is the average of its three faces.
        private static Vector3 GetCornerDirection(Vector3 modelPosition, Vector3 boxCentre)
        {
            Vector3 offset = modelPosition - boxCentre;
            return new Vector3(Mathf.Sign(offset.x), Mathf.Sign(offset.y), Mathf.Sign(offset.z)).normalized;
        }

        private static void AssertCornerDirections(Mesh mesh, Matrix4x4 meshToModel)
        {
            AssertCornerDirections(mesh, meshToModel, _boxCentre);
        }

        private static void AssertCornerDirections(Mesh mesh, Matrix4x4 meshToModel, Vector3 boxCentre)
        {
            for (int vertex = 0; vertex < mesh.vertexCount; vertex++)
            {
                Vector3 expected = GetCornerDirection(meshToModel.MultiplyPoint3x4(mesh.vertices[vertex]), boxCentre);
                Vector3 actual = TestMeshes.DecodeOutlineDirection(mesh, vertex, meshToModel);

                Assert.That(Vector3.Angle(actual, expected), Is.LessThan(_angleTolerance), $"vertex {vertex}");
            }
        }

        private static float GetSmallestScale(Mesh mesh)
        {
            float smallest = float.MaxValue;
            foreach (Vector4 value in TestMeshes.GetOutlineData(mesh))
            {
                smallest = Mathf.Min(smallest, -value.w);
            }

            return smallest;
        }
    }
}
