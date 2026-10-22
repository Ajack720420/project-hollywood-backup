#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using ProjectHollywood.Interaction;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor.Expansion
{
    // Saved-scene inspection and physical walking checks for the restored basement venue.
    public static class ClubAccessReview
    {
        public static string Output = "Recordings/ClubAccess_2026-10-21";
        public const string ScenePath = "Assets/_Project/ClubAccess20261021/ClubReview.unity";
        static Transform frame, club;
        static readonly StringBuilder log = new StringBuilder();

        static void Open(string path=ScenePath)
        {
            Directory.CreateDirectory(Output);
            var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            frame = scene.GetRootGameObjects().Single(g => g.name == ExpansionMansion.RootName).transform.Find("Recovered mansion pieces (source frame)");
            club = scene.GetRootGameObjects().Single(g => g.name == ClubPass.RootName).transform;
            Physics.SyncTransforms();
        }

        public static Vector3 LocalBoundsCenter(Renderer r, Transform relative) => relative.InverseTransformPoint(r.bounds.center);
        static Bounds LocalBounds(Bounds b)
        {
            var result = new Bounds(frame.InverseTransformPoint(b.center), Vector3.zero);
            for (int i = 0; i < 8; i++) result.Encapsulate(frame.InverseTransformPoint(b.center + Vector3.Scale(b.extents,
                new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1))));
            return result;
        }

        public static void Survey()
        {
            Open(); log.Clear();
            log.AppendLine($"Frame position {frame.position:F3} rotation {frame.eulerAngles:F2} scale {frame.lossyScale:F2}");
            foreach (var r in club.GetComponentsInChildren<MeshRenderer>())
            {
                var b = LocalBounds(r.bounds);
                log.AppendLine($"{r.name}\tcentre {b.center:F2}\tmin {b.min:F2}\tmax {b.max:F2}\tcolliders {r.GetComponents<Collider>().Length}\tmaterials {string.Join(",", r.sharedMaterials.Select(m => m ? m.name : "MISSING"))}");
            }
            log.AppendLine("== Basement architecture and fit-out");
            foreach (var c in Object.FindObjectsByType<Collider>(FindObjectsSortMode.None))
            {
                var b = LocalBounds(c.bounds);
                if (b.center.x < -30 && b.center.x > -60 && b.min.y < -6 && b.max.y > -10.5 && b.center.z > 10 && b.center.z < 35)
                    log.AppendLine($"{c.name}\tmin {b.min:F2}\tmax {b.max:F2}");
            }
            File.WriteAllText(Output + "/before_inventory.txt", log.ToString());
            Capture("before");
            Probe();
        }

        public static void Capture(string prefix)
        {
            var p = frame.TransformPoint(new Vector3(-119, -8.1f, -15));
            var q = frame.TransformPoint(new Vector3(-33, -8.1f, 39));
            ExpansionCapture.Plan("../../"+Path.GetFileName(Output)+"/" + prefix + "_plan.png", new Vector2(Mathf.Min(p.x,q.x),Mathf.Min(p.z,q.z)),
                new Vector2(Mathf.Max(p.x,q.x),Mathf.Max(p.z,q.z)), frame.TransformPoint(new Vector3(0,-8,0)).y,
                frame.TransformPoint(new Vector3(0,-14,0)).y, 20, true, 2);
            Shot(prefix + "_entry", new Vector3(-44,-8.15f,30), new Vector3(-43.8f,-7.9f,25), 85);
            Shot(prefix + "_dance", new Vector3(-84.7f,-9.34f,12.2f), new Vector3(-107,-8.2f,12.2f), 78);
            Shot(prefix + "_reverse", new Vector3(-100,-8.3f,12.2f), new Vector3(-78,-8.7f,12.2f), 78);
            Shot(prefix + "_bar", new Vector3(-63.8f,-8.3f,15.8f),new Vector3(-63.6f,-8.6f,8.4f),75);
            Shot(prefix + "_bar_detail",new Vector3(-63.1f,-8.3f,10.9f),new Vector3(-63.6f,-8.55f,8.35f),62);
            Shot(prefix + "_dj_detail",new Vector3(-103.5f,-8.3f,11),new Vector3(-106.3f,-8.5f,12.1f),65);
            Shot(prefix + "_stairs",new Vector3(-36.8f,-1.95f,27.7f),new Vector3(-31.4f,-5.7f,27.7f),70);
        }

        public static void Shot(string name, Vector3 from, Vector3 to, float fov = 72)
        {
            ExpansionCapture.View("../../"+Path.GetFileName(Output)+"/" + name + ".png", frame.TransformPoint(from), frame.TransformPoint(to), fov, 1440, 810);
        }

        public static void ReviewAfter() { Open(); Capture("after"); ValidateCurrent("focused"); }
        public static void CaptureComparison()
        {
            string before="Assets/_Project/ClubAccess20261021/"+Path.GetFileName(Output)+".before.unity";
            using(var input=File.OpenRead(Output+"/review_initial.unity.gz"))
            using(var zip=new System.IO.Compression.GZipStream(input,System.IO.Compression.CompressionMode.Decompress))
            using(var output=File.Create(before))zip.CopyTo(output);
            AssetDatabase.ImportAsset(before,ImportAssetOptions.ForceSynchronousImport);
            Open(before);Capture("before");Open();Capture("after");
            Debug.Log("[ClubAccess] Matched before/after views captured with each saved scene's own lighting.");
        }
        public static void Validate() { Open(); ValidateCurrent("focused"); }
        public static void ValidateSavedCollision()
        {
            Open("Assets/_Project/ClubAccess20261021/ClubCollision.unity");
            ValidateCurrent("master",true);
        }
        public static void ValidateSavedCollisionOnly()
        {
            Open("Assets/_Project/ClubAccess20261021/ClubCollision.unity");
            ValidateCurrent("master",false,true);
        }

        [Serializable] public class WalkingReport
        {
            public string scene; public bool passed; public float capsuleHeight=1.8f,capsuleRadius=.38f;
            public List<string> failures=new List<string>();public List<WalkRoute> routes=new List<WalkRoute>();
            public List<string> endpointChecks=new List<string>();
        }
        [Serializable] public class WalkRoute
        {
            public string name;public bool complete,walked;public float length,step;public int corners;
            public Vector3 stoppedAt,target;public string[] nearbyBlockers;
        }
        static readonly (string name,Vector3 p)[] Stops={
            ("Mansion main floor",new Vector3(-37.5f,-3.55f,27.7f)),
            ("Intermediate stair landing",new Vector3(-31,-6.10f,27.7f)),
            ("Basement stair foot",new Vector3(-41.5f,-9.80f,22.9f)),
            ("Basement entrance",new Vector3(-43.8f,-9.82f,28.3f)),
            ("Curved corridor",new Vector3(-50,-9.80f,22)),
            ("Entrance lounge",new Vector3(-63,-9.90f,22)),
            ("Bar lounge",new Vector3(-63,-9.90f,12)),
            ("Bar counter approach",new Vector3(-63.6f,-9.90f,10.5f)),
            ("Raised gallery",new Vector3(-73,-9.90f,12)),
            ("Dance floor",new Vector3(-92,-10.94f,12.2f)),
            ("DJ stage approach",new Vector3(-101,-9.90f,12.2f)),
            ("Behind DJ console",new Vector3(-107.5f,-9.90f,12.2f)),
            ("North lounge",new Vector3(-80,-9.99f,32)),
            ("South lounge",new Vector3(-80,-9.99f,-7)),
            ("North dance-floor aisle",new Vector3(-94,-10.94f,23.5f)),
            ("South dance-floor aisle",new Vector3(-94,-10.94f,1.2f)),
        };
        // A later furnishing pass can add approaches without changing the original route suite.
        public static (string name,Vector3 p,int connectTo)[] ExtraStops=Array.Empty<(string,Vector3,int)>();

        public static void ValidateCurrent(string label,bool bakePlayerNavigation=false,bool verifyDistrict=false)
        {
            Physics.SyncTransforms();
            var report=new WalkingReport{scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene().path};
            var data=BotNavigationWorld.BuildCollisionData();
            var registration=NavMesh.AddNavMeshData(data);var cc=ExpansionKit.SweepCapsule();
            try
            {
                var stops=Stops.Concat(ExtraStops.Select(s=>(s.name,s.p))).ToArray();
                var sampled=new Vector3[stops.Length];var valid=new bool[stops.Length];
                for(int i=0;i<stops.Length;i++)
                {
                    var request=frame.TransformPoint(stops[i].p);
                    valid[i]=NavMesh.SamplePosition(request,out var h,.65f,NavMesh.AllAreas)&&Mathf.Abs(h.position.y-request.y)<.4f;
                    sampled[i]=h.position;
                    bool clear=valid[i]&&ProjectHollywood.Gameplay.GameplayPhysics.CanOccupy(h.position+Vector3.up*.04f,1.8f,.38f,null);
                    report.endpointChecks.Add($"{stops[i].name}: sampled={valid[i]}, capsule clear={clear}, source position={frame.InverseTransformPoint(h.position):F3}");
                    if(!valid[i]||!clear)report.failures.Add("Invalid standing point: "+stops[i].name);
                }
                // Every area must connect to the mansion, and every local link is walked in both directions.
                var links=new List<(int a,int b)>();
                for(int i=1;i<stops.Length;i++)links.Add((0,i));
                links.AddRange(new[]{(1,2),(2,3),(3,4),(4,5),(5,6),(6,7),(6,8),(8,9),(9,10),(10,11),(8,12),(8,13),(9,14),(9,15),(14,15)});
                for(int i=0;i<ExtraStops.Length;i++)links.Add((ExtraStops[i].connectTo,Stops.Length+i));
                foreach(var link in links)
                {
                    if(!valid[link.a]||!valid[link.b])continue;
                    var path=new NavMeshPath();
                    bool complete=NavMesh.CalculatePath(sampled[link.a],sampled[link.b],NavMesh.AllAreas,path)&&path.status==NavMeshPathStatus.PathComplete;
                    if(!complete)
                    {
                        report.routes.Add(new WalkRoute{name=stops[link.a].name+" -> "+stops[link.b].name,complete=false});
                        report.failures.Add("Disconnected route: "+stops[link.a].name+" -> "+stops[link.b].name);continue;
                    }
                    foreach(float step in new[]{.06f,.105f,.12f})foreach(bool reverse in new[]{false,true})
                    {
                        var points=reverse?path.corners.Reverse().ToArray():path.corners;
                        var result=Walk(cc,points,step);result.name=reverse?stops[link.b].name+" -> "+stops[link.a].name:stops[link.a].name+" -> "+stops[link.b].name;
                        result.complete=true;report.routes.Add(result);
                        if(!result.walked)report.failures.Add($"Capsule stopped: {result.name}, step {step:F3}, at {result.stoppedAt:F3} toward {result.target:F3}");
                    }
                }
                var landmarks=ProjectHollywood.Gameplay.MapLandmarks.Phones.Where(p=>p.label=="THE CLUB")
                    .Concat(ProjectHollywood.Gameplay.MapLandmarks.Stashes.Where(p=>p.label.StartsWith("club")))
                    .Concat(ProjectHollywood.Gameplay.MapLandmarks.Arsenal.Where(p=>p.label=="THE CLUB"));
                foreach(var mark in landmarks)
                {
                    bool onFloor=NavMesh.SamplePosition(mark.position,out var h,.6f,NavMesh.AllAreas)&&Mathf.Abs(h.position.y-mark.position.y)<.25f;
                    bool clear=onFloor&&ProjectHollywood.Gameplay.GameplayPhysics.CanOccupy(h.position+Vector3.up*.04f,1.8f,.38f,null);
                    bool connected=clear&&CompleteCorners(sampled[0],h.position,out _);
                    report.endpointChecks.Add($"Gameplay {mark.label}: on floor={onFloor}, clear={clear}, connected={connected}, standing={h.position:F3}");
                    if(!connected)report.failures.Add("Unreachable gameplay landmark: "+mark.label);
                }
                if(bakePlayerNavigation||verifyDistrict)
                {
                    foreach(var spawn in Object.FindObjectsByType<Transform>().Where(t=>t.name.StartsWith("HunterSpawn_")||t.name.StartsWith("SurvivorSpawn_")))
                    {
                        bool found=NavMesh.SamplePosition(spawn.position,out var h,.8f,NavMesh.AllAreas)&&Mathf.Abs(h.position.y-spawn.position.y)<.6f;
                        bool route=found&&CompleteCorners(h.position,sampled[9],out _);
                        report.endpointChecks.Add($"District spawn {spawn.name}: club route={route}");
                        if(!route)report.failures.Add("District spawn cannot reach club: "+spawn.name);
                    }
                    if(report.failures.Count==0&&bakePlayerNavigation)
                    {
                        const string asset="Assets/_Project/Resources/Navigation/DetroitNeighborhood.asset";
                        var saved=AssetDatabase.LoadAssetAtPath<NavMeshData>(asset);
                        if(!saved)throw new InvalidOperationException("Existing district navigation asset missing");
                        EditorUtility.CopySerialized(data,saved);saved.name="DetroitNeighborhood collision navigation";EditorUtility.SetDirty(saved);AssetDatabase.SaveAssets();
                        report.endpointChecks.Add("Updated player navigation from the complete saved district collision");
                    }
                }
            }
            finally {registration.Remove();Object.DestroyImmediate(data);Object.DestroyImmediate(cc.gameObject);Physics.SyncTransforms();}
            report.passed=report.failures.Count==0;
            File.WriteAllText(Output+"/"+label+"_walking.json",JsonUtility.ToJson(report,true));
            Debug.Log($"[ClubAccess] {label}: {report.routes.Count} physical routes, {report.failures.Count} failures");
            if(!report.passed)throw new InvalidOperationException(string.Join("\n",report.failures.Take(14)));
        }

        // Match the runtime's bounded continuation of long searches on the fine district navmesh.
        static bool CompleteCorners(Vector3 from,Vector3 to,out Vector3[] corners)
        {
            corners=Array.Empty<Vector3>();var path=new NavMeshPath();var accumulated=new List<Vector3>();
            for(int i=0;i<5;i++)
            {
                if(!NavMesh.CalculatePath(from,to,NavMesh.AllAreas,path)||path.corners.Length<2)return false;
                var part=path.corners;if((part[part.Length-1]-from).sqrMagnitude<.01f)return false;
                accumulated.AddRange(i==0?part:part.Skip(1));
                if(path.status==NavMeshPathStatus.PathComplete){corners=accumulated.ToArray();return true;}
                if(path.status!=NavMeshPathStatus.PathPartial)return false;from=part[part.Length-1];
            }
            return false;
        }

        static WalkRoute Walk(CharacterController cc,Vector3[] points,float step)
        {
            var result=new WalkRoute{complete=true,walked=true,step=step,corners=points.Length};
            for(int i=1;i<points.Length;i++)result.length+=Vector3.Distance(points[i-1],points[i]);
            cc.enabled=false;cc.transform.position=points[0]+Vector3.up*.04f;cc.enabled=true;Physics.SyncTransforms();
            const float dt=.02f;float vertical=-2;
            var config=AssetDatabase.LoadAssetAtPath<ProjectHollywood.Config.GameConfig>("Assets/Resources/GameConfig.asset");
            float gravity=config?config.gravity:-22;
            void Move(Vector3 horizontal)
            {
                // The same vertical integration as NetworkPlayerCharacter.SimulateOnFoot.
                vertical=cc.isGrounded?-2:vertical+gravity*dt;
                cc.Move(horizontal+Vector3.up*(vertical*dt));
            }
            for(int i=0;i<80&&!cc.isGrounded;i++)Move(Vector3.zero);
            for(int corner=1;corner<points.Length;corner++)
            {
                var goal=points[corner];
                for(int i=0;i<2500;i++)
                {
                    var delta=goal-cc.transform.position;delta.y=0;if(delta.magnitude<.045f)break;
                    var previous=cc.transform.position;Move(Vector3.ClampMagnitude(delta,step));
                    if(i>4&&(previous-cc.transform.position).sqrMagnitude<.000001f)break;
                }
                for(int settle=0;settle<80&&!cc.isGrounded;settle++)Move(Vector3.zero);
                float horizontal=Vector3.ProjectOnPlane(goal-cc.transform.position,Vector3.up).magnitude;
                float verticalError=Mathf.Abs(goal.y-cc.transform.position.y);float heightLimit=corner==points.Length-1?.2f:cc.stepOffset+.045f;
                // A moving capsule can balance on a tread edge just before a navigation corner.
                // Check support below that intermediate step, then keep walking around the corner.
                // At the destination require settled ground contact, so a drop/hover cannot pass.
                bool supported=cc.isGrounded||corner<points.Length-1&&Physics.Raycast(cc.transform.position+Vector3.up*.12f,Vector3.down,
                    out var support,cc.stepOffset+.25f,~0,QueryTriggerInteraction.Ignore)&&support.normal.y>.6f;
                if(horizontal<.17f&&verticalError<heightLimit&&supported)continue;
                result.walked=false;result.stoppedAt=frame.InverseTransformPoint(cc.transform.position);result.target=frame.InverseTransformPoint(goal);
                var p=cc.transform.position;
                result.nearbyBlockers=Physics.OverlapCapsule(p+Vector3.up*.45f,p+Vector3.up*1.35f,.55f,~0,QueryTriggerInteraction.Ignore)
                    .Where(c=>c!=cc).Select(c=>c.name).Distinct().ToArray();break;
            }
            return result;
        }

        public static void Probe()
        {
            log.Clear();
            Physics.SyncTransforms();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var data = BotNavigationWorld.BuildCollisionData();
            var registration = NavMesh.AddNavMeshData(data);
            try
            {
                log.AppendLine($"Navigation build seconds {watch.Elapsed.TotalSeconds:F1}");
                var start = frame.TransformPoint(new Vector3(-42,-10.15f,28));
                bool valid = NavMesh.SamplePosition(start, out var s, .8f, NavMesh.AllAreas);
                log.AppendLine($"Basement start {valid} {frame.InverseTransformPoint(s.position):F2}");
                foreach (var (label, local) in new[] {
                    ("lower stair",new Vector3(-37,-10.15f,24)), ("main floor",new Vector3(-31,-3.55f,24)),
                    ("corridor",new Vector3(-50,-10.15f,22)), ("entry",new Vector3(-60,-10.15f,22)),
                    ("dance",new Vector3(-78,-10.15f,12)), ("west",new Vector3(-100,-10.15f,12)),
                    ("north",new Vector3(-78,-10.15f,30)), ("south",new Vector3(-78,-10.15f,-6)),
                    ("east",new Vector3(-62,-10.15f,12)) })
                {
                    bool sampled = NavMesh.SamplePosition(frame.TransformPoint(local),out var t,.8f,NavMesh.AllAreas);
                    var path = new NavMeshPath(); bool found = sampled && valid && NavMesh.CalculatePath(s.position,t.position,NavMesh.AllAreas,path);
                    log.AppendLine($"{label}: sample {sampled} at {frame.InverseTransformPoint(t.position):F2}, path {found} {path.status}, length {BotNavigationWorld.Length(path):F1}");
                    foreach (var c in path.corners) log.AppendLine($"  {frame.InverseTransformPoint(c):F2}");
                }
                log.AppendLine("== Floor / nav grid. Each cell: source x,z,floor; B=no capsule space N=off nav");
                for (float x=-112;x<=-40;x+=2) for(float z=-10;z<=36;z+=2)
                {
                    var top=frame.TransformPoint(new Vector3(x,-8.15f,z));
                    if (!Physics.Raycast(top,Vector3.down,out var hit,6,~0,QueryTriggerInteraction.Ignore)) continue;
                    var local=frame.InverseTransformPoint(hit.point);
                    var feet=hit.point+Vector3.up*.04f;
                    bool clear=ProjectHollywood.Gameplay.GameplayPhysics.CanOccupy(feet,1.8f,.38f,null);
                    bool nav=NavMesh.SamplePosition(feet,out var n,.45f,NavMesh.AllAreas)&&Mathf.Abs(n.position.y-feet.y)<.3f;
                    log.AppendLine($"{x:F0},{z:F0},{local.y:F2} {(clear?"":"B")}{(nav?"":"N")} {hit.collider.name}");
                }
                File.WriteAllText(Output+"/before_navigation.txt",log.ToString());
            }
            finally { registration.Remove(); Object.DestroyImmediate(data); }
            Debug.Log("[ClubAccess] Survey, captures and collision navigation complete.");
        }
    }
}
#endif
