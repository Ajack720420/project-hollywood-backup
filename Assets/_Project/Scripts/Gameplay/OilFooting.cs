using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    // Host-side link between baby oil on the floor and a guest's footing. A slick only slips someone who keeps moving
    // through it; a second direct splash knocks an already-oiled guest back. The guest decides the rest (immunity,
    // cooking oil, state) in NetworkPlayerCharacter.TryKnockdownServer.
    public static class OilFooting
    {
        public static void TickSlickServer(Vector3 centre, float radius, float dt)
        {
            if (!Playing) return;
            var actors = NetworkPlayerCharacter.MechanicsActors;
            for (int i = 0; i < actors.Count; i++)
            {
                var p = actors[i];
                if (p == null || !p.IsServer || p.Role.Value != PlayerRole.Survivor || !p.IsAlive.Value || p.IsHidden.Value) continue;
                Vector3 d = p.transform.position - centre; d.y = 0;
                if (d.magnitude <= radius && Mathf.Abs(p.transform.position.y - centre.y) < 1.2f) p.AccumulateSlickServer(dt);
            }
        }

        public static void SplashServer(Vector3 point, float radius)
        {
            if (!Playing) return;
            var actors = NetworkPlayerCharacter.MechanicsActors;
            for (int i = 0; i < actors.Count; i++)
            {
                var p = actors[i];
                if (p == null || !p.IsServer || p.Role.Value != PlayerRole.Survivor || !p.IsAlive.Value || p.IsHidden.Value) continue;
                if (Vector3.Distance(p.transform.position, point) > radius) continue;
                if (!GameplayPhysics.HasLineOfSight(point + Vector3.up * .15f, p.transform.position + Vector3.up * .9f, null, p.transform)) continue;
                p.NoteDirectSplashServer();
            }
        }

        private static bool Playing => MatchStateNetwork.Instance != null && MatchStateNetwork.Instance.IsServer && MatchStateNetwork.Instance.Phase.Value == MatchPhase.Playing;
    }
}
