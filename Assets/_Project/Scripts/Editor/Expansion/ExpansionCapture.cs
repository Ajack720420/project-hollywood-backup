#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectHollywood.Editor.Expansion
{
    // Orthographic plan slices and perspective views for layout review.
    public static class ExpansionCapture
    {
        public const string Output = "Recordings/ExpansionStudy/Captures";

        public static void Plan(string file, Vector2 min, Vector2 max, float sliceTop, float sliceBottom, int pixelsPerMetre = 8, bool flatLight = true, float gridStep = 10)
        {
            Directory.CreateDirectory(Output);
            var go = new GameObject("Plan capture camera");
            var cam = go.AddComponent<Camera>();
            cam.orthographic = true;
            float w = max.x - min.x, h = max.y - min.y;
            cam.orthographicSize = h * .5f; cam.aspect = w / h;
            go.transform.position = new Vector3((min.x + max.x) * .5f, 400, (min.y + max.y) * .5f);
            go.transform.rotation = Quaternion.Euler(90, 0, 0);
            cam.nearClipPlane = 400 - sliceTop; cam.farClipPlane = 400 - sliceBottom;
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(.05f, .05f, .07f);
            Light key = null;
            var oldAmbient = RenderSettings.ambientLight; var oldMode = RenderSettings.ambientMode; bool oldFog = RenderSettings.fog;
            if (flatLight)
            {
                RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(.75f, .75f, .75f); RenderSettings.fog = false;
                key = new GameObject("Plan key").AddComponent<Light>(); key.type = LightType.Directional; key.intensity = 1.1f;
                key.transform.rotation = Quaternion.Euler(70, 30, 0); key.shadows = LightShadows.None;
            }
            Render(cam, file, Mathf.Clamp((int)(w * pixelsPerMetre), 256, 8192), Mathf.Clamp((int)(h * pixelsPerMetre), 256, 8192), tex => Grid(tex, min, max, gridStep));
            if (key) Object.DestroyImmediate(key.gameObject);
            RenderSettings.ambientLight = oldAmbient; RenderSettings.ambientMode = oldMode; RenderSettings.fog = oldFog;
            Object.DestroyImmediate(go);
        }

        public static void View(string file, Vector3 from, Vector3 to, float fov = 60, int width = 1600, int height = 900, float far = 400)
        {
            Directory.CreateDirectory(Output);
            var go = new GameObject("View capture camera");
            var cam = go.AddComponent<Camera>();
            cam.fieldOfView = fov; cam.nearClipPlane = .05f; cam.farClipPlane = far;
            go.transform.position = from; go.transform.LookAt(to);
            var main = Camera.main;
            if (main) { cam.clearFlags = main.clearFlags; cam.backgroundColor = main.backgroundColor; }
            var data = go.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            data.renderPostProcessing = true;
            Render(cam, file, width, height);
            Object.DestroyImmediate(go);
        }

        // World grid: blue every gridStep metres, red on the axes, a brighter line every 50 m.
        static void Grid(Texture2D tex, Vector2 min, Vector2 max, float step)
        {
            if (step <= 0) return;
            int W = tex.width, H = tex.height;
            for (float x = Mathf.Ceil(min.x / step) * step; x < max.x; x += step)
            {
                int px = Mathf.RoundToInt((x - min.x) / (max.x - min.x) * (W - 1));
                var c = Mathf.Approximately(x, 0) ? Color.red : Mathf.Approximately(Mathf.Repeat(x, 50), 0) ? Color.yellow : new Color(.3f, .55f, 1f);
                for (int py = 0; py < H; py += (c == Color.red || c == Color.yellow) ? 1 : 2) tex.SetPixel(px, py, c);
            }
            for (float z = Mathf.Ceil(min.y / step) * step; z < max.y; z += step)
            {
                int py = Mathf.RoundToInt((z - min.y) / (max.y - min.y) * (H - 1));
                var c = Mathf.Approximately(z, 0) ? Color.red : Mathf.Approximately(Mathf.Repeat(z, 50), 0) ? Color.yellow : new Color(.3f, .55f, 1f);
                for (int px = 0; px < W; px += (c == Color.red || c == Color.yellow) ? 1 : 2) tex.SetPixel(px, py, c);
            }
            tex.Apply();
        }

        static void Render(Camera cam, string file, int w, int h, System.Action<Texture2D> post = null)
        {
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            cam.targetTexture = rt;
            cam.Render(); cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply();
            post?.Invoke(tex);
            File.WriteAllBytes(Path.Combine(Output, file), tex.EncodeToPNG());
            RenderTexture.active = null; cam.targetTexture = null;
            Object.DestroyImmediate(rt); Object.DestroyImmediate(tex);
        }

        [MenuItem("ProjectHollywood/Detroit expansion/Capture mansion source plans")]
        public static void MansionSourcePlans()
        {
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/Mansion.unity", OpenSceneMode.Single);
            var min = new Vector2(-152, -36); var max = new Vector2(62, 72);
            Plan("mansion_all.png", min, max, 60, -40, 6);
            Plan("mansion_slice_ground.png", min, max, -0.4f, -4.4f, 6);
            Plan("mansion_slice_upper.png", min, max, 4.6f, 0.6f, 6);
            Plan("mansion_slice_lower.png", min, max, -5.5f, -16, 6);
            View("mansion_persp_se.png", new Vector3(40, 45, -60), new Vector3(-40, -4, 15));
            View("mansion_persp_ne.png", new Vector3(40, 40, 95), new Vector3(-40, -4, 15));
            Debug.Log("[ExpansionCapture] mansion plans complete");
        }

        public static void DetailPlans()
        {
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/Mansion.unity", OpenSceneMode.Single);
            Plan("mansion_basement_zoom.png", new Vector2(-62, 2), new Vector2(-20, 40), -5.5f, -16, 24, true, 2);
            Plan("mansion_ground_zoom.png", new Vector2(-88, -22), new Vector2(-8, 54), -0.6f, -4.2f, 14, true, 5);
            Plan("mansion_upper_zoom.png", new Vector2(-88, -22), new Vector2(-8, 54), 4.4f, 0.9f, 14, true, 5);
            EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            var room = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/DetroitRestaurants2026/Examples/Combover_Burger.prefab"));
            Plan("combover_plan.png", new Vector2(-10, -17), new Vector2(10, 1), 2.2f, -0.5f, 40, true, 1);
            View("combover_front_out.png", new Vector3(-1, 1.7f, 7), new Vector3(-1, 1.4f, -8));
            View("combover_back_out.png", new Vector3(2, 2.5f, -24), new Vector3(0, 1.4f, -8));
            View("combover_partition.png", new Vector3(0, 1.6f, -3), new Vector3(0, 1.2f, -12));
            View("combover_kitchen.png", new Vector3(7.5f, 1.7f, -12.6f), new Vector3(-6, 1.0f, -14.5f));
        }

        // Review shots of the saved expanded district. Interior/exterior views use the scene's own night lighting.
        public static void Results()
        {
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/DetroitNeighborhood.unity", OpenSceneMode.Single);
            Plan("after_overview_plan.png", new Vector2(-80, -80), new Vector2(116, 150), 40, -12, 5);
            var r = (System.Func<float, float, float, Vector3>)((x, z, y) => ExpansionRestaurant.Local(x, z, y));
            var s = (System.Func<float, float, float, Vector3>)((x, z, y) => ExpansionStore.Local(x, z, y));
            var m = GameObject.Find(ExpansionMansion.RootName).transform;
            View("after_aerial_day_style.png", new Vector3(-40, 95, -95), new Vector3(30, 0, 30), 55, 1600, 900, 500);
            View("restaurant_exterior.png", new Vector3(50.5f, 2.2f, 5f), r(-1f, 0, 1.6f), 62);
            View("restaurant_interior_dining.png", r(-6.5f, -1.2f, 1.65f), r(1.5f, -11f, 1.1f), 70);
            View("restaurant_kitchen.png", r(7.2f, -12.6f, 1.65f), r(-6f, -15f, .9f), 72);
            View("restaurant_rear_alley.png", new Vector3(86, 1.8f, 7), new Vector3(77, 1.2f, 22), 64);
            View("store_exterior.png", new Vector3(52.5f, 2.0f, -5f), s(-2f, 1f, 2.8f), 64);
            View("store_sales_floor.png", s(13.5f, 2.5f, 1.75f), s(-8f, 18f, 1.2f), 72);
            View("store_checkouts.png", s(4f, 9.5f, 1.7f), s(-6f, 3f, 1.0f), 70);
            View("store_apparel.png", s(3.2f, 7.5f, 1.7f), s(14f, 17f, 1.0f), 70);
            View("store_stockroom.png", s(-11f, 20.6f, 1.7f), s(-2f, 26.5f, 1.0f), 74);
            View("store_loading_court.png", new Vector3(104, 2.4f, -14), new Vector3(89, 1.4f, -29), 64);
            View("mansion_exterior_forecourt.png", new Vector3(14, 2.4f, 40.5f), m.TransformPoint(new Vector3(-30, 0, 24)), 66);
            View("mansion_interior_foyer.png", m.TransformPoint(new Vector3(-14.5f, -1.95f, 33f)), m.TransformPoint(new Vector3(-40, -2.4f, 18)), 72);
            View("mansion_game_room.png", m.TransformPoint(new Vector3(-29, -1.95f, -2f)), m.TransformPoint(new Vector3(-38, -2.6f, -14)), 72);
            View("mansion_upstairs.png", m.TransformPoint(new Vector3(-37.5f, 3.05f, 20f)), m.TransformPoint(new Vector3(-50, 2.4f, 8)), 72);
            View("mansion_east_garden.png", new Vector3(55, 2.2f, 52), new Vector3(42, 2, 95), 62);
            Debug.Log("[ExpansionCapture] results captured");
        }

        public static void SourcePlans()
        {
            MansionSourcePlans();
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/DetroitNeighborhood.unity", OpenSceneMode.Single);
            Plan("detroit_before.png", new Vector2(-125, -125), new Vector2(125, 125), 30, -20, 5);
        }
    }
}
#endif
