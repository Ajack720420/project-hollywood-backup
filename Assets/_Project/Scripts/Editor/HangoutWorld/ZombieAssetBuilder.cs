#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using ProjectHollywood.Motion;
using UnityEditor;
using UnityEngine;

namespace ProjectHollywood.Editor.HangoutWorld
{
    /// <summary>
    /// Normalizes the imported low-poly Mix Engine zombie model (Assets/_Project/Zombies/zombie.glb) to +Z forward / 1.82 m
    /// standing height with standard MotionRigBinding bone names, saves Resources/Hangout/ZombieModel.prefab, and bakes the
    /// Mixamo zombie FBX animation clips from Assets/_Project/Animation/Source/Zombies/ into Resources/Motion/ZombiePack.bytes.
    /// </summary>
    public static class ZombieAssetBuilder
    {
        public const string GlbPath = "Assets/_Project/Zombies/zombie.glb";
        public const string PrefabPath = "Assets/_Project/Resources/Hangout/ZombieModel.prefab";
        public const string PackPath = "Assets/_Project/Resources/Motion/ZombiePack.bytes";
        const float TargetHeight = 1.82f;

        static readonly (string orig, string canonical)[] BoneRenames =
        {
            ("hips_01", "pelvis"),
            ("spine_012", "spine_01"),
            ("chest_013", "spine_03"),
            ("neck_061", "neck_01"),
            ("head_062", "head"),
            ("L_shoulder_014", "clavicle_l"), ("R_shoulder_038", "clavicle_r"),
            ("L_arm_015", "upperarm_l"), ("R_arm_039", "upperarm_r"),
            ("L_elbow_016", "lowerarm_l"), ("R_elbow_040", "lowerarm_r"),
            ("L_wrist_017", "hand_l"), ("R_wrist_041", "hand_r"),
            ("L_leg_02", "thigh_l"), ("R_leg_07", "thigh_r"),
            ("L_knee_03", "calf_l"), ("R_knee_08", "calf_r"),
            ("L_ankle_04", "foot_l"), ("R_ankle_09", "foot_r"),
            ("L_foot_05", "ball_l"), ("R_foot_010", "ball_r"),
        };

        [MenuItem("Tools/Project Hollywood/Bake Zombie Assets")]
        public static void BuildAssets()
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            Directory.CreateDirectory(Path.GetDirectoryName(PrefabPath));
            Directory.CreateDirectory(Path.GetDirectoryName(PackPath));

            var glb = AssetDatabase.LoadAssetAtPath<GameObject>(GlbPath);
            if (glb == null) throw new System.InvalidOperationException("Missing zombie model at " + GlbPath);

            var root = new GameObject("ZombieModel");
            try
            {
                var visual = (GameObject)PrefabUtility.InstantiatePrefab(glb);
                if (visual == null) visual = Object.Instantiate(glb);
                visual.name = "MeshRoot";
                visual.transform.SetParent(root.transform, false);

                // Rename Skeleton transforms to match MotionRigBinding/MotionPack conventions without disturbing SkinnedMeshRenderer refs.
                var lookup = new Dictionary<string, Transform>();
                foreach (var t in visual.GetComponentsInChildren<Transform>(true))
                    if (!lookup.ContainsKey(t.name)) lookup[t.name] = t;
                foreach (var (orig, canonical) in BoneRenames)
                {
                    if (!lookup.TryGetValue(orig, out var bt))
                        throw new System.InvalidOperationException($"zombie.glb missing bone '{orig}'");
                    bt.name = canonical;
                    lookup[canonical] = bt;
                }
                foreach (var anim in visual.GetComponentsInChildren<Animator>(true)) Object.DestroyImmediate(anim);
                foreach (var a in visual.GetComponentsInChildren<Animation>(true)) Object.DestroyImmediate(a);

                // Measure rendered bounds and normalize upright facing +Z with feet on y = 0.
                var smr = visual.GetComponentInChildren<SkinnedMeshRenderer>(true);
                if (smr == null) throw new System.InvalidOperationException("zombie.glb has no SkinnedMeshRenderer");
                Vector3 right = (lookup["thigh_r"].position - lookup["thigh_l"].position).normalized;
                Vector3 up = lookup["head"].position - lookup["pelvis"].position;
                up = (up - Vector3.Project(up, right)).normalized;
                Quaternion rawFrame = Quaternion.LookRotation(Vector3.Cross(right, up), up);
                visual.transform.rotation = Quaternion.Inverse(rawFrame);

                // Measure SkinnedMeshRenderer bounds after upright alignment to scale accurately to 1.82 m and ground feet.
                smr.updateWhenOffscreen = true;
                var b = smr.bounds;
                float h = Mathf.Max(.2f, b.size.y);
                float sc = TargetHeight / h;
                visual.transform.localScale *= sc;
                b = smr.bounds;
                visual.transform.position -= new Vector3(b.center.x, b.min.y, b.center.z);

                Debug.Log($"[ZombieAssets] Prefab ready: height={smr.bounds.size.y:F2}m, verts={smr.sharedMesh.vertexCount}, mat={smr.sharedMaterial?.name}, shader={smr.sharedMaterial?.shader?.name}");
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            }
            finally { Object.DestroyImmediate(root); }

            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            var map = new List<(string tgt, string src, string child)>
            {
                ("pelvis", "pelvis", null),
                ("spine_01", "spine_01", null),
                ("spine_03", "spine_04", null),
                ("neck_01", "neck_01", null),
                ("head", "head", null),
            };
            foreach (string s in new[] { "l", "r" })
            {
                map.Add(("clavicle_" + s, "clavicle_" + s, "upperarm_" + s));
                map.Add(("upperarm_" + s, "upperarm_" + s, "lowerarm_" + s));
                map.Add(("lowerarm_" + s, "lowerarm_" + s, "hand_" + s));
                map.Add(("hand_" + s, "hand_" + s, null));
                map.Add(("thigh_" + s, "thigh_" + s, "calf_" + s));
                map.Add(("calf_" + s, "calf_" + s, "foot_" + s));
                map.Add(("foot_" + s, "foot_" + s, null));
                map.Add(("ball_" + s, "ball_" + s, null));
            }

            var clips = new[]
            {
                new MotionBake.Entry { key = "zombie_idle", source = "Zombies/zombie_idle", loop = true, rootMode = "inplace", yMode = "keep" },
                new MotionBake.Entry { key = "zombie_scream", source = "Zombies/zombie_scream", loop = false, rootMode = "inplace", yMode = "keep" },
                new MotionBake.Entry { key = "zombie_walk", source = "Zombies/zombie_walk", loop = true, rootMode = "loop", yMode = "keep" },
                new MotionBake.Entry { key = "zombie_run", source = "Zombies/zombie_run", loop = true, rootMode = "loop", yMode = "keep" },
                new MotionBake.Entry { key = "zombie_crawl", source = "Zombies/zombie_crawl", loop = true, rootMode = "loop", yMode = "ground" },
                new MotionBake.Entry { key = "zombie_attack", source = "Zombies/zombie_attack", loop = false, rootMode = "inplace", yMode = "keep" },
                new MotionBake.Entry { key = "zombie_attack2", source = "Zombies/zombie_attack2", loop = false, rootMode = "inplace", yMode = "keep" },
                new MotionBake.Entry { key = "zombie_hit", source = "Zombies/zombie_hit", loop = false, rootMode = "inplace", yMode = "keep" },
                new MotionBake.Entry { key = "zombie_stumble", source = "Zombies/zombie_stumble", loop = false, rootMode = "inplace", yMode = "keep" },
                new MotionBake.Entry { key = "zombie_death", source = "Zombies/zombie_death", loop = false, rootMode = "inplace", yMode = "ground" },
                new MotionBake.Entry { key = "zombie_dying", source = "Zombies/zombie_dying", loop = false, rootMode = "inplace", yMode = "ground" },
                new MotionBake.Entry { key = "zombie_stand_up", source = "Zombies/zombie_stand_up", loop = false, rootMode = "inplace", yMode = "ground" },
            };

            var manifest = new MotionBake.Manifest { clips = clips };
            var spec = new MotionBake.RigSpec { name = "Zombie", modelPath = PrefabPath };
            var log = new StringBuilder();
            var pack = MotionBake.BakeRigCustom(spec, manifest, map, log, MotionImportSettings.SourceFolder + "Zombies/");
            File.WriteAllBytes(PackPath, pack.ToBytes());
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            MotionPack.ClearCache();
            Debug.Log("[ZombieAssets] Baked " + PackPath + " (" + new FileInfo(PackPath).Length / 1024 + " KB)\n" + log);
        }

        public static bool Ready => AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) != null && File.Exists(PackPath);
    }
}
#endif
