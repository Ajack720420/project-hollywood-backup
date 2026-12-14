using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SlopCreator.Characters
{
    /// <summary>
    /// Art styles of the creator. Every style uses the same character: the same meshes, sliders, hair, clothes, decals, recipes,
    /// lip sync and Photo Match. A style only changes how it is drawn (the character shaders' toon mode + outlines) and lays a
    /// small face offset over the sliders (bigger eyes, smaller nose...), without touching the slider values themselves.
    /// Recipe field <c>style</c>: "" or "realistic" = realistic, "anime" = anime.
    /// </summary>
    public static class ArtStyles
    {
        public const string Realistic = "realistic";
        public const string Anime = "anime";
        public static readonly string[] All = { Realistic, Anime };

        public static string Normalize(string style) =>
            LiteEdition.HasAnime && string.Equals(style?.Trim(), Anime, StringComparison.OrdinalIgnoreCase) ? Anime : Realistic;

        public static bool IsAnime(string style) => Normalize(style) == Anime;

        public static string Label(string style) => IsAnime(style) ? "Anime" : "Realistic";

        /// <summary>Anime face proportions, added on top of the recipe's own sliders (CharacterBlendshapes style offsets):
        /// bigger, more open eyes set flush in a flatter brow, a small narrow nose, thinner lips, a narrower jaw and chin. The man
        /// has the detailed sliders; the woman's head only has GoE's broad shapes (her eyes grow in the eye shader).</summary>
        /// The structure itself comes from AnimeFace's two generated shapes (big eyes; small nose, small mouth, V jaw, pointed chin);
        /// the sliders below smooth the rest: a flat brow ridge, eyes set flush, a flatter profile, thinner lips and a sharp upward
        /// tilt. The man also gets a slightly lowered brow (the determined shonen look).
        static readonly Dictionary<string, float> MaleAnimeFace = new()
        {
            { AnimeFace.FaceShape, 1f },
            { AnimeFace.EyeShape, 1f },
            { "FaceEyesShallow", 0.35f },
            { "FaceBrowRidgeFlat", 0.70f },
            { "FaceEyeTiltUp", 0.35f },
            { "FaceLipUpperThin", 0.40f },
            { "FaceLipLowerThin", 0.30f },
            { "FaceFlattenFace", 0.25f },
            { "FaceCheekFull", 0.35f },
            { "browDownLeft", 0.22f },
            { "browDownRight", 0.22f },
        };

        static readonly Dictionary<string, float> FemaleAnimeFace = new()
        {
            { AnimeFace.FaceShape, 1f },
            { AnimeFace.EyeShape, 1f },
            { "FaceFlattenFace", 0.30f },
        };

        static readonly Dictionary<string, float> None = new();

        public static IReadOnlyDictionary<string, float> FaceOffsets(string style, string bodyType) =>
            !IsAnime(style) ? None : bodyType == "Female" ? FemaleAnimeFace : MaleAnimeFace;

        /// <summary>How much of a person's own face (Photo Match personal face) shows in the style: anime keeps the likeness's
        /// broad shape but not every bump of a real face.</summary>
        public static float PersonalFaceScale(string style) => IsAnime(style) ? 0.5f : 1f;
    }

    /// <summary>
    /// Draws one character in its art style (<see cref="ArtStyles"/>). Added by CharacterRecipeApplier.ApplyStyle. It writes the toon
    /// switches into every renderer's MaterialPropertyBlock (keeping what other components put there), keeps the skull centre the
    /// toon normals bend toward up to date, and sets the style's face offsets on CharacterBlendshapes.
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public class CharacterStyle : MonoBehaviour
    {
        [Tooltip("realistic or anime (ArtStyles). Set it with Set(); the recipe's style field drives it.")]
        [SerializeField] string style = ArtStyles.Realistic;
        [SerializeField] string bodyType = "Male";

        [Header("Anime look")]
        [Tooltip("Ink outline width in pixels at 1080p (skin and solid hair)")]
        public float outlineWidth = 2.4f;
        [Tooltip("Outline width of clothing in pixels at 1080p")]
        public float clothOutlineWidth = 2.0f;
        [Tooltip("Widest outline on the model, millimetres (lines thin out with distance)")]
        public float outlineMaxMm = 3f;
        [Tooltip("Shade tint of the skin (multiplies the albedo in shadow; more saturated and a little red-violet)")]
        public Color skinShade = new Color(0.80f, 0.60f, 0.64f);
        public Color hairShade = new Color(0.62f, 0.62f, 0.76f);
        public Color clothShade = new Color(0.68f, 0.64f, 0.78f);
        [Tooltip("Width of the soft edge between lit and shade (in N.L)")]
        public float shadeSoftness = 0.03f;

        public string Style => style;
        public bool IsAnime => style == ArtStyles.Anime;

        static readonly int ToonId = Shader.PropertyToID("_Toon");
        static readonly int OutlineWidthId = Shader.PropertyToID("_OutlineWidth");
        static readonly int OutlineColorId = Shader.PropertyToID("_OutlineColor");
        static readonly int ToonShadeId = Shader.PropertyToID("_ToonShade");
        static readonly int ToonHeadId = Shader.PropertyToID("_ToonHead");

        // jewelry and other small pieces: a thin line only (a 3 mm line round a 5 mm chain link turns it black)
        static readonly HashSet<string> FineSlots = new()
        {
            "Cloth" + ClothingSlot.Eyewear, "Cloth" + ClothingSlot.Neck, "Cloth" + ClothingSlot.Ears, "Cloth" + ClothingSlot.Wrist,
            "Cloth" + ClothingSlot.Rings, "Cloth" + ClothingSlot.Bracelet, "Cloth" + ClothingSlot.Accessory,
        };

        MaterialPropertyBlock _mpb;
        readonly List<(SkinnedMeshRenderer renderer, Mesh original)> _animeMeshes = new(); // meshes swapped for their anime copies
        bool _written;          // the toon switches are in the renderers' blocks (so going back to realistic must clear them)
        int _frame;
        Transform _head;
        Vector3 _headLocal;     // skull centre in the Head bone's space
        bool _headMeasured;
        Vector4 _lastHead;

        /// <summary>Switch the style. bodyType picks the face offsets (the male head has the detailed sliders).</summary>
        public void Set(string newStyle, string body)
        {
            style = ArtStyles.Normalize(newStyle);
            bodyType = body == "Female" ? "Female" : "Male";
            WriteFaceOffsets(style);
            _headMeasured = false;
            Refresh();
        }

        /// <summary>The style's face offsets and personal-face scale on CharacterBlendshapes (they live there, not serialized).</summary>
        void WriteFaceOffsets(string s)
        {
            if (!TryGetComponent<CharacterBlendshapes>(out var shapes)) return;
            shapes.SetStyleOffsets(ArtStyles.FaceOffsets(s, bodyType));
            float k = ArtStyles.PersonalFaceScale(s);
            shapes.SetStyleScale(PersonalFace.Shape, k);
            shapes.SetStyleScale(PersonalFace.LidShape, k);
        }

        // anime characters whose skull centre is refreshed right before every render (edit mode and batch renders have no LateUpdate)
        static readonly HashSet<CharacterStyle> Live = new();
        static bool _hooked;

        static void BeforeRender(ScriptableRenderContext context, List<Camera> cameras)
        {
            foreach (var s in Live)
                if (s != null && s.IsAnime) s.UpdateHead(false);
        }

        void OnEnable()
        {
            Live.Add(this);
            if (!_hooked)
            {
                RenderPipelineManager.beginContextRendering += BeforeRender;
                _hooked = true;
            }
            // the face offsets come back with the toon look (2026-12-07: OnDisable takes them off; an anime character enabled again,
            // or instantiated, got the toon materials and meshes without the style's slider offsets)
            if (IsAnime && gameObject.scene.IsValid()) WriteFaceOffsets(style);
            Refresh();
        }

        void OnDisable()
        {
            Live.Remove(this);
            ToonOutlineGate.Release(this);   // the materials' outline pass goes off with the last anime character
            if (!_written) return;
            var keep = style;
            style = ArtStyles.Realistic;
            WriteFaceOffsets(style);   // a disabled style leaves a realistic face: no anime slider offsets, the whole personal face
            Refresh();
            style = keep;
        }

        void OnValidate()
        {
            style = ArtStyles.Normalize(style);
            if (isActiveAndEnabled) Refresh();
        }

        void LateUpdate()
        {
            if (!IsAnime) return;
            // parts attached later (a new hairstyle, clothes, a beard) pick the style up within a few frames even when nothing calls
            // Refresh; the skull centre follows the head every frame
            if (++_frame % 15 == 0) Refresh();
            else UpdateHead(false);
        }

        /// <summary>Write the style into every renderer of the character (call after parts or colors change).</summary>
        public void Refresh()
        {
            bool anime = IsAnime;
            if (!gameObject.scene.IsValid()) return; // never touch prefab assets
            // the materials' outline pass (LightMode SRPDefaultUnlit) is off in the assets: an anime character turns it on for what it
            // wears, a realistic one gives it back (ToonOutlineGate; a dressed realistic man drawing it cost ~0.6 ms of frame time for nothing)
            Renderer[] renderers = null;
            if (anime)
            {
                renderers = GetComponentsInChildren<Renderer>(true);
                ToonOutlineGate.Wear(this, renderers);
            }
            else ToonOutlineGate.Release(this);
            WearFace(anime);
            if (!anime && !_written) return; // realistic characters that were never anime keep their blocks untouched
            _mpb ??= new MaterialPropertyBlock();
            var look = GetComponent<CharacterAppearance>();
            Vector4 head = anime ? HeadSphere() : Vector4.zero;
            _lastHead = head;
            foreach (var r in renderers ?? GetComponentsInChildren<Renderer>(true))
            {
                if (!(r is SkinnedMeshRenderer) && !(r is MeshRenderer)) continue;
                var (width, color, shade) = anime ? LookOf(r, look) : (0f, Vector4.zero, Vector4.zero);
                Write(r, anime ? 1f : 0f, width, color, shade, UsesHead(r) ? head : Vector4.zero);
            }
            _written = anime;
        }

        void Write(Renderer r, float toon, float width, Vector4 color, Vector4 shade, Vector4 head)
        {
            // the renderer's own block, and every per-material block other components made (those replace the renderer's block for
            // their material, so the switches must be in them too). Never create a per-material block: it would hide the renderer's.
            r.GetPropertyBlock(_mpb);
            Fill(_mpb, toon, width, color, shade, head);
            r.SetPropertyBlock(_mpb);
            int n = r.sharedMaterials.Length;
            for (int i = 0; i < n; i++)
            {
                r.GetPropertyBlock(_mpb, i);
                if (_mpb.isEmpty) continue;
                Fill(_mpb, toon, width, color, shade, head);
                r.SetPropertyBlock(_mpb, i);
            }
        }

        /// <summary>Anime face structure on (copies of the head's meshes with AnimeFace's shapes) or off (the originals back).</summary>
        void WearFace(bool anime)
        {
            bool changed = false;
            if (anime)
            {
                foreach (var swap in AnimeFace.Wear(gameObject))
                {
                    // a renderer swapped again (its mesh was replaced meanwhile, e.g. a new personal face) keeps one entry
                    _animeMeshes.RemoveAll(s => s.renderer == swap.renderer);
                    _animeMeshes.Add(swap);
                    changed = true;
                }
            }
            else if (_animeMeshes.Count > 0)
            {
                foreach (var (r, original) in _animeMeshes) AnimeFace.TakeOff(r, original);
                _animeMeshes.Clear();
                AnimeFace.Sweep();   // copies of meshes that went meanwhile (a personal face's) go now, not at the next anime character
                changed = true;
            }
            _animeMeshes.RemoveAll(s => s.renderer == null);
            // the new shapes get their weights (style offsets), and every remembered slider value is set on the new meshes
            if (changed && TryGetComponent<CharacterBlendshapes>(out var shapes)) shapes.Build(true);
        }

        static void Fill(MaterialPropertyBlock b, float toon, float width, Vector4 color, Vector4 shade, Vector4 head)
        {
            b.SetFloat(ToonId, toon);
            b.SetFloat(OutlineWidthId, width);
            b.SetVector(OutlineColorId, color);
            b.SetVector(ToonShadeId, shade);
            b.SetVector(ToonHeadId, head);
        }

        static bool UsesHead(Renderer r) =>
            r.name == "Body" || r.name.StartsWith("Hair:", StringComparison.Ordinal) || r.name.StartsWith("Brows:", StringComparison.Ordinal)
            || r.name.StartsWith("HairStrands:", StringComparison.Ordinal);

        /// <summary>Outline width (px), outline color (linear rgb, a = widest mm) and shade tint (rgb, a = edge softness) of one part.</summary>
        (float width, Vector4 color, Vector4 shade) LookOf(Renderer r, CharacterAppearance look)
        {
            string n = r.name;
            int colon = n.IndexOf(':');
            string slot = colon > 0 ? n.Substring(0, colon) : n;
            var ink = new Vector4(0.012f, 0.010f, 0.011f, outlineMaxMm);
            Vector4 Shade(Color c) => new Vector4(c.r, c.g, c.b, shadeSoftness);

            if (n == "Body")
            {
                // the skin's line is a deep version of the skin itself (a black line on deep skin reads as a cut-out)
                Color skin = look != null ? SkinToneModel.Albedo(look.skinTone, look.undertone) : new Color(0.1f, 0.05f, 0.03f);
                return (outlineWidth, new Vector4(skin.r * 0.16f, skin.g * 0.12f, skin.b * 0.12f, outlineMaxMm), Shade(skinShade));
            }
            if (slot == "Hair")
            {
                Color hair = look != null ? look.hairColor.linear : Color.black;
                return (outlineWidth * 0.9f, new Vector4(hair.r * 0.25f + 0.008f, hair.g * 0.25f + 0.007f, hair.b * 0.25f + 0.008f, outlineMaxMm),
                        Shade(hairShade));
            }
            // GPU strands (HairStrandRenderer's "HairStrands:GPU"): hair shading, no outline pass in that shader
            if (slot == "HairStrands") return (0f, ink, Shade(hairShade));
            if (slot == "Brows" || slot == "Lashes" || slot == "Beard" || slot == CharacterRecipeApplier.BeardShellSlot || n == "Eyebrows")
                return (0f, ink, Shade(hairShade));
            if (slot.StartsWith("Cloth", StringComparison.Ordinal))
            {
                if (FineSlots.Contains(slot)) return (clothOutlineWidth * 0.5f, new Vector4(ink.x, ink.y, ink.z, 0.6f), Shade(clothShade));
                return (clothOutlineWidth, ink, Shade(clothShade));
            }
            // eyes, teeth, tongue and the rest: toon shading, no line
            return (0f, ink, Shade(skinShade));
        }

        // ---------------------------------------------------------------------------------------------------------------
        // skull centre: the toon normals of the face and the hair bend toward a sphere round it (no blotchy cel shadows)

        void UpdateHead(bool force)
        {
            var head = HeadSphere();
            if (!force && (head - _lastHead).sqrMagnitude < 1e-8f) return;
            _lastHead = head;
            _mpb ??= new MaterialPropertyBlock();
            foreach (var r in GetComponentsInChildren<Renderer>(true))
            {
                if (!(r is SkinnedMeshRenderer) && !(r is MeshRenderer)) continue;
                if (!UsesHead(r)) continue;
                r.GetPropertyBlock(_mpb);
                _mpb.SetVector(ToonHeadId, head);
                r.SetPropertyBlock(_mpb);
                for (int i = 0; i < r.sharedMaterials.Length; i++)
                {
                    r.GetPropertyBlock(_mpb, i);
                    if (_mpb.isEmpty) continue;
                    _mpb.SetVector(ToonHeadId, head);
                    r.SetPropertyBlock(_mpb, i);
                }
            }
        }

        /// <summary>xyz = skull centre in world space, w = radius. Measured once per style switch from the eyes (6.5 cm behind the
        /// eyeballs' centre, 1.5 cm below: the middle of the face's curve), then carried by the Head bone.</summary>
        Vector4 HeadSphere()
        {
            if (!_headMeasured)
            {
                _head = FindBone("Head", HumanBodyBones.Head);
                var leftEye = FindBone("LeftEye", HumanBodyBones.LeftEye);
                var rightEye = FindBone("RightEye", HumanBodyBones.RightEye);
                Vector3 eyeCentre;
                if (leftEye != null && rightEye != null) eyeCentre = 0.5f * (leftEye.position + rightEye.position);
                else
                {
                    SkinnedMeshRenderer eyes = null;
                    foreach (var smr in GetComponentsInChildren<SkinnedMeshRenderer>(true))
                        if (smr.name == "Eyes") eyes = smr;
                    if (eyes == null) return Vector4.zero;
                    eyeCentre = eyes.bounds.center;
                }
                if (_head == null) return Vector4.zero;
                // behind and below the eyes as the HEAD faces now (2026-12-07: the root's axes, so a style switched while the head was
                // turned or bowed put the centre off to one side for good): the head's skinning matrix turns the body frame's -Z / -Y
                Vector3 back = -transform.forward, down = -transform.up;
                var body = BodyBind.BodyRenderer(gameObject);
                var bind = BodyBind.Of(body);
                if (bind != null)
                {
                    int hi = Array.IndexOf(body.bones, _head);
                    var binds = body.sharedMesh.bindposes;
                    if (hi >= 0 && hi < binds.Length)
                    {
                        var skin = _head.localToWorldMatrix * binds[hi];
                        var bodyToMesh = bind.meshToBody.inverse;
                        var b = skin.MultiplyVector(bodyToMesh.MultiplyVector(Vector3.back));
                        var d = skin.MultiplyVector(bodyToMesh.MultiplyVector(Vector3.down));
                        if (b.sqrMagnitude > 1e-12f && d.sqrMagnitude > 1e-12f)
                        {
                            back = b.normalized;
                            down = d.normalized;
                        }
                    }
                }
                _headLocal = _head.InverseTransformPoint(eyeCentre + back * 0.065f * transform.lossyScale.z + down * 0.015f * transform.lossyScale.y);
                _headMeasured = true;
            }
            if (_head == null) return Vector4.zero;
            float radius = (bodyType == "Female" ? 0.12f : 0.13f) * transform.lossyScale.y;
            Vector3 c = _head.TransformPoint(_headLocal);
            return new Vector4(c.x, c.y, c.z, radius);
        }

        Transform FindBone(string boneName, HumanBodyBones humanBone)
        {
            var animator = GetComponentInChildren<Animator>();
            if (animator != null && animator.isHuman)
            {
                var t = animator.GetBoneTransform(humanBone);
                if (t != null) return t;
            }
            foreach (var t in GetComponentsInChildren<Transform>(true))
                if (t.name == boneName) return t;
            return null;
        }
    }
}
