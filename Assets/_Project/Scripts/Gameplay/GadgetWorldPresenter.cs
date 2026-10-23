using System.Collections.Generic;
using UnityEngine;
using ProjectHollywood.Interaction;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using static ProjectHollywood.Gameplay.ReceiptWorldPresenter;

namespace ProjectHollywood.Gameplay
{
    /// <summary>A gadget lying in the world; guests grab it with interact.</summary>
    public sealed class GadgetProp : MonoBehaviour, IInteractable
    {
        public int index;

        public string GetPromptText(NetworkPlayerCharacter player)
        {
            var match = MatchStateNetwork.Instance;
            if (match == null || player == null || index >= match.Gadgets.Count) return string.Empty;
            var gadget = match.Gadgets[index].gadget;
            return player.HeldGadget.Value == gadget
                ? $"[F] Refill the {GadgetRules.Name(gadget)}"
                : $"[F] Grab the {GadgetRules.Name(gadget)}: {GadgetRules.Hint(gadget)}";
        }

        public bool CanInteract(NetworkPlayerCharacter player) =>
            MatchStateNetwork.Instance != null && MatchStateNetwork.Instance.CanGrabGadget(player, index);

        public void InteractServer(NetworkPlayerCharacter player) =>
            MatchStateNetwork.Instance?.GrabGadgetServer(player, index);
    }

    /// <summary>Local presentation of gadget pickups, held gadgets, gadget effects and stun "dizzy dollars".</summary>
    // Held gadgets are placed after the skeleton is posed for the frame (and after the ray gun's arm IK), so they stay in
    // the hand.
    [DefaultExecutionOrder(205)]
    public sealed class GadgetWorldPresenter : MonoBehaviour
    {
        private const int IgnoreRaycastLayer = 2;
        private readonly List<GameObject> _props = new List<GameObject>();
        private readonly List<Gadget> _propKinds = new List<Gadget>();
        private readonly List<Transform> _propModels = new List<Transform>();
        private readonly Dictionary<NetworkPlayerCharacter, (GameObject prop, Gadget kind)> _held = new Dictionary<NetworkPlayerCharacter, (GameObject, Gadget)>();
        private readonly Dictionary<NetworkPlayerCharacter, GameObject> _dizzy = new Dictionary<NetworkPlayerCharacter, GameObject>();
        // Every spawned character comes from NetworkPlayerCharacter.MechanicsActors, and the bookkeeping sets are reused, so
        // these per-frame passes neither search the scene nor allocate.
        private static readonly List<NetworkPlayerCharacter> NoCharacters = new List<NetworkPlayerCharacter>();
        private readonly HashSet<NetworkPlayerCharacter> _seen = new HashSet<NetworkPlayerCharacter>();
        private readonly List<NetworkPlayerCharacter> _stale = new List<NetworkPlayerCharacter>();

        private void OnEnable() => MatchStateNetwork.GadgetUsed += OnGadgetUsed;
        private void OnDisable() => MatchStateNetwork.GadgetUsed -= OnGadgetUsed;

        private void Update()
        {
            var match = MatchStateNetwork.Instance;
            bool live = match != null && match.IsSpawned;
            SyncPickups(match, live);
            SyncDizzy(live ? NetworkPlayerCharacter.MechanicsActors : NoCharacters);
        }

        private void LateUpdate()
        {
            var match = MatchStateNetwork.Instance;
            SyncHeld(match != null && match.IsSpawned ? NetworkPlayerCharacter.MechanicsActors : NoCharacters);
        }

        // ---------- Pickups ----------

        private void SyncPickups(MatchStateNetwork match, bool live)
        {
            int count = live ? match.Gadgets.Count : 0;
            while (_props.Count < count)
            {
                var root = new GameObject($"Gadget_{_props.Count}") { layer = IgnoreRaycastLayer };
                root.transform.SetParent(transform, false);
                var trigger = root.AddComponent<SphereCollider>();
                trigger.isTrigger = true; trigger.radius = .9f; trigger.center = Vector3.up * .6f;
                root.AddComponent<GadgetProp>().index = _props.Count;
                _props.Add(root); _propKinds.Add(Gadget.None); _propModels.Add(null);
            }
            for (int i = 0; i < _props.Count; i++)
            {
                var prop = _props[i];
                bool show = i < count && match.Gadgets[i].available;
                if (prop.activeSelf != show) prop.SetActive(show);
                if (!show) continue;
                var slot = match.Gadgets[i];
                prop.transform.position = slot.position;
                if (_propKinds[i] != slot.gadget)
                {
                    if (_propModels[i] != null) Destroy(_propModels[i].gameObject);
                    var visual = BuildGadgetModel(prop.transform, slot.gadget, 1.6f);
                    _propModels[i] = visual;
                    visual.name = "Visual";
                    var light = new GameObject("Glow").AddComponent<Light>();
                    light.transform.SetParent(visual, false); light.transform.localPosition = Vector3.up * .3f;
                    light.type = LightType.Point; light.range = 3f; light.intensity = 2.2f; light.shadows = LightShadows.None;
                    light.color = new Color(.35f, .9f, 1f);
                    _propKinds[i] = slot.gadget;
                }
                var model = _propModels[i];
                model.localPosition = Vector3.up * (.6f + Mathf.Sin(Time.time * 2.6f + i * 1.7f) * .07f);
                model.Rotate(0f, 90f * Time.deltaTime, 0f, Space.World);
            }
        }

        private static Transform BuildGadgetModel(Transform parent, Gadget gadget, float scale) =>
            WeaponModelFactory.GadgetModel(parent, gadget, scale);

        private void SyncHeld(List<NetworkPlayerCharacter> characters)
        {
            var seen = _seen;
            seen.Clear();
            foreach (var c in characters)
            {
                if (c == null) continue;
                var kind = c.IsSpawned ? c.HeldGadget.Value : Gadget.None;
                if (kind == Gadget.None || !c.IsAlive.Value || c.IsHidden.Value) continue;
                seen.Add(c);
                if (!_held.TryGetValue(c, out var entry) || entry.prop == null || entry.kind != kind)
                {
                    if (entry.prop != null) Destroy(entry.prop);
                    var holder = new GameObject("HeldGadget");
                    BuildGadgetModel(holder.transform, kind, 1.1f);
                    _held[c] = entry = (holder, kind);
                }
                // In the left hand; clipped to the belt while the hand is busy (both hands on the ray gun, or the burner phone).
                var arms = SurvivorArms.Of(c);
                if (SurvivorHold.Left(c) == LeftHandUse.Gadget && arms != null && arms.LeftPalm(c.transform, out var palm, out var grip))
                {
                    entry.prop.transform.SetPositionAndRotation(palm, grip);
                    entry.prop.transform.localScale = Vector3.one * .85f;
                }
                else
                {
                    entry.prop.transform.SetPositionAndRotation(arms != null ? arms.Belt(c.transform, -1f) : c.transform.TransformPoint(new Vector3(-.2f, .9f, .06f)),
                        c.transform.rotation * Quaternion.Euler(0f, -90f, 0f));
                    entry.prop.transform.localScale = Vector3.one * .65f;
                }
            }
            var stale = _stale;
            stale.Clear();
            foreach (var pair in _held) if (!seen.Contains(pair.Key)) stale.Add(pair.Key);
            foreach (var key in stale) { if (_held[key].prop != null) Destroy(_held[key].prop); _held.Remove(key); }
        }

        // Cartoon "dizzy dollars" spin over anyone who's stunned.
        private void SyncDizzy(List<NetworkPlayerCharacter> characters)
        {
            var seen = _seen;
            seen.Clear();
            foreach (var c in characters)
            {
                if (c == null || !c.IsSpawned || !c.IsStunned.Value || !c.IsAlive.Value || c.IsHidden.Value) continue;
                seen.Add(c);
                if (!_dizzy.TryGetValue(c, out var ring) || ring == null)
                {
                    ring = new GameObject("DizzyDollars");
                    for (int i = 0; i < 3; i++)
                    {
                        var sign = Sign(ring.transform, "$", Quaternion.Euler(0f, i * 120f, 0f) * Vector3.forward * .45f, .09f, new Color(1f, .82f, .2f));
                        sign.gameObject.AddComponent<FaceCamera>();
                    }
                    _dizzy[c] = ring;
                }
                ring.transform.position = c.transform.position + Vector3.up * (2.15f + Mathf.Sin(Time.time * 5f) * .05f);
                ring.transform.rotation = Quaternion.Euler(0f, Time.time * 240f, 0f);
            }
            var stale = _stale;
            stale.Clear();
            foreach (var pair in _dizzy) if (!seen.Contains(pair.Key)) stale.Add(pair.Key);
            foreach (var key in stale) { if (_dizzy[key] != null) Destroy(_dizzy[key]); _dizzy.Remove(key); }
        }

        // ---------- Effects ----------

        private void OnGadgetUsed(Gadget gadget, Vector3 from, Vector3 to, bool hit)
        {
            switch (gadget)
            {
                case Gadget.PaparazziCamera:
                    Flash(from, 10f, 16f);
                    if (hit) Flash(to, 6f, 8f);
                    break;
                case Gadget.Subpoena:
                {
                    var paper = new GameObject("FlyingSubpoena");
                    paper.transform.SetParent(transform, false);
                    BuildGadgetModel(paper.transform, Gadget.Subpoena, 1.4f);
                    paper.AddComponent<FxFlight>().Init(from, to, .32f);
                    break;
                }
                case Gadget.AirHorn:
                {
                    WeaponFx.Pulse(from, GadgetRules.HornRadius, new Color(1f, .8f, .35f));
                    break;
                }
            }
        }

        private void Flash(Vector3 at, float intensity, float range)
        {
            var light = new GameObject("CameraFlash").AddComponent<Light>();
            light.transform.SetParent(transform, false); light.transform.position = at;
            light.type = LightType.Point; light.range = range; light.intensity = intensity; light.color = Color.white;
            light.shadows = LightShadows.None;
            light.gameObject.AddComponent<FxFade>().Init(intensity, .28f);
        }
    }

    public sealed class FxFlight : MonoBehaviour
    {
        private Vector3 _from, _to; private float _duration, _age;
        public void Init(Vector3 from, Vector3 to, float duration) { _from = from; _to = to; _duration = duration; transform.position = from; }
        private void Update()
        {
            _age += Time.deltaTime;
            float t = Mathf.Clamp01(_age / _duration);
            transform.position = Vector3.Lerp(_from, _to, t) + Vector3.up * Mathf.Sin(t * Mathf.PI) * .5f;
            transform.Rotate(0f, 900f * Time.deltaTime, 0f, Space.World);
            if (_age >= _duration + .05f) Destroy(gameObject);
        }
    }

    public sealed class FxRing : MonoBehaviour
    {
        private float _size, _duration, _age;
        public void Init(float size, float duration) { _size = size; _duration = duration; }
        private void Update()
        {
            _age += Time.deltaTime;
            float t = Mathf.Clamp01(_age / _duration);
            float diameter = Mathf.Lerp(.4f, _size, Mathf.Sqrt(t));
            transform.localScale = new Vector3(diameter, .02f * (1f - t) + .001f, diameter);
            if (t >= 1f) Destroy(gameObject);
        }
    }

    public sealed class FxFade : MonoBehaviour
    {
        private float _intensity, _duration, _age; private Light _light;
        public void Init(float intensity, float duration) { _intensity = intensity; _duration = duration; _light = GetComponent<Light>(); }
        private void Update()
        {
            _age += Time.deltaTime;
            if (_light != null) _light.intensity = _intensity * Mathf.Clamp01(1f - _age / _duration);
            if (_age >= _duration) Destroy(gameObject);
        }
    }
}
