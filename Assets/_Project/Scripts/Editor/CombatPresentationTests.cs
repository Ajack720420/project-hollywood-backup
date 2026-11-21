#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using ProjectHollywood.Audio;
using ProjectHollywood.Config;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ProjectHollywood.Editor.Tests
{
    public sealed class CombatPresentationTests
    {
        private static readonly Dictionary<SoundCue, int> RecordedCues = new Dictionary<SoundCue, int>
        {
            { SoundCue.MeleeSwing, 2 }, { SoundCue.MeleeHit, 3 }, { SoundCue.BatStunHit, 2 },
            { SoundCue.PlayerEliminated, 2 }, { SoundCue.BabyOilThrow, 2 }, { SoundCue.BabyOilSplash, 2 },
            { SoundCue.DoorToggle, 2 }, { SoundCue.DoorClose, 3 }, { SoundCue.HideEnterExit, 3 }, { SoundCue.ItemPickup, 3 }, { SoundCue.UiClick, 4 }, { SoundCue.FlashlightClick, 2 },
            // build_gore_sfx.py: the wet layer under an axe hit.
            { SoundCue.GoreImpact, 4 },
            // build_barricade_sfx.py: a barricade crashing down or splitting under the axe.
            { SoundCue.BarricadeCrash, 3 },
            // build_redesign_sfx.py (2026-11-04): every former beep, blip and cartoon sweep, rebuilt as a grounded sound.
            { SoundCue.RoundHorn, 2 }, { SoundCue.CountdownBeep, 2 }, { SoundCue.HealUse, 2 }, { SoundCue.AbilityActivate, 2 },
            { SoundCue.Leak, 2 }, { SoundCue.Shred, 2 }, { SoundCue.CameraFlash, 2 }, { SoundCue.Explosion, 2 },
            { SoundCue.AirHorn, 2 }, { SoundCue.Siren, 1 }, { SoundCue.Ringtone, 2 }, { SoundCue.Dial, 2 }, { SoundCue.Shout, 3 },
            { SoundCue.Launch, 3 }, { SoundCue.BodySlam, 3 }, { SoundCue.HidingSpotPing, 3 }, { SoundCue.Heartbeat, 2 },
            { SoundCue.AbilityReady, 2 }, { SoundCue.TeamPing, 2 }, { SoundCue.TeamPingDanger, 2 }, { SoundCue.XRay, 2 },
            { SoundCue.CloakOn, 2 }, { SoundCue.CloakOff, 2 }, { SoundCue.PinkRush, 2 }, { SoundCue.EnergyDrink, 2 },
            { SoundCue.PowerCaseOpen, 2 }, { SoundCue.SwitchEngage, 2 }, { SoundCue.MonitorsOn, 2 },
            { SoundCue.HelmetEquip, 2 }, { SoundCue.JugSlosh, 2 }, { SoundCue.SpatulaGrab, 2 },
        };

        private bool _enteredPlayMode;

        [UnityTearDown]
        public IEnumerator LeavePlayMode()
        {
            if (_enteredPlayMode && Application.isPlaying) yield return new ExitPlayMode();
            _enteredPlayMode = false;
        }

        [Test]
        public void ShippedCombatSoundsAreMonoLevelledVariants()
        {
            var found = new Dictionary<SoundCue, int>();
            foreach (var clip in Resources.LoadAll<AudioClip>("Audio/Sfx"))
            {
                int split = clip.name.LastIndexOf('_');
                Assert.Greater(split, 0, "Unrecognised cue name " + clip.name);
                string name = clip.name.Substring(0, split);
                if (Enum.TryParse(name, out SoundCue cue))
                    found[cue] = found.TryGetValue(cue, out int count) ? count + 1 : 1;
                else
                    Assert.That(name, Is.EqualTo("SwimEntry").Or.EqualTo("SwimExit").Or.EqualTo("SwimStroke"),
                        "Only the swimming presenter loads its samples directly.");
                Assert.AreEqual(1, clip.channels, clip.name + " must be mono so it positions in 3D");
                Assert.That(clip.length, Is.InRange(.03f, 3f), clip.name + " length");
                var samples = new float[clip.samples * clip.channels];
                Assert.IsTrue(clip.GetData(samples, 0), clip.name + " must be readable (PCM, decompressed on load)");
                Assert.That(samples.Max(s => Mathf.Abs(s)), Is.InRange(.3f, .95f), clip.name + " peak level");
            }
            foreach (var pair in RecordedCues)
                Assert.GreaterOrEqual(found.TryGetValue(pair.Key, out int n) ? n : 0, pair.Value, pair.Key + " variants");
        }

        [UnityTest]
        public IEnumerator AudioManagerRotatesRecordedVariantsKeepsGeneratedFallbacksAndLeavesResourcesAlone()
        {
            yield return new EnterPlayMode();
            _enteredPlayMode = true;
            var singleton = typeof(AudioManager).GetProperty("Instance", BindingFlags.Public | BindingFlags.Static);
            var previous = AudioManager.Instance;
            singleton.SetValue(null, null);
            var go = new GameObject("CombatAudioFixture");
            try
            {
                var manager = go.AddComponent<AudioManager>();
                foreach (var cue in RecordedCues.Keys) Assert.IsTrue(manager.HasRecordedVariants(cue), cue + " should have recorded variants");

                // Playback has a cooldown. Test variant selection independently of its clock.
                var resolve = typeof(AudioManager).GetMethod("ResolveClip", BindingFlags.NonPublic | BindingFlags.Instance);
                var hitArgs = new object[] { SoundCue.MeleeHit, 1f };
                string last = null; var seen = new HashSet<string>();
                for (int i = 0; i < 40; i++)
                {
                    string name = ((AudioClip)resolve.Invoke(manager, hitArgs)).name;
                    StringAssert.StartsWith("MeleeHit_", name);
                    Assert.AreNotEqual(last, name, "The same take must never play twice in a row");
                    seen.Add(last = name);
                }
                Assert.GreaterOrEqual(seen.Count, 3, "All three hit takes should come up");

                // Every cue now ships files, so take the dial's away to see the fallback: a cue with no files plays its generated clip.
                var samples = (Dictionary<SoundCue, AudioClip[]>)typeof(AudioManager).GetField("_samples", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(manager);
                samples.Remove(SoundCue.Dial);
                Assert.IsFalse(manager.HasRecordedVariants(SoundCue.Dial), "Cues without files keep their generated clip");
                manager.Play2D(SoundCue.Dial);
                Assert.AreEqual("TipLineDial", manager.LastClip.name, "A cue with no files falls back to its generated clip");

                var camera = Camera.main;
                manager.Play3D(SoundCue.BatStunHit, camera != null ? camera.transform.position : Vector3.zero);
                var recorded = manager.LastClip;
                UnityEngine.Object.Destroy(go);
                int until = Time.frameCount + 3;
                while (Time.frameCount < until) yield return null;
                Assert.IsTrue(recorded != null, "Recorded clips belong to the Resources cache and must outlive the manager");
            }
            finally
            {
                singleton.SetValue(null, previous);
                if (go != null) UnityEngine.Object.Destroy(go);
            }
        }

        [UnityTest]
        public IEnumerator EveryImpactEffectEmitsParticlesWithBuiltMaterialsAndCleansUp()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("Needs a graphics device.");
            yield return new EnterPlayMode();
            _enteredPlayMode = true;
            foreach (ImpactEffectKind kind in Enum.GetValues(typeof(ImpactEffectKind)))
            {
                var root = CombatImpactEffects.Play(kind, new Vector3(0, 1, 0), Vector3.forward);
                Assert.IsNotNull(root, kind + " should spawn; build the materials with Tools > Project Hollywood > Build Combat VFX Materials");
                var systems = root.GetComponentsInChildren<ParticleSystem>();
                Assert.GreaterOrEqual(systems.Length, 2, kind + " layers");
                foreach (var system in systems)
                {
                    var material = system.GetComponent<ParticleSystemRenderer>().sharedMaterial;
                    Assert.IsNotNull(material, kind + "/" + system.name + " material");
                    Assert.AreEqual("Universal Render Pipeline/Particles/Unlit", material.shader.name);
                    Assert.IsNotNull(material.GetTexture("_BaseMap"), material.name + " texture");
                }
                int until = Time.frameCount + 2;
                while (Time.frameCount < until) yield return null;
                Assert.Greater(systems.Sum(s => s.particleCount), 0, kind + " must have live particles");
                float deadline = Time.realtimeSinceStartup + CombatImpactEffects.LifetimeOf(kind) + 1f;
                while (root != null && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.IsTrue(root == null, kind + " must remove itself");
            }
        }
    }

    // Real game: a hunter swings at a bot survivor on the host, and the sound and effect reach the peer.
    public sealed partial class ControllerMenuPlayTests
    {
        [UnityTest]
        public IEnumerator CombatHitPlaysRecordedSoundAndSpawnsImpactEffectAtTheWound()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("Needs a graphics device.");
            SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
            SessionController.Instance.preferredRole = PlayerRole.Hunter;
            var host = SessionController.Instance.StartLocalHostAsync("127.0.0.1", 7889, "NetworkTest");
            yield return Until(() => host.IsCompleted, "Host startup timed out");
            Assert.IsTrue(host.Result.success, host.Result.errorMessage);
            yield return Until(() => NetworkPlayerCharacter.LocalPlayer && MatchStateNetwork.Instance && MatchStateNetwork.Instance.IsSpawned, "Lobby did not load");
            var hunter = NetworkPlayerCharacter.LocalPlayer; var match = MatchStateNetwork.Instance;
            hunter.SetLobbyReadyRpc(true);
            var survivor = match.SpawnBotSurvivorServer();
            survivor.GetComponent<SurvivorTactics>().enabled = false;
            match.RequestAdvanceRoundOrEndServerRpc(); yield return null;
            match.RequestAdvanceRoundOrEndServerRpc(); yield return null;
            yield return Until(() => match.Phase.Value == MatchPhase.Playing, "Match did not start");
            Assert.IsNotNull(AudioManager.Instance, "The game scene should carry an AudioManager");

            survivor.TeleportServer(hunter.transform.position + hunter.transform.forward * 1.4f, hunter.transform.eulerAngles.y + 180);
            Physics.SyncTransforms();
            hunter.PerformPrimaryAttackServer();
            yield return Until(() => AudioManager.Instance.LastCue == SoundCue.MeleeSwing, "Swing whoosh did not play");
            StringAssert.StartsWith("MeleeSwing_", AudioManager.Instance.LastClip.name);

            GameObject effect = null;
            yield return Until(() => (effect = GameObject.Find("Impact_AxeHit")) != null, "Axe hit effect did not spawn");
            // The hit lands as the recorded crack with the gore layer under it (MeleeImpactFeel).
            CollectionAssert.IsSubsetOf(new[] { SoundCue.MeleeHit, SoundCue.GoreImpact }, AudioManager.Instance.RecentCues);
            Assert.AreEqual(SoundCue.GoreImpact, AudioManager.Instance.LastCue);
            StringAssert.StartsWith("GoreImpact_", AudioManager.Instance.LastClip.name);
            Vector3 chest = survivor.transform.position + Vector3.up * 1.1f;
            Assert.Less(Vector3.Distance(effect.transform.position, chest), .6f, "Effect should sit on the survivor's chest");
            Assert.Greater(effect.GetComponentsInChildren<ParticleSystem>().Length, 1);
        }

        // Opt-in: stages the real characters and photographs each effect frame by frame for review.
        // Writes to $MOTION_CAPTURE_DIR (default <project>/Logs/MotionCaptures) as combat_effects.png.
        [Explicit("Writes review images; not part of the regular suite")]
        [UnityTest]
        public IEnumerator CombatImpactEffectsContactSheetFromTheRealGame()
        {
            SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
            SessionController.Instance.preferredRole = PlayerRole.Hunter;
            var host = SessionController.Instance.StartLocalHostAsync("127.0.0.1", 7890, "NetworkTest");
            yield return Until(() => host.IsCompleted, "Host startup timed out");
            Assert.IsTrue(host.Result.success, host.Result.errorMessage);
            yield return Until(() => NetworkPlayerCharacter.LocalPlayer && MatchStateNetwork.Instance && MatchStateNetwork.Instance.IsSpawned, "Lobby did not load");
            var hunter = NetworkPlayerCharacter.LocalPlayer; var match = MatchStateNetwork.Instance;
            hunter.SetLobbyReadyRpc(true);
            var survivor = match.SpawnBotSurvivorServer();
            survivor.GetComponent<SurvivorTactics>().enabled = false;
            match.RequestAdvanceRoundOrEndServerRpc(); yield return null;
            match.RequestAdvanceRoundOrEndServerRpc(); yield return null;
            yield return Until(() => match.Phase.Value == MatchPhase.Playing, "Match did not start");
            hunter.IsBot.Value = true; hunter.GetComponent<HunterBotController>().enabled = false;
            Vector3 spot = FindOpenSpot(hunter.transform.position, out _);

            IEnumerator Place()
            {
                survivor.TeleportServer(spot + Vector3.up * 0.05f, 180f);
                hunter.TeleportServer(spot + new Vector3(0, 0.05f, -1.4f), 0f);
                yield return Frames(8);
                float deadline = Time.time + 3;
                while (Time.time < deadline && !(survivor.GetComponent<CharacterController>().isGrounded && hunter.GetComponent<CharacterController>().isGrounded)) yield return null;
                yield return Frames(20);
            }
            yield return Place();

            string folder = Environment.GetEnvironmentVariable("MOTION_CAPTURE_DIR");
            if (string.IsNullOrEmpty(folder)) folder = Path.Combine(Application.dataPath, "../Logs/MotionCaptures");
            folder = Path.GetFullPath(folder); Directory.CreateDirectory(folder);
            const int width = 280, height = 280;
            var camGo = new GameObject("Effect capture camera"); var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 40; cam.nearClipPlane = .05f; cam.clearFlags = CameraClearFlags.Skybox; cam.depth = 50;
            var rt = new RenderTexture(width, height, 24); cam.targetTexture = rt;
            var grabber = camGo.AddComponent<FrameGrabber>(); grabber.cam = cam; grabber.rt = rt;

            var rows = new List<List<Texture2D>>();
            IEnumerator Row(Action trigger, NetworkPlayerCharacter attacker, NetworkPlayerCharacter target, float[] offsets)
            {
                var row = new List<Texture2D>(); rows.Add(row);
                trigger();
                float start = Time.time;
                foreach (float t in offsets)
                {
                    while (Time.time < start + t) yield return null;
                    // Over-the-shoulder view from behind and to the side of the attacker, framed on the wound.
                    camGo.transform.position = attacker.transform.position + attacker.transform.right * .9f + Vector3.up * 1.6f - attacker.transform.forward * .9f;
                    camGo.transform.LookAt(target.transform.position + Vector3.up * 1.1f);
                    grabber.done = false; grabber.requested = true;
                    while (!grabber.done) yield return null;
                    row.Add(grabber.result);
                }
            }
            // Contact lands at AxeContact after the swing starts; sample every ~45 ms across the burst.
            float c = CombatTimeline.AxeContact;
            float[] timeline = { c - .05f, c + .02f, c + .07f, c + .12f, c + .19f, c + .28f, c + .4f, c + .6f };

            yield return Row(() => hunter.PerformPrimaryAttackServer(), hunter, survivor, timeline);
            yield return Frames(60); yield return Place();
            // The bat hits the hunter, so the attacker and target swap places for this row.
            survivor.EquippedSurvivorWeapon.Value = SurvivorWeapon.Bat; survivor.BatDurability.Value = 3;
            yield return Frames(10);
            yield return Row(() =>
            {
                hunter.TeleportServer(spot + Vector3.up * 0.05f, 180f); survivor.TeleportServer(spot + new Vector3(0, 0.05f, -1.4f), 0f);
                survivor.PerformPrimaryAttackServer();
            }, survivor, hunter, timeline);
            yield return Until(() => !hunter.IsStunned.Value, "Hunter stun did not expire");
            yield return Frames(60); yield return Place();
            yield return Row(() => CombatImpactEffects.Play(ImpactEffectKind.OilSplash, survivor.transform.position + Vector3.up * .1f, Vector3.up),
                hunter, survivor, new[] { .02f, .08f, .15f, .25f, .35f, .5f, .7f, .9f });
            yield return Frames(60); yield return Place();
            survivor.Health.Value = 5;
            yield return Row(() => hunter.PerformPrimaryAttackServer(), hunter, survivor, timeline);

            var sheet = new Texture2D(width * 8, height * rows.Count, TextureFormat.RGB24, false);
            for (int r = 0; r < rows.Count; r++)
                for (int col = 0; col < rows[r].Count; col++)
                    sheet.SetPixels(col * width, (rows.Count - 1 - r) * height, width, height, rows[r][col].GetPixels());
            sheet.Apply();
            string path = Path.Combine(folder, "combat_effects.png");
            File.WriteAllBytes(path, sheet.EncodeToPNG());
            Debug.Log("[CombatCapture] " + path);

            // The aftermath: the splats, the drips and the pool spread under the body, from head height looking down.
            float settle = Time.time + BloodRules.PoolGrowSeconds;
            while (Time.time < settle) yield return null;
            var big = new RenderTexture(960, 540, 24); cam.targetTexture = big; grabber.rt = big; cam.fieldOfView = 55;
            camGo.transform.position = spot + new Vector3(1.6f, 2.1f, -2.6f);
            camGo.transform.LookAt(spot + new Vector3(0, .1f, -.5f));
            grabber.done = false; grabber.requested = true;
            while (!grabber.done) yield return null;
            string aftermath = Path.Combine(folder, "blood_aftermath.png");
            File.WriteAllBytes(aftermath, grabber.result.EncodeToPNG());
            Debug.Log("[CombatCapture] " + aftermath + " marks=" + BloodDecals.Count);
            UnityEngine.Object.Destroy(camGo); UnityEngine.Object.Destroy(rt); UnityEngine.Object.Destroy(big);
        }
    }
}
#endif
