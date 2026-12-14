using SlopCreator.Characters;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace ProjectHollywood.Player
{
    // The player's own Slop Creator character (the creator's USE IN GAME button, SlopCharacters.PlayerCharacter) drawn in place
    // of the survivor look (CreatorSurvivor). Cosmetic only: the survivor look the host handed out (SurvivorLook) still decides
    // the name, voice and motion pack, and every gameplay system keeps using the survivor body.
    public partial class NetworkPlayerCharacter
    {
        // The owner's character, packed (SlopCharacters.Pack: gzip + base64 without the photo data, about 1-2 KB). Empty = the survivor look.
        public NetworkVariable<FixedString4096Bytes> CreatorLook = new NetworkVariable<FixedString4096Bytes>(default,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

        /// <summary>The creator character drawn for this player, or null.</summary>
        public CreatorSurvivor CreatorSurvivorShown { get; private set; }
        private string _creatorLookShown = "";
        /// <summary>Log each step (tests and diagnostics).</summary>
        public static bool LogCreatorLook;

        /// <summary>Diddy as he is drawn when this player hunts (HunterCharacter), or null.</summary>
        public CreatorSurvivor HunterCharacterShown { get; private set; }

        // Put on the first time this player is seen as the hunter, kept for the next time (it hides with the old body).
        private void ApplyHunterCharacter()
        {
            if (HunterCharacterShown || !IsSpawned || Role.Value != ProjectHollywood.Networking.PlayerRole.Hunter || !hunterVisualRoot || !hunterVisualRoot.activeInHierarchy) return;
            HunterCharacterShown = HunterCharacter.Dress(hunterVisualRoot);
        }

        private void InitializeCreatorLook()
        {
            CreatorLook.OnValueChanged += OnCreatorLookChanged;
            if (LogCreatorLook) Debug.Log($"[CreatorLook] {name} init: owner {IsOwner} bot {IsBot.Value} proxy {IsRecoveryProxy.Value} spawned {IsSpawned}, chosen {System.IO.File.Exists(SlopCharacters.PlayerCharacterPath)}, visual {(survivorVisualRoot ? survivorVisualRoot.name : "none")}");
            if (LocalPresentationOwner)
            {
                SlopCharacters.PlayerCharacterChanged += SendCreatorLook;
                SendCreatorLook();
            }
            ApplyCreatorLook();
        }

        private void ShutdownCreatorLook()
        {
            CreatorLook.OnValueChanged -= OnCreatorLookChanged;
            SlopCharacters.PlayerCharacterChanged -= SendCreatorLook;
            if (CreatorSurvivorShown) CreatorSurvivorShown.Remove();
            CreatorSurvivorShown = null; _creatorLookShown = "";
            if (HunterCharacterShown) HunterCharacterShown.Remove();
            HunterCharacterShown = null;
        }

        private void OnCreatorLookChanged(FixedString4096Bytes was, FixedString4096Bytes now) => ApplyCreatorLook();

        // Owner: share the character chosen in the creator (or that none is chosen).
        private void SendCreatorLook()
        {
            if (!IsSpawned || !LocalPresentationOwner) return;
            var recipe = SlopCharacters.PlayerCharacter();
            string packed = recipe != null ? SlopCharacters.Pack(recipe) : "";
            if (System.Text.Encoding.UTF8.GetByteCount(packed) > FixedString4096Bytes.UTF8MaxLengthInBytes)
            {
                Debug.LogWarning($"[CreatorLook] '{recipe?.displayName}' packs to {packed.Length} bytes, more than a player can share: playing the survivor look");
                packed = "";
            }
            var value = new FixedString4096Bytes(packed);
            if (!CreatorLook.Value.Equals(value)) CreatorLook.Value = value;
            ApplyCreatorLook();
        }

        // Every peer with a screen: draw the character this player shares.
        private void ApplyCreatorLook()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            string packed = CreatorLook.Value.ToString();
            if (packed == _creatorLookShown && (CreatorSurvivorShown || packed.Length == 0)) return;
            _creatorLookShown = packed;
            if (CreatorSurvivorShown) CreatorSurvivorShown.Remove();
            CreatorSurvivorShown = null;
            if (packed.Length == 0 || !survivorVisualRoot) return;
            // The owner wears the saved recipe itself (with any photo face); everyone else the shared one.
            var recipe = (LocalPresentationOwner ? SlopCharacters.PlayerCharacter() : null) ?? SlopCharacters.Unpack(packed);
            CreatorSurvivorShown = CreatorSurvivor.Wear(survivorVisualRoot, recipe);
            if (LogCreatorLook) Debug.Log($"[CreatorLook] {name}: wearing '{recipe?.displayName}' ({packed.Length} bytes shared): {(CreatorSurvivorShown ? "ok" : "failed")}");
        }
    }
}
