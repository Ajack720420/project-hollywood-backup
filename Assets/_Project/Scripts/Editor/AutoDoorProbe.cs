#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using System.Text;
using NUnit.Framework;
using ProjectHollywood.Config;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Interaction;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ProjectHollywood.Editor.Tests
{
    public sealed partial class ControllerMenuPlayTests
    {
        // Every closed outside door of a building in Detroit (houses, the restaurant, Wal-Debt, the mansion), approached by
        // Diddy from 1.6 m outside, straight at it: which of
        // the auto-open checks pass (AutoDoorRules, DoorInteractable.CanAutoOpenFromServer, the overlap the character
        // scans with). Writes Recordings/AutoDoorProbe.txt; fails if any house entry door would stay shut to a
        // sprinting or walking Diddy.
        [UnityTest, Timeout(600000)]
        public IEnumerator EveryHouseEntryDoorOpensForDiddyRunningOrWalkingAtIt()
        {
            bool wasAuto = GameplayAssistPreferences.AutoDoors;
            GameplayAssistPreferences.AutoDoors = true;
            SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
            var start = SessionController.Instance.StartSoloAsync("DetroitNeighborhood", SoloRole.Hunter, SoloDifficulty.Normal, 1, 18794);
            yield return Until(() => start.IsCompleted, "Solo host did not start");
            Assert.IsTrue(start.Result.success, start.Result.errorMessage);
            yield return Until(() => MatchStateNetwork.Instance && MatchStateNetwork.Instance.IsSpawned && NetworkPlayerCharacter.LocalPlayer, "Solo scene did not load", 240);
            var match = MatchStateNetwork.Instance;
            yield return Until(() => match.Phase.Value == MatchPhase.Playing, "Solo match did not start", 150);
            var me = NetworkPlayerCharacter.LocalPlayer;
            Assert.AreEqual(PlayerRole.Hunter, me.Role.Value);
            foreach (var bot in Object.FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None).Where(c => c.IsBot.Value))
            {
                if (bot.TryGetComponent(out SurvivorTactics tactics)) tactics.enabled = false;
                bot.TeleportServer(new Vector3(-200f, -50f, -200f), 0f);
            }
            yield return Until(() => me.AutoDoorEntryEnabled, "the auto-door preference never reached the host", 10);

            var report = new StringBuilder();
            int houseDoors = 0, other = 0;
            var failed = new System.Collections.Generic.List<string>();
            var hits = new Collider[64];
            var cfg = GameConfig.Instance;
            foreach (var door in Object.FindObjectsByType<DoorInteractable>(FindObjectsSortMode.None).OrderBy(d => d.name))
            {
                if (!door.IsSpawned) continue;
                var house = door.OutsideHouse;
                string label0 = house != null ? $"house {house.index}" : "building";
                if (!door.EntryInward(out var inward))
                {
                    other++; report.AppendLine($"not an entry: {door.name} at {door.TraversalCenter}");
                    Assert.IsFalse(door.name.Contains("Combover front") || door.name.Contains("Wal-Debt entrance") || door.name.Contains("Wal-Debt exit"),
                        door.name + " is a way in from the street");
                    continue;
                }
                Assert.IsFalse(door.name.Contains("enclosed rooms"), door.name + " is between two rooms");
                houseDoors++;
                if (door.IsOpen.Value) door.ResetForMatchServer();
                Vector3 feet = door.TraversalCenter - inward * 1.6f + Vector3.up * 1.5f;
                if (Physics.Raycast(feet, Vector3.down, out var ground, 4f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) feet = ground.point;
                me.TeleportServer(feet, Quaternion.LookRotation(inward).eulerAngles.y);
                yield return null; yield return null;
                var at = me.transform.position;
                var line = new StringBuilder($"{label0} {door.name} centre {door.TraversalCenter} feet {at}:");
                bool ok = true;
                foreach (var (label, speed) in new[] { ("sprint", cfg.hunterSprintSpeed), ("walk", cfg.hunterWalkSpeed) })
                {
                    Vector3 velocity = inward * speed;
                    bool speedGate = velocity.sqrMagnitude >= AutoDoorRules.MinRunSpeed * AutoDoorRules.MinRunSpeed;
                    bool approach = AutoDoorRules.Approaching(at, door.TraversalCenter, inward, velocity, false);
                    bool sight = GameplayPhysics.HasLineOfSight(at + Vector3.up * .9f, door.TraversalCenter, me.transform, door.transform);
                    int count = Physics.OverlapSphereNonAlloc(at + Vector3.up * .9f, AutoDoorRules.Reach, hits, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
                    bool found = false; for (int i = 0; i < count; i++) if (hits[i].GetComponentInParent<DoorInteractable>() == door) found = true;
                    bool interact = door.CanInteract(me);
                    bool can = door.CanAutoOpenFromServer(me, velocity);
                    bool opens = speedGate && found && can;
                    line.Append($" [{label} {speed:0.00}: speed {speedGate} scan {found} reach {interact} approach {approach} sight {sight} => {(opens ? "OPENS" : "SHUT")}]");
                    if (!opens) ok = false;
                    if (!sight)
                        foreach (var hit in Physics.RaycastAll(at + Vector3.up * .9f, (door.TraversalCenter - at - Vector3.up * .9f).normalized,
                            Vector3.Distance(at + Vector3.up * .9f, door.TraversalCenter), Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                            line.Append($" blocker {hit.collider.name}({hit.transform.root.name})");
                }
                report.AppendLine(line.ToString());
                if (!ok) failed.Add($"{door.name} ({label0})");
            }
            report.Insert(0, $"{houseDoors} entry doors, {other} other doors; {failed.Count} would stay shut\n");
            var path = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "../Recordings/AutoDoorProbe.txt"));
            System.IO.File.WriteAllText(path, report.ToString());
            Debug.Log("[AutoDoorProbe]\n" + report);
            GameplayAssistPreferences.AutoDoors = wasAuto;

            // While the match is up: the game camera follows the anti-aliasing choice (TAA with MSAA off, or MSAA alone).
            var settings = RuntimePlayerSettings.Data; int aaWas = settings.antiAliasing;
            // Batch mode has no screen to draw the main camera into: it draws into a texture for these frames.
            var main = Camera.main;
            var target = new RenderTexture(640, 360, 24);
            try
            {
                main.targetTexture = target;
                var urp = (UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset)QualitySettings.renderPipeline;
                settings.antiAliasing = PlayerSettingsData.TemporalAntiAliasing; RuntimePlayerSettings.Apply();
                main.Render(); main.Render(); yield return null;
                Assert.AreEqual(UnityEngine.Rendering.Universal.AntialiasingMode.TemporalAntiAliasing, RuntimePlayerSettings.MainCameraAntialiasing);
                Assert.AreEqual(1, urp.msaaSampleCount, "TAA runs with MSAA off");
                settings.antiAliasing = 1; RuntimePlayerSettings.Apply();
                main.Render(); main.Render(); yield return null;
                Assert.AreEqual(UnityEngine.Rendering.Universal.AntialiasingMode.None, RuntimePlayerSettings.MainCameraAntialiasing);
                Assert.AreEqual(2, urp.msaaSampleCount);
            }
            finally
            {
                if (main != null) main.targetTexture = null;
                target.Release(); Object.Destroy(target);
                settings.antiAliasing = aaWas; RuntimePlayerSettings.Apply();
            }
            Assert.Greater(houseDoors, 17, "the houses' 17 entry doors and the other buildings' ways in");
            Assert.IsEmpty(failed, "house entry doors that stay shut (see Recordings/AutoDoorProbe.txt): " + string.Join(", ", failed));
        }
    }
}
#endif
