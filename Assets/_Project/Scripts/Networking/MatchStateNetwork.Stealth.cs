using System.Collections.Generic;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Player;
using Unity.Netcode;
using UnityEngine;

namespace ProjectHollywood.Networking
{
    // Decoy burners (StealthRules): a guest lobs a cheap phone and it rings where it lands, the same ring a guest carrying
    // a receipt makes, so Diddy (and his AI) can't tell it from the real thing until he gets there.
    public partial class MatchStateNetwork
    {
        private readonly List<(Vector3 at, float until, float nextRing)> _decoys = new List<(Vector3, float, float)>();

        public void LandDecoyServer(NetworkPlayerCharacter thrower, Vector3 from, Vector3 land)
        {
            if (!IsServer || Phase.Value != MatchPhase.Playing) return;
            DecoyRpc(from, land);
            _decoys.Add((land, Time.time + StealthRules.DecoyRingSeconds, Time.time + .6f));
            SessionController.Instance?.WriteTelemetry($"DECOY thrower={(thrower != null ? thrower.PlayerNameNet.Value.ToString() : "-")} at={land}");
        }

        private void TickDecoysServer()
        {
            for (int i = _decoys.Count - 1; i >= 0; i--)
            {
                var decoy = _decoys[i];
                if (Time.time >= decoy.until) { _decoys.RemoveAt(i); continue; }
                if (Time.time < decoy.nextRing) continue;
                RingAtServer(decoy.at);
                decoy.nextRing = Time.time + StealthRules.DecoyRingInterval;
                _decoys[i] = decoy;
            }
        }

        private void ClearDecoysServer() => _decoys.Clear();

        [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
        private void DecoyRpc(Vector3 from, Vector3 land)
        {
            if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null) DecoyBurner.Spawn(from, land, StealthRules.DecoyRingSeconds);
        }
    }
}
