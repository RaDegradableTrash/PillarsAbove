using System;
using System.Collections.Generic;
using System.IO;
using PillarsAbove.BuildingTiles;
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEngine;

/// <summary>
/// Imports Assets/BuildingTilesV3.1.fbx into the prefab set + catalog used by the game. FBX object
/// names are non-descriptive ("Cube", "Cube.014", ...), so each tile's open faces are detected from
/// geometry rather than parsed from the name. Hand-authored seam labels are preserved: the
/// auto-rebuild fires only while the V3 catalog asset is missing; use the menu item to rebuild on
/// demand.
/// </summary>
public static class BuildingTileV2PrefabBuilder
{
    private const string SourcePath = "Assets/BuildingTilesV3.1.fbx";
    private const string OutputFolder = "Assets/Prefabs/BuildingTilesV3";
    private const string CatalogPath = "Assets/Resources/BuildingTileCatalogV3.asset";
    private const float TileReferenceHalfSize = 1f;

    [InitializeOnLoadMethod]
    private static void EnsureV2ImportReady()
    {
        // Defer asset work to delayCall so any reimport happens after the editor finishes loading.
        EditorApplication.delayCall += DeferredEnsure;
    }

    [DidReloadScripts]
    private static void EnsureV3ImportAfterScriptReload()
    {
        EditorApplication.delayCall += DeferredEnsure;
    }

    private static void DeferredEnsure()
    {
        // A missing catalog triggers a full rebuild; otherwise just keep the FBX readable for labeling
        // without clobbering hand-authored seam data.
        if (AssetDatabase.LoadAssetAtPath<BuildingTileCatalog>(CatalogPath) == null)
        {
            Rebuild();
            return;
        }
        EnsureSourceModelReadable();
    }

    [MenuItem("Tools/Pillars Above/Rebuild V3 Building Tile Prefabs %#v")]
    public static void Rebuild()
    {
        EnsureSourceModelReadable();
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(SourcePath);
        if (model == null) throw new InvalidOperationException("Missing " + SourcePath);

        EnsureFolder("Assets/Prefabs");
        EnsureFolder(OutputFolder);
        EnsureFolder("Assets/Resources");

        foreach (var oldGuid in AssetDatabase.FindAssets("t:Prefab", new[] { OutputFolder }))
        {
            AssetDatabase.DeleteAsset(AssetDatabase.GUIDToAssetPath(oldGuid));
        }

        var modelInstance = UnityEngine.Object.Instantiate(model);
        var sources = modelInstance.GetComponentsInChildren<Transform>(true);
        var prefabs = new List<GameObject>();
        try
        {
            foreach (var source in sources)
            {
                if (!IsTileRoot(source, modelInstance.transform)) continue;

                var tile = new GameObject("V31_" + source.name.Replace('.', '_'));
                var visual = UnityEngine.Object.Instantiate(source.gameObject);
                visual.name = "Visual";
                visual.transform.SetParent(tile.transform, false);
                visual.transform.localPosition = Vector3.zero;
                visual.transform.localRotation = source.localRotation;
                visual.transform.localScale = source.localScale;
                tile.transform.position = Vector3.zero;
                tile.transform.rotation = Quaternion.identity;
                tile.transform.localScale = Vector3.one;

                var detected = BuildingTileV2FaceDetector.Detect(tile, 0.70f);
                ConfigureDefinition(tile, detected.OpenFaces);
                AlignVisualOpenEdgesToReferenceCube(tile, detected.OpenFaces);
                AddMeshColliders(tile);

                var path = OutputFolder + "/" + tile.name + ".prefab";
                var prefab = PrefabUtility.SaveAsPrefabAsset(tile, path);
                prefabs.Add(prefab);
                Debug.Log(prefab.name + " detected open faces: " + detected.OpenFaces + " (" + FormatCoverage(detected.Coverage) + ")");
                UnityEngine.Object.DestroyImmediate(tile);
            }
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(modelInstance);
        }

        prefabs.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
        var catalog = AssetDatabase.LoadAssetAtPath<BuildingTileCatalog>(CatalogPath);
        if (catalog == null)
        {
            catalog = ScriptableObject.CreateInstance<BuildingTileCatalog>();
            AssetDatabase.CreateAsset(catalog, CatalogPath);
        }
        catalog.ReplaceContents(prefabs);
        EditorUtility.SetDirty(catalog);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("Built " + prefabs.Count + " V3 BuildingTiles prefabs and refreshed " + CatalogPath);
        if (!Application.isBatchMode)
        {
            BuildingTileV2CatalogWindow.Open();
        }
    }

    [MenuItem("Tools/Pillars Above/Validate V3 Building Tile Presets")]
    public static void ValidatePresets()
    {
        var guids = AssetDatabase.FindAssets("t:Prefab", new[] { OutputFolder });
        var names = new HashSet<string>();
        var masks = new Dictionary<TileFace, List<string>>();
        var count = 0;
        foreach (var guid in guids)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
            if (prefab == null) throw new InvalidOperationException("V3 prefab failed to load: " + guid);
            if (!names.Add(prefab.name)) throw new InvalidOperationException("Duplicate V3 tile name " + prefab.name);
            var definition = prefab.GetComponent<BuildingTileDefinition>();
            if (definition == null) throw new InvalidOperationException(prefab.name + " has no BuildingTileDefinition.");
            if (prefab.transform.Find("Visual") == null) throw new InvalidOperationException(prefab.name + " has no Visual child.");
            if (!TryGetRootBounds(prefab, out var bounds)) continue;
            var openFaces = ReferenceTouchFaces(bounds);
            if (!masks.TryGetValue(openFaces, out var entries))
            {
                entries = new List<string>();
                masks.Add(openFaces, entries);
            }
            entries.Add(prefab.name);
            count++;
        }

        var requiredMasks = BuildPlacementRequiredMasks();
        foreach (var mask in requiredMasks)
        {
            if (!masks.TryGetValue(mask, out var entries) || entries.Count == 0)
            {
                throw new InvalidOperationException("V3 catalog has no exact prefab role for required open mask " + mask + ".");
            }
            if (entries.Count > 1)
            {
                entries.Sort(StringComparer.Ordinal);
                Debug.LogWarning("V3 catalog has " + entries.Count + " prefabs for open mask " + mask +
                                 "; runtime will use deterministic role order: " + string.Join(", ", entries.ToArray()));
            }
        }
        Debug.Log("V3 Building Tile presets valid: " + count + " prefabs, exact roles covered for " + requiredMasks.Count + " placement masks.");
    }

    private static List<TileFace> BuildPlacementRequiredMasks()
    {
        var masks = new List<TileFace>();
        for (var octant = 0; octant < 8; octant++)
        {
            var eu = (octant == 1 || octant == 2 || octant == 5 || octant == 6) ? 1 : 0;
            var ev = (octant == 2 || octant == 3 || octant == 6 || octant == 7) ? 1 : 0;
            var ew = octant >= 4 ? 1 : 0;
            var interior = TileFace.None;
            interior |= eu == 1 ? TileFace.NegativeX : TileFace.PositiveX;
            interior |= ev == 1 ? TileFace.NegativeY : TileFace.PositiveY;
            interior |= ew == 1 ? TileFace.NegativeZ : TileFace.PositiveZ;
            var exterior = new[]
            {
                eu == 1 ? TileFace.PositiveX : TileFace.NegativeX,
                ev == 1 ? TileFace.PositiveY : TileFace.NegativeY,
                ew == 1 ? TileFace.PositiveZ : TileFace.NegativeZ
            };
            for (var bits = 0; bits < 8; bits++)
            {
                var mask = interior;
                for (var bit = 0; bit < 3; bit++)
                {
                    if ((bits & (1 << bit)) != 0) mask |= exterior[bit];
                }
                if (!masks.Contains(mask)) masks.Add(mask);
            }
        }
        masks.Sort((left, right) => ((int)left).CompareTo((int)right));
        return masks;
    }

    private static bool IsTileName(string name)
    {
        return name == "Cube" || name.StartsWith("Cube.", StringComparison.Ordinal);
    }

    private static bool IsTileRoot(Transform source, Transform importRoot)
    {
        if (!IsTileName(source.name) || !HasMesh(source))
        {
            return false;
        }

        for (var parent = source.parent; parent != null && parent != importRoot; parent = parent.parent)
        {
            if (IsTileName(parent.name) && HasMesh(parent))
            {
                return false;
            }
        }
        return true;
    }

    private static bool HasMesh(Transform source)
    {
        return source.GetComponentInChildren<MeshFilter>(true) != null;
    }

    private static void ConfigureDefinition(GameObject tile, TileFace openFaces)
    {
        var definition = tile.GetComponent<BuildingTileDefinition>() ?? tile.AddComponent<BuildingTileDefinition>();
        definition.Configure(TileLayer.Cube, openFaces, SealCorner.None, 10, TileFace.None, false);
    }

    private static void AlignVisualOpenEdgesToReferenceCube(GameObject tile, TileFace openFaces)
    {
        var visual = tile.transform.Find("Visual");
        if (visual == null || !TryGetRootBounds(tile, out var bounds)) return;

        var delta = Vector3.zero;
        delta.x = AxisAlignmentDelta(bounds.min.x, bounds.max.x, openFaces, TileFace.NegativeX, TileFace.PositiveX);
        delta.y = AxisAlignmentDelta(bounds.min.y, bounds.max.y, openFaces, TileFace.NegativeY, TileFace.PositiveY);
        delta.z = AxisAlignmentDelta(bounds.min.z, bounds.max.z, openFaces, TileFace.NegativeZ, TileFace.PositiveZ);
        visual.localPosition += delta;
    }

    private static float AxisAlignmentDelta(float min, float max, TileFace openFaces, TileFace negativeFace, TileFace positiveFace)
    {
        var negativeOpen = (openFaces & negativeFace) != 0;
        var positiveOpen = (openFaces & positiveFace) != 0;
        if (negativeOpen && !positiveOpen) return -TileReferenceHalfSize - min;
        if (positiveOpen && !negativeOpen) return TileReferenceHalfSize - max;
        return -((min + max) * 0.5f);
    }

    private static bool TryGetRootBounds(GameObject root, out Bounds bounds)
    {
        var hasBounds = false;
        bounds = new Bounds();
        var filters = root.GetComponentsInChildren<MeshFilter>(true);
        var rootToLocal = root.transform.worldToLocalMatrix;
        for (var f = 0; f < filters.Length; f++)
        {
            var sharedMesh = filters[f].sharedMesh;
            if (sharedMesh == null) continue;
            var matrix = rootToLocal * filters[f].transform.localToWorldMatrix;
            var vertices = sharedMesh.vertices;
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

    public static TileFace ReferenceTouchFaces(Bounds bounds)
    {
        var mask = TileFace.None;
        if (Mathf.Abs(bounds.max.x - TileReferenceHalfSize) <= 0.035f) mask |= TileFace.PositiveX;
        if (Mathf.Abs(bounds.min.x + TileReferenceHalfSize) <= 0.035f) mask |= TileFace.NegativeX;
        if (Mathf.Abs(bounds.max.y - TileReferenceHalfSize) <= 0.035f) mask |= TileFace.PositiveY;
        if (Mathf.Abs(bounds.min.y + TileReferenceHalfSize) <= 0.035f) mask |= TileFace.NegativeY;
        if (Mathf.Abs(bounds.max.z - TileReferenceHalfSize) <= 0.035f) mask |= TileFace.PositiveZ;
        if (Mathf.Abs(bounds.min.z + TileReferenceHalfSize) <= 0.035f) mask |= TileFace.NegativeZ;
        return mask;
    }

    public static bool TryGetBoundsForDisplay(GameObject root, out Bounds bounds)
    {
        return TryGetRootBounds(root, out bounds);
    }

    private static string FormatCoverage(Dictionary<TileFace, float> coverage)
    {
        var parts = new List<string>(6);
        foreach (var pair in coverage)
        {
            parts.Add(pair.Key + ":" + pair.Value.ToString("F2"));
        }
        return string.Join(", ", parts);
    }

    private static void EnsureSourceModelReadable()
    {
        var importer = AssetImporter.GetAtPath(SourcePath) as ModelImporter;
        if (importer == null || importer.isReadable) return;
        importer.isReadable = true;
        importer.SaveAndReimport();
    }

    private static void AddMeshColliders(GameObject root)
    {
        foreach (var filter in root.GetComponentsInChildren<MeshFilter>(true))
        {
            if (filter.sharedMesh == null || filter.GetComponent<Collider>() != null) continue;
            var collider = filter.gameObject.AddComponent<MeshCollider>();
            collider.sharedMesh = filter.sharedMesh;
        }
    }

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        var parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
        var name = Path.GetFileName(path);
        if (!string.IsNullOrEmpty(parent)) EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, name);
    }
}

public sealed class BuildingTileV2CatalogWindow : EditorWindow
{
    private Vector2 scroll;

    [MenuItem("Window/Pillars Above/Building Tile Catalog V3 Inspector")]
    public static void Open()
    {
        var window = GetWindow<BuildingTileV2CatalogWindow>("Building Tile Catalog V3");
        window.minSize = new Vector2(760f, 500f);
        window.Show();
    }

    private void OnGUI()
    {
        var catalog = AssetDatabase.LoadAssetAtPath<BuildingTileCatalog>("Assets/Resources/BuildingTileCatalogV3.asset");
        if (catalog == null)
        {
            EditorGUILayout.HelpBox("Run Tools > Pillars Above > Rebuild V3 Building Tile Prefabs first.", MessageType.Info);
            return;
        }

        EditorGUILayout.LabelField(catalog.Prefabs.Count + " V3 prefabs - click any preview to select it", EditorStyles.boldLabel);
        scroll = EditorGUILayout.BeginScrollView(scroll);
        const float cardWidth = 180f;
        var columns = Mathf.Max(1, Mathf.FloorToInt((position.width - 20f) / cardWidth));
        var index = 0;
        while (index < catalog.Prefabs.Count)
        {
            EditorGUILayout.BeginHorizontal();
            for (var column = 0; column < columns && index < catalog.Prefabs.Count; column++, index++)
            {
                var prefab = catalog.Prefabs[index];
                var definition = prefab.GetComponent<BuildingTileDefinition>();
                EditorGUILayout.BeginVertical(GUI.skin.box, GUILayout.Width(cardWidth - 8f));
                var preview = AssetPreview.GetAssetPreview(prefab) ?? AssetPreview.GetMiniThumbnail(prefab);
                if (GUILayout.Button(preview, GUILayout.Width(cardWidth - 20f), GUILayout.Height(110f))) Selection.activeObject = prefab;
                EditorGUILayout.LabelField(prefab.name, EditorStyles.boldLabel, GUILayout.Width(cardWidth - 16f));
                var touchFaces = BuildingTileV2PrefabBuilder.TryGetBoundsForDisplay(prefab, out var bounds)
                    ? BuildingTileV2PrefabBuilder.ReferenceTouchFaces(bounds)
                    : TileFace.None;
                EditorGUILayout.LabelField(definition.Layer + " | Touch: " + touchFaces, EditorStyles.miniLabel, GUILayout.Width(cardWidth - 16f));
                EditorGUILayout.EndVertical();
            }
            EditorGUILayout.EndHorizontal();
        }
        EditorGUILayout.EndScrollView();
        Repaint();
    }
}
