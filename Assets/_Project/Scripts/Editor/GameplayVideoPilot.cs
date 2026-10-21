#if UNITY_EDITOR
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.AI;

namespace ProjectHollywood.Editor.Tests
{
    // Plays the local character for a recording, like a cautious player would: the input goes through the owner path a
    // controller uses (SetReviewPredictionInput) and attacks, dodges and emotes are the ordinary server requests. Rules,
    // timers and damage stay with the server; this only chooses what to press.
    //   Hunter: chase the nearest visible survivor, swing the axe in reach, taunt after each elimination.
    //   Survivor: run from the Hunter, sidestep dodges when it closes in, and explore the street while it is out of reach.
    public sealed class GameplayVideoPilot
    {
        public NetworkPlayerCharacter Me;
        public bool Hunter;
        public int Eliminations { get; private set; }

        float _attackAt, _dodgeAt, _tauntAt, _strafeUntil, _lastProgressTime;
        float _strafeSide = 1f;
        Vector3 _lastPosition;
        int _lastAlive = -1;
        bool _tauntPending;
        readonly NavMeshPath _path = new NavMeshPath();
        float _repathAt; Vector3 _steer; bool _hasSteer;

        // Stepped once per rendered frame, after it: the input it queues is the one the next physics step consumes.
        public void Step()
        {
            if (!Me || !Me.IsSpawned || !Me.IsOwner) return;
            var match = MatchStateNetwork.Instance;
            if (match == null || match.Phase.Value != MatchPhase.Playing) { Me.SetReviewPredictionInput(Vector2.zero, Me.transform.eulerAngles.y, false, false); return; }
            if (Hunter) ChaseSurvivors(); else RunFromHunter();
        }

        void ChaseSurvivors()
        {
            NetworkPlayerCharacter target = null; float nearest = float.MaxValue; int alive = 0;
            foreach (var p in NetworkPlayerCharacter.MechanicsActors)
            {
                if (p == null || !p.IsSpawned || p.Role.Value != PlayerRole.Survivor || !p.IsAlive.Value || p.IsRecoveryProxy.Value) continue;
                alive++;
                if (p.IsHidden.Value) continue;
                float d = Flat(p.transform.position - Me.transform.position).magnitude;
                if (d < nearest) { nearest = d; target = p; }
            }
            if (_lastAlive >= 0 && alive < _lastAlive) { Eliminations += _lastAlive - alive; _tauntPending = true; _tauntAt = Time.time + .6f; }
            _lastAlive = alive;
            if (_tauntPending && Time.time >= _tauntAt && Me.PerformEmoteServer(EmoteId.Taunt)) _tauntPending = false;
            else if (_tauntPending && Time.time >= _tauntAt) _tauntAt = Time.time + .3f;

            // Follow the bots' navigation path (round walls, through doorways) rather than beelining at the target.
            if (target && Time.time >= _repathAt)
            {
                _repathAt = Time.time + .4f;
                _hasSteer = BotNavigationWorld.Path(Me.transform.position, target.transform.position, _path, out _) && _path.corners.Length > 1;
                if (_hasSteer)
                {
                    var corners = _path.corners; int next = 1;
                    while (next < corners.Length - 1 && Flat(corners[next] - Me.transform.position).magnitude < .7f) next++;
                    _steer = corners[next];
                }
            }
            Vector3 aim = target ? (_hasSteer && nearest > 2.4f ? _steer : target.transform.position) : Me.transform.position + Me.transform.forward;
            float yaw = target ? Yaw(aim - Me.transform.position) : Me.transform.eulerAngles.y;
            Vector2 move = Vector2.zero; bool sprint = false;
            bool holdForTaunt = _tauntPending;   // emotes end on movement, so stand still for the taunt
            if (target && !holdForTaunt)
            {
                bool trying = nearest > 2.2f;
                if (Blocked(trying)) { _strafeUntil = Time.time + .8f; _strafeSide = -_strafeSide; Me.PerformInteractServer(); _repathAt = 0; }   // a closed door: open it
                if (Time.time < _strafeUntil) move = new Vector2(_strafeSide * .8f, .6f);
                else if (trying) { move = new Vector2(0, 1); sprint = nearest > 3f; }
                else move = new Vector2(_strafeSide * .5f, .2f);   // circle the victim inside swing range
            }
            else Blocked(false);
            Me.SetReviewPredictionInput(move, yaw, sprint, false);

            if (target && !holdForTaunt && nearest <= 2.4f && Time.time >= _attackAt)
            {
                Me.PerformPrimaryAttackServer();
                _attackAt = Time.time + .75f;
            }
        }

        void RunFromHunter()
        {
            NetworkPlayerCharacter hunter = null;
            foreach (var p in NetworkPlayerCharacter.MechanicsActors)
                if (p != null && p.IsSpawned && p.Role.Value == PlayerRole.Hunter && p.IsAlive.Value) { hunter = p; break; }
            if (hunter == null) { Blocked(false); Me.SetReviewPredictionInput(Vector2.zero, Me.transform.eulerAngles.y, false, false); return; }

            Vector3 away = Flat(Me.transform.position - hunter.transform.position);
            float d = away.magnitude;
            float yaw = Me.transform.eulerAngles.y;
            Vector2 move = Vector2.zero; bool sprint = false;

            if (d < 11f)
            {
                if (Blocked(true)) { _strafeUntil = Time.time + 1f; _strafeSide = -_strafeSide; }
                yaw = Yaw(away);
                if (Time.time < _strafeUntil) yaw += 70f * _strafeSide;   // swing round a wall or a shelf
                move = new Vector2(0, 1); sprint = true;
                if (d < 3.3f && Time.time >= _dodgeAt && Me.PerformDodgeServer(_strafeSide > 0 ? DodgeDirection.Right : DodgeDirection.Left))
                    _dodgeAt = Time.time + 1.6f;
            }
            else
            {
                // Out of reach: keep exploring the street, turning when blocked, so the Hunter has to come looking.
                if (Blocked(true)) { _strafeUntil = Time.time + 1.2f; _strafeSide = -_strafeSide; }
                yaw = Me.transform.eulerAngles.y + (Time.time < _strafeUntil ? 80f * _strafeSide : 0f);
                move = new Vector2(0, 1);
            }
            Me.SetReviewPredictionInput(move, yaw, sprint, false);
        }

        // True after the character has been asking to move for a while without getting anywhere (a wall, a shelf or a cart).
        bool Blocked(bool trying)
        {
            Vector3 now = Me.transform.position;
            if (!trying || Vector3.Distance(now, _lastPosition) > .35f) { _lastPosition = now; _lastProgressTime = Time.time; return false; }
            return Time.time - _lastProgressTime > .9f;
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0, v.z);
        static float Yaw(Vector3 v) => Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg;
    }
}
#endif
