using System.Collections.Generic;
using ProjectHollywood.Interaction;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.AI;

namespace ProjectHollywood.Gameplay
{
    /// <summary>Marks a barricade's body so placement queries (StaticScenery) never treat it as part of the map.</summary>
    public sealed class BarricadeBody : MonoBehaviour { }

    /// <summary>
    /// A barricade as an interactable. Guests pull a corridor piece over and vault it once it is down; they shove a door
    /// blocker across its doorway and, from the room side, slide it back. Diddy chops through anything that is down.
    /// </summary>
    public sealed class BarricadeProp : MonoBehaviour, IInteractable
    {
        public int index;

        public string GetPromptText(NetworkPlayerCharacter player)
        {
            var match = MatchStateNetwork.Instance;
            if (match == null || player == null || index >= match.Barricades.Count) return string.Empty;
            var slot = match.Barricades[index];
            string name = BarricadeRules.Name(slot.kind);
            if (slot.state == BarricadeState.Standing) return slot.Door ? $"[F] Shove the {name} across the door" : $"[F] Knock over the {name}";
            if (player.Role.Value != PlayerRole.Hunter) return slot.Door ? $"[F] Slide the {name} back" : $"[F / Space] Vault the {name}";
            return $"[F] {(player.MechanicsBlocksCombat ? "KICK" : "CHOP")} THROUGH THE {name}  ({BarricadeRules.ChopsFor(slot.kind) - slot.chops} left)";
        }

        public bool CanInteract(NetworkPlayerCharacter player)
        {
            var match = MatchStateNetwork.Instance;
            if (match == null || player == null || index >= match.Barricades.Count) return false;
            var slot = match.Barricades[index];
            if (slot.state == BarricadeState.Standing) return match.CanPullBarricade(player, index);
            if (slot.Door && player.Role.Value == PlayerRole.Survivor) return match.CanUnblockDoor(player, index);
            return match.CanCrossBarricade(player, index);
        }

        public void InteractServer(NetworkPlayerCharacter player)
        {
            var match = MatchStateNetwork.Instance;
            if (match == null || index >= match.Barricades.Count) return;
            var slot = match.Barricades[index];
            if (slot.state == BarricadeState.Standing) { match.PullBarricadeServer(player, index); return; }
            if (player.Role.Value == PlayerRole.Survivor)
            {
                if (slot.Door) match.UnblockDoorServer(player, index);
                else match.VaultBarricadeServer(player, index, transform);
                return;
            }
            match.BreakThroughBarricadeServer(player, index);
        }
    }

    /// <summary>
    /// Draws the replicated barricades (MatchStateNetwork.Barricades) on every peer and owns their collision.
    /// A corridor piece: an upright box (carved out of the bots' navmesh) while standing, a low box across the corridor once
    /// down (left out of the navmesh, so bots walk up to it and vault or chop), nothing once broken; the fall is animated
    /// from server time, and when it lands every peer gets the crash, a burst of dust and splinters and, close by, a jolt
    /// of the camera. A door blocker: the same box standing by the wall or slid across the doorway (eased into place, and
    /// back again when a guest slides it away), landing with a heavy thud. A chop shudders either.
    /// </summary>
    public sealed class BarricadeWorldPresenter : MonoBehaviour
    {
        private sealed class Piece
        {
            public GameObject root; public Transform pivot; public BoxCollider body; public NavMeshObstacle obstacle;
            public BarricadeSlot shown; public bool built, landed; public float hitAt = -10f;
        }

        private readonly List<Piece> _pieces = new List<Piece>();
        private static BarricadeWorldPresenter _instance;

        private void Awake() => _instance = this;
        private void OnDestroy() { if (_instance == this) _instance = null; }

        /// <summary>The fallen body of barricade <paramref name="index"/>, so a vault can pass over it. Null when there is none.</summary>
        public static Transform FallenBody(int index) =>
            _instance != null && index >= 0 && index < _instance._pieces.Count && _instance._pieces[index].body != null ? _instance._pieces[index].root.transform : null;

        private void Update()
        {
            var match = MatchStateNetwork.Instance;
            int count = match != null && match.IsSpawned && match.Barricades != null ? match.Barricades.Count : 0;
            while (_pieces.Count < count) _pieces.Add(new Piece());
            double now = match != null && match.NetworkManager != null ? MatchClock.Now(match.NetworkManager) : Time.timeAsDouble;
            for (int i = 0; i < _pieces.Count; i++)
            {
                var piece = _pieces[i];
                if (i >= count) { if (piece.root != null) piece.root.SetActive(false); continue; }
                var slot = match.Barricades[i];
                bool rebuild = !piece.built || piece.shown.position != slot.position || piece.shown.kind != slot.kind ||
                               piece.shown.height != slot.height || piece.shown.mode != slot.mode;
                if (rebuild) Build(piece, slot, i);
                if (!piece.root.activeSelf) piece.root.SetActive(true);
                if (piece.shown.state != slot.state || piece.shown.chops != slot.chops || rebuild) Apply(piece, slot, now, rebuild);
                piece.shown = slot;
                float since = (float)(now - slot.changedAt);
                float impact = slot.Door ? BarricadeRules.SlideImpactSeconds : BarricadeRules.ImpactSeconds;
                if (slot.state != BarricadeState.Down) piece.landed = false;
                else if (!piece.landed && since >= impact)
                {
                    piece.landed = true;
                    // Joining late or after the fact: no crash for a piece that came down long ago.
                    if (since < impact + .6f) Landed(slot);
                }
                // A chop shudders it: a quick rattle that dies away.
                float shudder = Time.time - piece.hitAt, rattle = slot.state == BarricadeState.Down && shudder < .3f ? Mathf.Sin(shudder * 70f) * 3f * (1f - shudder / .3f) : 0f;
                if (slot.Door)
                {
                    float slid = slot.state == BarricadeState.Down ? BarricadeRules.SlideCurve(since)
                        : slot.state == BarricadeState.Standing && since < BarricadeRules.SlideSeconds ? 1f - BarricadeRules.SlideCurve(since) : 0f;
                    // A heavy shove: it rocks a little as it goes.
                    float rock = slot.state != BarricadeState.Broken && since < BarricadeRules.SlideSeconds ? Mathf.Sin(since * 30f) * 1.5f * (1f - since / BarricadeRules.SlideSeconds) : 0f;
                    piece.pivot.localPosition = Vector3.forward * (slot.height * slid);
                    piece.pivot.localRotation = Quaternion.Euler(0f, rattle * .6f, rock + rattle * .4f);
                }
                else
                {
                    float angle = slot.state == BarricadeState.Standing ? 0f : BarricadeRules.FallAngle(since) - rattle;
                    piece.pivot.localRotation = Quaternion.Euler(angle, 0f, 0f);
                }
            }
        }

        private void Build(Piece piece, BarricadeSlot slot, int index)
        {
            if (piece.root != null) Destroy(piece.root);
            piece.root = new GameObject($"Barricade_{index}");
            piece.root.transform.SetParent(transform, false);
            piece.root.transform.SetPositionAndRotation(slot.position, Quaternion.Euler(0f, slot.yaw, 0f));
            piece.root.AddComponent<BarricadeBody>();
            piece.root.AddComponent<BarricadeProp>().index = index;
            piece.pivot = new GameObject("Pivot").transform;
            piece.pivot.SetParent(piece.root.transform, false);
            var model = BarricadeModels.Build(slot.kind, slot.Tall, piece.pivot);
            if (slot.Door)
            {
                // Slides along +z (Fall) with its front to the room (+x or -x, Along), its width along the wall.
                model.localRotation = Quaternion.Euler(0f, slot.mode == 1 ? 90f : -90f, 0f);
            }
            else
            {
                // Topples about its front foot.
                piece.pivot.localPosition = new Vector3(0f, 0f, slot.Depth * .5f);
                model.localPosition = new Vector3(0f, 0f, -slot.Depth * .5f);
            }
            piece.body = piece.root.AddComponent<BoxCollider>();
            piece.obstacle = piece.root.AddComponent<NavMeshObstacle>();
            piece.obstacle.shape = NavMeshObstacleShape.Box; piece.obstacle.carveOnlyStationary = true;
            // The interaction trigger covers both where it stands and where it ends up.
            var trigger = new GameObject("Reach") { layer = 2 };
            trigger.transform.SetParent(piece.root.transform, false);
            var box = trigger.AddComponent<BoxCollider>(); box.isTrigger = true;
            if (slot.Door) { box.center = new Vector3(0f, .9f, slot.height * .5f); box.size = new Vector3(slot.Depth + 1.6f, 1.8f, slot.Width + slot.height + .4f); }
            else { box.center = new Vector3(0f, .9f, slot.height * .5f); box.size = new Vector3(slot.Width + 1.2f, 1.8f, slot.height + slot.Depth + .8f); }
            piece.built = true;
        }

        // It hit the floor (or slammed into the doorway): sound, dust and, close by, a jolt of the local player's camera.
        private static void Landed(BarricadeSlot slot)
        {
            var local = NetworkPlayerCharacter.LocalPlayer;
            float distance = local != null ? Vector3.Distance(local.transform.position, slot.FallenCentre) : float.MaxValue;
            if (slot.Door)
            {
                Audio.AudioManager.Instance?.Play3D(Audio.SoundCue.DoorClose, slot.FallenCentre, 22f, 1f);
                Audio.AudioManager.Instance?.Play3D(Audio.SoundCue.MeleeHit, slot.FallenCentre, 18f, .5f);
                if (distance < 5f) local.Jolt(Mathf.Lerp(.25f, .05f, distance / 5f));
                return;
            }
            Audio.AudioManager.Instance?.Play3D(Audio.SoundCue.BarricadeCrash, slot.FallenCentre, 34f, 1f);
            for (int k = -1; k <= 1; k += 2)
                CombatImpactEffects.Play(ImpactEffectKind.Splinters, slot.FallenCentre + slot.Fall * (k * slot.height * .3f) + Vector3.up * .15f, slot.Fall * k);
            if (distance < 9f) local.Jolt(Mathf.Lerp(.45f, .1f, distance / 9f));
        }

        private static void Apply(Piece piece, BarricadeSlot slot, double now, bool rebuild)
        {
            float w = slot.Width, d = slot.Depth, h = slot.height, tall = slot.Tall;
            bool recent = now - slot.changedAt < 1.0;
            switch (slot.state)
            {
                case BarricadeState.Standing:
                    piece.pivot.gameObject.SetActive(true);
                    piece.body.enabled = true;
                    if (slot.Door) { piece.body.center = new Vector3(0f, tall * .5f, 0f); piece.body.size = new Vector3(d, tall, w); }
                    else { piece.body.center = new Vector3(0f, h * .5f, 0f); piece.body.size = new Vector3(w, h, d); }
                    piece.obstacle.enabled = true; piece.obstacle.carving = true; piece.obstacle.center = piece.body.center; piece.obstacle.size = piece.body.size;
                    break;
                case BarricadeState.Down:
                    piece.pivot.gameObject.SetActive(true);
                    piece.body.enabled = true;
                    if (slot.Door) { piece.body.center = new Vector3(0f, tall * .5f, h); piece.body.size = new Vector3(d, tall, w); }
                    else
                    {
                        float block = Mathf.Max(d, BarricadeRules.FallenBlockHeight);
                        piece.body.center = new Vector3(0f, block * .5f, d * .5f + h * .5f); piece.body.size = new Vector3(w, block, h);
                    }
                    piece.obstacle.enabled = false;
                    // A chop: splinters fly from where the axe bit.
                    if (!rebuild && slot.chops > piece.shown.chops)
                    {
                        CombatImpactEffects.Play(ImpactEffectKind.Splinters, slot.FallenCentre + Vector3.up * (slot.Door ? 1f : .4f), slot.Along);
                        piece.hitAt = Time.time;
                    }
                    break;
                default:
                    piece.pivot.gameObject.SetActive(false);
                    piece.body.enabled = false; piece.obstacle.enabled = false;
                    if (!rebuild && recent)
                    {
                        float spread = slot.Door ? w * .3f : h * .3f;
                        CombatImpactEffects.Play(ImpactEffectKind.Splinters, slot.FallenCentre + Vector3.up * (slot.Door ? .9f : .3f), slot.Along);
                        CombatImpactEffects.Play(ImpactEffectKind.Splinters, slot.FallenCentre + slot.Fall * spread + Vector3.up * .3f, -slot.Along);
                    }
                    break;
            }
            Physics.SyncTransforms();
        }
    }
}
