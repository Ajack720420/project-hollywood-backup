using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SlopCreator.CharacterCreator;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace SlopCreator.Characters.Editor
{
    /// <summary>
    /// Films a creator character in motion: dresses the recipe, plays Humanoid clips from Assets/CharacterCreator/Motion on its skeleton, and
    /// writes one PNG per frame of one gait cycle from a few cameras (tools/motion_preview.py joins them into a video and a contact sheet).
    /// The clips are in place, so the character stays put and the ground runs backwards at the speed his own feet plant at (measured: the
    /// planted foot's speed along the ground, no guessing), which also shows foot sliding when the clip and the body do not agree.
    /// <code>Unity.exe -batchmode -projectPath UnityProject -executeMethod SlopCreator.Characters.Editor.MotionPreview.Batch
    ///     -motionRecipe preset.json -motionOut dir [-motionClips run_f,sprint_f,walk_f] [-motionOutfit streetwear|none] [-motionFps 30]</code>
    /// </summary>
    public static class MotionPreview
    {
        const string HairLibraryPath = CharacterImportPostprocessor.Root + "HairLibrary.asset";
        const int W = 540, H = 720;

        /// <summary>A look from the clothing sheet (Concept Dre without the jacket): none of the pieces the garment fit work is changing.</summary>
        static readonly (string id, string way)[] Streetwear =
        {
            ("tee_heavyweight_crew", "Crisp White"), ("cargo_pants_baggy_utility", "Tactical Black"),
            ("sneakers_lowtop_leather", "Triple White"), ("jewelry_chain_hoops_grillz", "18K Yellow Gold"),
        };

        /// <summary>Cameras around the runner (character space: +Z forward, +X his right): where from, where to, field of view.</summary>
        static readonly (string name, Vector3 from, Vector3 to, float fov, float yaw)[] Shots =
        {
            ("front34", new Vector3(2.6f, 1.2f, 3.7f), new Vector3(0f, 0.92f, 0f), 30f, 35f),
            ("side", new Vector3(5.0f, 1.0f, 0f), new Vector3(0f, 0.92f, 0f), 27f, 90f),
            ("upper", new Vector3(1.15f, 1.45f, 1.95f), new Vector3(0f, 1.32f, 0f), 29f, 30f),
            // from behind, at the shoulders: long hair over the back and hood of a top (only when asked for with -motionShots back)
            ("back", new Vector3(0.55f, 1.55f, -1.9f), new Vector3(0f, 1.28f, 0f), 30f, 180f),
            // from behind at the hips: a top's hem over the trousers' waist and back pockets (opt-in like back)
            ("hips", new Vector3(0.65f, 1.05f, -2.0f), new Vector3(0f, 0.98f, 0f), 30f, 200f),
        };

        public static void Batch()
        {
            int code = 0;
            try { Run(); }
            catch (Exception e)
            {
                Debug.LogException(e);
                code = 1;
            }
            EditorApplication.Exit(code);
        }

        static void Run()
        {
            ShaderUtil.allowAsyncCompilation = false;
            string outDir = Path.GetFullPath(Arg("-motionOut") ?? throw new ArgumentException("-motionOut <dir> missing"));
            string recipeFile = Arg("-motionRecipe") ?? throw new ArgumentException("-motionRecipe <json> missing");
            var keys = (Arg("-motionClips") ?? "run_f,sprint_f,walk_f").Split(',').Select(s => s.Trim()).Where(s => s.Length > 0).ToArray();
            string outfitMode = (Arg("-motionOutfit") ?? "streetwear").Trim().ToLowerInvariant();
            int fps = int.TryParse(Arg("-motionFps"), out var f) ? Mathf.Clamp(f, 10, 60) : 30;
            Directory.CreateDirectory(outDir);

            MotionImportPostprocessor.ReimportAll();
            var recipe = CharacterRecipe.FromJson(File.ReadAllText(recipeFile).TrimStart('﻿'));
            if (outfitMode == "streetwear")
                recipe.outfit = Streetwear.Select(p => new OutfitSetting { id = p.id, colorway = p.way }).ToList();
            else if (outfitMode == "none")
                recipe.outfit = new List<OutfitSetting>();
            // outfitMode == "recipe": keep recipe.outfit verbatim (supports full custom outfits + glasses, chain, hat!)
            string hairStyle = Arg("-motionHair");     // another hairstyle (or "bald") for the same person
            if (hairStyle != null)
            {
                recipe.hair.style = hairStyle;
                CreatorCatalog.ApplyPaintedDefaults(recipe.hair, hairStyle);
            }
            var only = Arg("-motionShots")?.Split(',');

            if (!File.Exists(CharacterCreatorSceneBuilder.ScenePath)) CharacterCreatorSceneBuilder.Build();
            using var shadows = new CharacterPipeline.PortraitShadows(StudioRenderQuality.PortraitShadowDistance);
            var scene = EditorSceneManager.OpenScene(CharacterCreatorSceneBuilder.ScenePath, OpenSceneMode.Single);
            var creator = UnityEngine.Object.FindAnyObjectByType<CharacterCreatorController>();
            var studio = UnityEngine.Object.FindAnyObjectByType<StudioCameraController>();
            if (creator == null || studio == null) throw new Exception("the creator scene has no creator or studio camera");
            var lib = AssetDatabase.LoadAssetAtPath<HairLibrary>(HairLibraryPath); // after the scene change (it unloads assets)
            var cam = studio.Camera;
            studio.leftInset = 0f;
            studio.enabled = false;

            var prefab = recipe.bodyType == "Female" ? creator.femalePrefab : creator.malePrefab;
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            CharacterRecipeApplier.Apply(go, recipe, lib);
            var animator = go.GetComponent<Animator>();
            if (animator == null || animator.avatar == null || !animator.avatar.isHuman) throw new Exception("the character has no Humanoid avatar");
            animator.applyRootMotion = false;
            animator.runtimeAnimatorController = null;
            // the body's hip height in its T-pose, against the mannequin's: a Humanoid retarget scales every stride by it
            float ourHips = go.transform.InverseTransformPoint(animator.GetBoneTransform(HumanBodyBones.Hips).position).y;
            Debug.Log($"[Motion] {recipe.displayName}: hips {ourHips:0.000} m in the T-pose, hair {recipe.hair.style}, wearing {string.Join(", ", recipe.outfit.Select(o => o.id))}");

            // the stage's pedestal is for turntables: a floor and lane lines instead
            var stage = GameObject.Find("Stage");
            if (stage != null) stage.SetActive(false);
            var ground = new Ground();

            var graph = PlayableGraph.Create("MotionPreview");
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            var output = AnimationPlayableOutput.Create(graph, "anim", animator);
            var report = new List<string>();
            CharacterPipeline.Snap(cam, 64, 64, Path.Combine(outDir, "_warmup.png")); // every shader variant compiled before the real shots

            foreach (var key in keys)
            {
                var clip = MotionImportPostprocessor.Clip(key);
                if (clip == null || !clip.isHumanMotion) { report.Add($"{key}: no Humanoid clip"); Debug.LogWarning("[Motion] " + report.Last()); continue; }
                var player = AnimationClipPlayable.Create(graph, clip);
                player.SetApplyFootIK(false);
                output.SetSourcePlayable(player);
                var feet = new[] { HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot, HumanBodyBones.LeftToes, HumanBodyBones.RightToes }
                    .Select(bone => animator.GetBoneTransform(bone)).ToArray();
                var hips = animator.GetBoneTransform(HumanBodyBones.Hips);

                // how fast the ground must run: the clip's own travel speed (Mixamo clips carry it in the pelvis; the import makes them in
                // place), scaled to this body the way the Humanoid retarget scales a stride
                int n = Mathf.Max(8, Mathf.RoundToInt(clip.length * fps));
                var foot = new Foot[2] { new Foot(n), new Foot(n) };
                var hipsY = new float[n];
                for (int i = 0; i < n; i++)
                {
                    Pose(graph, player, clip, i / (float)n * clip.length);
                    for (int s = 0; s < 2; s++)
                    {
                        var heel = go.transform.InverseTransformPoint(feet[s].position);
                        var ball = go.transform.InverseTransformPoint(feet[s + 2].position);
                        foot[s].Set(i, heel, ball);
                    }
                    hipsY[i] = go.transform.InverseTransformPoint(hips.position).y;
                }
                float scale = Speeds().TryGetValue("tpose", out var tp) && tp.pelvis > 0f ? ourHips / tp.pelvis : 1f;
                float cycle = clip.length;
                float measured = Foot.PlantedSpeed(foot, cycle / n);
                bool known = Speeds().TryGetValue(key, out var own);
                float speed = known ? own.speed * scale : measured;
                if (float.TryParse(Arg("-motionSpeedScale"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var tune)) speed *= tune; // (look-dev)
                string line = $"{key}: {cycle:0.00} s cycle, ground {speed:0.00} m/s ({(known ? $"clip travels {own.speed:0.00}, body scale {scale:0.00}" : "measured at the planted feet")}), " +
                              $"planted feet {measured:0.00} m/s, slide {Foot.Slide(foot, cycle / n, speed) * 100f:0}% of the speed, " +
                              $"hips {hipsY.Min():0.00}-{hipsY.Max():0.00} m";
                report.Add(line);
                Debug.Log("[Motion] " + line);
                ground.Prepare(speed, cycle);

                if (Arg("-motionDump") != null)
                {
                    // raw foot data at 120 samples a second, for working out the ground speed away from Unity
                    int m = Mathf.Max(8, Mathf.RoundToInt(clip.length * 120));
                    var rows = new List<string> { "t,hipsY,LfootY,LfootZ,RfootY,RfootZ,LtoeY,LtoeZ,RtoeY,RtoeZ" };
                    var bones = feet;
                    for (int i = 0; i < m; i++)
                    {
                        float t = i / (float)m * clip.length;
                        Pose(graph, player, clip, t);
                        var q = bones.Select(b => go.transform.InverseTransformPoint(b.position)).ToArray();
                        rows.Add(FormattableString.Invariant($"{t:0.0000},{go.transform.InverseTransformPoint(hips.position).y:0.0000},{q[0].y:0.0000},{q[0].z:0.0000},{q[1].y:0.0000},{q[1].z:0.0000},{q[2].y:0.0000},{q[2].z:0.0000},{q[3].y:0.0000},{q[3].z:0.0000}"));
                    }
                    File.WriteAllLines(Path.Combine(outDir, key + "_feet.csv"), rows);
                    player.Destroy();
                    continue;
                }
                // flat debug colours (cloth red, skin green; the backdrop as is): tells a fold of cloth from a hole (2026-11-29)
                if (Arg("-motionDebug") != null) Shader.SetGlobalFloat("_SlopDebugId", 1f);
                // the skin under clothes drawn again (SkinCover off, 2026-12-04): before / after films from one build
                Shader.SetGlobalFloat("_SlopCoverOff", Arg("-motionCoverOff") != null ? 1f : 0f);
                // the clothes under the hair (2026-11-30: a dark band on a hoodie's back under the braids, where its cut hood had shaded it)
                if (Arg("-motionHideHair") != null)
                    foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                        if (r.name.StartsWith("Hair:")) r.forceRenderingOff = true;
                if (Arg("-motionTear") != null)
                {
                    // torn cloth in the real clip (2026-11-29): every garment baked as drawn (pose + shapes), edges over 2x their bind
                    // length and 5 mm longer counted per frame; the Blender probes pose only the arms and missed the sprint's clavicle
                    foreach (var smr in go.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    {
                        if (!smr.name.StartsWith("Cloth") || smr.sharedMesh == null || !smr.sharedMesh.isReadable) continue;
                        var mesh = smr.sharedMesh;
                        var bind = mesh.vertices;
                        var tri = mesh.triangles;
                        var edges = new HashSet<long>(LongKeys.Instance);   // long's own hash of (a << 32) | b is quadratic (LongKeys)
                        for (int t = 0; t + 2 < tri.Length; t += 3)
                            for (int e = 0; e < 3; e++)
                            {
                                int a = tri[t + e], b = tri[t + (e + 1) % 3];
                                edges.Add(a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a);
                            }
                        var baked = new Mesh();
                        int worstFrame = 0, worstCount = 0;
                        float worstMm = 0f;
                        Vector3 worstAt = Vector3.zero;
                        int nt = Mathf.Max(n, 48);
                        for (int i = 0; i < nt; i++)
                        {
                            Pose(graph, player, clip, i / (float)nt * clip.length);
                            if (go.TryGetComponent<GarmentPose>(out var gp)) gp.SamplePose();
                            smr.BakeMesh(baked, true);
                            var p = baked.vertices;
                            int count = 0;
                            foreach (var key2 in edges)
                            {
                                int a = (int)(key2 >> 32), b = (int)(key2 & 0xffffffff);
                                float r = (bind[a] - bind[b]).magnitude, k = (p[a] - p[b]).magnitude;
                                float over = k - 2f * r;
                                if (over <= 0f || k - r < 0.005f) continue;
                                count++;
                                if (over * 1000f > worstMm) { worstMm = over * 1000f; worstAt = bind[a]; worstFrame = i; }
                            }
                            worstCount = Mathf.Max(worstCount, count);
                        }
                        UnityEngine.Object.DestroyImmediate(baked);
                        string tl = $"tear {key} {smr.name}: up to {worstCount} torn edges in a frame, worst {worstMm:0} mm (frame {worstFrame}, bind cm " +
                                    $"{worstAt.x * 100f:0} {worstAt.y * 100f:0} {worstAt.z * 100f:0})";
                        report.Add(tl);
                        Debug.Log("[Motion] " + tl);
                    }
                }
                string dir = Path.Combine(outDir, key);
                Directory.CreateDirectory(dir);
                foreach (var (name, from, to, fov, yaw) in Shots)
                {
                    if (only == null ? name == "back" || name == "hips" : !only.Contains(name)) continue;   // (back and hips only when asked for)
                    cam.ResetProjectionMatrix();
                    cam.fieldOfView = fov;
                    cam.nearClipPlane = 0.05f;
                    cam.aspect = W / (float)H;
                    cam.transform.SetPositionAndRotation(from, Quaternion.LookRotation(to - from, Vector3.up));
                    if (studio.lightRig != null) studio.lightRig.rotation = Quaternion.Euler(0f, yaw * 0.5f, 0f);
                    // long hair's swing (HairSway): one cycle run in first, so the film starts in the swing's own loop
                    float stepDt = clip.length / Mathf.Max(1, n);
                    var sway = go.GetComponent<HairSway>();
                    // the strand hair's physics as a far or off-screen character gets it, filmed up close (2026-12-06, work/strand_sim):
                    // a step every N frames, carried with the head in between, and / or fewer substeps; 1 / 3 = as always
                    int simEvery = int.TryParse(Arg("-motionSimEvery"), out var se) ? Mathf.Max(1, se) : 1;
                    int simSubsteps = int.TryParse(Arg("-motionSimSubsteps"), out var ss) ? Mathf.Clamp(ss, 1, HairStrandSim.DefaultSubsteps) : HairStrandSim.DefaultSubsteps;
                    // every n-th strand guide simulated, the rest following their nearest (the far levels' guideStride); 1 = every guide
                    int simGuides = int.TryParse(Arg("-motionSimGuides"), out var sg) ? Mathf.Clamp(sg, 1, HairStrandSim.MaxGuideStride) : 1;
                    if (sway != null)
                    {
                        sway.ResetState();
                        for (int i = 0; i < n; i++)
                        {
                            Pose(graph, player, clip, i / (float)n * clip.length);
                            sway.Step(stepDt, simEvery, simSubsteps, simGuides);
                        }
                    }
                    for (int i = 0; i < n; i++)
                    {
                        float t = i / (float)n * clip.length;
                        Pose(graph, player, clip, t);
                        if (sway != null) sway.Step(stepDt, simEvery, simSubsteps, simGuides);
                        if (go.TryGetComponent<GarmentPose>(out var gp)) gp.SamplePose();
                        HatHairClip.UpdatePose(go);
                        foreach (var smr in go.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                            smr.forceMatrixRecalculationPerRender = true;
                        ground.At(t);
                        CharacterPipeline.Snap(cam, W, H, Path.Combine(dir, $"{name}_{i:000}.png"));
                    }
                }
                File.WriteAllText(Path.Combine(dir, "info.txt"), $"{n}\n{fps}\n{cycle:0.0000}\n{speed:0.000}\n");
                player.Destroy();
            }
            File.WriteAllLines(Path.Combine(outDir, "report.txt"), report);
            graph.Destroy();
            UnityEngine.Object.DestroyImmediate(go);
            ground.Destroy();
            if (stage != null) stage.SetActive(true);
            Debug.Log("[Motion] wrote " + outDir);
        }

        /// <summary>The clip at time t on the character, with the skinned parts re-skinned.</summary>
        static void Pose(PlayableGraph graph, AnimationClipPlayable player, AnimationClip clip, float t)
        {
            player.SetTime(t);
            graph.Evaluate(0f);
        }

        /// <summary>One foot over a cycle, in character space (z forward, y up): the heel (ankle joint) and the ball.</summary>
        sealed class Foot
        {
            public readonly float[] heelY, heelZ, ballY, ballZ;
            const float AnkleToSole = 0.075f, BallToSole = 0.03f;     // joint heights above the sole of a flat foot

            public Foot(int n) { heelY = new float[n]; heelZ = new float[n]; ballY = new float[n]; ballZ = new float[n]; }

            public void Set(int i, Vector3 heel, Vector3 ball) { heelY[i] = heel.y; heelZ[i] = heel.z; ballY[i] = ball.y; ballZ[i] = ball.z; }

            public int Count => heelY.Length;
            float Sole(int i) => Mathf.Min(heelY[i] - AnkleToSole, ballY[i] - BallToSole);

            /// <summary>Frames in which the foot is on the ground: its sole (the lower of heel and ball) within 3 cm of its lowest.</summary>
            public List<int> Planted()
            {
                float lo = Enumerable.Range(0, Count).Min(Sole);
                return Enumerable.Range(0, Count).Where(i => Sole(i) <= lo + 0.03f).ToList();
            }

            /// <summary>Backward speed (m/s) of the contact point (heel while the heel is the lower one, else the ball) at frame i.</summary>
            public float Velocity(int i, float dt)
            {
                var z = heelY[i] - AnkleToSole <= ballY[i] - BallToSole ? heelZ : ballZ;
                return -(z[(i + 1) % Count] - z[(i + Count - 1) % Count]) / (2f * dt);
            }

            /// <summary>The speed the planted feet move backwards at (median over both feet), m/s.</summary>
            public static float PlantedSpeed(Foot[] f, float dt)
            {
                var v = f.SelectMany(x => x.Planted().Select(i => x.Velocity(i, dt))).OrderBy(x => x).ToList();
                return v.Count == 0 ? 0f : Mathf.Max(0f, v[v.Count / 2]);
            }

            /// <summary>How far the planted feet slide on a ground that runs at this speed: the typical (median) difference as a share of the speed.
            /// (A mean is thrown by the few frames in which the contact point switches from heel to ball.)</summary>
            public static float Slide(Foot[] f, float dt, float speed)
            {
                if (speed < 0.3f) return 0f;
                var d = f.SelectMany(x => x.Planted().Select(i => Mathf.Abs(x.Velocity(i, dt) - speed))).ToList();
                if (d.Count == 0) return 0f;
                d.Sort();
                return d[d.Count / 2] / speed;
            }
        }

        /// <summary>Clip travel speeds written next to the clips by tools/blender_scripts/motion_speed.py (name,speed,cycle,pelvisHeight).</summary>
        static Dictionary<string, (float speed, float cycle, float pelvis)> Speeds()
        {
            var map = new Dictionary<string, (float, float, float)>();
            string path = MotionImportPostprocessor.Folder + "speeds.csv";
            if (!File.Exists(path)) return map;
            foreach (var l in File.ReadAllLines(path))
            {
                var c = l.Split(',');
                if (c.Length >= 3 && float.TryParse(c[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v)
                    && float.TryParse(c[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var cy))
                    map[c[0]] = (v, cy, c.Length > 3 && float.TryParse(c[3], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var pz) ? pz : 0f);
            }
            return map;
        }

        /// <summary>A floor, lane lines and cross stripes that run backwards under the runner.</summary>
        sealed class Ground
        {
            readonly GameObject _root = new GameObject("MotionGround");
            readonly List<Transform> _stripes = new List<Transform>();
            float _speed, _spacing = 1f;
            const int Count = 61;

            public Ground()
            {
                var floor = Make(PrimitiveType.Cylinder, "Floor", new Vector3(0f, -0.01f, 0f), new Vector3(40f, 0.01f, 40f), new Color(0.11f, 0.115f, 0.125f), 0.15f);
                floor.SetParent(_root.transform);
                foreach (float x in new[] { -1.6f, 1.6f })
                    Make(PrimitiveType.Cube, "Lane", new Vector3(x, 0.002f, 0f), new Vector3(0.07f, 0.004f, 60f), new Color(0.78f, 0.62f, 0.2f), 0.2f).SetParent(_root.transform);
                for (int i = 0; i < Count; i++)
                {
                    var s = Make(PrimitiveType.Cube, "Stripe", Vector3.zero, new Vector3(3.2f, 0.004f, 0.09f), new Color(0.55f, 0.56f, 0.6f), 0.2f);
                    s.SetParent(_root.transform);
                    _stripes.Add(s);
                }
            }

            static Transform Make(PrimitiveType type, string name, Vector3 pos, Vector3 scale, Color color, float smooth)
            {
                var o = GameObject.CreatePrimitive(type);
                o.name = name;
                UnityEngine.Object.DestroyImmediate(o.GetComponent<Collider>());
                o.transform.position = pos;
                o.transform.localScale = scale;
                var shader = Shader.Find("Universal Render Pipeline/Lit");
                var m = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
                m.SetColor("_BaseColor", color);
                m.SetFloat("_Smoothness", smooth);
                m.SetFloat("_Metallic", 0f);
                o.GetComponent<Renderer>().sharedMaterial = m;
                return o.transform;
            }

            /// <summary>Stripes spaced so that one cycle moves the ground a whole number of them: the video loops without a jump.</summary>
            public void Prepare(float speed, float cycle)
            {
                _speed = speed;
                float dist = speed * cycle;
                _spacing = dist < 0.2f ? 1f : dist / Mathf.Max(1, Mathf.RoundToInt(dist / 1.0f));
            }

            public void At(float t)
            {
                float length = _spacing * Count;
                for (int i = 0; i < _stripes.Count; i++)
                {
                    float z = (i * _spacing - _speed * t) % length;
                    if (z < 0f) z += length;
                    z -= length * 0.4f;
                    _stripes[i].position = new Vector3(0f, 0.002f, z);
                }
            }

            public void Destroy() => UnityEngine.Object.DestroyImmediate(_root);
        }

        static string Arg(string name)
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }
    }
}
