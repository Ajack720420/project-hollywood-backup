using System.Collections.Generic;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Player;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace ProjectHollywood.Networking
{
    /// <summary>
    /// HANGOUT TV (HangoutTvRules): the host keeps what's on (an address) and the room's playback; every peer's
    /// HangoutTvPresenter builds the TV and, on Android, loads the page in its own browser and follows the playback.
    /// Anyone at the hangout can use the remote; the host can also move the TV.
    /// </summary>
    public partial class MatchStateNetwork
    {
        /// <summary>The page on the TV (HangoutTvRules.CleanUrl), empty when it's off.</summary>
        public NetworkVariable<FixedString512Bytes> HangoutTvUrl = new NetworkVariable<FixedString512Bytes>(default,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public NetworkVariable<HangoutTvState> HangoutTv = new NetworkVariable<HangoutTvState>(default,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        private readonly Dictionary<ulong, float> _tvRemoteNextAt = new Dictionary<ulong, float>();
        private double _tvPageSince;

        private double TvNow => NetworkManager != null ? NetworkManager.ServerTime.Time : Time.timeAsDouble;

        private bool TvRemoteReady(NetworkPlayerCharacter who)
        {
            if (!IsServer || !HangoutLive || who == null || !who.IsSpawned || who.IsRecoveryProxy.Value) return false;
            ulong id = who.SessionClientId;
            if (_tvRemoteNextAt.TryGetValue(id, out float next) && Time.unscaledTime < next) return false;
            _tvRemoteNextAt[id] = Time.unscaledTime + HangoutTvRules.RemoteCooldown;
            return true;
        }

        /// <summary>
        /// Server: put something on (from the remote: announced) or follow the remote holder's browsing (quiet). Browsing
        /// only counts from whoever holds the remote, so a page redirecting on someone else's phone never moves the room.
        /// </summary>
        public bool SetHangoutTvUrlServer(NetworkPlayerCharacter who, string typed, bool browsing)
        {
            if (!TvRemoteReady(who) || !HangoutTv.Value.placed) return false;
            if (browsing && HangoutTv.Value.driver != who.SessionClientId) return false;
            if (!HangoutTvRules.CleanUrl(typed, out string url))
            {
                if (!browsing) who.ItemNoticeRpc(new FixedString128Bytes("THE TV CAN'T OPEN THAT"));
                return false;
            }
            // A sign-in page or an address with a secret in it stays on the phone that opened it (the remote still can, on purpose).
            if (browsing && HangoutTvRules.PrivatePage(url)) return false;
            if (url == HangoutTvUrl.Value.ToString()) { TakeHangoutTvRemoteServer(who); return true; }
            HangoutTvUrl.Value = new FixedString512Bytes(url);
            _tvPageSince = TvNow;
            HangoutTv.Value = HangoutTvRules.NewPage(HangoutTv.Value, who.SessionClientId, _tvPageSince);
            if (!browsing)
                Announce(AnnouncementKind.Info, $"{who.PlayerNameNet.Value.ToString().Trim().ToUpperInvariant()} PUT {HangoutTvRules.SiteName(url).ToUpperInvariant()} ON THE TV");
            return true;
        }

        /// <summary>Server: TURN TV OFF.</summary>
        public bool TurnOffHangoutTvServer(NetworkPlayerCharacter who)
        {
            if (!TvRemoteReady(who) || HangoutTvUrl.Value.IsEmpty) return false;
            HangoutTvUrl.Value = default;
            HangoutTv.Value = HangoutTvRules.NewPage(HangoutTv.Value, who.SessionClientId, TvNow);
            return true;
        }

        /// <summary>Server: a playback button. <paramref name="localTime"/> is the presser's own video position (-1 for none).</summary>
        public bool HangoutTvCommandServer(NetworkPlayerCharacter who, HangoutTvCommand command, float localTime)
        {
            if (!TvRemoteReady(who) || HangoutTvUrl.Value.IsEmpty || command == HangoutTvCommand.None) return false;
            if (float.IsNaN(localTime) || float.IsInfinity(localTime) || localTime > 86400f) localTime = -1f;
            var state = HangoutTvRules.Apply(HangoutTv.Value, command, TvNow, localTime, _tvPageSince);
            state.driver = who.SessionClientId;
            HangoutTv.Value = state;
            return true;
        }

        /// <summary>Server: someone opened the TV screen to browse; from now on their page is the room's page.</summary>
        public void TakeHangoutTvRemoteServer(NetworkPlayerCharacter who)
        {
            if (!IsServer || !HangoutLive || who == null || who.IsRecoveryProxy.Value) return;
            var state = HangoutTv.Value;
            if (state.driver == who.SessionClientId) return;
            state.driver = who.SessionClientId;
            HangoutTv.Value = state;
        }

        /// <summary>Server (host's remote): MOVE THE TV HERE, in front of the host and facing them.</summary>
        public bool MoveHangoutTvServer(NetworkPlayerCharacter host)
        {
            if (!IsServer || !HangoutLive || host == null || !host.CanMeetUpInHangout) return false;
            PlaceHangoutTvServer(host.transform.position, host.transform.eulerAngles.y, HangoutTvRules.MoveDistanceFor(HangoutTv.Value.size), host.transform);
            return true;
        }

        /// <summary>Server (host's remote): the TV SIZE button. Takes the next size, or a given one.</summary>
        public bool SetHangoutTvSizeServer(int size)
        {
            if (!IsServer || !HangoutLive || !HangoutTv.Value.placed) return false;
            var state = HangoutTv.Value;
            state.size = (byte)HangoutTvRules.ClampSize(size);
            HangoutTv.Value = state;
            return true;
        }

        // The TV stands ahead of a viewer on the ground (closer if a wall is in the way), its screen facing them.
        private void PlaceHangoutTvServer(Vector3 viewer, float viewerYaw, float distance, Transform ignore = null)
        {
            Vector3 eye = viewer + Vector3.up * 1.5f, ahead = Quaternion.Euler(0f, viewerYaw, 0f) * Vector3.forward;
            foreach (var hit in Physics.RaycastAll(eye, ahead, distance + .8f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                if (ignore != null && hit.transform.IsChildOf(ignore)) continue;
                if (!TvGround(hit.collider)) continue;
                distance = Mathf.Min(distance, Mathf.Max(HangoutTvRules.MinPlaceDistance, hit.distance - .8f));
            }
            Vector3 spot = HangoutTvRules.PlaceAhead(viewer, viewerYaw, distance);
            float nearest = float.MaxValue;
            foreach (var hit in Physics.RaycastAll(spot + Vector3.up * 3f, Vector3.down, 8f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                if (hit.distance < nearest && TvGround(hit.collider)) { nearest = hit.distance; spot.y = hit.point.y; }
            var state = HangoutTv.Value;
            state.placed = true;
            state.position = spot;
            state.yaw = viewerYaw;   // its back to the far side: the screen (local -Z) looks back at the viewer
            HangoutTv.Value = state;
        }

        // The world itself: never people, cars or the TV in its old spot.
        private static bool TvGround(Collider collider) =>
            collider.GetComponentInParent<NetworkPlayerCharacter>() == null && collider.GetComponentInParent<HangoutVehicle>() == null &&
            !HangoutTvPresenter.IsTvPart(collider.transform);

        // When the hangout opens: the TV goes up ahead of the first spawn, switched off.
        private void BeginHangoutTvServer()
        {
            ResetHangoutTvServer();
            Vector3 viewer = Vector3.zero; float yaw = 0f;
            if (survivorSpawnPoints != null)
                foreach (var point in survivorSpawnPoints)
                    if (point != null) { viewer = point.position; yaw = point.eulerAngles.y; break; }
            PlaceHangoutTvServer(viewer, yaw, HangoutTvRules.PlaceDistance);
        }

        private void ResetHangoutTvServer()
        {
            HangoutTvUrl.Value = default;
            HangoutTv.Value = default;
            _tvRemoteNextAt.Clear();
            _tvPageSince = 0;
        }

        private void EnsureHangoutTvPresenter()
        {
            if (FindFirstObjectByType<HangoutTvPresenter>() == null) new GameObject("HangoutTvPresenter").AddComponent<HangoutTvPresenter>();
        }
    }
}
