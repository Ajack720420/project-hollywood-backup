using System.Collections.Generic;
using ProjectHollywood.Interaction;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>An opened back window as an interactable: "[F / Space] Dive out the window" (or climb back in), guests only.</summary>
    public sealed class EscapeWindowProp : MonoBehaviour, IInteractable, IHighlightRoot
    {
        public int index;
        public Transform unit;
        public Transform HighlightRoot => unit != null ? unit : transform;

        public string GetPromptText(NetworkPlayerCharacter player)
        {
            var match = MatchStateNetwork.Instance;
            if (match == null || player == null || !match.CanDiveWindow(player, index, out bool fromInside)) return string.Empty;
            return fromInside ? "[F / Space] Dive out the window" : "[F / Space] Climb in the window";
        }

        public bool CanInteract(NetworkPlayerCharacter player) => MatchStateNetwork.Instance != null && MatchStateNetwork.Instance.CanDiveWindow(player, index, out _);

        public void InteractServer(NetworkPlayerCharacter player) => MatchStateNetwork.Instance?.DiveWindowServer(player, index);
    }

    /// <summary>
    /// Draws the replicated back windows (MatchStateNetwork.EscapeWindows) open on every peer: the window unit's glass
    /// goes (the frame stays), and a trigger in the opening carries the dive prompt. Rebuilt when the list changes; the
    /// glass comes back when the match scene goes.
    /// </summary>
    public sealed class EscapeWindowPresenter : MonoBehaviour
    {
        private static EscapeWindowPresenter _instance;
        private readonly List<(Renderer renderer, Material[] original)> _opened = new List<(Renderer, Material[])>();
        private readonly List<EscapeWindowProp> _props = new List<EscapeWindowProp>();
        private int _built = -1;
        private Material _clear;

        /// <summary>The window unit behind slot <paramref name="index"/>, on this peer (null if not found).</summary>
        public static Transform WindowUnit(int index) =>
            _instance != null && index >= 0 && index < _instance._props.Count && _instance._props[index] != null ? _instance._props[index].unit : null;

        public static int OpenedCount => _instance != null ? _instance._props.Count : 0;

        private void Awake() => _instance = this;

        private void OnDestroy()
        {
            Restore();
            if (_instance == this) _instance = null;
            if (_clear != null) Destroy(_clear);
        }

        private void Update()
        {
            var match = MatchStateNetwork.Instance;
            int count = match != null && match.IsSpawned && match.EscapeWindows != null ? match.EscapeWindows.Count : 0;
            if (count == _built) return;
            Restore();
            _built = count;
            for (int i = 0; i < count; i++) Open(i, match.EscapeWindows[i]);
        }

        private void Open(int index, EscapeWindowSlot slot)
        {
            Transform unit = null;
            if (slot.house < HouseLayout.All.Count)
            {
                float best = 1.5f;
                foreach (var window in HouseLayout.All[slot.house].windows)
                {
                    if (!HouseLayout.WindowBounds(window, out var b)) continue;
                    float d = Vector2.Distance(new Vector2(b.center.x, b.center.z), new Vector2(slot.face.x, slot.face.z)) + Mathf.Abs(b.min.y - slot.sill);
                    if (d < best) { best = d; unit = window; }
                }
            }
            if (unit != null) RemoveGlass(unit);

            var go = new GameObject("Escape window " + index) { layer = 2 };   // Ignore Raycast: never blocks a shot, a camera or a sight line
            go.transform.SetPositionAndRotation(slot.face, Quaternion.LookRotation(slot.outward));
            go.transform.SetParent(transform, true);
            var trigger = go.AddComponent<BoxCollider>();
            trigger.isTrigger = true;
            float floor = slot.inside.y, height = Mathf.Max(.8f, slot.top - floor);
            trigger.center = new Vector3(0f, (floor + height * .5f) - slot.face.y, 0f);
            trigger.size = new Vector3(Mathf.Max(.6f, slot.width), height, 1.6f);
            var prop = go.AddComponent<EscapeWindowProp>();
            prop.index = index; prop.unit = unit;
            _props.Add(prop);
        }

        // The glass panes go; the frame, sash and sill stay, so it reads as a window left wide open.
        private void RemoveGlass(Transform unit)
        {
            foreach (var renderer in unit.GetComponentsInChildren<Renderer>(true))
            {
                var materials = renderer.sharedMaterials;
                bool changed = false;
                var next = (Material[])materials.Clone();
                for (int i = 0; i < next.Length; i++)
                {
                    if (next[i] == null) continue;
                    string name = next[i].name;
                    if (name.IndexOf("Glass", System.StringComparison.OrdinalIgnoreCase) < 0 || name.IndexOf("GlassBlock", System.StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    next[i] = Clear(); changed = true;
                }
                if (!changed) continue;
                _opened.Add((renderer, materials));
                renderer.sharedMaterials = next;
            }
        }

        // An invisible stand-in for the glass: the blood decal's transparent material at zero alpha (always in the build).
        private Material Clear()
        {
            if (_clear != null) return _clear;
            var source = Resources.Load<Material>("Vfx/Vfx_BloodDecal");
            _clear = source != null ? new Material(source) { name = "Open window (no glass)" } : new Material(Shader.Find("Universal Render Pipeline/Lit"));
            if (_clear.HasProperty("_BaseColor")) _clear.SetColor("_BaseColor", new Color(1f, 1f, 1f, 0f));
            if (_clear.HasProperty("_BaseMap")) _clear.SetTexture("_BaseMap", Texture2D.whiteTexture);
            return _clear;
        }

        private void Restore()
        {
            foreach (var (renderer, original) in _opened) if (renderer != null) renderer.sharedMaterials = original;
            _opened.Clear();
            foreach (var prop in _props) if (prop != null) Destroy(prop.gameObject);
            _props.Clear();
            _built = -1;
        }
    }
}
