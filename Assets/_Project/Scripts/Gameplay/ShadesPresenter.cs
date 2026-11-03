using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// What Diddy can find lying around, where it lies, on every peer: the match's Blackout Shades (DiddyPowerRules), black
    /// sunglasses turning slowly above the ground with a faint violet sheen, and his power case (DiddyPowerSetRules), a gold
    /// briefcase banded in the colour of the power inside. On Diddy's own screen both carry a marker on the HUD and minimap.
    /// Presentation only.
    /// </summary>
    public sealed class ShadesPresenter : MonoBehaviour
    {
        // Marker ids (PartyEventPresenter.EventPing.sender) no NetworkObjectId reaches.
        private const ulong CaseMarker = ulong.MaxValue - 1, ShadesMarker = ulong.MaxValue - 2;
        public static bool IsMarker(ulong sender) => sender == CaseMarker || sender == ShadesMarker;
        public static readonly Color CaseColour = new Color(.95f, .75f, .25f);

        private Transform _shades, _case;
        private Renderer _caseBand;
        private Light _caseLight;
        private DiddyPower _caseShown;
        private Vector3 _caseAt;

        private void LateUpdate()
        {
            var match = MatchStateNetwork.Instance;
            bool live = match != null && match.IsSpawned;
            bool shades = live && match.ShadesOut.Value;
            if (shades && _shades == null) _shades = Build();
            if (_shades != null)
            {
                _shades.gameObject.SetActive(shades);
                if (shades)
                {
                    _shades.position = match.ShadesAt.Value + Vector3.up * (.55f + Mathf.Sin(Time.time * 2f) * .06f);
                    _shades.rotation = Quaternion.Euler(0f, Time.time * 70f, 0f);
                }
            }

            var power = live ? match.PowerCase.Value : DiddyPower.None;
            // Opened: a gold ring where it lay, on every screen.
            if (power == DiddyPower.None && _caseShown != DiddyPower.None && live && match.Phase.Value == MatchPhase.Playing) WeaponFx.Pulse(_caseAt + Vector3.up * .1f, 2.5f, CaseColour);
            if (power == DiddyPower.None) _caseShown = DiddyPower.None;
            if (power != DiddyPower.None && _case == null) _case = BuildCase();
            if (_case != null)
            {
                _case.gameObject.SetActive(power != DiddyPower.None);
                if (power != DiddyPower.None)
                {
                    if (power != _caseShown) { _caseShown = power; _caseBand.sharedMaterial = BandMaterial(power); _caseLight.color = BandColour(power); }
                    _caseAt = match.PowerCaseAt.Value;
                    _case.position = _caseAt + Vector3.up * (.6f + Mathf.Sin(Time.time * 2.4f) * .07f);
                    _caseLight.intensity = 2.2f + .6f * Mathf.Sin(Time.time * 3f);
                    _case.rotation = Quaternion.Euler(0f, Time.time * 55f, 0f);
                }
            }

            // Diddy's markers, refreshed every frame so they lapse when the thing is taken.
            var me = NetworkPlayerCharacter.LocalPlayer;
            if (me == null || !me.IsSpawned || me.Role.Value != PlayerRole.Hunter) return;
            if (power != DiddyPower.None)
                PartyEventPresenter.Hold(new PartyEventPresenter.EventPing { at = match.PowerCaseAt.Value + Vector3.up * 1.4f,
                    label = DiddyPowerSetRules.Name(power) + " CASE", color = BandColour(power), until = Time.time + .25f, forDiddy = true, sender = CaseMarker });
            if (shades && !me.HasShades.Value)
                PartyEventPresenter.Hold(new PartyEventPresenter.EventPing { at = match.ShadesAt.Value + Vector3.up * 1.3f,
                    label = "BLACKOUT SHADES", color = new Color(.7f, .45f, 1f), until = Time.time + .25f, forDiddy = true, sender = ShadesMarker });
        }

        private static Color BandColour(DiddyPower power) => power switch
        {
            DiddyPower.Switch => new Color(.3f, .85f, 1f), DiddyPower.Spray => new Color(1f, .55f, .15f), _ => new Color(1f, .25f, .2f),
        };

        private static Material BandMaterial(DiddyPower power)
        {
            var colour = BandColour(power);
            var band = ReceiptWorldPresenter.Mat("PowerCaseBand" + power, colour);
            band.EnableKeyword("_EMISSION"); band.SetColor("_EmissionColor", colour * 2.2f);
            return band;
        }

        private Transform BuildCase()
        {
            var root = new GameObject("DiddyPowerCase").transform;
            root.SetParent(transform, false);
            var gold = ReceiptWorldPresenter.Mat("PowerCaseGold", new Color(.78f, .6f, .22f));
            var dark = ReceiptWorldPresenter.Mat("PowerCaseTrim", new Color(.08f, .07f, .06f));
            ReceiptWorldPresenter.Part(root, "Body", PrimitiveType.Cube, Vector3.zero, new Vector3(.5f, .36f, .13f), gold);
            ReceiptWorldPresenter.Part(root, "Seam", PrimitiveType.Cube, new Vector3(0f, .1f, 0f), new Vector3(.51f, .02f, .14f), dark);
            ReceiptWorldPresenter.Part(root, "Handle", PrimitiveType.Cube, new Vector3(0f, .21f, 0f), new Vector3(.16f, .035f, .04f), dark);
            foreach (float x in new[] { -.09f, .09f })
            {
                ReceiptWorldPresenter.Part(root, "HandlePost", PrimitiveType.Cube, new Vector3(x, .19f, 0f), new Vector3(.025f, .04f, .03f), dark);
                ReceiptWorldPresenter.Part(root, "Latch", PrimitiveType.Cube, new Vector3(x * 1.6f, .1f, .07f), new Vector3(.04f, .05f, .01f), dark);
            }
            _caseBand = ReceiptWorldPresenter.Part(root, "Band", PrimitiveType.Cube, new Vector3(0f, -.04f, 0f), new Vector3(.515f, .06f, .14f), gold).GetComponent<Renderer>();
            root.localScale = Vector3.one * 1.6f;   // big enough to spot across a yard
            // Its own glow, so it reads on the night maps; no shadows (cheap on phones).
            _caseLight = new GameObject("PowerCaseGlow").AddComponent<Light>();
            _caseLight.transform.SetParent(root, false); _caseLight.transform.localPosition = new Vector3(0f, .1f, .4f);
            _caseLight.type = LightType.Point; _caseLight.range = 4f; _caseLight.intensity = 2.2f; _caseLight.shadows = LightShadows.None;
            return root;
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
