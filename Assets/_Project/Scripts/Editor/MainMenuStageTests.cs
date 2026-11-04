#if UNITY_EDITOR
using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using ProjectHollywood.Motion;
using ProjectHollywood.Player;
using ProjectHollywood.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace ProjectHollywood.Editor.Tests
{
    /// <summary>The main menu is a club stage with Diddy dancing in plain view (MainMenuStage, MainMenuStageBuilder).</summary>
    public sealed class MainMenuStageTests
    {
        [Test]
        public void MenuScene_HasOnlyDiddyCameraAndController()
        {
            var scene = EditorSceneManager.OpenScene(MainMenuStageBuilder.ScenePath, OpenSceneMode.Single);
            var roots = scene.GetRootGameObjects().Select(g => g.name).ToArray();
            foreach (string old in MainMenuStageBuilder.OldRoots) CollectionAssert.DoesNotContain(roots, old);
            Assert.Less(Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length, 20, "the mansion/court environment is gone");
            var stage = Object.FindFirstObjectByType<MainMenuStage>();
            Assert.IsNotNull(stage); Assert.IsNotNull(Object.FindFirstObjectByType<MainMenuUI>());
            Assert.IsNotNull(stage.diddy); Assert.IsNotNull(stage.diddy.GetComponent<SkinnedMeshRenderer>());
            Assert.IsNotNull(stage.stageCamera); Assert.IsNotNull(stage.stageShader); Assert.IsNotNull(stage.signShader);
            Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<Font>("Assets/Resources/OriginalMenuFont.ttf"));
        }

        [Test]
        public void MenuDancePack_HasEveryDanceAndBindsToDiddy()
        {
            MotionPack.ClearCache();
            var pack = MotionPack.Load(MainMenuStage.DancePack);
            Assert.IsNotNull(pack, "Resources/Motion/" + MainMenuStage.DancePack + "Pack.bytes");
            foreach (string key in MainMenuStage.Dances) { Assert.IsNotNull(pack.Get(key), key); Assert.Greater(pack.Get(key).duration, 1f, key); }
            EditorSceneManager.OpenScene(MainMenuStageBuilder.ScenePath, OpenSceneMode.Single);
            Assert.IsNotNull(MotionRigBinding.Bind(Object.FindFirstObjectByType<MainMenuStage>().diddy, pack));
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator DiddyDancesInPlainViewOnTheClubStage()
        {
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/Bootstrap.unity");
            yield return new EnterPlayMode();
            try
            {
                yield return WaitForMenu();
                var stage = MainMenuStage.Instance;
                Assert.IsTrue(stage.Dancing, "Diddy has a dance pack and a rig binding");
                if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null)
                {
                    // The menu plays Bouncy Trap Run (not the party loop) and the stage pulses to its beat.
                    var music = ProjectHollywood.Audio.PartyMusicDirector.Instance;
                    Assert.IsNotNull(music, "the music director rides along with the audio manager");
                    float deadline = Time.realtimeSinceStartup + 15f;
                    while (!music.MenuPlaying && Time.realtimeSinceStartup < deadline) yield return null;
                    Assert.IsTrue(music.MenuPlaying, "the menu music starts once its data is in");
                    Assert.AreEqual("MenuTheme", music.MenuClipName);
                    Assert.IsTrue(music.TryBeat(out _, out float phase)); Assert.That(phase, Is.InRange(0f, 1f));
                }
                Assert.IsNull(GameObject.Find("MansionBackdrop")); Assert.IsNull(GameObject.Find("CinematicShade"));
                Assert.IsNotNull(GameObject.Find("Nav_PLAY SOLO")); Assert.IsNotNull(GameObject.Find("Nav_EXIT"));

                // He is in frame, on the right of the menu, and his hands move.
                var bones = stage.diddy.GetComponentsInChildren<Transform>(true);
                var hand = bones.First(t => t.name == "hand_r"); var head = bones.First(t => t.name == "head");
                var camera = stage.stageCamera;
                Vector3 view = camera.WorldToViewportPoint(head.position);
                Assert.Greater(view.z, 0); Assert.Greater(view.x, .5f); Assert.Less(view.x, .95f); Assert.Less(view.y, .98f);
                Vector3 feet = camera.WorldToViewportPoint(stage.diddy.transform.position);
                Assert.Greater(feet.y, 0, "his feet are in frame");
                Vector3 before = hand.position; float moved = 0;
                // Test coroutines tick faster than game frames: step on real frames, for at least a second of dancing.
                int until = Time.frameCount + 30; float endTime = Time.time + 1f;
                while (Time.frameCount < until || Time.time < endTime) { yield return null; moved = Mathf.Max(moved, Vector3.Distance(before, hand.position)); }
                Assert.Greater(moved, .05f, "Diddy dances");
                // Nothing on the menu canvas covers him: no image spans his part of the screen with any real opacity.
                var canvas = GameObject.Find("MainMenuCanvas").GetComponent<Canvas>();
                Vector2 screen = new Vector2(view.x * Screen.width, view.y * Screen.height);
                foreach (var image in canvas.GetComponentsInChildren<Image>())
                {
                    if (!image.isActiveAndEnabled || image.name == "LiveDot") continue;
                    if (image.color.a < .2f && image.sprite == null) continue;
                    if (image.name == "LeftFade") { Assert.Less(image.rectTransform.anchorMax.x, view.x + .01f, "the fade ends before Diddy"); continue; }
                    Assert.IsFalse(RectTransformUtility.RectangleContainsScreenPoint(image.rectTransform, screen, null), image.name + " covers Diddy's face");
                }
            }
            finally { MotionPack.ClearCache(); }
            yield return new ExitPlayMode();
        }

        // ---- Review captures (explicit): Recordings/MainMenuStage_2026-10-30/*.png ----------------------------------

        [UnityTest, Explicit, Timeout(900000)]
        public IEnumerator CaptureMenuStage()
        {
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/Bootstrap.unity");
            yield return new EnterPlayMode();
            yield return WaitForMenu();
            string folder = System.Environment.GetEnvironmentVariable("MENU_STAGE_FOLDER") ?? MainMenuStageBuilder.Report;
            bool phone = !Config.RuntimePlayerSettings.DesktopDisplay;
            string prefix = phone ? "phone_" : "pc_";
            int width = phone ? 2400 : 1920, height = 1080;
            if (phone) FakePhoneLayout();
            float start = Time.time;
            float[] at = { 1.5f, 4f, 12.5f, 24f, 35f };
            for (int i = 0; i < at.Length; i++)
            {
                while (Time.time - start < at[i]) yield return null;
                Capture(Path.Combine(folder, $"{prefix}{i + 1:00}_{MainMenuStage.Instance.CurrentDance}.png"), width, height);
            }
            if (!phone)
            {
                GameObject.Find("Nav_PLAY SOLO").GetComponent<Button>().onClick.Invoke();
                yield return null; yield return null;
                Capture(Path.Combine(folder, "pc_08_solo_page.png"), width, height);
            }
            yield return new ExitPlayMode();
        }

        private static IEnumerator WaitForMenu()
        {
            float deadline = Time.realtimeSinceStartup + 60f;
            while ((MainMenuStage.Instance == null || GameObject.Find("Nav_QUICK PLAY") == null) && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.IsNotNull(MainMenuStage.Instance, "Main menu stage did not appear");
            for (int i = 0; i < 5; i++) yield return null;
        }

        // TouchControls only switch on for a real phone; lay the front page out the way MainMenuUI does there.
        private static void FakePhoneLayout()
        {
            void Bounds(GameObject go, Vector2 min, Vector2 max) { var r = (RectTransform)go.transform; r.anchorMin = min; r.anchorMax = max; r.offsetMin = r.offsetMax = Vector2.zero; }
            // The fade is inactive on PC (it is the phone's panel): switch it on first, since Find skips inactive objects.
            GameObject.Find("MainMenuCanvas").transform.Find("LeftFade").gameObject.SetActive(true);
            Bounds(GameObject.Find("LeftShade"), Vector2.zero, Vector2.one);
            GameObject.Find("LeftShade").GetComponent<Image>().color = Color.clear;
            Bounds(GameObject.Find("LeftFade"), Vector2.zero, new Vector2(.64f, 1));
            string[] names = { "PLAY SOLO", "HANGOUT", "QUICK PLAY", "JOIN GAME", "OPTIONS", "STATS", "CREDITS", "EXIT" };
            for (int i = 0; i < names.Length; i++)
            {
                var button = GameObject.Find("Nav_" + names[i]);
                MenuTouchRules.FrontButtonBounds(i, out var min, out var max); Bounds(button, min, max);
                button.GetComponent<Image>().color = new Color(.11f, .07f, .15f, .9f);
                button.GetComponentInChildren<Text>().alignment = TextAnchor.MiddleCenter;
            }
            var title = GameObject.Find("Title").GetComponent<Text>();
            title.text = "FREAK OFF: THE GAME"; title.fontSize = 32; Bounds(title.gameObject, new Vector2(.05f, .82f), new Vector2(.95f, .95f));
            foreach (string hide in new[] { "Text_ONE HUNTER. FOUR GUESTS.", "AccentRule" })
                GameObject.Find(hide)?.SetActive(false);
        }

        /// <summary>The stage camera and the menu canvas (switched to camera space for the one render) into a PNG.</summary>
        private static void Capture(string path, int width, int height)
        {
            var camera = MainMenuStage.Instance.stageCamera;
            var canvas = GameObject.Find("MainMenuCanvas").GetComponent<Canvas>();
            var target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
            var texture = new Texture2D(width, height, TextureFormat.RGB24, false);
            var oldMode = canvas.renderMode; var oldCamera = canvas.worldCamera; float oldDistance = canvas.planeDistance;
            var previous = RenderTexture.active; var oldTarget = camera.targetTexture;
            try
            {
                camera.targetTexture = target;
                canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera; canvas.planeDistance = camera.nearClipPlane + .05f;
                Canvas.ForceUpdateCanvases();
                RenderPipeline.SubmitRenderRequest(camera, new RenderPipeline.StandardRequest { destination = target });
                RenderTexture.active = target; texture.ReadPixels(new Rect(0, 0, width, height), 0, 0); texture.Apply();
                Directory.CreateDirectory(Path.GetDirectoryName(path)); File.WriteAllBytes(path, texture.EncodeToPNG());
            }
            finally
            {
                canvas.renderMode = oldMode; canvas.worldCamera = oldCamera; canvas.planeDistance = oldDistance;
                camera.targetTexture = oldTarget; RenderTexture.active = previous;
                Object.Destroy(texture); Object.Destroy(target);
            }
        }
    }
}
#endif
