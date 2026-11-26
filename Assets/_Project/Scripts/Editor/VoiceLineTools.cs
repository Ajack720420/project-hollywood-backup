#if UNITY_EDITOR
using System.IO;
using System.Linq;
using System.Text;
using ProjectHollywood.Audio;
using ProjectHollywood.Gameplay;
using UnityEditor;
using UnityEngine;

namespace ProjectHollywood.Editor
{
    // Character voice lines (Audio/VoiceLineRules): what has takes so far, and folders for characters with their own voice.
    // The recording script and the drop-in steps are in Assets/_Project/Audio/VoiceLines/README.md.
    public static class VoiceLineTools
    {
        private const string Menu = "Tools/Project Hollywood/Voice Lines/";
        private const string AssetRoot = "Assets/_Project/Resources/" + VoiceLineRules.Root;

        [MenuItem(Menu + "Coverage Report")]
        public static void CoverageReport()
        {
            VoiceBank.Reload();
            string text = Coverage(out int lines, out int covered);
            Debug.Log(text);
            EditorUtility.DisplayDialog("Voice lines", $"{covered} of {lines} lines have takes.\n\nThe full list is in the Console.", "OK");
        }

        /// <summary>Every line each voice says and how many takes it has (a character's own folders listed under them).</summary>
        public static string Coverage(out int lines, out int covered)
        {
            var text = new StringBuilder("[VoiceLines] takes per line (Resources/Audio/Voice)\n");
            int total = 0, withTakes = 0;
            void Section(string title, VoiceSpeaker speaker, string character)
            {
                text.Append('\n').Append(title).Append('\n');
                foreach (var line in VoiceLineRules.All)
                {
                    if (!VoiceLineRules.Says(speaker, line)) continue;
                    string folder = VoiceLineRules.Folder(speaker, character, line);
                    int own = Resources.LoadAll<AudioClip>(folder).Length;
                    var spec = VoiceLineRules.Spec(speaker, line);
                    string fallback = own == 0 && spec.Fallback != VoiceLine.None ? $"  (uses {spec.Fallback} until it has its own)" : "";
                    text.Append($"  {(own > 0 ? "  " : "--")} {line,-11} {own,3}  {spec.Chance * 100,3:0}%  {spec.When}{fallback}\n");
                    total++; if (own > 0) withTakes++;
                }
            }
            Section("DIDDY", VoiceSpeaker.Diddy, null);
            Section("GUESTS (shared voice: Guests/Default)", VoiceSpeaker.Guest, VoiceLineRules.DefaultGuest);
            string guests = Path.Combine(AssetRoot, VoiceLineRules.GuestsFolder);
            if (Directory.Exists(guests))
                foreach (string character in Directory.GetDirectories(guests).Select(Path.GetFileName).Where(k => k != VoiceLineRules.DefaultGuest))
                    Section($"GUEST {character} (own voice; any line left empty uses Default)", VoiceSpeaker.Guest, character);
            lines = total; covered = withTakes;
            return text.ToString();
        }

        /// <summary>Gives every survivor character a set of empty line folders, for a voice of their own.</summary>
        [MenuItem(Menu + "Add Folders For Every Guest Character")]
        public static void AddCharacterFolders()
        {
            foreach (string key in SurvivorCharacters.Keys) MakeLineFolders(VoiceSpeaker.Guest, key);
            AssetDatabase.Refresh();
            Debug.Log($"[VoiceLines] line folders under {AssetRoot}/{VoiceLineRules.GuestsFolder}/<character> for {SurvivorCharacters.Keys.Length} characters");
        }

        /// <summary>The empty folders for one voice (Diddy, the shared guest voice, or one character).</summary>
        public static void MakeLineFolders(VoiceSpeaker speaker, string character)
        {
            foreach (var line in VoiceLineRules.All)
            {
                if (!VoiceLineRules.Says(speaker, line)) continue;
                string folder = "Assets/_Project/Resources/" + VoiceLineRules.Folder(speaker, character, line);
                Directory.CreateDirectory(folder);
                // Unity skips dot files; git keeps the empty folder for them.
                string keep = Path.Combine(folder, ".gitkeep");
                if (!File.Exists(keep)) File.WriteAllText(keep, "");
            }
        }

        [MenuItem(Menu + "Reimport Voice Files")]
        public static void Reimport()
        {
            if (!AssetDatabase.IsValidFolder(AssetRoot)) return;
            AssetDatabase.ImportAsset(AssetRoot, ImportAssetOptions.ImportRecursive | ImportAssetOptions.ForceUpdate);
            VoiceBank.Reload();
        }
    }
}
#endif
