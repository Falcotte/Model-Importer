using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace AngryKoala.Models.Tests
{
    /// <summary>
    /// Meshes built in code. The meshes are not assets: whoever makes one destroys it.
    /// </summary>
    internal static class TestMeshes
    {
        public const int BoxFaceCount = 6;

        private static readonly Vector3[] _faceNormals =
        {
            Vector3.right, Vector3.up, Vector3.forward, Vector3.left, Vector3.down, Vector3.back
        };

        private static readonly Vector3[] _faceTangents =
        {
            Vector3.forward, Vector3.right, Vector3.right, Vector3.back, Vector3.right, Vector3.left
        };

        public static Mesh CreateBox(Vector3 size, Vector3 centre)
        {
            return CreateBoxFaces(size, centre, 0, BoxFaceCount, Matrix4x4.identity);
        }

        /// <summary>
        /// Some faces of a box with hard edges, four vertices each. Size and centre say where the box stands in the
        /// model; the mesh data is such that meshToModel puts it there.
        /// </summary>
        public static Mesh CreateBoxFaces(Vector3 size, Vector3 centre, int firstFace, int faceCount,
            Matrix4x4 meshToModel)
        {
            var positions = new List<Vector3>();
            var normals = new List<Vector3>();
            var tangents = new List<Vector4>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();

            Matrix4x4 modelToMesh = meshToModel.inverse;
            Matrix4x4 normalToMesh = meshToModel.transpose;
            bool isMirrored = meshToModel.determinant < 0f;
            Vector3 half = size * 0.5f;

            for (int face = firstFace; face < firstFace + faceCount; face++)
            {
                Vector3 normal = _faceNormals[face];
                Vector3 tangent = _faceTangents[face];
                Vector3 upward = Vector3.Cross(tangent, normal);
                Vector3[] corners =
                {
                    normal - tangent - upward, normal - tangent + upward, normal + tangent + upward,
                    normal + tangent - upward
                };
                Vector2[] cornerUVs = { new(0f, 0f), new(0f, 1f), new(1f, 1f), new(1f, 0f) };
                int first = positions.Count;

                for (int corner = 0; corner < corners.Length; corner++)
                {
                    positions.Add(modelToMesh.MultiplyPoint3x4(centre + Vector3.Scale(corners[corner], half)));
                    normals.Add(normalToMesh.MultiplyVector(normal).normalized);
                    Vector3 meshTangent = modelToMesh.MultiplyVector(tangent).normalized;
                    tangents.Add(new Vector4(meshTangent.x, meshTangent.y, meshTangent.z, isMirrored ? 1f : -1f));
                    uvs.Add(cornerUVs[corner]);
                }

                // A mirrored mesh has its own triangles the right way round, so they are wound the other way here.
                triangles.AddRange(isMirrored
                    ? new[] { first, first + 2, first + 1, first, first + 3, first + 2 }
                    : new[] { first, first + 1, first + 2, first, first + 2, first + 3 });
            }

            var mesh = new Mesh { name = "Box", hideFlags = HideFlags.HideAndDontSave };
            mesh.SetVertices(positions);
            mesh.SetNormals(normals);
            mesh.SetTangents(tangents);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            return mesh;
        }

        public static Mesh CreateGrid(int quadsPerSide)
        {
            int verticesPerSide = quadsPerSide + 1;
            var positions = new Vector3[verticesPerSide * verticesPerSide];
            var normals = new Vector3[positions.Length];
            var triangles = new int[quadsPerSide * quadsPerSide * 6];

            for (int row = 0; row < verticesPerSide; row++)
            {
                for (int column = 0; column < verticesPerSide; column++)
                {
                    int vertex = row * verticesPerSide + column;
                    positions[vertex] = new Vector3(column, 0f, row) / quadsPerSide;
                    normals[vertex] = Vector3.up;
                }
            }

            int index = 0;
            for (int row = 0; row < quadsPerSide; row++)
            {
                for (int column = 0; column < quadsPerSide; column++)
                {
                    int first = row * verticesPerSide + column;
                    int above = first + verticesPerSide;
                    triangles[index++] = first;
                    triangles[index++] = above;
                    triangles[index++] = above + 1;
                    triangles[index++] = first;
                    triangles[index++] = above + 1;
                    triangles[index++] = first + 1;
                }
            }

            var mesh = new Mesh
            {
                name = "Grid", hideFlags = HideFlags.HideAndDontSave, indexFormat = IndexFormat.UInt32
            };
            mesh.vertices = positions;
            mesh.normals = normals;
            mesh.triangles = triangles;
            return mesh;
        }

        public static List<Vector4> GetOutlineData(Mesh mesh)
        {
            var data = new List<Vector4>();
            mesh.GetUVs(OutlineBaker.OutlineChannel, data);
            return data;
        }

        /// <summary>
        /// The outline direction of a vertex in model space, put together as the Outline pass of the toon shader
        /// does in mesh space and then taken into the model like a normal.
        /// </summary>
        public static Vector3 DecodeOutlineDirection(Mesh mesh, int vertex, Matrix4x4 meshToModel)
        {
            Vector4 data = GetOutlineData(mesh)[vertex];
            Vector4 tangent = mesh.tangents[vertex];
            Vector3 normalDirection = mesh.normals[vertex].normalized;
            Vector3 tangentDirection = new Vector3(tangent.x, tangent.y, tangent.z).normalized;
            Vector3 bitangent = Vector3.Cross(normalDirection, tangentDirection) * tangent.w;
            Vector3 direction = tangentDirection * data.x + bitangent * data.y + normalDirection * data.z;
            return meshToModel.inverse.transpose.MultiplyVector(direction).normalized;
        }
    }
}
