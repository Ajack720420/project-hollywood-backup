using System.Collections.Generic;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using Unity.Netcode;
using UnityEngine;

namespace ProjectHollywood.Interaction
{
    /// <summary>
    /// Scene-side rules for the Wal-Debt props and shelves. The state itself is replicated on MatchStateNetwork; this
    /// component reads it on every peer to place the cart and cartons after animation, and on the host it respawns
    /// spent cartons, frees props whose holder vanished, and resets everything for each new match.
    /// </summary>
    [DefaultExecutionOrder(170)]
    public sealed class MechanicsWorldDirector : MonoBehaviour
    {
        public static MechanicsWorldDirector Instance { get; private set; }
        public ShoppingCartProp[] carts = new ShoppingCartProp[0];
        public SupplyCartonProp[] cartons = new SupplyCartonProp[0];
        public ShelfSearchSpot[] shelves = new ShelfSearchSpot[0];

        private readonly double[] _respawnAt = new double[MatchStateNetwork.MechanicsPropCount];
        private MatchPhase _phase = (MatchPhase)255;

        public static double Now => NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening ? MatchClock.Now(NetworkManager.Singleton) : Time.timeAsDouble;
        private static MatchStateNetwork Match => MatchStateNetwork.Instance != null && MatchStateNetwork.Instance.IsSpawned ? MatchStateNetwork.Instance : null;

        private void OnEnable() => Instance = this;
        private void OnDisable() { if (Instance == this) Instance = null; }

        // ---------------------------------------------------------------- replicated reads (any peer)
        public PropState Prop(int index)
        {
            var v = Match?.MechanicsProp(index);
            return v != null ? v.Value : default;
        }

        public bool PropAvailable(int index)
        {
            var s = Prop(index);
            return s.holder == 0 && (s.flags & PropState.Consumed) == 0;
        }

        public double ShelfReadyAt(int index) => Match != null ? Match.MechanicsShelves.Value.Get(index) : 0;
        public bool ShelfReady(int index) => ShelfReadyAt(index) <= Now;
        public float ShelfRestockIn(int index) => Mathf.Max(0f, (float)(ShelfReadyAt(index) - Now));

        public static NetworkPlayerCharacter Holder(ulong id)
        {
            if (id == 0 || NetworkManager.Singleton == null || NetworkManager.Singleton.SpawnManager == null) return null;
            return NetworkManager.Singleton.SpawnManager.SpawnedObjects.TryGetValue(id, out var obj) && obj ? obj.GetComponent<NetworkPlayerCharacter>() : null;
        }

        // ---------------------------------------------------------------- host writes
        private void Write(int index, PropState state)
        {
            var v = Match?.MechanicsProp(index);
            if (v != null && Match.IsServer) v.Value = state;
        }

        public void SetHeldServer(int index, ulong holder) { var s = Prop(index); s.holder = holder; Write(index, s); }

        public void PlaceServer(int index, Vector3 position, float yaw)
        {
            var s = Prop(index);
            s.holder = 0; s.position = position; s.yaw = yaw; s.flags = PropState.Placed;
            Write(index, s);
        }

        public void ConsumeServer(int index, float respawnSeconds)
        {
            Write(index, new PropState { flags = PropState.Consumed });
            if (index >= 0 && index < _respawnAt.Length) _respawnAt[index] = Now + respawnSeconds;
        }

        public void MarkShelfSearchedServer(int index, float restockSeconds)
        {
            if (Match == null || !Match.IsServer) return;
            Match.MechanicsShelves.Value = Match.MechanicsShelves.Value.With(index, Now + restockSeconds);
        }

        public void RestockShelfServer(int index)
        {
            if (Match == null || !Match.IsServer) return;
            Match.MechanicsShelves.Value = Match.MechanicsShelves.Value.With(index, 0);
        }

        public void ResetServer()
        {
            var m = Match; if (m == null || !m.IsServer) return;
            for (int i = 0; i < MatchStateNetwork.MechanicsPropCount; i++) { m.MechanicsProp(i).Value = default; _respawnAt[i] = 0; }
            m.MechanicsShelves.Value = default;
        }

        private void Update()
        {
            var m = Match;
            if (m == null || !m.IsServer) return;
            var phase = m.Phase.Value;
            if (phase != _phase)
            {
                // A fresh lobby or countdown is a fresh store: cart and cartons home, every shelf stocked.
                if (phase == MatchPhase.WaitingForPlayers || phase == MatchPhase.Countdown || _phase == (MatchPhase)255) ResetServer();
                _phase = phase;
            }
            double now = Now;
            for (int i = 0; i < MatchStateNetwork.MechanicsPropCount; i++)
            {
                var s = Prop(i);
                if ((s.flags & PropState.Consumed) != 0 && now >= _respawnAt[i]) { Write(i, default); continue; }
                if (s.holder == 0) continue;
                // Safety net behind the despawn cleanup: a holder that no longer holds this prop frees it where it is.
                var holder = Holder(s.holder);
                if (holder == null || !holder.IsSpawned || !holder.HoldsProp(i)) PlaceServer(i, PresentedPosition(i), PresentedYaw(i));
            }
        }

        private Vector3 PresentedPosition(int index)
        {
            foreach (var c in carts) if (c && c.propIndex == index) return c.transform.position;
            foreach (var c in cartons) if (c && c.propIndex == index) return GroundBelow(c.transform.position);
            return Vector3.zero;
        }
        private float PresentedYaw(int index)
        {
            foreach (var c in carts) if (c && c.propIndex == index) return c.transform.eulerAngles.y;
            foreach (var c in cartons) if (c && c.propIndex == index) return c.transform.eulerAngles.y;
            return 0;
        }

        public static Vector3 GroundBelow(Vector3 p)
        {
            return Physics.Raycast(p + Vector3.up * .5f, Vector3.down, out var hit, 4f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) &&
                hit.collider.GetComponentInParent<NetworkPlayerCharacter>() == null ? hit.point : p;
        }

        private void LateUpdate()
        {
            foreach (var cart in carts)
            {
                if (!cart) continue;
                var s = Prop(cart.propIndex);
                cart.Present(s, Holder(s.holder));
            }
            foreach (var carton in cartons)
            {
                if (!carton) continue;
                var s = Prop(carton.propIndex);
                carton.Present(s, Holder(s.holder));
            }
        }
    }
}
