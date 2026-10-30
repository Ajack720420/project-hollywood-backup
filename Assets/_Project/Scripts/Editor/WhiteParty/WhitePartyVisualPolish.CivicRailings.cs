#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using L = ProjectHollywood.Gameplay.WhitePartyLayout;

namespace ProjectHollywood.Editor.WhiteParty
{
    public static partial class WhitePartyVisualPolish
    {
        struct CivicBox
        {
            public Vector3 centre, size, right, up, forward;
            public Quaternion rotation;
        }

        // Mb.Box emits six four-vertex faces. Recover the authored axes rather than guessing from an AABB on stairs.
        static IEnumerable<CivicBox> CivicBoxes(MeshRenderer renderer)
        {
            Mesh mesh = renderer.GetComponent<MeshFilter>().sharedMesh; Vector3[] vertices = mesh.vertices;
            if (vertices.Length % 24 != 0 || mesh.GetIndexCount(0) != vertices.Length / 24 * 36)
                throw new InvalidOperationException("Expected box-only source mesh: " + ScenePath(renderer.transform));
            Vector3 At(int i) => renderer.transform.TransformPoint(vertices[i]);
            for (int i = 0; i < vertices.Length; i += 24)
            {
                Vector3 top = (At(i) + At(i + 1) + At(i + 2) + At(i + 3)) * .25f;
                Vector3 bottom = (At(i + 4) + At(i + 5) + At(i + 6) + At(i + 7)) * .25f;
                Vector3 x = At(i + 1) - At(i), z = At(i + 3) - At(i), y = top - bottom;
                yield return new CivicBox { centre = (top + bottom) * .5f, size = V(x.magnitude, y.magnitude, z.magnitude),
                    right = x.normalized, up = y.normalized, forward = z.normalized, rotation = Quaternion.LookRotation(z.normalized, y.normalized) };
            }
        }

        static void CivicRailings()
        {
            Replace("Gilded railings");
            var spindles = new PropMesh(); var newels = new PropMesh(); var handrail = new PropMesh(); var shoes = new PropMesh();
            CivicBalustrade(V(36.45f, L.TownhouseGround, 15.8f), V(36.45f, L.TownhouseUpper, 23), spindles, newels, handrail, shoes);
            CivicBalustrade(V(36.45f, L.TownhouseUpper, 15.8f), V(36.45f, L.TownhouseUpper, 23), spindles, newels, handrail, shoes);
            CivicBalustrade(V(36.45f, L.TownhouseUpper, 15.8f), V(38.85f, L.TownhouseUpper, 15.8f), spindles, newels, handrail, shoes);
            Emit("CV_Townhouse_vertical_turned_spindles", spindles, Mat("CivicAgedBrass", new Color(.55f, .37f, .16f), .52f, .68f));
            Emit("CV_Townhouse_turned_newels_and_fittings", newels, Original("Brass"));
            Emit("CV_Townhouse_continuous_shaped_handrail", handrail, Mat("CivicRailWalnut", new Color(.32f, .18f, .085f), .4f));
            Emit("CV_Townhouse_rail_shoes", shoes, Mat("CivicRailBlack", new Color(.045f, .055f, .055f), .3f, .4f));

            var names = new[] { "Stairwell railings", "Footbridge railings", "Back entrance railings", "Fire escape railings", "Guard rails", "Deck railings" };
            int run = 0, posts = 0;
            foreach (var source in sources.Where(r => names.Contains(r.name)).OrderBy(r => ScenePath(r.transform), StringComparer.Ordinal))
            {
                var rails = new PropMesh(); var plates = new PropMesh(); var clamps = new PropMesh();
                foreach (var box in CivicBoxes(source))
                {
                    if (box.size.y > box.size.x * 2 && box.size.y > box.size.z * 2)
                    {
                        float radius = Mathf.Max(.006f, Mathf.Min(box.size.x, box.size.z) * .5f);
                        Vector3 foot = box.centre - Vector3.up * (box.size.y * .5f);
                        rails.Rod(foot, foot + Vector3.up * box.size.y, radius, radius, radius < .012f ? 6 : 10);
                        if (radius >= .014f)
                        {
                            plates.SoftBox(foot + Vector3.up * .014f, V(radius * 4.6f, .028f, radius * 4.6f), .005f);
                            clamps.Ring(foot + Vector3.up * .1f, Vector3.up, radius * 1.13f, .006f, 10, 4);
                            posts++;
                        }
                    }
                    else
                    {
                        bool alongZ = box.size.z >= box.size.x;
                        Vector3 axis = alongZ ? box.forward : box.right; float length = alongZ ? box.size.z : box.size.x;
                        float radius = Mathf.Max(.007f, (alongZ ? Mathf.Min(box.size.x, box.size.y) : Mathf.Min(box.size.z, box.size.y)) * .5f);
                        rails.Rod(box.centre - axis * length * .5f, box.centre + axis * length * .5f, radius, radius, 10);
                    }
                }
                source.enabled = false; string key = "CV_RailRun_" + run++;
                Emit(key + "_smooth_tubes_and_vertical_posts", rails, source.sharedMaterial);
                Emit(key + "_anchored_baseplates", plates, Original("Steel")); Emit(key + "_cast_collars", clamps, source.sharedMaterial);
            }
            report.Add($"Railings: shaped walnut handrail, turned upright brass spindles/newels on the townhouse stair; {run} transit, fire-escape, deck and construction rail runs with smooth tubes and {posts} anchored posts. Leaning stair pickets corrected in the source builder too.");
        }

        static void CivicBalustrade(Vector3 a, Vector3 b, PropMesh spindles, PropMesh newels, PropMesh handrail, PropMesh shoes)
        {
            float planLength = Vector3.ProjectOnPlane(b - a, Vector3.up).magnitude;
            handrail.Rod(a + Vector3.up * 1.045f, b + Vector3.up * 1.045f, .037f, .037f, 16);
            shoes.Rod(a + Vector3.up * .12f, b + Vector3.up * .12f, .017f, .017f, 8);
            int count = Mathf.CeilToInt(planLength / .15f);
            for (int i = 1; i < count; i++)
            {
                Vector3 p = Vector3.Lerp(a, b, i / (float)count);
                spindles.Lathe(p + Vector3.up * .13f, new[] { P(.013f, 0), P(.013f, .16f), P(.023f, .22f), P(.013f, .28f), P(.013f, .54f), P(.022f, .63f), P(.012f, .7f), P(.012f, .89f) }, 8);
                newels.Ring(p + Vector3.up * .68f, Vector3.up, .016f, .004f, 8, 4);
            }
            foreach (Vector3 p in new[] { a, b })
            {
                newels.Lathe(p, new[] { P(.075f, 0), P(.075f, .055f), P(.043f, .09f), P(.03f, .2f), P(.03f, .76f), P(.05f, .82f), P(.039f, .91f), P(.039f, 1.06f) }, 16);
                newels.Ellipsoid(p + Vector3.up * 1.09f, Vector3.one * .055f, 7, 12);
                shoes.SoftBox(p + Vector3.up * .018f, V(.18f, .036f, .18f), .008f);
            }
        }
    }
}
#endif
