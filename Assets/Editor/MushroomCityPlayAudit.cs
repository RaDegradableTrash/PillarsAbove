using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using PillarsAbove;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

[InitializeOnLoad]
public static class MushroomCityPlayAudit
{
    private const string SessionKey = "MushroomCityPlayAudit";
    private static int frames;
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic;

    static MushroomCityPlayAudit()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(SessionKey, false))
                EditorApplication.update += OnFrame;
        };
    }

    public static void Run()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity");
        SessionState.SetBool(SessionKey, true);
        EditorApplication.isPlaying = true;
    }

    private static void OnFrame()
    {
        if (++frames < 90) return;
        EditorApplication.update -= OnFrame;
        Verify();
    }

    private static void Verify()
    {
        try
        {
            var grid = Object.FindAnyObjectByType<PillarGridGenerator>();
            var city = Object.FindAnyObjectByType<MushroomCitySession>();
            if (grid == null || city == null) throw new InvalidOperationException("The SampleScene colony is missing.");
            var root = Object.FindObjectsByType<GeneratedPlacedCellSurface>().Single();
            var rootIndex = grid.Quads.FindIndex(q => q.Id == root.PlacementQuadId);
            var band = root.PlacementBand;
            var heartArt = root.GetComponentsInChildren<MeshRenderer>()
                .FirstOrDefault(renderer => renderer.sharedMaterial != null &&
                    renderer.sharedMaterial.mainTexture != null &&
                    renderer.sharedMaterial.mainTexture.name == "MushroomPalette");
            Assert(heartArt != null && heartArt.GetComponent<MeshFilter>().sharedMesh.uv.Length > 0,
                "The heart must render a model with the mushroom UV atlas.");
            Assert(Object.FindFirstObjectByType<IslandFauna>() != null, "The island fauna component is missing.");

            Set("selected", 2);
            Assert(Place(rootIndex, band + 2, out var disconnected) != null, "Disconnected cistern could not be placed.");
            Assert((int)Read("connected").GetType().GetProperty("Count").GetValue(Read("connected")) == 1, "A two-band gap incorrectly transports resources.");
            Set("selected", 0);
            var link = Place(rootIndex, band + 1, out var linkKey).GetComponent<GeneratedPlacedCellSurface>();
            Assert((int)Read("connected").GetType().GetProperty("Count").GetValue(Read("connected")) == 3, "The added hypha did not connect both heights.");
            Call("ToggleForecast");
            var mesh = (Mesh)Read("forecastMesh");
            Assert(mesh != null && mesh.vertexCount > 0, "Forecast must draw an active hypha route.");
            var liveEdges = mesh.colors.Count(color => color.g > 0.9f);
            Call("TryToggleRoute", link);
            Assert(mesh.colors.Count(color => color.g > 0.9f) < liveEdges,
                "Closing a route should replace live line segments with isolated ones.");
            Assert((int)Read("connected").GetType().GetProperty("Count").GetValue(Read("connected")) == 1, "Closing a hypha did not isolate the cistern.");
            Call("TryToggleRoute", link);

            Set("selected", 1);
            var safeHome = Place(rootIndex, band + 3, out var safeKey);
            Assert(safeHome != null, "Unable to build a connected home.");
            var low = grid.Quads.First(q => !grid.PillarQuads.Contains(q) &&
                Mathf.Abs(grid.MapWaterVertex(q.Centroid).x) < grid.PillarRadius + 2f);
            var lowIndex = grid.Quads.IndexOf(low);
            var waterBand = Enumerable.Range(0,grid.EditorTestVerticalBandCount).First(index =>
                grid.EditorTestTryBuildUnifiedCellCorners(lowIndex,0,0,index,out var corners) && corners[0].y >= grid.WaterHeight);
            Assert(Place(lowIndex,waterBand,out var lowKey) != null, "Could not place vulnerable house.");
            Call("BeginSurge");
            for (var step = 0; step < 8; step++) Call("AdvanceSurge");
            Assert(((IDictionary)Read("ruins")).Count == 1, "Expected the unconnected low home to become a ruin.");
            Assert(Read("season").ToString() == "Recover", "Surge did not change to recovery.");
            Assert((int)Read("displaced") == 2, "Flooded homes must displace their residents.");
            Assert(Object.FindObjectsByType<GeneratedPlacedCellSurface>().Any(item => item.PlacementKey == safeKey),
                "High connected home did not survive the surge.");

            var spores = (int)Read("spores");
            Assert(Place(lowIndex,waterBand,out var rebuilt) != null && rebuilt == lowKey, "Could not rebuild the ruin.");
            Assert(((IDictionary)Read("ruins")).Count == 0 && (int)Read("spores") == spores - 1 &&
                (int)Read("displaced") == 0, "Recovering a ruin should rehouse two settlers and spend one spore.");
            var seeded = grid.IslandSeed;
            grid.RegenerateIsland(seeded + 1, grid.IslandSettings);
            Assert(((IDictionary)Read("blocks")).Count == 1 && ((IDictionary)Read("ruins")).Count == 0, "Regeneration did not reset the colony.");
            Set("spores", 90);
            Call("StartCanopy");
            var plan = (ICollection)Read("canopy");
            var volume = plan.Count;
            Assert(volume >= 28, "A giant canopy needs multiple rings of native cells.");
            for (var step = 0; step < volume; step++)
            {
                Set("untilGrowth", 0f);
                Call("StepCanopyGrowth");
            }
            Assert(plan.Count == 0 && ((IDictionary)Read("blocks")).Count == volume + 1,
                "The giant canopy failed to grow the planned volumes.");
            Assert((int)Read("spores") == 90 - volume, "Automated growth skipped its resource cost.");
            grid.EditorTestRebuildBuildingVisualBatch();
            var rootRendering = grid.transform.Find("Generated Boolean Grid Surfaces/Runtime Placed Cells");
            var tissueBatches = rootRendering.GetComponentsInChildren<MeshRenderer>()
                .Where(item => item.gameObject.name.StartsWith("Building batch - Canopy", StringComparison.Ordinal)).ToArray();
            Assert(tissueBatches.Length == 2 && tissueBatches.All(item =>
                item.sharedMaterial.shader.name == "PillarsAbove/MushroomTissue" &&
                item.sharedMaterial.mainTexture != null),
                "The stalk and cap must both retain their atlas materials after batching.");
            Debug.Log($"Mushroom city play passed. Construction, isolation, surge, recovery, reset, UV art and {volume} grown canopy cells verified.");
            Finish(0);

            GameObject Place(int quad, int level, out string key) =>
                grid.EditorTestPlaceUnifiedCellByIdentity(quad,0,0,level,Vector3.up,out key,out _);
            object Read(string name) => typeof(MushroomCitySession).GetField(name,Members).GetValue(city);
            void Set(string name, object value) => typeof(MushroomCitySession).GetField(name,Members).SetValue(city,value);
            object Call(string name, params object[] args) => typeof(MushroomCitySession).GetMethod(name,Members).Invoke(city,args);
        }
        catch (Exception error)
        {
            Debug.LogException(error);
            Finish(1);
        }
    }

    private static void Finish(int exitCode)
    {
        SessionState.EraseBool(SessionKey);
        if (Application.isBatchMode) EditorApplication.Exit(exitCode);
        else EditorApplication.isPlaying = false;
    }

    private static void Assert(bool value, string reason)
    {
        if (!value) throw new InvalidOperationException(reason);
    }
}
