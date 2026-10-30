using ProjectHollywood.Audio;
using ProjectHollywood.Gameplay;
using Unity.Netcode;
using UnityEngine;

namespace ProjectHollywood.Player
{
    // Flashlight: the host owns the on/off state (IsFlashlightOn); the owner shares where it points (FlashlightPitch).
    // Every peer draws the beam locally: aimed with the view, clipped at walls, with a power-up stutter and a cookie.
    public partial class NetworkPlayerCharacter
    {
        public NetworkVariable<sbyte> FlashlightPitch = new NetworkVariable<sbyte>(8,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

        private readonly RaycastHit[] _beamHits = new RaycastHit[12];
        private float _beamAim = 8f, _beamRange = FlashlightRules.MaxRange, _beamOnSince = -1f, _pitchSendAt;
        private bool _beamWasOn;
        private static Texture2D _beamCookie;

        /// <summary>World origin and direction of this character's beam (also used by the hunter bot).</summary>
        public Vector3 FlashlightOrigin => transform.position +
            Vector3.up * (IsCrouching.Value ? FlashlightRules.CrouchEyeHeight : FlashlightRules.EyeHeight);
        public Vector3 FlashlightDirection => FlashlightRules.BeamDirection(transform.eulerAngles.y, FlashlightPitch.Value);
        public float FlashlightReach => _beamRange;
        public float FlashlightBrightness => _flashlightSpot != null && _flashlightSpot.enabled ? _flashlightSpot.intensity : 0f;

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void ToggleFlashlightServerRpc()
        {
            if (!CanActServer || IsHidden.Value) return;
            IsFlashlightOn.Value = !IsFlashlightOn.Value;
            FlashlightClickRpc(FlashlightOrigin);
        }

        // Quiet on purpose: a click only gives you away to someone close.
        [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
        private void FlashlightClickRpc(Vector3 position) =>
            AudioManager.Instance?.Play3D(SoundCue.FlashlightClick, position, FlashlightRules.ClickRange, .8f);

        private void ConfigureFlashlight(Light light)
        {
            light.type = LightType.Spot;
            light.range = FlashlightRules.MaxRange;
            light.spotAngle = FlashlightRules.SpotAngle;
            light.innerSpotAngle = FlashlightRules.InnerSpotAngle;
            light.intensity = FlashlightRules.Intensity;
            light.color = new Color(1f, .95f, .84f);
            // The pipeline has no additional-light shadows; the beam is clipped at the first wall instead (see below).
            light.shadows = LightShadows.None;
            light.renderMode = LightRenderMode.ForcePixel;
            if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null) light.cookie = BeamCookie();
        }

        // A hot centre, a soft ring and a dim spill falling off to black at the edge, like a real torch reflector.
        private static Texture2D BeamCookie()
        {
            if (_beamCookie != null) return _beamCookie;
            const int size = 128;
            _beamCookie = new Texture2D(size, size, TextureFormat.RGBA32, false)
                { name = "FlashlightCookie", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float r = new Vector2(x / (size - 1f) * 2f - 1f, y / (size - 1f) * 2f - 1f).magnitude;
                    float hot = 1f - Mathf.SmoothStep(.0f, .38f, r);
                    float ring = Mathf.Exp(-Mathf.Pow((r - .52f) / .07f, 2f)) * .35f;
                    float spill = (1f - Mathf.SmoothStep(.3f, .97f, r)) * .45f;
                    float v = Mathf.Clamp01(hot * .65f + spill + ring) * (r < .98f ? 1f : 0f);
                    pixels[y * size + x] = new Color(v, v, v, v);
                }
            _beamCookie.SetPixels(pixels);
            _beamCookie.Apply(false, true);
            return _beamCookie;
        }

        private void UpdateFlashlightPresentation()
        {
            if (_flashlightSpot == null) return;
            bool on = _flashlightSpot.enabled;
            bool localOwner = IsOwner && !IsBot.Value && !IsRecoveryProxy.Value;
            if (localOwner && on && IsSpawned)
            {
                float wanted = FlashlightRules.BeamPitch(_localCameraPitch);
                if (Mathf.Abs(wanted - FlashlightPitch.Value) >= 2f && Time.unscaledTime >= _pitchSendAt)
                {
                    FlashlightPitch.Value = (sbyte)Mathf.RoundToInt(wanted);
                    _pitchSendAt = Time.unscaledTime + .1f;
                }
            }
            if (!on) { _beamWasOn = false; return; }

            float dt = Mathf.Min(Time.unscaledDeltaTime, .05f);
            if (!_beamWasOn) { _beamWasOn = true; _beamOnSince = Time.unscaledTime; _beamRange = FlashlightRules.MaxRange; }
            float aim = localOwner ? FlashlightRules.BeamPitch(_localCameraPitch) : FlashlightPitch.Value;
            _beamAim = Mathf.LerpAngle(_beamAim, aim, 1f - Mathf.Exp(-14f * dt));
            var beam = _flashlightSpot.transform;
            beam.localPosition = new Vector3(0f, IsCrouching.Value ? FlashlightRules.CrouchEyeHeight : FlashlightRules.EyeHeight, .35f);
            beam.localRotation = Quaternion.Euler(_beamAim, 0f, 0f);

            // Clip the reach at the first surface along the beam so it never lights the room behind a wall.
            int hits = Physics.SphereCastNonAlloc(beam.position, .12f, beam.forward, _beamHits, FlashlightRules.MaxRange, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float nearest = float.NaN;
            for (int i = 0; i < hits; i++)
            {
                var hit = _beamHits[i];
                if (hit.distance <= 0f || hit.transform.IsChildOf(transform)) continue;
                if (float.IsNaN(nearest) || hit.distance < nearest) nearest = hit.distance;
            }
            float reach = FlashlightRules.OccludedRange(nearest);
            // Shrink at once (no bleed as you turn into a wall), recover gently.
            _beamRange = reach < _beamRange ? reach : Mathf.Lerp(_beamRange, reach, 1f - Mathf.Exp(-8f * dt));
            _flashlightSpot.range = _beamRange;
            _flashlightSpot.intensity = FlashlightRules.Intensity * FlashlightRules.PowerUp(Time.unscaledTime - _beamOnSince);
        }
    }
}
