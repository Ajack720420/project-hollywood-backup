using System.Collections.Generic;
using UnityEngine;
using ProjectHollywood.Audio;
using ProjectHollywood.Interaction;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using ProjectHollywood.UI;

namespace ProjectHollywood.Gameplay
{
    /// <summary>A receipt lying in the world. Guests grab it; Diddy shreds it.</summary>
    public sealed class ReceiptProp : MonoBehaviour, IInteractable
    {
        public int index;

        public string GetPromptText(NetworkPlayerCharacter player)
        {
            var match = MatchStateNetwork.Instance;
            if (match == null || player == null || index >= match.Receipts.Count) return string.Empty;
            string item = ReceiptRules.ItemName(match.Receipts[index].item);
            return player.Role.Value == PlayerRole.Hunter ? $"[F] SHRED THE {item}" : $"[F] Grab the {item}";
        }

        public bool CanInteract(NetworkPlayerCharacter player) =>
            MatchStateNetwork.Instance != null && MatchStateNetwork.Instance.CanGrabReceipt(player, index);

        public void InteractServer(NetworkPlayerCharacter player) =>
            MatchStateNetwork.Instance?.InteractReceiptServer(player, index);
    }

    /// <summary>FBI tip-line payphone where carried receipts get leaked.</summary>
    public sealed class TipLineProp : MonoBehaviour, IInteractable
    {
        public int tip;

        public string GetPromptText(NetworkPlayerCharacter player)
        {
            var match = MatchStateNetwork.Instance;
            if (match == null || player == null) return string.Empty;
            if (player.UploadProgress.Value > 0f) return $"LEAKING TO THE FEDS... {player.UploadProgress.Value * 100f:0}%  (stay close)";
            int carried = player.CarriedReceipt.Value;
            string item = carried >= 0 && carried < match.Receipts.Count ? ReceiptRules.ItemName(match.Receipts[carried].item) : "RECEIPT";
            return $"[F] Leak the {item} to the Feds";
        }

        public bool CanInteract(NetworkPlayerCharacter player) =>
            MatchStateNetwork.Instance != null && MatchStateNetwork.Instance.CanUseTipLine(player, tip);

        public void InteractServer(NetworkPlayerCharacter player) =>
            MatchStateNetwork.Instance?.BeginUploadServer(player, tip);
    }

    /// <summary>
    /// Local rendering of the replicated receipt state on every peer (including the host, whose
    /// trigger colliders back the interaction queries). Never writes gameplay state.
    /// </summary>
    public sealed class ReceiptWorldPresenter : MonoBehaviour
    {
        private const string PerimeterRoot = "05 Woodland buffer and security perimeter";
        private const float GateHalfGap = 5.9f;
        private const int IgnoreRaycastLayer = 2;

        private readonly List<GameObject> _receiptProps = new List<GameObject>();
        private readonly GameObject[] _tipLines = new GameObject[2];
        private readonly Vector3[] _tipPositions = new Vector3[2];
        private readonly Dictionary<NetworkPlayerCharacter, GameObject> _carryProps = new Dictionary<NetworkPlayerCharacter, GameObject>();
        private readonly List<GameObject> _partySigns = new List<GameObject>();
        private readonly List<GameObject> _raidObjects = new List<GameObject>();
        private readonly List<Renderer> _hiddenFence = new List<Renderer>();
        private readonly List<(Light light, bool red)> _flashers = new List<(Light, bool)>();
        private Collider _disabledBoundary;
        private AudioSource _siren;
        private RaidStage _shownRaid = RaidStage.None;
        private static readonly Dictionary<string, Material> Materials = new Dictionary<string, Material>();

        private void Update()
        {
            var match = MatchStateNetwork.Instance;
            bool active = match != null && match.IsSpawned && match.ReceiptMode.Value;
            SyncReceipts(match, active);
            SyncTipLines(match, active);
            SyncCarriers(active);
            SyncPartySigns(active);
            SyncRaid(match, active);
            bool on = Mathf.Repeat(Time.time, .5f) < .25f;
            foreach (var (light, red) in _flashers) if (light != null) light.enabled = red ? on : !on;
        }

        private void OnDestroy() => RestoreGate();

        // ---------- Receipts ----------

        private void SyncReceipts(MatchStateNetwork match, bool active)
        {
            int count = active ? match.Receipts.Count : 0;
            while (_receiptProps.Count < count) _receiptProps.Add(BuildReceiptProp(_receiptProps.Count));
            for (int i = 0; i < _receiptProps.Count; i++)
            {
                var prop = _receiptProps[i];
                bool show = i < count && match.Receipts[i].state == ReceiptState.Available;
                if (prop.activeSelf != show) prop.SetActive(show);
                if (!show) continue;
                prop.transform.position = match.Receipts[i].position;
                var visual = prop.transform.GetChild(0);
                visual.localPosition = Vector3.up * (.55f + Mathf.Sin(Time.time * 2.2f + i) * .08f);
                visual.Rotate(0f, 70f * Time.deltaTime, 0f, Space.World);
            }
        }

        private GameObject BuildReceiptProp(int index)
        {
            var root = new GameObject($"Receipt_{index}") { layer = IgnoreRaycastLayer };
            root.transform.SetParent(transform, false);
            var trigger = root.AddComponent<SphereCollider>();
            trigger.isTrigger = true; trigger.radius = .9f; trigger.center = Vector3.up * .6f;
            root.AddComponent<ReceiptProp>().index = index;

            var visual = new GameObject("Visual").transform;
            visual.SetParent(root.transform, false);
            Part(visual, "Folder", PrimitiveType.Cube, Vector3.zero, new Vector3(.42f, .05f, .32f), Mat("ManilaFolder", new Color(.93f, .76f, .36f)));
            Part(visual, "Papers", PrimitiveType.Cube, new Vector3(.02f, .04f, .01f), new Vector3(.36f, .03f, .27f), Mat("Paper", new Color(.97f, .97f, .93f)));
            Part(visual, "BurnerPhone", PrimitiveType.Cube, new Vector3(-.05f, .09f, 0f), new Vector3(.11f, .03f, .2f), Mat("PhoneBlack", new Color(.06f, .06f, .07f)));
            Part(visual, "Screen", PrimitiveType.Cube, new Vector3(-.05f, .108f, .015f), new Vector3(.085f, .005f, .12f), Mat("PhoneGlow", new Color(.45f, 1f, .55f)));
            var light = new GameObject("Glow").AddComponent<Light>();
            light.transform.SetParent(visual, false); light.transform.localPosition = Vector3.up * .35f;
            light.type = LightType.Point; light.range = 3.2f; light.intensity = 2.4f; light.color = new Color(1f, .82f, .35f);
            light.shadows = LightShadows.None;
            return root;
        }

        private void SyncCarriers(bool active)
        {
            var seen = new HashSet<NetworkPlayerCharacter>();
            if (active)
            {
                foreach (var character in FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None))
                {
                    if (!character.IsSpawned || character.CarriedReceipt.Value < 0 || !character.IsAlive.Value || character.IsHidden.Value) continue;
                    seen.Add(character);
                    if (!_carryProps.TryGetValue(character, out var prop) || prop == null)
                    {
                        prop = new GameObject("CarriedBurner");
                        Part(prop.transform, "Phone", PrimitiveType.Cube, Vector3.zero, new Vector3(.14f, .26f, .04f), Mat("PhoneBlack", new Color(.06f, .06f, .07f)));
                        Part(prop.transform, "Screen", PrimitiveType.Cube, new Vector3(0f, .02f, -.022f), new Vector3(.11f, .17f, .005f), Mat("PhoneGlow", new Color(.45f, 1f, .55f)));
                        _carryProps[character] = prop;
                    }
                    // Floating over their head: everybody can see who's holding the receipts.
                    prop.transform.position = character.transform.position + Vector3.up * (2.2f + Mathf.Sin(Time.time * 9f) * .03f);
                    prop.transform.rotation = Quaternion.Euler(0f, Time.time * 120f, Mathf.Sin(Time.time * 30f) * 6f);
                }
            }
            var stale = new List<NetworkPlayerCharacter>();
            foreach (var pair in _carryProps) if (!seen.Contains(pair.Key)) stale.Add(pair.Key);
            foreach (var key in stale) { if (_carryProps[key] != null) Destroy(_carryProps[key]); _carryProps.Remove(key); }
        }

        // ---------- Tip lines ----------

        private void SyncTipLines(MatchStateNetwork match, bool active)
        {
            for (int i = 0; i < 2; i++)
            {
                Vector3 position = active ? match.TipLine(i) : Vector3.zero;
                bool show = active && position != Vector3.zero;
                if (_tipLines[i] != null && (!show || _tipPositions[i] != position)) { Destroy(_tipLines[i]); _tipLines[i] = null; }
                if (show && _tipLines[i] == null) { _tipLines[i] = BuildTipLine(i, position); _tipPositions[i] = position; }
            }
        }

        private GameObject BuildTipLine(int tip, Vector3 position)
        {
            var root = new GameObject($"FBI_TipLine_{tip}") { layer = IgnoreRaycastLayer };
            root.transform.SetParent(transform, false);
            Vector3 toStreet = new Vector3(0f, 0f, -Mathf.Sign(position.z == 0f ? 1f : position.z));
            root.transform.SetPositionAndRotation(position, Quaternion.LookRotation(toStreet));
            var body = root.AddComponent<BoxCollider>();
            body.center = new Vector3(0f, 1.15f, -.05f); body.size = new Vector3(.75f, 2.3f, .5f);
            var trigger = root.AddComponent<SphereCollider>();
            trigger.isTrigger = true; trigger.radius = 1.4f; trigger.center = Vector3.up;
            root.AddComponent<TipLineProp>().tip = tip;

            var blue = Mat("FedBlue", new Color(.08f, .18f, .45f));
            var steel = Mat("PhoneSteel", new Color(.55f, .57f, .6f));
            Part(root.transform, "Post", PrimitiveType.Cube, new Vector3(0f, .6f, -.12f), new Vector3(.14f, 1.2f, .14f), steel);
            Part(root.transform, "Hood", PrimitiveType.Cube, new Vector3(0f, 1.55f, -.05f), new Vector3(.72f, .95f, .42f), blue);
            Part(root.transform, "Faceplate", PrimitiveType.Cube, new Vector3(0f, 1.5f, .17f), new Vector3(.4f, .55f, .04f), steel);
            Part(root.transform, "Handset", PrimitiveType.Cube, new Vector3(-.13f, 1.55f, .21f), new Vector3(.08f, .32f, .07f), Mat("PhoneBlack", new Color(.06f, .06f, .07f)));
            Part(root.transform, "Roof", PrimitiveType.Cube, new Vector3(0f, 2.06f, -.05f), new Vector3(.8f, .08f, .5f), blue);
            Part(root.transform, "SignBoard", PrimitiveType.Cube, new Vector3(0f, 2.38f, -.05f), new Vector3(1.5f, .38f, .05f), blue);
            var sign = Sign(root.transform, "FBI TIP LINE", new Vector3(0f, 2.38f, .0f), .05f, new Color(1f, .9f, .25f));
            sign.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            var back = Sign(root.transform, "FBI TIP LINE", new Vector3(0f, 2.38f, -.1f), .05f, new Color(1f, .9f, .25f));
            back.transform.localRotation = Quaternion.identity;
            var light = new GameObject("TipLineLamp").AddComponent<Light>();
            light.transform.SetParent(root.transform, false); light.transform.localPosition = new Vector3(0f, 2.2f, .5f);
            light.type = LightType.Point; light.range = 5f; light.intensity = 2.2f; light.color = new Color(.4f, .6f, 1f);
            light.shadows = LightShadows.None;
            return root;
        }

        // ---------- Gates ----------

        public static List<Vector3> FindGates()
        {
            var frames = new List<Vector3>();
            var root = GameObject.Find(PerimeterRoot);
            if (root == null) return new List<Vector3>();
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (t.name == "Locked gate frame") { var p = t.position; p.y = 0f; frames.Add(p); }
            var gates = new List<Vector3>();
            foreach (var a in frames)
                foreach (var b in frames)
                {
                    float d = Vector3.Distance(a, b);
                    if (d < 6f || d > 12f) continue;
                    var center = (a + b) * .5f;
                    bool known = false;
                    foreach (var g in gates) if (Vector3.Distance(g, center) < 3f) known = true;
                    if (!known) gates.Add(center);
                }
            return gates;
        }

        private static Vector3 Inward(Vector3 gate)
        {
            var inward = -gate; inward.y = 0f;
            return inward.sqrMagnitude > .01f ? inward.normalized : Vector3.forward;
        }

        private void SyncPartySigns(bool active)
        {
            if (!active)
            {
                foreach (var s in _partySigns) if (s != null) Destroy(s);
                _partySigns.Clear();
                return;
            }
            if (_partySigns.Count > 0) return;
            foreach (var gate in FindGates())
            {
                var inward = Inward(gate);
                var root = new GameObject("PartyLockdownSign");
                root.transform.SetParent(transform, false);
                root.transform.SetPositionAndRotation(gate + inward * .6f + Vector3.up * 3.6f, Quaternion.LookRotation(-inward));
                Part(root.transform, "Board", PrimitiveType.Cube, new Vector3(0f, 0f, .04f), new Vector3(4.6f, 1.25f, .06f), Mat("PartyBlack", new Color(.05f, .05f, .05f)));
                Sign(root.transform, "PRIVATE PARTY", new Vector3(0f, .27f, 0f), .07f, new Color(.98f, .83f, .3f));
                Sign(root.transform, "NOBODY LEAVES", new Vector3(0f, -.25f, 0f), .055f, Color.white);
                _partySigns.Add(root);
            }
        }

        private void SyncRaid(MatchStateNetwork match, bool active)
        {
            var stage = active ? match.Raid.Value : RaidStage.None;
            if (stage == _shownRaid) return;
            if (stage == RaidStage.None) { RestoreGate(); _shownRaid = stage; return; }
            Vector3 gate = match.RaidGate.Value;
            if (_shownRaid == RaidStage.None) BeginSirens(gate);
            if (stage == RaidStage.GateOpen) OpenGate(gate, match.EscapePoint);
            _shownRaid = stage;
        }

        private void BeginSirens(Vector3 gate)
        {
            var inward = Inward(gate);
            var along = Vector3.Cross(Vector3.up, inward);
            var van = new GameObject("FBI_RaidVan");
            van.transform.SetParent(transform, false);
            van.transform.SetPositionAndRotation(gate - inward * 7f, Quaternion.LookRotation(along));
            var black = Mat("VanBlack", new Color(.05f, .05f, .06f));
            Part(van.transform, "Body", PrimitiveType.Cube, new Vector3(0f, 1.25f, 0f), new Vector3(2.2f, 2f, 5.2f), black);
            Part(van.transform, "Windshield", PrimitiveType.Cube, new Vector3(0f, 1.6f, 2.55f), new Vector3(2f, .7f, .1f), Mat("Glass", new Color(.15f, .2f, .25f)));
            Part(van.transform, "LightBar", PrimitiveType.Cube, new Vector3(0f, 2.33f, 1.4f), new Vector3(1.6f, .14f, .35f), Mat("LightBar", new Color(.8f, .8f, .85f)));
            for (int side = -1; side <= 1; side += 2)
            {
                var label = Sign(van.transform, "FBI", new Vector3(side * 1.12f, 1.35f, 0f), .16f, new Color(1f, .9f, .25f));
                label.transform.localRotation = Quaternion.Euler(0f, side > 0 ? -90f : 90f, 0f);
                for (int z = -1; z <= 1; z += 2)
                    Part(van.transform, "Wheel", PrimitiveType.Cylinder, new Vector3(side * 1.05f, .38f, z * 1.7f), new Vector3(.75f, .12f, .75f), black)
                        .transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            }
            _raidObjects.Add(van);
            for (int i = 0; i < 4; i++)
            {
                var light = new GameObject("RaidFlasher").AddComponent<Light>();
                light.transform.SetParent(van.transform, false);
                light.transform.localPosition = new Vector3(i % 2 == 0 ? -.6f : .6f, 2.6f, 1.4f + (i < 2 ? 0f : -2.6f));
                light.type = LightType.Point; light.range = 16f; light.intensity = 6f; light.shadows = LightShadows.None;
                bool red = i % 2 == 0;
                light.color = red ? new Color(1f, .1f, .1f) : new Color(.15f, .3f, 1f);
                _flashers.Add((light, red));
            }
            var clip = AudioManager.Instance != null ? AudioManager.Instance.ClipFor(SoundCue.Siren) : null;
            if (clip != null)
            {
                _siren = van.AddComponent<AudioSource>();
                _siren.clip = clip; _siren.loop = true; _siren.spatialBlend = 1f; _siren.rolloffMode = AudioRolloffMode.Linear;
                _siren.minDistance = 6f; _siren.maxDistance = 90f;
                _siren.volume = AudioManager.Instance.masterVolume * .55f;
                _siren.Play();
            }
        }

        private void OpenGate(Vector3 gate, Vector3 escapePoint)
        {
            var inward = Inward(gate);
            var along = Vector3.Cross(Vector3.up, inward);
            var root = GameObject.Find(PerimeterRoot);
            if (root != null)
            {
                // Hide only the short fence pieces in the doorway; long wires/plinths span the whole side.
                foreach (var renderer in root.GetComponentsInChildren<Renderer>())
                {
                    if (!renderer.enabled) continue;
                    var b = renderer.bounds; var d = b.center - gate; d.y = 0f;
                    float sizeAlong = Mathf.Abs(along.x) * b.size.x + Mathf.Abs(along.z) * b.size.z;
                    if (Mathf.Abs(Vector3.Dot(d, along)) < GateHalfGap && Mathf.Abs(Vector3.Dot(d, inward)) < 1.6f && sizeAlong < 10f)
                    { renderer.enabled = false; _hiddenFence.Add(renderer); }
                }

                // Replace the side's continuous blocking collider with two pieces either side of the opening.
                BoxCollider boundary = null; float best = float.PositiveInfinity;
                foreach (var box in root.GetComponentsInChildren<BoxCollider>())
                {
                    if (box.name != "Solid continuous boundary" || !box.enabled) continue;
                    float distance = Vector3.Distance(box.transform.position, gate + Vector3.up * box.transform.position.y);
                    if (distance < best) { best = distance; boundary = box; }
                }
                if (boundary != null && best < 6f)
                {
                    var t = boundary.transform;
                    float half = boundary.size.x * .5f;
                    float gateX = t.InverseTransformPoint(gate).x;
                    SplitSegment(t, boundary, -half + boundary.center.x, gateX - GateHalfGap);
                    SplitSegment(t, boundary, gateX + GateHalfGap, half + boundary.center.x);
                    boundary.enabled = false;
                    _disabledBoundary = boundary;
                }
            }

            // Breach puff and a beacon guests can see from anywhere.
            for (int i = 0; i < 9; i++)
            {
                var puff = Part(transform, "BreachSmoke", PrimitiveType.Sphere,
                    gate + Vector3.up * Random.Range(.5f, 3f) + along * Random.Range(-3f, 3f) + inward * Random.Range(-1f, 2f),
                    Vector3.one * Random.Range(.8f, 1.6f), Mat(i % 3 == 0 ? "BlastOrange" : "Smoke", i % 3 == 0 ? new Color(1f, .55f, .15f) : new Color(.35f, .35f, .35f)));
                puff.AddComponent<BreachPuff>();
            }
            var flash = new GameObject("BreachFlash").AddComponent<Light>();
            flash.transform.SetParent(transform, false); flash.transform.position = gate + Vector3.up * 2f;
            flash.type = LightType.Point; flash.range = 40f; flash.intensity = 12f; flash.color = new Color(1f, .7f, .4f);
            flash.gameObject.AddComponent<BreachPuff>();

            var beacon = new GameObject("EscapeBeacon");
            beacon.transform.SetParent(transform, false);
            beacon.transform.position = escapePoint;
            Part(beacon.transform, "Beam", PrimitiveType.Cylinder, Vector3.up * 12f, new Vector3(.45f, 12f, .45f), Mat("ExitGreen", new Color(.3f, 1f, .45f)));
            var exitSign = Sign(beacon.transform, "EXIT", Vector3.up * 4.2f, .14f, new Color(.4f, 1f, .5f));
            exitSign.gameObject.AddComponent<FaceCamera>();
            var glow = new GameObject("ExitGlow").AddComponent<Light>();
            glow.transform.SetParent(beacon.transform, false); glow.transform.localPosition = Vector3.up * 2f;
            glow.type = LightType.Point; glow.range = 12f; glow.intensity = 4f; glow.color = new Color(.3f, 1f, .45f); glow.shadows = LightShadows.None;
            _raidObjects.Add(beacon);
        }

        private void SplitSegment(Transform boundary, BoxCollider source, float from, float to)
        {
            if (to - from < .2f) return;
            var piece = new GameObject("Raided boundary segment");
            piece.transform.SetParent(transform, false);
            piece.transform.SetPositionAndRotation(boundary.TransformPoint(new Vector3((from + to) * .5f, source.center.y, source.center.z)), boundary.rotation);
            var box = piece.AddComponent<BoxCollider>();
            box.size = new Vector3(to - from, source.size.y, source.size.z);
            _raidObjects.Add(piece);
        }

        private void RestoreGate()
        {
            foreach (var r in _hiddenFence) if (r != null) r.enabled = true;
            _hiddenFence.Clear();
            if (_disabledBoundary != null) _disabledBoundary.enabled = true;
            _disabledBoundary = null;
            foreach (var o in _raidObjects) if (o != null) Destroy(o);
            _raidObjects.Clear();
            _flashers.Clear();
            _siren = null;
        }

        // ---------- Helpers ----------

        internal static Material Mat(string name, Color color)
        {
            if (Materials.TryGetValue(name, out var cached) && cached != null) return cached;
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var material = new Material(shader) { name = "Receipts_" + name, color = color };
            Materials[name] = material;
            return material;
        }

        internal static GameObject Part(Transform parent, string name, PrimitiveType type, Vector3 localPosition, Vector3 scale, Material material)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = material;
            return go;
        }

        internal static TextMesh Sign(Transform parent, string text, Vector3 localPosition, float size, Color color)
        {
            var go = new GameObject("Text_" + text);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            var mesh = go.AddComponent<TextMesh>();
            var font = UiFactory.DefaultFont;
            mesh.font = font; mesh.text = text; mesh.fontSize = 64; mesh.characterSize = size;
            mesh.anchor = TextAnchor.MiddleCenter; mesh.alignment = TextAlignment.Center; mesh.color = color;
            if (font != null) go.GetComponent<MeshRenderer>().sharedMaterial = font.material;
            return mesh;
        }
    }

    /// <summary>Short-lived cartoon blast: swells, then shrinks away.</summary>
    public sealed class BreachPuff : MonoBehaviour
    {
        private float _age;
        private Vector3 _scale;
        private Light _light;
        private void Start() { _scale = transform.localScale; _light = GetComponent<Light>(); }
        private void Update()
        {
            _age += Time.deltaTime;
            float t = _age / 1.6f;
            if (t >= 1f) { Destroy(gameObject); return; }
            transform.localScale = _scale * (1f + t * 2.5f) * (1f - t * t);
            transform.position += Vector3.up * Time.deltaTime * .8f;
            if (_light != null) _light.intensity = 12f * (1f - t);
        }
    }

    public sealed class FaceCamera : MonoBehaviour
    {
        private void LateUpdate()
        {
            var cam = Camera.main;
            if (cam == null) return;
            var away = transform.position - cam.transform.position; away.y = 0f;
            if (away.sqrMagnitude > .01f) transform.rotation = Quaternion.LookRotation(away);
        }
    }
}
