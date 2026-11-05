using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;

namespace ProjectHollywood.Platform
{
    public enum IntegrityStatus
    {
        /// <summary>Nothing to compare against (development build, desktop, nothing configured, or facts unreadable).</summary>
        Unverified,
        /// <summary>Every configured check passed: official ids and certificates.</summary>
        Official,
        /// <summary>Evidence that this copy was changed after it was built (re-signed, renamed, made debuggable).</summary>
        Modified,
    }

    /// <summary>
    /// What a copy found Modified loses. That's all it can ever lose: the game never quits, never locks solo or LAN play,
    /// never deletes anything and never sends anything anywhere. This is tamper evidence, not DRM: an unmodified copy is
    /// never restricted, wherever it was installed from.
    /// </summary>
    public enum IntegrityResponse
    {
        /// <summary>Log it and put it in bug reports only. The default, until the owner has validated the checks on store builds.</summary>
        ReportOnly,
        /// <summary>Also refuse internet play (Unity Relay and the lobby services the owner pays for). Solo and LAN still work.</summary>
        RestrictInternetPlay,
    }

    /// <summary>The owner's integrity configuration (AppIntegritySettings.Current). Empty lists switch those checks off.</summary>
    public sealed class IntegritySettings
    {
        /// <summary>
        /// SHA-256 fingerprints of the certificates an official Android install is signed with. With Play App Signing that's
        /// the "App signing key certificate" in Play Console (Google re-signs every install with it), plus the upload key only
        /// if you also hand out APKs you sign yourself. Colons, spaces and case are ignored.
        /// </summary>
        public string[] AndroidSigningSha256 = new string[0];
        /// <summary>The official store ids: Android package names and iOS bundle ids, paid and free editions.</summary>
        public string[] OfficialIds = new string[0];
        /// <summary>
        /// Also ask Unity's Application.genuine ("false if the application is altered in any way after it was built"). Off by
        /// default: its cost and its behavior with Play App Signing weren't measurable here, so turn it on only after a
        /// store build reports Official with it on.
        /// </summary>
        public bool UseUnityGenuineCheck;
        public IntegrityResponse Response = IntegrityResponse.ReportOnly;
    }

    /// <summary>What a running copy says about itself (AppIntegrity collects it once per run).</summary>
    public sealed class IntegrityEvidence
    {
        public DeviceOs Os;
        /// <summary>A store / release build (compile time: not a development build, not the editor).</summary>
        public bool ReleaseBuild;
        public string PackageId;
        /// <summary>SHA-256 of each certificate the installed Android app is signed with; null when they couldn't be read.</summary>
        public string[] SigningSha256;
        /// <summary>The installed Android app is marked debuggable (an official release never is).</summary>
        public bool Debuggable;
        /// <summary>Unity's Application.genuine when it was asked and available; null otherwise.</summary>
        public bool? UnityGenuine;
    }

    public readonly struct IntegrityVerdict
    {
        public IntegrityVerdict(IntegrityStatus status, IReadOnlyList<string> reasons)
        {
            Status = status;
            Reasons = reasons ?? Array.Empty<string>();
        }

        public IntegrityStatus Status { get; }
        public IReadOnlyList<string> Reasons { get; }
        /// <summary>One line for the log and bug reports.</summary>
        public string Summary => Status + (Reasons.Count > 0 ? " (" + string.Join("; ", Reasons) + ")" : "");
    }

    /// <summary>
    /// Is this copy the one the owner shipped? Pure rules, so the headless tests cover every case. A determined attacker can
    /// still patch any client-side check out; these make the easy routes (re-signing a patched APK, renaming a clone,
    /// flipping it to debuggable) visible, and can keep such copies off the owner's internet services.
    /// </summary>
    public static class AppIntegrityRules
    {
        public const string InternetPlayRefused =
            "This copy of the game was modified, so internet play is off. Solo and LAN still work. " +
            "Install the official version from Google Play or the App Store to play online.";

        /// <summary>Uppercase hex without separators, or null if it isn't a SHA-256 fingerprint.</summary>
        public static string NormalizeFingerprint(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return null;
            var hex = new StringBuilder(64);
            foreach (char c in value)
            {
                if (c == ':' || c == ' ' || c == '-' || c == '\t') continue;
                if (!Uri.IsHexDigit(c)) return null;
                hex.Append(char.ToUpperInvariant(c));
            }
            return hex.Length == 64 ? hex.ToString() : null;
        }

        public static string Sha256Hex(byte[] data)
        {
            using var sha = SHA256.Create();
            byte[] hash = sha.ComputeHash(data ?? Array.Empty<byte>());
            var hex = new StringBuilder(64);
            foreach (byte b in hash) hex.Append(b.ToString("X2"));
            return hex.ToString();
        }

        /// <summary>
        /// The Android probe's answer (AppIntegrityProbe.signingCertificates: each certificate's DER bytes in Base64,
        /// comma-separated) as SHA-256 fingerprints. Null when there's nothing usable, which never counts as a mismatch.
        /// </summary>
        public static string[] FingerprintsFromCertificates(string base64List)
        {
            if (string.IsNullOrWhiteSpace(base64List)) return null;
            var result = new List<string>();
            foreach (string part in base64List.Split(','))
            {
                string trimmed = part.Trim();
                if (trimmed.Length == 0) continue;
                try { result.Add(Sha256Hex(Convert.FromBase64String(trimmed))); }
                catch (FormatException) { }
            }
            return result.Count > 0 ? result.ToArray() : null;
        }

        public static IntegrityVerdict Evaluate(IntegrityEvidence evidence, IntegritySettings settings)
        {
            settings ??= new IntegritySettings();
            if (evidence == null) return new IntegrityVerdict(IntegrityStatus.Unverified, new[] { "not checked" });
            if (evidence.Os == DeviceOs.Desktop) return new IntegrityVerdict(IntegrityStatus.Unverified, new[] { "desktop builds aren't checked" });
            // Development builds are debuggable, signed with the debug key and use their own ids: never "modified".
            if (!evidence.ReleaseBuild) return new IntegrityVerdict(IntegrityStatus.Unverified, new[] { "development build" });

            var reasons = new List<string>();
            bool modified = false, passed = false, unknown = false;

            if (evidence.Debuggable) { modified = true; reasons.Add("a release build marked debuggable"); }
            if (settings.UseUnityGenuineCheck && evidence.UnityGenuine == false)
            { modified = true; reasons.Add("Unity reports the app was altered after it was built"); }

            var ids = OfficialIds(settings);
            if (ids.Count > 0)
            {
                string id = evidence.PackageId?.Trim() ?? "";
                if (ids.Contains(id)) passed = true;
                else { modified = true; reasons.Add($"app id '{Shorten(id)}' isn't an official one"); }
            }

            if (evidence.Os == DeviceOs.Android)
            {
                var pins = Pins(settings);
                if (pins.Count > 0)
                {
                    if (evidence.SigningSha256 == null || evidence.SigningSha256.Length == 0)
                    { unknown = true; reasons.Add("signing certificates couldn't be read"); }
                    else
                    {
                        bool match = false;
                        foreach (string signer in evidence.SigningSha256)
                            if (pins.Contains(NormalizeFingerprint(signer) ?? "")) { match = true; break; }
                        if (match) passed = true;
                        else { modified = true; reasons.Add("signed with a certificate that isn't the official one"); }
                    }
                }
            }

            if (modified) return new IntegrityVerdict(IntegrityStatus.Modified, reasons);
            if (passed && !unknown) return new IntegrityVerdict(IntegrityStatus.Official, reasons);
            if (!passed && !unknown) reasons.Add("no official ids or certificates configured");
            return new IntegrityVerdict(IntegrityStatus.Unverified, reasons);
        }

        /// <summary>Only a Modified copy, and only when the owner chose RestrictInternetPlay. Unverified never loses anything.</summary>
        public static bool AllowsInternetPlay(IntegrityVerdict verdict, IntegritySettings settings)
            => !(verdict.Status == IntegrityStatus.Modified && settings != null && settings.Response == IntegrityResponse.RestrictInternetPlay);

        /// <summary>Configuration mistakes (a typo'd fingerprint would silently disable that check): empty when fine.</summary>
        public static List<string> SettingsProblems(IntegritySettings settings)
        {
            var problems = new List<string>();
            if (settings == null) { problems.Add("no settings"); return problems; }
            foreach (string pin in settings.AndroidSigningSha256 ?? new string[0])
                if (NormalizeFingerprint(pin) == null) problems.Add($"'{Shorten(pin)}' isn't a SHA-256 certificate fingerprint (64 hex digits)");
            foreach (string id in settings.OfficialIds ?? new string[0])
                if (!IsAppId(id)) problems.Add($"'{Shorten(id)}' isn't an app id (reverse-DNS, like com.example.game)");
            if (settings.Response == IntegrityResponse.RestrictInternetPlay && Pins(settings).Count == 0 && OfficialIds(settings).Count == 0
                && !settings.UseUnityGenuineCheck)
                problems.Add("RestrictInternetPlay with nothing configured restricts only debuggable release copies; add the official ids and certificates");
            return problems;
        }

        private static HashSet<string> Pins(IntegritySettings settings)
        {
            var pins = new HashSet<string>(StringComparer.Ordinal);
            foreach (string pin in settings.AndroidSigningSha256 ?? new string[0])
            {
                string normalized = NormalizeFingerprint(pin);
                if (normalized != null) pins.Add(normalized);
            }
            return pins;
        }

        private static HashSet<string> OfficialIds(IntegritySettings settings)
        {
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (string id in settings.OfficialIds ?? new string[0])
                if (IsAppId(id)) ids.Add(id.Trim());
            return ids;
        }

        private static bool IsAppId(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return false;
            string[] parts = id.Trim().Split('.');
            if (parts.Length < 2) return false;
            foreach (string part in parts)
            {
                if (part.Length == 0) return false;
                foreach (char c in part)
                    if (!((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_' || c == '-')) return false;
            }
            return true;
        }

        // Text from the device (an id) goes only into the local log and bug report; keep it short and printable.
        private static string Shorten(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            var clean = new StringBuilder();
            foreach (char c in text) { if (clean.Length >= 80) break; clean.Append(char.IsControl(c) ? ' ' : c); }
            return clean.ToString();
        }
    }
}
