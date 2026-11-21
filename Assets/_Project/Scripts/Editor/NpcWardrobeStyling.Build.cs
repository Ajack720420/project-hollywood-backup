#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using ProjectHollywood.Player;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor
{
    public static partial class NpcWardrobeStyling
    {
        private const string StyledSource = Root + "/Source/ImaniShopper_Styled.fbx";
        private const string PlayerCandidate = Root + "/SurvivorVisual.prefab";
        private static string NpcCandidate(string key) => Root + "/Prefabs/" + key + ".prefab";
        private static string Safe(string text) => string.Concat(text.Select(c => char.IsLetterOrDigit(c) || c == '_' ? c : '_'));

        public static void BuildAndReview()
        {
            Directory.CreateDirectory(Root + "/Materials"); Directory.CreateDirectory(Root + "/Textures"); Directory.CreateDirectory(Root + "/Prefabs");
            Directory.CreateDirectory(Output + "/after"); Directory.CreateDirectory(Output + "/backups");
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            ConfigureSource();
            var report = new StringBuilder();
            foreach (var npc in Npcs)
            {
                var root = PrefabUtility.LoadPrefabContents(npc.path);
                try
                {
                    if (npc.key == "ImaniShopper") FitNewImaniClothes(root, report);
                    Style(root, npc.key, report);
                    PrefabUtility.SaveAsPrefabAsset(root, NpcCandidate(npc.key));
                }
                finally { PrefabUtility.UnloadPrefabContents(root); }
                var review = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(NpcCandidate(npc.key)));
                try { Capture(review, npc.pack, Output + "/after/npc_" + npc.key + ".png"); }
                finally { Object.DestroyImmediate(review); }
            }
            var player = PrefabUtility.LoadPrefabContents(CC4Survivors.VisualPath);
            try
            {
                var looks = player.GetComponent<SurvivorLooks>();
                foreach (var look in looks.looks)
                {
                    Style(look.group, look.key, report);
                    look.lod0 = look.lod0.Where(r => r).ToArray(); look.lod1 = look.lod1.Where(r => r).ToArray(); look.lod2 = look.lod2.Where(r => r).ToArray();
                }
                looks.Apply(0, true); PrefabUtility.SaveAsPrefabAsset(player, PlayerCandidate);
            }
            finally { PrefabUtility.UnloadPrefabContents(player); }
            AssetDatabase.SaveAssets();
            var visual = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(PlayerCandidate));
            try
            {
                var looks = visual.GetComponent<SurvivorLooks>();
                for (int i = 0; i < looks.Count; i++)
                {
                    looks.Apply(i, true); Capture(visual, looks.PackName, Output + "/after/player_" + looks.Active.key + ".png", looks.Active.lod0);
                }
            }
            finally { Object.DestroyImmediate(visual); }
            File.WriteAllText(Output + "/styling-report.txt", report.ToString());
            Debug.Log("[NpcWardrobe] Prepared coordinated outfits for all active NPC templates and the playable roster.");
        }

        private static void ConfigureSource()
        {
            var model = AssetImporter.GetAtPath(StyledSource) as ModelImporter;
            if (!model) throw new FileNotFoundException("Styled model did not import", StyledSource);
            if (model.importBlendShapes || model.importAnimation || model.optimizeGameObjects || model.animationType != ModelImporterAnimationType.Generic)
            {
                model.animationType = ModelImporterAnimationType.Generic; model.avatarSetup = ModelImporterAvatarSetup.NoAvatar;
                model.importAnimation = false; model.importBlendShapes = false; model.optimizeGameObjects = false;
                model.importCameras = false; model.importLights = false;
                model.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription; model.SaveAndReimport();
            }
            foreach (var path in Directory.GetFiles(Root + "/Source", "*", SearchOption.AllDirectories))
            {
                if (!(AssetImporter.GetAtPath(path.Replace('\\','/')) is TextureImporter texture)) continue;
                string lower=path.ToLowerInvariant(); bool normal=lower.Contains("normal");
                bool linear=normal || lower.Contains("roughness") || lower.Contains("metallic") || lower.EndsWith("_ao.png");
                if (texture.maxTextureSize == 1024 && texture.sRGBTexture == !linear && (!normal || texture.textureType == TextureImporterType.NormalMap)) continue;
                texture.maxTextureSize=1024; texture.textureCompression=TextureImporterCompression.Compressed;
                texture.sRGBTexture=!linear; if(normal) texture.textureType=TextureImporterType.NormalMap; texture.SaveAndReimport();
            }
        }

        private static void FitNewImaniClothes(GameObject target, StringBuilder report)
        {
            var sourceAsset = AssetDatabase.LoadAssetAtPath<GameObject>(StyledSource);
            if (!sourceAsset) throw new FileNotFoundException("The downloaded outfit export is missing", StyledSource);
            var source = Object.Instantiate(sourceAsset);
            try
            {
                var rename = CC4Survivors.BoneNames();
                foreach (var t in source.GetComponentsInChildren<Transform>(true)) if (rename.TryGetValue(t.name, out var name)) t.name = name;
                var bones = target.GetComponentsInChildren<Transform>(true).GroupBy(t => t.name).ToDictionary(g => g.Key, g => g.First());
                var sourceClothes = source.GetComponentsInChildren<SkinnedMeshRenderer>(true).Where(r => r.name == "Top" || r.name == "Pants" || r.name == "Trainer").ToArray();
                if (sourceClothes.Length != 3) throw new InvalidOperationException("Expected the new top, cargo trousers and trainers; found " + string.Join(",", source.GetComponentsInChildren<SkinnedMeshRenderer>(true).Select(r=>r.name)));
                foreach (var old in target.GetComponentsInChildren<SkinnedMeshRenderer>(true).Where(r => r.name == "Basic_T_shirts" || r.name == "Slim_fit_pants" || r.name == "Canvas_shoes").ToArray()) Object.DestroyImmediate(old.gameObject);
                foreach (var r in sourceClothes)
                {
                    var go = new GameObject(r.name); go.transform.SetParent(target.transform, false);
                    go.transform.localPosition = source.transform.InverseTransformPoint(r.transform.position);
                    go.transform.localRotation = Quaternion.Inverse(source.transform.rotation) * r.transform.rotation; go.transform.localScale = r.transform.lossyScale;
                    var copy = go.AddComponent<SkinnedMeshRenderer>(); copy.sharedMesh = r.sharedMesh;
                    copy.bones = r.bones.Select(b => bones.TryGetValue(b.name, out var mapped) ? mapped : throw new InvalidOperationException("Missing outfit bone " + b.name)).ToArray();
                    copy.rootBone = r.rootBone ? bones[r.rootBone.name] : null; copy.localBounds = r.localBounds;
                    copy.sharedMaterials = r.sharedMaterials.Select(m => ConvertGarment(m)).ToArray();
                    report.AppendLine("ImaniShopper: fitted downloaded " + r.name);
                }
            }
            finally { Object.DestroyImmediate(source); }
        }

        private static Material ConvertGarment(Material source)
        {
            string path = Root + "/Materials/Downloaded_" + Safe(source.name) + ".mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!mat) { mat = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(mat, path); }
            mat.SetTexture("_BaseMap", source.mainTexture); mat.SetColor("_BaseColor", Color.white);
            if (!source.mainTexture) throw new InvalidOperationException("The downloaded garment is missing its base texture: " + source.name);
            var normal = source.HasProperty("_BumpMap") ? source.GetTexture("_BumpMap") : null;
            mat.SetTexture("_BumpMap", normal); if (normal) mat.EnableKeyword("_NORMALMAP");
            mat.SetFloat("_Smoothness", .22f); mat.SetFloat("_Metallic", 0f); EditorUtility.SetDirty(mat); return mat;
        }

        private static void Style(GameObject root, string key, StringBuilder report)
        {
            var renderers = root.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            bool trousers = renderers.Any(r => r.name.IndexOf("pants", StringComparison.OrdinalIgnoreCase) >= 0 || r.name.IndexOf("jeans", StringComparison.OrdinalIgnoreCase) >= 0 || r.name.IndexOf("shorts", StringComparison.OrdinalIgnoreCase) >= 0);
            bool coveredChest = renderers.Any(r => r.name.IndexOf("shirt", StringComparison.OrdinalIgnoreCase) >= 0 || r.name.EndsWith("Dress", StringComparison.OrdinalIgnoreCase) || r.name == "Top");
            var removed = new HashSet<Renderer>();
            foreach (var r in renderers)
            {
                bool bottom = r.name.EndsWith("Underwear_Bottoms", StringComparison.OrdinalIgnoreCase) || r.name.EndsWith("Boxers", StringComparison.OrdinalIgnoreCase);
                if ((trousers && bottom) || (coveredChest && r.name.EndsWith("Bra", StringComparison.OrdinalIgnoreCase))) removed.Add(r);
            }
            foreach (var lod in root.GetComponentsInChildren<LODGroup>(true))
            {
                var levels = lod.GetLODs();
                for (int i = 0; i < levels.Length; i++) levels[i].renderers = levels[i].renderers.Where(r => !removed.Contains(r)).ToArray();
                lod.SetLODs(levels);
            }
            foreach (var r in removed) { report.AppendLine(key + ": removed covered " + r.name); Object.DestroyImmediate(r.gameObject); }
            foreach (var r in renderers.Where(r => r))
            {
                r.sharedMaterials = r.sharedMaterials.Select(m => StyledMaterial(key, r, m)).ToArray();
            }
        }

        private static Material StyledMaterial(string key, SkinnedMeshRenderer renderer, Material source)
        {
            if (!source) throw new InvalidOperationException("Missing material on " + key + "/" + renderer.name);
            string name = source.name.ToLowerInvariant(); string mesh = renderer.name.ToLowerInvariant();
            Color? solid = null; string recolor = null;
            bool eyeOverlay = mesh.Contains("eyeocclusion") || mesh.Contains("tearline");
            bool badSkinNormal = key == "ImaniShopper" && name.Contains("std_skin");
            if (key == "NadiaFastFoodStaff") { if (mesh.Contains("t_shirt")) solid = new Color(.30f,.065f,.095f); else if (mesh.Contains("pants")) solid = new Color(.10f,.115f,.13f); else if (mesh.Contains("shoes")) recolor = "neutral"; }
            if (key == "NadiaRetailStaff") { if (mesh.Contains("t_shirt")) solid = new Color(.055f,.095f,.15f); else if (mesh.Contains("pants")) solid = new Color(.47f,.43f,.35f); }
            if (key == "SoraClubDancerV2") { if (mesh.Contains("crop_t")) solid = new Color(.86f,.81f,.71f); else if (mesh.Contains("skirt")) solid = new Color(.235f,.075f,.14f); else if (mesh.Contains("heels")) solid = new Color(.11f,.075f,.09f); }
            if (key == "Darius_Cole_OutfitV2") { if (mesh.Contains("basic_t")) solid = new Color(.69f,.65f,.56f); else if (mesh.Contains("pants")) solid = new Color(.09f,.105f,.125f); }
            if (key == "Andre_Kincaid_OutfitV2") { if (mesh.Contains("fit_shirt")) solid = new Color(.15f,.22f,.29f); else if (mesh.Contains("pants")) solid = new Color(.095f,.105f,.12f); else if (mesh.Contains("sneaker")) recolor = "neutral"; }
            if (key == "Maya_Brooks" && mesh.Contains("canvas_shoes")) recolor = "neutral";
            if (key == "Jalen") recolor = "jalen";
            if (key == "ImaniShopper") { if (mesh == "top") solid = new Color(.36f,.19f,.105f); else if (mesh == "pants") solid = new Color(.095f,.115f,.09f); else if (mesh == "trainer") recolor = "earth"; }
            if (!solid.HasValue && recolor == null && !eyeOverlay && !badSkinNormal) return source;
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(source, out string guid, out long localId);
            string folder = Root + "/Materials/" + key; Directory.CreateDirectory(folder);
            string path = folder + "/" + Safe(source.name) + "_" + guid.Substring(0, 8) + "_" + localId + ".mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!mat) { mat = new Material(source); AssetDatabase.CreateAsset(mat, path); } else EditorUtility.CopySerialized(source, mat);
            if (solid.HasValue)
            {
                mat.SetTexture("_BaseMap", null); mat.SetColor("_BaseColor", solid.Value); mat.SetFloat("_Smoothness", mesh.Contains("heels") ? .34f : .20f);
                mat.SetTexture("_MetallicGlossMap", null); mat.DisableKeyword("_METALLICSPECGLOSSMAP"); mat.SetFloat("_Metallic", 0f);
            }
            if (recolor != null) { mat.SetTexture("_BaseMap", RecolorTexture(source.mainTexture, key, source.name, recolor, renderer)); mat.SetColor("_BaseColor", Color.white); }
            if (badSkinNormal) { mat.SetTexture("_BumpMap", null); mat.DisableKeyword("_NORMALMAP"); }
            if (eyeOverlay)
            {
                var color = mat.GetColor("_BaseColor"); color.a = 0; mat.SetColor("_BaseColor", color);
                mat.SetFloat("_Surface", 1f); mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                mat.SetFloat("_ZWrite", 0); mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); mat.renderQueue = (int)RenderQueue.Transparent;
            }
            EditorUtility.SetDirty(mat); return mat;
        }

        private static Texture RecolorTexture(Texture source, string key, string name, string mode, SkinnedMeshRenderer renderer)
        {
            if (!source) throw new InvalidOperationException("Missing clothing texture: " + key + "/" + name);
            string path = Root + "/Textures/" + Safe(key + "_" + name + "_" + mode) + ".png";
            var rt = RenderTexture.GetTemporary(source.width, source.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var oldActive = RenderTexture.active; Graphics.Blit(source, rt); RenderTexture.active = rt;
            var tex = new Texture2D(source.width, source.height, TextureFormat.RGBA32, false); tex.ReadPixels(new Rect(0,0,source.width,source.height),0,0); tex.Apply();
            RenderTexture.active = oldActive; RenderTexture.ReleaseTemporary(rt);
            var pixels = tex.GetPixels32(); bool[] mask = mode == "jalen" ? ShirtUvMask(renderer, tex.width, tex.height) : null;
            for (int i = 0; i < pixels.Length; i++)
            {
                if (mask != null && !mask[i]) continue;
                Color c = pixels[i]; Color.RGBToHSV(c, out float h, out float s, out float v);
                if (s < (mode == "jalen" ? .35f : .22f)) continue;
                if (mode == "jalen" && !(h < .035f || h > .97f || (h > .52f && h < .76f))) continue;
                var neutral = mode == "earth" ? new Color(.48f,.40f,.30f) : new Color(.15f,.17f,.19f);
                var next = neutral * (.55f + .6f * v); next.a = c.a; pixels[i] = next;
            }
            tex.SetPixels32(pixels); tex.Apply(); File.WriteAllBytes(path, tex.EncodeToPNG()); Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport); return AssetDatabase.LoadAssetAtPath<Texture>(path);
        }

        private static bool[] ShirtUvMask(SkinnedMeshRenderer renderer, int width, int height)
        {
            var baked = new Mesh(); renderer.BakeMesh(baked); var vertices = baked.vertices; var uv = renderer.sharedMesh.uv;
            var mask = new bool[width * height]; float min = vertices.Min(v=>v.y), max=vertices.Max(v=>v.y); float span=max-min;
            foreach (int sub in Enumerable.Range(0, renderer.sharedMesh.subMeshCount))
            {
                var triangles=renderer.sharedMesh.GetTriangles(sub);
                for(int i=0;i<triangles.Length;i+=3)
                {
                    int a=triangles[i],b=triangles[i+1],c=triangles[i+2]; float y=(vertices[a].y+vertices[b].y+vertices[c].y)/3f;
                    if(y<min+span*.51f || y>min+span*.82f) continue;
                    Vector2 p=Vector2.Scale(uv[a],new Vector2(width-1,height-1)),q=Vector2.Scale(uv[b],new Vector2(width-1,height-1)),r=Vector2.Scale(uv[c],new Vector2(width-1,height-1));
                    float Cross(Vector2 u,Vector2 v)=>u.x*v.y-u.y*v.x;
                    float area=Cross(q-p,r-p); if(Mathf.Abs(area)<.001f)continue;
                    int x0=Mathf.Clamp(Mathf.FloorToInt(Mathf.Min(p.x,q.x,r.x)),0,width-1),x1=Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(p.x,q.x,r.x)),0,width-1);
                    int y0=Mathf.Clamp(Mathf.FloorToInt(Mathf.Min(p.y,q.y,r.y)),0,height-1),y1=Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(p.y,q.y,r.y)),0,height-1);
                    for(int py=y0;py<=y1;py++)for(int px=x0;px<=x1;px++) {var t=new Vector2(px,py);float u=Cross(q-t,r-t)/area,v=Cross(r-t,p-t)/area;if(u>=0 && v>=0 && u+v<=1)mask[py*width+px]=true;}
                }
            }
            Object.DestroyImmediate(baked); return mask;
        }
    }
}
#endif
