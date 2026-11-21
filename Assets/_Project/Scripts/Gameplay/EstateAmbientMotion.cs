using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// Client-side ambience for the mansion estate: scrolls water textures (pool, falls, fountain) and
    /// flickers fire lights and flame cards. Visual only; uses property blocks so shared materials stay untouched.
    /// </summary>
    public sealed class EstateAmbientMotion : MonoBehaviour
    {
        public enum Kind { WaterFlow, FireFlicker }

        public Kind kind = Kind.WaterFlow;
        [Tooltip("Texture scroll in UV units per second (water).")]
        public Vector2 flow = new Vector2(0f, -.6f);
        [Tooltip("Relative intensity swing for fire lights and flame height.")]
        public float flicker = .22f;
        public Light[] lights = new Light[0];

        static readonly int BaseMapSt = Shader.PropertyToID("_BaseMap_ST");
        static readonly int BumpMapSt = Shader.PropertyToID("_BumpMap_ST");
        Renderer _renderer;
        MaterialPropertyBlock _block;
        Vector4 _st;
        Vector4 _bumpSt;
        float[] _baseIntensity;
        Vector3 _baseScale;
        float _seed;

        void Awake()
        {
            _renderer = GetComponent<Renderer>();
            _block = new MaterialPropertyBlock();
            var material = _renderer ? _renderer.sharedMaterial : null;
            _st = material && material.HasProperty(BaseMapSt) ? material.GetVector(BaseMapSt) : new Vector4(1, 1, 0, 0);
            _bumpSt = material && material.HasProperty(BumpMapSt) ? material.GetVector(BumpMapSt) : _st;
            _baseIntensity = new float[lights.Length];
            for (int i = 0; i < lights.Length; i++) _baseIntensity[i] = lights[i] ? lights[i].intensity : 0;
            _baseScale = transform.localScale;
            _seed = (transform.position.x * 13.7f + transform.position.z * 7.3f) % 100f;
        }

        void Update()
        {
            float t = Time.time;
            if (kind == Kind.WaterFlow)
            {
                if (!_renderer) return;
                var offset = new Vector2(_st.z, _st.w) + flow * t;
                var bumpOffset = new Vector2(_bumpSt.z, _bumpSt.w) + flow * t;
                _renderer.GetPropertyBlock(_block);
                _block.SetVector(BaseMapSt, new Vector4(_st.x, _st.y, offset.x % 1f, offset.y % 1f));
                _block.SetVector(BumpMapSt, new Vector4(_bumpSt.x, _bumpSt.y, bumpOffset.x % 1f, bumpOffset.y % 1f));
                _renderer.SetPropertyBlock(_block);
                return;
            }
            float n = Mathf.PerlinNoise(_seed, t * 6.5f) * .7f + Mathf.PerlinNoise(_seed + 31f, t * 17f) * .3f;
            float k = 1f + flicker * (n * 2f - 1f);
            for (int i = 0; i < lights.Length; i++) if (lights[i]) lights[i].intensity = _baseIntensity[i] * k;
            if (_renderer) transform.localScale = new Vector3(_baseScale.x, _baseScale.y * (1f + flicker * .6f * (n * 2f - 1f)), _baseScale.z);
        }
    }
}
