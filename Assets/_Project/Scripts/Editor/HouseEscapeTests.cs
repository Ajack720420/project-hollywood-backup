#if UNITY_EDITOR
using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Interaction;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using ProjectHollywood.UI;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ProjectHollywood.Editor.Tests
{
    // 2026-10-25: breaking a chase through a house (HouseEscapeRules) and arms full of kit slowing a guest down, in a real
    // Detroit solo match. Writes Recordings/HouseWindows_2026-10-25/escape.txt and review shots there.
    public sealed partial class ControllerMenuPlayTests
    {
        static string EscapeFolder => Path.GetFullPath(Path.Combine(Application.dataPath, "../Recordings/HouseWindows_2026-10-25"));

        [UnityTest, Timeout(900000)]
        public IEnumerator HouseEscapesDiveBraceAndArmsFull()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("Needs a graphics device.");
            System.Environment.SetEnvironmentVariable("AAA_REVIEW_FOLDER", "HouseWindows_2026-10-25");
            bool hud = GameplayHudUI.IsGameplayHudVisible;
            GameplayHudUI.SetGameplayHudVisible(true);
            var log = new System.Text.StringBuilder();
            try
            {
                SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
                var start = SessionController.Instance.StartSoloAsync("DetroitNeighborhood", SoloRole.Survivor, SoloDifficulty.Normal, 3, 18805);
                yield return Until(() => start.IsCompleted, "Solo host did not start");
                Assert.IsTrue(start.Result.success, start.Result.errorMessage);
                yield return UntilNeighborhoodLoaded();
                var match = MatchStateNetwork.Instance;
                yield return Until(() => match.Phase.Value == MatchPhase.Playing, "Solo match did not start", 150);
                var guest = NetworkPlayerCharacter.LocalPlayer;
                var diddy = Object.FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None).First(c => c.Role.Value == PlayerRole.Hunter);
                diddy.GetComponent<HunterBotController>().enabled = false;
                diddy.TeleportServer(FloorAt(new Vector3(60f, 0f, 60f)), 0f);
                foreach (var bot in Object.FindObjectsByType<SurvivorTactics>(FindObjectsSortMode.None)) bot.enabled = false;

                // ---- The plan.
                log.AppendLine(EscapeWindowPlanner.LastReport);
                foreach (var why in EscapeWindowPlanner.Rejected) log.AppendLine("   " + why);
                for (int i = 0; i < match.EscapeWindows.Count; i++)
                {
                    var s = match.EscapeWindows[i];
                    log.AppendLine($"window {i}: {HouseLayout.All[s.house].name} face {s.face:F2} out {s.outward:F0} width {s.width:F2} sill {s.sill - s.inside.y:F2} walk round {s.walkAround:F1} m");
                }
                Directory.CreateDirectory(EscapeFolder);
                File.WriteAllText(Path.Combine(EscapeFolder, "escape.txt"), log.ToString());
                Assert.GreaterOrEqual(match.EscapeWindows.Count, 3, "most of the block's houses get a back window");
                yield return GameFrames(3);
                Assert.AreEqual(match.EscapeWindows.Count, EscapeWindowPresenter.OpenedCount, "every one is drawn open");
                Assert.IsNotNull(EscapeWindowPresenter.WindowUnit(0), "and found its window unit");

                // ---- Dive out, and back in.
                var slot = match.EscapeWindows[0];
                float outYaw = Quaternion.LookRotation(slot.outward).eulerAngles.y;
                guest.TeleportServer(slot.inside + Vector3.up * .05f, outYaw); yield return GameFrames(4);
                Aim(guest, outYaw, 8f); yield return GameSeconds(.8f);
                Assert.IsTrue(match.CanDiveWindow(guest, 0, out bool fromInside) && fromInside, "a guest inside, at the window, can dive out");
                StringAssert.Contains("Dive out the window", guest.CurrentInteractionPrompt, "and the prompt says so");
                yield return Shot("window_from_inside");
                Assert.IsTrue(match.DiveWindowServer(guest, 0), "the dive starts");
                yield return GameSeconds(HouseEscapeRules.DiveSeconds + .4f);
                float landed = Vector3.Distance(guest.transform.position, slot.outside);
                log.AppendLine($"dive out: landed {landed:F2} m from the landing spot, {Vector3.Dot(guest.transform.position - slot.face, slot.outward):F2} m outside the wall");
                Assert.Less(landed, .9f, "lands outside");
                Assert.Greater(Vector3.Dot(guest.transform.position - slot.face, slot.outward), .5f, "on the far side of the wall");
                Aim(guest, outYaw + 180f, 6f); yield return GameSeconds(.8f);
                yield return Shot("window_from_outside");
                Assert.IsTrue(match.DiveWindowServer(guest, 0), "climb back in");
                yield return GameSeconds(HouseEscapeRules.DiveSeconds + .4f);
                Assert.Less(Vector3.Distance(guest.transform.position, slot.inside), .9f, "back inside");

                // ---- Diddy can't.
                diddy.TeleportServer(slot.inside + Vector3.up * .05f, outYaw); yield return GameFrames(4);
                Assert.IsFalse(match.CanDiveWindow(diddy, 0, out _), "Diddy can't fit");
                Assert.IsFalse(match.DiveWindowServer(diddy, 0));
                diddy.TeleportServer(FloorAt(new Vector3(60f, 0f, 60f)), 0f);

                // ---- Brace the door behind you; Diddy kicks it in.
                var door = Object.FindObjectsByType<DoorInteractable>(FindObjectsSortMode.None)
                    .Where(d => d.IsSpawned && d.OutsideHouse != null && d.OutsideHouse.index == slot.house).OrderBy(d => d.TraversalCenter.z * Mathf.Sign(-slot.outward.z)).FirstOrDefault();
                Assert.IsNotNull(door, "the house has an outside door");
                Vector3 normal = door.TraversalNormal; normal.y = 0; normal.Normalize();
                Vector3 inward = normal * Mathf.Sign(Vector3.Dot(door.OutsideHouse.walls.center - door.TraversalCenter, normal));
                if (!door.IsOpen.Value) { door.IsOpen.Value = true; yield return GameSeconds(.6f); }
                Vector3 inside = FloorAt(door.TraversalCenter + inward * 1.4f), outside = FloorAt(door.TraversalCenter - inward * 1.6f);
                guest.TeleportServer(inside, Quaternion.LookRotation(-inward).eulerAngles.y); yield return GameFrames(6);
                Assert.IsTrue(door.InsideHouse(guest.transform.position));
                Assert.IsTrue(door.CanBraceFrom(guest), "inside at an open outside door, shutting it braces it");
                door.InteractServer(guest); yield return GameFrames(3);
                Assert.IsFalse(door.IsOpen.Value);
                Assert.IsTrue(door.Braced, "braced");
                yield return GameSeconds(.5f);
                yield return Shot("braced_door_inside", door.TraversalCenter + inward * 2.6f + Vector3.up * .5f, Quaternion.LookRotation(-inward + Vector3.down * .25f));
                diddy.TeleportServer(outside, Quaternion.LookRotation(inward).eulerAngles.y); yield return GameFrames(6);
                StringAssert.Contains("KICK IT IN", door.GetPromptText(diddy));
                Assert.AreEqual("IT'S BRACED FROM INSIDE", door.GetPromptText(MakeOutsiderProbe(guest, outside, door)), "a guest outside can't get in");
                int kicks = 0;
                float until = Time.time + 6f;
                while (!door.IsOpen.Value && Time.time < until) { door.InteractServer(diddy); kicks++; yield return GameSeconds(.3f); }
                log.AppendLine($"brace: kicked open after {kicks} tries ({HouseEscapeRules.KicksToBreak} kicks needed, one every {HouseEscapeRules.KickSeconds} s)");
                Assert.IsTrue(door.IsOpen.Value, "Diddy kicks it in");
                Assert.IsFalse(door.Braced);
                Assert.GreaterOrEqual(kicks, HouseEscapeRules.KicksToBreak, "and it took the kicks");
                guest.TeleportServer(inside, 0f); yield return GameFrames(3);
                Assert.IsFalse(door.CanBraceFrom(guest), "not again straight away");

                // ---- Arms full: two things in hand and a guest runs no faster than Diddy sprints.
                Vector3 street = FloorAt(new Vector3(-1f, 0f, -6f));
                guest.IsBot.Value = true;
                IEnumerator Run(System.Action<float> report)
                {
                    guest.TeleportServer(street, 0f); yield return GameFrames(4);
                    Vector3 from = guest.transform.position; float started = Time.time;
                    while (Time.time < started + 1.2f) { guest.SetBotInputServer(Vector2.up, 0f, false); yield return null; }
                    guest.SetBotInputServer(Vector2.zero, 0f, false);
                    Vector3 moved = guest.transform.position - from; moved.y = 0f;
                    report(moved.magnitude / (Time.time - started));
                }
                guest.SpatulaDurability.Value = 0; guest.BatDurability.Value = 0; guest.HeldGadget.Value = Gadget.None; guest.GadgetCharges.Value = 0;
                guest.FreezeCharges.Value = 0; guest.TimeCharges.Value = 0; guest.GreaseCharges.Value = 0;
                float empty = 0f, full = 0f;
                yield return Run(v => empty = v);
                guest.SpatulaDurability.Value = UniqueItemRules.SpatulaHits; guest.HeldGadget.Value = Gadget.AirHorn; guest.GadgetCharges.Value = 1;
                yield return GameFrames(2);
                Assert.AreEqual(2, guest.ItemsInHand, "a spatula and an air horn");
                yield return Run(v => full = v);
                log.AppendLine($"speed: empty-handed {empty:F2} m/s, spatula + air horn {full:F2} m/s");
                Assert.Less(full, empty * .93f, "two things in hand slow a guest down");
                guest.IsBot.Value = false;
            }
            finally
            {
                Directory.CreateDirectory(EscapeFolder);
                File.WriteAllText(Path.Combine(EscapeFolder, "escape.txt"), log.ToString());
                GameplayHudUI.SetGameplayHudVisible(hud);
                System.Environment.SetEnvironmentVariable("AAA_REVIEW_FOLDER", null);
            }
        }

        // A bot guest chased by the AI Diddy from the street, in a house's front yard: it should go in, brace the door and
        // dive out of the back window. Each attempt starts at a different house; the decision trace goes to chase.txt.
        [UnityTest, Timeout(900000)]
        public IEnumerator BotGuestsBreakAChaseThroughAHouse()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("Needs a graphics device.");
            var log = new System.Text.StringBuilder();
            SurvivorTactics.TraceEscapes = true;
            int dives = 0, braces = 0;
            try
            {
                SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
                var start = SessionController.Instance.StartSoloAsync("DetroitNeighborhood", SoloRole.Survivor, SoloDifficulty.Normal, 3, 18807);
                yield return Until(() => start.IsCompleted, "Solo host did not start");
                Assert.IsTrue(start.Result.success, start.Result.errorMessage);
                yield return UntilNeighborhoodLoaded();
                var match = MatchStateNetwork.Instance;
                yield return Until(() => match.Phase.Value == MatchPhase.Playing, "Solo match did not start", 150);
                var me = NetworkPlayerCharacter.LocalPlayer;
                me.TeleportServer(FloorAt(new Vector3(-40f, 0f, 125f)), 0f);   // out of the way, on the mansion's west lawn
                var diddy = Object.FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None).First(c => c.Role.Value == PlayerRole.Hunter);
                var bots = Object.FindObjectsByType<SurvivorTactics>(FindObjectsSortMode.None)
                    // Guests only: the AI Diddy carries a SurvivorTactics too, and the search order isn't fixed.
                    .Where(t => t.GetComponent<NetworkPlayerCharacter>() != me && t.GetComponent<NetworkPlayerCharacter>().IsBot.Value &&
                                t.GetComponent<NetworkPlayerCharacter>().Role.Value == PlayerRole.Survivor).ToList();
                Assert.IsNotEmpty(bots, "bot guests");
                var runner = bots[0];
                var guest = runner.GetComponent<NetworkPlayerCharacter>();
                for (int b = 1; b < bots.Count; b++)
                {
                    bots[b].enabled = false;
                    bots[b].GetComponent<NetworkPlayerCharacter>().TeleportServer(FloorAt(new Vector3(-42f + b * 2f, 0f, 128f)), 0f);
                }
                for (int attempt = 0; attempt < 3 && attempt < match.EscapeWindows.Count; attempt++)
                {
                    var slot = match.EscapeWindows[attempt * 2 % match.EscapeWindows.Count];
                    var house = HouseLayout.All[slot.house];
                    Vector3 back = new Vector3(0f, 0f, Mathf.Sign(house.walls.center.z));
                    Assert.IsTrue(EscapeWindowPlanner.FrontDoorStep(house, back, out var step), house.name + " has a front door");
                    Vector3 guestAt = FloorAt(step - back * 4f), diddyAt = FloorAt(step - back * 12f);
                    guest.TeleportServer(guestAt, Quaternion.LookRotation(back).eulerAngles.y);
                    diddy.TeleportServer(diddyAt, Quaternion.LookRotation(back).eulerAngles.y);
                    int startDives = runner.WindowDives, startBraces = runner.DoorsBraced;
                    yield return GameFrames(4);
                    float until = Time.time + 18f, noteAt = 0f; string lastTrace = "";
                    log.AppendLine($"--- attempt {attempt}: {house.name}, guest {guestAt:F1}, Diddy {diddyAt:F1}");
                    // Diddy charges straight at the guest (his own brain off, so every attempt is a real chase).
                    diddy.GetComponent<HunterBotController>().enabled = false;
                    var route = diddy.GetComponent<BotPathFollower>(); float repathAt = 0f;
                    while (Time.time < until && guest.IsAlive.Value && !guest.IsDealt)
                    {
                        if (runner.LastEscapeTrace != lastTrace) { lastTrace = runner.LastEscapeTrace; log.AppendLine("   " + lastTrace); }
                        if (Time.time >= noteAt)
                            log.AppendLine($"   . t={Time.time:F1} {guest.PlayerNameNet.Value} threat {runner.Threat} plan {runner.Plan} enabled {runner.enabled} bot {guest.IsBot.Value} traitor {guest.IsTraitor.Value} " +
                                           $"hidden {guest.IsHidden.Value} at {guest.transform.position:F1} Diddy {diddy.transform.position:F1} cloaked {diddy.IsCloaked.Value}");
                        if (Time.time >= noteAt) noteAt = Time.time + 1f;
                        if (runner.WindowDives > startDives && Time.time > until - 14f) break;
                        // His own route follower (it opens doors, and kicks a braced one in), always to where the guest is now.
                        if (Time.time >= repathAt) { repathAt = Time.time + .3f; route.SetDestination(guest.transform.position); }
                        route.Tick(true);
                        int frame = Time.frameCount;
                        while (Time.frameCount == frame) yield return null;   // once per game frame
                    }
                    route.Stop(); diddy.SetBotInputServer(Vector2.zero, 0f, false);
                    int d = runner.WindowDives - startDives, b2 = runner.DoorsBraced - startBraces;
                    dives += d; braces += b2;
                    log.AppendLine($"   result: dives {d}, braces {b2}, guest at {guest.transform.position:F1} plan {runner.Plan}, alive {guest.IsAlive.Value}, dealt {guest.IsDealt}");
                    if (!guest.IsAlive.Value || guest.IsDealt) break;
                    guest.Health.Value = 100;
                }
                Assert.Greater(dives, 0, "a chased bot breaks the chase through a house at least once");
            }
            finally
            {
                SurvivorTactics.TraceEscapes = false;
                Directory.CreateDirectory(EscapeFolder);
                File.WriteAllText(Path.Combine(EscapeFolder, "chase.txt"), log.ToString());
            }
        }

        // The prompt a guest standing outside would see (the prompt only reads the player's role and position).
        private static NetworkPlayerCharacter MakeOutsiderProbe(NetworkPlayerCharacter guest, Vector3 outside, DoorInteractable door)
        {
            guest.transform.position = outside;
            return guest;
        }
    }
}
#endif
