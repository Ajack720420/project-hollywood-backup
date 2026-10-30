using ProjectHollywood.Gameplay;
using UnityEngine;

namespace ProjectHollywood.Player
{
    /// <summary>
    /// A cosmetic physics ragdoll for a character's visual rig. The rig's bones are given rigidbodies and joints and flop,
    /// slide and tumble on the real level geometry while:
    ///   Slip   - a guest is slipped on baby oil (the knockdown body action), with their own running speed as the shove;
    ///   Launch - a guest is thrown by a hit (the launch knockdown: the capsule flies on the host and the body goes with it);
    ///   Pull   - the oil gun drags a guest to Diddy (the body is hauled along on its back by the capsule);
    ///   Stun   - a bat, spatula, air horn or the Feds' taser hits Diddy: he is thrown back and flops for a moment.
    /// When it is over the physics is dropped and the bones blend back onto the baked pose. Nothing here touches the
    /// replicated capsule or any gameplay state, so every machine plays its own tumble. While it runs the visual root is
    /// lifted off the capsule (so a flying capsule does not drag the bodies about) and a soft spring keeps the pelvis
    /// within a few metres of it; the root goes back when the fall is over.
    /// </summary>
    public sealed class BodyRagdoll
    {
        public enum Kind { None, Slip, Launch, Pull, Stun }

        // The bones that get a body, with the world-space size of their capsule (radius, mass); the child bone gives the length.
        private static readonly (string bone, string child, float radius, float mass, float swing, float twist)[] Parts =
        {
            ("pelvis", "spine_01", .13f, 9f, 0f, 0f),
            ("spine_01", "head", .14f, 10f, 35f, 25f),
            ("head", null, .1f, 4f, 45f, 35f),
            ("upperarm_l", "lowerarm_l", .055f, 2f, 85f, 45f), ("lowerarm_l", "hand_l", .045f, 1.4f, 70f, 10f),
            ("upperarm_r", "lowerarm_r", .055f, 2f, 85f, 45f), ("lowerarm_r", "hand_r", .045f, 1.4f, 70f, 10f),
            ("thigh_l", "calf_l", .08f, 5f, 80f, 30f), ("calf_l", "foot_l", .06f, 3f, 70f, 5f),
            ("thigh_r", "calf_r", .08f, 5f, 80f, 30f), ("calf_r", "foot_r", .06f, 3f, 70f, 5f),
        };

        public const float BlendSeconds = .45f, MaxShove = 12f, StunRagdollSeconds = 1.6f;
        /// <summary>The get-up blend grows with how far the body lies from the capsule, so it slides back instead of snapping.</summary>
        public const float BlendPerMetre = .25f, MaxBlendSeconds = 1f;
        /// <summary>World gravity is Unity's -9.81, but the characters fall at the game's -22: bodies get the difference, so a
        /// thrown guest drops with the capsule instead of floating above it.</summary>
        public const float ExtraGravity = 9f;
        /// <summary>Ragdoll colliders sit on Ignore Raycast: once the rig is lifted off the capsule they no longer count as the
        /// character's, and the game's sight lines, camera, shots and ground probes skip that layer.</summary>
        public const int RagdollLayer = 2;

        private readonly NetworkPlayerCharacter _actor;
        private Transform _root, _rootParent;
        private Vector3 _rootLocalPosition, _rootLocalScale; private Quaternion _rootLocalRotation;
        private Rigidbody[] _bodies;
        private Transform[] _bones;
        private Quaternion[] _fromRotation;
        private Vector3 _fromPelvis; private Quaternion _fromPelvisRotation; private int[] _boneLayers; private float _blendSeconds = BlendSeconds;
        private Vector3 _lastPosition, _velocity, _instant; private bool _hasLast;
        private float _blendLeft;
        private double _handledKey = -1;   // the fall (by its start) the ragdoll has already played
        private bool _wasStunned, _wasPulled; private float _stunStart = -99f, _pullStart = -99f;

        /// <summary>True while the physics owns the pose.</summary>
        public bool Active { get; private set; }
        public Kind Current { get; private set; }
        public bool Blending => _blendLeft > 0f;
        public int Bodies => _bodies == null ? 0 : _bodies.Length;
        /// <summary>How far the pelvis has fallen and slid from where the fall started (metres). For tests.</summary>
        public float Travelled { get; private set; }
        /// <summary>The farthest the pelvis got from the capsule during the last fall (metres). For tests.</summary>
        public float MaxFromCapsule { get; private set; }
        public int Falls { get; private set; }
        public Kind LastKind { get; private set; }
        /// <summary>Diagnostics of the last fall, for tests and review captures: how far the pelvis lay from where the get-up
        /// starts (the blend has to cover it), the fastest any body moved (a joint blowing up shows here), and the pelvis's
        /// highest point above the capsule's feet.</summary>
        public float PopDistance { get; private set; }
        public float MaxBodySpeed { get; private set; }
        public float MaxPelvisHeight { get; private set; }
        private Vector3 _pelvisAtStart;

        public BodyRagdoll(NetworkPlayerCharacter actor) { _actor = actor; }

        // PH_NO_RAGDOLL=1 switches the ragdoll off (for telling whether it is behind a misbehaving test or capture).
        private static readonly bool Disabled = System.Environment.GetEnvironmentVariable("PH_NO_RAGDOLL") == "1";

        /// <summary>Called once a frame before the motion layer. Returns true while the ragdoll poses the rig, so the baked
        /// layers stay off it.</summary>
        public bool Tick(GameObject rigRoot, float dt)
        {
            if (!rigRoot || Disabled) return false;
            Vector3 p = _actor.transform.position;
            if (_hasLast && dt > 1e-5f)
            {
                Vector3 v = (p - _lastPosition) / dt;
                _instant = v.magnitude > 24f ? Vector3.zero : v;
                _velocity = v.magnitude > 24f ? Vector3.zero : Vector3.Lerp(_velocity, v, 1f - Mathf.Exp(-12f * dt));   // a teleport is not a run
            }
            _lastPosition = p; _hasLast = true;

            bool stunned = _actor.IsStunned.Value, pulled = _actor.IsOilSliding.Value;
            if (stunned && !_wasStunned) _stunStart = Time.time;
            if (pulled && !_wasPulled) _pullStart = Time.time;
            _wasStunned = stunned; _wasPulled = pulled;

            var kind = Kind.None; double key = 0;
            bool survivorRig = _actor.Role.Value == Networking.PlayerRole.Survivor && rigRoot == _actor.survivorVisualRoot;
            bool hunterRig = _actor.Role.Value == Networking.PlayerRole.Hunter && rigRoot == _actor.hunterVisualRoot;
            // Never while a carry ties two bodies together (the guest's rig hangs off Diddy's): the 360 Deal's presenter owns them.
            if (survivorRig && _actor.IsAlive.Value && !_actor.IsDealt)
            {
                if (_actor.IsKnockedDown)
                {
                    byte variant = _actor.BodyAction.Value.variant;
                    var phase = MechanicsRules.Knockdown(variant, _actor.BodyActionElapsed, out _);
                    if (phase == MechanicsRules.KnockdownPhase.Falling || phase == MechanicsRules.KnockdownPhase.Down)
                    { kind = variant == MechanicsRules.LaunchKnockdown ? Kind.Launch : Kind.Slip; key = _actor.BodyAction.Value.started; }
                }
                else if (pulled) { kind = Kind.Pull; key = _pullStart; }
            }
            else if (hunterRig && stunned && !_actor.IsCarryingGuest && Time.time - _stunStart < StunRagdollSeconds) { kind = Kind.Stun; key = _stunStart; }

            // A fall that is still blending back (or whose bodies are waiting to go) holds the next one off.
            if (!Active && kind != Kind.None && !Blending && key != _handledKey) Begin(rigRoot, kind, key);
            else if (Active && (kind != Current || rigRoot.transform != _root)) End();
            if (Active) TrackFromCapsule();
            return Active;
        }

        /// <summary>Called right after the motion layer has posed the rig: eases the bones from where the ragdoll left them.</summary>
        public void BlendBack(float dt)
        {
            if (_blendLeft <= 0f || _bones == null) return;
            if (_blendLeft >= _blendSeconds - 1e-4f && _bones[0])
            {
                // First blend frame: the animation has just posed the rig on the capsule. How far is that from the body?
                PopDistance = Vector3.Distance(_bones[0].position, _fromPelvis);
                _blendSeconds = _blendLeft = Mathf.Min(MaxBlendSeconds, BlendSeconds + PopDistance * BlendPerMetre);
            }
            _blendLeft = Mathf.Max(0f, _blendLeft - dt);
            float t = 1f - _blendLeft / _blendSeconds, w = 1f - Mathf.SmoothStep(0f, 1f, t);
            for (int i = 1; i < _bones.Length; i++)
                if (_bones[i]) _bones[i].localRotation = Quaternion.Slerp(_bones[i].localRotation, _fromRotation[i], w);
            // The pelvis in world space: the root went back onto the capsule, which may have turned meanwhile (an oil pull).
            if (_bones[0]) { _bones[0].position = Vector3.Lerp(_bones[0].position, _fromPelvis, w); _bones[0].rotation = Quaternion.Slerp(_bones[0].rotation, _fromPelvisRotation, w); }
            if (_blendLeft <= 0f) Release();
        }

        // ---------------------------------------------------------------- the fall

        private void TrackFromCapsule()
        {
            if (_bodies == null || !_bodies[0]) return;
            Vector3 d = _bodies[0].position - (_actor.transform.position + Vector3.up * .9f); d.y = 0;
            MaxFromCapsule = Mathf.Max(MaxFromCapsule, d.magnitude);
            MaxPelvisHeight = Mathf.Max(MaxPelvisHeight, _bodies[0].position.y - _actor.transform.position.y);
            foreach (var body in _bodies) if (body) MaxBodySpeed = Mathf.Max(MaxBodySpeed, body.linearVelocity.magnitude);
        }

        private void Begin(GameObject rigRoot, Kind kind, double key)
        {
            _root = rigRoot.transform; _handledKey = key; Current = LastKind = kind; MaxFromCapsule = MaxBodySpeed = MaxPelvisHeight = PopDistance = 0f;
            if (!Build(kind)) { _root = null; Current = Kind.None; return; }
            // Lift the rig off the capsule: it keeps its place in the world and the bodies move on their own.
            _rootParent = _root.parent; _rootLocalPosition = _root.localPosition; _rootLocalRotation = _root.localRotation; _rootLocalScale = _root.localScale;
            _root.SetParent(null, true);
            // Anything else that animates these bones (Diddy's recovered legacy clips) would pin the bodies: paused meanwhile.
            _paused.Clear();
            foreach (var b in _root.GetComponentsInChildren<Behaviour>(true))
                if ((b is Animation || b is Animator || b is RecoveredCharacterAnimation) && b.enabled) { b.enabled = false; _paused.Add(b); }
            Active = true; _blendLeft = 0f; Falls++;
            Vector3 planar = new Vector3(_velocity.x, 0f, _velocity.z);
            Vector3 heading = planar.sqrMagnitude > 1f ? planar.normalized : Vector3.ProjectOnPlane(_actor.transform.forward, Vector3.up).normalized;
            Vector3 shove, tip;
            if (kind == Kind.Stun)
            {
                // Thrown backwards off the blow: head over heels.
                shove = -heading * 5.5f + Vector3.up * 3.4f;
                tip = Vector3.Cross(Vector3.up, heading) * 5.5f;
            }
            else if (kind == Kind.Pull)
            {
                // Dragged along on his back by the oil gun, feet first.
                shove = Vector3.ClampMagnitude(_velocity, MaxShove) + Vector3.up * .5f;
                tip = -Vector3.Cross(Vector3.up, heading) * 3f;
            }
            else
            {
                if (kind == Kind.Launch)
                {
                    // The throw is already under way: start the body at the capsule's own speed, not the smoothed one.
                    Vector3 flight = _instant.sqrMagnitude > _velocity.sqrMagnitude ? _instant : _velocity;
                    shove = Vector3.ClampMagnitude(flight, MaxShove); planar = new Vector3(flight.x, 0f, flight.z); if (planar.sqrMagnitude > 1f) heading = planar.normalized;
                }
                else shove = Vector3.ClampMagnitude(planar * 1.15f, MaxShove) + Vector3.up * 2.2f;
                // Feet out from under them: the whole body pitches backwards about the way they were going.
                tip = -Vector3.Cross(Vector3.up, heading) * Mathf.Lerp(3.5f, 7f, Mathf.Clamp01(planar.magnitude / 6f));
            }
            var random = new System.Random((int)(key * 1000.0) ^ 0x5bd1e995);
            foreach (var body in _bodies)
            {
                body.isKinematic = false; body.useGravity = true;
                body.linearVelocity = shove;
                body.angularVelocity = tip + new Vector3((float)random.NextDouble() - .5f, (float)random.NextDouble() - .5f, (float)random.NextDouble() - .5f) * 5f;
            }
            var tether = _bodies[0].gameObject.AddComponent<RagdollTether>();
            tether.body = _bodies[0]; tether.all = _bodies; tether.anchor = _actor.transform;
            // A thrown or dragged body is hauled along by the capsule (it matches its velocity and is held close); a slip or a
            // stun only keeps the body from straying too far.
            tether.follow = kind == Kind.Pull || kind == Kind.Launch || kind == Kind.Slip;
            tether.radius = kind == Kind.Pull ? .5f : kind == Kind.Launch || kind == Kind.Slip ? .9f : 3.5f;
            tether.stiffness = tether.follow ? 150f : 45f; tether.damping = tether.follow ? 12f : 6f;
            _pelvisAtStart = _bodies[0].position;
        }

        private void End()
        {
            Active = false; Current = Kind.None;
            if (_bodies == null) return;
            Travelled = Vector3.Distance(_bodies[0].position, _pelvisAtStart);
            // Remember where the physics left every bone, drop the bodies, put the rig back on the capsule, and blend onto
            // the animation from there.
            _fromRotation = new Quaternion[_bones.Length];
            for (int i = 0; i < _bones.Length; i++) _fromRotation[i] = _bones[i].localRotation;
            _fromPelvis = _bones[0].position; _fromPelvisRotation = _bones[0].rotation;
            foreach (var body in _bodies) { body.linearVelocity = Vector3.zero; body.isKinematic = true; }
            foreach (var body in _bodies) { var c = body.GetComponent<Collider>(); if (c) c.enabled = false; }
            var tether = _bodies[0].GetComponent<RagdollTether>(); if (tether) Object.Destroy(tether);
            RestoreRoot();
            _blendSeconds = _blendLeft = BlendSeconds;
        }

        private readonly System.Collections.Generic.List<Behaviour> _paused = new System.Collections.Generic.List<Behaviour>();

        private void RestoreRoot()
        {
            foreach (var b in _paused) if (b) b.enabled = true;
            _paused.Clear();
            if (!_root || !_rootParent) return;
            _root.SetParent(_rootParent, false);
            _root.localPosition = _rootLocalPosition; _root.localRotation = _rootLocalRotation; _root.localScale = _rootLocalScale;
        }

        // The bodies are gone for good (the blend is over, or the fall was cut short).
        private void Release()
        {
            if (_bodies != null)
            {
                foreach (var body in _bodies)
                {
                    if (!body) continue;
                    var tether = body.GetComponent<RagdollTether>(); if (tether) Object.Destroy(tether);
                    var joint = body.GetComponent<CharacterJoint>(); if (joint) Object.Destroy(joint);
                    var collider = body.GetComponent<Collider>(); if (collider) Object.Destroy(collider);
                    Object.Destroy(body);
                }
            }
            if (_bones != null && _boneLayers != null)
                for (int i = 0; i < _bones.Length; i++) if (_bones[i]) _bones[i].gameObject.layer = _boneLayers[i];
            _bodies = null; _bones = null; _boneLayers = null; _blendLeft = 0f;
        }

        /// <summary>The character was switched off mid-fall: put the rig back on it and clean up.</summary>
        public void Abort()
        {
            if (Active) { Active = false; Current = Kind.None; RestoreRoot(); }
            Release();
        }

        /// <summary>The character is going away: a rig still lifted off it would be left behind in the scene.</summary>
        public void Dispose()
        {
            if (Active && _root && _root.parent == null) { Object.Destroy(_root.gameObject); Active = false; }
            else Abort();
        }

        // ---------------------------------------------------------------- building the bodies

        private bool Build(Kind kind)
        {
            Release();
            var byName = new System.Collections.Generic.Dictionary<string, Transform>();
            // Only this rig's own bones: another character's rig can hang under it (a carried guest), with the same bone names.
            var foreign = new System.Collections.Generic.HashSet<Transform>();
            foreach (var other in Object.FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None))
                if (other != _actor) { if (other.survivorVisualRoot) foreign.Add(other.survivorVisualRoot.transform); if (other.hunterVisualRoot) foreign.Add(other.hunterVisualRoot.transform); }
            bool Own(Transform t) { for (var up = t; up && up != _root; up = up.parent) if (foreign.Contains(up)) return false; return true; }
            foreach (var t in _root.GetComponentsInChildren<Transform>(true)) if (!byName.ContainsKey(t.name) && Own(t)) byName[t.name] = t;
            // Bodies never collide with any character's own colliders (capsules, hit boxes): a body in the way must not stop
            // a player or trap Diddy, and the game moves the capsules, not the bodies.
            var own = new System.Collections.Generic.List<Collider>();
            foreach (var character in Object.FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None))
                own.AddRange(character.GetComponentsInChildren<Collider>(true));
            var bodies = new System.Collections.Generic.List<Rigidbody>(); var bones = new System.Collections.Generic.List<Transform>();
            foreach (var part in Parts)
            {
                if (!byName.TryGetValue(part.bone, out var bone)) return Fail("missing bone " + part.bone);
                Vector3 toChild = part.child != null && byName.TryGetValue(part.child, out var child) ? bone.InverseTransformPoint(child.position) : Vector3.up * .18f / Mathf.Max(.01f, bone.lossyScale.y);
                var body = bone.gameObject.AddComponent<Rigidbody>();
                body.mass = part.mass; body.linearDamping = .05f; body.angularDamping = .6f; body.maxDepenetrationVelocity = 3f;
                body.collisionDetectionMode = CollisionDetectionMode.Continuous;
                body.interpolation = RigidbodyInterpolation.None;
                var capsule = bone.gameObject.AddComponent<CapsuleCollider>();
                int axis = Mathf.Abs(toChild.x) > Mathf.Abs(toChild.y) && Mathf.Abs(toChild.x) > Mathf.Abs(toChild.z) ? 0 : Mathf.Abs(toChild.y) > Mathf.Abs(toChild.z) ? 1 : 2;
                capsule.direction = axis; capsule.center = toChild * .5f;
                float scale = Mathf.Max(.0001f, bone.lossyScale.x);
                capsule.radius = part.radius / scale; capsule.height = Mathf.Max(toChild.magnitude, capsule.radius * 2.1f);
                capsule.sharedMaterial = kind == Kind.Pull || kind == Kind.Slip ? Slippery : Floor;
                foreach (var other in own) if (other && other != capsule) Physics.IgnoreCollision(capsule, other);
                bodies.Add(body); bones.Add(bone);
            }
            // Joints: each body hangs off its nearest body ancestor.
            for (int i = 1; i < bodies.Count; i++)
            {
                Rigidbody parent = null;
                for (var up = bones[i].parent; up && !parent; up = up.parent) parent = up.GetComponent<Rigidbody>();
                if (!parent) return Fail("no parent body for " + bones[i].name);
                var joint = bodies[i].gameObject.AddComponent<CharacterJoint>();
                joint.connectedBody = parent; joint.enableProjection = true; joint.enablePreprocessing = false;
                joint.autoConfigureConnectedAnchor = true;
                var (_, _, _, _, swing, twist) = Parts[i];
                joint.lowTwistLimit = new SoftJointLimit { limit = -twist }; joint.highTwistLimit = new SoftJointLimit { limit = twist };
                joint.swing1Limit = new SoftJointLimit { limit = swing }; joint.swing2Limit = new SoftJointLimit { limit = swing * .7f };
                var capsule = bodies[i].GetComponent<CapsuleCollider>();
                joint.axis = capsule.direction == 0 ? Vector3.right : capsule.direction == 1 ? Vector3.up : Vector3.forward;
                joint.swingAxis = capsule.direction == 0 ? Vector3.up : Vector3.right;
            }
            // Bodies that hang off each other mustn't collide with their parent.
            for (int i = 1; i < bodies.Count; i++) Physics.IgnoreCollision(bodies[i].GetComponent<Collider>(), bodies[i].GetComponent<CharacterJoint>().connectedBody.GetComponent<Collider>());
            _bodies = bodies.ToArray(); _bones = bones.ToArray();
            _boneLayers = new int[_bones.Length];
            for (int i = 0; i < _bones.Length; i++) { _boneLayers[i] = _bones[i].gameObject.layer; _bones[i].gameObject.layer = RagdollLayer; }
            return true;
        }

        private bool Fail(string why)
        {
            Debug.LogWarning("[BodyRagdoll] " + why);
            // Strip whatever was added so far.
            if (_root)
                foreach (var t in _root.GetComponentsInChildren<Transform>(true))
                {
                    var j = t.GetComponent<CharacterJoint>(); if (j) Object.Destroy(j);
                    var c = t.GetComponent<CapsuleCollider>(); if (c) Object.Destroy(c);
                    var r = t.GetComponent<Rigidbody>(); if (r) Object.Destroy(r);
                }
            return false;
        }

        // Oil-slick friction: bodies slide a long way before they stop. Anything else is a bit grippier, so a thrown body
        // doesn't skate off across the street.
        private static PhysicsMaterial _slippery, _floor;
        private static PhysicsMaterial Slippery => _slippery ? _slippery : _slippery = new PhysicsMaterial("Ragdoll oil")
        { dynamicFriction = .1f, staticFriction = .15f, bounciness = .2f, frictionCombine = PhysicsMaterialCombine.Minimum, bounceCombine = PhysicsMaterialCombine.Maximum };
        private static PhysicsMaterial Floor => _floor ? _floor : _floor = new PhysicsMaterial("Ragdoll floor")
        { dynamicFriction = .35f, staticFriction = .5f, bounciness = .3f, frictionCombine = PhysicsMaterialCombine.Average, bounceCombine = PhysicsMaterialCombine.Maximum };

        /// <summary>Keeps the pelvis within a few metres of the capsule (the host's truth) with a soft spring: past the radius
        /// it is pulled back, and its sideways speed is damped.</summary>
        private sealed class RagdollTether : MonoBehaviour
        {
            public Rigidbody body; public Rigidbody[] all; public Transform anchor; public float radius = 2.4f, stiffness = 45f, damping = 6f;
            public bool follow;
            private float _nextSlam; private Vector3 _lastAnchor, _capsuleVelocity; private bool _hasAnchor;

            // A hard landing: the body hits the ground with a flat slap, louder the harder it comes down.
            private void OnCollisionEnter(Collision collision)
            {
                float speed = collision.relativeVelocity.magnitude;
                if (speed < 3.5f || Time.time < _nextSlam) return;
                _nextSlam = Time.time + .3f;
                ProjectHollywood.Audio.AudioManager.Instance?.Play3D(ProjectHollywood.Audio.SoundCue.BodySlam, transform.position, 30f, Mathf.Clamp(speed / 8f, .5f, 1.6f));
            }
            private void FixedUpdate()
            {
                if (!body || !anchor) return;
                if (all != null) foreach (var b in all) if (b) b.AddForce(Vector3.down * ExtraGravity, ForceMode.Acceleration);
                // The capsule's speed, smoothed: on a client it moves in Update, so single physics steps see it jump and stop.
                Vector3 step = _hasAnchor ? (anchor.position - _lastAnchor) / Time.fixedDeltaTime : Vector3.zero;
                _capsuleVelocity = _hasAnchor ? Vector3.Lerp(_capsuleVelocity, step, .35f) : Vector3.zero;
                Vector3 capsuleVelocity = _capsuleVelocity;
                _lastAnchor = anchor.position; _hasAnchor = true;
                Vector3 d = anchor.position + Vector3.up * .9f - body.position; d.y = 0f;
                float dist = d.magnitude, over = dist - radius;
                if (follow)
                {
                    // Hauled along: its sideways speed is pulled to the capsule's, and it is hauled in when it strays.
                    Vector3 relative = capsuleVelocity - body.linearVelocity; relative.y = 0f;
                    Vector3 haul = relative * damping;
                    if (over > 0f) haul += d / dist * (over * stiffness);
                    body.AddForce(haul, ForceMode.Acceleration);
                    return;
                }
                if (over <= 0f) return;
                Vector3 pull = d / dist;
                Vector3 sideways = body.linearVelocity; sideways.y = 0f;
                body.AddForce(pull * (over * stiffness) - sideways * (damping * Mathf.Clamp01(over)), ForceMode.Acceleration);
            }
        }
    }
}
