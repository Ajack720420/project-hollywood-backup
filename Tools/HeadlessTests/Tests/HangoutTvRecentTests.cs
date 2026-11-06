using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using UnityEngine;

namespace ProjectHollywood.Headless.Tests
{
    // The hangout TV remote's RECENT list (HangoutTvRecent): newest first, one entry per page, private pages never kept,
    // titles made safe to show, and the saved list surviving a hand edit.
    public class HangoutTvRecentTests
    {
        private static List<HangoutTvRecentItem> Fresh() => new List<HangoutTvRecentItem>();
        private static string[] Urls(IEnumerable<HangoutTvRecentItem> items) => items.Select(i => i.url).ToArray();

        [TearDown]
        public void ForgetSaved() => PlayerPrefs.DeleteKey(HangoutTvRecent.PrefKey);

        [Test]
        public void NewestComesFirstAndARepeatMovesUp()
        {
            var list = Fresh();
            Assert.IsTrue(HangoutTvRecent.Remember(list, "https://m.youtube.com/watch?v=a", ""));
            Assert.IsTrue(HangoutTvRecent.Remember(list, "https://m.twitch.tv/somebody", ""));
            Assert.IsTrue(HangoutTvRecent.Remember(list, "https://m.youtube.com/watch?v=a/", ""), "the same page with a trailing slash");
            CollectionAssert.AreEqual(new[] { "https://m.youtube.com/watch?v=a/", "https://m.twitch.tv/somebody" }, Urls(list));
            Assert.IsFalse(HangoutTvRecent.Remember(list, "https://m.youtube.com/watch?v=a/", ""), "already on top: nothing to save");
        }

        [Test]
        public void ATitleArrivesLaterAndIsKeptWhenThePageComesBack()
        {
            var list = Fresh();
            HangoutTvRecent.Remember(list, "https://m.youtube.com/watch?v=a", "");
            Assert.IsTrue(HangoutTvRecent.Remember(list, "https://m.youtube.com/watch?v=a", "Funny Cats - YouTube"));
            Assert.IsFalse(HangoutTvRecent.Remember(list, "https://m.youtube.com/watch?v=a", "Funny Cats - YouTube"), "same title: no save");
            HangoutTvRecent.Remember(list, "https://espn.com/", "");
            HangoutTvRecent.Remember(list, "https://m.youtube.com/watch?v=a", "");
            Assert.AreEqual("Funny Cats - YouTube", list[0].title, "back on top, still named");
            Assert.AreEqual("YOUTUBE.COM · Funny Cats - YouTube", HangoutTvRecent.Label(list[0]));
        }

        [Test]
        public void OnlyTheNewestEightAreKept()
        {
            var list = Fresh();
            for (int i = 0; i < 12; i++) HangoutTvRecent.Remember(list, $"https://example.com/video{i}", "");
            Assert.AreEqual(HangoutTvRecent.Max, list.Count);
            Assert.AreEqual("https://example.com/video11", list[0].url);
            Assert.AreEqual("https://example.com/video4", list[list.Count - 1].url);
        }

        [TestCase("javascript:alert(1)")]
        [TestCase("https://192.168.1.1/")]
        [TestCase("https://accounts.google.com/signin")]
        [TestCase("https://shop.example.com/checkout")]
        [TestCase("https://example.com/watch?token=abc")]
        [TestCase("")]
        [TestCase(null)]
        public void UnsafeAndPrivatePagesAreNeverKept(string url)
        {
            var list = Fresh();
            Assert.IsFalse(HangoutTvRecent.Remember(list, url, "My account"));
            Assert.IsEmpty(list);
        }

        [Test]
        public void TitlesBecomeOnePlainLine()
        {
            Assert.AreEqual("Live now: the show", HangoutTvRecent.CleanTitle("  Live now:\n\tthe   show  "));
            Assert.AreEqual("abc", HangoutTvRecent.CleanTitle("a​b‮c"), "invisible and direction marks go");
            Assert.AreEqual("", HangoutTvRecent.CleanTitle(null));
            string tooLong = HangoutTvRecent.CleanTitle(new string('x', 200));
            Assert.AreEqual(HangoutTvRecent.MaxTitleChars, tooLong.Length);
            StringAssert.EndsWith("…", tooLong);
            // A cut never splits an emoji in half.
            string emoji = HangoutTvRecent.CleanTitle(new string('x', HangoutTvRecent.MaxTitleChars - 2) + "😀😀😀");
            StringAssert.EndsWith("…", emoji);
            for (int i = 0; i < emoji.Length; i++)
                if (char.IsHighSurrogate(emoji[i])) Assert.IsTrue(i + 1 < emoji.Length && char.IsLowSurrogate(emoji[i + 1]), "a whole pair");
        }

        [Test]
        public void ASearchWithoutATitleShowsItsWords()
        {
            Assert.IsTrue(HangoutTvRules.CleanUrl("funny cat videos", out string search));
            var list = Fresh();
            HangoutTvRecent.Remember(list, search, "");
            Assert.AreEqual("YOUTUBE.COM · SEARCH: funny cat videos", HangoutTvRecent.Label(list[0]));
            HangoutTvRecent.Remember(list, "https://espn.com/", "");
            Assert.AreEqual("ESPN.COM", HangoutTvRecent.Label(list[0]), "no title yet: just the site");
        }

        [Test]
        public void ASavedListIsCleanedOnTheWayIn()
        {
            var saved = new List<HangoutTvRecentItem>
            {
                new HangoutTvRecentItem { url = "https://example.com/new", title = "New" },
                null,
                new HangoutTvRecentItem { url = "javascript:alert(1)", title = "Bad" },
                new HangoutTvRecentItem { url = "https://example.com/new/", title = "Older copy" },
                new HangoutTvRecentItem { url = "https://example.com/old", title = "Old" },
            };
            var clean = HangoutTvRecent.Sanitize(saved);
            CollectionAssert.AreEqual(new[] { "https://example.com/new", "https://example.com/old" }, Urls(clean), "newest kept, order kept");
            Assert.AreEqual("New", clean[0].title);
            Assert.IsEmpty(HangoutTvRecent.Sanitize(null));
        }

        [Test]
        public void TheListIsSavedOnThisPhone()
        {
            HangoutTvRecent.Clear();
            HangoutTvRecent.Watched("https://m.twitch.tv/somebody", "somebody - Twitch");
            HangoutTvRecent.Watched("https://example.com/", "");
            var data = JsonUtility.FromJson<HangoutTvRecentData>(PlayerPrefs.GetString(HangoutTvRecent.PrefKey));
            CollectionAssert.AreEqual(new[] { "https://example.com/", "https://m.twitch.tv/somebody" }, Urls(data.items));
            Assert.AreEqual(2, HangoutTvRecent.List.Count);
            HangoutTvRecent.Clear();
            Assert.AreEqual(0, HangoutTvRecent.List.Count);
            StringAssert.DoesNotContain("twitch", PlayerPrefs.GetString(HangoutTvRecent.PrefKey));
        }
    }
}
