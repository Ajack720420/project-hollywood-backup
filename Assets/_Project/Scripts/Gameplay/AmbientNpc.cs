using System.Collections.Generic;
using ProjectHollywood.Interaction;
using ProjectHollywood.Motion;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    public enum NpcActivity : byte { Idle, Talk, Phone, SeatedTalk }

    /// <summary>
    /// An ambient Combover/Wal-Debt customer or worker. Purely presentational and local to each peer: no collider, no
    /// network object, not a player, never a spawn, seat or hiding-spot user (seated customers use npcOnly seats). Each
    /// peer picks the same activity at the same moment from the shared server clock and a per-NPC seed, so nothing has
    /// to be replicated. When the hunter comes close they cower; otherwise they talk, idle or take a phone call.
    /// </summary>
    [DefaultExecutionOrder(155)]
    public sealed class AmbientNpc : MonoBehaviour
    {
        public GameObject visualPrefab;
        public NpcActivity[] activities = { NpcActivity.Talk, NpcActivity.Idle, NpcActivity.Phone };
        public SeatInteractable seat;
        public Color skin = new Color(.6f, .42f, .3f), top = new Color(.55f, .08f, .06f), trousers = new Color(.1f, .1f, .12f), shoes = new Color(.05f, .04f, .03f);
        public int seed = 1;
        public float segmentSeconds = 11f;
        public float fearRadius = 6f;

        private readonly List<Object> _owned = new List<Object>();
        private GameObject _visual;
        private MotionPack _pack; private MotionRigBinding _binding;
        private Quaternion[] _pose, _previous;
        private Vector3 _pelvis, _previousPelvis;
        private string _key, _previousKey; private float _blend = 1, _clipTime, _previousTime;
        private Transform _handR, _head;
        private GameObject _phone;
        private float _fear, _fearTime, _fearHold; private bool _scared;
        private Renderer _renderer;
        private int _frame;

        public string CurrentKey => _key;
        public bool Scared => _scared;

        /// <summary>The view the update rate is measured from when it is not Camera.main (a recording camera).</summary>
        public static Transform ViewOverride;

        private void Start()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null || !visualPrefab) { enabled = false; return; }
            _visual = Instantiate(visualPrefab, transform, false);
            _visual.name = "Ambient visual";
            foreach (var b in _visual.GetComponentsInChildren<Behaviour>(true)) if (b is Animation || b is Animator || b is RecoveredCharacterAnimation) b.enabled = false;
            foreach (var c in _visual.GetComponentsInChildren<Collider>(true)) Destroy(c);
            var bat = _visual.transform.Find("EquippedBaseballBat");
            if (bat) Destroy(bat.gameObject);   // staff and customers are unarmed
            SurvivorWardrobe.Dress(_visual, new[] { skin, top, trousers, shoes }, _owned);
            _pack = MotionPack.Load("Survivor");
            _binding = MotionRigBinding.Bind(_visual, _pack);
            if (_binding == null) { enabled = false; return; }
            _pose = new Quaternion[_pack.bones.Length]; _previous = new Quaternion[_pack.bones.Length];
            foreach (var t in _visual.GetComponentsInChildren<Transform>(true)) { if (t.name == "hand_r") _handR = t; else if (t.name == "head") _head = t; }
            _renderer = _visual.GetComponentInChildren<SkinnedMeshRenderer>();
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
            NpcActivity.Talk => "ambient_talk", NpcActivity.Phone => "ambient_phone", NpcActivity.SeatedTalk => "ambient_seated_talk", _ => "idle",
        };

        private bool HunterNear()
        {
            var actors = NetworkPlayerCharacter.MechanicsActors;
            Vector3 eye = transform.position + Vector3.up * 1.5f;
            for (int i = 0; i < actors.Count; i++)
            {
                var a = actors[i];
                if (a == null || !a.IsSpawned || a.Role.Value != PlayerRole.Hunter || !a.IsAlive.Value || a.IsCloaked.Value || a.IsHidden.Value) continue;
                if ((a.transform.position - transform.position).sqrMagnitude > fearRadius * fearRadius) continue;
                if (GameplayPhysics.HasLineOfSight(eye, a.transform.position + Vector3.up * 1.5f, transform, a.transform)) return true;
            }
            return false;
        }

        private void LateUpdate()
        {
            // Modest cost: anyone on screen animates smoothly (every other frame when far off); off-screen staff update a
            // few times a second. Every 8th frame read as a stop-motion puppet on camera.
            _frame++;
            var view = ViewOverride ? ViewOverride : Camera.main ? Camera.main.transform : null;
            float distance = view ? Vector3.Distance(view.position, transform.position) : 0;
            int every = _renderer != null && !_renderer.isVisible ? 4 : distance > 45f ? 2 : 1;
            if (_frame % every != 0) return;
            float dt = Mathf.Min(.25f, Time.deltaTime * every);

            if (_frame % (every * 6) == 0) _scared = HunterNear();
            if (_scared) _fearHold = 2f; else _fearHold -= dt;
            float fearTarget = _fearHold > 0 ? 1 : 0;
            if (fearTarget > 0 && _fear <= 0.001f) _fearTime = 0;
            _fear = Mathf.MoveTowards(_fear, fearTarget, dt / .35f);
            _fearTime += dt;

            var activity = ActivityAt(MechanicsWorldDirector.Now);
            if (seat != null) activity = NpcActivity.SeatedTalk;
            string key = ClipFor(activity);
            if (key != _key)
            {
                _previousKey = _key; _previousTime = _clipTime; _blend = _previousKey == null ? 1 : 0;
                _key = key; _clipTime = 0;
            }
            _clipTime += dt; _previousTime += dt;
            _blend = Mathf.MoveTowards(_blend, 1, dt / .5f);

            var clip = _pack.Get(_key);
            if (clip == null) return;
            _pack.Sample(clip, _clipTime, _pose, out _pelvis);
            if (_blend < 1 && _pack.Get(_previousKey) != null)
            {
                _pack.Sample(_pack.Get(_previousKey), _previousTime, _previous, out _previousPelvis);
                float t = Mathf.SmoothStep(0, 1, _blend);
                for (int i = 0; i < _pose.Length; i++) _pose[i] = Quaternion.Slerp(_previous[i], _pose[i], t);
                _pelvis = Vector3.Lerp(_previousPelvis, _pelvis, t);
            }
            _binding.Apply(_pose, _pelvis, 1f);
            if (seat != null && _binding.pelvis != null) _binding.pelvis.position += Vector3.ClampMagnitude(seat.PelvisTarget - _binding.pelvis.position, .35f);

            // Cower: whole body when standing, upper body only when seated.
            var fear = _fear > 0.001f ? _pack.Get("react_fear") : null;
            if (fear != null)
            {
                _pack.Sample(fear, Mathf.Min(_fearTime, fear.duration), _previous, out var fearPelvis);
                _binding.Apply(_previous, fearPelvis, Mathf.SmoothStep(0, 1, _fear), seat != null ? _binding.upperBody : null);
            }

            bool phone = _key == "ambient_phone" && _fear < .5f && _handR && _head;
            if (phone && !_phone) _phone = MechanicsPropMeshes.BuildPhone(transform);
            if (_phone) _phone.SetActive(phone);
            if (phone)
            {
                Vector3 toHead = _head.position - _handR.position;
                Vector3 flat = Vector3.ProjectOnPlane(toHead, Vector3.up);
                _phone.transform.SetPositionAndRotation(_handR.position + toHead * .25f, Quaternion.LookRotation(flat.sqrMagnitude > .0001f ? flat.normalized : transform.forward, Vector3.up));
            }
        }

        private void OnDestroy() { foreach (var o in _owned) if (o) Destroy(o); }
    }
}
