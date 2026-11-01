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
            return player.Role.Value == PlayerRole.Hunter ? $"[F] Destroy receipt: {item}" : $"[F] Take receipt: {item}";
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
            if (player.UploadProgress.Value > 0f) return $"SENDING RECEIPT... {player.UploadProgress.Value * 100f:0}% (stay nearby)";
            return "[F] Send receipt";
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
    // Burner phones are placed after the skeleton is posed for the frame, so they stay in the hand.
    [DefaultExecutionOrder(205)]
    public sealed class ReceiptWorldPresenter : MonoBehaviour
    {
        private const string PerimeterRoot = "05 Woodland buffer and security perimeter";
        private const float GateHalfGap = 5.9f;
        private const int IgnoreRaycastLayer = 2;

        private readonly List<GameObject> _receiptProps = new List<GameObject>();
        private readonly GameObject[] _tipLines = new GameObject[2];
        private readonly Vector3[] _tipPositions = new Vector3[2];
        private readonly Dictionary<NetworkPlayerCharacter, GameObject> _carryProps = new Dictionary<NetworkPlayerCharacter, GameObject>();
        // Reused every frame, so syncing the carriers' props allocates nothing and never searches the scene.
        private readonly HashSet<NetworkPlayerCharacter> _seenCarriers = new HashSet<NetworkPlayerCharacter>();
        private readonly List<NetworkPlayerCharacter> _staleCarriers = new List<NetworkPlayerCharacter>();
        private readonly List<GameObject> _partySigns = new List<GameObject>();
        private readonly List<GameObject> _raidObjects = new List<GameObject>();
        private readonly List<Renderer> _hiddenFence = new List<Renderer>();
        private readonly List<(Light light, bool red)> _flashers = new List<(Light, bool)>();
        private readonly List<Collider> _disabledBoundaries = new List<Collider>();
        private AudioSource _siren;
        private RaidStage _shownRaid = RaidStage.None, _shownRaidB = RaidStage.None;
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

        private void LateUpdate()
        {
            foreach (var pair in _carryProps)
            {
                var character = pair.Key; var prop = pair.Value;
                if (!character || !prop) continue;
                var arms = SurvivorArms.Of(character);
                // In the left hand, screen glowing; on the belt while both hands are on the ray gun.
                if (SurvivorHold.Left(character) == LeftHandUse.Phone && arms != null && arms.LeftPalm(character.transform, out var palm, out var grip))
                    prop.transform.SetPositionAndRotation(palm + grip * new Vector3(0f, .02f, .02f), grip * Quaternion.Euler(-20f, 180f, 0f));
                else
                    prop.transform.SetPositionAndRotation(arms != null ? arms.Belt(character.transform, -1f) : character.transform.TransformPoint(new Vector3(-.2f, .9f, .06f)),
                        character.transform.rotation * Quaternion.Euler(0f, 90f, 0f));
            }
        }

        private void OnDestroy() => RestoreGate();

        // ---------- Receipts ----------

        // Each slot's root stays on the replicated floor point (the trigger and the pickup range use it); the evidence itself
        // is staged nearby on a table, counter or desk when one is in reach (EvidenceStaging), else on a labelled box.
        private readonly List<int> _receiptItems = new List<int>();
        private readonly List<Vector3> _receiptAt = new List<Vector3>();
        private readonly List<EvidenceStaging.Staged> _staged = new List<EvidenceStaging.Staged>();

        private void SyncReceipts(MatchStateNetwork match, bool active)
        {
            int count = active ? match.Receipts.Count : 0;
            while (_receiptProps.Count < count)
            {
                _receiptProps.Add(BuildReceiptProp(_receiptProps.Count));
                _receiptItems.Add(-1); _receiptAt.Add(new Vector3(float.NaN, 0f, 0f)); _staged.Add(null);
            }
            var view = Camera.main != null ? Camera.main.transform : null;
            for (int i = 0; i < _receiptProps.Count; i++)
            {
                var prop = _receiptProps[i];
                bool show = i < count && match.Receipts[i].state == ReceiptState.Available;
                if (prop.activeSelf != show) prop.SetActive(show);
                if (!show) continue;
                var slot = match.Receipts[i];
                if (_receiptItems[i] != slot.item || _receiptAt[i] != slot.position)
                {
                    if (_staged[i] != null && _staged[i].root != null) Destroy(_staged[i].root.gameObject);
                    prop.transform.position = slot.position;
                    _staged[i] = EvidenceStaging.Stage(prop.transform, slot.item, slot.position, i);
                    _receiptItems[i] = slot.item; _receiptAt[i] = slot.position;
                }
                _staged[i]?.Animate(Time.time + i, view);
            }
        }

        private GameObject BuildReceiptProp(int index)
        {
            var root = new GameObject($"Receipt_{index}") { layer = IgnoreRaycastLayer };
            root.transform.SetParent(transform, false);
            var trigger = root.AddComponent<SphereCollider>();
            trigger.isTrigger = true; trigger.radius = .9f; trigger.center = Vector3.up * .6f;
            root.AddComponent<ReceiptProp>().index = index;
            return root;
        }

        // What each carrier holds: the hand-sized piece of the evidence they grabbed (EvidenceModels.BuildCarry).
        private readonly Dictionary<NetworkPlayerCharacter, int> _carryItems = new Dictionary<NetworkPlayerCharacter, int>();

        private void SyncCarriers(bool active)
        {
            var seen = _seenCarriers;
            seen.Clear();
            var match = MatchStateNetwork.Instance;
            if (active)
            {
                foreach (var character in NetworkPlayerCharacter.MechanicsActors)
                {
                    if (character == null || !character.IsSpawned || character.CarriedReceipt.Value < 0 || !character.IsAlive.Value || character.IsHidden.Value) continue;
                    int carried = character.CarriedReceipt.Value;
                    int item = match != null && carried < match.Receipts.Count ? match.Receipts[carried].item : 0;
                    seen.Add(character);
                    if (_carryProps.TryGetValue(character, out var prop) && prop != null && _carryItems.TryGetValue(character, out int shown) && shown == item) continue;
                    if (prop != null) Destroy(prop);
                    prop = new GameObject("CarriedEvidence");
                    EvidenceModels.BuildCarry(item, prop.transform);
                    _carryProps[character] = prop; _carryItems[character] = item;
                }
            }
            var stale = _staleCarriers;
            stale.Clear();
            foreach (var pair in _carryProps) if (!seen.Contains(pair.Key)) stale.Add(pair.Key);
            foreach (var key in stale) { if (_carryProps[key] != null) Destroy(_carryProps[key]); _carryProps.Remove(key); _carryItems.Remove(key); }
        }

        // ---------- Tip lines ----------

        private void SyncTipLines(MatchStateNetwork match, bool active)
        {
            for (int i = 0; i < 2; i++)
            {
                Vector3 position = active ? match.TipLine(i) : Vector3.zero;
                bool show = active && position != Vector3.zero;
                if (_tipLines[i] != null && (!show || _tipPositions[i] != position)) { Destroy(_tipLines[i]); _tipLines[i] = null; }
                if (show && _tipLines[i] == null) { _tipLines[i] = BuildTipLine(i, position, match.TipYaw(i)); _tipPositions[i] = position; }
            }
        }

        private GameObject BuildTipLine(int tip, Vector3 position, float yaw)
        {
            var root = new GameObject($"FBI_TipLine_{tip}") { layer = IgnoreRaycastLayer };
            root.transform.SetParent(transform, false);
            // Open side toward MatchStateNetwork.TipLineFront, where callers stand.
            root.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            // The solid booth is on the Default layer so it blocks sight lines and the axe like any wall: line-of-sight
            // queries skip Ignore Raycast (cosmetic ragdoll limbs live there), where the root and its reach trigger stay.
            var body = new GameObject("Booth body").AddComponent<BoxCollider>();
            body.transform.SetParent(root.transform, false);
            body.center = new Vector3(0f, 1.2f, 0f); body.size = new Vector3(1f, 2.4f, .66f);
            // The booth goes up after the bots' collision navigation is built: carve it so routes go round it, not into it.
            var obstacle = root.AddComponent<UnityEngine.AI.NavMeshObstacle>();
            obstacle.shape = UnityEngine.AI.NavMeshObstacleShape.Box; obstacle.center = body.center; obstacle.size = body.size;
            obstacle.carving = true; obstacle.carveOnlyStationary = true;
            var trigger = root.AddComponent<SphereCollider>();
            trigger.isTrigger = true; trigger.radius = 1.4f; trigger.center = Vector3.up;
            root.AddComponent<TipLineProp>().tip = tip;

            BuildPayphone(root.transform);
            var light = new GameObject("TipLineLamp").AddComponent<Light>();
            light.transform.SetParent(root.transform, false); light.transform.localPosition = new Vector3(0f, 2.2f, .5f);
            light.type = LightType.Point; light.range = 5f; light.intensity = 2.2f; light.color = new Color(.4f, .6f, 1f);
            light.shadows = LightShadows.None;
            return root;
        }

        // A sheltered federal payphone: steel pedestal, three-sided booth hood (blue frame, glass sides, canopy with a white
        // band), stainless phone body with a dark keypad bezel and chrome keys, card reader, coin slot and return flap, an
        // instruction placard, a handset with real cups in a chrome cradle on a coiled armoured cord, a phone-book shelf,
        // and a lit sign with block lettering on both faces. Visual only; collider, trigger and lamp come from BuildTipLine.
        private static void BuildPayphone(Transform root)
        {
            var blue = Mat("FedBlue", new Color(.06f, .16f, .42f));
            var white = Mat("FedWhite", new Color(.92f, .93f, .95f));
            var glow = Mat("TipGlow", new Color(1f, .86f, .25f));
            glow.EnableKeyword("_EMISSION"); glow.SetColor("_EmissionColor", new Color(1f, .78f, .2f) * 1.8f);
            var panel = Mat("TipPanel", new Color(.03f, .07f, .2f));
            var bezel = Mat("PhoneBezel", new Color(.05f, .055f, .06f));
            Transform Paint(Transform part, Material m) { part.GetComponent<MeshRenderer>().sharedMaterial = m; return part; }
            Transform Box(Transform parent, string name, Vector3 p, Vector3 size, string key, float bevel = .01f, Vector3 euler = default) => WeaponModelFactory.Box(parent, name, p, size, key, bevel, euler);

            // Floor-standing booth shelter on a concrete plinth (open to the street, +z).
            Paint(Box(root, "Plinth", new Vector3(0f, .03f, .02f), new Vector3(1.04f, .06f, .7f), "Steel", .015f), Mat("PlinthConcrete", new Color(.55f, .54f, .5f)));
            Paint(Box(root, "Booth back", new Vector3(0f, 1.165f, -.26f), new Vector3(.9f, 2.21f, .04f), "Steel", .015f), blue);
            foreach (float side in new[] { -1f, 1f })
            {
                Paint(Box(root, "Booth side frame", new Vector3(side * .45f, 1.165f, 0f), new Vector3(.05f, 2.21f, .56f), "Steel", .015f), blue);
                Box(root, "Booth side glass", new Vector3(side * .45f, 1.6f, .02f), new Vector3(.02f, 1.05f, .44f), "Glass", .004f);
                Paint(Box(root, "Booth side trim", new Vector3(side * .45f, 1.0f, 0f), new Vector3(.06f, .06f, .58f), "Steel", .01f), blue);
            }
            Paint(Box(root, "Canopy", new Vector3(0f, 2.3f, .02f), new Vector3(1.0f, .09f, .66f), "Steel", .03f), blue);
            Paint(Box(root, "Canopy band", new Vector3(0f, 2.25f, .35f), new Vector3(.98f, .05f, .02f), "Steel", .006f), white);
            Paint(Box(root, "Back emblem plate", new Vector3(0f, 1.75f, -.285f), new Vector3(.42f, .42f, .012f), "Steel", .02f), white);
            Paint(Box(root, "Back emblem ring", new Vector3(0f, 1.75f, -.293f), new Vector3(.3f, .3f, .01f), "Steel", .05f), blue);

            // Stainless phone body on the back panel.
            var body = WeaponModelFactory.Root(root, "Phone"); body.localPosition = new Vector3(0f, 1.58f, -.16f);
            Box(body, "Housing", Vector3.zero, new Vector3(.34f, .62f, .15f), "Steel", .035f);
            Box(body, "Housing face", new Vector3(0f, 0f, .076f), new Vector3(.3f, .58f, .01f), "Steel", .02f);
            Paint(Box(body, "Placard", new Vector3(0f, .23f, .083f), new Vector3(.22f, .09f, .004f), "Steel", .004f), white);
            Paint(Box(body, "Placard stripe", new Vector3(0f, .255f, .086f), new Vector3(.2f, .016f, .003f), "Steel", .002f), blue);
            Box(body, "Card reader", new Vector3(.08f, .13f, .088f), new Vector3(.1f, .04f, .02f), "Rubber", .006f);
            Box(body, "Coin slot plate", new Vector3(-.06f, .13f, .086f), new Vector3(.07f, .05f, .012f), "Steel", .008f);
            Box(body, "Coin slot", new Vector3(-.06f, .13f, .093f), new Vector3(.04f, .006f, .004f), "Rubber", .001f);
            Paint(Box(body, "Keypad bezel", new Vector3(.03f, -.04f, .085f), new Vector3(.16f, .2f, .01f), "Steel", .012f), bezel);
            for (int row = 0; row < 4; row++)
                for (int col = 0; col < 3; col++)
                    Box(body, "Key", new Vector3(.03f + (col - 1) * .047f, .03f - row * .044f, .093f), new Vector3(.034f, .03f, .012f), "Steel", .007f);
            Box(body, "Coin return", new Vector3(.03f, -.22f, .09f), new Vector3(.1f, .07f, .03f), "Steel", .012f);
            Paint(Box(body, "Coin return flap", new Vector3(.03f, -.225f, .106f), new Vector3(.08f, .05f, .004f), "Steel", .004f), bezel);
            Box(body, "Cradle", new Vector3(-.135f, .02f, .095f), new Vector3(.05f, .3f, .05f), "Steel", .012f);
            Box(body, "Cradle hook", new Vector3(-.135f, .16f, .12f), new Vector3(.06f, .03f, .05f), "Steel", .01f);

            // Handset: grip with ear and mouth cups, resting in the cradle.
            var handset = WeaponModelFactory.Root(body, "Handset"); handset.localPosition = new Vector3(-.135f, .02f, .135f);
            Box(handset, "Grip", Vector3.zero, new Vector3(.042f, .2f, .038f), "Rubber", .014f);
            foreach (float end in new[] { 1f, -1f })
            {
                Box(handset, "Cup neck", new Vector3(0f, end * .11f, .012f), new Vector3(.046f, .04f, .05f), "Rubber", .012f);
                WeaponModelFactory.Cylinder(handset, end > 0 ? "Earpiece" : "Mouthpiece", new Vector3(0f, end * .125f, .045f), .036f, .03f, "Rubber", new Vector3(90f, 0f, 0f));
            }
            // Coiled armoured cord from the handset to the housing.
            var cord = new Vector3[60];
            for (int i = 0; i < cord.Length; i++)
            {
                float t = i / (cord.Length - 1f), a = t * Mathf.PI * 2f * 9f;
                var spine = new Vector3(-.135f + t * .03f, -.09f - Mathf.Sin(t * Mathf.PI) * .12f, .14f - t * .05f);
                cord[i] = spine + new Vector3(Mathf.Cos(a) * .012f, 0f, Mathf.Sin(a) * .012f);
            }
            WeaponModelFactory.Cable(body, "Armoured cord", cord, .007f, "Steel");
            // Phone-book shelf.
            Box(root, "Shelf", new Vector3(0f, 1.18f, -.08f), new Vector3(.62f, .035f, .3f), "Steel", .01f);
            foreach (float side in new[] { -1f, 1f })
                Box(root, "Shelf bracket", new Vector3(side * .28f, 1.12f, -.17f), new Vector3(.03f, .1f, .14f), "Steel", .006f);

            // Lit sign on the canopy, lettering on both faces.
            var sign = WeaponModelFactory.Root(root, "Sign"); sign.localPosition = new Vector3(0f, 2.62f, .02f);
            foreach (float side in new[] { -1f, 1f })
                WeaponModelFactory.Cylinder(root, "Sign mast", new Vector3(side * .5f, 2.45f, .02f), .022f, .22f, "Steel");
            Paint(Box(sign, "Sign box", Vector3.zero, new Vector3(1.42f, .36f, .1f), "Steel", .02f), blue);
            foreach (float face in new[] { 1f, -1f })
            {
                Paint(Box(sign, "Sign panel", new Vector3(0f, 0f, face * .05f), new Vector3(1.32f, .28f, .006f), "Steel", .002f), panel);
                BlockText(sign, "PAYPHONE", .12f, face * .056f, face > 0, glow);
            }
        }

        // Block letters from bevelled strokes in a 1 x 1.4 cell. mirrored = laid out for a viewer looking at the +z face.
        private static void BlockText(Transform parent, string text, float height, float z, bool mirrored, Material material)
        {
            const float w = .22f, cell = 1f, gap = .34f;
            float scale = height / 1.4f, width = 0f;
            foreach (char c in text) width += (c == ' ' ? .6f : cell) + gap;
            width -= gap;
            float x = -width * .5f;
            foreach (char c in text)
            {
                if (c == ' ') { x += .6f + gap; continue; }
                foreach (var (x0, y0, x1, y1, angle) in Strokes(c, w))
                {
                    float cx = x + (x0 + x1) * .5f, cy = (y0 + y1) * .5f - .7f;
                    var size = new Vector3((x1 - x0) * scale, (y1 - y0) * scale, .012f);
                    var stroke = WeaponModelFactory.Box(parent, "Letter " + c, new Vector3((mirrored ? -cx : cx) * scale, cy * scale, z), size, "Steel", .004f, new Vector3(0f, 0f, mirrored ? -angle : angle));
                    stroke.GetComponent<MeshRenderer>().sharedMaterial = material;
                }
                x += cell + gap;
            }
        }

        private static IEnumerable<(float x0, float y0, float x1, float y1, float angle)> Strokes(char c, float w)
        {
            const float h = 1.4f, mid = .6f;
            switch (c)
            {
                case 'F': return new[] { (0f, 0f, w, h, 0f), (0f, h - w, 1f, h, 0f), (0f, mid, .8f, mid + w, 0f) };
                case 'B': return new[] { (0f, 0f, w, h, 0f), (0f, h - w, .8f, h, 0f), (0f, mid, .8f, mid + w, 0f), (0f, 0f, .85f, w, 0f), (1f - w, mid + w, 1f, h - w, 0f), (1f - w, w, 1f, mid, 0f) };
                case 'I': return new[] { (.5f - w * .5f, 0f, .5f + w * .5f, h, 0f), (.15f, 0f, .85f, w, 0f), (.15f, h - w, .85f, h, 0f) };
                case 'T': return new[] { (0f, h - w, 1f, h, 0f), (.5f - w * .5f, 0f, .5f + w * .5f, h - w, 0f) };
                case 'P': return new[] { (0f, 0f, w, h, 0f), (0f, h - w, .85f, h, 0f), (0f, mid, .85f, mid + w, 0f), (1f - w, mid, 1f, h, 0f) };
                case 'L': return new[] { (0f, 0f, w, h, 0f), (0f, 0f, 1f, w, 0f) };
                case 'N': return new[] { (0f, 0f, w, h, 0f), (1f - w, 0f, 1f, h, 0f), (.5f - w * .5f, -.04f, .5f + w * .5f, h + .04f, 19f) };
                case 'E': return new[] { (0f, 0f, w, h, 0f), (0f, h - w, 1f, h, 0f), (0f, mid, .85f, mid + w, 0f), (0f, 0f, 1f, w, 0f) };
                default: return new (float, float, float, float, float)[0];
            }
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
            var stageB = active ? match.RaidB.Value : RaidStage.None;
            if (stage == _shownRaid && stageB == _shownRaidB) return;
            if (stage == RaidStage.None) { RestoreGate(); _shownRaid = _shownRaidB = RaidStage.None; return; }
            if (stage != _shownRaid)
            {
                Vector3 gate = match.RaidGate.Value;
                if (_shownRaid == RaidStage.None) BeginSirens(gate);
                if (stage == RaidStage.GateOpen) OpenGate(gate, match.EscapePoint);
                _shownRaid = stage;
            }
            // The second team (Diddy camped the first gate): another van, another blown gate.
            if (stageB != _shownRaidB)
            {
                Vector3 gate = match.RaidGateB.Value;
                if (_shownRaidB == RaidStage.None && stageB != RaidStage.None) BeginSirens(gate);
                if (stageB == RaidStage.GateOpen) OpenGate(gate, match.EscapePointB);
                _shownRaidB = stageB;
            }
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
                    _disabledBoundaries.Add(boundary);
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
            foreach (var boundary in _disabledBoundaries) if (boundary != null) boundary.enabled = true;
            _disabledBoundaries.Clear();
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
            if (font != null) go.GetComponent<MeshRenderer>().sharedMaterial = SignTextMaterial(font);
            return mesh;
        }

        // The font's own material (the legacy GUI/Text shader) reads unity_GUIZTestMode, which URP never sets, so the
        // lettering drew through walls and showed mirrored from behind ("360 DEAL" through the desk). The project's
        // depth-tested, one-sided sign shader fixes both; the font's material stays the fallback.
        private static Material _signText;
        private static Font _signFont;

        private static Material SignTextMaterial(Font font)
        {
            if (_signText != null && _signFont == font) return _signText;
            var shader = Shader.Find("ProjectHollywood/World sign text");
            if (shader == null) return font.material;
            _signFont = font;
            _signText = new Material(shader) { name = "Runtime sign lettering", mainTexture = font.material.mainTexture };
            // A dynamic font can rebuild its atlas as new characters are asked for: follow it.
            Font.textureRebuilt += rebuilt => { if (rebuilt == _signFont && _signText != null) _signText.mainTexture = rebuilt.material.mainTexture; };
            return _signText;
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
