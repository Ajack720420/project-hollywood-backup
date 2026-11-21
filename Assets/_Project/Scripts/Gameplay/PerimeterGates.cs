using System.Collections.Generic;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// The perimeter gates every map builds the same way: pairs of "Locked gate frame" objects 9 m apart under the perimeter
    /// root, and one "Solid continuous boundary" box collider per fence side. Opening a gate hides the short fence pieces in
    /// the doorway and splits that side's boundary collider round the opening; restoring puts it all back. Shared by the
    /// Feds' raid (ReceiptWorldPresenter) and the open world's exit gate (WorldExitGate). Local and visual: every peer
    /// opens its own copy.
    /// </summary>
    public static class PerimeterGates
    {
        public const string Root = "05 Woodland buffer and security perimeter";
        public const float HalfGap = 5.9f;

        /// <summary>What one opening changed, for <see cref="Restore"/>.</summary>
        public sealed class Opening
        {
            public Vector3 gate;
            internal readonly List<Renderer> hidden = new List<Renderer>();
            internal readonly List<BoxCollider> disabled = new List<BoxCollider>();
            internal readonly List<GameObject> made = new List<GameObject>();
        }

        /// <summary>Gate centres (y = 0), found from the paired frames.</summary>
        public static List<Vector3> Find()
        {
            var frames = new List<Vector3>();
            var root = GameObject.Find(Root);
            if (root == null) return new List<Vector3>();
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (t.name == "Locked gate frame") { var p = t.position; p.y = 0f; frames.Add(p); }
            var gates = new List<Vector3>();
            foreach (var a in frames)
                foreach (var b in frames)
                {
                    float d = Vector3.Distance(a, b);
                    if (d < 6f || d > 12f) continue;
                    var center = (a + b) * .5f;
                    bool known = false;
                    foreach (var g in gates) if (Vector3.Distance(g, center) < 3f) known = true;
                    if (!known) gates.Add(center);
                }
            return gates;
        }

        /// <summary>The way into the map from a gate: toward the map's middle.</summary>
        public static Vector3 Inward(Vector3 gate)
        {
            var inward = -gate; inward.y = 0f;
            return inward.sqrMagnitude > .01f ? inward.normalized : Vector3.forward;
        }

        /// <summary>The gate nearest a point (within <paramref name="reach"/>), or false when the map has none there.</summary>
        public static bool Nearest(Vector3 near, float reach, out Vector3 gate)
        {
            gate = default; float best = reach;
            bool found = false;
            foreach (var g in Find())
            {
                float d = Vector2.Distance(new Vector2(g.x, g.z), new Vector2(near.x, near.z));
                if (d < best) { best = d; gate = g; found = true; }
            }
            return found;
        }

        /// <summary>Opens a gate: the doorway's fence pieces hidden, the side's boundary collider split round it. Pieces made are parented to <paramref name="owner"/>.</summary>
        public static Opening Open(Vector3 gate, Transform owner)
        {
            var opening = new Opening { gate = gate };
            var inward = Inward(gate);
            var along = Vector3.Cross(Vector3.up, inward);
            var root = GameObject.Find(Root);
            if (root == null) return opening;
            // Hide only the short fence pieces in the doorway; long wires/plinths span the whole side.
            foreach (var renderer in root.GetComponentsInChildren<Renderer>())
            {
                if (!renderer.enabled) continue;
                var b = renderer.bounds; var d = b.center - gate; d.y = 0f;
                float sizeAlong = Mathf.Abs(along.x) * b.size.x + Mathf.Abs(along.z) * b.size.z;
                if (Mathf.Abs(Vector3.Dot(d, along)) < HalfGap && Mathf.Abs(Vector3.Dot(d, inward)) < 1.6f && sizeAlong < 10f)
                { renderer.enabled = false; opening.hidden.Add(renderer); }
            }

            // Replace the side's continuous blocking collider with two pieces either side of the opening.
            BoxCollider boundary = null; float best = float.PositiveInfinity;
            foreach (var box in root.GetComponentsInChildren<BoxCollider>())
            {
                if (box.name != "Solid continuous boundary" || !box.enabled) continue;
                float distance = Vector3.Distance(box.transform.position, gate + Vector3.up * box.transform.position.y);
                if (distance < best) { best = distance; boundary = box; }
            }
            if (boundary != null && best < 6f)
            {
                var t = boundary.transform;
                float half = boundary.size.x * .5f;
                float gateX = t.InverseTransformPoint(gate).x;
                Split(opening, owner, t, boundary, -half + boundary.center.x, gateX - HalfGap);
                Split(opening, owner, t, boundary, gateX + HalfGap, half + boundary.center.x);
                boundary.enabled = false;
                opening.disabled.Add(boundary);
            }
            return opening;
        }

        static void Split(Opening opening, Transform owner, Transform boundary, BoxCollider source, float from, float to)
        {
            if (to - from < .2f) return;
            var piece = new GameObject("Opened boundary segment");
            if (owner != null) piece.transform.SetParent(owner, false);
            piece.transform.SetPositionAndRotation(boundary.TransformPoint(new Vector3((from + to) * .5f, source.center.y, source.center.z)), boundary.rotation);
            var box = piece.AddComponent<BoxCollider>();
            box.size = new Vector3(to - from, source.size.y, source.size.z);
            opening.made.Add(piece);
        }

        /// <summary>Puts a gate back as it was. Safe on null and to repeat.</summary>
        public static void Restore(Opening opening)
        {
            if (opening == null) return;
            foreach (var r in opening.hidden) if (r != null) r.enabled = true;
            opening.hidden.Clear();
            foreach (var b in opening.disabled) if (b != null) b.enabled = true;
            opening.disabled.Clear();
            foreach (var o in opening.made) if (o != null) Object.Destroy(o);
            opening.made.Clear();
        }
    }
}
