using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace SlopCreator.CharacterCreator
{
    /// <summary>
    /// Portrait render settings while the creator scene runs, put back when it is left (the project's URP asset itself is
    /// not changed): a short shadow distance, so one shadow texel covers about 1 mm of face instead of about 6 (noses, lids,
    /// lips and braids cast real form shadows), and at least 4x MSAA for the soft alpha-to-coverage hair and beard edges.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Slop Creator/Studio Render Quality")]
    public class StudioRenderQuality : MonoBehaviour
    {
        /// <summary>Covers the full-body shot (camera 6.6 m away) with room for the stage.</summary>
        public const float PortraitShadowDistance = 9f;

        [Min(1f)] public float shadowDistance = PortraitShadowDistance;
        [Tooltip("1, 2, 4 or 8. Never lowers the project's own setting.")]
        public int msaa = 4;

        UniversalRenderPipelineAsset _urp;
        float _oldDistance;
        int _oldMsaa;

        void OnEnable()
        {
            _urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (_urp == null) return;
            _oldDistance = _urp.shadowDistance;
            _oldMsaa = _urp.msaaSampleCount;
            _urp.shadowDistance = Mathf.Min(_oldDistance, shadowDistance);
            _urp.msaaSampleCount = Mathf.Max(_oldMsaa, msaa);
        }

        void OnDisable()
        {
            if (_urp == null) return;
            _urp.shadowDistance = _oldDistance;
            _urp.msaaSampleCount = _oldMsaa;
            _urp = null;
        }
    }
}
