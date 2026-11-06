using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// Reach and aim rules shared by the server's hit checks, the owner's movement prediction and the HUD: the axe lunge,
    /// the melee active window, oil-gun aim (shots go where the crosshair is, with a little assist) and the oil bottle's arc.
    /// </summary>
    public static class CombatAimRules
    {
        // Diddy drives forward through the axe wind-up, a committed lunge, so a swing can land on a guest running away
        // (they outrun his sprint). Steering is limited while lunging.
        public const float AxeLungeSpeed = 7.4f, AxeLungeEnds = CombatTimeline.AxeContact + .04f, LungeSideControl = .35f;
        public const float AxeLungeReach = AxeLungeSpeed * AxeLungeEnds;
        // The blade stays live for a moment after contact instead of a single instant, for the axe, bat and spatula alike.
        public const float MeleeActiveWindow = .14f;
        public const int MeleeActiveChecks = 3;
        // A player's swing pressed this long before the last one is over is kept and goes the moment it can.
        public const float AttackBufferSeconds = .3f;
        // Bots start the swing from here and let the lunge carry them in.
        public const float BotSwingDistance = 2.9f;
        // ...unless his last swings whiffed: then he gets this close first.
        public const float BotCloseSwingDistance = 1.6f;

        public static bool Lunging(CharacterAction kind, float elapsed) => kind == CharacterAction.Axe && elapsed >= 0f && elapsed < AxeLungeEnds;

        /// <summary>Lunge velocity in local space (x right, y forward) from the stick and the walking speed.</summary>
        public static Vector2 LungeMove(Vector2 move, float speed, float factor) =>
            new Vector2(move.x * speed * LungeSideControl, Mathf.Max(move.y * speed, AxeLungeSpeed * factor));

        // Oil gun: a near miss within this lateral distance of the shot still lands (wider further out).
        public const float OilAssistBoost = 1.05f;
        public const float OilAssistBase = .25f * OilAssistBoost, OilAssistPerMetre = .022f * OilAssistBoost, OilAssistMax = .6f * OilAssistBoost;
        // Aim may lead the body by this much: the body turns with the camera, the muzzle turns a little further.
        public const float MaxAimYawOffset = 25f, MinPitch = -25f, MaxPitch = 60f;

        // On a controller or a touch screen (2026-11-04: the user, on a pad and on the tablet, struggled to land it; asked for
        // only a slight help): the band is a little wider, about 15 cm more at 10 m. Both bands receive the same five percent relative boost.
        public const float PadAssistBase = .34f * OilAssistBoost, PadAssistPerMetre = .028f * OilAssistBoost, PadAssistMax = .75f * OilAssistBoost;

        public static float OilAssistRadius(float along) => Mathf.Min(OilAssistMax, OilAssistBase + OilAssistPerMetre * Mathf.Max(0f, along));

        public static float OilAssistRadius(float along, bool padAim) => !padAim ? OilAssistRadius(along) :
            Mathf.Min(PadAssistMax, PadAssistBase + PadAssistPerMetre * Mathf.Max(0f, along));

        /// <summary>
        /// How far <paramref name="point"/> sits to the side of a shot (and how far along it), when it is in front of the
        /// muzzle and no further than <paramref name="maxAlong"/>.
        /// </summary>
        public static bool AlongShot(Vector3 origin, Vector3 direction, Vector3 point, float maxAlong, out float along, out float lateral)
        {
            direction.Normalize();
            Vector3 offset = point - origin;
            along = Vector3.Dot(offset, direction);
            lateral = (offset - direction * along).magnitude;
            return along > .3f && along <= maxAlong;
        }

        public static bool WithinOilAssist(Vector3 origin, Vector3 direction, Vector3 point, float maxAlong, out float lateral) =>
            WithinOilAssist(origin, direction, point, maxAlong, false, out lateral);

        public static bool WithinOilAssist(Vector3 origin, Vector3 direction, Vector3 point, float maxAlong, bool padAim, out float lateral) =>
            AlongShot(origin, direction, point, maxAlong, out float along, out lateral) && lateral <= OilAssistRadius(along, padAim);

        // Touch screens: the oil gun locks onto a guest anywhere the muzzle can turn to (a little inside MaxAimYawOffset,
        // since the body may still be turning when the shot leaves), so a tablet player only points roughly at them.
        public const float TouchLockYaw = 22f * OilAssistBoost;

        /// <summary>
        /// Whether a touch player's oil gun locks onto <paramref name="chest"/>, and how good a pick it is (lower is better:
        /// nearest the centre of the aim first, then nearest).
        /// </summary>
        public static bool TouchLock(float bodyYaw, Vector3 eye, Vector3 chest, float range, out float score)
        {
            score = float.MaxValue;
            Vector3 delta = chest - eye;
            float flat = new Vector2(delta.x, delta.z).magnitude;
            if (flat < .3f || delta.magnitude > range) return false;
            float yaw = Mathf.Abs(Mathf.DeltaAngle(bodyYaw, Mathf.Atan2(delta.x, delta.z) * Mathf.Rad2Deg));
            float pitch = -Mathf.Atan2(delta.y, flat) * Mathf.Rad2Deg;
            if (yaw > TouchLockYaw || pitch < MinPitch || pitch > MaxPitch) return false;
            score = yaw / TouchLockYaw + .5f * delta.magnitude / range;
            return true;
        }

        /// <summary>
        /// The yaw (relative to the body) and pitch that point the muzzle at <paramref name="aim"/>, clamped to what the body
        /// can cover. Pitch is positive looking down, like the camera's.
        /// </summary>
        public static void AimAngles(float bodyYaw, Vector3 origin, Vector3 aim, out float yawOffset, out float pitch)
        {
            Vector3 delta = aim - origin;
            float flat = new Vector2(delta.x, delta.z).magnitude;
            yawOffset = flat > .01f ? Mathf.Clamp(Mathf.DeltaAngle(bodyYaw, Mathf.Atan2(delta.x, delta.z) * Mathf.Rad2Deg), -MaxAimYawOffset, MaxAimYawOffset) : 0f;
            pitch = Mathf.Clamp(-Mathf.Atan2(delta.y, Mathf.Max(flat, .01f)) * Mathf.Rad2Deg, MinPitch, MaxPitch);
        }

        // Oil bottle: the same gravity BabyOilProjectile flies under, so the preview and the throw agree.
        public const float BottleGravity = 15.5f, BottleMaxThrow = 32f;

        public static Vector3 BottleLaunchPoint(Vector3 feet, Vector3 forward) => feet + Vector3.up * 1.45f + forward * .7f;

        /// <summary>
        /// The low-arc launch velocity at <paramref name="speed"/> that lands on <paramref name="target"/>. Out of reach,
        /// the furthest throw toward it (45 degrees). Returns false when the target was out of reach.
        /// </summary>
        public static bool BottleLaunch(Vector3 from, Vector3 target, float speed, float gravity, out Vector3 velocity)
        {
            Vector3 delta = target - from;
            Vector3 flat = new Vector3(delta.x, 0f, delta.z);
            float d = flat.magnitude, h = delta.y, v2 = speed * speed;
            Vector3 heading = d > .01f ? flat / d : Vector3.forward;
            if (d < .05f) { velocity = Vector3.down * speed; return true; }
            float disc = v2 * v2 - gravity * (gravity * d * d + 2f * h * v2);
            bool reachable = disc >= 0f;
            float angle = reachable ? Mathf.Atan((v2 - Mathf.Sqrt(disc)) / (gravity * d)) : Mathf.PI / 4f;
            velocity = heading * (Mathf.Cos(angle) * speed) + Vector3.up * (Mathf.Sin(angle) * speed);
            return reachable;
        }

        /// <summary>Position of a thrown bottle after <paramref name="t"/> seconds of flight.</summary>
        public static Vector3 BottleAt(Vector3 from, Vector3 velocity, float gravity, float t) =>
            from + velocity * t + Vector3.down * (.5f * gravity * t * t);
    }
}
