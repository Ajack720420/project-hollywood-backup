#if UNITY_EDITOR
using NUnit.Framework;
using ProjectHollywood.Player;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ProjectHollywood.Networking;
using ProjectHollywood.Interaction;

namespace ProjectHollywood.Editor.Tests
{
    public sealed class GameplayRevisionNavigationTests
    {
        private SceneSetup[] _setup;
        private GameObject _root;
        [SetUp] public void Setup()
        {
            _setup = EditorSceneManager.GetSceneManagerSetup();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            _root = new GameObject("Navigation regression fixture");
        }
        private void Box(string name, Vector3 center, Vector3 size)
        {
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube); box.name = name;
            box.transform.SetParent(_root.transform); box.transform.position = center; box.transform.localScale = size;
        }
        [TearDown] public void Cleanup()
        {
            var navigation = Object.FindFirstObjectByType<BotNavigationWorld>();
            if (navigation) Object.DestroyImmediate(navigation.gameObject);
            if (_root) Object.DestroyImmediate(_root);
            if (_setup.Length > 0 && _setup.Any(scene => scene.isLoaded)) EditorSceneManager.RestoreSceneManagerSetup(_setup);
            else EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        }
        [Test] public void CompletePathRoutesAroundCollisionVehicle()
        {
            Box("Ground", new Vector3(0,-.1f,0), new Vector3(14,.2f,14));
            Box("Vehicle", new Vector3(0,1,0), new Vector3(2,2,5));
            Physics.SyncTransforms();
            var path = new NavMeshPath();
            Assert.IsTrue(BotNavigationWorld.Path(new Vector3(-4,0,0), new Vector3(4,0,0), path, out _));
            Assert.AreEqual(NavMeshPathStatus.PathComplete, path.status);
            Assert.GreaterOrEqual(path.corners.Length, 4);
            Assert.Greater(BotNavigationWorld.Length(path), 8);
            foreach (var corner in path.corners) Assert.IsFalse(Mathf.Abs(corner.x) < 1 && Mathf.Abs(corner.z) < 2.5f);
        }
        [Test] public void DisconnectedGroundAndFurnitureHeightAreRejected()
        {
            Box("West island", new Vector3(-4,-.1f,0), new Vector3(4,.2f,4));
            Box("East island", new Vector3(4,-.1f,0), new Vector3(4,.2f,4));
            Physics.SyncTransforms();
            var path = new NavMeshPath();
            Assert.IsFalse(BotNavigationWorld.Path(new Vector3(-4,0,0), new Vector3(4,0,0), path, out _));
            Assert.IsFalse(BotNavigationWorld.Path(new Vector3(-4,0,0), new Vector3(-4,.7f,0), path, out _));
        }
        [Test] public void RaisedSupplyUsesReachableGroundWithoutAllowingRaisedFootDestinations()
        {
            Box("Ground",new Vector3(0,-.1f,0),new Vector3(14,.2f,14));
            var supply = new GameObject("Supply above floor"); supply.transform.SetParent(_root.transform); supply.transform.position = new Vector3(4,.7f,0);
            Physics.SyncTransforms(); var path = new NavMeshPath();
            Assert.IsFalse(BotNavigationWorld.Path(new Vector3(-4,0,0),supply.transform.position,path,out _));
            Assert.IsTrue(BotNavigationWorld.InteractionPath(new Vector3(-4,0,0),supply.transform,path,out var standing));
            Assert.Less(Mathf.Abs(standing.y),.15f);
            Assert.AreEqual(NavMeshPathStatus.PathComplete,path.status);
        }
        [Test] public void InitialWallContactCanBackOutButCannotPushFurtherInside()
        {
            Box("Wall",new Vector3(0,1,0),new Vector3(2,2,4));
            var actor = new GameObject("Recovery actor"); actor.transform.SetParent(_root.transform); actor.transform.position = new Vector3(1.2f,0,0);
            var probe = BotCollisionSteering.CreateProbe(actor.transform); Physics.SyncTransforms();
            Assert.IsTrue(probe.isTrigger,"Clearance query must not add another solid movement collider");
            Assert.IsNull(BotCollisionSteering.Blocker(actor.transform.position,Vector3.right,.6f,actor.transform,probe));
            Assert.IsNotNull(BotCollisionSteering.Blocker(actor.transform.position,Vector3.left,.6f,actor.transform,probe));
        }
        [Test] public void ClearanceDistinguishesClimbableStepsFromTorsoObstacles()
        {
            Box("Climbable tread",new Vector3(1,.17f,0),new Vector3(.4f,.34f,2));
            var actor = new GameObject("Step actor"); actor.transform.SetParent(_root.transform);
            var probe = BotCollisionSteering.CreateProbe(actor.transform); Physics.SyncTransforms();
            Assert.IsNull(BotCollisionSteering.Blocker(Vector3.zero,Vector3.right,1,actor.transform,probe));
            Box("Too high",new Vector3(-1,.3f,0),new Vector3(.4f,.6f,2)); Physics.SyncTransforms();
            Assert.IsNotNull(BotCollisionSteering.Blocker(Vector3.zero,Vector3.left,1,actor.transform,probe));
        }
        [Test] public void AllEightNeighborhoodHomesHaveCompleteCollisionRoutes()
        {
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/DetroitNeighborhood.unity");
            Physics.SyncTransforms(); var match = Object.FindFirstObjectByType<MatchStateNetwork>();
            Assert.IsNotNull(match);
            var entries = Object.FindObjectsByType<HidingSpotInteractable>().Where(spot => spot.entryPoint).Select(spot => spot.entryPoint).ToArray();
            Assert.GreaterOrEqual(entries.Length,8,"Audit each home's existing safe hiding entry, not just the four match spawn slots");
            var data = BotNavigationWorld.BuildCollisionData(); Assert.IsNotNull(data);
            var registration = NavMesh.AddNavMeshData(data); var lines = new List<string>(); var failures = new List<string>();
            try
            {
                var origin = match.hunterSpawnPoints[0].position;
                bool sampledStart = NavMesh.SamplePosition(origin,out var start,.8f,NavMesh.AllAreas);
                Assert.IsTrue(sampledStart,"Hunter start must be on collision navigation");
                var markers = Object.FindObjectsByType<Transform>(FindObjectsSortMode.None).Where(point=>point.name.StartsWith("DoorInside_") || point.name.StartsWith("DoorOutside_") || point.name.StartsWith("Interior_"));
                foreach (var point in entries.Concat(markers))
                {
                    var path = new NavMeshPath();
                    bool sampledEnd = NavMesh.SamplePosition(point.position,out var end,.8f,NavMesh.AllAreas);
                    bool complete = sampledEnd && Mathf.Abs(end.position.y-point.position.y)<.45f &&
                        BotNavigationWorld.Path(start.position,end.position,path,out _); // the stitched route bots follow (mansion start exceeds one query's node limit)
                    string line = point.name+" requested="+point.position+" sampled="+end.position+" complete="+complete+" status="+path.status+" corners="+string.Join("|",BotNavigationWorld.Corners(path).Select(corner=>corner.ToString("F3")));
                    lines.Add(line); if (!complete && entries.Contains(point)) failures.Add(line);
                }
                string output = Path.GetFullPath("../Porting/GameplayRevision/scene_navigation.txt");
                File.WriteAllLines(output,lines);
                var diagnostic = new List<string>();
                var region = new Bounds(new Vector3(-30,1,-14),new Vector3(10,4,10));
                foreach (var collider in Object.FindObjectsByType<Collider>().Where(c=>!c.isTrigger && c.bounds.Intersects(region)))
                    diagnostic.Add("COLLIDER "+collider.transform.parent?.name+"/"+collider.name+" bounds="+collider.bounds+" scale="+collider.transform.lossyScale);
                diagnostic.Add("x,z,physicalY,navY");
                for (float z=-17;z<=-11;z+=.2f) for (float x=-32;x<=-28;x+=.2f)
                {
                    var hit = Physics.RaycastAll(new Vector3(x,2.2f,z),Vector3.down,5,~0,QueryTriggerInteraction.Ignore)
                        .Where(h=>!h.collider.GetComponentInParent<DoorInteractable>() && h.normal.y>.6f).OrderBy(h=>h.distance).FirstOrDefault();
                    if (!hit.collider) continue;
                    NavMesh.SamplePosition(hit.point,out var nav,.5f,NavMesh.AllAreas);
                    diagnostic.Add($"{x:0.00},{z:0.00},{hit.point.y:0.000},{nav.position.y:0.000}");
                }
                File.WriteAllLines(Path.GetFullPath("../Porting/GameplayRevision/porch_diagnostic.txt"),diagnostic);
                Assert.IsEmpty(failures,string.Join("\n",failures));
            }
            finally { registration.Remove(); Object.DestroyImmediate(data); }
        }
    }
}
#endif
