using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// Analytic two-bone IK for an arm (upper arm, forearm, hand): puts the hand on a target with the elbow bent toward a
    /// hint direction, optionally turns the hand to a target rotation, and blends the result against the animated pose.
    /// Presentation only; it runs after the motion layer has posed the skeleton for the frame.
    /// </summary>
    public static class TwoBoneIK
    {
        public static void Solve(Transform upper, Transform lower, Transform end, Vector3 target, Quaternion targetRotation,
            Vector3 elbowHint, float weight, bool rotateEnd = true)
        {
            if (!upper || !lower || !end || weight <= 0f) return;
            Quaternion upper0 = upper.rotation, lower0 = lower.rotation, end0 = end.rotation, endLocal = end.localRotation;
            Vector3 a = upper.position, b = lower.position, c = end.position;
            float ab = Vector3.Distance(a, b), bc = Vector3.Distance(b, c);
            if (ab < 1e-4f || bc < 1e-4f) return;

            Vector3 toTarget = target - a;
            Vector3 along = toTarget.sqrMagnitude > 1e-8f ? toTarget.normalized : (c - a).normalized;
            float reach = Mathf.Clamp(toTarget.magnitude, Mathf.Abs(ab - bc) + 1e-3f, ab + bc - 1e-3f);
            Vector3 bend = Vector3.ProjectOnPlane(elbowHint, along);
            if (bend.sqrMagnitude < 1e-8f) bend = Vector3.ProjectOnPlane(b - a, along);
            bend.Normalize();
            // Elbow on the circle where the two bone spheres meet, on the hint's side.
            float x = (ab * ab - bc * bc + reach * reach) / (2f * reach);
            Vector3 elbow = a + along * x + bend * Mathf.Sqrt(Mathf.Max(0f, ab * ab - x * x));
            Vector3 wrist = a + along * reach;

            upper.rotation = Quaternion.FromToRotation(b - a, elbow - a) * upper.rotation;
            lower.rotation = Quaternion.FromToRotation(end.position - lower.position, wrist - lower.position) * lower.rotation;
            Quaternion upperIk = upper.rotation, lowerIk = lower.rotation;
            Quaternion endIk = rotateEnd ? targetRotation : lowerIk * endLocal;
            if (weight >= 1f) { end.rotation = endIk; return; }
            upper.rotation = Quaternion.Slerp(upper0, upperIk, weight);
            lower.rotation = Quaternion.Slerp(lower0, lowerIk, weight);
            end.rotation = Quaternion.Slerp(end0, endIk, weight);
        }

        /// <summary>The hand bone pose that puts a socket (a child of the hand, like grip_r) at the given pose.</summary>
        public static void HandForSocket(Transform hand, Transform socket, Vector3 socketPosition, Quaternion socketRotation,
            out Vector3 handPosition, out Quaternion handRotation)
        {
            handRotation = socketRotation * Quaternion.Inverse(socket.localRotation);
            handPosition = socketPosition - handRotation * Vector3.Scale(socket.localPosition, hand.lossyScale);
        }
    }
}
