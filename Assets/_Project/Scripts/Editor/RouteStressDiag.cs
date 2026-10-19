#if UNITY_EDITOR
// TEMP DIAGNOSTICS (route test investigation). Delete after use.
using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using ProjectHollywood.Interaction;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ProjectHollywood.Editor.Tests
{
    public sealed partial class ControllerMenuPlayTests
    {
        static string FollowerState(BotPathFollower route)
        {
            var t = typeof(BotPathFollower); var f = BindingFlags.Instance | BindingFlags.NonPublic;
            var corners = (Vector3[])t.GetField("_corners", f).GetValue(route);
            int corner = (int)t.GetField("_corner", f).GetValue(route);
            string c = corners == null ? "null" : string.Join(" ", corners.Select((p, i) => (i == corner ? "*" : "") + p.ToString("F2")));
            return $"corner={corner} corners=[{c}] door={t.GetField("_door", f).GetValue(route)} recoverUntil={t.GetField("_recoverUntil", f).GetValue(route)} recoveryPoint={((Vector3)t.GetField("_recoveryPoint", f).GetValue(route)):F2} lastSafe={((Vector3)t.GetField("_lastSafe", f).GetValue(route)):F2} previousSafe={((Vector3)t.GetField("_previousSafe", f).GetValue(route)):F2} destination={((Vector3)t.GetField("_destination", f).GetValue(route)):F2} blocker={t.GetField("_lastBlocker", f).GetValue(route)} time={Time.time:F2}";
        }

        // Mirrors BotPathFollower.Recover's candidate checks and says which one rejects each candidate.
        static void ExplainRecovery(BotPathFollower route)
        {
            var t = typeof(BotPathFollower); var f = BindingFlags.Instance | BindingFlags.NonPublic;
            var tr = route.transform; Vector3 pos = tr.position;
            var destination = (Vector3)t.GetField("_destination", f).GetValue(route);
            var previousSafe = (Vector3)t.GetField("_previousSafe", f).GetValue(route);
            var probeShape = (CapsuleCollider)t.GetField("_clearanceProbe", f).GetValue(route);
            var grounded = t.GetMethod("GroundedSegment", f);
            float[] angles = { 180, 135, -135, 90, -90, 45, -45, 0 };
            var probe = new NavMeshPath();
            for (int i = 0; i < 9; i++)
            {
                var candidate = i == 0 ? previousSafe : pos + Quaternion.Euler(0, angles[i - 1], 0) * tr.forward * 1.1f;
                string why;
                if (Vector3.Distance(candidate, pos) < .25f) why = "too close";
                else
                {
                    bool onRoute = BotNavigationWorld.Path(pos, candidate, probe, out var sampled) && probe.corners.Length <= 2;
                    string route1 = $"direct={BotNavigationWorld.Path(pos, candidate, probe, out _)}/{probe.status}/{probe.corners.Length}";
                    why = null;
                    if (!onRoute)
                    {
                        if (!NavMesh.SamplePosition(candidate, out var egress, .45f, NavMesh.AllAreas)) why = route1 + " no egress mesh";
                        else if (Mathf.Abs(egress.position.y - pos.y) > .4f) why = route1 + $" egress dy={egress.position.y - pos.y:F2}";
                        else if (!BotNavigationWorld.Path(egress.position, destination, probe, out _)) why = route1 + $" egress {egress.position:F2} cannot reach destination ({probe.status})";
                        else sampled = egress.position;
                    }
                    if (why == null)
                    {
                        float distance = Vector3.Distance(sampled, pos);
                        if (distance > 2) why = $"far {distance:F2}";
                        else if (!(bool)grounded.Invoke(route, new object[] { sampled })) why = $"not grounded to {sampled:F2}";
                        else
                        {
                            var blocker = BotCollisionSteering.Blocker(pos, sampled - pos, distance, tr, probeShape);
                            why = blocker ? $"blocked by {blocker.name} toward {sampled:F2}" : $"OK {sampled:F2}";
                        }
                    }
                }
                Debug.Log($"[RouteDiag] recovery candidate {i} {candidate:F2}: {why}");
            }
            bool startOk = NavMesh.SamplePosition(pos, out var start, .65f, NavMesh.AllAreas);
            if (startOk && NavMesh.SamplePosition(destination, out var end, .8f, NavMesh.AllAreas))
            { NavMesh.CalculatePath(start.position, end.position, NavMesh.AllAreas, probe); Debug.Log($"[RouteDiag] own path start {start.position:F2} (dy {start.position.y - pos.y:F2}) -> {end.position:F2}: {probe.status} corners={probe.corners.Length}"); }
            else Debug.Log($"[RouteDiag] own path: start sample {startOk}");
        }

        [UnityTest, Timeout(1800000)]
        public IEnumerator GameplayRevisionRouteStressDiag()
        {
            SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
            SessionController.Instance.preferredRole = PlayerRole.Hunter;
            var host = SessionController.Instance.StartLocalHostAsync("127.0.0.1", 7891, "DetroitNeighborhood");
            yield return Until(() => host.IsCompleted, "Host startup timed out");
            Assert.IsTrue(host.Result.success, host.Result.errorMessage);
            yield return Until(() => NetworkPlayerCharacter.LocalPlayer && MatchStateNetwork.Instance && MatchStateNetwork.Instance.IsSpawned, "Neighborhood did not load");
            var hunter = NetworkPlayerCharacter.LocalPlayer; var match = MatchStateNetwork.Instance;
            hunter.SetLobbyReadyRpc(true); var survivor = match.SpawnBotSurvivorServer();
            survivor.GetComponent<SurvivorTactics>().enabled = false;
            match.RequestAdvanceRoundOrEndServerRpc(); yield return null;
            match.RequestAdvanceRoundOrEndServerRpc(); yield return null;
            yield return Until(() => match.Phase.Value == MatchPhase.Playing, "Stress fixture did not start");
            hunter.IsBot.Value = true;
            hunter.GetComponent<HunterBotController>().enabled = false;
            var route = hunter.GetComponent<BotPathFollower>();
            var entries = Object.FindObjectsByType<HidingSpotInteractable>().Where(spot => spot.entryPoint && spot.entryPoint.position.y > .5f && spot.name.StartsWith("HidingSpot_House_")).ToList();
            foreach (var e in entries) Debug.Log($"[RouteDiag] entry {e.name} {e.entryPoint.position:F2}");
            var doors = Object.FindObjectsByType<DoorInteractable>();
            foreach (var d in doors.Where(d => Vector3.Distance(d.transform.position, new Vector3(31, 1, -20)) < 12 || Vector3.Distance(d.transform.position, new Vector3(31, 1, 20)) < 12))
                Debug.Log($"[RouteDiag] door {d.name} at {d.transform.position:F2} centre={d.TraversalCenter:F2} normal={d.TraversalNormal:F2} hinge={(d.hingePivot ? d.hingePivot.position.ToString("F2") : "-")} leaf={(d.blockingCollider ? d.blockingCollider.bounds.ToString() : "-")}");
            // Does an open leaf's carve close its own doorway on the navmesh?
            var probePath = new NavMeshPath();
            foreach (var d in doors.Where(d => d.hingePivot && d.blockingCollider && (Vector3.Distance(d.transform.position, new Vector3(31, 1, -20)) < 9 || Vector3.Distance(d.transform.position, new Vector3(31, 1, 20)) < 9)))
            {
                Vector3 c = d.TraversalCenter, n = d.TraversalNormal; c.y = d.blockingCollider.bounds.min.y + .05f;
                string Probe()
                {
                    bool a = NavMesh.SamplePosition(c + n * 1.1f, out var hi, .5f, NavMesh.AllAreas), b = NavMesh.SamplePosition(c - n * 1.1f, out var lo, .5f, NavMesh.AllAreas);
                    if (!a || !b) return $"sample {a}/{b}";
                    NavMesh.CalculatePath(hi.position, lo.position, NavMesh.AllAreas, probePath);
                    float len = 0; for (int k = 1; k < probePath.corners.Length; k++) len += Vector3.Distance(probePath.corners[k - 1], probePath.corners[k]);
                    bool direct = !NavMesh.Raycast(hi.position, lo.position, out var rh, NavMesh.AllAreas);
                    return $"{probePath.status} len={len:F1} direct={direct}{(direct ? "" : " hit " + rh.position.ToString("F2"))}";
                }
                d.IsOpen.Value = false; int f0 = Time.frameCount; while (Time.frameCount < f0 + 40) yield return null;
                string closed = Probe();
                d.IsOpen.Value = true; f0 = Time.frameCount; while (Time.frameCount < f0 + 60) yield return null;
                string open = Probe();
                d.IsOpen.Value = false; f0 = Time.frameCount; while (Time.frameCount < f0 + 40) yield return null;
                Debug.Log($"[RouteDiag] doorway {d.name} hinge={d.hingePivot.position:F2} centre={c:F2} normal={n:F2} leaf={d.blockingCollider.bounds.size:F2}: closed {closed} | open {open}");
            }
            var from = entries.OrderBy(e => Vector3.Distance(e.entryPoint.position, new Vector3(30.1f, 1, -22.65f))).First().entryPoint;
            var to = entries.OrderBy(e => Vector3.Distance(e.entryPoint.position, new Vector3(31.9f, 1, 22.65f))).First().entryPoint;
            Debug.Log($"[RouteDiag] stress from {(from.parent ? from.parent.name : from.name)} {from.position:F2} to {(to.parent ? to.parent.name : to.name)} {to.position:F2}");
            int failures = 0, trials = 0;
            foreach (int load in new[] { 0, 30, 70 })
            foreach (bool preopen in new[] { false, true })
            for (int repeat = 0; repeat < 2; repeat++)
            {
                foreach (var d in doors) d.IsOpen.Value = preopen && Vector3.Distance(d.transform.position, from.position) < 9;
                route.Clear();
                hunter.TeleportServer(from.position + Vector3.up * .05f, repeat == 0 ? 0 : 180);
                int settle = Time.frameCount; while (Time.frameCount < settle + 40) yield return null;
                Vector3 start = hunter.transform.position; float realStart = Time.realtimeSinceStartup, gameStart = Time.time; int frame0 = Time.frameCount, rec0 = route.Recoveries;
                var trace = new System.Collections.Generic.List<string>(); int lastFrame = Time.frameCount; float lastTrace = -1;
                route.SetDestination(to.position, true);
                while (!route.Reached && Time.realtimeSinceStartup < realStart + 30)
                {
                    if (!route.HasRoute) route.SetDestination(to.position, true);
                    bool wasCrossing = route.CrossingDoor;
                    route.Tick(true);
                    if (!wasCrossing && route.CrossingDoor)
                    {
                        var d0 = doors.Where(d => d.hingePivot).OrderBy(d => Vector3.Distance(d.hingePivot.position, hunter.transform.position)).First();
                        Vector3 rel = hunter.transform.position - d0.TraversalCenter;
                        trace.Add($"DOOR {d0.name} engaged at t={Time.time - gameStart:F2} pos={hunter.transform.position:F2} hingeDist={Vector3.Distance(Vector3.ProjectOnPlane(d0.hingePivot.position - hunter.transform.position, Vector3.up), Vector3.zero):F2} alongNormal={Vector3.Dot(rel, d0.TraversalNormal):F2} open={d0.IsOpen.Value}");
                    }
                    if (Time.frameCount != lastFrame)
                    {
                        lastFrame = Time.frameCount;
                        if (load > 0) System.Threading.Thread.Sleep(load);
                        if (Time.time - lastTrace >= .2f) { lastTrace = Time.time; trace.Add($"t={Time.time - gameStart:F2} dt={Time.deltaTime:F3} pos={hunter.transform.position:F2} yaw={hunter.transform.eulerAngles.y:F0} rec={route.Recoveries - rec0} route={route.HasRoute} recovering={route.Recovering} door={route.CrossingDoor} onMesh={NavMesh.SamplePosition(hunter.transform.position, out _, .15f, NavMesh.AllAreas)}"); }
                    }
                    yield return null;
                }
                trials++;
                Debug.Log($"[RouteDiag] trial load={load}ms preopen={preopen} yaw={(repeat == 0 ? 0 : 180)} {(route.Reached ? "reached" : "FAILED")} start={start:F2} end={hunter.transform.position:F2} real={Time.realtimeSinceStartup - realStart:F1}s game={Time.time - gameStart:F1}s frames={Time.frameCount - frame0} recoveries={route.Recoveries - rec0} doorsCrossed={route.DoorsCrossed}");
                foreach (var line in trace.Where(l => l.StartsWith("DOOR"))) Debug.Log("[RouteDiag]   " + line);
                if (!route.Reached)
                {
                    failures++;
                    Debug.Log("[RouteDiag] state " + FollowerState(route));
                    ExplainRecovery(route);
                    Vector3 p = hunter.transform.position;
                    foreach (float r in new[] { .15f, .3f, .65f, 1.5f })
                        Debug.Log($"[RouteDiag] sample r={r}: {(NavMesh.SamplePosition(p, out var hit, r, NavMesh.AllAreas) ? hit.position.ToString("F3") + " d=" + hit.distance.ToString("F3") : "none")}");
                    Debug.Log("[RouteDiag] overlaps: " + string.Join(", ", Physics.OverlapSphere(p + Vector3.up * .9f, 1.5f, ~0, QueryTriggerInteraction.Ignore).Select(c => $"{c.name}({c.GetType().Name},{c.bounds.center:F2},{c.bounds.size:F2})")));
                    foreach (var d in doors.Where(d => Vector3.Distance(d.transform.position, p) < 4)) Debug.Log($"[RouteDiag] near door {d.name} open={d.IsOpen.Value} clear={d.HasTraversalClearance} leaf={(d.blockingCollider ? d.blockingCollider.bounds.ToString() : "-")} hingeYaw={(d.hingePivot ? d.hingePivot.eulerAngles.y : 0):F0}");
                    foreach (var line in trace.Skip(System.Math.Max(0, trace.Count - 120))) Debug.Log("[RouteDiag] trace " + line);
                }
            }
            Debug.Log($"[RouteDiag] stress summary {failures}/{trials} failed");
        }
    }
}
#endif
