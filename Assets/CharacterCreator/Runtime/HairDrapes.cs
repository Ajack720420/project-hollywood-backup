using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SlopCreator.Characters
{
    /// <summary>
    /// How long hanging hair is worn (hair fit pass, 2026-12-02; the user: braids "awkwardly divided around the shoulders"). Every long
    /// braid, loc, twist and card style is built by tools/blender_scripts/hair_drape.py in its default drape (the style's model) and,
    /// for the main styles, in more drapes as Hair/&lt;style&gt;__&lt;drape&gt;.fbx: "front" (over both shoulders), "back" (swept behind the
    /// shoulders), "left" (over the character's left shoulder). "right" is the "left" model mirrored here at runtime (half the files on a
    /// nearly full disk), exactly: through the body's own plane of symmetry, with every shape key, the bind positions of HatHairClip and
    /// the triangles' winding. The recipe asks with <c>hair.drape</c>; a style that can't be worn that way is worn its default way.
    /// </summary>
    public static class HairDrapes
    {
        public const string Front = "front", Back = "back", Left = "left", Right = "right";

        public static readonly (string id, string label)[] All =
        {
            (Front, "Over both shoulders"), (Back, "Swept back"), (Left, "Over left shoulder"), (Right, "Over right shoulder"),
        };

        /// <summary>The styles built with drapes (hair_drape.py PROFILES with a default drape): the randomizer gives these a drape.</summary>
        public static readonly HashSet<string> DrapedStyles = new HashSet<string>
        {
            "knotless_braids", "box_braids", "senegalese_twists", "faux_locs", "freeform_locs",
            "silk_press", "silk_press_side", "body_wave", "loose_waves", "sew_in", "curtain_bangs", "curly_long",
        };

        public static string Label(string id) => All.FirstOrDefault(a => a.id == id).label ?? id;

        public static string Opposite(string drape) => drape == Left ? Right : drape == Right ? Left : null;

        /// <summary>What to attach for a style worn in a drape.</summary>
        public struct Worn
        {
            /// <summary>The style's default entry (label, painted scalp, the drapes it has).</summary>
            public HairLibrary.Entry entry;
            /// <summary>The model to attach (the default's, or a drape variant's).</summary>
            public GameObject model;
            /// <summary>Attach it mirrored (right from left, or left from right).</summary>
            public bool mirror;
            /// <summary>The drape it is worn in ("" = not a draped style).</summary>
            public string drape;
        }

        /// <summary>The drapes a style can be worn in on this body (its default first), empty for styles that are not draped.</summary>
        public static IReadOnlyList<string> Of(HairLibrary lib, string style, string body)
        {
            var e = lib != null ? lib.FindEntry(style, body) : null;
            if (e == null || string.IsNullOrEmpty(e.drape)) return Array.Empty<string>();
            return e.drapes != null && e.drapes.Count > 0 ? e.drapes : new List<string> { e.drape };
        }

        /// <summary>Which model to attach. Only that one is loaded (the library holds paths: HairLibrary.Entry.Model), so pick the
        /// entry first and load last: a drape variant must not load the default model too.</summary>
        public static Worn Resolve(HairLibrary lib, string style, string body, string drape)
        {
            var source = Pick(lib, style, body, drape, out var worn);
            var e = worn.entry;
            worn.model = source?.Model;
            if (worn.model == null && source != e && e != null)
            {
                // the variant's file is gone: the style worn its default way
                worn.model = e.Model;
                worn.mirror = false;
                worn.drape = e.drape ?? "";
            }
            return worn;
        }

        /// <summary>The entry whose model <see cref="Resolve"/> attaches for the style worn in that drape, picked without loading
        /// anything: what a preload reads ahead (CharacterPreload). Null for painted styles.</summary>
        public static HairLibrary.Entry Source(HairLibrary lib, string style, string body, string drape) => Pick(lib, style, body, drape, out _);

        static HairLibrary.Entry Pick(HairLibrary lib, string style, string body, string drape, out Worn worn)
        {
            var e = lib != null ? lib.FindEntry(style, body) : null;
            worn = new Worn { entry = e, drape = e?.drape ?? "" };
            var source = e;
            if (e != null && !string.IsNullOrEmpty(e.drape) && !string.IsNullOrEmpty(drape) && drape != e.drape)
            {
                var v = lib.FindDrape(style, body, drape);
                var other = Opposite(drape);
                if (v != null && v.HasModel)
                {
                    source = v;
                    worn.drape = drape;
                }
                else if (other != null && other == e.drape)
                {
                    worn.mirror = true;
                    worn.drape = drape;
                }
                else if (other != null)
                {
                    var o = lib.FindDrape(style, body, other);
                    if (o != null && o.HasModel)
                    {
                        source = o;
                        worn.mirror = true;
                        worn.drape = drape;
                    }
                }
            }
            return source;
        }

        /// <summary>A copy of a hair part's mesh mirrored through the character's plane of symmetry (null when it can't be: unreadable
        /// mesh, no shared bone). The bone weights and bind poses stay: hair hangs from the head, neck and chest, all on that plane.</summary>
        public static Mesh Mirror(SkinnedMeshRenderer src, SkinnedMeshRenderer body)
        {
            var mesh = src != null ? src.sharedMesh : null;
            var bodyMesh = body != null ? body.sharedMesh : null;
            if (mesh == null || bodyMesh == null || !mesh.isReadable) return null;
            if (!TryHairToBody(src, body, out var hairToBody)) return null;
            if (!TryPlane(body, out var c, out var n)) return null;
            // reflection through the plane (c, n) in the body mesh's space, carried into the hair mesh's space
            var refl = Matrix4x4.identity;
            for (int r = 0; r < 3; r++)
                for (int k = 0; k < 3; k++)
                    refl[r, k] = (r == k ? 1f : 0f) - 2f * n[r] * n[k];
            var t = 2f * Vector3.Dot(c, n) * n;
            refl.SetColumn(3, new Vector4(t.x, t.y, t.z, 1f));
            var M = hairToBody.inverse * refl * hairToBody;
            var Mn = M.inverse.transpose;

            var m = UnityEngine.Object.Instantiate(mesh);
            m.name = mesh.name + " (mirrored)";
            m.hideFlags = HideFlags.DontSave; // a runtime copy (never written into a scene or prefab)
            var v = mesh.vertices;
            var nr = mesh.normals;
            var tg = mesh.tangents;
            for (int i = 0; i < v.Length; i++) v[i] = M.MultiplyPoint3x4(v[i]);
            for (int i = 0; i < nr.Length; i++) nr[i] = Mn.MultiplyVector(nr[i]).normalized;
            for (int i = 0; i < tg.Length; i++)
            {
                var d = M.MultiplyVector(tg[i]).normalized;
                tg[i] = new Vector4(d.x, d.y, d.z, -tg[i].w);   // a mirror flips the handedness: the bitangent (strand direction) stays right
            }
            m.vertices = v;
            if (nr.Length == v.Length) m.normals = nr;
            if (tg.Length == v.Length) m.tangents = tg;
            // the bind positions the Hair shader cuts by under hats (CharacterImportPostprocessor.StoreBindPositions)
            var bind = new List<Vector3>();
            mesh.GetUVs(4, bind);
            if (bind.Count == v.Length)
            {
                for (int i = 0; i < bind.Count; i++) bind[i] = M.MultiplyPoint3x4(bind[i]);
                m.SetUVs(4, bind);
            }
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                var tri = mesh.GetTriangles(s);
                for (int i = 0; i + 2 < tri.Length; i += 3) (tri[i + 1], tri[i + 2]) = (tri[i + 2], tri[i + 1]);
                m.SetTriangles(tri, s, false);
            }
            // every shape key (follow keys, HairClothPush, HairHoodPush, HairlineUp / Down): deltas are directions
            m.ClearBlendShapes();
            var dv = new Vector3[v.Length];
            var dn = new Vector3[v.Length];
            var dt = new Vector3[v.Length];
            for (int s = 0; s < mesh.blendShapeCount; s++)
            {
                string name = mesh.GetBlendShapeName(s);
                for (int f = 0; f < mesh.GetBlendShapeFrameCount(s); f++)
                {
                    mesh.GetBlendShapeFrameVertices(s, f, dv, dn, dt);
                    for (int i = 0; i < dv.Length; i++)
                    {
                        dv[i] = M.MultiplyVector(dv[i]);
                        dn[i] = Mn.MultiplyVector(dn[i]);
                        dt[i] = M.MultiplyVector(dt[i]);
                    }
                    m.AddBlendShapeFrame(name, mesh.GetBlendShapeFrameWeight(s, f), dv, dn, dt);
                }
            }
            m.RecalculateBounds();
            return m;
        }

        /// <summary>Hair mesh space -> body mesh space, through a bone both are bound to (the head, else the neck or chest).</summary>
        static bool TryHairToBody(SkinnedMeshRenderer hair, SkinnedMeshRenderer body, out Matrix4x4 hairToBody)
        {
            hairToBody = Matrix4x4.identity;
            var hb = hair.sharedMesh.bindposes;
            var bb = body.sharedMesh.bindposes;
            foreach (var bone in new[] { "Head", "Neck", "UpperChest", "Chest", "Spine", "Hips" })
            {
                int hi = Array.FindIndex(hair.bones, b => b != null && b.name == bone);
                int bi = Array.FindIndex(body.bones, b => b != null && b.name == bone);
                if (hi < 0 || bi < 0 || hi >= hb.Length || bi >= bb.Length) continue;
                hairToBody = bb[bi].inverse * hb[hi];
                return true;
            }
            return false;
        }

        /// <summary>The body's plane of symmetry in its mesh space: through the middle of the two upper-arm joints, normal along them.</summary>
        static bool TryPlane(SkinnedMeshRenderer body, out Vector3 center, out Vector3 normal)
        {
            center = Vector3.zero;
            normal = Vector3.right;
            var bb = body.sharedMesh.bindposes;
            int li = Array.FindIndex(body.bones, b => b != null && b.name == "LeftUpperArm");
            int ri = Array.FindIndex(body.bones, b => b != null && b.name == "RightUpperArm");
            if (li < 0 || ri < 0 || li >= bb.Length || ri >= bb.Length) return false;
            var l = bb[li].inverse.MultiplyPoint3x4(Vector3.zero);
            var r = bb[ri].inverse.MultiplyPoint3x4(Vector3.zero);
            if ((l - r).sqrMagnitude < 1e-8f) return false;
            center = 0.5f * (l + r);
            normal = (l - r).normalized;
            return true;
        }
    }
}
