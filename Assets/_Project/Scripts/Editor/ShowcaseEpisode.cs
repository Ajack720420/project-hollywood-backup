#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using ProjectHollywood.Config;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Interaction;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor.Tests
{
    // A scripted episode on the real game systems: the restaurant, the houses, Wal-Debt, the pool and grotto, the club and
    // the mansion, in order. Chases are the game's own AI (Diddy's brain and the guests' tactics) in a set place; the
    // closet search, the 360 Deal at the club and the betrayal in the mansion are staged by calling the same server
    // methods the game does (walk, hide, swing, pick up, sit down, sign, lock, search). The camera cuts between the guests
    // and Diddy. Frames go straight to ffmpeg; the sound events are written out for the soundtrack mix.
    //   EPISODE_TAKE   output folder under Recordings/Episode
    //   EPISODE_ACTS   comma list of acts to run (default all): restaurant,houses,walmart,pool,club,mansion
    //   EPISODE_NOVIDEO=1  run the script without rendering or encoding (fast, for debugging the choreography)
    //   EPISODE_INTRO=0    skip the title and character cards (to record a later act as its own clip)
    public sealed partial class ControllerMenuPlayTests
    {
        [UnityTest, Explicit, Timeout(14400000)]
        public IEnumerator RecordEpisode()
        {
            string take = Environment.GetEnvironmentVariable("EPISODE_TAKE") ?? "take1";
            var only = (Environment.GetEnvironmentVariable("EPISODE_ACTS") ?? "").Split(',').Select(a => a.Trim()).Where(a => a.Length > 0).ToArray();
            bool video = Environment.GetEnvironmentVariable("EPISODE_NOVIDEO") != "1";
            string dir = Path.Combine("Recordings/Episode", take); Directory.CreateDirectory(dir);
            SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
            var start = SessionController.Instance.StartSoloAsync("DetroitNeighborhood", SoloRole.Survivor, SoloDifficulty.Normal, 4, 18901);
            yield return Until(() => start.IsCompleted, "Solo host did not start");
            Assert.IsTrue(start.Result.success, start.Result.errorMessage);
            yield return UntilNeighborhoodLoaded();

            var settings = RuntimePlayerSettings.Data;
            settings.antiAliasing = 2; settings.shadows = 0; settings.textureLimit = 0; settings.renderScale = 1f; settings.frameLimit = 0; settings.vSync = false; settings.brightness = 3.8f;
            RuntimePlayerSettings.Apply();
            var pipeline = UniversalRenderPipeline.asset;
            if (pipeline != null) { pipeline.renderScale = 1f; pipeline.shadowDistance = 26f; pipeline.mainLightShadowmapResolution = 1024; }

            var match = MatchStateNetwork.Instance;
            yield return Until(() => match.Phase.Value == MatchPhase.Playing, "Solo match did not start on its own", 150);
            var diddy = Object.FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None).Where(c => c.IsSpawned).Single(c => c.Role.Value == PlayerRole.Hunter);
            var me = NetworkPlayerCharacter.LocalPlayer;
            me.IsBot.Value = true;
            if (!me.GetComponent<SurvivorTactics>()) me.gameObject.AddComponent<SurvivorBotController>();
            match.AssignSurvivorLooksServer();
            yield return null;
            var guests = Object.FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None)
                .Where(c => c.IsSpawned && c.Role.Value == PlayerRole.Survivor).OrderBy(c => c.SurvivorLook.Value).ToList();
            CollectionAssert.AreEqual(SurvivorCharacters.Names, guests.Select(g => g.PlayerNameNet.Value.ToString()), "the cast is the four characters");

            // Re-shooting a later act to splice into a take: who was already out, and what the scoreboard clock read.
            foreach (var index in (Environment.GetEnvironmentVariable("EPISODE_OUT") ?? "").Split(',').Where(s => s.Trim().Length > 0).Select(s => int.Parse(s.Trim())))
            {
                var g = guests[index]; g.Health.Value = 0; g.IsAlive.Value = false;
                match.OnSurvivorEliminatedServer(g, diddy.OwnerClientId);
            }
            yield return null;
            if (int.TryParse(Environment.GetEnvironmentVariable("EPISODE_TRAITOR"), out var traitorIndex)) { guests[traitorIndex].IsTraitor.Value = true; match.DealSigned.Value = true; }
            var episode = new Episode(match, diddy, guests, dir, video);
            if (float.TryParse(Environment.GetEnvironmentVariable("EPISODE_T0"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var t0)) episode.ClockOffset = t0;
            episode.Setup(Camera.main);
            yield return episode.Run(only);
            episode.Finish();
            Assert.Greater(episode.FrameCount, Episode.Fps * (only.Length > 0 ? 3 : 20), "the episode has some length");
        }
    }

    sealed class Episode
    {
        public const int Fps = 30, W = 1280, H = 720;
        public int FrameCount => _frame;
        /// <summary>Added to the scoreboard's match clock (EPISODE_T0), so a re-shot act matches the take it goes into.</summary>
        public float ClockOffset;

        private readonly MatchStateNetwork _match; private readonly NetworkPlayerCharacter _diddy; private readonly List<NetworkPlayerCharacter> _g;
        private readonly string _dir; private readonly bool _video; private readonly HunterBotController _brain;
        private Camera _main, _cam, _uiCam; private RenderTexture _target, _overlayTarget; private Material _composite; private Texture2D _pixels;
        private ShowcaseOverlay _overlay; private ShowcaseTimeline _timeline; private ShowcaseDirector _director; private ShowcaseEncoder _encoder; private ShowcaseConductor _conductor;
        private ShowcaseClock _clock; private GameObject _camGo; private ShowcaseShotAudit _audit;
        private int _frame; private float _started;
        private readonly Dictionary<NetworkPlayerCharacter, (Vector3 dest, bool sprint, float arrive)> _walks = new Dictionary<NetworkPlayerCharacter, (Vector3, bool, float)>();
        private static readonly Color Red = new Color(1f, .42f, .38f), Gold = new Color(1f, .86f, .4f), Cyan = new Color(.5f, .9f, 1f), White = Color.white;

        public Episode(MatchStateNetwork match, NetworkPlayerCharacter diddy, List<NetworkPlayerCharacter> guests, string dir, bool video)
        {
            _match = match; _diddy = diddy; _g = guests; _dir = dir; _video = video; _brain = diddy.GetComponent<HunterBotController>();
        }

        private float Now() => _frame / (float)Fps;
        private bool Over => _match.Phase.Value != MatchPhase.Playing;
        private static float Flat(Vector3 a, Vector3 b) { a.y = b.y = 0; return Vector3.Distance(a, b); }
        private string Name(NetworkPlayerCharacter c) => c == _diddy ? "DIDDY" : c.PlayerNameNet.Value.ToString().ToUpperInvariant();

        // ------------------------------------------------------------------ setup and frames

        public void Setup(Camera main)
        {
            _main = main; Assert.IsNotNull(main);
            _camGo = new GameObject("EpisodeCamera"); _cam = _camGo.AddComponent<Camera>(); _cam.CopyFrom(main); _cam.enabled = false;
            // Over-the-shoulder shots sit a hand's width from a jacket. EPISODE_NEAR overrides it (GPU hang hunt).
            _cam.nearClipPlane = float.TryParse(Environment.GetEnvironmentVariable("EPISODE_NEAR"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var near) ? near : .05f;
            var mainData = main.GetUniversalAdditionalCameraData(); var data = _cam.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true; data.volumeLayerMask = mainData.volumeLayerMask; data.volumeTrigger = _camGo.transform; data.renderShadows = true;
            main.cullingMask = 0;
            _target = new RenderTexture(W, H, 24) { antiAliasing = 4 }; _cam.targetTexture = _target;
            _pixels = new Texture2D(W, H, TextureFormat.RGB24, false);
            // The overlay has its own camera and texture, laid over each finished frame after the lens blur.
            const int uiLayer = 5;
            _cam.cullingMask &= ~(1 << uiLayer);
            var uiGo = new GameObject("EpisodeOverlayCamera"); uiGo.transform.SetParent(_camGo.transform, false);
            _uiCam = uiGo.AddComponent<Camera>(); _uiCam.enabled = false; _uiCam.clearFlags = CameraClearFlags.SolidColor; _uiCam.backgroundColor = Color.clear;
            _uiCam.cullingMask = 1 << uiLayer; _uiCam.allowHDR = false; _uiCam.allowMSAA = false;
            var uiData = _uiCam.GetUniversalAdditionalCameraData(); uiData.renderPostProcessing = false; uiData.renderShadows = false;
            _overlayTarget = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32); _uiCam.targetTexture = _overlayTarget;
            _composite = new Material(Shader.Find("Hidden/ShowcaseOverlayComposite"));
            _overlay = new ShowcaseOverlay(_uiCam); _timeline = new ShowcaseTimeline(); _director = new ShowcaseDirector(_cam) { MaxHold = 6.5f, Diddy = _diddy, Lens = Environment.GetEnvironmentVariable("EPISODE_LENS") != "0" };
            foreach (var t in _overlay.Root.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = uiLayer;
            _audit = new ShowcaseShotAudit(_director, _cam);
            _timeline.LivePath = Path.Combine(_dir, "events.live.csv"); File.WriteAllText(_timeline.LivePath, "");
            if (_video) _encoder = new ShowcaseEncoder(Path.Combine(_dir, "silent.mp4"), W, H, Fps);
            Time.captureFramerate = Fps;
            Assert.IsTrue(ShowcaseClock.Available, "Netcode's time field moved: the clock fix needs updating");
            _clock = new ShowcaseClock(); Unity.Netcode.NetworkUpdateLoop.RegisterNetworkUpdate(_clock, Unity.Netcode.NetworkUpdateStage.Initialization);
            _conductor = new ShowcaseConductor(_match, _diddy, _brain, _g, _director, _overlay, _timeline) { Montage = false };
            _started = Time.time;
            // The night lighting (indoor ambient, fog) follows the camera it is told about: this one, not the parked player's.
            var night = NightLightingDirector.Instance; if (night) night.viewOverride = _camGo.transform;
            AmbientNpc.ViewOverride = _camGo.transform;
        }

        public void Finish()
        {
            Unity.Netcode.NetworkUpdateLoop.UnregisterNetworkUpdate(_clock, Unity.Netcode.NetworkUpdateStage.Initialization);
            _encoder?.Dispose(); _timeline.Write(Path.Combine(_dir, "events.csv"));
            _audit.Finish(Now(), _dir, Path.GetFileName(_dir));
            File.WriteAllText(Path.Combine(_dir, "summary.txt"), $"seconds={Now():F1} cuts={_director.Cuts} alive={string.Join(",", _g.Where(g => g.IsAlive.Value).Select(Name))} traitor={string.Join(",", _g.Where(g => g.IsTraitor.Value).Select(Name))}\n");
            var night = NightLightingDirector.Instance; if (night) night.viewOverride = null;
            AmbientNpc.ViewOverride = null;
            Object.Destroy(_target); Object.Destroy(_overlayTarget); Object.Destroy(_composite); Object.Destroy(_pixels); Object.Destroy(_camGo); Object.Destroy(_overlay.Root);
            _main.cullingMask = -1; Time.captureFramerate = 0; Time.timeScale = 1f;
            Debug.Log($"[Episode] {_frame} frames ({Now():F0} s)");
        }

        private void Shoot()
        {
            _overlay.Tick(1f / Fps); _director.Tick(1f / Fps, Now()); _audit.Sample(Now(), 1f / Fps);
            if (_video)
            {
                Canvas.ForceUpdateCanvases(); _cam.Render();
                _uiCam.fieldOfView = _cam.fieldOfView; _uiCam.Render(); Graphics.Blit(_overlayTarget, _target, _composite);
                RenderTexture.active = _target; _pixels.ReadPixels(new Rect(0, 0, W, H), 0, 0); RenderTexture.active = null; _encoder.Write(_pixels.GetRawTextureData());
            }
            _frame++;
        }

        // One video frame: the walkers step, the conductor reads the match, the frame is shot.
        private IEnumerator Step()
        {
            yield return null; Time.timeScale = 1f;
            if (_match.PhaseTimer.Value < 30f) _match.PhaseTimer.Value = 120f;   // the round clock never runs out mid-episode
            TickWalks();
            _conductor.Step(Now(), Time.time - _started + ClockOffset);
            float speed = _conductor.Speed(Now());
            Time.captureFramerate = speed < 1f ? Mathf.RoundToInt(Fps / speed) : Fps;
            Shoot();
        }

        private IEnumerator Hold(float seconds, Func<bool> until = null, Action tick = null, bool ignoreOver = false)
        {
            float end = Now() + seconds;
            while (Now() < end && (ignoreOver || !Over) && (until == null || !until())) { tick?.Invoke(); yield return Step(); }
        }

        private void TickWalks()
        {
            foreach (var pair in _walks.ToList())
            {
                var a = pair.Key; var w = pair.Value;
                if (!a || !a.IsAlive.Value) { _walks.Remove(a); continue; }
                Vector3 d = w.dest - a.transform.position;
                if (Flat(w.dest, a.transform.position) < w.arrive && Mathf.Abs(d.y) < 2.5f) { _walks.Remove(a); StopWalking(a); continue; }
                var follower = a.GetComponent<BotPathFollower>() ?? a.gameObject.AddComponent<BotPathFollower>();
                follower.SetDestination(w.dest); follower.Tick(w.sprint);
            }
        }

        private void StopWalking(NetworkPlayerCharacter a)
        {
            _walks.Remove(a);
            var follower = a.GetComponent<BotPathFollower>(); if (follower) follower.Clear();
            a.SetBotInputServer(Vector2.zero, a.transform.eulerAngles.y, false);
        }

        private void Walk(NetworkPlayerCharacter a, Vector3 to, bool sprint, float arrive = 1.2f) => _walks[a] = (to, sprint, arrive);
        private void Face(NetworkPlayerCharacter a, Vector3 at) => a.SetBotInputServer(Vector2.zero, StartPlanner.FacingYaw(a.transform.position, at), false);

        // Walks there; teleports after the timeout so a blocked route never stalls the script.
        private IEnumerator WalkTo(NetworkPlayerCharacter a, Vector3 to, bool sprint, float timeout, float arrive = 1.2f, Action tick = null)
        {
            Walk(a, to, sprint, arrive); float end = Now() + timeout;
            while (_walks.ContainsKey(a) && Now() < end && !Over) { tick?.Invoke(); yield return Step(); }
            if (_walks.ContainsKey(a)) { StopWalking(a); Debug.LogWarning($"[Episode] {Name(a)} did not reach {to} in {timeout:0} s: placed there"); Place(a, to, a.transform.eulerAngles.y); }
        }

        // ------------------------------------------------------------------ places

        private static Vector3 Spot(Vector3 p)
        {
            if (NavMesh.SamplePosition(p, out var hit, 5f, NavMesh.AllAreas))
            {
                if (Mathf.Abs(hit.position.y - p.y) > 1.2f || Flat(hit.position, p) > 2.5f) Debug.LogWarning($"[Episode] spot {p} landed at {hit.position}");
                return hit.position + Vector3.up * .05f;
            }
            Debug.LogWarning($"[Episode] no navmesh within 5 m of {p}"); return p;
        }

        // The first candidate that lands on the navmesh at the height asked for and has a complete path to the target.
        private static Vector3 Reachable(Vector3 target, params Vector3[] candidates)
        {
            var path = new NavMeshPath();
            foreach (var c in candidates)
            {
                if (!NavMesh.SamplePosition(c, out var hit, 2.5f, NavMesh.AllAreas) || Mathf.Abs(hit.position.y - c.y) > .4f) continue;
                if (!NavMesh.SamplePosition(target, out var goal, 2.5f, NavMesh.AllAreas)) return c;
                if (NavMesh.CalculatePath(hit.position, goal.position, NavMesh.AllAreas, path) && path.status == NavMeshPathStatus.PathComplete)
                { Debug.Log($"[Episode] reachable start {c} (navmesh {hit.position})"); return c; }
            }
            Debug.LogWarning($"[Episode] no reachable start among {candidates.Length} candidates for {target}: using the first");
            return candidates[0];
        }

        private void Place(NetworkPlayerCharacter a, Vector3 p, float yaw) { StopWalking(a); a.TeleportServer(Spot(p), yaw); }
        private void PlaceFacing(NetworkPlayerCharacter a, Vector3 p, Vector3 toward) => Place(a, p, StartPlanner.FacingYaw(Spot(p), toward));

        private void Ai(NetworkPlayerCharacter g, bool on) { var t = g.GetComponent<SurvivorTactics>(); if (t) t.enabled = on; if (!on) StopWalking(g); }
        private void DiddyAi(bool on) { _brain.enabled = on; if (!on) StopWalking(_diddy); }

        private void Quiet()
        {
            foreach (var g in _g) Ai(g, false);
            DiddyAi(false); _conductor.Cast = null;
        }

        private HidingSpotInteractable Closet(string objectName) =>
            Object.FindObjectsByType<HidingSpotInteractable>(FindObjectsSortMode.None).Single(s => s.name == objectName);

        private IEnumerator Frames(int n) { for (int i = 0; i < n; i++) yield return null; }

        // Title card over a slow orbit (outside) or a wide shot of the person the scene is about (inside).
        private IEnumerator Establish(string place, string tag, NetworkPlayerCharacter focus, Vector3? orbitCentre, float radius = 26f, float height = 14f, float seconds = 3f)
        {
            _conductor.PlaceOverride = place; _conductor.Manual = true;
            _overlay.Title(place, tag); _timeline.Add(Now(), "title2");
            if (orbitCentre.HasValue) _director.Orbit(orbitCentre.Value, radius, height, 9f, Now()); else _director.Cut(ShowcaseDirector.Shot.Wide, focus, Now());
            yield return Hold(seconds);
            _overlay.Title("", ""); _conductor.Manual = false;
        }

        // Every scene starts empty-handed at full health: no bat, helmet, gadget or ray gun (the spawn lots hand out a bat,
        // so that is taken back too). Anything they hold later they picked up on camera.
        private void Unarm(NetworkPlayerCharacter g)
        {
            g.Health.Value = GameConfig.Instance != null ? GameConfig.Instance.survivorMaxHealth : 100;
            g.BatDurability.Value = 0; g.SpatulaDurability.Value = 0; g.HelmetCharges.Value = 0;
            g.HeldGadget.Value = Gadget.None; g.GadgetCharges.Value = 0;
            g.FreezeCharges.Value = 0; g.TimeCharges.Value = 0; g.GreaseCharges.Value = 0; g.MedkitCount.Value = 0;
        }

        // The game's own chase: Diddy's brain and the cast's tactics, until the time is up or the whole cast has fallen (then
        // a few seconds on the aftermath).
        private IEnumerator Hunt(string place, float seconds, params NetworkPlayerCharacter[] cast) => Hunt(place, seconds, false, cast);

        // spare: a near miss, not a kill. Hits land (and say so) but the cast is quietly patched up half a second later,
        // because the story needs them later on.
        private IEnumerator Hunt(string place, float seconds, bool spare, params NetworkPlayerCharacter[] cast)
        {
            int full = GameConfig.Instance != null ? GameConfig.Instance.survivorMaxHealth : 100;
            var hurtAt = new Dictionary<NetworkPlayerCharacter, float>();
            _conductor.QuietHeals = true;   // Nia and Ice Spice are patched up quietly in every chase; the Maliks may fall
            _conductor.Cast = new HashSet<NetworkPlayerCharacter>(cast); _conductor.PlaceOverride = place; _conductor.Manual = false; _conductor.DiddyShotEvery = 8f;
            _director.MaxSeparation = 12f;
            _diddy.BabyOilCount.Value = 3;
            foreach (var g in _g) Ai(g, cast.Contains(g) && g.IsAlive.Value);
            DiddyAi(true);
            float fallenAt = -1f, logAt = 0f;
            yield return Hold(seconds, () =>
            {
                foreach (var c in cast)
                    {
                        if (!spare && c != _g[2] && c != _g[3]) continue;
                        if (!c.IsAlive.Value || c.Health.Value >= full) { hurtAt.Remove(c); continue; }
                        if (!hurtAt.ContainsKey(c)) hurtAt[c] = Now();
                        else if (Now() - hurtAt[c] > .5f) { c.Health.Value = full; hurtAt.Remove(c); }
                    }
                if (Now() >= logAt)
                {
                    logAt = Now() + 2f;
                    Debug.Log($"[Episode] hunt {place} t={Now():F0}: Diddy {_diddy.transform.position:F1} {_brain.State}; " + string.Join("; ", cast.Select(c => $"{Name(c)} {c.transform.position:F1} {(c.IsAlive.Value ? (c.IsHidden.Value ? "hidden" : "alive") : "dead")}")));
                }
                bool allDown = cast.All(g => !g.IsAlive.Value || g.HasEscaped.Value);
                if (allDown && fallenAt < 0f) fallenAt = Now();
                return fallenAt >= 0f && Now() > fallenAt + 3.5f;
            });
            Quiet(); _conductor.DiddyShotEvery = 0f; _conductor.QuietHeals = false;
        }

        // Swing until the target is out of the game (or the time is up); closes in first.
        private IEnumerator Slay(NetworkPlayerCharacter target, float timeout, Func<bool> stopWhen = null)
        {
            float end = Now() + timeout, nextSwing = Now() + .4f;
            while (Now() < end && !Over && target && target.IsAlive.Value && (stopWhen == null || !stopWhen()))
            {
                float d = Flat(target.transform.position, _diddy.transform.position);
                if (d > 1.5f) Walk(_diddy, target.transform.position, true, 1.2f);
                else { StopWalking(_diddy); Face(_diddy, target.transform.position); }
                if (Now() >= nextSwing && d < 2.0f && !_diddy.ActionBusy) { _diddy.PerformPrimaryAttackServer(); nextSwing = Now() + 1.7f; }
                yield return Step();
            }
            StopWalking(_diddy);
        }

        private NetworkPlayerCharacter FirstAlive(params int[] order) => order.Select(i => _g[i]).FirstOrDefault(g => g.IsAlive.Value && !g.IsTraitor.Value);

        // ------------------------------------------------------------------ the episode

        public IEnumerator Run(string[] only)
        {
            bool Wants(string act) => only.Length == 0 || only.Contains(act);
            _match.DealSigned.Value = true;   // until the club, a guest who falls is finished, not offered the deal
            foreach (var g in _g) g.GetComponent<SurvivorTactics>().enabled = false;
            _brain.enabled = false;
            yield return Frames(2);

            if (Environment.GetEnvironmentVariable("EPISODE_INTRO") != "0") yield return ColdOpen();
            else { _conductor.Manual = true; _conductor.PlaceOverride = ""; }
            if (Wants("restaurant")) { yield return Restaurant(); Report("restaurant"); }
            if (Wants("houses")) { yield return Houses(); Report("houses"); }
            if (Wants("walmart")) { yield return WalDebt(); Report("walmart"); }
            if (Wants("pool")) { yield return Pool(); Report("pool"); }
            if (Wants("club")) { yield return Club(); Report("club"); }
            if (Wants("mansion")) { yield return Mansion(); Report("mansion"); }
            yield return EndCard();
        }

        private void Report(string act) => Debug.Log($"[Episode] after {act} at {Now():F0} s: " + string.Join(", ", _g.Select(g =>
            $"{Name(g)} {(g.IsAlive.Value ? (g.IsTraitor.Value ? "TRAITOR" : g.HasEscaped.Value ? "escaped" : "alive") : "dead")}")));

        private IEnumerator ColdOpen()
        {
            _conductor.HudOff = true;   // no scoreboard over the title and the cards
            // The cast, each in their own corner of the map; the cards hold them still facing the room.
            var starts = new[] { new Vector3(60f, .05f, 16.5f), new Vector3(72f, .05f, -17f), new Vector3(57.8f, .05f, 109f), new Vector3(.2f, -7.12f, 165f) };
            var facing = starts.Select(s => ShowcaseSpots.OpenFacing(Spot(s))).ToArray();
            for (int i = 0; i < 4; i++) Place(_g[i], starts[i], facing[i]);
            Vector3 diddyStart = Spot(new Vector3(6f, .05f, 4f)), diddyLook = new Vector3(6f, 0f, 40f);
            Place(_diddy, diddyStart, StartPlanner.FacingYaw(diddyStart, diddyLook));
            foreach (var g in _g) Unarm(g);
            _diddy.BabyOilCount.Value = 3;
            yield return Frames(3); Physics.SyncTransforms();
            _conductor.Manual = true; _conductor.PlaceOverride = "";

            _overlay.Title("PROJECT HOLLYWOOD", "episode one  —  THE LAST SIGNATURE"); _overlay.HideHud(); _timeline.Add(Now(), "title");
            _director.Orbit(new Vector3(12, 0, 8), 36f, 15f, 9f, Now());
            yield return Hold(4f);
            _overlay.Title("", "");
            var tags = new[] { "COMBOVER BURGER  ·  ON A FRY RUN", "WAL-DEBT  ·  JUST BROWSING", "THE POOL  ·  NIGHT SWIM", "THE CLUB  ·  ON THE DANCE FLOOR" };
            for (int i = 0; i < 4; i++)
            {
                for (int f = 0; f < 3; f++) { Face(_g[i], _g[i].transform.position + Quaternion.Euler(0, facing[i], 0) * Vector3.forward * 5f); yield return null; }
                _director.Cut(ShowcaseDirector.Shot.Card, _g[i], Now()); _timeline.Add(Now(), "card"); _overlay.Card(Name(_g[i]), tags[i]);
                yield return Hold(2f, null, () => Face(_g[i], _g[i].transform.position + Quaternion.Euler(0, facing[i], 0) * Vector3.forward * 5f));
            }
            for (int f = 0; f < 3; f++) { Face(_diddy, diddyLook); yield return null; }
            _director.Cut(ShowcaseDirector.Shot.Card, _diddy, Now()); _timeline.Add(Now(), "diddycard"); _overlay.Card("DIDDY", "THE HOST  ·  AXE · OIL GUN · BABY OIL · A SIGNING TABLE");
            yield return Hold(2.4f, null, () => Face(_diddy, diddyLook));
            _overlay.Card("", ""); _overlay.HideHud();
        }

        private IEnumerator Restaurant()
        {
            var g = _g[0]; if (!g.IsAlive.Value) yield break;
            PlaceFacing(g, new Vector3(60f, .05f, 16.5f), new Vector3(74f, 0f, 19f));
            PlaceFacing(_diddy, new Vector3(69f, .05f, 21f), g.transform.position);
            Unarm(g);
            yield return Frames(3); Physics.SyncTransforms();
            _conductor.HudOff = false; _timeline.Add(Now(), "matchstart");
            yield return Establish("COMBOVER BURGER", "somebody ordered the double cheeseburger. nobody ordered Diddy.", g, new Vector3(68f, 0f, 18f), 34f, 16f);
            _overlay.Say("MALIK JUST WANTED FRIES", White, 2.2f);
            yield return Hunt("COMBOVER BURGER", 30f, g);
        }

        private IEnumerator Houses()
        {
            var g = _g[1].IsAlive.Value ? _g[1] : FirstAlive(0, 2, 3); if (g == null) yield break;
            var spot = Closet("HidingSpot_House_05_utility_locker");
            Vector3 entry = spot.entryPoint.position;
            PlaceFacing(g, entry, spot.transform.position);
            PlaceFacing(_diddy, new Vector3(-32f, .05f, -6f), new Vector3(-32f, 1f, -23f));
            Unarm(g);
            yield return Frames(3); Physics.SyncTransforms();
            spot.InteractServer(g); yield return Frames(3);
            yield return Establish("THE HOUSES", "when in doubt, hide in the closet.", g, new Vector3(-32f, 0f, -14f), 24f, 13f);
            _overlay.Say($"{Name(g)} HIDES IN THE BEDROOM CLOSET", White, 2.4f);
            _director.Cut(ShowcaseDirector.Shot.Follow, _diddy, Now());
            _conductor.Manual = true; _conductor.PlaceOverride = "HOUSE 05";
            bool close = false;
            // He walks in from the street, every door on the way, the way a bot does it: the camera rides his shoulder.
            yield return WalkTo(_diddy, entry + new Vector3(1.4f, 0f, 0f), false, 45f, 1.0f, () =>
            {
                if (!close && Flat(_diddy.transform.position, spot.transform.position) < 9f)
                { close = true; _overlay.Say("DIDDY KNOWS THE HOUSE...", Red, 2f); _timeline.Add(Now(), "stinger"); }
            });
            Face(_diddy, spot.transform.position); yield return Hold(1.1f);
            spot.InteractServer(_diddy);
            // Cut in close over his shoulder as the door comes open on them.
            _director.Cut(ShowcaseDirector.Shot.Duel, g, Now(), default, 1);
            yield return Hold(.6f);
            _conductor.Manual = false;
            yield return Hunt("HOUSE 05", 16f, g);
        }

        private IEnumerator WalDebt()
        {
            var g = FirstAlive(0, 1, 2); if (g == null) yield break;
            PlaceFacing(g, new Vector3(76f, .05f, -38f), new Vector3(92f, 0f, -26f));
            PlaceFacing(_diddy, new Vector3(87f, .05f, -33f), g.transform.position);
            Unarm(g);
            yield return Frames(3); Physics.SyncTransforms();
            yield return Establish("WAL-DEBT", "prices slashed. so are the survivors.", g, new Vector3(76f, 0f, -30f), 46f, 20f);
            yield return Hunt("WAL-DEBT SUPERCENTER", 26f, g);
        }

        private IEnumerator Pool()
        {
            var cast = new[] { _g[2], _g[3] }.Where(g => g.IsAlive.Value && !g.IsTraitor.Value).ToArray(); if (cast.Length == 0) yield break;
            PlaceFacing(cast[0], new Vector3(52f, .02f, 125f), new Vector3(57.6f, 0f, 137.6f));
            if (cast.Length > 1) PlaceFacing(cast[1], new Vector3(63f, .02f, 131f), new Vector3(57.6f, 0f, 137.6f));
            // Diddy comes from the south side of the deck: the first of these he can actually walk to them from (the old
            // spot stood him on something at 0.7 m with no way down, and he patrolled on the spot for the whole act).
            Vector3 diddyStart = Reachable(cast[0].transform.position, new Vector3(57.8f, .05f, 111f), new Vector3(50f, .05f, 116f), new Vector3(64f, .05f, 116f), new Vector3(44f, .05f, 122f), new Vector3(57.6f, .05f, 104f));
            PlaceFacing(_diddy, diddyStart, cast[0].transform.position);
            foreach (var g in cast) Unarm(g);
            yield return Frames(3); Physics.SyncTransforms();
            yield return Establish("THE POOL & THE GROTTO", "a quiet moment. it will not last.", cast[0], new Vector3(57.6f, 0f, 128f), 30f, 12f);
            _overlay.Say("ONE LAST SWIM...", White, 2f);
            yield return Hunt("THE POOL", 28f, true, cast);
        }

        // The club: Diddy corners the fourth guest on the dance floor, puts them on the floor, carries them to the VIP booth
        // and they sign. The first thing they do afterwards is stand up and walk away from the table: as his.
        private IEnumerator Club()
        {
            var g = FirstAlive(3, 2, 1, 0); if (g == null) yield break;
            _match.DealSigned.Value = false;
            _conductor.QuietHeals = true;   // signing patches her up: no "PATCHES UP" caption over the betrayal
            int table = 0; float best = float.MaxValue;
            for (int i = 0; i < _match.DealTables.Count; i++) { float away = Mathf.Abs(_match.DealTables[i].position.y - -6.2f) + Flat(_match.DealTables[i].position, new Vector3(16.75f, 0f, 151f)); if (away < best) { best = away; table = i; } }
            var slot = _match.DealTables[table];
            PlaceFacing(g, new Vector3(.2f, -7.12f, 165f), new Vector3(.2f, -7.12f, 150f));
            PlaceFacing(_diddy, new Vector3(2f, -7.12f, 153.5f), g.transform.position);
            g.Health.Value = 50;
            yield return Frames(3); Physics.SyncTransforms();
            yield return Establish("THE CLUB", "the afterparty has a guest list. Diddy is holding it.", g, new Vector3(8f, 0f, 150f), 34f, 14f);
            _conductor.Manual = true; _conductor.PlaceOverride = "THE CLUB";
            _director.Cut(ShowcaseDirector.Shot.Chase, g, Now());
            _overlay.Say("DIDDY HAS A PROPOSAL", Red, 2.2f); _timeline.Add(Now(), "party_on");
            // He walks up; she does not notice, then does.
            yield return WalkTo(_diddy, g.transform.position, false, 14f, 2.4f, () => Face(g, _diddy.transform.position));
            _director.Cut(ShowcaseDirector.Shot.Duel, g, Now());
            yield return Slay(g, 12f, () => g.IsDowned);
            if (!g.IsDowned) { Debug.LogWarning("[Episode] the club guest was not downed by the swings: downing directly"); g.DownServer(_diddy.NetworkObjectId); }
            yield return Hold(2.2f);
            // Pick her up (he has to be right over her), carry her to the VIP booth.
            for (int tries = 0; tries < 12 && !_diddy.IsCarryingGuest; tries++)
            {
                Face(_diddy, g.transform.position);
                if (tries == 3 || tries == 7) Place(_diddy, g.transform.position + Quaternion.Euler(0f, tries * 40f, 0f) * Vector3.forward * .9f, StartPlanner.FacingYaw(g.transform.position + Vector3.forward * .9f, g.transform.position));
                else if (Flat(_diddy.transform.position, g.transform.position) > 1.2f) Walk(_diddy, g.transform.position, false, .9f); else StopWalking(_diddy);
                _diddy.TryPickUpGuestServer(g); yield return Hold(.6f);
            }
            if (!_diddy.IsCarryingGuest) { Debug.LogWarning("[Episode] pick-up failed"); yield break; }
            // The walk across the club is the scene: she does not wriggle free halfway (the guests' own tactics are off).
            var carried = g.Deal.Value; carried.deadline = g.PresentationTime + 60.0; g.Deal.Value = carried;
            _overlay.Say($"DIDDY CARRIES {Name(g)} TO THE VIP BOOTH", Gold, 2.6f); _timeline.Add(Now(), "stinger");
            _director.Cut(ShowcaseDirector.Shot.Chase, g, Now());
            Vector3 front = slot.position + Quaternion.Euler(0f, slot.yaw, 0f) * Vector3.forward * 1.5f;
            yield return WalkTo(_diddy, front, false, 30f, .6f);
            for (int tries = 0; tries < 5 && !g.IsTabled; tries++) { _diddy.TryPlaceOnTableServer(table); yield return Hold(.4f); }
            if (!g.IsTabled)
            {
                Debug.LogWarning($"[Episode] could not put the guest on the table {table}: slot {slot.position} diddy {_diddy.transform.position} carrying {_diddy.IsCarryingGuest} guest carried {g.IsCarried} " +
                    $"busy {_diddy.ActionBusy} canAct {_diddy.CanActServer} free {_match.TableFree(table)} tables {_match.DealTables.Count}");
                if (_diddy.IsCarryingGuest) _diddy.DropCarriedGuestServer(true);
                yield break;
            }
            // Over his shoulder, looking down at her signing.
            _director.Cut(ShowcaseDirector.Shot.Duel, g, Now(), default, 1);
            // A contract this long would be a long scene: it runs out in a few seconds instead.
            var d = g.Deal.Value; d.deadline = g.PresentationTime + 7.0; g.Deal.Value = d;
            yield return Hold(8.5f, () => g.IsTraitor.Value);
            if (!g.IsTraitor.Value && g.IsTabled) { g.SignDealServer(); yield return Hold(1f); }
            if (!g.IsTraitor.Value) { Debug.LogWarning("[Episode] the contract did not turn them: forcing it"); g.IsTraitor.Value = true; _match.DealSigned.Value = true; }
            _conductor.Manual = true;
            _director.Cut(ShowcaseDirector.Shot.Wide, g, Now());
            yield return Hold(2.8f);
            _match.DealSigned.Value = true;
            _timeline.Add(Now(), "party_off");
            Quiet(); _conductor.QuietHeals = false;
        }

        // The mansion: the traitor walks up to the armoire where the last loyal guest is hiding and locks it. Diddy has been
        // tipped off; he opens it, and finishes what the contract started.
        private IEnumerator Mansion()
        {
            var traitor = _g.FirstOrDefault(g => g.IsAlive.Value && g.IsTraitor.Value);
            if (traitor == null)
            {
                traitor = FirstAlive(3, 2, 1, 0); if (traitor == null) yield break;
                Debug.LogWarning("[Episode] nobody had signed: " + Name(traitor) + " is the traitor"); traitor.IsTraitor.Value = true; _match.DealSigned.Value = true;
            }
            var victim = new[] { 2, 0, 1, 3 }.Select(i => _g[i]).FirstOrDefault(g => g != traitor && g.IsAlive.Value && !g.IsTraitor.Value);
            if (victim == null) yield break;
            var spot = Closet("HidingSpot_Mansion_foyer_armoire");
            Vector3 entry = spot.entryPoint.position;
            PlaceFacing(victim, entry, spot.transform.position);
            PlaceFacing(traitor, new Vector3(19f, .2f, 96.5f), entry);
            PlaceFacing(_diddy, new Vector3(21f, .05f, 90f), entry);
            Unarm(victim);
            yield return Frames(3); Physics.SyncTransforms();
            spot.InteractServer(victim); yield return Frames(3);
            _timeline.Add(Now(), "hide");
            yield return Establish("THE MANSION", "trust nobody.", victim, new Vector3(10f, 0f, 96f), 34f, 16f);
            _conductor.Manual = true; _conductor.PlaceOverride = "THE MANSION — FOYER";
            _overlay.Say($"{Name(victim)} HIDES IN THE FOYER ARMOIRE", White, 2.6f);
            Vector3 outward = (entry - spot.transform.position).normalized, across = Vector3.Cross(Vector3.up, outward);
            _director.CutFixed(entry + outward * 3.4f + across * 1.1f + Vector3.up * 1.5f, spot.transform.position + Vector3.up * 1.0f, 50f, Now());
            yield return Hold(2.6f);
            // The friend comes to stand guard.
            _overlay.Say($"{Name(traitor)} COMES TO STAND GUARD...", Gold, 2.6f);
            _director.Cut(ShowcaseDirector.Shot.Follow, traitor, Now());
            Vector3 guardPoint = spot.transform.position + (entry - spot.transform.position).normalized * 2.4f;
            yield return WalkTo(traitor, guardPoint, false, 30f, .7f);
            Face(traitor, spot.transform.position); yield return Hold(1.2f);
            _director.CutFixed(entry + outward * 3.6f - across * 1.4f + Vector3.up * 1.5f, spot.transform.position + Vector3.up * 1.0f, 55f, Now());
            _timeline.Add(Now(), "stinger"); _overlay.Say("...THE DOOR LOCKS FROM THE OUTSIDE", Red, 2.8f, true);
            bool locked = false;
            for (int tries = 0; tries < 5 && !locked; tries++)
            {
                if (traitor.TryTraitorDirtyWorkServer()) locked = true;
                yield return Hold(.5f, () => spot.Locked);
                locked |= spot.Locked;
            }
            if (!locked)
            {
                Debug.LogWarning("[Episode] the traitor's lock was not ready: locking directly");
                locked = spot.LockServer(DealRules.ClosetLockSeconds); _match.OnTraitorLockedServer(traitor, spot.transform.position, $"{spot.spotDisplayName.ToUpperInvariant()} LOCKED WITH A GUEST INSIDE");
            }
            _timeline.Add(Now(), "doorclose");
            // Inside, she shoves at it, and Diddy comes running.
            _overlay.Say($"{Name(victim)} IS LOCKED IN — DIDDY WAS TIPPED OFF", Red, 2.8f, true); _timeline.Add(Now(), "chase_on");
            // The traitor steps aside to let him through (standing guard she was right in his way: he stood stuck behind
            // her for twenty seconds in take 8 while the door gave way on its own).
            Walk(traitor, guardPoint + across * 1.9f, false, .5f);
            Walk(_diddy, entry + (entry - spot.transform.position).normalized * 1.6f, true, 1.0f);
            // She stays shut in until he gets there (her shoving forced the lock before he arrived, every take).
            Vector3 stand = entry + (entry - spot.transform.position).normalized * 1.6f;
            bool onDiddy = false, atDoor = false;
            yield return Hold(9f, () => !_walks.ContainsKey(_diddy), () =>
            {
                // Once to his shoulder as he runs in, once back to the door as he gets there.
                if (!onDiddy && _director.Current == ShowcaseDirector.Shot.Fixed && Now() - _director.ShotStarted > 2.2f)
                { onDiddy = true; _director.Cut(ShowcaseDirector.Shot.Follow, _diddy, Now()); }
                else if (onDiddy && !atDoor && Flat(_diddy.transform.position, spot.transform.position) < 2.5f)
                { atDoor = true; _director.CutFixed(entry + outward * 3.4f + across * 1.6f + Vector3.up * 1.4f, spot.transform.position + Vector3.up * 1.0f, 52f, Now()); }
            });
            if (_walks.ContainsKey(_diddy)) { StopWalking(_diddy); Place(_diddy, stand, StartPlanner.FacingYaw(stand, spot.transform.position)); }
            Face(_diddy, spot.transform.position); yield return Hold(.9f);
            // The door opens for him whatever its lock; she is out, and the swing is already coming.
            if (victim.IsHidden.Value) spot.InteractServer(_diddy);
            if (victim.IsHidden.Value) spot.SearchOutServer(victim);
            _overlay.Say("DIDDY OPENS THE DOOR", Red, 2f, true); _timeline.Add(Now(), "door");
            yield return Hold(.5f);
            _director.MaxSeparation = 7f; _director.Cut(ShowcaseDirector.Shot.Chase, victim, Now());
            yield return Slay(victim, 14f);
            _overlay.Say("THE SIGNATURE WAS WORTH IT", Gold, 3f, true); _timeline.Add(Now(), "chase_off");
            // The traitor looks on.
            _director.Cut(ShowcaseDirector.Shot.Wide, traitor, Now());
            yield return Hold(3.5f);
            Quiet();
        }

        private IEnumerator EndCard()
        {
            _conductor.Manual = true; _conductor.HudOff = true; _overlay.HideHud();
            _timeline.Add(Now(), "end_diddy");
            var alive = _g.Where(g => g.IsAlive.Value).ToList(); var traitor = _g.FirstOrDefault(g => g.IsTraitor.Value);
            // The same slow aerial the acts open on, over the mansion: the title never sits on a face or against a lit wall.
            _director.Orbit(new Vector3(10f, 0f, 96f), 46f, 24f, 6f, Now());
            _overlay.Title("DIDDY WINS", traitor != null ? $"with a little help from {Name(traitor)}" : "the party never ends");
            yield return Hold(7f, null, null, true);
        }
    }
}
#endif
