#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace ProjectHollywood.Editor
{
    // The 360 Deal clips (downed, crawl, signing at the table, kneeling to free someone): bake, measure how they meet
    // each other, and draw them on the real rigs.
    //   Unity -batchmode -executeMethod ProjectHollywood.Editor.DealMotionReview.BakeAndReview -quit [-reviewKeys a,b]
    // Writes Recordings/Deal_2026-10-22/motion/{pack_review.txt, target sheets}.
    public static class DealMotionReview
    {
        public const string Output = "Recordings/Deal_2026-10-22/motion";
        public static readonly string[] Keys = { "deal_crawl", "deal_sign", "deal_kneel" };

        public static void BakeAndReview()
        {
            Directory.CreateDirectory(Output);
            MotionBake.BakeAll(null);
            // The four CC4 guests have packs of their own (CC4Survivors): bake those too, or they never see the new clips.
            CC4Survivors.Bake();
            if (File.Exists("Temp/motion_bake_report.txt")) File.Copy("Temp/motion_bake_report.txt", Output + "/bake_report.txt", true);
            var report = new StringBuilder();
            foreach (var rig in MotionBake.Rigs)
            {
                var pack = Motion.MotionPack.FromBytes(File.ReadAllBytes(MotionBake.OutputFolder + "/" + rig.name + "Pack.bytes"));
                report.AppendLine($"[{rig.name}] {pack.clips.Count} clips");
                foreach (var key in Keys)
                {
                    var c = pack.Get(key);
                    report.AppendLine(c == null ? $"  MISSING {key}" :
                        $"  {key,-14} {c.duration:F2}s frames={c.frames} loop={c.loop} speed={c.nominalSpeed:F2} pelvisY {c.pelvis[0].y:F2}->{c.pelvis[c.frames - 1].y:F2} min={c.pelvis.Min(p => p.y):F2} max={c.pelvis.Max(p => p.y):F2}");
                }
                void Pair(string a, float at, string b, float bt)
                {
                    var ca = pack.Get(a); var cb = pack.Get(b); if (ca == null || cb == null) return;
                    var ra = new Quaternion[pack.bones.Length]; var rb = new Quaternion[pack.bones.Length];
                    pack.Sample(ca, at < 0 ? ca.duration : at, ra, out var pa); pack.Sample(cb, bt < 0 ? cb.duration : bt, rb, out var pb);
                    float sum = 0, worst = 0; string worstBone = ""; int n = 0;
                    for (int i = 0; i < ra.Length; i++)
                    {
                        string bone = pack.bones[i];
                        if (bone.Contains("thumb") || bone.Contains("index") || bone.Contains("middle") || bone.Contains("ring") || bone.Contains("pinky")) continue;
                        float d = Quaternion.Angle(ra[i], rb[i]); sum += d; n++;
                        if (d > worst) { worst = d; worstBone = bone; }
                    }
                    report.AppendLine($"  pair {a}@{(at < 0 ? "end" : at.ToString("F2"))} -> {b}@{(bt < 0 ? "end" : bt.ToString("F2"))}: mean {sum / Mathf.Max(1, n):F1}deg worst {worst:F0}deg ({worstBone}) pelvis {pa.y:F2}->{pb.y:F2}");
                }
                // Going down: the forward death fall into the prone crawl; getting back up out of it.
                Pair("death_fwd", -1, "deal_crawl", 0); Pair("death_fwd", 1.0f, "deal_crawl", 0); Pair("deal_crawl", 0, "oil_get_up", 0);
                Pair("deal_crawl", -1, "deal_crawl", 0); Pair("oil_slip", -1, "deal_crawl", 0);
                Pair("seat_idle", 0, "deal_sign", 0); Pair("deal_sign", -1, "deal_sign", 0); Pair("deal_kneel", -1, "deal_kneel", 0);
            }
            File.WriteAllText(Output + "/pack_review.txt", report.ToString());
            Debug.Log("[DealMotionReview]\n" + report);

            string only = null; var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++) if (args[i] == "-reviewKeys") only = args[i + 1];
            foreach (var key in only != null ? only.Split(',') : Keys)
            {
                try { MotionPreview.Sheet("Survivor", key, 6, Output, key == "deal_sign" || key == "deal_kneel" ? 1.15f : 1.35f); }
                catch (Exception e) { Debug.LogError("[DealMotionReview] " + key + ": " + e.Message); }
            }
        }
    }
}
#endif
