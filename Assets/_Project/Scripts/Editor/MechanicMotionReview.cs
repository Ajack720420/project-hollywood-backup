#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace ProjectHollywood.Editor
{
    // Measures the mechanic source clips (UE5 "Quinn" skeleton) so trims, root/height policy, contact moments and
    // fall/get-up pairing are chosen from numbers rather than guesses. Everything is in the source T-pose's canonical
    // body frame (x = character right, y = up, z = forward), in metres, with the floor at the T-pose foot height.
    //   Unity -batchmode -executeMethod ProjectHollywood.Editor.MechanicMotionReview.Analyse -quit
    // Writes Recordings/MechanicAnimationBake_2026-10-20/analysis/<key>.tsv and analysis/summary.txt.
    public static class MechanicMotionReview
    {
        public const string Output = "Recordings/MechanicAnimationBake_2026-10-20";
        public static readonly string[] Keys =
        {
            "oil_slip", "oil_balance_fall", "oil_stumble_back", "oil_get_up",
            "emote_silly_dance", "emote_chicken", "emote_point", "emote_clap", "emote_shrug", "emote_taunt", "emote_cheer", "emote_victory",
            "seat_enter", "seat_idle", "seat_exit", "seat_drink",
            "store_carry", "store_push_enter", "store_push_loop", "store_push_exit", "store_search_high", "store_search_pockets",
            "dodge_forward", "dodge_left", "dodge_right",
            "react_fear", "react_disappointed", "ambient_talk", "ambient_seated_talk", "ambient_phone",
            // Reused existing sources, measured for the drink and slide pairings.
            "interact_heal", "interact_pickup", "oil_slide",
        };

        private const float Rate = 20f;

        private sealed class Sample
        {
            public float t, pelvisY, headY, handLY, handRY, footLY, footRY, handGap, tilt, chestUp;
            public Vector3 pelvis, handL, handR;
            public Dictionary<string, Quaternion> bodyLocal;
        }

        [MenuItem("Tools/Project Hollywood/Measure mechanic animation sources")]
        public static void Analyse()
        {
            Directory.CreateDirectory(Output + "/analysis");
            var tpose = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(MotionImportSettings.SourceFolder + "tpose.fbx"));
            var summary = new StringBuilder();
            var ci = CultureInfo.InvariantCulture;
            try
            {
                var idx = tpose.GetComponentsInChildren<Transform>(true).GroupBy(t => t.name).ToDictionary(g => g.Key, g => g.First());
                Quaternion fsInv = Quaternion.Inverse(MotionBake.Frame(idx));
                float floor = Mathf.Min((fsInv * idx["foot_l"].position).y, (fsInv * idx["foot_r"].position).y) - .08f;
                float restPelvis = (fsInv * idx["pelvis"].position).y - floor;
                summary.AppendLine($"T-pose pelvis height above floor {restPelvis:F3} m (floor = foot joint - 0.08 m). Columns are canonical metres; 'travel' is pelvis xz from the first frame.");
                var samples = new Dictionary<string, List<Sample>>();
                foreach (var key in Keys)
                {
                    string path = MotionImportSettings.SourceFolder + key + ".fbx";
                    var clip = AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().FirstOrDefault(c => !c.name.StartsWith("__preview__"));
                    if (clip == null) { summary.AppendLine(key + ": MISSING " + path); continue; }
                    var list = new List<Sample>();
                    int n = Mathf.Max(2, Mathf.FloorToInt(clip.length * Rate) + 1);
                    for (int i = 0; i < n; i++)
                    {
                        float t = Mathf.Min(clip.length, i / Rate);
                        clip.SampleAnimation(tpose, t);
                        Vector3 P(string bone) => fsInv * idx[bone].position;
                        Vector3 pelvis = P("pelvis"), neck = P("neck_01"), right = P("thigh_r") - P("thigh_l");
                        Vector3 up = (neck - pelvis).normalized;
                        Vector3 chest = Vector3.Cross(right.normalized, up).normalized;
                        Quaternion pelvisRot = fsInv * idx["pelvis"].rotation;
                        var local = new Dictionary<string, Quaternion>();
                        foreach (var bone in new[] { "spine_03", "neck_01", "head", "upperarm_l", "upperarm_r", "lowerarm_l", "lowerarm_r", "thigh_l", "thigh_r", "calf_l", "calf_r" })
                            local[bone] = Quaternion.Inverse(pelvisRot) * (fsInv * idx[bone].rotation);
                        list.Add(new Sample
                        {
                            t = t, pelvis = pelvis, pelvisY = pelvis.y - floor, headY = P("head").y - floor,
                            handL = P("hand_l"), handR = P("hand_r"), handLY = P("hand_l").y - floor, handRY = P("hand_r").y - floor,
                            footLY = P("foot_l").y - floor, footRY = P("foot_r").y - floor, handGap = (P("hand_l") - P("hand_r")).magnitude,
                            tilt = Vector3.Angle(Vector3.up, up), chestUp = chest.y, bodyLocal = local,
                        });
                    }
                    samples[key] = list;
                    var tsv = new StringBuilder("t\tpelvisY\theadY\ttravelX\ttravelZ\ttilt\tchestUp\thandLY\thandRY\thandGap\tfootLY\tfootRY\tposeStep\n");
                    for (int i = 0; i < list.Count; i++)
                    {
                        var s = list[i]; float step = i == 0 ? 0 : PoseDistance(list[i - 1], s);
                        tsv.AppendLine(string.Join("\t", new[] { s.t, s.pelvisY, s.headY, s.pelvis.x - list[0].pelvis.x, s.pelvis.z - list[0].pelvis.z, s.tilt, s.chestUp, s.handLY, s.handRY, s.handGap, s.footLY, s.footRY, step }
                            .Select(v => v.ToString("F3", ci))));
                    }
                    File.WriteAllText(Output + "/analysis/" + key + ".tsv", tsv.ToString());
                    var first = list[0]; var last = list[list.Count - 1];
                    var low = list.OrderBy(s => s.pelvisY).First();
                    float maxTravel = list.Max(s => new Vector2(s.pelvis.x - first.pelvis.x, s.pelvis.z - first.pelvis.z).magnitude);
                    summary.AppendLine($"{key,-22} len={clip.length:F2}s pelvis start={first.pelvisY:F2} end={last.pelvisY:F2} min={low.pelvisY:F2}@{low.t:F2}s " +
                        $"travel end=({last.pelvis.x - first.pelvis.x:F2},{last.pelvis.z - first.pelvis.z:F2}) max={maxTravel:F2} tilt start={first.tilt:F0} end={last.tilt:F0} " +
                        $"chestUp end={last.chestUp:F2} feet min={list.Min(s => Mathf.Min(s.footLY, s.footRY)):F2} seam(end->start)={PoseDistance(last, first):F0}deg");
                }

                // Pairings the mechanics depend on.
                void Compare(string a, float at, string b, float bt)
                {
                    if (!samples.ContainsKey(a) || !samples.ContainsKey(b)) return;
                    var sa = At(samples[a], at); var sb = At(samples[b], bt);
                    summary.AppendLine($"pose {a}@{sa.t:F2}s vs {b}@{sb.t:F2}s: limbs {PoseDistance(sa, sb):F0}deg, pelvisY {sa.pelvisY:F2}/{sb.pelvisY:F2}, tilt {sa.tilt:F0}/{sb.tilt:F0}, chestUp {sa.chestUp:F2}/{sb.chestUp:F2}");
                }
                summary.AppendLine();
                foreach (var fall in new[] { "oil_slip", "oil_balance_fall", "oil_stumble_back", "oil_slide" })
                    if (samples.ContainsKey(fall)) Compare(fall, samples[fall].Last().t, "oil_get_up", 0);
                Compare("seat_enter", samples.ContainsKey("seat_enter") ? samples["seat_enter"].Last().t : 0, "seat_idle", 0);
                Compare("seat_idle", 0, "seat_exit", 0);
                Compare("seat_idle", 0, "seat_drink", 0);
                Compare("seat_idle", 0, "ambient_seated_talk", 0);
                Compare("store_push_enter", samples.ContainsKey("store_push_enter") ? samples["store_push_enter"].Last().t : 0, "store_push_loop", 0);
                Compare("store_push_loop", 0, "store_push_exit", 0);

                // Seated windows: where the pelvis sits low and stays (for trimming lead-ins/outs).
                summary.AppendLine();
                foreach (var key in samples.Keys)
                {
                    var list = samples[key];
                    var windows = new List<string>(); int start = -1;
                    for (int i = 0; i <= list.Count; i++)
                    {
                        bool seated = i < list.Count && list[i].pelvisY < restPelvis * .72f;
                        if (seated && start < 0) start = i;
                        if (!seated && start >= 0) { windows.Add($"{list[start].t:F2}-{list[i - 1].t:F2}s"); start = -1; }
                    }
                    if (windows.Count > 0) summary.AppendLine($"{key,-22} low-pelvis windows (<72% stand height): {string.Join(", ", windows)}");
                }
            }
            catch (Exception e) { summary.AppendLine("FAILED: " + e); }
            finally { UnityEngine.Object.DestroyImmediate(tpose); }
            File.WriteAllText(Output + "/analysis/summary.txt", summary.ToString());
            Debug.Log("[MechanicMotionReview]\n" + summary);
        }

        // Bakes both packs, keeps the bake log, checks the transitions the mechanics chain on each target rig, and renders
        // target-rig contact sheets (real mesh, retargeted skeleton red over the scaled source in blue) for every new key.
        //   Unity -batchmode -executeMethod ProjectHollywood.Editor.MechanicMotionReview.BakeAndReview -quit [-reviewKeys a,b]
        public static readonly string[] BakedKeys = Keys.Where(k => k != "oil_balance_fall" && !k.StartsWith("interact_") && k != "oil_slide").ToArray();

        public static void BakeAndReview()
        {
            Directory.CreateDirectory(Output + "/target_sheets");
            MotionBake.BakeAll(null);
            if (File.Exists("Temp/motion_bake_report.txt")) File.Copy("Temp/motion_bake_report.txt", Output + "/bake_report.txt", true);
            var report = new StringBuilder();
            foreach (var rig in MotionBake.Rigs)
            {
                var pack = Motion.MotionPack.FromBytes(File.ReadAllBytes(MotionBake.OutputFolder + "/" + rig.name + "Pack.bytes"));
                report.AppendLine($"[{rig.name}] {pack.clips.Count} clips");
                foreach (var key in BakedKeys)
                {
                    var c = pack.Get(key);
                    report.AppendLine(c == null ? $"  MISSING {key}" : $"  {key,-22} {c.duration:F2}s frames={c.frames} loop={c.loop} pelvisY {c.pelvis[0].y:F2}->{c.pelvis[c.frames - 1].y:F2} min={c.pelvis.Min(p => p.y):F2}");
                }
                void Pair(string a, float at, string b, float bt)
                {
                    var ca = pack.Get(a); var cb = pack.Get(b); if (ca == null || cb == null) return;
                    var ra = new Quaternion[pack.bones.Length]; var rb = new Quaternion[pack.bones.Length];
                    pack.Sample(ca, at < 0 ? ca.duration : at, ra, out var pa); pack.Sample(cb, bt < 0 ? cb.duration : bt, rb, out var pb);
                    float sum = 0, worst = 0; string worstBone = ""; int n = 0;
                    for (int i = 0; i < ra.Length; i++)
                    {
                        if (pack.bones[i].Contains("thumb") || pack.bones[i].Contains("index") || pack.bones[i].Contains("middle") || pack.bones[i].Contains("ring") || pack.bones[i].Contains("pinky")) continue;
                        float d = Quaternion.Angle(ra[i], rb[i]); sum += d; n++;
                        if (d > worst) { worst = d; worstBone = pack.bones[i]; }
                    }
                    report.AppendLine($"  pair {a}@{(at < 0 ? "end" : at.ToString("F2"))} -> {b}@{(bt < 0 ? "end" : bt.ToString("F2"))}: mean {sum / Mathf.Max(1, n):F1}deg worst {worst:F0}deg ({worstBone}) pelvis {pa.y:F2}->{pb.y:F2}");
                }
                Pair("oil_slip", -1, "oil_get_up", 0); Pair("oil_stumble_back", -1, "oil_get_up", 0); Pair("oil_get_up", -1, "idle", 0);
                Pair("seat_enter", -1, "seat_idle", 0); Pair("seat_idle", 0, "seat_exit", 0); Pair("seat_idle", 0, "seat_drink", 0); Pair("seat_drink", -1, "seat_idle", 0);
                Pair("dodge_forward", -1, "idle", 0); Pair("dodge_left", -1, "idle", 0); Pair("dodge_right", -1, "idle", 0);
                Pair("store_push_enter", -1, "store_push_loop", 0); Pair("store_push_loop", 0, "store_push_exit", 0);
                Pair("emote_clap", -1, "emote_clap", 0); Pair("emote_silly_dance", -1, "emote_silly_dance", 0); Pair("emote_chicken", -1, "emote_chicken", 0);
                Pair("store_carry", -1, "store_carry", 0); Pair("ambient_phone", -1, "ambient_phone", 0); Pair("ambient_seated_talk", -1, "ambient_seated_talk", 0);
            }
            File.WriteAllText(Output + "/pack_review.txt", report.ToString());
            Debug.Log("[MechanicMotionReview]\n" + report);

            string only = null; var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++) if (args[i] == "-reviewKeys") only = args[i + 1];
            var keys = only != null ? only.Split(',') : BakedKeys;
            foreach (var rig in MotionBake.Rigs)
                foreach (var key in keys)
                {
                    try { MotionPreview.Sheet(rig.name, key, 6, Output + "/target_sheets", key.StartsWith("dodge_forward") || key.StartsWith("oil_") ? 1.35f : 1.15f); }
                    catch (Exception e) { Debug.LogError("[MechanicMotionReview] " + rig.name + "/" + key + ": " + e.Message); }
                }
        }

        private static Sample At(List<Sample> list, float t) => list.OrderBy(s => Mathf.Abs(s.t - t)).First();

        // Mean angular difference of the main limbs, measured relative to the pelvis so facing/yaw does not count.
        private static float PoseDistance(Sample a, Sample b)
        {
            float sum = 0; int n = 0;
            foreach (var kv in a.bodyLocal) { sum += Quaternion.Angle(kv.Value, b.bodyLocal[kv.Key]); n++; }
            return n > 0 ? sum / n : 0;
        }
    }
}
#endif
