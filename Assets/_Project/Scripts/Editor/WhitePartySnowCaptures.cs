#if UNITY_EDITOR
using System.Collections;
using System.Linq;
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
    public sealed partial class ControllerMenuPlayTests
    {
        /// <summary>
        /// Review shots (opt in) of the White Party's snow as a player sees it: the game camera in a solo match, the snowfall
        /// running, at a street, under a street light, in the park (after walking a line of footprints), at the townhouse and
        /// at the crossing. Written to Recordings/$AAA_REVIEW_FOLDER (see AaaReviewCaptures) with the particle counts.
        /// </summary>
        [UnityTest, Explicit, Timeout(900000)]
        public IEnumerator WhitePartySnowShots()
        {
            SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
            var start = SessionController.Instance.StartSoloAsync(WhitePartyLayout.Scene, SoloRole.Survivor, SoloDifficulty.Normal, 1, 27104);
            yield return Until(() => start.IsCompleted, "Solo host did not start");
            Assert.IsTrue(start.Result.success, start.Result.errorMessage);
            yield return Until(() => MatchStateNetwork.Instance && MatchStateNetwork.Instance.IsSpawned, "The White Party did not load", 180);
            var match = MatchStateNetwork.Instance;
            yield return Until(() => match.Phase.Value == MatchPhase.Playing, "Solo match did not start on its own", 150);
            var all = Object.FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None).Where(c => c.IsSpawned).ToList();
            foreach (var hunter in all.Where(c => c.Role.Value == PlayerRole.Hunter))
            {
                hunter.GetComponent<HunterBotController>().enabled = false;
                hunter.TeleportServer(new Vector3(-40f, .2f, -60f), 0f);
            }
            foreach (var bot in all.Where(c => c.IsBot.Value && c.Role.Value == PlayerRole.Survivor)) { var t = bot.GetComponent<SurvivorTactics>(); if (t) t.enabled = false; }
            var me = NetworkPlayerCharacter.LocalPlayer;
            Assert.IsNotNull(me, "a local player");
            var snow = Object.FindFirstObjectByType<SnowfallPresenter>();
            Assert.IsNotNull(snow, "it snows");

            IEnumerator Frames(int n) { for (int f = Time.frameCount + n; Time.frameCount < f;) yield return null; }
            IEnumerator At(string name, Vector3 feet, float yaw, float pitch, float settle = 3f)
            {
                me.TeleportServer(feet, yaw);
                Aim(me, yaw, pitch);
                float until = Time.time + settle;
                while (Time.time < until) { Aim(me, yaw, pitch); yield return null; }
                yield return Frames(2);
                yield return Shot(name);
                int particles = snow.ParticlesAlive;
                Debug.Log($"[SnowShots] {name}: {particles} snow particles alive, {snow.LampCount} lit street lights");
            }

            yield return At("snow_01_street", new Vector3(-52f, .12f, -2.5f), 80f, 4f);
            yield return At("snow_02_streetlight", new Vector3(-48f, .12f, 1.5f), 330f, 14f);
            yield return At("snow_03_townhouse", new Vector3(35f, .12f, -1.5f), 0f, 12f);
            yield return At("snow_04_crossing", new Vector3(-8f, .12f, -8f), 45f, 6f);
            // Walk a line across the park lawn (teleported in strides, which lays prints like walking) and look back at it.
            Vector3 a = new Vector3(30f, .15f, -67f), b = new Vector3(42f, .15f, -69f);
            for (int i = 0; i <= 16; i++)
            {
                me.TeleportServer(Vector3.Lerp(a, b, i / 16f), Mathf.Atan2(b.x - a.x, b.z - a.z) * Mathf.Rad2Deg);
                yield return Frames(6);
            }
            yield return At("snow_05_park_footprints", b + new Vector3(3f, 0f, 1f), 258f, 22f, 1.5f);
            yield return At("snow_06_park_wide", new Vector3(20f, .15f, -16f), 140f, 4f);
            yield return At("snow_07_lamplight", new Vector3(-38f, .12f, -4.5f), 292f, -4f);
            Debug.Log($"[SnowShots] footprints laid {SnowfallPresenter.PrintsLaid}");
        }
    }
}
#endif
