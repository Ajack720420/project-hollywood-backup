using System.Collections.Generic;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Player;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;

namespace ProjectHollywood.Networking
{
    /// <summary>
    /// Landmark play on the Detroit map (MapLandmarks): the two live tip-line phones are set up in different parts of the
    /// map and a phone that takes a leak is burned, so the line moves somewhere else; receipts are stashed mostly in the
    /// mansion, the stores and the pool; the freeze ray and the time gun wait at their own spots.
    /// </summary>
    public partial class MatchStateNetwork
    {
        public NetworkVariable<float> TipYawA = new NetworkVariable<float>(0f,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public NetworkVariable<float> TipYawB = new NetworkVariable<float>(0f,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        // Live phones start this far apart; a moved line opens at least this far from the other one.
        private const float PhonesApart = 50f, MovedPhoneApart = 40f, MovedPhoneFromCaller = 15f;
        private const int StreetWeight = 1, MarkerWeight = 2, StashWeight = 3;

        private struct PhoneSpot { public string label; public Vector3 position; public float yaw; public bool street; }
        private List<PhoneSpot> _phoneSpots;
        private List<int> _receiptWeights;

        public float TipYaw(int index) => index == 0 ? TipYawA.Value : TipYawB.Value;
        /// <summary>Where a caller stands: in front of the booth's open side.</summary>
        public Vector3 TipLineFront(int index) => TipLine(index) + Quaternion.Euler(0f, TipYaw(index), 0f) * Vector3.forward * 1.3f;
        public string TipLineLabel(int index) => (LandmarkMap ?? MapLandmarks.Current).PhoneLabel(TipLine(index));

        /// <summary>This scene's landmarks (MapLandmarks.For), or null on a map without them.</summary>
        private MapLandmarks.Map LandmarkMap => MapLandmarks.For(gameObject.scene.name);
        private bool OnLandmarkMap => LandmarkMap != null;

        // ---------- Phones ----------

        private List<PhoneSpot> PhoneSpotsServer()
        {
            if (_phoneSpots != null) return _phoneSpots;
            _phoneSpots = new List<PhoneSpot>();
            var map = LandmarkMap;
            // Detroit's two street payphones are always available (and the only ones on maps without landmarks).
            if (map == null || map.streetPayphones)
            {
                foreach (var (preferred, side) in new[] { (new Vector3(-13f, 0f, 0f), 1f), (new Vector3(13f, 0f, 0f), -1f) })
                {
                    Vector3 p = FindTipLineSpot(preferred, side);
                    _phoneSpots.Add(new PhoneSpot { label = "THE BLOCK", position = p, yaw = Quaternion.LookRotation(new Vector3(0f, 0f, -Mathf.Sign(p.z == 0f ? 1f : p.z))).eulerAngles.y, street = true });
                }
            }
            if (map == null) return _phoneSpots;
            NavMesh.SamplePosition(StreetCentre, out var street, 6f, NavMesh.AllAreas);
            var path = new NavMeshPath();
            foreach (var spot in map.phones)
            {
                if (map.OnTheStreet(spot.position)) continue;
                if (!BoothSpot(spot.position, out var p) || !BotNavigationWorld.Path(street.position, p, path, out _)) continue;
                _phoneSpots.Add(new PhoneSpot { label = spot.label, position = p, yaw = OpenFacing(p), street = false });
            }
            SessionController.Instance?.WriteTelemetry($"PHONE_SPOTS {_phoneSpots.Count}");
            return _phoneSpots;
        }

        // A clear, open floor point near the landmark with room for the booth (rings out to 3 m).
        private static bool BoothSpot(Vector3 near, out Vector3 spot)
        {
            spot = near;
            for (float ring = 0f; ring <= 3.01f; ring += 1f)
                for (int i = 0; i < (ring == 0f ? 1 : 8); i++)
                {
                    float a = i * 45f * Mathf.Deg2Rad;
                    Vector3 candidate = near + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * ring;
                    if (!NavMesh.SamplePosition(candidate, out var hit, 1f, NavMesh.AllAreas) || Mathf.Abs(hit.position.y - near.y) > .6f) continue;
                    if (Physics.CheckBox(hit.position + Vector3.up * 1.25f, new Vector3(.6f, .95f, .6f), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore)) continue;
                    int open = 0;
                    for (int k = 0; k < 8; k++)
                    {
                        float b = k * 45f * Mathf.Deg2Rad;
                        if (!NavMesh.Raycast(hit.position, hit.position + new Vector3(Mathf.Cos(b), 0f, Mathf.Sin(b)) * 3f, out _, NavMesh.AllAreas)) open++;
                    }
                    if (open < 4) continue;   // never in a doorway or a narrow aisle: the booth would block it
                    spot = hit.position; return true;
                }
            return false;
        }

        // The booth's open side faces the most open direction, with its back to a wall when there is one.
        private static float OpenFacing(Vector3 p)
        {
            float bestScore = float.NegativeInfinity, bestYaw = 0f;
            var clear = new float[8];
            for (int k = 0; k < 8; k++)
            {
                Vector3 dir = Quaternion.Euler(0f, k * 45f, 0f) * Vector3.forward;
                clear[k] = Physics.Raycast(p + Vector3.up * 1.2f, dir, out var hit, 6f, ~0, QueryTriggerInteraction.Ignore) ? hit.distance : 6f;
            }
            for (int k = 0; k < 8; k++)
            {
                float score = clear[k] + (clear[(k + 4) % 8] < 1.5f ? 2f : 0f);
                if (score > bestScore) { bestScore = score; bestYaw = k * 45f; }
            }
            return bestYaw;
        }

        private void ChooseTipLinesServer(System.Random rng)
        {
            var spots = PhoneSpotsServer();
            int a = 0, b = 1;
            if (spots.Count > 2)
            {
                // Two different parts of the map, at most one of them on the street.
                for (int attempt = 0; attempt < 60; attempt++)
                {
                    int i = rng.Next(spots.Count), j = rng.Next(spots.Count);
                    if (i == j || (spots[i].street && spots[j].street) || HorizontalDistance(spots[i].position, spots[j].position) < PhonesApart) continue;
                    a = i; b = j; break;
                }
            }
            SetTipLineServer(0, spots[a]); SetTipLineServer(1, spots[b]);
        }

        private void SetTipLineServer(int tip, PhoneSpot spot)
        {
            if (tip == 0) { TipLineA.Value = spot.position; TipYawA.Value = spot.yaw; }
            else { TipLineB.Value = spot.position; TipYawB.Value = spot.yaw; }
        }

        // A phone that took a leak is burned: the line moves to another landmark, away from the other live phone, so the
        // play moves around the map.
        private void MoveTipLineServer(int tip, Vector3 caller)
        {
            var spots = PhoneSpotsServer();
            if (spots.Count <= 2) return;
            Vector3 burned = TipLine(tip), other = TipLine(1 - tip);
            var rng = new System.Random(System.Environment.TickCount);
            int best = -1; float bestScore = float.NegativeInfinity;
            for (int i = 0; i < spots.Count; i++)
            {
                var s = spots[i];
                if (HorizontalDistance(s.position, burned) < 5f || HorizontalDistance(s.position, other) < MovedPhoneApart) continue;
                if (s.street && (LandmarkMap ?? MapLandmarks.Detroit).OnTheStreet(other)) continue;
                // Anywhere else on the map, just not right where the caller is standing.
                float score = (float)rng.NextDouble() * 20f;
                if (HorizontalDistance(s.position, caller) < MovedPhoneFromCaller) score -= 30f;
                if (score > bestScore) { bestScore = score; best = i; }
            }
            if (best < 0) return;
            foreach (var c in FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None))
                if (_uploads.TryGetValue(c, out var upload) && upload.tip == tip) CancelUploadServer(c);
            SetTipLineServer(tip, spots[best]);
            Announce(AnnouncementKind.PhoneMoved, $"STARLINK MOVED TO {spots[best].label}. CHECK YOUR MAP.");
            SessionController.Instance?.WriteTelemetry($"TIP_LINE_MOVED tip={tip} to={spots[best].label} {spots[best].position}");
        }

        // ---------- Receipt stashes ----------

        // The map's own house markers count once, the expansion buildings' markers twice and the landmark stashes three
        // times, so most receipts turn up in the mansion, the stores and the pool rather than on the street.
        private void AddLandmarkStashesServer()
        {
            _receiptWeights = new List<int>();
            var map = LandmarkMap ?? MapLandmarks.Detroit;
            foreach (var p in _receiptSpots) _receiptWeights.Add(map.InHouseBlock(p) ? StreetWeight : MarkerWeight);
            // Map discovery can run before the bots' navigation exists (random starts ask first); the stashes are checked
            // against it, so build it now or every one of them would be dropped.
            if (!OnLandmarkMap || !BotNavigationWorld.EnsureReady()) return;
            foreach (var stash in map.stashes)
            {
                if (!NavMesh.SamplePosition(stash.position, out var hit, 1.5f, NavMesh.AllAreas) || Mathf.Abs(hit.position.y - stash.position.y) > .8f) continue;
                _receiptSpots.Add(hit.position); _receiptWeights.Add(StashWeight);
            }
        }

        private int PickWeighted(List<int> eligible, System.Random rng)
        {
            if (_receiptWeights == null || _receiptWeights.Count != _receiptSpots.Count) return eligible[rng.Next(eligible.Count)];
            int total = 0;
            foreach (int i in eligible) total += _receiptWeights[i];
            int roll = rng.Next(total);
            foreach (int i in eligible) { roll -= _receiptWeights[i]; if (roll < 0) return i; }
            return eligible[eligible.Count - 1];
        }

        // ---------- Arsenal caches ----------

        private Vector3 ArsenalSpotServer(System.Random rng, Vector3 avoid)
        {
            var spots = new List<Vector3>();
            if (OnLandmarkMap)
                foreach (var a in LandmarkMap.arsenal)
                    if (NavMesh.SamplePosition(a.position, out var hit, 1.5f, NavMesh.AllAreas) && Mathf.Abs(hit.position.y - a.position.y) < .8f &&
                        HorizontalDistance(hit.position, avoid) > 10f)
                        spots.Add(hit.position);
            if (spots.Count == 0) return RandomSpotPosition(GadgetSpotsServer(), new HashSet<int>(), rng);
            return spots[rng.Next(spots.Count)];
        }
    }
}
