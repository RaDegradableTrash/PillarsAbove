using System.Collections.Generic;
using PillarsAbove.BuildingTiles;
using UnityEngine;

/// <summary>
/// Geometry-based open/closed face detection for generated BuildingTiles prefabs. The FBX object
/// names ("Cube", "Cube.014", ...) carry no face information, so a face is classified from its mesh:
/// a face is "closed" when its outer slab is filled with geometry to roughly the full AABB face
/// area; otherwise it is "open" (a doorway, notch, or missing wall).
///
/// Detection runs entirely in the prefab root's local space (the Visual child's FBX axis-conversion
/// rotation is folded into the transform chain), so a returned face lines up with how
/// BuildingTileDefinition.GetOpenFaces composes through VisualRotationOffset.
/// </summary>
public static class BuildingTileV2FaceDetector
{
    public const float DefaultClosedThreshold = 0.75f;
    public const float DefaultOuterFraction = 0.40f;

    public struct Result
    {
        public TileFace OpenFaces;
        public Dictionary<TileFace, float> Coverage;
    }

    public static Result Detect(
        GameObject tileRoot,
        float closedThreshold = DefaultClosedThreshold,
        float outerFraction = DefaultOuterFraction)
    {
        var coverage = NewFaceScoreMap();
        var filters = tileRoot.GetComponentsInChildren<MeshFilter>(true);
        var filterMatrices = new List<KeyValuePair<MeshFilter, Matrix4x4>>();
        var rootVerts = new List<Vector3>();
        for (var i = 0; i < filters.Length; i++)
        {
            var filter = filters[i];
            if (filter == null || filter.sharedMesh == null) continue;
            var matrix = tileRoot.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
            filterMatrices.Add(new KeyValuePair<MeshFilter, Matrix4x4>(filter, matrix));
            var vertices = filter.sharedMesh.vertices;
            for (var v = 0; v < vertices.Length; v++) rootVerts.Add(matrix.MultiplyPoint3x4(vertices[v]));
        }

        if (rootVerts.Count == 0)
        {
            return new Result { OpenFaces = TileFace.None, Coverage = coverage };
        }

        var bounds = new Bounds(rootVerts[0], Vector3.zero);
        for (var i = 1; i < rootVerts.Count; i++) bounds.Encapsulate(rootVerts[i]);
        var size = bounds.size;
        var center = bounds.center;
        var extents = bounds.extents;

        var area = NewFaceScoreMap();
        for (var i = 0; i < filterMatrices.Count; i++)
        {
            var mesh = filterMatrices[i].Key.sharedMesh;
            var matrix = filterMatrices[i].Value;
            var vertices = mesh.vertices;
            var triangles = mesh.triangles;
            for (var t = 0; t + 2 < triangles.Length; t += 3)
            {
                var a = matrix.MultiplyPoint3x4(vertices[triangles[t]]);
                var b = matrix.MultiplyPoint3x4(vertices[triangles[t + 1]]);
                var c = matrix.MultiplyPoint3x4(vertices[triangles[t + 2]]);
                var areaVector = Vector3.Cross(b - a, c - a) * 0.5f;
                var centroid = (a + b + c) / 3f;
                Accumulate(area, TileFace.PositiveX, TileFace.NegativeX, centroid.x, center.x, extents.x, Mathf.Abs(areaVector.x), outerFraction);
                Accumulate(area, TileFace.PositiveY, TileFace.NegativeY, centroid.y, center.y, extents.y, Mathf.Abs(areaVector.y), outerFraction);
                Accumulate(area, TileFace.PositiveZ, TileFace.NegativeZ, centroid.z, center.z, extents.z, Mathf.Abs(areaVector.z), outerFraction);
            }
        }

        AssignCoverage(coverage, area, TileFace.PositiveX, size.y * size.z);
        AssignCoverage(coverage, area, TileFace.NegativeX, size.y * size.z);
        AssignCoverage(coverage, area, TileFace.PositiveY, size.x * size.z);
        AssignCoverage(coverage, area, TileFace.NegativeY, size.x * size.z);
        AssignCoverage(coverage, area, TileFace.PositiveZ, size.x * size.y);
        AssignCoverage(coverage, area, TileFace.NegativeZ, size.x * size.y);

        var open = TileFace.None;
        foreach (var pair in coverage)
        {
            if (pair.Value < closedThreshold) open |= pair.Key;
        }
        return new Result { OpenFaces = open, Coverage = coverage };
    }

    private static Dictionary<TileFace, float> NewFaceScoreMap()
    {
        return new Dictionary<TileFace, float>
        {
            { TileFace.PositiveX, 0f }, { TileFace.NegativeX, 0f },
            { TileFace.PositiveY, 0f }, { TileFace.NegativeY, 0f },
            { TileFace.PositiveZ, 0f }, { TileFace.NegativeZ, 0f }
        };
    }

    private static void Accumulate(
        Dictionary<TileFace, float> area,
        TileFace positiveFace,
        TileFace negativeFace,
        float coordinate,
        float centerCoordinate,
        float extent,
        float projectedArea,
        float outerFraction)
    {
        if (extent < 1e-4f || projectedArea < 1e-6f) return;
        var threshold = extent * outerFraction;
        if (coordinate >= centerCoordinate + threshold) area[positiveFace] += projectedArea;
        else if (coordinate <= centerCoordinate - threshold) area[negativeFace] += projectedArea;
        // Triangles in the middle slab contribute to neither face.
    }

    private static void AssignCoverage(
        Dictionary<TileFace, float> coverage,
        Dictionary<TileFace, float> area,
        TileFace face,
        float referenceArea)
    {
        coverage[face] = referenceArea > 1e-6f ? area[face] / referenceArea : 0f;
    }
}
