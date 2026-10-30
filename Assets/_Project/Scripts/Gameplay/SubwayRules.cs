using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// The White Party's D train: a timetable every peer computes from the shared match clock, so the trains need no
    /// network state of their own. Eastbound trains run on the south track and westbound on the north one (trains keep
    /// right). Each one comes in from the dark beyond the fence, stops at BABY OIL AV, runs the tunnel under the Blvd,
    /// stops at PARTY PL and leaves the other way. A moving train flattens anyone down on its tracks.
    /// </summary>
    public static class SubwayRules
    {
        // Trains and track.
        public const int Cars = 3;
        public const float CarLength = 14f, CarGap = .8f, CarWidth = 3f, CarHeight = 3.55f;
        public static float TrainLength => Cars * CarLength + (Cars - 1) * CarGap;
        public const float Cruise = 14f, Accel = 1.6f;
        /// <summary>Seconds a train waits at a platform; its doors are open for most of it.</summary>
        public const float Dwell = 9f, DoorsOpenAfter = 1f, DoorsCloseBefore = 1.5f;
        /// <summary>Seconds of full speed in the dark before the first stop and after the last.</summary>
        public const float DarkCruise = 4f;
        /// <summary>A train each way this often (seconds); westbound runs half a period behind eastbound.</summary>
        public const float Period = 70f;

        /// <summary>The two stops along the line (x of the train's middle when it stands at the platform).</summary>
        public static float WestStop => -WhitePartyLayout.StationX;
        public static float EastStop => WhitePartyLayout.StationX;

        static float BrakeDistance => Cruise * Cruise / (2f * Accel);
        static float BrakeTime => Cruise / Accel;
        static float Between => EastStop - WestStop;
        /// <summary>Station to station: speeding up and braking with no cruise (the stations are close).</summary>
        static float HopTime => 2f * Mathf.Sqrt(Between / Accel);
        /// <summary>One train from appearing in the dark to vanishing at the other end.</summary>
        public static float TripTime => 2f * (DarkCruise + BrakeTime + Dwell) + HopTime;

        public enum Phase : byte { None, Arriving, Dwelling, Hopping, Leaving }

        public struct Train
        {
            public bool running;
            /// <summary>+1 eastbound (south track), -1 westbound (north track).</summary>
            public int direction;
            /// <summary>The middle of the train along the line, its speed (m/s, signed with the direction) and the track's z.</summary>
            public float x, speed, z;
            public Phase phase;
            /// <summary>0 at BABY OIL AV, 1 at PARTY PL while it stands at a platform; -1 otherwise.</summary>
            public int station;
            /// <summary>0..1 how open the doors are (they slide over half a second).</summary>
            public float doors;
            /// <summary>Seconds into this train's trip, and the trip's number (which train this is).</summary>
            public float tripTime; public long trip;
        }

        /// <summary>The train on one track at match time <paramref name="t"/>.</summary>
        public static Train At(double t, int direction)
        {
            double offset = direction > 0 ? 0.0 : Period * .5;
            double since = t - offset;
            long trip = (long)System.Math.Floor(since / Period);
            float local = (float)(since - trip * (double)Period);
            var train = new Train { direction = direction, z = direction > 0 ? -WhitePartyLayout.TrackZ : WhitePartyLayout.TrackZ, station = -1, tripTime = local, trip = trip };
            if (local >= TripTime) { train.phase = Phase.None; train.x = direction * 1000f; return train; }
            train.running = true;
            // Along the line in the train's own direction: s (= x * direction) runs from the far dark to past the far stop.
            float firstStop = direction > 0 ? WestStop : -EastStop;
            float secondStop = firstStop + Between;
            float s, v;
            float tA = DarkCruise, tB = tA + BrakeTime, tC = tB + Dwell, tD = tC + HopTime, tE = tD + Dwell, tF = tE + BrakeTime;
            if (local < tA) { s = firstStop - BrakeDistance - Cruise * (tA - local); v = Cruise; train.phase = Phase.Arriving; }
            else if (local < tB)
            {
                float u = local - tA;
                s = firstStop - BrakeDistance + Cruise * u - .5f * Accel * u * u; v = Cruise - Accel * u; train.phase = Phase.Arriving;
            }
            else if (local < tC) { s = firstStop; v = 0f; train.phase = Phase.Dwelling; train.station = direction > 0 ? 0 : 1; train.doors = Doors(local - tB); }
            else if (local < tD)
            {
                float u = local - tC, half = HopTime * .5f;
                if (u < half) { s = firstStop + .5f * Accel * u * u; v = Accel * u; }
                else { float w = HopTime - u; s = secondStop - .5f * Accel * w * w; v = Accel * w; }
                train.phase = Phase.Hopping;
            }
            else if (local < tE) { s = secondStop; v = 0f; train.phase = Phase.Dwelling; train.station = direction > 0 ? 1 : 0; train.doors = Doors(local - tD); }
            else if (local < tF) { float u = local - tE; s = secondStop + .5f * Accel * u * u; v = Accel * u; train.phase = Phase.Leaving; }
            else { float u = local - tF; s = secondStop + BrakeDistance + Cruise * u; v = Cruise; train.phase = Phase.Leaving; }
            train.x = s * direction;
            train.speed = v * direction;
            return train;
        }

        static float Doors(float intoDwell)
        {
            float open = Mathf.Clamp01((intoDwell - DoorsOpenAfter) / .5f);
            float close = Mathf.Clamp01((Dwell - DoorsCloseBefore - intoDwell) / .5f);
            return Mathf.Min(open, close);
        }

        /// <summary>Is this train standing at the first stop of its run with its doors open, so people can get on? (At the
        /// last stop the doors only let people off: the train runs on out of the map.)</summary>
        public static bool CanBoard(in Train train) =>
            train.running && train.phase == Phase.Dwelling && train.doors > .85f && train.station == (train.direction > 0 ? 0 : 1);

        /// <summary>Where a train people can board goes next (0 BABY OIL AV, 1 PARTY PL), or -1.</summary>
        public static int NextStation(in Train train) => CanBoard(train) ? (train.direction > 0 ? 1 : 0) : -1;

        /// <summary>Seconds until the next train on this track stops at <paramref name="station"/> (0 west, 1 east).</summary>
        public static float NextArrival(double t, int direction, int station)
        {
            float atStop = DarkCruise + BrakeTime + ((direction > 0) == (station == 0) ? 0f : Dwell + HopTime);
            double offset = direction > 0 ? 0.0 : Period * .5;
            double since = t - offset - atStop;
            double next = System.Math.Ceiling(since / Period) * Period;
            return (float)(next - since);
        }

        /// <summary>Is a moving train on top of this point? (Down in the trench, on the train's track, within its length.)</summary>
        public static bool Hits(in Train train, Vector3 p)
        {
            if (!train.running || Mathf.Abs(train.speed) < .4f) return false;
            if (p.y > WhitePartyLayout.PlatformY - .45f) return false;
            if (Mathf.Abs(p.z - train.z) > CarWidth * .5f + .45f) return false;
            return Mathf.Abs(p.x - train.x) < TrainLength * .5f + .6f;
        }

        /// <summary>Is the train's nose about to reach this point? (A warning a few seconds out.)</summary>
        public static bool Approaching(in Train train, Vector3 p, float seconds)
        {
            if (!train.running || Mathf.Abs(train.speed) < .4f) return false;
            float nose = train.x + Mathf.Sign(train.speed) * TrainLength * .5f;
            float ahead = (p.x - nose) * Mathf.Sign(train.speed);
            return ahead > 0f && ahead < Mathf.Abs(train.speed) * seconds + 2f;
        }
    }
}
