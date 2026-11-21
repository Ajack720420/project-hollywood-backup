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
        const string FurnitureReview = "Recordings/TrailFurniture_2026-11-09";

        static Material TrailBenchWood() => Flint(Mat("BenchSlats",new Color(.45f,.44f,.46f),.3f),
            "Wood095",tiling:2,normalScale:.28f,contrast:.35f,occlusion:.2f);

        static void FurnitureBoard(Geo wood, Vector3 top, Quaternion rotation, float length, float width, float depth, float radius)
        {
            // Shape and unwrap the board before rotating it: the wood grain always follows its long axis.
            var local = new Geo(wood.tile);
            SeatingBoard(local,Vector3.zero,Quaternion.identity,length,width,depth,radius);
            StorageCopy(wood,local,top,rotation,Vector3.one);
        }

        static void FurnitureBeam(Geo wood, Vector3 a, Vector3 b, float width, float depth)
        {
            var direction = (b - a).normalized;
            var up = Vector3.ProjectOnPlane(Vector3.up,direction);
            if (up.sqrMagnitude < .001f) up = Vector3.ProjectOnPlane(Vector3.forward,direction);
            up.Normalize(); var forward = Vector3.Cross(direction,up).normalized;
            var local = new Geo(wood.tile);
            local.RBox(Vector3.zero,new Vector3(Vector3.Distance(a,b),width,depth));
            StorageCopy(wood,local,(a + b) * .5f,Quaternion.LookRotation(forward,up),Vector3.one);
        }

        static float FurnitureFloor(Vector3 foot, Quaternion rotation, float x, float z)
        {
            var p = foot + rotation * new Vector3(x,0,z);
            return Height(p.x,p.z) - foot.y - .04f;
        }

        static float BenchSeatTop(int row) => .46f - .016f * (row / 4f) - .005f * Mathf.Sin(row / 4f * Mathf.PI);

        static Vector3 TrailBenchFoot(float degree)
        {
            // The original south-east bench was in the creek channel. Retain it on the adjacent bank.
            float location = Mathf.Abs(degree - 320) < .01f ? 316.5f : degree;
            return OnGround(L.Trail(location) - TrailNormal(location) * (L.TrailHalf + 1.2f));
        }

        static void TrailBenchParts(Vector3 foot, Quaternion rotation, out Geo boards, out Geo frame)
        {
            boards = new Geo(2); frame = new Geo(2);
            for (int row = 0; row < 5; row++)
                FurnitureBoard(boards,new Vector3(0,BenchSeatTop(row),.3f - row * .15f),Quaternion.identity,1.8f,.125f,.035f,.04f);
            var backTilt = Quaternion.Euler(-8,0,0); var normal = backTilt * Vector3.forward;
            foreach (float y in new[] { .55f,.665f,.78f })
            {
                var post = new Vector3(0,y,-.33f - y * .11f / .83f);
                FurnitureBoard(boards,post + normal * .0625f,backTilt * Quaternion.Euler(90,0,0),1.8f,.1f,.035f,.035f);
            }
            foreach (int side in new[] { -1,1 })
            {
                float x = side * .81f;
                FurnitureBeam(frame,new Vector3(x,FurnitureFloor(foot,rotation,x,.32f),.32f),new Vector3(x,.603f,.32f),.07f,.075f);
                FurnitureBeam(frame,new Vector3(x,FurnitureFloor(foot,rotation,x,-.33f),-.33f),new Vector3(x,.837f,-.441f),.07f,.075f);
                FurnitureBeam(frame,new Vector3(side * .77f,.3795f,-.35f),new Vector3(side * .77f,.3955f,.35f),.07f,.065f);
                FurnitureBoard(boards,new Vector3(side * .84f,.63f,-.025f),Quaternion.Euler(0,90,0),.82f,.1f,.032f,.045f);
            }
            FurnitureBeam(frame,new Vector3(-.81f,.36f,.29f),new Vector3(.81f,.36f,.29f),.07f,.065f);
            FurnitureBeam(frame,new Vector3(-.81f,.3f,-.37f),new Vector3(.81f,.3f,-.37f),.065f,.06f);
        }

        static void TrailBenchGeometry(Geo wood, Vector3 foot, Quaternion rotation)
        {
            TrailBenchParts(foot,rotation,out var boards,out var frame);
            StorageCopy(wood,boards,foot,rotation,Vector3.one); StorageCopy(wood,frame,foot,rotation,Vector3.one);
        }

        // Repair the saved level without rebuilding its geometry, materials or dressing.
        [MenuItem("ProjectHollywood/Cristal Lake/Repair trail bench collision")]
        public static void RepairTrailBenchCollisions()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var filter = GameObject.Find("Loop trail - BenchSlats")?.GetComponent<MeshFilter>();
            if (!filter || !filter.sharedMesh) throw new InvalidOperationException("Trail bench mesh missing");
            var obsolete = Object.FindObjectsByType<BoxCollider>(FindObjectsSortMode.None).Where(c =>
                c.name.StartsWith("Loop trail collision", StringComparison.Ordinal) &&
                Vector3.Distance(c.size, new Vector3(1.8f, .8f, .9f)) < .001f).ToArray();
            if (obsolete.Length != 0 && obsolete.Length != 4) throw new InvalidOperationException("Expected four legacy trail bench boxes");
            foreach (var box in obsolete) Object.DestroyImmediate(box);
            var collision = filter.GetComponent<MeshCollider>();
            if (!collision) collision = filter.gameObject.AddComponent<MeshCollider>();
            collision.sharedMesh = filter.sharedMesh;
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[TrailBenchCollision] All four benches now use their visible seat, back, arms and legs for collision.");
        }

        static void PicnicParts(Vector3 foot, Quaternion rotation, out Geo boards, out Geo frame)
        {
            boards = new Geo(1.5f); frame = new Geo(1.5f);
            for (int row = -2; row <= 2; row++)
                FurnitureBoard(boards,new Vector3(0,.79f,row * .16f),Quaternion.identity,1.9f,.148f,.04f,.025f);
            foreach (int side in new[] { -1,1 }) foreach (int row in new[] { -1,1 })
                FurnitureBoard(boards,new Vector3(0,.475f,side * .62f + row * .067f),Quaternion.identity,1.9f,.125f,.04f,.025f);
            foreach (int end in new[] { -1,1 })
            {
                float x = end * .72f;
                foreach (int side in new[] { -1,1 })
                    FurnitureBeam(frame,new Vector3(x,FurnitureFloor(foot,rotation,x,side * .7f),side * .7f),
                        new Vector3(x,.73f,side * .16f),.08f,.085f);
                FurnitureBeam(frame,new Vector3(x,.709f,-.38f),new Vector3(x,.709f,.38f),.09f,.09f);
                FurnitureBeam(frame,new Vector3(x,.394f,-.765f),new Vector3(x,.394f,.765f),.09f,.09f);
            }
            foreach (int side in new[] { -1,1 })
            {
                FurnitureBeam(frame,new Vector3(-.83f,.712f,side * .31f),new Vector3(.83f,.712f,side * .31f),.08f,.08f);
                FurnitureBeam(frame,new Vector3(-.75f,.35f,side * .43f),new Vector3(.75f,.35f,side * .43f),.065f,.07f);
            }
        }

        static void PicnicGeometry(Geo wood, Vector3 foot, Quaternion rotation)
        {
            PicnicParts(foot,rotation,out var boards,out var frame);
            StorageCopy(wood,boards,foot,rotation,Vector3.one); StorageCopy(wood,frame,foot,rotation,Vector3.one);
        }

        static void LegacyPicnicGeometry(Geo wood, Vector3 foot, Quaternion rotation)
        {
            wood.RBox(foot + Vector3.up * .76f,new Vector3(1.9f,.06f,.8f),rotation);
            foreach (int side in new[] { -1,1 }) wood.RBox(foot + rotation * new Vector3(0,.45f,side * .62f),new Vector3(1.9f,.05f,.26f),rotation);
            foreach (int end in new[] { -1,1 }) foreach (int side in new[] { -1,1 })
                Tube(wood,foot + rotation * new Vector3(end * .75f,0,side * .7f),foot + rotation * new Vector3(end * .75f,.76f,0),.04f,4,false);
        }

        static void AuditFurniture(Vector3 foot, Quaternion rotation, bool picnic, List<string> report)
        {
            Geo boards,frame;
            if (picnic) PicnicParts(foot,rotation,out boards,out frame); else TrailBenchParts(foot,rotation,out boards,out frame);
            var all = new Geo(); StorageCopy(all,boards,foot,rotation,Vector3.one); StorageCopy(all,frame,foot,rotation,Vector3.one);
            var supports = new Geo(); StorageCopy(supports,frame,foot,rotation,Vector3.one);
            var mesh = all.ToMesh("Furniture closed geometry audit"); var supportMesh = supports.ToMesh("Furniture frame audit");
            var probe = new GameObject("Temporary furniture joint audit");
            string label = picnic ? "VIP picnic table" : "Trail bench " + foot;
            try
            {
                ValidateClosedSkiMesh(mesh,label);
                var collider = probe.AddComponent<MeshCollider>(); collider.sharedMesh = supportMesh;
                void Contact(Vector3 local)
                {
                    var p = foot + rotation * local;
                    if (!collider.Raycast(new Ray(p + Vector3.up * .05f,Vector3.down),out var hit,.1f)
                        || Mathf.Abs(hit.point.y - p.y) > .015f) throw new InvalidOperationException(label + " board lacks frame contact at " + local);
                }
                if (picnic)
                {
                    foreach (int end in new[] { -1,1 })
                    {
                        for (int row = -2; row <= 2; row++) Contact(new Vector3(end * .72f,.75f,row * .16f));
                        foreach (int side in new[] { -1,1 }) foreach (int row in new[] { -1,1 }) Contact(new Vector3(end * .72f,.435f,side * .62f + row * .067f));
                    }
                }
                else foreach (int side in new[] { -1,1 }) for (int row = 0; row < 5; row++)
                    Contact(new Vector3(side * .77f,BenchSeatTop(row) - .035f,.3f - row * .15f));
                // All four load-bearing feet extend below the actual soil at their corners.
                foreach (int side in new[] { -1,1 }) foreach (int end in new[] { -1,1 })
                {
                    float x = picnic ? end * .72f : end * .81f, z = picnic ? side * .7f : side > 0 ? .32f : -.33f;
                    var p = foot + rotation * new Vector3(x,FurnitureFloor(foot,rotation,x,z),z);
                    if (L.CreekDistance(p) < L.CreekHalf + 2.6f && Height(p.x,p.z) < L.CreekWater + .06f)
                        throw new InvalidOperationException(label + " foot is in the creek");
                    if (L.LakeE(p) < 1.02f && Height(p.x,p.z) < L.WaterY + .06f)
                        throw new InvalidOperationException(label + " foot is in the lake");
                    foreach (float dx in new[] { -.035f,.035f }) foreach (float dz in new[] { -.035f,.035f })
                    {
                        var q = p + rotation * new Vector3(dx,.025f,dz);
                        if (q.y > Height(q.x,q.z)) throw new InvalidOperationException(label + " foot is not buried in soil");
                    }
                }
                report.Add(label + ": PASS closed surfaces, consistent facing, " + (picnic ? "18" : "10") + " board-support contacts and four buried feet");
            }
            finally { Object.DestroyImmediate(probe); Object.DestroyImmediate(mesh); Object.DestroyImmediate(supportMesh); }
        }

        [MenuItem("ProjectHollywood/Cristal Lake/Refine existing trail furniture")]
        public static void RefineTrailFurniture()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var scene = EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single); ResetState(); flintDone.Clear(); Directory.CreateDirectory(FurnitureReview);
            var benchWood = TrailBenchWood(); var picnicWood = Existing(Mats + "/CL_WeatheredPlanks.mat"); var report = new List<string>();
            var oldBenches = new GeoSet(2); var newBenches = new GeoSet(2);
            foreach (float degree in new[] { 30f,150f,205f,320f })
            {
                var oldFoot = OnGround(L.Trail(degree) - TrailNormal(degree) * (L.TrailHalf + 1.2f));
                var foot = TrailBenchFoot(degree);
                var facing = -TrailNormal(degree); var rotation = Quaternion.LookRotation(facing);
                Sofa(oldBenches,new List<(Vector3,Vector3,Quaternion)>(),oldFoot,facing,1.8f,benchWood);
                TrailBenchGeometry(newBenches[benchWood],foot,rotation); AuditFurniture(foot,rotation,false,report);
                if (Vector3.Distance(oldFoot,foot) > .01f)
                {
                    var oldCenter = oldFoot + Vector3.up * .4f; var newCenter = foot + Vector3.up * .4f;
                    var colliders = Object.FindObjectsByType<BoxCollider>(FindObjectsSortMode.None).Where(c =>
                        c.name.StartsWith("Loop trail collision",StringComparison.Ordinal) && Vector3.Distance(c.size,new Vector3(1.8f,.8f,.9f)) < .001f
                        && (Vector3.Distance(c.transform.TransformPoint(c.center),oldCenter) < .01f || Vector3.Distance(c.transform.TransformPoint(c.center),newCenter) < .01f)).ToArray();
                    // Once repaired, collision follows the rendered mesh replaced below, including this moved bench.
                    if (colliders.Length == 0 && GameObject.Find("Loop trail - BenchSlats").GetComponent<MeshCollider>()) continue;
                    if (colliders.Length != 1) throw new InvalidOperationException("Could not identify the existing creek-bench collision");
                    colliders[0].center = colliders[0].transform.InverseTransformPoint(newCenter); EditorUtility.SetDirty(colliders[0]);
                    Physics.SyncTransforms();
                    var obstacles = Physics.OverlapBox(newCenter,new Vector3(.94f,.37f,.48f),rotation,~0,QueryTriggerInteraction.Ignore)
                        .Where(c => c != colliders[0] && !(c is MeshCollider && c.name.StartsWith("Ground ",StringComparison.Ordinal))
                            && c.bounds.max.y > foot.y + .25f).ToArray();
                    if (obstacles.Length > 0) throw new InvalidOperationException("Dry bench position intersects " + string.Join(", ",obstacles.Select(c => c.name)));
                    report.Add($"Creek bench: PASS moved {Vector3.Distance(oldFoot,foot):0.00} m onto dry bank; existing collider moved with it; no solid obstacle overlap");
                }
            }
            var picnic = new Vector3(-72,Height(-72,58.5f),58.5f); var pr = Quaternion.Euler(0,20,0);
            var oldPicnic = new Geo(1.5f); var newPicnic = new Geo(1.5f);
            LegacyPicnicGeometry(oldPicnic,picnic,pr); PicnicGeometry(newPicnic,picnic,pr); AuditFurniture(picnic,pr,true,report);
            void Replace(string name, Geo legacyGeo, Geo newGeo)
            {
                var filter = GameObject.Find(name)?.GetComponent<MeshFilter>() ?? throw new InvalidOperationException("Existing furniture renderer missing: " + name);
                string originalPath = AssetDatabase.GetAssetPath(filter.sharedMesh).Replace("_FurniturePolish.asset",".asset");
                var source = AssetDatabase.LoadAssetAtPath<Mesh>(originalPath); var legacy = legacyGeo.ToMesh("Original furniture"); var replacement = newGeo.ToMesh("Refined furniture");
                var result = ReplaceSmallBoatParts(source,legacy,replacement,report); result.name = source.name + "_FurniturePolish";
                Object.DestroyImmediate(legacy); Object.DestroyImmediate(replacement);
                if (result.uv.Length != result.vertexCount || result.tangents.Length != result.vertexCount) throw new InvalidOperationException("Missing furniture UVs/tangents");
                string path = originalPath.Replace(".asset","_FurniturePolish.asset"); var saved = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if (saved) { EditorUtility.CopySerialized(result,saved); Object.DestroyImmediate(result); EditorUtility.SetDirty(saved); }
                else { saved = result; AssetDatabase.CreateAsset(saved,path); } filter.sharedMesh = saved;
                var collision = filter.GetComponent<MeshCollider>();
                if (collision) collision.sharedMesh = saved;
            }
            Replace("Loop trail - BenchSlats",oldBenches[benchWood],newBenches[benchWood]);
            Replace("VIP clearing - WeatheredPlanks",oldPicnic,newPicnic);
            AssetDatabase.SaveAssets(); EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
            File.WriteAllLines(FurnitureReview + "/geometry-validation.txt",report);
            Debug.Log("[TrailFurniture] Refined four existing benches and one picnic table; surrounding geometry and tabletop props preserved.");
        }

        public static void ReviewTrailFurniture()
        {
            int failures = CristalLakeValidation.Run(); File.Copy(Output + "/validation.txt",FurnitureReview + "/scene-validation.txt",true);
            if (failures > 0) throw new InvalidOperationException("Scene validation failures: " + failures);
            ProjectHollywood.Editor.OcclusionCullingBake.BakeCristalLake(); CristalLakeValidation.Capture();
        }
    }
}
#endif
