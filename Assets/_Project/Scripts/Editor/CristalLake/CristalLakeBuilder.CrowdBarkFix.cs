#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Interaction;
using ProjectHollywood.Motion;
using ProjectHollywood.Networking;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor.CristalLake
{
    public static partial class CristalLakeBuilder
    {
        const string CrowdBarkReview = "Recordings/CrowdBark_2026-11-09";

        [MenuItem("ProjectHollywood/Cristal Lake/Fix existing crowd grounding and pine bark")]
        public static void FixCrowdAndBark()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            ResetState(); Directory.CreateDirectory(CrowdBarkReview);
            var match = Object.FindFirstObjectByType<MatchStateNetwork>();
            guestSpawns.AddRange(match.survivorSpawnPoints.Select(t => t.position));
            hunterSpawns.AddRange(match.hunterSpawnPoints.Select(t => (t.position, t.eulerAngles.y)));
            foreach (var door in Object.FindObjectsByType<DoorInteractable>(FindObjectsSortMode.None))
            {
                var collider = door.GetComponentInChildren<BoxCollider>();
                if (collider) reservedDoors.Add(collider.bounds.center);
            }
            var crowd = Object.FindObjectsByType<AmbientNpc>(FindObjectsSortMode.None).OrderBy(n => n.name).ToArray();
            var before = crowd.ToDictionary(n => n.name, n => n.transform.position);
            TestCrowdPlacement();
            Crowd(repairExisting: true);
            NaturalPineBark();
            var report = new List<string>();
            foreach (var npc in crowd)
            {
                var p = npc.transform.position;
                if (!CrowdFloor(p - Vector3.up * .01f, out var floor) || Vector3.Distance(p, floor) > .03f ||
                    !GameplayPhysics.CanOccupy(p, 1.8f, .45f, null)) throw new InvalidOperationException("Unsupported/obstructed NPC " + npc.name);
                report.Add($"{npc.name}: {before[npc.name]:F3} -> {p:F3}; PASS floor support + body clearance");
            }
            report.Add("PASS regression: bench top rejected; standing position beside bench found; missing floor rejected; narrow support rejected");
            report.AddRange(AuditStandingClips(crowd));
            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
            File.WriteAllLines(CrowdBarkReview + "/grounding-validation.txt", report);
            Debug.Log("[CrowdBark] " + string.Join("; ", report));
        }

        static void TestCrowdPlacement()
        {
            var root = new GameObject("Temporary grounding regression fixture");
            BoxCollider Box(Vector3 centre, Vector3 size)
            {
                var g = new GameObject("Grounding test surface"); g.transform.SetParent(root.transform);
                g.transform.position = centre; var box = g.AddComponent<BoxCollider>(); box.size = size; return box;
            }
            try
            {
                var want = new Vector3(1000, 20, 1000);
                var ground = Box(want + Vector3.down * .1f, new Vector3(12, .2f, 12));
                var bench = Box(want + Vector3.up * .3f, new Vector3(1.7f, .6f, .45f));
                var spot = CrowdSpot(want);
                if (!spot.HasValue || Mathf.Abs(spot.Value.y - 20.01f) > .02f || Vector2.Distance(
                    new Vector2(want.x, want.z), new Vector2(spot.Value.x, spot.Value.z)) < .6f)
                    throw new InvalidOperationException("Crowd placement accepted a bench top or failed to find adjacent floor");
                if (CrowdSpot(want + Vector3.up * 3).HasValue) throw new InvalidOperationException("Crowd placement accepted missing floor");
                bench.enabled = false; ground.size = new Vector3(.2f, .2f, .2f); Physics.SyncTransforms();
                if (CrowdFloor(want, out _)) throw new InvalidOperationException("Crowd placement accepted a narrow pedestal");
            }
            finally { Object.DestroyImmediate(root); Physics.SyncTransforms(); }
        }

        static IEnumerable<string> AuditStandingClips(IEnumerable<AmbientNpc> crowd)
        {
            var lines = new List<string>();
            foreach (var npc in crowd)
            {
                var visual = Object.Instantiate(npc.visualPrefab, npc.transform, false);
                try
                {
                    var pack = MotionPack.Load(npc.motionPack);
                    var binding = MotionRigBinding.Bind(visual, pack);
                    if (binding == null) throw new InvalidOperationException("Unbound crowd motion " + npc.name);
                    var feet = visual.GetComponentsInChildren<Transform>(true).Where(t => t.name == "foot_l" || t.name == "foot_r").ToArray();
                    if (feet.Length != 2) throw new InvalidOperationException("Missing crowd foot bones " + npc.name);
                    float rest = feet.Min(t => t.position.y), drift = 0;
                    foreach (string key in new[] { "idle", "ambient_talk", "ambient_phone" })
                    {
                        var clip = pack.Get(key);
                        if (clip == null) throw new InvalidOperationException("Missing standing clip " + npc.name + "/" + key);
                        for (int frame = 0; frame < 12; frame++)
                        {
                            binding.ApplyClip(clip, clip.duration * frame / 12f);
                            drift = Mathf.Max(drift, Mathf.Abs(feet.Min(t => t.position.y) - rest));
                        }
                    }
                    if (drift > .12f) throw new InvalidOperationException($"Standing clip lifts both feet on {npc.name}: {drift:F3}m");
                    lines.Add($"{npc.name}: PASS 36 standing-pose samples; max ankle support drift {drift:F3}m");
                }
                finally { Object.DestroyImmediate(visual); }
            }
            return lines;
        }

        public static void ReviewCrowdAndBark()
        {
            int failures = CristalLakeValidation.Run();
            File.Copy(Output + "/validation.txt", CrowdBarkReview + "/scene-validation.txt", true);
            if (failures > 0) throw new InvalidOperationException("Scene validation failures: " + failures);
            Environment.SetEnvironmentVariable("CL_SHOT_NPCS", "1");
            CristalLakeValidation.Capture();
        }
    }
}
#endif
