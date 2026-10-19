using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectHollywood.Player
{
    /// <summary>Local view only: keep a retracted camera clear without changing network visibility.</summary>
    public sealed class CloseCameraBodyVisibility
    {
        private struct State
        {
            public Renderer renderer;
            public ShadowCastingMode shadows;
            public bool forcedOff;
        }
        private readonly List<State> _states = new List<State>(24);
        private readonly List<Renderer> _scratch = new List<Renderer>(24);
        private Transform _target;
        public bool IsHidden { get; private set; }
        public int RendererCount => _states.Count;

        public void Present(Transform target, Vector3 cameraPosition, Vector3 pivot)
        {
            if (_target != target)
            {
                Restore(); _target = target;
                CaptureRenderers();
            }
            if (_target == null) { Restore(); return; }
            float distance = Vector3.Distance(cameraPosition, pivot);
            // Separate entry/exit distances avoid flickering against a moving door or a wall edge.
            bool hide = IsHidden ? distance < 1.05f : distance < .78f;
            if (hide == IsHidden) return;
            if (hide) CaptureRenderers();
            IsHidden = hide;
            Apply(hide);
        }

        private void CaptureRenderers()
        {
            if (_target == null) return;
            _scratch.Clear(); _target.GetComponentsInChildren(true, _scratch);
            foreach (var renderer in _scratch)
            {
                if (!(renderer is MeshRenderer) && !(renderer is SkinnedMeshRenderer)) continue;
                bool known = false;
                for (int i = 0; i < _states.Count; i++) if (_states[i].renderer == renderer) { known = true; break; }
                if (!known) _states.Add(new State { renderer = renderer, shadows = renderer.shadowCastingMode, forcedOff = renderer.forceRenderingOff });
            }
        }

        private void Apply(bool hidden)
        {
            for (int i = 0; i < _states.Count; i++)
            {
                var state = _states[i]; if (state.renderer == null) continue;
                // A mesh that never cast shadows must not acquire a new shadow while concealed.
                state.renderer.forceRenderingOff = state.forcedOff || (hidden && state.shadows == ShadowCastingMode.Off);
                state.renderer.shadowCastingMode = hidden && state.shadows != ShadowCastingMode.Off ? ShadowCastingMode.ShadowsOnly : state.shadows;
            }
        }

        public void Restore()
        {
            Apply(false); IsHidden = false; _target = null; _states.Clear(); _scratch.Clear();
        }
    }
}
