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

    /// <summary>A barricade as an interactable: guests pull a standing one and vault a fallen one; Diddy chops a fallen one.</summary>
    public sealed class BarricadeProp : MonoBehaviour, IInteractable
    {
        public int index;

        public string GetPromptText(NetworkPlayerCharacter player)
        {
            var match = MatchStateNetwork.Instance;
            if (match == null || player == null || index >= match.Barricades.Count) return string.Empty;
            var slot = match.Barricades[index];
            string name = BarricadeRules.Name(slot.kind);
            if (slot.state == BarricadeState.Standing) return $"[F] Knock over the {name}";
            return player.Role.Value == PlayerRole.Hunter ? $"[F] CHOP THROUGH THE {name}  ({BarricadeRules.ChopsToBreak - slot.chops} left)" : $"[F] Vault the {name}";
        }

        public bool CanInteract(NetworkPlayerCharacter player)
        {
            var match = MatchStateNetwork.Instance;
            if (match == null || player == null || index >= match.Barricades.Count) return false;
            return match.Barricades[index].state == BarricadeState.Standing ? match.CanPullBarricade(player, index) : match.CanCrossBarricade(player, index);
        }

        public void InteractServer(NetworkPlayerCharacter player)
        {
            var match = MatchStateNetwork.Instance;
            if (match == null || index >= match.Barricades.Count) return;
            var slot = match.Barricades[index];
            if (slot.state == BarricadeState.Standing) { match.PullBarricadeServer(player, index); return; }
            if (player.Role.Value == PlayerRole.Survivor) { match.VaultBarricadeServer(player, index, transform); return; }
            // Diddy: turn to it and swing (the swing's contact chops it: MatchStateNetwork.ChopBarricadeServer).
            Vector3 face = Vector3.Project(slot.FallenCentre - player.transform.position, slot.Along); face.y = 0f;
            if (face.sqrMagnitude > .01f) player.transform.rotation = Quaternion.LookRotation(face.normalized);
            player.PerformPrimaryAttackServer();
        }
    }

    /// <summary>
    /// Draws the replicated barricades (MatchStateNetwork.Barricades) on every peer and owns their collision: an upright
    /// box (carved out of the bots' navmesh) while standing, a low box across the passage once down (left out of the
    /// navmesh, so bots walk up to it and vault or chop), nothing once broken. The fall is animated from server time.
    /// </summary>
    public sealed class BarricadeWorldPresenter : MonoBehaviour
    {
        private sealed class Piece
        {
            public GameObject root; public Transform pivot; public BoxCollider body; public NavMeshObstacle obstacle;
            public BarricadeSlot shown; public bool built;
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
                bool rebuild = !piece.built || piece.shown.position != slot.position || piece.shown.kind != slot.kind || piece.shown.height != slot.height;
                if (rebuild) Build(piece, slot, i);
                if (!piece.root.activeSelf) piece.root.SetActive(true);
                if (piece.shown.state != slot.state || piece.shown.chops != slot.chops || rebuild) Apply(piece, slot, now, rebuild);
                piece.shown = slot;
                float angle = slot.state == BarricadeState.Standing ? 0f : BarricadeRules.FallAngle((float)(now - slot.changedAt));
                piece.pivot.localRotation = Quaternion.Euler(angle, 0f, 0f);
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
            // Topples about its front foot.
            piece.pivot = new GameObject("Pivot").transform;
            piece.pivot.SetParent(piece.root.transform, false);
            piece.pivot.localPosition = new Vector3(0f, 0f, slot.Depth * .5f);
            var model = BarricadeModels.Build(slot.kind, slot.height, piece.pivot);
            model.localPosition = new Vector3(0f, 0f, -slot.Depth * .5f);
            piece.body = piece.root.AddComponent<BoxCollider>();
            piece.obstacle = piece.root.AddComponent<NavMeshObstacle>();
            piece.obstacle.shape = NavMeshObstacleShape.Box; piece.obstacle.carveOnlyStationary = true;
            // The interaction trigger covers both where it stands and where it lies.
            var trigger = new GameObject("Reach") { layer = 2 };
            trigger.transform.SetParent(piece.root.transform, false);
            var box = trigger.AddComponent<BoxCollider>(); box.isTrigger = true;
            box.center = new Vector3(0f, .9f, slot.height * .5f); box.size = new Vector3(slot.Width + 1.2f, 1.8f, slot.height + slot.Depth + .8f);
            piece.built = true;
        }

        private static void Apply(Piece piece, BarricadeSlot slot, double now, bool rebuild)
        {
            float w = slot.Width, d = slot.Depth, h = slot.height;
            bool recent = now - slot.changedAt < 1.0;
            switch (slot.state)
            {
                case BarricadeState.Standing:
                    piece.pivot.gameObject.SetActive(true);
                    piece.body.enabled = true; piece.body.center = new Vector3(0f, h * .5f, 0f); piece.body.size = new Vector3(w, h, d);
                    piece.obstacle.enabled = true; piece.obstacle.carving = true; piece.obstacle.center = piece.body.center; piece.obstacle.size = piece.body.size;
                    break;
                case BarricadeState.Down:
                    piece.pivot.gameObject.SetActive(true);
                    float block = Mathf.Max(d, BarricadeRules.FallenBlockHeight);
                    piece.body.enabled = true; piece.body.center = new Vector3(0f, block * .5f, d * .5f + h * .5f); piece.body.size = new Vector3(w, block, h);
                    piece.obstacle.enabled = false;
                    // A chop: splinters fly from where the axe bit.
                    if (!rebuild && slot.chops > piece.shown.chops)
                        CombatImpactEffects.Play(ImpactEffectKind.Splinters, slot.FallenCentre + Vector3.up * .4f, slot.Along);
                    break;
                default:
                    piece.pivot.gameObject.SetActive(false);
                    piece.body.enabled = false; piece.obstacle.enabled = false;
                    if (!rebuild && recent)
                    {
                        CombatImpactEffects.Play(ImpactEffectKind.Splinters, slot.FallenCentre + Vector3.up * .3f, slot.Along);
                        CombatImpactEffects.Play(ImpactEffectKind.Splinters, slot.FallenCentre + slot.Fall * (h * .3f) + Vector3.up * .3f, -slot.Along);
                    }
                    break;
            }
            Physics.SyncTransforms();
        }
    }
}
