#if UNITY_EDITOR
using System.Collections;
using NUnit.Framework;
using ProjectHollywood.Config;
using ProjectHollywood.UI;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.TestTools;

namespace ProjectHollywood.Editor.Tests
{
    public sealed partial class ControllerMenuPlayTests
    {
        // The Visual settings' Color grade row (18 Nov 2026): it is on the page, every look puts its layer on screen and
        // Original takes it off, and the setting saves. Writes Porting/ControllerMenus/Captures/visual_settings_color_grade.png.
        [UnityTest]
        public IEnumerator ColorGradeRowSwitchesTheLook()
        {
            var settings = RuntimePlayerSettings.Data;
            int was = settings.colorGrade;
            try
            {
                yield return null;
                PlayerMenuUI.Instance.OpenSettings();
                for (int i = 0; i < 3; i++) yield return null;
                Assert.IsNotNull(GameObject.Find("ColorGradeSetting"), "the Color grade row is on the Visual settings page");
                CaptureMenu("visual_settings_color_grade");
                for (int look = 1; look < ColorGradeLooks.Names.Length; look++)
                {
                    settings.colorGrade = look; RuntimePlayerSettings.Apply();
                    yield return null;
                    Assert.AreEqual(look, ColorGrade.Current);
                    var grade = GameObject.Find("Color grade (player setting)")?.GetComponent<Volume>();
                    Assert.IsNotNull(grade, "the look's volume exists");
                    Assert.IsTrue(grade.enabled && grade.isGlobal, ColorGradeLooks.Names[look] + " is on screen");
                    Assert.IsTrue(grade.sharedProfile.TryGet(out ShadowsMidtonesHighlights _) && grade.sharedProfile.TryGet(out ColorCurves _));
                }
                settings.colorGrade = 0; RuntimePlayerSettings.Apply();
                yield return null;
                Assert.IsFalse(GameObject.Find("Color grade (player setting)").GetComponent<Volume>().enabled, "Original lays nothing over the maps");
                settings.colorGrade = 99; settings.Sanitize();
                Assert.AreEqual(ColorGradeLooks.Names.Length - 1, settings.colorGrade, "a bad saved value is clamped");
            }
            finally
            {
                settings.colorGrade = was; RuntimePlayerSettings.Apply();
                PlayerMenuUI.Instance?.Close();
            }
        }
    }
}
#endif
