using System;
using System.Collections.Generic;
using ProjectHollywood.Gameplay;
using Unity.Netcode;
using UnityEngine;

namespace ProjectHollywood.Networking
{
    public struct OilSpillState : INetworkSerializable, IEquatable<OilSpillState>
    {
        public uint id;
        public Vector3 position;
        public ulong spiller;
        public bool forGuests;
        public double expiresAt;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref id);
            serializer.SerializeValue(ref position);
            serializer.SerializeValue(ref spiller);
            serializer.SerializeValue(ref forGuests);
            serializer.SerializeValue(ref expiresAt);
        }

        public bool Equals(OilSpillState other) => id == other.id && position == other.position &&
            spiller == other.spiller && forGuests == other.forGuests && expiresAt == other.expiresAt;
    }

    public partial class MatchStateNetwork
    {
        // Persistent state, including expiry, is sent with the match to late joiners and reconnecting players.
        public NetworkList<OilSpillState> OilSpills;
        private uint _nextOilSpillId;
        private readonly Dictionary<uint, CookingOilSlick> _oilSpillVisuals = new Dictionary<uint, CookingOilSlick>();
        private readonly List<uint> _expiredOilVisuals = new List<uint>();

        public void SpawnOilSpillServer(Vector3 position, ulong spiller, bool forGuests = false,
            float lifetime = UniqueItemRules.OilSlickSeconds)
        {
            if (!IsServer || !IsSpawned || Phase.Value != MatchPhase.Playing || lifetime <= 0f) return;
            OilSpills.Add(new OilSpillState
            {
                id = ++_nextOilSpillId, position = position, spiller = spiller, forGuests = forGuests,
                expiresAt = MatchClock.Now(NetworkManager) + lifetime
            });
        }

        private void OnOilSpillsChanged(NetworkListEvent<OilSpillState> change) =>
            SyncOilSpills(change.Type == NetworkListEvent<OilSpillState>.EventType.Add);

        private void SyncOilSpills(bool playSplash = false)
        {
            if (!IsSpawned) return;
            double now = MatchClock.Now(NetworkManager);
            _expiredOilVisuals.Clear();
            foreach (var pair in _oilSpillVisuals) _expiredOilVisuals.Add(pair.Key);
            foreach (var spill in OilSpills)
            {
                float remaining = (float)(spill.expiresAt - now);
                if (remaining <= 0f) continue;
                _expiredOilVisuals.Remove(spill.id);
                if (_oilSpillVisuals.ContainsKey(spill.id)) continue;
                _oilSpillVisuals[spill.id] = CookingOilSlick.Spawn(spill.position, IsServer, spill.spiller,
                    spill.forGuests, remaining, playSplash);
            }
            foreach (uint id in _expiredOilVisuals)
            {
                if (_oilSpillVisuals[id]) Destroy(_oilSpillVisuals[id].gameObject);
                _oilSpillVisuals.Remove(id);
            }
        }

        private void TickOilSpillsServer()
        {
            double now = MatchClock.Now(NetworkManager);
            for (int i = OilSpills.Count - 1; i >= 0; i--)
                if (Phase.Value != MatchPhase.Playing || OilSpills[i].expiresAt <= now) OilSpills.RemoveAt(i);
        }

        private void ClearOilSpillVisuals()
        {
            foreach (var slick in _oilSpillVisuals.Values) if (slick) Destroy(slick.gameObject);
            _oilSpillVisuals.Clear();
        }
    }
}
