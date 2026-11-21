using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// Finding, registering, placing and removing the hangout's cars. The car is one networked prefab (Resources/Hangout/
    /// HangoutVehicle, built by HangoutVehicleBuilder) that carries every model; it is registered with Netcode on every peer
    /// before a session starts (a joining client must hold the same prefab list as the host) and spawned by the host.
    /// </summary>
    public static class HangoutVehicles
    {
        public const string ResourcePath = "Hangout/HangoutVehicle";
        private static GameObject _prefab;
        private static bool _looked;

        public static GameObject Prefab
        {
            get
            {
                if (!_looked || !_prefab) { _looked = true; _prefab = Resources.Load<GameObject>(ResourcePath); }
                return _prefab;
            }
        }

        public static bool Available => Prefab != null && Prefab.GetComponent<HangoutVehicle>() != null;
        public static int ModelCount => Available ? Prefab.GetComponent<HangoutVehicle>().models.Length : 0;

        /// <summary>
        /// Registers the car prefab with Netcode. Must happen before the network starts (ForceSamePrefabs), on the host and on
        /// every client; called whenever a session is about to begin, and harmless to repeat.
        /// </summary>
        public static bool EnsureRegistered(NetworkManager manager)
        {
            var prefab = Prefab;
            if (manager == null || prefab == null || prefab.GetComponent<NetworkObject>() == null) return false;
            try
            {
                if (manager.NetworkConfig.Prefabs.Contains(prefab)) return true;
                if (manager.IsListening) return false;
                manager.AddNetworkPrefab(prefab);
                return true;
            }
            catch (Exception ex) { Debug.LogWarning("[Hangout] Could not register the car prefab: " + ex.Message); return false; }
        }

        // ---------------------------------------------------------------- host: spawning
        public static HangoutVehicle SpawnServer(int model, Vector3 position, float yaw)
        {
            var manager = NetworkManager.Singleton;
            var prefab = Prefab;
            if (prefab == null || manager == null || !manager.IsServer) return null;
            var go = Object.Instantiate(prefab, position, Quaternion.Euler(0f, yaw, 0f));
            var vehicle = go.GetComponent<HangoutVehicle>();
            go.GetComponent<NetworkObject>().Spawn(true);
            vehicle.Model.Value = (byte)Mathf.Clamp(model, 0, Mathf.Max(0, vehicle.models.Length - 1));
            // Whoever parked it left the radio on something: getting in starts the music.
            vehicle.Station.Value = CarRadioRules.StartStation(UnityEngine.Random.value);
            vehicle.ApplyModel();   // the host draws it now (a change from model 0 would also, a change to 0 would not)
            return vehicle;
        }

        public static void DespawnAllServer()
        {
            var manager = NetworkManager.Singleton;
            if (manager == null || !manager.IsServer) return;
            var cars = new List<HangoutVehicle>(HangoutVehicle.All);
            foreach (var car in cars)
            {
                if (car == null) continue;
                if (car.IsSpawned) { car.EjectAllServer(); car.NetworkObject.Despawn(true); }
                else Object.Destroy(car.gameObject);
            }
        }

        /// <summary>Puts <paramref name="count"/> cars out on open ground around the anchors (the spawn points). Returns how many.</summary>
        public static int SpawnSetServer(IReadOnlyList<Vector3> anchors, int count) => SpawnSetServer(anchors, count, null);

        /// <summary>As above, the first cars being the given models (the cars that had drivers before an open-world trip).</summary>
        public static int SpawnSetServer(IReadOnlyList<Vector3> anchors, int count, IReadOnlyList<int> firstModels)
        {
            if (!Available) return 0;
            var prefab = Prefab.GetComponent<HangoutVehicle>();
            int models = prefab.models.Length;
            if (models == 0) return 0;
            // Different models each, in a shuffled order.
            var order = new List<int>(models);
            for (int i = 0; i < models; i++) order.Add(i);
            for (int i = order.Count - 1; i > 0; i--) { int j = UnityEngine.Random.Range(0, i + 1); (order[i], order[j]) = (order[j], order[i]); }
            int spawned = 0;
            var taken = new List<Vector3>();
            for (int n = 0; n < count; n++)
            {
                int model = firstModels != null && n < firstModels.Count ? Mathf.Clamp(firstModels[n], 0, models - 1) : order[n % models];
                // Paved ground first (a road, a drive, a sidewalk), a lawn only when nothing else fits.
                Vector3 position = default; float yaw = 0f;
                if (!TryFindSpot(anchors, prefab.models[model].size, taken, n, out position, out yaw, true) &&
                    !TryFindSpot(anchors, prefab.models[model].size, taken, n, out position, out yaw, false)) continue;
                if (SpawnServer(model, position, yaw) != null) { taken.Add(position); spawned++; }
            }
            return spawned;
        }

        // ---------------------------------------------------------------- finding open ground
        private static readonly float[] Rings = { 7f, 10f, 13.5f, 17f, 22f, 28f };
        public const float SpotSpacing = 7f;

        /// <summary>
        /// An outdoor patch of level ground big enough for the car, near an anchor (rotating through them), not close to
        /// another car and facing the way that gives it the most road ahead. False when nothing fits.
        /// </summary>
        public static bool TryFindSpot(IReadOnlyList<Vector3> anchors, Vector3 size, IReadOnlyList<Vector3> taken, int salt, out Vector3 position, out float yaw, bool paved = false)
        {
            position = default; yaw = 0f;
            if (anchors == null || anchors.Count == 0) return false;
            Vector3 anchor = anchors[Mathf.Abs(salt) % anchors.Count];
            foreach (float ring in Rings)
            {
                for (int k = 0; k < 12; k++)
                {
                    float angle = ((k + salt * 5) % 12) * 30f + ring;
                    Vector3 around = anchor + Quaternion.Euler(0f, angle, 0f) * Vector3.forward * ring;
                    if (!OpenGround(around, anchor.y, paved, out Vector3 ground)) continue;
                    if (TooClose(ground, taken)) continue;
                    float bestOpen = -1f; float bestYaw = 0f;
                    for (int h = 0; h < 8; h++)
                    {
                        float heading = h * 45f;
                        if (!FootprintClear(ground, size, heading)) continue;
                        float open = Physics.Raycast(ground + Vector3.up * .8f, Quaternion.Euler(0f, heading, 0f) * Vector3.forward, out var hit, 16f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ? hit.distance : 16f;
                        if (open > bestOpen) { bestOpen = open; bestYaw = heading; }
                    }
                    if (bestOpen < 0f) continue;
                    position = ground + Vector3.up * .15f; yaw = bestYaw;
                    return true;
                }
            }
            return false;
        }

        private static bool OpenGround(Vector3 around, float anchorHeight, bool paved, out Vector3 ground)
        {
            ground = default;
            if (!Physics.Raycast(around + Vector3.up * 4f, Vector3.down, out var hit, 9f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return false;
            if (hit.normal.y < .97f || Mathf.Abs(hit.point.y - anchorHeight) > 2.5f) return false;
            if (hit.collider.GetComponentInParent<Player.NetworkPlayerCharacter>() != null) return false;
            if (paved && FootSurfaceProbe.Resolve(hit.collider) != FootSurface.Concrete) return false;
            ground = hit.point;
            return true;
        }

        private static bool TooClose(Vector3 point, IReadOnlyList<Vector3> taken)
        {
            if (taken == null) return false;
            for (int i = 0; i < taken.Count; i++) if ((taken[i] - point).sqrMagnitude < SpotSpacing * SpotSpacing) return true;
            return false;
        }

        // Room for the whole car with a margin, and open sky above it (not a garage, a porch or under a tree).
        private static bool FootprintClear(Vector3 ground, Vector3 size, float heading)
        {
            var rotation = Quaternion.Euler(0f, heading, 0f);
            Vector3 half = new Vector3(size.x * .5f + .3f, size.y * .5f, size.z * .5f + .3f);
            if (Physics.CheckBox(ground + Vector3.up * (size.y * .5f + .35f), half, rotation, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return false;
            return !Physics.Raycast(ground + Vector3.up * (size.y + .4f), Vector3.up, 9f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        }
    }
}
