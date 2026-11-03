#if UNITY_EDITOR
using System.Collections;
using NUnit.Framework;
using ProjectHollywood.Platform;
using ProjectHollywood.Player;
using ProjectHollywood.UI;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace ProjectHollywood.Editor.Tests
{
    public sealed partial class ControllerMenuPlayTests
    {
        // A friend copies an invite out of a chat and opens the game: the main menu offers it with one JOIN button.
        // Ordinary clipboard text offers nothing, and a code is never offered twice (joined, dismissed or the player's own).
        // Writes ../Porting/ControllerMenus/Captures/invite_banner_phone.png.
        [UnityTest, Timeout(300000)]
        public IEnumerator ACopiedInviteOffersOneTapJoinOnTheMainMenu()
        {
            string clipboard = GUIUtility.systemCopyBuffer;
            string lastCode = PlayerPrefs.HasKey("LastJoinCode") ? PlayerPrefs.GetString("LastJoinCode") : null;
            PlatformInvite? joined = null;
            InviteClipboardBanner.EnabledOverride = true;
            InviteClipboardBanner.JoinOverride = invite => joined = invite;
            TouchControls.EditorForce = true;   // the phone layout of the banner
            try
            {
                GUIUtility.systemCopyBuffer = "see you at 9:45";
                InviteClipboardBanner.CheckNow(); yield return null;
                Assert.IsNull(GameObject.Find("InviteBanner"), "ordinary text is not an invite");

                GUIUtility.systemCopyBuffer = PlatformServices.InviteMessage("qx7p2m", true);
                InviteClipboardBanner.CheckNow(); yield return null;
                Assert.IsNotNull(GameObject.Find("InviteBanner"), "a copied invite is offered");
                StringAssert.Contains("QX7P2M", GameObject.Find("InviteBannerCode").GetComponent<Text>().text);
                CaptureMenu("invite_banner_phone", "MainMenuCanvas");
                GameObject.Find("InviteBannerJoin").GetComponent<Button>().onClick.Invoke();
                yield return null;
                Assert.IsTrue(joined.HasValue, "JOIN joins");
                Assert.AreEqual("QX7P2M", joined.Value.JoinCode);
                Assert.IsTrue(joined.Value.InternetSession);
                Assert.AreEqual("QX7P2M", PlayerPrefs.GetString("LastJoinCode"), "JOIN GAME shows it too, for another go");
                Assert.IsNull(GameObject.Find("InviteBanner"), "gone once pressed");
                InviteClipboardBanner.CheckNow(); yield return null;
                Assert.IsNull(GameObject.Find("InviteBanner"), "not offered twice");

                joined = null;
                GUIUtility.systemCopyBuffer = "192.168.1.20:7777";
                InviteClipboardBanner.CheckNow(); yield return null;
                StringAssert.Contains("SAME WI-FI", GameObject.Find("InviteBannerCode").GetComponent<Text>().text);
                GameObject.Find("InviteBannerLater").GetComponent<Button>().onClick.Invoke();
                yield return null;
                Assert.IsNull(GameObject.Find("InviteBanner"), "NOT NOW hides it");
                Assert.IsFalse(joined.HasValue, "and joins nothing");
                InviteClipboardBanner.CheckNow(); yield return null;
                Assert.IsNull(GameObject.Find("InviteBanner"), "a dismissed invite stays dismissed");

                InviteClipboardBanner.MarkSeen("ZZ99YY");
                GUIUtility.systemCopyBuffer = "ZZ99YY";
                InviteClipboardBanner.CheckNow(); yield return null;
                Assert.IsNull(GameObject.Find("InviteBanner"), "the player's own lobby code is never offered back");
            }
            finally
            {
                InviteClipboardBanner.EnabledOverride = null;
                InviteClipboardBanner.JoinOverride = null;
                TouchControls.EditorForce = false;
                GUIUtility.systemCopyBuffer = clipboard;
                if (lastCode != null) PlayerPrefs.SetString("LastJoinCode", lastCode); else PlayerPrefs.DeleteKey("LastJoinCode");
            }
        }
    }
}
#endif
