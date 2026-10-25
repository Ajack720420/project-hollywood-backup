using System.Collections.Generic;
using ProjectHollywood.Interaction;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// How a braced house door looks and moves (DoorInteractable.Braced), on every peer, from replicated state only:
    ///  - Bracing: the guest shoves a kitchen chair across the floor and wedges it under the handle, tipped on its back
    ///    legs (hands on its top rail, leaning into it), and it lands with a thud and a puff of dust.
    ///  - Kicks: Diddy's leg goes up (knee folded, then straight into the door) a beat before each kick lands; on the
    ///    landing the leaf bulges in and rattles on its hinges, the chair jumps, and dust and splinters shake loose.
    ///  - Bursting: the last kick throws the leaf open hard (DoorInteractable), the chair is knocked flying and clatters
    ///    across the floor, and a cloud of dust and splinters fills the doorway. A brace pulled away or worn off just lets
    ///    the chair slide down.
    /// Only bones of the visible rigs and the leaf's rotation are touched (re-posed every frame, with a guard against an
    /// animation that skipped a frame), and nothing here writes gameplay state.
    /// </summary>
    [DefaultExecutionOrder(188)]
    public sealed class DoorBracePresenter : MonoBehaviour
    {
        public const float PlaceSeconds = .62f, HandsOnSeconds = .32f, KickAnimSeconds = 1.05f, TiltDegrees = 28f, FallenSeconds = 9f;

        private enum ChairState { None, Placing, Resting, Falling, Fallen }

        private sealed class Wedge
        {
            public DoorInteractable door;
            public GameObject chair; public Transform handL, handR;
            public ChairState state;
            public bool braced; public double windupAt, burstAt;
            public Vector3 inward, outward, lateral, handle, restPosition; public Quaternion restRotation; public float floorY;
            // Placing
            public float placeStart; public Vector3 placeFrom; public Quaternion placeFromRotation; public NetworkPlayerCharacter bracer;
            // Shudder
            public float jolt = -10f, joltDegrees; public Quaternion leafBase = Quaternion.identity, leafWritten = Quaternion.identity; public bool leafTouched; public int kicksSeen;
            // Falling
            public Vector3 velocity, spin; public float fallStart, landedAt; public bool landed;
            public float burstDue = -1f;
        }

        private sealed class Kick { public NetworkPlayerCharacter actor; public Wedge wedge; public float start; public bool final, landed; public Vector3 toDoor; }

        private sealed class Rig
        {
            public Transform pelvis, spine1, upperL, lowerL, handL, upperR, lowerR, handR, thighL, calfL, thighR, calfR;
            public bool Arms => upperL && lowerL && handL && upperR && lowerR && handR;
            public bool Legs => thighL && calfL && thighR && calfR;
            private static readonly Dictionary<GameObject, Rig> Cache = new Dictionary<GameObject, Rig>();
            public static Rig Of(GameObject root)
            {
                if (!root) return null;
                if (Cache.TryGetValue(root, out var cached) && cached.spine1) return cached;
                var rig = new Rig();
                foreach (var t in root.GetComponentsInChildren<Transform>(true))
                    switch (t.name.ToLowerInvariant())
                    {
                        case "pelvis": rig.pelvis ??= t; break;
                        case "spine_01": rig.spine1 ??= t; break;
                        case "upperarm_l": rig.upperL ??= t; break;
                        case "lowerarm_l": rig.lowerL ??= t; break;
                        case "hand_l": rig.handL ??= t; break;
                        case "upperarm_r": rig.upperR ??= t; break;
                        case "lowerarm_r": rig.lowerR ??= t; break;
                        case "hand_r": rig.handR ??= t; break;
                        case "thigh_l": rig.thighL ??= t; break;
                        case "calf_l": rig.calfL ??= t; break;
                        case "thigh_r": rig.thighR ??= t; break;
                        case "calf_r": rig.calfR ??= t; break;
                    }
                Cache[root] = rig;
                return rig;
            }
        }

        private readonly List<Wedge> _wedges = new List<Wedge>();
        private readonly List<Kick> _kicks = new List<Kick>();
        private readonly Dictionary<Transform, (Quaternion found, Quaternion wrote)> _touched = new Dictionary<Transform, (Quaternion, Quaternion)>();
        private readonly List<Transform> _thisFrame = new List<Transform>();
        private float _scanAt;
        private Material _wood, _cushion;

        /// <summary>Kicks animated and doors burst open so far (tests).</summary>
        public static int KicksShown { get; private set; }
        public static int BurstsShown { get; private set; }
        /// <summary>The wedged chair at a door, if there is one standing right now (tests).</summary>
        public static GameObject ChairAt(DoorInteractable door)
        {
            var presenter = FindFirstObjectByType<DoorBracePresenter>();
            if (presenter == null) return null;
            foreach (var w in presenter._wedges) if (w.door == door && w.chair != null && w.chair.activeSelf) return w.chair;
            return null;
        }

        private void LateUpdate()
        {
            if (Time.time >= _scanAt) { _scanAt = Time.time + 2f; Scan(); }
            float dt = Mathf.Clamp(Time.deltaTime, 1e-4f, .1f);
            double clock = Clock(null);
            foreach (var w in _wedges)
            {
                if (w.door == null || !w.door.IsSpawned) continue;
                Watch(w, clock);
                TickChair(w, dt);
                TickLeaf(w);
            }
            TickKicks();
            Remember();
        }

        private static double Clock(DoorInteractable door)
        {
            var manager = Unity.Netcode.NetworkManager.Singleton;
            return manager != null && manager.IsListening ? MatchClock.Now(manager) : 0d;
        }

        // The block houses' outside doors (found again now and then: doors spawn with the match).
        private void Scan()
        {
            foreach (var door in FindObjectsByType<DoorInteractable>(FindObjectsSortMode.None))
            {
                if (!door.IsSpawned || door.OutsideHouse == null || door.hingePivot == null) continue;
                bool known = false;
                foreach (var w in _wedges) if (w.door == door) { known = true; break; }
                // Whatever stamps the door already carries are history, not events.
                if (!known) _wedges.Add(new Wedge { door = door, windupAt = door.KickWindupAt.Value, burstAt = door.BurstAt.Value, kicksSeen = door.BraceKicks.Value });
            }
        }

        // ---------------------------------------------------------------- reading the door
        private void Watch(Wedge w, double clock)
        {
            var door = w.door;
            bool braced = door.Braced;
            if (door.BurstAt.Value != w.burstAt)
            {
                w.burstAt = door.BurstAt.Value;
                // After the kick that did it lands (the animation leads the server's decision by the wind-up).
                float due = Time.time;
                foreach (var k in _kicks) if (k.wedge == w && !k.landed) due = Mathf.Max(due, k.start + HouseEscapeRules.KickWindupSeconds);
                w.burstDue = due;
            }
            if (braced && !w.braced) BeginBrace(w, clock);
            else if (!braced && w.braced && w.burstDue < 0f) EndBrace(w, false);
            w.braced = braced;
            if (door.KickWindupAt.Value != w.windupAt)
            {
                w.windupAt = door.KickWindupAt.Value;
                if (clock - w.windupAt < 1.0) StartKick(w);
            }
            if (w.burstDue >= 0f && Time.time >= w.burstDue) { w.burstDue = -1f; Burst(w); }
        }

        private void Layout(Wedge w)
        {
            var door = w.door; var house = door.OutsideHouse;
            Vector3 normal = door.TraversalNormal; normal.y = 0f; normal.Normalize();
            w.inward = normal * Mathf.Sign(Vector3.Dot(house.walls.center - door.TraversalCenter, normal));
            w.outward = -w.inward;
            w.lateral = Vector3.Cross(Vector3.up, w.inward).normalized;
            Vector3 latch = door.TraversalCenter - door.hingePivot.position; latch.y = 0f;
            Vector3 along = latch.sqrMagnitude > .01f ? latch.normalized : w.lateral;
            // The handle is on the latch side; the chair's back leans into the door just under it.
            w.handle = door.TraversalCenter + along * .3f;
            Vector3 aboveFloor = w.handle + w.inward * .55f + Vector3.up * .8f;
            w.floorY = StaticScenery.Raycast(aboveFloor, Vector3.down, 2.6f, out var hit) ? hit.point.y : door.TraversalCenter.y - 1f;
            float reach = Mathf.Sin(TiltDegrees * Mathf.Deg2Rad) * .98f + .1f;   // the top rail rests just inside the leaf's face
            w.restPosition = new Vector3(w.handle.x, w.floorY, w.handle.z) + w.inward * reach;
            w.restRotation = Quaternion.LookRotation(w.inward, Vector3.up) * Quaternion.Euler(-TiltDegrees, 0f, 0f);
        }

        // ---------------------------------------------------------------- bracing
        private void BeginBrace(Wedge w, double clock)
        {
            Layout(w);
            bool fresh = clock - (w.door.BracedUntil.Value - HouseEscapeRules.BraceSeconds) < .8;
            if (w.chair == null) { w.chair = MakeChair(Wood(), Cushion(), out w.handL, out w.handR); w.chair.transform.SetParent(transform, false); }
            w.chair.SetActive(true); w.chair.transform.localScale = Vector3.one;
            w.leafBase = w.door.hingePivot.localRotation; w.leafWritten = w.leafBase; w.leafTouched = false;
            w.kicksSeen = w.door.BraceKicks.Value;
            if (!fresh) { w.state = ChairState.Resting; w.chair.transform.SetPositionAndRotation(w.restPosition, w.restRotation); return; }
            w.bracer = Bracer(w);
            w.placeStart = Time.time; w.state = ChairState.Placing;
            var from = w.bracer != null ? w.bracer.transform.position + (-w.inward) * .5f : w.restPosition + w.inward * 1.1f;
            w.placeFrom = new Vector3(from.x, (w.bracer != null ? w.bracer.transform.position.y : w.floorY) + .32f, from.z);
            w.placeFromRotation = Quaternion.LookRotation(w.inward, Vector3.up) * Quaternion.Euler(-8f, 0f, 0f);
            w.chair.transform.SetPositionAndRotation(w.placeFrom, w.placeFromRotation);
        }

        // Who shut it: the nearest guest on the room side, close to the door.
        private NetworkPlayerCharacter Bracer(Wedge w)
        {
            NetworkPlayerCharacter best = null; float bestD = 3.8f;
            foreach (var p in NetworkPlayerCharacter.MechanicsActors)
            {
                if (p == null || !p.IsSpawned || p.Role.Value != PlayerRole.Survivor || !p.IsAlive.Value) continue;
                float d = Vector3.Distance(p.transform.position, w.door.TraversalCenter);
                if (d < bestD && w.door.InsideHouse(p.transform.position)) { bestD = d; best = p; }
            }
            return best;
        }

        // The brace gave way without a burst: pulled away by a guest, or it wore off. The chair slips and falls over.
        private void EndBrace(Wedge w, bool burst)
        {
            if (w.chair == null || w.state == ChairState.None) return;
            StartFall(w, w.inward * (burst ? 2.4f : .35f) + Vector3.up * (burst ? 1.5f : 0f) + w.lateral * Random.Range(-.5f, .5f), burst);
            RestoreLeaf(w);
        }

        private void StartFall(Wedge w, Vector3 velocity, bool hard)
        {
            w.state = ChairState.Falling; w.velocity = velocity; w.fallStart = Time.time; w.landed = false;
            w.spin = new Vector3(Random.Range(-1f, 1f), Random.Range(-1f, 1f), Random.Range(-.6f, .6f)).normalized * (hard ? 520f : 150f);
        }

        private void TickChair(Wedge w, float dt)
        {
            if (w.chair == null) return;
            var t = w.chair.transform;
            switch (w.state)
            {
                case ChairState.Placing:
                {
                    float u = Mathf.Clamp01((Time.time - w.placeStart) / PlaceSeconds);
                    // Shoved: quick off the mark, easing into the door, a hop in the middle.
                    float e = 1f - (1f - u) * (1f - u) * (1f - u);
                    t.position = Vector3.Lerp(w.placeFrom, w.restPosition, e) + Vector3.up * (Mathf.Sin(u * Mathf.PI) * .14f * (1f - u));
                    t.rotation = Quaternion.Slerp(w.placeFromRotation, w.restRotation, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.1f, .95f, u)));
                    PlaceHands(w, u);
                    if (u >= 1f)
                    {
                        w.state = ChairState.Resting;
                        DoorFx.Dust(w.restPosition + Vector3.up * .05f, w.inward, 4, .5f);
                        Jolt(w, 1.6f);
                    }
                    break;
                }
                case ChairState.Resting:
                {
                    // A kick makes the chair hop on its back legs and rock against the door.
                    float j = Mathf.Max(0f, 1f - (Time.time - w.jolt) / .45f);
                    float wave = Mathf.Exp(-7f * (Time.time - w.jolt)) * Mathf.Cos(30f * (Time.time - w.jolt));
                    Vector3 pos = w.restPosition + w.inward * (.035f * j * j) + Vector3.up * (.022f * Mathf.Max(0f, wave));
                    t.SetPositionAndRotation(pos, w.restRotation * Quaternion.Euler(-Mathf.Abs(w.joltDegrees) * .9f * wave, 0f, w.joltDegrees * .4f * wave));
                    break;
                }
                case ChairState.Falling:
                {
                    w.velocity += Vector3.down * 9.8f * dt;
                    t.position += w.velocity * dt;
                    t.rotation = Quaternion.Euler(w.spin * dt) * t.rotation;
                    float low = w.floorY + .24f;
                    if (t.position.y <= low && w.velocity.y < 0f)
                    {
                        Vector3 p = t.position; p.y = low; t.position = p;
                        if (!w.landed) { DoorFx.Dust(new Vector3(p.x, w.floorY + .05f, p.z), Vector3.up, 3, .45f); }
                        w.landed = true;
                        w.velocity = new Vector3(w.velocity.x * .45f, -w.velocity.y * .28f, w.velocity.z * .45f);
                        w.spin *= .5f;
                        if (w.velocity.y < .6f)
                        {
                            w.velocity = Vector3.zero; w.state = ChairState.Fallen; w.landedAt = Time.time;
                        }
                    }
                    break;
                }
                case ChairState.Fallen:
                {
                    // It comes to rest on its side, then is tidied away a while later.
                    Vector3 p = t.position; p.y = Mathf.MoveTowards(p.y, w.floorY + .21f, dt * .8f); t.position = p;
                    Vector3 euler = t.rotation.eulerAngles;
                    var side = Quaternion.Euler(0f, euler.y, 90f);
                    t.rotation = Quaternion.Slerp(t.rotation, side, 1f - Mathf.Exp(-5f * dt));
                    float age = Time.time - w.landedAt;
                    if (age > FallenSeconds)
                    {
                        float s = Mathf.Clamp01(1f - (age - FallenSeconds) / .5f);
                        t.localScale = Vector3.one * s;
                        if (s <= 0f) { w.chair.SetActive(false); t.localScale = Vector3.one; w.state = ChairState.None; }
                    }
                    break;
                }
            }
            // A new brace on a door whose last chair is still lying there: tidy the old one away first.
            if (w.state == ChairState.None && w.chair.activeSelf) w.chair.SetActive(false);
        }

        // Hands on the top rail while the chair is shoved, leaning into it; let go as it leaves.
        private void PlaceHands(Wedge w, float u)
        {
            var guest = w.bracer;
            if (guest == null || !guest.IsSpawned || !guest.survivorVisualRoot || !guest.survivorVisualRoot.activeInHierarchy) return;
            var rig = Rig.Of(guest.survivorVisualRoot);
            if (rig == null || !rig.Arms) return;
            float age = Time.time - w.placeStart;
            float on = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(age / .1f)) * (1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((age - HandsOnSeconds) / .14f)));
            float lean = Mathf.Sin(Mathf.Clamp01(age / .5f) * Mathf.PI) * 15f;
            if (rig.spine1 != null && lean > .1f)
            {
                Fresh(rig.spine1);
                Vector3 toDoor = -w.inward;
                rig.spine1.rotation = Quaternion.AngleAxis(lean, Vector3.Cross(Vector3.up, toDoor).normalized) * rig.spine1.rotation;
            }
            if (on <= .01f) return;
            Fresh(rig.upperL); Fresh(rig.lowerL); Fresh(rig.handL); Fresh(rig.upperR); Fresh(rig.lowerR); Fresh(rig.handR);
            var t = guest.transform;
            TwoBoneIK.Solve(rig.upperL, rig.lowerL, rig.handL, w.handL.position, Quaternion.identity, -t.right - t.up * .8f, on, false);
            TwoBoneIK.Solve(rig.upperR, rig.lowerR, rig.handR, w.handR.position, Quaternion.identity, t.right - t.up * .8f, on, false);
        }

        // ---------------------------------------------------------------- kicking
        private void StartKick(Wedge w)
        {
            NetworkPlayerCharacter best = null; float bestD = 5f;
            foreach (var p in NetworkPlayerCharacter.MechanicsActors)
            {
                if (p == null || !p.IsSpawned || p.Role.Value != PlayerRole.Hunter) continue;
                float d = Vector3.Distance(p.transform.position, w.door.TraversalCenter);
                if (d < bestD) { bestD = d; best = p; }
            }
            Vector3 toDoor = w.door.TraversalCenter - (best != null ? best.transform.position : w.door.TraversalCenter - w.inward);
            toDoor.y = 0f;
            _kicks.RemoveAll(k => k.wedge == w);
            _kicks.Add(new Kick
            {
                actor = best, wedge = w, start = Time.time, toDoor = toDoor.sqrMagnitude > .01f ? toDoor.normalized : -w.inward,
                final = w.door.BraceKicks.Value + 1 >= HouseEscapeRules.KicksToBreak,
            });
            KicksShown++;
        }

        private void TickKicks()
        {
            for (int i = _kicks.Count - 1; i >= 0; i--)
            {
                var k = _kicks[i];
                float age = Time.time - k.start;
                if (!k.landed && age >= HouseEscapeRules.KickWindupSeconds) { k.landed = true; Landed(k); }
                if (age > KickAnimSeconds) { _kicks.RemoveAt(i); continue; }
                PoseKick(k, age);
            }
        }

        // The foot meets the door.
        private void Landed(Kick k)
        {
            var w = k.wedge;
            Vector3 hit = w.door.TraversalCenter + w.lateral * Random.Range(-.12f, .12f); hit.y = w.floorY + .95f;
            DoorFx.Impact(hit, w.inward, k.final);
            Jolt(w, k.final ? 7f : 4.6f);
            w.kicksSeen++;
        }

        private void Jolt(Wedge w, float degrees) { w.jolt = Time.time; w.joltDegrees = degrees; }

        // Diddy's baked kick clip (Mixamo front kick) plays over his body; its foot-meets-door moment is held to the server's
        // landing time, so the wind-up is the clip's knee lift and the recovery is its leg coming back down.
        private void PoseKick(Kick k, float age)
        {
            var actor = k.actor;
            if (actor == null || !actor.IsSpawned || !actor.hunterVisualRoot || !actor.hunterVisualRoot.activeInHierarchy) return;
            var presentation = actor.GetComponent<SkeletalActionPresentation>();
            var motion = presentation ? presentation.Motion : null;
            if (motion == null) return;
            float windup = HouseEscapeRules.KickWindupSeconds;
            motion.OverlayFullBody("kick_door", 0f, 0f, out float duration, out float contact);
            if (duration <= 0f) return;
            float time = age <= windup ? age / windup * contact : contact + (age - windup) / Mathf.Max(.05f, KickAnimSeconds - windup) * (duration - contact);
            float weight = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(Mathf.Min(age / .08f, (KickAnimSeconds - age) / .14f)));
            var rig = Rig.Of(actor.hunterVisualRoot);
            if (rig != null && rig.pelvis != null) Fresh(rig.pelvis);
            motion.OverlayFullBody("kick_door", time, weight, out _, out _);
            // Square his hips up to the door (the clip kicks straight ahead of him), a visual turn only.
            if (rig != null && rig.pelvis != null)
            {
                Vector3 facing = Vector3.ProjectOnPlane(actor.hunterVisualRoot.transform.forward, Vector3.up);
                float turn = facing.sqrMagnitude > .01f ? Mathf.Clamp(Vector3.SignedAngle(facing, k.toDoor, Vector3.up), -75f, 75f) : 0f;
                rig.pelvis.rotation = Quaternion.AngleAxis(turn * weight, Vector3.up) * rig.pelvis.rotation;
            }
        }

        // ---------------------------------------------------------------- the leaf
        // The leaf rattles on its hinges after a kick, and bulges a little once it has been hit. The hinge is only touched
        // while the leaf is settled shut (DoorInteractable owns it whenever it moves).
        private void TickLeaf(Wedge w)
        {
            var hinge = w.door.hingePivot;
            if (hinge == null) return;
            if (w.leafTouched && hinge.localRotation == w.leafWritten) hinge.localRotation = w.leafBase;   // undo last frame's offset
            else if (w.leafTouched) w.leafTouched = false;                                                  // the door moved by itself: its pose is the base
            if (!w.braced || w.door.IsOpen.Value) { w.leafTouched = false; return; }
            w.leafBase = hinge.localRotation;
            float age = Time.time - w.jolt;
            float rattle = age < 0f ? 0f : w.joltDegrees * Mathf.Exp(-9f * age) * Mathf.Cos(34f * age);
            float bulge = Mathf.Min(1.6f, w.door.BraceKicks.Value * .6f);
            // Pushed into the room if the leaf opens that way (it can't go the other way past its frame: a tremble only).
            bool into = Vector3.Dot(w.door.OpenLeafCenter - w.door.TraversalCenter, w.inward) > 0f;
            float sign = Mathf.Sign(w.door.openAngleYaw) * (into ? 1f : -.3f);
            float degrees = (rattle + bulge * Mathf.Exp(-1.5f * Mathf.Max(0f, age))) * sign;
            if (Mathf.Abs(degrees) < .01f) { w.leafTouched = false; return; }
            hinge.localRotation = w.leafBase * Quaternion.Euler(0f, degrees, 0f);
            w.leafWritten = hinge.localRotation; w.leafTouched = true;
        }

        private void RestoreLeaf(Wedge w)
        {
            if (w.leafTouched && w.door.hingePivot != null && w.door.hingePivot.localRotation == w.leafWritten) w.door.hingePivot.localRotation = w.leafBase;
            w.leafTouched = false;
        }

        // ---------------------------------------------------------------- bursting open
        private void Burst(Wedge w)
        {
            BurstsShown++;
            if (w.chair == null) return;
            Vector3 mid = w.door.TraversalCenter; mid.y = w.floorY + 1f;
            DoorFx.Impact(mid, w.inward, true);
            DoorFx.Dust(mid, w.inward, 14, .9f);
            RestoreLeaf(w);
            if (w.state == ChairState.Falling) { w.velocity += w.inward * 2.2f + Vector3.up * 1.1f; w.spin *= 2f; }   // already slipping: knocked on
            else StartFall(w, w.inward * 2.7f + Vector3.up * 1.6f + w.lateral * Random.Range(-.7f, .7f), true);
        }

        // ---------------------------------------------------------------- bones: re-pose guard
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
            if (_touched.Count > 80) { var stale = new List<Transform>(); foreach (var pair in _touched) if (!pair.Key) stale.Add(pair.Key); foreach (var s in stale) _touched.Remove(s); }
        }

        // ---------------------------------------------------------------- the chair
        private Material Wood()
        {
            if (_wood != null) return _wood;
            _wood = Lit("Brace chair wood", new Color(.46f, .29f, .15f), .38f);
            return _wood;
        }

        private Material Cushion()
        {
            if (_cushion != null) return _cushion;
            _cushion = Lit("Brace chair seat", new Color(.36f, .13f, .11f), .15f);
            return _cushion;
        }

        private static Material Lit(string name, Color colour, float smoothness)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            var material = new Material(shader != null ? shader : Shader.Find("Standard")) { name = name };
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", colour);
            if (material.HasProperty("_Color")) material.SetColor("_Color", colour);
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", smoothness);
            return material;
        }

        // A kitchen chair, origin on the floor under its back legs (so it tips about them), front toward +Z, 0.98 m tall:
        // seat and cushion, four legs with side stretchers, a back of two posts, a top rail and three slats.
        private static GameObject MakeChair(Material wood, Material cushion, out Transform handL, out Transform handR)
        {
            var root = new GameObject("Brace chair") { layer = 2 };   // Ignore Raycast: never blocks a shot, a camera or a sight line
            void Part(string name, Vector3 centre, Vector3 size, Material material, Quaternion? rotation = null)
            {
                var part = GameObject.CreatePrimitive(PrimitiveType.Cube);
                part.name = name; part.layer = 2;
                Object.Destroy(part.GetComponent<Collider>());
                part.transform.SetParent(root.transform, false);
                part.transform.localPosition = centre; part.transform.localScale = size;
                if (rotation.HasValue) part.transform.localRotation = rotation.Value;
                var renderer = part.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = ShadowCastingMode.On;
            }
            const float w = .21f;   // half the seat width
            Part("Seat", new Vector3(0f, .455f, .21f), new Vector3(.44f, .04f, .44f), wood);
            Part("Cushion", new Vector3(0f, .49f, .215f), new Vector3(.39f, .035f, .39f), cushion);
            foreach (float x in new[] { -w + .02f, w - .02f })
            {
                Part("Front leg", new Vector3(x, .225f, .41f), new Vector3(.04f, .45f, .04f), wood);
                Part("Back post", new Vector3(x, .49f, .03f), new Vector3(.042f, .98f, .042f), wood);
                Part("Side stretcher", new Vector3(x, .17f, .22f), new Vector3(.025f, .025f, .36f), wood);
            }
            Part("Front stretcher", new Vector3(0f, .15f, .41f), new Vector3(.36f, .025f, .025f), wood);
            Part("Top rail", new Vector3(0f, .93f, .03f), new Vector3(.42f, .09f, .035f), wood);
            Part("Mid rail", new Vector3(0f, .56f, .03f), new Vector3(.38f, .04f, .03f), wood);
            foreach (float x in new[] { -.1f, 0f, .1f })
                Part("Slat", new Vector3(x, .74f, .03f), new Vector3(.04f, .34f, .02f), wood);
            // Where a guest's hands hold it: the top rail's two ends, from the seat side.
            handL = new GameObject("Hand L").transform; handL.SetParent(root.transform, false); handL.localPosition = new Vector3(-.15f, .95f, .075f);
            handR = new GameObject("Hand R").transform; handR.SetParent(root.transform, false); handR.localPosition = new Vector3(.15f, .95f, .075f);
            return root;
        }
    }

    /// <summary>Dust and splinters for the door and chair (presentation only; short-lived particle systems built in code).</summary>
    public static class DoorFx
    {
        private static Material _puff, _drop;

        private static Material Mat(ref Material cache, string name) => cache != null ? cache : cache = Resources.Load<Material>("Vfx/" + name);

        private static ParticleSystem NewSystem(Transform parent, string name, Material material, float duration)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var system = go.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = system.main; main.playOnAwake = false; main.loop = false; main.duration = duration; main.simulationSpace = ParticleSystemSimulationSpace.World;
            var emission = system.emission; emission.rateOverTime = 0f;
            var shape = system.shape; shape.enabled = false;
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material; renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = false; renderer.maxParticleSize = 1f;
            return system;
        }

        /// <summary>A puff of plaster dust rolling out from a point, heading <paramref name="direction"/>.</summary>
        public static void Dust(Vector3 point, Vector3 direction, int count, float size)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
            var material = Mat(ref _puff, "Vfx_Puff");
            if (material == null) return;
            var root = new GameObject("Door dust"); root.transform.position = point; Object.Destroy(root, 3f);
            var system = NewSystem(root.transform, "Dust", material, 1.4f);
            system.transform.rotation = Quaternion.LookRotation(direction.sqrMagnitude > .01f ? direction : Vector3.up);
            var main = system.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(.8f, 1.5f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(.25f, 1.1f);
            main.startSize = new ParticleSystem.MinMaxCurve(size * .5f, size);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.gravityModifier = -.04f; main.maxParticles = count;
            system.emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });
            var shape = system.shape; shape.enabled = true; shape.shapeType = ParticleSystemShapeType.Cone; shape.angle = 48f; shape.radius = .22f;
            var grow = system.sizeOverLifetime; grow.enabled = true;
            grow.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, .45f), new Keyframe(1f, 1.7f)));
            var fade = system.colorOverLifetime; fade.enabled = true;
            var gradient = new Gradient();
            var tint = new Color(.66f, .6f, .52f);
            gradient.SetKeys(new[] { new GradientColorKey(tint, 0f), new GradientColorKey(tint, 1f) },
                new[] { new GradientAlphaKey(.0f, 0f), new GradientAlphaKey(.5f, .12f), new GradientAlphaKey(.3f, .55f), new GradientAlphaKey(0f, 1f) });
            fade.color = gradient;
            system.Play();
        }

        /// <summary>A kick: dust off the leaf and the frame, and wood splinters thrown into the room.</summary>
        public static void Impact(Vector3 point, Vector3 inward, bool big)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
            Dust(point, inward, big ? 18 : 8, big ? .75f : .5f);
            Dust(point + Vector3.up * .95f, Vector3.down + inward * .3f, big ? 8 : 4, .35f);   // shaken down off the top of the frame
            var material = Mat(ref _drop, "Vfx_BloodDrop");
            if (material == null) return;
            var root = new GameObject("Door splinters"); root.transform.position = point; Object.Destroy(root, 2.5f);
            var system = NewSystem(root.transform, "Splinters", material, .9f);
            system.transform.rotation = Quaternion.LookRotation(inward);
            int count = big ? 30 : 11;
            var main = system.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(.45f, .95f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.3f, big ? 5f : 3.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(.025f, .07f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(.62f, .42f, .22f), new Color(.8f, .66f, .45f));
            main.gravityModifier = 1.1f; main.maxParticles = count;
            system.emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });
            var shape = system.shape; shape.enabled = true; shape.shapeType = ParticleSystemShapeType.Cone; shape.angle = big ? 55f : 34f; shape.radius = .12f;
            var renderer = system.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Stretch; renderer.velocityScale = .06f; renderer.lengthScale = 2.4f;
            system.Play();
        }
    }
}
