#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;
using ProjectHollywood.Editor.WhiteParty;

namespace ProjectHollywood.Editor.FreakwoodHills
{
    /// <summary>Refined geometry for the café's existing equipment. Does not create scene objects.</summary>
    public static class CafeFixtureShapes
    {
        public static Mesh Cabinet(Vector3 top)
        {
            var g = new PropMesh();
            g.SoftBox(top + new Vector3(.04f,-.5f,0),new Vector3(.72f,.92f,2.12f),.018f);
            g.SoftBox(top + new Vector3(0,-.025f,0),new Vector3(.8f,.05f,2.2f),.016f);
            g.SoftBox(top + new Vector3(.07f,-.945f,0),new Vector3(.64f,.11f,2.12f),.012f);
            foreach (int side in new[] { -1,1 })
                g.SoftBox(top+new Vector3(0,-.46f,side*1.08f),new Vector3(.8f,.9f,.04f),.012f);
            foreach (float z in new[] { -.715f,0,.715f })
            {
                // Recessed field and four formed frame rails, all part of the existing painted cabinet.
                g.SoftBox(top+new Vector3(-.335f,-.475f,z),new Vector3(.05f,.79f,.68f),.007f);
                foreach (int side in new[] { -1,1 })
                {
                    g.SoftBox(top+new Vector3(-.3725f,-.475f,z+side*.31f),new Vector3(.055f,.79f,.06f),.009f);
                    g.SoftBox(top+new Vector3(-.3725f,-.475f+side*.355f,z),new Vector3(.055f,.08f,.56f),.009f);
                }
            }
            g.SoftBox(top+new Vector3(-.36f,-.065f,0),new Vector3(.08f,.03f,2.12f),.008f);
            return g.ToMesh("Café framed cupboard and recessed plinth");
        }

        public static Mesh Machine(Vector3 top)
        {
            var g = new PropMesh();
            // The brewing bay opens below the control fascia; the original heads meet its two mounts.
            g.SoftBox(top + new Vector3(.17f, .27f, 0), new Vector3(.16f, .36f, .6f), .022f);
            g.SoftBox(top + new Vector3(0, .39f, 0), new Vector3(.5f, .12f, .6f), .018f);
            g.SoftBox(top + new Vector3(0, .055f, 0), new Vector3(.5f, .01f, .6f), .004f);
            foreach (int side in new[] { -1, 1 })
            {
                g.SoftBox(top + new Vector3(0, .25f, side * .28f), new Vector3(.5f, .4f, .04f), .014f);
                g.SoftBox(top + new Vector3(-.16f, .25f, side * .15f), new Vector3(.18f, .18f, .11f), .015f);
            }
            return g.ToMesh("Café recessed espresso housing");
        }

        public static Mesh WarmingTray(Vector3 top)
        {
            var g = new PropMesh();
            foreach (int side in new[] { -1, 1 })
            {
                g.SoftBox(top + new Vector3(0, .4775f, side * .239f), new Vector3(.4f, .055f, .022f), .009f);
                g.SoftBox(top + new Vector3(side * .189f, .4775f, 0), new Vector3(.022f, .055f, .456f), .009f);
            }
            g.SoftBox(top + new Vector3(0, .455f, 0), new Vector3(.356f, .01f, .456f), .004f);
            for (int i = 0; i < 7; i++)
                g.SoftBox(top + new Vector3(0, .469f, -.2f + i / 6f * .4f), new Vector3(.356f, .012f, .022f), .004f);
            return g.ToMesh("Café slotted cup warming tray");
        }

        public static Mesh Cups(Vector3 top)
        {
            var g = new PropMesh();
            for (int k = 0; k < 3; k++)
            {
                Vector3 at = top + new Vector3(-.12f, 0, -.52f + k * .09f);
                g.Lathe(at, new[] {
                    new Vector2(0,0), new Vector2(.042f,0), new Vector2(.044f,.003f), new Vector2(.044f,.006f),
                    new Vector2(.041f,.009f), new Vector2(.026f,.011f), new Vector2(.027f,.015f),
                    new Vector2(.032f,.053f), new Vector2(.033f,.057f), new Vector2(.031f,.06f),
                    new Vector2(.028f,.058f), new Vector2(.027f,.054f), new Vector2(.023f,.024f), new Vector2(0,.024f)
                }, 32);
                var path = new List<Vector3>(); var radii = new List<float>();
                for (int j = 0; j <= 16; j++)
                {
                    float a = Mathf.Lerp(-90, 90, j / 16f) * Mathf.Deg2Rad;
                    path.Add(at + new Vector3(-.030f - Mathf.Cos(a) * .021f, .036f + Mathf.Sin(a) * .016f, 0));
                    radii.Add(.0035f);
                }
                g.Tube(path, radii, 8);
            }
            return g.ToMesh("Café open espresso cups and handles");
        }

        public static Mesh Jug(Vector3 top)
        {
            Vector3 at = top + new Vector3(-.05f, 0, .85f);
            var g = new PropMesh();
            g.Lathe(at, new[] {
                new Vector2(0,0), new Vector2(.055f,0), new Vector2(.06f,.01f), new Vector2(.07f,.09f),
                new Vector2(.062f,.135f), new Vector2(.055f,.154f), new Vector2(.054f,.16f),
                new Vector2(.05f,.16f), new Vector2(.05f,.154f), new Vector2(.057f,.13f),
                new Vector2(.064f,.09f), new Vector2(.053f,.016f), new Vector2(0,.016f)
            }, 40);
            var shell = g.ToMesh("Café open milk jug shell");
            var vertices = shell.vertices;
            for (int i = 0; i < vertices.Length; i++)
            {
                var p = vertices[i] - at;
                if (p.y < .13f) continue;
                float front = Mathf.Pow(Mathf.Clamp01(-p.x / Mathf.Max(.0001f, new Vector2(p.x, p.z).magnitude)), 4);
                float height = Mathf.Clamp01((p.y - .13f) / .024f);
                vertices[i].x -= front * height * .012f;
                vertices[i].y -= (1 - front) * height * .006f;
            }
            shell.vertices = vertices; shell.RecalculateNormals(); shell.RecalculateTangents(); shell.RecalculateBounds();
            var finished = new PropMesh(); finished.Append(shell, 0, Matrix4x4.identity); Object.DestroyImmediate(shell);
            var handle = new List<Vector3>(); var radii = new List<float>();
            for (int i = 0; i <= 20; i++)
            {
                float t=i/20f,s=1-t;
                Vector2 p=s*s*s*new Vector2(.061f,.135f)+3*s*s*t*new Vector2(.126f,.155f)+
                    3*s*t*t*new Vector2(.126f,.012f)+t*t*t*new Vector2(.063f,.035f);
                handle.Add(at+new Vector3(p.x,p.y,0)); radii.Add(.0045f);
            }
            finished.Tube(handle,radii,12);
            return finished.ToMesh("Café open milk jug with pouring lip");
        }

        public static void Append(Geo target, Mesh mesh)
        {
            try
            {
                var v = mesh.vertices; var n = mesh.normals; var uv = mesh.uv; var triangles = mesh.triangles;
                for (int i = 0; i < triangles.Length; i += 3)
                {
                    int a = triangles[i], b = triangles[i + 1], c = triangles[i + 2];
                    if (Vector3.Cross(v[b] - v[a], v[c] - v[a]).sqrMagnitude < 1e-16f) continue;
                    target.TriSmoothUV(v[a], v[b], v[c], n[a], n[b], n[c], uv[a], uv[b], uv[c]);
                }
            }
            finally { Object.DestroyImmediate(mesh); }
        }
    }
}
#endif
