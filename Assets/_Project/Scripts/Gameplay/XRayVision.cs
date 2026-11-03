using System.Collections.Generic;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// Diddy's X-ray on his own screen (XRayRules): every guest it shows is drawn through walls, floors and hiding spots
    /// as a hot glow (ProjectHollywood/X-ray silhouette), on copies of their skinned meshes that share their bones so the
    /// glow moves with them, and gets a marker (GUEST / HIDING) on the HUD and minimap. Presentation only, on every peer;
    /// it draws only when the local player is Diddy with the X-ray on.
    /// </summary>
    public sealed class XRayVision : MonoBehaviour
    {
        private static XRayVision _instance;
        public static void Ensure() { if (_instance == null) _instance = new GameObject("X-ray vision").AddComponent<XRayVision>(); }
        /// <summary>Guests drawn this frame (tests).</summary>
        public static int Showing => _instance == null ? 0 : _instance._showing;
        public static bool Shows(NetworkPlayerCharacter guest) =>
            _instance != null && guest != null && _instance._ghosts.TryGetValue(guest, out var ghost) && ghost.root.activeSelf;

        private static readonly int ColorId = Shader.PropertyToID("_Color"), StrengthId = Shader.PropertyToID("_Strength");
        private static readonly Color Hot = new Color(1f, .22f, .08f), Hidden = new Color(1f, .72f, .1f);
        /// <summary>Marker ids (PartyEventPresenter.EventPing.sender) above any NetworkObjectId.</summary>
        private const ulong MarkerBase = 1UL << 60;
        public static bool IsMarker(ulong sender) => sender >= MarkerBase && sender - MarkerBase < 1UL << 40;
        public static Color HotColour => Hot;

        private sealed class Ghost { public GameObject root; public readonly List<Renderer> parts = new List<Renderer>(); public Transform proxy; public int look; public List<SkinnedMeshRenderer> sources; }
        private readonly Dictionary<NetworkPlayerCharacter, Ghost> _ghosts = new Dictionary<NetworkPlayerCharacter, Ghost>();
        private readonly List<NetworkPlayerCharacter> _gone = new List<NetworkPlayerCharacter>();
        private Material _material;
        private MaterialPropertyBlock _block;
        private int _showing;

        private void OnDestroy()
        {
            if (_instance == this) _instance = null;
            if (_material != null) Destroy(_material);
        }

        private void LateUpdate()
        {
            _showing = 0;
            var me = NetworkPlayerCharacter.LocalPlayer;
            bool on = me != null && me.IsSpawned && me.Role.Value == PlayerRole.Hunter && me.IsAlive.Value && me.XRayOn;
            if (!on) { foreach (var ghost in _ghosts.Values) if (ghost.root.activeSelf) ghost.root.SetActive(false); return; }
            if (_material == null && !MakeMaterial()) return;

            // Fades in over a quarter second and out over the last half.
            float left = me.XRayRemaining.Value;
            float strength = Mathf.Clamp01(left / .5f) * Mathf.Clamp01((XRayRules.Seconds - left) / .25f) * (.85f + .15f * Mathf.Sin(Time.time * 9f));
            foreach (var guest in NetworkPlayerCharacter.MechanicsActors)
            {
                if (guest == null || guest.Role.Value != PlayerRole.Survivor) continue;
                bool show = me.XRayShows(guest);
                if (_ghosts.TryGetValue(guest, out var ghost) && show && Stale(guest, ghost))
                {
                    Destroy(ghost.root); _ghosts.Remove(guest); ghost = null;
                }
                if (ghost == null)
                {
                    if (!show) continue;
                    _ghosts[guest] = ghost = Build(guest);
                }
                if (ghost.root.activeSelf != show) ghost.root.SetActive(show);
                if (!show) continue;
                _showing++;
                bool hidden = guest.IsHidden.Value;
                if (ghost.proxy != null) ghost.proxy.position = guest.transform.position + Vector3.up * .9f;
                _block ??= new MaterialPropertyBlock();
                _block.SetColor(ColorId, hidden ? Hidden : Hot);
                _block.SetFloat(StrengthId, strength);
                foreach (var part in ghost.parts) if (part != null) part.SetPropertyBlock(_block);
                Mark(guest, hidden);
            }
            _gone.Clear();
            foreach (var pair in _ghosts) if (pair.Key == null || !pair.Key.IsSpawned) _gone.Add(pair.Key);
            foreach (var guest in _gone) { if (_ghosts[guest].root != null) Destroy(_ghosts[guest].root); _ghosts.Remove(guest); }
        }

        // A marker that follows the guest for as long as the X-ray shows them (refreshed every frame, so it lapses with it).
        private static void Mark(NetworkPlayerCharacter guest, bool hidden)
        {
            var ping = new PartyEventPresenter.EventPing
            {
                at = guest.transform.position + Vector3.up * 2.1f, label = hidden ? "HIDING" : "GUEST", color = hidden ? Hidden : Hot,
                until = Time.time + .2f, forDiddy = true, sender = MarkerBase + guest.NetworkObjectId,
            };
            PartyEventPresenter.Hold(ping);
        }

        private static int LookOf(NetworkPlayerCharacter guest)
        {
            var looks = guest.survivorVisualRoot != null ? guest.survivorVisualRoot.GetComponent<SurvivorLooks>() : null;
            return looks != null ? looks.Current : -1;
        }

        private static bool Stale(NetworkPlayerCharacter guest, Ghost ghost)
        {
            if (LookOf(guest) != ghost.look) return true;
            foreach (var source in ghost.sources) if (source == null) return true;
            return false;
        }

        /// <summary>Every peer: the X-ray's reach going out across the ground from Diddy as it switches on.</summary>
        public static void Pulse(Vector3 at)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
            new GameObject("X-ray pulse") { layer = 2 }.AddComponent<XRayPulse>().Begin(at);
        }

        private bool MakeMaterial()
        {
            var source = Resources.Load<Material>("Vfx/XRaySilhouette");
            if (source != null) _material = new Material(source) { name = "X-ray silhouette (runtime)" };
            else
            {
                var shader = Shader.Find("ProjectHollywood/X-ray silhouette");
                if (shader == null) return false;
                _material = new Material(shader) { name = "X-ray silhouette (runtime)" };
            }
            return true;
        }

        // Copies of the guest's current look (its nearest detail level), skinned to the same bones; a glowing capsule when
        // the look has no skinned mesh to copy.
        private Ghost Build(NetworkPlayerCharacter guest)
        {
            var ghost = new Ghost { root = new GameObject("X-ray " + guest.PlayerNameNet.Value), look = LookOf(guest) };
            ghost.root.transform.SetParent(transform, false);
            var sources = new List<SkinnedMeshRenderer>();
            var looks = guest.survivorVisualRoot != null ? guest.survivorVisualRoot.GetComponent<SurvivorLooks>() : null;
            if (looks != null && looks.Active != null && looks.Active.lod0 != null)
            {
                foreach (var r in looks.Active.lod0) if (r is SkinnedMeshRenderer skinned && skinned.sharedMesh != null) sources.Add(skinned);
            }
            else if (guest.survivorVisualRoot != null)
            {
                foreach (var skinned in guest.survivorVisualRoot.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    if (skinned.sharedMesh != null && skinned.enabled && skinned.gameObject.activeSelf) sources.Add(skinned);
            }
            ghost.sources = sources;
            foreach (var source in sources)
            {
                var copy = new GameObject(source.name).AddComponent<SkinnedMeshRenderer>();
                copy.transform.SetParent(ghost.root.transform, false);
                copy.sharedMesh = source.sharedMesh;
                copy.bones = source.bones;
                copy.rootBone = source.rootBone;
                copy.updateWhenOffscreen = true;   // bounds from the bones, so it never culls behind a wall
                // Nor does the scene's baked occlusion: a guest boxed in by walls and a roof is exactly who it's for.
                copy.allowOcclusionWhenDynamic = false;
                var materials = new Material[Mathf.Max(1, source.sharedMesh.subMeshCount)];
                for (int i = 0; i < materials.Length; i++) materials[i] = _material;
                copy.sharedMaterials = materials;
                copy.shadowCastingMode = ShadowCastingMode.Off; copy.receiveShadows = false;
                copy.lightProbeUsage = LightProbeUsage.Off; copy.reflectionProbeUsage = ReflectionProbeUsage.Off;
                ghost.parts.Add(copy);
            }
            if (ghost.parts.Count == 0)
            {
                var capsule = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                Destroy(capsule.GetComponent<Collider>());
                capsule.name = "X-ray body";
                capsule.transform.SetParent(ghost.root.transform, false);
                capsule.transform.localScale = new Vector3(.55f, .9f, .55f);
                var renderer = capsule.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = _material; renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = false;
                renderer.allowOcclusionWhenDynamic = false;
                ghost.parts.Add(renderer);
                ghost.proxy = capsule.transform;
            }
            return ghost;
        }
    }

    /// <summary>
    /// XRayVision.Pulse: two red rings easing out to XRayRules.Range across the ground, the second softer and a beat behind,
    /// fading as they go. Wide and lifted off the ground: from Diddy's low camera a thin ring at grass height was lost.
    /// </summary>
    public sealed class XRayPulse : MonoBehaviour
    {
        private const float Seconds = .8f, Lag = .12f;
        private const int Points = 96;
        private readonly LineRenderer[] _rings = new LineRenderer[2];
        private float _age;

        public void Begin(Vector3 at)
        {
            transform.position = at + Vector3.up * .2f;
            for (int r = 0; r < _rings.Length; r++)
            {
                var ring = new GameObject("Ring " + r) { layer = 2 }.AddComponent<LineRenderer>();
                ring.transform.SetParent(transform, false);
                ring.useWorldSpace = false; ring.loop = true; ring.positionCount = Points;
                ring.sharedMaterial = WeaponFx.FxMaterial("Beam");
                ring.shadowCastingMode = ShadowCastingMode.Off; ring.receiveShadows = false;
                _rings[r] = ring;
            }
            Update();
        }

        private void Update()
        {
            _age += Time.deltaTime;
            for (int r = 0; r < _rings.Length; r++)
            {
                float t = Mathf.Clamp01((_age - r * Lag) / Seconds), eased = 1f - (1f - t) * (1f - t);
                var ring = _rings[r];
                ring.enabled = _age >= r * Lag && t < 1f;
                if (!ring.enabled) continue;
                float radius = XRayRules.Range * eased;
                for (int i = 0; i < Points; i++)
                {
                    float a = i * Mathf.PI * 2f / Points;
                    ring.SetPosition(i, new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius));
                }
                ring.widthMultiplier = Mathf.Lerp(r == 0 ? .5f : .9f, .15f, t);
                var colour = XRayVision.HotColour; colour.a = (1f - t) * (r == 0 ? .9f : .35f);
                ring.startColor = ring.endColor = colour;
            }
            if (_age >= Seconds + Lag) Destroy(gameObject);
        }
    }
}
