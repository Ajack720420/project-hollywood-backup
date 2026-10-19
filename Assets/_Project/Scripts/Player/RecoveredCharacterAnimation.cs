using UnityEngine;

namespace ProjectHollywood.Player
{
    // Presentation follows replicated movement on each peer; it never moves the
    // authoritative controller or applies root motion.
    public sealed class RecoveredCharacterAnimation : MonoBehaviour
    {
        public AnimationClip idle;
        public AnimationClip walk;
        public AnimationClip run;
        public AnimationClip axeAttack;
        public bool menuPose;
        private Animation _animation;
        private Vector3 _previousPosition;
        private float _speed;
        private string _current;

        private void OnEnable()
        {
            RecoveredHunterWeights.Ensure(gameObject);
            _animation = GetComponent<Animation>() ?? gameObject.AddComponent<Animation>();
            Add(idle, "Idle"); Add(walk, "Walk"); Add(run, "Run");
            _previousPosition = transform.position; _speed = 0; _current = null;
        }

        private void Add(AnimationClip clip, string key)
        {
            if (clip == null || _animation.GetClip(key) != null) return;
            _animation.AddClip(clip, key); _animation[key].wrapMode = WrapMode.Loop;
        }

        private void Update()
        {
            Vector3 delta = transform.position - _previousPosition; delta.y = 0;
            _previousPosition = transform.position;
            _speed = Mathf.Lerp(_speed, delta.magnitude / Mathf.Max(Time.deltaTime, .001f), 12 * Time.deltaTime);
            string next = menuPose || _speed < .15f ? "Idle" : _speed > 3.5f && run != null ? "Run" : "Walk";
            if (_animation.GetClip(next) != null)
                _animation[next].speed = next == "Idle" ? 1 : Mathf.Clamp(_speed / (next == "Run" ? 5.25f : 2.16f), .55f, 1.65f);
            if (next == _current || _animation.GetClip(next) == null) return;
            _animation.CrossFade(next, .16f); _current = next;
        }
    }
}
