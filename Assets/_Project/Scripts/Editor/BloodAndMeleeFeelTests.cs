#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ProjectHollywood.Audio;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ProjectHollywood.Editor.Tests
{
    /// <summary>The blood layer and the melee weight rules (BloodRules), without a running game.</summary>
    public sealed class BloodRulesTests
    {
        [Test]
        public void OnlyTheAxeBleedsAndAKillBleedsMost()
        {
            Assert.IsTrue(BloodRules.Bleeds(ImpactEffectKind.AxeHit));
            Assert.IsTrue(BloodRules.Bleeds(ImpactEffectKind.Elimination));
            foreach (var blunt in new[] { ImpactEffectKind.BatStun, ImpactEffectKind.SpatulaSmack, ImpactEffectKind.HelmetBlock, ImpactEffectKind.OilSplash, ImpactEffectKind.GreaseRepel })
            {
                Assert.IsFalse(BloodRules.Bleeds(blunt), blunt + " is blunt or oil");
                Assert.AreEqual(0, BloodRules.DropletCount(blunt)); Assert.AreEqual(0, BloodRules.SplatCount(blunt));
            }
            Assert.Greater(BloodRules.DropletCount(ImpactEffectKind.Elimination), BloodRules.DropletCount(ImpactEffectKind.AxeHit));
            Assert.Greater(BloodRules.SplatCount(ImpactEffectKind.Elimination), BloodRules.SplatCount(ImpactEffectKind.AxeHit));
        }

        [Test]
        public void HeavierBlowsHoldLongerAndKnockFurther()
        {
            Assert.Greater(BloodRules.HitStopSeconds(ImpactEffectKind.Elimination), BloodRules.HitStopSeconds(ImpactEffectKind.AxeHit));
            Assert.Greater(BloodRules.HitStopSeconds(ImpactEffectKind.AxeHit), BloodRules.HitStopSeconds(ImpactEffectKind.SpatulaSmack));
            Assert.That(BloodRules.HitStopSeconds(ImpactEffectKind.Elimination), Is.LessThanOrEqualTo(.15f), "a beat, never a stall");
            Assert.AreEqual(0, BloodRules.HitStopSeconds(ImpactEffectKind.OilSplash), "oil is not a blow");
            Assert.Greater(BloodRules.RecoilDistance(ImpactEffectKind.Elimination), BloodRules.RecoilDistance(ImpactEffectKind.AxeHit));
            Assert.That(BloodRules.RecoilDistance(ImpactEffectKind.Elimination), Is.LessThan(.3f), "the body stays over its capsule");
            // Snaps out fast, springs back, and is gone by half a second.
            Assert.AreEqual(0, BloodRules.RecoilCurve(0));
            Assert.AreEqual(1, BloodRules.RecoilCurve(.06f), .02f);
            Assert.Less(BloodRules.RecoilCurve(.25f), BloodRules.RecoilCurve(.1f));
            Assert.AreEqual(0, BloodRules.RecoilCurve(.45f), 1e-4);
        }

        [Test]
        public void WoundsDripFasterTheWorseTheyAreAndPoolsSpread()
        {
            Assert.AreEqual(0, BloodRules.DripInterval(1f), "unhurt: no trail");
            Assert.AreEqual(0, BloodRules.DripInterval(0f), "dead: the pool takes over");
            Assert.Less(BloodRules.DripInterval(.15f), BloodRules.DripInterval(.5f));
            Assert.Less(BloodRules.DripSpacing(.15f), BloodRules.DripSpacing(.5f));
            float last = 0f;
            for (float age = 0; age <= BloodRules.PoolGrowSeconds; age += .5f)
            {
                float r = BloodRules.PoolRadius(age, 1f, BloodRules.PoolGrowSeconds);
                Assert.GreaterOrEqual(r, last, "a pool only spreads"); last = r;
            }
            Assert.AreEqual(1f, BloodRules.PoolRadius(BloodRules.PoolGrowSeconds, 1f, BloodRules.PoolGrowSeconds), 1e-4);
            Assert.Greater(BloodRules.PoolRadius(1f, 1f, BloodRules.PoolGrowSeconds), .4f, "most of the spread is early");
            Assert.Greater(BloodRules.EliminationPool, BloodRules.DownedPool);
        }

        [Test]
        public void LandingABlowJoltsTheAttackersViewLessThanTakingOne()
        {
            Assert.Greater(BloodRules.StrikeKick(CombatFeedbackKind.Elimination).x, BloodRules.StrikeKick(CombatFeedbackKind.Hit).x);
            Assert.AreEqual(Vector3.zero, BloodRules.StrikeKick(CombatFeedbackKind.Damage), "the victim's kick is GameFeelRules.DamageKick");
            Assert.Less(CombatFeedbackRules.ShakeTrauma(CombatFeedbackKind.Hit, 50), CombatFeedbackRules.ShakeTrauma(CombatFeedbackKind.Damage, 50));
            Assert.Less(GameFeelRules.FovPunch(CombatFeedbackKind.Elimination), GameFeelRules.FovPunch(CombatFeedbackKind.Hit), "a kill punches in hardest");
            Assert.AreEqual(0, BloodRules.ScreenBloodAlpha(-.1f, .8f));
            Assert.AreEqual(.8f, BloodRules.ScreenBloodAlpha(.3f, .8f), 1e-4);
            Assert.AreEqual(0, BloodRules.ScreenBloodAlpha(BloodRules.ScreenBloodSeconds, .8f));
            Assert.Greater(BloodRules.ScreenBloodPeak(50), BloodRules.ScreenBloodPeak(10));
        }
    }

    // Real game: Diddy's axe on a bot guest. Blood flies and paints the floor, both bodies hold for the hit-stop, the
    // guest is knocked back, the gore layer plays, the axe gets bloody, the wound drips, and the body leaves a pool.
    public sealed partial class ControllerMenuPlayTests
    {
        [UnityTest]
        public IEnumerator AxeHitsBleedHitStopAndLeaveBloodBehind()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("Needs a graphics device.");
            int gore = PlayerPrefs.GetInt(BloodRules.GorePreference, 1);
            PlayerPrefs.SetInt(BloodRules.GorePreference, 1);
            var landed = new List<bool>();
            void OnLanded(Vector3 at, bool kill) => landed.Add(kill);
            MeleeImpactFeel.Landed += OnLanded;
            try
            {
                SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
                SessionController.Instance.preferredRole = PlayerRole.Hunter;
                var host = SessionController.Instance.StartLocalHostAsync("127.0.0.1", 7893, "NetworkTest");
                yield return Until(() => host.IsCompleted, "Host startup timed out");
                Assert.IsTrue(host.Result.success, host.Result.errorMessage);
                yield return Until(() => NetworkPlayerCharacter.LocalPlayer && MatchStateNetwork.Instance && MatchStateNetwork.Instance.IsSpawned, "Lobby did not load");
                var hunter = NetworkPlayerCharacter.LocalPlayer; var match = MatchStateNetwork.Instance;
                hunter.SetLobbyReadyRpc(true);
                var survivor = match.SpawnBotSurvivorServer();
                survivor.GetComponent<SurvivorTactics>().enabled = false;
                match.RequestAdvanceRoundOrEndServerRpc(); yield return null;
                match.RequestAdvanceRoundOrEndServerRpc(); yield return null;
                yield return Until(() => match.Phase.Value == MatchPhase.Playing, "Match did not start");
                hunter.IsBot.Value = true; hunter.GetComponent<HunterBotController>().enabled = false;
                Vector3 spot = FindOpenSpot(hunter.transform.position, out _);
                survivor.TeleportServer(spot + Vector3.up * .05f, 180f);
                hunter.TeleportServer(spot + new Vector3(0, .05f, -1.4f), 0f);
                yield return Frames(10);
                Physics.SyncTransforms();
                BloodDecals.Clear();
                yield return Frames(2);

                // ---- First blow: a wound.
                hunter.PerformPrimaryAttackServer();
                GameObject effect = null;
                yield return Until(() => (effect = GameObject.Find("Impact_AxeHit")) != null, "Axe hit effect did not spawn", 5);
                var blood = effect.GetComponentsInChildren<ParticleSystem>().Where(s => s.name == "Blood").ToArray();
                Assert.GreaterOrEqual(blood.Length, 2, "droplets out through the wound and a back-spatter");
                CollectionAssert.IsSubsetOf(new[] { SoundCue.MeleeHit, SoundCue.GoreImpact }, AudioManager.Instance.RecentCues);
                Assert.AreEqual(new[] { false }, landed.ToArray(), "the staff hear about a hit, not a kill");

                var victimPose = survivor.GetComponent<ImpactPosePresenter>(); var attackerPose = hunter.GetComponent<ImpactPosePresenter>();
                Assert.IsNotNull(victimPose); Assert.IsNotNull(attackerPose);
                Assert.AreEqual(BloodRules.HitStopSeconds(ImpactEffectKind.AxeHit), victimPose.LastHold, 1e-5, "the guest holds for the hit-stop");
                Assert.AreEqual(victimPose.LastHoldAt, attackerPose.LastHoldAt, 1e-4, "and so does Diddy, at the same moment");
                yield return Frames(2);
                Assert.Greater(blood.Sum(s => s.particleCount), 0, "blood in the air");
                yield return Until(() => victimPose.Recoil > 0f, "the guest is knocked back after the hit-stop", 1);
                yield return Until(() => victimPose.Recoil == 0f, "and springs back", 1);
                Assert.AreEqual(BloodRules.AxeBloodPerHit, hunter.GetComponent<BloodPresenter>().AxeBlood, 1e-4, "blood on the blade");
                yield return Until(() => BloodDecals.Count > 0, "the spray paints the floor", 2);

                // ---- Hurt, the guest drips where they stand.
                Assert.Less(survivor.Health.Value, 100);
                int before = BloodDecals.CountOf(BloodDecals.Mark.Drips);
                yield return Until(() => BloodDecals.CountOf(BloodDecals.Mark.Drips) > before, "a wounded guest drips", 5);

                // ---- Second blow: down (360 Deal) or out. Either way a pool spreads under the body.
                float wait = Time.time + 1.2f;
                while (Time.time < wait) yield return null;
                // The first blow threw them: the axe can't touch them until they are up and the launch shield is over.
                yield return Until(() => !survivor.IsKnockedDown && !survivor.IsLaunchProtected, "the thrown guest got up", 8);
                survivor.TeleportServer(hunter.transform.position + hunter.transform.forward * 1.4f, hunter.transform.eulerAngles.y + 180);
                yield return Frames(4);
                Physics.SyncTransforms();
                hunter.PerformPrimaryAttackServer();
                yield return Until(() => landed.Count == 2, "the second blow landed", 5);
                Assert.IsTrue(landed[1], "the finishing blow counts as a kill for the staff");
                Assert.IsTrue(!survivor.IsAlive.Value || survivor.IsDowned, "the guest is down or out");
                Assert.AreEqual(Mathf.Min(1f, BloodRules.AxeBloodPerHit + BloodRules.AxeBloodPerKill), hunter.GetComponent<BloodPresenter>().AxeBlood, 1e-4);
                yield return Until(() => BloodDecals.CountOf(BloodDecals.Mark.Pool) > 0, "a pool under the body", 5);
                float early = BloodDecals.LargestPool;
                wait = Time.time + 2f;
                while (Time.time < wait) yield return null;
                Assert.Greater(BloodDecals.LargestPool, early, "the pool spreads");

                // ---- A new match wipes it all, and the axe comes back clean.
                BloodDecals.Clear();
                yield return Frames(2);
                Assert.AreEqual(0, BloodDecals.Count);
                Assert.AreEqual(0, hunter.GetComponent<BloodPresenter>().AxeBlood);

                // ---- Blood off: hits keep the old sparks and nothing is painted.
                PlayerPrefs.SetInt(BloodRules.GorePreference, 0);
                var plain = CombatImpactEffects.Play(ImpactEffectKind.AxeHit, spot + Vector3.up, Vector3.forward);
                Assert.IsFalse(plain.GetComponentsInChildren<ParticleSystem>().Any(s => s.name == "Blood"));
                yield return Frames(30);
                Assert.AreEqual(0, BloodDecals.Count);
            }
            finally
            {
                MeleeImpactFeel.Landed -= OnLanded;
                PlayerPrefs.SetInt(BloodRules.GorePreference, gore);
            }
        }
    }
}
#endif
