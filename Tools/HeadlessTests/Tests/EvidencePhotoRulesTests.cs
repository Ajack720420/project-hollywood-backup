using NUnit.Framework;
using ProjectHollywood.Gameplay;

namespace ProjectHollywood.Headless.Tests
{
    /// <summary>
    /// Photo evidence (2026-11-02): guests photograph the evidence and send the photos at an uplink. Unsent photos make
    /// them nervous, and nerves slow them down; sending more at once takes longer.
    /// </summary>
    public sealed class EvidencePhotoRulesTests
    {
        private const float GuestRun = 6f, DiddySprint = 5.25f;

        [Test]
        public void EachPhotoMakesYouSlowerAndTheThirdIsAGamble()
        {
            Assert.AreEqual(1f, ReceiptRules.NervesSpeedFactor(0));
            float one = GuestRun * ReceiptRules.NervesSpeedFactor(1), two = GuestRun * ReceiptRules.NervesSpeedFactor(2), three = GuestRun * ReceiptRules.NervesSpeedFactor(3);
            Assert.Greater(one, DiddySprint, "one photo still outruns his sprint");
            Assert.Less(two, DiddySprint, "two don't");
            Assert.Less(three, two - .3f, "a full phone is much slower again");
            Assert.AreEqual(three, GuestRun * ReceiptRules.NervesSpeedFactor(7), 1e-4, "never past a full phone");
            Assert.AreEqual(3, ReceiptRules.MaxPhotos);
        }

        [Test]
        public void NervesShowAndBeatHarderWithEveryPhoto()
        {
            Assert.AreEqual(0f, ReceiptRules.Nerves(0));
            Assert.AreEqual(1f, ReceiptRules.Nerves(ReceiptRules.MaxPhotos));
            Assert.AreEqual(0f, ReceiptRules.NervesHeartbeat(0), "calm with an empty phone");
            Assert.Less(ReceiptRules.NervesHeartbeat(1), ReceiptRules.NervesHeartbeat(2));
            Assert.Less(ReceiptRules.NervesHeartbeat(2), ReceiptRules.NervesHeartbeat(3));
            Assert.Less(ReceiptRules.NervesHeartbeat(3), .5f, "nerves alone never sound like Diddy on top of you");
        }

        [Test]
        public void SendingMorePhotosTakesLonger()
        {
            Assert.AreEqual(3f, ReceiptRules.UploadSecondsFor(1), 1e-4);
            Assert.AreEqual(4.5f, ReceiptRules.UploadSecondsFor(2), 1e-4);
            Assert.AreEqual(6f, ReceiptRules.UploadSecondsFor(3), 1e-4);
            // Three photos in one trip still beat three separate sends.
            Assert.Less(ReceiptRules.UploadSecondsFor(3), 3f * ReceiptRules.UploadSecondsFor(1));
            Assert.Greater(ReceiptRules.PhotoSeconds, 1f, "a photo is a moment, not a tap");
        }

        [Test]
        public void BotsStackASecondPhotoOnlyWhenItIsOnTheWay()
        {
            Assert.IsTrue(ReceiptRules.AnotherPhotoFirst(1, 12f, 60f));
            Assert.IsFalse(ReceiptRules.AnotherPhotoFirst(0, 12f, 60f), "the first photo is the objective itself");
            Assert.IsFalse(ReceiptRules.AnotherPhotoFirst(2, 5f, 80f), "bots never risk a full phone");
            Assert.IsFalse(ReceiptRules.AnotherPhotoFirst(1, 40f, 120f), "too far off");
            Assert.IsFalse(ReceiptRules.AnotherPhotoFirst(1, 20f, 30f), "the uplink is nearly as close");
        }

        [Test]
        public void TheFeedSaysPhotosNotReceipts()
        {
            string one = ReceiptRules.SentLine("NIA", 1, "HALLWAY CAM TAPE", 2, 5);
            Assert.AreEqual("NIA UPLOADED A PHOTO OF THE HALLWAY CAM TAPE! 2/5.", one);
            StringAssert.Contains("UPLOADED 2 PHOTOS! 4/5. ONE MORE OPENS A GATE!", ReceiptRules.SentLine("NIA", 2, "X", 4, 5));
            foreach (string name in ReceiptRules.ItemNames) StringAssert.DoesNotContain("RECEIPT", name);
        }
    }
}
