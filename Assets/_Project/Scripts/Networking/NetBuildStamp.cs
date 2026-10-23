using System.Collections.Generic;

namespace ProjectHollywood.Networking
{
    /// <summary>
    /// Pure rules behind the release-build multiplayer stamp. The editor-side
    /// <c>MultiplayerBuildStamper</c> feeds every shipped runtime source file through
    /// <see cref="ComputeContentId"/> and bakes the result into <see cref="GeneratedBuildInfo"/>,
    /// so two SEPARATELY produced builds of identical content still authenticate together while a
    /// genuinely different build is rejected by the handshake. Everything here is deterministic
    /// and edit-mode testable: hashing normalizes path separators, input order, and CRLF/LF so the
    /// id never depends on which OS or clone produced the build.
    /// </summary>
    public static class NetBuildStampRules
    {
        public const string ContentIdPrefix = "content:";
        public const int ContentIdHexLength = 16;

        /// <summary>One shipped source file (or virtual entry like the Unity version) to stamp.</summary>
        public readonly struct StampInput
        {
            public StampInput(string path, string text)
            {
                Path = path ?? string.Empty;
                Text = text ?? string.Empty;
            }

            public string Path { get; }
            public string Text { get; }
        }

        /// <summary>
        /// Deterministic content id over the shipped sources. Inputs may arrive in any order with
        /// any separator style; text is CRLF-normalized so checkout settings cannot split builds.
        /// </summary>
        public static string ComputeContentId(IEnumerable<StampInput> inputs)
        {
            var normalized = new List<KeyValuePair<string, string>>();
            if (inputs != null)
            {
                foreach (var input in inputs)
                {
                    normalized.Add(new KeyValuePair<string, string>(
                        NormalizePath(input.Path),
                        NormalizeText(input.Text)));
                }
            }

            normalized.Sort((a, b) => string.CompareOrdinal(a.Key, b.Key));

            using (var sha = System.Security.Cryptography.SHA256.Create())
            {
                var builder = new System.Text.StringBuilder();
                for (int i = 0; i < normalized.Count; i++)
                {
                    builder.Append(normalized[i].Key)
                        .Append('\n')
                        .Append(normalized[i].Value.Length)
                        .Append('\n')
                        .Append(normalized[i].Value)
                        .Append('\n');
                }

                byte[] digest = sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(builder.ToString()));
                var hex = new System.Text.StringBuilder(ContentIdHexLength);
                for (int i = 0; i < digest.Length && hex.Length < ContentIdHexLength; i++)
                {
                    hex.Append(digest[i].ToString("x2"));
                }

                return ContentIdPrefix + hex;
            }
        }

        /// <summary>Full text of GeneratedBuildInfo.cs with a baked id (or the null placeholder).</summary>
        public static string ComposeGeneratedFile(string buildId)
        {
            string literal = string.IsNullOrWhiteSpace(buildId)
                ? "null"
                : "\"" + buildId.Trim().Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";

            return
                "namespace ProjectHollywood.Networking\n" +
                "{\n" +
                "    /// <summary>\n" +
                "    /// Baked multiplayer build marker. Release/dev-build automation should overwrite\n" +
                "    /// <see cref=\"MultiplayerBuildId\"/> with a real content hash or shared build id. While it is\n" +
                "    /// null, player builds fall back to Unity's build GUID and editor runs fall back to a coarse\n" +
                "    /// Application.version|unityVersion|dev marker. Same-content enforcement should still be baked\n" +
                "    /// by the release pipeline before broad distribution.\n" +
                "    /// </summary>\n" +
                "    internal static class GeneratedBuildInfo\n" +
                "    {\n" +
                "        public const string MultiplayerBuildId = " + literal + ";\n" +
                "    }\n" +
                "}\n";
        }

        /// <summary>
        /// Reads the baked id back out of GeneratedBuildInfo.cs text. False for the null
        /// placeholder, unreadable text, or an empty literal.
        /// </summary>
        public static bool TryExtractBakedId(string fileText, out string buildId)
        {
            buildId = null;
            if (string.IsNullOrEmpty(fileText))
            {
                return false;
            }

            var match = System.Text.RegularExpressions.Regex.Match(
                fileText,
                "MultiplayerBuildId\\s*=\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
            if (!match.Success)
            {
                return false;
            }

            string raw = match.Groups[1].Value.Replace("\\\"", "\"").Replace("\\\\", "\\").Trim();
            if (raw.Length == 0)
            {
                return false;
            }

            buildId = raw;
            return true;
        }

        /// <summary>
        /// Should this file's contents feed the stamp? Editor/test/example code never ships in the
        /// player, so it must not split the id between machines that prune those folders.
        /// </summary>
        public static bool IsShippedSourcePath(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return false;
            }

            string normalized = NormalizePath(path);
            if (!normalized.EndsWith(".cs", System.StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            return normalized.IndexOf("/editor/", System.StringComparison.OrdinalIgnoreCase) < 0
                && normalized.IndexOf("/tests/", System.StringComparison.OrdinalIgnoreCase) < 0
                && normalized.IndexOf("/examples/", System.StringComparison.OrdinalIgnoreCase) < 0
                && normalized.IndexOf("/hosting/", System.StringComparison.OrdinalIgnoreCase) < 0;
        }

        private static string NormalizePath(string path)
        {
            return (path ?? string.Empty).Replace('\\', '/').Trim();
        }

        private static string NormalizeText(string text)
        {
            return (text ?? string.Empty).Replace("\r\n", "\n").Replace('\r', '\n');
        }
    }

    /// <summary>
    /// The multiplayer build id this copy of the game runs with (ported from Tales of a YN's NetCode).
    /// Priority: a -mpBuildIdOverride launch argument, then the id baked by MultiplayerBuildStamper at
    /// build time, then Unity's build GUID, then a coarse version|unity|dev marker (editor runs).
    /// Two copies only see and join each other when their compatibility keys match.
    /// </summary>
    public static class NetBuildIdentity
    {
        public const int MaxCompatibilityKeyLength = 120;
        private static string _current;

        public static string Current => _current ??= ResolveBuildId(
            CommandLineBuildIdOverride(),
            GeneratedBuildInfo.MultiplayerBuildId,
            UnityEngine.Application.buildGUID,
            UnityEngine.Application.version,
            UnityEngine.Application.unityVersion);

        /// <summary>Published on every public session and checked again by the host when a guest connects.</summary>
        public static string CompatibilityKey => ComposeKey(JoinTicket.Protocol, Current);

        public static string ComposeKey(string protocol, string buildId)
        {
            string key = (protocol ?? "") + "|" + (buildId ?? "");
            return key.Length <= MaxCompatibilityKeyLength ? key : key.Substring(0, MaxCompatibilityKeyLength);
        }

        public static string ResolveBuildId(string commandLineOverride, string bakedBuildId, string unityBuildGuid, string appVersion, string unityVersion)
        {
            string cleaned = Clean(commandLineOverride);
            if (cleaned != null) return cleaned;
            cleaned = Clean(bakedBuildId);
            if (cleaned != null) return cleaned;
            cleaned = Clean(unityBuildGuid);
            if (cleaned != null) return "build-guid:" + cleaned;
            return (Clean(appVersion) ?? "0") + "|" + (Clean(unityVersion) ?? "unknown-unity") + "|dev";
        }

        /// <summary>This copy's build, short enough to read out to a friend: two players see each other's lobbies only when it matches.</summary>
        public static string DisplayLabel => ComposeDisplayLabel(UnityEngine.Application.version, Current);

        /// <summary>"v0.2.0 · 1a2b3c4d": the game version and the start of the content hash (or "dev" / the build GUID's start).</summary>
        public static string ComposeDisplayLabel(string appVersion, string buildId)
        {
            string version = "v" + (Clean(appVersion) ?? "0");
            string id = Clean(buildId) ?? "";
            if (id.StartsWith(NetBuildStampRules.ContentIdPrefix, System.StringComparison.Ordinal)) id = id.Substring(NetBuildStampRules.ContentIdPrefix.Length);
            else if (id.StartsWith("build-guid:", System.StringComparison.Ordinal)) id = id.Substring("build-guid:".Length);
            else if (id.EndsWith("|dev", System.StringComparison.Ordinal)) return version + " · dev";
            return id.Length == 0 ? version : version + " · " + (id.Length > 8 ? id.Substring(0, 8) : id);
        }

        private static string CommandLineBuildIdOverride()
        {
            string[] args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i + 1 < args.Length; i++)
                if (string.Equals(args[i], "-mpBuildIdOverride", System.StringComparison.OrdinalIgnoreCase) && Clean(args[i + 1]) != null)
                    return Clean(args[i + 1]);
            return null;
        }

        private static string Clean(string value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }
}
