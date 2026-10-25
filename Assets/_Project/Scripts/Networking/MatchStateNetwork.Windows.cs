using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Player;

namespace ProjectHollywood.Networking
{
    /// <summary>
    /// Back windows guests can dive through (HouseEscapeRules, EscapeWindowPlanner): opened once per map on the host and
    /// replicated, drawn open on every peer (EscapeWindowPresenter). A guest at one dives out (or climbs back in); Diddy
    /// can't fit, and there's no way through on his navmesh, so he has to go round the house. Host-authoritative.
    /// </summary>
    public partial class MatchStateNetwork
    {
        public NetworkList<EscapeWindowSlot> EscapeWindows;

        private static string _windowScene;
        private static List<EscapeWindowSlot> _windowPlan;

        /// <summary>Dives through a back window this match (tests and the benchmark).</summary>
        public int WindowDives { get; private set; }

        private void SpawnEscapeWindowsServer()
        {
            if (EscapeWindows == null) return;
            EscapeWindows.Clear();
            WindowDives = 0;
            string scene = gameObject.scene.name;
            if (_windowPlan == null || _windowScene != scene)
            {
                var started = Time.realtimeSinceStartup;
                _windowPlan = EscapeWindowPlanner.Plan();
                _windowScene = scene;
                SessionController.Instance?.WriteTelemetry($"ESCAPE_WINDOWS {EscapeWindowPlanner.LastReport} ms={(Time.realtimeSinceStartup - started) * 1000f:0}");
                Debug.Log($"[EscapeWindows] {EscapeWindowPlanner.LastReport}");
            }
            foreach (var slot in _windowPlan) EscapeWindows.Add(slot);
        }

        /// <summary>Can this guest dive through window <paramref name="index"/> now? fromInside says which way they'd go.</summary>
        public bool CanDiveWindow(NetworkPlayerCharacter player, int index, out bool fromInside)
        {
            fromInside = true;
            if (player == null || EscapeWindows == null || index < 0 || index >= EscapeWindows.Count || Phase.Value != MatchPhase.Playing) return false;
            if (player.Role.Value != PlayerRole.Survivor || !player.IsAlive.Value || player.IsHidden.Value || player.IsDealt || player.IsStunned.Value ||
                player.IsVaulting || player.HasEscaped.Value) return false;
            var slot = EscapeWindows[index];
            Vector3 p = player.transform.position;
            float toInside = Flat(p, slot.inside), toOutside = Flat(p, slot.outside);
            fromInside = toInside <= toOutside;
            Vector3 stand = fromInside ? slot.inside : slot.outside;
            // On the right floor, close to the window, and actually on that side of it.
            float side = Vector3.Dot(p - slot.face, slot.outward);
            return (fromInside ? toInside : toOutside) <= HouseEscapeRules.Reach && Mathf.Abs(p.y - stand.y) < 1f && (fromInside ? side < .2f : side > -.2f);
        }

        /// <summary>Server: dive through (out, or back in).</summary>
        public bool DiveWindowServer(NetworkPlayerCharacter player, int index)
        {
            if (!IsServer || player == null || !player.CanActServer || !CanDiveWindow(player, index, out bool fromInside)) return false;
            var slot = EscapeWindows[index];
            Vector3 destination = fromInside ? slot.outside : slot.inside;
            Transform window = EscapeWindowPresenter.WindowUnit(index);
            if (!player.PerformWindowDiveServer(destination, fromInside ? slot.inside : slot.outside, slot.face.y, window)) return false;
            WindowDives++;
            return true;
        }

        /// <summary>The nearest window this guest can dive through right now, or -1.</summary>
        public int DiveableWindowFor(NetworkPlayerCharacter player)
        {
            if (EscapeWindows == null) return -1;
            int best = -1; float bestDistance = float.MaxValue;
            for (int i = 0; i < EscapeWindows.Count; i++)
            {
                if (!CanDiveWindow(player, i, out bool fromInside)) continue;
                float d = Flat(player.transform.position, fromInside ? EscapeWindows[i].inside : EscapeWindows[i].outside);
                if (d < bestDistance) { bestDistance = d; best = i; }
            }
            return best;
        }

        private static float Flat(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;
    }
}
