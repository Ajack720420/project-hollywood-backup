#if UNITY_EDITOR
using System.IO;
using System.Linq;
using System.Text;
using ProjectHollywood.Motion;
using UnityEngine;

namespace ProjectHollywood.Editor
{
    // Checks of the bake's "mirror" option (locomotion plan phase 0). Mixamo's jog strafes left and right are near mirror
    // images of each other, so the jog right mirrored should come out close to the real jog left, travel the same way, and
    // start on the same foot. Writes Recordings/Locomotion_2026-11/mirror-check.txt; changes no pack.
    //   Unity -batchmode -executeMethod ProjectHollywood.Editor.MotionBakeChecks.MirrorCheck -logFile <log> -quit
    public static class MotionBakeChecks
    {
        private static readonly string[] Body = { "pelvis", "spine_01", "spine_02", "spine_03", "head", "upperarm_l", "upperarm_r",
            "lowerarm_l", "lowerarm_r", "thigh_l", "thigh_r", "calf_l", "calf_r", "foot_l", "foot_r" };

        public static void MirrorCheck()
        {
            var report = new StringBuilder();
            try
            {
                var manifest = JsonUtility.FromJson<MotionBake.Manifest>(File.ReadAllText(MotionBake.ManifestPath));
                MotionBake.Entry Find(string key) => manifest.clips.First(c => c.key == key);
                MotionBake.Entry Twin(string key, string from)
                {
                    var twin = JsonUtility.FromJson<MotionBake.Entry>(JsonUtility.ToJson(Find(from)));
                    twin.key = key; twin.from = from; twin.mirror = true;
                    return twin;
                }
                var check = new MotionBake.Manifest { clips = new[] { Find("run_l"), Find("run_r"), Find("walk_f"), Twin("run_l_from_r", "run_r"), Twin("run_r_from_l", "run_l"), Twin("walk_f_mirrored", "walk_f") } };
                var log = new StringBuilder();
                var pack = MotionBake.BakeRig(MotionBake.Rigs.First(r => r.name == "Hunter"), check, log);
                report.Append(log);
                report.AppendLine();
                Compare(pack, "run_l", "run_l_from_r", report);
                Compare(pack, "run_r", "run_r_from_l", report);
                Compare(pack, "walk_f", "walk_f_mirrored", report);
            }
            catch (System.Exception e) { report.AppendLine("FAILED: " + e); }
            const string path = "Recordings/Locomotion_2026-11/mirror-check.txt";
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, report.ToString());
            Debug.Log("[MotionBakeChecks]\n" + report);
        }

        // Which bones Diddy's recovered idle, walk and run move, and which of those are outside the 52-bone pack (twist and
        // share bones the pack cannot carry): with the legacy player off, those would stand still. Writes diddy-bones.txt.
        public static void DiddyClipBones()
        {
            var report = new StringBuilder();
            var root = UnityEditor.PrefabUtility.LoadPrefabContents(MotionBake.NetworkPlayerPrefab);
            try
            {
                var visual = root.GetComponent<Player.NetworkPlayerCharacter>().hunterVisualRoot;
                var player = visual.GetComponentsInChildren<Player.RecoveredCharacterAnimation>(true).First(a => a.walk != null);
                var pack = MotionPack.Load("Hunter");
                foreach (var clip in new[] { player.idle, player.walk, player.run, player.axeAttack })
                {
                    if (clip == null) continue;
                    var bindings = UnityEditor.AnimationUtility.GetCurveBindings(clip).Where(c => c.type == typeof(Transform)).ToArray();
                    var moving = new System.Collections.Generic.HashSet<string>();
                    foreach (var binding in bindings)
                    {
                        var curve = UnityEditor.AnimationUtility.GetEditorCurve(clip, binding);
                        if (curve == null || curve.length < 2) continue;
                        float lo = float.MaxValue, hi = float.MinValue;
                        for (int i = 0; i < 40; i++) { float v = curve.Evaluate(clip.length * i / 39f); lo = Mathf.Min(lo, v); hi = Mathf.Max(hi, v); }
                        if (hi - lo > 1e-3f) moving.Add(binding.path.Substring(binding.path.LastIndexOf('/') + 1));
                    }
                    var outside = moving.Where(n => pack == null || System.Array.IndexOf(pack.bones, n) < 0).OrderBy(n => n).ToArray();
                    report.AppendLine($"{clip.name}: {clip.length:F2}s legacy={clip.legacy} transform curves {bindings.Length}, bones that move {moving.Count}, outside the pack {outside.Length}: {string.Join(" ", outside)}");
                }
                var renderer = visual.GetComponentsInChildren<SkinnedMeshRenderer>(true).OrderByDescending(r => r.bones.Length).FirstOrDefault();
                if (renderer != null) report.AppendLine($"skinned mesh {renderer.name}: {renderer.bones.Length} bones, twist/share among them: {renderer.bones.Count(t => t != null && (t.name.Contains("twist") || t.name.Contains("share")))}");
            }
            catch (System.Exception e) { report.AppendLine("FAILED: " + e); }
            finally { UnityEditor.PrefabUtility.UnloadPrefabContents(root); }
            File.WriteAllText("Recordings/Locomotion_2026-11/diddy-bones.txt", report.ToString());
            Debug.Log("[MotionBakeChecks] Diddy's clip bones: " + report);
        }

        // Mean and worst angle between the two clips' body bones over one cycle, both sampled at the same share of their cycle
        // (both start on the left foot's plant).
        private static void Compare(MotionPack pack, string realKey, string twinKey, StringBuilder report)
        {
            var real = pack.Get(realKey); var twin = pack.Get(twinKey);
            if (real == null || twin == null) { report.AppendLine($"{realKey} vs {twinKey}: MISSING"); return; }
            var bones = Body.Select(n => System.Array.IndexOf(pack.bones, n)).Where(i => i >= 0).ToArray();
            var a = new Quaternion[pack.bones.Length]; var b = new Quaternion[pack.bones.Length];
            float sum = 0, worst = 0; int count = 0; const int steps = 40;
            for (int s = 0; s < steps; s++)
            {
                pack.Sample(real, real.duration * s / steps, a, out _);
                pack.Sample(twin, twin.duration * s / steps, b, out _);
                foreach (int i in bones) { float angle = Quaternion.Angle(a[i], b[i]); sum += angle; worst = Mathf.Max(worst, angle); count++; }
            }
            string Contacts(float[] w) => w == null ? "none" : string.Join(" ", Enumerable.Range(0, w.Length / 2).Select(i => $"{w[2 * i]:F2}-{w[2 * i + 1]:F2}"));
            report.AppendLine($"{realKey} vs {twinKey}: body bones differ by {sum / Mathf.Max(1, count):F1} deg on average, {worst:F1} deg at worst; " +
                              $"speed {real.nominalSpeed:F2} vs {twin.nominalSpeed:F2} m/s; cycle {real.duration:F2} vs {twin.duration:F2} s");
            report.AppendLine($"  {realKey} left {Contacts(real.leftContacts)} right {Contacts(real.rightContacts)}");
            report.AppendLine($"  {twinKey} left {Contacts(twin.leftContacts)} right {Contacts(twin.rightContacts)}");
        }
    }
}
#endif
