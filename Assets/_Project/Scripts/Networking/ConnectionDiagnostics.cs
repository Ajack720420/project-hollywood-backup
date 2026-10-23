using System.Collections.Generic;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;

namespace ProjectHollywood.Networking
{
    public enum LinkGrade { Unknown, Good, Fair, Poor, Bad }
    public sealed class LinkTracker
    {
        public float Rtt { get; private set; }
        public float Jitter { get; private set; }
        public LinkGrade Grade { get; private set; }
        private LinkGrade _candidate;
        private int _streak;
        private bool _sampled;
        public static LinkGrade Classify(float rtt, float jitter)
        {
            var grade = rtt <= 80 ? LinkGrade.Good : rtt <= 150 ? LinkGrade.Fair : rtt <= 250 ? LinkGrade.Poor : LinkGrade.Bad;
            if (jitter >= 60 && grade < LinkGrade.Bad) grade++;
            return grade;
        }
        public void Push(float rtt)
        {
            if (float.IsNaN(rtt) || float.IsInfinity(rtt) || rtt < 0) return;
            if (_sampled) Jitter = Mathf.Lerp(Jitter, Mathf.Abs(rtt - Rtt), .25f);
            Rtt = rtt; _sampled = true;
            var next = Classify(Rtt, Jitter);
            if (next != _candidate) { _candidate = next; _streak = 0; }
            if (++_streak >= (Grade == LinkGrade.Unknown ? 1 : 3)) Grade = next;
        }
        public string Label => $"{Grade} · {Rtt:0} ms · jitter {Jitter:0} ms";
    }

    public sealed class ConnectionDiagnostics : MonoBehaviour
    {
        private readonly Dictionary<ulong, LinkTracker> _links = new Dictionary<ulong, LinkTracker>();
        private float _nextSample;
        public string Status { get; private set; } = "Offline";
        public bool PoorConnection { get; private set; }
        public int PeerCount => _links.Count;
        public LinkTracker LocalLink { get; private set; }

        // Guest: when the host's movement snapshot for our own character last arrived (it sends one many times a second).
        private double _heardFromHostAt;
        public void HeardFromHost() => _heardFromHostAt = Time.realtimeSinceStartupAsDouble;
        /// <summary>Guest: how long the host has been quiet (0 for a host, offline, or before the first word).</summary>
        public double HostSilentSeconds => _heardFromHostAt > 0 ? System.Math.Max(0, Time.realtimeSinceStartupAsDouble - _heardFromHostAt) : 0;

        // Back from the background: our own pause wasn't the host going quiet, so count from now.
        private void OnApplicationPause(bool paused)
        {
            if (!paused && _heardFromHostAt > 0) HeardFromHost();
        }

        private void Update()
        {
            var connection = NetworkManager.Singleton;
            if (connection == null || connection.IsServer || !connection.IsConnectedClient) _heardFromHostAt = 0;
            if (Time.unscaledTime < _nextSample) return;
            _nextSample = Time.unscaledTime + 1;
            var manager = NetworkManager.Singleton;
            if (manager == null || !manager.IsListening)
            { _links.Clear(); LocalLink = null; PoorConnection = false; Status = "Offline"; return; }
            var transport = manager.GetComponent<UnityTransport>();
            if (transport == null) { Status = "Connection data unavailable"; return; }
            if (!manager.IsServer && !manager.IsConnectedClient) { Status = "Connecting…"; return; }
            var live = new HashSet<ulong>();
            if (manager.IsServer) foreach (ulong id in manager.ConnectedClientsIds) { if (id != NetworkManager.ServerClientId) live.Add(id); }
            else live.Add(NetworkManager.ServerClientId);
            var removed = new List<ulong>();
            foreach (ulong id in _links.Keys) if (!live.Contains(id)) removed.Add(id);
            foreach (ulong id in removed) _links.Remove(id);
            PoorConnection = false; LinkTracker worst = null;
            foreach (ulong id in live)
            {
                if (!_links.TryGetValue(id, out var tracker)) _links[id] = tracker = new LinkTracker();
                tracker.Push(transport.GetCurrentRtt(id));
                if (worst == null || tracker.Grade > worst.Grade || (tracker.Grade == worst.Grade && tracker.Rtt > worst.Rtt)) worst = tracker;
                PoorConnection |= tracker.Grade >= LinkGrade.Poor;
            }
            LocalLink = manager.IsServer ? null : worst;
            Status = manager.IsServer ? (worst == null ? "Host · waiting for peers" : $"Host · {_links.Count} peers · worst {worst.Label}")
                : worst == null ? "Waiting for connection sample" : worst.Label;
        }
    }
}
