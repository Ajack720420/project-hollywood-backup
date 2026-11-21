using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// A second colour grade for inside the buildings (Cristal Lake, 2026-11-07): the night grade outside is cold, drained and
    /// hard, which reads as dread in the woods but turned the lamplit rooms into murky grey caves. This volume's weight follows
    /// how far indoors the view is (NightLightingDirector.IndoorWeight, the same blend the indoor ambient uses), so the rooms
    /// keep their lamp warmth and stay readable, and stepping back out into the cold is felt. Visual only, local to each viewer.
    /// </summary>
    [RequireComponent(typeof(Volume))]
    public sealed class IndoorGradeVolume : MonoBehaviour
    {
        private Volume _volume;
        private NightLightingDirector _director;
        private float _findAt;

        private void Awake() { _volume = GetComponent<Volume>(); _volume.weight = 0f; }

        private void LateUpdate()
        {
            if (_director == null && Time.unscaledTime >= _findAt)
            {
                _findAt = Time.unscaledTime + 1f;
                _director = FindAnyObjectByType<NightLightingDirector>();
            }
            _volume.weight = _director != null ? _director.IndoorWeight : 0f;
        }
    }
}
