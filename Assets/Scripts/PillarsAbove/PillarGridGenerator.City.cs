using System;
using System.Collections.Generic;
using UnityEngine;

namespace PillarsAbove
{
    public readonly struct IslandCellAddress : IEquatable<IslandCellAddress>
    {
        public readonly int QuadId;
        public readonly int TileX;
        public readonly int TileZ;
        public readonly int Band;

        public IslandCellAddress(int quadId, int tileX, int tileZ, int band)
        {
            QuadId = quadId;
            TileX = tileX;
            TileZ = tileZ;
            Band = band;
        }

        public bool Equals(IslandCellAddress other) =>
            QuadId == other.QuadId && TileX == other.TileX && TileZ == other.TileZ && Band == other.Band;

        public override bool Equals(object other) => other is IslandCellAddress address && Equals(address);
        public override int GetHashCode() => HashCode.Combine(QuadId, TileX, TileZ, Band);
    }

    public sealed partial class PillarGridGenerator
    {
        private MushroomCitySession mushroomCity;

        internal void SetMushroomSurgeFront(float position, float direction, float height)
        {
            if (waterGenerator != null) waterGenerator.SetCitySurgeFront(position, direction, height);
        }

        internal IslandCellAddress GetSummitCell()
        {
            var highest = 0;
            for (var index = 1; index < PillarQuads.Count; index++)
            {
                if (PillarColumnTop(index) > PillarColumnTop(highest)) highest = index;
            }
            return new IslandCellAddress(PillarQuads[highest].Id, 0, 0, PillarColumnTop(highest));
        }

        internal bool TryPlaceMushroomCell(IslandCellAddress address)
        {
            if (!TryFindQuadById(address.QuadId, out var quad) ||
                !TryBuildUnifiedCellCorners(quad, address.TileX, address.TileZ, address.Band,
                    BandOverlapsWaterSurface(address.Band), out var corners))
                return false;

            var hit = new GridSurfaceHit
            {
                HasPlacementCell = true,
                PlacementCellCorners = corners,
                Normal = Vector3.up,
                PlacementSurfaceNormal = Vector3.up
            };
            SetPlacementIdentity(ref hit, address.QuadId, address.TileX, address.TileZ, address.Band);
            var key = GetPlacementCellKey(ref hit);
            if (placedCells.ContainsKey(key)) return false;
            PlaceCell(hit);
            return placedCells.ContainsKey(key);
        }

        internal void DestroyMushroomCell(IslandCellAddress address)
        {
            RemoveCellByKey(BuildUnifiedCellKey(address.QuadId, address.TileX, address.TileZ, address.Band));
        }

        internal void CollectMushroomNeighbors(IslandCellAddress address, List<IslandCellAddress> result)
        {
            result.Clear();
            if (!TryFindQuadById(address.QuadId, out var quad)) return;
            result.Add(new IslandCellAddress(address.QuadId, address.TileX, address.TileZ, address.Band - 1));
            result.Add(new IslandCellAddress(address.QuadId, address.TileX, address.TileZ, address.Band + 1));
            for (var edge = 0; edge < 4; edge++)
            {
                var tileX = address.TileX;
                var tileZ = address.TileZ;
                if (TryFindAdjacentQuadAcrossEdge(quad, edge, out var adjacent, ref tileX, ref tileZ))
                    result.Add(new IslandCellAddress(adjacent.Id, tileX, tileZ, address.Band));
            }
        }
    }
}
