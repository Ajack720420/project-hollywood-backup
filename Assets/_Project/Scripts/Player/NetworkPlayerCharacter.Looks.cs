using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using Unity.Netcode;
using UnityEngine;

namespace ProjectHollywood.Player
{
    public partial class NetworkPlayerCharacter
    {
        // Which survivor character (SurvivorLooks on the survivor visual) this player wears. The host hands them out
        // (MatchStateNetwork.AssignSurvivorLooksServer); every peer shows the same one.
        public NetworkVariable<byte> SurvivorLook = new NetworkVariable<byte>(0,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        public string SurvivorLookName =>
            survivorVisualRoot && survivorVisualRoot.TryGetComponent<SurvivorLooks>(out var looks) ? looks.DisplayName(SurvivorLook.Value) : "";

        // Server: the character this player asked for (SurvivorCharacters index, -1 = no preference). Bots never ask.
        public int WantedSurvivorLookServer { get; private set; } = -1;

        /// <summary>Owner: play as this character when a guest. Taken characters go to whoever asked first.</summary>
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void RequestSurvivorCharacterRpc(byte index)
        {
            // The player can spawn before the match does; the match then applies the pick when it registers them.
            var match = MatchStateNetwork.Instance;
            if (index >= SurvivorCharacters.Count || match != null && match.Phase.Value == MatchPhase.Playing) return;
            WantedSurvivorLookServer = index;
            if (match != null && match.IsSpawned) match.AssignSurvivorLooksServer();
        }

        public void SetSurvivorLookServer(int index)
        {
            if (!IsServer) return;
            byte value = (byte)Mathf.Clamp(index, 0, 255);
            if (SurvivorLook.Value != value) SurvivorLook.Value = value;
        }

        // Shows the character and points the motion driver at the pack baked for their body.
        private void ApplySurvivorLook()
        {
            if (!survivorVisualRoot || !survivorVisualRoot.TryGetComponent<SurvivorLooks>(out var looks)) return;
            if (!looks.Apply(SurvivorLook.Value)) return;
            var presentation = GetComponent<SkeletalActionPresentation>();
            if (presentation && presentation.Motion != null) presentation.Motion.UseSurvivorPack(looks.PackName);
        }
    }
}
