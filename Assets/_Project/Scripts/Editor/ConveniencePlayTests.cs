#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using ProjectHollywood.UI;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace ProjectHollywood.Editor.Tests
{
    public sealed partial class ControllerMenuPlayTests
    {
        [UnityTest]
        public IEnumerator ConvenienceSettingsAndPickupsRespectEachPlayerAndTheirLoadout()
        {
            var saved = new Dictionary<string, int?>();
            foreach (var key in new[] { GameplayAssistPreferences.AutoPickupKey, GameplayAssistPreferences.ProtectLoadKey, GameplayAssistPreferences.AutoDoorsKey })
                saved[key] = PlayerPrefs.HasKey(key) ? PlayerPrefs.GetInt(key) : (int?)null;
            var created = new List<GameObject>();
            NetworkPlayerCharacter guest = null; bool wasEnabled = false;
            try
            {
                GameplayAssistPreferences.AutoPickup = true; GameplayAssistPreferences.ProtectLoad = true; GameplayAssistPreferences.AutoDoors = true;
                SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
                SessionController.Instance.preferredRole = PlayerRole.Hunter;
                var host = SessionController.Instance.StartLocalHostAsync("127.0.0.1", 7901, "NetworkTest");
                yield return Until(() => host.IsCompleted, "Host startup timed out"); Assert.IsTrue(host.Result.success, host.Result.errorMessage);
                yield return Until(() => NetworkPlayerCharacter.LocalPlayer && MatchStateNetwork.Instance && MatchStateNetwork.Instance.IsSpawned, "Lobby did not load");
                var hunter = NetworkPlayerCharacter.LocalPlayer; var match = MatchStateNetwork.Instance;
                hunter.SetLobbyReadyRpc(true); guest = match.SpawnBotSurvivorServer(); guest.GetComponent<SurvivorTactics>().enabled = false;
                match.RequestAdvanceRoundOrEndServerRpc(); yield return null;
                match.RequestAdvanceRoundOrEndServerRpc(); yield return null;
                yield return Until(() => match.Phase.Value == MatchPhase.Playing, "Match did not start");

                PlayerMenuUI.Instance.OpenPause(); yield return null;
                Click("GameplaySettingsButton"); yield return null;
                Click("GameplayAssistsTab"); yield return null;
                foreach (var name in new[] { "AutoPickupSetting", "ProtectPickupLoadSetting", "AutoDoorsSetting" })
                {
                    Assert.IsNotNull(GameObject.Find(name), name);
                    var hint = PlayerMenuUI.GameplayHint(name); Assert.IsNotEmpty(hint.body);
                    StringAssert.Contains("[" + GameControls.InteractLabel + "]", hint.body, "help must show the active interact binding");
                    EventSystem.current.SetSelectedGameObject(GameObject.Find(name));
                    yield return Until(() => GameObject.Find("PlayerMenuPanel").GetComponentsInChildren<Text>()
                        .Any(t => t.text == PlayerMenuUI.GameplayHint(name).body), name + " help did not follow focus", 3);
                    hint = PlayerMenuUI.GameplayHint(name);
                    Canvas.ForceUpdateCanvases();
                    var help = GameObject.Find("PlayerMenuPanel").GetComponentsInChildren<Text>().First(t => t.text == hint.body);
                    Assert.LessOrEqual(help.preferredHeight, help.rectTransform.rect.height + 1, name + " help should fit its panel");
                }
                Assert.IsNotNull(GameObject.Find("Active gameplay tab"));
                if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null) CaptureMenu("pickup_doors_polished");
                GameObject.Find("AutoPickupSetting").GetComponent<OptionStepper>().adjust(1);
                GameObject.Find("AutoDoorsSetting").GetComponent<OptionStepper>().adjust(1);
                GameplayAssistPreferences.Reload();
                Assert.IsFalse(GameplayAssistPreferences.AutoPickup || GameplayAssistPreferences.AutoDoors);
                Assert.IsFalse(hunter.AutoDoorEntryEnabled, "menu changes must reach the host for the owner");
                Assert.IsTrue(guest.AutoDoorEntryEnabled, "the host's menu must not change another character's preferences");
                PlayerMenuUI.Instance.Close(); yield return null;

                var origin = new Vector3(950, 40, -950);
                wasEnabled = guest.enabled; guest.enabled = false;
                guest.TeleportServer(origin, 0);
                guest.BatDurability.Value = guest.SpatulaDurability.Value = guest.GreaseCharges.Value = 0;
                guest.FreezeCharges.Value = guest.TimeCharges.Value = 0;
                guest.HeldGadget.Value = Gadget.None; guest.GadgetCharges.Value = 0; guest.MedkitCount.Value = 0;
                guest.EquippedSurvivorWeapon.Value = SurvivorWeapon.TimeGun;
                var scan = typeof(NetworkPlayerCharacter).GetMethod("TickAutoPickupServer", BindingFlags.Instance | BindingFlags.NonPublic);
                var next = typeof(NetworkPlayerCharacter).GetField("_nextPickupCheck", BindingFlags.Instance | BindingFlags.NonPublic);
                void Scan(bool force = true) { if (force) next.SetValue(guest, 0f); Physics.SyncTransforms(); scan.Invoke(guest, null); }
                WorldItemPickup Item(PickupItemType type, Vector3 offset)
                {
                    var obj = new GameObject("Convenience test " + type); created.Add(obj);
                    obj.transform.position = origin + offset;
                    obj.AddComponent<SphereCollider>().isTrigger = true; obj.AddComponent<NetworkObject>();
                    var item = obj.AddComponent<WorldItemPickup>(); item.itemType = type; item.GetComponent<NetworkObject>().Spawn();
                    return item;
                }

                var medkit = Item(PickupItemType.Medkit, Vector3.forward * .6f);
                guest.SetGameplayAssistsRpc(false, true, true); Scan();
                Assert.IsTrue(medkit.IsAvailable.Value); Assert.AreEqual(0, guest.MedkitCount.Value);
                medkit.InteractServer(guest);
                Assert.IsFalse(medkit.IsAvailable.Value, "manual USE still works with auto-pickup off");
                medkit.ResetPickupServer();
                guest.SetGameplayAssistsRpc(true, true, true); Scan();
                Assert.AreEqual(2, guest.MedkitCount.Value); Assert.IsFalse(medkit.IsAvailable.Value);

                var bat = Item(PickupItemType.BaseballBat, Vector3.forward * .6f);
                Scan(); Assert.IsTrue(guest.HasMeleeWeapon);
                Assert.AreEqual(SurvivorWeapon.TimeGun, guest.EquippedSurvivorWeapon.Value, "automatic equipment must not switch the selected weapon");
                var spatula = Item(PickupItemType.Spatula, Vector3.right * .6f);
                guest.SetGameplayAssistsRpc(true, false, true); Scan();
                Assert.IsTrue(spatula.IsAvailable.Value, "a held bat is never replaced by walking over a spatula");
                spatula.gameObject.SetActive(false);

                var oil = Item(PickupItemType.CookingOil, Vector3.forward * .6f);
                guest.SetGameplayAssistsRpc(true, true, true); Scan();
                Assert.IsTrue(oil.IsAvailable.Value); Assert.AreEqual(0, guest.GreaseCharges.Value, "extra hand load should be declined");
                guest.SetGameplayAssistsRpc(true, false, true); Scan();
                Assert.IsFalse(oil.IsAvailable.Value); Assert.Greater(guest.GreaseCharges.Value, 0);

                var drink = Item(PickupItemType.EnergyDrink, Vector3.forward * .6f);
                Scan(); Assert.IsTrue(drink.IsAvailable.Value); Assert.AreEqual(0f, guest.SugarRushRemaining.Value);
                drink.gameObject.SetActive(false);

                var blocked = Item(PickupItemType.Medkit, Vector3.forward * 1.1f);
                var wall = GameObject.CreatePrimitive(PrimitiveType.Cube); created.Add(wall);
                wall.transform.position = origin + new Vector3(0, .6f, .55f); wall.transform.localScale = new Vector3(2, 2, .12f);
                Scan(); Assert.IsTrue(blocked.IsAvailable.Value, "auto-pickup cannot collect through a wall");
                wall.SetActive(false); Scan(); Assert.IsFalse(blocked.IsAvailable.Value);
                blocked.ResetPickupServer(); Scan(); Assert.IsTrue(blocked.IsAvailable.Value, "inventory capacity remains enforced");

                guest.SetGameplayAssistsRpc(false, false, false);
                Assert.IsFalse(guest.AutoDoorEntryEnabled);
                guest.SetGameplayAssistsRpc(true, false, true);
                // Gadget caches use a separate system and must follow the same setting without auto-equipping a ray.
                int index = match.Gadgets.Count;
                match.Gadgets.Add(new GadgetSlot { gadget = Gadget.FreezeRay, available = true, position = origin + Vector3.forward * .7f });
                Scan(); Assert.AreEqual(1, guest.FreezeCharges.Value);
                Assert.IsFalse(match.Gadgets[index].available);
                Assert.AreEqual(SurvivorWeapon.TimeGun, guest.EquippedSurvivorWeapon.Value);

                // A spatula used to select Bat then restore TimeGun: the final value was right, but observers saw two switches.
                foreach (var obj in created) obj.SetActive(false);
                guest.BatDurability.Value = 0; guest.SpatulaDurability.Value = 0; guest.GreaseCharges.Value = 0;
                var autoSpatula = Item(PickupItemType.Spatula, Vector3.forward * .5f);
                int changes = 0;
                void ChangedWeapon(SurvivorWeapon previous, SurvivorWeapon value) => changes++;
                guest.EquippedSurvivorWeapon.OnValueChanged += ChangedWeapon;
                try { Scan(); }
                finally { guest.EquippedSurvivorWeapon.OnValueChanged -= ChangedWeapon; }
                Assert.IsFalse(autoSpatula.IsAvailable.Value); Assert.IsTrue(guest.HoldingSpatula);
                Assert.AreEqual(0, changes, "automatic pickup must never temporarily switch the weapon");

                // A bat a traitor cannot take must not starve a valid pickup behind it in the nearest-item scan.
                guest.IsTraitor.Value = true;
                guest.MedkitCount.Value = 0; guest.BatDurability.Value = guest.SpatulaDurability.Value = 0;
                var refusedBat = Item(PickupItemType.BaseballBat, Vector3.forward * .3f);
                var usefulMedkit = Item(PickupItemType.Medkit, Vector3.right * .8f);
                Scan();
                Assert.IsTrue(refusedBat.IsAvailable.Value);
                Assert.IsFalse(usefulMedkit.IsAvailable.Value); Assert.AreEqual(1, guest.MedkitCount.Value);
                guest.IsTraitor.Value = false;
                refusedBat.gameObject.SetActive(false);

                // Gadget prompts and the server grant must reject the same blocked or upstairs pickup.
                int timeIndex = match.Gadgets.Count;
                match.Gadgets.Add(new GadgetSlot { gadget = Gadget.TimeGun, available = true, position = origin + Vector3.forward * .7f });
                wall.transform.position = origin + new Vector3(0, .6f, .35f); wall.SetActive(true); Physics.SyncTransforms();
                Assert.IsFalse(match.CanGrabGadget(guest, timeIndex));
                match.GrabGadgetServer(guest, timeIndex);
                Assert.IsTrue(match.Gadgets[timeIndex].available, "manual pickup must respect the same wall as automatic pickup");
                wall.SetActive(false); Physics.SyncTransforms();
                Assert.IsTrue(match.CanGrabGadget(guest, timeIndex));
                var timeSlot = match.Gadgets[timeIndex]; timeSlot.position += Vector3.up * 3f; match.Gadgets[timeIndex] = timeSlot;
                Assert.IsFalse(match.CanGrabGadget(guest, timeIndex), "a cache on the floor above is unreachable");
                timeSlot.position = origin + Vector3.forward * .7f; match.Gadgets[timeIndex] = timeSlot;

                // Opening a menu (or losing focus) must suppress collection until fresh gameplay input resumes.
                var interruptedMedkit = Item(PickupItemType.Medkit, Vector3.forward * .4f);
                guest.StopLocalInputForMenu(); Scan();
                Assert.IsTrue(interruptedMedkit.IsAvailable.Value);
                typeof(NetworkPlayerCharacter).GetField("_serverJumpCancelled", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(guest, false);
                Scan(); Assert.IsFalse(interruptedMedkit.IsAvailable.Value);

                // Door entry defaults must stay manual until an owner's preferences arrive, including after reuse.
                typeof(NetworkPlayerCharacter).GetMethod("ShutdownGameplayAssists", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(guest, null);
                Assert.IsFalse(guest.AutoDoorEntryEnabled);
                guest.SetGameplayAssistsRpc(true, true, true); Assert.IsTrue(guest.AutoDoorEntryEnabled);
                guest.SetGameplayAssistsRpc(true, true, false); Assert.IsFalse(guest.AutoDoorEntryEnabled);

                foreach (var obj in created) obj.SetActive(false);
                timeSlot.available = false; match.Gadgets[timeIndex] = timeSlot;
                guest.MedkitCount.Value = 0;
                var firstSupply = Item(PickupItemType.Medkit, Vector3.forward * .4f);
                var secondSupply = Item(PickupItemType.Medkit, Vector3.right * .8f);
                Scan(); Scan(false);
                Assert.AreEqual(1, guest.MedkitCount.Value, "two scans in the same instant must not scoop up both items");
                Assert.IsFalse(firstSupply.IsAvailable.Value); Assert.IsTrue(secondSupply.IsAvailable.Value);
                float pickupDue = (float)next.GetValue(guest);
                yield return Until(() => Time.time >= pickupDue, "Pickup interval did not elapse", 5);
                Scan(false); Assert.AreEqual(2, guest.MedkitCount.Value);
            }
            finally
            {
                PlayerMenuUI.Instance?.Close(false);
                foreach (var obj in created)
                {
                    if (!obj) continue;
                    var net = obj.GetComponent<NetworkObject>(); if (net != null && net.IsSpawned) net.Despawn(false);
                    Object.DestroyImmediate(obj);
                }
                if (guest) guest.enabled = wasEnabled;
                foreach (var entry in saved)
                    if (entry.Value.HasValue) PlayerPrefs.SetInt(entry.Key, entry.Value.Value); else PlayerPrefs.DeleteKey(entry.Key);
                PlayerPrefs.Save(); GameplayAssistPreferences.Reload();
            }
        }
    }
}
#endif
