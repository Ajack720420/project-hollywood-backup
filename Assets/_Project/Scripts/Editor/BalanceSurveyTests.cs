#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Interaction;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ProjectHollywood.Editor.Tests
{
    /// <summary>
    /// Measures a map for the balance review: how big it really is on foot, how far you can see, how much there is to hide in, and how
    /// far the objective is. Changes nothing. Recordings/BalanceSurvey_2026-11-05/map_*.txt
    /// </summary>
    public sealed partial class ControllerMenuPlayTests
    {
        private const string SurveyFolder = "Recordings/BalanceSurvey_2026-11-05";
        private static readonly Regex Plants = new Regex("tree|oak|pine|cypress|palm|hedge|bush|shrub|boxwood|maple|birch|elm|spruce|fir_|fern|foliage|willow|conifer", RegexOptions.IgnoreCase);

        [Explicit("Writes a report; not part of the regular suite")]
        [UnityTest, Timeout(600000)]
        public IEnumerator BalanceSurveyDetroit() { yield return MapSurvey("DetroitNeighborhood", 18861); }

        [Explicit("Writes a report; not part of the regular suite")]
        [UnityTest, Timeout(600000)]
        public IEnumerator BalanceSurveyFreakwood() { yield return MapSurvey(FreakwoodHillsLayout.Scene, 18862); }

        [Explicit("Writes a report; not part of the regular suite")]
        [UnityTest, Timeout(600000)]
        public IEnumerator BalanceSurveyWhiteParty() { yield return MapSurvey(WhitePartyLayout.Scene, 18863); }

        private IEnumerator MapSurvey(string scene, ushort port)
        {
            SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
            var start = SessionController.Instance.StartSoloAsync(scene, SoloRole.Hunter, SoloDifficulty.Normal, 3, port);
            yield return Until(() => start.IsCompleted, "Solo host did not start", 120);
            Assert.IsTrue(start.Result.success, start.Result.errorMessage);
            yield return Until(() => MatchStateNetwork.Instance && MatchStateNetwork.Instance.IsSpawned, "no match", 200);
            var match = MatchStateNetwork.Instance;
            yield return Until(() => match.Phase.Value == MatchPhase.Playing, "the match never started", 200);
            yield return GameSeconds(1f);
            // Nothing is hunting anyone for this: the hunt isn't what's being measured.
            var map = MapLandmarks.Current;
            var rng = new System.Random(20261105);
            var report = new StringBuilder();
            report.AppendLine($"map {scene}");

            // ---- The floor you can walk on.
            var nav = NavMesh.CalculateTriangulation();
            var cumulative = new List<float>(); float area = 0f;
            Vector3 lo = Vector3.positiveInfinity, hi = Vector3.negativeInfinity;
            for (int t = 0; t + 2 < nav.indices.Length; t += 3)
            {
                Vector3 a = nav.vertices[nav.indices[t]], b = nav.vertices[nav.indices[t + 1]], c = nav.vertices[nav.indices[t + 2]];
                area += Vector3.Cross(b - a, c - a).magnitude * .5f;
                cumulative.Add(area);
                lo = Vector3.Min(lo, Vector3.Min(a, Vector3.Min(b, c))); hi = Vector3.Max(hi, Vector3.Max(a, Vector3.Max(b, c)));
            }
            report.AppendLine($"walkable area {area:0} m2 ({Mathf.Sqrt(area):0} m square equivalent); extent {hi.x - lo.x:0} x {hi.z - lo.z:0} m, height {hi.y - lo.y:0} m");
            Vector3 Sample()
            {
                float pick = (float)rng.NextDouble() * area;
                int i = cumulative.BinarySearch(pick); if (i < 0) i = ~i;
                i = Mathf.Clamp(i, 0, cumulative.Count - 1);
                Vector3 a = nav.vertices[nav.indices[i * 3]], b = nav.vertices[nav.indices[i * 3 + 1]], c = nav.vertices[nav.indices[i * 3 + 2]];
                float u = (float)rng.NextDouble(), v = (float)rng.NextDouble();
                if (u + v > 1f) { u = 1f - u; v = 1f - v; }
                return a + (b - a) * u + (c - a) * v;
            }
            var points = new List<Vector3>();
            for (int i = 0; i < 1800; i++) points.Add(Sample());
            yield return null;
            // Only what a player can actually get to: roofs and walled-off scraps of navmesh don't count.
            Vector3 hub = NavMesh.SamplePosition(match.TipLineFront(0), out var hubHit, 6f, NavMesh.AllAreas) ? hubHit.position : points[0];
            var hubPath = new NavMeshPath();
            int sampled = points.Count;
            var reachable = new List<Vector3>();
            for (int i = 0; i < points.Count; i++)
            {
                if (NavMesh.CalculatePath(hub, points[i], NavMesh.AllAreas, hubPath) && hubPath.corners.Length > 0 &&
                    (hubPath.status == NavMeshPathStatus.PathComplete || Vector3.Distance(hubPath.corners[hubPath.corners.Length - 1], points[i]) < 1.5f)) reachable.Add(points[i]);
                if (i % 100 == 0) yield return null;
            }
            points = reachable;
            float reachableArea = area * points.Count / sampled;
            report.AppendLine($"REACHABLE floor {reachableArea:0} m2 ({Mathf.Sqrt(reachableArea):0} m square equivalent), {100f * points.Count / sampled:0}% of the navmesh");

            // ---- Indoors or out, and how far you can see at eye height.
            bool Roofed(Vector3 p) => StaticScenery.Raycast(p + Vector3.up * 1.6f, Vector3.up, 7f, out _);
            float Sight(Vector3 eye, Vector3 direction, float reach) => StaticScenery.Raycast(eye, direction, reach, out var hit) ? hit.distance : reach;
            const float Far = 70f;
            var outdoorMeans = new List<float>(); var indoorMeans = new List<float>();
            int rays = 0, rays30 = 0, rays15 = 0, outdoorRays = 0, outdoor30 = 0, outdoor15 = 0;
            var nearestCover = new List<float>(); int outdoorSpots = 0, coverWithin3 = 0, coverWithin6 = 0;
            foreach (var p in points)
            {
                bool roof = Roofed(p);
                Vector3 eye = p + Vector3.up * 1.5f;
                float sum = 0f, nearest = Far;
                for (int d = 0; d < 16; d++)
                {
                    float s = Sight(eye, Quaternion.Euler(0f, d * 22.5f, 0f) * Vector3.forward, Far);
                    sum += s; rays++; if (s >= 30f) rays30++; if (s >= 15f) rays15++; nearest = Mathf.Min(nearest, s);
                    if (!roof) { outdoorRays++; if (s >= 30f) outdoor30++; if (s >= 15f) outdoor15++; }
                }
                (roof ? indoorMeans : outdoorMeans).Add(sum / 16f);
                if (!roof) { outdoorSpots++; nearestCover.Add(nearest); if (nearest <= 3f) coverWithin3++; if (nearest <= 6f) coverWithin6++; }
            }
            float Median(List<float> v) { if (v.Count == 0) return 0f; v.Sort(); return v[v.Count / 2]; }
            float indoorShare = indoorMeans.Count / (float)points.Count;
            report.AppendLine($"under a roof {indoorShare * 100f:0}% of walkable floor, outdoors {(1f - indoorShare) * 100f:0}%");
            report.AppendLine($"sightline at eye height (blocked by anything solid; plants without colliders don't block this): outdoors median {Median(outdoorMeans):0.0} m, indoors {Median(indoorMeans):0.0} m");
            report.AppendLine($"outdoor directions open past 15 m {100f * outdoor15 / Mathf.Max(1, outdoorRays):0}%, past 30 m {100f * outdoor30 / Mathf.Max(1, outdoorRays):0}%");
            report.AppendLine($"outdoors, nearest thing to get behind: median {Median(nearestCover):0.0} m; within 3 m on {100f * coverWithin3 / Mathf.Max(1, outdoorSpots):0}% of the floor, within 6 m on {100f * coverWithin6 / Mathf.Max(1, outdoorSpots):0}%");
            yield return null;

            // ---- If Diddy stands somewhere, what's the chance he can see a guest somewhere else?
            int[] seen = new int[3], tried = new int[3];
            float[] bands = { 15f, 30f, 60f };
            for (int i = 0; i < 9000; i++)
            {
                Vector3 a = points[rng.Next(points.Count)], b = points[rng.Next(points.Count)];
                float d = Vector3.Distance(a, b);
                int band = d < bands[0] ? 0 : d < bands[1] ? 1 : d < bands[2] ? 2 : -1;
                if (band < 0) continue;
                tried[band]++;
                if (!StaticScenery.Between(a + Vector3.up * 1.5f, b + Vector3.up * 1.2f)) seen[band]++;
            }
            report.AppendLine($"clear line between two random spots: under 15 m {100f * seen[0] / Mathf.Max(1, tried[0]):0}%, 15-30 m {100f * seen[1] / Mathf.Max(1, tried[1]):0}%, 30-60 m {100f * seen[2] / Mathf.Max(1, tried[2]):0}%");
            yield return null;

            // ---- How long it takes to get around.
            var path = new NavMeshPath();
            var lengths = new List<float>();
            float PathLength(Vector3 a, Vector3 b)
            {
                if (!NavMesh.CalculatePath(a, b, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete) return -1f;
                float l = 0f;
                for (int c = 1; c < path.corners.Length; c++) l += Vector3.Distance(path.corners[c - 1], path.corners[c]);
                return l;
            }
            for (int i = 0; i < 260; i++)
            {
                float l = PathLength(points[rng.Next(points.Count)], points[rng.Next(points.Count)]);
                if (l >= 0f) lengths.Add(l);
                if (i % 40 == 0) yield return null;
            }
            lengths.Sort();
            float mid = lengths.Count > 0 ? lengths[lengths.Count / 2] : 0f, far95 = lengths.Count > 0 ? lengths[(int)(lengths.Count * .95f)] : 0f;
            report.AppendLine($"walk between two random spots: median {mid:0} m, far end (95%) {far95:0} m ({lengths.Count}/260 reachable)");
            report.AppendLine($"at Diddy's sprint 5.25 m/s: median {mid / 5.25f:0} s, far end {far95 / 5.25f:0} s.  at a guest's run 6 m/s: median {mid / 6f:0} s, far end {far95 / 6f:0} s");

            // ---- The objective: how far from a piece of evidence to the nearest place to send it.
            var phones = map.phones.Select(s => s.position).ToArray();
            var stashToPhone = new List<float>();
            foreach (var stash in map.stashes)
            {
                if (!NavMesh.SamplePosition(stash.position, out var at, 3f, NavMesh.AllAreas)) continue;
                float best = float.MaxValue;
                foreach (var phone in phones)
                    if (NavMesh.SamplePosition(phone, out var to, 4f, NavMesh.AllAreas)) { float l = PathLength(at.position, to.position); if (l >= 0f && l < best) best = l; }
                if (best < float.MaxValue) stashToPhone.Add(best);
            }
            report.AppendLine($"evidence spots {map.stashes.Length} ({map.stashes.Count(st => !Roofed(st.position))} outdoors), Starlink spots {phones.Length}, deal tables {map.dealTables.Length}");
            report.AppendLine($"run from evidence to the NEAREST Starlink spot (of all spots, though only 2 are live at a time): median {Median(stashToPhone):0} m = {Median(stashToPhone) / 6f:0} s");

            // ---- Places to hide and things to fight with.
            var hideObjects = Object.FindObjectsByType<HidingSpotInteractable>(FindObjectsSortMode.None).Select(h => h.transform.position)
                .Concat(Object.FindObjectsByType<BuiltInClosetDoor>(FindObjectsSortMode.None).Select(h => h.transform.position)).ToList();
            int closets = hideObjects.Count, hidesOutdoors = hideObjects.Count(h => !Roofed(h));
            report.AppendLine($"hiding spots outdoors {hidesOutdoors} of {closets}");
            int doors = Object.FindObjectsByType<DoorInteractable>(FindObjectsSortMode.None).Length;
            int vaults = Object.FindObjectsByType<VaultObstacle>(FindObjectsSortMode.None).Length;
            var pickups = Object.FindObjectsByType<WorldItemPickup>(FindObjectsSortMode.None);
            report.AppendLine($"hiding spots {closets}, doors {doors}, vaults {vaults}, barricades {match.Barricades.Count}, gadgets on the floor {match.Gadgets.Count}");
            report.AppendLine("pickups: " + string.Join(", ", pickups.Where(p => p.IsAvailable.Value).GroupBy(p => p.itemType).Select(g => $"{g.Key} {g.Count()}")));
            float per = Mathf.Max(1f, reachableArea / 1000f);
            report.AppendLine($"hiding spots per 1000 m2 of floor {closets / per:0.0}");

            // ---- Plants.
            var renderers = Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None);
            int plantRenderers = 0; float plantFootprint = 0f;
            foreach (var r in renderers)
            {
                var filter = r.GetComponent<MeshFilter>();
                string names = r.name + " " + (filter != null && filter.sharedMesh != null ? filter.sharedMesh.name : "") + " " + (r.transform.parent != null ? r.transform.parent.name : "");
                if (!Plants.IsMatch(names)) continue;
                plantRenderers++;
            }
            int plantColliders = Object.FindObjectsByType<Collider>(FindObjectsSortMode.None).Count(c => !c.isTrigger && Plants.IsMatch(c.name + " " + (c.transform.parent != null ? c.transform.parent.name : "")));
            report.AppendLine($"plant renderers {plantRenderers} (some are merged batches), plant colliders {plantColliders}, plantFootprintUnused {plantFootprint:0}");
            report.AppendLine($"daylight map: {map.daylight}");

            Directory.CreateDirectory(SurveyFolder);
            File.WriteAllText(Path.Combine(SurveyFolder, $"map_{scene}.txt"), report.ToString());
            Debug.Log("[Survey] " + report);
        }
    }
}
#endif
