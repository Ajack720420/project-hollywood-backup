#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using NUnit.Framework;
using ProjectHollywood.Audio;
using ProjectHollywood.Gameplay;
using UnityEngine;

namespace ProjectHollywood.Editor.Tests
{
    /// <summary>
    /// The 2026-11-04 sound redesign (Assets/_Project/Audio/build_redesign_sfx.py): no cue may fall back to a generated beep,
    /// the files the hangout and the train load must exist, and the two loops (the raid siren, the engine) must close without a click.
    /// </summary>
    public sealed class SoundRedesignTests
    {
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
