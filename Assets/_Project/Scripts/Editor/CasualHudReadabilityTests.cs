#if UNITY_EDITOR
using System;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using ProjectHollywood.Config;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using ProjectHollywood.UI;
using Unity.Netcode;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor.Tests
{
    public class CasualHudReadabilityTests
    {
        private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
        private Scene _scene;
        private MatchStateNetwork _match;
        private NetworkPlayerCharacter _guest;
        private object _previousHudVisibility;
        private NetworkList<ReceiptSlot> _reviewReceipts;

        private static T Field<T>(object target, string name) => (T)target.GetType().GetField(name, Private).GetValue(target);
        private static object Call(object target, string name, params object[] args) => target.GetType().GetMethod(name, Private).Invoke(target, args);
        private string Next() => (string)typeof(GameplayHudUI).GetMethod("ReceiptNextAction", BindingFlags.NonPublic | BindingFlags.Static)
            .Invoke(null, new object[] { _match, _guest });

        [SetUp]
        public void SetUp()
        {
            // The Unity test runner restores the user's scenes after EditMode tests finish.
            _scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var visibility = typeof(GameplayHudUI).GetField("_hudVisibilityCache", BindingFlags.NonPublic | BindingFlags.Static);
            _previousHudVisibility = visibility.GetValue(null); visibility.SetValue(null, true);
            _reviewReceipts = null;
            _match = new GameObject("HUD review match", typeof(NetworkObject)).AddComponent<MatchStateNetwork>();
            _guest = new GameObject("HUD review player", typeof(NetworkObject), typeof(CharacterController)).AddComponent<NetworkPlayerCharacter>();
            _guest.Role.Value = PlayerRole.Survivor;
            _match.ReceiptMode.Value = true;
            _match.ReceiptsRequired.Value = 5;
            Field<NetworkVariable<int>>(_match, "_guestsAtStart").Value = 5;
        }

        [TearDown]
        public void TearDown()
        {
            typeof(GameplayHudUI).GetField("_hudVisibilityCache", BindingFlags.NonPublic | BindingFlags.Static).SetValue(null, _previousHudVisibility);
            _reviewReceipts?.Dispose();
            if (_scene.IsValid())
                foreach (var root in _scene.GetRootGameObjects()) Object.DestroyImmediate(root);
        }

        private GameplayHudUI MakeHud()
        {
            var hud = new GameObject("HUD review").AddComponent<GameplayHudUI>();
            Call(hud, "BuildHudUi");
            Canvas.ForceUpdateCanvases();
            Call(hud, "LayoutCompactHud");
            return hud;
        }

        private void EnableReviewMatch()
        {
            typeof(NetworkBehaviour).GetProperty("IsSpawned").SetValue(_match, true);
            typeof(NetworkBehaviour).GetProperty("IsSpawned").SetValue(_guest, true);
            _match.Phase.Value = MatchPhase.Playing;
        }

        [Test]
        public void FreakwoodIsTheDefaultInTheConfigBootstrapAndMenus()
        {
            Assert.AreEqual(FreakwoodHillsLayout.Scene, GameConfig.DefaultGameplayScene);
            var config = ScriptableObject.CreateInstance<GameConfig>();
            try { Assert.AreEqual(FreakwoodHillsLayout.Scene, config.defaultGameplayScene); }
            finally { Object.DestroyImmediate(config); }
            Assert.AreEqual(FreakwoodHillsLayout.Scene,
                UnityEditor.AssetDatabase.LoadAssetAtPath<GameConfig>("Assets/_Project/Config/GameConfig.asset").defaultGameplayScene);
            StringAssert.Contains("selectedGameplayScene: " + FreakwoodHillsLayout.Scene,
                File.ReadAllText("Assets/_Project/Scenes/Bootstrap.unity"));
            Assert.AreEqual(FreakwoodHillsLayout.Scene, SoloRules.Maps[0], "solo and hangout use the first map when no selection is saved");
            var menu = new GameObject("Default arena menu").AddComponent<MainMenuUI>();
            Assert.AreEqual(FreakwoodHillsLayout.Scene, Field<string>(menu, "_selectedScene"));
            Assert.AreEqual(FreakwoodHillsLayout.Scene, Field<string>(menu, "_soloMap"));
        }

        [Test]
        public void MenusOfferOnlyFreakwoodDetroitNewYorkAndCristalLake()
        {
            CollectionAssert.AreEquivalent(new[] { FreakwoodHillsLayout.Scene, "DetroitNeighborhood", WhitePartyLayout.Scene, CristalLakeLayout.Scene }, SoloRules.Maps);
            var menu = new GameObject("Arena cycle menu").AddComponent<MainMenuUI>();
            try
            {
                var toggle = typeof(MainMenuUI).GetMethod("ToggleSelectedScene", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                Assert.IsNotNull(toggle);
                var seen = new System.Collections.Generic.HashSet<string>();
                for (int i = 0; i < SoloRules.Maps.Length * 2; i++)
                {
                    toggle.Invoke(menu, null);
                    var scene = Field<string>(menu, "_selectedScene");
                    CollectionAssert.Contains(SoloRules.Maps, scene, "CHANGE MAP landed on a map the menu doesn't offer");
                    seen.Add(scene);
                }
                Assert.AreEqual(SoloRules.Maps.Length, seen.Count, "CHANGE MAP should reach every offered map");
            }
            finally { Object.DestroyImmediate(menu.gameObject); }
        }

        [TestCase(false, PlayerRole.Survivor)]
        [TestCase(true, PlayerRole.Survivor)]
        [TestCase(false, PlayerRole.Hunter)]
        [TestCase(true, PlayerRole.Hunter)]
        public void ControllerRetainsInventoryVitalsAndNervesWithTheOldHudPreferenceOff(bool touchScreen, PlayerRole role)
        {
            using var scope = new ControllerHudScope(touchScreen);
            var hud = MakeHud();
            EnableReviewMatch();
            using var players = new NetworkList<PlayerSessionData>();
            _match.Players = players;
            _guest.Role.Value = role;
            _guest.IsAlive.Value = true;
            _guest.Health.Value = 73;
            _guest.MedkitCount.Value = 2;
            _guest.FreezeCharges.Value = 4;
            _guest.Photos.Value = 3;
            _guest.UploadProgress.Value = .5f;
            TouchControlsHud.Attach(_guest);
            var touchHud = _guest.GetComponentInChildren<TouchControlsHud>(true);

            // Begin with the expanded touch tray, including its nested Canvas. Switching to a controller must keep it rendered.
            PhoneHudLayout.ActionsExpanded = true;
            RefreshHud(hud);
            scope.UseController(true);
            RefreshHud(hud);
            if (touchHud != null)
            {
                Call(touchHud, "Update");
                Assert.IsFalse(Field<RectTransform>(touchHud, "_safeArea").gameObject.activeInHierarchy,
                    "controller mode must hide the touch buttons and drag zones");
            }

            Assert.IsTrue(GameplayHudUI.IsEssentialHudVisible);
            Assert.IsFalse(GameplayHudUI.IsHudDetailsVisible, "controllers default to the trimmed top HUD");
            Assert.IsFalse(PhoneHudLayout.MatchHud, "the controller must remove the touch layout");
            Assert.IsTrue(Field<RectTransform>(hud, "_statusPanel").gameObject.activeInHierarchy);
            Assert.IsTrue(Field<RectTransform>(hud, "_abilityTray").gameObject.activeInHierarchy);
            Assert.IsTrue(Field<Text>(hud, "_timerLabel").gameObject.activeInHierarchy);
            Assert.IsFalse(Field<RectTransform>(hud, "_identityPanel").gameObject.activeInHierarchy);
            Assert.IsFalse(Field<RectTransform>(hud, "_hudTogglePanel").gameObject.activeInHierarchy);
            Assert.IsFalse(Field<RectTransform>(hud, "_objectiveStrip").gameObject.activeInHierarchy);
            Assert.IsTrue(Field<Text>(hud, "_padObjective").gameObject.activeInHierarchy, "a pad always has the one line saying what to do");
            Assert.IsNotEmpty(Field<Text>(hud, "_padObjective").text);
            Assert.IsTrue(Field<RectTransform>(hud, "_uploadPanel").gameObject.activeInHierarchy);
            if (role == PlayerRole.Survivor)
            {
                StringAssert.Contains("MEDKIT", Field<Text>(hud, "_statusPrimary").text);
                StringAssert.Contains("FREEZE 4", Field<Text>(hud, "_statusSecondary").text);
                Assert.IsTrue(Field<RectTransform>(hud, "_survivorTray").gameObject.activeInHierarchy);
                Assert.IsTrue(Field<RectTransform>(hud, "_nervesPanel").gameObject.activeInHierarchy);
                Assert.AreEqual("NERVES · FULL", Field<Text>(hud, "_nervesLabel").text);
                _guest.StaminaPercent.Value = 50; _guest.SodaCount.Value = 1;
                MechanicsHud.Attach(_guest);
                var mechanics = _guest.GetComponentInChildren<MechanicsHud>();
                Call(mechanics, "Update");
                Assert.IsTrue(Field<RectTransform>(mechanics, "_stamina").gameObject.activeInHierarchy);
                StringAssert.Contains("SODA IN HAND", Field<Text>(mechanics, "_soda").text);
            }
            else Assert.IsTrue(Field<RectTransform>(hud, "_hunterTray").gameObject.activeInHierarchy);
            var trayCanvas = Field<Canvas>(hud, "_phoneAbilitiesCanvas");
            if (trayCanvas != null) Assert.IsTrue(trayCanvas.enabled, "disabling this Canvas would hide inventory after a touch-to-controller switch");
            Capture(GameObject.Find("GameplayHudCanvas").GetComponent<Canvas>(), $"controller_{role}_{(touchScreen ? "phone" : "desktop")}");
            typeof(NetworkPlayerCharacter).GetProperty("CurrentInteractionPrompt").SetValue(_guest, "[X] PHOTOGRAPH EVIDENCE");
            Call(hud, "UpdateCompactInteractionPrompt", _guest);
            Assert.IsTrue(Field<RectTransform>(hud, "_promptPanel").gameObject.activeInHierarchy,
                "interaction prompts are essential on controller too");
            typeof(NetworkPlayerCharacter).GetProperty("CurrentInteractionPrompt").SetValue(_guest, string.Empty);

            GameplayHudUI.ToggleHudDetails(); RefreshHud(hud);
            Assert.IsTrue(Field<RectTransform>(hud, "_identityPanel").gameObject.activeInHierarchy);
            Assert.IsTrue(Field<RectTransform>(hud, "_objectiveStrip").gameObject.activeInHierarchy);
            GameplayHudUI.ToggleHudDetails(); RefreshHud(hud);
            Assert.IsTrue(Field<RectTransform>(hud, "_abilityTray").gameObject.activeInHierarchy);

            scope.UseController(false); RefreshHud(hud);
            Assert.IsFalse(GameplayHudUI.IsGameplayHudVisible, "changing input devices must not rewrite the saved HUD choice");
            if (touchScreen)
            {
                Assert.IsTrue(PhoneHudLayout.MatchHud);
                Assert.IsTrue(Field<RectTransform>(hud, "_phoneSummary").gameObject.activeInHierarchy);
            }
            else Assert.IsFalse(Field<RectTransform>(hud, "_roleHudRoot").gameObject.activeInHierarchy);
        }

        [Test]
        public void ControllerDetailsDefaultOffEvenWhenTheKeyboardHudIsOnAndRememberTheirOwnChoice()
        {
            using var scope = new ControllerHudScope(false);
            typeof(GameplayHudUI).GetField("_hudVisibilityCache", BindingFlags.NonPublic | BindingFlags.Static).SetValue(null, true);
            scope.UseController(true);
            Assert.IsFalse(GameplayHudUI.IsHudDetailsVisible);
            Assert.IsTrue(GameplayHudUI.IsEssentialHudVisible);
            GameplayHudUI.ToggleHudDetails();
            scope.UseController(false);
            Assert.IsTrue(GameplayHudUI.IsGameplayHudVisible, "controller settings must not change the keyboard HUD");
            scope.UseController(true);
            Assert.IsTrue(GameplayHudUI.IsHudDetailsVisible, "switching back to the controller keeps the explicit details choice");
        }

        private void RefreshHud(GameplayHudUI hud)
        {
            typeof(MatchStateNetwork).GetProperty("Instance").SetValue(null, _match);
            Call(hud, "UpdatePresentationHud", _match);
            Call(hud, "UpdateOnlineHud", _match);
            Call(hud, "UpdateRoleHud", _match, _guest);
            Call(hud, "UpdateReceiptHud", _match, _guest);
            Call(hud, "UpdatePhoneHud", _match, _guest);
            Call(hud, "UpdateCompactInteractionPrompt", _guest);
        }

        private sealed class ControllerHudScope : IDisposable
        {
            private const string DetailsKey = "ProjectHollywood.ControllerHudDetails";
            private static readonly FieldInfo Details = typeof(GameplayHudUI).GetField("_controllerHudDetailsCache", BindingFlags.NonPublic | BindingFlags.Static);
            private static readonly FieldInfo Visibility = typeof(GameplayHudUI).GetField("_hudVisibilityCache", BindingFlags.NonPublic | BindingFlags.Static);
            private readonly object _details = Details.GetValue(null), _visibility = Visibility.GetValue(null);
            private readonly bool _controller = GameControls.UsingController, _touch = TouchControls.EditorForce, _expanded = PhoneHudLayout.ActionsExpanded;
            private readonly int? _saved = PlayerPrefs.HasKey(DetailsKey) ? PlayerPrefs.GetInt(DetailsKey) : (int?)null;
            public ControllerHudScope(bool touchScreen)
            {
                PlayerPrefs.DeleteKey(DetailsKey); Details.SetValue(null, null); Visibility.SetValue(null, false);
                TouchControls.EditorForce = touchScreen; UseController(false);
            }
            public void UseController(bool controller) => typeof(GameControls).GetProperty("UsingController").SetValue(null, controller);
            public void Dispose()
            {
                if (_saved.HasValue) PlayerPrefs.SetInt(DetailsKey, _saved.Value); else PlayerPrefs.DeleteKey(DetailsKey);
                PlayerPrefs.Save(); Details.SetValue(null, _details); Visibility.SetValue(null, _visibility);
                TouchControls.EditorForce = _touch; PhoneHudLayout.ActionsExpanded = _expanded; UseController(_controller);
            }
        }

        [Test]
        public void ObjectiveFollowsThePlayersCurrentTask()
        {
            Assert.AreEqual("FIND A RECEIPT", Next());
            _guest.CarriedReceipt.Value = 0;
            StringAssert.Contains("PAYPHONE", Next());
            _guest.UploadProgress.Value = .5f;
            StringAssert.Contains("STAY NEAR", Next());
            _guest.IsTraitor.Value = true;
            StringAssert.Contains("HELP DIDDY", Next());
            _guest.IsTraitor.Value = false;
            _guest.Role.Value = PlayerRole.Hunter;
            StringAssert.Contains("STOP THE GUESTS", Next());
        }

        [Test]
        public void HunterGetsTheGateLocationOnlyAfterTheExistingDelay()
        {
            var manager = new GameObject("HUD clock").AddComponent<NetworkManager>();
            typeof(NetworkBehaviour).GetField("m_NetworkManager", Private).SetValue(_match, manager);
            _match.RaidGate.Value = new Vector3(-80, 0, 0);
            _match.Raid.Value = RaidStage.Incoming;
            _match.RaidFuse.Value = 6f;
            _match.RaidTipOffAt.Value = 8d;
            _guest.Role.Value = PlayerRole.Hunter;
            StringAssert.Contains("LOCATION", Next());
            StringAssert.DoesNotContain("WEST", Next());
            _match.Raid.Value = RaidStage.GateOpen;
            StringAssert.DoesNotContain("WEST", Next(), "opening the gate must not reveal it early");
            _match.RaidTipOffAt.Value = -1d;
            StringAssert.Contains("WEST", Next());
            _guest.Role.Value = PlayerRole.Survivor;
            StringAssert.Contains("ESCAPE", Next());
        }

        [Test]
        public void SecondGateCountdownKeepsTheAlreadyOpenExitVisible()
        {
            _match.Raid.Value = RaidStage.GateOpen;
            _match.RaidGate.Value = new Vector3(-80, 0, 0);
            _match.RaidB.Value = RaidStage.Incoming;
            _match.RaidGateB.Value = new Vector3(80, 0, 0);
            _match.RaidFuseB.Value = 5f;
            StringAssert.Contains("ESCAPE THROUGH THE WEST GATE", Next());
            StringAssert.Contains("EAST GATE OPENS IN 5s", Next());
        }

        [TestCase(DealStage.Downed, "CRAWL TO SAFETY")]
        [TestCase(DealStage.Carried, "WAIT FOR RESCUE")]
        [TestCase(DealStage.Tabled, "A TEAMMATE CAN FREE YOU")]
        public void IncapacitatedGuestsGetAnActionTheyCanActuallyTake(DealStage stage, string action)
        {
            _guest.Deal.Value = new DealState { stage = stage };
            _match.Raid.Value = RaidStage.GateOpen;
            StringAssert.Contains(action, Next());
            StringAssert.DoesNotContain("ESCAPE THROUGH", Next());
        }

        [Test]
        public void EscapedAndEliminatedGuestsAreNotSentOnMoreErrands()
        {
            _guest.HasEscaped.Value = true;
            StringAssert.Contains("YOU ESCAPED", Next());
            _guest.HasEscaped.Value = false; _guest.IsAlive.Value = false;
            StringAssert.Contains("SPECTATING", Next());
            _guest.IsAlive.Value = true; _guest.Role.Value = PlayerRole.Spectator;
            StringAssert.Contains("SPECTATING", Next());
        }

        [Test]
        public void EscapeProgressExplainsWhyTheGuestShouldStayAtTheGate()
        {
            _match.Raid.Value = RaidStage.GateOpen;
            _guest.UploadProgress.Value = .4f;
            Assert.AreEqual("ESCAPING · STAY AT THE GATE", Next());
        }

        [Test]
        public void CountdownTextIsReusedBetweenSecondsAndUpdatesOnAGateChange()
        {
            _match.Raid.Value = RaidStage.Incoming;
            _match.RaidGate.Value = new Vector3(-80, 0, 0);
            _match.RaidFuse.Value = 5.8f;
            string first = Next();
            _match.RaidFuse.Value = 5.7f;
            Assert.AreSame(first, Next(), "unchanged instructions should not allocate a new string every frame");
            _match.RaidFuse.Value = 5f;
            StringAssert.Contains("5s", Next());
            _match.RaidGate.Value = new Vector3(80, 0, 0);
            StringAssert.Contains("EAST", Next());
        }

        [TestCase(800f, 0f)]
        [TestCase(960f, 200f)]
        public void NarrowLayoutsMoveTheCardBelowTheTimerInsteadOfShrinkingTheText(float width, float touchReach)
        {
            var hud = MakeHud();
            Call(hud, "LayoutObjectiveCard", new Vector2(width, 540), false, touchReach, 18f);
            var objective = Field<RectTransform>(hud, "_objectiveStrip");
            Assert.GreaterOrEqual(objective.rect.width, 260f);
            Assert.LessOrEqual(objective.anchoredPosition.y, -124f);
            _match.Raid.Value = RaidStage.GateOpen;
            _match.RaidGate.Value = new Vector3(-80, 0, 0);
            _match.RaidB.Value = RaidStage.Incoming;
            _match.RaidGateB.Value = new Vector3(80, 0, 0);
            _match.RaidFuseB.Value = 5f;
            Call(hud, "UpdateObjectiveStrip", _match, _guest);
            CheckFits(Field<Text>(hud, "_objectiveText"));
            CheckFits(Field<Text>(hud, "_objKicker"));
        }

        [TestCase(240f)]
        [TestCase(310f)]
        public void PhoneSummaryFitsTheTaskAndProgressAtSmallWidths(float width)
        {
            var hud = MakeHud();
            Field<RectTransform>(hud, "_roleHudRoot").gameObject.SetActive(true);
            _match.Raid.Value = RaidStage.GateOpen;
            _match.RaidGate.Value = new Vector3(-80, 0, 0);
            _match.RaidB.Value = RaidStage.GateOpen;
            _match.RaidGateB.Value = new Vector3(80, 0, 0);
            Call(hud, "UpdatePhoneSummary", _match, _guest, width, 24f);
            CheckFits(Field<Text>(hud, "_phoneObjective"));
            StringAssert.Contains("0/3 NEEDED", Field<Text>(hud, "_phoneObjective").text);
            var summary = Field<RectTransform>(hud, "_phoneSummary");
            var canvas = summary.GetComponentInParent<Canvas>();
            foreach (Transform child in canvas.transform) child.gameObject.SetActive(child == summary.parent);
            foreach (Transform child in summary.parent) child.gameObject.SetActive(child == summary);
            Capture(canvas, "phone_" + width);
            _guest.HasEscaped.Value = true;
            Call(hud, "UpdatePhoneSummary", _match, _guest, width, 24f);
            Assert.AreEqual("YOU ESCAPED", Field<Text>(hud, "_phoneVitals").text);
        }

        [Test]
        public void PickupCardStopsAdvertisingAnItemAfterADropOrRaid()
        {
            _reviewReceipts = new NetworkList<ReceiptSlot>();
            _match.Receipts = _reviewReceipts;
            _reviewReceipts.Add(new ReceiptSlot { item = 0, state = ReceiptState.Available });
            var card = new GameObject("Pickup review", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler)).AddComponent<EvidencePickupCard>();
            Call(card, "Configure", _guest);
            Call(card, "UpdateCard", _match, 0, .2f);
            Assert.IsNotNull(card.Shown);
            Call(card, "UpdateCard", _match, -1, .01f);
            Assert.IsNull(card.Shown, "dropping a receipt must dismiss its directions immediately");
            Call(card, "UpdateCard", _match, 0, .2f);
            Assert.IsNotNull(card.Shown, "picking the same receipt back up must show fresh directions");
            _match.Raid.Value = RaidStage.Incoming;
            Call(card, "UpdateCard", _match, 0, .01f);
            Assert.IsNull(card.Shown, "payphones are no longer the task once a gate is opening");
        }

        [Test]
        public void RepeatedAnnouncementsDoNotRestartTheBannerAndHiddenHudHidesProgress()
        {
            var hud = MakeHud();
            EnableReviewMatch();
            Call(hud, "OnReceiptAnnouncement", AnnouncementKind.Raid, "GATE OPEN");
            Call(hud, "UpdateReceiptHud", _match, _guest);
            float until = Field<float>(hud, "_bannerUntil");
            Call(hud, "OnReceiptAnnouncement", AnnouncementKind.Raid, "GATE OPEN");
            Assert.AreEqual(until, Field<float>(hud, "_bannerUntil"));
            Assert.IsFalse(Field<GameplayAnnouncementQueue>(hud, "_bannerQueue").TryTake(Time.time, out _));
            _guest.UploadProgress.Value = .5f;
            typeof(GameplayHudUI).GetField("_hudVisibilityCache", BindingFlags.NonPublic | BindingFlags.Static).SetValue(null, false);
            Call(hud, "UpdateReceiptHud", _match, _guest);
            Assert.IsFalse(Field<Text>(hud, "_bannerText").gameObject.activeSelf);
            Assert.IsFalse(Field<RectTransform>(hud, "_uploadPanel").gameObject.activeSelf);
            Assert.IsFalse(Field<RectTransform>(hud, "_introCard").gameObject.activeSelf);
            _match.Phase.Value = MatchPhase.Countdown;
            Call(hud, "UpdateReceiptHud", _match, _guest);
            Assert.AreEqual(0f, Field<float>(hud, "_bannerUntil"), "a new match must not inherit a banner timer");
            Assert.AreEqual(-1, Field<int>(hud, "_leaksSeen"), "a new match must reset the receipt animation state");
        }

        [Test]
        public void SendAndPhoneMoveShareAReadableNoticeBelowTheObjective()
        {
            var hud = MakeHud();
            EnableReviewMatch();
            Call(hud, "OnReceiptAnnouncement", AnnouncementKind.Leak, "GUEST SENT A RECEIPT! 2/5.");
            Call(hud, "OnReceiptAnnouncement", AnnouncementKind.PhoneMoved, "PAYPHONE MOVED TO THE POOL. CHECK YOUR MAP.");
            Call(hud, "UpdateReceiptHud", _match, _guest);
            Call(hud, "LayoutNoticeFeed", false, true);
            var text = Field<Text>(hud, "_feedText");
            CheckFits(text);
            StringAssert.Contains("SENT A RECEIPT", text.text); StringAssert.Contains("PAYPHONE MOVED", text.text);
            var plate = Field<RectTransform>(hud, "_feedPlate");
            var objective = Field<RectTransform>(hud, "_objectiveStrip");
            Assert.Less(plate.anchoredPosition.y, objective.anchoredPosition.y - objective.rect.height);
            Call(hud, "LayoutNoticeFeed", true, true);
            CheckFits(text);
            Call(hud, "LayoutNoticeFeed", true, false);
            Assert.IsFalse(plate.gameObject.activeSelf);
        }

        [Test]
        public void ObjectiveCardShowsTheRealEscapeTargetAndFitsItsText()
        {
            var hud = MakeHud();
            var canvas = GameObject.Find("GameplayHudCanvas").GetComponent<Canvas>();
            var objective = Field<RectTransform>(hud, "_objectiveStrip");
            var receiptRoot = Field<RectTransform>(hud, "_receiptRoot");
            foreach (Transform child in canvas.transform) child.gameObject.SetActive(child == receiptRoot);
            foreach (Transform child in receiptRoot) child.gameObject.SetActive(child == objective);
            objective.anchorMin = objective.anchorMax = Vector2.one;
            objective.pivot = Vector2.one;
            objective.anchoredPosition = new Vector2(-24, -24);
            objective.sizeDelta = new Vector2(330, 136);
            _match.ReceiptsLeaked.Value = 2;
            Call(hud, "UpdateObjectiveStrip", _match, _guest);
            Assert.AreEqual("RECEIPTS SENT", Field<Text>(hud, "_objKicker").text);
            Assert.IsTrue(Field<RectTransform>(hud, "_slipRow").gameObject.activeSelf);
            Capture(canvas, "find_receipt");

            _guest.CarriedReceipt.Value = 0;
            Call(hud, "UpdateObjectiveStrip", _match, _guest);
            CheckFits(Field<Text>(hud, "_objectiveText"));
            Capture(canvas, "carry_receipt");

            _match.Raid.Value = RaidStage.Incoming;
            _match.RaidGate.Value = new Vector3(-80, 0, 0);
            _match.RaidFuse.Value = 6f;
            Call(hud, "UpdateObjectiveStrip", _match, _guest);
            CheckFits(Field<Text>(hud, "_objectiveText"));
            Capture(canvas, "gate_opening");

            _match.Raid.Value = RaidStage.GateOpen;
            _match.RaidGate.Value = new Vector3(-80, 0, 0);
            _match.EscapedCount.Value = 1;
            Call(hud, "UpdateObjectiveStrip", _match, _guest);
            StringAssert.Contains("ESCAPED", Field<Text>(hud, "_objKicker").text);
            StringAssert.Contains("/ 3", Field<Text>(hud, "_objCount").text, "five starting guests need three escapes");
            Assert.IsFalse(Field<RectTransform>(hud, "_slipRow").gameObject.activeSelf);
            CheckFits(Field<Text>(hud, "_objectiveText"));
            Capture(canvas, "escape");

            _match.RaidB.Value = RaidStage.Incoming;
            _match.RaidGateB.Value = new Vector3(80, 0, 0);
            _match.RaidFuseB.Value = 5f;
            Call(hud, "UpdateObjectiveStrip", _match, _guest);
            CheckFits(Field<Text>(hud, "_objectiveText"));
            Capture(canvas, "second_gate");
            _match.EscapedCount.Value = _match.EscapesNeededToWin;
            Call(hud, "UpdateObjectiveStrip", _match, _guest);
            Assert.AreEqual("TEAM GOAL MET", Field<Text>(hud, "_objKicker").text);
            Capture(canvas, "goal_met");
            _guest.Role.Value = PlayerRole.Hunter;
            Call(hud, "UpdateObjectiveStrip", _match, _guest);
            Assert.AreEqual("GUEST GOAL MET", Field<Text>(hud, "_objKicker").text, "Diddy's HUD must identify the opposing side's goal");
        }

        private static void CheckFits(Text text)
        {
            Canvas.ForceUpdateCanvases();
            var settings = text.GetGenerationSettings(text.rectTransform.rect.size);
            // Generate with overflow to measure all lines; truncate would hide clipping from this check.
            settings.fontSize = text.resizeTextForBestFit ? text.cachedTextGenerator.fontSizeUsedForBestFit : text.fontSize;
            settings.resizeTextForBestFit = false;
            settings.verticalOverflow = VerticalWrapMode.Overflow;
            var generator = new TextGenerator();
            generator.Populate(text.text, settings);
            float top = float.NegativeInfinity, bottom = float.PositiveInfinity;
            for (int i = 0; i < generator.verts.Count - 4; i++)
            {
                float y = generator.verts[i].position.y;
                top = Mathf.Max(top, y); bottom = Mathf.Min(bottom, y);
            }
            Assert.Greater(generator.characterCountVisible, 0, "the text must produce visible glyphs");
            Assert.AreEqual(generator.characterCountVisible, text.cachedTextGenerator.characterCountVisible,
                "the on-screen label must not truncate any characters");
            Assert.LessOrEqual((top - bottom) / text.pixelsPerUnit,
                text.rectTransform.rect.height + 1f, text.text + " must fit the objective card");
        }

        private static void Capture(Canvas canvas, string name)
        {
            string folder = Environment.GetEnvironmentVariable("HOLLYWOOD_CASUAL_HUD_CAPTURE");
            if (string.IsNullOrEmpty(folder) || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
            Directory.CreateDirectory(folder);
            var camera = new GameObject("HUD review camera").AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.09f, .11f, .13f);
            camera.nearClipPlane = .01f;
            canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera; canvas.planeDistance = 1f;
            var rt = new RenderTexture(1280, 720, 24);
            var previous = RenderTexture.active;
            var pipeline = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            float renderScale = pipeline != null ? pipeline.renderScale : 1f;
            Texture2D texture = null;
            try
            {
                // The game uses overlay UI at native resolution. Avoid downscaling this camera-based review with world quality.
                if (pipeline != null) pipeline.renderScale = 1f;
                camera.targetTexture = rt;
                Canvas.ForceUpdateCanvases();
                RenderPipeline.SubmitRenderRequest(camera, new RenderPipeline.StandardRequest { destination = rt });
                RenderTexture.active = rt;
                texture = new Texture2D(1280, 720, TextureFormat.RGB24, false);
                texture.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); texture.Apply();
                File.WriteAllBytes(Path.Combine(folder, name + ".png"), texture.EncodeToPNG());
            }
            finally
            {
                if (pipeline != null) pipeline.renderScale = renderScale;
                canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.worldCamera = null;
                RenderTexture.active = previous; camera.targetTexture = null;
                if (texture != null) Object.DestroyImmediate(texture);
                Object.DestroyImmediate(rt); Object.DestroyImmediate(camera.gameObject);
            }
        }
    }
}
#endif
