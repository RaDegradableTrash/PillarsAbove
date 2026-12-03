using System;
using System.Collections.Generic;
using PillarsAbove.BuildingTiles;
using UnityEditor;
using UnityEngine;

public static class BuildingTileV3GeometryReporter
{
    private static readonly TileFace[] Faces6 =
    {
        TileFace.PositiveX, TileFace.NegativeX,
        TileFace.PositiveY, TileFace.NegativeY,
        TileFace.PositiveZ, TileFace.NegativeZ
    };

    [MenuItem("Tools/Pillars Above/Report V3 Building Tile Geometry")]
    public static void Run()
    {
        var catalog = Resources.Load<BuildingTileCatalog>("BuildingTileCatalogV3");
        if (catalog == null) throw new InvalidOperationException("Missing Resources/BuildingTileCatalogV3.");

        var rows = new List<string>();
        for (var index = 0; index < catalog.Prefabs.Count; index++)
        {
            var prefab = catalog.Prefabs[index];
            if (prefab == null) continue;
            var definition = prefab.GetComponent<BuildingTileDefinition>();
            if (!TryGetBounds(prefab.transform, prefab.transform, out var bounds)) continue;
            var touch = ReferenceTouchFaces(bounds);
            rows.Add(prefab.name +
                     " def=" + (definition != null ? definition.CanonicalOpenFaces.ToString() : "None") +
                     " touch=" + touch +
                     " openCount=" + CountFaces(definition != null ? definition.CanonicalOpenFaces : TileFace.None) +
                     " touchCount=" + CountFaces(touch) +
                     " thinAxes=" + ThinAxisCount(bounds) +
                     " volume=" + (bounds.size.x * bounds.size.y * bounds.size.z).ToString("F3") +
                     " bounds=min" + Format(bounds.min) + " max" + Format(bounds.max) +
                     " signedAreas=" + SignedAreas(prefab.transform, prefab.transform));
        }

        rows.Sort(StringComparer.Ordinal);
        Debug.Log("V3 geometry report begin\n" + string.Join("\n", rows.ToArray()) + "\nV3 geometry report end");
    }

    private static string SignedAreas(Transform root, Transform relativeTo)
    {
        var parts = new List<string>();
        for (var index = 0; index < Faces6.Length; index++)
        {
            var face = Faces6[index];
            var area = SignedFaceSurfaceArea(root, relativeTo, FaceNormal(face));
            if (area > 0.05f)
            {
                parts.Add(face + ":" + area.ToString("F2"));
            }
        }
        return string.Join(",", parts.ToArray());
    }

    private static float SignedFaceSurfaceArea(Transform root, Transform relativeTo, Vector3 targetNormal)
    {
        var total = 0f;
        var filters = root.GetComponentsInChildren<MeshFilter>(true);
        var rootToLocal = relativeTo.worldToLocalMatrix;
        for (var f = 0; f < filters.Length; f++)
        {
            var mesh = filters[f].sharedMesh;
            if (mesh == null) continue;
            var matrix = rootToLocal * filters[f].transform.localToWorldMatrix;
            var vertices = mesh.vertices;
            var triangles = mesh.triangles;
            for (var t = 0; t + 2 < triangles.Length; t += 3)
            {
                var a = matrix.MultiplyPoint3x4(vertices[triangles[t]]);
                var b = matrix.MultiplyPoint3x4(vertices[triangles[t + 1]]);
                var c = matrix.MultiplyPoint3x4(vertices[triangles[t + 2]]);
                var cross = Vector3.Cross(b - a, c - a);
                var area = cross.magnitude * 0.5f;
                if (area <= 1e-5f) continue;
                if (Vector3.Dot(cross / cross.magnitude, targetNormal) > 0.72f)
                {
                    total += area;
                }
            }
        }
        return total;
    }

    private static bool TryGetBounds(Transform root, Transform relativeTo, out Bounds bounds)
    {
        var hasBounds = false;
        bounds = new Bounds();
        var filters = root.GetComponentsInChildren<MeshFilter>(true);
        var rootToLocal = relativeTo.worldToLocalMatrix;
        for (var f = 0; f < filters.Length; f++)
        {
            var mesh = filters[f].sharedMesh;
            if (mesh == null) continue;
            var matrix = rootToLocal * filters[f].transform.localToWorldMatrix;
            var vertices = mesh.vertices;
            for (var v = 0; v < vertices.Length; v++)
            {
                var point = matrix.MultiplyPoint3x4(vertices[v]);
                if (!hasBounds)
                {
                    bounds = new Bounds(point, Vector3.zero);
                    hasBounds = true;
                }
                else
                {
                    bounds.Encapsulate(point);
                }
            }
        }
        return hasBounds;
    }

    private static TileFace ReferenceTouchFaces(Bounds bounds)
    {
        var mask = TileFace.None;
        for (var index = 0; index < Faces6.Length; index++)
        {
            var face = Faces6[index];
            if (TouchesReferenceFace(bounds, face)) mask |= face;
        }
        return mask;
    }

    private static bool TouchesReferenceFace(Bounds bounds, TileFace face)
    {
        const float tolerance = 0.035f;
        if (face == TileFace.PositiveX) return Mathf.Abs(bounds.max.x - 1f) <= tolerance;
        if (face == TileFace.NegativeX) return Mathf.Abs(bounds.min.x + 1f) <= tolerance;
        if (face == TileFace.PositiveY) return Mathf.Abs(bounds.max.y - 1f) <= tolerance;
        if (face == TileFace.NegativeY) return Mathf.Abs(bounds.min.y + 1f) <= tolerance;
        if (face == TileFace.PositiveZ) return Mathf.Abs(bounds.max.z - 1f) <= tolerance;
        if (face == TileFace.NegativeZ) return Mathf.Abs(bounds.min.z + 1f) <= tolerance;
        return false;
    }

    private static int ThinAxisCount(Bounds bounds)
    {
        var count = 0;
        if (bounds.size.x < 0.25f) count++;
        if (bounds.size.y < 0.25f) count++;
        if (bounds.size.z < 0.25f) count++;
        return count;
    }

    private static int CountFaces(TileFace mask)
    {
        var count = 0;
        for (var index = 0; index < Faces6.Length; index++)
        {
            if ((mask & Faces6[index]) != 0) count++;
        }
        return count;
    }

    private static Vector3 FaceNormal(TileFace face)
    {
        if (face == TileFace.PositiveX) return Vector3.right;
        if (face == TileFace.NegativeX) return Vector3.left;
        if (face == TileFace.PositiveY) return Vector3.up;
        if (face == TileFace.NegativeY) return Vector3.down;
        if (face == TileFace.PositiveZ) return Vector3.forward;
        if (face == TileFace.NegativeZ) return Vector3.back;
        return Vector3.zero;
    }

    private static string Format(Vector3 value)
    {
        return "(" + value.x.ToString("F2") + "," + value.y.ToString("F2") + "," + value.z.ToString("F2") + ")";
    }
}
