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
    // The 2026-10-21 game-flow pass: guests start empty-handed, Diddy downs a guest in two hits, and the match plays out
    // across the map's landmarks instead of on one street.
    public class GameFlowRulesTests
    {
        [Test]
        public void GuestsFindTheFreezeRayAndTimeGunInsteadOfStartingWithThem()
        {
            Assert.AreEqual(0, YNArsenalRules.StartingFreezeCharges);
            Assert.AreEqual(0, YNArsenalRules.StartingTimeCharges);
            foreach (var g in new[] { Gadget.FreezeRay, Gadget.TimeGun })
            {
                Assert.IsTrue(GadgetRules.IsArsenal(g));
                Assert.AreEqual(1, GadgetRules.Charges(g), "one shot per find");
                Assert.AreNotEqual("NOTHING", GadgetRules.Name(g));
            }
            Assert.IsFalse(GadgetRules.IsArsenal(Gadget.AirHorn));
            for (int slot = 0; slot < 9; slot++) Assert.IsFalse(GadgetRules.IsArsenal(GadgetRules.ForSlot(slot)), "map gadgets never roll an arsenal cache");
            Assert.Greater(GadgetRules.ArsenalRespawnSeconds, GadgetRules.RespawnSeconds, "they're rarer than the gadgets");
        }

        [Test]
        public void TheMapsLandmarksAreWherePhonesAndReceiptsGo()
        {
            Assert.GreaterOrEqual(MapLandmarks.Phones.Count(p => !MapLandmarks.OnTheStreet(p.position)), 5, "phones in the mansion, stores and pool");
            Assert.GreaterOrEqual(MapLandmarks.Stashes.Length, 20);
            Assert.IsTrue(MapLandmarks.Stashes.All(s => !MapLandmarks.InStreetBlock(s.position)), "stashes are off the street block");
            Assert.AreEqual("THE MANSION ARCADE", MapLandmarks.PhoneLabel(new Vector3(-19f, .3f, 108f)));
            Assert.AreEqual("THE BLOCK", MapLandmarks.PhoneLabel(new Vector3(-13f, 0f, 7f)));
            Assert.Greater(ReceiptRules.LastCallSeconds, 5f);
            Assert.Less(ReceiptRules.LastCallSeconds, ReceiptRules.RaidEscapeWindowSeconds / 3f);
        }
    }

    public sealed partial class ControllerMenuPlayTests
    {
        // A real Detroit match: nobody spawns with ray guns, the arsenal caches are out, the two live phones are in different
        // parts of the map (at most one on the street), most receipts are off the street, and a leak burns its phone and
        // moves the line somewhere else.
        [UnityTest, Timeout(600000)]
        public IEnumerator TheMatchUsesTheWholeMap()
        {
            SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
            var start = SessionController.Instance.StartSoloAsync("DetroitNeighborhood", SoloRole.Survivor, SoloDifficulty.Normal, 4, 18904);
            yield return Until(() => start.IsCompleted, "Solo host did not start");
            Assert.IsTrue(start.Result.success, start.Result.errorMessage);
            yield return Until(() => MatchStateNetwork.Instance && MatchStateNetwork.Instance.IsSpawned, "Detroit did not load", 150);
            var match = MatchStateNetwork.Instance;
            yield return Until(() => match.Phase.Value == MatchPhase.Playing, "Solo match did not start on its own", 150);
            Assert.IsTrue(match.ReceiptMode.Value);
            var all = Object.FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None).Where(c => c.IsSpawned).ToList();
            var diddy = all.Single(c => c.Role.Value == PlayerRole.Hunter);
            diddy.GetComponent<HunterBotController>().enabled = false;
            var guests = all.Where(c => c.Role.Value == PlayerRole.Survivor).ToList();
            foreach (var g in guests) { var t = g.GetComponent<SurvivorTactics>(); if (t) t.enabled = false; }

            foreach (var g in guests) { Assert.AreEqual(0, g.FreezeCharges.Value); Assert.AreEqual(0, g.TimeCharges.Value); }
            Assert.AreEqual(1, Enumerable.Range(0, match.Gadgets.Count).Count(i => match.Gadgets[i].gadget == Gadget.FreezeRay));
            Assert.AreEqual(1, Enumerable.Range(0, match.Gadgets.Count).Count(i => match.Gadgets[i].gadget == Gadget.TimeGun));

            Vector3 a = match.TipLine(0), b = match.TipLine(1);
            Debug.Log($"[GameFlow] phones {match.TipLineLabel(0)} {a} / {match.TipLineLabel(1)} {b}");
            Assert.IsFalse(MapLandmarks.OnTheStreet(a) && MapLandmarks.OnTheStreet(b), "at most one live phone on the street");
            Assert.Greater(Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z)), 49f, "the phones are in different parts of the map");
            var released = Enumerable.Range(0, match.Receipts.Count).Where(i => match.Receipts[i].state == ReceiptState.Available).Select(i => match.Receipts[i].position).ToList();
            Debug.Log($"[GameFlow] receipts out: {string.Join(" ", released)}");
            // Every landmark stash is on the bots' navigation, so the receipt pool includes them (it once silently didn't).
            var spots = (System.Collections.Generic.List<Vector3>)typeof(MatchStateNetwork)
                .GetField("_receiptSpots", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(match);
            int stashes = spots.Count(p => MapLandmarks.Stashes.Any(s => Vector3.Distance(s.position, p) < 2.5f));
            Assert.GreaterOrEqual(stashes, MapLandmarks.Stashes.Length - 3, $"landmark stashes in the receipt pool: {stashes} of {MapLandmarks.Stashes.Length}");

            // Grab the freeze ray: one charge, the gun goes in hand.
            var guest = guests.First(g => g.IsBot.Value);
            int freezeSlot = Enumerable.Range(0, match.Gadgets.Count).First(i => match.Gadgets[i].gadget == Gadget.FreezeRay);
            guest.TeleportServer(match.Gadgets[freezeSlot].position, 0); yield return null; yield return null;
            // Standing on it, automatic pickup may already have pocketed it (without putting it in hand); otherwise grab it by hand.
            bool byHand = match.Gadgets[freezeSlot].available;
            if (byHand)
            {
                Assert.IsTrue(match.CanGrabGadget(guest, freezeSlot), $"grab the freeze ray: at {match.Gadgets[freezeSlot].position:F2}, " +
                    $"guest {guest.transform.position:F2}, charges {guest.FreezeCharges.Value}, hidden {guest.IsHidden.Value}, alive {guest.IsAlive.Value}");
                match.GrabGadgetServer(guest, freezeSlot);
            }
            Assert.AreEqual(1, guest.FreezeCharges.Value);
            if (byHand) Assert.AreEqual(SurvivorWeapon.FreezeRay, guest.EquippedSurvivorWeapon.Value);
            Assert.IsFalse(match.Gadgets[freezeSlot].available);

            // Leak at line 0: the line burns and opens elsewhere.
            int receipt = Enumerable.Range(0, match.Receipts.Count).First(i => match.Receipts[i].state == ReceiptState.Available);
            guest.TeleportServer(match.Receipts[receipt].position, 0); yield return null; yield return null;
            match.InteractReceiptServer(guest, receipt);
            Assert.GreaterOrEqual(guest.CarriedReceipt.Value, 0);
            Vector3 burned = match.TipLine(0);
            guest.TeleportServer(match.TipLineFront(0), match.TipYaw(0) + 180f); yield return null; yield return null;
            Assert.IsTrue(match.CanUseTipLine(guest, 0), "a caller stands in front of the booth");
            match.BeginUploadServer(guest, 0);
            yield return Until(() => match.ReceiptsLeaked.Value == 1, "the leak never went through", 12);
            yield return null;
            Vector3 moved = match.TipLine(0);
            Debug.Log($"[GameFlow] line 0 moved {burned} -> {match.TipLineLabel(0)} {moved}");
            Assert.Greater(Vector3.Distance(burned, moved), 5f, "the burned phone moved");
            Assert.Greater(Vector2.Distance(new Vector2(moved.x, moved.z), new Vector2(match.TipLine(1).x, match.TipLine(1).z)), 39f);
        }
    }
}
#endif
