using System.Collections.Generic;
using NUnit.Framework;
using ProjectHollywood.UI;

namespace ProjectHollywood.HeadlessTests
{
    /// <summary>Controller navigation by layout, on the real menus' own button boxes (anchors within the page).</summary>
    public class UiNavigationRulesTests
    {
        private static NavRect Box(float x0, float y0, float x1, float y1) => new NavRect(x0, y0, x1, y1);

        // The pause menu in a solo match with a pad and a map: the grid the flat order got wrong.
        private static readonly string[] PauseNames =
        {
            "Resume", "Unstick", "Visual", "Controls", "Gameplay", "Map", "Controller", "Stats",
            "Hud", "Photo", "HowToPlay", "Restart", "ReportBug", "Leave"
        };
        private static readonly NavRect[] Pause =
        {
            Box(.15f, .68f, .62f, .77f), Box(.64f, .68f, .85f, .77f),
            Box(.15f, .55f, .37f, .64f), Box(.39f, .55f, .61f, .64f), Box(.63f, .55f, .85f, .64f),
            Box(.15f, .42f, .37f, .51f), Box(.39f, .42f, .61f, .51f), Box(.63f, .42f, .85f, .51f),
            Box(.15f, .29f, .37f, .38f), Box(.39f, .29f, .61f, .38f), Box(.63f, .29f, .85f, .38f),
            Box(.15f, .16f, .37f, .25f), Box(.39f, .16f, .61f, .25f), Box(.63f, .16f, .85f, .25f),
        };

        private static string Go(string from, NavDirection direction)
        {
            int index = UiNavigationRules.Neighbor(Pause, System.Array.IndexOf(PauseNames, from), direction);
            return index == UiNavigationRules.None ? null : PauseNames[index];
        }

        [Test]
        public void DownGoesDownAColumnNotSideways()
        {
            Assert.AreEqual("Map", Go("Visual", NavDirection.Down));
            Assert.AreEqual("Controller", Go("Controls", NavDirection.Down));
            Assert.AreEqual("Stats", Go("Gameplay", NavDirection.Down));
            Assert.AreEqual("Hud", Go("Map", NavDirection.Down));
            Assert.AreEqual("Leave", Go("HowToPlay", NavDirection.Down));
            Assert.AreEqual("Visual", Go("Map", NavDirection.Up));
            Assert.AreEqual("Unstick", Go("Gameplay", NavDirection.Up));
            Assert.AreEqual("Resume", Go("Visual", NavDirection.Up));
        }

        [Test]
        public void LeftAndRightStayInTheRow()
        {
            Assert.AreEqual("Controls", Go("Visual", NavDirection.Right));
            Assert.AreEqual("Gameplay", Go("Controls", NavDirection.Right));
            Assert.AreEqual("Controls", Go("Gameplay", NavDirection.Left));
            Assert.AreEqual("Unstick", Go("Resume", NavDirection.Right));
            Assert.AreEqual("Resume", Go("Unstick", NavDirection.Left));
            // Off the end of a row: round to its other end, never into another row.
            Assert.AreEqual("Visual", Go("Gameplay", NavDirection.Right));
            Assert.AreEqual("Leave", Go("Restart", NavDirection.Left));
        }

        [Test]
        public void OffTheEndWrapsToTheFarEndOfTheSameColumn()
        {
            Assert.AreEqual("Resume", Go("Restart", NavDirection.Down));
            Assert.AreEqual("Unstick", Go("Leave", NavDirection.Down));
            Assert.AreEqual("Leave", Go("Unstick", NavDirection.Up));
            // RESUME no longer wraps onto LEAVE MATCH: the bottom row's button under its middle.
            Assert.AreNotEqual("Leave", Go("Resume", NavDirection.Up));
            Assert.AreEqual("ReportBug", Go("Resume", NavDirection.Up));
        }

        [Test]
        public void EveryButtonCanBeReachedFromResume()
        {
            var seen = new HashSet<int> { 0 };
            var queue = new Queue<int>(); queue.Enqueue(0);
            while (queue.Count > 0)
            {
                int at = queue.Dequeue();
                foreach (NavDirection direction in System.Enum.GetValues(typeof(NavDirection)))
                {
                    int next = UiNavigationRules.Neighbor(Pause, at, direction);
                    if (next != UiNavigationRules.None && seen.Add(next)) queue.Enqueue(next);
                }
            }
            Assert.AreEqual(Pause.Length, seen.Count);
        }

        [Test]
        public void TheQuickPlayPageReadsAsItLooks()
        {
            // Close, name, CHANGE ROLE, port, CHANGE MAP, opponent, FIND A MATCH, HOST LAN, HOST INTERNET.
            var page = new[]
            {
                Box(.88f, .87f, .98f, .97f), Box(.07f, .66f, .86f, .735f), Box(.65f, .575f, .92f, .63f),
                Box(.71f, .37f, .92f, .445f), Box(.68f, .47f, .92f, .53f), Box(.07f, .36f, .69f, .44f),
                Box(.07f, .27f, .92f, .35f), Box(.07f, .17f, .92f, .25f), Box(.07f, .07f, .92f, .15f),
            };
            Assert.AreEqual(5, UiNavigationRules.Neighbor(page, 6, NavDirection.Up), "FIND A MATCH up to the opponent button");
            Assert.AreEqual(3, UiNavigationRules.Neighbor(page, 5, NavDirection.Right), "opponent right to the port box beside it");
            Assert.AreEqual(4, UiNavigationRules.Neighbor(page, 5, NavDirection.Up), "opponent up to CHANGE MAP, the only button in the row above");
            Assert.AreEqual(2, UiNavigationRules.Neighbor(page, 4, NavDirection.Up));
            Assert.AreEqual(1, UiNavigationRules.Neighbor(page, 2, NavDirection.Up));
            Assert.AreEqual(7, UiNavigationRules.Neighbor(page, 6, NavDirection.Down));
            Assert.AreEqual(UiNavigationRules.None, UiNavigationRules.Neighbor(page, 6, NavDirection.Right), "a full-width button has nothing beside it");
        }

        [Test]
        public void AVerticalListStillGoesRound()
        {
            var list = new[] { Box(.1f, .5f, .9f, .55f), Box(.1f, .44f, .9f, .49f), Box(.1f, .38f, .9f, .43f) };
            Assert.AreEqual(1, UiNavigationRules.Neighbor(list, 0, NavDirection.Down));
            Assert.AreEqual(2, UiNavigationRules.Neighbor(list, 1, NavDirection.Down));
            Assert.AreEqual(0, UiNavigationRules.Neighbor(list, 2, NavDirection.Down));
            Assert.AreEqual(2, UiNavigationRules.Neighbor(list, 0, NavDirection.Up));
            Assert.AreEqual(UiNavigationRules.None, UiNavigationRules.Neighbor(list, 1, NavDirection.Left));
        }

        [Test]
        public void AMenuThatHasNotBeenLaidOutHasNoLayout()
        {
            Assert.IsFalse(UiNavigationRules.HasLayout(new[] { Box(0, 0, 0, 0), Box(0, 0, 0, 0) }));
            Assert.IsFalse(UiNavigationRules.HasLayout(new NavRect[0]));
            Assert.IsFalse(UiNavigationRules.HasLayout(new[] { Box(float.NaN, 0, 1, 1) }));
            Assert.IsTrue(UiNavigationRules.HasLayout(Pause));
            Assert.AreEqual(UiNavigationRules.None, UiNavigationRules.Neighbor(Pause, 99, NavDirection.Up));
        }
    }
}
