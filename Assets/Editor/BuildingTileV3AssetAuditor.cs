using System;
using System.Collections.Generic;
using System.Text;
using PillarsAbove.BuildingTiles;
using UnityEditor;
using UnityEngine;

public static class BuildingTileV3AssetAuditor
{
    private const float TouchTolerance = 0.035f;

    private static readonly TileFace[] Faces6 =
    {
        TileFace.PositiveX, TileFace.NegativeX,
        TileFace.PositiveY, TileFace.NegativeY,
        TileFace.PositiveZ, TileFace.NegativeZ
    };

    [MenuItem("Tools/Pillars Above/Audit V3 Building Tile Assets")]
    public static void Run()
    {
        var guids = AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Prefabs/BuildingTilesV3" });
        var entries = new List<Entry>();
        for (var index = 0; index < guids.Length; index++)
        {
            var path = AssetDatabase.GUIDToAssetPath(guids[index]);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null || !TryGetBounds(prefab.transform, prefab.transform, out var bounds))
            {
                continue;
            }

            entries.Add(new Entry
            {
                Name = prefab.name,
                Path = path,
                Bounds = bounds,
                Touches = ReferenceTouchFaces(bounds),
                ThinAxes = ThinAxisCount(bounds),
                Volume = bounds.size.x * bounds.size.y * bounds.size.z,
                NormalAreas = SurfaceNormalAreas(prefab)
            });
        }

        entries.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));

        var byTouches = new Dictionary<TileFace, List<Entry>>();
        for (var index = 0; index < entries.Count; index++)
        {
            var entry = entries[index];
            if (!byTouches.TryGetValue(entry.Touches, out var list))
            {
                list = new List<Entry>();
                byTouches.Add(entry.Touches, list);
            }
            list.Add(entry);
        }

        var builder = new StringBuilder();
        builder.AppendLine("V3.1 asset audit: " + entries.Count + " prefabs");
        foreach (var pair in byTouches)
        {
            pair.Value.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
            builder.AppendLine("role " + pair.Key + " count=" + pair.Value.Count);
            for (var index = 0; index < pair.Value.Count; index++)
            {
                var e = pair.Value[index];
                builder.AppendLine("  " + e.Name +
                                   " thin=" + e.ThinAxes +
                                   " volume=" + e.Volume.ToString("0.00") +
                                   " normalAreas=" + FormatNormalAreas(e.NormalAreas) +
                                   " bounds=" + FormatBounds(e.Bounds));
            }
        }

        Debug.Log(builder.ToString());
    }

    private struct Entry
    {
        public string Name;
        public string Path;
        public Bounds Bounds;
        public TileFace Touches;
        public int ThinAxes;
        public float Volume;
        public float[] NormalAreas;
    }

    private static float[] SurfaceNormalAreas(GameObject prefab)
    {
        var totals = new float[6];
        var filters = prefab.GetComponentsInChildren<MeshFilter>(true);
        var rootToLocal = prefab.transform.worldToLocalMatrix;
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
                if (area <= 0.000001f)
                {
                    continue;
                }

                var normal = cross / cross.magnitude;
                var ax = Mathf.Abs(normal.x);
                var ay = Mathf.Abs(normal.y);
                var az = Mathf.Abs(normal.z);
                if (ax >= ay && ax >= az) totals[normal.x >= 0f ? 0 : 1] += area;
                else if (ay >= ax && ay >= az) totals[normal.y >= 0f ? 2 : 3] += area;
                else totals[normal.z >= 0f ? 4 : 5] += area;
            }
        }

        return totals;
    }

    private static TileFace ReferenceTouchFaces(Bounds bounds)
    {
        var mask = TileFace.None;
        for (var i = 0; i < Faces6.Length; i++)
        {
            var face = Faces6[i];
            if (TouchesReferenceFace(bounds, face))
            {
                mask |= face;
            }
        }
        return mask;
    }

    private static bool TouchesReferenceFace(Bounds bounds, TileFace face)
    {
        if (face == TileFace.PositiveX) return Mathf.Abs(bounds.max.x - 1f) <= TouchTolerance;
        if (face == TileFace.NegativeX) return Mathf.Abs(bounds.min.x + 1f) <= TouchTolerance;
        if (face == TileFace.PositiveY) return Mathf.Abs(bounds.max.y - 1f) <= TouchTolerance;
        if (face == TileFace.NegativeY) return Mathf.Abs(bounds.min.y + 1f) <= TouchTolerance;
        if (face == TileFace.PositiveZ) return Mathf.Abs(bounds.max.z - 1f) <= TouchTolerance;
        if (face == TileFace.NegativeZ) return Mathf.Abs(bounds.min.z + 1f) <= TouchTolerance;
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

    private static bool TryGetBounds(Transform root, Transform relativeTo, out Bounds bounds)
    {
        var hasBounds = false;
        bounds = new Bounds();
        var filters = root.GetComponentsInChildren<MeshFilter>(true);
        var rootToLocal = relativeTo == null ? Matrix4x4.identity : relativeTo.worldToLocalMatrix;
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

    private static string FormatBounds(Bounds bounds)
    {
        return "min=" + FormatVector(bounds.min) + " max=" + FormatVector(bounds.max) + " size=" + FormatVector(bounds.size);
    }

    private static string FormatVector(Vector3 value)
    {
        return "(" + value.x.ToString("0.00") + "," + value.y.ToString("0.00") + "," + value.z.ToString("0.00") + ")";
    }

    private static string FormatNormalAreas(float[] values)
    {
        if (values == null || values.Length < 6)
        {
            return "+X:0.00 -X:0.00 +Y:0.00 -Y:0.00 +Z:0.00 -Z:0.00";
        }

        return "+X:" + values[0].ToString("0.00") +
               " -X:" + values[1].ToString("0.00") +
               " +Y:" + values[2].ToString("0.00") +
               " -Y:" + values[3].ToString("0.00") +
               " +Z:" + values[4].ToString("0.00") +
               " -Z:" + values[5].ToString("0.00");
    }
}
