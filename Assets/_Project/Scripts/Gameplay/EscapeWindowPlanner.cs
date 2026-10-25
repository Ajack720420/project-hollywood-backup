using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;

namespace ProjectHollywood.Gameplay
{
    /// <summary>One opened back window: where a guest stands inside, where they land outside, and the window itself.</summary>
    [Serializable]
    public struct EscapeWindowSlot : INetworkSerializable, IEquatable<EscapeWindowSlot>
    {
        /// <summary>The window face at sill height (its middle along the wall).</summary>
        public Vector3 face;
        /// <summary>Flat, pointing out of the house.</summary>
        public Vector3 outward;
        public Vector3 inside, outside;
        /// <summary>Just outside the house's front door (the way in for the trick); zero when it has none.</summary>
        public Vector3 front;
        public float width, sill, top;
        /// <summary>Diddy's walk from inside to outside, for the record (metres).</summary>
        public float walkAround;
        public byte house;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref face); serializer.SerializeValue(ref outward);
            serializer.SerializeValue(ref inside); serializer.SerializeValue(ref outside); serializer.SerializeValue(ref front);
            serializer.SerializeValue(ref width); serializer.SerializeValue(ref sill); serializer.SerializeValue(ref top);
            serializer.SerializeValue(ref walkAround); serializer.SerializeValue(ref house);
        }

        public bool Equals(EscapeWindowSlot other) => face == other.face && outward == other.outward && inside == other.inside &&
            outside == other.outside && width == other.width && sill == other.sill && top == other.top && house == other.house;
    }

    /// <summary>
    /// Picks the back windows to open (HouseEscapeRules): for each house on the block, a ground-floor window on the side
    /// away from the street, with a clear floor inside, ground to land on outside, and a long walk round for Diddy. Host
    /// only (it needs the bots' navmesh); the result is replicated (MatchStateNetwork.EscapeWindows).
    /// </summary>
    public static class EscapeWindowPlanner
    {
        public static string LastReport { get; private set; } = "";
        public static readonly List<string> Rejected = new List<string>();

        public static List<EscapeWindowSlot> Plan()
        {
            var chosen = new List<EscapeWindowSlot>();
            Rejected.Clear();
            int candidates = 0, front = 0, upstairs = 0, noFloor = 0, noGround = 0, noRoute = 0, tooShort = 0;
            var path = new NavMeshPath();
            foreach (var house in HouseLayout.All)
            {
                if (!MapLandmarks.InStreetBlock(house.walls.center)) continue;
                // The street runs east-west through the middle of the block: the back is away from it.
                Vector3 back = new Vector3(0f, 0f, house.walls.center.z >= 0f ? 1f : -1f);
                var options = new List<(float score, EscapeWindowSlot slot)>();
                foreach (var window in house.windows)
                {
                    if (!HouseLayout.WindowBounds(window, out var b)) continue;
                    candidates++;
                    Vector3 outward = HouseLayout.Outward(house, b);
                    if (Vector3.Dot(outward, back) < .7f) { front++; continue; }
                    Vector3 along = Vector3.Cross(Vector3.up, outward);
                    float width = Mathf.Abs(Vector3.Dot(b.size, along));
                    Vector3 face = b.center; face.y = b.min.y;
                    // Somewhere to stand inside, in front of the window and below its sill: often a bed, a couch or a counter
                    // sits right under it, so the nearest clear floor within a couple of metres (a guest scrambles over).
                    if (!StandPoint(face, outward, along, width, -1f, house.walls, out var inside, out float sill))
                    {
                        if (sill > HouseEscapeRules.MaxSill) upstairs++; else noFloor++;
                        Reject(window, sill > HouseEscapeRules.MaxSill ? $"upstairs (sill {sill:F2})" : "no clear floor in front of it"); continue;
                    }
                    if (width < HouseEscapeRules.MinWidth) { upstairs++; Reject(window, $"narrow {width:F2}"); continue; }
                    // And clear ground outside to land on, past whatever's against the wall (an AC unit, a meter, bushes).
                    if (!StandPoint(face, outward, along, width, 1f, house.walls, out var outside, out _)) { noGround++; Reject(window, "nowhere to land"); continue; }
                    var inHit = new NavMeshHit { position = inside }; var outHit = new NavMeshHit { position = outside };
                    // Diddy's way round: there has to be one (a guest must be able to get away from the yard too), and it must be long.
                    bool routed = NavMesh.CalculatePath(inHit.position, outHit.position, NavMesh.AllAreas, path) && path.status == NavMeshPathStatus.PathComplete;
                    if (!routed) { noRoute++; Reject(window, "yard not connected"); continue; }
                    float walk = 0f;
                    for (int i = 1; i < path.corners.Length; i++) walk += Vector3.Distance(path.corners[i - 1], path.corners[i]);
                    // What the trick buys: Diddy stuck at the front door, going round to where they landed.
                    bool hasFront = FrontDoorStep(house, back, out var frontStep);
                    if (hasFront && NavMesh.CalculatePath(frontStep, outHit.position, NavMesh.AllAreas, path) &&
                        path.status == NavMeshPathStatus.PathComplete)
                    {
                        float round = 0f;
                        for (int i = 1; i < path.corners.Length; i++) round += Vector3.Distance(path.corners[i - 1], path.corners[i]);
                        walk = round;
                    }
                    if (walk < HouseEscapeRules.MinWalkAround) { tooShort++; Reject(window, $"walk round only {walk:F1} m"); continue; }
                    options.Add((HouseEscapeRules.Score(walk, true), new EscapeWindowSlot
                    {
                        face = face, outward = outward, inside = inHit.position, outside = outHit.position, front = hasFront ? frontStep : Vector3.zero, width = width, sill = b.min.y,
                        top = b.max.y, walkAround = walk, house = (byte)house.index,
                    }));
                }
                options.Sort((x, y) => y.score.CompareTo(x.score));
                for (int i = 0; i < options.Count && i < HouseEscapeRules.PerHouse; i++) chosen.Add(options[i].slot);
            }
            LastReport = $"windows {candidates}: front/side {front}, upstairs or narrow {upstairs}, no floor {noFloor}, nowhere to land {noGround}, " +
                         $"yard cut off {noRoute}, back door too close {tooShort}; opened {chosen.Count}";
            return chosen;
        }

        // A navmesh point on one side of the window (side -1 inside, +1 outside), searched in front of it nearest first:
        // inside it must be below the sill by a diveable height and within the house; outside, below the sill, clear to
        // stand on and outside the house. sill reports the height of the sill above the inside point found (or tried).
        private static bool StandPoint(Vector3 face, Vector3 outward, Vector3 along, float width, float side, Bounds walls, out Vector3 point, out float sill)
        {
            point = default; sill = float.NaN;
            float[] reach = side < 0f ? new[] { .6f, .85f, 1.1f, 1.4f, 1.8f } : new[] { .9f, 1.2f, 1.6f, 2.0f, 2.5f };
            float lateral = Mathf.Max(0f, width * .5f - .15f);
            float[] across = { 0f, -lateral * .5f, lateral * .5f, -lateral, lateral };
            foreach (float d in reach)
                foreach (float l in across)
                {
                    Vector3 probe = face + outward * (side * d) + along * l;
                    // Inside the floor is a sill's height below; outside the yard can be well below the house floor.
                    probe.y = face.y - (side < 0f ? .8f : 1.3f);
                    if (!NavMesh.SamplePosition(probe, out var hit, side < 0f ? .7f : 1.4f, NavMesh.AllAreas)) continue;
                    Vector3 p = hit.position;
                    float out_ = Vector3.Dot(p - face, outward);
                    if (side < 0f ? out_ > -.35f : out_ < .6f) continue;                       // on the wrong side, or hugging the wall
                    if (Mathf.Abs(Vector3.Dot(p - face, along)) > width * .5f + .5f) continue;   // off to one side of the window
                    bool inHouse = walls.Contains(new Vector3(p.x, walls.center.y, p.z));
                    float height = face.y - p.y;
                    if (side < 0f)
                    {
                        sill = height;
                        if (!inHouse || height < HouseEscapeRules.MinSill || height > HouseEscapeRules.MaxSill) continue;
                    }
                    else if (inHouse || height < .2f || !GameplayPhysics.CanOccupy(p + Vector3.up * .05f, 1.8f, .36f, null)) continue;
                    point = p;
                    return true;
                }
            return false;
        }

        // Just outside the house's front door (the outside door on the street side).
        public static bool FrontDoorStep(HouseLayout.House house, Vector3 back, out Vector3 step)
        {
            step = default;
            foreach (var door in UnityEngine.Object.FindObjectsByType<Interaction.DoorInteractable>(FindObjectsSortMode.None))
            {
                if (HouseLayout.OutsideDoorHouse(door.TraversalCenter) != house || Vector3.Dot(door.TraversalCenter - house.walls.center, back) > 0f) continue;
                Vector3 normal = door.TraversalNormal; normal.y = 0f; normal.Normalize();
                Vector3 outward = -normal * Mathf.Sign(Vector3.Dot(house.walls.center - door.TraversalCenter, normal));
                if (NavMesh.SamplePosition(door.TraversalCenter + outward * 1.4f, out var hit, 1.2f, NavMesh.AllAreas)) { step = hit.position; return true; }
            }
            return false;
        }

        private static void Reject(Transform window, string why) => Rejected.Add($"{window.parent?.parent?.parent?.name}/{window.name}: {why}");

        private static float Flat(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;
    }
}
