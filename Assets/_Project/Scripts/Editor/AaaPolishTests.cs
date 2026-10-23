#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.TestTools;

namespace ProjectHollywood.Editor.Tests
{
    // The 2026-10-22 "feel more AAA" pass in a hosted Detroit match: heads that turn toward what a character is paying
    // attention to (and back), and signs whose lettering no longer shows through walls.
    public sealed partial class ControllerMenuPlayTests
    {
        static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

        static Transform BoneNamed(GameObject root, string name) =>
            root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name.ToLowerInvariant() == name);

        // Reads which way a guest's head faces (across the eyes, up the neck) at the very end of the frame's LateUpdates,
        // after every presenter, as the frame is drawn (a test coroutine runs at another point in the frame).
        [DefaultExecutionOrder(10000)]
        sealed class LatePoseProbe : MonoBehaviour
        {
            public Transform eyeL, eyeR, neck, head; public Vector3 facing;
            private void LateUpdate()
            {
                if (!eyeL || !eyeR || !neck || !head) return;
                facing = Vector3.Cross(eyeR.position - eyeL.position, head.position - neck.position).normalized;
            }
        }

        [UnityTest, Timeout(900000)]
        public IEnumerator HeadsTurnTowardDiddyAndLetGoWhenHeVanishes()
        {
            yield return StartExpandedMatch(7920);
            var match = MatchStateNetwork.Instance;
            var diddy = NetworkPlayerCharacter.LocalPlayer; var guest = BotSurvivor();
            diddy.GetComponent<HunterBotController>().enabled = false;
            guest.GetComponent<SurvivorTactics>().enabled = false;
            var looks = Object.FindFirstObjectByType<HeadLookPresenter>();
            Assert.IsNotNull(looks, "the head-look presenter is up");
            Vector3 court = FloorAt(new Vector3(103, 0, -14));

            // Somewhere open: a spot for the guest with a clear sight line to a spot ten-odd metres off on their right
            // (inside the 14 m a guest keeps an eye on him, outside the 7 m fear radius where seeing him makes a guest flinch
            // into a fear clip, which keeps its own head while it plays).
            Vector3 stand = court, watch = default; bool open = false;
            foreach (var spot in new[] { court, new Vector3(0f, 0f, -10f), new Vector3(-4f, 0f, -2f), new Vector3(40f, 0f, 0f), new Vector3(0f, 0f, 80f) })
            {
                Vector3 at = FloorAt(spot);
                guest.TeleportServer(at, 0f); yield return GameFrames(2);
                foreach (float distance in new[] { 10f, 9f, 11f, 12f })
                {
                    foreach (float angle in new[] { 59f, 50f, 65f, 45f })
                    {
                        Vector3 there = FloorAt(at + Quaternion.Euler(0f, angle, 0f) * Vector3.forward * distance);
                        if (Mathf.Abs(there.y - at.y) > .4f) continue;
                        if (!GameplayPhysics.HasLineOfSight(at + Vector3.up * 1.6f, there + Vector3.up * 1.6f, guest.transform, null)) continue;
                        stand = at; watch = there; open = true; break;
                    }
                    if (open) break;
                }
                if (open) break;
            }
            Assert.IsTrue(open, "found an open spot to stage the look");
            Debug.Log($"[HeadLook] staged at {stand}, Diddy at {watch}");

            // Diddy far away: the guest's head is the animation's own.
            diddy.TeleportServer(stand + Vector3.back * 40f, 0f);
            guest.TeleportServer(stand, 0f);
            yield return GameSeconds(1.2f);
            var head = BoneNamed(guest.survivorVisualRoot, "head");
            Assert.IsNotNull(head, "the guest rig has a head bone");
            looks.TryGetLook(guest, out float idleWeight, out _, out _);
            Assert.Less(idleWeight, .05f, "nobody to look at");
            var probe = new GameObject("Late pose probe").AddComponent<LatePoseProbe>();
            var visual = guest.survivorVisualRoot;
            probe.eyeL = BoneNamed(visual, "cc_base_l_eye"); probe.eyeR = BoneNamed(visual, "cc_base_r_eye");
            probe.neck = BoneNamed(visual, "neck_01"); probe.head = head;
            Assert.IsTrue(probe.eyeL && probe.eyeR && probe.neck, "the guest rig has eyes and a neck to read the head's facing from");
            for (int i = 0; i < 4; i++)
            {
                yield return GameFrames(5);
                Vector3 f = probe.facing; f.y = 0f;
                Debug.Log($"[HeadLook] idle facing {Vector3.SignedAngle(guest.transform.forward, f, Vector3.up):F0} deg from the body, pitch {Mathf.Asin(Mathf.Clamp(probe.facing.y, -1f, 1f)) * Mathf.Rad2Deg:F0}, eyes {Vector3.Distance(probe.eyeL.position, probe.eyeR.position):F3} m apart, eyeL parent {probe.eyeL.parent.name}");
            }

            // Diddy steps up on the guest's right: the head comes round to face him, whatever the idle was doing.
            diddy.TeleportServer(watch, 0f);
            yield return GameFrames(3);
            float until = Time.time + 6f;
            while (guest.BodyActionBusy && Time.time < until) yield return null;
            yield return GameSeconds(.8f);
            Assert.IsTrue(looks.TryGetLook(guest, out float weight, out float yaw, out var target), "the guest has a look");
            Debug.Log($"[HeadLook] weight {weight:F2} yaw {yaw:F1} target {(target ? target.PlayerNameNet.Value.ToString() : "none")} " +
                $"body action {guest.BodyAction.Value.kind} busy {guest.BodyActionBusy} action busy {guest.ActionBusy} hidden {guest.IsHidden.Value} " +
                $"distance {Vector3.Distance(guest.transform.position, diddy.transform.position):F1}");
            Assert.AreEqual(diddy, target, "the guest is watching Diddy");
            Assert.Greater(weight, .9f, "fully turned");
            Assert.Greater(yaw, 30f, "turned to the right, toward him");
            // Every frame: the head ends up facing him, or (when the clip has it turned well away, as the cower does) at
            // least 30 degrees closer than the clip had it, never wrenched more than the cap, and that's what gets drawn.
            for (int i = 0; i < 20; i++)
            {
                yield return GameFrames(1);
                var (before, after) = looks.Facing(guest);
                Vector3 toDiddy = diddy.transform.position - guest.transform.position; toDiddy.y = 0f;
                before.y = 0f; after.y = 0f;
                var (before3, after3) = looks.Facing(guest);
                float was = Vector3.Angle(before, toDiddy), now = Vector3.Angle(after, toDiddy), drawn = Vector3.Angle(Flat(probe.facing), toDiddy);
                if (i % 5 == 0) Debug.Log($"[HeadLook] frame {i}: clip had the head {was:F0} deg off him, the turn left it {now:F0} off, drawn {drawn:F0} off, turned {Vector3.Angle(before3, after3):F0}");
                Assert.IsTrue(now < 15f || now < was - 30f, $"the head comes round to him (clip {was:F0} off, after {now:F0} off)");
                Assert.LessOrEqual(Vector3.Angle(before3, after3), 82f, "never wrenched past the cap");
                Assert.Less(Mathf.Abs(drawn - now), 3f, "nothing later undoes the turn");
            }
            Object.Destroy(probe.gameObject);

            // Invisible, he isn't watched any more.
            // (With no shades and an empty meter the server would switch it straight back off.)
            diddy.HasShades.Value = true; diddy.CloakRemaining.Value = DiddyPowerRules.CloakMaxSeconds;
            diddy.IsCloaked.Value = true;
            yield return GameSeconds(1.2f);
            looks.TryGetLook(guest, out weight, out _, out _);
            Assert.Less(weight, .05f, "an invisible Diddy isn't stared at");
            diddy.IsCloaked.Value = false;

            // The signing tables' lettering uses the depth-tested, one-sided sign material.
            var sign = Object.FindObjectsByType<TextMesh>(FindObjectsSortMode.None).FirstOrDefault(t => t.text == "360 DEAL");
            if (sign != null)
                Assert.AreEqual("ProjectHollywood/World sign text", sign.GetComponent<MeshRenderer>().sharedMaterial.shader.name, "signs no longer draw through walls");
        }
    }
}
#endif
