#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Interaction;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;

namespace ProjectHollywood.Editor.Tests
{
    /// <summary>
    /// Watches a bot match (SurvivorAiBenchmark) for the things someone watching would laugh at, rather than for who won:
    /// a bot standing or pacing when it means to go somewhere, AI Diddy walking past a guest he can see or standing under
    /// one he can't reach, a guest strolling into him, freezing in front of him, sitting on photos it never sends, or
    /// wandering about while evidence lies there. Each finding is a "DUMB ..." line in the bench log the moment it is
    /// certain, and Summary() counts them and the seconds they went on. Nothing here changes the match.
    /// </summary>
    sealed class BotBehaviourAudit
    {
        // How long something has to go on before it counts.
        const float StoodSeconds = 8f, StoodRadius = 1f, IgnoredSeconds = 2.5f, IgnoredRange = 12f, StareSeconds = 4f, StareRange = 3.5f;
        const float KitedSeconds = 45f, PaceWindow = 12f, PaceTravel = 20f, PaceReach = 6f;
        const float IdlePhotosSeconds = 30f, IdleEvidenceSeconds = 30f, FrozeSeconds = 3f, NearDiddy = 7f;
        const float SampleEvery = .5f, ApproachWindow = 3f, ApproachGain = 5f, FollowUpSeconds = 8f;
        // Bumping: this many back-outs within BumpWindow seconds inside a BumpRadius patch.
        const int BumpCount = 4; const float BumpWindow = 8f, BumpRadius = 3f;

        // One look at a bot: where it was and Diddy was, whether something else was moving it (an oil pull, a fall), and
        // what it thought at the time (a guest's threat and plan, and how far off its idea of where he is was).
        struct Sample
        {
            public float at; public Vector3 position, hunter; public bool forced;
            public SurvivorThreat threat; public SurvivorPlan plan; public float knownOff;
        }

        sealed class Held
        {
            public float seconds; public bool flagged;
            /// <summary>True once, when the condition has held for <paramref name="need"/> seconds.</summary>
            public bool Tick(bool on, float dt, float need)
            {
                if (!on) { seconds = 0f; flagged = false; return false; }
                seconds += dt;
                if (flagged || seconds < need) return false;
                flagged = true; return true;
            }
        }

        sealed class Body
        {
            public NetworkPlayerCharacter who; public SurvivorTactics tactics; public BotPathFollower route;
            public readonly Queue<Sample> trail = new Queue<Sample>();
            // Recent path-follower back-outs (BotPathFollower.Recover): when, where, and when the last bump finding was.
            public readonly Queue<(float at, Vector3 where)> backOuts = new Queue<(float, Vector3)>();
            public float bumpedAt = -100f;
            public Vector3 anchor; public float anchoredFor; public bool stoodFlagged;
            public readonly Held ignored = new Held(), stare = new Held(), froze = new Held(), idleEvidence = new Held(), pacing = new Held();
            public float bestToPhone = float.PositiveInfinity, phoneStallFor; public bool idlePhotosFlagged;
            public float approachedAt = -100f, hitAt = -100f, hadPhotoOrUpload;
            public bool wasHidden, wasBusy, sawHimBeforeHiding; public int health, recoveries;
        }

        readonly MatchStateNetwork _match;
        readonly NetworkPlayerCharacter _hunter;
        readonly HunterBotController _brain;
        readonly List<Body> _guests = new List<Body>();
        readonly Body _diddy;
        readonly System.Func<string> _clock;
        readonly List<string> _log;
        readonly Dictionary<string, (int count, float seconds)> _findings = new Dictionary<string, (int, float)>();
        readonly Dictionary<string, int> _blockers = new Dictionary<string, int>();
        readonly Dictionary<string, int> _diddyBackOutStates = new Dictionary<string, int>();
        readonly Dictionary<string, int> _bumpCells = new Dictionary<string, int>();
        float _sampleAt, _kitedFor, _lastSwingAt = -100f, _frameSeconds;
        int _frames, _firstHits, _followedUp, _whiffs, _loomed;
        bool _wasSwinging, _kitedFlagged, _looming;
        NetworkPlayerCharacter _kitedBy;

        static readonly MethodInfo SeesMethod = typeof(HunterBotController).GetMethod("Sees", BindingFlags.NonPublic | BindingFlags.Instance);
        static T Read<T>(object from, string field)
        {
            var info = from?.GetType().GetField(field, BindingFlags.NonPublic | BindingFlags.Instance);
            return info != null && info.GetValue(from) is T value ? value : default;
        }

        // Guests that are not bots (BENCH_HUMAN=idle's parked player): a swing at them is a swing at someone, but the bot
        // checks (stood, paced, ...) are not theirs to pass.
        private readonly List<NetworkPlayerCharacter> _others = new List<NetworkPlayerCharacter>();

        public BotBehaviourAudit(MatchStateNetwork match, NetworkPlayerCharacter hunter, IEnumerable<NetworkPlayerCharacter> guests, System.Func<string> clock, List<string> log,
            IEnumerable<NetworkPlayerCharacter> others = null)
        {
            _match = match; _hunter = hunter; _clock = clock; _log = log;
            if (others != null) _others.AddRange(others);
            _brain = hunter.IsBot.Value ? hunter.GetComponent<HunterBotController>() : null;
            _diddy = new Body { who = hunter, route = hunter.GetComponent<BotPathFollower>(), anchor = hunter.transform.position };
            foreach (var g in guests)
                _guests.Add(new Body { who = g, tactics = g.GetComponent<SurvivorTactics>(), route = g.GetComponent<BotPathFollower>(), anchor = g.transform.position, health = g.Health.Value });
        }

        void Found(string kind, string line, float seconds = 0f)
        {
            _findings[kind] = _findings.TryGetValue(kind, out var f) ? (f.count + 1, f.seconds + seconds) : (1, seconds);
            _log.Add($"{_clock()} DUMB {line}");
        }

        void Went(string kind, float seconds)
        {
            if (_findings.TryGetValue(kind, out var f)) _findings[kind] = (f.count, f.seconds + seconds);
        }

        static float Flat(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;
        bool InSight(Vector3 from, NetworkPlayerCharacter of, NetworkPlayerCharacter to) =>
            GameplayPhysics.HasLineOfSight(from + Vector3.up * 1.35f, to.transform.position + Vector3.up, of.transform, to.transform);
        static readonly MethodInfo OutOfReachMethod = typeof(HunterBotController).GetMethod("OutOfReach", BindingFlags.NonPublic | BindingFlags.Instance);
        bool LeftUpThere(NetworkPlayerCharacter guest) => _brain != null && OutOfReachMethod != null && (bool)OutOfReachMethod.Invoke(_brain, new object[] { guest });
        bool DiddySees(NetworkPlayerCharacter guest) => _brain != null && SeesMethod != null && (bool)SeesMethod.Invoke(_brain, new object[] { guest });
        bool DiddyDangerous => _hunter.IsAlive.Value && _hunter.CanActServer && !_hunter.IsCarryingGuest && _hunter.FrozenRemaining.Value <= 0f;
        static string Name(NetworkPlayerCharacter c) => c.PlayerNameNet.Value.ToString();
        // Moved by something other than its own legs.
        static bool Forced(NetworkPlayerCharacter c) => c.IsOilSliding.Value || c.IsKnockedDown || c.IsDealt || c.IsLaunchProtected;

        /// <summary>Call every frame (for the frame-time figure).</summary>
        public void Frame(float dt) { _frames++; _frameSeconds += dt; }

        /// <summary>Call every tenth of a second or so of game time while the match is on.</summary>
        public void Step(float dt)
        {
            bool sample = Time.time >= _sampleAt;
            if (sample) _sampleAt = Time.time + SampleEvery;
            if (_brain != null) StepDiddy(dt, sample);
            foreach (var g in _guests) StepGuest(g, dt, sample);
        }

        // ---------------------------------------------------------------- AI Diddy
        void StepDiddy(float dt, bool sample)
        {
            var state = _brain.State;
            Vector3 here = _hunter.transform.position;
            bool able = _hunter.CanActServer && !_hunter.ActionBusy && _hunter.FrozenRemaining.Value <= 0f;
            bool raid = _match.ReceiptMode.Value && _match.DiddysBreach >= 0;
            // Standing by design: watching a payphone, holding the raided gate, aiming the switch, carrying to a table.
            bool posted = Read<float>(_brain, "_watchUntil") >= Time.time || raid || _hunter.SwitchActive.Value;

            // Stood: meant to be doing something and went nowhere.
            if (Flat(here, _diddy.anchor) > StoodRadius) { _diddy.anchor = here; _diddy.anchoredFor = 0f; _diddy.stoodFlagged = false; }
            else if (able && !posted)
            {
                _diddy.anchoredFor += dt;
                if (_diddy.stoodFlagged) Went("diddyStood", dt);
                else if (_diddy.anchoredFor >= StoodSeconds) { _diddy.stoodFlagged = true; Found("diddyStood", $"DIDDY STOOD {StoodSeconds:F0}s+ at {here:F0} state {state}", StoodSeconds); }
            }

            // Ignored: a guest he can see, close by, and he is doing something else.
            NetworkPlayerCharacter seen = null; float nearest = IgnoredRange;
            foreach (var g in _guests)
            {
                // One he has just left up on a perch he can't get at (HunterBotController.OutOfReach) is left on purpose.
                if (!g.who.IsFreeGuest || g.who.IsHidden.Value || LeftUpThere(g.who)) continue;
                float d = Flat(g.who.transform.position, here);
                if (d < nearest && DiddySees(g.who)) { nearest = d; seen = g.who; }
            }
            bool busyWithThem = state == HunterBrainState.Chase || state == HunterBrainState.Attack || state == HunterBrainState.Carry;
            if (_diddy.ignored.Tick(seen != null && able && !raid && !busyWithThem, dt, IgnoredSeconds))
                Found("diddyIgnored", $"DIDDY IGNORED {Name(seen)} {nearest:F1} m away in plain view, state {state}", IgnoredSeconds);
            else if (_diddy.ignored.flagged) Went("diddyIgnored", dt);

            // Stare: on top of his target and not swinging (a guest up on something, or behind something).
            var target = Read<NetworkPlayerCharacter>(_brain, "_target");
            bool swinging = _hunter.ActionBusy && _hunter.ActionState.Value.kind == CharacterAction.Axe;
            if (swinging && !_wasSwinging)
            {
                _lastSwingAt = Time.time;
                float reach = float.PositiveInfinity;
                foreach (var g in _guests)
                    if (g.who.IsAlive.Value && !g.who.IsHidden.Value) reach = Mathf.Min(reach, Flat(g.who.transform.position, here));
                foreach (var o in _others)
                    if (o != null && o.IsAlive.Value && !o.IsHidden.Value) reach = Mathf.Min(reach, Flat(o.transform.position, here));
                if (reach > 3.6f) { _whiffs++; Found("diddyWhiff", $"DIDDY SWUNG AT NOTHING (nearest guest {reach:F1} m)"); }
            }
            _wasSwinging = swinging;
            bool onTarget = target != null && target.IsFreeGuest && !target.IsHidden.Value && busyWithThem && Flat(target.transform.position, here) < StareRange;
            bool shielded = onTarget && (target.IsKnockedDown || target.IsLaunchProtected || target.JustRose);
            if (_diddy.stare.Tick(onTarget && !shielded && able && Time.time - _lastSwingAt > StareSeconds, dt, StareSeconds))
                Found("diddyStared", $"DIDDY STOOD OVER {Name(target)} WITHOUT SWINGING {StareSeconds:F0}s+ ({Flat(target.transform.position, here):F1} m, {target.transform.position.y - here.y:+0.0;-0.0} m up) state {state}", StareSeconds);
            else if (_diddy.stare.flagged) Went("diddyStared", dt);
            // Looming: standing over a guest who is on the floor from his last hit, waiting for them to get up.
            if (shielded && !_looming) _loomed++;
            _looming = shielded;

            // Kited: the same guest in sight the whole time and nothing to show for it.
            if (target != null && target == _kitedBy && busyWithThem) _kitedFor += dt;
            else if (target != _kitedBy || !busyWithThem && _brain.State != HunterBrainState.Recover && _brain.State != HunterBrainState.ApproachDoor)
            { _kitedBy = target; _kitedFor = 0f; _kitedFlagged = false; }
            if (_kitedFor >= KitedSeconds && !_kitedFlagged)
            { _kitedFlagged = true; Found("diddyKited", $"DIDDY CHASED {Name(target)} {KitedSeconds:F0}s+ WITHOUT A HIT", KitedSeconds); }
            else if (_kitedFlagged) Went("diddyKited", dt);

            if (sample) Pace(_diddy, "diddyPaced", "DIDDY", state.ToString(), state != HunterBrainState.Search && state != HunterBrainState.Guard && state != HunterBrainState.Chase && state != HunterBrainState.Attack && !posted);
            Blocked(_diddy, "DIDDY");
        }

        // Back and forth: a lot of walking that never gets more than a few metres from where it began.
        void Pace(Body body, string kind, string who, string doing, bool counts)
        {
            Vector3 here = body.who.transform.position;
            var tactics = body.tactics;
            body.trail.Enqueue(new Sample
            {
                at = Time.time, position = here, hunter = _hunter.transform.position, forced = Forced(body.who),
                threat = tactics != null ? tactics.Threat : SurvivorThreat.Calm, plan = tactics != null ? tactics.Plan : SurvivorPlan.Wander,
                knownOff = tactics != null ? Flat(tactics.KnownHunterPosition, _hunter.transform.position) : 0f,
            });
            while (body.trail.Count > 0 && Time.time - body.trail.Peek().at > PaceWindow + SampleEvery) body.trail.Dequeue();
            bool pacing = false;
            if (counts && body.trail.Count >= (int)(PaceWindow / SampleEvery))
            {
                Vector3 first = body.trail.Peek().position, previous = first; float travelled = 0f, reach = 0f;
                foreach (var sampled in body.trail) { travelled += Flat(sampled.position, previous); reach = Mathf.Max(reach, Flat(sampled.position, first)); previous = sampled.position; }
                pacing = travelled >= PaceTravel && reach <= PaceReach;
            }
            if (body.pacing.Tick(pacing, SampleEvery, SampleEvery * 2f))
                Found(kind, $"{who} PACED {PaceWindow:F0}s in a {PaceReach:F0} m patch at {here:F0} doing {doing}", PaceWindow);
            else if (body.pacing.flagged) Went(kind, SampleEvery);
        }

        // What the path follower keeps backing out of (BotPathFollower.Recover).
        void Blocked(Body body, string who)
        {
            if (body.route == null || body.route.Recoveries == body.recoveries) return;
            body.recoveries = body.route.Recoveries;
            string blocker = Read<string>(body.route, "_lastBlocker") ?? "?";
            Vector3 here = body.who.transform.position;
            if (body == _diddy && _brain != null)
            {
                string state = _brain.State.ToString();
                _diddyBackOutStates[state] = _diddyBackOutStates.TryGetValue(state, out int s) ? s + 1 : 1;
            }
            // The same spot over and over: a bot walking into a doorframe or a parked car and backing off, again and again.
            body.backOuts.Enqueue((Time.time, here));
            while (body.backOuts.Count > 0 && Time.time - body.backOuts.Peek().at > BumpWindow) body.backOuts.Dequeue();
            int near = 0;
            foreach (var (_, where) in body.backOuts) if (Flat(where, here) < BumpRadius) near++;
            if (near >= BumpCount && Time.time - body.bumpedAt > BumpWindow)
            {
                body.bumpedAt = Time.time;
                string cell = $"{(body == _diddy ? "DIDDY" : "GUEST")}@{Mathf.Round(here.x / 4f) * 4f:F0},{Mathf.Round(here.y):F0},{Mathf.Round(here.z / 4f) * 4f:F0}";
                _bumpCells[cell] = _bumpCells.TryGetValue(cell, out int c) ? c + 1 : 1;
                string doing = body == _diddy ? (_brain != null ? _brain.State.ToString() : "?") : body.tactics != null ? $"{body.tactics.Threat}/{body.tactics.Plan}" : "?";
                Found(body == _diddy ? "diddyBumped" : "guestBumped",
                    $"{(body == _diddy ? "DIDDY" : Name(body.who))} BUMPED {near}x in {BumpWindow:F0}s at {here:F1} doing {doing} blocker {blocker} going to {body.route.Destination:F0}");
            }
            string key = $"{who}:{blocker}";
            _blockers[key] = _blockers.TryGetValue(key, out int n) ? n + 1 : 1;
        }

        // ---------------------------------------------------------------- guest bots
        void StepGuest(Body g, float dt, bool sample)
        {
            var who = g.who;
            if (!who.IsSpawned || !who.IsAlive.Value) return;
            Vector3 here = who.transform.position, him = _hunter.transform.position;
            var plan = g.tactics != null ? g.tactics.Plan : SurvivorPlan.Wander;
            var threat = g.tactics != null ? g.tactics.Threat : SurvivorThreat.Calm;
            bool free = who.IsFreeGuest && !who.IsHidden.Value;
            bool uploading = _match.IsUploading(who), shooting = _match.IsPhotographing(who);
            bool busy = uploading || shooting;
            float toHim = Flat(here, him);
            bool inHisFace = free && toHim < NearDiddy && DiddyDangerous && InSight(him, _hunter, who);

            // Hit, then down within a few seconds: how often one hit is as good as two.
            if (who.Health.Value < g.health && who.IsAlive.Value && !who.IsDealt) { g.hitAt = Time.time; _firstHits++; }
            if (who.IsDowned && g.hitAt > 0f) { if (Time.time - g.hitAt <= FollowUpSeconds) _followedUp++; g.hitAt = -100f; }
            g.health = who.Health.Value;

            // Stuck: on their feet, meaning to go somewhere, and going nowhere.
            bool waiting = busy || who.ActionBusy || who.IsKnockedDown || who.IsDealAssisting || plan == SurvivorPlan.Cover || plan == SurvivorPlan.Fight || plan == SurvivorPlan.Cornered ||
                plan == SurvivorPlan.Traitor || Read<bool>(g.tactics, "_lurking") || (GeneratorInteractable.Instance != null && GeneratorInteractable.Instance.Cranker.Value == who.NetworkObjectId);
            if (Flat(here, g.anchor) > StoodRadius || !free) { g.anchor = here; g.anchoredFor = 0f; g.stoodFlagged = false; }
            else if (!waiting)
            {
                g.anchoredFor += dt;
                if (g.stoodFlagged) Went("guestStood", dt);
                else if (g.anchoredFor >= StoodSeconds) { g.stoodFlagged = true; Found("guestStood", $"{Name(who)} STOOD {StoodSeconds:F0}s+ at {here:F0} {threat}/{plan} photos {who.Photos.Value} diddy {toHim:F0} m", StoodSeconds); }
            }

            // Frozen in front of him.
            if (g.froze.Tick(inHisFace && !waiting && Flat(here, g.anchor) <= StoodRadius && g.anchoredFor >= FrozeSeconds, dt, .2f))
                Found("guestFroze", $"{Name(who)} STOOD STILL {toHim:F1} m FROM DIDDY in his sight, {threat}/{plan}", FrozeSeconds);
            else if (g.froze.flagged) Went("guestFroze", dt);

            // Started a photo or an upload under his nose.
            if (busy && !g.wasBusy && inHisFace) Found("guestExposed", $"{Name(who)} STARTED {(uploading ? "AN UPLOAD" : "A PHOTO")} {toHim:F1} m FROM DIDDY in his sight");
            g.wasBusy = busy;

            // Got into a closet while he was looking.
            if (who.IsHidden.Value && !g.wasHidden && g.sawHimBeforeHiding) Found("guestHidInSight", $"{Name(who)} HID WHILE DIDDY WATCHED from {toHim:F1} m");
            g.wasHidden = who.IsHidden.Value;
            if (!who.IsHidden.Value) g.sawHimBeforeHiding = free && toHim < 12f && DiddyDangerous && DiddySees(who);

            // Photos on the phone and no nearer either uplink for a long calm while.
            if (who.Photos.Value > 0 && free && _match.Raid.Value == RaidStage.None)
            {
                float toPhone = Mathf.Min(Flat(here, _match.TipLine(0)), Flat(here, _match.TipLine(1)));
                if (toPhone < g.bestToPhone - 4f || busy || threat != SurvivorThreat.Calm) { g.bestToPhone = Mathf.Min(g.bestToPhone, toPhone); if (busy || threat != SurvivorThreat.Calm) g.bestToPhone = toPhone; g.phoneStallFor = 0f; g.idlePhotosFlagged = false; }
                else
                {
                    g.phoneStallFor += dt;
                    if (g.idlePhotosFlagged) Went("guestIdlePhotos", dt);
                    else if (g.phoneStallFor >= IdlePhotosSeconds)
                    { g.idlePhotosFlagged = true; Found("guestIdlePhotos", $"{Name(who)} HAS {who.Photos.Value} PHOTO(S) AND GOT NO NEARER A PHONE FOR {IdlePhotosSeconds:F0}s+ at {here:F0} plan {plan}, phones {_match.TipLine(0):F0} {_match.TipLine(1):F0}", IdlePhotosSeconds); }
                }
            }
            else { g.bestToPhone = float.PositiveInfinity; g.phoneStallFor = 0f; g.idlePhotosFlagged = false; }

            // Wandering with evidence lying about and nothing on the phone.
            bool evidenceOut = false;
            for (int i = 0; i < _match.Receipts.Count && !evidenceOut; i++) evidenceOut = _match.Receipts[i].state == ReceiptState.Available;
            if (g.idleEvidence.Tick(free && evidenceOut && who.Photos.Value == 0 && plan == SurvivorPlan.Wander && threat == SurvivorThreat.Calm && _match.Raid.Value == RaidStage.None, dt, IdleEvidenceSeconds))
                Found("guestIdleEvidence", $"{Name(who)} WANDERED {IdleEvidenceSeconds:F0}s+ WITH EVIDENCE OUT at {here:F0}", IdleEvidenceSeconds);
            else if (g.idleEvidence.flagged) Went("guestIdleEvidence", dt);

            if (!sample) { Blocked(g, "GUEST"); return; }
            // Walked into him: a few seconds ago well clear, now right in front of him, and it was the guest who closed the gap.
            if (g.trail.Count > 0 && free && inHisFace && Time.time - g.approachedAt > 10f && plan != SurvivorPlan.Interfere && plan != SurvivorPlan.Rescue && plan != SurvivorPlan.Fight)
            {
                // Pulled in by the oil gun, sliding on a slick, thrown or knocked flat in the window: not the guest's doing.
                bool pushed = Forced(who);
                foreach (var sampled in g.trail) if (Time.time - sampled.at <= ApproachWindow + SampleEvery && sampled.forced) pushed = true;
                foreach (var sampled in g.trail)
                {
                    if (pushed || Time.time - sampled.at > ApproachWindow + SampleEvery || Time.time - sampled.at < ApproachWindow - SampleEvery) continue;
                    float was = Flat(sampled.position, sampled.hunter);
                    Vector3 toward = sampled.hunter - sampled.position; toward.y = 0f;
                    Vector3 moved = here - sampled.position; moved.y = 0f;
                    float closed = toward.sqrMagnitude > .01f ? Vector3.Dot(moved, toward.normalized) : 0f;
                    if (was - toHim >= ApproachGain && closed >= ApproachGain)
                    {
                        g.approachedAt = Time.time;
                        float seenAt = g.tactics != null ? Read<float>(g.tactics, "_seenAt") : -100f;
                        Found("guestWalkedIn", $"{Name(who)} WALKED INTO DIDDY: {was:F0} m -> {toHim:F0} m in {ApproachWindow:F0}s; then {sampled.threat}/{sampled.plan} " +
                            $"(thought he was {sampled.knownOff:F0} m from where he was), now {threat}/{plan}, last saw him {Time.time - seenAt:F1}s ago, photos {who.Photos.Value}, " +
                            $"going to {(g.route != null ? g.route.Destination : here):F0}, diddy {(_brain != null ? _brain.State.ToString() : "player")}");
                    }
                    break;
                }
            }
            Pace(g, "guestPaced", Name(who), $"{threat}/{plan}", free && !waiting && threat != SurvivorThreat.Chased);
            Blocked(g, "GUEST");
        }

        public IEnumerable<string> Summary(float matchSeconds)
        {
            string Line(params string[] kinds) => string.Join(" ", kinds.Select(k => _findings.TryGetValue(k, out var f) ? $"{k}={f.count}/{f.seconds:F0}s" : $"{k}=0"));
            float minutes = Mathf.Max(.1f, matchSeconds / 60f);
            int guestRecoveries = _guests.Sum(g => g.route != null ? g.route.Recoveries : 0);
            yield return "dumbDiddy: " + Line("diddyStood", "diddyIgnored", "diddyStared", "diddyKited", "diddyPaced", "diddyWhiff", "diddyBumped") +
                $" backOutsPerMin={(_diddy.route != null ? _diddy.route.Recoveries / minutes : 0f):F1} loomedOverFloored={_loomed} firstHits={_firstHits} downedWithin{FollowUpSeconds:F0}s={_followedUp}";
            yield return "dumbGuests: " + Line("guestStood", "guestPaced", "guestIdlePhotos", "guestIdleEvidence", "guestWalkedIn", "guestFroze", "guestExposed", "guestHidInSight", "guestBumped") +
                $" backOutsPerMin={guestRecoveries / minutes / Mathf.Max(1, _guests.Count):F1}";
            yield return $"frames: {_frames} avgFrameMs={(_frames > 0 ? _frameSeconds / _frames * 1000f : 0f):F0}";
            yield return "blockers " + string.Join(" ", _blockers.OrderByDescending(kv => kv.Value).Take(14).Select(kv => $"{kv.Key.Replace(' ', '_')}={kv.Value}"));
            string Reasons(IEnumerable<BotPathFollower> routes)
            {
                var all = new Dictionary<string, int>();
                foreach (var route in routes) if (route != null) foreach (var kv in route.BackOutReasons) all[kv.Key] = all.TryGetValue(kv.Key, out int n) ? n + kv.Value : kv.Value;
                return string.Join(" ", all.OrderByDescending(kv => kv.Value).Select(kv => $"{kv.Key.Replace(' ', '_').Replace(",", "")}={kv.Value}"));
            }
            string HitchList(IEnumerable<BotPathFollower> routes)
            {
                var all = new Dictionary<string, int>();
                foreach (var route in routes) if (route != null) foreach (var kv in route.Hitches) all[kv.Key] = all.TryGetValue(kv.Key, out int n) ? n + kv.Value : kv.Value;
                return string.Join(" ", all.OrderByDescending(kv => kv.Value).Select(kv => $"{kv.Key.Replace(' ', '_')}={kv.Value}"));
            }
            yield return "hitches diddy: " + HitchList(new[] { _diddy.route }) + " | guests: " + HitchList(_guests.Select(g => g.route));
            yield return "backOutReasons diddy: " + Reasons(new[] { _diddy.route }) + " | guests: " + Reasons(_guests.Select(g => g.route));
            yield return "diddyBackOutsByState " + string.Join(" ", _diddyBackOutStates.OrderByDescending(kv => kv.Value).Select(kv => $"{kv.Key}={kv.Value}"));
            yield return "bumpCells " + string.Join(" ", _bumpCells.OrderByDescending(kv => kv.Value).Take(12).Select(kv => $"{kv.Key.Replace(' ', '_')}={kv.Value}"));
        }
    }
}
#endif
