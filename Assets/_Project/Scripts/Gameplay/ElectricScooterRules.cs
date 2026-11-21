using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// Pure gameplay rules, balance tuning, and per-map high-risk indoor spawn catalog for the rideable
    /// commercial rental Electric Scooter. Faster than Diddy's sprint so it is a genuine escape tool,
    /// with strictly limited battery power so a survivor cannot ride it all match.
    /// </summary>
    public static class ElectricScooterRules
    {
        // Speed tuning (metres/second):
        // Hunter (Diddy) sprint = 5.25 m/s, Survivor run = 6.0 m/s, Sugar Rush = 7.8 m/s.
        // At 9.4 m/s (~21 mph), the scooter decisively outruns Diddy's sprint while staying controllable
        // through house doorways, hallways, porches, and subway stairs.
        public const float RideSpeed = 9.4f;
        public const float ReverseSpeed = 4.2f;
        public const float StrafeScale = 0.50f;
        public const float OilSlowFactor = 0.68f;
        public const float JumpHeight = 0.45f;

        // Battery tuning:
        // 100% battery drains at 5%/s under throttle (~20 seconds of full-speed riding across a match),
        // plus tiny standby drain when mounted idle, and 0% drain when parked.
        public const float BatteryMax = 100f;
        public const float MoveDrainPerSecond = 5.0f;
        public const float IdleDrainPerSecond = 0.35f;
        public const float LowBatteryThreshold = 25f;
        public const float MinChargeToMount = 1.0f;

        // Hangout free-roam tuning: slower drain + gentle recharge while parked so friends can enjoy cruising.
        public const float HangoutDrainScale = 0.22f;
        public const float HangoutParkRechargePerSecond = 10.0f;

        // Physical & door-traversal tuning:
        // Fits comfortably through standard house doorways and rides smoothly down/up porches & stairs.
        public const float MountReach = 2.4f;
        public const float AutoDoorReach = 2.85f;
        public const float AutoDoorCheckSeconds = 0.03f;
        public const float RideStepOffset = 0.48f;
        public const float RideSlopeLimit = 54f;
        public const float DefaultStepOffset = 0.3f;
        public const float DefaultSlopeLimit = 45f;
        public const float GroundStickVelocity = -4.5f;

        // Visual geometry constants matching our widened Blender RentalElectricScooter.glb (1 unit = 1m).
        // Wide deck grip mat spans x = -0.124..+0.124, z = -0.283..+0.245, top surface y = 0.165.
        // Shifting scooter forward by +0.145m centers the rider's pelvis directly between the staggered
        // front/rear deck feet (leaving crisp clearance behind the front battery pack) and puts the
        // widened 61 cm grips at natural athletic bent-elbow reach (~44 cm).
        public const float WheelRadius = 0.128f;
        public const float DeckTopHeight = 0.165f;
        public const float RiderForwardOffset = 0.145f;
        public const float MaxSteerDegrees = 24f;
        public const float MaxPitchDegrees = 34f;
        public const float BellCooldownSeconds = 0.45f;
        public const string VisualResourcePath = "Vehicles/RentalElectricScooter";

        public readonly struct SpawnSpot
        {
            public readonly string label;
            public readonly Vector3 position;
            public readonly float yaw;

            public SpawnSpot(string label, Vector3 position, float yaw = 0f)
            {
                this.label = label;
                this.position = position;
                this.yaw = yaw;
            }
        }

        /// <summary>True when the battery still has enough charge to mount and ride.</summary>
        public static bool HasCharge(float battery) => battery >= MinChargeToMount;

        /// <summary>Compute target planar scooter speed (m/s) from normalized stick input and oil slow state.</summary>
        public static float SpeedForInput(Vector2 move, bool oilSlowed)
        {
            float baseSpeed = move.y < -0.15f ? ReverseSpeed : RideSpeed;
            if (oilSlowed) baseSpeed *= OilSlowFactor;
            return baseSpeed;
        }

        /// <summary>Compute planar velocity in world space from character transform basis and input.</summary>
        public static Vector3 PlanarVelocity(Vector3 right, Vector3 forward, Vector2 move, bool oilSlowed)
        {
            if (move.sqrMagnitude < 0.0004f) return Vector3.zero;
            Vector2 shaped = new Vector2(move.x * StrafeScale, move.y);
            if (shaped.sqrMagnitude > 1f) shaped.Normalize();
            float speed = SpeedForInput(move, oilSlowed);
            return (right * shaped.x + forward * shaped.y) * speed;
        }

        /// <summary>
        /// Pure swimming-pool / water-edge blocker for electric scooters: prevents driving into OR jumping over
        /// a water bounds footprint while smoothly sliding along dry pool coping and always allowing backing away.
        /// </summary>
        public static Vector3 BlockWaterVelocity(Bounds area, float waterline, Vector3 pos, Vector3 forward, Vector3 velocity, float dt, out bool blocked)
        {
            blocked = false;
            Vector3 planar = new Vector3(velocity.x, 0f, velocity.z);
            if (planar.sqrMagnitude < 1e-6f) return velocity;

            float step = Mathf.Max(dt, 0.02f);
            Vector3 dir = planar.normalized;
            Vector3 next = pos + planar * step;
            Vector3 lookAhead = pos + dir * Mathf.Max(planar.magnitude * step * 1.5f, 0.25f);

            if (!SwimWater.ScooterTouchesBounds(area, waterline, pos, forward) &&
                !SwimWater.ScooterTouchesBounds(area, waterline, next, forward) &&
                !SwimWater.ScooterTouchesBounds(area, waterline, lookAhead, forward))
            {
                return velocity;
            }

            Vector3 outward = SwimWater.OutwardNormal(area, pos);
            float inwardSpeed = Vector3.Dot(planar, -outward);
            if (inwardSpeed <= 0.001f)
            {
                // Moving away from or strictly parallel to the pool coping — never trap the rider!
                return velocity;
            }

            blocked = true;
            // Slide smoothly along the dry pool coping by removing only the component pushing into the water.
            Vector3 slid = planar + outward * inwardSpeed;
            if (slid.sqrMagnitude > 1e-5f)
            {
                Vector3 slidNext = pos + slid * step;
                if (SwimWater.ScooterTouchesBounds(area, waterline, slidNext, forward) &&
                    Vector3.Dot(slidNext - pos, -outward) > 0f)
                {
                    slid = Vector3.zero;
                }
            }
            return new Vector3(slid.x, velocity.y, slid.z);
        }

        /// <summary>Filters scooter velocity against every active SwimWater volume in the scene.</summary>
        public static Vector3 BlockAllWaterVelocity(Vector3 pos, Vector3 forward, Vector3 velocity, float dt, out bool blocked)
        {
            blocked = false;
            var waters = SwimWater.AllWaters;
            for (int i = 0; i < waters.Count; i++)
            {
                var w = waters[i];
                if (w == null) continue;
                velocity = BlockWaterVelocity(w.Area, w.waterline, pos, forward, velocity, dt, out bool hit);
                blocked |= hit;
            }
            return velocity;
        }

        /// <summary>Advance battery charge while mounted. Returns remaining battery in [0, BatteryMax].</summary>
        public static float DrainBattery(float currentBattery, bool moving, float dt, bool hangoutMode)
        {
            if (dt <= 0f || currentBattery <= 0f) return Mathf.Max(0f, currentBattery);
            float rate = moving ? MoveDrainPerSecond : IdleDrainPerSecond;
            if (hangoutMode) rate *= HangoutDrainScale;
            return Mathf.Clamp(currentBattery - rate * dt, 0f, BatteryMax);
        }

        /// <summary>Advance battery while parked (no recharge in competitive matches; gentle recharge in Hangout).</summary>
        public static float ParkBattery(float currentBattery, float dt, bool hangoutMode)
        {
            if (!hangoutMode || dt <= 0f) return Mathf.Clamp(currentBattery, 0f, BatteryMax);
            return Mathf.Clamp(currentBattery + HangoutParkRechargePerSecond * dt, 0f, BatteryMax);
        }

        public static int BatteryPercentInt(float battery) => Mathf.Clamp(Mathf.CeilToInt(battery), 0, 100);

        public static int SpeedMph(float metresPerSecond) => Mathf.Clamp(Mathf.RoundToInt(Mathf.Abs(metresPerSecond) * 2.23694f), 0, 35);

        public static string ParkedPrompt(float battery, bool canRide)
        {
            int pct = BatteryPercentInt(battery);
            if (!canRide) return $"Electric Scooter ({pct}%) — Survivors only";
            if (!HasCharge(battery)) return "Electric Scooter — Battery Dead (0%)";
            return $"[F] Ride Electric Scooter ({pct}% battery)";
        }

        public static string RidingPrompt(float battery)
        {
            int pct = BatteryPercentInt(battery);
            return $"[F] Hop Off Scooter ({pct}%)";
        }

        /// <summary>
        /// High-risk indoor spawn candidates for each playable level.
        /// - DetroitNeighborhood: inside THE MANSION (ground floor rooms leading to mansion doors)
        /// - FreakwoodHills (LA): inside THE CHATEAU mansion (ground floor rooms onto terrace/grand stair)
        /// - WhiteParty (NYC): down inside the SUBWAY stations (BABY OIL AV / PARTY PL platforms)
        /// - CristalLake: inside THE LODGE (popular main building with front porch onto party lawn) & Boathouse
        /// - AfterParty: inside THE PARTY HOUSE & HEXLEAF DISPENSARY
        /// - HangoutWorld: Four Corners hub
        /// </summary>
        public static SpawnSpot[] SpawnSpots(string scene)
        {
            switch (scene)
            {
                case MapLandmarks.Scene: // DetroitNeighborhood
                    return new[]
                    {
                        new SpawnSpot("THE MANSION ARCADE", new Vector3(-18.5f, 0.3f, 108.5f), 90f),
                        new SpawnSpot("THE MANSION LOUNGE", new Vector3(-20.5f, 0.3f, 122.0f), 180f),
                        new SpawnSpot("THE MANSION KITCHEN", new Vector3(21.0f, 0.3f, 115.5f), 270f),
                        new SpawnSpot("THE MANSION GYM", new Vector3(12.0f, 0.3f, 146.5f), 180f),
                    };

                case FreakwoodHillsLayout.Scene: // Los Angeles mansion level
                    return new[]
                    {
                        new SpawnSpot("THE CHATEAU GRAND HALL", FreakwoodHillsLayout.Chateau(3.0f, FreakwoodHillsLayout.Podium, 4.5f), 180f),
                        new SpawnSpot("THE CHATEAU SALON", FreakwoodHillsLayout.Chateau(13.0f, FreakwoodHillsLayout.Podium, 5.5f), 180f),
                        new SpawnSpot("THE CHATEAU BALLROOM", FreakwoodHillsLayout.Chateau(-13.0f, FreakwoodHillsLayout.Podium, 5.5f), 180f),
                        new SpawnSpot("THE CHATEAU LIBRARY", FreakwoodHillsLayout.Chateau(-12.5f, FreakwoodHillsLayout.Podium, 16.5f), 90f),
                    };

                case WhitePartyLayout.Scene: // New York level (Subway + Townhouse fallback)
                    return new[]
                    {
                        new SpawnSpot("BABY OIL AV SUBWAY", WhitePartyLayout.Platform(0, 1, -4.0f, 2.3f), 90f),
                        new SpawnSpot("BABY OIL AV SUBWAY", WhitePartyLayout.Platform(0, -1, 3.0f, 2.3f), 90f),
                        new SpawnSpot("PARTY PL SUBWAY", WhitePartyLayout.Platform(1, -1, -4.0f, 2.3f), 270f),
                        new SpawnSpot("PARTY PL SUBWAY", WhitePartyLayout.Platform(1, 1, 3.0f, 2.3f), 270f),
                        new SpawnSpot("DIDDY'S TOWNHOUSE", new Vector3(35.0f, WhitePartyLayout.TownhouseGround, 16.5f), 180f),
                    };

                case CristalLakeLayout.Scene: // Cristal Lake (popular Lodge + Boathouse)
                    return new[]
                    {
                        new SpawnSpot("THE LODGE GREAT ROOM", new Vector3(-2.5f, CristalLakeLayout.LodgeFloor, 72.5f), 180f),
                        new SpawnSpot("THE LODGE", new Vector3(3.0f, CristalLakeLayout.LodgeFloor, 73.5f), 180f),
                        new SpawnSpot("THE LODGE KITCHEN", new Vector3(9.0f, CristalLakeLayout.LodgeFloor, 75.5f), 270f),
                        new SpawnSpot("THE BOATHOUSE", new Vector3(5.0f, CristalLakeLayout.BoathouseFloor, -46.0f), 0f),
                    };

                case AfterPartyLayout.Scene: // After-Party (Party House + HexLeaf Dispensary)
                    return new[]
                    {
                        new SpawnSpot("THE PARTY HOUSE", new Vector3(21.0f, 0.3f, -17.5f), 270f),
                        new SpawnSpot("HEXLEAF SALES FLOOR", AfterPartyLayout.Dispensary(-15.5f, 0f, -9.5f), 180f),
                        new SpawnSpot("HEXLEAF LOBBY", AfterPartyLayout.Dispensary(-5.0f, 0f, -4.0f), 180f),
                    };

                case HangoutWorldLayout.Scene: // Open World Hub
                    return new[]
                    {
                        new SpawnSpot("FOUR CORNERS", new Vector3(13.0f, 0f, 13.0f), 225f),
                        new SpawnSpot("FOUR CORNERS", new Vector3(-13.0f, 0f, 13.0f), 135f),
                    };

                default:
                    return System.Array.Empty<SpawnSpot>();
            }
        }
    }
}
