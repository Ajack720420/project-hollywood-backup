using System.Collections.Generic;
using ProjectHollywood.Interaction;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// A gold outline and soft glow on whatever the local player's interact button would use right now: the door leaf,
    /// closet doors, seat, shelf, payphone or item behind the "[F] ..." prompt, so it's clear what the prompt means when
    /// several things are close together. Each of the target's meshes gets two temporary copies parented to it (so they
    /// swing with a door): an additive fill that also marks the object's footprint in the stencil (ProjectHollywood/Interact
    /// highlight), and the mesh grown by about a centimetre and a half in solid gold, shown only outside that footprint
    /// (ProjectHollywood/Interact outline). Fades in when the target changes and out when there's none, then the copies go.
    /// Local and presentation only; switched off on the GAMEPLAY settings page, with the gameplay HUD, and in menus.
    /// </summary>
    [DefaultExecutionOrder(240)]
    public sealed class InteractionHighlight : MonoBehaviour
    {
        /// <summary>Most meshes drawn for one target, and the biggest piece taken (bigger is scenery, not the thing).</summary>
        public const int MaxParts = 24;
        public const float MaxPartSize = 4.5f, FadeInSeconds = .16f, FadeOutSeconds = .14f;
        /// <summary>How far the outline stands out from the object's faces (metres).</summary>
        public const float OutlineWidth = .014f;
        public const string GlowName = "Interact glow";
        private static readonly int StrengthId = Shader.PropertyToID("_Strength"), SweepBaseId = Shader.PropertyToID("_SweepBase"),
            SweepHeightId = Shader.PropertyToID("_SweepHeight"), HullCenterId = Shader.PropertyToID("_HullCenter"), HullScaleId = Shader.PropertyToID("_HullScale");

        private struct Part { public Renderer source; public MeshRenderer fill, outline; public Vector4 hullCenter; public Vector3 halfExtent; }

        private static InteractionHighlight _instance;
        private readonly List<Part> _parts = new List<Part>();
        private readonly List<MeshRenderer> _found = new List<MeshRenderer>();
        private Component _target;
        private Material _fill, _outline;
        private MaterialPropertyBlock _block;
        private float _strength;
        private float _sweepBase, _sweepHeight = 1f;

        /// <summary>What is glowing now, and how many meshes (for tests).</summary>
        public static Component Target => _instance != null && _instance._strength > 0f ? _instance._target : null;
        public static int PartCount => _instance != null ? _instance._parts.Count : 0;
        public static float Strength => _instance != null ? _instance._strength : 0f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (_instance != null || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
            var go = new GameObject("Interaction highlight");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<InteractionHighlight>();
        }

        private void OnDestroy()
        {
            Release();
            if (_instance == this) _instance = null;
            if (_fill != null) Destroy(_fill);
            if (_outline != null) Destroy(_outline);
        }

        private void LateUpdate()
        {
            var wanted = Wanted();
            if (wanted != null && wanted != _target)
            {
                Release();
                _target = wanted;
                if (EnsureMaterials()) Collect(wanted);
                _strength = 0f;
            }
            float step = Time.unscaledDeltaTime;
            _strength = wanted != null ? Mathf.Min(1f, _strength + step / FadeInSeconds) : Mathf.Max(0f, _strength - step / FadeOutSeconds);
            if (_strength <= 0f) { if (wanted == null) { Release(); _target = null; } return; }
            if (_target == null) { Release(); return; }
            Present();
        }

        private static Component Wanted()
        {
            var local = NetworkPlayerCharacter.LocalPlayer;
            var match = MatchStateNetwork.Instance;
            if (local == null || !local.IsSpawned || !GameplayPreferences.InteractHighlight) return null;
            if (match == null || !match.IsSpawned || match.Phase.Value != MatchPhase.Playing) return null;
            if (UI.PlayerMenuUI.IsOpen || !UI.GameplayHudUI.IsEssentialHudVisible) return null;
            var target = local.CurrentInteractableTarget;
            return target != null && target.gameObject.activeInHierarchy ? target : null;
        }

        // The meshes that make up the target: a door's swinging leaf, a closet's leaves, otherwise everything under the
        // interactable that is small enough to be part of it.
        private void Collect(Component target)
        {
            Transform[] roots;
            if (target is DoorInteractable door) roots = new[] { door.hingePivot != null ? door.hingePivot : door.transform };
            else if (target is BuiltInClosetDoor closet && closet.leafPivots != null && closet.leafPivots.Length > 0) roots = closet.leafPivots;
            else if (target is IHighlightRoot elsewhere && elsewhere.HighlightRoot != null) roots = new[] { elsewhere.HighlightRoot };
            else roots = new[] { target.transform };
            var bounds = new Bounds();
            bool any = false;
            var sources = new List<(MeshRenderer renderer, Mesh mesh)>();
            foreach (var root in roots)
            {
                if (root == null) continue;
                root.GetComponentsInChildren(false, _found);
                foreach (var renderer in _found)
                {
                    if (sources.Count >= MaxParts) break;
                    if (Usable(renderer, out var mesh)) sources.Add((renderer, mesh));
                }
            }
            foreach (var (renderer, mesh) in sources)
            {
                var local = mesh.bounds;
                _parts.Add(new Part
                {
                    source = renderer, hullCenter = local.center, halfExtent = local.extents,
                    fill = Copy(renderer, mesh, _fill), outline = Copy(renderer, mesh, _outline),
                });
                if (any) bounds.Encapsulate(renderer.bounds); else { bounds = renderer.bounds; any = true; }
            }
            _sweepBase = any ? bounds.min.y : target.transform.position.y;
            _sweepHeight = any ? Mathf.Max(.3f, bounds.size.y) : 1f;
        }

        // A copy of one mesh drawn with one of the glow materials on every submesh, riding along with the original.
        private static MeshRenderer Copy(MeshRenderer source, Mesh mesh, Material material)
        {
            var go = new GameObject(GlowName) { layer = source.gameObject.layer };
            go.transform.SetParent(source.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            var materials = new Material[Mathf.Max(1, mesh.subMeshCount)];
            for (int i = 0; i < materials.Length; i++) materials[i] = material;
            renderer.sharedMaterials = materials;
            renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off; renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            renderer.allowOcclusionWhenDynamic = false;
            return renderer;
        }

        private void Release()
        {
            foreach (var part in _parts)
            {
                if (part.fill != null) Destroy(part.fill.gameObject);
                if (part.outline != null) Destroy(part.outline.gameObject);
            }
            _parts.Clear();
        }

        private static bool Usable(MeshRenderer renderer, out Mesh mesh)
        {
            mesh = null;
            if (renderer == null || !renderer.enabled || renderer.isPartOfStaticBatch || renderer.name == GlowName) return false;   // a batch would draw its neighbours too
            // Only the detailed level of a LOD group (the others would draw a second, coarser outline on top).
            if (renderer.name.StartsWith("LOD") && renderer.name != "LOD0") return false;
            if (renderer.bounds.size.magnitude > MaxPartSize) return false;
            if (renderer.GetComponentInParent<NetworkPlayerCharacter>() != null) return false;           // someone hiding inside
            if (!renderer.TryGetComponent<MeshFilter>(out var filter) || filter.sharedMesh == null) return false;
            mesh = filter.sharedMesh;
            return mesh.vertexCount > 0;
        }

        /// <summary>Per axis, the factor that grows a mesh of these half extents (object space, at this lossy scale) by
        /// <paramref name="width"/> metres on every face.</summary>
        public static Vector3 HullScale(Vector3 halfExtent, Vector3 lossyScale, float width)
        {
            float Axis(float extent, float scale) => 1f + width / Mathf.Max(.004f, Mathf.Abs(extent * scale));
            return new Vector3(Axis(halfExtent.x, lossyScale.x), Axis(halfExtent.y, lossyScale.y), Axis(halfExtent.z, lossyScale.z));
        }

        private bool EnsureMaterials()
        {
            if (_fill == null) _fill = Make("Vfx/InteractHighlight", "ProjectHollywood/Interact highlight");
            if (_outline == null) _outline = Make("Vfx/InteractOutline", "ProjectHollywood/Interact outline");
            _block ??= new MaterialPropertyBlock();
            return _fill != null && _outline != null;
        }

        private static Material Make(string resource, string shaderName)
        {
            var source = Resources.Load<Material>(resource);
            if (source != null) return new Material(source) { name = shaderName + " (runtime)" };
            var shader = Shader.Find(shaderName);
            return shader != null ? new Material(shader) { name = shaderName + " (runtime)" } : null;
        }

        private void Present()
        {
            // Eased in, then a gentle breathing so it reads as "you can use this" rather than a fixed decal.
            float eased = _strength * _strength * (3f - 2f * _strength);
            float breathe = .82f + .18f * Mathf.Sin(Time.unscaledTime * 3.6f);
            foreach (var part in _parts)
            {
                // The copy shows only while the original does (a door leaf hidden by a camera fade, a pickup taken).
                bool shown = part.source != null && part.source.enabled && part.source.gameObject.activeInHierarchy;
                if (part.fill != null)
                {
                    part.fill.enabled = shown;
                    _block.Clear();
                    _block.SetFloat(StrengthId, eased * breathe);
                    _block.SetFloat(SweepBaseId, _sweepBase);
                    _block.SetFloat(SweepHeightId, _sweepHeight);
                    part.fill.SetPropertyBlock(_block);
                }
                if (part.outline != null && part.source != null)
                {
                    part.outline.enabled = shown;
                    _block.Clear();
                    _block.SetFloat(StrengthId, eased);
                    _block.SetVector(HullCenterId, part.hullCenter);
                    _block.SetVector(HullScaleId, HullScale(part.halfExtent, part.source.transform.lossyScale, OutlineWidth));
                    part.outline.SetPropertyBlock(_block);
                }
            }
        }
    }
}
