using System.Collections.Generic;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using Unity.Netcode;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// Runs the White Party's D trains on every peer from the timetable (SubwayRules) and the match clock, so they need no
    /// network state: the cars glide in, stop, slide their platform-side doors open, chime, and pull away. Each train
    /// rumbles as it moves and sounds its horn at anyone down on its track; on the host, a moving train throws a guest it
    /// catches on the tracks back up onto the platform (a ragdoll launch) and leaves Diddy stunned on the edge.
    /// </summary>
    [DefaultExecutionOrder(120)]
    public sealed class SubwayTrainPresenter : MonoBehaviour
    {
        /// <summary>Three cars per train, eastbound first; car 0 of each train is its leading car.</summary>
        public Transform[] cars;
        /// <summary>The platform-side door leaves (children of the cars), where they rest shut and how far each slides open.</summary>
        public Transform[] doorLeaves;
        public Vector3[] doorRest, doorSlides;
        public Light[] lights;

        public static SubwayTrainPresenter Active { get; private set; }
        /// <summary>The trains as last placed (index 0 eastbound, 1 westbound).</summary>
        public readonly SubwayRules.Train[] Trains = new SubwayRules.Train[2];
        /// <summary>Test hooks: how many people the trains have thrown off the tracks, horn blasts heard here, boardings and
        /// riders let off.</summary>
        public static int HitsServer, HornsPlayed, BoardingsServer, LetOffsServer;
        private Transform[] _anchors;

        private int[] _leafTrain;
        private readonly AudioSource[] _rumble = new AudioSource[2];
        private readonly float[] _doorsBefore = new float[2];
        private readonly long[] _hornTrip = { long.MinValue, long.MinValue };
        private static AudioClip _rumbleClip, _hornClip, _chimeClip;
        private float _nextHazard;
        private readonly Dictionary<NetworkPlayerCharacter, float> _hitAt = new Dictionary<NetworkPlayerCharacter, float>();

        private void Awake()
        {
            Active = this;
            _leafTrain = new int[doorLeaves != null ? doorLeaves.Length : 0];
            for (int i = 0; i < _leafTrain.Length; i++)
            {
                int car = System.Array.IndexOf(cars, doorLeaves[i].parent);
                _leafTrain[i] = car < 0 ? 0 : car / SubwayRules.Cars;
            }
            BuildClips();
            // Where a rider's camera sits: the middle of each car's floor.
            _anchors = new Transform[cars.Length];
            for (int i = 0; i < cars.Length; i++)
            {
                var anchor = new GameObject("Ride camera anchor").transform;
                anchor.SetParent(cars[i], false); anchor.localPosition = new Vector3(0f, WhitePartyLayout.PlatformY + .05f - WhitePartyLayout.TrackY, 0f);
                _anchors[i] = anchor;
            }
            for (int train = 0; train < 2; train++)
            {
                var host = cars[train * SubwayRules.Cars + 1];
                var source = host.gameObject.AddComponent<AudioSource>();
                source.clip = _rumbleClip; source.loop = true; source.spatialBlend = 1f; source.rolloffMode = AudioRolloffMode.Linear;
                source.minDistance = 4f; source.maxDistance = 70f; source.dopplerLevel = .4f; source.volume = 0f; source.playOnAwake = false;
                _rumble[train] = source;
            }
        }

        private void OnDestroy() { if (Active == this) Active = null; }

        private static double Now()
        {
            var network = NetworkManager.Singleton;
            if (network != null && network.IsListening) return MatchClock.Now(network);
            return Time.timeAsDouble;
        }

        private void Update()
        {
            if (cars == null || cars.Length < SubwayRules.Cars * 2) return;
            double t = Now();
            float master = Audio.AudioManager.Instance != null ? Audio.AudioManager.Instance.masterVolume : .65f;
            for (int train = 0; train < 2; train++)
            {
                int direction = train == 0 ? 1 : -1;
                var state = SubwayRules.At(t, direction);
                Trains[train] = state;
                Place(train, state);
                Sound(train, state, master);
            }
            for (int i = 0; i < doorLeaves.Length; i++)
                if (doorLeaves[i] != null) doorLeaves[i].localPosition = doorRest[i] + doorSlides[i] * Trains[_leafTrain[i]].doors;
            var network = NetworkManager.Singleton;
            if (network != null && network.IsServer && Time.time >= _nextHazard) { _nextHazard = Time.time + .1f; HazardServer(); RidersServer(); }
        }

        private void Place(int train, in SubwayRules.Train state)
        {
            float back = SubwayRules.TrainLength * .5f - SubwayRules.CarLength * .5f;
            var rotation = Quaternion.LookRotation(new Vector3(state.direction, 0f, 0f));
            for (int i = 0; i < SubwayRules.Cars; i++)
            {
                var car = cars[train * SubwayRules.Cars + i];
                if (car == null) continue;
                if (car.gameObject.activeSelf != state.running) car.gameObject.SetActive(state.running);
                if (!state.running) continue;
                float along = back - i * (SubwayRules.CarLength + SubwayRules.CarGap);
                car.SetPositionAndRotation(new Vector3(state.x + state.direction * along, WhitePartyLayout.TrackY, state.z), rotation);
            }
        }

        // The rumble follows the train's speed; the doors chime as they start to close; the horn sounds once a trip at the
        // local player if they're down on this train's track in front of it.
        private void Sound(int train, in SubwayRules.Train state, float master)
        {
            var source = _rumble[train];
            if (source == null) return;
            float speed = Mathf.Abs(state.speed) / SubwayRules.Cruise;
            float target = state.running ? master * (.18f + .82f * speed) : 0f;
            source.volume = Mathf.MoveTowards(source.volume, target, Time.deltaTime * 2f);
            source.pitch = .62f + .55f * speed;
            if (state.running && !source.isPlaying && source.isActiveAndEnabled) source.Play();
            else if (!state.running && source.isPlaying) source.Stop();
            float doors = state.doors;
            if (_doorsBefore[train] >= .99f && doors < .99f && state.phase == SubwayRules.Phase.Dwelling)
                AudioSource.PlayClipAtPoint(_chimeClip, source.transform.position, master * .9f);
            _doorsBefore[train] = doors;
            var local = NetworkPlayerCharacter.LocalPlayer;
            if (local != null && local.IsAlive.Value && _hornTrip[train] != state.trip &&
                local.transform.position.y < WhitePartyLayout.PlatformY - .45f && Mathf.Abs(local.transform.position.z - state.z) < 2.2f &&
                SubwayRules.Approaching(state, local.transform.position, 4f))
            {
                _hornTrip[train] = state.trip; HornsPlayed++;
                float nose = state.x + Mathf.Sign(state.direction) * SubwayRules.TrainLength * .5f;
                AudioSource.PlayClipAtPoint(_hornClip, new Vector3(nose, WhitePartyLayout.TrackY + 2f, state.z), master * 1.2f);
            }
        }

        // Host: anyone down in the trench where a moving train is gets thrown out of its way.
        private void HazardServer()
        {
            foreach (var character in NetworkPlayerCharacter.MechanicsActors)
            {
                if (character == null || !character.IsSpawned || !character.IsAlive.Value || character.IsHidden.Value) continue;
                Vector3 p = character.transform.position;
                if (p.y > WhitePartyLayout.PlatformY - .45f) continue;
                for (int train = 0; train < 2; train++)
                {
                    var state = Trains[train];
                    if (!SubwayRules.Hits(state, p)) continue;
                    if (_hitAt.TryGetValue(character, out float last) && Time.time - last < 2.5f) break;
                    _hitAt[character] = Time.time;
                    // Up and out onto the nearer platform (or catwalk), and along with the train.
                    float side = p.z >= 0f ? 1f : -1f;
                    var ledge = new Vector3(p.x + state.direction * 1.5f, WhitePartyLayout.PlatformY + .05f, side * (WhitePartyLayout.Trench + .9f));
                    if (character.Role.Value == PlayerRole.Survivor)
                    {
                        var away = new Vector3(state.direction * .55f, 0f, side * 1f);
                        if (!character.LaunchServer(away, 6.5f, 8.6f, "HIT BY THE D TRAIN!")) character.TeleportServer(ledge, character.transform.eulerAngles.y);
                    }
                    else
                    {
                        character.TeleportServer(ledge, side > 0 ? 180f : 0f);
                        character.ApplyStunServer(2.6f);
                    }
                    HitsServer++;
                    break;
                }
            }
        }

        public Vector3 CarPosition(int train, int car) => cars[train * SubwayRules.Cars + Mathf.Clamp(car, 0, SubwayRules.Cars - 1)].position;
        public Transform CameraAnchor(int train, int car) => _anchors != null ? _anchors[train * SubwayRules.Cars + Mathf.Clamp(car, 0, SubwayRules.Cars - 1)] : null;

        // Host: riders step off when their train stands at the next station with its doors open (or, if it somehow went
        // without them, onto that station's platform anyway); a rider the match reset un-hid is no longer aboard.
        private void RidersServer()
        {
            foreach (var c in NetworkPlayerCharacter.MechanicsActors)
            {
                if (c == null || !c.IsSpawned || !c.IsRidingTrain) continue;
                if (!c.IsHidden.Value || !c.IsAlive.Value) { c.RidingTrain.Value = -1; continue; }
                int train = Mathf.Clamp(c.RidingTrain.Value, 0, 1);
                var state = Trains[train];
                int destination = state.direction > 0 ? 1 : 0;
                bool arrived = state.running && state.trip == c.RideTripServer && state.phase == SubwayRules.Phase.Dwelling && state.station == destination && state.doors > .85f;
                bool lost = !state.running || state.trip != c.RideTripServer;
                if (!arrived && !lost) continue;
                c.LeaveTrainServer(LetOffPoint(train, c.RideCar.Value, (int)(c.NetworkObjectId % 4), destination, state.direction), state.direction > 0 ? 90f : 270f);
                LetOffsServer++;
            }
        }

        /// <summary>
        /// Host: where a rider who dropped out comes back: the platform of the station their train is heading for (the
        /// car itself may be in the tunnel by then).
        /// </summary>
        public Vector3 RecoverySpot(int train)
        {
            var state = Trains[Mathf.Clamp(train, 0, 1)];
            int destination = state.direction > 0 ? 1 : 0;
            return WhitePartyLayout.Platform(destination, state.direction > 0 ? -1 : 1, 0f) + Vector3.up * .05f;
        }

        // In front of one of the car's doors on the platform, or the platform's middle if those are taken.
        private Vector3 LetOffPoint(int train, int car, int door, int station, int direction)
        {
            var c = cars[train * SubwayRules.Cars + Mathf.Clamp(car, 0, SubwayRules.Cars - 1)];
            float[] doorZ = { -SubwayRules.CarLength * .5f + 2.6f, -1.6f, 1.6f, SubwayRules.CarLength * .5f - 2.6f };
            for (int i = 0; i < 4; i++)
            {
                var local = new Vector3(SubwayRules.CarWidth * .5f + 1f, 0f, doorZ[(door + i) % 4]);
                var p = c.TransformPoint(local); p.y = WhitePartyLayout.PlatformY + .05f;
                if (GameplayPhysics.CanOccupy(p, 1.8f, .38f, null)) return p;
            }
            int side = direction > 0 ? -1 : 1;
            return WhitePartyLayout.Platform(station, side, 0f) + Vector3.up * .05f;
        }

        // ---------------------------------------------------------------- synthesized sounds

        private static void BuildClips()
        {
            const int rate = 22050;
            if (_rumbleClip == null)
            {
                // Two seconds of low brown noise with a wheel-clack every half second, looped.
                var data = new float[rate * 2]; var rng = new System.Random(360);
                float brown = 0f, low = 0f;
                for (int i = 0; i < data.Length; i++)
                {
                    brown = Mathf.Clamp(brown + ((float)rng.NextDouble() * 2f - 1f) * .06f, -1f, 1f) * .998f;
                    low += (brown - low) * .08f;
                    float clack = 0f;
                    int k = i % (rate / 2);
                    if (k < 900) clack = Mathf.Sin(k * .19f) * Mathf.Exp(-k / 140f) * .5f;
                    data[i] = Mathf.Clamp(low * 2.4f + clack, -1f, 1f) * .8f;
                }
                // Fade the seam.
                for (int i = 0; i < 400; i++) { float f = i / 400f; data[i] *= f; data[data.Length - 1 - i] *= f; }
                _rumbleClip = AudioClip.Create("D train rumble", data.Length, 1, rate, false); _rumbleClip.SetData(data, 0);
            }
            // Authored sounds first (Resources/Audio/Train, built by build_redesign_sfx.py); the synthesised ones below are the fallback.
            if (_hornClip == null) _hornClip = Resources.Load<AudioClip>("Audio/Train/TrainHorn");
            if (_chimeClip == null) _chimeClip = Resources.Load<AudioClip>("Audio/Train/DoorChime");
            if (_hornClip == null)
            {
                var data = new float[(int)(rate * 1.1f)];
                for (int i = 0; i < data.Length; i++)
                {
                    float t = i / (float)rate, env = Mathf.Clamp01(t / .05f) * Mathf.Clamp01((1.1f - t) / .2f);
                    float a = Mathf.Sin(2f * Mathf.PI * 311f * t), b = Mathf.Sin(2f * Mathf.PI * 392f * t);
                    float buzz = Mathf.Sign(a) * .25f + Mathf.Sign(b) * .25f + (a + b) * .3f;
                    data[i] = buzz * env * .55f;
                }
                _hornClip = AudioClip.Create("D train horn", data.Length, 1, rate, false); _hornClip.SetData(data, 0);
            }
            if (_chimeClip == null)
            {
                // Bing-bong: the doors are closing.
                var data = new float[(int)(rate * 1.3f)];
                for (int i = 0; i < data.Length; i++)
                {
                    float t = i / (float)rate;
                    float n1 = t < .55f ? Mathf.Sin(2f * Mathf.PI * 784f * t) * Mathf.Exp(-t * 3f) : 0f;
                    float t2 = t - .5f, n2 = t2 > 0f ? Mathf.Sin(2f * Mathf.PI * 622f * t2) * Mathf.Exp(-t2 * 2.4f) : 0f;
                    data[i] = (n1 + n2) * .45f;
                }
                _chimeClip = AudioClip.Create("D train door chime", data.Length, 1, rate, false); _chimeClip.SetData(data, 0);
            }
        }
    }
}
