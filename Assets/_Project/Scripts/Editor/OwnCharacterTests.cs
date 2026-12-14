#if UNITY_EDITOR
using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using ProjectHollywood.Progression;
using ProjectHollywood.UI;
using SlopCreator.CharacterCreator;
using SlopCreator.Characters;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using UnityEngine.UIElements;
using Button = UnityEngine.UI.Button;

namespace ProjectHollywood.Editor.Tests
{
    /// <summary>
    /// The player's created characters belong to whoever runs the tests: park them (nobody's created character plays) while a
    /// test picks survivors, and put the choice back after. In EditorPrefs, so a killed run is put right by the next one.
    /// </summary>
    internal static class OwnCharacterGuard
    {
        private const string Key = "ProjectHollywood.Tests.ParkedPlayerSlot";
        public static void Park()
        {
            if (!EditorPrefs.HasKey(Key)) EditorPrefs.SetInt(Key, SlopCharacters.PlayerSlot);
            // The saved characters themselves too: a run that crashed (a graphics driver hang, 2026-12-09) left a test's in their place.
            Directory.CreateDirectory(Path.GetDirectoryName(Parked(0)));
            if (!File.Exists(Parked(0) + ".done"))
            {
                for (int slot = 0; slot < SlopCharacters.PlayerSlots; slot++)
                {
                    File.Delete(Parked(slot));
                    if (File.Exists(SlopCharacters.PlayerCharacterPathOf(slot))) File.Copy(SlopCharacters.PlayerCharacterPathOf(slot), Parked(slot));
                }
                File.WriteAllText(Parked(0) + ".done", "");
            }
            else RestoreFiles();   // a run before this one was killed
            SlopCharacters.SelectPlayerCharacter(-1);
        }
        private static string Parked(int slot) => SlopCharacters.PlayerCharacterPathOf(slot) + ".parked";
        private static void RestoreFiles()
        {
            for (int slot = 0; slot < SlopCharacters.PlayerSlots; slot++)
                if (File.Exists(Parked(slot))) File.Copy(Parked(slot), SlopCharacters.PlayerCharacterPathOf(slot), true);
                else File.Delete(SlopCharacters.PlayerCharacterPathOf(slot));
        }
        public static void Restore()
        {
            if (File.Exists(Parked(0) + ".done"))
            {
                RestoreFiles();
                File.Delete(Parked(0) + ".done");
                for (int slot = 0; slot < SlopCharacters.PlayerSlots; slot++) File.Delete(Parked(slot));
            }
            if (!EditorPrefs.HasKey(Key)) return;
            SlopCharacters.SelectPlayerCharacter(EditorPrefs.GetInt(Key));
            EditorPrefs.DeleteKey(Key);
        }
    }

    public sealed partial class ControllerMenuPlayTests
    {
        // Two created characters beside the roster: either can be previewed and locked in, a roster survivor takes over from
        // them without deleting them, and CREATE CHARACTER opens the creator and comes back.
        [UnityTest, Timeout(900000)]
        public IEnumerator TwoCreatedCharactersCanBePickedAsSurvivor()
        {
            var paths = Enumerable.Range(0, SlopCharacters.PlayerSlots).Select(SlopCharacters.PlayerCharacterPathOf).ToArray();
            var before = paths.Select(p => File.Exists(p) ? File.ReadAllText(p) : null).ToArray();
            int savedPick = SurvivorCharacters.Preferred;
            try
            {
                PlayerProgress.UseStore(new MemoryProgressStore()); SurvivorCharacters.Preferred = 0;
                var presets = SlopCharacters.Presets();
                var man = presets.First(r => r.bodyType == "Male" && r.outfit != null && r.outfit.Count > 0);
                var woman = presets.First(r => r.bodyType == "Female" && r.outfit != null && r.outfit.Count > 0);
                SlopCharacters.SetPlayerCharacter(woman, 0); SlopCharacters.SetPlayerCharacter(man, 1);
                Assert.AreEqual(1, SlopCharacters.PlayerSlot, "the one saved last is played");
                Assert.AreEqual(man.id, SlopCharacters.PlayerCharacter().id); Assert.AreEqual(woman.id, SlopCharacters.PlayerCharacter(0).id);
                Assert.AreEqual(man.displayName, CreatedCharacters.PickName);

                GameObject.Find("Nav_PLAY SOLO").GetComponent<Button>().onClick.Invoke();
                yield return GameFrames(90);
                var picker = SurvivorSelectionUI.Instance; Assert.IsNotNull(picker);
                Assert.AreEqual(1, picker.OwnSlot, "it opens on the created character being played");
                Assert.IsNotNull(picker.Stage.Own); Assert.IsTrue(picker.Stage.Own.Retargeting); Assert.AreEqual(man.id, picker.Stage.Own.Recipe.id);
                Assert.IsTrue(picker.Stage.Looks.Active.lod0.All(r => !r.enabled), "the survivor it borrows its moves from is hidden");
                SurvivorSelectionTests.Capture("mine_2_man");
                Assert.IsTrue(GameObject.Find("MyCharacter_1").GetComponent<Button>().interactable);
                Assert.IsNotNull(GameObject.Find("EditMyCharacter_2"), "a created character can be edited from the menu");

                GameObject.Find("MyCharacter_1").GetComponent<Button>().onClick.Invoke();
                yield return GameFrames(90);
                Assert.AreEqual(0, picker.OwnSlot); Assert.AreEqual(woman.id, picker.Stage.Own.Recipe.id);
                Assert.AreEqual(1, SlopCharacters.PlayerSlot, "browsing never saves");
                SurvivorSelectionTests.Capture("mine_1_woman");
                picker.Confirm();
                yield return Until(() => SurvivorSelectionUI.Instance == null, "the picker did not close");
                Assert.AreEqual(0, SlopCharacters.PlayerSlot); Assert.AreEqual(woman.id, SlopCharacters.PlayerCharacter().id);
                yield return Until(() => MapSelectionUI.IsOpen, "the venue step did not open");
                MapSelectionUI.Instance.Cancel();
                yield return GameFrames(5);

                // A roster survivor instead: the created ones stay saved.
                SurvivorSelectionUI.Open(); yield return GameFrames(30);
                picker = SurvivorSelectionUI.Instance;
                Assert.AreEqual(0, picker.OwnSlot);
                picker.Preview(picker.PreviewIndex);   // the card of the survivor the created one borrowed from
                yield return GameFrames(3);
                Assert.AreEqual(-1, picker.OwnSlot); Assert.IsTrue(picker.Stage.Own == null);
                Assert.IsTrue(picker.Stage.Looks.Active.lod0.All(r => r.enabled), "the survivor's own look is back");
                picker.Preview(3); yield return GameFrames(20);
                SurvivorSelectionTests.Capture("mine_roster");
                picker.Confirm();
                yield return Until(() => SurvivorSelectionUI.Instance == null, "the picker did not close");
                Assert.AreEqual(-1, SlopCharacters.PlayerSlot); Assert.IsNull(SlopCharacters.PlayerCharacter());
                Assert.AreEqual(SurvivorCharacters.Name(3), CreatedCharacters.PickName);
                Assert.IsNotNull(CreatedCharacters.Get(0)); Assert.IsNotNull(CreatedCharacters.Get(1));

                // The creator and back.
                SlopCharacters.SelectPlayerCharacter(1);
                while (GameObject.Find("Nav_CREATE CHARACTER") == null) { Object.FindAnyObjectByType<MainMenuUI>().ClosePage(); yield return null; }
                SurvivorSelectionTests.CaptureMenuStageWithUi("mine_menu");
                GameObject.Find("Nav_CREATE CHARACTER").GetComponent<Button>().onClick.Invoke();
                yield return Until(() => SceneManager.GetActiveScene().name == CharacterCreatorLauncher.SceneName, "the creator did not open");
                yield return GameFrames(120);
                var creator = Object.FindAnyObjectByType<CharacterCreatorController>();
                Assert.AreEqual(man.displayName, creator.Recipe.displayName, "it opens on the character being played");
                Assert.AreEqual(1, Object.FindObjectsByType<AudioListener>(FindObjectsSortMode.None).Count(l => l.isActiveAndEnabled));
                Assert.AreEqual(1, Object.FindObjectsByType<UnityEngine.EventSystems.EventSystem>(FindObjectsSortMode.None).Length);
                var document = Object.FindAnyObjectByType<UIDocument>();
                Assert.IsNotNull(document.rootVisualElement.Q("cc-exit"), "there is a way back");
                Assert.IsNotNull(document.rootVisualElement.Q("cc-use-1")); Assert.IsNotNull(document.rootVisualElement.Q("cc-use-2"));
                yield return CaptureCreator(document, "Recordings/SurvivorSelectionPolish_2026-11-14/mine_creator.png");
                CharacterCreatorController.ExitHandler();
                yield return Until(() => SceneManager.GetActiveScene().name == "MainMenu" && GameObject.Find("Nav_PLAY SOLO") != null, "the menu did not come back");
                Assert.IsNull(CharacterCreatorController.ExitHandler);
            }
            finally
            {
                PlayerProgress.UseStore(null); SurvivorCharacters.Preferred = savedPick;
                for (int i = 0; i < paths.Length; i++)
                    if (before[i] != null) File.WriteAllText(paths[i], before[i]); else if (File.Exists(paths[i])) File.Delete(paths[i]);
            }
        }

        // The creator is a photo studio: the game's Color grade, Brightness and TAA stay out of it and come back in the menu.
        [UnityTest, Timeout(900000)]
        public IEnumerator TheCreatorKeepsItsOwnPicture()
        {
            var settings = ProjectHollywood.Config.RuntimePlayerSettings.Data;
            var (grade, aa, bright) = (settings.colorGrade, settings.antiAliasing, settings.brightness);
            try
            {
                settings.colorGrade = 1; settings.antiAliasing = ProjectHollywood.Config.PlayerSettingsData.TemporalAntiAliasing; settings.brightness = 2.5f;
                ProjectHollywood.Config.RuntimePlayerSettings.Apply();
                Assert.AreEqual(1, ProjectHollywood.Config.ColorGrade.Current);
                yield return GameFrames(5);
                CharacterCreatorLauncher.Open(0);
                yield return Until(() => SceneManager.GetActiveScene().name == CharacterCreatorLauncher.SceneName, "the creator did not open");
                yield return GameFrames(120);
                Object.FindAnyObjectByType<StudioLightingController>().Apply("overcast");
                yield return GameFrames(10);
                var pipeline = (UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset)UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline;
                var camera = Camera.main;
                CaptureCreatorView(camera, "Recordings/CreatorPicture/face.png", 0f, .05f, 1.3f);
                CaptureCreatorView(camera, "Recordings/CreatorPicture/body.png", 15f, -.35f, 3.2f);
                ProjectHollywood.Config.ColorGrade.Apply(1);
                yield return GameFrames(3);
                CaptureCreatorView(camera, "Recordings/CreatorPicture/face_graded.png", 0f, .05f, 1.3f);
                ProjectHollywood.Config.RuntimePlayerSettings.Apply();
                Assert.AreEqual(0, ProjectHollywood.Config.ColorGrade.Current, "the game's color grade stays out of the creator");
                Assert.AreEqual(4, pipeline.msaaSampleCount); Assert.AreEqual(1f, pipeline.renderScale);
                Assert.AreEqual(.83f, RenderSettings.ambientSkyColor.r, .01f, "the studio's own light, not the game's Brightness times it");
                Assert.AreEqual(UnityEngine.Rendering.Universal.AntialiasingMode.SubpixelMorphologicalAntiAliasing, ProjectHollywood.Config.RuntimePlayerSettings.MainCameraAntialiasing);
                CharacterCreatorController.ExitHandler();
                yield return Until(() => SceneManager.GetActiveScene().name == "MainMenu" && GameObject.Find("Nav_PLAY SOLO") != null, "the menu did not come back");
                yield return GameFrames(5);
                Assert.AreEqual(1, ProjectHollywood.Config.ColorGrade.Current); Assert.AreEqual(1, pipeline.msaaSampleCount);
            }
            finally
            {
                (settings.colorGrade, settings.antiAliasing, settings.brightness) = (grade, aa, bright);
                ProjectHollywood.Config.RuntimePlayerSettings.Apply();
            }
        }

        // A created character in a live solo match, as the player's own settings show it and again with the Tabloid Gloss grade
        // forced on (the old default, which turned faces orange). CS_MAP picks the map (Freakwood Hills: it needs far less
        // memory than Detroit), CS_RECIPE the preset, CS_OUT the folder.
        [UnityTest, Explicit, Timeout(900000)]
        public IEnumerator MatchPictureWithAndWithoutTheGrade()
        {
            string map = System.Environment.GetEnvironmentVariable("CS_MAP") ?? "FreakwoodHills";
            var recipe = SlopCharacters.Preset(System.Environment.GetEnvironmentVariable("CS_RECIPE") ?? "marcus_313");
            Assert.IsNotNull(recipe);
            string dir = Path.GetFullPath(System.Environment.GetEnvironmentVariable("CS_OUT") ?? "Recordings/CreatorPicture");
            Directory.CreateDirectory(dir);
            SlopCharacters.SetPlayerCharacter(recipe);   // (OwnCharacterGuard puts the player's own one back)
            SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
            var start = ProjectHollywood.Networking.SessionController.Instance.StartSoloAsync(map, SoloRole.Survivor,
                SoloDifficulty.Normal, 1, 18797);
            yield return Until(() => start.IsCompleted, "Solo host did not start");
            Assert.IsTrue(start.Result.success, start.Result.errorMessage);
            yield return Until(() => NetworkPlayerCharacter.LocalPlayer && MatchStateNetwork.Instance && MatchStateNetwork.Instance.IsSpawned, "the map did not load", 180);
            yield return Until(() => MatchStateNetwork.Instance.Phase.Value == MatchPhase.Playing, "the match did not start", 150);
            var me = NetworkPlayerCharacter.LocalPlayer;
            yield return Until(() => me.CreatorSurvivorShown && me.CreatorSurvivorShown.Retargeting, "the created character was not drawn", 60);
            Vector3 at = ShowcaseSpots.Floor(me.transform.position); var sun = RenderSettings.sun; Vector3 light = sun ? -sun.transform.forward : Vector3.forward;
            float yaw = Mathf.Atan2(light.x, light.z) * Mathf.Rad2Deg;   // the face toward the sun
            Vector3 forward = Quaternion.Euler(0, yaw, 0) * Vector3.forward, right = Quaternion.Euler(0, yaw, 0) * Vector3.right;
            for (int i = 0; i < 60; i++) { me.TeleportServer(at, yaw); yield return null; }
            yield return GameFrames(150);   // standing on its own feet again
            var head = me.CreatorSurvivorShown.Character.GetComponentsInChildren<Transform>().First(t => t.name == "Head");
            var main = Camera.main; Assert.IsNotNull(main);
            var camera = new GameObject("Match picture camera").AddComponent<Camera>(); camera.CopyFrom(main); camera.enabled = false; camera.fieldOfView = 40;
            var data = UnityEngine.Rendering.Universal.CameraExtensions.GetUniversalAdditionalCameraData(camera);
            data.renderPostProcessing = true; data.volumeTrigger = camera.transform; data.renderShadows = true;
            data.volumeLayerMask = UnityEngine.Rendering.Universal.CameraExtensions.GetUniversalAdditionalCameraData(main).volumeLayerMask;
            var target = new RenderTexture(960, 720, 24) { antiAliasing = 4 }; camera.targetTexture = target;
            var pixels = new Texture2D(960, 720, TextureFormat.RGB24, false);
            ProjectHollywood.Config.RuntimePlayerSettings.Apply();
            int own = ProjectHollywood.Config.ColorGrade.Current;
            Assert.AreEqual(ProjectHollywood.Config.RuntimePlayerSettings.Data.colorGrade, own);
            Debug.Log($"[MatchPicture] {map}: the player's own color grade is {own}");
            foreach (var (name, grade) in new[] { ("own", own), ("tabloid", 1), ("shown", own) })
            {
                ProjectHollywood.Config.ColorGrade.Apply(grade);
                yield return GameFrames(6);
                // the last set shows the character even where the game's own camera stands too close and hides its body
                if (name == "shown") foreach (var r in me.CreatorSurvivorShown.Character.GetComponentsInChildren<Renderer>())
                { r.forceRenderingOff = false; if (r.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On; }
                foreach (var (shot, distance, down) in new[] { ("face", .8f, 0f), ("body", 2.6f, .45f) })
                {
                    camera.transform.position = head.position + forward * distance + right * (.25f * distance) + Vector3.up * (distance < 1f ? -.2f : .06f);   // the face from a little below: the idle looks down
                    camera.transform.LookAt(head.position + Vector3.up * (.06f - down));
                    camera.Render(); camera.Render();
                    RenderTexture.active = target; pixels.ReadPixels(new Rect(0, 0, 960, 720), 0, 0); RenderTexture.active = null;
                    File.WriteAllBytes(Path.Combine(dir, $"{map}_{name}_{shot}.png"), pixels.EncodeToPNG());
                }
            }
            ProjectHollywood.Config.RuntimePlayerSettings.Apply();
        }

        // The same for dark rooms: a character standing in several rooms of a map, without and with the skin's lift (CharacterSkinLight)
        // and any other strengths in CS_LIFT ("2,.035,5,12;3,.05,5,12"). CS_RECIPE "roster" takes whoever the game gives.
        [UnityTest, Explicit, Timeout(900000)]
        public IEnumerator FacesInDarkRooms()
        {
            string map = System.Environment.GetEnvironmentVariable("CS_MAP") ?? "FreakwoodHills", who = System.Environment.GetEnvironmentVariable("CS_RECIPE") ?? "kiara";
            string dir = Path.GetFullPath(System.Environment.GetEnvironmentVariable("CS_OUT") ?? "Recordings/DarkRooms");
            Directory.CreateDirectory(dir);
            var own = ProjectHollywood.Config.CharacterSkinLight.Lift;
            var lifts = new System.Collections.Generic.List<(string name, Vector4 lift)> { ("off", Vector4.zero), ("on", own) };
            foreach (var text in (System.Environment.GetEnvironmentVariable("CS_LIFT") ?? "").Split(';'))
                if (text.Split(',') is { Length: 4 } v) { var f = v.Select(x => float.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray(); lifts.Add(("v" + lifts.Count, new Vector4(f[0], f[1], f[2], f[3]))); }
            if (who != "roster") SlopCharacters.SetPlayerCharacter(SlopCharacters.Preset(who));   // (OwnCharacterGuard puts the player's own one back)
            SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
            var start = ProjectHollywood.Networking.SessionController.Instance.StartSoloAsync(map, SoloRole.Survivor, SoloDifficulty.Normal, 1, 18797);
            yield return Until(() => start.IsCompleted, "Solo host did not start");
            Assert.IsTrue(start.Result.success, start.Result.errorMessage);
            yield return Until(() => NetworkPlayerCharacter.LocalPlayer && MatchStateNetwork.Instance && MatchStateNetwork.Instance.IsSpawned, "the map did not load", 180);
            yield return Until(() => MatchStateNetwork.Instance.Phase.Value == MatchPhase.Playing, "the match did not start", 150);
            var me = NetworkPlayerCharacter.LocalPlayer;
            if (who != "roster") yield return Until(() => me.CreatorSurvivorShown && me.CreatorSurvivorShown.Retargeting, "the created character was not drawn", 60);
            // rooms: places to stand under a ceiling with two clear meters in front of the face
            var mesh = UnityEngine.AI.NavMesh.CalculateTriangulation(); var random = new System.Random(5);
            var rooms = new System.Collections.Generic.List<(Vector3 at, float yaw)>();
            for (int tries = 0; tries < 4000 && rooms.Count < 5 && mesh.indices.Length > 2; tries++)
            {
                int k = random.Next(mesh.indices.Length / 3) * 3;
                var at = (mesh.vertices[mesh.indices[k]] + mesh.vertices[mesh.indices[k + 1]] + mesh.vertices[mesh.indices[k + 2]]) / 3f;
                var chest = at + Vector3.up * 1.4f;
                if (!Physics.Raycast(chest, Vector3.up, out var roof, 3.5f) || roof.distance < .8f || Physics.CheckSphere(chest, .5f)) continue;
                int walls = 0; float yaw = 0, far = 0;
                for (int a = 0; a < 360; a += 30)
                {
                    float open = Physics.SphereCast(chest, .3f, Quaternion.Euler(0, a, 0) * Vector3.forward, out var hit, 15f) ? hit.distance : 99f;
                    if (open < 12f) walls++;
                    if (open < 12f && open > far) { far = open; yaw = a; }
                }
                if (walls < 11 || far < 2f || rooms.Any(r => Vector3.Distance(r.at, at) < 9f)) continue;
                rooms.Add((at, yaw));
            }
            Debug.Log($"[DarkRooms] {map}: {rooms.Count} rooms");
            var main = Camera.main; Assert.IsNotNull(main);
            var camera = new GameObject("Dark room camera").AddComponent<Camera>(); camera.CopyFrom(main); camera.enabled = false; camera.fieldOfView = 40;
            var data = UnityEngine.Rendering.Universal.CameraExtensions.GetUniversalAdditionalCameraData(camera);
            data.renderPostProcessing = true; data.volumeTrigger = camera.transform; data.renderShadows = true;
            data.volumeLayerMask = UnityEngine.Rendering.Universal.CameraExtensions.GetUniversalAdditionalCameraData(main).volumeLayerMask;
            var target = new RenderTexture(800, 600, 24) { antiAliasing = 4 }; camera.targetTexture = target;
            var pixels = new Texture2D(800, 600, TextureFormat.RGB24, false);
            for (int room = 0; room < rooms.Count; room++)
            {
                var (at, yaw) = rooms[room];
                if (who == "roster") me.SurvivorLook.Value = (byte)new[] { 0, 7, 8, 9, 4 }[room];   // Malik, Andre, Darius, Sanaa, Imani
                for (int i = 0; i < 40; i++) { me.TeleportServer(ShowcaseSpots.Floor(at + Vector3.up * .5f), yaw); yield return null; }
                yield return GameFrames(120);
                GameObject body = who == "roster" ? me.gameObject : me.CreatorSurvivorShown.Character;
                var head = body.GetComponentsInChildren<Transform>().First(t => t.name == "Head" || t.name == "head");
                Vector3 forward = Quaternion.Euler(0, yaw, 0) * Vector3.forward, right = Quaternion.Euler(0, yaw, 0) * Vector3.right;
                foreach (var (shot, distance) in new[] { ("face", .9f), ("body", 1.9f) })
                {
                    camera.transform.position = head.position + forward * distance + right * (.2f * distance) + Vector3.up * (distance < 1f ? -.1f : 0f);
                    camera.transform.LookAt(head.position + Vector3.up * (distance < 1f ? .06f : -.3f));
                    foreach (var (name, lift) in lifts)
                    {
                        Shader.SetGlobalVector("_SlopSkinLift", lift);
                        foreach (var r in body.GetComponentsInChildren<Renderer>())
                        { r.forceRenderingOff = false; if (r.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On; }
                        camera.Render(); camera.Render();
                        RenderTexture.active = target; pixels.ReadPixels(new Rect(0, 0, 800, 600), 0, 0); RenderTexture.active = null;
                        File.WriteAllBytes(Path.Combine(dir, $"{map}_{who}_{room}_{shot}_{name}.png"), pixels.EncodeToPNG());
                    }
                }
            }
            ProjectHollywood.Config.CharacterSkinLight.Apply();
            Assert.Greater(rooms.Count, 0, "no rooms found");
        }

        // Diddy is a creator character (HunterCharacter) on the menu, in the picker, in the opening scene and in a match, where the
        // AI plays him: pictures of him walking, running and swinging go to CS_OUT.
        [UnityTest, Timeout(900000)]
        public IEnumerator DiddyIsTheCreatorCharacter()
        {
            string dir = Path.GetFullPath(System.Environment.GetEnvironmentVariable("CS_OUT") ?? "Recordings/Diddy");
            Directory.CreateDirectory(dir);
            yield return GameFrames(60);
            var stage = MainMenuStage.Instance; Assert.IsNotNull(stage);
            AssertDrawn(stage.diddy, "on the menu");
            SurvivorSelectionTests.CaptureMenuStageWithUi("diddy_menu");
            PlayerProgress.UseStore(new MemoryProgressStore());
            try
            {
                SurvivorSelectionUI.Open(); yield return GameFrames(30);
                var picker = SurvivorSelectionUI.Instance;
                picker.Stage.SetHunterMode(true); yield return GameFrames(90);
                var preview = Object.FindObjectsByType<CreatorSurvivor>(FindObjectsSortMode.None).FirstOrDefault(c => c.Visual && c.Visual.name == "Live hunter preview");
                Assert.IsNotNull(preview, "in the picker"); Assert.IsTrue(preview.Retargeting && preview.Drawn);
                SurvivorSelectionTests.Capture("diddy_picker");
                picker.Stage.SetHunterMode(false);
                Assert.IsFalse(preview.Drawn, "he goes when a survivor is shown");
                picker.Cancel();
                yield return GameFrames(10);
            }
            finally { PlayerProgress.UseStore(null); }

            string map = System.Environment.GetEnvironmentVariable("CS_MAP") ?? "FreakwoodHills";
            SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
            var start = ProjectHollywood.Networking.SessionController.Instance.StartSoloAsync(map, SoloRole.Survivor, SoloDifficulty.Normal, 1, 18798);
            yield return Until(() => start.IsCompleted, "Solo host did not start");
            Assert.IsTrue(start.Result.success, start.Result.errorMessage);
            yield return Until(() => NetworkPlayerCharacter.LocalPlayer && MatchStateNetwork.Instance && MatchStateNetwork.Instance.IsSpawned, "the map did not load", 180);
            var target = new RenderTexture(800, 600, 24) { antiAliasing = 4 };
            var pixels = new Texture2D(800, 600, TextureFormat.RGB24, false);
            void Picture(Camera camera, string name)
            {
                var old = camera.targetTexture; camera.targetTexture = target;
                camera.Render(); camera.Render();
                RenderTexture.active = target; pixels.ReadPixels(new Rect(0, 0, 800, 600), 0, 0); RenderTexture.active = null;
                camera.targetTexture = old;
                File.WriteAllBytes(Path.Combine(dir, name + ".png"), pixels.EncodeToPNG());
            }
            float until = Time.realtimeSinceStartup + 170f, next = 0f; int shot = 0;
            while (MatchStateNetwork.Instance.Phase.Value != MatchPhase.Playing && Time.realtimeSinceStartup < until)
            {
                if (MatchCutsceneDirector.OwnsCamera && Time.time >= next && Camera.main) { next = Time.time + .8f; Picture(Camera.main, $"scene_{shot++:00}"); }
                yield return null;
            }
            Assert.AreEqual(MatchPhase.Playing, MatchStateNetwork.Instance.Phase.Value, "the match did not start");
            NetworkPlayerCharacter hunter = null;
            yield return Until(() => (hunter = Object.FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None).FirstOrDefault(p => p.Role.Value == PlayerRole.Hunter && p.IsAlive.Value)) != null, "nobody is Diddy", 60);
            yield return Until(() => hunter.HunterCharacterShown && hunter.HunterCharacterShown.Retargeting, "Diddy is not the creator character", 60);
            AssertDrawn(hunter.hunterVisualRoot, "in the match");
            var main = Camera.main; Assert.IsNotNull(main);
            var follow = new GameObject("Diddy camera").AddComponent<Camera>(); follow.CopyFrom(main); follow.enabled = false; follow.fieldOfView = 45;
            var data = UnityEngine.Rendering.Universal.CameraExtensions.GetUniversalAdditionalCameraData(follow);
            data.renderPostProcessing = true; data.volumeTrigger = follow.transform; data.renderShadows = true;
            data.volumeLayerMask = UnityEngine.Rendering.Universal.CameraExtensions.GetUniversalAdditionalCameraData(main).volumeLayerMask;
            var head = hunter.HunterCharacterShown.Character.GetComponentsInChildren<Transform>().First(t => t.name == "Head");
            float error = 0f;
            for (int i = 0; i < 24 && hunter && hunter.IsAlive.Value; i++)
            {
                for (float end = Time.time + .7f; Time.time < end;) yield return null;
                float around = new[] { 25f, -50f, 100f, 180f }[i % 4];
                Vector3 from = Quaternion.Euler(0, around, 0) * hunter.transform.forward, look = head.position + Vector3.down * (i % 8 == 0 ? .05f : .65f);
                float distance = i % 8 == 0 ? 1.1f : 3f;
                if (Physics.SphereCast(look, .15f, from, out var wall, distance, ~0, QueryTriggerInteraction.Ignore) && wall.distance > .5f) distance = wall.distance - .1f;
                follow.transform.position = look + from * distance + Vector3.up * .15f; follow.transform.LookAt(look);
                error = Mathf.Max(error, hunter.HunterCharacterShown.FootErrorBeforeIK);
                Picture(follow, $"match_{i:00}");
                if (System.Environment.GetEnvironmentVariable("CS_OLD") == "1")   // his old body in the same frame
                {
                    var old = hunter.hunterVisualRoot.GetComponent<SkinnedMeshRenderer>();
                    var drawn = hunter.HunterCharacterShown.Character.GetComponentsInChildren<Renderer>();
                    old.enabled = true; foreach (var r in drawn) r.forceRenderingOff = true;
                    Picture(follow, $"match_{i:00}_old");
                    old.enabled = false; foreach (var r in drawn) r.forceRenderingOff = false;
                }
            }
            // A stun throws him back as a ragdoll: the creator character goes down with the old bones.
            if (hunter.TryGetComponent<HunterBotController>(out var brain)) brain.enabled = false;
            hunter.ApplyStunServer(3f);
            for (int i = 0; i < 6; i++)
            {
                for (float end = Time.time + .4f; Time.time < end;) yield return null;
                follow.transform.position = head.position + hunter.transform.forward * 1.5f + hunter.transform.right * 2f + Vector3.up * 1f; follow.transform.LookAt(hunter.HunterCharacterShown.transform.position + Vector3.up * .6f);
                Picture(follow, $"stun_{i}");
            }
            Debug.Log($"[Diddy] feet off before the IK at most {error * 100f:0.0} cm, hips lowered {hunter.HunterCharacterShown.HipsDrop * 100f:0.0} cm");
        }

        // How fast the menu runs (Resources/HunterCharacter.json away = the old Diddy).
        [UnityTest, Explicit, Timeout(300000)]
        public IEnumerator MenuFrameRate()
        {
            IEnumerator Measure(string what, int windows)
            {
                for (int w = 0; w < windows; w++)
                {
                    float at = Time.realtimeSinceStartup, worst = 0; int first = Time.frameCount;
                    while (Time.realtimeSinceStartup < at + 1.5f) { worst = Mathf.Max(worst, Time.unscaledDeltaTime); yield return null; }
                    Debug.Log($"[MenuFps] {what} {w}: {(Time.frameCount - first) / (Time.realtimeSinceStartup - at):0.0} fps, worst {worst * 1000:0} ms, dressed {CreatorSurvivor.On(MainMenuStage.Instance.diddy) != null}");
                }
            }
            yield return Measure("menu", 5);
            SurvivorSelectionUI.Open();
            yield return Measure("picker", 4);
            SurvivorSelectionUI.Instance.Stage.SetHunterMode(true);
            yield return Measure("picker, Diddy", 3);
            SurvivorSelectionUI.Instance.Cancel();
            yield return Measure("menu again", 2);
        }

        private static void AssertDrawn(GameObject visual, string where)
        {
            var drawn = CreatorSurvivor.On(visual);
            Assert.IsNotNull(drawn, "Diddy is not the creator character " + where);
            Assert.IsTrue(drawn.Retargeting, where); Assert.AreEqual("diddy", drawn.Recipe.id);
            Assert.IsFalse(visual.GetComponent<SkinnedMeshRenderer>().enabled, "his old body is hidden " + where);
            Assert.IsTrue(drawn.Character.GetComponentsInChildren<SkinnedMeshRenderer>().Any(r => r.name.Contains("shirt") || r.sharedMesh.name.Contains("shirt")), "dressed " + where);
        }

        private static void CaptureCreatorView(Camera camera, string path, float around, float up, float distance)
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            var head = Object.FindAnyObjectByType<CharacterAppearance>().GetComponentsInChildren<Transform>().First(t => t.name == "Head");
            var root = head.GetComponentInParent<CharacterAppearance>().transform;
            var (position, rotation, fov) = (camera.transform.position, camera.transform.rotation, camera.fieldOfView);
            var at = head.position + Vector3.up * up;
            var from = root.rotation * Quaternion.Euler(0f, around, 0f) * Vector3.forward;
            camera.transform.SetPositionAndRotation(at + from * distance, Quaternion.LookRotation(-from)); camera.fieldOfView = 24f; camera.ResetProjectionMatrix();
            var scene = new RenderTexture(1000, 1000, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(camera, new UnityEngine.Rendering.RenderPipeline.StandardRequest { destination = scene });
            var read = new Texture2D(1000, 1000, TextureFormat.RGBA32, false); var active = RenderTexture.active;
            RenderTexture.active = scene; read.ReadPixels(new Rect(0, 0, 1000, 1000), 0, 0); read.Apply(); RenderTexture.active = active;
            Directory.CreateDirectory(Path.GetDirectoryName(path)); File.WriteAllBytes(path, read.EncodeToPNG());
            Object.Destroy(read); scene.Release(); Object.Destroy(scene);
            camera.transform.SetPositionAndRotation(position, rotation); camera.fieldOfView = fov;
        }

        // The creator's camera with its UI Toolkit panel drawn over it.
        private static IEnumerator CaptureCreator(UIDocument document, string path)
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) yield break;
            var panel = document.panelSettings; var oldTarget = panel.targetTexture; bool oldClear = panel.clearColor;
            var target = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGB32); target.Create();
            panel.targetTexture = target; panel.clearColor = true;
            yield return GameFrames(30);
            var camera = Camera.main; var scene = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(camera, new UnityEngine.Rendering.RenderPipeline.StandardRequest { destination = scene });
            var read = new Texture2D(1600, 900, TextureFormat.RGBA32, false); var active = RenderTexture.active;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            foreach (var (texture, name) in new[] { (target, path), (scene, path.Replace(".png", "_scene.png")) })
            {
                RenderTexture.active = texture; read.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0); read.Apply();
                File.WriteAllBytes(name, read.EncodeToPNG());
            }
            RenderTexture.active = active; panel.targetTexture = oldTarget; panel.clearColor = oldClear;
            Object.Destroy(read); target.Release(); scene.Release(); Object.Destroy(target); Object.Destroy(scene);
        }
    }
}
#endif
