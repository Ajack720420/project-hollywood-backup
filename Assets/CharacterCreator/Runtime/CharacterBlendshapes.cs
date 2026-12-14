using System.Collections.Generic;
using UnityEngine;

namespace SlopCreator.Characters
{
    /// <summary>
    /// Sets blendshapes by name on every SkinnedMeshRenderer of a character at once
    /// (body, eyes, teeth, tongue, brows, and later clothing/hair). The export pipeline gives
    /// every part the same shape names, so "jawOpen" or "FaceLongFace" moves all of them together.
    /// Weights are 0..1 (Unity stores 0..100 internally).
    /// </summary>
    [DisallowMultipleComponent]
    public class CharacterBlendshapes : MonoBehaviour
    {
        struct Target
        {
            public SkinnedMeshRenderer renderer;
            public int index;
        }

        readonly Dictionary<string, List<Target>> _targets = new();
        readonly Dictionary<string, float> _values = new();
        // art style layer (CharacterStyle): weight on the mesh = value * scale + offset. Get() and the sliders keep the value as set.
        readonly Dictionary<string, float> _styleOffsets = new();
        readonly Dictionary<string, float> _styleScales = new();
        readonly List<(string name, string a, string b)> _pairs = new();
        bool _built;

        /// <summary>Counts the rescans (<see cref="Build"/>): parts or their meshes changed. FaceRig re-reads its targets when it moves.</summary>
        public int BuildVersion { get; private set; }

        /// <summary>Garment shapes for two body sliders at once, e.g. "ClothBoth_Heavy_BodybuilderSize"
        /// (tools/blender_scripts/cloth_combos.py). Each garment shape is fitted on its own, so two sliders together could let
        /// the skin through; these follow the two body shapes and are never set directly.</summary>
        public const string PairPrefix = "ClothBoth_";

        /// <summary>Weight of a pair shape (cloth_combos.both_weight: keep in step). Zero unless both sliders are up.</summary>
        public static float PairWeight(float a, float b) => Mathf.Clamp01(2f * Mathf.Min(a, b));

        /// <summary>A shape was set (its name), or all were reset (null).</summary>
        public event System.Action<string> Changed;

        /// <summary>All blendshape names found on this character.</summary>
        public IEnumerable<string> Names
        {
            get
            {
                Build();
                return _targets.Keys;
            }
        }

        /// <summary>Rescan renderers (call after adding/removing clothing or hair).</summary>
        public void Build(bool force = false)
        {
            if (_built && !force) return;
            _targets.Clear();
            foreach (var smr in GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var mesh = smr.sharedMesh;
                if (mesh == null) continue;
                for (int i = 0; i < mesh.blendShapeCount; i++)
                {
                    var name = CleanName(mesh.GetBlendShapeName(i));
                    if (!_targets.TryGetValue(name, out var list))
                        _targets[name] = list = new List<Target>();
                    list.Add(new Target { renderer = smr, index = i });
                }
            }
            _built = true;
            BuildVersion++;
            _pairs.Clear();
            foreach (var name in _targets.Keys)
            {
                if (!name.StartsWith(PairPrefix, System.StringComparison.Ordinal)) continue;
                var two = name.Substring(PairPrefix.Length).Split('_');
                if (two.Length == 2) _pairs.Add((name, "Body" + two[0], "Body" + two[1]));
            }
            // re-apply remembered values to newly found renderers
            foreach (var kv in _values) Apply(kv.Key, kv.Value);
            foreach (var kv in _styleOffsets)
                if (!_values.ContainsKey(kv.Key)) Apply(kv.Key, 0f);
            ApplyPairs(null);
        }

        /// <summary>Shapes that always carry another shape's weight and are never set directly (follower -> leader), e.g. the bottoms' heavy
        /// tuck under a top (LayerTuck.HeavyShape) follows BodyHeavy.</summary>
        public static readonly Dictionary<string, string> Followers = new()
        {
            [LayerTuck.HeavyShape] = LayerTuck.HeavyBody,
            [HairClothPush.FitHeavy] = "BodyHeavy",
            [HairClothPush.FitMuscle] = "BodyBodybuilderSize",
            [HairClothPush.FitBust] = "BodySuperBreast",
            [HairClothPush.FitBelly] = "BodyPregnant",
        };

        /// <summary>The pair shapes that depend on a body shape (null: all of them), and the followers.</summary>
        void ApplyPairs(string changed)
        {
            foreach (var (name, a, b) in _pairs)
                if (changed == null || changed == a || changed == b)
                    Apply(name, PairWeight(Get(a), Get(b)));
            foreach (var kv in Followers)
                if ((changed == null || changed == kv.Value) && _targets.ContainsKey(kv.Key))
                    Apply(kv.Key, Get(kv.Value));
        }

        /// <summary>Some FBX importers prefix names ("Key 1.jawOpen"); keep only the shape name.</summary>
        public static string CleanName(string raw)
        {
            var dot = raw.LastIndexOf('.');
            return dot >= 0 ? raw.Substring(dot + 1) : raw;
        }

        public bool Has(string name)
        {
            Build();
            return _targets.ContainsKey(name);
        }

        public float Get(string name) => _values.TryGetValue(name, out var v) ? v : 0f;

        /// <summary>Set a shape on every part that has it. weight 0..1.</summary>
        public void Set(string name, float weight)
        {
            Build();
            _values[name] = weight;
            if (weight > 0.001f && (name == HairFollowShapes.ForeheadTall || name == HairFollowShapes.ForeheadShort ||
                                    name == HairFollowShapes.ForeheadWide || name == HairFollowShapes.ForeheadNarrow))
                HairFollowShapes.EnsureOnCharacter(gameObject);
            Apply(name, weight);
            if (name.StartsWith("eyeBlink", System.StringComparison.Ordinal))
                foreach (var n in LidAperture)
                    if (_values.ContainsKey(n) || _styleOffsets.ContainsKey(n)) Apply(n, Get(n));
            if (name.StartsWith("Body", System.StringComparison.Ordinal)) ApplyPairs(name);
            Changed?.Invoke(name);
        }

        /// <summary>
        /// Detailed male eye shapes that move the lid margins (tools/blender_scripts/face_shapes.py). eyeBlink = 1 closes the
        /// lids to one fixed place, so these fade out as the lids close: otherwise "eye openness: open" leaves a slit at
        /// every blink and "narrow" pushes one lid through the other. <see cref="Get"/> still returns the value as set.
        /// </summary>
        public static readonly HashSet<string> LidAperture = new()
        {
            "FaceEyesOpen", "FaceEyesNarrow", "FaceEyesBig", "FaceEyesSmall", "FaceLowerLidUp", "FaceLowerLidDown",
            PersonalFace.LidShape, AnimeFace.EyeShape,
        };

        /// <summary>Fade the <see cref="LidAperture"/> shapes by the blink the mesh shows (FaceRig, 2026-12-07): a face clip animates
        /// eyeBlink on the Body itself, and <see cref="Set"/> only knows the blinks set through it.</summary>
        public void ApplyLidAperture(float blinkLeft, float blinkRight)
        {
            Build();
            float fade = 1f - Mathf.Clamp01(0.5f * (blinkLeft + blinkRight));
            foreach (var n in LidAperture)
                if (_values.ContainsKey(n) || _styleOffsets.ContainsKey(n)) Apply(n, Get(n), fade);
        }

        /// <summary>The art style's face offsets (ArtStyles.FaceOffsets): added to the shapes' own values on the mesh, so an anime face
        /// sits on top of whatever the sliders say and switching back gives the same face. Replaces the previous offsets.</summary>
        public void SetStyleOffsets(IReadOnlyDictionary<string, float> offsets)
        {
            Build();
            var touched = new List<string>(_styleOffsets.Keys);
            _styleOffsets.Clear();
            if (offsets != null)
                foreach (var kv in offsets)
                {
                    _styleOffsets[kv.Key] = kv.Value;
                    touched.Add(kv.Key);
                }
            foreach (var n in touched) Apply(n, Get(n));
        }

        /// <summary>Scale one shape's value on the mesh for the art style (1 = as set): anime keeps half of a personal face.</summary>
        public void SetStyleScale(string name, float scale)
        {
            Build();
            if (Mathf.Approximately(scale, 1f)) _styleScales.Remove(name);
            else _styleScales[name] = scale;
            Apply(name, Get(name));
        }

        /// <summary>The offset the art style adds to a shape (0 = none).</summary>
        public float StyleOffset(string name) => _styleOffsets.TryGetValue(name, out var v) ? v : 0f;

        void Apply(string name, float weight, float apertureFade = -1f)
        {
            if (!_targets.TryGetValue(name, out var list)) return;
            if (_styleScales.TryGetValue(name, out var scale)) weight *= scale;
            if (_styleOffsets.TryGetValue(name, out var offset)) weight += offset;
            if (LidAperture.Contains(name))
                weight *= apertureFade >= 0f ? apertureFade : 1f - Mathf.Clamp01(0.5f * (Get("eyeBlinkLeft") + Get("eyeBlinkRight")));
            float max = name.StartsWith(NecklaceFit.Prefix, System.StringComparison.Ordinal) ? 3.2f : 2f;
            float w = Mathf.Clamp(weight, -1f, max) * 100f;
            foreach (var t in list)
                if (t.renderer) t.renderer.SetBlendShapeWeight(t.index, w);
        }

        public void ResetAll()
        {
            Build();
            foreach (var list in _targets.Values)
                foreach (var t in list)
                    if (t.renderer) t.renderer.SetBlendShapeWeight(t.index, 0f);
            _values.Clear();
            foreach (var kv in _styleOffsets) Apply(kv.Key, 0f);
            Changed?.Invoke(null);
        }
    }
}
