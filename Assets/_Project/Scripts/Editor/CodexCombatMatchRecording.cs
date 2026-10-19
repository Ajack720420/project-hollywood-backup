#if UNITY_EDITOR
using System;
using System.Collections;
using System.Diagnostics;
using System.IO;
using System.Linq;
using ProjectHollywood.Audio;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Interaction;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using ProjectHollywood.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Debug = UnityEngine.Debug;

// Recording-only harness. No saved scene, prefab, gameplay or test modifications.
[InitializeOnLoad]
public static class CodexCombatRecordingEntry
{
    const string Armed = "CodexCombatRecording.Armed";
    static CodexCombatRecordingEntry()
    {
        EditorApplication.playModeStateChanged += state => {
            if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Armed, false))
            {
                SessionState.SetBool(Armed, false);
                new GameObject("Codex recording-only match driver").AddComponent<CodexCombatMatchRecording>();
            }
        };
    }
    [MenuItem("Tools/Project Hollywood/Record Combat Match (Codex) %#F9")]
    public static void Start()
    {
        if (EditorApplication.isPlaying) return;
        EditorSceneManager.OpenScene("Assets/_Project/Scenes/Bootstrap.unity");
        var type = typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView");
        var game = EditorWindow.GetWindow(type);
        game.maximized = true; game.Focus();
        SessionState.SetBool(Armed, true);
        EditorApplication.isPlaying = true;
    }
[DefaultExecutionOrder(32000)]
private sealed class CodexCombatMatchRecording : MonoBehaviour
{
    string folder;
    StreamWriter timeline;
    Process recorder;
    CodexCombatMixCapture mix;
    Camera reviewCamera;
    NetworkPlayerCharacter hunter, survivor;
    Transform focus;
    Vector3 lookPoint, cameraOffset = new Vector3(3, 2.8f, -4.5f);
    bool fixedPoint, capturing, done;
    float start, nextStatus;
    string section = "Main menu";
    AudioClip lastClip;
    SoundCue lastCue;
    MatchPhase lastPhase;
    uint hunterSequence, survivorSequence;
    readonly System.Collections.Generic.HashSet<Transform> seenEffects = new System.Collections.Generic.HashSet<Transform>();
    float Seconds => Time.realtimeSinceStartup - start;
    void Awake() { DontDestroyOnLoad(gameObject); Debug.Log("[CodexRecording] Driver installed."); }
    void Note(string value)
    {
        timeline?.WriteLine(Seconds.ToString("F3", System.Globalization.CultureInfo.InvariantCulture) + "\t" + value);
        timeline?.Flush();
    }
    void Section(string label) { section = label; Note("MOMENT " + label); }
    IEnumerator At(float seconds) { while (Seconds < seconds) yield return null; }
    IEnumerator Pause(float seconds) { yield return new WaitForSecondsRealtime(seconds); }
    void Brain(NetworkPlayerCharacter actor, bool enabled)
    {
        if (!actor) return;
        var h = actor.GetComponent<HunterBotController>(); if (h) h.enabled = enabled;
        var s = actor.GetComponent<SurvivorTactics>(); if (s) s.enabled = enabled;
        if (!enabled) { actor.GetComponent<BotPathFollower>()?.Stop(); actor.SetBotInputServer(Vector2.zero, actor.transform.eulerAngles.y, false); }
    }
    void Frame(Transform target, Vector3 offset)
    { focus = target; cameraOffset = offset; fixedPoint = false; }
    void FramePoint(Vector3 point, Vector3 offset)
    { lookPoint = point; cameraOffset = offset; fixedPoint = true; focus = null; }
    void Place(Vector3 spot)
    {
        Brain(hunter, false); Brain(survivor, false);
        hunter.TeleportServer(spot + Vector3.up * .06f, 0);
        survivor.TeleportServer(spot + new Vector3(0, .06f, 1.4f), 180);
        Physics.SyncTransforms();
        FramePoint(spot + new Vector3(0, 1.05f, .7f), new Vector3(3.1f, 1.5f, -3.5f));
    }
    IEnumerator Start()
    {
        DontDestroyOnLoad(gameObject);
        folder = Path.GetFullPath(Path.Combine(Application.dataPath, "../Recordings"));
        Directory.CreateDirectory(folder);
        Application.runInBackground = true; Application.targetFrameRate = 60;
        PlayerMenuUI.AllowUnfocusedReviewInput = true;
        yield return new WaitUntil(() => SessionController.Instance && AudioManager.Instance && GameObject.Find("Nav_QUICK PLAY"));
        yield return Pause(3);
        timeline = new StreamWriter(Path.Combine(folder, "cue_timeline.tsv"), false);
        foreach (var listener in FindObjectsByType<AudioListener>(FindObjectsSortMode.None)) listener.enabled = false;
        gameObject.AddComponent<AudioListener>();
        AudioListener.pause = false; AudioListener.volume = 1;
        mix = gameObject.AddComponent<CodexCombatMixCapture>();
        start = Time.realtimeSinceStartup;
        mix.Begin(Path.Combine(folder, "live_game_audio.wav"));
        // FFmpeg screen capture is independent of Unity's rendering cadence.
        string ffmpeg = Environment.GetEnvironmentVariable("CODEX_PLAYTEST_FFMPEG") ?? "ffmpeg";
        string title = Process.GetCurrentProcess().MainWindowTitle;
        var info = new ProcessStartInfo(ffmpeg, "-hide_banner -loglevel warning -n -f gdigrab -framerate 30 -draw_mouse 0 -i desktop -vf \"scale=1920:1080:force_original_aspect_ratio=decrease,pad=1920:1080:(ow-iw)/2:(oh-ih)/2\" -an -c:v libx264 -preset ultrafast -crf 20 -pix_fmt yuv420p \"" + Path.Combine(folder, "screen_take.mkv") + "\"")
        { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardError = true };
        recorder = Process.Start(info);
        recorder.ErrorDataReceived += (s, e) => { if (e.Data != null) File.AppendAllText(Path.Combine(folder, "ffmpeg_screen.log"), e.Data + "\n"); };
        recorder.BeginErrorReadLine(); capturing = true;
        Note("CAPTURE_STARTED title=" + title + " audioRate=" + AudioSettings.outputSampleRate);
        yield return At(4);
        Section("Menu navigation click");
        GameObject.Find("Nav_QUICK PLAY").GetComponent<Button>().onClick.Invoke();
        yield return At(9);
        Section("Local host — DetroitNeighborhood");
        SessionController.Instance.preferredRole = PlayerRole.Hunter;
        SessionController.Instance.localPlayerName = "Combat Review";
        var host = SessionController.Instance.StartLocalHostAsync("127.0.0.1", 7894, "DetroitNeighborhood");
        while (!host.IsCompleted) yield return null;
        if (!host.Result.success) { Note("FAILED " + host.Result.errorMessage); Finish(); yield break; }
        yield return new WaitUntil(() => NetworkPlayerCharacter.LocalPlayer && MatchStateNetwork.Instance && MatchStateNetwork.Instance.IsSpawned);
        hunter = NetworkPlayerCharacter.LocalPlayer;
        var match = MatchStateNetwork.Instance;
        survivor = match.SpawnBotSurvivorServer(); Brain(survivor, false);
        yield return At(20);
        Section("Lobby ready / normal countdown"); hunter.SetLobbyReadyRpc(true);
        yield return new WaitUntil(() => match.Phase.Value == MatchPhase.Playing);
        hunter.IsBot.Value = true; Brain(hunter, false); Brain(survivor, false);
        reviewCamera = new GameObject("Recording third-person camera").AddComponent<Camera>();
        reviewCamera.depth = 100; reviewCamera.fieldOfView = 52; reviewCamera.nearClipPlane = .05f;
        reviewCamera.clearFlags = CameraClearFlags.Skybox;
        foreach (var camera in FindObjectsByType<Camera>(FindObjectsSortMode.None)) if (camera != reviewCamera) camera.enabled = false;
        Frame(hunter.transform, new Vector3(3, 3, -5));
        Note("PLAYING hunter=" + hunter.Role.Value + " survivors=" + (match.Players.Count - 1));
        // First let the production route follower walk through the neighborhood.
        var door = FindObjectsByType<DoorInteractable>(FindObjectsSortMode.None).OrderBy(d => Vector3.Distance(d.transform.position, hunter.transform.position)).First();
        Section("Approach neighborhood home");
        var route = hunter.GetComponent<BotPathFollower>();
        route.SetDestination(door.TraversalCenter - door.TraversalNormal * 1.5f, true);
        while (Seconds < 45) { route.Tick(false); yield return null; }
        route.Stop();
        hunter.TeleportServer(door.TraversalCenter - door.TraversalNormal * 1.4f + Vector3.up * .05f, door.transform.eulerAngles.y);
        FramePoint(door.TraversalCenter + Vector3.up * .25f, -door.TraversalNormal * 4f + door.transform.right * 1.5f + Vector3.up * 1.2f);
        yield return Pause(2);
        if (door.IsOpen.Value) { door.InteractServer(hunter); yield return Pause(2); }
        Section("1 / Door open"); door.InteractServer(hunter);
        yield return Pause(3);
        Section("1 / Door close"); door.InteractServer(hunter);
        yield return At(61);
        var hide = FindObjectsByType<HidingSpotInteractable>(FindObjectsSortMode.None).OrderBy(h => h.accessVolume ? 1 : 0).ThenBy(h => Vector3.Distance(h.transform.position, hunter.transform.position)).First();
        Vector3 entry = hide.accessVolume ? hide.hiddenPoint.position : hide.entryPoint.position;
        survivor.TeleportServer(entry, hide.transform.eulerAngles.y + 180); Physics.SyncTransforms();
        FramePoint(hide.transform.position + Vector3.up, hide.transform.forward * 3f + hide.transform.right * 1.6f + Vector3.up * .7f);
        yield return Pause(2);
        Section("2 / Survivor hide"); hide.InteractServer(survivor); Note("HIDDEN=" + survivor.IsHidden.Value + " spot=" + hide.name);
        yield return Pause(3);
        Section("2 / Survivor exit"); hide.ExitOccupantServer(survivor); Note("HIDDEN=" + survivor.IsHidden.Value);
        yield return At(79);
        var pickup = FindObjectsByType<WorldItemPickup>(FindObjectsSortMode.None).Where(p => p.itemType == PickupItemType.BaseballBat && p.IsAvailable.Value).OrderBy(p => Vector3.Distance(p.transform.position, survivor.transform.position)).First();
        survivor.BatDurability.Value = 0;
        survivor.TeleportServer(pickup.transform.position + Vector3.back * .8f, 0); Physics.SyncTransforms();
        FramePoint(pickup.transform.position + Vector3.up * .6f, new Vector3(2.3f, 1.5f, -3));
        yield return Pause(2);
        Section("2 / Baseball bat pickup"); pickup.InteractServer(survivor); Note("PICKUP available=" + pickup.IsAvailable.Value + " bat=" + survivor.BatDurability.Value);
        // An open street position selected from the actual hunter spawn, outside walls.
        Vector3 stage = match.hunterSpawnPoints[0].position;
        yield return At(98); Place(stage);
        yield return Pause(3);
        Section("3 / Axe swing and nonlethal contact"); hunter.PerformPrimaryAttackServer();
        yield return Pause(4); Note("AXE health=" + survivor.Health.Value);
        yield return At(118); Place(stage);
        survivor.EquippedSurvivorWeapon.Value = SurvivorWeapon.Bat; survivor.BatDurability.Value = Mathf.Max(2, survivor.BatDurability.Value);
        FramePoint(stage + new Vector3(0, 1.05f, .7f), new Vector3(-3.1f, 1.4f, 3.4f));
        yield return Pause(3);
        Section("4 / Bat stun"); survivor.PerformPrimaryAttackServer();
        yield return Pause(2); Note("BAT hunterStunned=" + hunter.IsStunned.Value + " durability=" + survivor.BatDurability.Value);
        yield return At(140); Place(stage);
        hunter.BabyOilCount.Value = Mathf.Max(1, hunter.BabyOilCount.Value);
        survivor.TeleportServer(stage + new Vector3(2, .05f, 5), 180);
        FramePoint(stage + new Vector3(0, .6f, 4.5f), new Vector3(5, 3.5f, -8));
        yield return Pause(3);
        Section("5 / Baby oil throw and ground splash"); hunter.PerformThrowBabyOilServer(-25);
        yield return At(162);
        Section("Neighborhood bot exploration");
        // Let the survivor explore while the hunter approaches via ordinary navigation.
        Brain(survivor, true); Frame(hunter.transform, new Vector3(2.8f, 2.6f, -4.5f));
        var target = FindObjectsByType<DoorInteractable>(FindObjectsSortMode.None).OrderBy(d => Vector3.Distance(d.transform.position, hunter.transform.position)).First();
        route.SetDestination(target.TraversalCenter, true);
        while (Seconds < 185) { route.Tick(false); yield return null; }
        Section("Production hunter and survivor AI"); Brain(hunter, true);
        while (Seconds < 218 && match.Phase.Value != MatchPhase.Results) yield return null;
        if (match.Phase.Value == MatchPhase.Playing)
        {
            Place(stage); survivor.BatDurability.Value = 0;
            yield return Pause(3);
            Section("6 / Final axe elimination");
            // Ordinary damage, no forced death: repeat legitimate axe attacks until eliminated.
            for (int i = 0; i < 6 && survivor.IsAlive.Value; i++) { hunter.PerformPrimaryAttackServer(); yield return Pause(1.8f); }
        }
        yield return Pause(12);
        Note("END phase=" + match.Phase.Value + " winner=" + match.WinReason.Value + " health=" + survivor.Health.Value);
        Finish();
    }
    void Update()
    {
        if (!capturing || done) return;
        var audio = AudioManager.Instance;
        if (audio && audio.LastClip && (audio.LastClip != lastClip || audio.LastCue != lastCue))
        { lastClip = audio.LastClip; lastCue = audio.LastCue; Note("AUDIO " + lastCue + " " + lastClip.name); }
        var match = MatchStateNetwork.Instance;
        if (match && match.IsSpawned && match.Phase.Value != lastPhase) { lastPhase = match.Phase.Value; Note("PHASE " + lastPhase); }
        if (hunter && hunter.IsSpawned && hunter.ActionState.Value.sequence != hunterSequence)
        { hunterSequence = hunter.ActionState.Value.sequence; Note("HUNTER_ACTION " + hunter.ActionState.Value.kind); }
        if (survivor && survivor.IsSpawned && survivor.ActionState.Value.sequence != survivorSequence)
        { survivorSequence = survivor.ActionState.Value.sequence; Note("SURVIVOR_ACTION " + survivor.ActionState.Value.kind); }
        foreach (var ps in FindObjectsByType<ParticleSystem>(FindObjectsSortMode.None))
            if (ps.transform.root.name.StartsWith("Impact_") && seenEffects.Add(ps.transform.root))
                Note("EFFECT " + ps.transform.root.name + " position=" + ps.transform.root.position);
        if (Seconds > nextStatus)
        {
            nextStatus = Seconds + 1;
            File.WriteAllText(Path.Combine(folder, "capture_status.txt"), Seconds.ToString("F2") + " " + section + "\n" + (match ? match.Phase.Value.ToString() : "menu") + "\n" + (hunter ? hunter.transform.position.ToString() : "") + "\n" + (survivor ? "survivor health=" + survivor.Health.Value : ""));
        }
        if (Seconds > 330) { Note("TIMEOUT"); Finish(); }
    }
    void LateUpdate()
    {
        if (!capturing || done) return;
        foreach (var listener in FindObjectsByType<AudioListener>(FindObjectsSortMode.None)) listener.enabled = listener.gameObject == gameObject;
        if (reviewCamera)
        {
            Vector3 point = fixedPoint ? lookPoint : focus ? focus.position + Vector3.up * 1.1f : lookPoint;
            Vector3 offset = !fixedPoint && focus ? Quaternion.Euler(0, focus.eulerAngles.y, 0) * cameraOffset : cameraOffset;
            reviewCamera.transform.position = point + offset; reviewCamera.transform.LookAt(point);
            transform.position = reviewCamera.transform.position;
        }
        else if (Camera.main) transform.position = Camera.main.transform.position;
    }
    void OnGUI()
    {
        if (!capturing || done) return;
        var style = new GUIStyle(GUI.skin.box) { fontSize = 16, alignment = TextAnchor.MiddleLeft };
        GUI.Box(new Rect(Screen.width - 470, Screen.height - 55, 455, 38), "EDITOR PLAYTEST  |  " + Seconds.ToString("000.0") + "s  |  " + section, style);
    }
    void Finish()
    {
        if (done) return; done = true;
        Note("CAPTURE_FINISHED"); mix?.End();
        if (recorder != null && !recorder.HasExited) { recorder.StandardInput.WriteLine("q"); recorder.StandardInput.Flush(); }
        timeline?.Dispose(); timeline = null;
        File.WriteAllText(Path.Combine(folder, "capture_complete.txt"), Seconds.ToString("F3"));
    }
    void OnDestroy() { if (capturing && !done) Finish(); }
}

private sealed class CodexCombatMixCapture : MonoBehaviour
{
    readonly object gate = new object(); BinaryWriter writer; int sampleCount, channels = 2, rate;
    public void Begin(string path) { rate = AudioSettings.outputSampleRate; writer = new BinaryWriter(File.Create(path)); writer.Write(new byte[44]); }
    void OnAudioFilterRead(float[] data, int channelCount)
    {
        lock (gate)
        {
            if (writer == null) return; channels = channelCount;
            foreach (float sample in data) writer.Write((short)(Mathf.Clamp(sample, -1, 1) * 32767));
            sampleCount += data.Length;
        }
    }
    public void End()
    {
        lock (gate)
        {
            if (writer == null) return;
            writer.Seek(0, SeekOrigin.Begin);
            writer.Write(System.Text.Encoding.ASCII.GetBytes("RIFF")); writer.Write(36 + sampleCount * 2);
            writer.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt ")); writer.Write(16); writer.Write((short)1); writer.Write((short)channels);
            writer.Write(rate); writer.Write(rate * channels * 2); writer.Write((short)(channels * 2)); writer.Write((short)16);
            writer.Write(System.Text.Encoding.ASCII.GetBytes("data")); writer.Write(sampleCount * 2); writer.Dispose(); writer = null;
        }
    }
}
}
#endif
