using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;

namespace AngryKoala.Models
{
    /// <summary>
    /// Writes what the outline pass needs into a spare UV channel of the meshes of a model. For every vertex that is
    /// a normal that is the same for all vertices at one position (xyz, as amounts of the vertex's tangent,
    /// bitangent and normal, so that it follows the bones; all zero means "use the vertex normal"), and minus a
    /// width scale (w, always negative) that thins the line where the model is thin or where another part of it is
    /// close. All meshes are baked in the one space of the model.
    /// </summary>
    internal static class OutlineBaker
    {
        public const int OutlineChannel = 3;

        private const float _weldCellFraction = 1e-5f;
        private const float _smallestCellSize = 1e-9f;

        // As a share of a weld cell. The same place reached through the matrices of two meshes differs by rounding
        // and can fall into two cells; positions this close over a cell boundary are welded all the same.
        private const float _weldToleranceCells = 0.05f;
        private const float _coneAngle = 35f;
        private const int _coneRayCount = 4;
        private const float _sideAxisAlignmentLimit = 0.9f;
        private const float _rayStartFraction = 0.02f;
        private const float _rangeMargin = 1.05f;
        private const float _smallestArea = 1e-20f;
        private const float _smallestBasisSquaredLength = 0.1f;
        private const float _smallestNormalAgreement = 0.2f;
        private const float _smallestBakedScale = 0.001f;
        private const float _normalReportAngle = 1f;
        private const float _intersectionTolerance = 1e-14f;
        private const float _quarterScale = 0.25f;
        private const float _halfScale = 0.5f;
        private const float _nearlyFullScale = 0.999f;
        private const float _gridResolution = 128f;
        private const long _largestCellInsertionCount = 4000000;
        private const int _largestTriangleCount = 200000;
        private const float _axisLengthTolerance = 0.01f;
        private const int _cornersPerTriangle = 3;

        public static string Bake(IReadOnlyList<OutlineBakeTarget> targets, OutlineBakeSettings settings,
            List<string> warnings)
        {
            if (targets == null)
            {
                throw new ArgumentNullException(nameof(targets));
            }

            if (settings == null)
            {
                throw new ArgumentNullException(nameof(settings));
            }

            if (warnings == null)
            {
                throw new ArgumentNullException(nameof(warnings));
            }

            Stopwatch stopwatch = Stopwatch.StartNew();
            var report = new StringBuilder();
            var parts = new List<MeshPart>();
            var positions = new List<Vector3>();
            var triangles = new List<int>();

            foreach (OutlineBakeTarget target in targets)
            {
                if (TryAddPart(target, positions, triangles, report, warnings, out MeshPart part))
                {
                    parts.Add(part);
                }
            }

            if (parts.Count == 0)
            {
                return report.ToString();
            }

            int triangleCount = triangles.Count / _cornersPerTriangle;
            if (triangleCount > _largestTriangleCount)
            {
                string message = $"outline bake skipped, the meshes have {triangleCount} triangles in all and the " +
                                 $"largest model baked has {_largestTriangleCount}";
                report.AppendLine(message);
                warnings.Add(message);
                return report.ToString();
            }

            Vector3[] allPositions = positions.ToArray();
            var pointTriangleList = new List<int>(triangles.Count);
            Bounds bounds = GeometryUtility.CalculateBounds(allPositions, Matrix4x4.identity);
            int[] points = WeldByPosition(allPositions, bounds, out int pointCount);
            var pointPositions = new Vector3[pointCount];
            foreach (MeshPart part in parts)
            {
                for (int vertex = 0; vertex < part.Normals.Length; vertex++)
                {
                    pointPositions[points[part.FirstVertex + vertex]] = allPositions[part.FirstVertex + vertex];
                }

                part.FirstPointTriangle = pointTriangleList.Count;
                AddPointTriangles(triangles, part.FirstTriangleIndex, part.TriangleCount, points, pointTriangleList);
                part.PointTriangleEnd = pointTriangleList.Count;
            }

            int[] pointTriangles = pointTriangleList.ToArray();
            float[] windingSigns = ComputeWindingSigns(parts, points, pointPositions, pointTriangles);
            Vector3[] pointNormals = ComputePointNormals(parts, windingSigns, pointPositions, pointTriangles,
                out bool[] isReliable);
            float[] scales = ComputeWidthScales(pointPositions, pointNormals, isReliable, pointTriangles, bounds,
                settings);
            SmoothDownwards(scales, pointTriangles, settings.SmoothingPasses);

            int unreliablePoints = 0;
            foreach (bool reliable in isReliable)
            {
                if (!reliable)
                {
                    unreliablePoints++;
                }
            }

            foreach (MeshPart part in parts)
            {
                report.AppendLine(WritePart(part, points, pointNormals, isReliable, scales));

                if (!part.HasTangents)
                {
                    warnings.Add($"mesh '{part.Mesh.name}': no tangents, so only the outline width scale is of use");
                }
            }

            report.AppendLine(
                $"all baked meshes: {allPositions.Length} vertices at {pointCount} positions, " +
                $"{pointTriangles.Length / _cornersPerTriangle} triangles; positions without a reliable outline " +
                $"normal {unreliablePoints}; width scale {DescribeScales(scales)}; {stopwatch.ElapsedMilliseconds} ms");

            return report.ToString();
        }

        // Adds the mesh of a target to the shared lists, in model space. A mesh that cannot be baked is left out.
        private static bool TryAddPart(OutlineBakeTarget target, List<Vector3> positions, List<int> triangles,
            StringBuilder report, List<string> warnings, out MeshPart part)
        {
            part = null;
            Mesh mesh = target.Mesh;

            if (mesh.HasVertexAttribute(VertexAttribute.TexCoord3))
            {
                Skip($"mesh '{mesh.name}': skipped, UV channel {OutlineChannel} already holds data", report,
                    warnings);
                return false;
            }

            Vector3[] meshPositions = mesh.vertices;
            Vector3[] normals = mesh.normals;
            Vector4[] tangents = mesh.tangents;

            if (meshPositions.Length == 0 || normals.Length != meshPositions.Length)
            {
                Skip($"mesh '{mesh.name}': skipped, it has no normals", report, warnings);
                return false;
            }

            int[] meshTriangles = CollectTriangleIndices(mesh, out int skippedSubMeshes);
            if (meshTriangles.Length < _cornersPerTriangle)
            {
                Skip($"mesh '{mesh.name}': skipped, it has no triangle sub mesh ({skippedSubMeshes} sub meshes " +
                     "of another topology)", report, warnings);
                return false;
            }

            bool hasTangents = tangents.Length == meshPositions.Length;
            Matrix4x4 meshToModel = target.MeshToModel;

            // Left untouched for the identity, so that no rounding changes what a single unscaled mesh bakes.
            if (meshToModel != Matrix4x4.identity)
            {
                if (IsScaledUnevenly(meshToModel))
                {
                    warnings.Add($"mesh '{mesh.name}': it is scaled by different amounts along its axes, so the " +
                                 "outline can be wrong");
                }

                TransformToModel(meshToModel, meshPositions, normals, hasTangents ? tangents : null, meshTriangles);
            }

            int firstVertex = positions.Count;
            int firstTriangleIndex = triangles.Count;
            positions.AddRange(meshPositions);
            foreach (int index in meshTriangles)
            {
                triangles.Add(firstVertex + index);
            }

            part = new MeshPart(mesh, firstVertex, firstTriangleIndex, normals, tangents, hasTangents,
                meshTriangles.Length / _cornersPerTriangle, skippedSubMeshes);
            return true;
        }

        private static void Skip(string message, StringBuilder report, List<string> warnings)
        {
            report.AppendLine(message);
            warnings.Add(message);
        }

        private static void TransformToModel(Matrix4x4 meshToModel, Vector3[] positions, Vector3[] normals,
            Vector4[] tangents, int[] triangles)
        {
            Matrix4x4 normalToModel = meshToModel.inverse.transpose;
            for (int vertex = 0; vertex < positions.Length; vertex++)
            {
                positions[vertex] = meshToModel.MultiplyPoint3x4(positions[vertex]);
                normals[vertex] = normalToModel.MultiplyVector(normals[vertex]).normalized;
            }

            bool isMirrored = meshToModel.determinant < 0f;

            if (tangents != null)
            {
                // The shader builds the bitangent in mesh space, so a mirroring turns it against the one that
                // normal and tangent give in model space. The sign in w says so here.
                float handedness = isMirrored ? -1f : 1f;
                for (int vertex = 0; vertex < tangents.Length; vertex++)
                {
                    Vector4 tangent = tangents[vertex];
                    Vector3 direction = meshToModel.MultiplyVector(new Vector3(tangent.x, tangent.y, tangent.z))
                        .normalized;
                    tangents[vertex] = new Vector4(direction.x, direction.y, direction.z, tangent.w * handedness);
                }
            }

            if (!isMirrored)
            {
                return;
            }

            // A mirroring turns the triangles inside out; this keeps their faces on the same side.
            for (int index = 0; index < triangles.Length; index += _cornersPerTriangle)
            {
                (triangles[index + 1], triangles[index + 2]) = (triangles[index + 2], triangles[index + 1]);
            }
        }

        private static bool IsScaledUnevenly(Matrix4x4 meshToModel)
        {
            float first = ((Vector3)meshToModel.GetColumn(0)).magnitude;
            float second = ((Vector3)meshToModel.GetColumn(1)).magnitude;
            float third = ((Vector3)meshToModel.GetColumn(2)).magnitude;
            float largest = Mathf.Max(first, second, third);
            float smallest = Mathf.Min(first, second, third);
            return largest - smallest > largest * _axisLengthTolerance;
        }

        private static string WritePart(MeshPart part, int[] points, Vector3[] pointNormals, bool[] isReliable,
            float[] scales)
        {
            int vertexCount = part.Normals.Length;
            var data = new List<Vector4>(vertexCount);
            int changedNormals = 0;
            int basisFallbacks = 0;

            for (int vertex = 0; vertex < vertexCount; vertex++)
            {
                int point = points[part.FirstVertex + vertex];
                Vector3 encoded = Vector3.zero;

                if (isReliable[point])
                {
                    if (part.HasTangents)
                    {
                        encoded = EncodeInTangentSpace(pointNormals[point], part.Normals[vertex],
                            part.Tangents[vertex]);
                        if (encoded == Vector3.zero)
                        {
                            basisFallbacks++;
                        }
                    }

                    if (Vector3.Angle(pointNormals[point], part.Normals[vertex]) > _normalReportAngle)
                    {
                        changedNormals++;
                    }
                }

                // Never zero: a negative w is what tells baked data from an ordinary UV set.
                float bakedScale = -Mathf.Max(scales[point], _smallestBakedScale);
                data.Add(new Vector4(encoded.x, encoded.y, encoded.z, bakedScale));
            }

            part.Mesh.SetUVs(OutlineChannel, data);

            return $"mesh '{part.Mesh.name}': {vertexCount} vertices, {part.TriangleCount} triangles, " +
                   $"{part.SkippedSubMeshes} sub meshes skipped as not triangles; outline normal differs from the " +
                   $"vertex normal on {changedNormals} vertices; tangents {part.HasTangents}, vertices without a " +
                   $"usable tangent basis {basisFallbacks}";
        }

        // Gives every vertex the number of the position it is at, so that vertices split at one place count as one.
        private static int[] WeldByPosition(Vector3[] positions, Bounds bounds, out int pointCount)
        {
            float cellSize = Mathf.Max(bounds.size.magnitude * _weldCellFraction, _smallestCellSize);
            var cells = new Dictionary<Vector3Int, int>();
            var pointOrigins = new List<Vector3>();
            var points = new int[positions.Length];

            for (int vertex = 0; vertex < positions.Length; vertex++)
            {
                Vector3 position = positions[vertex];
                var cell = new Vector3Int(
                    Mathf.RoundToInt(position.x / cellSize),
                    Mathf.RoundToInt(position.y / cellSize),
                    Mathf.RoundToInt(position.z / cellSize));

                if (!cells.TryGetValue(cell, out int point))
                {
                    if (!TryFindNearbyPoint(position, cell, cellSize, cells, pointOrigins, out point))
                    {
                        point = pointOrigins.Count;
                        pointOrigins.Add(position);
                    }

                    // Also when joined to a neighbour, so that all positions of one cell stay one point.
                    cells.Add(cell, point);
                }

                points[vertex] = point;
            }

            pointCount = pointOrigins.Count;
            return points;
        }

        // The nearest point of a neighbouring cell that lies within the weld tolerance of position.
        private static bool TryFindNearbyPoint(Vector3 position, Vector3Int cell, float cellSize,
            Dictionary<Vector3Int, int> cells, List<Vector3> pointOrigins, out int point)
        {
            point = 0;
            float tolerance = cellSize * _weldToleranceCells;
            float nearest = tolerance * tolerance;
            bool isFound = false;
            var reach = new Vector3(tolerance, tolerance, tolerance);
            Vector3 lowest = (position - reach) / cellSize;
            Vector3 highest = (position + reach) / cellSize;

            for (int cellX = Mathf.RoundToInt(lowest.x); cellX <= Mathf.RoundToInt(highest.x); cellX++)
            {
                for (int cellY = Mathf.RoundToInt(lowest.y); cellY <= Mathf.RoundToInt(highest.y); cellY++)
                {
                    for (int cellZ = Mathf.RoundToInt(lowest.z); cellZ <= Mathf.RoundToInt(highest.z); cellZ++)
                    {
                        var neighbour = new Vector3Int(cellX, cellY, cellZ);
                        if (neighbour == cell || !cells.TryGetValue(neighbour, out int candidate))
                        {
                            continue;
                        }

                        float squaredDistance = (pointOrigins[candidate] - position).sqrMagnitude;
                        if (squaredDistance <= nearest)
                        {
                            nearest = squaredDistance;
                            point = candidate;
                            isFound = true;
                        }
                    }
                }
            }

            return isFound;
        }

        // The vertex indices of all sub meshes made of triangles; sub meshes of lines or points are left out.
        private static int[] CollectTriangleIndices(Mesh mesh, out int skippedSubMeshes)
        {
            var indices = new List<int>();
            skippedSubMeshes = 0;

            for (int subMesh = 0; subMesh < mesh.subMeshCount; subMesh++)
            {
                if (mesh.GetTopology(subMesh) != MeshTopology.Triangles)
                {
                    skippedSubMeshes++;
                    continue;
                }

                indices.AddRange(mesh.GetIndices(subMesh, true));
            }

            return indices.ToArray();
        }

        // The triangles of one mesh by position; those with two corners at one position are left out.
        private static void AddPointTriangles(List<int> triangles, int firstIndex, int triangleCount, int[] points,
            List<int> result)
        {
            int endIndex = firstIndex + triangleCount * _cornersPerTriangle;
            for (int index = firstIndex; index < endIndex; index += _cornersPerTriangle)
            {
                int first = points[triangles[index]];
                int second = points[triangles[index + 1]];
                int third = points[triangles[index + 2]];

                if (first != second && second != third && first != third)
                {
                    result.Add(first);
                    result.Add(second);
                    result.Add(third);
                }
            }
        }

        // -1 for a mesh that is inside out: most of its positions have triangles that face against its vertex
        // normals. Each mesh is judged by its own triangles and normals, so that one such mesh among ordinary ones
        // is turned round as well.
        private static float[] ComputeWindingSigns(List<MeshPart> parts, int[] points, Vector3[] pointPositions,
            int[] pointTriangles)
        {
            var signs = new float[parts.Count];
            var faceNormalSums = new Vector3[pointPositions.Length];
            var vertexNormalSums = new Vector3[pointPositions.Length];
            var totalWeights = new float[pointPositions.Length];
            var partPoints = new HashSet<int>();

            for (int partIndex = 0; partIndex < parts.Count; partIndex++)
            {
                MeshPart part = parts[partIndex];
                partPoints.Clear();

                for (int vertex = 0; vertex < part.Normals.Length; vertex++)
                {
                    int point = points[part.FirstVertex + vertex];
                    if (partPoints.Add(point))
                    {
                        faceNormalSums[point] = Vector3.zero;
                        vertexNormalSums[point] = Vector3.zero;
                    }

                    vertexNormalSums[point] += part.Normals[vertex];
                }

                AccumulateFaceNormals(part, 1f, pointPositions, pointTriangles, faceNormalSums, totalWeights);

                int agreeing = 0;
                int opposing = 0;
                foreach (int point in partPoints)
                {
                    float agreement = Vector3.Dot(faceNormalSums[point], vertexNormalSums[point]);
                    if (agreement > 0f)
                    {
                        agreeing++;
                    }
                    else if (agreement < 0f)
                    {
                        opposing++;
                    }
                }

                signs[partIndex] = opposing > agreeing ? -1f : 1f;
            }

            return signs;
        }

        // Adds the normals of the triangles of one mesh, times sign, to their positions.
        private static void AccumulateFaceNormals(MeshPart part, float sign, Vector3[] pointPositions,
            int[] pointTriangles, Vector3[] normalSums, float[] totalWeights)
        {
            for (int index = part.FirstPointTriangle; index < part.PointTriangleEnd; index += _cornersPerTriangle)
            {
                int first = pointTriangles[index];
                int second = pointTriangles[index + 1];
                int third = pointTriangles[index + 2];
                Vector3 firstCorner = pointPositions[first];
                Vector3 secondCorner = pointPositions[second];
                Vector3 thirdCorner = pointPositions[third];

                Vector3 faceNormal = Vector3.Cross(secondCorner - firstCorner, thirdCorner - firstCorner);
                float squaredArea = faceNormal.sqrMagnitude;
                if (squaredArea < _smallestArea)
                {
                    continue;
                }

                faceNormal /= Mathf.Sqrt(squaredArea);
                faceNormal *= sign;
                float firstAngle = Vector3.Angle(secondCorner - firstCorner, thirdCorner - firstCorner);
                float secondAngle = Vector3.Angle(thirdCorner - secondCorner, firstCorner - secondCorner);
                float thirdAngle = Vector3.Angle(firstCorner - thirdCorner, secondCorner - thirdCorner);

                normalSums[first] += faceNormal * firstAngle;
                normalSums[second] += faceNormal * secondAngle;
                normalSums[third] += faceNormal * thirdAngle;
                totalWeights[first] += firstAngle;
                totalWeights[second] += secondAngle;
                totalWeights[third] += thirdAngle;
            }
        }

        // The normal of a position is the average of the normals of the triangles round it, each weighted by its
        // angle at that position, so that hard edges, UV seams and uneven triangle sizes do not tilt it. Where the
        // triangles face against each other (both sides of a sheet) the average says nothing: the position is then
        // marked as not reliable and its normal left at zero.
        private static Vector3[] ComputePointNormals(List<MeshPart> parts, float[] windingSigns,
            Vector3[] pointPositions, int[] pointTriangles, out bool[] isReliable)
        {
            var result = new Vector3[pointPositions.Length];
            var totalWeights = new float[pointPositions.Length];

            for (int partIndex = 0; partIndex < parts.Count; partIndex++)
            {
                AccumulateFaceNormals(parts[partIndex], windingSigns[partIndex], pointPositions, pointTriangles,
                    result, totalWeights);
            }

            isReliable = new bool[result.Length];
            for (int point = 0; point < result.Length; point++)
            {
                Vector3 normal = result[point];
                float length = normal.magnitude;
                isReliable[point] = totalWeights[point] > 0f
                                    && length >= totalWeights[point] * _smallestNormalAgreement;
                result[point] = isReliable[point] ? normal / length : Vector3.zero;
            }

            return result;
        }

        private static float[] ComputeWidthScales(Vector3[] pointPositions, Vector3[] pointNormals,
            bool[] isReliable, int[] pointTriangles, Bounds bounds, OutlineBakeSettings settings)
        {
            var scales = new float[pointPositions.Length];
            for (int point = 0; point < scales.Length; point++)
            {
                scales[point] = 1f;
            }

            bool testThickness = settings.ThicknessFactor > 0f;
            bool testClearance = settings.ClearanceFactor > 0f;

            if (!testThickness && !testClearance)
            {
                return scales;
            }

            float smallestFactor = Mathf.Min(
                testThickness ? settings.ThicknessFactor : float.MaxValue,
                testClearance ? settings.ClearanceFactor : float.MaxValue);
            float range = settings.ReferenceWidth / smallestFactor * _rangeMargin;
            float start = settings.ReferenceWidth * _rayStartFraction;
            var grid = new TriangleGrid(pointPositions, pointTriangles, bounds, range);

            for (int point = 0; point < scales.Length; point++)
            {
                if (!isReliable[point])
                {
                    continue;
                }

                Vector3 position = pointPositions[point];
                Vector3 normal = pointNormals[point];
                float limit = float.MaxValue;

                if (testClearance)
                {
                    float clearance = grid.CastCone(position, normal, start, range, point);
                    limit = Mathf.Min(limit, clearance * settings.ClearanceFactor);
                }

                if (testThickness)
                {
                    float thickness = grid.CastCone(position, -normal, start, range, point);
                    limit = Mathf.Min(limit, thickness * settings.ThicknessFactor);
                }

                scales[point] = Mathf.Clamp(limit / settings.ReferenceWidth, settings.SmallestScale, 1f);
            }

            return scales;
        }

        // Lets a narrow place pull its neighbours down, so that the line thins gradually, and never widens a place
        // beyond what was measured for it.
        private static void SmoothDownwards(float[] scales, int[] pointTriangles, int passes)
        {
            var sums = new float[scales.Length];
            var counts = new int[scales.Length];

            for (int pass = 0; pass < passes; pass++)
            {
                for (int point = 0; point < scales.Length; point++)
                {
                    sums[point] = scales[point];
                    counts[point] = 1;
                }

                for (int index = 0; index < pointTriangles.Length; index += _cornersPerTriangle)
                {
                    int first = pointTriangles[index];
                    int second = pointTriangles[index + 1];
                    int third = pointTriangles[index + 2];

                    sums[first] += scales[second] + scales[third];
                    sums[second] += scales[first] + scales[third];
                    sums[third] += scales[first] + scales[second];
                    counts[first] += 2;
                    counts[second] += 2;
                    counts[third] += 2;
                }

                for (int point = 0; point < scales.Length; point++)
                {
                    scales[point] = Mathf.Min(scales[point], sums[point] / counts[point]);
                }
            }
        }

        // Writes the outline normal as amounts of the vertex's own tangent, bitangent and normal. The shader puts
        // it together again from those three after skinning, which keeps it right on an animated mesh. Returns
        // zero when the vertex has no usable tangent basis; the shader then uses the vertex normal.
        private static Vector3 EncodeInTangentSpace(Vector3 outlineNormal, Vector3 normal, Vector4 tangent)
        {
            Vector3 normalDirection = normal.normalized;
            Vector3 tangentDirection = new Vector3(tangent.x, tangent.y, tangent.z).normalized;
            Vector3 normalCrossTangent = Vector3.Cross(normalDirection, tangentDirection);

            if (normalCrossTangent.sqrMagnitude < _smallestBasisSquaredLength || tangent.w == 0f)
            {
                return Vector3.zero;
            }

            Vector3 bitangent = normalCrossTangent * tangent.w;
            Vector3 bitangentCrossNormal = Vector3.Cross(bitangent, normalDirection);
            float determinant = Vector3.Dot(tangentDirection, bitangentCrossNormal);

            return new Vector3(
                Vector3.Dot(outlineNormal, bitangentCrossNormal) / determinant,
                Vector3.Dot(outlineNormal, Vector3.Cross(normalDirection, tangentDirection)) / determinant,
                Vector3.Dot(outlineNormal, Vector3.Cross(tangentDirection, bitangent)) / determinant);
        }

        private static string DescribeScales(float[] scales)
        {
            int belowQuarter = 0;
            int belowHalf = 0;
            int belowFull = 0;
            foreach (float scale in scales)
            {
                if (scale < _quarterScale)
                {
                    belowQuarter++;
                }
                else if (scale < _halfScale)
                {
                    belowHalf++;
                }
                else if (scale < _nearlyFullScale)
                {
                    belowFull++;
                }
            }

            int full = scales.Length - belowQuarter - belowHalf - belowFull;
            return $"under 0.25: {belowQuarter}, 0.25 to 0.5: {belowHalf}, 0.5 to 1: {belowFull}, full: {full}";
        }

        // One mesh that is being baked, with its normals and tangents in model space.
        private sealed class MeshPart
        {
            public Mesh Mesh { get; }
            public int FirstVertex { get; }
            public int FirstTriangleIndex { get; }
            public int FirstPointTriangle { get; set; }
            public int PointTriangleEnd { get; set; }
            public Vector3[] Normals { get; }
            public Vector4[] Tangents { get; }
            public bool HasTangents { get; }
            public int TriangleCount { get; }
            public int SkippedSubMeshes { get; }

            public MeshPart(Mesh mesh, int firstVertex, int firstTriangleIndex, Vector3[] normals, Vector4[] tangents,
                bool hasTangents, int triangleCount, int skippedSubMeshes)
            {
                Mesh = mesh;
                FirstVertex = firstVertex;
                FirstTriangleIndex = firstTriangleIndex;
                Normals = normals;
                Tangents = tangents;
                HasTangents = hasTangents;
                TriangleCount = triangleCount;
                SkippedSubMeshes = skippedSubMeshes;
            }
        }

        // The triangles of the meshes sorted into cubes at least the size of the longest ray, so that a short ray
        // only has to be tested against the triangles near it. The cubes grow where small ones would cost too much
        // memory.
        private sealed class TriangleGrid
        {
            private readonly Dictionary<Vector3Int, List<int>> _cells = new();
            private readonly Vector3[] _pointPositions;
            private readonly int[] _pointTriangles;
            private readonly Vector3 _gridOrigin;
            private readonly float _cellSize;

            public TriangleGrid(Vector3[] pointPositions, int[] pointTriangles, Bounds bounds, float rayLength)
            {
                _pointPositions = pointPositions;
                _pointTriangles = pointTriangles;
                _gridOrigin = bounds.min;
                _cellSize = Mathf.Max(rayLength, bounds.size.magnitude / _gridResolution, _smallestCellSize);

                while (CountCellInsertions() > _largestCellInsertionCount)
                {
                    _cellSize *= 2f;
                }

                for (int index = 0; index < pointTriangles.Length; index += _cornersPerTriangle)
                {
                    GetTriangleCells(index, out Vector3Int lowest, out Vector3Int highest);

                    for (int cellX = lowest.x; cellX <= highest.x; cellX++)
                    {
                        for (int cellY = lowest.y; cellY <= highest.y; cellY++)
                        {
                            for (int cellZ = lowest.z; cellZ <= highest.z; cellZ++)
                            {
                                var cell = new Vector3Int(cellX, cellY, cellZ);
                                if (!_cells.TryGetValue(cell, out List<int> cellTriangles))
                                {
                                    cellTriangles = new List<int>();
                                    _cells.Add(cell, cellTriangles);
                                }

                                cellTriangles.Add(index);
                            }
                        }
                    }
                }
            }

            // The shortest distance at which a ray along direction, or one of a few rays tilted away from it, meets
            // a triangle that does not touch ignoredPoint. Infinity when none does within range.
            public float CastCone(Vector3 origin, Vector3 direction, float start, float range, int ignoredPoint)
            {
                float nearest = Cast(origin, direction, start, range, ignoredPoint);

                Vector3 side = Vector3.Cross(direction,
                    Mathf.Abs(direction.y) < _sideAxisAlignmentLimit ? Vector3.up : Vector3.right);
                side /= side.magnitude;
                Vector3 otherSide = Vector3.Cross(direction, side);
                float along = Mathf.Cos(_coneAngle * Mathf.Deg2Rad);
                float across = Mathf.Sin(_coneAngle * Mathf.Deg2Rad);

                for (int ray = 0; ray < _coneRayCount; ray++)
                {
                    float turn = ray * 2f * Mathf.PI / _coneRayCount;
                    Vector3 sideways = side * Mathf.Cos(turn) + otherSide * Mathf.Sin(turn);
                    Vector3 tilted = direction * along + sideways * across;
                    nearest = Mathf.Min(nearest, Cast(origin, tilted, start, range, ignoredPoint));
                }

                return nearest;
            }

            private long CountCellInsertions()
            {
                long total = 0;
                for (int index = 0; index < _pointTriangles.Length; index += _cornersPerTriangle)
                {
                    GetTriangleCells(index, out Vector3Int lowest, out Vector3Int highest);
                    total += (long)(highest.x - lowest.x + 1) * (highest.y - lowest.y + 1) *
                             (highest.z - lowest.z + 1);
                }

                return total;
            }

            private void GetTriangleCells(int index, out Vector3Int lowest, out Vector3Int highest)
            {
                Vector3 firstCorner = _pointPositions[_pointTriangles[index]];
                Vector3 secondCorner = _pointPositions[_pointTriangles[index + 1]];
                Vector3 thirdCorner = _pointPositions[_pointTriangles[index + 2]];
                lowest = GetCell(Vector3.Min(firstCorner, Vector3.Min(secondCorner, thirdCorner)));
                highest = GetCell(Vector3.Max(firstCorner, Vector3.Max(secondCorner, thirdCorner)));
            }

            private float Cast(Vector3 origin, Vector3 direction, float start, float range, int ignoredPoint)
            {
                Vector3 from = origin + direction * start;
                Vector3 to = origin + direction * range;
                Vector3Int lowest = GetCell(Vector3.Min(from, to));
                Vector3Int highest = GetCell(Vector3.Max(from, to));
                float nearest = float.PositiveInfinity;

                for (int cellX = lowest.x; cellX <= highest.x; cellX++)
                {
                    for (int cellY = lowest.y; cellY <= highest.y; cellY++)
                    {
                        for (int cellZ = lowest.z; cellZ <= highest.z; cellZ++)
                        {
                            if (!_cells.TryGetValue(new Vector3Int(cellX, cellY, cellZ),
                                    out List<int> cellTriangles))
                            {
                                continue;
                            }

                            foreach (int index in cellTriangles)
                            {
                                int first = _pointTriangles[index];
                                int second = _pointTriangles[index + 1];
                                int third = _pointTriangles[index + 2];
                                if (first == ignoredPoint || second == ignoredPoint || third == ignoredPoint)
                                {
                                    continue;
                                }

                                if (Intersect(origin, direction, _pointPositions[first], _pointPositions[second],
                                        _pointPositions[third], out float distance)
                                    && distance >= start && distance <= range && distance < nearest)
                                {
                                    nearest = distance;
                                }
                            }
                        }
                    }
                }

                return nearest;
            }

            // Cells are counted from the corner of the model bounds and held to one cell beyond the widest model,
            // which keeps the numbers small whatever the positions are. No triangle is outside, so no hit is lost.
            private Vector3Int GetCell(Vector3 position)
            {
                Vector3 offset = (position - _gridOrigin) / _cellSize;
                return new Vector3Int(GetCellCoordinate(offset.x), GetCellCoordinate(offset.y),
                    GetCellCoordinate(offset.z));
            }

            // Max before Min, so that a value that is not a number ends up in range too.
            private static int GetCellCoordinate(float offset)
            {
                return Mathf.FloorToInt(Mathf.Min(Mathf.Max(offset, -1f), _gridResolution + 1f));
            }

            private static bool Intersect(Vector3 origin, Vector3 direction, Vector3 firstCorner,
                Vector3 secondCorner, Vector3 thirdCorner, out float distance)
            {
                distance = 0f;
                Vector3 firstEdge = secondCorner - firstCorner;
                Vector3 secondEdge = thirdCorner - firstCorner;
                Vector3 directionCrossEdge = Vector3.Cross(direction, secondEdge);
                float determinant = Vector3.Dot(firstEdge, directionCrossEdge);

                if (Mathf.Abs(determinant) < _intersectionTolerance)
                {
                    return false;
                }

                float inverse = 1f / determinant;
                Vector3 fromCorner = origin - firstCorner;
                float firstWeight = Vector3.Dot(fromCorner, directionCrossEdge) * inverse;
                if (firstWeight < 0f || firstWeight > 1f)
                {
                    return false;
                }

                Vector3 cornerCrossEdge = Vector3.Cross(fromCorner, firstEdge);
                float secondWeight = Vector3.Dot(direction, cornerCrossEdge) * inverse;
                if (secondWeight < 0f || firstWeight + secondWeight > 1f)
                {
                    return false;
                }

                distance = Vector3.Dot(secondEdge, cornerCrossEdge) * inverse;
                return distance > 0f;
            }
        }
    }
}
