using System.Collections.Generic;
using UnityEngine;

namespace PillarsAbove
{
    public sealed partial class MushroomCitySession
    {
        private static readonly Color RouteLive = new Color(0.65f, 1f, 0.69f, 0.94f);
        private static readonly Color RouteDark = new Color(0.98f, 0.49f, 0.38f, 0.86f);
        private static readonly Color TideThreat = new Color(0.95f, 0.75f, 0.36f, 0.92f);
        private static readonly Color WaterProtection = new Color(0.37f, 0.83f, 1f, 0.96f);

        private readonly List<Vector3> forecastVertices = new List<Vector3>();
        private readonly List<Color> forecastColors = new List<Color>();
        private readonly List<int> forecastTriangles = new List<int>();
        private readonly HashSet<IslandCellAddress> drawnCells = new HashSet<IslandCellAddress>();
        private readonly HashSet<IslandCellAddress> forecastRunnelProtection = new HashSet<IslandCellAddress>();
        private int forecastExposedCells;
        private int forecastReserves;
        private GameObject forecastObject;
        private Material forecastMaterial;
        private Mesh forecastMesh;
        private bool showingNetwork;

        private float NextSurgeLevel => grid.WaterHeight + 3.5f + Mathf.Min(4, round) * 0.7f;
        private string NextSurgeSide => round % 2 == 0 ? "West" : "East";

        private bool CanBeFlooded(Block block, float waterLevel) =>
            block.Role != Role.Heart && block.Role != Role.Refuge && block.Role != Role.Runnel &&
            !block.Closed && block.Center.y <= waterLevel;

        private void ToggleForecast()
        {
            showingNetwork = !showingNetwork;
            RefreshForecast();
        }

        private void RefreshForecast()
        {
            var tide = season == Season.Surge ? highestWater : NextSurgeLevel;
            var direction = (season == Season.Surge ? round % 2 == 1 : round % 2 == 0) ? 1f : -1f;
            var endOfSurge = SurgeFrontAt(StormSteps);
            forecastRunnelProtection.Clear();
            if (season == Season.Build)
            {
                forecastExposedCells = 0;
                foreach (var block in blocks.Values)
                    if (CanBeFlooded(block, tide) && SurgePosition(block, direction) <= endOfSurge)
                        forecastExposedCells++;
                forecastReserves = ForecastWaterReserves(tide);
                ProtectDownstreamCells(tide, direction, endOfSurge, forecastRunnelProtection, false);
            }

            if (!showingNetwork)
            {
                if (forecastObject != null) forecastObject.SetActive(false);
                return;
            }

            if (forecastObject == null)
            {
                var shader = Shader.Find("PillarsAbove/MushroomNetwork");
                if (shader == null) return;
                forecastMaterial = new Material(shader) { name = "Colony network overlay" };
                forecastMesh = new Mesh
                {
                    name = "Colony network overlay",
                    indexFormat = UnityEngine.Rendering.IndexFormat.UInt32
                };
                forecastMesh.MarkDynamic();
                forecastObject = new GameObject("Colony network overlay", typeof(MeshFilter), typeof(MeshRenderer));
                forecastObject.transform.SetParent(transform, false);
                forecastObject.GetComponent<MeshFilter>().sharedMesh = forecastMesh;
                var renderer = forecastObject.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = forecastMaterial;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }

            forecastVertices.Clear();
            forecastColors.Clear();
            forecastTriangles.Clear();
            drawnCells.Clear();
            var localFromWorld = transform.worldToLocalMatrix;
            foreach (var entry in blocks)
            {
                drawnCells.Add(entry.Key);
                var block = entry.Value;
                var point = localFromWorld.MultiplyPoint3x4(block.Center - Vector3.up * 0.24f);
                grid.CollectMushroomNeighbors(entry.Key, neighbors);
                foreach (var adjacent in neighbors)
                {
                    if (drawnCells.Contains(adjacent) || !blocks.TryGetValue(adjacent, out var other)) continue;
                    var destination = localFromWorld.MultiplyPoint3x4(other.Center - Vector3.up * 0.24f);
                    var live = connected.Contains(entry.Key) && connected.Contains(adjacent);
                    if (block.Closed || other.Closed)
                    {
                        DrawRoute(point, Vector3.Lerp(point, destination, 0.32f), RouteDark, 0.045f);
                        DrawRoute(Vector3.Lerp(point, destination, 0.68f), destination, RouteDark, 0.045f);
                    }
                    else DrawRoute(point, destination, live ? RouteLive : RouteDark, 0.045f);
                }

                var protectedCell = season == Season.Surge
                    ? shelteredBlocks.Contains(entry.Key) : forecastRunnelProtection.Contains(entry.Key);
                var exposed = CanBeFlooded(block, tide) && SurgePosition(block, direction) <= endOfSurge;
                if (protectedCell || block.Role == Role.Runnel || exposed)
                {
                    var color = protectedCell || block.Role == Role.Runnel ? WaterProtection : TideThreat;
                    DrawRoute(point - Vector3.right * 0.17f, point + Vector3.right * 0.17f, color, 0.043f);
                    DrawRoute(point - Vector3.forward * 0.17f, point + Vector3.forward * 0.17f, color, 0.043f);
                }
            }

            foreach (var ruin in ruins.Values)
            {
                var point = localFromWorld.MultiplyPoint3x4(ruin.Center);
                DrawRoute(point - Vector3.right * 0.17f - Vector3.forward * 0.17f,
                    point + Vector3.right * 0.17f + Vector3.forward * 0.17f, RouteDark, 0.043f);
                DrawRoute(point - Vector3.right * 0.17f + Vector3.forward * 0.17f,
                    point + Vector3.right * 0.17f - Vector3.forward * 0.17f, RouteDark, 0.043f);
            }

            forecastMesh.Clear();
            forecastMesh.SetVertices(forecastVertices);
            forecastMesh.SetColors(forecastColors);
            forecastMesh.SetTriangles(forecastTriangles, 0);
            forecastMesh.RecalculateBounds();
            forecastObject.SetActive(forecastVertices.Count > 0);
        }

        private void DrawRoute(Vector3 start, Vector3 end, Color color, float halfWidth)
        {
            var side = Vector3.Cross(end - start, Vector3.up).normalized;
            if (side.sqrMagnitude < 0.01f) side = Vector3.right;
            side *= halfWidth;
            var first = forecastVertices.Count;
            forecastVertices.Add(start - side);
            forecastVertices.Add(start + side);
            forecastVertices.Add(end + side);
            forecastVertices.Add(end - side);
            for (var index = 0; index < 4; index++) forecastColors.Add(color);
            forecastTriangles.Add(first);
            forecastTriangles.Add(first + 1);
            forecastTriangles.Add(first + 2);
            forecastTriangles.Add(first);
            forecastTriangles.Add(first + 2);
            forecastTriangles.Add(first + 3);
        }

        private void DestroyForecast()
        {
            PillarGridGenerator.DestroyRuntimeObject(forecastMesh);
            PillarGridGenerator.DestroyRuntimeObject(forecastMaterial);
            PillarGridGenerator.DestroyRuntimeObject(forecastObject);
        }
    }
}
