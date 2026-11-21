using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// Hands the water shaders (Shaders/SwimWaves.hlsl, included by Lake water and Pool water) the swimmers to bend the surface
    /// round: each one's position and smoothed velocity, and their last two splashes. Once a frame, before any camera renders,
    /// the sources nearest the camera go into three global vector arrays (8 a frame, 4 on a phone). Presentation only; with no
    /// one in the water the count is 0 and the shader's loop doesn't run.
    /// </summary>
    public static class SwimWaves
    {
        public const int Max = 8;
        static readonly int Max_ = Application.isMobilePlatform ? 4 : Max;

        /// <summary>One swimmer's waves. SwimPresentation owns and updates it; Active says whether it is still felt.</summary>
        public sealed class Source
        {
            public Vector2 position, velocity;
            public Vector4 splash0, splash1;   // xy where, z when (Time.timeSinceLevelLoad, the shader's _Time.y), w strength
            public bool inWater;
            public bool Active => inWater || Time.timeSinceLevelLoad - Mathf.Max(splash0.z, splash1.z) < 2.5f;

            /// <summary>A ring from a point on the surface: a hand going in (~.6), a dive in (1.5), a climb out (1).</summary>
            public void Splash(Vector3 at, float strength)
            {
                splash1 = splash0;
                splash0 = new Vector4(at.x, at.z, Time.timeSinceLevelLoad, strength);
            }
        }

        static readonly List<Source> Sources = new List<Source>();
        static readonly Vector4[] A = new Vector4[Max], B = new Vector4[Max], C = new Vector4[Max];
        static readonly List<(float d, Source s)> Pick = new List<(float, Source)>();
        static readonly int IdA = Shader.PropertyToID("_SwimWaveA"), IdB = Shader.PropertyToID("_SwimWaveB"),
            IdC = Shader.PropertyToID("_SwimWaveC"), IdCount = Shader.PropertyToID("_SwimWaveCount");
        static int _pushedFrame = -1, _lastCount = -1;

        public static void Register(Source s) { if (s != null && !Sources.Contains(s)) Sources.Add(s); }
        public static void Unregister(Source s) => Sources.Remove(s);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Hook()
        {
            RenderPipelineManager.beginContextRendering -= Push;
            RenderPipelineManager.beginContextRendering += Push;
            Shader.SetGlobalFloat(IdCount, 0f);
        }

        static void Push(ScriptableRenderContext context, List<Camera> cameras)
        {
            if (_pushedFrame == Time.frameCount) return;
            _pushedFrame = Time.frameCount;
            Pick.Clear();
            var cam = Camera.main;
            Vector2 eye = cam != null ? new Vector2(cam.transform.position.x, cam.transform.position.z) : Vector2.zero;
            for (int i = Sources.Count - 1; i >= 0; i--)
            {
                var s = Sources[i];
                if (s == null) { Sources.RemoveAt(i); continue; }
                if (s.Active) Pick.Add(((s.position - eye).sqrMagnitude, s));
            }
            int n = Mathf.Min(Pick.Count, Max_);
            if (n == 0 && _lastCount == 0) return;   // nothing in the water, and the shader already knows
            if (Pick.Count > n) Pick.Sort((x, y) => x.d.CompareTo(y.d));
            for (int i = 0; i < n; i++)
            {
                var s = Pick[i].s;
                A[i] = s.inWater ? new Vector4(s.position.x, s.position.y, s.velocity.x, s.velocity.y) : new Vector4(1e5f, 1e5f, 0f, 0f);
                B[i] = s.splash0; C[i] = s.splash1;
            }
            Shader.SetGlobalVectorArray(IdA, A); Shader.SetGlobalVectorArray(IdB, B); Shader.SetGlobalVectorArray(IdC, C);
            Shader.SetGlobalFloat(IdCount, n);
            _lastCount = n;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        /// <summary>For tests: how many sources the shaders were last handed.</summary>
        public static int LastPushed => Mathf.Max(0, _lastCount);
        /// <summary>For tests (batch runs render no frames, so nothing is pushed there): sources in the water or still ringing.</summary>
        public static int ActiveSources { get { int n = 0; foreach (var s in Sources) if (s != null && s.Active) n++; return n; } }
#endif
    }
}
