#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor.Tests
{
    // The basement club in a real match: bots walk into it from the mansion foyer, its phone and arsenal spots are usable,
    // and it reads under the game's own lighting. Writes Recordings/GameFlow_2026-10-21/club_runtime.txt and club_*.png.
    public sealed partial class ControllerMenuPlayTests
    {
        [UnityTest, Explicit, Timeout(900000)]
        public IEnumerator ClubRuntimeProbe()
        {
            var log = new StringBuilder();
            const string dir = "Recordings/GameFlow_2026-10-21";
            Directory.CreateDirectory(dir);
            SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
            var start = SessionController.Instance.StartSoloAsync("DetroitNeighborhood", SoloRole.Survivor, SoloDifficulty.Normal, 4, 18905);
            yield return Until(() => start.IsCompleted, "Solo host did not start");
            Assert.IsTrue(start.Result.success, start.Result.errorMessage);
            yield return Until(() => MatchStateNetwork.Instance && MatchStateNetwork.Instance.IsSpawned, "Detroit did not load", 150);
            var match = MatchStateNetwork.Instance;
            yield return Until(() => match.Phase.Value == MatchPhase.Playing, "Solo match did not start on its own", 150);
            var all = Object.FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None).Where(c => c.IsSpawned).ToList();
            var diddy = all.Single(c => c.Role.Value == PlayerRole.Hunter);
            diddy.GetComponent<HunterBotController>().enabled = false;
            var guests = all.Where(c => c.Role.Value == PlayerRole.Survivor).ToList();
            foreach (var g in guests) { var t = g.GetComponent<SurvivorTactics>(); if (t) t.enabled = false; }

            // What the match made of the landmarks.
            var phoneField = typeof(MatchStateNetwork).GetField("_phoneSpots", BindingFlags.NonPublic | BindingFlags.Instance);
            var phones = (IList)phoneField.GetValue(match);
            var labels = new List<string>();
            foreach (var p in phones) labels.Add((string)p.GetType().GetField("label").GetValue(p) + " " + p.GetType().GetField("position").GetValue(p));
            log.AppendLine("phone spots: " + string.Join(" | ", labels));
            Assert.IsTrue(labels.Any(l => l.StartsWith("THE CLUB")), "the club phone spot is usable");
            var spots = (List<Vector3>)typeof(MatchStateNetwork).GetField("_receiptSpots", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(match);
            int clubStashes = spots.Count(p => p.y < -4f);
            log.AppendLine($"receipt spots {spots.Count}, in the club {clubStashes}");
            Assert.GreaterOrEqual(clubStashes, 3, "club stashes made it onto the navmesh");

            // Walk in from the mansion foyer: a guest to every club spot, Diddy to the dance floor.
            Time.timeScale = 2f;
            var foyer = new Vector3(0f, .4f, 95f);
            var targets = MapLandmarks.Stashes.Where(s => s.position.y < -4f).Select(s => (s.label, s.position))
                .Concat(MapLandmarks.Phones.Where(s => s.position.y < -4f).Select(s => ("phone " + s.label, s.position))).ToList();
            var walker = guests.First(g => g.IsBot.Value);
            foreach (var (label, target) in targets)
            {
                var (ok, seconds, left) = (false, 0f, 0f);
                yield return Walk(walker, foyer, target, r => (ok, seconds, left) = r);
                log.AppendLine($"guest foyer -> {label}: {(ok ? "arrived" : "DID NOT ARRIVE")} in {seconds:F0} s game time, {left:F1} m left, stopped at {walker.transform.position}");
                File.WriteAllText(Path.Combine(dir, "club_runtime.txt"), log.ToString());
            }
            {
                var (ok, seconds, left) = (false, 0f, 0f);
                var cc = diddy.GetComponent<CharacterController>();
                log.AppendLine($"Diddy controller radius {cc.radius} height {cc.height} step {cc.stepOffset}");
                foreach (var (label, target) in targets)
                {
                    yield return Walk(diddy, foyer, target, r => (ok, seconds, left) = r);
                    log.AppendLine($"Diddy foyer -> {label}: {(ok ? "arrived" : "DID NOT ARRIVE")} in {seconds:F0} s, {left:F1} m left, stopped at {diddy.transform.position}");
                    File.WriteAllText(Path.Combine(dir, "club_runtime.txt"), log.ToString());
                }
            }
            Time.timeScale = 1f;

            // How it reads in game: the player camera's settings, at the game's brightness.
            var main = Camera.main;
            var camGo = new GameObject("Club probe camera"); var cam = camGo.AddComponent<Camera>();
            if (main) cam.CopyFrom(main);
            cam.enabled = false; cam.fieldOfView = 62f;
            var rt = new RenderTexture(1280, 720, 24); cam.targetTexture = rt;
            var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            var shots = new[]
            {
                ("corridor", new Vector3(10f, -4.4f, 122f), new Vector3(10f, -5.2f, 134f)),
                ("dance_floor", new Vector3(-6f, -4.6f, 158f), new Vector3(0.2f, -6.4f, 167f)),
                ("north_booths", new Vector3(10f, -4.6f, 150f), new Vector3(18f, -5.6f, 155f)),
                ("south_booths", new Vector3(-10f, -4.6f, 150f), new Vector3(-18f, -5.6f, 155f)),
                ("from_dj", new Vector3(0f, -4.4f, 175f), new Vector3(0f, -6.0f, 155f)),
            };
            foreach (var (name, from, to) in shots)
            {
                camGo.transform.position = from; camGo.transform.LookAt(to);
                for (int f = 0; f < 3; f++) yield return null;
                cam.Render(); RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); RenderTexture.active = null;
                float luminance = tex.GetPixels32().Average(c => .2126f * c.r + .7152f * c.g + .0722f * c.b);
                File.WriteAllBytes(Path.Combine(dir, $"club_{name}.png"), tex.EncodeToPNG());
                log.AppendLine($"shot {name}: mean luminance {luminance:F0}/255");
            }
            Object.Destroy(camGo); Object.Destroy(rt);
            File.WriteAllText(Path.Combine(dir, "club_runtime.txt"), log.ToString());
            Debug.Log(log.ToString());
        }

        private static IEnumerator Walk(NetworkPlayerCharacter actor, Vector3 from, Vector3 to, System.Action<(bool, float, float)> done)
        {
            actor.TeleportServer(from, 0f);
            yield return null; yield return null;
            var route = actor.GetComponent<BotPathFollower>();
            route.Clear();
            bool set = route.SetDestination(to, true);
            float started = Time.time;
            while (set && Time.time - started < 90f && !route.Reached && SurvivorTacticsRules.Flat(actor.transform.position, to) > 1.2f)
            {
                route.Tick(true);
                yield return null;
            }
            route.Stop();
            float left = Vector3.Distance(actor.transform.position, to);
            done((set && left < 2.5f, Time.time - started, left));
        }
    }
}
#endif
