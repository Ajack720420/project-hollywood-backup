using System.Collections.Generic;
using ProjectHollywood.Interaction;
using ProjectHollywood.Motion;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    public enum NpcActivity : byte { Idle, Talk, Phone, SeatedTalk, Dance }

    /// <summary>
    /// An ambient Combover/Wal-Debt customer or worker. Purely presentational and local to each peer: no collider, no
    /// network object, not a player, never a spawn, seat or hiding-spot user (seated customers use npcOnly seats). Each
    /// peer picks the same activity at the same moment from the shared server clock and a per-NPC seed, so nothing has
    /// to be replicated. They talk, idle or take a phone call. The staff and customers are in on Diddy's plan: they
    /// never cower from him. When he walks up they cheer him on, and a hit he lands nearby gets applause (a kill, a cheer).
    /// </summary>
    [DefaultExecutionOrder(155)]
    public sealed class AmbientNpc : MonoBehaviour
    {
        public GameObject visualPrefab;
        public NpcActivity[] activities = { NpcActivity.Talk, NpcActivity.Idle, NpcActivity.Phone };
        public string motionPack = "Survivor";
        public bool preserveMaterials;
        public SeatInteractable seat;
        public Color skin = new Color(.6f, .42f, .3f), top = new Color(.55f, .08f, .06f), trousers = new Color(.1f, .1f, .12f), shoes = new Color(.05f, .04f, .03f);
        public int seed = 1;
        /// <summary>One of the extras a phone leaves out of the crowd altogether (a map with a big crowd marks the ones it can
        /// spare): a phone draws only the rest, and only within PhoneDrawDistance.</summary>
        public bool phoneOptional;
        public float segmentSeconds = 11f;
        [UnityEngine.Serialization.FormerlySerializedAs("fearRadius")] public float hypeRadius = 6f;
        public float hypeCooldown = 25f;
        /// <summary>How far away a hit Diddy lands still gets a reaction (metres).</summary>
        public const float ApplauseRadius = 16f;
        /// <summary>On a phone, a character further off than this is neither drawn nor animated: one CC4 extra is ~25 draw calls
        /// and up to 90k triangles, and only a few pixels tall at that distance on a phone screen.</summary>
        public const float PhoneDrawDistance = 30f;

        private readonly List<Object> _owned = new List<Object>();
        private GameObject _visual;
        private MotionPack _pack; private MotionRigBinding _binding;
        private Quaternion[] _pose, _previous;
        private Vector3 _pelvis, _previousPelvis;
        private string _key; private float _clipTime;
        // Clip switches are smoothed as the players' are (PoseSmoother); the old two-slot cross-fade popped when a third
        // clip came mid-fade (a cheer straight after a change of activity, a shot extra falling mid-switch).
        private PoseSmoother _smoother;
        private Transform _handR, _head;
        private GameObject _phone;
        // One-shot reaction to Diddy on top of the activity (cheer, applause), with its own clock and weight.
        private string _reactKey; private float _react, _reactTime, _reactSeconds, _nextHype; private bool _diddyNear;
        private Renderer _renderer;
        private Renderer[] _renderers;
        private bool _farHidden;
        private int _frame;
        // Shot at a hangout (HangoutNpcs): falls away from the shooter, lies there, then gets back up (oil_get_up).
        private bool _down, _downHidden;
        private float _downSince, _getUp, _shotAt = -100f;
        private string _downKey = "death_back";
        private Vector3 _shotFrom;

        public string CurrentKey => _key;
        /// <summary>On the floor after being shot at a hangout.</summary>
        public bool IsDown => _down;
        /// <summary>The clip of the reaction to Diddy being played now (cheer or applause), or null.</summary>
        public string ReactionKey => _reactSeconds > 0 ? _reactKey : null;
        public bool Hyped => _reactSeconds > 0;
        /// <summary>Put away on a phone: too far off (PhoneDrawDistance), or one of the extras a phone leaves out.</summary>
        public bool FarHidden => _farHidden;

        /// <summary>The view the update rate is measured from when it is not Camera.main (a recording camera).</summary>
        public static Transform ViewOverride;

        private void Awake() => HangoutNpcs.Register(this);

        /// <summary>A bullet from <paramref name="from"/> put this person down (the host decided; every peer plays it).</summary>
        public void Shot(Vector3 from)
        {
            _shotFrom = from; _shotAt = Time.time;
            if (_down) BeginFall();
        }

        private void BeginFall()
        {
            _getUp = 0f;
            if (Time.time - _shotAt < 3f)
            {
                _downKey = HangoutNpcRules.DeathClip(Quaternion.Inverse(transform.rotation) * (_shotFrom - transform.position));
                _downSince = Time.time;
            }
            else { _downKey = "death_back"; _downSince = Time.time - 100f; }   // joined after it happened: already lying there
        }

        private void Start()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null || !visualPrefab) { enabled = false; return; }
            _visual = Instantiate(visualPrefab, transform, false);
            _visual.name = "Ambient visual";
            foreach (var b in _visual.GetComponentsInChildren<Behaviour>(true)) if (b is Animation || b is Animator || b is RecoveredCharacterAnimation) b.enabled = false;
            foreach (var c in _visual.GetComponentsInChildren<Collider>(true)) Destroy(c);
            var bat = _visual.transform.Find("EquippedBaseballBat");
            if (bat) Destroy(bat.gameObject);   // staff and customers are unarmed
            if (!preserveMaterials) SurvivorWardrobe.Dress(_visual, new[] { skin, top, trousers, shoes }, _owned);
            _pack = MotionPack.Load(string.IsNullOrEmpty(motionPack) ? "Survivor" : motionPack);
            _binding = MotionRigBinding.Bind(_visual, _pack);
            if (_binding == null) { enabled = false; return; }
            _pose = new Quaternion[_pack.bones.Length]; _previous = new Quaternion[_pack.bones.Length];
            foreach (var t in _visual.GetComponentsInChildren<Transform>(true)) { if (t.name == "hand_r") _handR = t; else if (t.name == "head") _head = t; }
            _renderer = _visual.GetComponentInChildren<SkinnedMeshRenderer>();
            _renderers = _visual.GetComponentsInChildren<Renderer>(true);
            if (_renderer is SkinnedMeshRenderer skinned) skinned.updateWhenOffscreen = false;
            _clipTime = (seed * 1.37f) % 5f;
        }

        // Same answer on every peer for the same server time.
        public NpcActivity ActivityAt(double now)
        {
            if (activities == null || activities.Length == 0) return NpcActivity.Idle;
            long segment = (long)System.Math.Floor(now / Mathf.Max(2f, segmentSeconds));
            unchecked
            {
                uint h = (uint)(seed * 73856093) ^ (uint)(segment * 19349663);
                h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15;
                return activities[h % (uint)activities.Length];
            }
        }

        private static string ClipFor(NpcActivity activity) => activity switch
        {
            NpcActivity.Talk => "ambient_talk", NpcActivity.Phone => "ambient_phone", NpcActivity.SeatedTalk => "ambient_seated_talk",
            NpcActivity.Dance => "emote_silly_dance", _ => "idle",
        };

        private bool HunterNear()
        {
            var actors = NetworkPlayerCharacter.MechanicsActors;
            Vector3 eye = transform.position + Vector3.up * 1.5f;
            for (int i = 0; i < actors.Count; i++)
            {
                var a = actors[i];
                if (a == null || !a.IsSpawned || a.Role.Value != PlayerRole.Hunter || !a.IsAlive.Value || a.IsCloaked.Value || a.IsHidden.Value) continue;
                if ((a.transform.position - transform.position).sqrMagnitude > hypeRadius * hypeRadius) continue;
                if (GameplayPhysics.HasLineOfSight(eye, a.transform.position + Vector3.up * 1.5f, transform, a.transform)) return true;
            }
            return false;
        }

        private void OnEnable() => MeleeImpactFeel.Landed += OnDiddyLanded;
        private void OnDisable() => MeleeImpactFeel.Landed -= OnDiddyLanded;

        // Diddy's axe connected somewhere near: applause for a hit, a cheer for a kill.
        private void OnDiddyLanded(Vector3 position, bool kill)
        {
            if (_down || HangoutNpcs.IsDown(this)) return;
            if ((position - transform.position).sqrMagnitude > ApplauseRadius * ApplauseRadius) return;
            React(kill ? "emote_cheer" : "emote_clap", kill ? 2.2f : 2.6f);
        }

        private void React(string key, float seconds)
        {
            if (_down || _pack == null || _pack.Get(key) == null) return;
            if (key != _reactKey || _react <= .001f) _reactTime = 0;
            _reactKey = key; _reactSeconds = seconds;
        }

        private void LateUpdate()
        {
            // Modest cost: anyone on screen animates smoothly (every other frame when far off); off-screen staff update a
            // few times a second. Every 8th frame read as a stop-motion puppet on camera.
            _frame++;
            var view = ViewOverride ? ViewOverride : Camera.main ? Camera.main.transform : null;
            float distance = view ? Vector3.Distance(view.position, transform.position) : 0;
            // Phones: past the draw distance (2 m of slack each way so nobody flickers on the line) the character is put away.
            bool far = !ProjectHollywood.Config.RuntimePlayerSettings.DesktopDisplay && (phoneOptional || distance > PhoneDrawDistance + (_farHidden ? -2f : 2f));
            if (far != _farHidden)
            {
                _farHidden = far;
                foreach (var r in _renderers) if (r) r.enabled = !far;
                if (far && _phone) _phone.SetActive(false);
            }
            if (far) return;
            int every = _renderer != null && !_renderer.isVisible ? 4 : distance > 45f ? 2 : 1;
            if (_frame % every != 0) return;
            float dt = Mathf.Min(.25f, Time.deltaTime * every);

            // Diddy walking up: a cheer the moment he arrives (not again until he has been gone a while).
            if (!_down && _frame % (every * 6) == 0)
            {
                bool near = HunterNear();
                if (near && !_diddyNear && Time.time >= _nextHype) { React("emote_cheer", 2f); _nextHype = Time.time + hypeCooldown; }
                _diddyNear = near;
            }
            _reactSeconds = Mathf.Max(0, _reactSeconds - dt);
            _react = Mathf.MoveTowards(_react, _reactSeconds > 0 ? 1 : 0, dt / .3f);
            _reactTime += dt;

            // Shot at a hangout: the host's list says who is down.
            bool down = HangoutNpcs.IsDown(this);
            if (down != _down)
            {
                _down = down;
                if (down) BeginFall();
                else { var up = _pack.Get("oil_get_up"); _getUp = up != null ? up.duration : 0f; }
            }
            if (_getUp > 0f) _getUp = Mathf.Max(0f, _getUp - dt);
            string special = null; float specialTime = 0f;
            if (_down)
            {
                var fall = _pack.Get(_downKey);
                if (fall != null) { special = _downKey; specialTime = Mathf.Min(Time.time - _downSince, fall.duration); }
            }
            else if (_getUp > 0f)
            {
                var up = _pack.Get("oil_get_up");
                if (up != null) { special = "oil_get_up"; specialTime = Mathf.Clamp(up.duration - _getUp, 0f, up.duration); }
            }
            // A pack with no fall clip can't show it: the person is simply gone until they are back.
            bool hideDown = _down && special == null;
            if (hideDown != _downHidden)
            {
                _downHidden = hideDown;
                foreach (var r in _renderers) if (r) r.enabled = !hideDown;
            }

            var activity = ActivityAt(MechanicsWorldDirector.Now);
            if (seat != null) activity = NpcActivity.SeatedTalk;
            string key = special ?? ClipFor(activity);
            bool switched = false;
            if (key != _key)
            {
                switched = _key != null;
                _key = key;
                if (switched) _clipTime = 0;
            }
            _clipTime += dt;
            if (special != null) _clipTime = specialTime;

            var clip = _pack.Get(_key);
            if (clip == null) return;
            _pack.Sample(clip, _clipTime, _pose, out _pelvis);
            if (_smoother == null) _smoother = new PoseSmoother(_pose.Length);
            if (switched)
            {
                _pack.Sample(clip, Mathf.Max(0f, _clipTime - dt), _previous, out _previousPelvis);
                _smoother.Switch(_pose, _pelvis, _previous, _previousPelvis, dt, special != null ? .15f : .5f, every);
            }
            _smoother.Finish(_pose, ref _pelvis, dt, every);
            _binding.Apply(_pose, _pelvis, 1f);
            if (seat != null && special == null && _binding.pelvis != null) _binding.pelvis.position += Vector3.ClampMagnitude(seat.PelvisTarget - _binding.pelvis.position, .35f);

            // Cheer / applaud Diddy: upper body only, so the feet stay planted (and seated customers stay seated).
            var react = special == null && _react > 0.001f && _reactKey != null ? _pack.Get(_reactKey) : null;
            if (react != null)
            {
                float t = react.loop ? Mathf.Repeat(_reactTime, react.duration) : Mathf.Min(_reactTime, react.duration);
                _pack.Sample(react, t, _previous, out var reactPelvis);
                _binding.Apply(_previous, Mathf.SmoothStep(0, 1, _react) * .9f, _binding.upperWeight);   // bends at the waist, as the players' layers do
            }

            bool phone = _key == "ambient_phone" && _react < .5f && _handR && _head;
            if (phone && !_phone) _phone = MechanicsPropMeshes.BuildPhone(transform);
            if (_phone) _phone.SetActive(phone);
            if (phone)
            {
                Vector3 toHead = _head.position - _handR.position;
                Vector3 flat = Vector3.ProjectOnPlane(toHead, Vector3.up);
                _phone.transform.SetPositionAndRotation(_handR.position + toHead * .25f, Quaternion.LookRotation(flat.sqrMagnitude > .0001f ? flat.normalized : transform.forward, Vector3.up));
            }
        }

        private void OnDestroy()
        {
            HangoutNpcs.Unregister(this);
            foreach (var o in _owned) if (o) Destroy(o);
        }
    }
}
