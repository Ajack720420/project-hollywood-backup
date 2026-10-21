#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using DetroitHouseBuilder;
using Unity.Netcode;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor.Expansion
{
    // Fenced backyards for the eight Eight Mile Court lots, from the house builder's own fence kit:
    //  - 1.8 m wood privacy fences between neighbours (one shared fence per pair) from beside each house to the alley, and
    //    along each yard's alley edge; every run has an open wood walk gate so chases can still cut through, and a bay that
    //    would hit a garage, shed or prop is skipped (the building closes the line);
    //  - each yard's vault obstacle moves into its rear fence line and is drawn as a low iron panel in the fence (hop the
    //    back fence to the alley), with flowers either side; its collider moves with it;
    //  - the grey "Backyard privacy screen" slabs (and their cube slats) are drawn as wood privacy fence bays.
    // All other existing colliders are kept exactly (fingerprinted); everything new lives under one replaceable root.
    //   Unity -batchmode -executeMethod ProjectHollywood.Editor.Expansion.YardFencePass.ApplyAndVerify -quit
    public static class YardFencePass
    {
        public const string RootName = "17 Yard fences and gates — wood privacy yards, rear gates and vault panels";
        public const string Output = "Recordings/YardFences_2026-10-20";
        const string CatalogPath = "Assets/DetroitHouseBuilder/Generated/KitCatalog.asset";
        const string LibraryPath = "Assets/DetroitHouseBuilder/Generated/MaterialLibrary.asset";
        const string ChainBay = "DHB_Fence_Chain_Bay_H122", ChainPost = "DHB_Fence_Chain_PostLine_H122", ChainEnd = "DHB_Fence_Chain_PostTerm_H122";
        const string ChainGate = "DHB_Gate_Chain_Walk_W090_H122";
        const string PrivacyGate = "DHB_Gate_WoodPriv_Walk_W090_H183";
        const string PrivacyBay = "DHB_Fence_WoodPriv_Bay_H183", PrivacyPost = "DHB_Fence_WoodPriv_Post_H183";
        const string DecoBay = "DHB_Fence_Deco_Bay_H107";
        static readonly List<string> Log = new List<string>();
        static readonly List<string> Failures = new List<string>();
        static KitSpawner _kit, _visualKit;

        [MenuItem("ProjectHollywood/Detroit expansion/Yard fences and gates")]
        public static void ApplyAndVerify()
        {
            Log.Clear(); Failures.Clear(); Directory.CreateDirectory(Output);
            string path = ExpansionBuilder.ScenePath;
            var diskTime = File.GetLastWriteTimeUtc(path); string diskHash = FileHash(path);
            string backup = Output + "/DetroitNeighborhood.before-fences.unity";
            if (!File.Exists(backup)) File.Copy(path, backup);
            var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            foreach (var old in scene.GetRootGameObjects().Where(g => g.name.StartsWith("17 Yard fences and gates")).ToArray()) Object.DestroyImmediate(old);
            Physics.SyncTransforms();
            string collisionBefore = CollisionSignature(scene, null, true);
            int networks = All(scene).Sum(t => t.GetComponents<NetworkObject>().Length);

            var catalog = AssetDatabase.LoadAssetAtPath<KitCatalog>(CatalogPath);
            var library = AssetDatabase.LoadAssetAtPath<MaterialLibrary>(LibraryPath);
            if (catalog == null || library == null) throw new InvalidOperationException("House builder kit catalog/material library missing");
            _kit = new KitSpawner(catalog, new MaterialResolver(library, null, catalog));
            _visualKit = new KitSpawner(catalog, new MaterialResolver(library, null, catalog)) { Colliders = false };
            foreach (var id in new[] { ChainBay, ChainPost, ChainEnd, ChainGate, PrivacyBay, PrivacyPost, PrivacyGate, DecoBay })
            {
                var piece = catalog.Get(id);
                if (piece == null) Failures.Add("Kit piece missing: " + id); else Log.Add($"kit {id}: bounds center {piece.bounds.center:F2} size {piece.bounds.size:F2}");
            }
            if (Failures.Count > 0) throw new InvalidOperationException(string.Join("\n", Failures));

            var root = new GameObject(RootName).transform;
            SideFences(scene, root);
            Physics.SyncTransforms();
            Dress(scene, root);
            Physics.SyncTransforms();

            if (CollisionSignature(scene, root, true) != collisionBefore) Failures.Add("Existing collision changed");
            if (All(scene).Sum(t => t.GetComponents<NetworkObject>().Length) != networks) Failures.Add("Network identities changed");
            if (_kit.Missing.Count > 0 || _visualKit.Missing.Count > 0) Failures.Add("Missing kit pieces: " + string.Join(", ", _kit.Missing.Concat(_visualKit.Missing)));
            File.WriteAllLines(Output + "/verification.txt", Log.Concat(Failures.Select(f => "FAIL: " + f)));
            if (Failures.Count > 0) throw new InvalidOperationException("Yard fence pass failed; scene not saved:\n" + string.Join("\n", Failures));
            if (File.GetLastWriteTimeUtc(path) != diskTime || FileHash(path) != diskHash)
                throw new InvalidOperationException("DetroitNeighborhood.unity changed on disk during this pass (another session saved it); nothing was saved.");
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Log.Add($"PASS: saved. Existing collision SHA256 {collisionBefore} unchanged; network objects {networks} unchanged.");
            File.WriteAllLines(Output + "/verification.txt", Log);
            Capture();
        }

        // ---------------------------------------------------------------- yard fences
        struct Line { public Vector3 a, b; public string lot; public float gateAt; public List<(float from, float to)> skip; }

        static void SideFences(UnityEngine.SceneManagement.Scene scene, Transform root)
        {
            var lots = All(scene).Where(t => t.name.StartsWith("Lot_0") && t.parent != null && t.parent.name.Contains("Modular Detroit lots")).OrderBy(t => t.name).ToList();
            if (lots.Count != 8) { Failures.Add($"Expected 8 lots, found {lots.Count}"); return; }
            var sides = new List<Line>(); var rears = new List<Line>();
            var vaults = All(scene).Where(t => t.name == "VaultObstacle").ToList();
            foreach (var lot in lots)
            {
                var lawn = LocalBounds(lot, lot.GetComponentsInChildren<Renderer>(true).Where(r => r.name.Contains("Lawn")));
                var house = lot.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "HOUSE");
                if (lawn.size == Vector3.zero || house == null) { Failures.Add($"{lot.name}: no lawn/house to measure"); continue; }
                var houseBounds = LocalBounds(lot, house.GetComponentsInChildren<Renderer>(true));
                float start = houseBounds.center.z, end = lawn.max.z - .3f, x0 = lawn.min.x + .15f, x1 = lawn.max.x - .15f;
                Log.Add($"{lot.name}: lawn x {lawn.min.x:F1}..{lawn.max.x:F1} z {lawn.min.z:F1}..{lawn.max.z:F1}; house z {houseBounds.min.z:F1}..{houseBounds.max.z:F1}");
                foreach (float x in new[] { x0, x1 })
                    sides.Add(new Line { a = lot.TransformPoint(new Vector3(x, 0, start)), b = lot.TransformPoint(new Vector3(x, 0, end)), lot = lot.name, gateAt = .2f });
                var rear = new Line { a = lot.TransformPoint(new Vector3(x0, 0, end)), b = lot.TransformPoint(new Vector3(x1, 0, end)), lot = lot.name, gateAt = .2f, skip = new List<(float, float)>() };
                var dir = rear.b - rear.a; dir.y = 0; float len = dir.magnitude; dir /= len;
                // This yard's vault obstacle becomes a low panel in its back fence (a hop-over shortcut to the alley).
                var vault = vaults.Where(v => { var l = lot.InverseTransformPoint(v.position); return l.x > x0 + 1.6f && l.x < x1 - 1.6f && Mathf.Abs(l.z - end) < 6f; })
                    .OrderBy(v => Mathf.Abs(lot.InverseTransformPoint(v.position).z - end)).FirstOrDefault();
                if (vault != null)
                {
                    var local = lot.InverseTransformPoint(vault.position);
                    var target = lot.TransformPoint(new Vector3(local.x, local.y, end));
                    Log.Add($"  vault {vault.position:F1} -> rear fence line {target:F1}");
                    vault.position = new Vector3(target.x, vault.position.y, target.z);
                    Physics.SyncTransforms();
                    float along = Vector3.Dot(vault.position - rear.a, dir);
                    rear.skip.Add((along - 1.6f, along + 1.6f));
                    if (Mathf.Abs(along - len * rear.gateAt) < 3f) rear.gateAt = along > len * .5f ? .15f : .8f;
                }
                rears.Add(rear);
            }
            // Neighbouring lots sit 1.8 m apart: their two edges become one fence on the shared line (wider gaps, like the
            // central footpath, keep a fence on each side).
            var unique = new List<Line>(); var used = new HashSet<int>();
            for (int i = 0; i < sides.Count; i++)
            {
                if (used.Contains(i)) continue;
                var l = sides[i];
                int pair = Enumerable.Range(i + 1, sides.Count - i - 1).Where(j => !used.Contains(j))
                    .FirstOrDefault(j => Vector3.Distance(Mid(sides[j]), Mid(l)) < 2.2f && Mathf.Abs(Vector3.Dot((sides[j].b - sides[j].a).normalized, (l.b - l.a).normalized)) > .95f);
                if (pair > i)
                {
                    used.Add(pair); var o = sides[pair];
                    bool same = Vector3.Dot(o.b - o.a, l.b - l.a) > 0;
                    l = new Line { a = (l.a + (same ? o.a : o.b)) * .5f, b = (l.b + (same ? o.b : o.a)) * .5f, lot = l.lot + " / " + o.lot, gateAt = l.gateAt };
                }
                unique.Add(l);
            }
            int index = 0;
            foreach (var line in unique) BuildFence(root, line, $"Side fence {++index}");
            foreach (var line in rears) BuildFence(root, line, "Rear fence");
            Log.Add($"Yard fences: {unique.Count} side runs, {rears.Count} rear runs");
        }

        static Vector3 Mid(Line l) => (l.a + l.b) * .5f;

        static void BuildFence(Transform root, Line line, string name)
        {
            var group = new GameObject($"{name} ({line.lot})").transform; group.SetParent(root, false);
            Vector3 dir = line.b - line.a; dir.y = 0; float length = dir.magnitude; dir /= length;
            var rot = Quaternion.LookRotation(Vector3.Cross(Vector3.up, dir));   // bay long axis (local x) along the line
            float bay = _kit.Piece(PrivacyBay).bounds.size.x, gate = _kit.Piece(PrivacyGate).bounds.size.x;
            float gateAt = length * line.gateAt;
            bool gateDone = false;
            int bays = 0, skipped = 0, gates = 0; float s = 0;
            Post(group, Ground(line.a), rot, PrivacyPost);
            while (s + .2f < length)
            {
                if (line.skip != null && line.skip.Any(k => s + .05f >= k.from && s < k.to))
                {
                    s = line.skip.First(k => s + .05f >= k.from && s < k.to).to;   // the vault panel stands here
                    Post(group, Ground(line.a + dir * s), rot, PrivacyPost); continue;
                }
                if (!gateDone && s + bay > gateAt)
                {
                    // Open walk gate: a gap the width of the gate, its leaf swung back into the yard (no collision).
                    var hinge = Ground(line.a + dir * s);
                    Post(group, hinge, rot, PrivacyPost); Post(group, Ground(hinge + dir * (gate + .1f)), rot, PrivacyPost);
                    var leaf = _visualKit.Spawn(PrivacyGate, group, Vector3.zero, Quaternion.identity, name: "Open walk gate", colliders: false);
                    if (leaf)
                    {
                        var p = _kit.Piece(PrivacyGate).bounds;
                        leaf.transform.rotation = rot * Quaternion.Euler(0, -100, 0);
                        leaf.transform.position = hinge - leaf.transform.rotation * new Vector3(p.min.x, 0, p.center.z);
                    }
                    s += gate + .1f; gates++; gateDone = true; continue;
                }
                float len = Mathf.Min(bay, length - s);
                if (line.skip != null) foreach (var k in line.skip) if (k.from > s && k.from < s + len) len = k.from - s;
                var at = Ground(line.a + dir * (s + len * .5f));
                if (len < .4f || Blocked(at, rot, len)) { skipped++; s += Mathf.Max(len, .1f); continue; }
                var b = _kit.Spawn(PrivacyBay, group, Vector3.zero, Quaternion.identity, name: "Wood privacy bay");
                if (b)
                {
                    var p = _kit.Piece(PrivacyBay).bounds;
                    b.transform.rotation = rot; b.transform.localScale = new Vector3(len / bay, 1, 1);
                    b.transform.position = at - rot * new Vector3(p.center.x * len / bay, 0, p.center.z);
                    bays++;
                }
                s += len;
                Post(group, Ground(line.a + dir * Mathf.Min(s, length)), rot, PrivacyPost);
            }
            Log.Add($"  {group.name}: {length:F1} m, {bays} bays, {gates} gate(s), {skipped} bays skipped (blocked)");
        }

        static void Post(Transform parent, Vector3 at, Quaternion rot, string id)
        {
            var post = _kit.Spawn(id, parent, Vector3.zero, Quaternion.identity, name: "Fence post");
            if (!post) return;
            var p = _kit.Piece(id).bounds;
            post.transform.rotation = rot; post.transform.position = at - rot * new Vector3(p.center.x, 0, p.center.z);
        }

        static Vector3 Ground(Vector3 p)
        {
            var hits = Physics.RaycastAll(new Vector3(p.x, 3f, p.z), Vector3.down, 6f, ~0, QueryTriggerInteraction.Ignore);
            var floor = hits.Where(h => h.normal.y > .8f).OrderByDescending(h => h.point.y).Select(h => (float?)h.point.y).FirstOrDefault(y => y < .6f);
            return new Vector3(p.x, floor ?? 0f, p.z);
        }

        // Something already stands where the bay would go (a shed, garage, table, locker, hedge...).
        static bool Blocked(Vector3 at, Quaternion rot, float len) =>
            Physics.CheckBox(at + Vector3.up * .75f, new Vector3(len * .5f - .1f, .55f, .12f), rot, ~0, QueryTriggerInteraction.Ignore);

        // ---------------------------------------------------------------- dressing the primitive blocks
        static void Dress(UnityEngine.SceneManagement.Scene scene, Transform root)
        {
            var group = new GameObject("Modelled privacy and garden fences").transform; group.SetParent(root, false);
            int screens = 0, walls = 0, slats = 0;
            foreach (var t in All(scene).Where(t => !t.IsChildOf(root)).ToList())
            {
                var r = t.GetComponent<MeshRenderer>(); if (r == null) continue;
                if (t.name == "Backyard privacy screen") { Cover(group, t, PrivacyBay, PrivacyPost, "Wood privacy fence"); r.enabled = false; screens++; }
                else if (t.name == "Vaultable garden wall") { Planting(Cover(group, t, DecoBay, null, "Iron garden fence (vault)"), t); r.enabled = false; walls++; }
                else if (t.name == "Fence slat") { r.enabled = false; slats++; }
            }
            Log.Add($"Dressed: {screens} privacy screens, {walls} vault walls; {slats} cube slats hidden (colliders kept)");
            if (screens != 8 || walls != 8) Failures.Add($"Expected 8 screens and 8 vault walls, found {screens} and {walls}");
        }

        // Draws fence bays over a primitive block's long axis, standing on its base. Visual only: the block keeps its collider.
        static Transform Cover(Transform parent, Transform block, string bayId, string postId, string name)
        {
            var size = Vector3.Scale(block.GetComponent<MeshFilter>().sharedMesh.bounds.size, block.lossyScale);
            bool alongX = size.x >= size.z; float length = alongX ? size.x : size.z;
            var dir = alongX ? block.right : block.forward; dir.y = 0; dir.Normalize();
            var rot = Quaternion.LookRotation(Vector3.Cross(Vector3.up, dir));
            var bottom = block.position - Vector3.up * size.y * .5f;
            float bay = _kit.Piece(bayId).bounds.size.x; int count = Mathf.Max(1, Mathf.RoundToInt(length / bay));
            float each = length / count;
            var group = new GameObject($"{name} at {block.position:F0}").transform; group.SetParent(parent, false);
            for (int i = 0; i < count; i++)
            {
                var b = _visualKit.Spawn(bayId, group, Vector3.zero, Quaternion.identity, name: name, colliders: false);
                if (!b) continue;
                var p = _visualKit.Piece(bayId).bounds;
                var center = bottom + dir * (-length * .5f + each * (i + .5f));
                b.transform.rotation = rot; b.transform.localScale = new Vector3(each / bay, 1, 1);
                b.transform.position = center - rot * new Vector3(p.center.x * each / bay, p.min.y, p.center.z);
            }
            if (postId == null) return group;
            for (int i = 0; i <= count; i++)
            {
                var post = _visualKit.Spawn(postId, group, Vector3.zero, Quaternion.identity, name: "Fence post", colliders: false);
                if (!post) continue;
                var p = _visualKit.Piece(postId).bounds;
                post.transform.rotation = rot;
                post.transform.position = bottom + dir * (-length * .5f + each * i) - rot * new Vector3(p.center.x, p.min.y, p.center.z);
            }
            return group;
        }

        // A garden fence needs a garden: a yew at each end and low flowers along both sides (visual only, so vaulting and
        // landing are unchanged).
        static void Planting(Transform group, Transform block)
        {
            var size = Vector3.Scale(block.GetComponent<MeshFilter>().sharedMesh.bounds.size, block.lossyScale);
            bool alongX = size.x >= size.z; float length = alongX ? size.x : size.z;
            var dir = alongX ? block.right : block.forward; dir.y = 0; dir.Normalize();
            var side = Vector3.Cross(Vector3.up, dir); var rot = Quaternion.LookRotation(side);
            var ground = block.position - Vector3.up * size.y * .5f;
            for (int i = 0; i < 3; i++)
                foreach (float s in new[] { -.45f, .45f })
                    _visualKit.Spawn(i % 2 == 0 ? "DHB_Flowers_A" : "DHB_Flowers_B", group, Vector3.zero, Quaternion.identity, name: "Flower bed", colliders: false)?.transform
                        .SetPositionAndRotation(ground + dir * (-length * .5f + length * (i + .5f) / 3f) + side * s, rot);
        }

        // ---------------------------------------------------------------- review shots
        static void Capture()
        {
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat; RenderSettings.ambientLight = new Color(.8f, .8f, .8f); RenderSettings.fog = false;
            foreach (var (name, from, at) in new[] {
                ("yards_north", new Vector3(0, 30, -6), new Vector3(0, 0, 26)), ("yards_south", new Vector3(0, 30, 6), new Vector3(0, 0, -26)),
                ("fence_close_north", new Vector3(-14, 4, 12), new Vector3(-20, 0, 26)), ("fence_close_south", new Vector3(14, 4, -12), new Vector3(20, 0, -28)),
                ("privacy_fence", new Vector3(-31, 3, 24), new Vector3(-31, 1, 29.5f)), ("vault_fence", new Vector3(-12, 2.5f, 32), new Vector3(-12, .5f, 36)) })
            {
                var go = new GameObject("Review camera"); var cam = go.AddComponent<Camera>(); cam.fieldOfView = 55; cam.farClipPlane = 300;
                go.transform.position = from; go.transform.LookAt(at);
                var rt = new RenderTexture(1600, 900, 24) { antiAliasing = 4 }; cam.targetTexture = rt; cam.Render();
                RenderTexture.active = rt; var tex = new Texture2D(1600, 900, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0); tex.Apply();
                File.WriteAllBytes(Output + "/" + name + ".png", tex.EncodeToPNG());
                Object.DestroyImmediate(go);
            }
        }

        // ---------------------------------------------------------------- helpers
        static Bounds LocalBounds(Transform frame, IEnumerable<Renderer> renderers)
        {
            bool any = false; var bounds = new Bounds();
            foreach (var r in renderers)
            {
                var mf = r.GetComponent<MeshFilter>(); if (mf == null || mf.sharedMesh == null) continue;
                var local = mf.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var corner = local.center + Vector3.Scale(local.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    var p = frame.InverseTransformPoint(r.transform.TransformPoint(corner));
                    if (!any) { bounds = new Bounds(p, Vector3.zero); any = true; } else bounds.Encapsulate(p);
                }
            }
            return bounds;
        }

        static IEnumerable<Transform> All(UnityEngine.SceneManagement.Scene scene) => scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true));

        static string CollisionSignature(UnityEngine.SceneManagement.Scene scene, Transform exclude, bool skipVaults = false)
        {
            string V(Vector3 v) => $"{v.x:F5},{v.y:F5},{v.z:F5}";
            string PathOf(Transform t) { string p = t.name; while (t.parent) { t = t.parent; p = t.name + "/" + p; } return p; }
            var lines = All(scene).Where(t => (exclude == null || !t.IsChildOf(exclude)) && !(skipVaults && IsVault(t))).SelectMany(t => t.GetComponents<Collider>())
                .Select(c => PathOf(c.transform) + "|" + c.GetType().Name + "|" + c.enabled + "|" + c.isTrigger + "|" + V(c.transform.position) + "|" + V(c.transform.eulerAngles) + "|" + V(c.bounds.center) + "|" + V(c.bounds.size))
                .OrderBy(s => s, StringComparer.Ordinal);
            using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(string.Join("\n", lines)))).Replace("-", "");
        }

        static bool IsVault(Transform t) { for (; t != null; t = t.parent) if (t.name == "VaultObstacle") return true; return false; }

        static string FileHash(string path) { using (var sha = SHA256.Create()) using (var f = File.OpenRead(path)) return BitConverter.ToString(sha.ComputeHash(f)).Replace("-", ""); }
    }
}
#endif
