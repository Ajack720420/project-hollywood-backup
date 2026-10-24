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
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor.Tests
{
    // A scripted, directed match to show off: the real game systems (AI Diddy against four bot guests) with set starts
    // across the map, a few staged tools (bat, helmet, air horn, camera, freeze ray, oil bottle), a director camera that
    // cuts to the action, slow-motion on the big moments, a fast-forward montage through the quiet stretches, captions
    // and a scoreboard. Frames go straight to ffmpeg; the sound events are written out for the soundtrack mix.
    // SHOWCASE_TAKE names the output folder under Recordings/Showcase_2026-10-21.
    public sealed partial class ControllerMenuPlayTests
    {
        const int ShowW = 1280, ShowH = 720, ShowFps = 30;
        const float ShowDefaultSeconds = 480f;

        [UnityTest, Explicit, Timeout(10800000)]
        public IEnumerator RecordShowcaseMatch()
        {
            string take = Environment.GetEnvironmentVariable("SHOWCASE_TAKE") ?? "take1";
            float showMaxSeconds = float.TryParse(Environment.GetEnvironmentVariable("SHOWCASE_SECONDS"), out var cap) ? cap : ShowDefaultSeconds;
            string dir = Path.Combine("Recordings/Showcase_2026-10-21", take); Directory.CreateDirectory(dir);
            SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
            var start = SessionController.Instance.StartSoloAsync("DetroitNeighborhood", SoloRole.Survivor, SoloDifficulty.Normal, 4, 18900);
            yield return Until(() => start.IsCompleted, "Solo host did not start");
            Assert.IsTrue(start.Result.success, start.Result.errorMessage);
            yield return UntilNeighborhoodLoaded();

            // Presentable but not maxed: 720p, 4x MSAA, low shadows, full textures, the game's own brightness.
            var settings = RuntimePlayerSettings.Data;
            settings.antiAliasing = 2; settings.shadows = 0; settings.textureLimit = 0; settings.renderScale = 1f; settings.frameLimit = 0; settings.vSync = false; settings.brightness = 3.8f;
            RuntimePlayerSettings.Apply();
            var pipeline = UnityEngine.Rendering.Universal.UniversalRenderPipeline.asset;
            if (pipeline != null) { pipeline.shadowDistance = 26f; pipeline.mainLightShadowmapResolution = 1024; }

            var match = MatchStateNetwork.Instance;
            yield return Until(() => match.Phase.Value == MatchPhase.Playing, "Solo match did not start on its own", 150);
            var all = Object.FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None).Where(c => c.IsSpawned).ToList();
            var diddy = all.Single(c => c.Role.Value == PlayerRole.Hunter);
            // The local player becomes a fourth bot guest, so the whole cast is played by the game's own AI and goes by the
            // four characters: Malik (Retail), Malik (Shopper), Nia Long and Ice Spice, in that order.
            var me = NetworkPlayerCharacter.LocalPlayer;
            me.IsBot.Value = true;
            if (!me.GetComponent<SurvivorTactics>()) me.gameObject.AddComponent<SurvivorBotController>();
            match.AssignSurvivorLooksServer();
            yield return null;
            var guests = Object.FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None)
                .Where(c => c.IsSpawned && c.Role.Value == PlayerRole.Survivor).OrderBy(c => c.SurvivorLook.Value).ToList();
            CollectionAssert.AreEqual(SurvivorCharacters.Names, guests.Select(g => g.PlayerNameNet.Value.ToString()), "the cast is the four characters");
            Assert.AreEqual(4, guests.Count, "four guests");

            // Set starts in the map's landmarks, each facing into the room; Diddy out on the street, a long way from all of them.
            var starts = new[]
            {
                (ShowcaseSpots.Floor(new Vector3(-15f, .3f, 109f)), "THE MANSION ARCADE"), (ShowcaseSpots.Floor(new Vector3(72f, .05f, -17f)), "WAL-DEBT"),
                (ShowcaseSpots.Floor(new Vector3(57.8f, .05f, 109f)), "THE POOL"), (ShowcaseSpots.Floor(new Vector3(.2f, -7.12f, 165f)), "THE CLUB"),
            };
            var facing = starts.Select(s => ShowcaseSpots.OpenFacing(s.Item1)).ToArray();
            for (int i = 0; i < 4; i++) guests[i].TeleportServer(starts[i].Item1, facing[i]);
            Vector3 diddyStart = ShowcaseSpots.Floor(new Vector3(6f, .05f, 4f)), diddyLook = new Vector3(6f, 0f, 40f);
            diddy.TeleportServer(diddyStart, StartPlanner.FacingYaw(diddyStart, diddyLook));
            // Tools: a bat and helmet in the arcade, an air horn and medkits at Wal-Debt, cooking oil at the pool, a camera in the club.
            guests[0].BatDurability.Value = 2; guests[0].HelmetCharges.Value = 1;
            guests[1].HeldGadget.Value = Gadget.AirHorn; guests[1].GadgetCharges.Value = GadgetRules.Charges(Gadget.AirHorn); guests[1].MedkitCount.Value = 2;
            guests[2].GreaseCharges.Value = 2;
            guests[3].HeldGadget.Value = Gadget.PaparazziCamera; guests[3].GadgetCharges.Value = GadgetRules.Charges(Gadget.PaparazziCamera); guests[3].BatDurability.Value = 2;
            diddy.BabyOilCount.Value = 3;
            foreach (var g in guests) g.GetComponent<SurvivorTactics>().enabled = false;
            var brain = diddy.GetComponent<HunterBotController>(); brain.enabled = false;
            yield return null; yield return null; Physics.SyncTransforms();

            // Camera, overlay, encoder.
            var main = Camera.main; Assert.IsNotNull(main);
            var camGo = new GameObject("ShowcaseCamera"); var cam = camGo.AddComponent<Camera>(); cam.CopyFrom(main); cam.enabled = false;
            var mainData = main.GetUniversalAdditionalCameraData(); var data = cam.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true; data.volumeLayerMask = mainData.volumeLayerMask; data.volumeTrigger = camGo.transform; data.renderShadows = true;
            main.cullingMask = 0;
            var target = new RenderTexture(ShowW, ShowH, 24) { antiAliasing = 4 }; cam.targetTexture = target;
            var pixels = new Texture2D(ShowW, ShowH, TextureFormat.RGB24, false);
            var overlay = new ShowcaseOverlay(cam); var timeline = new ShowcaseTimeline(); var director = new ShowcaseDirector(cam) { Diddy = diddy };
            string silent = Path.Combine(dir, "silent.mp4");
            var encoder = new ShowcaseEncoder(silent, ShowW, ShowH, ShowFps);
            int frame = 0; float Now() => frame / (float)ShowFps;
            void Shoot() { overlay.Tick(1f / ShowFps); director.Tick(1f / ShowFps, Now()); Canvas.ForceUpdateCanvases(); cam.Render();
                RenderTexture.active = target; pixels.ReadPixels(new Rect(0, 0, ShowW, ShowH), 0, 0); RenderTexture.active = null; encoder.Write(pixels.GetRawTextureData()); frame++; }
            Time.captureFramerate = ShowFps;
            Assert.IsTrue(ShowcaseClock.Available, "Netcode's time field moved: the clock fix needs updating");
            var clock = new ShowcaseClock(); Unity.Netcode.NetworkUpdateLoop.RegisterNetworkUpdate(clock, Unity.Netcode.NetworkUpdateStage.Initialization);

            // ---- cold open: fly over the block, then meet the cast
            overlay.Title("PROJECT HOLLYWOOD", "gameplay so far"); overlay.HideHud(); timeline.Add(Now(), "title");
            director.Orbit(new Vector3(12, 0, 8), 36f, 15f, 9f, Now());
            for (int i = 0; i < ShowFps * 4; i++) { yield return null; Time.timeScale = 1f; Shoot(); }
            overlay.Title("", "");
            var roles = new[] { "BAT + HELMET", "AIR HORN + MEDKITS", "COOKING OIL", "PAPARAZZI CAMERA + BAT" };
            // Each card holds its character still, facing into the map, so the camera gets their face.
            void Pose(NetworkPlayerCharacter c, Vector3 at, Vector3 toward) => c.SetBotInputServer(Vector2.zero, StartPlanner.FacingYaw(at, toward), false);
            Vector3 Ahead(int i) => starts[i].Item1 + Quaternion.Euler(0f, facing[i], 0f) * Vector3.forward * 5f;
            for (int i = 0; i < 4; i++)
            {
                for (int f = 0; f < 3; f++) { Pose(guests[i], starts[i].Item1, Ahead(i)); yield return null; }
                director.Cut(ShowcaseDirector.Shot.Card, guests[i], Now()); timeline.Add(Now(), "card"); overlay.Card(guests[i].PlayerNameNet.Value.ToString(), $"{starts[i].Item2}  ·  {roles[i]}");
                for (int f = 0; f < (int)(ShowFps * 2.4f); f++) { Pose(guests[i], starts[i].Item1, Ahead(i)); yield return null; Shoot(); }
            }
            for (int f = 0; f < 3; f++) { Pose(diddy, diddyStart, diddyLook); yield return null; }
            director.Cut(ShowcaseDirector.Shot.Card, diddy, Now()); timeline.Add(Now(), "diddycard"); overlay.Card("DIDDY", "EIGHT MILE COURT  ·  AXE · OIL GUN · BABY OIL BOTTLES · SHOUT");
            for (int f = 0; f < (int)(ShowFps * 2.6f); f++) { Pose(diddy, diddyStart, diddyLook); yield return null; Shoot(); }
            overlay.Card("", "");
            timeline.Add(Now(), "title2");
            overlay.Title("LEAK THE RECEIPTS. ESCAPE THE PARTY.", "guests: 4   ·   receipts to leak: " + match.ReceiptsRequired.Value);
            director.Orbit(new Vector3(12, 0, 8), 36f, 15f, 9f, Now());
            for (int f = 0; f < ShowFps * 3; f++) { yield return null; Shoot(); }
            overlay.Title("", ""); overlay.SetPlace("THE BLOCK"); timeline.Add(Now(), "matchstart");

            // ---- the match
            foreach (var g in guests) g.GetComponent<SurvivorTactics>().enabled = true;
            brain.enabled = true;
            var conductor = new ShowcaseConductor(match, diddy, brain, guests, director, overlay, timeline);
            float matchStarted = Time.time; int sinceShot = 0; double serverStarted = Unity.Netcode.NetworkManager.Singleton.ServerTime.Time;
            while (match.Phase.Value == MatchPhase.Playing && Now() < showMaxSeconds)
            {
                yield return null;
                Time.timeScale = 1f;
                conductor.Step(Now(), Time.time - matchStarted);
                float speed = conductor.Speed(Now());
                Time.captureFramerate = speed < 1f ? Mathf.RoundToInt(ShowFps / speed) : ShowFps;
                int every = speed >= 1f ? Mathf.RoundToInt(speed) : 1;
                if (++sinceShot < every) continue;
                sinceShot = 0; Shoot();
            }
            Time.captureFramerate = ShowFps;
            double serverElapsed = Unity.Netcode.NetworkManager.Singleton.ServerTime.Time - serverStarted; float gameElapsed = Time.time - matchStarted;

            // ---- end card
            bool diddyWon = match.Phase.Value == MatchPhase.Playing || match.WinReason.Value == MatchWinReason.HunterEliminatedAll || match.WinReason.Value == MatchWinReason.PartyNeverEnds;
            int caught = guests.Count(g => !g.IsAlive.Value && !g.HasEscaped.Value), out_ = guests.Count(g => g.HasEscaped.Value);
            overlay.HideHud(); timeline.Add(Now(), diddyWon ? "end_diddy" : "end_guests");
            director.Orbit(diddyWon ? diddy.transform.position : match.EscapePoint, 16f, 7f, 14f, Now());
            overlay.Title(diddyWon ? "DIDDY WINS" : "THE GUESTS GET OUT",
                $"{match.ReceiptsLeaked.Value}/{match.ReceiptsRequired.Value} receipts leaked   ·   {out_} escaped   ·   {caught} caught");
            for (int f = 0; f < ShowFps * 6; f++) { yield return null; Time.timeScale = 1f; Shoot(); }

            Unity.Netcode.NetworkUpdateLoop.UnregisterNetworkUpdate(clock, Unity.Netcode.NetworkUpdateStage.Initialization);
            encoder.Dispose(); timeline.Write(Path.Combine(dir, "events.csv"));
            File.WriteAllText(Path.Combine(dir, "summary.txt"), $"winner={(diddyWon ? "DIDDY" : "GUESTS")} seconds={Now():F1} leaked={match.ReceiptsLeaked.Value}/{match.ReceiptsRequired.Value} escaped={out_} caught={caught} cuts={director.Cuts} clock={serverElapsed:F1}/{gameElapsed:F1}\n");
            Object.Destroy(target); Object.Destroy(pixels); Object.Destroy(camGo); Object.Destroy(overlay.Root);
            main.cullingMask = -1; Time.captureFramerate = 0; Time.timeScale = 1f;
            Debug.Log($"[Showcase] {take}: {frame} frames ({frame / (float)ShowFps:F0} s) winner={(diddyWon ? "DIDDY" : "GUESTS")}");
            Assert.Greater(frame, ShowFps * 20, "the showcase has some length");
        }
    }

    static class ShowcaseSpots
    {
        public static Vector3 Floor(Vector3 p) =>
            UnityEngine.AI.NavMesh.SamplePosition(p, out var hit, 2f, UnityEngine.AI.NavMesh.AllAreas) ? hit.position + Vector3.up * .05f : p;

        // Face the most open direction, so the character card's camera has room in front of them.
        public static float OpenFacing(Vector3 p)
        {
            float best = -1f, yaw = 0f;
            for (int k = 0; k < 8; k++)
            {
                Vector3 dir = Quaternion.Euler(0f, k * 45f, 0f) * Vector3.forward;
                float clear = Physics.Raycast(p + Vector3.up * 1.4f, dir, out var hit, 8f, ~0, QueryTriggerInteraction.Ignore) ? hit.distance : 8f;
                if (clear > best) { best = clear; yaw = k * 45f; }
            }
            return yaw;
        }
    }

    /// <summary>
    /// Reads the match each frame: spots events (captions, sounds, slow motion), picks the shot, runs the staged
    /// set pieces (oil bottle, freeze ray, time gun) and sets the playback speed.
    /// </summary>
    sealed class ShowcaseConductor
    {
        private struct Seen
        {
            public bool hidden, alive, escaped, vaulting, dodging, knocked, shook, sliding, slowed, uploading, carrying;
            public int health, helmet, bat, freeze, time, grease; public Gadget gadget; public CharacterActionState action;
            public DealStage deal; public int table;
        }

        private readonly MatchStateNetwork _match; private readonly NetworkPlayerCharacter _diddy; private readonly HunterBotController _brain;
        private readonly List<NetworkPlayerCharacter> _guests; private readonly ShowcaseDirector _director; private readonly ShowcaseOverlay _overlay; private readonly ShowcaseTimeline _timeline;
        private readonly Seen[] _seen; private readonly float[] _bonus; private readonly float[] _losAt; private readonly bool[] _los;
        private readonly Dictionary<DoorInteractable, bool> _doors = new Dictionary<DoorInteractable, bool>();
        private readonly Dictionary<int, (float until, bool timeGun)> _puppets = new Dictionary<int, (float, bool)>();
        private bool _diddyStunned, _diddyFrozen, _diddySlowed, _chasing; private int _leaked, _oilPressure, _bottles; private float _shoutCd, _chaseOffAt, _slowUntil, _quietSince = -1f, _nextBottleAt = 12f, _nextRayAt = 14f, _montageNext;
        private RaidStage _raid; private CharacterActionState _diddyAction;
        private Vector3 _phoneA, _phoneB; private bool _lastCall;
        private readonly float[] _diedAt; private float _now; private bool _montage; private int _montageIndex;
        // Scripted episodes (ShowcaseEpisode): which guests are in the scene, no fast-forward montage, Diddy's own shots now
        // and then, a fixed place name, and a hand-picked camera when Manual.
        public HashSet<NetworkPlayerCharacter> Cast; public bool Montage = true, Manual, QuietHeals, HudOff; public float DiddyShotEvery; public string PlaceOverride;
        private float _nextDiddyShot, _diddyShotUntil;
        private static readonly Color Red = new Color(1f, .42f, .38f), Gold = new Color(1f, .86f, .4f), Cyan = new Color(.5f, .9f, 1f), Green = new Color(.55f, 1f, .6f), White = Color.white;

        public ShowcaseConductor(MatchStateNetwork match, NetworkPlayerCharacter diddy, HunterBotController brain, List<NetworkPlayerCharacter> guests,
            ShowcaseDirector director, ShowcaseOverlay overlay, ShowcaseTimeline timeline)
        {
            _match = match; _diddy = diddy; _brain = brain; _guests = guests; _director = director; _overlay = overlay; _timeline = timeline;
            _seen = new Seen[guests.Count]; _bonus = new float[guests.Count]; _diedAt = Enumerable.Repeat(-1f, guests.Count).ToArray(); _losAt = new float[guests.Count]; _los = new bool[guests.Count];
            for (int i = 0; i < guests.Count; i++) _seen[i] = Snapshot(guests[i]);
            foreach (var door in Object.FindObjectsByType<DoorInteractable>(FindObjectsSortMode.None)) _doors[door] = door.IsOpen.Value;
            _oilPressure = diddy.OilGunPressure.Value; _bottles = diddy.BabyOilCount.Value; _shoutCd = diddy.ShoutCooldown.Value; _diddyAction = diddy.ActionState.Value;
        }

        private static Seen Snapshot(NetworkPlayerCharacter g) => new Seen
        {
            hidden = g.IsHidden.Value, alive = g.IsAlive.Value, escaped = g.HasEscaped.Value, vaulting = g.IsVaulting, dodging = g.IsDodging, knocked = g.IsKnockedDown,
            shook = g.ShookRemaining.Value > 0f, sliding = g.IsOilSliding.Value, slowed = g.IsOilSlowed.Value, uploading = g.UploadProgress.Value > 0f,
            carrying = g.CarriedReceipt.Value >= 0, freeze = g.FreezeCharges.Value, time = g.TimeCharges.Value, grease = g.GreaseCharges.Value, health = g.Health.Value, helmet = g.HelmetCharges.Value, bat = g.BatDurability.Value, gadget = g.HeldGadget.Value, action = g.ActionState.Value,
            deal = g.DealStage, table = g.DealTable
        };

        private static float Flat(Vector3 a, Vector3 b) { a.y = b.y = 0; return Vector3.Distance(a, b); }
        private string Name(NetworkPlayerCharacter c) => c == _diddy ? "DIDDY" : c.PlayerNameNet.Value.ToString().ToUpperInvariant();
        private bool Loud(NetworkPlayerCharacter c) => c == _director.Focus || (c == _diddy && _director.Focus && Flat(c.transform.position, _director.Focus.transform.position) < 14f) ||
            Flat(c.transform.position, _director.Cam.transform.position) < 16f;

        private void Say(float now, NetworkPlayerCharacter subject, string text, Color colour, bool urgent = false, string sfx = null, bool slowmo = false)
        {
            bool loud = subject == null || Loud(subject);
            if (sfx != null) _timeline.Add(now, sfx, loud);
            if (loud || urgent) _overlay.Say(text, colour, 2.6f, urgent);
            if (slowmo && loud) _slowUntil = Mathf.Max(_slowUntil, now + 1.5f);
        }

        public float Speed(float now) => now < _slowUntil ? .4f : _montage ? 6f : 1f;

        public void Step(float now, float matchTime)
        {
            _now = now;
            Observe(now);
            Stage(now);
            Direct(now);
            Hud(matchTime);
        }

        // ------------------------------------------------------------------ events

        private void Observe(float now)
        {
            // Diddy
            bool stunned = _diddy.IsStunned.Value, frozen = _diddy.FrozenRemaining.Value > 0f, slowed = _diddy.TimeSlowRemaining.Value > 0f;
            if (frozen && !_diddyFrozen) Say(now, _diddy, "FREEZE RAY — DIDDY IS ICED", Cyan, true, "freeze", true);
            else if (slowed && !_diddySlowed) Say(now, _diddy, "TIME GUN — DIDDY MOVES AT HALF SPEED", Cyan, true, "freeze");
            else if (stunned && !_diddyStunned && !frozen)
            {
                bool bat = _guests.Any(g => g.ActionState.Value.kind == CharacterAction.Bat && Flat(g.transform.position, _diddy.transform.position) < 4f);
                bool slipped = CookingOilSlick.All.Any(s => s && s.Tripped && Flat(s.transform.position, _diddy.transform.position) < 4f);
                if (slipped) Say(now, _diddy, "DIDDY SLIPS IN THE FRYER OIL", Gold, true, "oilsplash", true);
                else if (bat) Say(now, _diddy, "BAT STUN — DIDDY IS OUT FOR 8 SECONDS", Cyan, true, "batstun", true);
                else if (_raid == RaidStage.GateOpen) Say(now, _diddy, "THE FEDS TASE DIDDY AT THE GATE", Gold, true, "freeze", true);
            }
            _diddyStunned = stunned; _diddyFrozen = frozen; _diddySlowed = slowed;
            var action = _diddy.ActionState.Value;
            if (action.sequence != _diddyAction.sequence && action.kind == CharacterAction.Axe) _timeline.Add(now, "swing", Loud(_diddy));
            _diddyAction = action;
            if (_diddy.ShoutCooldown.Value > _shoutCd + 1f)
            {
                var near = _guests.Where(g => g.IsAlive.Value && !g.HasEscaped.Value && !g.IsHidden.Value).OrderBy(g => Flat(g.transform.position, _diddy.transform.position)).FirstOrDefault();
                if (near != null && Flat(near.transform.position, _diddy.transform.position) < 12f) Say(now, _diddy, $"DIDDY SHOUTS — {Name(near)} IS SHOOK, {ReceiptRules.ShookSpeedFactor * 100f:0}% SPEED", Red, true);
                else Say(now, _diddy, "DIDDY SHOUTS \"TAKE THAT!\"", Red);
            }
            _shoutCd = _diddy.ShoutCooldown.Value;
            if (_diddy.OilGunPressure.Value < _oilPressure) _timeline.Add(now, "oilshot", Loud(_diddy));
            _oilPressure = _diddy.OilGunPressure.Value;
            if (_diddy.BabyOilCount.Value < _bottles) Say(now, _diddy, "DIDDY LOBS A BABY OIL BOTTLE", Gold, false, "oilshot");
            _bottles = _diddy.BabyOilCount.Value;

            // Chase music/stinger
            bool chasing = _brain.State == HunterBrainState.Chase || _brain.State == HunterBrainState.Attack;
            if (chasing && !_chasing)
            {
                var near = _guests.Where(g => g.IsAlive.Value && !g.HasEscaped.Value && !g.IsHidden.Value).OrderBy(g => Flat(g.transform.position, _diddy.transform.position)).FirstOrDefault();
                _chasing = true; _timeline.Add(now, "chase_on", true);
                if (near != null) Say(now, near, "DIDDY SPOTS " + Name(near) + " — RUN!", Red, false, "stinger");
            }
            else if (!chasing && _chasing && now > _chaseOffAt + 1.5f) { _chasing = false; _timeline.Add(now, "chase_off", true); }
            if (chasing) _chaseOffAt = now;

            // Guests
            for (int i = 0; i < _guests.Count; i++)
            {
                var g = _guests[i]; var was = _seen[i]; var is_ = Snapshot(g); string who = Name(g);
                _bonus[i] = Mathf.Max(0f, _bonus[i] - 1f / 30f * 2.5f);
                if (was.alive && !is_.alive)
                {
                    Say(now, g, was.deal != DealStage.None ? $"DIDDY FINISHED {who}" : who + " IS ELIMINATED", Red, true, "elim", true);
                    _slowUntil = Mathf.Max(_slowUntil, now + 2f); _bonus[i] += 12f; _diedAt[i] = now;
                }
                // The 360 Deal: down, carried off, sat at a table, and got out again.
                if (is_.alive && is_.deal != was.deal)
                {
                    if (is_.deal == DealStage.Downed && was.deal == DealStage.None) { Say(now, g, $"{who} IS DOWN", Red, true, "elim", true); _bonus[i] += 12f; }
                    else if (is_.deal == DealStage.Carried) { Say(now, g, $"DIDDY PICKS {who} UP — OFFERING THE 360 DEAL", Red, true, "stinger"); _bonus[i] += 10f; }
                    else if (is_.deal == DealStage.Tabled)
                    { Say(now, g, $"{who} IS SIGNING AT {_match.TableLabel(is_.table)} — {Mathf.CeilToInt(g.DealRemaining)} SECONDS", Gold, true, "stinger", true); _bonus[i] += 10f; }
                    else if (is_.deal == DealStage.None && was.deal == DealStage.Tabled && g.IsTraitor.Value) { Say(now, g, $"{who} SIGNED — SECRETLY WORKING FOR DIDDY", Gold, true, "stinger", true); _bonus[i] += 14f; }
                    else if (is_.deal == DealStage.None && was.deal == DealStage.Tabled) { Say(now, g, $"CONTRACT TORN UP — {who} IS FREE", Green, true, "escape", true); _bonus[i] += 10f; }
                    else if (is_.deal == DealStage.None && was.deal == DealStage.Carried) { Say(now, g, $"{who} BREAKS LOOSE", Green, true, "escape", true); _bonus[i] += 8f; }
                    else if (is_.deal == DealStage.None && was.deal == DealStage.Downed) { Say(now, g, $"{who} IS BACK ON THEIR FEET", Green); _bonus[i] += 6f; }
                }
                if (!was.escaped && is_.escaped) { Say(now, g, who + " ESCAPES THE PARTY!", Green, true, "escape", true); _bonus[i] += 10f; }
                if (is_.alive && is_.health < was.health && is_.deal == DealStage.None)
                {
                    Say(now, g, $"AXE HIT — {who} DOWN TO {is_.health} HP", Red, false, "hit", true); _bonus[i] += 8f;
                }
                else if (is_.alive && is_.helmet < was.helmet) Say(now, g, who + "'S HELMET TAKES THE HIT", Cyan, false, "hit", true);
                else if (is_.alive && is_.health > was.health && !QuietHeals) Say(now, g, who + " PATCHES UP", Green);
                if (!was.hidden && is_.hidden)
                {
                    var spot = Object.FindObjectsByType<HidingSpotInteractable>(FindObjectsSortMode.None).OrderBy(s => Vector3.Distance(s.transform.position, g.transform.position)).FirstOrDefault();
                    Say(now, g, who + " HIDES" + (spot ? " — " + spot.spotDisplayName.ToUpperInvariant() : ""), White, false, "hide");
                }
                if (was.hidden && !is_.hidden && Flat(g.transform.position, _diddy.transform.position) < 4.5f) { Say(now, g, "FOUND! " + who + " WAS HIDING", Red, true, "swing", true); _bonus[i] += 8f; }
                if (!was.vaulting && is_.vaulting) { Say(now, g, who + " VAULTS THE FENCE — DIDDY CAN'T FOLLOW", White); _bonus[i] += 4f; }
                if (!was.dodging && is_.dodging) { Say(now, g, who + " DODGES THE AXE", White); _bonus[i] += 4f; }
                if (!was.knocked && is_.knocked) { Say(now, g, who + " SLIPS ON THE BABY OIL", Gold, false, "oilsplash", true); _bonus[i] += 6f; }
                if (!was.sliding && is_.sliding) { Say(now, g, "OIL GUN — " + who + " IS PULLED IN", Gold, false, "oilsplash", true); _bonus[i] += 8f; }
                if (!was.slowed && is_.slowed && !is_.sliding) { Say(now, g, "BABY OIL BOTTLE — " + who + " SLOWED", Gold, false, "oilsplash"); _bonus[i] += 5f; }
                if (!was.shook && is_.shook) _bonus[i] += 6f;
                if (!was.carrying && is_.carrying) Say(now, g, who + " GRABS A RECEIPT", Gold, false, "pickup");
                if (!was.uploading && is_.uploading)
                {
                    // The same bar shows the squeeze through the raided gate.
                    int tip = Flat(g.transform.position, _match.TipLine(0)) <= Flat(g.transform.position, _match.TipLine(1)) ? 0 : 1;
                    if (_match.Raid.Value != RaidStage.None) Say(now, g, who + " SQUEEZES THROUGH THE GATE", Green);
                    else Say(now, g, who + " CALLS THE FEDS — " + _match.TipLineLabel(tip), Gold);
                }
                if (is_.freeze > was.freeze) { Say(now, g, who + " FINDS THE FREEZE RAY", Cyan, false, "pickup"); _bonus[i] += 5f; }
                if (is_.grease < was.grease) { Say(now, g, who + " SPILLS THE FRYER OIL", Gold, false, "oilsplash"); _bonus[i] += 6f; }
                if (is_.time > was.time) { Say(now, g, who + " FINDS THE TIME GUN", Cyan, false, "pickup"); _bonus[i] += 5f; }
                if (was.gadget != Gadget.None && is_.gadget == Gadget.None)
                {
                    string text = was.gadget == Gadget.AirHorn ? "AIR HORN — DIDDY IS STUNNED" : was.gadget == Gadget.PaparazziCamera ? "PAPARAZZI FLASH!" : "SUBPOENA!";
                    Say(now, g, text, Cyan, true, "stinger", true); _bonus[i] += 8f;
                }
                if (is_.action.sequence != was.action.sequence && is_.action.kind == CharacterAction.Bat) _timeline.Add(now, "swing", Loud(g));
                _seen[i] = is_;
            }
            if (_match.ReceiptsLeaked.Value > _leaked)
            {
                _leaked = _match.ReceiptsLeaked.Value;
                Say(now, null, $"RECEIPT LEAKED — {_leaked}/{_match.ReceiptsRequired.Value}", Gold, true, "pickup");
            }
            // A leak burns its phone: say where the line opened up next.
            if (_match.Raid.Value == RaidStage.None && (Flat(_match.TipLine(0), _phoneA) > 2f || Flat(_match.TipLine(1), _phoneB) > 2f))
            {
                int moved = Flat(_match.TipLine(0), _phoneA) > 2f ? 0 : 1;
                if (_phoneA != Vector3.zero) Say(now, null, "THAT LINE'S BURNED — NEW TIP LINE: " + _match.TipLineLabel(moved), Gold, false);
                _phoneA = _match.TipLine(0); _phoneB = _match.TipLine(1);
            }
            if (!_lastCall && _match.Raid.Value == RaidStage.GateOpen && _match.GuestsGotOut && _guests.Any(g => g.IsAlive.Value && !g.HasEscaped.Value))
            { _lastCall = true; Say(now, null, $"LAST CALL — {ReceiptRules.LastCallSeconds:0} SECONDS TO GET OUT", Green, true, "stinger"); }
            if (_match.Raid.Value != _raid)
            {
                _raid = _match.Raid.Value;
                if (_raid == RaidStage.Incoming) Say(now, null, "THE FEDS ARE HERE — BREACHING THE GATE", Gold, true, "stinger");
                else if (_raid == RaidStage.GateOpen) Say(now, null, "GATE OPEN — RUN FOR IT!", Green, true, "stinger");
            }
            var cam = _director.Cam.transform.position;
            foreach (var pair in _doors.ToList())
            {
                if (!pair.Key) continue;
                bool open = pair.Key.IsOpen.Value;
                if (open != pair.Value) { _doors[pair.Key] = open; if (Vector3.Distance(pair.Key.transform.position, cam) < 22f) _timeline.Add(now, open ? "door" : "doorclose", true); }
            }
        }

        // ------------------------------------------------------------------ staged set pieces

        private void Stage(float now)
        {
            foreach (var puppet in _puppets.Where(p => now > p.Value.until).Select(p => p.Key).ToList()) _puppets.Remove(puppet);
            foreach (var pair in _puppets)
            {
                var g = _guests[pair.Key]; Vector3 to = _diddy.transform.position - g.transform.position; to.y = 0;
                if (to.sqrMagnitude > .01f) g.SetBotInputServer(Vector2.zero, Quaternion.LookRotation(to).eulerAngles.y, false);
            }
            if (_diddy.IsStunned.Value || !_diddy.IsAlive.Value) return;
            // Oil bottle: thrown at a guest running ahead of him at mid range.
            if (now > _nextBottleAt && _diddy.BabyOilCount.Value > 0 && !_diddy.ActionBusy && _brain.State == HunterBrainState.Chase)
            {
                foreach (var g in _guests)
                {
                    if (!g.IsAlive.Value || g.IsHidden.Value || g.HasEscaped.Value || g.IsOilSlowed.Value || g.IsOilSliding.Value) continue;
                    Vector3 to = g.transform.position - _diddy.transform.position; to.y = 0; float d = to.magnitude;
                    if (d < 6f || d > 11f || Vector3.Dot(_diddy.transform.forward, to / d) < .9f || !GameplayPhysics.HasLineOfSight(_diddy.transform.position + Vector3.up * 1.4f, g.transform.position + Vector3.up, _diddy.transform, g.transform)) continue;
                    _diddy.PerformThrowBabyOilAtServer(g.transform.position); _nextBottleAt = now + 17f; break;
                }
            }
            // Freeze ray / time gun: a guest on the run turns and fires.
            if (now > _nextRayAt)
            {
                for (int i = 0; i < _guests.Count; i++)
                {
                    var g = _guests[i];
                    if (!g.IsAlive.Value || g.IsHidden.Value || g.HasEscaped.Value || g.ActionBusy || g.IsVaulting || _puppets.ContainsKey(i)) continue;
                    Vector3 to = _diddy.transform.position - g.transform.position; to.y = 0; float d = to.magnitude;
                    bool freeze = g.FreezeCharges.Value > 0 && g.FreezeFireCooldown.Value <= 0f && d > 4f && d < 9f;
                    bool time = !freeze && g.TimeCharges.Value > 0 && g.TimeFireCooldown.Value <= 0f && d > 8f && d < 13f;
                    if (!freeze && !time) continue;
                    if (_brain.State != HunterBrainState.Chase || !GameplayPhysics.HasLineOfSight(g.transform.position + Vector3.up * 1.3f, _diddy.transform.position + Vector3.up * 1.3f, g.transform, _diddy.transform)) continue;
                    float flat = d, rise = (_diddy.transform.position.y + 1.1f) - (g.transform.position.y + 1.35f);
                    _puppets[i] = (now + .7f, time);
                    g.PerformSurvivorRayServer(time, -Mathf.Atan2(rise, Mathf.Max(.1f, flat)) * Mathf.Rad2Deg);
                    Say(now, g, time ? Name(g) + " FIRES THE TIME GUN" : Name(g) + " FIRES THE FREEZE RAY", Cyan, false, "freezeshot");
                    _nextRayAt = now + 12f; break;
                }
            }
        }

        // ------------------------------------------------------------------ the shot

        private float Interest(int i, out ShowcaseDirector.Shot shot, out Vector3 anchor)
        {
            var g = _guests[i]; shot = ShowcaseDirector.Shot.Follow; anchor = default;
            // Stay on a kill: the fall, and Diddy standing over it, before the camera moves on.
            if (!g.IsAlive.Value && !g.HasEscaped.Value && _diedAt[i] >= 0f && _now - _diedAt[i] < 2.5f) { shot = ShowcaseDirector.Shot.Duel; return 40f; }
            if (!g.IsAlive.Value || g.HasEscaped.Value || (Cast != null && !Cast.Contains(g))) return -1f;
            float d = Flat(g.transform.position, _diddy.transform.position), s = _bonus[i];
            if (Time.time >= _losAt[i]) { _losAt[i] = Time.time + .25f; _los[i] = d < 24f && GameplayPhysics.HasLineOfSight(_diddy.transform.position + Vector3.up * 1.4f, g.transform.position + Vector3.up, _diddy.transform, g.transform); }
            if (_diddy.IsStunned.Value && d < 14f) { s += 11f; shot = ShowcaseDirector.Shot.Duel; }
            if (g.IsHidden.Value) { if (d < 16f) { s += 6f + (16f - d) * .3f; shot = ShowcaseDirector.Shot.Hide; anchor = g.transform.position; } }
            else if (_los[i] && d < 22f) { s += 5f + (22f - d) * .45f; shot = d < 5.5f ? ShowcaseDirector.Shot.Duel : ShowcaseDirector.Shot.Chase; }
            if (g.IsVaulting || g.IsDodging || g.IsKnockedDown || g.IsOilSliding.Value) { s += 6f; if (d < 14f) shot = ShowcaseDirector.Shot.Chase; }
            if (g.UploadProgress.Value > 0f && shot == ShowcaseDirector.Shot.Follow)
            {
                s += 4f; shot = ShowcaseDirector.Shot.Leak;
                anchor = Flat(g.transform.position, _match.TipLine(0)) < Flat(g.transform.position, _match.TipLine(1)) ? _match.TipLine(0) : _match.TipLine(1);
            }
            if (_match.Raid.Value != RaidStage.None && Flat(g.transform.position, _match.EscapePoint) < 24f) { s += 7f; shot = ShowcaseDirector.Shot.Gate; anchor = _match.RaidGate.Value; }
            if (g.ShookRemaining.Value > 0f) s += 3f;
            return s;
        }

        private void Direct(float now)
        {
            if (Manual) return;
            // Now and then the camera is Diddy's: the hunt from behind his shoulder.
            if (now < _diddyShotUntil) return;
            if (DiddyShotEvery > 0f && _chasing && now > _nextDiddyShot && _diddy.IsAlive.Value)
            {
                _nextDiddyShot = now + DiddyShotEvery; _diddyShotUntil = now + 3.2f; _director.TryCut(ShowcaseDirector.Shot.Follow, _diddy, now); return;
            }
            int best = -1; float bestScore = float.NegativeInfinity; var bestShot = ShowcaseDirector.Shot.Follow; Vector3 bestAnchor = default;
            float currentScore = -1f; int currentIndex = _director.Focus ? _guests.IndexOf(_director.Focus) : -1;
            for (int i = 0; i < _guests.Count; i++)
            {
                float s = Interest(i, out var shot, out var anchor);
                if (i == currentIndex) currentScore = s;
                if (s > bestScore) { bestScore = s; best = i; bestShot = shot; bestAnchor = anchor; }
            }
            if (best < 0) return;
            // Quiet stretches become a fast-forward montage ("meanwhile...").
            if (bestScore < 3.5f) { if (_quietSince < 0f) _quietSince = now; } else if (bestScore >= 5f) { _quietSince = -1f; }
            bool wantMontage = Montage && _quietSince >= 0f && now - _quietSince > 2f && bestScore < 5f;
            if (wantMontage != _montage)
            {
                _montage = wantMontage; _montageNext = now;
                if (_montage) _overlay.Say("MEANWHILE...", Color.white, 2.2f, true);
            }
            if (_montage)
            {
                if (now >= _montageNext)
                {
                    var alive = _guests.Where(g => g.IsAlive.Value && !g.HasEscaped.Value).ToList();
                    if (alive.Count > 0) { _montageIndex = (_montageIndex + 1) % alive.Count; var g = alive[_montageIndex]; _director.Cut(_montageIndex % 2 == 0 ? ShowcaseDirector.Shot.Wide : ShowcaseDirector.Shot.Follow, g, now); }
                    _montageNext = now + 3f;
                }
                return;
            }
            float held = now - _director.ShotStarted;
            bool focusGone = !_director.Focus || currentIndex < 0 || currentScore < 0f;
            bool better = best != currentIndex || bestShot != _director.Current;
            float minHold = _director.Current == ShowcaseDirector.Shot.Duel ? 2.2f : 3.2f;
            if (focusGone || (better && held > minHold && bestScore > currentScore + 1.5f) || (better && bestScore > currentScore + 7f && held > 1.2f) ||
                (best == currentIndex && bestShot != _director.Current && held > 1.6f && bestScore > 4f))
                _director.TryCut(bestShot, _guests[best], now, bestAnchor);
            else if (_director.Current == ShowcaseDirector.Shot.Leak || _director.Current == ShowcaseDirector.Shot.Hide || _director.Current == ShowcaseDirector.Shot.Gate)
            { /* anchored shots keep their anchor */ }
        }

        private void Hud(float matchTime)
        {
            if (HudOff) { _overlay.HideHud(); return; }
            int alive = _guests.Count(g => g.IsAlive.Value && !g.HasEscaped.Value);
            _overlay.SetScore($"RECEIPTS {_match.ReceiptsLeaked.Value}/{_match.ReceiptsRequired.Value}   ·   IN PLAY {alive}   ·   ESCAPED {_guests.Count(g => g.HasEscaped.Value)}   ·   {(int)(matchTime / 60):0}:{(int)(matchTime % 60):00}");
            if (PlaceOverride != null) _overlay.SetPlace(PlaceOverride);
            else if (_director.Focus) _overlay.SetPlace(ShowcasePlaces.Name(_director.Focus.transform.position));
        }
    }
}
#endif
