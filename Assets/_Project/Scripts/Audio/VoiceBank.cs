using System.Collections.Generic;
using UnityEngine;

namespace ProjectHollywood.Audio
{
    /// <summary>
    /// The recorded takes of every voice line, read from Resources/Audio/Voice/&lt;speaker&gt;/&lt;line&gt;/ (any file names;
    /// see VoiceLineRules.SearchOrder for the fallbacks). Folders load the first time they are asked for and stay loaded.
    /// Takes are sorted by file name so a take number picks the same file on every peer.
    /// </summary>
    public static class VoiceBank
    {
        private static readonly AudioClip[] None = new AudioClip[0];
        private static readonly Dictionary<string, AudioClip[]> s_Folders = new Dictionary<string, AudioClip[]>();
        private static readonly Dictionary<string, AudioClip[]> s_Resolved = new Dictionary<string, AudioClip[]>();
        private static readonly Dictionary<string, AudioClip[]> s_Overrides = new Dictionary<string, AudioClip[]>();

        /// <summary>The takes for this speaker's line (the first folder in the search order that has any), or none.</summary>
        public static AudioClip[] Takes(VoiceSpeaker speaker, string character, VoiceLine line)
        {
            if (line == VoiceLine.None || !VoiceLineRules.Says(speaker, line)) return None;
            string key = $"{(byte)speaker}|{character}|{(byte)line}";
            if (s_Resolved.TryGetValue(key, out var found)) return found;
            found = None;
            foreach (string folder in VoiceLineRules.SearchOrder(speaker, character, line))
            {
                var takes = Folder(folder);
                if (takes.Length > 0) { found = takes; break; }
            }
            s_Resolved[key] = found;
            return found;
        }

        public static int Count(VoiceSpeaker speaker, string character, VoiceLine line) => Takes(speaker, character, line).Length;

        /// <summary>Loads every line this speaker says now (at spawn), so the first scream of the match doesn't hitch.</summary>
        public static void Warm(VoiceSpeaker speaker, string character)
        {
            foreach (var line in VoiceLineRules.All) if (VoiceLineRules.Says(speaker, line)) Takes(speaker, character, line);
        }

        private static AudioClip[] Folder(string folder)
        {
            if (s_Overrides.TryGetValue(folder, out var forced)) return forced;
            if (s_Folders.TryGetValue(folder, out var clips)) return clips;
            var loaded = Resources.LoadAll<AudioClip>(folder);
            System.Array.Sort(loaded, (a, b) => string.CompareOrdinal(a.name, b.name));
            s_Folders[folder] = loaded;
            return loaded;
        }

        /// <summary>Tests and review tools: use these clips for a folder (null puts the real files back).</summary>
        public static void Override(string folder, AudioClip[] clips)
        {
            if (clips == null) s_Overrides.Remove(folder); else s_Overrides[folder] = clips;
            s_Resolved.Clear();
        }

        public static void ClearOverrides() { s_Overrides.Clear(); s_Resolved.Clear(); }

        /// <summary>Forget what was loaded (the editor's tools after adding files).</summary>
        public static void Reload() { s_Folders.Clear(); s_Resolved.Clear(); }

#if UNITY_EDITOR
        // Enter Play Mode without a domain reload keeps statics: start each play session from the files on disk.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetForPlayMode() { s_Folders.Clear(); s_Resolved.Clear(); s_Overrides.Clear(); }
#endif
    }
}
