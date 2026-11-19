using System;

namespace ProjectHollywood.Gameplay
{
    /// <summary>One song a station plays: its Resources path, the name the HUD shows, its length and a loudness trim.</summary>
    public readonly struct RadioTrack
    {
        public readonly string resource, title;
        /// <summary>The clip's length in seconds. CarRadioTests checks it against the clip, so the broadcast maths never drifts from the file.</summary>
        public readonly float seconds;
        /// <summary>Volume trim so every song sits at the same loudness (measured with ffmpeg's ebur128, quietest track = 1).</summary>
        public readonly float gain;
        public RadioTrack(string resource, string title, float seconds, float gain)
        { this.resource = resource; this.title = title; this.seconds = seconds; this.gain = gain; }
    }

    /// <summary>A preset on the dial: its frequency, its name and the songs it loops through.</summary>
    public sealed class RadioStation
    {
        public readonly string dial, name;
        public readonly RadioTrack[] tracks;
        /// <summary>Where this station's broadcast was at server time 0, so two stations never start their songs together.</summary>
        public readonly double offset;
        public readonly double length;
        public RadioStation(string dial, string name, double offset, params RadioTrack[] tracks)
        {
            this.dial = dial; this.name = name; this.offset = offset; this.tracks = tracks;
            double total = 0d;
            foreach (var track in tracks) total += Math.Max(0f, track.seconds);
            length = total;
        }
    }

    /// <summary>
    /// The car radio at a hangout (CarRadio plays it, HangoutVehicle keeps the station). Every station is a live broadcast:
    /// where it is in its playlist comes from the session's server clock alone, so everyone in a car, everyone standing next
    /// to it and every other car on the same station hear the same bar of the same song, and coming back to a station finds
    /// it further on, the way a real radio does. Any rider can change it; it plays only while someone sits in the car.
    /// Pure, so the headless tests can run it.
    /// </summary>
    public static class CarRadioRules
    {
        public const byte Off = 0;

        /// <summary>
        /// The presets. To add a song, put its file in Resources/Audio/Radio (streamed, see CarRadioImportSettings) or reuse a
        /// track already in Resources, and add a line here with its exact length; CarRadioTests fails if the clip is missing or
        /// the length is wrong. The user's own songs (2026-11-18) were level-matched to -14.3 LUFS and had their silent heads
        /// and tails trimmed when they were converted, so their trim is 1.
        /// </summary>
        public static readonly RadioStation[] Stations =
        {
            // The user's 2022 songs.
            new RadioStation("97.9", "THE PULL UP", 0d,
                new RadioTrack("Audio/Radio/no_shows", "no shows", 190.954229f, 1f),
                new RadioTrack("Audio/Radio/who_hurt", "who hurt", 177.539479f, 1f),
                new RadioTrack("Audio/Radio/tap_in", "TAP IN", 110.016229f, 1f),
                new RadioTrack("Audio/Radio/22flex", "22flex", 142.953125f, 1f)),
            // Their August and December songs.
            new RadioStation("103.6", "VELVET ROPE", 211.3d,
                new RadioTrack("Audio/Radio/gotta_be_god", "gotta be god", 153.177042f, 1f),
                new RadioTrack("Audio/Radio/ran_it_up", "Ran It Up", 161.186479f, 1f),
                new RadioTrack("Audio/Radio/nosebleed", "nosebleed", 153.957521f, 1f),
                new RadioTrack("Audio/Radio/bills_paid", "bills paid", 153.400458f, 1f)),
            // The game's own music: the chase theme, the menu beat and the party loop.
            new RadioStation("88.1", "AFTER HOURS", 71.2d,
                new RadioTrack("Audio/Music/ChaseTheme", "Sombras que caminhan", 193.1735f, .912f),
                new RadioTrack("Audio/Music/MenuTheme", "Bouncy Trap Run", 54.07f, .955f),
                new RadioTrack("Audio/Music/PartyLoop", "House Party Mix", 40.851f, 1f)),
        };

        public static int Count => Stations.Length;

        /// <summary>A server ignores changes closer together than this (a held key or a mashed button).</summary>
        public const float TuneCooldownSeconds = .2f;
        /// <summary>A player's speaker and the broadcast clock may disagree by this much before the speaker is moved back in step.</summary>
        public const float SeekTolerance = .3f;
        /// <summary>A speaker gets this many corrections a song; one that can't land where it's asked then just plays on.</summary>
        public const int MaxSeeksPerSong = 3;
        /// <summary>The dead air between stations while the tuner hisses, before the new one fades in.</summary>
        public const float TuningGapSeconds = .14f;

        // How it sounds. Inside your own car it plays through the car's speakers (flat, the very top rolled off); from outside
        // it's the thump through the doors: muffled, and gone a few car lengths down the road.
        public const float InsideVolume = .36f, OutsideVolume = .5f;
        public const float InsideCutoff = 11000f, OutsideCutoff = 850f;
        public const float OutsideMinDistance = 2.5f, OutsideMaxDistance = 28f;
        /// <summary>Beyond this from the car, a listener who isn't in it doesn't keep its song decoding at all.</summary>
        public const float CullDistance = OutsideMaxDistance + 6f;

        public static bool Valid(byte station) => station >= 1 && station <= Count;

        /// <summary>The station for a preset number, or null for OFF (or a number from a newer build).</summary>
        public static RadioStation Station(byte station) => Valid(station) ? Stations[station - 1] : null;

        /// <summary>The next preset round the dial, OFF included: right/next is +1, left/back is -1.</summary>
        public static byte Step(byte station, int step)
        {
            int slots = Count + 1;
            int at = Valid(station) ? station : Off;
            int next = ((at + Math.Sign(step)) % slots + slots) % slots;
            return (byte)next;
        }

        /// <summary>The station a freshly parked car's radio was left on (a 0..1 roll, so the host's random picks it).</summary>
        public static byte StartStation(float roll)
        {
            if (Count == 0) return Off;
            int index = (int)Math.Floor(Clamp01(roll) * Count);
            return (byte)(Math.Min(index, Count - 1) + 1);
        }

        /// <summary>Whether a car's radio makes any sound: someone is in it and it isn't switched off.</summary>
        public static bool Plays(int occupants, byte station) => occupants > 0 && Valid(station);

        /// <summary>Where a station's broadcast is at a moment of server time: which song and how far into it.</summary>
        public static void Locate(RadioStation station, double serverSeconds, out int track, out float seconds)
        {
            track = 0; seconds = 0f;
            if (station == null || station.tracks.Length == 0 || station.length <= 0d) return;
            double at = (serverSeconds + station.offset) % station.length;
            if (at < 0d) at += station.length;
            for (int i = 0; i < station.tracks.Length; i++)
            {
                double length = Math.Max(0f, station.tracks[i].seconds);
                if (at < length || i == station.tracks.Length - 1) { track = i; seconds = (float)Math.Min(at, Math.Max(0d, length - .001d)); return; }
                at -= length;
            }
        }

        /// <summary>
        /// Whether a speaker playing at <paramref name="playing"/> s has wandered too far from the broadcast's
        /// <paramref name="expected"/> s. A song that loops on its own counts the gap the short way round its end.
        /// </summary>
        public static bool NeedsSeek(float playing, float expected, float trackSeconds, bool loops)
        {
            float gap = Math.Abs(playing - expected);
            if (loops && trackSeconds > 0f) gap = Math.Min(gap, trackSeconds - gap);
            return gap > SeekTolerance;
        }

        /// <summary>The station and song as the HUD shows them: "97.9 THE PULL UP · Bouncy Trap Run", or RADIO OFF.</summary>
        public static string NowPlaying(byte station, double serverSeconds)
        {
            var s = Station(station);
            if (s == null) return "RADIO OFF";
            Locate(s, serverSeconds, out int track, out _);
            string title = s.tracks.Length > 0 ? s.tracks[track].title : "";
            return string.IsNullOrEmpty(title) ? $"{s.dial}  {s.name}" : $"{s.dial}  {s.name}  ·  {title}";
        }

        /// <summary>The small line under a touch screen's RADIO button: the frequency, or OFF. Constant strings (the touch HUD compares by reference).</summary>
        public static string ButtonDetail(byte station)
        {
            var s = Station(station);
            return s != null ? s.dial : "OFF";
        }

        private static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;
    }
}
