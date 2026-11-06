using System;
using ProjectHollywood.Config;
using ProjectHollywood.Networking;
using ProjectHollywood.Progression;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    public enum SoloDifficulty { Easy = 0, Normal = 1, Hard = 2, Nightmare = 3 }
    public enum SoloRole { Hunter = 0, Survivor = 1, Random = 2 }

    /// <summary>How sharp the bots are. Normal is exactly the tuning every hosted match has always used.</summary>
    public struct BotTuning
    {
        public float hunterSight, hunterHearing, hunterSenseInterval, hunterIntuitionSeconds;
        public bool hunterUsesOilGun;
        /// <summary>He uses the rest of his kit the way a player does (BotKitRules): baby-oil bottles lobbed ahead of a runner,
        /// and his powers (oil rush, wide spray, switch burst). Not on Easy.</summary>
        public bool hunterUsesKit;
        /// <summary>Seconds between any two of those (a bottle, a rush, a spray, a switch burst): chained, they turned nearly
        /// every chase into a hit, so Normal paces them and Nightmare barely does.</summary>
        public float hunterKitRest;
        /// <summary>Seconds between the AI Diddy's oil gun streams (the stream alone: the rest of his kit has hunterKitRest).</summary>
        public float hunterOilRest;
        /// <summary>He follows a wounded guest's blood trail (BloodTrailRules). Not on Easy.</summary>
        public bool hunterReadsBlood;
        /// <summary>On a winter map he also follows footprints in deep snow (SnowfallPresenter). Hard and Nightmare only:
        /// on Normal the tracks are there for a player Diddy to read, and bot guests don't know to keep off the snow.</summary>
        public bool hunterReadsSnow;
        // Runs between patrol points instead of walking them (Easy Diddy strolls).
        public bool hunterPatrolSprint;
        public float guestAwareness, guestDecisionScale;
        // Chance a bot guest reads one of Diddy's swings and side-steps it (they reacted to every swing before, which no
        // person does, so AI Diddy almost never landed a hit).
        public float guestDodgeSkill;
        // How long AI Diddy hangs around a signing table after sitting a guest down (x DealRules guard time).
        public float hunterDealGuard;
        public float scoreMultiplier;
    }

    /// <summary>One finished solo match, as shown on the results screen.</summary>
    public struct SoloResult
    {
        public bool valid, newBest, won, dareDone;
        public DiddyDare dare;
        public int score, best;
        public string rank, breakdown;
    }

    /// <summary>
    /// Offline play against bots: the choices on the PLAY SOLO page, bot tuning per difficulty, the score for a finished
    /// match and personal bests. Pure rules live here so they can be tested without a match.
    /// </summary>
    public static class SoloRules
    {
        public const int MinGuests = 1, MaxGuests = 4;
        public const string HunterBotName = "P. Diddy (AI)";
        // Bot guests go by the character they play (SurvivorCharacters).
        public static string[] GuestBotNames => SurvivorCharacters.Names;
        // The maps the menus offer (online host, PLAY SOLO, hangout): Freakwood Hills (Los Angeles), Detroit, White Party (New York),
        // Cristal Lake (the slasher woods).
        // The After-Party (scene AfterParty), the old Mansion and the NetworkTest arena are kept in the project but are not
        // offered anywhere in the menu; tests still load them by name.
        public static readonly string[] Maps = { GameConfig.DefaultGameplayScene, "DetroitNeighborhood", WhitePartyLayout.Scene, CristalLakeLayout.Scene };

        public static string MapLabel(string scene) => MapLandmarks.For(scene) is MapLandmarks.Map map ? map.displayName + " (evidence)" : scene;
        public static string GuestBotName(int index) => GuestBotNames[Math.Abs(index) % GuestBotNames.Length];

        public static BotTuning Tuning(SoloDifficulty difficulty) => difficulty switch
        {
            SoloDifficulty.Easy => new BotTuning { hunterSight = .7f, hunterHearing = .6f, hunterSenseInterval = .45f, hunterIntuitionSeconds = 0,
                hunterUsesOilGun = false, hunterReadsBlood = false, hunterPatrolSprint = false, guestAwareness = 12f, guestDecisionScale = 1.5f, guestDodgeSkill = .3f, hunterDealGuard = .5f, scoreMultiplier = .75f },
            SoloDifficulty.Hard => new BotTuning { hunterSight = 1.15f, hunterHearing = 1.3f, hunterSenseInterval = .2f, hunterIntuitionSeconds = 45f,
                hunterUsesOilGun = true, hunterUsesKit = true, hunterKitRest = 4.5f, hunterOilRest = 2.2f, hunterReadsBlood = true, hunterReadsSnow = true, hunterPatrolSprint = true, guestAwareness = 22f, guestDecisionScale = .8f, guestDodgeSkill = .65f, hunterDealGuard = 1.2f, scoreMultiplier = 1.5f },
            SoloDifficulty.Nightmare => new BotTuning { hunterSight = 1.3f, hunterHearing = 1.6f, hunterSenseInterval = .15f, hunterIntuitionSeconds = 20f,
                hunterUsesOilGun = true, hunterUsesKit = true, hunterKitRest = 2.5f, hunterOilRest = 1.4f, hunterReadsBlood = true, hunterReadsSnow = true, hunterPatrolSprint = true, guestAwareness = 26f, guestDecisionScale = .6f, guestDodgeSkill = .8f, hunterDealGuard = 1.5f, scoreMultiplier = 2f },
            _ => new BotTuning { hunterSight = 1f, hunterHearing = 1f, hunterSenseInterval = .25f, hunterIntuitionSeconds = 0,
                hunterUsesOilGun = true, hunterUsesKit = true, hunterKitRest = 9f, hunterOilRest = 3.5f, hunterReadsBlood = true, hunterPatrolSprint = true, guestAwareness = 18f, guestDecisionScale = 1f, guestDodgeSkill = .5f, hunterDealGuard = 1f, scoreMultiplier = 1f },
        };

        public static string DifficultyBlurb(SoloDifficulty difficulty) => difficulty switch
        {
            SoloDifficulty.Easy => "Bots are half asleep. Score x0.75",
            SoloDifficulty.Hard => "Sharper eyes and ears; Diddy gets hunches. Score x1.5",
            SoloDifficulty.Nightmare => "He hears everything and always has a hunch. Score x2",
            _ => "The standard party. Score x1",
        };

        /// <summary>Whether the player is the hunter this match; Random flips a coin every match.</summary>
        public static bool HumanHunts(SoloRole role, float coin) => role == SoloRole.Hunter || (role == SoloRole.Random && coin < .5f);

        public static int Score(MatchResultSummary match, float matchSeconds, float survivedSeconds, float totalSeconds, SoloDifficulty difficulty, out string breakdown)
        {
            int points = 0; var lines = new System.Text.StringBuilder();
            void Add(int value, string what) { if (value == 0) return; points += value; lines.Append($"{what} +{value:N0}\n"); }
            if (match.role == PlayerRole.Hunter)
            {
                Add(match.guestsSigned * 1000, $"{match.guestsSigned} guest{(match.guestsSigned == 1 ? "" : "s")} signed");
                if (match.reason == MatchWinReason.HunterEliminatedAll)
                {
                    Add(1500, "Clean sweep");
                    // Per-second rates halved when matches doubled in length, so scores stay comparable with older ones.
                    Add(Mathf.Max(0, Mathf.RoundToInt(totalSeconds - matchSeconds)) * 2, "Time left on the clock");
                }
                if (match.reason == MatchWinReason.PartyNeverEnds) Add(800, "The party kept them");
            }
            else
            {
                Add(Mathf.Max(0, Mathf.RoundToInt(survivedSeconds)), $"Survived {FormatTime(survivedSeconds)}");
                if (match.alive) Add(1500, "Still standing");
                if (match.escaped) Add(2500, "Escaped through the gate");
                Add(match.leaks * 600, $"{match.leaks} photo{(match.leaks == 1 ? "" : "s")} sent");
                Add(match.stuns * 300, $"{match.stuns} stun{(match.stuns == 1 ? "" : "s")} on Diddy");
                if (ProgressionRules.Won(match.role, match.reason)) Add(1000, "Guests won");
            }
            // Diddy's Dare (dealt and judged by the host for every match) is worth points in solo.
            if (match.dareDone && match.dare != DiddyDare.None) Add(DiddyDareRules.SoloBonus, $"Dare: {DiddyDareRules.Title(match.dare)}");
            float multiplier = Tuning(difficulty).scoreMultiplier;
            int total = Mathf.RoundToInt(points * multiplier);
            if (!Mathf.Approximately(multiplier, 1f)) lines.Append($"{difficulty} x{multiplier:0.##}\n");
            breakdown = lines.ToString().TrimEnd('\n');
            return total;
        }

        private static readonly (int at, string title)[] HunterRanks =
            { (0, "Party Pooper"), (1500, "Bouncer"), (3500, "Hype Man"), (6000, "Executive Producer"), (9000, "Untouchable Mogul") };
        private static readonly (int at, string title)[] GuestRanks =
            { (0, "Signed Away"), (1200, "Plus-One"), (3000, "Wallflower"), (5000, "Informant"), (8000, "Star Witness") };

        public static string Rank(PlayerRole role, int score)
        {
            var table = role == PlayerRole.Hunter ? HunterRanks : GuestRanks;
            string title = table[0].title;
            foreach (var (at, name) in table) if (score >= at) title = name;
            return title;
        }

        public static string BestKey(PlayerRole role, SoloDifficulty difficulty) => $"ph.solo.best.{(role == PlayerRole.Hunter ? "hunter" : "guest")}.{difficulty.ToString().ToLowerInvariant()}";

        public static string FormatTime(float seconds)
        {
            int s = Mathf.Max(0, Mathf.RoundToInt(seconds));
            return $"{s / 60}:{s % 60:00}";
        }
    }

    /// <summary>The solo session in progress (host side). Inactive for every hosted or joined multiplayer game.</summary>
    public static class SoloMatch
    {
        public static bool Active { get; private set; }
        public static SoloRole Role { get; private set; } = SoloRole.Hunter;
        public static SoloDifficulty Difficulty { get; private set; } = SoloDifficulty.Normal;
        public static int Guests { get; private set; } = 3;
        public static bool Paused { get; private set; }
        /// <summary>The solo page's PRACTICE CONTROLS: an AI Diddy who just stands there and a drill card (PracticeHud). Unscored.</summary>
        public static bool Practice { get; private set; }
        /// <summary>Impact slow-motion (1 = normal): the match clock slows with it. Solo only: a
        /// shared match can't slow one machine's time.</summary>
        public static float SlowScale { get; private set; } = 1f;
        /// <summary>Off for benchmarks that run the clock themselves: no slow-motion beats (one ending reset their speed-up to
        /// 1x). Benchmark acceleration stays in the editor runner; spectating never changes the live match's speed.</summary>
        public static bool TimeEffectsAllowed = true;
        private static float _slowUntil;
        private static SlowMotionTicker _ticker;
        public static SoloResult LastResult { get; private set; }
        // The network clock runs at real speed through a pause or slow motion; this is how far the match's own time has
        // drifted from it (MatchClock adds it on).
        private static RateClock _clock;

        /// <summary>Bot tuning for this machine's bots: the chosen difficulty in solo, Normal otherwise.</summary>
        public static BotTuning Tuning => SoloRules.Tuning(Active ? Difficulty : SoloDifficulty.Normal);

        // Statics survive entering play mode when domain reload is off.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetForPlayMode() { End(); TimeEffectsAllowed = true; }

        private static float _castCoin = -1f;

        /// <summary>The player hunts in the coming match. Random flips once, so the briefing and the casting agree; NextCast flips again.</summary>
        public static bool HumanHunts
        {
            get
            {
                if (_castCoin < 0f) _castCoin = UnityEngine.Random.value;
                return SoloRules.HumanHunts(Role, _castCoin);
            }
        }

        public static void NextCast() => _castCoin = -1f;

        public static void Begin(SoloRole role, SoloDifficulty difficulty, int guests, bool practice = false)
        {
            End();
            Practice = practice;
            Role = role; Difficulty = difficulty; Guests = Mathf.Clamp(guests, SoloRules.MinGuests, SoloRules.MaxGuests);
            LastResult = default; Active = true; _clock = default;
        }

        public static void End()
        {
            Paused = false; AudioListener.pause = false; SlowScale = 1f; _slowUntil = 0f;
            Practice = false; Active = false; LastResult = default; _clock = default;
            Time.timeScale = 1f;
            if (_ticker) UnityEngine.Object.Destroy(_ticker.gameObject);
            _ticker = null;
        }

        /// <summary>How far this solo match's time is behind the network clock after pauses/slow motion (0 outside solo).</summary>
        public static double ClockOffset(double serverNow) => Active ? _clock.Offset(serverNow) : 0d;

        private static double NetworkNow()
        {
            var manager = Unity.Netcode.NetworkManager.Singleton;
            return manager != null && manager.IsListening ? manager.ServerTime.Time : -1d;
        }

        /// <summary>Solo matches can really pause: nobody else is waiting on this machine's simulation.</summary>
        public static void SetPaused(bool paused)
        {
            paused &= Active;
            if (Paused == paused) return;
            Paused = paused;
            AudioListener.pause = paused;
            ApplyTimeScale();
        }

        /// <summary>A beat of slow motion for a big hit: `scale` of normal speed for `seconds` of real time (solo matches only).</summary>
        public static void SlowMotion(float scale, float seconds)
        {
            if (!TimeEffectsAllowed || !Active || Paused || !Application.isPlaying) return;
            SlowScale = Mathf.Clamp(scale, .1f, 1f); _slowUntil = Mathf.Max(_slowUntil, Time.unscaledTime + seconds);
            ApplyTimeScale();
            if (!_ticker) { _ticker = new GameObject("Slow motion ticker") { hideFlags = HideFlags.HideAndDontSave }.AddComponent<SlowMotionTicker>(); }
        }

        private sealed class SlowMotionTicker : MonoBehaviour
        {
            private void Update()
            {
                if (Time.unscaledTime < _slowUntil && Active && !Paused) return;
                SlowScale = 1f; _slowUntil = 0f;
                if (Active) ApplyTimeScale();
                Destroy(gameObject);
            }
        }

        private static void ApplyTimeScale()
        {
            Time.timeScale = Paused ? 0f : SlowScale;
            // Spectating uses the same real-time pace; only pause and impact slow motion change it.
            double now = NetworkNow();
            if (now < 0d) _clock = default;
            else _clock.SetRate(now, Time.timeScale);
        }

        public static void ClearResult() => LastResult = default;

        public static int Best(PlayerRole role, SoloDifficulty difficulty) => PlayerPrefs.GetInt(SoloRules.BestKey(role, difficulty), 0);

        public static SoloResult RecordResult(MatchResultSummary match, float matchSeconds, float survivedSeconds, float totalSeconds)
        {
            int score = SoloRules.Score(match, matchSeconds, survivedSeconds, totalSeconds, Difficulty, out string breakdown);
            int previous = Best(match.role, Difficulty);
            bool newBest = !Practice && score > previous;
            if (newBest)
            {
                PlayerPrefs.SetInt(SoloRules.BestKey(match.role, Difficulty), score);
                PlayerPrefs.Save();
            }
            LastResult = new SoloResult
            {
                valid = true, newBest = newBest, won = ProgressionRules.Won(match.role, match.reason), dare = match.dare, dareDone = match.dareDone,
                score = score, best = Mathf.Max(score, previous), rank = SoloRules.Rank(match.role, score), breakdown = breakdown
            };
            return LastResult;
        }
    }
}
