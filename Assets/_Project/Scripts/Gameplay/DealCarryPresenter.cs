using System.Collections.Generic;
using ProjectHollywood.Player;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// The carry itself, on every peer, after both skeletons have been posed (MotionDriver, 150). Diddy holds the guest
    /// across his arms — left arm under their shoulders, right arm under their knees, leaning back against the weight —
    /// and they lie back in the crook of his arms, riding his stride, legs hanging over his forearm, a hand clutching his
    /// shoulder. While they struggle (hold a direction) they kick, twist and shove at his face. He lifts them off the
    /// floor rather than snapping them into his arms, and letting go (a table, the floor, a kick free) eases them out.
    /// Presentation only: it moves the carried guest's root (the host parks it there every tick anyway), their visual
    /// root for a moment after they leave his arms, and bone rotations. It never writes gameplay state.
    /// </summary>
    [DefaultExecutionOrder(160)]
    public sealed class DealCarryPresenter : MonoBehaviour
    {
        // Where the guest's hips ride, from Diddy's hips in his frame (right, up, forward), and how far back they lie.
        private static readonly Vector3 Cradle = new Vector3(.05f, -.04f, .33f);
        private const float Recline = -48f, LeanBack = 7f;
        private const float LiftSeconds = .55f, ReleaseSeconds = .35f, ArmFade = .25f, StruggleHold = .8f;

        /// <summary>For tests: how far Diddy's hands ended up from the guest's back and knees last frame (metres; 0 when nobody is carried).</summary>
        public static float HandGap { get; private set; }
        /// <summary>For tests: how strongly the carried guest was shown struggling last frame (0..1).</summary>
        public static float Struggle { get; private set; }

        private sealed class Body
        {
            public Transform pelvis, spine1, spine3, neck, head, upperL, lowerL, handL, upperR, lowerR, handR, thighL, calfL, footL, thighR, calfR, footR;
            private static readonly Dictionary<GameObject, Body> Cache = new Dictionary<GameObject, Body>();

            public bool Valid => pelvis && spine3 && head && upperL && lowerL && handL && upperR && lowerR && handR;
            public bool Legs => thighL && calfL && footL && thighR && calfR && footR;

            public static Body Of(GameObject root)
            {
                if (!root) return null;
                if (Cache.TryGetValue(root, out var body) && body.pelvis) return body;
                body = new Body();
                foreach (var t in root.GetComponentsInChildren<Transform>(true))
                    switch (t.name.ToLowerInvariant())
                    {
                        case "pelvis": body.pelvis ??= t; break;
                        case "spine_01": body.spine1 ??= t; break;
                        case "spine_03": body.spine3 ??= t; break;
                        case "neck_01": body.neck ??= t; break;
                        case "head": body.head ??= t; break;
                        case "upperarm_l": body.upperL ??= t; break;
                        case "lowerarm_l": body.lowerL ??= t; break;
                        case "hand_l": body.handL ??= t; break;
                        case "upperarm_r": body.upperR ??= t; break;
                        case "lowerarm_r": body.lowerR ??= t; break;
                        case "hand_r": body.handR ??= t; break;
                        case "thigh_l": body.thighL ??= t; break;
                        case "calf_l": body.calfL ??= t; break;
                        case "foot_l": body.footL ??= t; break;
                        case "thigh_r": body.thighR ??= t; break;
                        case "calf_r": body.calfR ??= t; break;
                        case "foot_r": body.footR ??= t; break;
                    }
                Cache[root] = body;
                return body;
            }
        }

        // One carry, from the moment he picks them up.
        private sealed class Carry
        {
            public double since, deadline;
            public float struggleAt = -9f, struggle, clock;
            public Vector3 from; public Quaternion fromRotation; public bool hasFrom;
            public Vector3 visualPosition; public Quaternion visualRotation;
            public Vector3 sway, lastCarrier, carrierVelocity; public bool hasCarrier;
        }

        // A guest who has just left his arms: their visual root eases from where it was to where they now are.
        private sealed class Release { public Vector3 from; public Quaternion fromRotation; public Vector3 restPosition; public Quaternion restRotation; public float t; }

        // Diddy's arms: how much they hold the guest, and where his hands were (in his own frame) for the fade-out.
        private sealed class Arms { public float weight; public Vector3 left, right; }

        private readonly Dictionary<NetworkPlayerCharacter, Carry> _carries = new Dictionary<NetworkPlayerCharacter, Carry>();
        private readonly Dictionary<NetworkPlayerCharacter, Release> _releases = new Dictionary<NetworkPlayerCharacter, Release>();
        private readonly Dictionary<NetworkPlayerCharacter, Arms> _arms = new Dictionary<NetworkPlayerCharacter, Arms>();
        private readonly Dictionary<NetworkPlayerCharacter, (Vector3 position, Quaternion rotation, int frame)> _floor =
            new Dictionary<NetworkPlayerCharacter, (Vector3, Quaternion, int)>();
        // Bones this presenter turned last frame: if nothing re-posed one since (an animation culled off screen), start from
        // the pose it had before rather than stacking another turn on top.
        private readonly Dictionary<Transform, (Quaternion found, Quaternion wrote)> _touched = new Dictionary<Transform, (Quaternion, Quaternion)>();
        private readonly List<Transform> _thisFrame = new List<Transform>();
        private readonly List<NetworkPlayerCharacter> _gone = new List<NetworkPlayerCharacter>();

        private void LateUpdate()
        {
            float dt = Mathf.Clamp(Time.deltaTime, 1e-4f, .1f);
            HandGap = 0f; Struggle = 0f;
            foreach (var guest in NetworkPlayerCharacter.MechanicsActors)
            {
                if (guest == null || !guest.IsSpawned) continue;
                if (guest.IsCarried && guest.DealCarrier is { } carrier && carrier.hunterVisualRoot && carrier.hunterVisualRoot.activeInHierarchy &&
                    guest.survivorVisualRoot && guest.survivorVisualRoot.activeInHierarchy)
                {
                    EndRelease(guest);
                    HoldGuest(guest, carrier, dt);
                }
                else
                {
                    if (_carries.TryGetValue(guest, out var ended)) { _carries.Remove(guest); BeginRelease(guest, ended); }
                    if (guest.IsDowned) _floor[guest] = (guest.transform.position, guest.transform.rotation, Time.frameCount);
                }
            }
            TickReleases(dt);
            TickEmptyArms(dt);
            _thisFrame.Clear();
        }

        // ---------------------------------------------------------------- holding a guest
        private void HoldGuest(NetworkPlayerCharacter guest, NetworkPlayerCharacter carrier, float dt)
        {
            var deal = guest.Deal.Value;
            if (!_carries.TryGetValue(guest, out var c) || c.since != deal.since)
            {
                c = new Carry { since = deal.since, deadline = deal.deadline };
                // Where they were lying a moment ago, so he lifts them from there.
                if (_floor.TryGetValue(guest, out var lying) && Time.frameCount - lying.frame < 30 && (lying.position - carrier.transform.position).sqrMagnitude < 9f)
                { c.from = lying.position; c.fromRotation = lying.rotation; c.hasFrom = true; }
                _carries[guest] = c;
            }
            // The host takes time off the wriggle clock while they struggle: that is the only sign of it on every peer.
            if (deal.deadline < c.deadline - 1e-4) c.struggleAt = Time.time;
            c.deadline = deal.deadline;
            c.struggle = Mathf.MoveTowards(c.struggle, Time.time - c.struggleAt < StruggleHold ? 1f : 0f, dt / .25f);
            c.clock += dt * (1f + c.struggle * .6f);
            float s = c.struggle;
            Struggle = Mathf.Max(Struggle, s);

            var him = Body.Of(carrier.hunterVisualRoot);
            var them = Body.Of(guest.survivorVisualRoot);
            if (him == null || them == null || !him.Valid || !them.Valid) return;
            var t = carrier.transform;
            float lift = c.hasFrom ? Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(guest.DealSince / LiftSeconds)) : 1f;

            // Diddy leans back against the weight, a little more while they fight him.
            if (him.spine1)
            {
                Fresh(him.spine1);
                float lean = LeanBack * lift + s * Mathf.Sin(c.clock * 5.3f) * 3f;
                him.spine1.rotation = Quaternion.AngleAxis(-lean, t.right) * Quaternion.AngleAxis(s * Mathf.Sin(c.clock * 3.7f) * 4f, t.up) * him.spine1.rotation;
            }

            // His momentum swings them a little: they lag when he sets off and swing on when he stops.
            Vector3 at = t.position;
            if (c.hasCarrier)
            {
                Vector3 v = (at - c.lastCarrier) / dt; v.y = 0f;
                if (v.sqrMagnitude > 400f) v = c.carrierVelocity;   // a teleport
                Vector3 accel = (v - c.carrierVelocity) / dt;
                c.carrierVelocity = Vector3.Lerp(c.carrierVelocity, v, 1f - Mathf.Exp(-12f * dt));
                c.sway = Vector3.Lerp(c.sway, Vector3.ClampMagnitude(-accel * .006f, .06f), 1f - Mathf.Exp(-6f * dt));
            }
            c.lastCarrier = at; c.hasCarrier = true;

            // Lying back across his arms, facing across him to his right; twisting and bucking while they struggle.
            float yaw = t.eulerAngles.y + 90f + s * Mathf.Sin(c.clock * 7.3f) * 7f;
            float recline = Recline + s * Mathf.Sin(c.clock * 6.1f + 1f) * 6f;
            float roll = s * Mathf.Sin(c.clock * 4.7f) * 9f;
            Quaternion held = Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(recline, 0f, roll);
            Vector3 hips = him.pelvis.position + t.rotation * Cradle + c.sway + Vector3.up * (s * Mathf.Abs(Mathf.Sin(c.clock * 6.1f)) * .03f);
            var g = guest.transform;
            Vector3 pelvisLocal = Quaternion.Inverse(g.rotation) * (them.pelvis.position - g.position);
            Vector3 position = hips - held * pelvisLocal;
            if (c.hasFrom && lift < 1f)
            {
                position = Vector3.Lerp(c.from, position, lift);
                held = Quaternion.Slerp(c.fromRotation, held, lift);
            }
            g.SetPositionAndRotation(position, held);
            c.visualPosition = guest.survivorVisualRoot.transform.position; c.visualRotation = guest.survivorVisualRoot.transform.rotation;

            PoseGuest(them, him, g, t, c, lift);
            PoseArms(carrier, him, them, g, lift);
            Remember();
        }

        // The guest's own body: legs hanging over his forearm (kicking when they struggle), head turned in to him, a hand
        // clutching his shoulder, and the other one swinging at him while they fight.
        private void PoseGuest(Body them, Body him, Transform g, Transform t, Carry c, float lift)
        {
            float s = c.struggle, w = lift;
            Vector3 right = g.right, up = g.up;
            if (them.Legs)
            {
                for (int side = 0; side < 2; side++)
                {
                    Transform thigh = side == 0 ? them.thighL : them.thighR, calf = side == 0 ? them.calfL : them.calfR, foot = side == 0 ? them.footL : them.footR;
                    float kick = s * Mathf.Sin(c.clock * 9f + side * Mathf.PI);
                    Fresh(thigh);
                    // Knees drawn up a little so the legs fold over his arm, and kicking from the hip.
                    thigh.rotation = Quaternion.AngleAxis((-8f + kick * 10f) * w, right) * thigh.rotation;
                    Fresh(calf);
                    Vector3 shin = foot.position - calf.position;
                    Vector3 hang = Vector3.Slerp(shin.normalized, Vector3.down, .6f * w);
                    calf.rotation = Quaternion.AngleAxis(kick * 32f * w, right) * Quaternion.FromToRotation(shin, hang) * calf.rotation;
                }
            }
            // Head turned in toward his chest and resting; while they struggle, up at his face and shaking.
            if (them.neck)
            {
                Fresh(them.neck); Fresh(them.head);
                Vector3 neckUp = (them.head.position - them.neck.position).normalized;
                float turn = Mathf.Lerp(30f, 18f + Mathf.Sin(c.clock * 8.3f) * 22f, s) * w;
                them.neck.rotation = Quaternion.AngleAxis(turn, neckUp) * Quaternion.AngleAxis(Mathf.Lerp(12f, -8f, s) * w, right) * them.neck.rotation;
                them.head.rotation = Quaternion.AngleAxis(-12f * (1f - s) * w, Vector3.ProjectOnPlane(g.forward, neckUp)) * them.head.rotation;
            }
            // The near hand (their right) hooks over the outside of his left shoulder; struggling, it shoves at his jaw.
            // (Held at his collar instead, it reads as Diddy on the phone.)
            if (him.neck && him.upperL)
            {
                Vector3 shoulder = him.upperL.position - t.right * .07f + t.up * .07f - t.forward * .02f;
                Vector3 jaw = him.head.position + t.forward * .12f - t.up * .06f;
                Vector3 push = Vector3.Lerp(shoulder, jaw, s * (.5f + .5f * Mathf.Sin(c.clock * 5.5f)));
                Fresh(them.upperR); Fresh(them.lowerR); Fresh(them.handR);
                TwoBoneIK.Solve(them.upperR, them.lowerR, them.handR, push, Quaternion.identity, -up - t.up * .5f, .9f * w, false);
            }
            // The far hand stays in their lap until they fight; then it swings at his head.
            if (s > .01f)
            {
                Vector3 swing = him.head.position + t.forward * (.16f + .08f * Mathf.Sin(c.clock * 6.4f)) + t.right * (.1f * Mathf.Sin(c.clock * 3.1f));
                Fresh(them.upperL); Fresh(them.lowerL); Fresh(them.handL);
                TwoBoneIK.Solve(them.upperL, them.lowerL, them.handL, swing, Quaternion.identity, -right + up * .3f, s * .85f * w, false);
            }
        }

        // His left hand under their shoulder blades and round their far side, his right under their knees.
        private void PoseArms(NetworkPlayerCharacter carrier, Body him, Body them, Transform g, float lift)
        {
            var t = carrier.transform;
            Vector3 far = -g.right;   // their right side is against his chest
            // Round their ribs from underneath, not up behind their shoulders (which is beside his own head).
            Vector3 ribs = Vector3.Lerp(them.spine3.position, them.pelvis.position, .12f);
            Vector3 back = ribs - g.forward * .11f + far * .09f;
            Vector3 knees = them.Legs ? (them.calfL.position + them.calfR.position) * .5f : them.pelvis.position + g.forward * .4f;
            Vector3 thighs = (them.pelvis.position - knees).normalized;
            Vector3 under = knees + thighs * .1f - g.up * .09f + far * .08f;
            if (!_arms.TryGetValue(carrier, out var arms)) _arms[carrier] = arms = new Arms();
            float ramp = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.35f, .9f, lift));
            arms.weight = Mathf.Max(ramp, Mathf.MoveTowards(arms.weight, ramp, Time.deltaTime / ArmFade));
            arms.left = t.InverseTransformPoint(back); arms.right = t.InverseTransformPoint(under);
            SolveArms(t, him, back, under, arms.weight);
            HandGap = Mathf.Max(Vector3.Distance(him.handL.position, back), Vector3.Distance(him.handR.position, under));
        }

        private void SolveArms(Transform t, Body him, Vector3 left, Vector3 right, float weight)
        {
            if (weight <= .001f) return;
            Fresh(him.upperL); Fresh(him.lowerL); Fresh(him.handL);
            Fresh(him.upperR); Fresh(him.lowerR); Fresh(him.handR);
            TwoBoneIK.Solve(him.upperL, him.lowerL, him.handL, left, Quaternion.identity, -t.right - t.up * .9f - t.forward * .2f, weight, false);
            TwoBoneIK.Solve(him.upperR, him.lowerR, him.handR, right, Quaternion.identity, t.right - t.up * .55f - t.forward * .2f, weight, false);
        }

        // Nobody in his arms any more: his hands let go over a moment instead of snapping back to the carry pose.
        private void TickEmptyArms(float dt)
        {
            _gone.Clear();
            foreach (var pair in _arms)
            {
                var carrier = pair.Key; var arms = pair.Value;
                if (carrier == null || !carrier.IsSpawned) { _gone.Add(carrier); continue; }
                if (carrier.IsCarryingGuest && carrier.CarriedGuestCharacter is { } held && _carries.ContainsKey(held)) continue;
                arms.weight = Mathf.MoveTowards(arms.weight, 0f, dt / ArmFade);
                var him = Body.Of(carrier.hunterVisualRoot);
                if (him != null && him.Valid && carrier.hunterVisualRoot.activeInHierarchy && arms.weight > 0f)
                {
                    var t = carrier.transform;
                    SolveArms(t, him, t.TransformPoint(arms.left), t.TransformPoint(arms.right), Mathf.SmoothStep(0f, 1f, arms.weight));
                    Remember();
                }
                if (arms.weight <= 0f) _gone.Add(carrier);
            }
            foreach (var carrier in _gone) _arms.Remove(carrier);
        }

        // ---------------------------------------------------------------- letting go
        private void BeginRelease(NetworkPlayerCharacter guest, Carry carry)
        {
            if (!guest || !guest.survivorVisualRoot) return;
            var visual = guest.survivorVisualRoot.transform;
            EndRelease(guest);
            _releases[guest] = new Release { from = carry.visualPosition, fromRotation = carry.visualRotation, restPosition = visual.localPosition, restRotation = visual.localRotation };
        }

        private void TickReleases(float dt)
        {
            _gone.Clear();
            foreach (var pair in _releases)
            {
                var guest = pair.Key; var r = pair.Value;
                if (guest == null || !guest.survivorVisualRoot) { _gone.Add(guest); continue; }
                var visual = guest.survivorVisualRoot.transform;
                visual.localPosition = r.restPosition; visual.localRotation = r.restRotation;
                r.t += dt;
                // Off to somewhere else entirely (a respawn, the results screen): no easing across the map.
                if (r.t >= ReleaseSeconds || (visual.position - r.from).sqrMagnitude > 16f) { _gone.Add(guest); continue; }
                float k = Mathf.SmoothStep(0f, 1f, r.t / ReleaseSeconds);
                // Swung out of his arms in a short arc: up and over a signing desk, barely at all when he just puts them down.
                Vector3 across = visual.position - r.from; across.y = 0f;
                float arc = Mathf.Min(.45f, across.magnitude * .3f) * Mathf.Sin(k * Mathf.PI);
                visual.SetPositionAndRotation(Vector3.Lerp(r.from, visual.position, k) + Vector3.up * arc, Quaternion.Slerp(r.fromRotation, visual.rotation, k));
            }
            foreach (var guest in _gone) _releases.Remove(guest);
        }

        private void EndRelease(NetworkPlayerCharacter guest)
        {
            if (!_releases.TryGetValue(guest, out var r)) return;
            _releases.Remove(guest);
            if (guest && guest.survivorVisualRoot) { var visual = guest.survivorVisualRoot.transform; visual.localPosition = r.restPosition; visual.localRotation = r.restRotation; }
        }

        // ---------------------------------------------------------------- re-pose guard
        private void Fresh(Transform bone)
        {
            if (!bone) return;
            if (_touched.TryGetValue(bone, out var last) && bone.localRotation == last.wrote) bone.localRotation = last.found;
            _touched[bone] = (bone.localRotation, bone.localRotation);
            _thisFrame.Add(bone);
        }

        private void Remember()
        {
            foreach (var bone in _thisFrame) if (bone && _touched.TryGetValue(bone, out var entry)) _touched[bone] = (entry.found, bone.localRotation);
            _thisFrame.Clear();
        }

        private void OnDestroy()
        {
            foreach (var guest in new List<NetworkPlayerCharacter>(_releases.Keys)) EndRelease(guest);
            HandGap = 0f; Struggle = 0f;
        }
    }
}
