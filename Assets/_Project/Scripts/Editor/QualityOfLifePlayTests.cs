#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using ProjectHollywood.Audio;
using ProjectHollywood.Config;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using ProjectHollywood.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace ProjectHollywood.Editor.Tests
{
    public sealed partial class ControllerMenuPlayTests
    {
        // Toggle sprint, the empty-weapon switch, teammate pings and the ability-ready chime, in a solo guest match.
        [UnityTest, Timeout(300000)]
        public IEnumerator QualityOfLifeAssistsWorkInASoloGuestMatch()
        {
            var keys = new[] { GameplayAssistPreferences.ToggleSprintKey, GameplayAssistPreferences.ControllerSprintKey, GameplayAssistPreferences.WeaponFallbackKey, GameplayAssistPreferences.ReadySoundsKey };
            var saved = keys.ToDictionary(k => k, k => PlayerPrefs.HasKey(k) ? PlayerPrefs.GetInt(k) : (int?)null);
            bool hudWasVisible = GameplayHudUI.IsGameplayHudVisible;
            try
            {
                GameplayAssistPreferences.ToggleSprint = GameplayAssistPreferences.ToggleControllerSprint = true;
                GameplayAssistPreferences.WeaponFallback = true; GameplayAssistPreferences.ReadySounds = true;
                GameplayHudUI.SetGameplayHudVisible(true);
                SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
                var start = SessionController.Instance.StartSoloAsync("NetworkTest", SoloRole.Survivor, SoloDifficulty.Normal, 2, 18793);
                yield return Until(() => start.IsCompleted, "Solo host did not start");
                Assert.IsTrue(start.Result.success, start.Result.errorMessage);
                yield return Until(() => MatchStateNetwork.Instance && MatchStateNetwork.Instance.IsSpawned && NetworkPlayerCharacter.LocalPlayer, "Solo scene did not load");
                var match = MatchStateNetwork.Instance;
                yield return Until(() => match.Phase.Value == MatchPhase.Playing, "Solo match did not start", 60);
                var local = NetworkPlayerCharacter.LocalPlayer;
                var everyone = Object.FindObjectsByType<NetworkPlayerCharacter>().Where(c => c.IsSpawned).ToArray();
                var hunter = everyone.Single(c => c.Role.Value == PlayerRole.Hunter);
                var mate = everyone.First(c => c.IsBot.Value && c.Role.Value == PlayerRole.Survivor);
                Assert.AreEqual(PlayerRole.Survivor, local.Role.Value);
                // Hold the bots still: this test drives them.
                if (hunter.TryGetComponent<HunterBotController>(out var hunterBot)) hunterBot.enabled = false;
                if (mate.TryGetComponent<SurvivorTactics>(out var mateBot)) mateBot.enabled = false;

                // ---- the ASSISTS tab has a row and a help text for each new option
                PlayerMenuUI.Instance.OpenPause(); yield return null;
                Click("GameplaySettingsButton"); yield return null;
                Click("GameplayAssistsTab"); yield return null;
                foreach (var name in new[] { "AutoPickupSetting", "AutoDoorsSetting", "ToggleSprintSetting", "WeaponFallbackSetting", "ReadySoundsSetting" })
                {
                    Assert.IsNotNull(GameObject.Find(name), name);
                    EventSystem.current.SetSelectedGameObject(GameObject.Find(name));
                    yield return Until(() => GameObject.Find("PlayerMenuPanel").GetComponentsInChildren<Text>()
                        .Any(t => t.text == PlayerMenuUI.GameplayHint(name).body), name + " help did not follow focus", 3);
                    Canvas.ForceUpdateCanvases();
                    var help = GameObject.Find("PlayerMenuPanel").GetComponentsInChildren<Text>().First(t => t.text == PlayerMenuUI.GameplayHint(name).body);
                    Assert.LessOrEqual(help.preferredHeight, help.rectTransform.rect.height + 1, name + " help should fit its panel");
                }
                if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null) CaptureMenu("assists_qol");
                GameObject.Find("ToggleSprintSetting").GetComponent<OptionStepper>().adjust(1);
                GameplayAssistPreferences.Reload();
                Assert.IsFalse(GameControls.UsingController ? GameplayAssistPreferences.ToggleControllerSprint : GameplayAssistPreferences.ToggleSprint, "the row saves this device's choice");
                GameplayAssistPreferences.ToggleSprint = GameplayAssistPreferences.ToggleControllerSprint = true;
                PlayerMenuUI.Instance.Close(); yield return null;
                // The frame after a menu closes ignores gameplay input (PlayerMenuUI.BlocksGameplay): let it pass.
                yield return new WaitForSecondsRealtime(.3f);

                // ---- toggle sprint: one press of the stick keeps sprinting with the button up; stopping ends it
                var settings = new PlayerSettingsData();
                GameControls.ResetSprintToggle();
                yield return Send(new GamepadState { leftStick = new Vector2(0f, 1f) }.WithButton(GamepadButton.LeftStick));
                Assert.IsTrue(GameControls.Read(settings, .02f, false).sprint, "the press starts a sprint");
                yield return Send(new GamepadState { leftStick = new Vector2(0f, 1f) });
                Assert.IsTrue(GameControls.Read(settings, .02f, false).sprint, "and it keeps going with the button up");
                yield return Send(new GamepadState());
                float stopBy = Time.realtimeSinceStartup + 2f;
                bool stopped = false;
                while (!stopped && Time.realtimeSinceStartup < stopBy) { stopped = !GameControls.Read(settings, .1f, false).sprint; yield return null; }
                Assert.IsTrue(stopped, "standing still ends the toggled sprint");
                GameplayAssistPreferences.ToggleSprint = GameplayAssistPreferences.ToggleControllerSprint = false;
                yield return Send(new GamepadState { leftStick = new Vector2(0f, 1f) });
                Assert.IsFalse(GameControls.Read(settings, .02f, false).sprint, "with the toggle off, no sprint without holding");
                yield return Send(new GamepadState());

                // ---- pings: a guest's reaches the guest player, replaces their last one, and is a scream for the bots
                PartyEventPresenter.Pings.Clear();
                AudioManager.Instance.RecentCues.Clear();
                Assert.IsTrue(mate.TeamPingServer(TeamPing.Danger, TeamPingSubject.Diddy, hunter.transform.position + Vector3.up));
                yield return Until(() => PartyEventPresenter.Pings.Any(p => p.sender == mate.NetworkObjectId), "the guest player never saw the ping", 3);
                var shown = PartyEventPresenter.Pings.Single(p => p.sender == mate.NetworkObjectId);
                Assert.AreEqual("DIDDY SPOTTED", shown.label);
                Assert.IsFalse(shown.forDiddy);
                CollectionAssert.Contains(AudioManager.Instance.RecentCues, SoundCue.TeamPingDanger);
                var calloutTime = typeof(SurvivorTactics).GetField("_calloutTime", BindingFlags.Static | BindingFlags.NonPublic);
                Assert.That((float)calloutTime.GetValue(null), Is.EqualTo(Time.time).Within(1f), "a danger ping is a scream for the bot guests");
                Assert.IsTrue(mate.TeamPingServer(TeamPing.Route, TeamPingSubject.Spot, mate.transform.position + Vector3.forward * 5f));
                yield return Until(() => PartyEventPresenter.Pings.Any(p => p.sender == mate.NetworkObjectId && p.label == "THIS WAY"), "the new ping never replaced the old", 3);
                Assert.AreEqual(1, PartyEventPresenter.Pings.Count(p => p.sender == mate.NetworkObjectId), "one ping per guest");

                Assert.IsFalse(hunter.TeamPingServer(TeamPing.Danger, TeamPingSubject.Spot, hunter.transform.position), "Diddy has no pings");
                Assert.IsFalse(local.TeamPingServer(TeamPing.Equipment, TeamPingSubject.Spot, local.transform.position), "a subject must fit its kind");
                Assert.IsFalse(local.TeamPingServer(TeamPing.Route, TeamPingSubject.Spot, local.transform.position + Vector3.forward * 200f), "too far");
                int accepted = 0;
                for (int i = 0; i < 8; i++) if (local.TeamPingServer(TeamPing.Route, TeamPingSubject.Spot, local.transform.position + Vector3.right)) accepted++;
                Assert.AreEqual((int)TeamPingRules.BurstPings, accepted, "mashing the button is held to the burst allowance");

                // The real button: D-pad right pings (once the allowance has refilled), a quick second press marks danger.
                yield return new WaitForSecondsRealtime(TeamPingRules.RefillSeconds * TeamPingRules.BurstPings + .3f);
                PartyEventPresenter.Pings.Clear();
                yield return Tap(GamepadButton.DpadRight);
                yield return Until(() => PartyEventPresenter.Pings.Any(p => p.sender == local.NetworkObjectId), "D-pad right did not ping", 3);
                var handle = typeof(NetworkPlayerCharacter).GetMethod("HandlePingInput", BindingFlags.Instance | BindingFlags.NonPublic);
                yield return new WaitForSecondsRealtime(TeamPingRules.DoubleTapSeconds + .1f);
                handle.Invoke(local, new object[] { new GameplayInput { ping = true } });
                handle.Invoke(local, new object[] { new GameplayInput { ping = true } });
                yield return Until(() => PartyEventPresenter.Pings.Any(p => p.sender == local.NetworkObjectId && p.label == "DANGER"), "a double tap did not mark danger", 3);

                // ---- empty-weapon fallback: an empty freeze ray hands over to the time gun; off, it stays put
                local.BatDurability.Value = local.SpatulaDurability.Value = 0;
                local.FreezeCharges.Value = 0; local.TimeCharges.Value = 1; local.TimeFireCooldown.Value = 0;
                local.EquippedSurvivorWeapon.Value = SurvivorWeapon.FreezeRay;
                yield return Until(() => local.EquippedSurvivorWeapon.Value == SurvivorWeapon.TimeGun, "the empty freeze ray was not swapped", 3);
                GameplayAssistPreferences.WeaponFallback = false;
                local.EquippedSurvivorWeapon.Value = SurvivorWeapon.FreezeRay;
                yield return new WaitForSecondsRealtime(.8f);
                Assert.AreEqual(SurvivorWeapon.FreezeRay, local.EquippedSurvivorWeapon.Value, "with the option off nothing switches");
                // An attack pressed with the empty one fires the one that works.
                GameplayAssistPreferences.WeaponFallback = true;
                typeof(NetworkPlayerCharacter).GetMethod("SendAttackPress", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(local, null);
                yield return Until(() => local.TimeCharges.Value == 0, "the attack never reached the time gun", 4);

                // ---- the ready chime: the freeze ray's cooldown running out chimes; with the option off it doesn't
                yield return Until(() => !local.ActionBusy, "the shot never finished", 3);
                local.FreezeCharges.Value = 1; local.EquippedSurvivorWeapon.Value = SurvivorWeapon.FreezeRay;
                local.FreezeFireCooldown.Value = 2.2f;
                yield return new WaitForSecondsRealtime(.3f);
                AudioManager.Instance.RecentCues.Clear();
                yield return Until(() => AudioManager.Instance.RecentCues.Contains(SoundCue.AbilityReady), "no chime when the freeze ray came back", 6);
                GameplayAssistPreferences.ReadySounds = false;
                local.FreezeFireCooldown.Value = 2.2f;
                yield return new WaitForSecondsRealtime(.3f);
                AudioManager.Instance.RecentCues.Clear();
                yield return Until(() => local.FreezeFireCooldown.Value <= 0f, "the cooldown never ran out", 6);
                yield return new WaitForSecondsRealtime(.4f);
                CollectionAssert.DoesNotContain(AudioManager.Instance.RecentCues, SoundCue.AbilityReady, "the chime is optional");
            }
            finally
            {
                foreach (var entry in saved)
                    if (entry.Value.HasValue) PlayerPrefs.SetInt(entry.Key, entry.Value.Value); else PlayerPrefs.DeleteKey(entry.Key);
                PlayerPrefs.Save();
                GameplayAssistPreferences.Reload();
                GameplayHudUI.SetGameplayHudVisible(hudWasVisible);
                SoloMatch.End();
            }
        }
    }
}
#endif
