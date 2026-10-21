using ProjectHollywood.Gameplay;
using ProjectHollywood.UI;
using UnityEngine;

namespace ProjectHollywood.Player
{
    public partial class NetworkPlayerCharacter
    {
        // Small cosmetic spring impulse, with no changes to input pitch, aim, damage or movement.
        public void WeaponFireFeel(bool oil,bool hit)
        {
            if(!IsOwner||IsBot.Value||IsRecoveryProxy.Value||PlayerMenuUI.IsOpen||!CameraMotionEnabled)return;
            _kickPitch.Kick(oil?-11f:-7f);_kickRoll.Kick(oil?2.2f:1.1f);_fovPunch.Kick(hit?-8f:-4f);
        }
    }
}
