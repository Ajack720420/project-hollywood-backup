#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ProjectHollywood.Motion;
using ProjectHollywood.Player;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ProjectHollywood.Editor
{
    /// <summary>Rebakes only crouch clips for the playable rigs and captures the actual survivor and hunter meshes.</summary>
    public static class CrouchMotionPass
    {
        private const string Output = ".utmp/CrouchReview";
        private static readonly string[] Keys = { "idle_crouch", "crouch_f", "crouch_b", "crouch_l", "crouch_r" };
        private static readonly string[] ExtraLooks = { "MalikRetailStaff", "MalikShopper", "Nia", "IceSpice", "Aubs", "Jalen" };

        [MenuItem("Tools/Project Hollywood/Rebake Crouch Motion")]
        public static void Bake()
        {
            Directory.CreateDirectory(Output);
            var rigs = new List<MotionBake.RigSpec>(MotionBake.Rigs);
            foreach (string name in ExtraLooks)
                rigs.Add(new MotionBake.RigSpec { name = CC4Survivors.PackName(name), modelPath = CC4Survivors.RigPath(name) });
            MotionBake.BakeSelectedRigs(rigs, Keys, Output + "/bake_report.txt");
        }

        public static void BakeAndPreview()
        {
            Bake();
            Preview();
        }

        public static void CaptureVideoFrames()
        {
            const int width = 1280, height = 720, fps = 30, secondsPerMove = 2;
            const string framesFolder = ".utmp/CrouchReview/CrouchVideoFrames";
            Directory.CreateDirectory(framesFolder);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(.36f, .38f, .42f);
            var light = new GameObject("Crouch demo light").AddComponent<Light>();
            light.type = LightType.Directional; light.intensity = 1.05f; light.shadows = UnityEngine.LightShadows.Soft;
            light.shadowStrength = .7f; light.transform.rotation = Quaternion.Euler(35, 150, 0);
            var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
            floor.transform.localScale = new Vector3(250, 1, 250);
            var floorMaterial = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));
            floorMaterial.color = new Color(.24f, .26f, .3f);
            floor.GetComponent<Renderer>().sharedMaterial = floorMaterial;
            var cam = new GameObject("Crouch demo camera").AddComponent<Camera>();
            cam.fieldOfView = 34; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(.075f, .085f, .11f);
            cam.allowHDR = false; cam.allowMSAA = true;
            var rt = new RenderTexture(width, height, 24) { antiAliasing = 4 };
            cam.targetTexture = rt;
            MotionPack.ClearCache();

            var visual = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(CC4Survivors.VisualPath));
            visual.GetComponent<SurvivorLooks>().Apply(0, true);
            var binding = MotionRigBinding.Bind(visual, MotionPack.Load("CC4MalikRetailStaff"))
                ?? throw new InvalidOperationException("Could not bind the Malik survivor motion pack.");
            var skins = visual.GetComponentsInChildren<SkinnedMeshRenderer>(true)
                .Where(s => s.enabled && s.gameObject.activeInHierarchy && s.sharedMesh != null).ToArray();
            if (skins.Length == 0) throw new InvalidOperationException("Malik has no visible skinned mesh.");
            var baked = new List<(SkinnedMeshRenderer skin, Mesh mesh, GameObject view)>();
            foreach (var skin in skins)
            {
                var mesh = new Mesh { name = "Crouch video baked pose" }; mesh.MarkDynamic();
                var view = new GameObject("Baked crouch video pose", typeof(MeshFilter), typeof(MeshRenderer));
                view.transform.SetParent(skin.transform, false);
                view.GetComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = view.GetComponent<MeshRenderer>();
                renderer.sharedMaterials = skin.sharedMaterials;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                renderer.receiveShadows = true;
                baked.Add((skin, mesh, view));
                skin.enabled = false;
            }
            cam.transform.position = new Vector3(1.72f, 1.64f, 3.18f);
            cam.transform.LookAt(new Vector3(0, .82f, 0));

            int framesPerMove = fps * secondsPerMove;
            var texture = new Texture2D(width, height, TextureFormat.RGB24, false);
            var oldActive = RenderTexture.active;
            try
            {
                for (int row = 0; row < Keys.Length; row++)
                {
                    var clip = binding.pack.Get(Keys[row]) ?? throw new InvalidOperationException("Malik lacks " + Keys[row]);
                    for (int frame = 0; frame < framesPerMove; frame++)
                    {
                        float time = frame / (float)fps;
                        binding.ApplyClip(clip, clip.loop ? time % clip.duration : Mathf.Min(time, clip.duration));
                        foreach (var item in baked) item.skin.BakeMesh(item.mesh);
                        cam.Render();
                        RenderTexture.active = rt;
                        texture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                        texture.Apply(false, false);
                        string framePath = $"{framesFolder}/frame_{row * framesPerMove + frame:D5}.jpg";
                        File.WriteAllBytes(framePath, texture.EncodeToJPG(91));
                    }
                }
            }
            finally
            {
                RenderTexture.active = oldActive;
                cam.targetTexture = null;
                rt.Release();
                UnityEngine.Object.DestroyImmediate(rt);
                UnityEngine.Object.DestroyImmediate(texture);
                foreach (var item in baked) { UnityEngine.Object.DestroyImmediate(item.view); UnityEngine.Object.DestroyImmediate(item.mesh); }
                UnityEngine.Object.DestroyImmediate(visual);
                UnityEngine.Object.DestroyImmediate(floorMaterial);
            }
            File.WriteAllLines(framesFolder + "/moves.txt", Keys);
            File.WriteAllText(framesFolder + "/frames_per_move.txt", framesPerMove.ToString());
            Debug.Log("[CrouchMotionPass] wrote " + (framesPerMove * Keys.Length) + " video frames to " + framesFolder);
        }

        public static void Preview()
        {
            Directory.CreateDirectory(Output);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(.5f, .52f, .56f);
            var light = new GameObject("Preview light").AddComponent<Light>();
            light.type = LightType.Directional; light.intensity = 1.25f; light.transform.rotation = Quaternion.Euler(35, 150, 0);
            var floor = GameObject.CreatePrimitive(PrimitiveType.Plane); floor.transform.localScale = new Vector3(.8f, 1, .8f);
            var cam = new GameObject("Crouch preview camera").AddComponent<Camera>();
            cam.fieldOfView = 33; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(.14f, .15f, .18f);
            var rt = new RenderTexture(300, 370, 24); cam.targetTexture = rt;
            MotionPack.ClearCache();
            foreach (var (name, model, packName, look) in new[]
            {
                ("Nia", CC4Survivors.VisualPath, "CC4Nia", 2),
                ("Malik", CC4Survivors.VisualPath, "CC4MalikRetailStaff", 0),
                ("Hunter", "Assets/_Project/Recovered/Models/OriginalHunter.phmesh", "Hunter", -1)
            })
            {
                var visual = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(model));
                if (look >= 0) visual.GetComponent<SurvivorLooks>().Apply(look, true);
                else
                {
                    visual.transform.localRotation = Quaternion.Euler(0, -90, 0);
                    RecoveredHunterWeights.Ensure(visual);
                    visual.GetComponent<RecoveredHunterWeights>()?.ApplyOrThrow();
                }
                var binding = MotionRigBinding.Bind(visual, MotionPack.Load(packName)) ?? throw new InvalidOperationException("Could not bind " + name);
                // Unity may reuse a skinned pose across multiple Camera.Render calls in one editor frame. Bake the mesh
                // after each pose so every preview tile actually shows that sample, rather than the first one repeated.
                var skins = visual.GetComponentsInChildren<SkinnedMeshRenderer>(true)
                    .Where(s => s.enabled && s.gameObject.activeInHierarchy && s.sharedMesh != null).ToArray();
                if (skins.Length == 0) throw new InvalidOperationException("No visible skin for " + name);
                var baked = new List<(SkinnedMeshRenderer skin, Mesh mesh, GameObject view)>();
                foreach (var skin in skins)
                {
                    var mesh = new Mesh();
                    var view = new GameObject("Baked pose", typeof(MeshFilter), typeof(MeshRenderer));
                    view.transform.SetParent(skin.transform, false);
                    view.GetComponent<MeshFilter>().sharedMesh = mesh;
                    view.GetComponent<MeshRenderer>().sharedMaterials = skin.sharedMaterials;
                    baked.Add((skin, mesh, view));
                    skin.enabled = false;
                }
                var sheet = new Texture2D(1200, 370 * Keys.Length, TextureFormat.RGB24, false);
                var tile = new Texture2D(300, 370, TextureFormat.RGB24, false);
                for (int row = 0; row < Keys.Length; row++)
                {
                    var clip = binding.pack.Get(Keys[row]) ?? throw new InvalidOperationException(name + " lacks " + Keys[row]);
                    for (int frame = 0; frame < 4; frame++)
                    {
                        binding.ApplyClip(clip, clip.duration * frame / 4f);
                        foreach (var item in baked) item.skin.BakeMesh(item.mesh);
                        cam.transform.position = frame % 2 == 0 ? new Vector3(2.4f, 1.35f, 3.8f) : new Vector3(4.3f, 1.35f, .4f);
                        cam.transform.LookAt(new Vector3(0, .8f, 0));
                        cam.Render(); RenderTexture.active = rt;
                        tile.ReadPixels(new Rect(0, 0, 300, 370), 0, 0); tile.Apply(); RenderTexture.active = null;
                        sheet.SetPixels(frame * 300, (Keys.Length - row - 1) * 370, 300, 370, tile.GetPixels());
                    }
                }
                sheet.Apply(); File.WriteAllBytes($"{Output}/{name}.png", sheet.EncodeToPNG());
                foreach (var item in baked) { UnityEngine.Object.DestroyImmediate(item.view); UnityEngine.Object.DestroyImmediate(item.mesh); }
                UnityEngine.Object.DestroyImmediate(tile); UnityEngine.Object.DestroyImmediate(sheet); UnityEngine.Object.DestroyImmediate(visual);
            }
            File.WriteAllLines(Output + "/rows.txt", Keys);
            Debug.Log("[CrouchMotionPass] preview saved to " + Output);
        }
    }
}
#endif
