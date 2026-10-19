#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.IO;
using System.Linq;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Player;
using Unity.Netcode;
using UnityEngine;

namespace ProjectHollywood.Networking
{
    // Separate opt-in driver so feedback QA does not alter the shared gameplay probe.
    public sealed class CombatFeedbackReviewProbe : MonoBehaviour
    {
        [Serializable] private class Command { public int sequence; public string action; }
        [Serializable] private class Snapshot
        {
            public int[] feedback;
            public int feedbackAmount, feedbackCommand;
            public string feedbackError;
            public float feedbackX, feedbackZ;
            public bool feedbackHud;
        }

        private string _directory, _peer, _error = "";
        private int _sequence;
        private float _nextWrite;
        private NetworkPlayerCharacter _player;
        private readonly int[] _counts = new int[5];
        private CombatFeedback _last;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            var args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, "-feedbackReview");
            if (index < 0 || index + 2 >= args.Length) return;
            var go = new GameObject("OptInCombatFeedbackReview");
            DontDestroyOnLoad(go);
            var probe = go.AddComponent<CombatFeedbackReviewProbe>();
            probe._directory = Path.GetFullPath(args[index + 1]);
            probe._peer = args[index + 2];
            Directory.CreateDirectory(probe._directory);
        }

        private void Observe(CombatFeedback feedback) { _counts[(int)feedback.Kind]++; _last = feedback; }

        private void Update()
        {
            if (_directory == null) return;
            var owner = NetworkPlayerCharacter.LocalPlayer;
            if (_player != owner)
            {
                if (_player != null) _player.CombatFeedbackReceived -= Observe;
                _player = owner;
                if (_player != null) _player.CombatFeedbackReceived += Observe;
            }
            string path = Path.Combine(_directory, _peer + "-feedback-command.json");
            if (File.Exists(path)) try
            {
                var command = JsonUtility.FromJson<Command>(File.ReadAllText(path));
                if (command.sequence > _sequence)
                {
                    _sequence = command.sequence; _error = "";
                    Execute(command.action);
                }
            }
            catch (Exception ex) { _error = ex.GetBaseException().Message; }
            if (Time.unscaledTime < _nextWrite) return;
            _nextWrite = Time.unscaledTime + .1f;
            var snapshot = new Snapshot
            {
                feedback = _counts, feedbackAmount = _last.Amount,
                feedbackX = _last.WorldPosition.x, feedbackZ = _last.WorldPosition.z,
                feedbackCommand = _sequence, feedbackError = _error,
                feedbackHud = _player != null && _player.GetComponentInChildren<UI.CombatFeedbackHud>() != null
            };
            File.WriteAllText(Path.Combine(_directory, _peer + "-feedback.json"), JsonUtility.ToJson(snapshot));
        }

        private void Execute(string action)
        {
            if (action == "foreign_feedback")
            {
                _player.PresentCombatFeedbackRpc(CombatFeedbackKind.Hit, Vector3.zero, 999);
                return;
            }
            if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsServer)
                throw new InvalidOperationException("Feedback fixture setup is host-only.");
            var people = FindObjectsByType<NetworkPlayerCharacter>();
            var hunter = people.First(p => p.Role.Value == PlayerRole.Hunter);
            var survivor = people.First(p => p.Role.Value == PlayerRole.Survivor && !p.IsBot.Value);
            hunter.ResetForMatchServer(PlayerRole.Hunter, new Vector3(0, .05f, -10), 0);
            survivor.ResetForMatchServer(PlayerRole.Survivor, new Vector3(0, .05f, -8.35f), 180);
            if (action == "setup_bat") survivor.BatDurability.Value = 2;
            if (action == "setup_execution") survivor.Health.Value = 10;
        }

        private void OnDestroy()
        {
            if (_player != null) _player.CombatFeedbackReceived -= Observe;
        }
    }
}
#endif
