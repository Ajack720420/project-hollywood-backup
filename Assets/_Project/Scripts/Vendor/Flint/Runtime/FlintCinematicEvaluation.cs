using System;
using System.Collections.Generic;
using UnityEngine;

namespace Flint.WorldBuilder
{
    [Serializable]
    public struct FlintCinematicSample
    {
        public int shotIndex;
        public string shotId;
        public float sequenceTime;
        public float shotTime;
        public float normalizedTime;
        public Vector3 position;
        public Quaternion rotation;
        public float fieldOfView;
        public float focusDistance;
        public Vector3 subjectPosition;
        public float subjectHeight;
        public FlintCinematicTransition transition;
        public float transitionWeight;
        public float fadeOpacity;
    }

    /// <summary>Head look for one actor: the target (blended from the previous one) and the IK weight.</summary>
    public struct FlintCinematicLook
    {
        public string targetActorId;
        public string previousTargetActorId;
        // 0 looks at the previous target, 1 at the current one.
        public float targetBlend;
        public float weight;
    }

    /// <summary>Deterministic, side-effect-free camera evaluation shared by playback and editor tools.</summary>
    public static class FlintCinematicEvaluation
    {
        public static float Duration(FlintCinematicSequence sequence)
        {
            float duration = 0f;
            if (sequence?.shots == null) return duration;
            foreach (FlintCinematicShot shot in sequence.shots) duration += ShotDuration(shot);
            return duration;
        }

        public static float ShotDuration(FlintCinematicShot shot)
        {
            return shot == null ? 0f : IsFinite(shot.durationSeconds) ? Mathf.Max(0.1f, shot.durationSeconds) : 0.1f;
        }

        public static float ShotStart(FlintCinematicSequence sequence, int index)
        {
            float time = 0f;
            if (sequence?.shots == null) return time;
            for (int i = 0; i < index && i < sequence.shots.Count; i++) time += ShotDuration(sequence.shots[i]);
            return time;
        }

        public static FlintCinematicActor FindActor(FlintCinematicSequence sequence, string id)
        {
            if (string.IsNullOrEmpty(id) || sequence?.actors == null) return null;
            foreach (FlintCinematicActor actor in sequence.actors)
                if (actor != null && string.Equals(actor.id, id, StringComparison.OrdinalIgnoreCase)) return actor;
            return null;
        }

        public static bool TrySample(FlintCinematicSequence sequence, float seconds,
            out FlintCinematicSample sample, Func<string, Transform> resolveActor = null)
        {
            sample = default;
            if (sequence?.shots == null || !IsFinite(seconds)) return false;
            float clamped = Mathf.Clamp(seconds, 0f, Duration(sequence));
            float start = 0f;
            int last = -1;
            for (int i = 0; i < sequence.shots.Count; i++)
                if (sequence.shots[i] != null) last = i;
            for (int i = 0; i < sequence.shots.Count; i++)
            {
                if (sequence.shots[i] == null) continue;
                float duration = ShotDuration(sequence.shots[i]);
                // A cut boundary belongs to the incoming shot. The sequence end belongs to the final shot.
                if (clamped < start + duration || i == last)
                {
                    sample = EvaluateShot(sequence, i, Mathf.Clamp(clamped - start, 0f, duration), clamped, resolveActor);
                    return true;
                }
                start += duration;
            }
            return false;
        }

        public static FlintCinematicSample EvaluateShot(FlintCinematicSequence sequence, int index,
            float shotSeconds, float sequenceSeconds, Func<string, Transform> resolveActor = null)
        {
            FlintCinematicShot shot = sequence.shots[index];
            float duration = ShotDuration(shot);
            float normalized = Mathf.Clamp01(shotSeconds / duration);
            float t = Ease(normalized, shot.ease);
            FlintCinematicActor actor = FindActor(sequence, shot.subjectActorId);
            FlintCinematicActor partner = shot.framePartner ? FindActor(sequence, shot.partnerActorId) : null;
            float shotStart = ShotStart(sequence, index);
            // Camera paths are authored around where the subject stands when the shot starts; Move cues and bound
            // scene objects then carry the subject through the shot.
            Vector3 authoredSubject = Framed(sequence, shot, actor, partner, shotStart, null);
            Vector3 subject = Framed(sequence, shot, actor, partner, shotStart + shotSeconds, resolveActor);
            float height = actor != null ? actor.height : shot.subjectHeight;
            Vector3 aimPoint = subject + Vector3.up * height * shot.aimHeightNormalized;
            Vector3 position;
            switch (shot.motion)
            {
                case FlintCinematicMotion.Bezier:
                    float u = 1f - t;
                    position = u * u * u * shot.cameraStartPosition + 3f * u * u * t * shot.bezierControl1
                        + 3f * u * t * t * shot.bezierControl2 + t * t * t * shot.cameraEndPosition;
                    break;
                case FlintCinematicMotion.Orbit:
                    Vector3 startOffset = shot.cameraStartPosition - authoredSubject;
                    Vector3 endOffset = shot.cameraEndPosition - authoredSubject;
                    Vector3 radial = Quaternion.AngleAxis(shot.orbitDegrees * t, Vector3.up)
                        * new Vector3(startOffset.x, 0f, startOffset.z);
                    float startRadius = new Vector2(startOffset.x, startOffset.z).magnitude;
                    float endRadius = new Vector2(endOffset.x, endOffset.z).magnitude;
                    if (startRadius > 0.0001f) radial *= Mathf.Lerp(startRadius, endRadius, t) / startRadius;
                    position = authoredSubject + radial + Vector3.up * Mathf.Lerp(startOffset.y, endOffset.y, t);
                    break;
                default:
                    position = Vector3.Lerp(shot.cameraStartPosition, shot.cameraEndPosition, t);
                    break;
            }
            if (shot.followSubject) position += subject - authoredSubject;
            float fov = Mathf.Lerp(shot.fieldOfView, shot.endFieldOfView > 0f ? shot.endFieldOfView : shot.fieldOfView, t);
            Quaternion rotation = Quaternion.Slerp(Quaternion.Euler(shot.cameraStartEuler), Quaternion.Euler(shot.cameraEndEuler), t);
            if (shot.aim == FlintCinematicAim.LookAtSubject && (aimPoint - position).sqrMagnitude > 0.000001f)
            {
                float tangent = Mathf.Tan(fov * Mathf.Deg2Rad * 0.5f);
                Vector3 screenRay = new Vector3((shot.subjectViewport.x * 2f - 1f) * tangent * sequence.aspectRatio,
                    (shot.subjectViewport.y * 2f - 1f) * tangent, 1f);
                rotation = LevelAim(aimPoint - position, screenRay);
            }
            if (shot.handheld && shot.handheldStrength > 0f)
            {
                float x = (Mathf.PerlinNoise(sequenceSeconds * 4.7f, index * 3.1f) - 0.5f) * shot.handheldStrength;
                float y = (Mathf.PerlinNoise(index * 2.3f, sequenceSeconds * 3.9f) - 0.5f) * shot.handheldStrength;
                rotation *= Quaternion.Euler(x, y * 0.65f, x * 0.3f);
            }
            float transitionDuration = Mathf.Min(Mathf.Max(0f, shot.transitionSeconds), duration * 0.5f);
            float weight = transitionDuration > 0f ? Mathf.Clamp01(shotSeconds / transitionDuration) : 1f;
            float fade = shot.transition == FlintCinematicTransition.FadeToBlack ? 1f - weight : 0f;
            if (index + 1 < sequence.shots.Count)
            {
                FlintCinematicShot next = sequence.shots[index + 1];
                if (next != null && next.transition == FlintCinematicTransition.FadeToBlack)
                {
                    float fadeOut = Mathf.Min(Mathf.Max(0f, next.transitionSeconds), duration * 0.5f);
                    if (fadeOut > 0f) fade = Mathf.Max(fade, Mathf.Clamp01((shotSeconds - duration + fadeOut) / fadeOut));
                }
            }
            if (sequence.fadeOutSeconds > 0f && IsFinite(sequence.fadeOutSeconds) && IsLastShot(sequence, index))
            {
                float fadeOut = Mathf.Min(sequence.fadeOutSeconds, duration);
                fade = Mathf.Max(fade, Mathf.Clamp01((shotSeconds - duration + fadeOut) / fadeOut));
            }
            return new FlintCinematicSample
            {
                shotIndex = index, shotId = shot.id, sequenceTime = sequenceSeconds, shotTime = shotSeconds,
                normalizedTime = normalized, position = position, rotation = rotation, fieldOfView = fov,
                focusDistance = Vector3.Distance(position, aimPoint), subjectPosition = subject, subjectHeight = height,
                transition = shot.transition, transitionWeight = weight, fadeOpacity = fade
            };
        }

        /// <summary>
        /// Yaw and pitch, without roll, that send a world direction through a camera-space ray, so composed
        /// subjects never tilt the horizon. Falls back to a look rotation when the subject is nearly overhead.
        /// </summary>
        private static Quaternion LevelAim(Vector3 direction, Vector3 screenRay)
        {
            Vector3 d = direction.normalized, s = screenRay.normalized;
            float depthSquared = d.x * d.x + d.z * d.z - s.x * s.x;
            if (depthSquared <= 0.000001f)
                return Quaternion.LookRotation(direction, Vector3.up) * Quaternion.Inverse(Quaternion.LookRotation(screenRay, Vector3.up));
            float depth = Mathf.Sqrt(depthSquared);
            float yaw = Mathf.Atan2(d.x, d.z) - Mathf.Atan2(s.x, depth);
            float pitch = Mathf.Atan2(s.y, s.z) - Mathf.Atan2(d.y, depth);
            return Quaternion.Euler(pitch * Mathf.Rad2Deg, yaw * Mathf.Rad2Deg, 0f);
        }

        private static bool IsLastShot(FlintCinematicSequence sequence, int index)
        {
            for (int i = index + 1; i < sequence.shots.Count; i++)
                if (sequence.shots[i] != null) return false;
            return true;
        }

        public static void Apply(Camera camera, FlintCinematicSequence sequence, FlintCinematicSample sample)
        {
            camera.transform.SetPositionAndRotation(sample.position, sample.rotation);
            camera.orthographic = false;
            camera.usePhysicalProperties = false;
            camera.fieldOfView = sample.fieldOfView;
            camera.aspect = sequence.aspectRatio;
        }

        public static float CueTime(FlintCinematicSequence sequence, FlintCinematicCue cue)
        {
            if (cue == null) return -1f;
            if (string.IsNullOrEmpty(cue.shotId)) return cue.timeSeconds;
            float start = 0f;
            if (sequence?.shots != null)
                foreach (FlintCinematicShot shot in sequence.shots)
                {
                    if (shot != null && string.Equals(shot.id, cue.shotId, StringComparison.OrdinalIgnoreCase)) return start + cue.timeSeconds;
                    start += ShotDuration(shot);
                }
            return -1f;
        }

        /// <summary>The point a shot frames: its subject, or the subject–partner midpoint for framePartner shots.</summary>
        private static Vector3 Framed(FlintCinematicSequence sequence, FlintCinematicShot shot, FlintCinematicActor actor,
            FlintCinematicActor partner, float seconds, Func<string, Transform> resolveActor)
        {
            Vector3 position = Place(sequence, shot.subjectActorId, actor, seconds, resolveActor, shot.subjectPosition);
            if (partner != null) position = (position + Place(sequence, partner.id, partner, seconds, resolveActor, partner.position)) * 0.5f;
            return position + shot.subjectOffset;
        }

        private static Vector3 Place(FlintCinematicSequence sequence, string actorId, FlintCinematicActor actor, float seconds,
            Func<string, Transform> resolveActor, Vector3 fallback)
        {
            // An actor with Move cues follows its blocking; the player drives its scene object to that same pose.
            if (actor != null && HasBlocking(sequence, actor.id)) return ActorPosition(sequence, actor, seconds);
            Transform bound = string.IsNullOrEmpty(actorId) ? null : resolveActor?.Invoke(actorId);
            if (bound != null) return bound.position;
            return actor != null ? ActorPosition(sequence, actor, seconds) : fallback;
        }

        /// <summary>True when the sequence moves this actor with Move cues.</summary>
        public static bool HasBlocking(FlintCinematicSequence sequence, string actorId)
        {
            if (sequence?.cues == null || string.IsNullOrEmpty(actorId)) return false;
            foreach (FlintCinematicCue cue in sequence.cues)
                if (cue != null && cue.kind == FlintCinematicCueKind.Move && string.Equals(cue.actorId, actorId, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        public static Vector3 ActorPosition(FlintCinematicSequence sequence, FlintCinematicActor actor, float seconds)
        {
            ActorPose(sequence, actor, seconds, out Vector3 position, out Quaternion _);
            return position;
        }

        /// <summary>
        /// An actor's staged pose after its Move cues up to <paramref name="seconds"/>. Each move eases from the
        /// actor's pose when it starts to its destination, turning into the walk and then toward its target actor
        /// on arrival; a move with no distance turns in place. A later move interrupts an earlier one.
        /// </summary>
        public static void ActorPose(FlintCinematicSequence sequence, FlintCinematicActor actor, float seconds,
            out Vector3 position, out Quaternion rotation)
        {
            ActorPose(sequence, actor, seconds, 0, out position, out rotation);
        }

        private const int MaxFacingDepth = 2;
        [ThreadStatic] private static List<int>[] moveBuffers;

        private static void ActorPose(FlintCinematicSequence sequence, FlintCinematicActor actor, float seconds, int depth,
            out Vector3 position, out Quaternion rotation)
        {
            position = actor != null ? actor.position : Vector3.zero;
            rotation = actor != null ? Quaternion.Euler(actor.facingEuler) : Quaternion.identity;
            if (actor == null || sequence?.cues == null || !IsFinite(seconds)) return;
            if (moveBuffers == null) moveBuffers = new List<int>[MaxFacingDepth + 1];
            List<int> moves = moveBuffers[depth] ?? (moveBuffers[depth] = new List<int>());
            CollectTimed(sequence, actor.id, FlintCinematicCueKind.Move, moves);
            for (int k = 0; k < moves.Count; k++)
            {
                FlintCinematicCue move = sequence.cues[moves[k]];
                float start = CueTime(sequence, move);
                if (start > seconds) break;
                float until = seconds;
                if (k + 1 < moves.Count)
                {
                    float next = CueTime(sequence, sequence.cues[moves[k + 1]]);
                    if (next <= seconds) until = next;
                }
                ApplyMove(sequence, move, start, until, depth, ref position, ref rotation);
            }
        }

        private static void ApplyMove(FlintCinematicSequence sequence, FlintCinematicCue move, float start, float until, int depth,
            ref Vector3 position, ref Quaternion rotation)
        {
            Vector3 from = position;
            Quaternion fromRotation = rotation;
            Vector3 to = IsFinite(move.position) ? move.position : from;
            float duration = IsFinite(move.durationSeconds) ? Mathf.Max(0f, move.durationSeconds) : 0f;
            float progress = duration <= 0f ? 1f : Mathf.Clamp01((until - start) / duration);
            Vector3 travel = to - from;
            travel.y = 0f;
            bool walking = travel.sqrMagnitude > 0.0001f;
            Quaternion travelRotation = walking ? Quaternion.LookRotation(travel.normalized, Vector3.up) : fromRotation;
            Quaternion finalRotation = travelRotation;
            FlintCinematicActor target = FindActor(sequence, move.targetActorId);
            if (target != null && depth < MaxFacingDepth)
            {
                ActorPose(sequence, target, start + duration, depth + 1, out Vector3 targetPosition, out Quaternion _);
                Vector3 face = targetPosition - to;
                face.y = 0f;
                if (face.sqrMagnitude > 0.0001f) finalRotation = Quaternion.LookRotation(face.normalized, Vector3.up);
            }
            position = Vector3.Lerp(from, to, Smooth(progress));
            if (walking)
            {
                Quaternion heading = Quaternion.Slerp(fromRotation, travelRotation, Smooth(Mathf.Clamp01(progress / 0.2f)));
                rotation = Quaternion.Slerp(heading, finalRotation, Smooth(Mathf.Clamp01((progress - 0.75f) / 0.25f)));
            }
            else rotation = Quaternion.Slerp(fromRotation, finalRotation, Smooth(progress));
        }

        [ThreadStatic] private static List<int> lookBuffer;

        /// <summary>
        /// Head look for an actor from its LookAt cues: each cue blends its target in over blendSeconds (from the
        /// previous target and weight), holds for durationSeconds (0 holds), then blends out. A cue without a
        /// target releases the look.
        /// </summary>
        public static FlintCinematicLook EvaluateLook(FlintCinematicSequence sequence, string actorId, float seconds)
        {
            var look = new FlintCinematicLook();
            if (sequence?.cues == null || string.IsNullOrEmpty(actorId) || !IsFinite(seconds)) return look;
            if (lookBuffer == null) lookBuffer = new List<int>();
            CollectTimed(sequence, actorId, FlintCinematicCueKind.LookAt, lookBuffer);
            FlintCinematicCue active = null;
            float activeStart = 0f, startWeight = 0f;
            string fromTarget = string.Empty;
            foreach (int index in lookBuffer)
            {
                FlintCinematicCue cue = sequence.cues[index];
                float start = CueTime(sequence, cue);
                if (start > seconds) break;
                float weightNow = active == null ? 0f : LookWeight(active, activeStart, startWeight, start);
                fromTarget = active == null ? string.Empty
                    : string.IsNullOrEmpty(active.targetActorId) ? fromTarget : active.targetActorId;
                active = cue;
                activeStart = start;
                startWeight = weightNow;
            }
            if (active == null) return look;
            float blend = Mathf.Max(0.01f, IsFinite(active.blendSeconds) ? active.blendSeconds : 0.12f);
            float ramp = Smooth(Mathf.Clamp01((seconds - activeStart) / blend));
            look.weight = LookWeight(active, activeStart, startWeight, seconds);
            if (string.IsNullOrEmpty(active.targetActorId))
            {
                look.targetActorId = fromTarget;
                look.targetBlend = 1f;
            }
            else
            {
                look.targetActorId = active.targetActorId;
                look.previousTargetActorId = startWeight > 0f ? fromTarget : string.Empty;
                look.targetBlend = string.IsNullOrEmpty(look.previousTargetActorId) ? 1f : ramp;
            }
            return look;
        }

        private static float LookWeight(FlintCinematicCue cue, float start, float startWeight, float seconds)
        {
            float blend = Mathf.Max(0.01f, IsFinite(cue.blendSeconds) ? cue.blendSeconds : 0.12f);
            float ramp = Smooth(Mathf.Clamp01((seconds - start) / blend));
            if (string.IsNullOrEmpty(cue.targetActorId)) return startWeight * (1f - ramp);
            float weight = Mathf.Lerp(startWeight, 1f, ramp);
            float hold = IsFinite(cue.durationSeconds) ? cue.durationSeconds : 0f;
            if (hold > 0f) weight *= 1f - Smooth(Mathf.Clamp01((seconds - start - hold) / blend));
            return weight;
        }

        /// <summary>Indices of an actor's cues of one kind, ordered by resolved time then authored order.</summary>
        private static void CollectTimed(FlintCinematicSequence sequence, string actorId, FlintCinematicCueKind kind, List<int> indices)
        {
            indices.Clear();
            for (int i = 0; i < sequence.cues.Count; i++)
            {
                FlintCinematicCue cue = sequence.cues[i];
                if (cue == null || cue.kind != kind || !string.Equals(cue.actorId, actorId, StringComparison.OrdinalIgnoreCase)) continue;
                float time = CueTime(sequence, cue);
                if (!IsFinite(time) || time < 0f) continue;
                int insert = indices.Count;
                while (insert > 0 && CueTime(sequence, sequence.cues[indices[insert - 1]]) > time) insert--;
                indices.Insert(insert, i);
            }
        }

        private static float Smooth(float t) => t * t * (3f - 2f * t);

        public static float Ease(float t, FlintCinematicEase ease)
        {
            switch (ease)
            {
                case FlintCinematicEase.EaseIn: return t * t;
                case FlintCinematicEase.EaseOut: return 1f - (1f - t) * (1f - t);
                case FlintCinematicEase.EaseInOut: return t * t * (3f - 2f * t);
                default: return t;
            }
        }

        public static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        public static bool IsFinite(Vector3 value) => IsFinite(value.x) && IsFinite(value.y) && IsFinite(value.z);
    }
}
