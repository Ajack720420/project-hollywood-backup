#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using ProjectHollywood.Motion;
using ProjectHollywood.Player;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor
{
    public static partial class NpcWardrobeStyling
    {
        public const string Root = "Assets/_Project/Characters/Wardrobe20261116";
        private const string Output = ".utmp/NpcWardrobe";
        private static readonly (string key, string path, string pack)[] Npcs = {
            ("MalikRetailStaff", CC4Survivors.RigPath("MalikRetailStaff"), "CC4MalikRetailStaff"),
            ("MalikShopper", CC4Survivors.RigPath("MalikShopper"), "CC4MalikShopper"),
            ("Aubs", CC4Survivors.RigPath("Aubs"), "CC4Aubs"),
            ("Jalen", CC4Survivors.RigPath("Jalen"), "CC4Jalen"),
            ("ImaniClubDancer", NpcCastIntegration.VisualPath("Imani_ClubDancer_LODGroup"), NpcCastIntegration.PackName("Imani_ClubDancer_LODGroup")),
            ("ImaniShopper", NpcCastIntegration.VisualPath("Imani_Shopper"), NpcCastIntegration.PackName("Imani_Shopper")),
            ("LuciaClubDancerV2", NpcCastIntegration.VisualPath("Lucia_ClubDancer_V2"), NpcCastIntegration.PackName("Lucia_ClubDancer_V2")),
            ("MadisonClubDancerV1", NpcCastIntegration.VisualPath("Madison_ClubDancer_V1"), NpcCastIntegration.PackName("Madison_ClubDancer_V1")),
            ("NadiaFastFoodStaff", NpcCastIntegration.VisualPath("Nadia_FastFoodStaff"), NpcCastIntegration.PackName("Nadia_FastFoodStaff")),
            ("NadiaRetailStaff", NpcCastIntegration.VisualPath("Nadia_RetailStaff"), NpcCastIntegration.PackName("Nadia_RetailStaff")),
            ("SoraClubDancerV2", NpcCastIntegration.VisualPath("Sora_ClubDancer_V2"), NpcCastIntegration.PackName("Sora_ClubDancer_V2"))
        };

        public static void AuditAndCapture()
        {
            Directory.CreateDirectory(Output + "/before");
            var report = new StringBuilder();
            foreach (var npc in Npcs)
            {
                var root = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(npc.path));
                try
                {
                    Audit(root, npc.key, report);
                    Capture(root, npc.pack, Output + "/before/npc_" + npc.key + ".png");
                }
                finally { Object.DestroyImmediate(root); }
            }
            var visual = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(CC4Survivors.VisualPath));
            try
            {
                var looks = visual.GetComponent<SurvivorLooks>();
                for (int i = 0; i < looks.Count; i++)
                {
                    looks.Apply(i, true);
                    Audit(looks.Active.group, looks.Active.key, report);
                    Capture(visual, looks.PackName, Output + "/before/player_" + looks.Active.key + ".png", looks.Active.lod0);
                }
            }
            finally { Object.DestroyImmediate(visual); }
            File.WriteAllText(Output + "/materials-before.txt", report.ToString());
            Debug.Log("[NpcWardrobe] Audited and captured the active NPC templates and playable roster.");
        }

        private static void Audit(GameObject root, string key, StringBuilder report)
        {
            report.AppendLine("CHARACTER " + key);
            foreach (var renderer in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                report.AppendLine("  MESH " + renderer.name);
                foreach (var mat in renderer.sharedMaterials)
                    if (mat) report.AppendLine($"    {AssetDatabase.GetAssetPath(mat)} | base={mat.mainTexture?.name} | color={mat.color} | shader={mat.shader.name}");
            }
        }

        private static void Capture(GameObject root, string packName, string path, Renderer[] chosen = null)
        {
            var pack = MotionPack.Load(packName);
            var rig = MotionRigBinding.Bind(root, pack);
            if (rig == null || pack.Get("idle") == null) throw new InvalidOperationException("Cannot preview " + path + " with " + packName);
            rig.ApplyClip(pack.Get("idle"), 0f);
            var all = root.GetComponentsInChildren<Renderer>(true);
            if (chosen == null)
            {
                var lod = root.GetComponentInChildren<LODGroup>();
                chosen = lod && lod.GetLODs().Length > 0 ? lod.GetLODs()[0].renderers : all;
            }
            var baked = new List<GameObject>(); var meshes = new List<Mesh>();
            foreach (var renderer in chosen.OfType<SkinnedMeshRenderer>().Where(r => r && r.gameObject.activeInHierarchy))
            {
                var mesh = new Mesh(); renderer.BakeMesh(mesh); meshes.Add(mesh);
                var go = new GameObject("Wardrobe review " + renderer.name); go.transform.SetParent(renderer.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh; go.AddComponent<MeshRenderer>().sharedMaterials = renderer.sharedMaterials;
                baked.Add(go);
            }
            foreach (var renderer in all) renderer.enabled = false;
            RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(.55f, .55f, .57f);
            var light = new GameObject("Wardrobe key").AddComponent<Light>(); light.type = LightType.Directional;
            light.intensity = 1.2f; light.transform.rotation = Quaternion.Euler(30, 150, 0);
            var camera = new GameObject("Wardrobe camera").AddComponent<Camera>(); camera.fieldOfView = 32;
            camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.12f, .13f, .16f);
            camera.transform.position = new Vector3(.35f, 1.05f, 4.2f); camera.transform.LookAt(new Vector3(0, .95f, 0));
            var target = new RenderTexture(360, 600, 24); camera.targetTexture = target;
            bool oldAsync = ShaderUtil.allowAsyncCompilation; ShaderUtil.allowAsyncCompilation = false;
            try
            {
                camera.Render(); camera.Render(); RenderTexture.active = target;
                var shot = new Texture2D(360, 600, TextureFormat.RGB24, false);
                shot.ReadPixels(new Rect(0, 0, 360, 600), 0, 0); shot.Apply(); File.WriteAllBytes(path, shot.EncodeToPNG()); Object.DestroyImmediate(shot);
            }
            finally
            {
                ShaderUtil.allowAsyncCompilation = oldAsync; camera.targetTexture = null; RenderTexture.active = null;
                Object.DestroyImmediate(camera.gameObject); Object.DestroyImmediate(light.gameObject); Object.DestroyImmediate(target);
                foreach (var go in baked) Object.DestroyImmediate(go); foreach (var mesh in meshes) Object.DestroyImmediate(mesh);
                foreach (var renderer in all) if (renderer) renderer.enabled = true;
            }
        }
    }
}
#endif
