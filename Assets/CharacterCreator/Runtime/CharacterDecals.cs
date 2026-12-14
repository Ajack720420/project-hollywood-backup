using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;

namespace SlopCreator.Characters
{
    /// <summary>
    /// Tattoos, freckles, beauty marks, scars and wrinkles of one character. They are baked once, when they change, into one
    /// map in the body's UV space (plus a relief map when a decal has one), projected in 3D onto the bind pose: they cross UV
    /// seams cleanly, follow every pose and slider, and cost the skin shader one texture read however many there are.
    /// Characters without decals keep no textures and skip the read.
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public class CharacterDecals : MonoBehaviour
    {
        public SkinDecalLibrary library;
        [Tooltip("Map size in pixels. 2048 is about 2.5 pixels per mm on the face; crowds can use 1024.")]
        public int resolution = 2048;
        [SerializeField] List<DecalSetting> worn = new List<DecalSetting>();
        [SerializeField] PhotoSkinSetting skin = new PhotoSkinSetting();
        [SerializeField] PhotoBeardSetting beard = new PhotoBeardSetting();

        RenderTexture _color, _relief;
        Texture2D _photo, _hair;
        string _photoOf = "", _hairOf = "";
        string _baked = "";
        MaterialPropertyBlock _mpb;

        static Material _bake;
        static readonly int DecalMap = Shader.PropertyToID("_DecalMap");
        static readonly int DecalRelief = Shader.PropertyToID("_DecalRelief");
        static readonly int DecalOn = Shader.PropertyToID("_DecalOn");
        static readonly int DecalReliefOn = Shader.PropertyToID("_DecalReliefOn");
        static readonly int DecalStrength = Shader.PropertyToID("_DecalStrength");
        static readonly int Work = Shader.PropertyToID("_SlopDecalWork");
        static readonly int Work2 = Shader.PropertyToID("_SlopDecalWork2");

        struct Job
        {
            public SkinDecalLibrary.Entry entry;
            public DecalSetting set;
            public DecalPlacements.Frame frame;
        }

        public IReadOnlyList<DecalSetting> Worn => worn;
        /// <summary>The person's own skin under the decals (Photo Match), empty for most characters.</summary>
        public PhotoSkinSetting Skin => skin;
        /// <summary>The baked color map (RGB = skin multiplier x0.5), null without decals.</summary>
        public RenderTexture ColorMap => _color;
        public RenderTexture ReliefMap => _relief;

        void OnEnable() => Refresh();

        void OnDisable()
        {
            Release();
            DropPhoto();
            // the skin must not keep sampling the maps just destroyed (the block outlives this component)
            if (!gameObject.scene.IsValid()) return;
            var body = BodyBind.BodyRenderer(gameObject);
            if (body == null) return;
            _mpb ??= new MaterialPropertyBlock();
            body.GetPropertyBlock(_mpb, 0);
            _mpb.SetFloat(DecalOn, 0f);
            _mpb.SetFloat(DecalReliefOn, 0f);
            _mpb.SetTexture(DecalMap, Texture2D.grayTexture);
            _mpb.SetTexture(DecalRelief, Texture2D.grayTexture);
            body.SetPropertyBlock(_mpb, 0);
        }

        void Update()
        {
            // render textures lose their content when the graphics device resets
            if (_color == null || _color.IsCreated()) return;
            _baked = "";
            Refresh();
        }

        public void Apply(IEnumerable<DecalSetting> decals)
        {
            worn.Clear();
            if (decals != null)
                foreach (var d in decals)
                    if (d != null) worn.Add(d.Clone());
            Refresh();
        }

        /// <summary>The decals, and the person's own skin and facial hair paint from a photo (null or empty: none).</summary>
        public void SetAll(IEnumerable<DecalSetting> decals, PhotoSkinSetting photo, PhotoBeardSetting facialHair = null)
        {
            skin = photo != null ? photo.Clone() : new PhotoSkinSetting();
            beard = facialHair != null ? facialHair.Clone() : new PhotoBeardSetting();
            Apply(decals);
        }

        bool HasSkin => skin != null && skin.Has && skin.strength > 0.001f && skin.rect.z > 0f && skin.rect.w > 0f;

        /// <summary>The map holds a person's own skin or facial hair (measured: worn exactly as strong as it is, unlike ink).</summary>
        public bool HasPhotoMaps => HasSkin || HasBeard;

        bool HasBeard => beard != null && beard.Has && beard.strength > 0.001f;

        static Texture2D Map(ref Texture2D have, ref string of, string jpg)
        {
            if (have != null && of == jpg) return have;
            PhotoBeard.Kill(have);
            have = PhotoBeard.LoadMap(jpg);
            of = have != null ? jpg : "";
            return have;
        }

        void DropPhoto()
        {
            PhotoBeard.Kill(_photo);
            PhotoBeard.Kill(_hair);
            _photo = _hair = null;
            _photoOf = _hairOf = "";
        }

        /// <summary>Bake when something changed, and hand the maps to the skin material.</summary>
        void Refresh()
        {
            if (!gameObject.scene.IsValid()) return; // never touch prefab assets
            var body = BodyBind.BodyRenderer(gameObject);
            if (body == null || body.sharedMesh == null) return;
            // photo maps no longer worn go now (they stayed in memory until the component went)
            if (!HasSkin && _photo != null) { PhotoBeard.Kill(_photo); _photo = null; _photoOf = ""; }
            if (!HasBeard && _hair != null) { PhotoBeard.Kill(_hair); _hair = null; _hairOf = ""; }
            string key = Key(body.sharedMesh);
            if (key != _baked)
            {
                if (worn.Count == 0 && !HasSkin && !HasBeard) { Release(); _baked = key; }
                else if (library == null || library.bakeShader == null) Release(); // not marked baked: a library set later bakes
                else if (Bake(body)) _baked = key;                                 // a failed bake (no body frame yet) is tried again
            }
            _mpb ??= new MaterialPropertyBlock();
            body.GetPropertyBlock(_mpb, 0);
            _mpb.SetFloat(DecalOn, _color != null ? 1f : 0f);
            _mpb.SetFloat(DecalReliefOn, _relief != null ? 1f : 0f);
            if (TryGetComponent<CharacterAppearance>(out var look)) _mpb.SetFloat(DecalStrength, CharacterAppearance.DecalStrengthOf(look.skinTone, HasPhotoMaps));
            _mpb.SetTexture(DecalMap, _color != null ? (Texture)_color : Texture2D.grayTexture);
            _mpb.SetTexture(DecalRelief, _relief != null ? (Texture)_relief : Texture2D.grayTexture);
            body.SetPropertyBlock(_mpb, 0);
        }

        string Key(Mesh mesh)
        {
            if (worn.Count == 0 && !HasSkin && !HasBeard) return "none";
            var sb = new StringBuilder(mesh.GetHashCode().ToString()).Append('|').Append(resolution);
            if (HasSkin) sb.Append('|').Append(skin.jpg.GetHashCode()).Append('|').Append(skin.strength.ToString("0.000")).Append('|').Append(skin.rect.ToString("F5"));
            if (HasBeard) sb.Append('|').Append(beard.jpg.GetHashCode()).Append('|').Append(beard.strength.ToString("0.000")).Append('|').Append(beard.rect.ToString("F5"));
            foreach (var d in worn) sb.Append('|').Append(JsonUtility.ToJson(d));
            return sb.ToString();
        }

        void Release()
        {
            Free(ref _color);
            Free(ref _relief);
            _baked = "";
        }

        static void Free(ref RenderTexture rt)
        {
            if (rt == null) return;
            rt.Release();
            if (Application.isPlaying) Destroy(rt);
            else DestroyImmediate(rt);
            rt = null;
        }

        static RenderTexture Map(string name, int size)
        {
            var rt = new RenderTexture(size, size, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear)
            {
                name = name, useMipMap = true, autoGenerateMips = false, filterMode = FilterMode.Trilinear, anisoLevel = 4,
                wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave,
            };
            rt.Create();
            return rt;
        }

        bool Bake(SkinnedMeshRenderer body)
        {
            var bind = BodyBind.Of(body);
            if (bind == null) return false;
            if (_bake == null || _bake.shader != library.bakeShader)
            {
                if (_bake != null) { if (Application.isPlaying) Destroy(_bake); else DestroyImmediate(_bake); }
                _bake = new Material(library.bakeShader) { hideFlags = HideFlags.HideAndDontSave };
            }
            int size = Mathf.Clamp(resolution, 256, 4096);

            var jobs = new List<Job>();
            bool relief = false;
            foreach (var d in worn)
            {
                var entry = library.Find(d.id);
                if (entry == null || entry.albedo == null) continue;
                var spot = DecalPlacements.Find(string.IsNullOrEmpty(d.placement) ? entry.placement : d.placement);
                if (spot == null) continue;
                foreach (var f in spot.Frames(bind)) jobs.Add(new Job { entry = entry, set = d, frame = f });
                relief |= entry.normal != null;
            }
            var photo = HasSkin ? Map(ref _photo, ref _photoOf, skin.jpg) : null;
            var hair = HasBeard ? Map(ref _hair, ref _hairOf, beard.jpg) : null;
            if (jobs.Count == 0 && photo == null && hair == null)
            {
                Release();
                return true;
            }
            if (_color != null && _color.width != size) Free(ref _color);
            if (_color == null) _color = Map(name + " decals", size);
            if (!relief || (_relief != null && _relief.width != size)) Free(ref _relief);
            if (relief && _relief == null) _relief = Map(name + " decal relief", size);

            var cb = new CommandBuffer { name = "Bake skin decals" };
            var own = new List<(string, Texture2D, Vector4, float)>();
            if (photo != null) own.Add(("PhotoSkin", photo, skin.rect, skin.strength));
            if (hair != null) own.Add(("PhotoBeard", hair, beard.rect, beard.strength));
            Draw(cb, body.sharedMesh, jobs, bind, _color, 1, own);
            if (relief) Draw(cb, body.sharedMesh, jobs, bind, _relief, 2);
            Graphics.ExecuteCommandBuffer(cb);
            cb.Release();
            return true;
        }

        static void Draw(CommandBuffer cb, Mesh mesh, List<Job> jobs, BodyBind bind, RenderTexture target, int pass,
            List<(string pass, Texture2D map, Vector4 rect, float strength)> own = null)
        {
            cb.GetTemporaryRT(Work, target.width, target.height, 0, FilterMode.Point, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            cb.GetTemporaryRT(Work2, target.width, target.height, 0, FilterMode.Point, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            cb.SetRenderTarget(Work);
            cb.ClearRenderTarget(false, true, new Color(0.5f, 0.5f, 0.5f, 0f));
            var common = new MaterialPropertyBlock();
            common.SetMatrix("_MeshToBody", bind.meshToBody);
            cb.DrawMesh(mesh, Matrix4x4.identity, _bake, 0, 0, common);
            if (own != null)
                foreach (var o in own)
                {
                    var block = new MaterialPropertyBlock();
                    block.SetTexture("_MainTex", o.map);
                    block.SetVector("_PhotoRect", o.rect);
                    block.SetFloat("_PhotoStrength", Mathf.Clamp01(o.strength));
                    cb.DrawMesh(mesh, Matrix4x4.identity, _bake, 0, _bake.FindPass(o.pass), block);
                }
            foreach (var j in jobs)
                if (pass == 1 || j.entry.normal != null)
                    cb.DrawMesh(mesh, Matrix4x4.identity, _bake, 0, pass, Properties(j, bind));
            for (int i = 0; i < 3; i++)
            {
                cb.Blit(Work, Work2, _bake, _bake.FindPass("Grow"));
                cb.Blit(Work2, Work, _bake, _bake.FindPass("Grow"));
            }
            cb.CopyTexture(Work, 0, 0, target, 0, 0);
            cb.GenerateMips(target);
            cb.ReleaseTemporaryRT(Work);
            cb.ReleaseTemporaryRT(Work2);
        }

        static MaterialPropertyBlock Properties(Job j, BodyBind bind)
        {
            var entry = j.entry;
            var set = j.set;
            var f = j.frame;
            float width = entry.widthCm * 0.01f * Mathf.Clamp(set.scale <= 0f ? 1f : set.scale, 0.25f, 3f);
            float height = width * entry.albedo.height / entry.albedo.width;
            // art taller than wide stands along the limb where text would run along it
            float turned = f.wrap == DecalPlacements.Wrap.AroundRight && height > width * 1.15f ? 90f : 0f;
            float sign = f.mirror ? -1f : 1f;
            float ox = set.x * 0.01f * sign, oy = set.y * 0.01f;
            // moved along the skin (around the limb for wrapped spots)
            Vector3 center = f.center, right = f.right, up = f.up, normal = f.normal;
            if (f.wrap == DecalPlacements.Wrap.AroundUp)
            {
                float a = ox / f.radius;
                normal = f.normal * Mathf.Cos(a) + f.right * Mathf.Sin(a);
                right = f.right * Mathf.Cos(a) - f.normal * Mathf.Sin(a);
                center += f.up * oy;
            }
            else if (f.wrap == DecalPlacements.Wrap.AroundRight)
            {
                float a = oy / f.radius;
                normal = f.normal * Mathf.Cos(a) + f.up * Mathf.Sin(a);
                up = f.up * Mathf.Cos(a) - f.normal * Mathf.Sin(a);
                center += f.right * ox;
            }
            else
            {
                center += f.right * ox + f.up * oy;
            }
            float opacity = Mathf.Clamp(set.opacity, 0f, 1.3f);
            float turn = (set.rotation * sign + turned) * Mathf.Deg2Rad;
            var p = new MaterialPropertyBlock();
            p.SetMatrix("_MeshToBody", bind.meshToBody);
            p.SetTexture("_MainTex", entry.albedo);
            if (entry.normal != null) p.SetTexture("_DecalNormalTex", entry.normal);
            p.SetVector("_Center", V(center, f.radius));
            p.SetVector("_Right", V(right, width));
            p.SetVector("_Up", V(up, height));
            p.SetVector("_Normal", V(normal, f.wrap == DecalPlacements.Wrap.Flat ? 0f : f.wrap == DecalPlacements.Wrap.AroundUp ? 1f : 2f));
            p.SetVector("_Options", new Vector4(f.mirror ? 1f : 0f, Mathf.Clamp01(entry.opacity * opacity), entry.normalStrength * Mathf.Min(opacity, 1f),
                Mathf.Clamp(Mathf.Max(width, height) * 0.5f + 0.015f, 0.03f, 0.14f)));
            p.SetVector("_Turn", new Vector4(Mathf.Cos(turn), Mathf.Sin(turn), 0f, 0f));
            p.SetVector("_TintDark", entry.tintDark);
            p.SetVector("_TintLight", entry.tintLight);
            return p;
        }

        static Vector4 V(Vector3 v, float w) => new Vector4(v.x, v.y, v.z, w);
    }
}
