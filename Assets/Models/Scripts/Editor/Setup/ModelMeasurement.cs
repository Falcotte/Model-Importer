using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace AngryKoala.Models
{
    /// <summary>
    /// Measures a model from its vertices. Renderer bounds are not used, because those of a skinned mesh are wider
    /// than the mesh.
    /// </summary>
    internal static class ModelMeasurement
    {
        public readonly struct Result
        {
            public Bounds Bounds { get; }
            public int MeshCount { get; }
            public int VertexCount { get; }
            public int TriangleCount { get; }
            public int BoneCount { get; }
            public int MaterialSlotCount { get; }

            public Result(Bounds bounds, int meshCount, int vertexCount, int triangleCount, int boneCount,
                int materialSlotCount)
            {
                Bounds = bounds;
                MeshCount = meshCount;
                VertexCount = vertexCount;
                TriangleCount = triangleCount;
                BoneCount = boneCount;
                MaterialSlotCount = materialSlotCount;
            }
        }

        private const string _holderName = "ModelMeasurement";
        private const int _cornersPerTriangle = 3;

        public static Result Measure(GameObject modelAsset)
        {
            if (modelAsset == null)
            {
                throw new ArgumentNullException(nameof(modelAsset));
            }

            var holder = new GameObject(_holderName) { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                GameObject instance = Object.Instantiate(modelAsset, holder.transform, false);
                foreach (Transform transform in instance.GetComponentsInChildren<Transform>(true))
                {
                    transform.gameObject.hideFlags = HideFlags.HideAndDontSave;
                }

                return MeasureUnder(holder.transform);
            }
            finally
            {
                Object.DestroyImmediate(holder);
            }
        }

        /// <summary>
        /// Measures everything below root, in the space of root.
        /// </summary>
        public static Result MeasureUnder(Transform root)
        {
            if (root == null)
            {
                throw new ArgumentNullException(nameof(root));
            }

            var bounds = new Bounds();
            var bones = new HashSet<Transform>();
            bool hasPoint = false;
            int meshCount = 0;
            int vertexCount = 0;
            int triangleCount = 0;
            int materialSlotCount = 0;

            foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                Mesh mesh = GetMesh(renderer);
                if (mesh == null)
                {
                    continue;
                }

                meshCount++;
                vertexCount += mesh.vertexCount;
                triangleCount += CountTriangles(mesh);
                materialSlotCount += renderer.sharedMaterials.Length;

                if (renderer is SkinnedMeshRenderer skinnedRenderer)
                {
                    foreach (Transform bone in skinnedRenderer.bones)
                    {
                        if (bone != null)
                        {
                            bones.Add(bone);
                        }
                    }
                }

                Matrix4x4 meshToRoot = root.worldToLocalMatrix * renderer.transform.localToWorldMatrix;
                foreach (Vector3 vertex in GetShownVertices(renderer, mesh))
                {
                    Vector3 point = meshToRoot.MultiplyPoint3x4(vertex);
                    if (hasPoint)
                    {
                        bounds.Encapsulate(point);
                    }
                    else
                    {
                        bounds = new Bounds(point, Vector3.zero);
                        hasPoint = true;
                    }
                }
            }

            return new Result(bounds, meshCount, vertexCount, triangleCount, bones.Count, materialSlotCount);
        }

        private static Mesh GetMesh(Renderer renderer)
        {
            switch (renderer)
            {
                case SkinnedMeshRenderer skinnedRenderer:
                    return skinnedRenderer.sharedMesh;
                case MeshRenderer meshRenderer:
                    return meshRenderer.TryGetComponent(out MeshFilter meshFilter) ? meshFilter.sharedMesh : null;
                default:
                    return null;
            }
        }

        // A skinned mesh is shown where its bones put it, which need not be where its own vertices are.
        private static Vector3[] GetShownVertices(Renderer renderer, Mesh mesh)
        {
            if (renderer is not SkinnedMeshRenderer skinnedRenderer)
            {
                return mesh.vertices;
            }

            var baked = new Mesh { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                skinnedRenderer.BakeMesh(baked, true);
                return baked.vertices;
            }
            finally
            {
                Object.DestroyImmediate(baked);
            }
        }

        private static int CountTriangles(Mesh mesh)
        {
            int count = 0;
            for (int subMesh = 0; subMesh < mesh.subMeshCount; subMesh++)
            {
                if (mesh.GetTopology(subMesh) == MeshTopology.Triangles)
                {
                    count += (int)mesh.GetIndexCount(subMesh) / _cornersPerTriangle;
                }
            }

            return count;
        }
    }
}
