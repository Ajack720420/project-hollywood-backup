#if UNITY_EDITOR
using System;
using System.Linq;
using ProjectHollywood.Ads;
using ProjectHollywood.Platform;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

namespace ProjectHollywood.Editor
{
    /// <summary>
    /// The free, ad-supported edition of the Android and iOS builds. Every other build entry point (CrossplayDevBuilds,
    /// IosBuilds, File > Build) stays ad-free: it never gets PH_FREE_ADS, so PostMatchAds never installs and nothing
    /// initialises or requests an ad. These set the edition's defines for one build only and put everything back.
    ///   Unity -batchmode -projectPath . -buildTarget Android -executeMethod ProjectHollywood.Editor.MobileEditionBuilds.AndroidFreeAdsDevelopment -quit -logFile -
    ///   Unity -batchmode -projectPath . -buildTarget iOS -executeMethod ProjectHollywood.Editor.MobileEditionBuilds.IosFreeAdsDevelopment -quit -logFile -
    ///   Unity -batchmode -projectPath . -buildTarget iOS -executeMethod ProjectHollywood.Editor.MobileEditionBuilds.IosFreeAdsRelease -quit -logFile -
    /// Development builds use Google's test ids only. The free edition has its own id (".free" after the paid one), and
    /// the same multiplayer build id as every other build from the same files, so free and paid players meet.
    /// The Google Mobile Ads plugin is not part of the shared project: install it only in the checkout that makes free
    /// builds (Tools/MobileAds/install-admob.sh). Without it these still build, as FreeAds with no ad adapter (no ads).
    /// </summary>
    public static class MobileEditionBuilds
    {
        private const string GmaSettingsType = "GoogleMobileAds.Editor.GoogleMobileAdsSettings, GoogleMobileAds.Editor";

        [MenuItem("ProjectHollywood/Builds/Free edition (ads) - Android development APK")]
        public static void AndroidFreeAdsDevelopment() =>
            WithFreeEdition(NamedBuildTarget.Android, DeviceOs.Android, true, () =>
                CrossplayDevBuilds.BuildAndroid(CrossplayDevBuilds.DevPackageId + AdEditionRules.FreeIdSuffix, "Android_FreeAds", "ProjectHollywood-free-dev.apk"));

        [MenuItem("ProjectHollywood/Builds/Free edition (ads) - iOS development Xcode project")]
        public static void IosFreeAdsDevelopment() =>
            WithFreeEdition(NamedBuildTarget.iOS, DeviceOs.Ios, true, () => IosBuilds.Build(true, IosBuildRules.DevBundleId + AdEditionRules.FreeIdSuffix));

        [MenuItem("ProjectHollywood/Builds/Free edition (ads) - iOS release Xcode project")]
        public static void IosFreeAdsRelease() =>
            WithFreeEdition(NamedBuildTarget.iOS, DeviceOs.Ios, false, () => IosBuilds.Build(false, IosBuildRules.DevBundleId + AdEditionRules.FreeIdSuffix));

        [MenuItem("ProjectHollywood/Ads/Editor demo (fake interstitials)")]
        private static void ToggleEditorDemo()
        {
            PostMatchAds.EditorDemo = !PostMatchAds.EditorDemo;
            Debug.Log("[Ads] Editor demo " + (PostMatchAds.EditorDemo ? "on: enter Play mode, finish a solo match, then PLAY AGAIN or RETURN TO MAIN MENU." : "off."));
        }

        [MenuItem("ProjectHollywood/Ads/Editor demo (fake interstitials)", true)]
        private static bool ToggleEditorDemoCheck()
        {
            Menu.SetChecked("ProjectHollywood/Ads/Editor demo (fake interstitials)", PostMatchAds.EditorDemo);
            return true;
        }

        /// <summary>The plugin's own settings type, present only when the Google Mobile Ads plugin is installed.</summary>
        public static bool AdMobInstalled => Type.GetType(GmaSettingsType, false) != null;

        private static void WithFreeEdition(NamedBuildTarget target, DeviceOs os, bool development, Action build)
        {
            bool sdk = AdMobInstalled;
            var plan = AdEditionRules.Plan(AdEdition.FreeAds, os, development, sdk, AdsProductionSettings.Current);
            if (sdk && !plan.Enabled)
                // A release with the plugin but no real ids would carry a placeholder app id into the store build.
                throw new InvalidOperationException($"Free edition {os} {(development ? "development" : "release")} build refused: {plan.Reason}. See MOBILE_ADS.md.");
            Debug.Log($"[MobileEditionBuilds] Free edition, {os}, {(development ? "development" : "release")}: {plan.Reason}" +
                      (sdk ? "" : " (the build will show no ads)"));

            string definesWas = PlayerSettings.GetScriptingDefineSymbols(target);
            object gma = sdk ? GmaSettings() : null;
            string appIdWas = gma != null ? ReadAppId(gma, os) : null;
            try
            {
                PlayerSettings.SetScriptingDefineSymbols(target, AdEditionRules.DefinesFor(definesWas, AdEdition.FreeAds, sdk));
                if (gma != null) WriteAppId(gma, os, plan.AppId);   // the plugin writes it into AndroidManifest / Info.plist
                build();
            }
            finally
            {
                PlayerSettings.SetScriptingDefineSymbols(target, definesWas);
                if (gma != null) WriteAppId(gma, os, appIdWas);
                AssetDatabase.SaveAssets();
            }
        }

        // GoogleMobileAdsSettings.LoadInstance is internal; its fields are private serialized strings (v11.6.0).
        private static object GmaSettings()
        {
            var type = Type.GetType(GmaSettingsType, false);
            var load = type?.GetMethod("LoadInstance", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
            return load?.Invoke(null, null);
        }

        private static string Field(DeviceOs os) => os == DeviceOs.Android ? "adMobAndroidAppId" : "adMobIOSAppId";

        private static string ReadAppId(object settings, DeviceOs os)
        {
            using var so = new SerializedObject((UnityEngine.Object)settings);
            return so.FindProperty(Field(os))?.stringValue;
        }

        private static void WriteAppId(object settings, DeviceOs os, string appId)
        {
            using var so = new SerializedObject((UnityEngine.Object)settings);
            var property = so.FindProperty(Field(os));
            if (property == null) throw new InvalidOperationException("Google Mobile Ads settings have no " + Field(os) + " (plugin version changed?)");
            property.stringValue = appId ?? "";
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty((UnityEngine.Object)settings);
        }
    }
}
#endif
