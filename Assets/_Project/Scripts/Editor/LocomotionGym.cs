#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using NUnit.Framework;
using ProjectHollywood.Config;
using ProjectHollywood.Motion;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor.Tests
{
    // The locomotion gym (LOCOMOTION_ANIMATION_PLAN_2026-11-16.md, phase 0). One guest and one Diddy are driven through a
    // fixed course on geometry built at run time beside the NetworkTest arena: flat ground, stairs, two ramps, a kerb and
    // three ledges. Movement goes through the host's real movement code (SetBotInputServer), so the capsule moves exactly
    // as it does in a match. Every frame the feet, hips and pose are sampled after all presenters have run, and at the end
    // the numbers are written per course segment:
    //   Recordings/Locomotion_2026-11/<label>/metrics.tsv   one row a segment (what each column means: LocomotionGymRunner.Columns)
    //   .../frames.tsv                                       the raw samples, to work new numbers out without another run
    //   .../segments.tsv                                     where each segment is in the clip
    //   .../strips/<segment>.jpg                             eight side-on frames from the middle of the segment
    //   .../course.mp4                                       side, front and top views with a readout
    // LOCO_GYM_LABEL names the folder, LOCO_GYM_VIDEO=0 skips the clip, LOCO_GYM_ONLY=a,b keeps segments whose name contains a or b.
    // Run it detached: powershell -File Tools/UnityJob/start.ps1 loco-chain.sh <label> gym
    public sealed partial class ControllerMenuPlayTests
    {
        public const string LocomotionFolder = "Recordings/Locomotion_2026-11";

        private static string GymEnv(string name, string fallback)
        {
            string value = Environment.GetEnvironmentVariable(name);
            return string.IsNullOrEmpty(value) ? fallback : value;
        }

        [UnityTest, Explicit("Runs the locomotion course and writes its numbers, strips and clip"), Timeout(3600000)]
        public IEnumerator LocomotionGymCourse()
        {
            string label = GymEnv("LOCO_GYM_LABEL", "run");
            string folder = Path.GetFullPath(Path.Combine(Application.dataPath, "..", LocomotionFolder, label));
            Directory.CreateDirectory(folder);

            SceneManager.sceneLoaded += PrepareSceneIdsForEditor; SessionController.Instance.preferredRole = PlayerRole.Hunter;
            var host = SessionController.Instance.StartLocalHostAsync("127.0.0.1", 7981, "NetworkTest");
            yield return Until(() => host.IsCompleted, "Host startup timed out"); Assert.IsTrue(host.Result.success, host.Result.errorMessage);
            yield return Until(() => NetworkPlayerCharacter.LocalPlayer && MatchStateNetwork.Instance && MatchStateNetwork.Instance.IsSpawned, "Lobby did not load");
            var hunter = NetworkPlayerCharacter.LocalPlayer; var match = MatchStateNetwork.Instance; hunter.SetLobbyReadyRpc(true);
            var guest = match.SpawnBotSurvivorServer(); guest.GetComponent<SurvivorTactics>().enabled = false;
            match.RequestAdvanceRoundOrEndServerRpc(); yield return null; match.RequestAdvanceRoundOrEndServerRpc(); yield return null;
            yield return Until(() => match.Phase.Value == MatchPhase.Playing, "Match did not start");
            hunter.IsBot.Value = true; hunter.GetComponent<HunterBotController>().enabled = false;

            var gym = LocomotionGym.Build();
            var segments = LocomotionGym.Course(GameConfig.Instance != null ? GameConfig.Instance.survivorMaxHealth : 100);
            string only = GymEnv("LOCO_GYM_ONLY", "");
            if (only.Length > 0)
            {
                var wanted = only.Split(',');
                segments = segments.Where(s => wanted.Any(w => s.name.Contains(w))).ToList();
            }
            Assert.IsNotEmpty(segments, "LOCO_GYM_ONLY left no segment to run");
            // LOCO_GYM_VARIANTS="A:;B:skip=0,knee=clip" runs the chosen segments once per variant in this one Unity run, the
            // feet pass set up for each (FootGrounding.Configure) at the segment's start; rows are named "B~g_stairs_jog".
            string variants = GymEnv("LOCO_GYM_VARIANTS", "");
            if (variants.Length > 0)
            {
                var swept = new List<GymSegment>();
                foreach (var variant in variants.Split(';'))
                {
                    int colon = variant.IndexOf(':');
                    string vname = colon < 0 ? variant : variant.Substring(0, colon), settings = colon < 0 ? "" : variant.Substring(colon + 1);
                    if (vname.Length == 0) continue;
                    foreach (var s in segments)
                    {
                        var copy = s.Clone(); var before = s.before;
                        copy.name = vname + "~" + s.name;
                        copy.before = p => { ProjectHollywood.Motion.FootGrounding.Configure(settings); before?.Invoke(p); };
                        swept.Add(copy);
                    }
                }
                segments = swept;
            }

            Time.captureFramerate = LocomotionGymRunner.SimFps;
            var clock = new ShowcaseClock(); Unity.Netcode.NetworkUpdateLoop.RegisterNetworkUpdate(clock, Unity.Netcode.NetworkUpdateStage.Initialization);
            var runner = new GameObject("Locomotion gym runner").AddComponent<LocomotionGymRunner>();
            try
            {
                runner.Begin(guest, hunter, segments, folder, label, GymEnv("LOCO_GYM_VIDEO", "1") != "0");
                yield return Until(() => runner.Done, "The course did not finish", 3000);
            }
            finally
            {
                runner.Close();
                Unity.Netcode.NetworkUpdateLoop.UnregisterNetworkUpdate(clock, Unity.Netcode.NetworkUpdateStage.Initialization);
                Time.captureFramerate = 0;
                Object.Destroy(runner.gameObject); Object.Destroy(gym);
            }
            Assert.IsNull(runner.Failure, runner.Failure);
            Assert.IsTrue(File.Exists(Path.Combine(folder, "metrics.tsv")), "metrics.tsv was not written");
            Assert.IsEmpty(runner.SpeedMisses, "segments whose capsule did not move at the speed the course expects");
        }
    }

    internal struct GymInput { public Vector2 move; public float yaw; public bool sprint; }

    internal sealed class GymSegment
    {
        public string name, who, note;
        /// <summary>Seconds of driven input; seconds at its start left out of the steady numbers; idle seconds before the lead-in.</summary>
        public float seconds, settle = .6f, wait;
        /// <summary>Seconds into the input at which jump is pressed once, or -1.</summary>
        public float jumpAt = -1f;
        /// <summary>Seconds into the input at which the primary attack (Diddy's axe) is swung, each once.</summary>
        public float[] swingAt;
        /// <summary>Something the host does once at <see cref="actAt"/> seconds into the input (a vault, a window dive), or null.</summary>
        public float actAt = -1f;
        public Action<NetworkPlayerCharacter> act;
        public Vector3 start = LocomotionGym.FlatStart;
        public float yaw;
        public Func<float, GymInput> input;
        public Action<NetworkPlayerCharacter> before, after;
        /// <summary>Which way the review cameras look along (degrees); NaN = the direction of travel.</summary>
        public float viewYaw = float.NaN;
        /// <summary>The speed the capsule should hold once settled (m/s), or -1 where the course does not say.</summary>
        public float expectSpeed = -1f;
        public GymSegment Clone() => (GymSegment)MemberwiseClone();
    }

    internal static class LocomotionGym
    {
        /// <summary>Where the gym stands: well clear of the NetworkTest arena.</summary>
        public static readonly Vector3 Base = new Vector3(500f, 0f, 500f);
        /// <summary>Idle seconds after the teleport and before the input, so every segment starts from standing.</summary>
        public const float Lead = .4f;
        public const int InfoLayer = 30;
        public static readonly Vector3 FlatStart = new Vector3(-40f, 0f, -60f), Parking = new Vector3(100f, 0f, 100f);
        public const float StairsX = 20f, Ramp15X = 32f, Ramp30X = 44f, KerbX = 56f, Ledge1X = 66f, Ledge2X = 76f, Ledge4X = 88f;
        // Phase 5: a 1 m box to vault, a 0.45 m one to hop, and a wall with a window (sill 0.9 m) to dive through, all across +z at z = 0.
        public const float VaultTallX = 100f, VaultLowX = 110f, WindowX = 120f, VaultTall = 1f, VaultLow = .45f, WindowSill = .9f, WindowWidth = 1f;
        public const string VaultTallName = "Gym concrete vault box tall", VaultLowName = "Gym concrete vault box low", WindowName = "Gym concrete window wall";
        public const float StepRise = .2f, StepRun = .3f, RampRise = 1.5f, KerbHeight = .15f;
        public const int Steps = 8;

        public static GameObject Build()
        {
            var root = new GameObject("Locomotion gym");
            root.transform.position = Base;
            var floor = Checker(new Color(.63f, .65f, .68f), new Color(.5f, .52f, .56f));
            var block = Checker(new Color(.74f, .62f, .46f), new Color(.6f, .5f, .38f));
            Box(root, "Gym concrete slab", new Vector3(0f, -.5f, 0f), new Vector3(260f, 1f, 260f), floor, Quaternion.identity);

            // Eight 20 cm stairs up to a landing, and down again.
            float top = Steps * StepRise, upEnd = Steps * StepRun, landing = 4f, downStart = upEnd + landing;
            for (int i = 0; i < Steps; i++)
            {
                float height = (i + 1) * StepRise, from = i * StepRun;
                Box(root, "Gym concrete stair up " + i, new Vector3(StairsX, height * .5f, (from + upEnd) * .5f), new Vector3(3f, height, upEnd - from), block, Quaternion.identity);
            }
            Box(root, "Gym concrete stair landing", new Vector3(StairsX, top * .5f, upEnd + landing * .5f), new Vector3(3f, top, landing), block, Quaternion.identity);
            for (int j = 1; j < Steps; j++)
            {
                float height = j * StepRise, length = (Steps - j) * StepRun;
                Box(root, "Gym concrete stair down " + j, new Vector3(StairsX, height * .5f, downStart + length * .5f), new Vector3(3f, height, length), block, Quaternion.identity);
            }

            Ramps(root, Ramp15X, 15f, block);
            Ramps(root, Ramp30X, 30f, block);
            Box(root, "Gym concrete kerb", new Vector3(KerbX, KerbHeight * .5f, 1f), new Vector3(3f, KerbHeight, 2f), block, Quaternion.identity);
            foreach (var (x, height) in new[] { (Ledge1X, 1f), (Ledge2X, 2f), (Ledge4X, 4f) })
                Box(root, "Gym concrete ledge " + height, new Vector3(x, height * .5f, -4f), new Vector3(4f, height, 8f), block, Quaternion.identity);
            Box(root, VaultTallName, new Vector3(VaultTallX, VaultTall * .5f, 0f), new Vector3(3f, VaultTall, .5f), block, Quaternion.identity);
            Box(root, VaultLowName, new Vector3(VaultLowX, VaultLow * .5f, 0f), new Vector3(3f, VaultLow, .5f), block, Quaternion.identity);
            // The window: a sill, two jambs and a head round a 1 m by 1.2 m opening in a 3 m wide, 2.6 m tall wall.
            Box(root, WindowName, new Vector3(WindowX, WindowSill * .5f, 0f), new Vector3(3f, WindowSill, .2f), block, Quaternion.identity);
            float jamb = (3f - WindowWidth) * .5f, head = WindowSill + 1.2f;
            Box(root, WindowName + " left", new Vector3(WindowX - (WindowWidth + jamb) * .5f, 1.3f, 0f), new Vector3(jamb, 2.6f, .2f), block, Quaternion.identity);
            Box(root, WindowName + " right", new Vector3(WindowX + (WindowWidth + jamb) * .5f, 1.3f, 0f), new Vector3(jamb, 2.6f, .2f), block, Quaternion.identity);
            Box(root, WindowName + " head", new Vector3(WindowX, (head + 2.6f) * .5f, 0f), new Vector3(WindowWidth, 2.6f - head, .2f), block, Quaternion.identity);

            // A plain fill so the bodies read in the clip whatever the test scene's own light is doing.
            var fill = new GameObject("Gym fill light").AddComponent<Light>();
            fill.transform.SetParent(root.transform, false);
            fill.type = LightType.Directional; fill.intensity = .7f; fill.shadows = LightShadows.None;
            fill.transform.rotation = Quaternion.Euler(48f, -35f, 0f);
            Physics.SyncTransforms();
            return root;
        }

        /// <summary>Length of a ramp's run for the gym's rise.</summary>
        public static float RampRun(float degrees) => RampRise / Mathf.Tan(degrees * Mathf.Deg2Rad);

        private static void Ramps(GameObject root, float x, float degrees, Material material)
        {
            float run = RampRun(degrees), landing = 3f;
            Ramp(root, $"Gym concrete ramp {degrees} up", x, 0f, 0f, run, RampRise, material);
            Box(root, $"Gym concrete ramp {degrees} landing", new Vector3(x, RampRise * .5f, run + landing * .5f), new Vector3(3f, RampRise, landing), material, Quaternion.identity);
            Ramp(root, $"Gym concrete ramp {degrees} down", x, run + landing, RampRise, run, 0f, material);
        }

        // A slab whose top face runs from (z0, y0) to (z0 + run, y1).
        private static void Ramp(GameObject root, string name, float x, float z0, float y0, float run, float y1, Material material)
        {
            const float thick = .3f;
            float length = Mathf.Sqrt(run * run + (y1 - y0) * (y1 - y0));
            var rotation = Quaternion.Euler(-Mathf.Atan2(y1 - y0, run) * Mathf.Rad2Deg, 0f, 0f);
            Vector3 middle = new Vector3(x, (y0 + y1) * .5f, z0 + run * .5f);
            Box(root, name, middle - rotation * Vector3.up * (thick * .5f), new Vector3(3f, thick, length), material, rotation);
        }

        private static void Box(GameObject root, string name, Vector3 centre, Vector3 size, Material material, Quaternion rotation)
        {
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name; box.transform.SetParent(root.transform, false);
            box.transform.localPosition = centre; box.transform.localRotation = rotation; box.transform.localScale = size;
            // One metre a tile on the top face, so a sliding foot shows against the squares.
            var own = new Material(material) { mainTextureScale = new Vector2(size.x, size.z) };
            box.GetComponent<Renderer>().sharedMaterial = own;
        }

        private static Material Checker(Color light, Color dark)
        {
            const int size = 256;
            var texture = new Texture2D(size, size, TextureFormat.RGB24, true) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 8 };
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    bool half = (x < size / 2) ^ (y < size / 2);
                    int edge = Mathf.Min(x % (size / 2), y % (size / 2));
                    pixels[y * size + x] = edge < 2 ? Color.Lerp(dark, Color.black, .45f) : half ? light : dark;
                }
            texture.SetPixels(pixels); texture.Apply(true);
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var material = new Material(shader) { mainTexture = texture };
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", .12f);
            return material;
        }

        public static List<GymSegment> Course(float guestMaxHealth)
        {
            var list = new List<GymSegment>();
            GymInput In(float x, float y, float yaw = 0f, bool sprint = false) => new GymInput { move = new Vector2(x, y), yaw = yaw, sprint = sprint };
            GymSegment Add(string who, string name, float seconds, Func<float, GymInput> input, float expect = -1f, string note = null)
            {
                var segment = new GymSegment { who = who, name = who.Substring(0, 1) + "_" + name, seconds = seconds, input = input, expectSpeed = expect, note = note ?? name.Replace('_', ' ') };
                list.Add(segment); return segment;
            }
            const float d = .7071f, tau = Mathf.PI * 2f;
            float guestRun = GameConfig.Instance != null ? GameConfig.Instance.survivorMoveSpeed : 6f;
            float guestCrouch = GameConfig.Instance != null ? GameConfig.Instance.survivorCrouchSpeed : 2.6f;
            float guestOil = GameConfig.Instance != null ? GameConfig.Instance.survivorOilSlowSpeed : 2f;
            float walk = GameConfig.Instance != null ? GameConfig.Instance.hunterWalkSpeed : 2.16f;
            float sprint = GameConfig.Instance != null ? GameConfig.Instance.hunterSprintSpeed : 5.25f;

            // ---------------------------------------------------------------- the guest
            Add("guest", "idle", 3f, t => In(0, 0)).settle = .3f;
            Add("guest", "walk_fwd", 3f, t => In(0, .3f), guestRun * .3f, "walk forward (stick at 30%)");
            Add("guest", "jog_fwd", 3f, t => In(0, .55f), guestRun * .55f, "jog forward (stick at 55%)");
            Add("guest", "run_fwd", 3f, t => In(0, 1), guestRun, "run forward");
            Add("guest", "walk_stop", 3f, t => In(0, t < 1.5f ? .3f : 0), -1f, "walk, then let go of the stick (the stop's settle)");
            Add("guest", "run_stop", 3f, t => In(0, t < 1.5f ? 1 : 0), -1f, "run, then let go of the stick");
            Add("guest", "strafe_right", 3f, t => In(1, 0), guestRun, "strafe right, full stick");
            Add("guest", "strafe_left", 3f, t => In(-1, 0), guestRun, "strafe left, full stick");
            Add("guest", "back", 3f, t => In(0, -1), guestRun, "back up, full stick");
            Add("guest", "fwd_right", 2.5f, t => In(d, d), guestRun, "forward-right diagonal");
            Add("guest", "fwd_left", 2.5f, t => In(-d, d), guestRun, "forward-left diagonal");
            Add("guest", "back_right", 2.5f, t => In(d, -d), guestRun, "back-right diagonal");
            Add("guest", "back_left", 2.5f, t => In(-d, -d), guestRun, "back-left diagonal");
            Add("guest", "slow_strafe_right", 3f, t => In(.25f, 0), guestRun * .25f, "slow strafe right (stick at 25%)");
            Add("guest", "slow_back", 3f, t => In(0, -.25f), guestRun * .25f, "slow back up (stick at 25%)");
            // Slower than a jog can be played without its feet sliding: the side and back walks' own range.
            Add("guest", "creep_strafe_right", 3f, t => In(.12f, 0), guestRun * .12f, "creep strafe right (stick at 12%)");
            Add("guest", "creep_back", 3f, t => In(0, -.12f), guestRun * .12f, "creep back up (stick at 12%)");
            Add("guest", "circle_stick", 4f, t => In(Mathf.Sin(t / 4f * tau), Mathf.Cos(t / 4f * tau)), guestRun, "stick swept through a full circle, facing held").viewYaw = 0f;
            Add("guest", "reverse", 4.5f, t => In(0, t < 1.5f ? 1 : t < 3f ? -1 : 1), -1f, "forward, straight back, forward again").viewYaw = 0f;
            Add("guest", "turning_run", 6f, t => In(0, 1, t < 3f ? 120f * t : 360f - 120f * (t - 3f)), guestRun, "running while turning 120 degrees a second, then back").viewYaw = 0f;
            Add("guest", "look_around", 5f, t => In(0, 0, 100f * Mathf.Sin(t / 2.5f * tau)), -1f, "standing, looking 100 degrees each way").settle = .2f;
            // Turning on the spot (phase 4): the look swings and holds; the body follows by stepping (BodyFacing's turn clips).
            Add("guest", "turn_50", 3f, t => In(0, 0, t < .3f ? 0f : 50f), -1f, "standing, look swings 50 degrees right and holds").settle = .2f;
            Add("guest", "turn_90", 3.5f, t => In(0, 0, t < .3f ? 0f : 90f), -1f, "standing, look swings 90 degrees right and holds").settle = .2f;
            Add("guest", "turn_180", 4f, t => In(0, 0, t < .3f ? 0f : -179f), -1f, "standing, look swings round 180 degrees and holds").settle = .2f;
            // Out of breath (phase 4): a five-second sprint (a run for a guest), then standing still.
            Add("guest", "breath", 9f, t => In(0, t < 5f ? 1f : 0f), -1f, "run five seconds, then stand: out of breath").settle = .2f;
            Add("guest", "look_small", 5f, t => In(0, 0, 55f * Mathf.Sin(t / 2.5f * tau)), -1f, "standing, looking 55 degrees each way (the body should not turn)").settle = .2f;
            // Aiming squares the body up to the look (the strafe stance): the eight-way set, as before phase 2.
            void Aimed(GymSegment s) { s.before = p => p.PresentationFlags.Value = NetworkPlayerCharacter.PresentAiming; s.after = p => p.PresentationFlags.Value = 0; }
            Aimed(Add("guest", "aim_strafe_right", 3f, t => In(1, 0), guestRun, "aiming, strafe right, full stick"));
            Aimed(Add("guest", "aim_back", 3f, t => In(0, -1), guestRun, "aiming, back up, full stick"));
            Add("guest", "stairs_jog", 5.5f, t => In(0, .55f), -1f, "jog up and down the stairs").start = new Vector3(StairsX, 0f, -4f);
            Add("guest", "stairs_run", 3.2f, t => In(0, 1), -1f, "run up and down the stairs").start = new Vector3(StairsX, 0f, -4f);
            Add("guest", "ramp15_jog", 6.5f, t => In(0, .55f), -1f, "jog over the 15 degree ramp").start = new Vector3(Ramp15X, 0f, -3f);
            Add("guest", "ramp30_jog", 5f, t => In(0, .55f), -1f, "jog over the 30 degree ramp").start = new Vector3(Ramp30X, 0f, -3f);
            Add("guest", "kerb_jog", 3f, t => In(0, .55f), -1f, "jog over a 15 cm kerb").start = new Vector3(KerbX, 0f, -3f);
            Add("guest", "jump_standing", 2f, t => In(0, 0), -1f, "jump on the spot").jumpAt = .4f;
            Add("guest", "jump_running", 2.6f, t => In(0, 1), -1f, "jump at a run").jumpAt = 1f;
            foreach (var (x, height) in new[] { (Ledge1X, 1f), (Ledge2X, 2f), (Ledge4X, 4f) })
                Add("guest", "drop_" + (int)height + "m", height > 3f ? 3f : 2.6f, t => In(0, 1), -1f, $"run off a {height} m ledge").start = new Vector3(x, height, -5f);
            // Phase 5: vaults and the window dive, started by the host as the game does (PerformVaultServer, PerformWindowDiveServer).
            Vault(Add("guest", "vault_tall_run", 2.4f, t => In(0, 1), -1f, "run at a 1 m box and vault it"), VaultTallX, VaultTallName, ProjectHollywood.Gameplay.VaultKind.Tall, .6f, -6f);
            Vault(Add("guest", "vault_tall_stand", 2.2f, t => In(0, 0), -1f, "vault a 1 m box from standing next to it"), VaultTallX, VaultTallName, ProjectHollywood.Gameplay.VaultKind.Tall, .3f, -1.9f);
            Vault(Add("guest", "vault_low_run", 2.4f, t => In(0, 1), -1f, "run at a 0.45 m box (a fallen barricade) and hop it"), VaultLowX, VaultLowName, ProjectHollywood.Gameplay.VaultKind.Low, .6f, -6f);
            Dive(Add("guest", "window_dive", 2.4f, t => In(0, 0), -1f, "dive out of a window (sill 0.9 m) and stay put"));
            Dive(Add("guest", "window_dive_run", 2.4f, t => In(0, t > .95f ? 1f : 0f), -1f, "dive out of a window and run on out of the roll"));

            void Vault(GymSegment s, float x, string obstacle, ProjectHollywood.Gameplay.VaultKind kind, float at, float fromZ)
            {
                s.start = new Vector3(x, 0f, fromZ); s.viewYaw = 0f; s.actAt = at;
                s.act = p =>
                {
                    var box = GameObject.Find(obstacle);
                    Vector3 to = Base + new Vector3(x, 0f, 1.5f);
                    p.PerformVaultServer(to, box ? box.transform : null, kind);
                    if (!p.IsVaulting) Debug.LogWarning($"[LocomotionGym] {s.name}: the vault did not start");
                };
            }
            void Dive(GymSegment s)
            {
                s.start = new Vector3(WindowX, 0f, -ProjectHollywood.Gameplay.HouseEscapeRules.InsideStand); s.viewYaw = 0f; s.actAt = .3f;
                s.act = p =>
                {
                    var wall = GameObject.Find(WindowName);
                    Vector3 from = Base + s.start, to = Base + new Vector3(WindowX, 0f, ProjectHollywood.Gameplay.HouseEscapeRules.OutsideLand);
                    if (!p.PerformWindowDiveServer(to, from, Base.y + WindowSill, wall ? wall.transform : null)) Debug.LogWarning($"[LocomotionGym] {s.name}: the dive did not start");
                };
            }
            void Crouched(GymSegment s) { s.before = p => p.IsCrouching.Value = true; s.after = p => p.IsCrouching.Value = false; }
            Crouched(Add("guest", "crouch_idle", 2f, t => In(0, 0)));
            Crouched(Add("guest", "crouch_fwd", 3f, t => In(0, 1), guestCrouch, "crouched, forward"));
            Crouched(Add("guest", "crouch_right", 3f, t => In(1, 0), guestCrouch, "crouched, strafe right"));
            Crouched(Add("guest", "crouch_left", 3f, t => In(-1, 0), guestCrouch, "crouched, strafe left"));
            Crouched(Add("guest", "crouch_back", 3f, t => In(0, -1), guestCrouch, "crouched, back up"));

            int hurt = Mathf.RoundToInt(guestMaxHealth * .4f), healthy = Mathf.RoundToInt(guestMaxHealth);
            void Hurt(GymSegment s) { s.before = p => p.Health.Value = hurt; s.after = p => p.Health.Value = healthy; }
            Hurt(Add("guest", "hurt_idle", 2f, t => In(0, 0)));
            Hurt(Add("guest", "hurt_run_fwd", 3f, t => In(0, 1), guestRun, "hurt (40% health), run forward"));
            Hurt(Add("guest", "hurt_walk_fwd", 3f, t => In(0, .3f), guestRun * .3f, "hurt, walk forward"));
            Hurt(Add("guest", "hurt_strafe_right", 3f, t => In(1, 0), guestRun, "hurt, strafe right"));

            // A fresh coat of oil staggers first; the wait lets that pass so the numbers are the slowed gait's.
            void Oiled(GymSegment s)
            {
                s.wait = 2.6f;
                s.before = p => p.ApplyOilSlowServer(30f);
                s.after = p => { p.IsOilSlowed.Value = false; p.OilSlowRemaining.Value = 0f; };
            }
            Oiled(Add("guest", "oil_fwd", 3f, t => In(0, 1), guestOil, "oil-slowed, forward"));
            Oiled(Add("guest", "oil_back", 3f, t => In(0, -1), guestOil, "oil-slowed, back up"));

            // ---------------------------------------------------------------- Diddy
            Add("diddy", "idle", 2.5f, t => In(0, 0)).settle = .3f;
            Add("diddy", "walk_fwd", 3f, t => In(0, 1), walk, "walk forward");
            Add("diddy", "sprint_fwd", 3f, t => In(0, 1, 0, true), sprint, "sprint forward");
            Add("diddy", "sprint_stop", 3f, t => In(0, t < 1.5f ? 1 : 0, 0, true), -1f, "sprint, then let go of the stick");
            Add("diddy", "walk_right", 3f, t => In(1, 0), walk, "walk, strafe right");
            Add("diddy", "sprint_right", 3f, t => In(1, 0, 0, true), sprint, "sprint, strafe right");
            Add("diddy", "walk_back", 3f, t => In(0, -1), walk, "walk, back up");
            Add("diddy", "sprint_back", 2.5f, t => In(0, -1, 0, true), sprint, "sprint, back up");
            Add("diddy", "sprint_circle", 4f, t => In(Mathf.Sin(t / 4f * tau), Mathf.Cos(t / 4f * tau), 0, true), sprint, "sprint, stick swept through a full circle").viewYaw = 0f;
            Add("diddy", "turn_90", 3.5f, t => In(0, 0, t < .3f ? 0f : 90f), -1f, "standing, look swings 90 degrees right and holds").settle = .2f;
            Add("diddy", "look_around", 5f, t => In(0, 0, 100f * Mathf.Sin(t / 2.5f * tau)), -1f, "standing, looking 100 degrees each way").settle = .2f;
            Add("diddy", "sprint_reverse", 4.5f, t => In(0, t < 1.5f ? 1 : t < 3f ? -1 : 1, 0, true), -1f, "sprint forward, straight back, forward again").viewYaw = 0f;
            Add("diddy", "stairs_walk", 6.5f, t => In(0, 1), -1f, "walk up and down the stairs").start = new Vector3(StairsX, 0f, -4f);
            Add("diddy", "stairs_sprint", 3.4f, t => In(0, 1, 0, true), -1f, "sprint up and down the stairs").start = new Vector3(StairsX, 0f, -4f);
            // His axe swing (CombatTimeline.AxeDuration 0.74 s plus its cooldown), standing, walking and walking at an angle in
            // front, where the hips turn toward the travel (the orientation warp) and the swing has to come from the chest.
            Add("diddy", "axe_standing", 3.4f, t => In(0, 0), -1f, "axe swing standing, twice").swingAt = new[] { .4f, 1.9f };
            // No speed is expected here: the axe's lunge carries him at about 3.4 m/s through the swing.
            Add("diddy", "axe_walking", 3.4f, t => In(0, 1), -1f, "axe swing walking forward, twice").swingAt = new[] { .6f, 2.1f };
            Add("diddy", "axe_walk_diagonal", 3.4f, t => In(d, d), -1f, "axe swing walking forward-right, twice").swingAt = new[] { .6f, 2.1f };
            return list;
        }
    }

    /// <summary>Raw RGB frames into ffmpeg, as ShowcaseEncoder does, at a size meant for review clips.</summary>
    internal sealed class GymEncoder : IDisposable
    {
        private readonly Process _process;
        private readonly Stream _input;

        public GymEncoder(string outFile, int width, int height, int fps, int crf)
        {
            var info = new ProcessStartInfo(ShowcaseEncoder.Ffmpeg,
                $"-y -loglevel error -f rawvideo -pix_fmt rgb24 -s {width}x{height} -r {fps} -i - -vf vflip " +
                $"-c:v libx264 -preset veryfast -crf {crf} -pix_fmt yuv420p -movflags +faststart \"{outFile}\"")
            { UseShellExecute = false, RedirectStandardInput = true, CreateNoWindow = true };
            _process = Process.Start(info);
            _input = _process.StandardInput.BaseStream;
        }

        public void Write(byte[] frame) => _input.Write(frame, 0, frame.Length);

        public void Dispose()
        {
            try { _input.Flush(); _input.Close(); } catch (IOException) { }
            if (!_process.WaitForExit(180000)) _process.Kill();
        }
    }

    // Drives the course from Update and samples from LateUpdate, after every pose layer and presenter has run.
    [DefaultExecutionOrder(20000)]
    internal sealed class LocomotionGymRunner : MonoBehaviour
    {
        public const int SimFps = 60, VideoFps = 30, PaneWidth = 640, PaneHeight = 360;
        /// <summary>A foot counts as down while its toe joint is within this of where it rests when standing (metres).</summary>
        public const float PlantedBand = .025f;
        /// <summary>A frame is a pop when a main bone lands this far (degrees) from where its last two frames were taking it.</summary>
        public const float PopDegrees = 12f, BigPopDegrees = 20f;
        /// <summary>The hips moving this far up or down in one frame is a jump in height, not gait (metres).</summary>
        public const float HipJump = .04f;

        public static readonly string[] Columns =
        {
            "segment", "who", "note", "seconds",
            "speed_mps",        // how fast the capsule moved once settled
            "expect_mps",       // the speed the course expects there, -1 where it does not say
            "key",              // the clip the base layer played most ("legacy" = Diddy's original clips)
            "key_switches",     // clip changes during the segment
            "rate_mean", "rate_max",   // playback rate of the base clip (-1 where the driver was not in charge)
            "stances", "stance_ms",    // planted-foot periods measured, and how long one lasts
            "slide_share",      // share of the body's travel the planted feet were dragged along with it (0 = planted, 0.2 = feet cover 80%)
            "slide_cm",         // how far a planted foot ends from where it landed, a stance
            "slide_side_cm",    // the part of that across the direction of travel
            "planted_cms",      // speed of a planted foot over the ground (what standing turns show)
            "shimmer_cm",       // frame-to-frame unevenness of a planted foot's movement
            "under_max_cm", "under_mean_cm", "over_max_cm", "over_mean_cm",   // planted feet below / above the real ground
            "hips_max_mps", "hips_p95_mps", "hip_jumps",   // vertical speed of the hips, and frames they jumped in height
            "judder_cv", "zero_move_share",   // unevenness of the capsule's own movement between frames, and frames it did not move at all
            "pops_12", "pops_20", "pop_max_deg", "pop_bone", "pop_max_cm",   // pose jumps
            "pose_ms",          // time in SkeletalActionPresentation.LateUpdate, per character per frame
            "body_off_max", "body_turn_deg",   // the drawn body's largest turn from the look (BodyFacing), and how far the body turned in the world over the steady part
        };

        private static readonly string[] MainBones =
        {
            "pelvis", "spine_01", "spine_02", "spine_03", "neck_01", "head",
            "upperarm_l", "lowerarm_l", "upperarm_r", "lowerarm_r", "thigh_l", "calf_l", "foot_l", "thigh_r", "calf_r", "foot_r",
        };
        private static readonly FieldInfo PlayRate = typeof(MotionDriver).GetField("_playSpeed", BindingFlags.NonPublic | BindingFlags.Instance);
        private static readonly FieldInfo JumpRequested = typeof(NetworkPlayerCharacter).GetField("_serverJumpRequested", BindingFlags.NonPublic | BindingFlags.Instance);
        private static readonly RaycastHit[] Hits = new RaycastHit[12];
        private static readonly CultureInfo Plain = CultureInfo.InvariantCulture;

        private sealed class Rig
        {
            public Transform pelvis, ballL, ballR;
            public Transform[] main;
            public Quaternion[] last, before;
            public Vector3 lastPelvis, beforePelvis;
            public int history;
        }

        private struct Sample
        {
            public float time, t;
            public int segment;
            public byte phase;   // 0 wait, 1 lead-in, 2 driven
            public bool teleport;
            public Vector3 pos, pelvis, ballL, ballR;
            public float yaw, bodyOff, groundL, groundR, speed, rate, popDeg, popCm;
            public float groundWeight, pelvisDrop, heightOff; public bool lockL, lockR;
            public int popBone;
            public string key;
            public long poseTicks;
            public int poseCalls;
        }

        public bool Done { get; private set; }
        public string Failure { get; private set; }
        public readonly List<string> SpeedMisses = new List<string>();

        private NetworkPlayerCharacter _guest, _hunter, _actor;
        private List<GymSegment> _segments;
        private string _folder, _label;
        private bool _video, _running, _prepared, _jumped, _acted;
        private int _swung;
        private int _index, _frame, _teleportFrames;
        private byte _phase;
        private float _segmentStart, _runTime, _startAt;
        private readonly Dictionary<NetworkPlayerCharacter, Rig> _rigs = new Dictionary<NetworkPlayerCharacter, Rig>();
        private readonly List<Sample> _samples = new List<Sample>(16384);
        private readonly List<(float from, float to)> _videoSpans = new List<(float, float)>();
        private long _lastTicks;
        private int _lastCalls;

        // Review cameras: side, front, top, readout.
        private readonly Camera[] _cameras = new Camera[4];
        private readonly RenderTexture[] _targets = new RenderTexture[4];
        private Texture2D _picture, _strip;
        private byte[] _buffer;
        private GymEncoder _encoder;
        private TextMesh _readout;
        private Vector3 _viewAt;
        private float _viewYaw, _stripAt;
        private int _videoFrames, _stripCount, _stripSkip;

        public void Begin(NetworkPlayerCharacter guest, NetworkPlayerCharacter hunter, List<GymSegment> segments, string folder, string label, bool video)
        {
            _guest = guest; _hunter = hunter; _segments = segments; _folder = folder; _label = label; _video = video;
            Directory.CreateDirectory(Path.Combine(folder, "strips"));
            BuildCameras();
            if (video) _encoder = new GymEncoder(Path.Combine(folder, "course.mp4"), PaneWidth * 2, PaneHeight * 2, VideoFps, 22);
            // Both start out of each other's sight: a guest near Diddy plays a fear reaction over its movement.
            Park(_guest); Park(_hunter);
            _lastTicks = SkeletalActionPresentation.PoseTicks; _lastCalls = SkeletalActionPresentation.PoseCalls;
            // A reaction started back in the arena (they spawn close together) has time to end before anything is measured.
            _index = 0; _running = true; _startAt = Time.time + 4f;
        }

        public void Close()
        {
            _running = false;
            if (_encoder != null) { _encoder.Dispose(); _encoder = null; }
            for (int i = 0; i < _cameras.Length; i++)
            {
                if (_cameras[i]) Destroy(_cameras[i].gameObject);
                if (_targets[i]) { _targets[i].Release(); Destroy(_targets[i]); }
            }
            if (_readout) Destroy(_readout.gameObject);
            if (_picture) Destroy(_picture);
            if (_strip) Destroy(_strip);
        }

        // ---------------------------------------------------------------- driving
        private void Update()
        {
            if (!_running || Done || Time.time < _startAt) return;
            try
            {
                if (_index >= _segments.Count) { Finish(); return; }
                var segment = _segments[_index];
                if (!_prepared) { Prepare(segment); return; }
                FollowWithGameCamera();
                float t = Time.time - _segmentStart, runStart = segment.wait + LocomotionGym.Lead;
                _runTime = t - runStart;
                if (t < runStart)
                {
                    _phase = (byte)(t < segment.wait ? 0 : 1);
                    _actor.SetBotInputServer(Vector2.zero, segment.yaw, false);
                }
                else if (_runTime < segment.seconds)
                {
                    _phase = 2;
                    var input = segment.input(_runTime);
                    _actor.SetBotInputServer(input.move, Mathf.Repeat(segment.yaw + input.yaw, 360f), input.sprint);
                    if (segment.jumpAt >= 0f && !_jumped && _runTime >= segment.jumpAt) { JumpRequested?.SetValue(_actor, true); _jumped = true; }
                    if (segment.swingAt != null && _swung < segment.swingAt.Length && _runTime >= segment.swingAt[_swung]) { _actor.PerformPrimaryAttackServer(); _swung++; }
                    if (segment.act != null && !_acted && _runTime >= segment.actAt) { _acted = true; segment.act(_actor); }
                }
                else
                {
                    _actor.SetBotInputServer(Vector2.zero, _actor.transform.eulerAngles.y, false);
                    segment.after?.Invoke(_actor);
                    _videoSpans.Add((_videoSpans.Count > 0 ? _videoSpans[_videoSpans.Count - 1].to : 0f, _videoFrames / (float)VideoFps));
                    _index++; _prepared = false; _phase = 0;
                }
            }
            catch (Exception e) { Fail(e); }
        }

        private void Prepare(GymSegment segment)
        {
            var actor = segment.who == "guest" ? _guest : _hunter;
            if (actor != _actor)
            {
                if (_actor != null) Park(_actor);
                _actor = actor;
                RigOf(actor).history = 0;
            }
            segment.before?.Invoke(actor);
            actor.TeleportServer(LocomotionGym.Base + segment.start + Vector3.up * .05f, segment.yaw);
            // Every segment starts with the drawn body square to the look (two standing segments in one spot are no teleport).
            actor.GetComponent<SkeletalActionPresentation>()?.Facing?.Snap();
            actor.SetBotInputServer(Vector2.zero, segment.yaw, false);
            Physics.SyncTransforms();
            _segmentStart = Time.time; _prepared = true; _jumped = false; _acted = false; _swung = 0; _teleportFrames = 3; _phase = 0; _runTime = -segment.wait - LocomotionGym.Lead;
            // The cameras look across the direction of travel, so a foot's slide runs along the picture.
            var middle = segment.input(segment.seconds * .5f);
            float travel = middle.move.sqrMagnitude > .01f ? Mathf.Atan2(middle.move.x, middle.move.y) * Mathf.Rad2Deg : 0f;
            _viewYaw = float.IsNaN(segment.viewYaw) ? segment.yaw + travel : segment.viewYaw;
            _viewAt = actor.transform.position;
            _stripAt = Mathf.Max(segment.settle, segment.seconds * .5f - .25f); _stripCount = 0; _stripSkip = 0;
        }

        // The host's own character looks where the game camera points (HeadLookPresenter). Driven as a bot its camera is left
        // wherever it was, and the head would twist toward that spot; a player's camera is behind them, looking their way.
        private void FollowWithGameCamera()
        {
            var camera = Camera.main;
            if (camera == null || _actor != NetworkPlayerCharacter.LocalPlayer) return;
            var body = _actor.transform;
            camera.transform.SetPositionAndRotation(body.position + Vector3.up * 1.62f - body.forward * 2.1f, Quaternion.Euler(0f, body.eulerAngles.y, 0f));
        }

        private void Park(NetworkPlayerCharacter actor)
        {
            Vector3 spot = LocomotionGym.Base + LocomotionGym.Parking + (actor == _hunter ? Vector3.forward * 25f : Vector3.zero);
            actor.TeleportServer(spot + Vector3.up * .05f, 0f);
            actor.SetBotInputServer(Vector2.zero, 0f, false);
        }

        private void Fail(Exception e)
        {
            Failure = e.ToString(); Debug.LogException(e);
            Done = true; _running = false;
        }

        // ---------------------------------------------------------------- sampling
        private void LateUpdate()
        {
            if (!_running || Done || !_prepared || _actor == null) return;
            try
            {
                TakeSample();
                if (_frame++ % (SimFps / VideoFps) == 0) Picture();
            }
            catch (Exception e) { Fail(e); }
        }

        private Rig RigOf(NetworkPlayerCharacter actor)
        {
            if (_rigs.TryGetValue(actor, out var rig)) return rig;
            var root = actor.Role.Value == PlayerRole.Hunter ? actor.hunterVisualRoot : actor.survivorVisualRoot;
            // The same lookup MotionRigBinding makes: the first transform of each name under the visual root.
            var byName = new Dictionary<string, Transform>();
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (!byName.ContainsKey(t.name)) byName[t.name] = t;
            Transform Bone(string name) => byName.TryGetValue(name, out var bone) ? bone : throw new InvalidOperationException($"{root.name} has no bone '{name}'");
            rig = new Rig { pelvis = Bone("pelvis"), ballL = Bone("ball_l"), ballR = Bone("ball_r"), main = MainBones.Select(Bone).ToArray() };
            rig.last = new Quaternion[rig.main.Length]; rig.before = new Quaternion[rig.main.Length];
            _rigs[actor] = rig;
            return rig;
        }

        private void TakeSample()
        {
            // The gym drives a guest no camera may draw. With the phone profile (PH_EMULATE_PHONE=1) it keeps the phone's own level of
            // detail instead, so the guest's segments measure another character on a phone and Diddy's the phone's own player.
            ProjectHollywood.Motion.FootGrounding.ForceFullDetail = Environment.GetEnvironmentVariable("PH_EMULATE_PHONE") != "1";
            var rig = RigOf(_actor);
            var motion = _actor.GetComponent<SkeletalActionPresentation>().Motion;
            var sample = new Sample
            {
                time = Time.time, t = _runTime, segment = _index, phase = _phase, teleport = _teleportFrames > 0,
                pos = _actor.transform.position, yaw = _actor.transform.eulerAngles.y,
                bodyOff = _actor.GetComponent<SkeletalActionPresentation>().BodyYawOffset,
                groundWeight = _actor.GetComponent<SkeletalActionPresentation>().Grounding?.Weight ?? 0f,
                pelvisDrop = _actor.GetComponent<SkeletalActionPresentation>().Grounding?.PelvisOffset ?? 0f,
                heightOff = _actor.GetComponent<SkeletalActionPresentation>().Grounding?.HeightOffset ?? 0f,
                lockL = _actor.GetComponent<SkeletalActionPresentation>().Grounding?.LeftLocked ?? false,
                lockR = _actor.GetComponent<SkeletalActionPresentation>().Grounding?.RightLocked ?? false,
                pelvis = rig.pelvis.position, ballL = rig.ballL.position, ballR = rig.ballR.position,
                key = motion != null ? motion.CurrentKey : "none", speed = motion != null ? motion.Speed : 0f,
                rate = motion != null && PlayRate != null && motion.CurrentKey != "legacy" ? (float)PlayRate.GetValue(motion) : -1f,
                popBone = -1,
            };
            sample.groundL = Ground(sample.ballL); sample.groundR = Ground(sample.ballR);
            // A pose jump is judged against the two frames before; across a teleport those belong to the last segment.
            if (_teleportFrames > 0) { _teleportFrames--; rig.history = 0; }

            // How far each main bone landed from where its last two frames were taking it.
            for (int i = 0; i < rig.main.Length; i++)
            {
                Quaternion now = rig.main[i].localRotation;
                if (rig.history >= 2)
                {
                    Quaternion expected = rig.last[i] * Quaternion.Inverse(rig.before[i]) * rig.last[i];
                    float off = Quaternion.Angle(expected, now);
                    if (off > sample.popDeg) { sample.popDeg = off; sample.popBone = i; }
                }
                rig.before[i] = rig.last[i]; rig.last[i] = now;
            }
            Vector3 pelvisLocal = rig.pelvis.localPosition;
            if (rig.history >= 2) sample.popCm = (pelvisLocal - (rig.lastPelvis * 2f - rig.beforePelvis)).magnitude * 100f;
            rig.beforePelvis = rig.lastPelvis; rig.lastPelvis = pelvisLocal;
            if (rig.history < 2) rig.history++;

            long ticks = SkeletalActionPresentation.PoseTicks; int calls = SkeletalActionPresentation.PoseCalls;
            sample.poseTicks = ticks - _lastTicks; sample.poseCalls = calls - _lastCalls; _lastTicks = ticks; _lastCalls = calls;
            _samples.Add(sample);
        }

        private static float Ground(Vector3 at)
        {
            int count = Physics.RaycastNonAlloc(at + Vector3.up * .6f, Vector3.down, Hits, 4f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float best = float.NaN, nearest = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                var hit = Hits[i];
                if (hit.distance >= nearest || hit.collider.GetComponentInParent<NetworkPlayerCharacter>() != null) continue;
                nearest = hit.distance; best = hit.point.y;
            }
            return best;
        }

        // ---------------------------------------------------------------- pictures
        private void BuildCameras()
        {
            string[] names = { "side", "front", "top", "readout" };
            for (int i = 0; i < 4; i++)
            {
                var camera = new GameObject("Gym camera " + names[i]).AddComponent<Camera>();
                camera.enabled = false; camera.nearClipPlane = .1f; camera.farClipPlane = 250f; camera.fieldOfView = 34f;
                camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.13f, .15f, .19f);
                camera.cullingMask = i == 3 ? 1 << LocomotionGym.InfoLayer : ~((1 << LocomotionGym.InfoLayer) | (1 << 5));
                _targets[i] = new RenderTexture(PaneWidth, PaneHeight, 24) { antiAliasing = i == 3 ? 1 : 2 };
                camera.targetTexture = _targets[i];
                _cameras[i] = camera;
            }
            _cameras[2].orthographic = true; _cameras[2].orthographicSize = 2.7f;
            // The readout is a text mesh on a layer of its own, far under the gym, seen by its own camera.
            var readoutCamera = _cameras[3];
            readoutCamera.orthographic = true; readoutCamera.orthographicSize = 1.8f; readoutCamera.backgroundColor = new Color(.06f, .07f, .09f);
            readoutCamera.transform.position = new Vector3(0f, -900f, -10f); readoutCamera.transform.rotation = Quaternion.identity;
            var text = new GameObject("Gym readout") { layer = LocomotionGym.InfoLayer };
            text.transform.position = new Vector3(-2.95f, -900f + 1.6f, 0f);
            _readout = text.AddComponent<TextMesh>();
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            _readout.font = font; _readout.fontSize = 44; _readout.characterSize = .075f; _readout.anchor = TextAnchor.UpperLeft; _readout.color = Color.white;
            if (font != null) text.GetComponent<MeshRenderer>().sharedMaterial = font.material;
            _picture = new Texture2D(PaneWidth * 2, PaneHeight * 2, TextureFormat.RGB24, false);
            _strip = new Texture2D(PaneWidth * 4, PaneHeight * 2, TextureFormat.RGB24, false);
            _buffer = new byte[PaneWidth * 2 * PaneHeight * 2 * 3];
        }

        private void Picture()
        {
            var segment = _segments[_index];
            bool stripDue = _phase == 2 && _runTime >= _stripAt && _stripCount < 8 && _stripSkip++ % 2 == 0;
            if (!_video && !stripDue) return;

            // Follow the body smoothly, as the game's own camera does, so the capsule's own stepping stays visible.
            Vector3 at = _actor.transform.position;
            _viewAt = _teleportFrames > 0 || (at - _viewAt).sqrMagnitude > 9f ? at : Vector3.Lerp(_viewAt, at, 1f - Mathf.Exp(-12f / VideoFps));
            Quaternion frame = Quaternion.Euler(0f, _viewYaw, 0f);
            Vector3 chest = _viewAt + Vector3.up * .95f;
            _cameras[0].transform.position = _viewAt + frame * new Vector3(4.4f, 1.25f, 0f); _cameras[0].transform.LookAt(chest - Vector3.up * .1f);
            _cameras[1].transform.position = _viewAt + frame * new Vector3(0f, 1.3f, 5.4f); _cameras[1].transform.LookAt(chest);
            _cameras[2].transform.position = _viewAt + Vector3.up * 9f; _cameras[2].transform.rotation = Quaternion.LookRotation(Vector3.down, frame * Vector3.forward);

            var previous = RenderTexture.active;
            var pane = new Rect(0, 0, PaneWidth, PaneHeight);
            if (_video)
            {
                var last = _samples[_samples.Count - 1];
                _readout.text = string.Format(Plain, "{0}\n{1}\n\nspeed {2:F2} m/s\nclip  {3}\nrate  {4}\n\n{5}   {6}",
                    segment.who.ToUpperInvariant(), segment.note, last.speed, last.key, last.rate < 0f ? "-" : last.rate.ToString("F2", Plain) + "x",
                    _label, _phase == 2 ? "" : "(standing by)");
                for (int i = 0; i < 4; i++)
                {
                    _cameras[i].Render();
                    RenderTexture.active = _targets[i];
                    _picture.ReadPixels(pane, i % 2 * PaneWidth, i < 2 ? PaneHeight : 0, false);
                }
                _picture.GetRawTextureData<byte>().CopyTo(_buffer);
                _encoder.Write(_buffer);
                _videoFrames++;
            }
            else _cameras[0].Render();

            if (stripDue)
            {
                RenderTexture.active = _targets[0];
                _strip.ReadPixels(pane, _stripCount % 4 * PaneWidth, (1 - _stripCount / 4) * PaneHeight, false);
                if (++_stripCount == 8)
                {
                    _strip.Apply(false);
                    File.WriteAllBytes(Path.Combine(_folder, "strips", segment.name + ".jpg"), _strip.EncodeToJPG(82));
                }
            }
            RenderTexture.active = previous;
        }

        // ---------------------------------------------------------------- numbers
        private void Finish()
        {
            Done = true; _running = false;
            if (_encoder != null) { _encoder.Dispose(); _encoder = null; }
            WriteFrames();
            WriteSegments();
            WriteMetrics();
            Debug.Log($"[LocomotionGym] {_segments.Count} segments, {_samples.Count} samples, {_videoFrames} video frames -> {_folder}");
        }

        private static string F(float value, string format = "F3") => float.IsNaN(value) ? "" : value.ToString(format, Plain);

        private static void Point(StringBuilder text, Vector3 v) =>
            text.Append('\t').Append(F(v.x, "F4")).Append('\t').Append(F(v.y, "F4")).Append('\t').Append(F(v.z, "F4"));

        private void WriteFrames()
        {
            var text = new StringBuilder(_samples.Count * 160);
            text.Append("i\ttime\tsegment\tphase\tt\tx\ty\tz\tyaw\tpelvis_x\tpelvis_y\tpelvis_z\tball_l_x\tball_l_y\tball_l_z\tball_r_x\tball_r_y\tball_r_z\tground_l\tground_r\tkey\tspeed\trate\tpop_deg\tpop_bone\tpop_cm\tteleport\tpose_ticks\tpose_calls\tbody_off\tground_w\tpelvis_drop\theight_off\tlock_l\tlock_r\n");
            for (int i = 0; i < _samples.Count; i++)
            {
                var s = _samples[i];
                text.Append(i).Append('\t').Append(F(s.time, "F4")).Append('\t').Append(_segments[s.segment].name).Append('\t').Append(s.phase).Append('\t').Append(F(s.t, "F4"));
                Point(text, s.pos); text.Append('\t').Append(F(s.yaw, "F2"));
                Point(text, s.pelvis); Point(text, s.ballL); Point(text, s.ballR);
                text.Append('\t').Append(F(s.groundL, "F4")).Append('\t').Append(F(s.groundR, "F4")).Append('\t').Append(s.key).Append('\t').Append(F(s.speed))
                    .Append('\t').Append(F(s.rate)).Append('\t').Append(F(s.popDeg, "F2")).Append('\t').Append(s.popBone < 0 ? "" : MainBones[s.popBone]).Append('\t').Append(F(s.popCm, "F2"))
                    .Append('\t').Append(s.teleport ? 1 : 0).Append('\t').Append(s.poseTicks).Append('\t').Append(s.poseCalls)
                    .Append('\t').Append(F(s.bodyOff, "F2")).Append('\t').Append(F(s.groundWeight, "F2")).Append('\t').Append(F(s.pelvisDrop, "F3"))
                    .Append('\t').Append(F(s.heightOff, "F3")).Append('\t').Append(s.lockL ? 1 : 0).Append('\t').Append(s.lockR ? 1 : 0).Append('\n');
            }
            File.WriteAllText(Path.Combine(_folder, "frames.tsv"), text.ToString());
        }

        private void WriteSegments()
        {
            var text = new StringBuilder("segment\twho\tnote\tvideo_from_s\tvideo_to_s\n");
            for (int i = 0; i < _segments.Count && i < _videoSpans.Count; i++)
                text.Append(_segments[i].name).Append('\t').Append(_segments[i].who).Append('\t').Append(_segments[i].note).Append('\t')
                    .Append(F(_videoSpans[i].from, "F2")).Append('\t').Append(F(_videoSpans[i].to, "F2")).Append('\n');
            File.WriteAllText(Path.Combine(_folder, "segments.tsv"), text.ToString());
            File.WriteAllText(Path.Combine(_folder, "run.txt"),
                $"label {_label}\nwritten {DateTime.Now:yyyy-MM-dd HH:mm}\nunity {Application.unityVersion}\nsimulated frames a second {SimFps}\nphysics tick {Time.fixedDeltaTime:F4} s\n" +
                $"phone emulated {(Environment.GetEnvironmentVariable("PH_EMULATE_PHONE") == "1" ? "yes" : "no")}\nsamples {_samples.Count}\nvideo frames {_videoFrames}\n" +
                $"stopwatch ticks a second {Stopwatch.Frequency}\n" + FootstepLine());
        }

        // How the footstep sounds went (StealthAudioDirector): steps decided, and how many came with a foot landing (phase 7).
        private static string FootstepLine()
        {
            var director = Object.FindFirstObjectByType<ProjectHollywood.Audio.StealthAudioDirector>();
            return director == null ? "footsteps: no director\n"
                : $"footsteps decided {director.FootstepDecisions}, with a foot landing {director.FootfallSyncedSteps}; feet seen landing {director.FootfallTouchdowns}, in view {director.FootfallInView}\n";
        }

        private static Vector2 Flat(Vector3 v) => new Vector2(v.x, v.z);

        private static float Median(List<float> values)
        {
            if (values.Count == 0) return float.NaN;
            values.Sort();
            return values[values.Count / 2];
        }

        private static float Percentile(List<float> sorted, float share) => sorted.Count == 0 ? float.NaN : sorted[Mathf.Clamp(Mathf.RoundToInt((sorted.Count - 1) * share), 0, sorted.Count - 1)];

        private void WriteMetrics()
        {
            // Where each toe joint sits above the capsule's base, and above the real ground, when standing still.
            var rest = new Dictionary<string, (float l, float r, float groundL, float groundR)>();
            foreach (string who in _segments.Select(s => s.who).Distinct())
            {
                int idle = _segments.FindIndex(s => s.who == who && s.name.EndsWith("_idle") && !s.name.Contains("crouch") && !s.name.Contains("hurt"));
                var frames = _samples.Where(s => (idle < 0 ? _segments[s.segment].who == who : s.segment == idle) && !s.teleport && s.phase == 2).ToList();
                if (frames.Count == 0) frames = _samples.Where(s => _segments[s.segment].who == who).ToList();
                if (idle < 0)
                {
                    // No standing segment in this run: the lowest the toe joint goes stands in for where it rests.
                    var l = frames.Select(s => s.ballL.y - s.pos.y).OrderBy(v => v).ToList(); var r = frames.Select(s => s.ballR.y - s.pos.y).OrderBy(v => v).ToList();
                    rest[who] = (Percentile(l, .05f), Percentile(r, .05f), Percentile(l, .05f), Percentile(r, .05f));
                }
                else rest[who] = (Median(frames.Select(s => s.ballL.y - s.pos.y).ToList()), Median(frames.Select(s => s.ballR.y - s.pos.y).ToList()),
                    Median(frames.Where(s => !float.IsNaN(s.groundL)).Select(s => s.ballL.y - s.groundL).ToList()), Median(frames.Where(s => !float.IsNaN(s.groundR)).Select(s => s.ballR.y - s.groundR).ToList()));
            }

            var text = new StringBuilder(string.Join("\t", Columns)).Append('\n');
            float dt = 1f / SimFps;
            for (int index = 0; index < _segments.Count; index++)
            {
                var segment = _segments[index];
                var all = new List<int>(); var run = new List<int>(); var steady = new List<int>();
                for (int i = 0; i < _samples.Count; i++)
                {
                    if (_samples[i].segment != index) continue;
                    all.Add(i);
                    if (_samples[i].phase != 2) continue;
                    run.Add(i);
                    if (_samples[i].t >= segment.settle) steady.Add(i);
                }
                var row = new Dictionary<string, string> { ["segment"] = segment.name, ["who"] = segment.who, ["note"] = segment.note, ["seconds"] = F(segment.seconds, "F1"), ["expect_mps"] = F(segment.expectSpeed, "F2") };
                if (steady.Count >= 4)
                {
                    var (restL, restR, aboveL, aboveR) = rest[segment.who];

                    // The capsule's own movement between frames.
                    var steps = new List<float>();
                    for (int k = 1; k < steady.Count; k++) steps.Add((Flat(_samples[steady[k]].pos) - Flat(_samples[steady[k - 1]].pos)).magnitude);
                    float mean = steps.Average(), speed = mean / dt;
                    bool standing = speed <= .5f;
                    row["speed_mps"] = F(speed, "F2");
                    if (speed > .5f)
                    {
                        row["judder_cv"] = F(Mathf.Sqrt(steps.Select(v => (v - mean) * (v - mean)).Average()) / mean, "F2");
                        row["zero_move_share"] = F(steps.Count(v => v < .001f) / (float)steps.Count, "F2");
                    }
                    if (segment.expectSpeed > 0f && Mathf.Abs(speed - segment.expectSpeed) > .15f * segment.expectSpeed + .1f)
                        SpeedMisses.Add($"{segment.name}: {speed:F2} m/s, expected {segment.expectSpeed:F2}");

                    var keys = steady.Select(i => _samples[i].key).GroupBy(k => k).OrderByDescending(g => g.Count()).First();
                    row["key"] = keys.Key;
                    int switches = 0; for (int k = 1; k < run.Count; k++) if (_samples[run[k]].key != _samples[run[k - 1]].key) switches++;
                    row["key_switches"] = switches.ToString(Plain);
                    var rates = steady.Select(i => _samples[i].rate).Where(v => v > 0f).ToList();
                    row["rate_mean"] = rates.Count > 0 ? F(rates.Average(), "F2") : "-1"; row["rate_max"] = rates.Count > 0 ? F(rates.Max(), "F2") : "-1";

                    // Planted feet.
                    int stances = 0, moving = 0, shimmerCount = 0, underCount = 0, overCount = 0;
                    float signed = 0f, body = 0f, net = 0f, side = 0f, path = 0f, seconds = 0f, shimmer = 0f, underMax = 0f, underSum = 0f, overMax = 0f, overSum = 0f;
                    for (int foot = 0; foot < 2; foot++)
                    {
                        float restHeight = foot == 0 ? restL : restR, restAbove = foot == 0 ? aboveL : aboveR;
                        Vector3 Ball(int i) => foot == 0 ? _samples[i].ballL : _samples[i].ballR;
                        bool Planted(int i) => !_samples[i].teleport && Ball(i).y - _samples[i].pos.y <= restHeight + PlantedBand;
                        int from = -1;
                        for (int k = 0; k <= steady.Count; k++)
                        {
                            bool down = k < steady.Count && Planted(steady[k]) && (k == 0 || steady[k] == steady[k - 1] + 1);
                            if (down)
                            {
                                if (from < 0) from = k;
                                var sample = _samples[steady[k]]; float ground = foot == 0 ? sample.groundL : sample.groundR;
                                if (!float.IsNaN(ground) && !float.IsNaN(restAbove))
                                {
                                    float error = Ball(steady[k]).y - ground - restAbove;
                                    if (error < 0f) { underMax = Mathf.Max(underMax, -error); underSum += -error; underCount++; }
                                    else { overMax = Mathf.Max(overMax, error); overSum += error; overCount++; }
                                }
                                continue;
                            }
                            if (from < 0) continue;
                            int a = from, b = k - 1; from = -1;
                            // A stance cut by the window's edge is not a whole stance, unless the body is standing: then the feet are down throughout.
                            if (b - a < 2 || (!standing && (a == 0 || k >= steady.Count))) continue;
                            Vector2 footMove = Flat(Ball(steady[b])) - Flat(Ball(steady[a])), bodyMove = Flat(_samples[steady[b]].pos) - Flat(_samples[steady[a]].pos);
                            Vector2 even = footMove / (b - a);
                            for (int j = a + 1; j <= b; j++)
                            {
                                Vector2 step = Flat(Ball(steady[j])) - Flat(Ball(steady[j - 1]));
                                path += step.magnitude; shimmer += (step - even).sqrMagnitude; shimmerCount++;
                            }
                            stances++; net += footMove.magnitude; seconds += (b - a) * dt;
                            if (bodyMove.magnitude > .05f)
                            {
                                Vector2 along = bodyMove.normalized; float with = Vector2.Dot(footMove, along);
                                signed += with; body += bodyMove.magnitude; side += (footMove - along * with).magnitude; moving++;
                            }
                        }
                    }
                    row["stances"] = stances.ToString(Plain);
                    if (stances > 0)
                    {
                        row["stance_ms"] = F(seconds / stances * 1000f, "F0");
                        row["slide_cm"] = F(net / stances * 100f, "F1");
                        row["planted_cms"] = F(path / Mathf.Max(seconds, .0001f) * 100f, "F1");
                        row["shimmer_cm"] = F(Mathf.Sqrt(shimmer / Mathf.Max(1, shimmerCount)) * 100f, "F2");
                    }
                    if (body > .2f) { row["slide_share"] = F(signed / body, "F3"); row["slide_side_cm"] = F(side / Mathf.Max(1, moving) * 100f, "F1"); }
                    row["under_max_cm"] = F(underMax * 100f, "F1"); row["under_mean_cm"] = F(underCount > 0 ? underSum / underCount * 100f : 0f, "F1");
                    row["over_max_cm"] = F(overMax * 100f, "F1"); row["over_mean_cm"] = F(overCount > 0 ? overSum / overCount * 100f : 0f, "F1");
                }
                if (run.Count >= 2)
                {
                    var hips = new List<float>(); int jumps = 0;
                    for (int k = 1; k < run.Count; k++)
                    {
                        if (run[k] != run[k - 1] + 1 || _samples[run[k]].teleport) continue;
                        float rise = Mathf.Abs(_samples[run[k]].pelvis.y - _samples[run[k - 1]].pelvis.y);
                        hips.Add(rise / dt); if (rise > HipJump) jumps++;
                    }
                    hips.Sort();
                    row["hips_max_mps"] = F(hips.Count > 0 ? hips[hips.Count - 1] : 0f, "F2"); row["hips_p95_mps"] = F(Percentile(hips, .95f), "F2"); row["hip_jumps"] = jumps.ToString(Plain);
                }
                // Pose jumps are counted over the whole segment: the lead-in and the first steps are where clips change.
                int pops = 0, bigPops = 0, popBone = -1; float popMax = 0f, popCm = 0f; long ticks = 0; int calls = 0;
                foreach (int i in all)
                {
                    var s = _samples[i]; ticks += s.poseTicks; calls += s.poseCalls;
                    if (s.teleport) continue;
                    if (s.popDeg > PopDegrees) pops++;
                    if (s.popDeg > BigPopDegrees) bigPops++;
                    if (s.popDeg > popMax) { popMax = s.popDeg; popBone = s.popBone; }
                    popCm = Mathf.Max(popCm, s.popCm);
                }
                row["pops_12"] = pops.ToString(Plain); row["pops_20"] = bigPops.ToString(Plain); row["pop_max_deg"] = F(popMax, "F1");
                row["pop_bone"] = popBone < 0 ? "" : MainBones[popBone]; row["pop_max_cm"] = F(popCm, "F1");
                row["pose_ms"] = calls > 0 ? F((float)(ticks * 1000.0 / Stopwatch.Frequency / calls), "F4") : "";
                // The drawn body: its largest turn from the look, and how far it turned in the world (standing and looking round,
                // phase 2 wants none inside 70 degrees).
                float offMax = 0f, bodyTurn = 0f; bool hasBody = false; float lastBody = 0f;
                foreach (int i in steady)
                {
                    var s = _samples[i];
                    if (s.teleport) { hasBody = false; continue; }
                    offMax = Mathf.Max(offMax, Mathf.Abs(s.bodyOff));
                    float body = s.yaw + s.bodyOff;
                    if (hasBody) bodyTurn += Mathf.Abs(Mathf.DeltaAngle(lastBody, body));
                    lastBody = body; hasBody = true;
                }
                row["body_off_max"] = F(offMax, "F1"); row["body_turn_deg"] = F(bodyTurn, "F1");
                text.Append(string.Join("\t", Columns.Select(c => row.TryGetValue(c, out string value) ? value : ""))).Append('\n');
            }
            File.WriteAllText(Path.Combine(_folder, "metrics.tsv"), text.ToString());
        }
    }
}
#endif
