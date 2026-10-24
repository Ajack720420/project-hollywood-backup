using ProjectHollywood.Audio;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// Everything a peer shows when a melee blow lands, from the host's one impact announcement
    /// (NetworkPlayerCharacter.PlayImpactEffectClientRpc): the particle burst and blood spray, a hit-stop that holds both
    /// bodies for a beat, the victim's body knocked back along the blow, the gore layer under the hit sound, blood on
    /// Diddy's axe, and a cue for the ambient staff, who are in on it, to cheer. Presentation only: it never writes
    /// gameplay or network state, and the capsules never move.
    /// </summary>
    public static class MeleeImpactFeel
    {
        /// <summary>Diddy's axe connected at this point (true for a kill or a finisher). The ambient NPCs applaud it.</summary>
        public static event System.Action<Vector3, bool> Landed;

        public static void Present(ImpactEffectKind kind, NetworkPlayerCharacter attacker, NetworkPlayerCharacter target, Vector3 position, Vector3 direction)
        {
            CombatImpactEffects.Play(kind, position, direction);
            float stop = BloodRules.HitStopSeconds(kind);
            if (stop > 0f && Application.isPlaying)
            {
                if (attacker != null) ImpactPosePresenter.For(attacker)?.Hold(stop);
                if (target != null) ImpactPosePresenter.For(target)?.Hit(stop, direction, BloodRules.RecoilDistance(kind), BloodRules.RecoilLean(kind));
            }
            bool kill = kind == ImpactEffectKind.Elimination;
            if (BloodRules.Bleeds(kind))
            {
                if (BloodDecals.Enabled) AudioManager.Instance?.Play3D(SoundCue.GoreImpact, position, 16f, kill ? 1f : .8f);
                if (attacker != null) BloodPresenter.For(attacker)?.BloodyAxe(kill ? BloodRules.AxeBloodPerKill : BloodRules.AxeBloodPerHit);
            }
            if (attacker != null && attacker.Role.Value == PlayerRole.Hunter && (kill || kind == ImpactEffectKind.AxeHit))
                Landed?.Invoke(position, kill);
        }
    }
}
