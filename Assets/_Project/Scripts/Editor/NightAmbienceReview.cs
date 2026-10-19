#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using ProjectHollywood.Audio;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using ProjectHollywood.UI;
using Unity.Netcode;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ProjectHollywood.Editor
{
    [InitializeOnLoad]
    public static class NightAmbienceReview
    {
        const string Key = "NightAmbienceReview.Armed";
        public const string Evidence = "Recordings/AudioRevision";
        static NightAmbienceReview()
        {
            EditorApplication.playModeStateChanged += state => {
                if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Key, false)) return;
                SessionState.SetBool(Key, false); new GameObject("Opt-in night ambience review").AddComponent<Review>();
            };
        }
        [MenuItem("ProjectHollywood/Review Night Ambience %#F11")]
        public static void StartReview()
        {
            if (EditorApplication.isPlaying) return;
            Directory.CreateDirectory(Evidence); EditorSceneManager.OpenScene("Assets/_Project/Scenes/Bootstrap.unity");
            var view = EditorWindow.GetWindow(typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView")); view.maximized = true; view.Focus();
            SessionState.SetBool(Key, true); EditorApplication.isPlaying = true;
        }
        private sealed class Review : MonoBehaviour
        {
            readonly List<string> checks = new List<string>();
            int failures; float originalMaster; AudioManager audio;
            void Awake() { DontDestroyOnLoad(gameObject); }
            void OnDestroy() { if (audio != null) audio.masterVolume = originalMaster; }
            void Check(bool pass, string message)
            {
                checks.Add((pass ? "PASS: " : "FAIL: ") + message); if (!pass) failures++;
                File.WriteAllLines(Evidence + "/checks.txt", checks);
            }
            IEnumerator Start()
            {
                Application.runInBackground = true; PlayerMenuUI.AllowUnfocusedReviewInput = true;
                yield return new WaitUntil(() => SessionController.Instance != null);
                yield return new WaitForSecondsRealtime(2);
                audio = AudioManager.Instance; originalMaster = audio.masterVolume; audio.masterVolume = .65f;
                SessionController.Instance.preferredRole = PlayerRole.Hunter;
                var host = SessionController.Instance.StartLocalHostAsync("127.0.0.1", 7897, "DetroitNeighborhood");
                while (!host.IsCompleted) yield return null;
                Check(host.Result.success, "Real Detroit local host started"); if (!host.Result.success) yield break;
                yield return new WaitUntil(() => NetworkPlayerCharacter.LocalPlayer != null && MatchStateNetwork.Instance != null && MatchStateNetwork.Instance.IsSpawned);
                var player = NetworkPlayerCharacter.LocalPlayer; var match = MatchStateNetwork.Instance;
                var bot = match.SpawnBotSurvivorServer(); bot.GetComponent<SurvivorTactics>().enabled = false; bot.GetComponent<HunterBotController>().enabled = false;
                player.SetLobbyReadyRpc(true); match.RequestAdvanceRoundOrEndServerRpc(); yield return null; match.RequestAdvanceRoundOrEndServerRpc();
                yield return new WaitUntil(() => match.Phase.Value == MatchPhase.Playing);
                player.GetComponent<HunterBotController>().enabled = false;
                bot.TeleportServer(new Vector3(-65, .1f, -60), 0);
                player.TeleportServer(new Vector3(51, .1f, 30), 0);
                yield return new WaitForSecondsRealtime(9);
                var director = audio.GetComponent<NightAmbienceDirector>();
                Check(director != null && director.Running, "Night soundscape active in actual match");
                Check(director.VoiceCount == 5, "Five fixed ambience voices");
                Check(director.Shelter < .05f, "Woodland trees do not count as a house ceiling");
                foreach (string name in new[] { "NeighborhoodWind", "WoodlandInsects" })
                {
                    var clip = Resources.Load<AudioClip>("Audio/Ambience/" + name);
                    Check(clip != null && clip.loadState == AudioDataLoadState.Loaded, name + " imported and loaded");
                    var data = new float[clip.samples * clip.channels]; clip.GetData(data, 0);
                    float peak = 0; double energy = 0; bool finite = true;
                    foreach (float value in data) { finite &= !float.IsNaN(value) && !float.IsInfinity(value); peak = Mathf.Max(peak, Mathf.Abs(value)); energy += value * value; }
                    Check(finite && peak < .95f && Math.Sqrt(energy / data.Length) > .005, name + " contains finite, audible, unclipped imported samples");
                    float seam = 0; for (int channel = 0; channel < clip.channels; channel++) seam = Mathf.Max(seam, Mathf.Abs(data[channel] - data[data.Length - clip.channels + channel]));
                    Check(seam < .06f, name + " loop seam has no discontinuity (" + seam.ToString("F5") + ")");
                }
                var capture = Camera.main.gameObject.AddComponent<Capture>();
                yield return Record(capture, "outdoor_night", 6);
                Check(capture.Rms > .0005 && capture.Peak < .95f, "Live outdoor mixer output is audible and unclipped: rms=" + capture.Rms.ToString("F5"));
                var windLevel = director.WindLevel;
                var lots = GameObject.Find("02 Modular Detroit lots").transform;
                for (int i = 0; i < lots.childCount; i++)
                {
                    var house = lots.GetChild(i).Find("HOUSE"); var floor = house.Find("Ground floor").GetComponent<Collider>();
                    var position = house.TransformPoint(new Vector3(4.5f, 0, 4.5f)); position.y = floor.bounds.max.y + .04f;
                    player.TeleportServer(position, house.eulerAngles.y);
                    yield return new WaitForSecondsRealtime(2);
                    Check(director.Shelter > .9f, "Home " + (i + 1) + " actual ceiling muffles the soundscape: " + director.Shelter.ToString("F2"));
                }
                Check(director.WindLevel < windLevel * .3f, "Indoor wind level falls by more than 10 dB");
                yield return Record(capture, "inside_house", 4);
                player.TeleportServer(new Vector3(51, .1f, 30), 0); yield return new WaitForSecondsRealtime(3);
                Check(director.Shelter < .05f && director.WindLevel > windLevel * .9f, "Outdoor bed returns smoothly after leaving the house");
                audio.Play3D(SoundCue.MeleeHit, new Vector3(-60, 1, -60), 18);
                yield return new WaitForSecondsRealtime(.3f);
                Check(director.Duck > .98f, "An inaudible distant attack does not duck ambience or disclose activity");
                capture.Begin(3); audio.Play3D(SoundCue.MeleeSwing, Camera.main.transform.position + Camera.main.transform.forward * 2f, 18);
                yield return new WaitForSecondsRealtime(.3f);
                Check(director.Duck < .4f, "Nearby combat ducks ambience immediately");
                yield return new WaitForSecondsRealtime(2.7f); capture.Save(Evidence + "/nearby_combat.wav");
                Check(director.Duck > .95f, "Ambience recovers after combat");
                player.Role.Value = PlayerRole.Survivor; bot.Role.Value = PlayerRole.Hunter;
                bot.TeleportServer(new Vector3(51, .1f, 35), 180); yield return new WaitForSecondsRealtime(3);
                Check(StealthAudioDirector.Instance.HeartbeatThreat > .5f && director.Duck < .65f, "Close hunter heartbeat reduces the environmental bed");
                yield return Record(capture, "close_threat", 4);
                player.Role.Value = PlayerRole.Hunter; bot.Role.Value = PlayerRole.Survivor; bot.TeleportServer(new Vector3(-65, .1f, -60), 0);
                audio.masterVolume = 0f; yield return new WaitForSecondsRealtime(.3f);
                Check(!director.Running && director.WindLevel == 0f, "Master mute stops ambience voices immediately");
                yield return Record(capture, "master_mute", 1);
                Check(capture.Rms < .00001, "Master-muted mixer output is silent: rms=" + capture.Rms.ToString("F7"));
                audio.masterVolume = .65f; yield return new WaitForSecondsRealtime(3);
                Check(director.Running && director.VoiceCount == 5, "Unmute resumes the existing voice pool");
                AudioListener.pause = true; yield return null;
                Check(!director.Running, "AudioListener pause stops ambience");
                AudioListener.pause = false; yield return new WaitForSecondsRealtime(3);
                Check(director.Running && director.VoiceCount == 5, "Listener resume retains five voices");
                SessionController.Instance.LeaveSessionAndReturnToMenu();
                double deadline = Time.realtimeSinceStartupAsDouble + 10;
                while (SceneManager.GetActiveScene().name != "MainMenu" && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
                yield return null;
                Check(SceneManager.GetActiveScene().name == "MainMenu" && !director.Running, "Normal leave-session flow reaches MainMenu and stops night ambience");
                audio.masterVolume = originalMaster;
                File.WriteAllText(Evidence + "/complete.txt", $"Night ambience review: {checks.Count - failures}/{checks.Count} checks passed. Real local-host Editor match; role/position fixtures staged for comparison.\n");
                Debug.Log("[NightAmbienceReview] Finished " + (checks.Count - failures) + "/" + checks.Count);
                EditorApplication.isPlaying = false;
            }
            IEnumerator Record(Capture capture, string name, float seconds)
            { capture.Begin(seconds); yield return new WaitForSecondsRealtime(seconds); capture.Save(Evidence + "/" + name + ".wav"); }
        }
        private sealed class Capture : MonoBehaviour
        {
            readonly object gate = new object(); float[] samples; int written, channels, rate;
            public double Rms { get; private set; } public float Peak { get; private set; }
            public void Begin(float seconds)
            { lock (gate) { rate = AudioSettings.outputSampleRate; samples = new float[Mathf.CeilToInt((seconds + .1f) * rate) * 2]; written = channels = 0; } }
            void OnAudioFilterRead(float[] data, int count)
            { lock (gate) { if (samples == null) return; channels = count; int length = Math.Min(data.Length, samples.Length - written); Array.Copy(data, 0, samples, written, length); written += length; } }
            public void Save(string path)
            {
                lock (gate)
                {
                    double energy = 0; Peak = 0;
                    using (var writer = new BinaryWriter(File.Create(path)))
                    {
                        writer.Write(System.Text.Encoding.ASCII.GetBytes("RIFF")); writer.Write(36 + written * 2); writer.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt "));
                        writer.Write(16); writer.Write((short)1); writer.Write((short)Math.Max(1, channels)); writer.Write(rate); writer.Write(rate * Math.Max(1, channels) * 2); writer.Write((short)(Math.Max(1, channels) * 2)); writer.Write((short)16);
                        writer.Write(System.Text.Encoding.ASCII.GetBytes("data")); writer.Write(written * 2);
                        for (int i = 0; i < written; i++) { float value = samples[i]; Peak = Mathf.Max(Peak, Mathf.Abs(value)); energy += value * value; writer.Write((short)Mathf.RoundToInt(Mathf.Clamp(value, -1, 1) * 32767)); }
                    }
                    Rms = written > 0 ? Math.Sqrt(energy / written) : 0; samples = null;
                }
            }
        }
    }
}
#endif
