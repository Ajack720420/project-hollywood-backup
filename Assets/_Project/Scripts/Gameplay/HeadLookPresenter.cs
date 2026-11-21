using System.Collections.Generic;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// Heads that look at things, on every peer, after the motion layers have posed the body: a guest turns to watch
    /// Diddy when he's close and in sight (not while he's invisible), Diddy keeps his eyes on the nearest guest in front
    /// of him, and your own character looks where your camera points. The turn is shared between neck and head,
    /// clamped to what a neck can do, and eased in and out, so it reads as attention rather than a snap. Presentation
    /// only: nothing here changes what anyone can see or do.
    /// </summary>
    [DefaultExecutionOrder(170)]
    public sealed class HeadLookPresenter : MonoBehaviour
    {
        public const float GuestNotice = 14f, DiddyNotice = 12f, DiddyFieldOfView = 120f;
        private const float MaxYaw = 70f, MaxPitchUp = 28f, MaxPitchDown = 38f, NeckShare = .4f, SenseSeconds = .25f;
        private const float InSeconds = .3f, OutSeconds = .5f, MaxCorrection = 80f;
        /// <summary>With the drawn body turned this far from the look, a head with nothing to watch looks along the look.</summary>
        public const float LookAlongBeyond = 15f;
        /// <summary>Fastest the head's aim swings round (degrees a second): it sweeps across the front from one shoulder to the other.</summary>
        public const float HeadSweep = 420f;

        private sealed class Look
        {
            public Transform neck, head, eyeL, eyeR, armL, armR;
            public float weight, senseAt, yaw;
            public NetworkPlayerCharacter target;
            public Vector3 point;
            public bool hasPoint;
            // The body's facing (BodyFacing), and which shoulder the head looks back over (FacingRules.ShoulderSide).
            public SkeletalActionPresentation shown;
            public int side;
            // The angle off the chest the head aims at, swept toward the wanted one (no jump when the look passes behind).
            public float aimOff;
            public bool aimSet;
            public Vector3 facingBefore, facingAfter;
        }

        private readonly Dictionary<NetworkPlayerCharacter, Look> _looks = new Dictionary<NetworkPlayerCharacter, Look>();
        private readonly List<NetworkPlayerCharacter> _gone = new List<NetworkPlayerCharacter>();
        // Bones this presenter turned last frame: if nothing re-posed one since (an animation culled off screen), start from
        // the pose it had before rather than stacking another turn on top (the same guard as DealCarryPresenter's).
        private readonly Dictionary<Transform, (Quaternion found, Quaternion wrote)> _touched = new Dictionary<Transform, (Quaternion, Quaternion)>();
        private readonly List<Transform> _thisFrame = new List<Transform>();

        /// <summary>For tests: which way (flattened) the head faced as the animation left it, and after this presenter's turn, last frame.</summary>
        public (Vector3 before, Vector3 after) Facing(NetworkPlayerCharacter actor) =>
            actor != null && _looks.TryGetValue(actor, out var look) ? (look.facingBefore, look.facingAfter) : (Vector3.zero, Vector3.zero);

        /// <summary>For tests and tools: how much a character's head is turned toward something, and by how far (degrees, + to their right).</summary>
        public bool TryGetLook(NetworkPlayerCharacter actor, out float weight, out float yaw, out NetworkPlayerCharacter target)
        {
            weight = 0f; yaw = 0f; target = null;
            if (actor == null || !_looks.TryGetValue(actor, out var look)) return false;
            weight = look.weight; yaw = look.yaw; target = look.target;
            return true;
        }

        private void LateUpdate()
        {
            var local = NetworkPlayerCharacter.LocalPlayer;
            var cam = Camera.main;
            float dt = Time.deltaTime;
            foreach (var actor in NetworkPlayerCharacter.MechanicsActors)
            {
                if (actor == null || !actor.IsSpawned) continue;
                var visual = actor.Role.Value == PlayerRole.Hunter ? actor.hunterVisualRoot : actor.survivorVisualRoot;
                if (!visual || !visual.activeInHierarchy) continue;
                var look = Find(actor, visual);
                if (look.neck == null || look.head == null) continue;

                // A clip that is doing something with the whole body (a fear reaction, an emote, a dodge, a search, a swim
                // stroke...) keeps its own head.
                bool free = actor.IsAlive.Value && !actor.IsHidden.Value && !actor.IsDealt && !actor.ActionBusy && !actor.IsVaulting &&
                    !actor.IsSeated && !actor.ShownBodyActionBusy && !actor.IsSwimming && actor.Role.Value != PlayerRole.Spectator;
                Vector3 point = default;
                bool has = free && Aim(actor, look, local, cam, out point);
                if (has)
                {
                    look.point = look.hasPoint ? Vector3.Lerp(look.point, point, 1f - Mathf.Exp(-dt * 9f)) : point;
                    look.hasPoint = true;
                }
                look.weight = Mathf.MoveTowards(look.weight, has ? 1f : 0f, dt / (has ? InSeconds : OutSeconds));
                if (look.weight <= .001f) { look.hasPoint = false; look.yaw = 0f; look.aimSet = false; continue; }
                Turn(actor, look, dt);
            }
            Remember();
            // Characters that left the match.
            _gone.Clear();
            foreach (var pair in _looks) if (pair.Key == null) _gone.Add(pair.Key);
            foreach (var actor in _gone) _looks.Remove(actor);
        }

        private Look Find(NetworkPlayerCharacter actor, GameObject visual)
        {
            if (_looks.TryGetValue(actor, out var look) && look.head && look.head.IsChildOf(visual.transform)) return look;
            look = new Look();
            foreach (var t in visual.GetComponentsInChildren<Transform>(true))
            {
                string n = t.name.ToLowerInvariant();
                if (n == "neck_01") look.neck ??= t;
                else if (n == "head") look.head ??= t;
                else if (n == "cc_base_l_eye") look.eyeL ??= t;
                else if (n == "cc_base_r_eye") look.eyeR ??= t;
                else if (n == "upperarm_l") look.armL ??= t;
                else if (n == "upperarm_r") look.armR ??= t;
            }
            _looks[actor] = look;
            return look;
        }

        // Where this character wants to look this frame, if anywhere.
        private bool Aim(NetworkPlayerCharacter actor, Look look, NetworkPlayerCharacter local, Camera cam, out Vector3 point)
        {
            point = default;
            // You: where the camera points.
            if (actor == local && actor.IsOwner && cam != null)
            {
                point = cam.transform.position + cam.transform.forward * 25f;
                look.target = null;
                return true;
            }
            if (Time.time >= look.senseAt)
            {
                look.senseAt = Time.time + SenseSeconds;
                look.target = actor.Role.Value == PlayerRole.Hunter ? NearestGuestInView(actor) : DiddyInSight(actor);
            }
            var target = look.target;
            bool noTarget = target == null || !target.IsSpawned || !target.IsAlive.Value || target.IsHidden.Value ||
                (target.Role.Value == PlayerRole.Hunter && target.IsCloaked.Value);
            if (noTarget)
            {
                // Nobody to watch, but the body runs one way while the player looks another (BodyFacing's travel stance): the
                // head looks where the player looks, the capsule's facing, which every peer has.
                if (!look.shown) look.shown = actor.GetComponent<SkeletalActionPresentation>();
                if (look.shown == null || Mathf.Abs(look.shown.BodyYawOffset) < LookAlongBeyond) return false;
                point = look.head.position + actor.transform.forward * 12f;
                return true;
            }
            Transform head = target.Role.Value == PlayerRole.Hunter
                ? (target.hunterVisualRoot ? Find(target, target.hunterVisualRoot).head : null)
                : (target.survivorVisualRoot ? Find(target, target.survivorVisualRoot).head : null);
            point = head ? head.position : target.transform.position + Vector3.up * 1.6f;
            return true;
        }

        private static NetworkPlayerCharacter DiddyInSight(NetworkPlayerCharacter guest)
        {
            foreach (var other in NetworkPlayerCharacter.MechanicsActors)
            {
                if (other == null || !other.IsSpawned || other.Role.Value != PlayerRole.Hunter || !other.IsAlive.Value || other.IsCloaked.Value) continue;
                if ((other.transform.position - guest.transform.position).sqrMagnitude > GuestNotice * GuestNotice) continue;
                if (GameplayPhysics.HasLineOfSight(guest.transform.position + Vector3.up * 1.6f, other.transform.position + Vector3.up * 1.6f, guest.transform, other.transform))
                    return other;
            }
            return null;
        }

        private static NetworkPlayerCharacter NearestGuestInView(NetworkPlayerCharacter diddy)
        {
            NetworkPlayerCharacter best = null;
            float bestDistance = DiddyNotice * DiddyNotice;
            Vector3 forward = diddy.transform.forward; forward.y = 0f;
            foreach (var other in NetworkPlayerCharacter.MechanicsActors)
            {
                if (other == null || other == diddy || !other.IsSpawned || !other.IsFreeGuest || other.IsHidden.Value) continue;
                Vector3 delta = other.transform.position - diddy.transform.position;
                float distance = delta.sqrMagnitude;
                if (distance > bestDistance) continue;
                delta.y = 0f;
                if (delta.sqrMagnitude > .01f && Vector3.Angle(forward, delta) > DiddyFieldOfView * .5f) continue;
                if (!GameplayPhysics.HasLineOfSight(diddy.transform.position + Vector3.up * 1.7f, other.transform.position + Vector3.up * 1.5f, diddy.transform, other.transform)) continue;
                best = other; bestDistance = distance;
            }
            return best;
        }

        // Which way the head faces right now, flattened, as the animation left it. A rig with eyes (the CC4 guests) says so
        // exactly: square to the line across the eyes. Without eyes (Diddy's rig) the chest's facing stands in. (Only the
        // heading is read this way; a facing built from the neck-to-eyes line tilts with the neck and read 18 degrees low.)
        private static Vector3 HeadHeading(Look look, Vector3 chest)
        {
            if (!look.eyeL || !look.eyeR) return chest;
            Vector3 facing = Vector3.Cross(look.eyeR.position - look.eyeL.position, Vector3.up);
            facing.y = 0f;
            return facing.sqrMagnitude > 1e-8f ? facing.normalized : chest;
        }

        // Which way the chest faces, flattened, from the upper arms (the root's facing is no use when a clip turns the whole
        // body by more than 100 degrees, as the guests' cower does).
        private static Vector3 ChestFacing(Look look, NetworkPlayerCharacter actor)
        {
            Vector3 fallback = actor.transform.forward; fallback.y = 0f;
            if (look.armL && look.armR)
            {
                Vector3 chest = Vector3.Cross(look.armR.position - look.armL.position, Vector3.up);
                chest.y = 0f;
                if (chest.sqrMagnitude > 1e-6f) return chest.normalized;
            }
            return fallback.sqrMagnitude > 1e-6f ? fallback.normalized : Vector3.forward;
        }

        // Turn neck and head toward the point. The heading is aimed within a neck's range of the chest; the correction from
        // the clip's own heading is capped (a clip that already has the head turned away isn't wrenched round); the neck takes
        // its share first and the head then finishes from wherever the neck left it, so the heading lands where it was aimed.
        // Up and down, the target's height is added to the clip's own tilt (nobody's chin snaps level).
        private void Turn(NetworkPlayerCharacter actor, Look look, float dt)
        {
            Fresh(look.neck); Fresh(look.head);
            Vector3 chest = ChestFacing(look, actor);
            Vector3 toward = look.point - look.head.position;
            Vector3 flat = new Vector3(toward.x, 0f, toward.z);
            if (flat.sqrMagnitude < .01f) return;
            // Looking back past straight behind, the head stays over the shoulder it was on (no flip from one to the other).
            float off = FacingRules.ShoulderSide(Vector3.SignedAngle(chest, flat, Vector3.up), ref look.side);
            look.aimOff = look.aimSet ? Mathf.MoveTowards(look.aimOff, off, HeadSweep * dt) : off;
            look.aimSet = true; off = look.aimOff;
            Vector3 aim = Quaternion.AngleAxis(Mathf.Clamp(off, -MaxYaw, MaxYaw), Vector3.up) * chest;
            float tilt = Mathf.Clamp(-Mathf.Atan2(toward.y, flat.magnitude) * Mathf.Rad2Deg, -MaxPitchUp, MaxPitchDown);
            // Past the clamp the turn eases off rather than holding at the stop (someone right behind you isn't stared at).
            float weight = look.weight * Mathf.Max(Mathf.InverseLerp(MaxYaw + 40f, MaxYaw, Mathf.Abs(off)), .25f);

            Vector3 current = HeadHeading(look, chest);
            // When the clip holds the head well away from the chest it means it (looking round at something, ducking): back off.
            weight *= Mathf.InverseLerp(95f, 60f, Vector3.Angle(current, chest));
            if (weight <= .001f) { look.yaw = 0f; return; }
            float turn = Mathf.Clamp(Vector3.SignedAngle(current, aim, Vector3.up), -MaxCorrection, MaxCorrection) * weight;
            Vector3 target = Quaternion.AngleAxis(turn, Vector3.up) * current;
            look.yaw = turn; look.facingBefore = current;

            Vector3 across = look.eyeL && look.eyeR ? (look.eyeR.position - look.eyeL.position).normalized : Vector3.Cross(Vector3.up, current);
            look.neck.rotation = Quaternion.AngleAxis(tilt * weight * NeckShare, across) * Quaternion.AngleAxis(turn * NeckShare, Vector3.up) * look.neck.rotation;
            float rest = Vector3.SignedAngle(HeadHeading(look, chest), target, Vector3.up);
            across = look.eyeL && look.eyeR ? (look.eyeR.position - look.eyeL.position).normalized : across;
            look.head.rotation = Quaternion.AngleAxis(tilt * weight * (1f - NeckShare), across) * Quaternion.AngleAxis(rest, Vector3.up) * look.head.rotation;
            look.facingAfter = HeadHeading(look, chest);
        }

        private static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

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
    }
}
