using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>One objective as the cutscene shows it: a heading and one short line, in the player's own controls.</summary>
    public struct CutsceneCaption
    {
        public string title, line;
    }

    /// <summary>Everything the cutscene says, for one side on one map.</summary>
    public struct CutsceneWords
    {
        public string slate, place, quip, role, roleLine, closer;
        public CutsceneCaption[] steps;
    }

    /// <summary>
    /// The scene before each match (MatchCutsceneDirector): 8 to 10 seconds of the real map, played on each screen for that player's
    /// side, that shows the objectives instead of listing them. These are its timing, framing and words. Presentation only: it runs
    /// off the countdown the match already has, so nobody waits for anybody and a skip only touches your own screen.
    /// </summary>
    public static class MatchCutsceneRules
    {
        /// <summary>The picture is composed for this shape; a wider screen sees more at the sides, a narrower one gets bars.</summary>
        public const float PlanAspect = 2.39f;
        /// <summary>The scene ends here on the countdown, leaving the last seconds for the big 3-2-1 over the world.</summary>
        public const float EndsAtTimer = MatchBriefingRules.EndsAtTimer;
        /// <summary>The longest a scene can be and still end on time.</summary>
        public const float MaxSeconds = MatchBriefingRules.CountdownSeconds - EndsAtTimer;
        /// <summary>How long the world takes to fade up once the scene has ended.</summary>
        public const float FadeBackSeconds = .35f;
        /// <summary>How hard the local clock leans toward the match timer each second; a bigger gap than SnapGap jumps straight there.</summary>
        public const float ClockPull = 2f, SnapGap = .35f;

        /// <summary>
        /// Where in the scene the match's countdown says we are. It's counted back from the end, so every screen finishes on the same
        /// beat however late it started. Below zero means the scene hasn't started yet.
        /// </summary>
        public static float SceneTime(float timer, float duration) => duration - (timer - EndsAtTimer);

        /// <summary>
        /// The next reading of the scene's clock. It runs on real frames so the camera stays smooth on a client (whose timer only
        /// updates with the network), and leans toward the match's clock so it can't drift. It never runs backwards.
        /// </summary>
        public static float StepClock(float current, float target, float dt)
        {
            if (Mathf.Abs(target - current) > SnapGap) return Mathf.Max(current, target);
            float next = current + Mathf.Max(0f, dt);
            return Mathf.Max(current, next + (target - next) * Mathf.Clamp01(dt * ClockPull));
        }

        /// <summary>How much of the screen's height the picture fills: all of it on a screen at least as wide as the plan.</summary>
        public static float PictureHeight(float screenAspect) => screenAspect <= 0f ? 1f : Mathf.Min(1f, screenAspect / PlanAspect);

        /// <summary>
        /// The camera's vertical field of view that puts a shot's planned view in the band between the bars. The whole screen is
        /// still drawn, so nothing in the render pipeline has to know about the bars.
        /// </summary>
        public static float WidenedFov(float fov, float pictureHeight)
        {
            if (pictureHeight >= .999f || pictureHeight <= 0f) return fov;
            return 2f * Mathf.Atan(Mathf.Tan(fov * Mathf.Deg2Rad * .5f) / pictureHeight) * Mathf.Rad2Deg;
        }

        /// <summary>A lens in millimetres as a vertical field of view, by the same sum Flint's planner uses.</summary>
        public static float LensToFov(float lensMm) => 2f * Mathf.Atan(36f / (2f * lensMm * PlanAspect)) * Mathf.Rad2Deg;

        /// <summary>A line sliding in: 0 out of sight, 1 settled, and back out at the end of its time.</summary>
        /// <summary>How close to the line from a to b a point is, on the ground.</summary>
        public static float GroundDistanceToPath(Vector3 point, Vector3 a, Vector3 b)
        {
            float abX = b.x - a.x, abZ = b.z - a.z, apX = point.x - a.x, apZ = point.z - a.z;
            float length = abX * abX + abZ * abZ;
            float along = length > 1e-6f ? Mathf.Clamp01((apX * abX + apZ * abZ) / length) : 0f;
            float dx = apX - abX * along, dz = apZ - abZ * along;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        public static float Appear(float t, float from, float until, float fadeIn = .22f, float fadeOut = .18f)
        {
            if (t < from || t > until) return 0f;
            float a = Mathf.Clamp01((t - from) / Mathf.Max(.001f, fadeIn)), b = Mathf.Clamp01((until - t) / Mathf.Max(.001f, fadeOut));
            return Mathf.Min(a * a * (3f - 2f * a), b);
        }

        /// <summary>The words for a guest. <paramref name="use"/> is the interact button as this player's controls have it.</summary>
        public static CutsceneWords ForGuest(CutsceneStage stage, string use)
        {
            var briefing = MatchBriefingRules.ForGuest(use);
            return new CutsceneWords
            {
                slate = stage.slate, place = stage.place, quip = stage.guestQuip,
                role = briefing.title, roleLine = "Undercover at the party. Get the evidence out.", closer = briefing.closer,
                steps = new[]
                {
                    new CutsceneCaption { title = briefing.steps[0].title, line = $"Walk up to it and press [{use}]." },
                    new CutsceneCaption { title = briefing.steps[1].title, line = $"Stand by a dish and press [{use}]." },
                    new CutsceneCaption { title = briefing.steps[2].title, line = "Upload enough and the Feds blow a gate." },
                },
            };
        }

        /// <summary>The words for Diddy, in his controls; <paramref name="swing"/> also breaks the evidence.</summary>
        public static CutsceneWords ForDiddy(CutsceneStage stage, string xray, string swing, string fire, string lockOn, string strikes)
        {
            var briefing = MatchBriefingRules.ForDiddy("", "");
            return new CutsceneWords
            {
                slate = stage.slate, place = stage.place, quip = stage.diddyQuip,
                role = briefing.title, roleLine = "CIA operatives at your party. Nobody leaves.", closer = briefing.closer,
                steps = new[]
                {
                    new CutsceneCaption { title = briefing.steps[0].title, line = $"[{xray}] X-rays the walls. Listen for phones." },
                    new CutsceneCaption { title = briefing.steps[1].title, line = strikes },
                    new CutsceneCaption { title = briefing.steps[2].title, line = $"[{swing}] it before they photograph it." },
                },
            };
        }

        /// <summary>The Diddy line about fighting, on a controller: every button it names is a thing he has from the first second.</summary>
        public static string PadStrikes(string swing, string fire, string lockOn) => $"[{swing}] axe  ·  [{fire}] oil gun  ·  [{lockOn}] lock on";

        /// <summary>The same line for a keyboard or a touch screen, where the attack button does both.</summary>
        public static string OtherStrikes(string attack) => $"[{attack}] swings the axe. Oil them, then catch them.";
    }
}
