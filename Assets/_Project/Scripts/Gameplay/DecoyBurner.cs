using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// A thrown decoy burner on every peer: it tumbles through the air to where it lands, then lies there with its screen
    /// flashing while it rings (the ring itself is the match's ordinary RingRpc). Presentation only.
    /// </summary>
    public sealed class DecoyBurner : MonoBehaviour
    {
        private const float FlightSeconds = .5f;
        private Vector3 _from, _to;
        private float _age, _life;
        private Transform _body;
        private GameObject _screen;

        public static void Spawn(Vector3 from, Vector3 to, float life)
        {
            var root = new GameObject("DecoyBurner");
            root.transform.position = from;
            var decoy = root.AddComponent<DecoyBurner>();
            decoy._from = from; decoy._to = to + Vector3.up * .03f; decoy._life = FlightSeconds + life;
            var body = ReceiptWorldPresenter.Part(root.transform, "Phone", PrimitiveType.Cube, Vector3.zero, new Vector3(.075f, .018f, .15f),
                ReceiptWorldPresenter.Mat("PhoneBlack", new Color(.06f, .06f, .07f)));
            decoy._body = body.transform;
            // A glowing screen, so it can be spotted in the dark (an emissive screen, not a light: a light floods everything).
            var glow = ReceiptWorldPresenter.Mat("DecoyScreen", new Color(.55f, .95f, 1f));
            glow.EnableKeyword("_EMISSION"); glow.SetColor("_EmissionColor", new Color(.6f, 1.4f, 1.8f));
            decoy._screen = ReceiptWorldPresenter.Part(decoy._body, "Screen", PrimitiveType.Cube, new Vector3(0f, .6f, 0f), new Vector3(.85f, .2f, .85f), glow);
        }

        private void Update()
        {
            _age += Time.deltaTime;
            if (_age >= _life) { Destroy(gameObject); return; }
            float t = Mathf.Clamp01(_age / FlightSeconds);
            if (t < 1f)
            {
                // A short lob, tumbling end over end.
                transform.position = Vector3.Lerp(_from, _to, t) + Vector3.up * (Mathf.Sin(t * Mathf.PI) * 1.2f);
                _body.localRotation = Quaternion.Euler(t * 720f, t * 200f, 0f);
                return;
            }
            transform.position = _to;
            _body.localRotation = Quaternion.Euler(0f, 35f, 0f);
            // Screen lights up on each ring.
            float sinceRing = Mathf.Repeat(_age - FlightSeconds - .1f, StealthRules.DecoyRingInterval);
            _screen.SetActive(sinceRing < 1.2f && Mathf.Repeat(sinceRing, .3f) < .2f);
        }
    }
}
