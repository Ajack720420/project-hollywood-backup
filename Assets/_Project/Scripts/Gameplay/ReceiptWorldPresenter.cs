using System.Collections.Generic;
using UnityEngine;
using ProjectHollywood.Audio;
using ProjectHollywood.Interaction;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using ProjectHollywood.UI;

namespace ProjectHollywood.Gameplay
{
    /// <summary>A piece of evidence in the world. Guests photograph it; Diddy destroys it.</summary>
    public sealed class ReceiptProp : MonoBehaviour, IInteractable
    {
        public int index;

        public string GetPromptText(NetworkPlayerCharacter player)
        {
            var match = MatchStateNetwork.Instance;
            if (match == null || player == null || index >= match.Receipts.Count) return string.Empty;
            string item = ReceiptRules.ItemName(match.Receipts[index].item);
            if (player.Role.Value == PlayerRole.Hunter) return $"[F] Destroy evidence: {item}";
            if (player.PhotoProgress.Value > 0f) return $"TAKING PHOTO... {player.PhotoProgress.Value * 100f:0}% (hold steady)";
            return $"[F] Photograph: {item}";
        }

        public bool CanInteract(NetworkPlayerCharacter player) =>
            MatchStateNetwork.Instance != null && MatchStateNetwork.Instance.CanGrabReceipt(player, index);

        public void InteractServer(NetworkPlayerCharacter player) =>
            MatchStateNetwork.Instance?.InteractReceiptServer(player, index);
    }

    /// <summary>A Starlink dish (a tip line in code): the one signal Diddy can't jam. Photos of the evidence are uploaded here.</summary>
    public sealed class TipLineProp : MonoBehaviour, IInteractable
    {
        public int tip;

        public string GetPromptText(NetworkPlayerCharacter player)
        {
            var match = MatchStateNetwork.Instance;
            if (match == null || player == null) return string.Empty;
            if (player.UploadProgress.Value > 0f) return $"UPLOADING... {player.UploadProgress.Value * 100f:0}% (stay nearby)";
            int photos = player.Photos.Value;
            return photos > 1 ? $"[F] Upload {photos} photos" : "[F] Upload your photo";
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
                    {
                    // Nerves: the hand shakes harder with every unsent photo.
                    float nerves = ReceiptRules.Nerves(character.Photos.Value), t = Time.time * 9f + character.NetworkObjectId;
                    var shake = Quaternion.Euler((Mathf.PerlinNoise(t, 1.3f) - .5f) * 14f * nerves, (Mathf.PerlinNoise(2.7f, t) - .5f) * 14f * nerves, 0f);
                    prop.transform.SetPositionAndRotation(palm + grip * new Vector3(0f, .02f, .02f), grip * Quaternion.Euler(-20f, 180f, 0f) * shake);
                }
                else
                    prop.transform.SetPositionAndRotation(arms != null ? arms.Belt(character.transform, -1f) : character.transform.TransformPoint(new Vector3(-.2f, .9f, .06f)),
                        character.transform.rotation * Quaternion.Euler(0f, 90f, 0f));
            }
        }

        private void OnEnable() => MatchStateNetwork.PhotoFlashed += OnPhotoFlashed;

        private void OnDisable() => MatchStateNetwork.PhotoFlashed -= OnPhotoFlashed;

        private void OnDestroy() => RestoreGate();

        // A camera flash: a short, hard burst of white light where the photo was taken, seen across a dark room.
        private void OnPhotoFlashed(Vector3 at)
        {
            var flash = new GameObject("CameraFlash").AddComponent<Light>();
            flash.transform.SetParent(transform, false); flash.transform.position = at;
            flash.type = LightType.Point; flash.range = 13f; flash.intensity = 26f; flash.color = new Color(1f, .98f, .94f);
            flash.shadows = LightShadows.None;
            flash.gameObject.AddComponent<CameraFlashBurst>();
        }

        // ---------- Receipts ----------

        // The replicated floor point is where a guest walks up to (the pickup range is measured from it); the evidence stands
        // beside it (EvidenceStaging), and each slot's root moves to the prop, so the prompt comes up from any side of it.
        private readonly List<int> _receiptItems = new List<int>();
        private readonly List<Vector3> _receiptAt = new List<Vector3>();
        private readonly List<EvidenceStaging.Staged> _staged = new List<EvidenceStaging.Staged>();
        private readonly List<ReceiptState> _receiptStates = new List<ReceiptState>();

        // Diddy destroyed it: the whole thing comes down in a burst of dust and splinters, rather than blinking out.
        private void Smash(EvidenceStaging.Staged staged)
        {
            if (staged.model == null) return;
            Vector3 centre = staged.centre, side = staged.root.right;
            AudioManager.Instance?.Play3D(SoundCue.BarricadeCrash, centre, 34f, .9f);
            CombatImpactEffects.Play(ImpactEffectKind.Splinters, centre + Vector3.up * .3f, Vector3.up);
            CombatImpactEffects.Play(ImpactEffectKind.Splinters, centre + side * .4f - Vector3.up * .3f, side);
            CombatImpactEffects.Play(ImpactEffectKind.Splinters, centre - side * .4f - Vector3.up * .3f, -side);
            var wreck = Instantiate(staged.model.gameObject, staged.model.position, staged.model.rotation, transform);
            wreck.AddComponent<EvidenceCollapse>().Begin(staged.model.lossyScale);
            var local = NetworkPlayerCharacter.LocalPlayer;
            if (local != null)
            {
                float distance = Vector3.Distance(local.transform.position, centre);
                if (distance < 9f) local.Jolt(Mathf.Lerp(.4f, .08f, distance / 9f));
            }
        }

        private void SyncReceipts(MatchStateNetwork match, bool active)
        {
            int count = active ? match.Receipts.Count : 0;
            while (_receiptProps.Count < count)
            {
                _receiptProps.Add(BuildReceiptProp(_receiptProps.Count));
                _receiptItems.Add(-1); _receiptAt.Add(new Vector3(float.NaN, 0f, 0f)); _staged.Add(null); _receiptStates.Add(ReceiptState.Hidden);
            }
            var view = Camera.main != null ? Camera.main.transform : null;
            for (int i = 0; i < _receiptProps.Count; i++)
            {
                var prop = _receiptProps[i];
                // Photographed evidence stays where it stands, spent (no glow, tagged PHOTOGRAPHED); only Diddy destroying it
                // takes it away.
                var state = i < count ? match.Receipts[i].state : ReceiptState.Hidden;
                if (state == ReceiptState.Shredded && _receiptStates[i] != ReceiptState.Shredded && _receiptStates[i] != ReceiptState.Hidden && _staged[i] != null) Smash(_staged[i]);
                _receiptStates[i] = state;
                bool show = state == ReceiptState.Available || state == ReceiptState.Carried || state == ReceiptState.Leaked;
                if (prop.activeSelf != show) prop.SetActive(show);
                if (!show) continue;
                var slot = match.Receipts[i];
                if (_receiptItems[i] != slot.item || _receiptAt[i] != slot.position)
                {
                    if (_staged[i] != null && _staged[i].root != null) Destroy(_staged[i].root.gameObject);
                    prop.transform.position = slot.position;
                    var staged = EvidenceStaging.Stage(prop.transform, slot.item, slot.position, i);
                    _staged[i] = staged;
                    // The root goes to the prop (the staging keeps its own world position while the root moves under it).
                    Vector3 at = staged.root.position;
                    staged.root.SetParent(null, true);
                    prop.transform.position = at;
                    staged.root.SetParent(prop.transform, true);
                    var reach = prop.GetComponent<SphereCollider>();
                    Vector2 half = EvidenceModels.Footprint(slot.item) * staged.scale;
                    reach.radius = Mathf.Max(.9f, Mathf.Max(half.x, half.y) + .35f);
                    _receiptItems[i] = slot.item; _receiptAt[i] = slot.position;
                }
                _staged[i]?.SetSpent(state != ReceiptState.Available);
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

        /// <summary>The middle of a slot's evidence in the world, for the HUD's marker (the floor point until it's staged).</summary>
        public Vector3 EvidenceCentre(int index, Vector3 fallback) =>
            index >= 0 && index < _staged.Count && _staged[index] != null && _staged[index].root != null ? _staged[index].centre : fallback;

        // What each guest with photos holds: their phone, screen lit (EvidenceModels.BuildPhone).

        private void SyncCarriers(bool active)
        {
            var seen = _seenCarriers;
            seen.Clear();
            var match = MatchStateNetwork.Instance;
            if (active)
            {
                foreach (var character in NetworkPlayerCharacter.MechanicsActors)
                {
                    if (character == null || !character.IsSpawned || !character.IsAlive.Value || character.IsHidden.Value ||
                        (character.Photos.Value <= 0 && character.PhotoProgress.Value <= 0f)) continue;
                    seen.Add(character);
                    if (_carryProps.TryGetValue(character, out var prop) && prop != null) continue;
                    prop = new GameObject("EvidencePhone");
                    EvidenceModels.BuildPhone(prop.transform);
                    _carryProps[character] = prop;
                }
            }
            var stale = _staleCarriers;
            stale.Clear();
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
                if (show && _tipLines[i] == null) { _tipLines[i] = BuildTipLine(i, position, match.TipYaw(i)); _tipPositions[i] = position; }
            }
        }

        private GameObject BuildTipLine(int tip, Vector3 position, float yaw)
        {
            var root = new GameObject($"FBI_TipLine_{tip}") { layer = IgnoreRaycastLayer };
            root.transform.SetParent(transform, false);
            // Open side toward MatchStateNetwork.TipLineFront, where callers stand.
            root.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            // The solid rack is on the Default layer so it blocks sight lines and the axe like any wall: line-of-sight
            // queries skip Ignore Raycast (cosmetic ragdoll limbs live there), where the root and its reach trigger stay.
            var body = new GameObject("Uplink body").AddComponent<BoxCollider>();
            body.transform.SetParent(root.transform, false);
            body.center = new Vector3(0f, 1.2f, 0f); body.size = new Vector3(1f, 2.4f, .66f);
            // The booth goes up after the bots' collision navigation is built: carve it so routes go round it, not into it.
            var obstacle = root.AddComponent<UnityEngine.AI.NavMeshObstacle>();
            obstacle.shape = UnityEngine.AI.NavMeshObstacleShape.Box; obstacle.center = body.center; obstacle.size = body.size;
            obstacle.carving = true; obstacle.carveOnlyStationary = true;
            var trigger = root.AddComponent<SphereCollider>();
            trigger.isTrigger = true; trigger.radius = 1.4f; trigger.center = Vector3.up;
            root.AddComponent<TipLineProp>().tip = tip;

            BuildUplink(root.transform, MastTop(position));
            var light = new GameObject("TipLineLamp").AddComponent<Light>();
            light.transform.SetParent(root.transform, false); light.transform.localPosition = new Vector3(0f, 2.2f, .5f);
            light.type = LightType.Point; light.range = 5f; light.intensity = 2.2f; light.color = new Color(.55f, .75f, 1f);
            light.shadows = LightShadows.None;
            return root;
        }

        // The uplink's mast runs up to 5.5 m outdoors (a beacon you can find across the block), stopping short of a ceiling.
        private static float MastTop(Vector3 position)
        {
            const float from = 1.2f, highest = 5.5f, lowest = 2.5f;
            float top = highest;
            foreach (var hit in Physics.RaycastAll(position + Vector3.up * from, Vector3.up, highest, ~0, QueryTriggerInteraction.Ignore))
                top = Mathf.Min(top, from + hit.distance - .3f);
            return Mathf.Clamp(top, lowest, highest);
        }

        /// <summary>A Starlink to look at, for the pre-match briefing: the same model the map uses.</summary>
        public static Transform BuildStarlink(Transform parent)
        {
            var root = WeaponModelFactory.Root(parent, "Starlink");
            BuildUplink(root, 3f);
            return root;
        }

        // The CIA's portable Starlink: a rugged rack case with a status screen, blinking LEDs and CIA stencils, the flat white
        // rectangular dish on its stalk tilted at the sky, a telescopic mast with a blinking beacon, coiled cable, and a lit
        // STARLINK sign on both faces. Front (+z) is where senders stand. Visual only; collider, trigger and lamp come from BuildTipLine.
        private static void BuildUplink(Transform root, float mastTop)
        {
            var olive = Mat("UplinkCase", new Color(.13f, .15f, .11f));
            var black = Mat("UplinkBlack", new Color(.035f, .037f, .04f));
            var white = Mat("UplinkDish", new Color(.9f, .91f, .93f));
            var stencil = Mat("UplinkStencil", new Color(.95f, .86f, .3f));
            var screen = Mat("UplinkScreen", new Color(.1f, .6f, .35f));
            screen.EnableKeyword("_EMISSION"); screen.SetColor("_EmissionColor", new Color(.15f, 1f, .5f) * 1.4f);
            var led = Mat("UplinkLed", new Color(1f, .25f, .2f));
            led.EnableKeyword("_EMISSION"); led.SetColor("_EmissionColor", new Color(1f, .2f, .15f) * 2.2f);
            var glow = Mat("UplinkGlow", new Color(.75f, .9f, 1f));
            glow.EnableKeyword("_EMISSION"); glow.SetColor("_EmissionColor", new Color(.55f, .8f, 1f) * 2f);
            var panel = Mat("UplinkPanel", new Color(.02f, .05f, .12f));
            Transform Paint(Transform part, Material m) { part.GetComponent<MeshRenderer>().sharedMaterial = m; return part; }
            Transform Box(Transform parent, string name, Vector3 p, Vector3 size, string key, float bevel = .01f, Vector3 euler = default) => WeaponModelFactory.Box(parent, name, p, size, key, bevel, euler);

            // Rack case on casters, two stacked units.
            Paint(Box(root, "Rack case", new Vector3(0f, .6f, 0f), new Vector3(.92f, 1.04f, .6f), "Steel", .04f), olive);
            Paint(Box(root, "Rack lid seam", new Vector3(0f, .8f, .302f), new Vector3(.9f, .025f, .01f), "Steel", .004f), black);
            foreach (float x in new[] { -.42f, .42f })
                foreach (float z in new[] { -.25f, .25f })
                    WeaponModelFactory.Cylinder(root, "Caster", new Vector3(x, .045f, z), .045f, .04f, "Rubber", new Vector3(0f, 0f, 90f));
            foreach (float x in new[] { -.47f, .47f })
                Paint(Box(root, "Case handle", new Vector3(x, .9f, 0f), new Vector3(.03f, .05f, .26f), "Steel", .01f), black);
            for (int c = 0; c < 4; c++)
                Paint(Box(root, "Corner guard", new Vector3((c % 2 == 0 ? -1f : 1f) * .44f, c < 2 ? .1f : 1.1f, .28f), new Vector3(.07f, .07f, .07f), "Steel", .01f), black);
            // Front: status screen with a signal bar, a row of LEDs, an FBI stencil on the lower unit.
            Paint(Box(root, "Status screen", new Vector3(-.12f, .98f, .302f), new Vector3(.42f, .2f, .012f), "Glass", .006f), screen);
            for (int b = 0; b < 5; b++)
                Paint(Box(root, "Signal bar", new Vector3(.2f + b * .045f, .92f + b * .02f, .305f), new Vector3(.025f, .04f + b * .04f, .01f), "Steel", .003f), b < 4 ? screen : black);
            for (int l = 0; l < 6; l++)
                Paint(Box(root, "Status LED", new Vector3(-.3f + l * .07f, .84f, .305f), new Vector3(.025f, .025f, .01f), "Steel", .004f), l % 2 == 0 ? led : screen);
            var fbi = WeaponModelFactory.Root(root, "CIA stencil"); fbi.localPosition = new Vector3(0f, .42f, .303f);
            BlockText(fbi, "CIA", .2f, .004f, true, stencil);

            // The dish you know from every rooftop: a flat white rectangle on one stalk, tilted up at the sky.
            WeaponModelFactory.Cylinder(root, "Dish stalk", new Vector3(.2f, 1.3f, .02f), .03f, .32f, "Steel");
            var dish = WeaponModelFactory.Root(root, "Dish"); dish.localPosition = new Vector3(.2f, 1.62f, .08f); dish.localRotation = Quaternion.Euler(-40f, 0f, 0f);
            Paint(Box(dish, "Dish face", Vector3.zero, new Vector3(.96f, .62f, .04f), "Steel", .03f), white);
            Paint(Box(dish, "Dish back", new Vector3(0f, 0f, -.035f), new Vector3(.5f, .34f, .04f), "Steel", .015f), black);

            // Telescopic mast behind the case, three sections narrowing, up to the beacon.
            float mastBase = 1.12f, height = Mathf.Max(.6f, mastTop - mastBase);
            for (int section = 0; section < 3; section++)
            {
                float from = mastBase + height * section / 3f, to = mastBase + height * (section + 1) / 3f;
                WeaponModelFactory.Cylinder(root, "Mast section", new Vector3(-.3f, (from + to) * .5f, -.18f), .03f - section * .006f, (to - from) + .04f, "Steel");
            }
            foreach (float y in new[] { .55f, .85f })
                WeaponModelFactory.Cylinder(root, "Antenna ring", new Vector3(-.3f, mastBase + height * y, -.18f), .07f, .015f, "Steel");
            var beacon = WeaponModelFactory.Cylinder(root, "Beacon", new Vector3(-.3f, mastTop + .04f, -.18f), .05f, .08f, "Steel");
            Paint(beacon, glow);
            var beaconLight = new GameObject("Beacon light").AddComponent<Light>();
            beaconLight.transform.SetParent(root, false); beaconLight.transform.localPosition = new Vector3(-.3f, mastTop + .15f, -.18f);
            beaconLight.type = LightType.Point; beaconLight.range = 7f; beaconLight.intensity = 3f; beaconLight.color = new Color(.5f, .75f, 1f);
            beaconLight.shadows = LightShadows.None;
            beaconLight.gameObject.AddComponent<UplinkBeacon>();

            // Coiled cable from the case up the mast.
            var cable = new Vector3[40];
            for (int i = 0; i < cable.Length; i++)
            {
                float t = i / (cable.Length - 1f), a = t * Mathf.PI * 2f * 6f;
                cable[i] = new Vector3(-.3f + Mathf.Cos(a) * .045f, .95f + t * Mathf.Min(1.1f, height * .5f), -.18f + Mathf.Sin(a) * .045f);
            }
            WeaponModelFactory.Cable(root, "Mast cable", cable, .008f, "Rubber");

            // Lit sign on the mast, lettering on both faces.
            var sign = WeaponModelFactory.Root(root, "Sign"); sign.localPosition = new Vector3(0f, Mathf.Min(2.3f, mastTop - .2f), -.12f);
            Paint(Box(sign, "Sign box", Vector3.zero, new Vector3(1.12f, .3f, .08f), "Steel", .02f), black);
            foreach (float face in new[] { 1f, -1f })
            {
                Paint(Box(sign, "Sign panel", new Vector3(0f, 0f, face * .04f), new Vector3(1.04f, .23f, .006f), "Steel", .002f), panel);
                BlockText(sign, "STARLINK", .11f, face * .046f, face > 0, glow);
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
                case 'C': return new[] { (0f, 0f, w, h, 0f), (0f, h - w, 1f, h, 0f), (0f, 0f, 1f, w, 0f) };
                case 'A': return new[] { (0f, 0f, w, h, 0f), (1f - w, 0f, 1f, h, 0f), (0f, h - w, 1f, h, 0f), (0f, mid, 1f, mid + w, 0f) };
                case 'S': return new[] { (0f, h - w, 1f, h, 0f), (0f, mid, 1f, mid + w, 0f), (0f, 0f, 1f, w, 0f), (0f, mid, w, h, 0f), (1f - w, 0f, 1f, mid + w, 0f) };
                case 'R': return new[] { (0f, 0f, w, h, 0f), (0f, h - w, .85f, h, 0f), (0f, mid, .85f, mid + w, 0f), (1f - w, mid, 1f, h, 0f), (.62f - w * .5f, -.03f, .62f + w * .5f, mid + .06f, 28f) };
                case 'B': return new[] { (0f, 0f, w, h, 0f), (0f, h - w, .8f, h, 0f), (0f, mid, .8f, mid + w, 0f), (0f, 0f, .85f, w, 0f), (1f - w, mid + w, 1f, h - w, 0f), (1f - w, w, 1f, mid, 0f) };
                case 'I': return new[] { (.5f - w * .5f, 0f, .5f + w * .5f, h, 0f), (.15f, 0f, .85f, w, 0f), (.15f, h - w, .85f, h, 0f) };
                case 'T': return new[] { (0f, h - w, 1f, h, 0f), (.5f - w * .5f, 0f, .5f + w * .5f, h - w, 0f) };
                case 'P': return new[] { (0f, 0f, w, h, 0f), (0f, h - w, .85f, h, 0f), (0f, mid, .85f, mid + w, 0f), (1f - w, mid, 1f, h, 0f) };
                case 'L': return new[] { (0f, 0f, w, h, 0f), (0f, 0f, 1f, w, 0f) };
                case 'N': return new[] { (0f, 0f, w, h, 0f), (1f - w, 0f, 1f, h, 0f), (.5f - w * .5f, -.04f, .5f + w * .5f, h + .04f, 19f) };
                case 'E': return new[] { (0f, 0f, w, h, 0f), (0f, h - w, 1f, h, 0f), (0f, mid, .85f, mid + w, 0f), (0f, 0f, 1f, w, 0f) };
                case 'U': return new[] { (0f, w * .5f, w, h, 0f), (1f - w, w * .5f, 1f, h, 0f), (0f, 0f, 1f, w, 0f) };
                case 'K': return new[] { (0f, 0f, w, h, 0f), (.61f - w * .5f, .44f, .61f + w * .5f, 1.56f, -44f), (.61f - w * .5f, -.19f, .61f + w * .5f, .79f, 52f) };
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
            var van = BuildRaidVan(transform).gameObject;
            van.transform.SetPositionAndRotation(gate - inward * 7f, Quaternion.LookRotation(along));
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

        /// <summary>The Feds' van: the one that turns up at the gate, for the pre-match scene to park there as well. Visual only.</summary>
        public static Transform BuildRaidVan(Transform parent)
        {
            var van = new GameObject("FBI_RaidVan");
            van.transform.SetParent(parent, false);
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
            return van.transform;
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

    /// <summary>A camera flash: full brightness for a blink, gone in a fifth of a second.</summary>
    public sealed class CameraFlashBurst : MonoBehaviour
    {
        private float _age, _peak;
        private Light _light;
        private void Start() { _light = GetComponent<Light>(); _peak = _light != null ? _light.intensity : 0f; }
        private void Update()
        {
            _age += Time.deltaTime;
            if (_age >= .22f) { Destroy(gameObject); return; }
            if (_light != null) _light.intensity = _peak * (_age < .05f ? 1f : 1f - (_age - .05f) / .17f);
        }
    }

    /// <summary>Smashed evidence: a copy of the prop drops flat where it stood, lies there a moment, then goes.</summary>
    public sealed class EvidenceCollapse : MonoBehaviour
    {
        private const float DropSeconds = .34f, LieSeconds = 2.2f, GoSeconds = .4f;
        private Vector3 _scale;
        private Quaternion _from, _to;
        private float _age;

        public void Begin(Vector3 scale)
        {
            _scale = scale;
            _from = transform.rotation;
            _to = _from * Quaternion.Euler(Random.Range(-6f, 6f), Random.Range(-14f, 14f), Random.Range(-6f, 6f));
        }

        private void Update()
        {
            _age += Time.deltaTime;
            float drop = Mathf.Clamp01(_age / DropSeconds);
            drop *= drop;
            float gone = Mathf.Clamp01((_age - DropSeconds - LieSeconds) / GoSeconds);
            float flat = Mathf.Lerp(1f, .1f, drop) * (1f - gone), wide = 1f + .22f * drop;
            transform.localScale = new Vector3(_scale.x * wide, _scale.y * flat, _scale.z * wide);
            transform.rotation = Quaternion.Slerp(_from, _to, drop);
            if (gone >= 1f) Destroy(gameObject);
        }
    }

    /// <summary>The uplink's beacon: a slow double blink, so the mast is easy to pick out across the block.</summary>
    public sealed class UplinkBeacon : MonoBehaviour
    {
        private Light _light;
        private float _peak;
        private void Start() { _light = GetComponent<Light>(); _peak = _light != null ? _light.intensity : 0f; }
        private void Update()
        {
            if (_light == null) return;
            float t = Mathf.Repeat(Time.time, 1.6f);
            _light.intensity = t < .12f || (t > .3f && t < .42f) ? _peak : _peak * .15f;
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
