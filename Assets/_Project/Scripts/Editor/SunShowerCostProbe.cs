#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using NUnit.Framework;
using ProjectHollywood.Config;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using L = ProjectHollywood.Gameplay.FreakwoodHillsLayout;

namespace ProjectHollywood.Editor.Tests
{
    // Opt-in, play mode, run WITHOUT -batchmode (only a windowed run reports GPU time): what the sun shower costs on this PC. One
    // match as Diddy, standing still at fixed spots; at each, the rain's layers go on and off in turn over several rounds, so warm-up
    // and whoever wanders past even out across the variants. Matches differ by a third from run to run, so only numbers
    // inside one run mean anything. Under PH_EMULATE_PHONE=1 it shows the phone tier's layers, on this PC's GPU.
    // Output: Recordings/FreakwoodHills_2026-11-03/rain_cost_<pc|phone>.txt.
    public sealed partial class ControllerMenuPlayTests
    {
        const int CostRounds = 3, CostFrames = 60;

        [UnityTest, Explicit, Timeout(1200000)]
        public IEnumerator SunShowerCost()
        {
            bool desktop = RuntimePlayerSettings.DesktopDisplay;
            var restore = desktop ? HighAt900() : null;
            bool timingWas = PlayerSettings.enableFrameTimingStats;
            PlayerSettings.enableFrameTimingStats = true;
            bool vSyncWas = RuntimePlayerSettings.Data.vSync; int limitWas = RuntimePlayerSettings.Data.frameLimit;
            RuntimePlayerSettings.Data.vSync = false; RuntimePlayerSettings.Data.frameLimit = 0;
            RuntimePlayerSettings.Apply();
            var sampler = new GameObject("Rain cost frames").AddComponent<FrameSampler>();
            Object.DontDestroyOnLoad(sampler.gameObject);
            try
            {
                var players = new Players();
                yield return SoloStart(L.Scene, SoloRole.Hunter, 18846, players);
                var me = players.Me;
                var shower = Object.FindFirstObjectByType<SunShowerPresenter>();
                Assert.IsNotNull(shower, "the sun shower is in the scene");
                GameObject Layer(string name) { var t = shower.transform.Find(name); return t != null ? t.gameObject : null; }
                var near = new[] { Layer("Rain"), Layer("Rain rings"), Layer("Rain flicks") };
                var far = Layer("Far rain");
                void Set(bool nearOn, bool farOn)
                {
                    foreach (var layer in near) if (layer != null) layer.SetActive(nearOn);
                    if (far != null) far.SetActive(farOn);
                }
                var variants = new (string name, bool near, bool far)[] { ("all on", true, true), ("no far rain", true, false), ("no near rain", false, true), ("no rain drawn", false, false) };
                var views = new (string name, Vector3 at, float yaw)[]
                {
                    ("walk of fame", new Vector3(28f, .1f, -30f), 0f),
                    ("pool garden", new Vector3(L.ChateauX, .1f, -8f), 0f),
                    ("palm dr", new Vector3(L.ChateauX, .1f, -60f), 20f),
                    ("grand hall (indoors)", L.Chateau(0f, L.Podium + .1f, 2f), 0f),
                };
                var report = new StringBuilder();
                report.AppendLine($"== sun shower cost, {(desktop ? "PC High 1600x900" : "phone tier on this PC")}, {Screen.width}x{Screen.height}, {SystemInfo.graphicsDeviceName} {SystemInfo.graphicsDeviceType}, battery {SystemInfo.batteryStatus}");
                report.AppendLine("median GPU ms / median main thread ms over " + CostFrames * CostRounds + " frames each");
                foreach (var view in views)
                {
                    me.TeleportServer(view.at, view.yaw);
                    yield return WaitGame(2f);
                    var gpu = new Dictionary<string, List<float>>(); var main = new Dictionary<string, List<float>>();
                    foreach (var v in variants) { gpu[v.name] = new List<float>(); main[v.name] = new List<float>(); }
                    for (int round = 0; round < CostRounds; round++)
                        foreach (var v in variants)
                        {
                            Set(v.near, v.far);
                            for (int i = 0; i < 12; i++) yield return null;
                            sampler.Begin();
                            for (int i = 0; i < CostFrames; i++) yield return null;
                            sampler.Stop();
                            gpu[v.name].AddRange(sampler.gpu); main[v.name].AddRange(sampler.main);
                        }
                    Set(true, true);
                    yield return WaitGame(1.2f);
                    ScreenCapture.CaptureScreenshot(Path.GetFullPath(Path.Combine(Application.dataPath, "..", $"Recordings/FreakwoodHills_2026-11-03/rain_{(desktop ? "pc" : "phone")}_{view.name.Split(' ')[0]}.png")));
                    yield return null;
                    report.Append(view.name.PadRight(22));
                    foreach (var v in variants) report.Append($"  {v.name}: {Percentile(gpu[v.name], .5f):F1}/{Percentile(main[v.name], .5f):F1}");
                    report.AppendLine();
                }
                report.AppendLine($"drops alive {shower.DropsAlive}, strikes so far {shower.Strikes}");
                Debug.Log("[RainCost] " + report);
                string folder = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Recordings/FreakwoodHills_2026-11-03"));
                File.AppendAllText(Path.Combine(folder, "rain_cost_" + (desktop ? "pc" : "phone") + ".txt"), report.ToString());
            }
            finally
            {
                Object.Destroy(sampler.gameObject);
                PlayerSettings.enableFrameTimingStats = timingWas;
                RuntimePlayerSettings.Data.vSync = vSyncWas; RuntimePlayerSettings.Data.frameLimit = limitWas;
                restore?.Invoke();
            }
        }
    }
}
#endif
