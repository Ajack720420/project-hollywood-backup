#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using ProjectHollywood.Audio;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;

namespace ProjectHollywood.Editor.Tests
{
    public sealed class FlashlightTests
    {
        [Test]
        public void BeamFollowsTheViewWithinLimits()
        {
            Assert.Less(FlashlightRules.BeamPitch(0), FlashlightRules.BeamPitch(30), "Looking down tips the beam down");
            Assert.AreEqual(-30f, FlashlightRules.BeamPitch(-200), .001f);
            Assert.AreEqual(50f, FlashlightRules.BeamPitch(200), .001f);
        }

        [Test]
        public void BeamStopsJustPastTheFirstWall()
        {
            Assert.AreEqual(FlashlightRules.MaxRange, FlashlightRules.OccludedRange(float.NaN));
            Assert.AreEqual(FlashlightRules.MinRange, FlashlightRules.OccludedRange(.2f));
            Assert.AreEqual(5f + FlashlightRules.WallSpill, FlashlightRules.OccludedRange(5f), .001f);
            Assert.AreEqual(FlashlightRules.MaxRange, FlashlightRules.OccludedRange(500f));
        }

        [Test]
        public void SwitchingOnStuttersThenSettlesAtFullBrightness()
        {
            Assert.AreEqual(0f, FlashlightRules.PowerUp(-1f));
            Assert.Less(FlashlightRules.PowerUp(.05f), .5f, "A dip during the stutter");
            Assert.AreEqual(1f, FlashlightRules.PowerUp(.2f));
            Assert.AreEqual(1f, FlashlightRules.PowerUp(60f));
        }

        [Test]
        public void ALitBeamIsSeenFurtherAndOnlyInsideItsCone()
        {
            Assert.Greater(FlashlightRules.SightRange(true), FlashlightRules.SightRange(false));
            Vector3 dir = FlashlightRules.BeamDirection(0, 0);
            Assert.IsTrue(FlashlightRules.InBeam(Vector3.zero, dir, new Vector3(1, 0, 10)));
            Assert.IsFalse(FlashlightRules.InBeam(Vector3.zero, dir, new Vector3(10, 0, 2)), "Outside the cone");
            Assert.IsFalse(FlashlightRules.InBeam(Vector3.zero, dir, new Vector3(0, 0, -5)), "Behind the torch");
            Assert.IsFalse(FlashlightRules.InBeam(Vector3.zero, dir, new Vector3(0, 0, 10), 6f), "Past a wall-clipped reach");
        }
    }

    public sealed partial class ControllerMenuPlayTests
    {
        [UnityTest]
        public IEnumerator FlashlightTogglesAimsStopsAtWallsAndGivesSurvivorsAway()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("Needs a graphics device.");
            yield return StartCloudValidationMatch(1);
            var hunter = NetworkPlayerCharacter.LocalPlayer;
            var survivor = Object.FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None)
                .Single(p => p.IsSpawned && p.Role.Value == PlayerRole.Survivor);
            Vector3 open = FindOpenSpot(hunter.transform.position, out _);
            hunter.TeleportServer(open + Vector3.up * .05f, 0);
            yield return Frames(10);
            var light = hunter.transform.Find("PlayerFlashlight").GetComponent<Light>();

            // Toggle: replicated state, a lit beam with a cookie, and the recorded click.
            Assert.IsFalse(hunter.IsFlashlightOn.Value);
            hunter.ToggleFlashlightServerRpc();
            yield return Until(() => hunter.IsFlashlightOn.Value && light.enabled, "The flashlight did not switch on", 3);
            Assert.AreEqual(SoundCue.FlashlightClick, AudioManager.Instance.LastCue);
            StringAssert.StartsWith("FlashlightClick_", AudioManager.Instance.LastClip.name);
            Assert.IsNotNull(light.cookie, "The beam should carry its reflector cookie");
            yield return Frames(20);
            Assert.AreEqual(FlashlightRules.Intensity, light.intensity, .01f, "Full brightness once the stutter is over");

            // Aim: the beam pitch follows the view and is shared with everyone.
            typeof(NetworkPlayerCharacter).GetField("_localCameraPitch", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(hunter, 40f);
            yield return Until(() => Mathf.Abs(hunter.FlashlightPitch.Value - FlashlightRules.BeamPitch(40f)) <= 2, "The beam pitch was not shared", 3);
            yield return Frames(30);
            Assert.AreEqual(FlashlightRules.BeamPitch(40f), light.transform.localEulerAngles.x, 3f, "The beam should tip down with the view");
            typeof(NetworkPlayerCharacter).GetField("_localCameraPitch", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(hunter, 4f);
            yield return Frames(30);

            // Walls: the reach stops just past a wall in front, and recovers once it is gone.
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                wall.transform.position = open + new Vector3(0, 1.5f, 3f); wall.transform.localScale = new Vector3(6, 3, .4f);
                Physics.SyncTransforms();
                yield return Frames(10);
                Assert.Less(hunter.FlashlightReach, 6f, "The beam should stop at the wall instead of lighting the room behind it");
                Assert.AreEqual(hunter.FlashlightReach, light.range, .01f);
            }
            finally { Object.Destroy(wall); }
            yield return Frames(60);
            Assert.Greater(hunter.FlashlightReach, 6f, "The reach should recover once the wall is gone");

            hunter.ToggleFlashlightServerRpc();
            yield return Until(() => !hunter.IsFlashlightOn.Value && !light.enabled, "The flashlight did not switch off", 3);

            // Stealth: a survivor behind the hunter bot is unseen in the dark, but not with a beam on his back.
            var sees = typeof(HunterBotController).GetMethod("Sees", BindingFlags.Instance | BindingFlags.NonPublic);
            var brain = hunter.GetComponent<HunterBotController>();
            hunter.TeleportServer(open + new Vector3(0, .05f, 4f), 0);
            survivor.TeleportServer(open + new Vector3(0, .05f, -5f), 0);
            Physics.SyncTransforms();
            yield return Frames(5);
            Assert.IsFalse((bool)sees.Invoke(brain, new object[] { survivor }), "A dark survivor behind the hunter should stay unseen");
            survivor.FlashlightPitch.Value = 0;
            survivor.ToggleFlashlightServerRpc();
            yield return Until(() => survivor.IsFlashlightOn.Value, "The survivor's flashlight did not switch on", 3);
            yield return Frames(10);
            Assert.IsTrue((bool)sees.Invoke(brain, new object[] { survivor }), "Shining a flashlight on the hunter's back should give the survivor away");
        }
    }
}
#endif
