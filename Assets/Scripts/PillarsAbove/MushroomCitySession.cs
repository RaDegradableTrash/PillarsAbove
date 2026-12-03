using System.Collections.Generic;
using UnityEngine;

namespace PillarsAbove
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PillarGridGenerator))]
    public sealed partial class MushroomCitySession : MonoBehaviour
    {
        private enum Role { Heart, Link, Home, Cistern, Refuge, SporePod, Tissue, Runnel, RainCoral }
        private enum Season { Build, Surge, Recover }
        private const int CanopyStemHeight = 5;
        private const int CanopyRadius = 3;

        private sealed class Block
        {
            public Role Role;
            public Vector3 Center;
            public bool Closed;
            public int Residents;
            public GameObject Visual;
        }

        private const int StormSteps = 8;
        private const float SurgeStepSeconds = 1.25f;
        private static readonly Role[] Tools =
            { Role.Link, Role.Home, Role.Cistern, Role.Refuge, Role.SporePod, Role.Runnel, Role.RainCoral };
        private static readonly string[] ToolNames =
            { "Hypha", "Home", "Cistern", "Refuge", "Spore pod", "Runnel", "Rain coral" };
        private static readonly string[] ToolHints =
        {
            "Connect structures to the heart. Alt+click a hypha to isolate a route.",
            "Houses two settlers while connected. Build above the surge line.",
            "Adds three water reserves for connected blocks during a surge.",
            "Shelters four displaced settlers while connected.",
            "Produces spores during calm and lets connected ruins regrow.",
            "Place in front of a low block. Shunts the surge around one neighboring block per storm.",
            "An elevated, connected coral adds two water reserves before the surge."
        };
        private static readonly int[] Costs = { 1, 3, 3, 4, 2, 2, 3 };

        private readonly Dictionary<IslandCellAddress, Block> blocks = new Dictionary<IslandCellAddress, Block>();
        private readonly Dictionary<IslandCellAddress, Block> ruins = new Dictionary<IslandCellAddress, Block>();
        private readonly HashSet<IslandCellAddress> connected = new HashSet<IslandCellAddress>();
        private readonly HashSet<IslandCellAddress> shelteredBlocks = new HashSet<IslandCellAddress>();
        private readonly HashSet<IslandCellAddress> spentRunnels = new HashSet<IslandCellAddress>();
        private readonly int[] connectedRoleCounts = new int[(int)Role.RainCoral + 1];
        private readonly Queue<IslandCellAddress> frontier = new Queue<IslandCellAddress>();
        private readonly Queue<IslandCellAddress> canopy = new Queue<IslandCellAddress>();
        private readonly List<IslandCellAddress> neighbors = new List<IslandCellAddress>(6);
        private readonly List<IslandCellAddress> work = new List<IslandCellAddress>();
        private readonly List<IslandCellAddress> runnels = new List<IslandCellAddress>();
        private readonly Dictionary<Role, GameObject> roleModels = new Dictionary<Role, GameObject>();
        private Material roleMaterial;
        private Material capMaterial;
        private Material stemMaterial;
        private int canopyBand;
        private PillarGridGenerator grid;
        private MushroomBlockEffects effects;
        private float surgeHeight;
        private float surgeFront;
        private bool regrowing;
        private bool growingCanopy;
        private bool canopyStarted;
        private float untilGrowth;
        private Season season;
        private bool plantingHeart;
        private int selected;
        private int spores;
        private int displaced;
        private int round;
        private int stormStep;
        private int surgeWater;
        private int divertedCells;
        private int shelteredSettlers;
        private float untilTick;
        private float highestWater;
        private bool floodRemoval;
        private bool started;
        private string status;

        private Rect StatusRect => new Rect(16f, 16f, 314f, 222f);
        private Rect ToolsRect
        {
            get
            {
                var height = Screen.width < 700 ? 134f : 103f;
                return new Rect(16f, Mathf.Max(244f, Screen.height - height - 16f),
                    Mathf.Min(692f, Screen.width - 32f), height);
            }
        }
        internal bool BlocksPointerAt(Vector2 position) => StatusRect.Contains(position) || ToolsRect.Contains(position);

        private void Awake()
        {
            grid = GetComponent<PillarGridGenerator>();
            var emitter = new GameObject("Block feedback");
            emitter.transform.SetParent(transform, false);
            effects = emitter.AddComponent<MushroomBlockEffects>();
            grid.IslandGenerated += ResetColony;
            LoadRoleArt();
        }

        private void Start()
        {
            started = true;
            ResetColony();
        }

        private void OnDestroy()
        {
            if (grid != null) grid.IslandGenerated -= ResetColony;
            PillarGridGenerator.DestroyRuntimeObject(roleMaterial);
            PillarGridGenerator.DestroyRuntimeObject(capMaterial);
            PillarGridGenerator.DestroyRuntimeObject(stemMaterial);
            DestroyForecast();
        }

        private void ResetColony()
        {
            if (!started) return;
            blocks.Clear();
            ruins.Clear();
            effects.Clear();
            connected.Clear();
            shelteredBlocks.Clear();
            spentRunnels.Clear();
            canopy.Clear();
            canopyStarted = false;
            untilGrowth = 0f;
            round = 0;
            spores = 34;
            displaced = 0;
            stormStep = 0;
            surgeWater = 0;
            divertedCells = 0;
            shelteredSettlers = 0;
            highestWater = 0f;
            surgeHeight = 0f;
            grid.SetMushroomSurgeFront(0f, 1f, 0f);
            season = Season.Build;
            untilTick = 2f;
            status = "Build out from the hilltop heart. Connect a home before the surge.";
            plantingHeart = true;
            grid.TryPlaceMushroomCell(grid.GetSummitCell());
            plantingHeart = false;
        }

        internal bool CanPlace(IslandCellAddress address)
        {
            if (!started || plantingHeart) return true;
            if (growingCanopy) return spores > 0 && season != Season.Surge;
            if (season == Season.Surge && Tools[selected] != Role.Link)
            {
                status = "During a surge, add or isolate hypha routes.";
                return false;
            }

            var restoring = season == Season.Recover && ruins.ContainsKey(address);
            if (spores >= (restoring ? 1 : Costs[selected])) return true;
            status = "More spores needed. Connect a spore pod or wait for the heart to replenish.";
            return false;
        }

        internal void Register(GeneratedPlacedCellSurface surface)
        {
            var address = Address(surface);
            var role = plantingHeart ? Role.Heart : growingCanopy ? Role.Tissue : Tools[selected];
            var restored = false;
            if (growingCanopy)
            {
                spores--;
            }
            else if (ruins.TryGetValue(address, out var ruined) && season == Season.Recover && spores > 0)
            {
                role = ruined.Role;
                restored = true;
                spores--;
                status = "Rebuilt the ruined block with one spore.";
            }
            else if (!plantingHeart)
            {
                spores = Mathf.Max(0, spores - Costs[selected]);
            }
            ruins.Remove(address);
            var center = surface.WorldBounds.center;
            var residents = 0;
            if (role == Role.Home)
            {
                var rehoused = Mathf.Min(2, displaced);
                displaced -= rehoused;
                residents = restored || rehoused > 0 ? rehoused : 2;
            }
            blocks[address] = new Block
            {
                Role = role, Center = center, Residents = residents, Visual = AttachRoleArt(surface, role)
            };
            RefreshRoleArt(address);
            Reconnect();
            effects.Burst(center, RoleColor(role), regrowing || growingCanopy
                ? MushroomBlockEffects.Change.Grew : MushroomBlockEffects.Change.Placed);
            if (!plantingHeart && !regrowing && !growingCanopy && season == Season.Build)
                status = connected.Contains(address)
                    ? $"Connected {connected.Count} blocks. {CountConnected(Role.Home)} homes ready."
                    : "This block is isolated. Connect it to the heart with hyphae.";
        }

        internal bool CanRemove(GeneratedPlacedCellSurface surface)
        {
            if (!blocks.TryGetValue(Address(surface), out var block) || block.Role != Role.Heart) return true;
            status = "The heart anchors this colony.";
            return false;
        }

        internal void Deregister(GeneratedPlacedCellSurface surface)
        {
            var address = Address(surface);
            if (!blocks.TryGetValue(address, out var block)) return;
            if (floodRemoval)
                ruins[address] = new Block { Role = block.Role, Center = block.Center };
            displaced += block.Residents;
            blocks.Remove(address);
            shelteredBlocks.Remove(address);
            if (block.Visual != null) PillarGridGenerator.DestroyRuntimeObject(block.Visual);
            RefreshRoleArt(address);
            effects.Burst(block.Center, floodRemoval ? new Color(0.37f, 0.69f, 0.88f) : RoleColor(block.Role),
                floodRemoval ? MushroomBlockEffects.Change.Broke : MushroomBlockEffects.Change.Removed);
            if (!floodRemoval) Reconnect();
        }

        internal bool TryToggleRoute(GeneratedPlacedCellSurface surface)
        {
            if (surface == null || !blocks.TryGetValue(Address(surface), out var block) || block.Role != Role.Link)
                return false;
            block.Closed = !block.Closed;
            if (block.Visual != null) block.Visual.transform.localScale *= block.Closed ? 0.68f : 1f / 0.68f;
            Reconnect();
            status = block.Closed ? "Hypha isolated. Check whether nearby houses still have a route." : "Hypha route reopened.";
            return true;
        }

        private void Update()
        {
            StepCanopyGrowth();
            untilTick -= Time.deltaTime;
            UpdateSurgeSurface();
            if (untilTick > 0f) return;
            untilTick = season == Season.Surge ? SurgeStepSeconds : 2f;
            if (season == Season.Surge)
            {
                AdvanceSurge();
                return;
            }

            spores = Mathf.Min(99, spores + 1 + CountConnected(Role.SporePod) * 2);
        }

        private void StartCanopy()
        {
            if (canopyStarted || season == Season.Surge) return;
            foreach (var entry in blocks)
            {
                if (entry.Value.Role != Role.Heart) continue;

                var heart = entry.Key;
                for (var height = 1; height <= CanopyStemHeight; height++)
                    canopy.Enqueue(new IslandCellAddress(heart.QuadId, heart.TileX, heart.TileZ, heart.Band + height));

                canopyBand = heart.Band + CanopyStemHeight;
                var center = new IslandCellAddress(heart.QuadId, heart.TileX, heart.TileZ, canopyBand);
                var breadthFirst = new Queue<(IslandCellAddress Address, int Distance)>();
                var seen = new HashSet<IslandCellAddress> { center };
                breadthFirst.Enqueue((center, 0));
                while (breadthFirst.Count > 0)
                {
                    var (address, distance) = breadthFirst.Dequeue();
                    if (distance > 0) canopy.Enqueue(address);
                    if (distance < CanopyRadius)
                        canopy.Enqueue(new IslandCellAddress(address.QuadId, address.TileX, address.TileZ, address.Band + 1));
                    if (distance == CanopyRadius) continue;
                    grid.CollectMushroomNeighbors(address, neighbors);
                    foreach (var next in neighbors)
                    {
                        if (next.Band == center.Band && seen.Add(next))
                            breadthFirst.Enqueue((next, distance + 1));
                    }
                }
                canopyStarted = true;
                var camera = Camera.main;
                if (camera != null && camera.TryGetComponent<V2OrbitCameraController>(out var orbit))
                {
                    var origin = grid.transform.position;
                    var focus = new Vector3(origin.x, (origin.y + grid.WaterHeight + entry.Value.Center.y + 7f) * 0.5f, origin.z);
                    orbit.FrameColony(focus, grid.PillarRadius * 4.8f);
                }
                status = $"Canopy growing across {canopy.Count} cells. One spore per new cell.";
                return;
            }
        }

        private void StepCanopyGrowth()
        {
            if (canopy.Count == 0 || spores == 0 || season == Season.Surge) return;
            untilGrowth -= Time.deltaTime;
            if (untilGrowth > 0f) return;
            untilGrowth = 0.22f;
            var next = canopy.Dequeue();
            growingCanopy = true;
            try { grid.TryPlaceMushroomCell(next); }
            finally { growingCanopy = false; }
            if (canopy.Count == 0) status = "The colony has a mature canopy.";
        }

        private void BeginSurge()
        {
            if (CountConnected(Role.Home) == 0)
            {
                status = "Connect at least one home before starting the surge.";
                return;
            }

            highestWater = NextSurgeLevel;
            round++;
            stormStep = 0;
            surgeWater = ForecastWaterReserves(highestWater);
            divertedCells = 0;
            shelteredSettlers = 0;
            shelteredBlocks.Clear();
            spentRunnels.Clear();
            season = Season.Surge;
            untilTick = SurgeStepSeconds;
            surgeFront = -grid.PillarRadius * 1.6f;
            RefreshForecast();
            status = round % 2 == 1 ? "Surge arriving from the west. Isolate vulnerable branches." : "Surge arriving from the east. Isolate vulnerable branches.";
        }

        private void AdvanceSurge()
        {
            stormStep++;
            var direction = round % 2 == 1 ? 1f : -1f;
            var front = SurgeFrontAt(stormStep);
            ProtectDownstreamCells(highestWater, direction, front, shelteredBlocks, true);
            work.Clear();
            foreach (var entry in blocks)
            {
                var block = entry.Value;
                if (!CanBeFlooded(block, highestWater) || shelteredBlocks.Contains(entry.Key) ||
                    SurgePosition(block, direction) > front) continue;
                work.Add(entry.Key);
            }
            work.Sort((left, right) => CompareAlongSurge(left, right, direction));
            var lost = 0;
            floodRemoval = true;
            try
            {
                foreach (var address in work)
                {
                    if (surgeWater > 0 && connected.Contains(address))
                    {
                        shelteredBlocks.Add(address);
                        surgeWater--;
                        continue;
                    }
                    grid.DestroyMushroomCell(address);
                    lost++;
                }
            }
            finally
            {
                floodRemoval = false;
            }

            var finished = stormStep >= StormSteps;
            if (finished) season = Season.Recover;
            if (lost > 0) Reconnect();
            else RefreshForecast();
            if (!finished)
            {
                status = lost == 0 ? $"Surge front {stormStep}/{StormSteps}." : $"Surge front {stormStep}/{StormSteps}. {lost} low blocks lost.";
                return;
            }

            shelteredSettlers = Mathf.Min(displaced, CountConnected(Role.Refuge) * 4);
            var unsheltered = displaced - shelteredSettlers;
            status = $"Water receded. {shelteredSettlers} sheltered, {unsheltered} camps outside. Reconnect and regrow.";
        }

        private int ForecastWaterReserves(float waterLevel)
        {
            var reserves = 0;
            foreach (var address in connected)
            {
                var block = blocks[address];
                if (block.Role == Role.Cistern) reserves += 3;
                if (block.Role == Role.RainCoral && block.Center.y > waterLevel) reserves += 2;
            }
            return reserves;
        }

        private float SurgePosition(Block block, float direction) =>
            (block.Center.x - grid.transform.position.x) * direction;

        private int CompareAlongSurge(IslandCellAddress left, IslandCellAddress right, float direction)
        {
            var order = SurgePosition(blocks[left], direction).CompareTo(SurgePosition(blocks[right], direction));
            if (order != 0) return order;
            order = left.QuadId.CompareTo(right.QuadId);
            if (order != 0) return order;
            order = left.TileX.CompareTo(right.TileX);
            if (order != 0) return order;
            order = left.TileZ.CompareTo(right.TileZ);
            return order != 0 ? order : left.Band.CompareTo(right.Band);
        }

        private void ProtectDownstreamCells(float tide, float direction, float front,
            HashSet<IslandCellAddress> protectedCells, bool live)
        {
            runnels.Clear();
            foreach (var entry in blocks)
            {
                var block = entry.Value;
                if (block.Role == Role.Runnel && block.Center.y <= tide && SurgePosition(block, direction) <= front &&
                    (!live || !spentRunnels.Contains(entry.Key)))
                    runnels.Add(entry.Key);
            }
            runnels.Sort((left, right) => CompareAlongSurge(left, right, direction));
            var endOfSurge = SurgeFrontAt(StormSteps);
            foreach (var address in runnels)
            {
                var runnel = blocks[address];
                var runnelPosition = SurgePosition(runnel, direction);
                grid.CollectMushroomNeighbors(address, neighbors);
                IslandCellAddress? target = null;
                foreach (var adjacent in neighbors)
                {
                    if (adjacent.Band != address.Band || protectedCells.Contains(adjacent) ||
                        !blocks.TryGetValue(adjacent, out var neighbor) || !CanBeFlooded(neighbor, tide)) continue;
                    var position = SurgePosition(neighbor, direction);
                    if (position <= runnelPosition || position > endOfSurge ||
                        (target.HasValue && CompareAlongSurge(adjacent, target.Value, direction) >= 0)) continue;
                    target = adjacent;
                }
                if (!target.HasValue) continue;
                protectedCells.Add(target.Value);
                if (!live) continue;
                spentRunnels.Add(address);
                divertedCells++;
                effects.Burst(runnel.Center, RoleColor(Role.Runnel), MushroomBlockEffects.Change.Broke);
            }
        }

        private float SurgeFrontAt(float step) =>
            Mathf.Lerp(-grid.PillarRadius * 1.6f, grid.PillarRadius * 1.6f, step / StormSteps);

        private void UpdateSurgeSurface()
        {
            var active = season == Season.Surge;
            if (!active && surgeHeight <= 0f) return;

            var direction = round % 2 == 1 ? 1f : -1f;
            if (active) surgeFront = SurgeFrontAt(stormStep + 1f - Mathf.Clamp01(untilTick / SurgeStepSeconds));
            surgeHeight = Mathf.MoveTowards(surgeHeight, active ? highestWater - grid.WaterHeight : 0f,
                Time.deltaTime * 3.2f);
            grid.SetMushroomSurgeFront(surgeFront + grid.transform.position.x * direction, direction, surgeHeight);
        }

        private void Regrow()
        {
            if (season != Season.Recover || CountConnected(Role.SporePod) == 0 || spores <= 0)
            {
                status = "Regrowth needs a connected spore pod and spores.";
                return;
            }

            foreach (var address in ruins.Keys)
            {
                grid.CollectMushroomNeighbors(address, neighbors);
                if (!neighbors.Exists(connected.Contains)) continue;
                regrowing = true;
                try { grid.TryPlaceMushroomCell(address); }
                finally { regrowing = false; }
                return;
            }
            status = "Rebuild a hypha route to a ruin before regrowing it.";
        }

        private void Reconnect()
        {
            connected.Clear();
            System.Array.Clear(connectedRoleCounts, 0, connectedRoleCounts.Length);
            frontier.Clear();
            foreach (var entry in blocks)
            {
                if (entry.Value.Role != Role.Heart) continue;
                connected.Add(entry.Key);
                connectedRoleCounts[(int)Role.Heart]++;
                frontier.Enqueue(entry.Key);
            }
            while (frontier.Count > 0)
            {
                grid.CollectMushroomNeighbors(frontier.Dequeue(), neighbors);
                foreach (var neighbor in neighbors)
                {
                    if (!blocks.TryGetValue(neighbor, out var block) || block.Closed || !connected.Add(neighbor)) continue;
                    connectedRoleCounts[(int)block.Role]++;
                    frontier.Enqueue(neighbor);
                }
            }
            shelteredSettlers = Mathf.Min(displaced, CountConnected(Role.Refuge) * 4);
            RefreshForecast();
        }

        private int CountConnected(Role role) => connectedRoleCounts[(int)role];

        private void LoadRoleArt()
        {
            const string directory = "PillarsAbove/MushroomModules/";
            var texture = Resources.Load<Texture2D>(directory + "MushroomPalette");
            var shader = Shader.Find("Standard");
            if (texture == null || shader == null)
            {
                Debug.LogError("Mushroom modules need the shared palette texture and Standard shader.", this);
                return;
            }
            roleMaterial = new Material(shader)
            {
                name = "Mushroom modules",
                mainTexture = texture,
                enableInstancing = true
            };
            roleMaterial.SetFloat("_Glossiness", 0.25f);
            var tissueShader = Shader.Find("PillarsAbove/MushroomTissue");
            if (tissueShader != null)
            {
                capMaterial = CreateTissueMaterial("Canopy skin", tissueShader, texture,
                    Vector2.zero, new Vector2(2f, 1f), new Color(1f, 0.86f, 0.74f), new Color(1.12f, 0.97f, 0.82f));
                stemMaterial = CreateTissueMaterial("Canopy stalk", tissueShader, texture,
                    new Vector2(2f, 1f), new Vector2(2f, 1f), new Color(1f, 0.96f, 0.82f), new Color(0.83f, 0.74f, 0.60f));
            }
            foreach (Role role in System.Enum.GetValues(typeof(Role)))
            {
                if (role == Role.Tissue) continue;
                var model = Resources.Load<GameObject>(directory + role);
                if (model != null) roleModels.Add(role, model);
                else Debug.LogError($"Missing mushroom module for {role}.", this);
            }
        }

        private static Material CreateTissueMaterial(string label, Shader shader, Texture2D texture,
            Vector2 topPatch, Vector2 sidePatch, Color topTint, Color sideTint)
        {
            var material = new Material(shader) { name = label, mainTexture = texture };
            material.SetVector("_TopPatch", topPatch);
            material.SetVector("_SidePatch", sidePatch);
            material.SetColor("_TopTint", topTint);
            material.SetColor("_SideTint", sideTint);
            return material;
        }

        internal Material GetPlacementMaterial(IslandCellAddress address)
        {
            if (growingCanopy || (season == Season.Recover &&
                ruins.TryGetValue(address, out var ruin) && ruin.Role == Role.Tissue))
                return address.Band >= canopyBand ? capMaterial : stemMaterial;
            return null;
        }

        private GameObject AttachRoleArt(GeneratedPlacedCellSurface surface, Role role)
        {
            if (roleMaterial == null || !roleModels.TryGetValue(role, out var model)) return null;
            var corners = surface.WorldCorners;
            var topCenter = (corners[4] + corners[5] + corners[6] + corners[7]) * 0.25f;
            var width = ((corners[5] - corners[4]).magnitude + (corners[6] - corners[7]).magnitude) * 0.5f;
            var depth = ((corners[7] - corners[4]).magnitude + (corners[6] - corners[5]).magnitude) * 0.5f;
            var forward = (corners[7] - corners[4] + corners[6] - corners[5]).normalized;
            var art = Instantiate(model, surface.transform);
            art.name = role + " module";
            art.transform.SetPositionAndRotation(topCenter - Vector3.up * 0.04f, Quaternion.LookRotation(forward, Vector3.up));
            art.transform.localScale = new Vector3(width, Mathf.Min(width, depth), depth);
            foreach (var renderer in art.GetComponentsInChildren<MeshRenderer>())
                renderer.sharedMaterial = roleMaterial;
            return art;
        }

        private void RefreshRoleArt(IslandCellAddress address)
        {
            SetModuleExposure(address);
            SetModuleExposure(new IslandCellAddress(address.QuadId, address.TileX, address.TileZ, address.Band - 1));
        }

        private void SetModuleExposure(IslandCellAddress address)
        {
            if (!blocks.TryGetValue(address, out var block) || block.Visual == null) return;
            var above = new IslandCellAddress(address.QuadId, address.TileX, address.TileZ, address.Band + 1);
            block.Visual.SetActive(!blocks.ContainsKey(above));
        }

        internal void StoneCarved(Vector3 center)
        {
            effects.Burst(center, new Color(0.50f, 0.39f, 0.28f), MushroomBlockEffects.Change.Removed);
        }

        private static Color RoleColor(Role role)
        {
            switch (role)
            {
                case Role.Heart: return new Color(1f, 0.64f, 0.37f);
                case Role.Home: return new Color(0.86f, 0.56f, 0.4f);
                case Role.Cistern: return new Color(0.28f, 0.75f, 0.81f);
                case Role.Refuge: return new Color(0.70f, 0.68f, 0.92f);
                case Role.SporePod: return new Color(1f, 0.82f, 0.45f);
                case Role.Tissue: return new Color(0.91f, 0.66f, 0.42f);
                case Role.Runnel: return new Color(0.43f, 0.79f, 0.67f);
                case Role.RainCoral: return new Color(0.57f, 0.75f, 0.96f);
                default: return new Color(0.60f, 0.87f, 0.64f);
            }
        }

        private static IslandCellAddress Address(GeneratedPlacedCellSurface surface) =>
            new IslandCellAddress(surface.PlacementQuadId, surface.PlacementTileX, surface.PlacementTileZ, surface.PlacementBand);

        private void OnGUI()
        {
            if (!started) return;
            BeginPanel(StatusRect);
            GUILayout.Label($"Spores {spores}   ·   Network {connected.Count}/{blocks.Count}   ·   Homes {CountConnected(Role.Home)}");
            GUILayout.Label(status);
            if (season == Season.Surge)
            {
                GUILayout.Label($"Surge {stormStep}/{StormSteps}   ·   Reserves {surgeWater}   ·   Ruins {ruins.Count}");
                if (divertedCells > 0) GUILayout.Label($"Runnels protected {divertedCells} low cells.");
                var progress = GUILayoutUtility.GetRect(0f, 5f, GUILayout.ExpandWidth(true));
                FillRect(progress, new Color(0.20f, 0.28f, 0.34f));
                progress.width *= (stormStep + 1f - Mathf.Clamp01(untilTick / SurgeStepSeconds)) / StormSteps;
                FillRect(progress, new Color(0.38f, 0.76f, 0.88f));
            }
            else if (season == Season.Recover)
            {
                GUILayout.Label($"Ruins {ruins.Count}   ·   Sheltered {shelteredSettlers}   ·   Displaced {displaced}");
                if (GUILayout.Button("Regrow connected ruin")) Regrow();
                if (GUILayout.Button("Prepare next surge"))
                {
                    season = Season.Build;
                    RefreshForecast();
                    status = "Improve your layout before the next surge.";
                }
            }
            else
            {
                GUILayout.Label($"{NextSurgeSide} surge   ·   +{NextSurgeLevel - grid.WaterHeight:0.0} m   ·   {forecastExposedCells} low cells");
                GUILayout.Label($"Water reserves {forecastReserves}   ·   Runnel cover {forecastRunnelProtection.Count}");
                GUI.enabled = CountConnected(Role.Home) > 0;
                if (GUILayout.Button("Start surge")) BeginSurge();
                GUI.enabled = true;
                if (!canopyStarted && GUILayout.Button("Grow giant canopy")) StartCanopy();
                else if (canopy.Count > 0) GUILayout.Label($"{canopy.Count} canopy cells left to grow.");
            }
            if (GUILayout.Button(showingNetwork ? "Hide network" : "Show network and risks")) ToggleForecast();
            if (showingNetwork) GUILayout.Label("Green connected   ·   Red isolated or ruined\nAmber low   ·   Blue runnel or protected");
            GUILayout.EndArea();

            BeginPanel(ToolsRect);
            GUILayout.BeginHorizontal();
            for (var index = 0; index < Tools.Length; index++)
            {
                if (Screen.width < 700 && index == 4)
                {
                    GUILayout.EndHorizontal();
                    GUILayout.BeginHorizontal();
                }
                var before = GUI.backgroundColor;
                if (index == selected) GUI.backgroundColor = new Color(0.72f, 0.9f, 0.71f);
                if (GUILayout.Button($"{ToolNames[index]}  {Costs[index]}", GUILayout.Height(31f))) selected = index;
                GUI.backgroundColor = before;
            }
            GUILayout.EndHorizontal();
            GUILayout.Label(ToolHints[selected]);
            GUILayout.Label("Left click a face to grow. Right click to remove.");
            GUILayout.EndArea();
        }
        private static void BeginPanel(Rect rect)
        {
            FillRect(rect, new Color(0.05f, 0.08f, 0.12f, 0.94f));
            GUILayout.BeginArea(new Rect(rect.x + 12f, rect.y + 8f, rect.width - 24f, rect.height - 16f));
        }

        private static void FillRect(Rect rect, Color color)
        {
            var before = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = before;
        }
    }
}
