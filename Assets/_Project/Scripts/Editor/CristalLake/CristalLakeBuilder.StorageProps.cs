#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ProjectHollywood.Editor.FreakwoodHills;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;
using L = ProjectHollywood.Gameplay.CristalLakeLayout;

namespace ProjectHollywood.Editor.CristalLake
{
    public static partial class CristalLakeBuilder
    {
        const string StorageReview = "Recordings/GeneratorProps_2026-11-09";

        static Material FuelCanPaint() => YachtPbr("FuelCanRed", new Color(.6f, .06f, .04f), "MarineCoating", .66f);
        static Material ToolboxPaint() => YachtPbr("ToolboxBlue", new Color(.06f, .12f, .32f), "MarineCoating", .72f);

        // A closed section with the underside of the grip open to the shoulder beneath it.
        static List<Vector2> StorageGrip(float left, float right, float bottom, float top, float bar)
        {
            float radius = bar * 1.1f;
            var p = new List<Vector2> { new Vector2(left, bottom), new Vector2(left, top - radius) };
            void Arc(Vector2 c, float r, float from, float to)
            {
                for (int k = 1; k <= 4; k++)
                {
                    float a = Mathf.Lerp(from, to, k / 4f) * Mathf.Deg2Rad;
                    p.Add(c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r);
                }
            }
            Arc(new Vector2(left + radius, top - radius), radius, 180, 90);
            p.Add(new Vector2(right - radius, top));
            Arc(new Vector2(right - radius, top - radius), radius, 90, 0);
            p.Add(new Vector2(right, bottom));
            p.Add(new Vector2(right - bar, bottom));
            float inner = radius - bar;
            p.Add(new Vector2(right - bar, top - radius));
            Arc(new Vector2(right - radius, top - radius), inner, 0, 90);
            p.Add(new Vector2(left + radius, top - bar));
            Arc(new Vector2(left + radius, top - radius), inner, 90, 180);
            p.Add(new Vector2(left + bar, bottom));
            return p;
        }

        static void StorageCopy(Geo target, Geo local, Vector3 foot, Quaternion rotation, Vector3 scale)
        {
            var mesh = local.ToMesh("Storage local geometry");
            var v = mesh.vertices; var n = mesh.normals; var uv = mesh.uv; var t = mesh.triangles;
            Vector3 Point(int i) => foot + rotation * Vector3.Scale(v[i], scale);
            Vector3 Normal(int i) => rotation * new Vector3(n[i].x / scale.x, n[i].y / scale.y, n[i].z / scale.z).normalized;
            for (int i = 0; i < t.Length; i += 3)
            {
                int a = t[i], b = t[i + 1], c = t[i + 2];
                target.TriSmoothUV(Point(a), Point(b), Point(c), Normal(a), Normal(b), Normal(c), uv[a], uv[b], uv[c]);
            }
            Object.DestroyImmediate(mesh);
        }

        static void FuelCanGeometry(Geo paint, Geo dark, Vector3 foot, Quaternion rotation, Vector3 size)
        {
            var local = new Geo(.5f); var seals = new Geo(.5f);
            // Pressed steel body: rolled lower edge, straight sides, and a continuous sloping shoulder.
            var sections = new[] {
                new Vector3(.332f, .004f, .182f), new Vector3(.348f, .012f, .198f),
                new Vector3(.35f, .024f, .2f), new Vector3(.35f, .338f, .2f),
                new Vector3(.346f, .352f, .196f), new Vector3(.302f, .398f, .173f),
                new Vector3(.28f, .412f, .16f) };
            var rows = sections.Select(s => {
                var ring = SeatingOutline(s.x, s.z, .023f).Select(p => new Vector3(p.x, s.y, p.y)).ToList();
                ring.Add(ring[0]); return ring.ToArray();
            }).ToArray();
            local.Loft(rows, new Vector3(0, .2f, 0));
            local.Poly(Vector3.down, rows[0].Take(rows[0].Length - 1).ToArray());
            local.Poly(Vector3.up, rows[rows.Length - 1].Take(rows[0].Length - 1).ToArray());
            // The handle is an actual open grip, not a solid rectangle painted onto the can.
            local.Slab(new Vector3(0, 0, -.016f), Vector3.right, Vector3.up, Vector3.forward, .032f,
                StorageGrip(-.035f, .132f, .398f, .49f, .024f));
            var neck = new Vector3(-.092f, .409f, 0);
            seals.Lathe(neck, new[] { new Vector2(.033f, 0), new Vector2(.033f, .008f) }, 24, true, true);
            local.Lathe(neck + Vector3.up * .006f, new[] {
                new Vector2(.026f, 0), new Vector2(.027f, .011f), new Vector2(.037f, .015f),
                new Vector2(.037f, .024f), new Vector2(.032f, .03f) }, 24, true, true);
            // Low embossed ribs remain part of the painted shell, with only 3 mm relief.
            foreach (int side in new[] { -1, 1 })
                foreach (float angle in new[] { -42f, 42f })
                    local.Soft(new Vector3(0, .186f, side * .099f), new Vector3(.018f, .298f, .008f),
                        Quaternion.Euler(0, 0, angle), .0035f);
            var scale = new Vector3(size.x / .35f, size.y / .5f, size.z / .2f);
            StorageCopy(paint, local, foot, rotation, scale);
            StorageCopy(dark, seals, foot, rotation, scale);
        }

        static void ToolboxGeometry(Geo paint, Geo dark, Geo metal, Vector3 foot)
        {
            paint.Soft(foot + Vector3.up * .071f, new Vector3(.55f, .142f, .24f), Quaternion.identity, .011f);
            dark.Soft(foot + Vector3.up * .146f, new Vector3(.544f, .009f, .234f), Quaternion.identity, .004f);
            paint.Soft(foot + Vector3.up * .169f, new Vector3(.558f, .04f, .248f), Quaternion.identity, .011f);
            dark.Slab(foot + new Vector3(0, 0, -.012f), Vector3.right, Vector3.up, Vector3.forward, .024f,
                StorageGrip(-.089f, .089f, .179f, .243f, .017f));
            foreach (int side in new[] { -1, 1 })
            {
                float x = side * .173f;
                dark.Soft(foot + new Vector3(x, .147f, -.12f), new Vector3(.043f, .053f, .009f), Quaternion.identity, .004f);
                metal.Soft(foot + new Vector3(x, .147f, -.128f), new Vector3(.031f, .041f, .012f), Quaternion.identity, .004f);
                metal.RBox(foot + new Vector3(x, .151f, -.136f), new Vector3(.02f, .008f, .009f));
                Tube(metal, foot + new Vector3(x - .032f, .15f, .124f), foot + new Vector3(x + .032f, .15f, .124f), .009f, 12);
            }
        }

        sealed class FuelCanSpec
        {
            public string name; public Vector3 oldFoot, foot, size; public Quaternion rotation;
        }

        static List<FuelCanSpec> GeneratorFuelCans()
        {
            var c = L.GeneratorShed; var specs = new List<FuelCanSpec>();
            foreach (var p in new[] { c + new Vector3(1.6f, 0, 2.1f), c + new Vector3(2, 0, 2.4f), c + new Vector3(-2.6f, 0, 2) })
                specs.Add(new FuelCanSpec { name = "Ground can " + specs.Count, oldFoot = p,
                    foot = new Vector3(p.x, Height(p.x, p.z), p.z), size = new Vector3(.35f, .5f, .2f), rotation = Quaternion.Euler(0, p.x * 40, 0) });
            for (int k = 0; k < 3; k++)
            {
                var old = c + new Vector3(-1.4f + k * .38f, 1.77f, 1.3f);
                specs.Add(new FuelCanSpec { name = "Shelf can " + k, oldFoot = old, foot = old + Vector3.up * .003f,
                    size = new Vector3(.3f, .36f, .16f), rotation = Quaternion.identity });
            }
            return specs;
        }

        static void AuditStorage(List<FuelCanSpec> specs, List<string> report)
        {
            foreach (var spec in specs)
            {
                var paint = new Geo(); var dark = new Geo();
                FuelCanGeometry(paint, dark, Vector3.zero, Quaternion.identity, spec.size);
                var mesh = paint.ToMesh(spec.name); var seals = dark.ToMesh("Cap seal");
                try
                {
                    ValidateClosedSkiMesh(mesh, spec.name); ValidateClosedSkiMesh(seals, spec.name + " cap seal");
                    // The opening must be visibly empty, while the upper bar remains connected.
                    var probe = new GameObject("Temporary storage shape audit");
                    try
                    {
                        var collider = probe.AddComponent<MeshCollider>(); collider.sharedMesh = mesh;
                        Vector3 Scaled(float x, float y, float z) => Vector3.Scale(new Vector3(x, y, z),
                            new Vector3(spec.size.x / .35f, spec.size.y / .5f, spec.size.z / .2f));
                        if (collider.Raycast(new Ray(Scaled(.045f, .448f, -.3f), Vector3.forward), out _, .6f))
                            throw new InvalidOperationException(spec.name + " handle opening is blocked");
                        if (!collider.Raycast(new Ray(Scaled(.045f, .479f, -.3f), Vector3.forward), out _, .6f))
                            throw new InvalidOperationException(spec.name + " handle bar is missing");
                    }
                    finally { Object.DestroyImmediate(probe); }
                    report.Add(spec.name + ": PASS closed surfaces, consistent facing and open handle grip");
                }
                finally { Object.DestroyImmediate(mesh); Object.DestroyImmediate(seals); }
            }
            var body = new Geo(); var trim = new Geo(); var hardware = new Geo();
            ToolboxGeometry(body, trim, hardware, Vector3.zero);
            foreach (var geo in new[] { body, trim, hardware })
            {
                var mesh = geo.ToMesh("Toolbox part");
                try { ValidateClosedSkiMesh(mesh, "Toolbox"); } finally { Object.DestroyImmediate(mesh); }
            }
            report.Add("Toolbox: PASS closed body, lid, grip and hardware surfaces");
        }

        [MenuItem("ProjectHollywood/Cristal Lake/Refine existing generator storage")]
        public static void RefineGeneratorStorage()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single); ResetState();
            Directory.CreateDirectory(StorageReview);
            Material Shared(string name) => Existing(Mats + "/CL_" + name + ".mat");
            var red = FuelCanPaint(); var blue = ToolboxPaint(); var dark = Shared("BlackEnamel"); var hardware = Shared("BlackIron");
            var specs = GeneratorFuelCans(); var report = new List<string>(); AuditStorage(specs, report);
            var old = new GeoSet(1.5f); var refined = new GeoSet(1.5f);
            foreach (var spec in specs)
            {
                old[red].Bevel(spec.oldFoot + Vector3.up * spec.size.y * .5f, spec.size, spec.rotation, spec.size.y > .4f ? .03f : .025f);
                FuelCanGeometry(refined[red], refined[dark], spec.foot, spec.rotation, spec.size);
            }
            var boxFoot = L.GeneratorShed + new Vector3(.65f, 1.778f, 1.3f);
            old[blue].Bevel(L.GeneratorShed + new Vector3(.65f, 1.87f, 1.3f), new Vector3(.55f, .2f, .24f), Quaternion.identity, .02f);
            ToolboxGeometry(refined[blue], refined[dark], refined[hardware], boxFoot);
            foreach (var material in old.parts.Keys.Union(refined.parts.Keys))
            {
                var filter = GameObject.Find("Generator shed - " + material.name.Replace("CL_", ""))?.GetComponent<MeshFilter>()
                    ?? throw new InvalidOperationException("Missing existing storage renderer: " + material.name);
                string originalPath = AssetDatabase.GetAssetPath(filter.sharedMesh).Replace("_StoragePolish.asset", ".asset");
                var source = AssetDatabase.LoadAssetAtPath<Mesh>(originalPath);
                var legacy = old.parts.TryGetValue(material, out var before) ? before.ToMesh("Old storage") : null;
                var replacement = refined.parts.TryGetValue(material, out var after) ? after.ToMesh("Refined storage") : null;
                var result = ReplaceSmallBoatParts(source, legacy, replacement, report); result.name = source.name + "_StoragePolish";
                if (legacy) Object.DestroyImmediate(legacy); if (replacement) Object.DestroyImmediate(replacement);
                if (result.uv.Length != result.vertexCount || result.tangents.Length != result.vertexCount)
                    throw new InvalidOperationException("Storage UVs or tangents are missing");
                string path = originalPath.Replace(".asset", "_StoragePolish.asset"); var saved = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if (saved) { EditorUtility.CopySerialized(result, saved); Object.DestroyImmediate(result); EditorUtility.SetDirty(saved); }
                else { saved = result; AssetDatabase.CreateAsset(saved, path); }
                filter.sharedMesh = saved;
            }
            Physics.SyncTransforms();
            var shelfProbe = new GameObject("Temporary storage support audit");
            try
            {
                var shelf = shelfProbe.AddComponent<MeshCollider>();
                shelf.sharedMesh = GameObject.Find("Generator shed - WeatheredPlanks").GetComponent<MeshFilter>().sharedMesh;
                foreach (var spec in specs)
                {
                    var ray = new Ray(spec.foot + Vector3.up * .015f, Vector3.down);
                    bool supported = spec.name.StartsWith("Shelf", StringComparison.Ordinal)
                        ? shelf.Raycast(ray, out var hit, .04f) : Physics.Raycast(ray, out hit, .04f);
                    if (!supported || Mathf.Abs(spec.foot.y - hit.point.y) > .009f)
                        throw new InvalidOperationException(spec.name + " lacks ground/shelf support");
                    report.Add(spec.name + ": PASS support within 9 mm");
                }
                if (!shelf.Raycast(new Ray(boxFoot + Vector3.up * .015f, Vector3.down), out var support, .04f)
                    || Mathf.Abs(boxFoot.y - support.point.y) > .009f) throw new InvalidOperationException("Toolbox lacks shelf support");
            }
            finally { Object.DestroyImmediate(shelfProbe); }
            report.Add("Toolbox: PASS shelf support within 9 mm");
            AssetDatabase.SaveAssets(); EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
            File.WriteAllLines(StorageReview + "/geometry-validation.txt", report);
            Debug.Log("[StorageProps] Refined six existing fuel cans and one toolbox; surrounding geometry preserved.");
        }

        public static void ReviewGeneratorStorage()
        {
            int failures = CristalLakeValidation.Run(); File.Copy(Output + "/validation.txt", StorageReview + "/scene-validation.txt", true);
            if (failures > 0) throw new InvalidOperationException("Scene validation failures: " + failures);
            ProjectHollywood.Editor.OcclusionCullingBake.BakeCristalLake(); CristalLakeValidation.Capture();
        }
    }
}
#endif
