#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using Unity.Netcode;
using UnityEngine;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using ProjectHollywood.Interaction;
using UnityEditor.SceneManagement;
using System.IO;

namespace ProjectHollywood.Editor.Tests
{
    public class PortReviewRegressionTests
    {
        private readonly List<GameObject> _objects = new List<GameObject>();
        private static readonly Vector3 Origin = new Vector3(1000, 1000, 1000);

        private GameObject Box(string name, Vector3 offset, Vector3 scale)
        {
            var go = new GameObject(name);
            go.transform.position = Origin + offset;
            go.transform.localScale = scale;
            go.AddComponent<BoxCollider>();
            _objects.Add(go);
            return go;
        }

        [TearDown]
        public void Cleanup()
        {
            foreach (var go in _objects) if (go != null) UnityEngine.Object.DestroyImmediate(go);
            _objects.Clear();
        }

        [TestCase(typeof(NetworkPlayerCharacter), RpcInvokePermission.Owner)]
        [TestCase(typeof(MatchStateNetwork), RpcInvokePermission.Server)]
        public void ClientRequests_HaveExplicitInvocationPermission(Type component, RpcInvokePermission expected)
        {
            int checkedMethods = 0;
            foreach (var method in component.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            {
                var rpc = method.GetCustomAttribute<RpcAttribute>();
                if (rpc == null) continue;
                var data = method.GetCustomAttributesData();
                foreach (var attr in data)
                {
                    if (attr.AttributeType != typeof(RpcAttribute)) continue;
                    var target = (SendTo)attr.ConstructorArguments[0].Value;
                    Assert.AreEqual(target == SendTo.Server ? expected : RpcInvokePermission.Server,
                        rpc.InvokePermission, $"{component.Name}.{method.Name} must not use Everyone invocation permission.");
                    checkedMethods++;
                }
            }
            Assert.Greater(checkedMethods, 0);
        }

        [Test]
        public void CombatLineOfSight_RejectsSolidWallAndAcceptsClearPath()
        {
            Vector3 from = Origin + Vector3.up;
            Vector3 to = from + Vector3.forward * 3;
            Assert.IsTrue(GameplayPhysics.HasLineOfSight(from, to, null, null));
            Box("BlockingWall", new Vector3(0, 1, 1.5f), new Vector3(3, 3, 0.2f));
            Physics.SyncTransforms();
            Assert.IsFalse(GameplayPhysics.HasLineOfSight(from, to, null, null));
        }

        [Test]
        public void CameraCast_IgnoresAvatarButStillFindsWallBehindIt()
        {
            var avatar = Box("Avatar", new Vector3(0, 1, -0.6f), new Vector3(0.6f, 1, 0.6f));
            Box("Wall", new Vector3(0, 1, -2), new Vector3(3, 3, 0.2f));
            Physics.SyncTransforms();
            Vector3 pivot = Origin + Vector3.up;
            Vector3 resolved = GameplayPhysics.ResolveCameraPosition(pivot, pivot + Vector3.back * 4, avatar.transform);
            float distance = Vector3.Distance(pivot, resolved);
            Assert.That(distance, Is.GreaterThan(1f).And.LessThan(1.9f));
        }

        [Test]
        public void StandingAndVaultClearance_RejectsLowCeiling()
        {
            Box("LowCeiling", new Vector3(0, 1.45f, 0), new Vector3(3, 0.1f, 3));
            Physics.SyncTransforms();
            Assert.IsTrue(GameplayPhysics.CanOccupy(Origin, 1.15f, 0.35f, null));
            Assert.IsFalse(GameplayPhysics.CanOccupy(Origin, 1.8f, 0.35f, null));
        }

        [Test]
        public void MovementValidation_RejectsNaNAndInfinity()
        {
            Assert.IsFalse(GameplayPhysics.IsFinite(new Vector2(float.NaN, 0)));
            Assert.IsFalse(GameplayPhysics.IsFinite(new Vector3(0, float.PositiveInfinity, 0)));
            Assert.IsFalse(GameplayPhysics.IsFinite(float.NegativeInfinity));
            Assert.IsTrue(GameplayPhysics.IsFinite(new Vector2(0.5f, -1)));
        }

        [Test]
        public void ConnectionReservations_CountClientsOnceAcrossHandshakeStages()
        {
            Assert.AreEqual(3, SessionController.CountOccupiedHumanSlots(
                new ulong[] { 0, 1, 2 }, new ulong[] { 1, 2 }));
            Assert.AreEqual(5, SessionController.CountOccupiedHumanSlots(
                new ulong[] { 0, 1 }, new ulong[] { 2, 3, 4 }));
            Assert.AreEqual(5, SessionController.CountOccupiedHumanSlots(
                new ulong[] { 0 }, new ulong[] { 1, 2, 3, 4, 4 }));
        }

        [Test]
        public void HidingSpot_TracksObjectIdentityForBotsAndPlayers()
        {
            var go = new GameObject("ReviewWardrobe");
            _objects.Add(go);
            var hiding = go.AddComponent<HidingSpotInteractable>();
            Assert.AreEqual(HidingSpotInteractable.NoOccupantId, hiding.OccupantObjectId.Value);
        }

        [Test]
        public void Mansion_SpawnPointsAndHidingExitsHaveCapsuleClearance()
        {
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/Mansion.unity", OpenSceneMode.Single);
            Physics.SyncTransforms();
            var problems = new List<string>();
            var match = UnityEngine.Object.FindAnyObjectByType<MatchStateNetwork>();
            foreach (var spawn in match.hunterSpawnPoints)
                if (!GameplayPhysics.CanOccupy(spawn.position, 1.8f, 0.35f, null)) problems.Add("Blocked hunter spawn: " + spawn.name);
            foreach (var spawn in match.survivorSpawnPoints)
                if (!GameplayPhysics.CanOccupy(spawn.position, 1.8f, 0.35f, null)) problems.Add("Blocked survivor spawn: " + spawn.name);
            foreach (var spot in UnityEngine.Object.FindObjectsByType<HidingSpotInteractable>())
                if (!GameplayPhysics.CanOccupy(spot.entryPoint.position, 1.8f, 0.35f, null)) problems.Add("Blocked hiding exit: " + spot.spotDisplayName);
            string path = Path.GetFullPath(Path.Combine(Application.dataPath, "../../Porting/Review_2026-10-16/mansion_clearance.txt"));
            File.WriteAllLines(path, problems.Count == 0 ? new[] { "All saved mansion spawn points and hiding exits have standing capsule clearance." } : problems);
            Assert.IsEmpty(problems, string.Join("\n", problems));
        }
    }
}
#endif
