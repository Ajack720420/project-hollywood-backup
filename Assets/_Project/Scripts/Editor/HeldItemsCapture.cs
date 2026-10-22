#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ProjectHollywood.Editor.Tests
{
    // Review sheet for what a guest holds: each loadout standing and running, front and side, written to
    // $HELD_CAPTURE_DIR (default Recordings/HeldItems_2026-10-22/<label>). Explicit: it writes images, it doesn't assert looks.
    public sealed partial class ControllerMenuPlayTests
    {
        [UnityTest, Explicit, Timeout(600000)]
        public IEnumerator HeldItemsCapture()
        {
            SceneManager.sceneLoaded += PrepareSceneIdsForEditor; SessionController.Instance.preferredRole = PlayerRole.Hunter;
            var host = SessionController.Instance.StartLocalHostAsync("127.0.0.1", 7895, "NetworkTest");
            yield return Until(() => host.IsCompleted, "Host startup timed out"); Assert.IsTrue(host.Result.success, host.Result.errorMessage);
            yield return Until(() => NetworkPlayerCharacter.LocalPlayer && MatchStateNetwork.Instance && MatchStateNetwork.Instance.IsSpawned, "Lobby did not load");
            var hunter = NetworkPlayerCharacter.LocalPlayer; var match = MatchStateNetwork.Instance; hunter.SetLobbyReadyRpc(true);
            var guest = match.SpawnBotSurvivorServer(); guest.GetComponent<SurvivorTactics>().enabled = false;
            match.RequestAdvanceRoundOrEndServerRpc(); yield return null; match.RequestAdvanceRoundOrEndServerRpc(); yield return null;
            yield return Until(() => match.Phase.Value == MatchPhase.Playing, "Match did not start");
            hunter.IsBot.Value = true; hunter.GetComponent<HunterBotController>().enabled = false;
            Vector3 spot = FindOpenSpot(hunter.transform.position, out _);
            hunter.TeleportServer(spot + new Vector3(30f, .05f, 30f), 0f);

            string dir = System.Environment.GetEnvironmentVariable("HELD_CAPTURE_DIR");
            if (string.IsNullOrEmpty(dir)) dir = "Recordings/HeldItems_2026-10-22/capture";
            Directory.CreateDirectory(dir);
            var camGo = new GameObject("Held items camera"); var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 34f; cam.nearClipPlane = .05f; cam.enabled = false;
            var rt = new RenderTexture(360, 480, 24) { antiAliasing = 4 }; cam.targetTexture = rt;

            void Reset()
            {
                guest.BatDurability.Value = 0; guest.SpatulaDurability.Value = 0; guest.FreezeCharges.Value = 0; guest.TimeCharges.Value = 0;
                guest.HeldGadget.Value = Gadget.None; guest.GadgetCharges.Value = 0; guest.GreaseCharges.Value = 0; guest.CarriedReceipt.Value = -1;
                guest.EquippedSurvivorWeapon.Value = SurvivorWeapon.Bat; guest.Health.Value = 100;
            }
            var loadouts = new (string label, System.Action set)[]
            {
                ("bat", () => guest.BatDurability.Value = 2),
                ("freeze ray", () => { guest.FreezeCharges.Value = 1; guest.EquippedSurvivorWeapon.Value = SurvivorWeapon.FreezeRay; }),
                ("time gun", () => { guest.TimeCharges.Value = 1; guest.EquippedSurvivorWeapon.Value = SurvivorWeapon.TimeGun; }),
                ("spatula", () => guest.SpatulaDurability.Value = 3),
                ("air horn", () => { guest.HeldGadget.Value = Gadget.AirHorn; guest.GadgetCharges.Value = 2; }),
                ("camera", () => { guest.HeldGadget.Value = Gadget.PaparazziCamera; guest.GadgetCharges.Value = 2; }),
                ("cooking oil", () => guest.GreaseCharges.Value = 2),
                ("spilling oil", () => guest.GreaseCharges.Value = 2),
                ("receipt", () => { match.ReceiptMode.Value = true; guest.CarriedReceipt.Value = 0; }),
                ("bat + horn + ray", () => { guest.BatDurability.Value = 2; guest.FreezeCharges.Value = 1; guest.HeldGadget.Value = Gadget.AirHorn; guest.GadgetCharges.Value = 2; }),
            };
            // The right hand's own directions in grip_r space (wrist to knuckles, pinky to index, thumb), for tuning the holds.
            {
                var bones = new Dictionary<string, Transform>();
                foreach (var t in guest.survivorVisualRoot.GetComponentsInChildren<Transform>(true)) bones[t.name.ToLowerInvariant()] = t;
                var lines = new List<string>();
                foreach (var side in new[] { "r", "l" })
                {
                    if (!bones.TryGetValue("grip_" + side, out var grip) || !bones.TryGetValue("hand_" + side, out var hand)) { lines.Add("no grip_" + side); continue; }
                    string Dir(string from, string to) => bones.TryGetValue(from, out var f) && bones.TryGetValue(to, out var t)
                        ? grip.InverseTransformDirection((t.position - f.position).normalized).ToString("F2") : "missing";
                    lines.Add($"{side}: grip local pos {grip.localPosition:F3} rot {grip.localEulerAngles:F1} handScale {hand.lossyScale:F3}");
                    lines.Add($"  forearm {Dir("lowerarm_" + side, "hand_" + side)} knuckles {Dir("hand_" + side, "middle_01_" + side)} pinky->index {Dir("pinky_01_" + side, "index_01_" + side)} thumb {Dir("hand_" + side, "thumb_01_" + side)}");
                    lines.Add($"  socket from hand {hand.InverseTransformPoint(grip.position):F3} (hand space), world offset {(grip.position - hand.position):F3}");
                }
                File.WriteAllText(Path.Combine(dir, "bones.txt"), string.Join("\n", lines));
            }
            var sheet = new List<Texture2D>();
            foreach (var (label, set) in loadouts)
            {
                Reset(); set();
                foreach (bool running in new[] { false, true })
                {
                    guest.TeleportServer(spot + Vector3.up * .05f, 0f);
                    guest.SetBotInputServer(running ? Vector2.up : Vector2.zero, 0f, false);
                    if (label == "spilling oil") { float cool = Time.time + .8f; while (Time.time < cool) yield return null; }
                    float settle = Time.time + (running ? (label == "spilling oil" ? .5f : .9f) : .6f);
                    while (Time.time < settle) yield return null;
                    if (label == "spilling oil")
                    {
                        // Caught mid-pour: the jug tips out behind them just after the contact point.
                        Assert.IsTrue(guest.PerformCookingOilServer(), "the spill did not start");
                        float pour = Time.time + UniqueItemRules.OilSpillContact + .08f;
                        while (Time.time < pour) yield return null;
                    }
                    foreach (float side in new[] { 30f, 95f })
                    {
                        Vector3 focus = guest.transform.position + Vector3.up * 1.05f;
                        camGo.transform.position = focus + Quaternion.Euler(0f, side, 0f) * guest.transform.forward * 2.6f + Vector3.up * .25f;
                        camGo.transform.LookAt(focus);
                        yield return null;
                        cam.Render();
                        RenderTexture.active = rt;
                        var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
                        tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); tex.Apply();
                        RenderTexture.active = null;
                        sheet.Add(tex);
                    }
                    guest.SetBotInputServer(Vector2.zero, 0f, false);
                }
            }
            // One row per loadout: standing front, standing side, running front, running side.
            int cols = 4, rows = loadouts.Length;
            var page = new Texture2D(rt.width * cols, rt.height * rows, TextureFormat.RGB24, false);
            for (int i = 0; i < sheet.Count; i++)
                page.SetPixels((i % cols) * rt.width, (rows - 1 - i / cols) * rt.height, rt.width, rt.height, sheet[i].GetPixels());
            page.Apply();
            File.WriteAllBytes(Path.Combine(dir, "held_items.png"), page.EncodeToPNG());
            File.WriteAllText(Path.Combine(dir, "held_items.txt"), string.Join("\n", System.Array.ConvertAll(loadouts, l => l.label)));
            Object.Destroy(camGo); Object.Destroy(rt);
        }
    }
}
#endif
