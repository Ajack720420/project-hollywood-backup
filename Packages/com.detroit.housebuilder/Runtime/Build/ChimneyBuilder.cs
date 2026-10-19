using UnityEngine;

namespace DetroitHouseBuilder
{
    /// <summary>
    /// Brick chimneys built to any height (two-story houses outgrow the kit stacks): an exterior
    /// chimney with a wide firebox base, a limestone wash at the shoulder and a narrower stack, or an
    /// interior stack through the roof; both get a concrete crown and terracotta flue liners.
    /// </summary>
    public static class ChimneyBuilder
    {
        /// <summary>Exterior chimney against a wall: wallPoint is the facade point at grade, n the outward normal.</summary>
        public static void Exterior(MeshBuilder mb, Vector3 wallPoint, Vector3 n, float shoulderY, float top)
        {
            var rot = Quaternion.LookRotation(n, Vector3.up);
            shoulderY = Mathf.Clamp(shoulderY, 1.5f, top - 1.0f);
            mb.OrientedBox(wallPoint + n * 0.29f + Vector3.up * (shoulderY * 0.5f - 0.03f), new Vector3(0.56f, shoulderY * 0.5f + 0.03f, 0.29f), rot, "R_Brick");
            mb.OrientedBox(wallPoint + n * 0.30f + Vector3.up * (shoulderY + 0.035f), new Vector3(0.6f, 0.035f, 0.31f), rot, "R_Accent");
            float s0 = shoulderY + 0.07f;
            mb.OrientedBox(wallPoint + n * 0.25f + Vector3.up * ((s0 + top) * 0.5f), new Vector3(0.39f, (top - s0) * 0.5f, 0.25f), rot, "R_Brick");
            Corbel(mb, wallPoint + n * 0.25f, top, 0.39f, 0.25f, rot);
            Crown(mb, wallPoint + n * 0.25f, top, 0.39f, 0.25f, rot);
        }

        /// <summary>Interior stack from below the roof surface (from) up to top.</summary>
        public static void Interior(MeshBuilder mb, Vector3 groundCenter, float from, float top, Quaternion rot)
        {
            mb.OrientedBox(groundCenter + Vector3.up * ((from + top) * 0.5f), new Vector3(0.38f, (top - from) * 0.5f, 0.3f), rot, "R_Brick");
            Corbel(mb, groundCenter, top, 0.38f, 0.3f, rot);
            Crown(mb, groundCenter, top, 0.38f, 0.3f, rot);
        }

        /// <summary>Two corbelled courses stepping out under the crown (a soldier band on older stacks).</summary>
        static void Corbel(MeshBuilder mb, Vector3 c, float top, float hx, float hz, Quaternion rot)
        {
            mb.OrientedBox(c + Vector3.up * (top - 0.37f), new Vector3(hx + 0.025f, 0.035f, hz + 0.025f), rot, "R_Brick", true);
            mb.OrientedBox(c + Vector3.up * (top - 0.3f), new Vector3(hx + 0.05f, 0.035f, hz + 0.05f), rot, "R_Brick", true);
        }

        /// <summary>
        /// Poured concrete crown: a drip-edge skirt, a wash sloping up to the flues, and terracotta
        /// flue liners with dark open tops.
        /// </summary>
        static void Crown(MeshBuilder mb, Vector3 c, float top, float hx, float hz, Quaternion rot)
        {
            Vector3 P(float x, float y, float z) => c + rot * new Vector3(x, 0f, z) + Vector3.up * y;
            float ox = hx + 0.06f, oz = hz + 0.06f, ix = hx * 0.7f, iz = hz * 0.7f;
            const string conc = "M_Concrete_Aged";
            // skirt (vertical drip edge) all round, then the sloped wash
            float y0 = top, y1 = top + 0.06f, y2 = top + 0.13f;
            var ring = new[] { P(-ox, 0, -oz), P(ox, 0, -oz), P(ox, 0, oz), P(-ox, 0, oz) };
            var inner = new[] { P(-ix, 0, -iz), P(ix, 0, -iz), P(ix, 0, iz), P(-ix, 0, iz) };
            for (int i = 0; i < 4; i++)
            {
                int j = (i + 1) % 4;
                Vector3 a = ring[i], b = ring[j];
                Vector3 outDir = ((a + b) * 0.5f - c);
                outDir.y = 0f;
                mb.Quad(a + Vector3.up * y0, b + Vector3.up * y0, b + Vector3.up * y1, a + Vector3.up * y1, conc, outDir);
                mb.Quad(a + Vector3.up * y1, b + Vector3.up * y1, inner[j] + Vector3.up * y2, inner[i] + Vector3.up * y2, conc, outDir.normalized + Vector3.up * 2f);
            }
            mb.Polygon(new[] { inner[0] + Vector3.up * y2, inner[1] + Vector3.up * y2, inner[2] + Vector3.up * y2, inner[3] + Vector3.up * y2 }, conc, Vector3.up);
            mb.Polygon(new[] { ring[0] + Vector3.up * y0, ring[1] + Vector3.up * y0, ring[2] + Vector3.up * y0, ring[3] + Vector3.up * y0 }, conc, Vector3.down);
            // flue liners standing proud of the wash, hollow
            foreach (var (fx, fh) in new[] { (-0.15f, 0.2f), (0.15f, 0.14f) })
            {
                Vector3 fc = c + rot * new Vector3(fx, 0f, 0f);
                float yb = y2 - 0.02f, yt = y2 + fh;
                mb.OrientedBox(fc + Vector3.up * ((yb + yt) * 0.5f), new Vector3(0.1f, (yt - yb) * 0.5f, 0.1f), rot, "M_Terracotta");
                var dark = new[] { fc + rot * new Vector3(-0.075f, 0f, -0.075f), fc + rot * new Vector3(0.075f, 0f, -0.075f), fc + rot * new Vector3(0.075f, 0f, 0.075f), fc + rot * new Vector3(-0.075f, 0f, 0.075f) };
                for (int k = 0; k < 4; k++) dark[k] += Vector3.up * (yt + 0.001f);
                mb.Polygon(dark, "M_Interior_Dark", Vector3.up);
            }
        }
    }
}
