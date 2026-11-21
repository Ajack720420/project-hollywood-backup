#if UNITY_EDITOR
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using ProjectHollywood.Config;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Interaction;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using Unity.Netcode;
using UnityEngine;

namespace ProjectHollywood.Editor.Tests
{
    public sealed class SharedGameplayUsabilityTests
    {
        private static readonly Vector3 Origin = new Vector3(950, 40, -950);
        private static readonly MethodInfo Simulate = typeof(NetworkPlayerCharacter).GetMethod("SimulateOnFoot", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly MethodInfo Find = typeof(NetworkPlayerCharacter).GetMethod("FindBestInteractable", BindingFlags.Instance | BindingFlags.NonPublic);
        private readonly List<GameObject> _objects = new List<GameObject>();
        private NetworkPlayerCharacter _actor;
        private CharacterController _cc;
        private GameObject _floor;
        private GameConfig _previousConfig, _config;
        private float _vertical;

        private GameObject Make(string name, Vector3 offset)
        {
            var obj = new GameObject(name); obj.transform.position = Origin + offset; _objects.Add(obj); return obj;
        }

        [SetUp]
        public void SetUp()
        {
            _previousConfig = GameConfig.Instance;
            _config = ScriptableObject.CreateInstance<GameConfig>(); GameConfig.Instance = _config;
            _floor = Make("Jump test floor", Vector3.down * .5f);
            _floor.AddComponent<BoxCollider>().size = new Vector3(8, 1, 8);
            var actor = Make("Gameplay usability actor", Vector3.zero);
            actor.AddComponent<NetworkObject>();
            _cc = actor.AddComponent<CharacterController>();
            _cc.height = 1.8f; _cc.center = Vector3.up * .9f; _cc.radius = .3f;
            _cc.skinWidth = .03f; _cc.stepOffset = .2f; _cc.minMoveDistance = 0;
            new GameObject("HunterVisual").transform.SetParent(actor.transform, false);
            new GameObject("SurvivorVisual").transform.SetParent(actor.transform, false);
            _actor = actor.AddComponent<NetworkPlayerCharacter>();
            // Ordinary MonoBehaviour Awake is not called by an EditMode test; initialise the same controller cache as play.
            typeof(NetworkPlayerCharacter).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(_actor, null);
            Place(.01f); _vertical = -2f;
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var obj in _objects) if (obj) Object.DestroyImmediate(obj);
            _objects.Clear();
            GameConfig.Instance = _previousConfig; Object.DestroyImmediate(_config);
            Physics.SyncTransforms();
        }

        private void Place(float height)
        {
            _cc.enabled = false; _actor.transform.position = Origin + Vector3.up * height; _cc.enabled = true;
            Physics.SyncTransforms(); _cc.Move(Vector3.down * .001f);
        }

        private void Step(bool pressed, bool server, bool cancelled = false)
        {
            var args = new object[] { Vector2.zero, 0f, false, pressed, _vertical, .02f, server, cancelled };
            Simulate.Invoke(_actor, args); _vertical = (float)args[4];
        }

        [TestCase(false)] [TestCase(true)]
        public void BufferedJumpLaunchesAfterTheCapsuleActuallyLands(bool server)
        {
            Place(.32f); _vertical = -1.5f;
            Step(true, server);
            Assert.Less(_vertical, 0, "an early press must not grant an air jump");
            bool launched = false;
            for (int i = 0; i < 10; i++) { Step(false, server); if (_vertical > 1f) { launched = true; break; } }
            Assert.IsTrue(launched, "the early press should launch as soon as the capsule lands");
            int extraLaunches = 0;
            for (int i = 0; i < 65; i++)
            {
                float previous = _vertical; Step(false, server);
                if (_vertical > 1f && previous <= 0) extraLaunches++;
            }
            Assert.AreEqual(0, extraLaunches, "the same press must never bounce again");
        }

        [TestCase(false, 2, true)] [TestCase(true, 2, true)]
        [TestCase(false, 10, false)] [TestCase(true, 10, false)]
        public void LeavingARealEdgeKeepsOnlyTheShortGraceWindow(bool server, int offTicks, bool expected)
        {
            _cc.Move(Vector3.down * .1f); Step(false, server);
            Assert.IsTrue(_cc.isGrounded);
            _floor.SetActive(false); Physics.SyncTransforms();
            for (int i = 0; i < offTicks; i++) Step(false, server);
            Step(true, server);
            Assert.AreEqual(expected, _vertical > 1f);
        }

        [TestCase(false)] [TestCase(true)]
        public void CancellingInputBeforeLandingDiscardsTheBufferedJump(bool server)
        {
            Place(.3f); _vertical = -1.5f;
            Step(true, server); Step(false, server, true);
            for (int i = 0; i < 25; i++)
            {
                Step(false, server);
                Assert.LessOrEqual(_vertical, 0f, "opening a menu must not queue a landing jump");
            }
        }

        [TestCase(false)] [TestCase(true)]
        public void HittingALowCeilingStopsTheUpwardVelocity(bool server)
        {
            _cc.Move(Vector3.down * .1f);
            var ceiling = Make("Low ceiling", Vector3.up * 2.25f);
            ceiling.AddComponent<BoxCollider>().size = new Vector3(4, .6f, 4);
            Physics.SyncTransforms();
            bool contact = false;
            for (int i = 0; i < 10; i++)
            {
                Step(i == 0, server);
                if ((_cc.collisionFlags & CollisionFlags.Above) == 0) continue;
                Assert.LessOrEqual(_vertical, 0f); contact = true; break;
            }
            Assert.IsTrue(contact, "the test jump should reach the low ceiling");
        }

        private UsabilityInteractionProbe Candidate(string name, Vector3 offset, bool available)
        {
            var obj = Make(name, offset);
            var col = obj.AddComponent<BoxCollider>(); col.isTrigger = true; col.center = Vector3.up * .9f; col.size = new Vector3(.3f, 1, .3f);
            var probe = obj.AddComponent<UsabilityInteractionProbe>(); probe.available = available; return probe;
        }

        private IInteractable Selected()
        {
            Physics.SyncTransforms(); return (IInteractable)Find.Invoke(_actor, new object[] { 0f });
        }

        [Test]
        public void AnAvailableObjectWinsWithoutHidingTheExplanationWhenItIsAlone()
        {
            var info = Candidate("Unavailable nearby station", new Vector3(0, 0, .6f), false);
            Assert.AreSame(info, Selected(), "still explain an unavailable object when nothing else can be used");
            var usable = Candidate("Usable object", new Vector3(.8f, 0, 1.5f), true);
            Assert.AreSame(usable, Selected());
            usable.available = false;
            Assert.AreSame(info, Selected(), "availability changes should be reflected immediately");
        }

        [Test]
        public void AvailabilityDoesNotBypassAWallOrInteractionReach()
        {
            var info = Candidate("Visible explanation", new Vector3(0, 0, .6f), false);
            var usable = Candidate("Usable behind a wall", new Vector3(1.2f, 0, 1.4f), true);
            var wall = Make("Intervening wall", new Vector3(.6f, .9f, .7f));
            wall.AddComponent<BoxCollider>().size = new Vector3(.4f, 2f, .4f);
            Assert.AreSame(info, Selected());
            wall.SetActive(false);
            Assert.AreSame(usable, Selected());
            usable.transform.position = Origin + Vector3.forward * 4f;
            Assert.AreSame(info, Selected(), "being actionable does not extend reach");
        }

        [Test]
        public void MovementSerializationPreservesPendingJumpAndCancellation()
        {
            var input = new MovementCommand { sequence = 7, epoch = 3, jump = true, cancelJump = true };
            var snapshot = new MovementSnapshot { serial = 9, sequence = 7, epoch = 3, turnCamera = true,
                jumpState = new JumpWindowState { buffered = .08f, grounded = .04f }, planar = new Vector2(3.5f, -1.25f) };
            using (var writer = new FastBufferWriter(256, Unity.Collections.Allocator.Temp))
            {
                writer.WriteNetworkSerializable(input); writer.WriteNetworkSerializable(snapshot);
                using (var reader = new FastBufferReader(writer, Unity.Collections.Allocator.Temp))
                {
                    reader.ReadNetworkSerializable(out MovementCommand restoredInput);
                    reader.ReadNetworkSerializable(out MovementSnapshot restoredSnapshot);
                    Assert.IsTrue(restoredInput.jump && restoredInput.cancelJump);
                    Assert.AreEqual(input.sequence, restoredInput.sequence);
                    Assert.IsTrue(JumpRules.SameState(snapshot.jumpState, restoredSnapshot.jumpState));
                    Assert.AreEqual(snapshot.serial, restoredSnapshot.serial);
                    Assert.IsTrue(restoredSnapshot.turnCamera, "a teleport's camera turn survives the wire");
                    Assert.AreEqual(snapshot.planar, restoredSnapshot.planar, "the movement weight's velocity survives the wire");
                }
            }
        }
    }

    public sealed class UsabilityInteractionProbe : MonoBehaviour, IInteractable, IInteractionAvailability
    {
        public bool available;
        public bool HasAvailableAction(NetworkPlayerCharacter player) => available;
        public bool CanInteract(NetworkPlayerCharacter player) => true;
        public string GetPromptText(NetworkPlayerCharacter player) => available ? "[F] Use" : "Recharging";
        public void InteractServer(NetworkPlayerCharacter player) { }
    }
}
#endif
