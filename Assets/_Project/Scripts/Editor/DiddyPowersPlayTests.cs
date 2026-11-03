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
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.TestTools;

namespace ProjectHollywood.Editor.Tests
{
    // 2026-11-01: Diddy's powers come from a random starting pair and a power case on the map (DiddyPowerSetRules) instead
    // of eliminations, and his Reveal is an X-ray (XRayRules, XRayVision). A hosted Detroit match. Writes
    // Recordings/XRay_2026-11-01/xray.png (the same view before and during the X-ray, a wall between Diddy and the guest).
    public sealed partial class ControllerMenuPlayTests
    {
        const string XRayReport = "Recordings/XRay_2026-11-01";

        [UnityTest, Timeout(900000)]
        public IEnumerator DiddysPowerCaseAndXRayWork()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("Needs a graphics device.");
            yield return StartExpandedMatch(7961);
            var match = MatchStateNetwork.Instance;
            var hunter = NetworkPlayerCharacter.LocalPlayer; var guest = BotSurvivor();
            static Vector3 Floor(Vector3 p, float radius = 3f) => NavMesh.SamplePosition(p, out var hit, radius, NavMesh.AllAreas) ? hit.position : p;

            // ---- Powers: a random two from the start, the third in a case by a signing table, marked on his screen.
            var start = hunter.DiddyPowers.Value;
            Assert.AreEqual(DiddyPowerSetRules.StartingCount, DiddyPowerSetRules.Each.Count(p => DiddyPowerSetRules.Has(start, p)), "two powers to start: " + start);
            var inCase = match.PowerCase.Value;
            Assert.AreNotEqual(DiddyPower.None, inCase, "Detroit has signing tables for the case");
            Assert.AreEqual(DiddyPowerSetRules.FirstMissing(start), inCase, "the case holds the third");
            bool Unlocked(DiddyPower p) => p == DiddyPower.Switch ? hunter.SwitchUnlocked : p == DiddyPower.Spray ? hunter.SprayUnlocked : hunter.RushUnlocked;
            Assert.IsFalse(Unlocked(inCase), "not his until he opens it");
            foreach (var p in DiddyPowerSetRules.Each) if (p != inCase) Assert.IsTrue(Unlocked(p), p + " from the start, no eliminations needed");

            // ---- Random starts keep off the party crowd (2026-11-01: a guest began inside a poolside NPC's body).
            Assert.IsNotNull(match.StartPool, "the match planned random starts");
            int crowd = 0;
            foreach (var npc in Object.FindObjectsByType<AmbientNpc>(FindObjectsInactive.Include))
            {
                crowd++; Vector3 npcAt = npc.transform.position;
                foreach (var s in match.StartPool)
                    if (Mathf.Abs(npcAt.y - s.y) < 2f)
                        Assert.GreaterOrEqual(new Vector2(npcAt.x - s.x, npcAt.z - s.z).magnitude, MatchStateNetwork.StartClearOfCrowd - .01f, $"a start at {s} is on {npc.name}");
            }
            Assert.Greater(crowd, 0, "Detroit has a party crowd to keep clear of");
            yield return GameFrames(3);
            if (Object.FindAnyObjectByType<ShadesPresenter>() != null)
                Assert.IsTrue(PartyEventPresenter.Pings.Any(p => p.forDiddy && p.label == DiddyPowerSetRules.Name(inCase) + " CASE"), "the case is marked on his screen");
            yield return Place(hunter, match.PowerCaseAt.Value, 0f);
            yield return Until(() => match.PowerCase.Value == DiddyPower.None, "he opened the case", 3);
            Assert.AreEqual(DiddyPower.All, hunter.DiddyPowers.Value);
            Assert.IsTrue(hunter.SwitchUnlocked && hunter.SprayUnlocked && hunter.RushUnlocked);

            // ---- A Diddy who drops and reconnects keeps his powers and his X-ray's wait (the recovery snapshot).
            float wait = hunter.XRayCooldown.Value;
            var saved = hunter.CaptureRecoveryState();
            var at = hunter.transform.position;
            hunter.ResetForMatchServer(PlayerRole.Hunter, at, 0f);
            Assert.AreEqual(DiddyPower.None, hunter.DiddyPowers.Value, "a plain reset clears them");
            hunter.RestoreRecoveryStateServer(saved);
            Assert.AreEqual(DiddyPower.All, hunter.DiddyPowers.Value, "restored after a reconnect");
            Assert.AreEqual(wait, hunter.XRayCooldown.Value, 1f, "the X-ray wait carries over, not a fresh one");

            // ---- X-ray: never in the opening seconds.
            Assert.Greater(hunter.XRayCooldown.Value, 0f, "the first look waits");
            Assert.IsFalse(hunter.TryXRayServer(), "recharging");
            hunter.XRayCooldown.Value = 0f;

            // A guest in a house, Diddy outside it: the wall between them.
            var house = HouseLayout.All.Where(h => h.walls.extents.x < 9f).OrderBy(h => h.index).First();
            Vector3 inside = Floor(new Vector3(house.walls.center.x, house.walls.min.y + .3f, house.walls.center.z));
            Vector3 outside = Floor(inside + Vector3.right * (house.walls.extents.x + 5f));
            yield return Place(guest, inside, 0f);
            yield return Place(hunter, outside, Quaternion.LookRotation(inside - outside).eulerAngles.y);
            float apart = Vector3.Distance(hunter.transform.position, guest.transform.position);
            Assert.Less(apart, XRayRules.Range, "in range");
            bool wall = !GameplayPhysics.HasLineOfSight(hunter.transform.position + Vector3.up * 1.4f, guest.transform.position + Vector3.up, hunter.transform, guest.transform);

            var cam = new GameObject("XRayCam").AddComponent<Camera>();
            cam.fieldOfView = 50; var rt = new RenderTexture(640, 360, 24); cam.targetTexture = rt; cam.enabled = false;
            var grabber = cam.gameObject.AddComponent<FrameGrabberForXRay>(); grabber.cam = cam; grabber.rt = rt;
            Vector3 toGuest = (guest.transform.position - hunter.transform.position).normalized;
            cam.transform.position = hunter.transform.position - toGuest * 1.6f + Vector3.up * 2.2f;
            cam.transform.LookAt(guest.transform.position + Vector3.up);
            grabber.requested = true; yield return Until(() => grabber.done, "frame before"); grabber.done = false;
            var before = grabber.result;

            Assert.IsTrue(hunter.TryXRayServer(), "on");
            Assert.AreEqual(XRayRules.Seconds, hunter.XRayRemaining.Value, .01f);
            Assert.AreEqual(XRayRules.Cooldown, hunter.XRayCooldown.Value, .01f);
            Assert.IsFalse(hunter.TryXRayServer(), "no second look while it's on");
            Assert.IsNotNull(Object.FindAnyObjectByType<XRayPulse>(), "the range ring goes out");
            // From above while the ring is on its way out: the ring on the ground, the guest glowing through the roof.
            yield return GameSeconds(.3f);
            var lookAt = (hunter.transform.position + guest.transform.position) * .5f;
            cam.transform.position = lookAt + Vector3.up * 30f - Vector3.forward * 6f; cam.transform.LookAt(lookAt);
            grabber.requested = true; yield return Until(() => grabber.done, "frame from above"); grabber.done = false;
            var above = grabber.result;
            cam.transform.position = hunter.transform.position - toGuest * 1.6f + Vector3.up * 2.2f;
            cam.transform.LookAt(guest.transform.position + Vector3.up);
            yield return GameSeconds(.2f);
            var screen = Object.FindAnyObjectByType<ScreenEffectsDirector>();
            if (screen != null && PlayerPrefs.GetInt(GameFeelRules.ScreenEffectsPreference, 1) != 0)
                Assert.Greater(screen.Current.redness, .2f, "red closes in at the edges of his screen");
            Assert.AreEqual(1, XRayVision.Showing, "the guest in range shows");
            Assert.IsTrue(XRayVision.Shows(guest));
            Assert.IsTrue(PartyEventPresenter.Pings.Any(p => p.forDiddy && p.label == "GUEST"), "and is marked");
            // The HUD with its X-RAY ticket on (Porting/ControllerMenus/Captures/xray_hud.png).
            bool hudShown = GameplayHudUI.IsGameplayHudVisible; GameplayHudUI.SetGameplayHudVisible(true);
            yield return GameFrames(2);
            CaptureMenu("xray_hud", "GameplayHudCanvas");
            GameplayHudUI.SetGameplayHudVisible(hudShown);
            grabber.requested = true; yield return Until(() => grabber.done, "frame during"); grabber.done = false;
            var during = grabber.result;
            static int Hot(Texture2D t) => t.GetPixels().Count(c => c.r > .45f && c.r - c.b > .25f && c.r > c.g * 1.4f);
            int hotBefore = Hot(before), hotDuring = Hot(during);
            Directory.CreateDirectory(XRayReport);
            var sheet = new Texture2D(1920, 360, TextureFormat.RGB24, false);
            sheet.SetPixels(0, 0, 640, 360, before.GetPixels()); sheet.SetPixels(640, 0, 640, 360, during.GetPixels()); sheet.SetPixels(1280, 0, 640, 360, above.GetPixels());
            File.WriteAllBytes(XRayReport + "/xray.png", sheet.EncodeToPNG());
            File.WriteAllText(XRayReport + "/xray.txt", $"house {house.name}, apart {apart:F1} m, wall between {wall}, hot pixels {hotBefore} -> {hotDuring}\n");
            Object.Destroy(cam.gameObject); Object.Destroy(rt);
            Assert.Greater(hotDuring, hotBefore + 150, $"the guest glows on Diddy's screen (wall between: {wall})");

            // Out of range: gone at once.
            yield return Place(guest, Floor(hunter.transform.position + Vector3.right * (XRayRules.Range + 12f), 6f), 0f);
            Assert.Greater(Vector3.Distance(hunter.transform.position, guest.transform.position), XRayRules.Range);
            yield return GameFrames(2);
            Assert.AreEqual(0, XRayVision.Showing, "out of range");
            yield return Until(() => !hunter.XRayOn, "the X-ray ran out", XRayRules.Seconds + 4f);
            Assert.IsFalse(hunter.TryXRayServer(), "eighty seconds to the next look");

            // ---- A hiding guest shows too, marked HIDING.
            var spot = Object.FindObjectsByType<HidingSpotInteractable>().Where(s => s.entryPoint != null && s.enabled).OrderBy(s => s.name).First();
            yield return Place(guest, spot.entryPoint.position, spot.entryPoint.eulerAngles.y);
            spot.InteractServer(guest);
            yield return Until(() => guest.IsHidden.Value, "the guest hid", 4);
            yield return Place(hunter, Floor(spot.entryPoint.position + spot.entryPoint.forward * 6f), 0f);
            hunter.XRayCooldown.Value = 0f;
            Assert.IsTrue(hunter.TryXRayServer());
            yield return GameSeconds(.3f);
            Assert.IsTrue(XRayVision.Shows(guest), "a guest in a hiding spot shows");
            Assert.IsTrue(PartyEventPresenter.Pings.Any(p => p.forDiddy && p.label == "HIDING"));
            yield return Until(() => !hunter.XRayOn, "the X-ray ran out", XRayRules.Seconds + 4f);

            // ---- AI Diddy uses it once he has lost everyone.
            hunter.XRayCooldown.Value = 0f;
            hunter.IsBot.Value = true; hunter.GetComponent<HunterBotController>().enabled = true;
            yield return Until(() => hunter.XRayOn, "AI Diddy turned his X-ray on", 20);
        }

        private sealed class FrameGrabberForXRay : MonoBehaviour
        {
            public Camera cam; public RenderTexture rt; public Texture2D result; public bool requested, done;
            private void LateUpdate()
            {
                if (!requested) return;
                requested = false; cam.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); tex.Apply();
                RenderTexture.active = null; result = tex; done = true;
            }
        }
    }
}
#endif
