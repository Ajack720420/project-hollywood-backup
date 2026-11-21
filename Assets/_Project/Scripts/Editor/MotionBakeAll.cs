#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using ProjectHollywood.Motion;
using ProjectHollywood.UI;
using UnityEditor;
using UnityEngine;

namespace ProjectHollywood.Editor
{
    // Re-bakes every shipped motion pack from the current manifest in one call (18 Nov 2026), so a change to the bake (the loop
    // fix) reaches all of them. Until now each builder baked its own packs and nothing baked them all. Every pack in
    // Resources/Motion is matched to the rig model it was baked from by its name; a pack with no rig found is left as it is and
    // listed in the report. A rig that fails to load or bake does not stop the others.
    //   Unity -batchmode -executeMethod ProjectHollywood.Editor.MotionBakeAll.Run -logFile <log> -quit
    // Report: Recordings/Locomotion_2026-11/bake-all (Unity wipes Temp on exit) and the Unity log. Set MOTION_BAKE_ONLY=a,b to bake only packs whose name contains a or b.
    public static class MotionBakeAll
    {
        public static string ModelFor(string pack)
        {
            var fixedRig = MotionBake.Rigs.FirstOrDefault(r => r.name == pack);
            if (fixedRig != null) return fixedRig.modelPath;
            const string playable = "CC4Playable";
            if (pack.StartsWith(playable, StringComparison.Ordinal))
            {
                string tail = pack.Substring(playable.Length);
                string folder = PlayableCastBuilder.Root + "/Rigs";
                if (!Directory.Exists(folder)) return null;
                foreach (string file in Directory.GetFiles(folder, "*.prefab"))
                    if (Path.GetFileNameWithoutExtension(file).Replace("_", "") == tail) return file.Replace('\\', '/');
                return null;
            }
            if (!pack.StartsWith("CC4", StringComparison.Ordinal)) return null;
            string survivor = CC4Survivors.RigPath(pack.Substring(3));
            if (File.Exists(survivor)) return survivor;
            if (!Directory.Exists(NpcCastIntegration.PrefabFolder)) return null;
            foreach (string file in Directory.GetFiles(NpcCastIntegration.PrefabFolder, "*.prefab"))
                if (NpcCastIntegration.PackName(Path.GetFileNameWithoutExtension(file)) == pack) return file.Replace('\\', '/');
            return null;
        }

        public static void Run()
        {
            var report = new StringBuilder();
            var log = new StringBuilder();
            string only = Environment.GetEnvironmentVariable("MOTION_BAKE_ONLY");
            var wanted = string.IsNullOrEmpty(only) ? null : only.Split(',', StringSplitOptions.RemoveEmptyEntries);
            int baked = 0, failed = 0;
            try
            {
                AssetDatabase.Refresh();
                var manifest = JsonUtility.FromJson<MotionBake.Manifest>(File.ReadAllText(MotionBake.ManifestPath));
                foreach (string file in Directory.GetFiles(MotionBake.OutputFolder, "*Pack.bytes").OrderBy(f => f, StringComparer.Ordinal))
                {
                    string pack = Path.GetFileNameWithoutExtension(file); pack = pack.Substring(0, pack.Length - "Pack".Length);
                    if (wanted != null && !wanted.Any(w => pack.Contains(w))) continue;
                    if (pack == MainMenuStage.DancePack) { report.AppendLine($"{pack}: left as it is (baked by MainMenuStageBuilder.BakeDances)"); continue; }
                    string model = ModelFor(pack);
                    if (model == null) { report.AppendLine($"{pack}: NO RIG FOUND, left as it is"); failed++; continue; }
                    try
                    {
                        var before = MotionPack.FromBytes(File.ReadAllBytes(file));
                        var rigLog = new StringBuilder();
                        var made = MotionBake.BakeRig(new MotionBake.RigSpec { name = pack, modelPath = model }, manifest, rigLog);
                        if (made.rig != before.rig || !made.bones.SequenceEqual(before.bones)) throw new InvalidOperationException("bone layout differs from the shipped pack");
                        File.WriteAllBytes(file, made.ToBytes());
                        log.Append(rigLog);
                        var missing = before.clips.Keys.Where(k => !made.clips.ContainsKey(k)).ToArray();
                        var added = made.clips.Keys.Where(k => !before.clips.ContainsKey(k)).ToArray();
                        report.AppendLine($"{pack}: baked from {model}: {made.clips.Count} clips (was {before.clips.Count}), {new FileInfo(file).Length / 1024} KB" +
                                          (missing.Length > 0 ? ", LOST " + string.Join(" ", missing) : "") + (added.Length > 0 ? ", new " + string.Join(" ", added) : ""));
                        baked++;
                    }
                    catch (Exception e) { report.AppendLine($"{pack}: FAILED ({model}): {e.Message}"); failed++; }
                }
                AssetDatabase.Refresh();
                MotionPack.ClearCache();
            }
            catch (Exception e) { report.AppendLine("FAILED: " + e); }
            report.AppendLine($"{baked} packs baked, {failed} left as they were");
            const string folder = "Recordings/Locomotion_2026-11/bake-all";
            Directory.CreateDirectory(folder);
            File.WriteAllText(folder + "/report.txt", report.ToString());
            File.WriteAllText(folder + "/clips.txt", log.ToString());
            Debug.Log("[MotionBakeAll]\n" + report);
        }
    }
}
#endif
