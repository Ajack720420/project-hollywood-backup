using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SlopCreator.Characters
{
    /// <summary>
    /// Where skin decals go: named spots laid out from the body's own bones in the bind pose (so they land right on both
    /// bodies and after any re-export), as flat projections (face, chest, back, hands) or wrapped around a limb (neck, arms,
    /// legs). "right" and "left" are the character's.
    /// </summary>
    public static class DecalPlacements
    {
        public enum Wrap { Flat, AroundUp, AroundRight }

        /// <summary>Which side of the character shows the spot (the creator turns the camera there).</summary>
        public enum View { Face, FaceRight, FaceLeft, Neck, NeckRight, NeckLeft, Nape, Front, Back, ArmRight, ArmLeft, Legs }

        public const string Face = "face", NeckArea = "neck", Torso = "torso", Arms = "arms", Legs = "legs";

        /// <summary>One projection (body frame, meters). Seen from outside, the art's right and up run along these axes.</summary>
        public struct Frame
        {
            public Vector3 center, right, up, normal;
            public Wrap wrap;
            /// <summary>Wrapped: the limb's radius. Flat: how far the skin is from the center along the normal.</summary>
            public float radius;
            /// <summary>Mirror the art (the other eye's crow's feet).</summary>
            public bool mirror;
        }

        public sealed class Placement
        {
            public readonly string id, label, area;
            public readonly View view;
            readonly Func<Anchors, Frame[]> _frames;

            public Placement(string id, string label, string area, View view, Func<Anchors, Frame[]> frames)
            {
                this.id = id;
                this.label = label;
                this.area = area;
                this.view = view;
                _frames = frames;
            }

            public Frame[] Frames(BodyBind body) => _frames(new Anchors(body));
        }

        /// <summary>Bone positions and helpers the placements are written with.</summary>
        public sealed class Anchors
        {
            public readonly BodyBind b;
            public readonly Vector3 eyeR, eyeL, eyes;
            /// <summary>Distance between the pupils: the face's own unit.</summary>
            public readonly float e;

            public Anchors(BodyBind body)
            {
                b = body;
                eyeR = b.Bone("RightEye");
                eyeL = b.Bone("LeftEye");
                eyes = (eyeR + eyeL) * 0.5f;
                e = Mathf.Abs(eyeR.x - eyeL.x);
            }

            /// <summary>Flat projection along -normal. <paramref name="up"/> is straightened onto its plane.</summary>
            public Frame Flat(Vector3 center, Vector3 normal, Vector3 up, bool mirror = false)
            {
                normal.Normalize();
                up = (up - normal * Vector3.Dot(up, normal)).normalized;
                var f = new Frame { center = center, normal = normal, up = up, right = Vector3.Cross(normal, up), wrap = Wrap.Flat, mirror = mirror };
                f.radius = SurfaceDepth(f);
                return f;
            }

            /// <summary>Wrapped around a limb that hangs from -> to; <paramref name="t"/> is the spot along it. Text runs along the limb,
            /// or across it (its top toward the body).</summary>
            public Frame Limb(Vector3 from, Vector3 to, float t, Vector3 facing, bool textAlongLimb)
            {
                var axis = (to - from).normalized;
                var normal = (facing - axis * Vector3.Dot(facing, axis)).normalized;
                var f = new Frame { center = Vector3.Lerp(from, to, t), normal = normal };
                if (textAlongLimb)
                {
                    f.right = axis;
                    f.up = Vector3.Cross(axis, normal);
                    f.wrap = Wrap.AroundRight;
                }
                else
                {
                    f.up = -axis;
                    f.right = Vector3.Cross(normal, f.up);
                    f.wrap = Wrap.AroundUp;
                }
                f.radius = LimbRadius(f.center, axis, normal);
                return f;
            }

            /// <summary>The limb's own thickness toward <paramref name="normal"/>.</summary>
            float LimbRadius(Vector3 center, Vector3 axis, Vector3 normal)
            {
                float sum = 0f;
                int n = 0;
                for (float slab = 0.015f; slab < 0.1f && n < 3; slab *= 2f) // (wider where the mesh is coarse)
                {
                    sum = 0f;
                    n = 0;
                    foreach (var p in b.Vertices)
                    {
                        var d = p - center;
                        float t = Vector3.Dot(d, axis);
                        if (Mathf.Abs(t) > slab) continue;
                        var r = d - axis * t;
                        float len = r.magnitude;
                        if (len < 0.015f || len > 0.16f || Vector3.Dot(r, normal) < 0.6f * len) continue;
                        sum += len;
                        n++;
                    }
                }
                return n > 0 ? Mathf.Max(0.02f, sum / n) : 0.05f;
            }

            /// <summary>Height of the outermost skin over the frame's plane, near the middle of the decal.</summary>
            float SurfaceDepth(Frame f)
            {
                float best = float.NegativeInfinity, reach = 0.012f;
                for (int pass = 0; pass < 3 && float.IsNegativeInfinity(best); pass++, reach *= 2f)
                    foreach (var p in b.Vertices)
                    {
                        var d = p - f.center;
                        float x = Vector3.Dot(d, f.right), y = Vector3.Dot(d, f.up);
                        if (x * x + y * y > reach * reach) continue;
                        best = Mathf.Max(best, Vector3.Dot(d, f.normal));
                    }
                return float.IsNegativeInfinity(best) ? 0f : best;
            }

            /// <summary>A point of the face, in pupil distances from an eye point. side +1 = the character's right. The projection is
            /// turned outward (and up) by these degrees to meet the cheek or forehead square on.</summary>
            public Frame OnFace(Vector3 from, float side, float outward, float upward, float turnOut, float turnUp = 0f, bool mirror = false)
            {
                var c = from + new Vector3(side * outward * e, upward * e, 0f);
                c.z = FrontZ(c);
                return Flat(c, Quaternion.Euler(-turnUp, side * turnOut, 0f) * Vector3.forward, Vector3.up, mirror);
            }

            /// <summary>The skin in front of a point (looking at the face or the chest from the front).</summary>
            float FrontZ(Vector3 c)
            {
                float best = float.NegativeInfinity;
                for (float reach = 0.006f; reach < 0.05f && float.IsNegativeInfinity(best); reach *= 2f)
                    foreach (var p in b.Vertices)
                        if (new Vector2(p.x - c.x, p.y - c.y).sqrMagnitude < reach * reach) best = Mathf.Max(best, p.z);
                return float.IsNegativeInfinity(best) ? c.z : best;
            }
        }

        static readonly Vector3 Up = Vector3.up, Fwd = Vector3.forward;

        public static readonly Placement[] All = BuildAll();

        static Placement[] BuildAll()
        {
            var list = new List<Placement>();
            void Add(string id, string label, string area, View view, Func<Anchors, Frame> f) =>
                list.Add(new Placement(id, label, area, view, a => new[] { f(a) }));
            void AddPair(string id, string label, string area, View view, Func<Anchors, float, Frame> f) =>
                list.Add(new Placement(id, label, area, view, a => new[] { f(a, 1f), f(a, -1f) }));

            // ---- face. The art of the pairs is drawn for the character's left half, the right half is mirrored
            Vector3 Eye(Anchors a, float side) => side > 0f ? a.eyeR : a.eyeL;
            Add("face_full", "Whole face", Face, View.Face, a => a.OnFace(a.eyes, 1f, 0f, -0.45f, 0f));
            Add("nose_cheeks", "Nose & cheeks", Face, View.Face, a => a.OnFace(a.eyes, 1f, 0f, -0.42f, 0f));
            Add("nose_bridge", "Nose bridge", Face, View.Face, a => a.OnFace(a.eyes, 1f, 0f, -0.20f, 0f));
            Add("forehead", "Forehead", Face, View.Face, a => a.OnFace(a.eyes, 1f, 0f, 0.74f, 0f, 14f));
            AddPair("eyes_outer", "Outer eye corners", Face, View.Face, (a, s) => a.OnFace(Eye(a, s), s, 0.34f, -0.02f, 44f, 0f, s > 0f));
            AddPair("eyes_lower", "Under both eyes", Face, View.Face, (a, s) => a.OnFace(Eye(a, s), s, 0.02f, -0.27f, 16f, 0f, s > 0f));
            AddPair("cheeks_both", "Both cheeks", Face, View.Face, (a, s) => a.OnFace(Eye(a, s), s, 0.18f, -0.62f, 28f, 0f, s > 0f));
            foreach (float side in new[] { 1f, -1f })
            {
                float s = side;
                string k = s > 0f ? "right" : "left", tag = " (" + k + ")";
                var view = s > 0f ? View.FaceRight : View.FaceLeft;
                Add("under_eye_" + k, "Under the eye" + tag, Face, view, a => a.OnFace(Eye(a, s), s, 0.06f, -0.36f, 20f, 0f, s > 0f));
                Add("temple_" + k, "Temple" + tag, Face, view, a => a.OnFace(Eye(a, s), s, 0.42f, 0.18f, 50f, 0f, s > 0f));
                Add("brow_" + k, "Eyebrow" + tag, Face, view, a => a.OnFace(Eye(a, s), s, 0.16f, 0.32f, 14f));
                Add("cheek_" + k, "Cheek" + tag, Face, view, a => a.OnFace(Eye(a, s), s, 0.10f, -0.66f, 30f, 0f, s > 0f));
                Add("cheekbone_" + k, "Cheekbone" + tag, Face, view, a => a.OnFace(Eye(a, s), s, 0.16f, -0.44f, 34f, 0f, s > 0f));
                Add("jaw_" + k, "Jaw" + tag, Face, view, a => a.OnFace(Eye(a, s), s, 0.26f, -1.20f, 46f, 0f, s > 0f));
                Add("lip_" + k, "Above the lip" + tag, Face, view, a => a.OnFace(a.eyes, s, 0.26f, -0.98f, 10f));
                Add("chin_" + k, "Lip corner" + tag, Face, view, a => a.OnFace(a.eyes, s, 0.34f, -1.36f, 18f));
                Add("behind_ear_" + k, "Behind the ear" + tag, NeckArea, s > 0f ? View.NeckRight : View.NeckLeft, a =>
                    a.Flat(new Vector3(0f, a.eyes.y - 0.95f * a.e, a.b.Bone("Head").z - 0.012f), Quaternion.Euler(0f, s * 128f, 0f) * Fwd, Up, s > 0f));
            }

            // ---- neck, wrapped (its axis runs up, so the art's top does too)
            Frame Neck(Anchors a, float yaw, float t)
            {
                var f = a.Limb(a.b.Bone("Head"), a.b.Bone("Neck"), 1f - t, Quaternion.Euler(0f, yaw, 0f) * Fwd, false);
                return f;
            }
            Add("neck_right", "Neck (right)", NeckArea, View.NeckRight, a => Neck(a, 66f, 0.40f));
            Add("neck_left", "Neck (left)", NeckArea, View.NeckLeft, a => Neck(a, -66f, 0.40f));
            Add("neck_front", "Throat", NeckArea, View.Neck, a => Neck(a, 0f, 0.12f));
            Add("nape", "Back of the neck", NeckArea, View.Nape, a => Neck(a, 180f, 0.30f));

            // ---- torso, flat. y01: 0 = hips, 1 = base of the neck
            Frame OnTorso(Anchors a, float x, float y01, Vector3 n) =>
                a.Flat(new Vector3(x, Mathf.Lerp(a.b.Bone("Hips").y, a.b.Bone("Neck").y, y01), a.b.Bone("Chest").z), n, Up);
            Add("chest_center", "Chest", Torso, View.Front, a => OnTorso(a, 0f, 0.80f, Fwd));
            Add("chest_right", "Chest (right)", Torso, View.Front, a => OnTorso(a, 0.085f, 0.76f, Fwd));
            Add("chest_left", "Chest (left)", Torso, View.Front, a => OnTorso(a, -0.085f, 0.76f, Fwd));
            Add("collarbone_right", "Collarbone (right)", Torso, View.Front, a => OnTorso(a, 0.09f, 0.89f, Fwd));
            Add("collarbone_left", "Collarbone (left)", Torso, View.Front, a => OnTorso(a, -0.09f, 0.89f, Fwd));
            Add("shoulders_chest", "Shoulders & collarbones", Torso, View.Front, a => OnTorso(a, 0f, 0.90f, Fwd));
            Add("belly", "Stomach", Torso, View.Front, a => OnTorso(a, 0f, 0.28f, Fwd));
            Add("upper_back", "Upper back", Torso, View.Back, a => OnTorso(a, 0f, 0.80f, -Fwd));
            Add("lower_back", "Lower back", Torso, View.Back, a => OnTorso(a, 0f, 0.22f, -Fwd));

            // ---- arms and legs, wrapped (T-pose: the outside of the arm faces up, the inside down)
            foreach (float side in new[] { 1f, -1f })
            {
                float s = side;
                string S = s > 0f ? "Right" : "Left", k = S.ToLowerInvariant(), tag = " (" + k + ")";
                var view = s > 0f ? View.ArmRight : View.ArmLeft;
                Add("upper_arm_" + k, "Upper arm" + tag, Arms, view, a => a.Limb(a.b.Bone(S + "UpperArm"), a.b.Bone(S + "LowerArm"), 0.42f, Up + Fwd * 0.5f, false));
                Add("forearm_" + k, "Forearm, outside" + tag, Arms, view, a => a.Limb(a.b.Bone(S + "LowerArm"), a.b.Bone(S + "Hand"), 0.48f, Up + Fwd * 0.45f, true));
                Add("forearm_inner_" + k, "Forearm, inside" + tag, Arms, view, a => a.Limb(a.b.Bone(S + "LowerArm"), a.b.Bone(S + "Hand"), 0.48f, -Up + Fwd * 0.6f, true));
                Add("hand_" + k, "Hand" + tag, Arms, view, a =>
                {
                    Vector3 hand = a.b.Bone(S + "Hand"), knuckle = a.b.Bone(S + "MiddleProximal");
                    return a.Flat(Vector3.Lerp(hand, knuckle, 0.58f), Up, hand - knuckle);
                });
                Add("thigh_" + k, "Thigh" + tag, Legs, View.Legs, a => a.Limb(a.b.Bone(S + "UpperLeg"), a.b.Bone(S + "LowerLeg"), 0.5f, Fwd + Vector3.right * (s * 0.9f), false));
                Add("calf_" + k, "Calf" + tag, Legs, View.Legs, a => a.Limb(a.b.Bone(S + "LowerLeg"), a.b.Bone(S + "Foot"), 0.34f, Fwd * 0.2f + Vector3.right * s, false));
            }
            return list.ToArray();
        }

        public static Placement Find(string id) => All.FirstOrDefault(p => p.id == id);

        /// <summary>The same spot on the other side ("neck_right" -> "neck_left"), or the spot itself.</summary>
        public static string OtherSide(string id)
        {
            if (string.IsNullOrEmpty(id)) return id;
            string other = id.EndsWith("_right") ? id.Substring(0, id.Length - 6) + "_left"
                         : id.EndsWith("_left") ? id.Substring(0, id.Length - 5) + "_right" : id;
            return Find(other) != null ? other : id;
        }
    }
}
