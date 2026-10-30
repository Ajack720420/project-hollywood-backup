#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor.NeighborhoodArt
{
    public static partial class DetroitVisualPolish
    {
        public const string ScenePath = "Assets/_Project/Scenes/DetroitNeighborhood.unity";
        public const string RootName = "27 Detroit neighborhood visual polish — streets and yards";
        public const string Output = "Recordings/Detroit_VisualPolish_2026-10-29";

        [MenuItem("ProjectHollywood/Detroit/Capture neighborhood prop survey")]
        public static void Survey()
        {
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            Directory.CreateDirectory(Output);
            if (!File.Exists(Output + "/DetroitNeighborhood.before.unity"))
                File.Copy(ScenePath, Output + "/DetroitNeighborhood.before.unity");
            Inventory("before"); Capture("before");
        }

        public static void CaptureSaved()
        {
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            Inventory("after"); Capture("after");
        }

        public static void InspectSaved()
        {
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            Capture("inspection-before", true);
        }

        static string PathOf(Transform t)
        { string p = t.name; while (t.parent) { t = t.parent; p = t.name + "/" + p; } return p; }

        static bool Visible(Renderer r) => r.enabled && r.gameObject.activeInHierarchy && !r.forceRenderingOff
            && r.shadowCastingMode != ShadowCastingMode.ShadowsOnly;

        internal static long VisibleTriangles() => Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None)
            .Where(Visible).Sum(r =>
            {
                var f=r.GetComponent<MeshFilter>();if(!f||!f.sharedMesh) return 0L;
                // Reading .triangles copies every index into managed memory (hundreds of MB for
                // this map). Counting its stored submesh ranges also works for non-readable meshes.
                var mesh=f.sharedMesh;long indices=0;for(int sub=0;sub<mesh.subMeshCount;sub++) indices+=(long)mesh.GetIndexCount(sub);
                return indices/3;
            });

        internal static void Inventory(string label, string outputFolder = null)
        {
            string output = outputFolder ?? Output;
            var rows = new List<string> { "path\tmesh\tasset\tvisible\tposition\trotation\tscale\tboundsCentre\tboundsSize\tmaterials" };
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var f = r.GetComponent<MeshFilter>(); if (!f || !f.sharedMesh) continue;
                var t = r.transform; var mesh = f.sharedMesh;
                rows.Add($"{PathOf(t)}\t{mesh.name}\t{AssetDatabase.GetAssetPath(mesh)}\t{Visible(r)}\t{t.position:F3}\t{t.eulerAngles:F2}\t{t.lossyScale:F3}\t{r.bounds.center:F3}\t{r.bounds.size:F3}\t{string.Join(";", r.sharedMaterials.Select(m => m ? AssetDatabase.GetAssetPath(m) : "MISSING"))}");
            }
            File.WriteAllLines(output + "/" + label + "-renderers.tsv", rows);
            var roots = new List<string>();
            foreach (var root in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects())
            {
                roots.Add(root.name);
                foreach (Transform child in root.transform)
                {
                    var rr = child.GetComponentsInChildren<Renderer>().Where(Visible).ToArray(); if (rr.Length == 0) continue;
                    var b = rr[0].bounds; foreach (var r in rr.Skip(1)) b.Encapsulate(r.bounds);
                    roots.Add($"    {child.name} | {b.center:F2} | {b.size:F2} | {rr.Length} renderers");
                }
            }
            roots.Add($"Visible triangles {VisibleTriangles():N0}");
            File.WriteAllLines(output + "/" + label + "-roots.txt", roots);
        }

        static void Capture(string label, bool inspection = false)
        {
            string dir = Output + "/" + label; Directory.CreateDirectory(dir);
            var go = new GameObject("Temporary Detroit visual review camera"); var cam = go.AddComponent<Camera>();
            cam.fieldOfView = 62; cam.nearClipPlane = .055f; cam.farClipPlane = 450;
            cam.allowHDR = true; cam.useOcclusionCulling = false; cam.clearFlags = CameraClearFlags.Skybox;
            var data = go.AddComponent<UniversalAdditionalCameraData>(); data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            var mode = RenderSettings.ambientMode; var ambient = RenderSettings.ambientLight;
            var fog = RenderSettings.fog; GameObject inspectionLight = null;
            if (inspection)
            {
                RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(.34f,.36f,.40f);
                RenderSettings.fog = false;
                inspectionLight = new GameObject("Temporary neutral inspection light");
                var light = inspectionLight.AddComponent<Light>(); light.type = LightType.Directional; light.intensity = .9f;
                light.shadows = LightShadows.Soft; inspectionLight.transform.rotation = Quaternion.Euler(46,-34,0);
            }
            var shots = new List<(string,Vector3,Vector3)> {
                ("01_main_street", new Vector3(-39,1.8f,-2), new Vector3(12,2,9)),
                ("02_north_houses", new Vector3(-17,1.8f,5), new Vector3(-29,2.3f,18)),
                ("03_south_houses", new Vector3(9,1.8f,-6), new Vector3(-6,2.3f,-21)),
                ("04_community_garden", new Vector3(-39,1.8f,43.8f), new Vector3(-24,1.2f,48)),
                ("05_court", new Vector3(16,1.8f,-43.5f), new Vector3(28,1.4f,-48.2f)),
                ("06_backyards", new Vector3(-39,1.8f,34), new Vector3(-25,1.2f,29.5f)),
                ("07_trail_rest", new Vector3(-49,1.8f,-2), new Vector3(-44,1.3f,3)),
                ("08_restaurant", new Vector3(50.5f,2,5), new Vector3(65,1.8f,20)),
                ("09_shops", new Vector3(52.5f,2,-5), new Vector3(76,2.5f,-23)),
                ("10_loading_court", new Vector3(104,2,-14), new Vector3(89,1.4f,-29)),
                ("11_club_approach", new Vector3(40,1.8f,52), new Vector3(13,4,74)),
                ("12_district_overview", new Vector3(-76,95,-95), new Vector3(25,0,32)),
                ("13_picnic_table", new Vector3(17,1.8f,-30), new Vector3(14,.6f,-33)),
                ("14_house_utility", new Vector3(20,1.8f,-25), new Vector3(18,1,-28)),
                ("15_yard_garden", new Vector3(-23,1.8f,25), new Vector3(-26,.5f,28.5f)),
                ("16_yard_play", new Vector3(-2,1.8f,32), new Vector3(-6,.7f,29)),
            };
            foreach(var pair in new[]{("DHB_ACCondenser","17_condenser_detail"),("DHB_Meter_Gas","18_gas_meter_detail"),("DHB_Meter_Electric","19_electric_meter_detail"),("DHB_Awning_Door_W160","20_awning_detail"),("DHB_Porch_Swing","21_porch_swing_detail")})
            {
                var source=Object.FindObjectsByType<MeshFilter>().Where(f=>f.sharedMesh && f.sharedMesh.name==pair.Item1)
                    .OrderBy(f=>PathOf(f.transform),StringComparer.Ordinal).FirstOrDefault();
                if(!source) continue;
                var b=source.sharedMesh.bounds;
                var camera=b.center+V(b.size.x*.70f,.35f,Mathf.Max(1f,b.size.z*1.05f));
                if(pair.Item1=="DHB_Porch_Swing") camera=b.center+V(b.size.x*.55f,.3f,-1.55f);
                shots.Add((pair.Item2,source.transform.TransformPoint(camera),source.transform.TransformPoint(b.center)));
                if(pair.Item1=="DHB_ACCondenser")
                    shots.Add(("22_condenser_fan_guard",source.transform.TransformPoint(b.center+V(.75f,1.40f,1.35f)),source.transform.TransformPoint(b.center+V(0,.35f,0))));
            }
            try
            {
                foreach (var shot in shots)
                {
                    cam.transform.position = shot.Item2; cam.transform.LookAt(shot.Item3);
                    Render(cam, dir + "/" + shot.Item1 + ".png");
                }
            }
            finally
            {
                RenderSettings.ambientMode = mode; RenderSettings.ambientLight = ambient; RenderSettings.fog = fog;
                if (inspectionLight) Object.DestroyImmediate(inspectionLight); Object.DestroyImmediate(go);
            }
            Debug.Log("[DetroitVisualPolish] Captured " + label);
        }

        internal static void Render(Camera cam, string path)
        {
            var hdr = new RenderTexture(1600,900,24,RenderTextureFormat.DefaultHDR);
            var ldr = RenderTexture.GetTemporary(1600,900,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
            var previous = RenderTexture.active; cam.targetTexture = hdr;
            var picture = new Texture2D(1600,900,TextureFormat.RGB24,false);
            try
            {
                for (int i=0;i<3;i++) RenderPipeline.SubmitRenderRequest(cam,new RenderPipeline.StandardRequest {destination=hdr});
                Graphics.Blit(hdr,ldr); RenderTexture.active=ldr;
                picture.ReadPixels(new Rect(0,0,1600,900),0,0); picture.Apply();
                File.WriteAllBytes(path,picture.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active=previous; cam.targetTexture=null;
                RenderTexture.ReleaseTemporary(ldr); hdr.Release(); Object.DestroyImmediate(hdr); Object.DestroyImmediate(picture);
            }
        }
    }
}
#endif
