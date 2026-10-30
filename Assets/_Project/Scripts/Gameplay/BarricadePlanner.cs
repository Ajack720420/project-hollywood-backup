using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// Finds where knock-over barricades can stand (BarricadeRules): walkable points in a corridor between two tall walls
    /// (a hallway, a store aisle, the alley between two buildings or a fence and a house) that is open along its length,
    /// with the walls carrying on past both sides of the piece, so a doorway or a gap in a wall never qualifies. The
    /// piece is chosen to suit the corridor (BarricadeRules.Choose) and stands against one wall, tall enough to lie wall to
    /// wall when pulled over. Its upright and fallen volumes must be empty and the floor under the fall flat. Spots keep
    /// away from doors, hiding spots and the given points (spawns) and are spread out. Static scenery only, so the answer
    /// is the same every match.
    /// </summary>
    public static class BarricadePlanner
    {
        public readonly struct Spot
        {
            /// <summary>
            /// Floor point under the middle of the standing piece. A corridor piece falls toward <see cref="fall"/> and
            /// <see cref="height"/> is how tall it is; a door blocker slides <see cref="height"/> metres along
            /// <see cref="fall"/> to cover the doorway.
            /// </summary>
            public readonly Vector3 position, fall;
            public readonly float height;
            public readonly int kind;
            /// <summary>0 a corridor piece; door blockers 1 (front faces +Along, into the room) or 2 (front faces -Along).</summary>
            public readonly byte mode;
            public Spot(Vector3 position, Vector3 fall, float height, int kind, byte mode = 0)
            { this.position = position; this.fall = fall; this.height = height; this.kind = kind; this.mode = mode; }
            public float Yaw => Quaternion.LookRotation(fall).eulerAngles.y;
            /// <summary>Along the corridor (the way people run through it); for a door blocker, through the door.</summary>
            public Vector3 Along => Vector3.Cross(Vector3.up, fall).normalized;
            /// <summary>Middle of the fallen piece (or of a door blocker across its doorway), on the floor.</summary>
            public Vector3 FallenCentre => mode != 0 ? position + fall * height : position + fall * (BarricadeRules.Depth(kind) * .5f + height * .5f);
        }

        private const float Cell = 1.1f, Eye = 1f, Head = 1.5f;

        /// <summary>Why points were turned down on the last <see cref="Find"/>, for tuning and the tests' logs.</summary>
        public static string LastReport { get; private set; } = "";
        private static int _sampled, _noWalls, _width, _low, _closed, _doorway, _blocked;
        /// <summary>A few of the points turned down for each reason (reason, point, corridor width), for surveying a map.</summary>
        public static readonly List<(string reason, Vector3 point, float width)> Rejected = new List<(string, Vector3, float)>();
        private static void Reject(string reason, Vector3 point, float width) { if (Rejected.Count < 4000) Rejected.Add((reason, point, width)); }

        /// <summary>Spots for this map. <paramref name="wideClear"/> (tip-line phone spots) are kept further off than <paramref name="keepClear"/>.</summary>
        public static List<Spot> Find(IEnumerable<Vector3> keepClear, int seed, IEnumerable<Vector3> wideClear = null)
        {
            var candidates = new List<Spot>();
            var tri = NavMesh.CalculateTriangulation();
            var seen = new HashSet<long>();
            var scatter = new System.Random(seed ^ 0x5f3759df);
            _sampled = _noWalls = _width = _low = _closed = _doorway = _blocked = 0;
            Rejected.Clear();
            // Points spread over every walkable triangle about a cell apart (the triangles' corners alone miss the middle of
            // a straight hallway, which is exactly where a barricade goes).
            for (int t = 0; t + 2 < tri.indices.Length; t += 3)
            {
                Vector3 a = tri.vertices[tri.indices[t]], b = tri.vertices[tri.indices[t + 1]], c = tri.vertices[tri.indices[t + 2]];
                float area = Vector3.Cross(b - a, c - a).magnitude * .5f;
                int samples = Mathf.Clamp(Mathf.CeilToInt(area / (Cell * Cell)), 1, 4000);
                for (int k = 0; k < samples; k++)
                {
                    float u = (float)scatter.NextDouble(), v = (float)scatter.NextDouble();
                    if (u + v > 1f) { u = 1f - u; v = 1f - v; }
                    Vector3 p = a + (b - a) * u + (c - a) * v;
                    long key = ((long)Mathf.FloorToInt(p.x / Cell) << 40) ^ ((long)Mathf.FloorToInt(p.z / Cell) << 16) ^ Mathf.FloorToInt(p.y / 2f);
                    if (!seen.Add(key)) continue;
                    _sampled++;
                    if (TrySpot(p, scatter.Next(), out var spot)) candidates.Add(spot);
                }
            }

            var clear = new List<Vector3>(keepClear);
            foreach (var door in Object.FindObjectsByType<Interaction.DoorInteractable>(FindObjectsSortMode.None)) clear.Add(door.transform.position);
            foreach (var hide in Object.FindObjectsByType<Interaction.HidingSpotInteractable>(FindObjectsSortMode.None))
            { clear.Add(hide.transform.position); if (hide.entryPoint) clear.Add(hide.entryPoint.position); }

            // A fixed shuffle (the same each match on this map), then keep every spot far enough from the ones already taken.
            var random = new System.Random(seed);
            for (int i = candidates.Count - 1; i > 0; i--) { int j = random.Next(i + 1); (candidates[i], candidates[j]) = (candidates[j], candidates[i]); }
            var chosen = new List<Spot>();
            foreach (var spot in candidates)
            {
                if (chosen.Count >= BarricadeRules.MaxBarricades) break;
                bool ok = true;
                foreach (var c in clear) if (Near(c, spot.position, BarricadeRules.KeepClear) || Near(c, spot.FallenCentre, BarricadeRules.KeepClear)) { ok = false; break; }
                if (ok && wideClear != null) foreach (var c in wideClear) if (Near(c, spot.position, BarricadeRules.KeepClearOfPhones) || Near(c, spot.FallenCentre, BarricadeRules.KeepClearOfPhones)) { ok = false; break; }
                if (ok) foreach (var taken in chosen) if (Near(taken.position, spot.position, BarricadeRules.Spacing)) { ok = false; break; }
                if (ok) chosen.Add(spot);
            }
            LastReport = $"sampled {_sampled}: no walls {_noWalls}, no piece fits {_width}, low walls {_low}, closed ends {_closed}, doorways {_doorway}, no room {_blocked}; " +
                         $"corridors {candidates.Count}, placed {chosen.Count}";
            return chosen;
        }

        /// <summary>Why doors were turned down on the last <see cref="FindDoors"/>.</summary>
        public static string LastDoorReport { get; private set; } = "";

        /// <summary>
        /// Door blockers: for each real door (DoorInteractable), a piece that belongs in that part of the map
        /// (BarricadeRules.DoorKindsFor), standing flush against the wall beside the doorway on the side the door doesn't
        /// swing into, with room to slide across it and room in front for a guest to reach it. Never one leaf of a double
        /// door (the other would stay open). Some doors, not all:
        /// spread out by DoorSpacing, kept off the corridor pieces and <paramref name="keepClear"/> (spawns, phones, pickups).
        /// </summary>
        public static List<Spot> FindDoors(IEnumerable<Vector3> keepClear, IEnumerable<Spot> taken, int seed)
        {
            var doors = new List<Interaction.DoorInteractable>(Object.FindObjectsByType<Interaction.DoorInteractable>(FindObjectsSortMode.None));
            doors.Sort((a, b) => a.TraversalCenter.x != b.TraversalCenter.x ? a.TraversalCenter.x.CompareTo(b.TraversalCenter.x) : a.TraversalCenter.z.CompareTo(b.TraversalCenter.z));
            var random = new System.Random(seed ^ 0x2545f491);
            for (int i = doors.Count - 1; i > 0; i--) { int j = random.Next(i + 1); (doors[i], doors[j]) = (doors[j], doors[i]); }
            var clear = new List<Vector3>(keepClear);
            foreach (var hide in Object.FindObjectsByType<Interaction.HidingSpotInteractable>(FindObjectsSortMode.None))
            { clear.Add(hide.transform.position); if (hide.entryPoint) clear.Add(hide.entryPoint.position); }
            var chosen = new List<Spot>();
            int swingless = 0, wide = 0, crowded = 0, noFit = 0, paired = 0;
            foreach (var door in doors)
            {
                if (chosen.Count >= BarricadeRules.MaxDoorBlockers) break;
                if (!DoorFrame(door, out Vector3 centre, out Vector3 room, out float leaf)) { swingless++; continue; }
                // One leaf of a double door: covering it would leave its twin wide open. Doors like that are left alone.
                bool twin = false;
                foreach (var other in doors)
                    if (other != door && Near(other.TraversalCenter, door.TraversalCenter, 2.2f)) { twin = true; break; }
                if (twin) { paired++; continue; }
                bool near = false;
                foreach (var c in clear) if (Near(c, centre, BarricadeRules.KeepClear)) { near = true; break; }
                foreach (var s in taken) if (!near && Near(s.position, centre, 4f)) near = true;
                foreach (var s in chosen) if (!near && Near(s.position, centre, BarricadeRules.DoorSpacing)) near = true;
                if (near) { crowded++; continue; }
                bool fits = false, coverable = false;
                var kinds = BarricadeRules.DoorKindsFor(MapLandmarks.Current.Area(centre));
                for (int k = 0; k < kinds.Length && !fits; k++)
                {
                    // Take turns through the area's pieces, so a street of identical houses doesn't get identical dressers.
                    int kind = kinds[(k + chosen.Count) % kinds.Length];
                    if (!BarricadeRules.CoversDoor(kind, leaf)) continue;
                    coverable = true;
                    foreach (int side in random.Next(2) == 0 ? new[] { 1, -1 } : new[] { -1, 1 })
                        if (TryDoorSpot(centre, room, leaf, kind, side, out var spot)) { chosen.Add(spot); fits = true; break; }
                }
                if (!coverable) wide++; else if (!fits) noFit++;
            }
            LastDoorReport = $"doors {doors.Count}: no swing side {swingless}, double doors {paired}, too wide {wide}, crowded {crowded}, no room beside {noFit}; placed {chosen.Count}";
            return chosen;
        }

        // The doorway on the floor, the side away from the door's swing (where a blocker can stand), and the leaf's width.
        private static bool DoorFrame(Interaction.DoorInteractable door, out Vector3 centre, out Vector3 room, out float leaf)
        {
            centre = door.TraversalCenter; room = Vector3.zero; leaf = 0f;
            Vector3 normal = door.TraversalNormal; normal.y = 0f;
            if (normal.sqrMagnitude < .01f || door.blockingCollider == null) return false;
            normal.Normalize();
            float swing = Vector3.Dot(door.OpenLeafCenter - door.TraversalCenter, normal);
            if (Mathf.Abs(swing) < .1f) return false;
            room = -Mathf.Sign(swing) * normal;
            if (!StaticScenery.Raycast(centre + Vector3.up * .3f, Vector3.down, 3f, out var floor)) return false;
            centre = floor.point;
            Vector3 size = door.blockingCollider.bounds.size, wall = Vector3.Cross(Vector3.up, normal);
            leaf = Mathf.Abs(size.x * wall.x) + Mathf.Abs(size.z * wall.z);
            return leaf > .5f;
        }

        // Against the wall beside the doorway on <paramref name="side"/>, sliding across it: every volume it uses is empty,
        // the wall is right behind it, the floor is flat and there is room in front for a guest.
        private static bool TryDoorSpot(Vector3 doorway, Vector3 room, float leaf, int kind, int side, out Spot spot)
        {
            spot = default;
            float width = BarricadeRules.Width(kind), depth = BarricadeRules.Depth(kind), height = BarricadeRules.Of(kind).minHeight;
            Vector3 wall = Vector3.Cross(Vector3.up, room);
            Vector3 blocked = doorway + room * (depth * .5f + .08f);
            float slide = leaf * .5f + width * .5f + .06f;
            Vector3 standing = blocked + wall * (side * slide);
            var facing = Quaternion.LookRotation(room);
            Vector3 half = new Vector3(width * .5f - .04f, height * .5f - .04f, depth * .5f - .04f);
            // Back to the wall, standing and slid across.
            if (!StaticScenery.Raycast(standing + Vector3.up, -room, depth * .5f + .35f, out var back) || Vector3.Dot(back.normal, room) < .7f) return false;
            if (StaticScenery.Blocked(standing + Vector3.up * (height * .5f + .04f), half, facing) ||
                StaticScenery.Blocked(blocked + Vector3.up * (height * .5f + .04f), half, facing) ||
                StaticScenery.Blocked((standing + blocked) * .5f + Vector3.up * (height * .5f + .04f), new Vector3(slide * .5f + half.x, half.y, half.z), facing)) return false;
            if (StaticScenery.Raycast(standing + Vector3.up * .2f, Vector3.up, height, out _)) return false;
            // Room in front to walk up to it.
            if (StaticScenery.Blocked(standing + room * (depth * .5f + .55f) + Vector3.up * .9f, new Vector3(width * .5f, .7f, .4f), facing)) return false;
            foreach (var p in new[] { standing, blocked, (standing + blocked) * .5f })
                if (!StaticScenery.Raycast(p + Vector3.up * .4f, Vector3.down, .8f, out var under) || Mathf.Abs(under.point.y - doorway.y) > .06f) return false;
            Vector3 slideDirection = -wall * side;
            spot = new Spot(standing, slideDirection, slide, kind, (byte)(side > 0 ? 1 : 2));
            return true;
        }

        private static bool Near(Vector3 a, Vector3 b, float distance) => Mathf.Abs(a.y - b.y) < 2.5f && new Vector2(a.x - b.x, a.z - b.z).sqrMagnitude < distance * distance;

        /// <summary>Is <paramref name="floor"/> in a corridor a barricade could close? The narrowest qualifying axis wins.</summary>
        public static bool TrySpot(Vector3 floor, int pick, out Spot spot)
        {
            spot = default;
            float best = float.MaxValue;
            Vector3 eye = floor + Vector3.up * Eye;
            for (int a = 0; a < 4; a++)
            {
                Vector3 across = Quaternion.Euler(0f, a * 45f, 0f) * Vector3.forward;
                // A cheap look first (most of the map is open ground), then the careful static-only one.
                if (!Physics.Raycast(eye, across, BarricadeRules.MaxPassage, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ||
                    !Physics.Raycast(eye, -across, BarricadeRules.MaxPassage, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ||
                    !Wall(eye, across, out float near) || !Wall(eye, -across, out float far)) { _noWalls++; continue; }
                float width = near + far;
                if (width < BarricadeRules.MinPassage || width > BarricadeRules.MaxPassage || width >= best ||
                    !BarricadeRules.Choose(width, pick, out int kind, out float height)) { _width++; if (width < 6f) Reject("width", floor, width); continue; }
                // Tall walls (not a sofa back or a counter), and open both ways along the corridor.
                if (!Wall(floor + Vector3.up * Head, across, out float nearHigh) || !Wall(floor + Vector3.up * Head, -across, out float farHigh) ||
                    Mathf.Abs(nearHigh - near) > .3f || Mathf.Abs(farHigh - far) > .3f) { _low++; Reject("low", floor, width); continue; }
                Vector3 along = Vector3.Cross(Vector3.up, across);
                float open = BarricadeRules.Width(kind) * .5f + BarricadeRules.RunUp;
                if (StaticScenery.Raycast(eye, along, open, out _) || StaticScenery.Raycast(eye, -along, open, out _)) { _closed++; Reject("closed", floor, width); continue; }
                if (!Corridor(eye, across, along, width, BarricadeRules.Width(kind) * .5f + BarricadeRules.CorridorMargin)) { _doorway++; Reject("doorway", floor, width); continue; }
                float depth = BarricadeRules.Depth(kind);
                // Stands against the near wall, falls across toward the far one.
                Vector3 wall = floor + across * near;
                Vector3 position = wall - across * (depth * .5f + .03f);
                if (!Fits(position, -across, height, kind)) { _blocked++; Reject("room", floor, width); continue; }
                best = width;
                spot = new Spot(position, -across, height, kind);
            }
            return best < float.MaxValue;
        }

        // The walls carry on past both sides of the piece at much the same width: a corridor, not a doorway in a wall.
        private static bool Corridor(Vector3 eye, Vector3 across, Vector3 along, float width, float reach)
        {
            foreach (float step in new[] { -1f, -.5f, .5f, 1f })
            {
                Vector3 from = eye + along * (step * reach);
                if (!Wall(from, across, out float near) || !Wall(from, -across, out float far) ||
                    Mathf.Abs(near + far - width) > BarricadeRules.CorridorWidthDrift) return false;
            }
            return true;
        }

        private static bool Wall(Vector3 from, Vector3 direction, out float distance)
        {
            distance = 0f;
            if (!StaticScenery.Raycast(from, direction, BarricadeRules.MaxPassage, out var hit) || Mathf.Abs(Vector3.Dot(hit.normal, direction)) < .7f) return false;
            distance = hit.distance;
            return true;
        }

        // Room to stand (and the ceiling over it), room to fall, and a flat floor under the whole fall.
        private static bool Fits(Vector3 position, Vector3 fall, float height, int kind)
        {
            float width = BarricadeRules.Width(kind), depth = BarricadeRules.Depth(kind);
            if (!StaticScenery.Raycast(position + Vector3.up * .5f, Vector3.down, 1f, out var ground)) return false;
            float floorY = ground.point.y;
            if (Mathf.Abs(floorY - position.y) > .3f) return false;
            var facing = Quaternion.LookRotation(fall);
            Vector3 standCentre = new Vector3(position.x, floorY + height * .5f + .05f, position.z);
            if (StaticScenery.Blocked(standCentre, new Vector3(width * .5f - .05f, height * .5f - .05f, depth * .5f - .05f), facing)) return false;
            if (StaticScenery.Raycast(standCentre, Vector3.up, height * .5f + .3f, out _)) return false;
            Vector3 fallen = new Vector3(position.x, floorY, position.z) + fall * (depth * .5f + height * .5f);
            if (StaticScenery.Blocked(fallen + Vector3.up * (depth * .5f + .08f), new Vector3(width * .5f - .05f, depth * .5f, height * .5f - .12f), facing)) return false;
            for (int i = 0; i <= 4; i++)
                foreach (float side in new[] { -.4f, .4f })
                {
                    Vector3 p = new Vector3(position.x, floorY, position.z) + fall * (depth * .5f + height * i / 4f) + Vector3.Cross(Vector3.up, fall) * (width * side);
                    if (!StaticScenery.Raycast(p + Vector3.up * .4f, Vector3.down, .8f, out var under) || Mathf.Abs(under.point.y - floorY) > .12f) return false;
                }
            return true;
        }
    }
}
