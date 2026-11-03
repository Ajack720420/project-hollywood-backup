#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using ProjectHollywood.Motion;
using UnityEditor;
using UnityEngine;

namespace ProjectHollywood.Editor
{
    // Bakes the Mixamo (UE5 "Quinn" skeleton) clips in Assets/_Project/Animation/Source onto the two
    // game rigs and writes one compact pack per rig. Run from Tools > Project Hollywood > Bake Motion Packs.
    //
    // Retargeting is done on world-space bone orientations in a canonical body frame:
    //   1. The target's rest pose is swung, bone by bone, until every limb points the way it does in the
    //      source T-pose (this removes the A-pose / T-pose mismatch without disturbing bone roll).
    //   2. For each animation frame the source bone's rotation relative to its T-pose is applied to that
    //      T-posed target bone, and converted back to a parent-relative local rotation.
    //   3. Pelvis translation is scaled by the rigs' pelvis-height ratio, with root travel removed
    //      according to the clip's rootMode (the game moves the capsule, never the animation).
    public static class MotionBake
    {
        public const string ManifestPath = "Assets/_Project/Animation/motion_manifest.json";
        public const string OutputFolder = "Assets/_Project/Resources/Motion";
        private const float BakeFps = 30f;

        [Serializable] public sealed class Entry
        {
            public string key, source, category;
            public bool loop;
            public string rootMode = "loop";   // loop | inplace | keep
            public string yMode = "keep";      // keep | flat | rel | ground
            public float trimStart, trimEnd;   // seconds in the source clip; trimEnd <= 0 means "to the end"
            public float contact;              // optional override (seconds in the trimmed clip), 0 = auto-detect
            public bool faceForward;           // turn the whole clip so its mean hip facing is +Z (actors that turn round to sit, etc.)
            public bool reverse;               // use the same natural gait backwards, including its root travel
            public bool holdPose;              // hold one balanced pose while the independently sampled arms breathe
            public float poseTime;             // seconds into the source clip for that pose
            public string upperBodySource;      // optional arm pose, sampled at the same normalized phase
        }
        [Serializable] public sealed class Manifest { public Entry[] clips; }

        public sealed class RigSpec
        {
            public string name, modelPath;
        }
        public static readonly RigSpec[] Rigs =
        {
            new RigSpec { name = "Hunter", modelPath = "Assets/_Project/Recovered/Models/OriginalHunter.phmesh" },
            new RigSpec { name = "Survivor", modelPath = "Assets/_Project/Recovered/Models/OriginalSurvivor.phmesh" },
        };

        // target bone, source bone, target child used for the bone's swing direction (null = inherit the parent's swing)
        public static List<(string tgt, string src, string child)> BuildMap()
        {
            var m = new List<(string, string, string)>
            {
                // Torso, neck and head stand upright in the source T-pose and in both rigs' rest pose, so they take no
                // swing (child = null). Rig-specific offsets of those bones' children would otherwise tilt the hips.
                ("pelvis", "pelvis", null), ("spine_01", "spine_01", null), ("spine_02", "spine_03", null),
                ("spine_03", "spine_05", null), ("neck_01", "neck_01", null), ("head", "head", null),
            };
            foreach (string s in new[] { "l", "r" })
            {
                m.Add(("clavicle_" + s, "clavicle_" + s, "upperarm_" + s)); m.Add(("upperarm_" + s, "upperarm_" + s, "lowerarm_" + s));
                m.Add(("lowerarm_" + s, "lowerarm_" + s, "hand_" + s)); m.Add(("hand_" + s, "hand_" + s, "middle_01_" + s));
                foreach (string f in new[] { "thumb", "index", "middle", "ring", "pinky" })
                {
                    m.Add((f + "_01_" + s, f + "_01_" + s, f + "_02_" + s)); m.Add((f + "_02_" + s, f + "_02_" + s, f + "_03_" + s));
                    m.Add((f + "_03_" + s, f + "_03_" + s, null));
                }
                m.Add(("thigh_" + s, "thigh_" + s, "calf_" + s)); m.Add(("calf_" + s, "calf_" + s, "foot_" + s));
                m.Add(("foot_" + s, "foot_" + s, null)); m.Add(("ball_" + s, "ball_" + s, null));
            }
            return m;
        }

        private static Dictionary<string, Transform> Index(GameObject root)
        {
            var d = new Dictionary<string, Transform>();
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (!d.ContainsKey(t.name)) d[t.name] = t;
            return d;
        }

        public static Quaternion Frame(Dictionary<string, Transform> b)
        {
            Vector3 right = (b["thigh_r"].position - b["thigh_l"].position).normalized;
            Vector3 up = b["head"].position - b["pelvis"].position;
            up = (up - Vector3.Project(up, right)).normalized;
            return Quaternion.LookRotation(Vector3.Cross(right, up), up);
        }

        private sealed class Bone
        {
            public string name, srcName;
            public Transform tgt, src, tgtParent;
            public Quaternion swing = Quaternion.identity, tRef, sRefInv;
            public int index;
        }

        [MenuItem("Tools/Project Hollywood/Bake Motion Packs")]
        public static void Bake() => BakeAll(null);

        public static void BakeAll(string onlyRig)
        {
            var log = new StringBuilder();
            try
            {
                AssetDatabase.Refresh();
                var manifest = JsonUtility.FromJson<Manifest>(File.ReadAllText(ManifestPath));
                Directory.CreateDirectory(OutputFolder);
                foreach (var rig in Rigs)
                {
                    if (onlyRig != null && rig.name != onlyRig) continue;
                    var pack = BakeRig(rig, manifest, log);
                    string path = OutputFolder + "/" + rig.name + "Pack.bytes";
                    File.WriteAllBytes(path, pack.ToBytes());
                    log.AppendLine($"[MotionBake] wrote {path}: {pack.clips.Count} clips, {pack.bones.Length} bones, {new FileInfo(path).Length / 1024} KB");
                }
                AssetDatabase.Refresh();
                MotionPack.ClearCache();
            }
            catch (Exception e) { log.AppendLine("[MotionBake] FAILED: " + e); }
            Debug.Log(log.ToString());
            File.WriteAllText("Temp/motion_bake_report.txt", log.ToString());
        }

        /// <summary>Bakes only the given rigs (e.g. the CC4 survivors), leaving every other pack as it is.</summary>
        public static void BakeRigs(IEnumerable<RigSpec> rigs)
        {
            var log = new StringBuilder();
            try
            {
                AssetDatabase.Refresh();
                var manifest = JsonUtility.FromJson<Manifest>(File.ReadAllText(ManifestPath));
                Directory.CreateDirectory(OutputFolder);
                foreach (var rig in rigs)
                {
                    var pack = BakeRig(rig, manifest, log);
                    string path = OutputFolder + "/" + rig.name + "Pack.bytes";
                    File.WriteAllBytes(path, pack.ToBytes());
                    log.AppendLine($"[MotionBake] wrote {path}: {pack.clips.Count} clips, {pack.bones.Length} bones, {new FileInfo(path).Length / 1024} KB");
                }
                AssetDatabase.Refresh();
                MotionPack.ClearCache();
            }
            catch (Exception e) { log.AppendLine("[MotionBake] FAILED: " + e); }
            Debug.Log(log.ToString());
            File.WriteAllText("Temp/motion_bake_report_rigs.txt", log.ToString());
        }

        /// <summary>Replace only selected clips in existing packs, preserving every other animation.</summary>
        public static void BakeSelectedRigs(IEnumerable<RigSpec> rigs, IEnumerable<string> keys, string reportPath)
        {
            var log = new StringBuilder();
            var requested = new HashSet<string>(keys);
            if (requested.Count == 0) throw new ArgumentException("No clips selected.");
            AssetDatabase.Refresh();
            var all = JsonUtility.FromJson<Manifest>(File.ReadAllText(ManifestPath));
            var wanted = new HashSet<string>(requested);
            // Arms may come from an existing walk/idle clip; bake that dependency too without replacing it in the pack.
            bool added;
            do
            {
                added = false;
                foreach (var entry in all.clips)
                    if (wanted.Contains(entry.key) && !string.IsNullOrEmpty(entry.upperBodySource))
                        added |= wanted.Add(entry.upperBodySource);
            } while (added);
            var selected = new Manifest { clips = all.clips.Where(e => wanted.Contains(e.key)).ToArray() };
            if (selected.clips.Length != wanted.Count) throw new InvalidOperationException("Selected motion keys are missing or duplicated in the manifest.");
            Directory.CreateDirectory(OutputFolder);
            var output = new List<(string path, byte[] data)>();
            foreach (var rig in rigs)
            {
                string path = OutputFolder + "/" + rig.name + "Pack.bytes";
                var original = MotionPack.FromBytes(File.ReadAllBytes(path));
                var replacement = BakeRig(rig, selected, log);
                if (original.rig != replacement.rig || !original.bones.SequenceEqual(replacement.bones))
                    throw new InvalidOperationException("Bone layout changed for " + rig.name);
                foreach (string key in requested)
                {
                    if (original.Get(key) == null || replacement.Get(key) == null)
                        throw new InvalidOperationException("Missing " + key + " in " + rig.name);
                    original.clips[key] = replacement.clips[key];
                }
                output.Add((path, original.ToBytes()));
                log.AppendLine($"[MotionBake] updated {path}: {requested.Count} clips, {original.clips.Count} total");
            }
            if (output.Count == 0) throw new InvalidOperationException("No rigs selected.");
            // Wait until every rig has baked successfully before changing any shipped packs.
            foreach (var item in output) File.WriteAllBytes(item.path, item.data);
            File.WriteAllText(reportPath, log.ToString());
            AssetDatabase.Refresh(); MotionPack.ClearCache();
            Debug.Log(log.ToString());
        }

        internal static MotionPack BakeRig(RigSpec rig, Manifest manifest, StringBuilder log)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(rig.modelPath) ?? throw new InvalidOperationException("Missing rig model " + rig.modelPath);
            var tposeGo = AssetDatabase.LoadAssetAtPath<GameObject>(MotionImportSettings.SourceFolder + "tpose.fbx") ?? throw new InvalidOperationException("Missing tpose.fbx");
            var tgtRoot = UnityEngine.Object.Instantiate(model); var srcRoot = UnityEngine.Object.Instantiate(tposeGo);
            try
            {
                var tgtIdx = Index(tgtRoot); var srcIdx = Index(srcRoot);
                Quaternion ft = Frame(tgtIdx), fs = Frame(srcIdx);
                Quaternion ftInv = Quaternion.Inverse(ft), fsInv = Quaternion.Inverse(fs);
                // Facing sanity: toes must lead the heel in both canonical frames.
                float tFace = (ftInv * (tgtIdx["ball_l"].position - tgtIdx["foot_l"].position)).z, sFace = (fsInv * (srcIdx["ball_l"].position - srcIdx["foot_l"].position)).z;
                float tSide = (ftInv * (tgtIdx["thigh_l"].position - tgtIdx["thigh_r"].position)).x, sSide = (fsInv * (srcIdx["thigh_l"].position - srcIdx["thigh_r"].position)).x;
                log.AppendLine($"[{rig.name}] frames: forward(toe-heel).z target={tFace:F3} source={sFace:F3}; left-side.x target={tSide:F3} source={sSide:F3} (signs must match)");
                if (tFace * sFace <= 0 || tSide * sSide <= 0) throw new InvalidOperationException("Rig handedness/facing mismatch for " + rig.name);

                var map = BuildMap();
                var bones = new List<Bone>();
                var byName = new Dictionary<string, Bone>();
                foreach (var (tgt, src, child) in map)
                {
                    if (!tgtIdx.TryGetValue(tgt, out var tt)) throw new InvalidOperationException("Target rig lacks " + tgt);
                    if (!srcIdx.TryGetValue(src, out var st)) throw new InvalidOperationException("Source skeleton lacks " + src);
                    var b = new Bone { name = tgt, srcName = src, tgt = tt, src = st, tgtParent = tt.parent, index = bones.Count };
                    bones.Add(b); byName[tgt] = b;
                }
                // The torso swing is measured over the whole pelvis->neck span (a short spine bone's own child offset is too
                // noisy to trust), then shared by the three spine bones. The pelvis itself stays at its rest orientation.
                Vector3 tTorso = ftInv * (tgtIdx["neck_01"].position - tgtIdx["pelvis"].position), sTorso = fsInv * (srcIdx["neck_01"].position - srcIdx["pelvis"].position);
                Quaternion torsoSwing = Quaternion.FromToRotation(tTorso.normalized, sTorso.normalized);
                log.AppendLine($"[{rig.name}] torso lean at rest: target={Vector3.Angle(Vector3.up, tTorso):F1}deg source T-pose={Vector3.Angle(Vector3.up, sTorso):F1}deg; torso swing={Quaternion.Angle(Quaternion.identity, torsoSwing):F1}deg");
                // Swing each target bone onto the source T-pose direction (leaves inherit their parent's swing).
                var worst = new List<string>();
                foreach (var (tgt, src, child) in map)
                {
                    var b = byName[tgt];
                    if (tgt == "spine_01" || tgt == "spine_02" || tgt == "spine_03") b.swing = torsoSwing;
                    else if (child != null)
                    {
                        Vector3 td = ftInv * (tgtIdx[child].position - b.tgt.position);
                        var childSrc = map.First(m => m.tgt == child).src;
                        Vector3 sd = fsInv * (srcIdx[childSrc].position - b.src.position);
                        b.swing = Quaternion.FromToRotation(td.normalized, sd.normalized);
                        worst.Add($"{tgt}:{Quaternion.Angle(Quaternion.identity, b.swing):F0}");
                    }
                    else
                    {
                        var p = b.tgt.parent; Bone parentBone = null;
                        while (p != null && !byName.TryGetValue(p.name, out parentBone)) p = p.parent;
                        b.swing = parentBone != null ? parentBone.swing : Quaternion.identity;
                    }
                    b.tRef = b.swing * ftInv * b.tgt.rotation;
                    b.sRefInv = Quaternion.Inverse(fsInv * b.src.rotation);
                }
                log.AppendLine($"[{rig.name}] rest->Tpose swing (deg) for key bones: " + string.Join(" ", worst.Where(w => w.StartsWith("upperarm_l") || w.StartsWith("lowerarm_l") || w.StartsWith("hand_l") || w.StartsWith("thigh_l") || w.StartsWith("spine") || w.StartsWith("clavicle_l") || w.StartsWith("foot_l") || w.StartsWith("pelvis"))));

                var pelvis = byName["pelvis"]; Transform tPelvis = pelvis.tgt, sPelvis = pelvis.src;
                Vector3 tPelvisRest = tPelvis.position, sPelvisT = sPelvis.position;
                float k = tPelvisRest.y / sPelvisT.y;
                log.AppendLine($"[{rig.name}] pelvis height target={tPelvisRest.y:F3} source={sPelvisT.y:F3} scale={k:F3}");

                var pack = new MotionPack { rig = rig.name, bones = bones.Select(b => b.name).ToArray() };
                pack.Finish();
                var restLocal = bones.Select(b => b.tgt.localRotation).ToArray();
                var restPelvisLocal = tPelvis.localPosition;
                var keyPairs = new[] { "hand_l", "hand_r", "foot_l", "foot_r", "head", "lowerarm_l", "lowerarm_r", "calf_l", "calf_r" };

                foreach (var entry in manifest.clips)
                {
                    string fbx = MotionImportSettings.SourceFolder + entry.key + ".fbx";
                    var clip = AssetDatabase.LoadAllAssetsAtPath(fbx).OfType<AnimationClip>().FirstOrDefault(c => !c.name.StartsWith("__preview__"));
                    if (clip == null) { log.AppendLine($"[{rig.name}] SKIP {entry.key}: no clip in {fbx}"); continue; }
                    var data = BakeClip(entry, clip, srcRoot, bones, tPelvis, sPelvis, tgtIdx, srcIdx, ft, fsInv, k, tPelvisRest, sPelvisT, restLocal, restPelvisLocal, keyPairs, log, rig.name);
                    if (data != null) pack.clips[entry.key] = data;
                }
                foreach (var entry in manifest.clips)
                {
                    if (string.IsNullOrEmpty(entry.upperBodySource)) continue;
                    var clip = pack.Get(entry.key); var source = pack.Get(entry.upperBodySource);
                    if (clip == null || source == null || !clip.loop || !source.loop)
                        throw new InvalidOperationException("Missing looping upper-body source for " + entry.key);
                    for (int b = 0; b < pack.bones.Length; b++)
                    {
                        string name = pack.bones[b];
                        // Keep the crouch's pelvis, legs, torso and head. Only the arms take the relaxed pose.
                        if (!(name.StartsWith("clavicle_") || name.StartsWith("upperarm_") || name.StartsWith("lowerarm_") ||
                            name.StartsWith("hand_") || name.StartsWith("thumb_") || name.StartsWith("index_") ||
                            name.StartsWith("middle_") || name.StartsWith("ring_") || name.StartsWith("pinky_"))) continue;
                        for (int f = 0; f < clip.frames; f++)
                        {
                            float phase = (float)f / clip.frames;
                            if (entry.reverse) phase = 1f - phase;
                            source.Locate(source.duration * phase, out int a, out int z, out float t);
                            clip.rotations[b][f] = Quaternion.Slerp(source.rotations[b][a], source.rotations[b][z], t);
                        }
                    }
                    log.AppendLine($"[{rig.name}] {entry.key}: relaxed arms from {entry.upperBodySource}");
                }
                return pack;
            }
            finally { UnityEngine.Object.DestroyImmediate(tgtRoot); UnityEngine.Object.DestroyImmediate(srcRoot); }
        }

        private static MotionClipData BakeClip(Entry entry, AnimationClip clip, GameObject srcRoot, List<Bone> bones, Transform tPelvis, Transform sPelvis,
            Dictionary<string, Transform> tgtIdx, Dictionary<string, Transform> srcIdx, Quaternion ft, Quaternion fsInv, float k, Vector3 tPelvisRest, Vector3 sPelvisT,
            Quaternion[] restLocal, Vector3 restPelvisLocal, string[] keyPairs, StringBuilder log, string rigName)
        {
            float start = Mathf.Clamp(entry.trimStart, 0, clip.length);
            float end = entry.trimEnd > 0 ? Mathf.Min(entry.trimEnd, clip.length) : clip.length;
            float span = entry.holdPose ? 3f : end - start;
            if (span < 0.1f) { log.AppendLine($"[{rigName}] SKIP {entry.key}: span {span}"); return null; }
            int frames = entry.loop ? Mathf.Max(2, Mathf.RoundToInt(span * BakeFps)) : Mathf.Max(2, Mathf.FloorToInt(span * BakeFps) + 1);
            int samples = entry.loop ? frames + 1 : frames;   // loops also sample the seam to measure net travel
            float dt = entry.loop ? span / frames : (frames > 1 ? span / (frames - 1) : 0);

            var jointErr = new float[keyPairs.Length]; int errCount = 0;
            var handsCanon = new Vector3[samples * 2];

            // Pass 1: source canonical data for every sample.
            var sPelvisRefPos = sPelvisT;
            var srcPelvisAt = new Vector3[samples];
            var srcRotAt = new Quaternion[samples][];
            var srcJoints = new Vector3[samples][];
            var facingSum = Vector3.zero;
            for (int i = 0; i < samples; i++)
            {
                float t = entry.holdPose ? Mathf.Clamp(entry.poseTime, start, end)
                    : entry.reverse ? end - i * dt : start + i * dt;
                clip.SampleAnimation(srcRoot, Mathf.Min(t, clip.length));
                srcPelvisAt[i] = fsInv * (sPelvis.position - sPelvisRefPos);
                srcRotAt[i] = new Quaternion[bones.Count];
                for (int b = 0; b < bones.Count; b++) srcRotAt[i][b] = fsInv * bones[b].src.rotation;
                srcJoints[i] = keyPairs.Select(n => fsInv * (srcIdx[n].position - sPelvis.position)).ToArray();
                handsCanon[i * 2] = fsInv * srcIdx["hand_r"].position; handsCanon[i * 2 + 1] = fsInv * srcIdx["hand_l"].position;
                facingSum += Vector3.Cross(fsInv * (srcIdx["thigh_r"].position - srcIdx["thigh_l"].position), Vector3.up);
            }
            float facing = Mathf.Atan2(facingSum.x, facingSum.z) * Mathf.Rad2Deg;
            if (entry.faceForward)
            {
                // Rotating the canonical source data about the vertical axis turns the clip without touching its poses.
                Quaternion turn = Quaternion.Euler(0, -facing, 0);
                for (int i = 0; i < samples; i++)
                {
                    srcPelvisAt[i] = turn * srcPelvisAt[i];
                    for (int b = 0; b < bones.Count; b++) srcRotAt[i][b] = turn * srcRotAt[i][b];
                    for (int j = 0; j < srcJoints[i].Length; j++) srcJoints[i][j] = turn * srcJoints[i][j];
                    handsCanon[i * 2] = turn * handsCanon[i * 2]; handsCanon[i * 2 + 1] = turn * handsCanon[i * 2 + 1];
                }
            }

            // Root-motion handling on the canonical pelvis path.
            var path = new Vector3[samples];
            for (int i = 0; i < samples; i++) path[i] = srcPelvisAt[i] * k;
            Vector2 netVector = new Vector2(path[samples - 1].x - path[0].x, path[samples - 1].z - path[0].z);
            float netTravel = netVector.magnitude;
            switch (entry.rootMode)
            {
                case "loop":
                    {
                        Vector2 net = new Vector2(path[samples - 1].x - path[0].x, path[samples - 1].z - path[0].z);
                        Vector2 mean = Vector2.zero;
                        var xz = new Vector2[samples];
                        for (int i = 0; i < samples; i++)
                        {
                            float a = samples > 1 ? (float)i / (samples - 1) : 0;
                            xz[i] = new Vector2(path[i].x, path[i].z) - net * a;
                            if (i < frames) mean += xz[i];
                        }
                        mean /= frames;
                        for (int i = 0; i < samples; i++) { var v = xz[i] - mean; path[i].x = v.x; path[i].z = v.y; }
                        break;
                    }
                case "inplace":
                    {
                        int w = Mathf.Max(1, Mathf.RoundToInt(0.6f * BakeFps / 2));
                        var smooth = new Vector3[samples];
                        for (int i = 0; i < samples; i++)
                        {
                            Vector3 sum = Vector3.zero; int n = 0;
                            for (int j = Mathf.Max(0, i - w); j <= Mathf.Min(samples - 1, i + w); j++) { sum += path[j]; n++; }
                            smooth[i] = sum / n;
                        }
                        for (int i = 0; i < samples; i++)
                        {
                            path[i].x = path[i].x - smooth[i].x; path[i].z = path[i].z - smooth[i].z;
                            if (entry.yMode == "rel") path[i].y = path[i].y - smooth[i].y;
                        }
                        break;
                    }
                case "keep":
                    {
                        Vector3 p0 = path[0];
                        for (int i = 0; i < samples; i++) { path[i].x -= p0.x; path[i].z -= p0.z; }
                        break;
                    }
            }
            if (entry.yMode == "flat") for (int i = 0; i < samples; i++) path[i].y = 0;
            if (entry.yMode == "ground") LiftAboveFloor(path, srcJoints, keyPairs, k, tPelvisRest.y, tgtIdx["foot_l"].position.y, dt);

            // Pass 2: pose the target for each sample and record local rotations.
            var data = new MotionClipData
            {
                key = entry.key, fps = entry.loop ? frames / span : (frames - 1) / span, frames = frames, loop = entry.loop,
                duration = span, nominalSpeed = entry.loop ? netTravel / span : 0,
                rotations = new Quaternion[bones.Count][], pelvis = new Vector3[frames],
            };
            for (int b = 0; b < bones.Count; b++) data.rotations[b] = new Quaternion[frames];
            float maxSpeed = 0, seamAngle = 0; int maxSpeedAt = -1;
            for (int i = 0; i < samples; i++)
            {
                for (int b = 0; b < bones.Count; b++)
                {
                    var bn = bones[b];
                    Quaternion d = srcRotAt[i][b] * bn.sRefInv;          // world delta from the source T-pose
                    Quaternion world = ft * (d * bn.tRef);
                    Quaternion parentWorld = bn.tgtParent != null ? bn.tgtParent.rotation : Quaternion.identity;
                    bn.tgt.localRotation = Quaternion.Inverse(parentWorld) * world;
                }
                tPelvis.position = tPelvisRest + ft * path[i];
                if (i == frames)
                    for (int b = 0; b < bones.Count; b++) seamAngle = Mathf.Max(seamAngle, Quaternion.Angle(data.rotations[b][0], bones[b].tgt.localRotation));
                if (i < frames)
                {
                    for (int b = 0; b < bones.Count; b++)
                    {
                        var q = bones[b].tgt.localRotation;
                        if (i > 0 && Quaternion.Dot(data.rotations[b][i - 1], q) < 0) q = new Quaternion(-q.x, -q.y, -q.z, -q.w);
                        data.rotations[b][i] = q;
                    }
                    data.pelvis[i] = tPelvis.localPosition;
                    // Compare key joints (pelvis-relative, canonical) with the scaled source.
                    for (int j = 0; j < keyPairs.Length; j++)
                    {
                        Vector3 tj = Quaternion.Inverse(ft) * (tgtIdx[keyPairs[j]].position - tPelvis.position);
                        Vector3 sj = srcJoints[i][j] * k;
                        jointErr[j] += (tj - sj).magnitude;
                    }
                    errCount++;
                }
                if (i > 0 && i < samples)
                {
                    float speed = Mathf.Max((handsCanon[i * 2] - handsCanon[(i - 1) * 2]).magnitude, (handsCanon[i * 2 + 1] - handsCanon[(i - 1) * 2 + 1]).magnitude) / dt;
                    int margin = Mathf.Max(1, samples / 20);
                    if (speed > maxSpeed && i >= margin && i < samples - margin) { maxSpeed = speed; maxSpeedAt = i; }
                }
            }
            data.contact = entry.contact > 0 ? entry.contact : (entry.loop || maxSpeedAt < 0 ? -1 : maxSpeedAt * dt);
            // Leave the target rig as we found it.
            for (int b = 0; b < bones.Count; b++) bones[b].tgt.localRotation = restLocal[b];
            tPelvis.localPosition = restPelvisLocal;

            float seam = seamAngle;
            // Close loops that do not meet end-to-start: fade the last K source frames into the first K, then drop them.
            // The resulting cycle is frames-K long and its last frame leads straight into the (blended) first frame.
            string closed = "";
            if (entry.loop && seamAngle > 6f)
            {
                int k2 = Mathf.Clamp(Mathf.RoundToInt(frames * 0.3f), 4, 14), n = frames - k2;
                if (n >= 8)
                {
                    for (int b = 0; b < bones.Count; b++)
                    {
                        var src = data.rotations[b]; var dst = new Quaternion[n];
                        for (int i = 0; i < n; i++)
                        {
                            Quaternion q = i < k2 ? Quaternion.Slerp(src[n + i], src[i], (float)i / k2) : src[i];
                            if (i > 0 && Quaternion.Dot(dst[i - 1], q) < 0) q = new Quaternion(-q.x, -q.y, -q.z, -q.w);
                            dst[i] = q;
                        }
                        data.rotations[b] = dst;
                    }
                    var pel = new Vector3[n];
                    for (int i = 0; i < n; i++) pel[i] = i < k2 ? Vector3.Lerp(data.pelvis[n + i], data.pelvis[i], (float)i / k2) : data.pelvis[i];
                    data.pelvis = pel; data.frames = n; data.duration = n / data.fps;
                    closed = $" closedLoop(-{k2}f)";
                }
            }
            float dropAt = -1;   // first time the pelvis falls below 60% of its starting height (fall / collapse timing)
            if (!entry.loop) for (int i = 0; i < frames; i++) if (data.pelvis[i].y < data.pelvis[0].y * 0.6f && Mathf.Abs(data.pelvis[0].y) > 0.01f) { dropAt = i / data.fps; break; }
            float meanErr = jointErr.Sum() / Mathf.Max(1, errCount) / keyPairs.Length;
            float worstJoint = jointErr.Max() / Mathf.Max(1, errCount);
            log.AppendLine($"[{rigName}] {entry.key,-12} src={clip.length:F2}s span={span:F2}s frames={frames} nominal={data.nominalSpeed:F2}m/s contact={data.contact:F2} travel=({netVector.x / span:F2},{netVector.y / span:F2})m/s seam={seam:F1}deg{closed} facing={facing:F0}deg{(entry.faceForward ? "(turned)" : "")} dropAt={dropAt:F2}s jointErr mean={meanErr * 100:F1}cm worst={worstJoint * 100:F1}cm");
            return data;
        }

        // yMode "ground": keep the recorded pelvis height, but lift any frame in which a limb would sink below the floor
        // (rolls and falls recorded on a mat or a slope). The lift is widened by 0.06 s and blurred over 0.2 s so it never pops.
        private static void LiftAboveFloor(Vector3[] path, Vector3[][] joints, string[] names, float k, float pelvisRest, float footRest, float dt)
        {
            int n = path.Length;
            var need = new float[n];
            for (int i = 0; i < n; i++)
            {
                float pelvisHeight = pelvisRest + path[i].y;
                for (int j = 0; j < names.Length; j++)
                {
                    float clearance = names[j].StartsWith("foot") ? footRest * .6f : names[j] == "head" ? .1f : .05f;
                    need[i] = Mathf.Max(need[i], clearance - (pelvisHeight + joints[i][j].y * k));
                }
            }
            int w = Mathf.Max(1, Mathf.RoundToInt(.06f / Mathf.Max(.001f, dt))), blur = Mathf.Max(1, Mathf.RoundToInt(.1f / Mathf.Max(.001f, dt)));
            var widened = new float[n];
            for (int i = 0; i < n; i++)
                for (int j = Mathf.Max(0, i - w); j <= Mathf.Min(n - 1, i + w); j++) widened[i] = Mathf.Max(widened[i], need[j]);
            for (int i = 0; i < n; i++)
            {
                float sum = 0; int c = 0;
                for (int j = Mathf.Max(0, i - blur); j <= Mathf.Min(n - 1, i + blur); j++) { sum += widened[j]; c++; }
                path[i].y += sum / c;
            }
        }
    }
}
#endif
