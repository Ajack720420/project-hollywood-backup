using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using Unity.Netcode;
using UnityEngine;

namespace ProjectHollywood.Interaction
{
    /// <summary>
    /// The camp generator (GeneratorRules): Diddy pulls the breaker and the camp goes dark; a guest cranks it back to life, and
    /// every pull of the cord carries across the camp. Host-authoritative: the power, when the backup comes on, when Diddy can
    /// cut it again and the restart's progress are replicated, and every peer mirrors the power into GeneratorRules.PowerOut
    /// (the lights, the music, the guests' pace in the dark all read that). One per scene; only Cristal Lake has one.
    /// </summary>
    public sealed class GeneratorInteractable : NetworkBehaviour, IInteractable, IInteractionAvailability
    {
        public static GeneratorInteractable Instance { get; private set; }

        public NetworkVariable<bool> PowerOutNet = new NetworkVariable<bool>(false);
        public NetworkVariable<double> PowerBackAt = new NetworkVariable<double>(0);
        public NetworkVariable<double> ReadyAt = new NetworkVariable<double>(0);
        public NetworkVariable<float> Progress = new NetworkVariable<float>(0f);
        public NetworkVariable<ulong> Cranker = new NetworkVariable<ulong>(ulong.MaxValue);

        [Tooltip("Where a player stands to use it (in front of the control panel).")]
        public Transform usePoint;
        [Tooltip("The engine's hum while it runs (this object's AudioSource is made at run time).")]
        public float humRange = 26f;

        private bool _wasPlaying;
        private AudioSource _hum;

        public Vector3 UsePoint => usePoint ? usePoint.position : transform.position;
        double Now => IsSpawned && NetworkManager != null ? MatchClock.Now(NetworkManager) : Time.timeAsDouble;
        public bool PowerOut => IsSpawned && PowerOutNet.Value;
        public float BackIn => PowerOut ? Mathf.Max(0f, (float)(PowerBackAt.Value - Now)) : 0f;
        public float ReadyIn => Mathf.Max(0f, (float)(ReadyAt.Value - Now));

        private void Awake() => Instance = this;

        public override void OnDestroy()
        {
            if (Instance == this) { Instance = null; GeneratorRules.PowerOut = false; }
            base.OnDestroy();
        }

        public override void OnNetworkDespawn()
        {
            GeneratorRules.PowerOut = false;
            base.OnNetworkDespawn();
        }

        private static bool Live(out MatchStateNetwork match)
        {
            match = MatchStateNetwork.Instance;
            return match != null && match.IsSpawned && match.Phase.Value == MatchPhase.Playing && !match.IsHangout && match.Raid.Value == RaidStage.None;
        }

        private bool Near(NetworkPlayerCharacter player) =>
            player != null && Vector3.Distance(player.transform.position, UsePoint) <= GeneratorRules.UseRange &&
            Mathf.Abs(player.transform.position.y - UsePoint.y) < 1.5f;

        /// <summary>Can Diddy pull the breaker right now (no range check)?</summary>
        public bool CanCutNow => Live(out _) && !PowerOut && ReadyIn <= 0f;

        public bool HasAvailableAction(NetworkPlayerCharacter player) =>
            player != null && (player.Role.Value == PlayerRole.Hunter ? CanCutNow : PowerOut && Cranker.Value == ulong.MaxValue);

        public string GetPromptText(NetworkPlayerCharacter player)
        {
            if (player == null || !Live(out _)) return string.Empty;
            if (player.Role.Value == PlayerRole.Hunter) return GeneratorRules.DiddyPrompt(PowerOut, BackIn, ReadyIn, CanCutNow);
            if (player.Role.Value != PlayerRole.Survivor) return string.Empty;
            bool mine = Cranker.Value == player.NetworkObjectId;
            return GeneratorRules.GuestPrompt(PowerOut, Progress.Value, mine, !mine && Cranker.Value != ulong.MaxValue);
        }

        public bool CanInteract(NetworkPlayerCharacter player) =>
            player != null && player.IsAlive.Value && !player.IsHidden.Value && !player.IsStunned.Value && Near(player) &&
            (player.Role.Value == PlayerRole.Hunter || (player.Role.Value == PlayerRole.Survivor && !player.IsDealt && PowerOut));

        public void InteractServer(NetworkPlayerCharacter player)
        {
            if (!IsServer || player == null || !player.CanActServer || !CanInteract(player) || !Live(out var match)) return;
            if (player.Role.Value == PlayerRole.Hunter)
            {
                if (!CanCutNow) return;
                PowerOutNet.Value = true;
                PowerBackAt.Value = Now + GeneratorRules.MaxOutSeconds;
                Progress.Value = 0f; Cranker.Value = ulong.MaxValue;
                player.ItemNoticeRpc("YOU CUT THE POWER. THEY'RE SLOW IN THE DARK.");
                player.PresentInteractionServer(InteractionKind.Pickup);
                match.AnnounceEventServer(GeneratorRules.CutLine);
                BreakerRpc(false);
                SessionController.Instance?.WriteTelemetry($"GENERATOR_CUT by={player.PlayerNameNet.Value}");
                return;
            }
            if (!PowerOut || (Cranker.Value != ulong.MaxValue && Cranker.Value != player.NetworkObjectId)) return;
            Cranker.Value = player.NetworkObjectId;
            player.PresentInteractionServer(InteractionKind.Pickup);
        }

        private void Update()
        {
            GeneratorRules.PowerOut = PowerOut;
            Hum();
            if (!IsServer || !IsSpawned) return;
            bool live = Live(out var match);
            if (live && !_wasPlaying && ReadyAt.Value <= Now) ReadyAt.Value = Now + GeneratorRules.FirstCutAfterSeconds;
            _wasPlaying = live;
            if (!PowerOutNet.Value) { if (Progress.Value != 0f) Progress.Value = 0f; return; }
            // The match moved on (the raid, the end, the menu): the lights come back on with it.
            if (!live) { RestoreServer(null, announce: false); return; }
            if (Now >= PowerBackAt.Value) { RestoreServer(null, announce: true); return; }
            var cranker = CrankerCharacter();
            bool cranking = cranker != null && cranker.CanActServer && cranker.Role.Value == PlayerRole.Survivor && !cranker.IsHidden.Value && Near(cranker);
            if (cranker != null && !cranking) Cranker.Value = ulong.MaxValue;
            float before = Progress.Value, now = GeneratorRules.Progress(before, Time.deltaTime, cranking);
            if (now != before) Progress.Value = now;
            if (cranking && GeneratorRules.CrankBeat(before, now))
            {
                match.HeardNoiseServer(UsePoint, GeneratorRules.CrankNoiseRange);
                CrankRpc(now);
            }
            if (now >= 1f) RestoreServer(cranker, announce: true);
        }

        private NetworkPlayerCharacter CrankerCharacter()
        {
            ulong id = Cranker.Value;
            if (id == ulong.MaxValue || NetworkManager == null || NetworkManager.SpawnManager == null) return null;
            return NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(id, out var obj) ? obj.GetComponent<NetworkPlayerCharacter>() : null;
        }

        private void RestoreServer(NetworkPlayerCharacter by, bool announce)
        {
            PowerOutNet.Value = false;
            Progress.Value = 0f; Cranker.Value = ulong.MaxValue;
            ReadyAt.Value = Now + GeneratorRules.CooldownSeconds;
            if (!announce) return;
            MatchStateNetwork.Instance?.AnnounceEventServer(GeneratorRules.BackLine(by != null ? by.PlayerNameNet.Value.ToString() : null));
            BreakerRpc(true);
            SessionController.Instance?.WriteTelemetry($"GENERATOR_BACK by={(by != null ? by.PlayerNameNet.Value.ToString() : "backup")}");
        }

        /// <summary>Server, tests and tools: put the power back as it was at the start (no announcement).</summary>
        public void ResetServer()
        {
            if (!IsServer) return;
            PowerOutNet.Value = false; Progress.Value = 0f; Cranker.Value = ulong.MaxValue; ReadyAt.Value = 0;
        }

        // ------------------------------------------------------------------ sound

        [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
        private void BreakerRpc(bool on)
        {
            PlayAt(on ? StartClip : StopClip, 40f, .9f);
        }

        // A pull of the cord, everywhere it can be heard; Diddy gets a marker on the shed.
        [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
        private void CrankRpc(float progress)
        {
            PlayAt(CrankClip, GeneratorRules.CrankNoiseRange, .85f + progress * .3f);
            var local = NetworkPlayerCharacter.LocalPlayer;
            if (local != null && (local.Role.Value == PlayerRole.Hunter || local.IsTraitor.Value))
                PartyEventPresenter.Pings.Add(new PartyEventPresenter.EventPing { at = UsePoint + Vector3.up * 2.4f, label = "GENERATOR", color = new Color(.55f, .62f, 1f), until = Time.time + 2.5f, forDiddy = true });
        }

        private void PlayAt(AudioClip clip, float range, float volume)
        {
            if (clip == null || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            var go = new GameObject("Generator sound"); go.transform.position = UsePoint + Vector3.up;
            var source = go.AddComponent<AudioSource>();
            source.clip = clip; source.spatialBlend = 1f; source.rolloffMode = AudioRolloffMode.Linear; source.minDistance = 2f; source.maxDistance = range;
            float master = ProjectHollywood.Audio.AudioManager.Instance != null ? ProjectHollywood.Audio.AudioManager.Instance.masterVolume : .65f;
            source.volume = volume * master; source.Play();
            Destroy(go, clip.length + .1f);
        }

        // The diesel's idle while the power is on: a low throb you hear walking past the shed, gone when the power is.
        private void Hum()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            if (_hum == null)
            {
                _hum = gameObject.AddComponent<AudioSource>();
                _hum.clip = HumClip; _hum.loop = true; _hum.spatialBlend = 1f; _hum.rolloffMode = AudioRolloffMode.Linear;
                _hum.minDistance = 3f; _hum.maxDistance = humRange; _hum.volume = 0f; _hum.Play();
            }
            float master = ProjectHollywood.Audio.AudioManager.Instance != null ? ProjectHollywood.Audio.AudioManager.Instance.masterVolume : .65f;
            float want = IsSpawned && !PowerOut ? .55f * master : 0f;
            _hum.volume = Mathf.MoveTowards(_hum.volume, want, Time.deltaTime * (want > _hum.volume ? .4f : 1.5f));
        }

        // Recorded-style sounds made from physical sources (a diesel's firing pulses, a pull cord's rasp), drawn once.
        private static AudioClip _humClip, _crankClip, _stopClip, _startClip;
        private const int Rate = 22050;

        private static AudioClip HumClip => _humClip ??= Make("Generator hum", 2f, (t, i) =>
        {
            // Firing at 25 Hz with its harmonics, a little uneven, through a muffling housing.
            float beat = Mathf.Repeat(t * 25f, 1f);
            float pulse = Mathf.Exp(-beat * 9f) * (1f + .25f * Mathf.Sin(t * 2.1f * Mathf.PI));
            return .5f * pulse * Mathf.Sin(t * 50f * Mathf.PI * 2f) + .2f * Mathf.Sin(t * 25f * Mathf.PI * 2f) + .05f * Noise(i);
        });

        private static AudioClip CrankClip => _crankClip ??= Make("Generator crank", 1.1f, (t, i) =>
        {
            // The cord's rasp rising over .35 s, then the engine catching three times and dying.
            float rasp = t < .38f ? Noise(i) * Mathf.Sin(t / .38f * Mathf.PI) * .6f * (1f + Mathf.Sin(t * 180f * (1f + t * 3f))) * .5f : 0f;
            float cough = 0f;
            for (int k = 0; k < 3; k++)
            {
                float at = .42f + k * .17f, d = t - at;
                if (d > 0f && d < .16f) cough += Mathf.Exp(-d * 30f) * (Mathf.Sin(d * 2f * Mathf.PI * (55f - k * 6f)) * .8f + Noise(i) * .3f) * (1f - k * .25f);
            }
            return Mathf.Clamp(rasp + cough, -1f, 1f);
        });

        private static AudioClip StopClip => _stopClip ??= Make("Generator stop", 1.6f, (t, i) =>
        {
            // The breaker's clunk, then the engine winding down.
            float clunk = t < .06f ? Noise(i) * (1f - t / .06f) : 0f;
            float rate = Mathf.Lerp(25f, 3f, Mathf.Clamp01(t / 1.4f)), fade = Mathf.Clamp01(1f - t / 1.5f);
            float beat = Mathf.Repeat(t * rate, 1f);
            return Mathf.Clamp(clunk + fade * Mathf.Exp(-beat * 7f) * Mathf.Sin(t * rate * 2f * Mathf.PI * 2f) * .7f, -1f, 1f);
        });

        private static AudioClip StartClip => _startClip ??= Make("Generator start", 1.4f, (t, i) =>
        {
            // It catches, races and settles into its idle.
            float rate = t < .5f ? Mathf.Lerp(6f, 34f, t / .5f) : Mathf.Lerp(34f, 25f, Mathf.Clamp01((t - .5f) / .6f));
            float beat = Mathf.Repeat(t * rate, 1f), rise = Mathf.Clamp01(t / .15f);
            return Mathf.Clamp(rise * Mathf.Exp(-beat * 8f) * (Mathf.Sin(t * rate * 2f * Mathf.PI * 2f) * .7f + Noise(i) * .15f), -1f, 1f);
        });

        private static float Noise(int i)
        {
            unchecked { uint h = (uint)i * 2654435761u; h ^= h >> 15; h *= 2246822519u; h ^= h >> 13; return (h & 0xFFFF) / 32767.5f - 1f; }
        }

        private static AudioClip Make(string name, float seconds, System.Func<float, int, float> sample)
        {
            int n = Mathf.RoundToInt(seconds * Rate);
            var data = new float[n];
            for (int i = 0; i < n; i++) data[i] = sample(i / (float)Rate, i);
            var clip = AudioClip.Create(name, n, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
