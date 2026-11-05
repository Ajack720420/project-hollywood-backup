using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>What a guest's ping says: Diddy or danger, equipment worth grabbing, or a way to go.</summary>
    public enum TeamPing : byte { Danger = 0, Equipment = 1, Route = 2 }

    /// <summary>What the crosshair was on when the ping button was pressed.</summary>
    public enum TeamPingTarget : byte { Spot = 0, Diddy = 1, Equipment = 2, Route = 3 }

    /// <summary>What exactly was pinged. Sent as a code, never as text, so a ping can only ever say one of these.</summary>
    public enum TeamPingSubject : byte
    {
        Spot = 0, Diddy,
        Bat, Medkit, Spatula, CookingOil, EnergyDrink, Helmet, Camera, Subpoena, AirHorn, FreezeRay, TimeGun, Receipt,
        WayOut, Window, Door, Payphone,
    }

    /// <summary>The host's per-guest allowance, so a held or mashed button can't flood the others' screens.</summary>
    public struct TeamPingBudget
    {
        public float tokens, at;
        public bool started;
    }

    /// <summary>
    /// Guests' pings (T / D-pad right / touch PING; Diddy's rush on the same buttons). A tap marks what the crosshair is
    /// on: Diddy (danger), equipment (a weapon, gadget, medkit or receipt) or a way out (an exit, an escape window, a
    /// door); with nothing there it marks the spot as "this way". A quick second tap marks the spot as danger instead.
    /// Each guest has one ping up at a time; a new one replaces it. Only guests see them. Pure, for the headless tests.
    /// </summary>
    public static class TeamPingRules
    {
        /// <summary>How far away a ping can be placed, and how far past that the host still accepts (lag, a moving target).</summary>
        public const float Range = 70f, HostSlack = 6f;
        /// <summary>A second press this soon after the first turns the ping into a danger mark.</summary>
        public const float DoubleTapSeconds = .35f;
        /// <summary>The host's allowance: this many pings in a burst, one more back every <see cref="RefillSeconds"/>.</summary>
        public const float BurstPings = 4f, RefillSeconds = .75f;

        public static float ShowSeconds(TeamPing kind) => kind switch { TeamPing.Danger => 7f, TeamPing.Equipment => 15f, _ => 10f };

        public static Color ColorOf(TeamPing kind) => kind switch
        {
            TeamPing.Danger => new Color(1f, .3f, .25f),
            TeamPing.Equipment => new Color(.4f, .9f, 1f),
            _ => new Color(.5f, 1f, .55f),
        };

        public static TeamPing KindOf(TeamPingTarget target) => target switch
        {
            TeamPingTarget.Diddy => TeamPing.Danger,
            TeamPingTarget.Equipment => TeamPing.Equipment,
            _ => TeamPing.Route,
        };

        /// <summary>How close to the aim line a thing must be to count as aimed at: wider for a person, wider far away.</summary>
        public static float AimRadius(float distance, bool person) =>
            Mathf.Max(person ? 1.6f : 1.1f, Mathf.Max(0f, distance) * (person ? .08f : .055f));

        /// <summary>
        /// How far off the aim line <paramref name="target"/> is, as a share of its aim radius (1 = just inside), or
        /// infinity when it's behind the camera or out of range. <paramref name="distance"/> is along the line.
        /// </summary>
        public static float OffAim(Vector3 origin, Vector3 forward, Vector3 target, bool person, out float distance)
        {
            distance = 0f;
            if (forward.sqrMagnitude < 1e-6f) return float.PositiveInfinity;
            forward = forward.normalized;
            Vector3 to = target - origin;
            distance = Vector3.Dot(to, forward);
            if (distance <= 0f || distance > Range) return float.PositiveInfinity;
            float off = (to - forward * distance).magnitude;
            return off / AimRadius(distance, person);
        }

        /// <summary>
        /// Picks what the ping is about from each kind's best <see cref="OffAim"/> score (infinity when there's none).
        /// Diddy in the crosshair always wins: that's the one a teammate must not miss. Otherwise the closer of the
        /// equipment and the way out, and with neither in the crosshair, the spot itself.
        /// </summary>
        public static TeamPingTarget Choose(float diddy, float equipment, float route)
        {
            if (diddy <= 1f) return TeamPingTarget.Diddy;
            bool item = equipment <= 1f, way = route <= 1f;
            if (item && (!way || equipment <= route)) return TeamPingTarget.Equipment;
            return way ? TeamPingTarget.Route : TeamPingTarget.Spot;
        }

        /// <summary>The kind a subject belongs to; a bare spot can be danger or a route (a quick second tap, or a plain tap).</summary>
        public static bool Valid(TeamPing kind, TeamPingSubject subject)
        {
            if (kind > TeamPing.Route || subject > TeamPingSubject.Payphone) return false;
            if (subject == TeamPingSubject.Spot) return kind != TeamPing.Equipment;
            if (subject == TeamPingSubject.Diddy) return kind == TeamPing.Danger;
            return subject >= TeamPingSubject.WayOut ? kind == TeamPing.Route : kind == TeamPing.Equipment;
        }

        /// <summary>The marker's words: "DIDDY SPOTTED", the item, the way out, or for a bare spot "DANGER" / "THIS WAY".</summary>
        public static string Label(TeamPing kind, TeamPingSubject subject) => subject switch
        {
            TeamPingSubject.Spot => kind == TeamPing.Danger ? "DANGER" : "THIS WAY",
            TeamPingSubject.Diddy => "DIDDY SPOTTED",
            TeamPingSubject.Bat => "BAT",
            TeamPingSubject.Medkit => "MEDKIT",
            TeamPingSubject.Spatula => "SPATULA",
            TeamPingSubject.CookingOil => "COOKING OIL",
            TeamPingSubject.EnergyDrink => "ENERGY DRINK",
            TeamPingSubject.Helmet => "HELMET",
            TeamPingSubject.Camera => "CAMERA",
            TeamPingSubject.Subpoena => "SUBPOENA",
            TeamPingSubject.AirHorn => "AIR HORN",
            TeamPingSubject.FreezeRay => "FREEZE RAY",
            TeamPingSubject.TimeGun => "TIME GUN",
            TeamPingSubject.Receipt => "EVIDENCE",
            TeamPingSubject.WayOut => "WAY OUT",
            TeamPingSubject.Window => "WINDOW OUT",
            TeamPingSubject.Door => "DOOR",
            TeamPingSubject.Payphone => "STARLINK",
            _ => "PING",
        };

        /// <summary>The line under the HUD when a teammate pings: "MAYA · DIDDY SPOTTED".</summary>
        public static string Notice(string sender, TeamPing kind, TeamPingSubject subject)
        {
            string label = Label(kind, subject);
            return string.IsNullOrEmpty(sender) ? label : $"{sender.ToUpperInvariant()} · {label}";
        }

        /// <summary>Spends one ping from the allowance if there's one left at <paramref name="now"/>.</summary>
        public static bool Spend(ref TeamPingBudget budget, float now)
        {
            if (!budget.started) { budget.started = true; budget.tokens = BurstPings; budget.at = now; }
            if (now > budget.at)
            {
                budget.tokens = Mathf.Min(BurstPings, budget.tokens + (now - budget.at) / RefillSeconds);
                budget.at = now;
            }
            if (budget.tokens < 1f) return false;
            budget.tokens -= 1f;
            return true;
        }
    }
}
