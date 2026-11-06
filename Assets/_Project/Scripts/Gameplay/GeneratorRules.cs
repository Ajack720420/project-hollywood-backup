using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// The camp generator (Cristal Lake's shed, GeneratorInteractable). Diddy pulls the breaker and the whole camp goes dark:
    /// the trail's string lights, the lamps, the lit windows, the party's music. In the dark nobody can see the trail, so guests
    /// run at their woods pace everywhere outdoors (Diddy, the slasher, knows the woods: he keeps his pace and his eyes). The
    /// backup kicks in after <see cref="MaxOutSeconds"/>; a guest can get the lights back sooner by cranking the generator for
    /// <see cref="RestartSeconds"/>, standing at it, and every pull of the cord is heard across the camp. Once the power is
    /// back, Diddy has to wait <see cref="CooldownSeconds"/> before he can cut it again.
    /// </summary>
    public static class GeneratorRules
    {
        public const float MaxOutSeconds = 60f, RestartSeconds = 7f, CooldownSeconds = 75f;
        /// <summary>How close to the generator a player has to stand to use it.</summary>
        public const float UseRange = 2.6f;
        /// <summary>Not in the match's first moments: Diddy can first cut the power this far in.</summary>
        public const float FirstCutAfterSeconds = 40f;
        /// <summary>A crank is heard this far (AI Diddy treats it like a ringing burner; a human Diddy gets a marker).</summary>
        public const float CrankNoiseRange = 55f, CrankNoiseEverySeconds = 1.5f;
        /// <summary>Walked away mid-crank: the progress runs back down this fast (per second, of the whole).</summary>
        public const float ProgressDecayPerSecond = 1f / 20f;
        /// <summary>A guest's pace outdoors with the camp dark, as a share of their pace on lit open ground.</summary>
        public const float DarkGuestSpeed = .8f;

        /// <summary>Every peer: the scene's generator is down (kept by GeneratorInteractable; false on any map without one).</summary>
        public static bool PowerOut;

        /// <summary>Does something at this point run off the camp's mains? Not the yacht out on the lake (its own generator).</summary>
        public static bool OnMains(Vector3 p) => !CristalLakeLayout.OnTheYacht(p) && !(MapLandmarks.ActiveScene == CristalLakeLayout.Scene && CristalLakeLayout.InLake(p));

        /// <summary>The restart's progress after <paramref name="dt"/> seconds, cranking or not.</summary>
        public static float Progress(float progress, float dt, bool cranking) =>
            cranking ? Mathf.Min(1f, progress + dt / RestartSeconds) : Mathf.Max(0f, progress - dt * ProgressDecayPerSecond);

        /// <summary>Did a crank beat (a pull of the cord) fall between these two amounts of progress?</summary>
        public static bool CrankBeat(float before, float now)
        {
            float step = CrankNoiseEverySeconds / RestartSeconds;
            return now > before && (before <= 0f || Mathf.FloorToInt(now / step) > Mathf.FloorToInt(before / step));
        }

        public static string DiddyPrompt(bool powerOut, float backIn, float readyIn, bool canCut)
        {
            if (powerOut) return $"Generator (Power Out, Backup In {Mathf.CeilToInt(backIn)}s)";
            if (readyIn > 0f) return $"Generator (Can Cut Again In {Mathf.CeilToInt(readyIn)}s)";
            return canCut ? "[F] Cut The Power (The Camp Goes Dark)" : string.Empty;
        }

        public static string GuestPrompt(bool powerOut, float progress, bool cranking, bool someoneElse)
        {
            if (!powerOut) return string.Empty;
            if (cranking) return $"Cranking The Generator... {Mathf.RoundToInt(progress * 100f)}% (Stay Here, It's Loud)";
            if (someoneElse) return $"Someone's Cranking It... {Mathf.RoundToInt(progress * 100f)}%";
            return $"[F] Restart The Generator ({RestartSeconds:0}s, Loud)";
        }

        public const string CutLine = "DIDDY CUT THE POWER. THE CAMP IS DARK AND YOU CAN'T SEE THE TRAIL: RESTART THE GENERATOR (IT'S LOUD).";
        public static string BackLine(string restartedBy) => string.IsNullOrEmpty(restartedBy)
            ? "THE BACKUP KICKED IN. THE LIGHTS ARE BACK."
            : $"{restartedBy} GOT THE GENERATOR GOING. THE LIGHTS ARE BACK.";
    }
}
