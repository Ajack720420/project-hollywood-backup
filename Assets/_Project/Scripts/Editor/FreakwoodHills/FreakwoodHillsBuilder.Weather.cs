#if UNITY_EDITOR
using ProjectHollywood.Gameplay;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using L = ProjectHollywood.Gameplay.FreakwoodHillsLayout;

namespace ProjectHollywood.Editor.FreakwoodHills
{
    // The sun shower's scene side: the presenter (SunShowerPresenter) with the materials that carry its shaders into a build, the
    // far rain's streak texture, and the puddles lying on the paving. The rain, the thunder and the rainbow are all runtime; the wet
    // look of the ground itself is just the materials' smoothness (Materials).
    public static partial class FreakwoodHillsBuilder
    {
        static void SunShower()
        {
            var go = new GameObject("Sun shower"); go.transform.SetParent(day, false);
            var shower = go.AddComponent<SunShowerPresenter>();
            shower.farRainMaterial = ShaderMaterial("RainCurtain", "ProjectHollywood/Rain curtain");
            shower.farRainMaterial.SetTexture("_MainTex", Sheet("RainStreaks_v1", 512, 512, RainStreaks, true));
            shower.farRainMaterial.SetColor("_Tint", new Color(.92f, .95f, 1f, .34f));
            shower.farRainMaterial.SetFloat("_Speed", .6f);
            shower.boltMaterial = ShaderMaterial("LightningBolt", "ProjectHollywood/Lightning bolt");
            RainPuddles();
        }

        static Material ShaderMaterial(string name, string shaderName)
        {
            string path = Mats + "/FH_" + name + ".mat";
            var shader = Shader.Find(shaderName) ?? throw new System.InvalidOperationException(shaderName + " shader missing");
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
            m.shader = shader;
            EditorUtility.SetDirty(m);
            return m;
        }

        // Thin soft streaks of random length and strength, tiling: two reads of this at different speeds make the far rain.
        static Color[] RainStreaks()
        {
            const int n = 512;
            var px = new Color[n * n];
            var random = new System.Random(911);
            for (int s = 0; s < 420; s++)
            {
                int x = random.Next(n), y0 = random.Next(n), length = 44 + random.Next(150);
                float strength = .2f + (float)random.NextDouble() * .8f;
                for (int k = 0; k < length; k++)
                {
                    float along = Mathf.Sin((k + .5f) / length * Mathf.PI);
                    int y = (y0 + k) % n;
                    for (int w = -1; w <= 1; w++)
                    {
                        int at = y * n + (x + w + n) % n;
                        px[at].r = Mathf.Min(1f, px[at].r + strength * along * (w == 0 ? 1f : .35f));
                    }
                }
            }
            for (int i = 0; i < px.Length; i++) { px[i].g = px[i].b = px[i].r; px[i].a = 1f; }
            return px;
        }

        // Puddles only where the ground is hard and level for their whole width: random spots on the paving, each tested with a ray
        // down at its middle and round its rim, so nothing lands on a roof, a kerb, a stair or under a car.
        static void RainPuddles()
        {
            Physics.SyncTransforms();
            var root = Group(day, "Rain puddles");
            var set = new GeoSet(2.4f);
            var puddle = ShaderMaterial("RainPuddle", "ProjectHollywood/Rain puddle");
            int made = 0;
            void Scatter(float x0, float z0, float x1, float z1, int tries)
            {
                for (int i = 0; i < tries; i++)
                {
                    float x = Rand(x0, x1), z = Rand(z0, z1), rx = Rand(.45f, 1.5f), rz = Rand(.4f, 1.2f);
                    if (L.Pool.Contains(new Vector3(x, 0f, z), Mathf.Max(rx, rz) + .4f) || !LevelGround(x, z, Mathf.Max(rx, rz), out float y)) continue;
                    set[puddle].Puddle(new Vector3(x, y + .045f, z), rx, rz, Rand(0f, 360f), 300 + made);
                    made++;
                }
            }
            Scatter(L.WalkWest + .6f, -76f, L.WalkEast - .6f, 76f, 58);   // the Walk of Fame
            Scatter(36f, -L.CrossRoadHalf + .3f, 80f, L.CrossRoadHalf - .3f, 26);   // Rodeo Drip
            Scatter(L.PalmDrive.minX + .4f, L.PalmDrive.minZ + 1f, L.PalmDrive.maxX - .4f, L.PalmDrive.maxZ, 14);
            Scatter(L.ValetLot.minX + 1f, L.ValetLot.minZ + 1f, L.ValetLot.maxX - 1f, L.ValetLot.maxZ - 1f, 18);
            Scatter(L.MotorCourt.minX, L.MotorCourt.minZ + 2f, L.MotorCourt.maxX, L.MotorCourt.maxZ - 2f, 20);
            Scatter(-82f, -L.LaneHalf + .3f, -48f, L.LaneHalf - .3f, 18);   // Bel Air Ln
            Scatter(L.Terrace.minX + 1f, L.Terrace.minZ + .5f, L.Terrace.maxX - 1f, L.GardenFront - 3f, 18);
            Scatter(L.Pool.minX - 3f, L.Pool.minZ - 4f, L.Pool.maxX + 3f, L.Pool.minZ - .8f, 8);   // the pool deck, in front
            Scatter(L.Pool.minX - 3f, L.Pool.maxZ + .8f, L.Pool.maxX + 3f, L.Pool.maxZ + 4f, 8);   // and behind
            Emit(set, root, "Rain puddles", ShadowCastingMode.Off, false);
            log.Add($"rain puddles: {made}");
        }

        static bool LevelGround(float x, float z, float radius, out float y)
        {
            y = 0f;
            if (!GroundHit(x, z, out y)) return false;
            foreach (var (dx, dz) in new[] { (radius, 0f), (-radius, 0f), (0f, radius), (0f, -radius), (radius * .7f, radius * .7f), (-radius * .7f, -radius * .7f) })
                if (!GroundHit(x + dx, z + dz, out float rim) || Mathf.Abs(rim - y) > .012f) return false;
            return true;
        }

        static bool GroundHit(float x, float z, out float y)
        {
            y = 0f;
            if (!Physics.Raycast(new Vector3(x, 40f, z), Vector3.down, out var hit, 60f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return false;
            y = hit.point.y;
            return hit.normal.y > .99f && y < 1.6f;
        }
    }
}
#endif
