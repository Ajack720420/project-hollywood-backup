#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.TestTools;

namespace ProjectHollywood.Editor.Tests
{
    // Sneaking past Diddy (StealthRules) in a hosted Detroit match: crouching under a desk puts a guest in cover (and
    // standing up or stepping out takes them out of it), and a decoy burner lands where it's thrown and rings.
    public sealed partial class ControllerMenuPlayTests
    {
        [UnityTest, Timeout(900000)]
        public IEnumerator GuestsTakeCoverAndThrowDecoys()
        {
            yield return StartExpandedMatch(7914);
            var match = MatchStateNetwork.Instance;
            var guest = BotSurvivor();
            guest.GetComponent<SurvivorTactics>().enabled = false;
            NetworkPlayerCharacter.LocalPlayer.GetComponent<HunterBotController>().enabled = false;
            Vector3 court = FloorAt(new Vector3(103, 0, -14));
            NetworkPlayerCharacter.LocalPlayer.TeleportServer(court + Vector3.back * 30f, 0f);
            guest.TeleportServer(court, 0f); yield return GameFrames(3);

            // Out in the open, crouching isn't cover.
            guest.SetCrouchServer(true); yield return GameSeconds(.5f);
            Assert.IsFalse(guest.InCover.Value, "crouched in the open");

            // Under a desk it is (and there's no room to stand up under there); stepping out from under it, it isn't.
            var desk = GameObject.CreatePrimitive(PrimitiveType.Cube);
            desk.transform.position = court + Vector3.up * 1f; desk.transform.localScale = new Vector3(1.4f, .06f, .8f);
            yield return GameSeconds(.5f);
            Assert.IsTrue(guest.InCover.Value, "crouched under a desk");
            guest.TeleportServer(court + Vector3.right * 4f, 0f); yield return GameSeconds(.5f);
            Assert.IsFalse(guest.InCover.Value, "stepped out from under the desk");
            guest.SetCrouchServer(false);
            Object.Destroy(desk);

            // A decoy burner: it flies, lands and rings, and it costs a charge.
            var rings = new List<Vector3>();
            void Heard(Vector3 at, float range) => rings.Add(at);
            MatchStateNetwork.RingHeard += Heard;
            try
            {
                int before = guest.Decoys.Value;
                Assert.AreEqual(StealthRules.DecoysPerMatch, before);
                Vector3 aim = court + Vector3.forward * 12f;
                Assert.IsTrue(guest.ThrowDecoyServer(aim), "throw");
                Assert.AreEqual(before - 1, guest.Decoys.Value);
                Assert.IsFalse(guest.ThrowDecoyServer(aim), "on cooldown");
                yield return GameSeconds(StealthRules.DecoyRingInterval + 1.5f);
                // Other guests' burners ring too: count only the rings where it was thrown.
                int there = rings.FindAll(r => Vector3.Distance(new Vector3(r.x, 0f, r.z), new Vector3(aim.x, 0f, aim.z)) < 4f).Count;
                Debug.Log($"[Stealth] {rings.Count} rings heard, {there} of them at the decoy");
                Assert.GreaterOrEqual(there, 2, "the decoy rings where it was thrown, more than once");
            }
            finally { MatchStateNetwork.RingHeard -= Heard; }
        }
    }
}
#endif
