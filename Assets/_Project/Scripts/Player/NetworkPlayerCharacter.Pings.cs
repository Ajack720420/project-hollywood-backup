using System.Collections.Generic;
using ProjectHollywood.Audio;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Interaction;
using ProjectHollywood.Networking;
using Unity.Netcode;
using UnityEngine;

namespace ProjectHollywood.Player
{
    /// <summary>
    /// Guests' pings (TeamPingRules). The owner works out what the crosshair is on and asks the host; the host checks the
    /// guest may ping, spends their allowance and shows it to every guest's player only (Diddy never hears of it). A danger
    /// ping also reaches the bot guests as a scream (SurvivorTactics.HearCallout), and bot guests ping Diddy when they first
    /// see him. Pings are drawn as world markers and minimap dots through PartyEventPresenter.Pings.
    /// </summary>
    public partial class NetworkPlayerCharacter
    {
        private float _pingPressedAt = -10f;
        private TeamPingBudget _pingBudget;
        private static readonly Collider[] s_PingNear = new Collider[64];
        private static readonly List<ulong> s_PingAudience = new List<ulong>(8);

        // Owner: from the local input loop, after the menu, phase and alive gates. T / D-pad right are Diddy's rush.
        private void HandlePingInput(in GameplayInput input)
        {
            if (!input.ping || Role.Value != PlayerRole.Survivor) return;
            float now = Time.unscaledTime;
            bool second = now - _pingPressedAt <= TeamPingRules.DoubleTapSeconds;
            // A third tap starts over rather than counting as another double.
            _pingPressedAt = second ? -10f : now;
            Vector3 aim = CrosshairAimPoint(TeamPingRules.Range);
            if (second) { RequestTeamPingRpc(TeamPing.Danger, TeamPingSubject.Spot, aim); return; }
            var target = ResolvePingTarget(aim, out var subject, out var at);
            RequestTeamPingRpc(TeamPingRules.KindOf(target), subject, at);
        }

        /// <summary>What the local camera's crosshair is on, for a ping: Diddy, equipment, a way out, or just the spot.</summary>
        public TeamPingTarget ResolvePingTarget(Vector3 aim, out TeamPingSubject subject, out Vector3 at)
        {
            subject = TeamPingSubject.Spot; at = aim;
            var cam = Camera.main;
            if (!cam) return TeamPingTarget.Spot;
            Vector3 origin = cam.transform.position, forward = cam.transform.forward;
            float diddy = float.PositiveInfinity, item = float.PositiveInfinity, way = float.PositiveInfinity;
            Vector3 diddyAt = aim, itemAt = aim, wayAt = aim;
            TeamPingSubject itemSubject = TeamPingSubject.Spot, waySubject = TeamPingSubject.Spot;

            void Consider(Vector3 point, bool person, Transform owner, TeamPingSubject what, ref float best, ref Vector3 bestAt, ref TeamPingSubject bestWhat)
            {
                float score = TeamPingRules.OffAim(origin, forward, point, person, out _);
                if (score >= best || score > 1f) return;
                if (!GameplayPhysics.HasLineOfSight(origin, point, transform, owner)) return;
                best = score; bestAt = point; bestWhat = what;
            }

            TeamPingSubject unused = TeamPingSubject.Diddy;
            foreach (var other in MechanicsActors)
                if (other != null && other.IsSpawned && other.Role.Value == PlayerRole.Hunter && other.IsAlive.Value &&
                    !other.IsCloaked.Value && !other.IsHidden.Value)
                    Consider(other.transform.position + Vector3.up * 1.1f, true, other.transform, TeamPingSubject.Diddy, ref diddy, ref diddyAt, ref unused);

            var match = MatchStateNetwork.Instance;
            if (match != null && match.IsSpawned)
            {
                for (int i = 0; i < match.Gadgets.Count; i++)
                    if (match.Gadgets[i].available)
                        Consider(match.Gadgets[i].position + Vector3.up * .3f, false, null, GadgetSubject(match.Gadgets[i].gadget), ref item, ref itemAt, ref itemSubject);
                if (match.ReceiptMode.Value)
                {
                    for (int i = 0; i < match.Receipts.Count; i++)
                        if (match.Receipts[i].state == ReceiptState.Available)
                            Consider(match.Receipts[i].position + Vector3.up * .3f, false, null, TeamPingSubject.Receipt, ref item, ref itemAt, ref itemSubject);
                    for (int b = 0; b < match.BreachCount; b++)
                        Consider(match.BreachExit(b) + Vector3.up, true, null, TeamPingSubject.WayOut, ref way, ref wayAt, ref waySubject);
                    if (match.Raid.Value == RaidStage.None)
                        for (int i = 0; i < 2; i++)
                            if (match.TipLine(i) != Vector3.zero)
                                Consider(match.TipLine(i) + Vector3.up, true, null, TeamPingSubject.Payphone, ref way, ref wayAt, ref waySubject);
                }
            }
            foreach (var pickup in FindObjectsByType<WorldItemPickup>(FindObjectsSortMode.None))
            {
                var what = PickupSubject(pickup.itemType);
                if (what != TeamPingSubject.Spot && pickup.IsSpawned && pickup.IsAvailable.Value)
                    Consider(pickup.transform.position + Vector3.up * .3f, false, pickup.transform, what, ref item, ref itemAt, ref itemSubject);
            }
            for (int i = 0; i < EscapeWindowPresenter.OpenedCount; i++)
            {
                var unit = EscapeWindowPresenter.WindowUnit(i);
                if (unit) Consider(unit.position, false, unit, TeamPingSubject.Window, ref way, ref wayAt, ref waySubject);
            }
            // Doors are everywhere: only the ones close to where the crosshair lands.
            int near = Physics.OverlapSphereNonAlloc(aim, 3f, s_PingNear, Physics.AllLayers, QueryTriggerInteraction.Collide);
            for (int i = 0; i < near; i++)
            {
                var door = s_PingNear[i].GetComponentInParent<DoorInteractable>();
                if (door != null) Consider(s_PingNear[i].bounds.center, false, door.transform, TeamPingSubject.Door, ref way, ref wayAt, ref waySubject);
            }

            var target = TeamPingRules.Choose(diddy, item, way);
            switch (target)
            {
                case TeamPingTarget.Diddy: subject = TeamPingSubject.Diddy; at = diddyAt; break;
                case TeamPingTarget.Equipment: subject = itemSubject; at = itemAt; break;
                case TeamPingTarget.Route: subject = waySubject; at = wayAt; break;
            }
            return target;
        }

        private static TeamPingSubject PickupSubject(PickupItemType type) => type switch
        {
            PickupItemType.BaseballBat => TeamPingSubject.Bat,
            PickupItemType.Medkit => TeamPingSubject.Medkit,
            PickupItemType.Spatula => TeamPingSubject.Spatula,
            PickupItemType.CookingOil => TeamPingSubject.CookingOil,
            PickupItemType.EnergyDrink => TeamPingSubject.EnergyDrink,
            PickupItemType.Helmet => TeamPingSubject.Helmet,
            _ => TeamPingSubject.Spot, // baby oil is Diddy's
        };

        private static TeamPingSubject GadgetSubject(Gadget gadget) => gadget switch
        {
            Gadget.PaparazziCamera => TeamPingSubject.Camera,
            Gadget.Subpoena => TeamPingSubject.Subpoena,
            Gadget.AirHorn => TeamPingSubject.AirHorn,
            Gadget.FreezeRay => TeamPingSubject.FreezeRay,
            Gadget.TimeGun => TeamPingSubject.TimeGun,
            _ => TeamPingSubject.Spot,
        };

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void RequestTeamPingRpc(TeamPing kind, TeamPingSubject subject, Vector3 at) => TeamPingServer(kind, subject, at);

        /// <summary>Host: shows a ping from this guest to every guest's player. False when it isn't allowed now.</summary>
        public bool TeamPingServer(TeamPing kind, TeamPingSubject subject, Vector3 at)
        {
            var match = MatchStateNetwork.Instance;
            float reach = TeamPingRules.Range + TeamPingRules.HostSlack;
            if (!IsServer || !IsSpawned || match == null || match.Phase.Value != MatchPhase.Playing || Role.Value != PlayerRole.Survivor ||
                !IsAlive.Value || HasEscaped.Value || IsRecoveryProxy.Value || !TeamPingRules.Valid(kind, subject) ||
                !GameplayPhysics.IsFinite(at) || (at - transform.position).sqrMagnitude > reach * reach ||
                !TeamPingRules.Spend(ref _pingBudget, Time.time)) return false;
            if (kind == TeamPing.Danger) SurvivorTactics.HearCallout(at);
            s_PingAudience.Clear();
            foreach (var other in MechanicsActors)
                if (other != null && other.IsSpawned && other.Role.Value == PlayerRole.Survivor && !other.IsBot.Value &&
                    !other.IsRecoveryProxy.Value && !s_PingAudience.Contains(other.OwnerClientId))
                    s_PingAudience.Add(other.OwnerClientId);
            if (s_PingAudience.Count > 0) ShowTeamPingRpc(kind, subject, at, RpcTarget.Group(s_PingAudience, RpcTargetUse.Temp));
            return true;
        }

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        private void ShowTeamPingRpc(TeamPing kind, TeamPingSubject subject, Vector3 at, RpcParams rpcParams = default)
        {
            var local = LocalPlayer;
            // Only guests' players; a host who is Diddy can still be sent one through a bot guest's ownership.
            if (local == null || local.Role.Value != PlayerRole.Survivor) return;
            PartyEventPresenter.Pings.RemoveAll(p => p.sender == NetworkObjectId);
            float lift = subject == TeamPingSubject.Diddy ? 1.3f : kind == TeamPing.Equipment ? .9f : .6f;
            PartyEventPresenter.Pings.Add(new PartyEventPresenter.EventPing
            {
                at = at + Vector3.up * lift, label = TeamPingRules.Label(kind, subject), color = TeamPingRules.ColorOf(kind),
                until = Time.time + TeamPingRules.ShowSeconds(kind), forDiddy = false, sender = NetworkObjectId,
            });
            AudioManager.Instance?.Play2D(kind == TeamPing.Danger ? SoundCue.TeamPingDanger : SoundCue.TeamPing, .8f);
            string sender = this == local ? "YOU" : PlayerNameNet.Value.ToString();
            UI.YNArsenalHud.Notice(local, TeamPingRules.Notice(sender, kind, subject));
        }
    }
}
