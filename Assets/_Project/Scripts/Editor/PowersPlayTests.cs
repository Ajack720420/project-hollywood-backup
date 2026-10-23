#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.TestTools;

namespace ProjectHollywood.Editor.Tests
{
    // The 2026-10-22 playtest fixes in a hosted Detroit match: scarce one-hit bats, Diddy's pink cocaine after halftime,
    // the Blackout Shades and their invisibility toggle, the oil gun's quick shot handing the axe back, and the minimap.
    public sealed partial class ControllerMenuPlayTests
    {
        // The host's own avatar takes owner input, fed every frame (bot input is ignored for a human-owned player).
        static IEnumerator Sprint(NetworkPlayerCharacter player, float seconds)
        {
            float until = Time.time + seconds;
            while (Time.time < until) { player.SetReviewPredictionInput(Vector2.up, player.transform.eulerAngles.y, true, false); yield return null; }
            for (int i = 0; i < 3; i++) { player.SetReviewPredictionInput(Vector2.zero, player.transform.eulerAngles.y, false, false); yield return null; }
        }

        [UnityTest, Timeout(900000)]
        public IEnumerator BatsPinkShadesQuickShotAndMinimap()
        {
            yield return StartExpandedMatch(7915);
            var match = MatchStateNetwork.Instance;
            var diddy = NetworkPlayerCharacter.LocalPlayer; var guest = BotSurvivor();
            diddy.GetComponent<HunterBotController>().enabled = false;
            var helper = match.SpawnBotSurvivorServer(); helper.GetComponent<SurvivorTactics>().enabled = false;
            Vector3 court = FloorAt(new Vector3(103, 0, -14));

            // Bats: a few out, one hit each.
            var bats = Object.FindObjectsByType<WorldItemPickup>(FindObjectsSortMode.None).Where(p => p.IsSpawned && p.itemType == PickupItemType.BaseballBat).ToList();
            int out_ = bats.Count(b => b.IsAvailable.Value);
            Debug.Log($"[Powers] bats out {out_} of {bats.Count} spots");
            Assert.LessOrEqual(out_, WorldItemPickup.BatsPerMatch, "only a few bats a match");
            // A random start can put a guest right on a bat spot (walking over it picks it up): empty their hands first.
            Debug.Log($"[Powers] guest bat before the pickup: {guest.BatDurability.Value}");
            guest.BatDurability.Value = 0;
            Assert.IsTrue(guest.TryCollectItemServer(PickupItemType.BaseballBat));
            Assert.AreEqual(1, guest.BatDurability.Value, "a bat is good for one hit");

            // Pink cocaine: not before halftime; after it, about double speed.
            Assert.IsFalse(match.PastHalfway);
            Assert.IsFalse(diddy.TryPinkServer(), "no pink before halftime");
            diddy.TeleportServer(court, 0f); yield return GameFrames(3);
            Vector3 start = diddy.transform.position;
            yield return Sprint(diddy, .8f);
            float plain = Vector3.Distance(start, diddy.transform.position);
            match.CurrentRound.Value = RoundStage.Round2; match.PhaseTimer.Value = 30f;
            Assert.IsTrue(match.PastHalfway, "the middle of round two is halftime");
            Assert.IsTrue(diddy.TryPinkServer() && diddy.PinkRemaining.Value > 9f);
            Assert.IsFalse(diddy.TryPinkServer(), "once a match");
            diddy.TeleportServer(court, 0f); yield return GameFrames(3);
            start = diddy.transform.position;
            yield return Sprint(diddy, .8f);
            float pink = Vector3.Distance(start, diddy.transform.position);
            Debug.Log($"[Powers] 0.8 s sprint: {plain:F2} m plain, {pink:F2} m on the pink");
            Assert.Greater(pink, plain * 1.6f, "the pink nearly doubles his speed");

            // The Blackout Shades: no cloak until he has them; then a toggle with a draining meter.
            Assert.IsTrue(match.ShadesOut.Value, "a pair of shades is out on the estate");
            diddy.RequestCloakAbilityServerRpc(); yield return GameFrames(2);
            Assert.IsFalse(diddy.IsCloaked.Value, "no invisibility without the shades");
            diddy.TeleportServer(match.ShadesAt.Value, 0f);
            yield return Within(() => diddy.HasShades.Value, 2f);
            Assert.IsTrue(diddy.HasShades.Value && !match.ShadesOut.Value, "walked over the shades");
            diddy.RequestCloakAbilityServerRpc(); yield return GameFrames(2);
            Assert.IsTrue(diddy.IsCloaked.Value, "toggle on");
            float full = diddy.CloakRemaining.Value;
            yield return GameSeconds(1f);
            Assert.Less(diddy.CloakRemaining.Value, full, "the meter drains while invisible");
            diddy.RequestCloakAbilityServerRpc(); yield return GameFrames(2);
            Assert.IsFalse(diddy.IsCloaked.Value, "toggle off");

            // The oil gun's quick shot hands the axe straight back.
            yield return GameSeconds(1f);
            diddy.TeleportServer(court, 0f); yield return GameFrames(3);
            diddy.RequestQuickOilGunAtRpc(court + Vector3.forward * 10f + Vector3.up);
            yield return GameFrames(2);
            Assert.AreEqual(HunterEquipment.OilGun, diddy.ActiveHunterEquipment.Value, "the shot is fired with the gun");
            yield return GameSeconds(CombatTimeline.FireDuration + .3f);
            Assert.AreEqual(HunterEquipment.Axe, diddy.ActiveHunterEquipment.Value, "and the axe is back in his hand");

            // The minimap took its snapshot of the estate.
            var minimap = Object.FindFirstObjectByType<ProjectHollywood.UI.MinimapHud>();
            Assert.IsNotNull(minimap, "the minimap is up");
            yield return GameFrames(10);
            var snapshot = typeof(ProjectHollywood.UI.MinimapHud).GetField("_snapshot", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(minimap) as RenderTexture;
            Assert.IsNotNull(snapshot, "the overhead snapshot was taken");
        }
    }
}
#endif
