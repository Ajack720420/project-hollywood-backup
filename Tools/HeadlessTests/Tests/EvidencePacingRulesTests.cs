using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using UnityEngine;

namespace ProjectHollywood.Headless.Tests
{
    /// <summary>
    /// Evidence and Starlink spacing (EvidencePacingRules), written after a Cristal Lake playtest (2026-11-22): two Starlinks
    /// near each other, evidence back to back round the lodge, a pile of photos without leaving one area.
    /// </summary>
    public sealed class EvidencePacingRulesTests
    {
        static readonly MapLandmarks.Map Lake = MapLandmarks.CristalLake;
        static EvidencePacingRules.Spacing LakeSpacing => Lake.Spacing;

        // Cristal Lake's evidence spots: the landmark stashes plus the builder's fixed yard markers (CristalLakeBuilder.*).
        static List<Vector3> LakeSpots()
        {
            var spots = Lake.stashes.Select(s => s.position).ToList();
            spots.AddRange(new[]
            {
                new Vector3(74f, 0f, 6f), new Vector3(78f, 0f, -26f), new Vector3(74f, 0f, 28f), new Vector3(0f, .3f, -31f),
                new Vector3(-6f, 0f, 58f), new Vector3(-23f, 0f, 62.5f), new Vector3(20f, 0f, 55f), new Vector3(6f, 0f, 101.5f),
                new Vector3(-8f, 0f, 90f), new Vector3(36f, 0f, 76f), new Vector3(30f, 0f, 92f), new Vector3(-63f, 0f, 66f),
                new Vector3(-68f, 0f, 58f), new Vector3(-84f, 0f, 25.5f),
            });
            return spots;
        }

        [Test]
        public void TheDripNeverTurnsUpTwoBackToBackAndHoldsBackAGlut()
        {
            const int spawned = 7;
            // Far behind the steady schedule, so only the gaps decide.
            bool Now(float since, int waiting, int hidden) => EvidencePacingRules.ReleaseNow(since, waiting, hidden, spawned - hidden, 9999f, spawned);
            for (int waiting = 0; waiting <= 5; waiting++)
                Assert.IsFalse(Now(EvidencePacingRules.DryGapSeconds - .1f, waiting, 3), $"{waiting} waiting: too soon after the last");
            Assert.IsTrue(Now(EvidencePacingRules.DryGapSeconds, 0, 1), "nothing waiting and behind: comes quickly");
            Assert.IsFalse(Now(40f, 1, 1));
            Assert.IsTrue(Now(ReceiptRules.ReleaseIntervalSeconds, 1, 1), "one waiting: 48 s");
            Assert.IsFalse(Now(ReceiptRules.ReleaseIntervalSeconds, 2, 1), "two waiting: slower");
            Assert.IsTrue(Now(EvidencePacingRules.SlowGapSeconds, 2, 1));
            Assert.IsFalse(Now(9999f, EvidencePacingRules.MaxWaiting, 4), "three waiting: hold the rest");
            Assert.IsFalse(Now(9999f, 0, 0), "nothing left to turn up");
        }

        [Test]
        public void TheDripNeverRunsAheadOfTheSteadySchedule()
        {
            // Guests who photograph everything at once still wait for the 48 s schedule (it sets the match length: a drip of
            // 26 s with nothing waiting brought the raid in at two minutes on Freakwood and Detroit).
            const int spawned = 7;
            int released = ReceiptRules.StartingReceipts; float last = 0f;
            for (float t = 0f; t < 600f; t += .5f)
            {
                if (EvidencePacingRules.ReleaseNow(t - last, 0, spawned - released, released, t, spawned)) { released++; last = t; }
                Assert.LessOrEqual(released, ReceiptRules.ReleasedBy(t, spawned), $"ahead of the schedule at {t} s");
            }
            Assert.AreEqual(spawned, released, "all of them come out in the end");
        }

        [Test]
        public void ASpotKeepsItsDistanceFromWaitingEvidenceGuestsAndStarlinks()
        {
            var s = LakeSpacing;
            Vector3 a = new Vector3(-100f, 0f, -100f), b = new Vector3(100f, 0f, 100f);
            var none = new List<Vector3>();
            Assert.IsTrue(EvidencePacingRules.Keeps(Vector3.zero, none, none, a, b, s));
            Assert.IsFalse(EvidencePacingRules.Keeps(Vector3.zero, new List<Vector3> { new Vector3(s.pieceGap - 1f, 0f, 0f) }, none, a, b, s), "beside waiting evidence");
            Assert.IsFalse(EvidencePacingRules.Keeps(Vector3.zero, none, new List<Vector3> { new Vector3(0f, 0f, s.guestGap - 1f) }, a, b, s), "beside a guest");
            Assert.IsFalse(EvidencePacingRules.Keeps(Vector3.zero, none, none, new Vector3(s.starlinkGap - 1f, 0f, 0f), b, s), "beside a Starlink");
            Assert.IsTrue(EvidencePacingRules.Keeps(Vector3.zero, new List<Vector3> { new Vector3(s.pieceGap - 1f, 0f, 0f) }, none, a, b, s, .9f), "relaxed");
            Assert.Greater(LakeSpacing.pieceGap, EvidencePacingRules.Default.pieceGap, "the big map spreads further");
        }

        [Test]
        public void CristalLakeStarlinksAlwaysOpenFarApart()
        {
            var phones = Lake.phones.Select(p => p.position).ToList();
            var street = phones.Select(_ => false).ToList();
            for (int seed = 0; seed < 400; seed++)
            {
                var (a, b) = EvidencePacingRules.PickPair(phones, street, LakeSpacing.starlinksApart, new System.Random(seed));
                Assert.AreNotEqual(a, b);
                Assert.GreaterOrEqual(EvidencePacingRules.Flat(phones[a], phones[b]), LakeSpacing.starlinksApart, $"{Lake.phones[a].label} / {Lake.phones[b].label}");
            }
        }

        [Test]
        public void WithNoPairFarEnoughTheFurthestPairOpensNotTheFirstTwo()
        {
            // The old fallback was spots 0 and 1 (on Cristal Lake: the lodge and its kitchen, 7 m apart).
            var spots = new List<Vector3> { new Vector3(0, 0, 0), new Vector3(3, 0, 0), new Vector3(20, 0, 0), new Vector3(-10, 0, 0) };
            var (a, b) = EvidencePacingRules.PickPair(spots, new List<bool> { false, false, false, false }, 500f, new System.Random(1));
            Assert.AreEqual(30f, EvidencePacingRules.Flat(spots[a], spots[b]), .01f);
            // Never both on the street.
            var street = new List<bool> { true, true, false, false };
            var far = new List<Vector3> { new Vector3(-100, 0, 0), new Vector3(100, 0, 0), new Vector3(0, 0, 10), new Vector3(0, 0, -50) };
            for (int seed = 0; seed < 50; seed++)
            {
                var (i, j) = EvidencePacingRules.PickPair(far, street, 40f, new System.Random(seed));
                Assert.IsFalse(street[i] && street[j]);
            }
        }

        [Test]
        public void AMovedStarlinkOpensFarFromTheOtherAndFromTheCaller()
        {
            var phones = Lake.phones.Select(p => p.position).ToList();
            var street = phones.Select(_ => false).ToList();
            var s = LakeSpacing;
            for (int seed = 0; seed < 300; seed++)
            {
                var rng = new System.Random(seed);
                int burned = rng.Next(phones.Count), other = rng.Next(phones.Count);
                if (burned == other || EvidencePacingRules.Flat(phones[burned], phones[other]) < s.starlinksApart) continue;
                Vector3 caller = phones[burned];
                int moved = EvidencePacingRules.PickMoved(phones, street, phones[burned], phones[other], false, caller, new List<Vector3>(), s, rng);
                Assert.GreaterOrEqual(moved, 0);
                Assert.GreaterOrEqual(EvidencePacingRules.Flat(phones[moved], phones[other]), s.movedApart, "clear of the other Starlink");
                bool anyClearOfCaller = phones.Where((p, i) => EvidencePacingRules.Flat(p, phones[other]) >= s.movedApart && EvidencePacingRules.Flat(p, caller) >= s.fromCaller).Any();
                if (anyClearOfCaller) Assert.GreaterOrEqual(EvidencePacingRules.Flat(phones[moved], caller), s.fromCaller, "not where the caller stands");
            }
        }

        [Test]
        public void AMovedStarlinkAvoidsWaitingEvidence()
        {
            var spots = new List<Vector3> { new Vector3(0, 0, 0), new Vector3(100, 0, 0), new Vector3(0, 0, 100), new Vector3(0, 0, -100) };
            var street = new List<bool> { false, false, false, false };
            var waiting = new List<Vector3> { new Vector3(0, 0, 95) };
            for (int seed = 0; seed < 50; seed++)
            {
                int moved = EvidencePacingRules.PickMoved(spots, street, spots[0], new Vector3(-200, 0, 0), false, spots[0], waiting, EvidencePacingRules.Default, new System.Random(seed));
                Assert.AreNotEqual(2, moved, "a Starlink beside waiting evidence is a free upload");
                Assert.AreNotEqual(0, moved, "never back on itself");
            }
        }

        [Test]
        public void EvidenceIsAnnouncedWhereItIsInTheMapsOwnWords()
        {
            // The announcement used to say "somewhere on the block" on every map, the woods of Cristal Lake included.
            Assert.AreEqual("in THE LODGE", MapLandmarks.Plain(Lake.Where(new Vector3(-3f, CristalLakeLayout.LodgeFloor, 72f))));
            Assert.AreEqual("lost in THE WOODS", MapLandmarks.Plain(Lake.Where(new Vector3(-30f, 0f, 88f))));
            Assert.AreEqual("at THE MANSION", MapLandmarks.Plain(MapLandmarks.Detroit.Where(new Vector3(0f, .3f, 104f))));
            Assert.AreEqual("on THE BLOCK", MapLandmarks.Plain(MapLandmarks.Detroit.Where(new Vector3(0f, 0f, 10f))));
            foreach (var map in MapLandmarks.Maps)
                StringAssert.DoesNotContain("<", MapLandmarks.Plain(map.Where(Vector3.zero)), map.displayName);
        }

        // ------------------------------------------------------------------ a whole match's worth of evidence

        // The same choice the host makes (MatchStateNetwork.RandomReceiptPosition), over raw spots: the gaps relax in steps,
        // and the best of CandidatesPerPick random spots that keep them wins.
        static Vector3 Place(List<Vector3> spots, List<Vector3> waiting, List<Vector3> earlier, List<Vector3> guests, Vector3 a, Vector3 b,
            System.Random rng, out float strictness)
        {
            foreach (float keep in new[] { 1f, .75f, .5f })
            {
                var eligible = spots.Where(p => EvidencePacingRules.Keeps(p, waiting, guests, a, b, LakeSpacing, keep)).ToList();
                if (eligible.Count == 0) continue;
                Vector3 best = default; float bestScore = float.NegativeInfinity;
                for (int k = 0; k < EvidencePacingRules.CandidatesPerPick; k++)
                {
                    var p = eligible[rng.Next(eligible.Count)];
                    float score = EvidencePacingRules.Score(p, waiting, earlier, LakeSpacing, (float)rng.NextDouble());
                    if (score > bestScore) { bestScore = score; best = p; }
                }
                strictness = keep;
                return best;
            }
            strictness = 0f;
            return spots[rng.Next(spots.Count)];
        }

        [Test]
        public void OnCristalLakeEvidenceSpreadsRoundTheMapAndAwayFromTheGuests()
        {
            var spots = LakeSpots();
            var phones = Lake.phones.Select(p => p.position).ToList();
            int placed = 0, strict = 0;
            var gaps = new List<float>();
            for (int seed = 0; seed < 200; seed++)
            {
                var rng = new System.Random(seed);
                var (ia, ib) = EvidencePacingRules.PickPair(phones, phones.Select(_ => false).ToList(), LakeSpacing.starlinksApart, rng);
                Vector3 a = phones[ia], b = phones[ib];
                var waiting = new List<Vector3>(); var earlier = new List<Vector3>();
                for (int piece = 0; piece < 7; piece++)
                {
                    // Four guests somewhere on the map; now and then one photographs a waiting piece (it leaves the map).
                    var guests = Enumerable.Range(0, 4).Select(_ => spots[rng.Next(spots.Count)] + new Vector3(rng.Next(-5, 6), 0f, rng.Next(-5, 6))).ToList();
                    if (waiting.Count > 0 && rng.NextDouble() < .6) waiting.RemoveAt(rng.Next(waiting.Count));
                    if (waiting.Count >= EvidencePacingRules.MaxWaiting) continue;
                    var p = Place(spots, waiting, earlier, guests, a, b, rng, out float strictness);
                    placed++;
                    if (strictness >= 1f)
                    {
                        strict++;
                        Assert.GreaterOrEqual(EvidencePacingRules.Nearest(p, waiting, float.MaxValue), LakeSpacing.pieceGap, "apart from waiting evidence");
                        Assert.GreaterOrEqual(EvidencePacingRules.Nearest(p, guests, float.MaxValue), LakeSpacing.guestGap, "a trip from every guest");
                        Assert.GreaterOrEqual(Mathf.Min(EvidencePacingRules.Flat(p, a), EvidencePacingRules.Flat(p, b)), LakeSpacing.starlinkGap, "away from the Starlinks");
                    }
                    if (earlier.Count > 0) gaps.Add(EvidencePacingRules.Nearest(p, earlier.Skip(earlier.Count - 1).ToList(), float.MaxValue));
                    waiting.Add(p); earlier.Add(p);
                }
            }
            Assert.GreaterOrEqual(strict / (float)placed, .85f, $"the full gaps held for {strict} of {placed}");
            gaps.Sort();
            float median = gaps[gaps.Count / 2];
            Assert.GreaterOrEqual(median, 60f, "one piece to the next is a real walk on a 210 m map");
            Assert.GreaterOrEqual(gaps[gaps.Count / 10], 30f, "and hardly ever round the corner");
        }
    }
}
