using System;
using UnityEngine;

namespace AngryKoala.Models
{
    /// <summary>
    /// A mesh to bake outline data into, and where it stands in its model.
    /// </summary>
    internal sealed class OutlineBakeTarget
    {
        public Mesh Mesh { get; }
        public Matrix4x4 MeshToModel { get; }

        public OutlineBakeTarget(Mesh mesh, Matrix4x4 meshToModel)
        {
            if (mesh == null)
            {
                throw new ArgumentNullException(nameof(mesh));
            }

            Mesh = mesh;
            MeshToModel = meshToModel;
        }
    }
}
