#if UNITY_EDITOR
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using UnityEngine;

namespace ProjectHollywood.Editor.Tests
{
    /// <summary>Hangout TV typing and size, shooting the party crowd, and aiming down sights (all pure rules).</summary>
    public sealed class HangoutAimNpcTvRulesTests
    {
        // ------------------------------------------------------------------ TV: quick sites, size, typing
        [Test]
        public void GoogleIsOneOfTheQuickSites()
        {
            CollectionAssert.Contains(HangoutTvRules.QuickSiteNames, "GOOGLE");
            int i = System.Array.IndexOf(HangoutTvRules.QuickSiteNames, "GOOGLE");
            Assert.IsTrue(HangoutTvRules.CleanUrl(HangoutTvRules.QuickSites[i], out var url));
            Assert.AreEqual("google.com", HangoutTvRules.SiteName(url));
        }

        [Test]
        public void TvSizesGrowAndWrapAndStayInRange()
        {
            Assert.AreEqual(1f, HangoutTvRules.SizeScale(0));
            for (int i = 1; i < HangoutTvRules.SizeScales.Length; i++)
                Assert.Greater(HangoutTvRules.SizeScale(i), HangoutTvRules.SizeScale(i - 1), "each step is bigger");
            Assert.AreEqual(HangoutTvRules.SizeScales.Length, HangoutTvRules.SizeNames.Length);
            int size = 0;
            for (int i = 0; i < HangoutTvRules.SizeScales.Length; i++) size = HangoutTvRules.NextSize(size);
            Assert.AreEqual(0, size, "the SIZE button wraps back to normal");
            Assert.AreEqual(0, HangoutTvRules.ClampSize(-5));
            Assert.AreEqual(HangoutTvRules.SizeScales.Length - 1, HangoutTvRules.ClampSize(250), "a junk size from the network can't index past the end");
            Assert.Greater(HangoutTvRules.MoveDistanceFor(3), HangoutTvRules.MoveDistanceFor(0), "a bigger TV is put further off");
            Assert.AreEqual(HangoutTvRules.MoveDistance, HangoutTvRules.MoveDistanceFor(0));
        }

        [Test]
        public void TheTvSizeIsPartOfItsReplicatedState()
        {
            var a = new HangoutTvState { placed = true, size = 0 };
            var b = a; b.size = 2;
            Assert.AreNotEqual(a, b, "a size change is a state change, so every peer is told");
            Assert.AreNotEqual(a.GetHashCode(), b.GetHashCode());
            Assert.AreEqual(2, HangoutTvRules.NewPage(b, 7, 1.0).size, "loading a new page keeps the size");
        }

        [Test]
        public void TypedTextIsEscapedIntoTheScriptWhateverItHolds()
        {
            // Built from char codes: quotes, a backslash, a script end tag, a line break, U+2028 and non-ASCII letters.
            string nasty = "he said " + (char)34 + "hi" + (char)34 + (char)92 + " and </script>" + (char)10 + (char)0x2028 + " " + (char)0xe9 + (char)0x65e5;
            string js = HangoutTvRules.TypeScript(nasty, true);
            StringAssert.DoesNotContain("\n", js, "one line, so no raw line break can end the script early");
            StringAssert.DoesNotContain("</script>", js);
            StringAssert.Contains("\\\"hi\\\"", js);
            StringAssert.Contains("\\u00e9", js);
            StringAssert.Contains(",true)", js, "GO presses Enter");
            StringAssert.Contains(",false)", HangoutTvRules.TypeScript("x", false), "DONE only fills the box");
            Assert.AreEqual("\"\"", HangoutTvRules.JsString(null));
        }

        // ------------------------------------------------------------------ the party crowd can be shot
        [Test]
        public void TheDownMaskSetsAndClearsEachPersonAlone()
        {
            var mask = new HangoutNpcMask();
            Assert.IsFalse(mask.Any);
            foreach (int i in new[] { 0, 1, 63, 64, 130, 255 }) mask = mask.With(i, true);
            foreach (int i in new[] { 0, 1, 63, 64, 130, 255 }) Assert.IsTrue(mask.Get(i), "down " + i);
            Assert.IsFalse(mask.Get(2)); Assert.IsFalse(mask.Get(65)); Assert.IsFalse(mask.Get(254));
            mask = mask.With(64, false);
            Assert.IsFalse(mask.Get(64)); Assert.IsTrue(mask.Get(63)); Assert.IsTrue(mask.Get(130));
            Assert.AreEqual(mask, mask.With(300, true), "an index past the end is ignored");
            Assert.IsFalse(mask.Get(-1));
        }

        [Test]
        public void ABulletHitsAStandingPersonAndMissesBesideOrBehindOrAbove()
        {
            var feet = new Vector3(0f, 0f, 10f);
            Vector3 eye = new Vector3(0f, 1.4f, 0f);
            float chest = HangoutNpcRules.RayDistance(eye, Vector3.forward, 50f, feet);
            Assert.That(chest, Is.InRange(9.4f, 10f), "straight at the chest enters about 10 m - their radius away");
            Assert.AreEqual(-1f, HangoutNpcRules.RayDistance(eye, Vector3.forward, 50f, new Vector3(1.5f, 0f, 10f)), "wide of them");
            Assert.AreEqual(-1f, HangoutNpcRules.RayDistance(eye, -Vector3.forward, 50f, feet), "shooting the other way");
            Assert.AreEqual(-1f, HangoutNpcRules.RayDistance(eye, Vector3.forward, 5f, feet), "out of range");
            Assert.AreEqual(-1f, HangoutNpcRules.RayDistance(new Vector3(0f, 3f, 0f), Vector3.forward, 50f, feet), "over their head");
            // 0.40 m off their middle at 10 m: just outside their 0.36 m radius, but inside it plus the bullet's own 0.06 m.
            var grazing = new Vector3(.04f, 0f, 1f);
            Assert.AreEqual(-1f, HangoutNpcRules.RayDistance(new Vector3(0f, 1.0f, 0f), grazing, 50f, feet, 0f), "a hairline bullet passes by");
            Assert.GreaterOrEqual(HangoutNpcRules.RayDistance(new Vector3(0f, 1.0f, 0f), grazing, 50f, feet, .06f), 0f, "the bullet's thickness catches a graze");
            Assert.AreEqual(-1f, HangoutNpcRules.RayDistance(eye, Vector3.zero, 50f, feet), "no direction");
        }

        [Test]
        public void AShotGoesToTheNearestPersonInTheWay()
        {
            var feet = new System.Collections.Generic.List<Vector3> { new Vector3(0f, 0f, 20f), new Vector3(0f, 0f, 8f), new Vector3(3f, 0f, 5f) };
            Vector3 eye = new Vector3(0f, 1.4f, 0f);
            int hit = HangoutNpcRules.FirstHit(eye, Vector3.forward, 40f, feet, null, 0f, out float distance);
            Assert.AreEqual(1, hit, "the one at 8 m, not the one behind them");
            Assert.Less(distance, 8f);
            hit = HangoutNpcRules.FirstHit(eye, Vector3.forward, 40f, feet, i => i != 1, 0f, out distance);
            Assert.AreEqual(0, hit, "someone already down is skipped, so the next person is hit");
            hit = HangoutNpcRules.FirstHit(eye, Vector3.forward, 6f, feet, null, 0f, out distance);
            Assert.AreEqual(-1, hit, "a wall at 6 m stops the bullet before them");
        }

        [Test]
        public void AMeleeSwingFindsTheNearestTargetInSweep()
        {
            var feet = new System.Collections.Generic.List<Vector3>
            {
                new Vector3(0f, 0f, 2.3f),   // standing ahead
                new Vector3(0f, 0f, 1.5f),   // closer ahead
                new Vector3(0f, 0f, -1.6f),  // behind
                new Vector3(0f, 0f, 4.0f),   // out of reach
            };
            int hit = HangoutNpcRules.FirstMeleeHit(Vector3.zero, Vector3.forward, 2.75f, feet, null);
            Assert.AreEqual(1, hit, "nearest NPC in front within reach");
            hit = HangoutNpcRules.FirstMeleeHit(Vector3.zero, Vector3.forward, 2.75f, feet, i => i != 1);
            Assert.AreEqual(0, hit, "skips already-down NPC and picks next in sweep");
            hit = HangoutNpcRules.FirstMeleeHit(Vector3.zero, Vector3.forward, 2.75f, feet, i => i >= 2);
            Assert.AreEqual(-1, hit, "ignores behind and out-of-reach NPCs");
        }

#if !PROJECT_HOLLYWOOD_HEADLESS
        // Opens the real scenes: Unity's Test Runner only (the headless harness has no editor or physics).
        [Test]
        public void PlayableScenesKeepCrowdWithinMaskCapacityAndCashiersReachable()
        {
            foreach (string scene in new[]
            {
                "Assets/_Project/Scenes/DetroitNeighborhood.unity",
                "Assets/_Project/Scenes/FreakwoodHills.unity",
                "Assets/_Project/Scenes/WhiteParty.unity",
                "Assets/_Project/Scenes/CristalLake.unity",
                "Assets/_Project/Scenes/AfterParty.unity",
            })
            {
                UnityEditor.SceneManagement.EditorSceneManager.OpenScene(scene, UnityEditor.SceneManagement.OpenSceneMode.Single);
                Physics.SyncTransforms();
                var crowd = Object.FindObjectsByType<AmbientNpc>(FindObjectsInactive.Include);
                foreach (var n in crowd) HangoutNpcs.Register(n);
                Debug.Log($"[NpcAudit] {scene}: {crowd.Length} AmbientNpc(s)");
                Assert.LessOrEqual(crowd.Length, HangoutNpcRules.Capacity, scene + " exceeds HangoutNpcRules.Capacity");

                foreach (var npc in crowd)
                {
                    if (!npc.name.Contains("cashier", System.StringComparison.OrdinalIgnoreCase)) continue;
                    // Look for a clear customer spot near the counter facing the cashier within melee reach.
                    Vector3 pos = npc.transform.position;
                    bool canHit = false;
                    float bestDist = float.MaxValue;
                    for (int deg = 0; deg < 360 && !canHit; deg += 15)
                    {
                        Vector3 dir = Quaternion.Euler(0, deg, 0) * Vector3.forward;
                        for (float dist = .8f; dist <= 2.9f; dist += .25f)
                        {
                            Vector3 probe = pos + dir * dist;
                            if (!Physics.Raycast(probe + Vector3.up * 1.2f, Vector3.down, out var floor, 2f, ~0, QueryTriggerInteraction.Ignore)) continue;
                            Vector3 stand = floor.point + Vector3.up * .05f;
                            if (!GameplayPhysics.CanOccupy(stand, 1.8f, .36f, null)) continue;
                            float flat = Vector2.Distance(new Vector2(stand.x, stand.z), new Vector2(pos.x, pos.z));
                            bestDist = Mathf.Min(bestDist, flat);
                            Vector3 swing = pos - stand; swing.y = 0f;
                            if (HangoutNpcs.FindMeleeHit(stand, swing.normalized, 2.9f, null, out _) >= 0)
                            {
                                canHit = true;
                                break;
                            }
                        }
                    }
                    Debug.Log($"[NpcAudit]   Cashier '{npc.name}' in {scene}: pos={pos:F2}, nearestStand={bestDist:F2}m, canMeleeHit={canHit}");
                    if (!canHit)
                    {
                        for (int deg = 0; deg < 360; deg += 45)
                        {
                            Vector3 d = Quaternion.Euler(0, deg, 0) * Vector3.forward;
                            Vector3 a = pos + d * 1.8f + Vector3.up * 1.35f;
                            if (Physics.Linecast(a, pos + Vector3.up * 1.35f, out var hit, ~0, QueryTriggerInteraction.Ignore))
                                Debug.Log($"[NpcAudit]     deg={deg} blocked at y+1.35 by {hit.collider.name} ({hit.point:F2})");
                        }
                    }
                    Assert.IsTrue(canHit, $"Customer in {scene} should be able to melee-reach '{npc.name}' over the counter (nearestStand={bestDist:F2}m)");
                }
            }
        }
#endif

        [Test]
        public void ThePersonFallsAwayFromTheShooter()
        {
            Assert.AreEqual("death_back", HangoutNpcRules.DeathClip(new Vector3(0f, 0f, 5f)), "shot from the front, they fall back");
            Assert.AreEqual("death_fwd", HangoutNpcRules.DeathClip(new Vector3(0f, 0f, -5f)), "shot from behind, they fall forward");
            Assert.AreEqual("death_left", HangoutNpcRules.DeathClip(new Vector3(5f, 0f, 1f)));
            Assert.AreEqual("death_right", HangoutNpcRules.DeathClip(new Vector3(-5f, 0f, 1f)));
            Assert.AreEqual(0f, HangoutNpcRules.FallProgress(0f));
            Assert.AreEqual(1f, HangoutNpcRules.FallProgress(99f));
            Assert.Greater(HangoutNpcRules.DownSeconds, HangoutNpcRules.FallSeconds);
        }

        // ------------------------------------------------------------------ aiming down sights
        [Test]
        public void AimingZoomsPullsInSlowsTheLookAndTightensTheShot()
        {
            foreach (var gun in new[] { HangoutGun.Pistol, HangoutGun.Smg, HangoutGun.Shotgun })
            {
                Assert.Less(HangoutAimRules.ZoomFactor(gun), 1f, gun + " zooms in");
                Assert.AreEqual(1f, HangoutAimRules.FovScale(gun, 0f));
                Assert.AreEqual(HangoutAimRules.ZoomFactor(gun), HangoutAimRules.FovScale(gun, 1f), 1e-4f);
            }
            Assert.AreEqual(1f, HangoutAimRules.ZoomFactor(HangoutGun.Fists), "fists have nothing to aim");
            Assert.AreEqual(1f, HangoutAimRules.BoomScale(0f));
            Assert.Less(HangoutAimRules.BoomScale(1f), 1f);
            Assert.AreEqual(1f, HangoutAimRules.LookMultiplier(0f, false));
            Assert.AreEqual(HangoutAimRules.AimedLookScale, HangoutAimRules.LookMultiplier(1f, false), 1e-4f);
            Assert.Less(HangoutAimRules.LookMultiplier(1f, true), HangoutAimRules.LookMultiplier(1f, false), "a target slows the stick further");
            Assert.AreEqual(1f, HangoutAimRules.SpreadScale(false));
            Assert.Less(HangoutAimRules.SpreadScale(true, HangoutGun.Smg), 1f);
            Assert.Less(HangoutAimRules.SpreadScale(true, HangoutGun.Smg), HangoutAimRules.SpreadScale(true, HangoutGun.Shotgun), "the shotgun stays wide");
        }

        [Test]
        public void TheAimBlendEasesInAndOutAndNeverOvershoots()
        {
            float blend = 0f;
            for (int i = 0; i < 100 && blend < 1f; i++) blend = HangoutAimRules.Step(blend, true, 1f / 60f);
            Assert.AreEqual(1f, blend, "fully aimed after a fraction of a second");
            Assert.Less(HangoutAimRules.Step(0f, true, 1f / 60f), 1f, "it eases rather than snapping");
            for (int i = 0; i < 100 && blend > 0f; i++) blend = HangoutAimRules.Step(blend, false, 1f / 60f);
            Assert.AreEqual(0f, blend);
            Assert.AreEqual(.5f, HangoutAimRules.Step(.5f, true, 0f), "no time passes, nothing moves");
        }

        [Test]
        public void ThePadGetsAimAssistThatGrowsWhenAimedAndAMouseGetsNone()
        {
            Assert.AreEqual(0f, HangoutAimRules.AssistDegrees(false, false, true), "a mouse is exact");
            Assert.Greater(HangoutAimRules.AssistDegrees(false, true, false), 0f);
            Assert.Greater(HangoutAimRules.AssistDegrees(false, true, true), HangoutAimRules.AssistDegrees(false, true, false), "aimed down sights, the pad pulls harder");
            Assert.AreEqual(HangoutAimRules.TouchAssistDegrees, HangoutAimRules.AssistDegrees(true, false, false));
            Assert.AreEqual(ProjectHollywood.Player.HangoutTouchRules.TouchAssistDegrees, HangoutAimRules.TouchAssistDegrees, "the two copies of the touch value agree");
            Assert.IsTrue(HangoutAimRules.OnTarget(2f, 10f));
            Assert.IsFalse(HangoutAimRules.OnTarget(20f, 10f), "far from the crosshair");
            Assert.IsFalse(HangoutAimRules.OnTarget(2f, 100f), "too far to care");
            Assert.Less(HangoutAimRules.ReticleScale(1f), HangoutAimRules.ReticleScale(0f), "the crosshair tightens when aimed");
        }

        // ------------------------------------------------------------------ the TV browser with a controller
        [Test]
        public void ADeadZoneAndACurveShapeTheStick()
        {
            Assert.AreEqual(Vector2.zero, HangoutTvRules.ShapeStick(new Vector2(.1f, .1f)), "inside the dead zone nothing moves");
            Assert.AreEqual(Vector2.zero, HangoutTvRules.ShapeStick(Vector2.zero));
            var full = HangoutTvRules.ShapeStick(new Vector2(1f, 0f));
            Assert.AreEqual(1f, full.x, 1e-4f, "full tilt is full speed");
            var half = HangoutTvRules.ShapeStick(new Vector2(.6f, 0f));
            Assert.Greater(half.x, 0f); Assert.Less(half.x, .4f, "the curve keeps small tilts gentle");
            var diagonal = HangoutTvRules.ShapeStick(new Vector2(.7f, .7f));
            Assert.AreEqual(diagonal.x, diagonal.y, 1e-4f, "the direction is kept");
        }

        [Test]
        public void TheStickMovesTheCursorAcrossThePictureAndStopsAtTheEdges()
        {
            var uv = new Vector2(.5f, .5f);
            var right = HangoutTvRules.MoveCursor(uv, new Vector2(1f, 0f), .1f, false);
            Assert.Greater(right.x, uv.x); Assert.AreEqual(uv.y, right.y, 1e-5f);
            var up = HangoutTvRules.MoveCursor(uv, new Vector2(0f, 1f), .1f, false);
            Assert.Less(up.y, uv.y, "stick up moves up the picture (v counts down from the top)");
            Assert.Greater(uv.y - up.y, right.x - uv.x, "a vertical unit is faster than a horizontal one, so the pixel speed is even");
            var slow = HangoutTvRules.MoveCursor(uv, new Vector2(1f, 0f), .1f, true);
            Assert.Less(slow.x - uv.x, right.x - uv.x, "the trigger slows it for precision");
            var edge = new Vector2(.99f, .01f);
            for (int i = 0; i < 100; i++) edge = HangoutTvRules.MoveCursor(edge, new Vector2(1f, 1f), .05f, false);
            Assert.AreEqual(1f, edge.x); Assert.AreEqual(0f, edge.y, "it never leaves the picture");
            Assert.AreEqual(uv, HangoutTvRules.MoveCursor(uv, new Vector2(1f, 1f), 0f, false), "no time, no movement");
        }

        [Test]
        public void TheRightStickWheelsThePageTheWayAMouseWheelDoes()
        {
            Assert.Less(HangoutTvRules.WheelNotches(new Vector2(0f, 1f), .1f).y, 0f, "stick up scrolls the page up (negative notches down)");
            Assert.Greater(HangoutTvRules.WheelNotches(new Vector2(0f, -1f), .1f).y, 0f);
            Assert.Greater(HangoutTvRules.WheelNotches(new Vector2(1f, 0f), .1f).x, 0f);
            Assert.AreEqual(Vector2.zero, HangoutTvRules.WheelNotches(new Vector2(.05f, .05f), .1f));
            Assert.AreEqual(HangoutTvRules.WheelNotchesPerSecond * .1f, -HangoutTvRules.WheelNotches(new Vector2(0f, 1f), .1f).y, 1e-3f);
        }

        [TestCase("https://accounts.google.com/signin?continue=x")]
        [TestCase("https://login.example.com/")]
        [TestCase("https://www.twitch.tv/login")]
        [TestCase("https://shop.example.com/checkout/step2")]
        [TestCase("https://www.example.com/Account/settings")]
        [TestCase("https://example.com/cb?state=1&access_token=abc")]
        [TestCase("https://example.com/page?TOKEN=abc")]
        [TestCase("https://example.com/page?session=abc&x=1")]
        public void SignInAndSecretPagesAreKeptOffTheRoomsTv(string url)
        {
            Assert.IsTrue(HangoutTvRules.PrivatePage(url), url);
        }

        [TestCase("https://m.youtube.com/watch?v=abc&t=30")]
        [TestCase("https://m.twitch.tv/somebody")]
        [TestCase("https://www.google.com/search?q=login")]
        [TestCase("https://www.espn.com/nba/scoreboard")]
        [TestCase("https://example.com/logins-are-fun")]
        [TestCase("https://example.com/page?tokenish=1")]
        [TestCase("https://idaho.example.com/")]
        [TestCase("")]
        [TestCase("not a url")]
        public void OrdinaryPagesStillMoveTheRoom(string url)
        {
            Assert.IsFalse(HangoutTvRules.PrivatePage(url), url);
        }

        [Test]
        public void TheAddressBarShowsTheConnectionAndTheRealHostFirst()
        {
            Assert.AreEqual("HTTPS · www.espn.com/nba", HangoutTvRules.AddressBarText("https://www.espn.com/nba"));
            Assert.AreEqual("HTTPS · m.youtube.com", HangoutTvRules.AddressBarText("https://m.youtube.com/"));
            Assert.AreEqual("HTTPS · m.youtube.com/watch?v=abc", HangoutTvRules.AddressBarText("https://m.youtube.com/watch?v=abc"));
            Assert.AreEqual("NOT SECURE · example.com/a", HangoutTvRules.AddressBarText("http://example.com/a"));
            Assert.AreEqual("HTTPS · NOT SHARED · accounts.google.com/signin", HangoutTvRules.AddressBarText("https://accounts.google.com/signin"));
            Assert.AreEqual("TYPE A WEBSITE", HangoutTvRules.AddressBarText(""));
            Assert.AreEqual("TYPE A WEBSITE", HangoutTvRules.AddressBarText(null));
            string longest = HangoutTvRules.AddressBarText("https://example.com/" + new string('x', 300));
            Assert.LessOrEqual(longest.Length, HangoutTvRules.AddressBarChars + 10, "a long address is cut short");
            StringAssert.StartsWith("HTTPS · example.com/", longest, "and the host is never what gets cut");
        }

        [TestCase("espn.com/nba", "https://espn.com/nba")]
        [TestCase("www.espn.com", "https://www.espn.com")]
        [TestCase("https://www.nba.com/scores", "https://www.nba.com/scores")]
        [TestCase("http://example.com", "https://example.com")]
        public void AnAddressTypedInGoesStraightThereNotToASearch(string typed, string expected)
        {
            Assert.IsTrue(HangoutTvRules.CleanUrl(typed, out var url), typed);
            Assert.AreEqual(expected, url);
            StringAssert.DoesNotContain("search_query", url);
        }

        [Test]
        public void ThePageZoomHasStepsThatClampAndShowAsPercentages()
        {
            Assert.AreEqual(1f, HangoutTvRules.ZoomFor(HangoutTvRules.DefaultZoom), "100% by default");
            Assert.AreEqual(0, HangoutTvRules.ClampZoom(-3));
            Assert.AreEqual(HangoutTvRules.ZoomSteps.Length - 1, HangoutTvRules.ClampZoom(99), "a junk saved value can't index past the end");
            Assert.AreEqual("100%", HangoutTvRules.ZoomName(1));
            Assert.AreEqual("125%", HangoutTvRules.ZoomName(2));
            for (int i = 1; i < HangoutTvRules.ZoomSteps.Length; i++) Assert.Greater(HangoutTvRules.ZoomSteps[i], HangoutTvRules.ZoomSteps[i - 1]);
        }

        [Test]
        public void TheSyncScriptAppliesAndUndoesThePageZoom()
        {
            string zoomed = HangoutTvRules.SyncScript(false, 0f, false, 1f, false, false, 1.5f);
            StringAssert.Contains("style.zoom='1.5'", zoomed);
            StringAssert.Contains("data-hz", zoomed);
            string normal = HangoutTvRules.SyncScript(false, 0f, false, 1f, false, false, 1f);
            StringAssert.DoesNotContain("style.zoom='1'", normal, "at 100% the script only undoes an earlier zoom");
            StringAssert.Contains("removeAttribute('data-hz')", normal);
            StringAssert.Contains("style.zoom='1.25'", HangoutTvRules.SyncScript(false, 0f, false, 1f, false, false, 1.25f), "numbers are written with a dot whatever the phone's language");
        }

        [Test]
        public void TheGunHintTellsPadPlayersHowToAim()
        {
            StringAssert.Contains("LT aim", HangoutGunRules.Hint(HangoutGun.Pistol, true, false));
            StringAssert.Contains("RIGHT CLICK aim", HangoutGunRules.Hint(HangoutGun.Pistol, false, false));
        }
    }
}
#endif
