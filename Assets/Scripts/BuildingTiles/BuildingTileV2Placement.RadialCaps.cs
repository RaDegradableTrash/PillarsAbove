using System.Collections.Generic;
using UnityEngine;

namespace PillarsAbove.BuildingTiles
{
    public static partial class BuildingTileV2Placement
    {
        private sealed class RadialCapFrame
        {
            public Vector3 Origin;
            public Vector3 Height;
            public Vector3 LowerHeight;
            public bool Reflected;
            public RadialSector[] Ring;
        }

        private struct RadialSector
        {
            public Vector3Int StartKey;
            public Vector3Int EndKey;
            public Vector3 Start;
            public Vector3 End;
            public Vector3 Center;
        }

        private static VertexJoint GetRadialCap(Vector3Int vertex, List<string> participants)
        {
            var first = cells[participants[0]];
            var firstCorner = FindCorner(first.WorldCorners, vertex);
            if (firstCorner < 0 || first.Footprint?[firstCorner % 4] == null) return null;
            var count = first.Footprint[firstCorner % 4].Length;
            var twoRecesses = count >= 5 &&
                (participants.Count == count - 2 || participants.Count == 2 * count - 2);
            var shifted = count >= 5 && participants.Count == 4;
            if ((count != 3 && count != 5 && count != 6) ||
                (participants.Count != count - 1 && participants.Count != count + 1 &&
                    participants.Count != 2 * (count - 1) && (count != 3 || participants.Count != 3) &&
                    !twoRecesses && !shifted))
            {
                return null;
            }

            var upper = new List<RadialSector>(count);
            var lower = new List<RadialSector>(count);
            var origin = first.WorldCorners[firstCorner];
            var firstEdge = first.WorldCorners[firstCorner ^ 4] - origin;
            var up = firstCorner < 4 ? firstEdge.normalized : -firstEdge.normalized;
            var upperHeight = Vector3.zero;
            var lowerHeight = Vector3.zero;
            foreach (var key in participants)
            {
                var cell = cells[key];
                var corner = FindCorner(cell.WorldCorners, vertex);
                if (corner < 0 || cell.Footprint?[corner % 4]?.Length != count)
                    return null;
                var axisUv = OctantUVW[corner];
                for (var axis = 0; axis < 3; axis++)
                {
                    var face = ExteriorFaceIndex[axis, (int)axisUv[axis]];
                    if (cell.SolidContext != null && !IsFaceShared(cell.WorldCorners, face) &&
                        cell.SolidContext.HasFace(cell.WorldCorners, face)) return null;
                }

                var octant = OrderedOctant(cell.WorldCorners, corner, 0, 2, 1);
                var height = octant[3] - octant[0];
                if (height.sqrMagnitude < 1e-8f || Mathf.Abs(Vector3.Dot(height.normalized, up)) < 0.999f)
                    return null;
                var a = corner ^ 1;
                var b = corner ^ 3;
                var start = octant[1];
                var end = octant[4];
                if (Vector3.Dot(Vector3.Cross(start - origin, end - origin), up) > 0f)
                {
                    (start, end) = (end, start);
                    (a, b) = (b, a);
                }
                var sector = new RadialSector
                {
                    StartKey = VertexKey(cell.WorldCorners[a]), EndKey = VertexKey(cell.WorldCorners[b]),
                    Start = start, End = end, Center = octant[5]
                };
                var above = corner < 4;
                var layer = above ? upper : lower;
                var previousHeight = above ? upperHeight : lowerHeight;
                if (layer.Count != 0 && (previousHeight - height).sqrMagnitude > 1e-6f) return null;
                layer.Add(sector);
                if (above) upperHeight = height;
                else lowerHeight = height;
            }

            var ring = new RadialSector[count];
            if (shifted && upper.Count == 2 && lower.Count == 2)
            {
                var shift = GetShiftedRadialJoint(participants[0], first.Footprint[firstCorner % 4],
                    origin, up, upper, lower, upperHeight, lowerHeight, ring);
                if (shift != null) return shift;
            }
            if (twoRecesses)
            {
                return GetDoubleRadialRecess(participants[0], first.Footprint[firstCorner % 4],
                    origin, up, upper, lower, upperHeight, lowerHeight, ring);
            }
            if (count == 3 && participants.Count == 3)
            {
                var swapLayers = upper.Count == 2;
                return GetRadialTransition(participants[0], origin,
                    swapLayers ? lower : upper, swapLayers ? upper : lower,
                    swapLayers ? lowerHeight : upperHeight, swapLayers ? upperHeight : lowerHeight,
                    ring, swapLayers, first, firstCorner);
            }
            if (upper.Count == count - 1 && lower.Count == count - 1)
            {
                if (count == 3 && upper.Exists(sector => !lower.Exists(other => MatchesSector(sector, other))))
                {
                    return GetRadialTransition(participants[0], origin, upper, lower, upperHeight,
                        lowerHeight, ring, false, first, firstCorner);
                }
                return GetRadialInsideStrip(participants[0], origin, up, upper, lower, upperHeight, lowerHeight,
                    ring, first, firstCorner);
            }
            var complement = participants.Count == count + 1;
            Vector3 inward;
            if (complement)
            {
                var full = upper.Count == count ? upper : lower;
                var single = upper.Count == count ? lower : upper;
                if (full.Count != count || single.Count != 1) return null;
                var start = full.FindIndex(sector => sector.StartKey == single[0].EndKey);
                if (start < 0 || !OrderRadialSectors(full, start, ring) ||
                    ring[count - 1].StartKey != single[0].StartKey || ring[count - 1].EndKey != single[0].EndKey)
                    return null;
                inward = upper.Count == count ? lowerHeight : upperHeight;
            }
            else
            {
                var filled = upper.Count == 0 ? lower : upper;
                if (filled.Count != count - 1 || (upper.Count != 0 && lower.Count != 0)) return null;
                var start = filled.FindIndex(sector => !filled.Exists(previous => previous.EndKey == sector.StartKey));
                if (start < 0 || !OrderRadialSectors(filled, start, ring)) return null;
                var a = ring[count - 2].End;
                var b = ring[0].Start;
                if (Vector3.Dot(Vector3.Cross(a - origin, b - origin), up) >= -1e-6f) return null;
                if (!TryGetFootprintCenter(first, firstCorner, a - origin, b - origin, out var center)) return null;
                ring[count - 1] = new RadialSector { Start = a, End = b, Center = origin + center };
                inward = upper.Count == 0 ? lowerHeight : upperHeight;
            }

            var prefab = GetRadialCapPrefab(count);
            if (prefab == null) return null;
            return new VertexJoint
            {
                Owner = participants[0],
                Mask = complement ? count + 8 : count,
                Rule = new VertexJointRule { Prefab = prefab, Rotation = Quaternion.identity },
                RadialCap = new RadialCapFrame { Origin = origin, Height = inward, Ring = ring },
                ReverseWinding = (Vector3.Dot(inward, up) < 0f) != complement
            };
        }

        private static VertexJoint GetDoubleRadialRecess(string owner,
            FootprintSector[] footprint, Vector3 origin, Vector3 up, List<RadialSector> upper, List<RadialSector> lower,
            Vector3 upperHeight, Vector3 lowerHeight, RadialSector[] ring)
        {
            var count = ring.Length;
            var partial = upper.Count == count - 2 ? upper : lower;
            var other = upper.Count == count - 2 ? lower : upper;
            if (partial.Count != count - 2 || (other.Count != 0 && other.Count != count)) return null;
            var cap = other.Count == 0;
            var height = upper.Count == count - 2 ? upperHeight : lowerHeight;
            var otherHeight = upper.Count == count - 2 ? lowerHeight : upperHeight;
            var full = ReadRadialFootprint(footprint, origin, up);
            const int empty = 5;
            var occupied = ((1 << count) - 1) ^ empty;
            var mask = cap ? occupied << count : occupied | (((1 << count) - 1) << count);
            var prefab = GetRadialCapPrefab(count, mask);
            if (prefab == null) return null;

            for (var index = 0; index < count; index++)
            {
                var start = full[index];
                if (partial.Exists(sector => MatchesSector(sector, start))) continue;
                if (!OrderRadialSectors(full, index, ring)) continue;
                var secondHole = ring[2];
                if (partial.Exists(sector => MatchesSector(sector, secondHole))) continue;

                var upHeight = cap ? height : otherHeight;
                return new VertexJoint
                {
                    Owner = owner, Mask = mask,
                    Rule = new VertexJointRule { Prefab = prefab, Rotation = Quaternion.identity },
                    RadialCap = new RadialCapFrame
                    {
                        Origin = origin, Height = upHeight, LowerHeight = cap ? Vector3.zero : height, Ring = ring
                    },
                    ReverseWinding = Vector3.Dot(upHeight, up) < 0f
                };
            }
            return null;
        }

        private static VertexJoint GetShiftedRadialJoint(string owner, FootprintSector[] footprint,
            Vector3 origin, Vector3 up, List<RadialSector> upper, List<RadialSector> lower,
            Vector3 upperHeight, Vector3 lowerHeight, RadialSector[] ring)
        {
            var count = ring.Length;
            var full = ReadRadialFootprint(footprint, origin, up);
            for (var index = 0; index < count; index++)
            {
                var shared = full[index];
                if (!upper.Exists(sector => MatchesSector(sector, shared)) ||
                    !lower.Exists(sector => MatchesSector(sector, shared)) ||
                    !OrderRadialSectors(full, index, ring))
                    continue;

                var upperSlot = FindOtherRadialSlot(upper, ring);
                var lowerSlot = FindOtherRadialSlot(lower, ring);
                if (upperSlot < 0 || lowerSlot < 0) return null;

                // Shift prefabs put the shared sector first and the connected pair below it.
                var inverted = lowerSlot != 1 && lowerSlot != count - 1;
                if (inverted) (lowerSlot, upperSlot) = (upperSlot, lowerSlot);
                if (lowerSlot != 1 && lowerSlot != count - 1) return null;
                var reflected = lowerSlot == count - 1;
                if (reflected) upperSlot = count - upperSlot;
                var mask = 3 | ((1 | 1 << upperSlot) << count);
                var prefab = GetRadialCapPrefab(count, mask);
                if (prefab == null) return null;
                if (reflected)
                {
                    // Mirror across the middle of the shared sector and reverse each sector's edges.
                    var reversed = new RadialSector[count];
                    for (var sector = 0; sector < count; sector++)
                    {
                        var source = ring[(count - sector) % count];
                        (source.Start, source.End) = (source.End, source.Start);
                        reversed[sector] = source;
                    }
                    ring = reversed;
                }

                return new VertexJoint
                {
                    Owner = owner, Mask = mask,
                    Rule = new VertexJointRule { Prefab = prefab, Rotation = Quaternion.identity },
                    RadialCap = new RadialCapFrame
                    {
                        Origin = origin, Height = inverted ? lowerHeight : upperHeight,
                        LowerHeight = inverted ? upperHeight : lowerHeight, Ring = ring
                    },
                    ReverseWinding = inverted != reflected
                };
            }
            return null;
        }

        private static int FindOtherRadialSlot(List<RadialSector> layer, RadialSector[] ring)
        {
            var other = layer.Find(sector => !MatchesSector(sector, ring[0]));
            return System.Array.FindIndex(ring, 1, sector => MatchesSector(sector, other));
        }

        private static List<RadialSector> ReadRadialFootprint(FootprintSector[] footprint, Vector3 origin, Vector3 up)
        {
            var sectors = new List<RadialSector>(footprint.Length);
            foreach (var sector in footprint)
            {
                var a = sector.EdgeA;
                var b = sector.EdgeB;
                if (Vector3.Dot(Vector3.Cross(a, b), up) > 0f) (a, b) = (b, a);
                sectors.Add(new RadialSector
                {
                    Start = origin + a, End = origin + b, Center = origin + sector.Center,
                    StartKey = VertexKey(origin + a * 2f), EndKey = VertexKey(origin + b * 2f)
                });
            }
            return sectors;
        }

        private static VertexJoint GetRadialTransition(string owner, Vector3 origin,
            List<RadialSector> upper, List<RadialSector> lower, Vector3 upperHeight, Vector3 lowerHeight,
            RadialSector[] ring, bool swapLayers, CellRecord first, int firstCorner)
        {
            if (lower.Count != 2 || (upper.Count != 1 && upper.Count != 2)) return null;
            var mask = upper.Count == 1 ? 0x0B : 0x2B;
            var prefab = GetRadialCapPrefab(3, mask);
            if (prefab == null) return null;
            var start = lower.FindIndex(sector => !lower.Exists(previous => previous.EndKey == sector.StartKey));
            if (start < 0 || !OrderRadialSectors(lower, start, ring)) return null;
            if (upper.Count == 2)
            {
                var missing = upper.FindIndex(sector => !lower.Exists(other => MatchesSector(sector, other)));
                if (missing < 0 || upper[missing].StartKey != ring[1].EndKey || upper[missing].EndKey != ring[0].StartKey)
                    return null;
                ring[2] = upper[missing];
            }
            else
            {
                if (!lower.Exists(sector => MatchesSector(sector, upper[0]))) return null;
                var a = ring[1].End;
                var b = ring[0].Start;
                if (!TryGetFootprintCenter(first, firstCorner, a - origin, b - origin, out var center)) return null;
                ring[2] = new RadialSector { Start = a, End = b, Center = origin + center };
            }
            var reflected = upper.Exists(sector => MatchesSector(sector, ring[1]));
            return new VertexJoint
            {
                Owner = owner,
                Mask = mask,
                Rule = new VertexJointRule { Prefab = prefab, Rotation = Quaternion.identity },
                RadialCap = new RadialCapFrame
                {
                    Origin = origin, Height = upperHeight, LowerHeight = lowerHeight, Ring = ring, Reflected = reflected
                },
                ReverseWinding = reflected != swapLayers
            };
        }

        private static bool MatchesSector(RadialSector a, RadialSector b) =>
            a.StartKey == b.StartKey && a.EndKey == b.EndKey;

        private static VertexJoint GetRadialInsideStrip(string owner, Vector3 origin, Vector3 up,
            List<RadialSector> upper, List<RadialSector> lower, Vector3 upperHeight, Vector3 lowerHeight,
            RadialSector[] ring, CellRecord first, int firstCorner)
        {
            const int mask = 0x5F;
            if (!vertexJointRules.TryGetValue(mask, out var rule)) return null;
            var start = upper.FindIndex(sector => !upper.Exists(previous => previous.EndKey == sector.StartKey));
            if (start < 0 || !OrderRadialSectors(upper, start, ring) ||
                upper.Exists(sector => !lower.Exists(other => MatchesSector(sector, other))))
                return null;

            var a = ring[upper.Count - 1].End - origin;
            var b = ring[0].Start - origin;
            if (Vector3.Dot(Vector3.Cross(a, b), up) >= -1e-6f) return null;
            if (!TryGetFootprintCenter(first, firstCorner, a, b, out var center)) return null;

            var points = new Vector3[27];
            var known = new bool[27];
            for (var y = -1; y <= 1; y++)
            for (var x = 0; x <= 1; x++)
            for (var z = 0; z <= 1; z++)
            {
                var index = JointPointIndex(new Vector3Int(x, y, z));
                var footprint = x == 1 && z == 1 ? center : a * x + b * z;
                points[index] = origin + footprint + (y < 0 ? lowerHeight : upperHeight * y);
                known[index] = true;
            }
            return CreateVertexJoint(owner, mask, rule, points, known);
        }

        private static GameObject GetRadialCapPrefab(int count, int mask = 0) =>
            radialPrefabs.TryGetValue((count, mask), out var prefab) ? prefab : null;

        private static bool OrderRadialSectors(List<RadialSector> sectors, int start, RadialSector[] ring)
        {
            var index = start;
            for (var i = 0; i < sectors.Count; i++)
            {
                if (index < 0 || (i != 0 && index == start)) return false;
                ring[i] = sectors[index];
                var end = ring[i].EndKey;
                index = sectors.FindIndex(sector => sector.StartKey == end);
            }
            return sectors.Count == ring.Length ? index == start : index < 0;
        }

        private static Vector3 WarpRadialCap(RadialCapFrame frame, Vector3 source)
        {
            // The Blender mesh is authored in the XY footprint plane. The FBX
            // importer stores its horizontal coordinates on negative X and Z.
            var x = -source.x;
            var z = -source.z;
            var theta = Mathf.Atan2(z, x);
            var step = 2f * Mathf.PI / frame.Ring.Length;
            if (frame.Reflected)
            {
                var radius = Mathf.Sqrt(x * x + z * z);
                theta = -step - theta;
                x = radius * Mathf.Cos(theta);
                z = radius * Mathf.Sin(theta);
            }
            var index = Mathf.FloorToInt(Mathf.Repeat(theta, 2f * Mathf.PI) / step) % frame.Ring.Length;
            var start = index * step;
            var end = start + step;
            var denominator = Mathf.Sin(step);
            var u = (x * Mathf.Sin(end) - z * Mathf.Cos(end)) / denominator;
            var v = (z * Mathf.Cos(start) - x * Mathf.Sin(start)) / denominator;
            var sector = frame.Ring[index];
            return Vector3.LerpUnclamped(
                Vector3.LerpUnclamped(frame.Origin, sector.Start, u),
                Vector3.LerpUnclamped(sector.End, sector.Center, u), v) +
                (source.y >= 0f ? frame.Height * source.y : frame.LowerHeight * -source.y);
        }
    }
}
