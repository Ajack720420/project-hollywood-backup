#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using ProjectHollywood.Audio;
using ProjectHollywood.Gameplay;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor.Tests
{
    /// <summary>
    /// The 2026-11-04 sound redesign (Assets/_Project/Audio/build_redesign_sfx.py): no cue may fall back to a generated beep,
    /// the files the hangout and the train load must exist, and the two loops (the raid siren, the engine) must close without a click.
    /// </summary>
    public sealed class SoundRedesignTests
    {
        [UnityTearDown]
        public IEnumerator LeavePlayMode()
        {
            if (Application.isPlaying) yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator PlayingCueFollowsMasterVolumeAndSurvivesFastForwardAndPause()
        {
            yield return new EnterPlayMode();
            float originalScale = Time.timeScale;
            float originalOutput = AudioListener.volume;
            bool originalPause = AudioListener.pause;
            GameObject temporaryManager = null;
            GameObject temporaryListener = null;
            AudioSource source = null;
            var manager = AudioManager.Instance;
            float originalMaster = manager != null ? manager.masterVolume : originalOutput;
            try
            {
                if (manager == null)
                {
                    temporaryManager = new GameObject("Audio regression manager");
                    manager = temporaryManager.AddComponent<AudioManager>();
                }
                if (Object.FindFirstObjectByType<AudioListener>() == null)
                    temporaryListener = new GameObject("Audio regression listener", typeof(AudioListener));

                Time.timeScale = 10f;
                AudioListener.pause = false;
                manager.masterVolume = .7f;
                var camera = Camera.main;
                manager.Play3D(SoundCue.RoundHorn, camera != null ? camera.transform.position : Vector3.zero, volumeScale: .5f);
                source = GameObject.Find("OneShot_RoundHorn").GetComponent<AudioSource>();
                float start = Time.realtimeSinceStartup;
                yield return new WaitForSecondsRealtime(.45f);

                // The scaled clock has advanced past the clip length, while the real clip is still playing.
                Assert.IsTrue(source != null && source.isPlaying, "Fast-forward cut the cue short.");
                Assert.That(AudioListener.volume, Is.EqualTo(.7f).Within(.001f));
                Assert.That(source.volume, Is.EqualTo(.5f).Within(.001f));
                Assert.IsFalse(source.ignoreListenerVolume);
                manager.masterVolume = 0f;
                Assert.That(AudioListener.volume, Is.Zero);
                manager.masterVolume = .4f;
                Assert.That(AudioListener.volume, Is.EqualTo(.4f).Within(.001f));

                AudioListener.pause = true;
                yield return new WaitForSecondsRealtime(.25f);
                Assert.IsTrue(source != null, "Listener pause destroyed the unfinished cue.");
                AudioListener.pause = false;
                Assert.IsTrue(source.isPlaying, "The unfinished cue did not resume.");

                while (source != null && Time.realtimeSinceStartup < start + 5f) yield return null;
                Assert.IsTrue(source == null, "The finished cue was not cleaned up.");
            }
            finally
            {
                if (source != null) Object.Destroy(source.gameObject);
                if (temporaryListener != null) Object.Destroy(temporaryListener);
                if (temporaryManager != null) Object.Destroy(temporaryManager);
                else if (manager != null) manager.masterVolume = originalMaster;
                AudioListener.volume = originalOutput;
                AudioListener.pause = originalPause;
                Time.timeScale = originalScale;
            }
        }

        [UnityTest]
        public IEnumerator NearbyPhoneAndAlarmBurstsPlayOnceAndRecover()
        {
            yield return new EnterPlayMode();
            var manager = AudioManager.Instance;
            GameObject temporaryManager = null;
            if (manager == null)
            {
                temporaryManager = new GameObject("Audio pacing fixture");
                manager = temporaryManager.AddComponent<AudioManager>();
            }
            var camera = Camera.main;
            var ear = camera != null ? camera.transform.position : Vector3.zero;
            try
            {
                manager.RecentCues.Clear();
                if (camera != null && camera.TryGetComponent<AudioListener>(out var listener) && listener.isActiveAndEnabled)
                {
                    manager.Play3D(SoundCue.Ringtone, ear + Vector3.right * 100f, 20f);
                    CollectionAssert.IsEmpty(manager.RecentCues, "An inaudible phone must leave room for a nearby ring.");
                }
                for (int i = 0; i < 30; i++)
                {
                    manager.Play3D(SoundCue.Ringtone, ear, 20f);
                    manager.Play2D(SoundCue.Ringtone);
                    manager.Play2D(SoundCue.Siren);
                    manager.Play3D(SoundCue.Siren, ear, 20f);
                    manager.Play3D(SoundCue.MeleeHit, ear);
                }
                manager.Play3D(SoundCue.GoreImpact, ear);
                CollectionAssert.AreEqual(new[] { SoundCue.Ringtone, SoundCue.Siren, SoundCue.MeleeHit, SoundCue.GoreImpact }, manager.RecentCues);

                yield return new WaitForSecondsRealtime(.5f);
                manager.Play3D(SoundCue.Ringtone, ear, 20f);
                manager.Play3D(SoundCue.MeleeHit, ear);
                CollectionAssert.AreEqual(new[] { SoundCue.Ringtone, SoundCue.Siren, SoundCue.MeleeHit, SoundCue.GoreImpact, SoundCue.MeleeHit }, manager.RecentCues);

                yield return new WaitForSecondsRealtime(4f);
                manager.Play3D(SoundCue.Ringtone, ear, 20f);
                Assert.AreEqual(SoundCue.Ringtone, manager.LastCue, "A later ring should play after the quiet interval.");
            }
            finally
            {
                if (temporaryManager != null) Object.Destroy(temporaryManager);
            }
        }

        [Test]
        public void EveryCueShipsAuthoredTakes()
        {
            var found = new HashSet<SoundCue>();
            foreach (var clip in Resources.LoadAll<AudioClip>("Audio/Sfx"))
            {
                int split = clip.name.LastIndexOf('_');
                if (split > 0 && Enum.TryParse(clip.name.Substring(0, split), out SoundCue cue)) found.Add(cue);
            }
            var missing = new List<string>();
            // Footsteps come from Resources/Audio/Footsteps (one set per surface), not from a cue file.
            foreach (SoundCue cue in Enum.GetValues(typeof(SoundCue)))
                if (cue != SoundCue.Footstep && !found.Contains(cue)) missing.Add(cue.ToString());
            Assert.IsEmpty(missing, "These cues would still play a generated tone: " + string.Join(", ", missing));
        }

        [TestCase("Audio/Sfx/Siren_0")]
        [TestCase("Audio/Vehicles/EngineLoop")]
        public void LoopsCloseWithoutASeam(string path)
        {
            var clip = Resources.Load<AudioClip>(path);
            Assert.IsNotNull(clip, path);
            var data = new float[clip.samples * clip.channels];
            Assert.IsTrue(clip.GetData(data, 0), path + " must be readable");
            float biggestStep = 0f;
            for (int i = 1; i < data.Length; i++) biggestStep = Mathf.Max(biggestStep, Mathf.Abs(data[i] - data[i - 1]));
            float seam = Mathf.Abs(data[0] - data[data.Length - 1]);
            Assert.LessOrEqual(seam, biggestStep, path + ": the jump from the last sample back to the first is bigger than any step inside the loop (a click)");
        }

        [Test]
        public void HangoutAndTrainFilesExistAndAreMono()
        {
            foreach (var path in new[] { "Audio/Vehicles/CarHorn", "Audio/Vehicles/EngineLoop", "Audio/Train/TrainHorn", "Audio/Train/DoorChime" })
            {
                var clip = Resources.Load<AudioClip>(path);
                Assert.IsNotNull(clip, path + " is missing: run Assets/_Project/Audio/build_redesign_sfx.py");
                Assert.AreEqual(1, clip.channels, path + " must be mono so it positions in 3D");
            }
            foreach (HangoutGun gun in new[] { HangoutGun.Pistol, HangoutGun.Smg, HangoutGun.Shotgun })
                Assert.GreaterOrEqual(GunSfx.Recorded(gun).Length, 3, gun + " takes");
        }

        [Test]
        public void ShopItemsHaveTheirOwnPickupSounds()
        {
            Assert.AreEqual(SoundCue.SpatulaGrab, WorldItemPickup.PickupCue(PickupItemType.Spatula));
            Assert.AreEqual(SoundCue.JugSlosh, WorldItemPickup.PickupCue(PickupItemType.CookingOil));
            Assert.AreEqual(SoundCue.EnergyDrink, WorldItemPickup.PickupCue(PickupItemType.EnergyDrink));
            Assert.AreEqual(SoundCue.HelmetEquip, WorldItemPickup.PickupCue(PickupItemType.Helmet));
            Assert.AreEqual(SoundCue.ItemPickup, WorldItemPickup.PickupCue(PickupItemType.BabyOil));
            Assert.AreEqual(SoundCue.ItemPickup, WorldItemPickup.PickupCue(PickupItemType.Medkit));
        }
    }
}
#endif
