#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace ProjectHollywood.Editor
{
    // Source readiness only. Does not save scenes, change the active motion manifest, or bake runtime packs.
    public static class MechanicAnimationAudit
    {
        public const string Manifest="Assets/_Project/Animation/mechanic_candidates.json";
        public const string Output="Recordings/MechanicAnimationCandidates_2026-10-20";
        [Serializable] public sealed class Candidate { public string key,asset,system; }
        [Serializable] public sealed class Candidates { public Candidate[] clips; }
        [MenuItem("Tools/Project Hollywood/Audit mechanic animation candidates")]
        public static void ImportAndAudit()
        {
            Directory.CreateDirectory(Output);AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            var manifest=JsonUtility.FromJson<Candidates>(File.ReadAllText(Manifest));
            if(manifest.clips.Length!=30||manifest.clips.Select(c=>c.key).Distinct().Count()!=30)throw new InvalidOperationException("Expected 30 unique curated candidates");
            var report=new StringBuilder("key\tsystem\tduration_seconds\tframe_rate\tcurve_bindings\tanimated_bones\tasset\n");
            var bones=MotionBake.BuildMap().Select(m=>m.src).Distinct().ToArray();
            foreach(var entry in manifest.clips)
            {
                var model=AssetDatabase.LoadAssetAtPath<GameObject>(entry.asset);
                if(!model)throw new InvalidOperationException("Missing imported model: "+entry.asset);
                var names=model.GetComponentsInChildren<Transform>(true).Select(t=>t.name).ToHashSet();
                var missing=bones.Where(b=>!names.Contains(b)).ToArray();
                if(missing.Length>0)throw new InvalidOperationException(entry.key+" skeleton mismatch: "+string.Join(",",missing));
                var importer=AssetImporter.GetAtPath(entry.asset) as ModelImporter;
                if(!importer||!importer.importAnimation||importer.animationType!=ModelImporterAnimationType.Generic||importer.animationCompression!=ModelImporterAnimationCompression.Off)throw new InvalidOperationException("Unexpected bake-source importer settings: "+entry.key);
                var clips=AssetDatabase.LoadAllAssetsAtPath(entry.asset).OfType<AnimationClip>().Where(c=>!c.name.StartsWith("__preview__")).ToArray();
                if(clips.Length!=1||clips[0].length<=0||!float.IsFinite(clips[0].length))throw new InvalidOperationException("Expected one nonempty animation: "+entry.key);
                var bindings=AnimationUtility.GetCurveBindings(clips[0]);
                var animated=bindings.Select(b=>b.path.Split('/').Last()).Distinct().Count();
                if(bindings.Length<20||!bindings.Any(b=>b.path.EndsWith("/pelvis")||b.path=="pelvis"))throw new InvalidOperationException("Missing skeletal animation curves: "+entry.key);
                report.AppendLine($"{entry.key}\t{entry.system}\t{clips[0].length:F4}\t{clips[0].frameRate:F2}\t{bindings.Length}\t{animated}\t{entry.asset}");
            }
            File.WriteAllText(Output+"/import_audit.tsv",report.ToString());
            File.WriteAllLines(Output+"/browse_list.txt",manifest.clips.Select(c=>c.asset));
            File.WriteAllText(Output+"/verification.txt","PASS: 30 unique selected source FBXs imported. Each contains one nonempty skeletal AnimationClip, all source bones required by MotionBake, and Generic/uncompressed bake-source import settings. Active motion manifest, runtime motion packs and saved scene are not changed by this audit. Gameplay mechanics and target-rig baking remain for the Claude handoff.\n");
            Debug.Log("[MechanicAnimationAudit] PASS: 30 curated clips imported with compatible source skeletons.");
            if(Environment.GetCommandLineArgs().Contains("-browseList"))MotionBrowse.RunFromCommandLine();
        }
    }
}
#endif
