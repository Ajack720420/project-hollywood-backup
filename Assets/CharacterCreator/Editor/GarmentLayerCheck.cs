using System.Linq;
using System.Collections.Generic;
using UnityEngine;

namespace SlopCreator.Characters.Editor
{
    static class GarmentLayerCheck
    {
        readonly struct Triangle
        {
            public readonly Vector3 a, b, c;
            public readonly Bounds bounds;

            public Triangle(Vector3 a, Vector3 b, Vector3 c)
            {
                this.a = a;
                this.b = b;
                this.c = c;
                var box = new Bounds();
                box.SetMinMax(Vector3.Min(a, Vector3.Min(b, c)), Vector3.Max(a, Vector3.Max(b, c)));
                bounds = box;
            }

            public bool Cuts(Triangle other) =>
                CutsEdge(other.a, other.b) || CutsEdge(other.b, other.c) || CutsEdge(other.c, other.a);

            bool HasCorner(Vector3 position) =>
                (a-position).sqrMagnitude < 1e-10f ||
                (b-position).sqrMagnitude < 1e-10f ||
                (c-position).sqrMagnitude < 1e-10f;

            public bool SharesCorner(Triangle other) =>
                HasCorner(other.a) || HasCorner(other.b) || HasCorner(other.c);

            bool CutsEdge(Vector3 start, Vector3 end)
            {
                var direction = end - start;
                var edge = b - a;
                var otherEdge = c - a;
                var perpendicular = Vector3.Cross(direction, otherEdge);
                float determinant = Vector3.Dot(edge, perpendicular);
                if (Mathf.Abs(determinant) < 1e-10f) return false;
                var fromCorner = start - a;
                float u = Vector3.Dot(fromCorner, perpendicular) / determinant;
                if (u < 0f || u > 1f) return false;
                var cross = Vector3.Cross(fromCorner, edge);
                float v = Vector3.Dot(direction, cross) / determinant;
                if (v < 0f || v > 1f - u) return false;
                float t = Vector3.Dot(otherEdge, cross) / determinant;
                return t > 0f && t < 1f;
            }
        }

        public static (Vector3[] points, int[] indices) PosedMesh(GameObject character, ClothingSlot slot)
        {
            var renderer = character.GetComponent<CharacterParts>().Get(CharacterOutfit.PartSlot(slot)).Single();
            return PosedMesh(character, renderer);
        }

        static (Vector3[] points, int[] indices) PosedMesh(GameObject character, SkinnedMeshRenderer renderer)
        {
            var mesh = new Mesh();
            try
            {
                renderer.BakeMesh(mesh);
                var points = mesh.vertices;
                var toCharacter = character.transform.worldToLocalMatrix * renderer.localToWorldMatrix;
                for (int i = 0; i < points.Length; i++) points[i] = toCharacter.MultiplyPoint3x4(points[i]);
                return (points, mesh.triangles);
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        static Triangle[] Bake(GameObject character, ClothingSlot slot)
        {
            return Triangles(PosedMesh(character, slot));
        }

        static Triangle[] Triangles((Vector3[] points, int[] indices) mesh, bool[] visible = null)
        {
            var (points, indices) = mesh;
            var triangles = new List<Triangle>(indices.Length / 3);
            for (int i = 0; i < indices.Length; i += 3)
            {
                int a = indices[i], b = indices[i + 1], c = indices[i + 2];
                if (visible == null || (visible[a] && visible[b] && visible[c]))
                    triangles.Add(new Triangle(points[a], points[b], points[c]));
            }
            return triangles.ToArray();
        }

        public static int Crossings(GameObject character) =>
            Crossings(Bake(character, ClothingSlot.Top), Bake(character, ClothingSlot.Bottom));

        public static int Crossings((Vector3[] points, int[] indices) top, (Vector3[] points, int[] indices) bottom) =>
            Crossings(Triangles(top), Triangles(bottom));

        public static (int tee, int shorts) SkinCrossings(GameObject character)
        {
            var body = BodyBind.BodyRenderer(character);
            var bind = BodyBind.Of(body);
            var zones = new BodyZones(bind);
            var hidden = character.GetComponent<CharacterOutfit>().Hidden;
            var visible = bind.Vertices.Select(p => (zones.At(p) & hidden) == 0).ToArray();
            var skin = Triangles(PosedMesh(character, body), visible);
            return (Crossings(Bake(character, ClothingSlot.Top), skin), Crossings(Bake(character, ClothingSlot.Bottom), skin));
        }

        static int Crossings(Triangle[] top, Triangle[] surface)
        {
            var bottom = surface.OrderBy(t => t.bounds.min.y).ToArray();
            int pairs = 0;
            foreach (var outer in top)
                foreach (var inner in bottom)
                {
                    if (inner.bounds.min.y > outer.bounds.max.y) break;
                    if (outer.bounds.Intersects(inner.bounds) && (outer.Cuts(inner) || inner.Cuts(outer))) pairs++;
                }
            return pairs;
        }

        public static (int skin, int self, float capMillimeters) Shoulders(GameObject character)
        {
            var anim = character.GetComponent<Animator>();
            var left = character.transform.InverseTransformPoint(anim.GetBoneTransform(HumanBodyBones.LeftUpperArm).position);
            var right = character.transform.InverseTransformPoint(anim.GetBoneTransform(HumanBodyBones.RightUpperArm).position);
            float height = (left.y + right.y) * .5f;
            float width = Mathf.Abs(left.x - right.x) * .5f;
            bool InArmhole(Vector3 p) => Mathf.Abs(p.x) > width*.57f && p.y > height-.20f && p.y < height+.11f;
            var tee = PosedMesh(character, ClothingSlot.Top);
            var shirt = Triangles(tee, tee.points.Select(InArmhole).ToArray());
            var skin = PosedMesh(character, BodyBind.BodyRenderer(character));
            var body = Triangles(skin, skin.points.Select(InArmhole).ToArray());
            var sorted = shirt.OrderBy(t => t.bounds.min.y).ToArray();
            int self = 0;
            for (int i = 0; i < sorted.Length; i++)
                for (int j = i+1; j < sorted.Length && sorted[j].bounds.min.y <= sorted[i].bounds.max.y; j++)
                    if (sorted[i].bounds.Intersects(sorted[j].bounds) && !sorted[i].SharesCorner(sorted[j]) &&
                        (sorted[i].Cuts(sorted[j]) || sorted[j].Cuts(sorted[i]))) self++;
            float Crest(Vector3[] points, float x) =>
                points.Where(p => Mathf.Abs(p.x-x) < .022f && p.y > height-.035f && p.y < height+.115f)
                      .Select(p => p.y).DefaultIfEmpty(height).Max();
            float leftGap = Crest(tee.points,left.x)-Crest(skin.points,left.x);
            float rightGap = Crest(tee.points,right.x)-Crest(skin.points,right.x);
            return (Crossings(shirt, body), self, 500f * (leftGap + rightGap));
        }

        // Compare the same sewn mesh under pose. Ignore near-zero edges
        // from seam splits where a fractional change is poorly conditioned.
        public static float EdgeStrain((Vector3[] points, int[] indices) reference, Vector3[] posed)
        {
            var strains = new List<float>();
            var seen = new HashSet<long>(LongKeys.Instance);   // long's own hash of (a << 32) | b is quadratic (LongKeys)
            for (int i = 0; i < reference.indices.Length; i += 3)
                for (int corner = 0; corner < 3; corner++)
                {
                    int a = reference.indices[i + corner];
                    int b = reference.indices[i + (corner + 1) % 3];
                    long pair = ((long)Mathf.Min(a,b) << 32) | (uint)Mathf.Max(a,b);
                    if (!seen.Add(pair)) continue;
                    float rest = Vector3.Distance(reference.points[a], reference.points[b]);
                    if (rest < .0015f) continue;
                    strains.Add(Mathf.Abs(Vector3.Distance(posed[a], posed[b]) / rest - 1f));
                }
            if (strains.Count == 0) return 0f;
            strains.Sort();
            return strains[Mathf.FloorToInt(.95f * (strains.Count - 1))];
        }
    }
}
