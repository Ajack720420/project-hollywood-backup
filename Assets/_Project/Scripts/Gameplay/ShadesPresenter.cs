using ProjectHollywood.Networking;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// The match's Blackout Shades (DiddyPowerRules) where they lie: a pair of black sunglasses turning slowly above the
    /// ground with a faint violet sheen, on every peer. Presentation only.
    /// </summary>
    public sealed class ShadesPresenter : MonoBehaviour
    {
        private Transform _shades;

        private void LateUpdate()
        {
            var match = MatchStateNetwork.Instance;
            bool show = match != null && match.IsSpawned && match.ShadesOut.Value;
            if (show && _shades == null) _shades = Build();
            if (_shades == null) return;
            _shades.gameObject.SetActive(show);
            if (!show) return;
            _shades.position = match.ShadesAt.Value + Vector3.up * (.55f + Mathf.Sin(Time.time * 2f) * .06f);
            _shades.rotation = Quaternion.Euler(0f, Time.time * 70f, 0f);
        }

        private Transform Build()
        {
            var root = new GameObject("BlackoutShades").transform;
            root.SetParent(transform, false);
            var black = ReceiptWorldPresenter.Mat("ShadesLens", new Color(.03f, .03f, .04f));
            var sheen = ReceiptWorldPresenter.Mat("ShadesSheen", new Color(.55f, .3f, .9f));
            sheen.EnableKeyword("_EMISSION"); sheen.SetColor("_EmissionColor", new Color(.6f, .25f, 1.1f));
            foreach (float x in new[] { -.075f, .075f })
            {
                ReceiptWorldPresenter.Part(root, "Lens", PrimitiveType.Cube, new Vector3(x, 0f, 0f), new Vector3(.12f, .065f, .015f), black);
                ReceiptWorldPresenter.Part(root, "Rim", PrimitiveType.Cube, new Vector3(x, .036f, 0f), new Vector3(.125f, .012f, .02f), sheen);
                ReceiptWorldPresenter.Part(root, "Arm", PrimitiveType.Cube, new Vector3(x * 1.85f, .02f, -.07f), new Vector3(.01f, .01f, .14f), black);
            }
            ReceiptWorldPresenter.Part(root, "Bridge", PrimitiveType.Cube, new Vector3(0f, .02f, 0f), new Vector3(.04f, .012f, .012f), sheen);
            root.localScale = Vector3.one * 2.2f;   // big enough to spot from a few metres
            return root;
        }
    }
}
