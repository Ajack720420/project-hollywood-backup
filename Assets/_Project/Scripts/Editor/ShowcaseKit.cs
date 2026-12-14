#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using ProjectHollywood.UI;
using UnityEngine;
using UnityEngine.UI;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor.Tests
{
    // Support for the scripted showcase recording (ShowcaseRecording.cs): a raw-frame pipe into ffmpeg, a timeline of
    // sound events for the soundtrack, the on-screen overlay, place names and the director camera.

    /// <summary>Raw RGB frames written straight to an ffmpeg process (no frame files on disk).</summary>
    sealed class ShowcaseEncoder : IDisposable
    {
        public const string Ffmpeg = "C:/Users/aubre/AppData/Local/Microsoft/WinGet/Packages/Gyan.FFmpeg_Microsoft.Winget.Source_8wekyb3d8bbwe/ffmpeg-9.0-full_build/bin/ffmpeg.exe";
        private readonly Process _process;
        private readonly Stream _input;

        public ShowcaseEncoder(string outFile, int width, int height, int fps, int crf = 16)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outFile)));
            var info = new ProcessStartInfo(Ffmpeg,
                $"-y -loglevel error -f rawvideo -pix_fmt rgb24 -s {width}x{height} -r {fps} -i - -vf vflip " +
                $"-c:v libx264 -preset veryfast -crf {crf} -pix_fmt yuv420p -movflags +faststart \"{Path.GetFullPath(outFile)}\"")
            { UseShellExecute = false, RedirectStandardInput = true, CreateNoWindow = true };
            _process = Process.Start(info);
            _input = _process.StandardInput.BaseStream;
        }

        public void Write(byte[] frame) => _input.Write(frame, 0, frame.Length);

        public void Dispose()
        {
            try { _input.Flush(); _input.Close(); } catch (IOException) { }
            if (!_process.WaitForExit(180000)) _process.Kill();
        }
    }

    /// <summary>
    /// Keeps Netcode's clock on game time while frames are captured at a fixed rate. Netcode advances its clock by the
    /// real frame time, which runs ahead of game time when every frame is rendered and encoded; actions timed on the
    /// server clock (swings, dodges, knockdowns) would then play too fast in the video. Runs before Netcode's PreUpdate
    /// and takes the difference back out, so the clock advances by exactly Time.deltaTime.
    /// </summary>
    sealed class ShowcaseClock : Unity.Netcode.INetworkUpdateSystem
    {
        private static readonly System.Reflection.FieldInfo TimeSec =
            typeof(Unity.Netcode.NetworkTimeSystem).GetField("m_TimeSec", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);

        public static bool Available => TimeSec != null;

        public void NetworkUpdate(Unity.Netcode.NetworkUpdateStage stage)
        {
            var network = Unity.Netcode.NetworkManager.Singleton;
            if (TimeSec == null || network == null || network.NetworkTimeSystem == null) return;
            // Slowed (frame capture) or sped up (fast benchmarks): either way Netcode's clock follows game time, so
            // action timings (CombatTimeline) stay in step with movement.
            double gap = Time.unscaledDeltaTime - Time.deltaTime;
            if (gap != 0) TimeSec.SetValue(network.NetworkTimeSystem, (double)TimeSec.GetValue(network.NetworkTimeSystem) - gap);
        }
    }

    /// <summary>Sound events by video time, mixed into the soundtrack afterwards (loud = what the camera is on).</summary>
    sealed class ShowcaseTimeline
    {
        private readonly List<string> _lines = new List<string>();
        /// <summary>When set, every event is also appended here as it happens, so a take that dies part-way (a GPU
        /// device loss) still has the sound events for the video it did write.</summary>
        public string LivePath;
        public void Add(float t, string type, bool loud = true)
        {
            string line = string.Format(CultureInfo.InvariantCulture, "{0:F3},{1},{2}", t, type, loud ? 1 : 0);
            _lines.Add(line);
            if (LivePath != null) File.AppendAllText(LivePath, line + "\n");
        }
        public void Write(string path) => File.WriteAllLines(path, _lines);
    }

    /// <summary>Screen text drawn into the director camera's own frames: place chip, scoreboard, captions, titles.</summary>
    sealed class ShowcaseOverlay
    {
        private struct Caption { public string text; public float seconds; public Color colour; }
        private readonly Text _place, _score, _caption, _title, _subtitle, _nameCard, _detailCard;
        private readonly CanvasGroup _placeGroup, _scoreGroup, _captionGroup, _titleGroup, _cardGroup;
        private readonly Queue<Caption> _queue = new Queue<Caption>();
        private float _captionLeft, _captionAlpha, _titleTarget, _cardTarget, _placeTarget = 1, _scoreTarget = 1;
        public readonly GameObject Root;

        public ShowcaseOverlay(Camera camera)
        {
            Root = new GameObject("Showcase overlay", typeof(Canvas), typeof(CanvasScaler));
            var canvas = Root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera; canvas.planeDistance = 1f;
            var scaler = Root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1280, 720); scaler.matchWidthOrHeight = .5f;

            var ink = new Color(1f, 1f, 1f); var dark = new Color(0f, 0f, 0f, .55f);
            // Place chip, top-left.
            var placePanel = UiFactory.CreatePanel(Root.transform, "Place chip", new Vector2(0, 1), new Vector2(0, 1), new Vector2(22, -62), new Vector2(480, -22), dark);
            _placeGroup = placePanel.gameObject.AddComponent<CanvasGroup>();
            _place = Label(placePanel, "Place", 22, TextAnchor.MiddleLeft, new Color(1f, .86f, .4f), 14);
            _place.horizontalOverflow = HorizontalWrapMode.Overflow;
            // Scoreboard, top-right.
            var scorePanel = UiFactory.CreatePanel(Root.transform, "Scoreboard", new Vector2(1, 1), new Vector2(1, 1), new Vector2(-700, -62), new Vector2(-22, -22), dark);
            _scoreGroup = scorePanel.gameObject.AddComponent<CanvasGroup>();
            _score = Label(scorePanel, "Score", 20, TextAnchor.MiddleRight, ink, 14);
            _score.horizontalOverflow = HorizontalWrapMode.Overflow;
            // Caption, bottom-centre.
            var captionPanel = UiFactory.CreatePanel(Root.transform, "Caption", new Vector2(.5f, 0), new Vector2(.5f, 0), new Vector2(-470, 44), new Vector2(470, 112), dark);
            _captionGroup = captionPanel.gameObject.AddComponent<CanvasGroup>();
            _caption = Label(captionPanel, "Caption text", 32, TextAnchor.MiddleCenter, ink, 10);
            // Title, centre.
            var titlePanel = new GameObject("Title", typeof(RectTransform), typeof(CanvasGroup)); titlePanel.transform.SetParent(Root.transform, false);
            var rt = titlePanel.GetComponent<RectTransform>(); rt.anchorMin = new Vector2(.1f, .38f); rt.anchorMax = new Vector2(.9f, .72f); rt.offsetMin = rt.offsetMax = Vector2.zero;
            _titleGroup = titlePanel.GetComponent<CanvasGroup>();
            _title = UiFactory.CreateText(titlePanel.transform, "Title text", "", 76, TextAnchor.LowerCenter, ink, new Vector2(0, .35f), Vector2.one, Vector2.zero, Vector2.zero);
            _subtitle = UiFactory.CreateText(titlePanel.transform, "Subtitle text", "", 30, TextAnchor.UpperCenter, new Color(1f, .86f, .4f), Vector2.zero, new Vector2(1, .38f), Vector2.zero, Vector2.zero);
            foreach (var t in new[] { _title, _subtitle }) { t.fontStyle = FontStyle.Bold; Outline(t); }
            // Character card, bottom-left.
            var cardPanel = UiFactory.CreatePanel(Root.transform, "Character card", new Vector2(0, 0), new Vector2(0, 0), new Vector2(40, 52), new Vector2(560, 150), dark);
            _cardGroup = cardPanel.gameObject.AddComponent<CanvasGroup>();
            _nameCard = UiFactory.CreateText(cardPanel, "Card name", "", 38, TextAnchor.UpperLeft, ink, new Vector2(0, .46f), Vector2.one, new Vector2(18, 0), new Vector2(-18, -8));
            _detailCard = UiFactory.CreateText(cardPanel, "Card detail", "", 23, TextAnchor.UpperLeft, new Color(1f, .86f, .4f), Vector2.zero, new Vector2(1, .5f), new Vector2(18, 6), new Vector2(-18, 0));
            foreach (var t in new[] { _nameCard, _detailCard }) { t.fontStyle = FontStyle.Bold; Outline(t); }
            _placeGroup.alpha = _scoreGroup.alpha = _captionGroup.alpha = _titleGroup.alpha = _cardGroup.alpha = 0;
        }

        private static Text Label(RectTransform parent, string name, int size, TextAnchor anchor, Color colour, float pad)
        {
            var text = UiFactory.CreateText(parent, name, "", size, anchor, colour, Vector2.zero, Vector2.one, new Vector2(pad, 0), new Vector2(-pad, 0));
            text.fontStyle = FontStyle.Bold; Outline(text); return text;
        }

        private static void Outline(Text text)
        {
            var outline = text.gameObject.AddComponent<Outline>(); outline.effectColor = new Color(0, 0, 0, .9f); outline.effectDistance = new Vector2(2, -2);
        }

        public void SetPlace(string place) { _place.text = place; _placeTarget = string.IsNullOrEmpty(place) ? 0 : 1; }
        public void SetScore(string score) { _score.text = score; _scoreTarget = string.IsNullOrEmpty(score) ? 0 : 1; }
        public void HideHud() { _placeTarget = _scoreTarget = 0; }

        public void Say(string text, Color colour, float seconds = 2.6f, bool urgent = false)
        {
            if (urgent) _queue.Clear();
            while (_queue.Count >= 2) _queue.Dequeue();
            _queue.Enqueue(new Caption { text = text, seconds = seconds, colour = colour });
            if (urgent && _captionLeft > .5f) _captionLeft = .15f;
        }

        public void Title(string title, string subtitle) { _title.text = title; _subtitle.text = subtitle; _titleTarget = string.IsNullOrEmpty(title) ? 0 : 1; }
        public void Card(string name, string detail) { _nameCard.text = name; _detailCard.text = detail; _cardTarget = string.IsNullOrEmpty(name) ? 0 : 1; }

        /// <summary>One video frame's worth of fading and caption timing.</summary>
        public void Tick(float dt)
        {
            if (_captionLeft > 0f) _captionLeft -= dt;
            if (_captionLeft <= 0f && _queue.Count > 0)
            {
                var next = _queue.Dequeue(); _caption.text = next.text; _caption.color = next.colour; _captionLeft = next.seconds; _captionAlpha = 0f;
            }
            float want = _captionLeft > .25f ? 1f : 0f;
            _captionAlpha = Mathf.MoveTowards(_captionAlpha, want, dt * 7f);
            _captionGroup.alpha = _captionAlpha;
            _titleGroup.alpha = Mathf.MoveTowards(_titleGroup.alpha, _titleTarget, dt * 2f);
            _cardGroup.alpha = Mathf.MoveTowards(_cardGroup.alpha, _cardTarget, dt * 4f);
            _placeGroup.alpha = Mathf.MoveTowards(_placeGroup.alpha, _placeTarget, dt * 3f);
            _scoreGroup.alpha = Mathf.MoveTowards(_scoreGroup.alpha, _scoreTarget, dt * 3f);
        }
    }

    /// <summary>Names for where on the map something is happening.</summary>
    static class ShowcasePlaces
    {
        private static readonly (string name, Vector3 centre, float radius)[] Spots =
        {
            ("THE FBI PAYPHONE", new Vector3(-13, 0, 7), 11f),
            ("THE FBI PAYPHONE", new Vector3(13, 0, -6), 11f),
            ("THE MANSION ARCADE", new Vector3(-20, 0, 109), 9f),
            ("THE MANSION GYM", new Vector3(12, 0, 150), 8f),
            ("THE GROTTO", new Vector3(57.6f, 0, 137.6f), 9f),
            ("THE POOL", new Vector3(57.6f, 0, 122), 21f),
            ("MANSION FORECOURT", new Vector3(10, 0, 80), 20f),
            ("MANSION EAST GARDEN", new Vector3(48, 0, 126), 22f),
            ("THE MANSION", new Vector3(10, 0, 105), 48f),
            ("THE RESTAURANT", new Vector3(72, 0, 24), 22f),
            ("WAL-DEBT LOADING COURT", new Vector3(94, 0, -31), 14f),
            ("WAL-DEBT SUPERCENTER", new Vector3(74, 0, -32), 28f),
            ("EIGHT MILE COURT", new Vector3(25, 0, 0), 75f),
        };

        public static string Name(Vector3 p)
        {
            // The basement club runs under the mansion and its north lawn.
            if (p.y < -3f && p.x > -30f && p.x < 30f && p.z > 105f && p.z < 190f) return "THE CLUB";
            string best = "THE BLOCK"; float bestScore = float.PositiveInfinity;
            foreach (var (name, centre, radius) in Spots)
            {
                float d = Vector2.Distance(new Vector2(p.x, p.z), new Vector2(centre.x, centre.z));
                if (d > radius || d - radius >= bestScore) continue;
                // Smaller, more specific spots win over the big ones around them.
                float score = d / radius + radius * .004f;
                if (score < bestScore) { bestScore = score; best = name; }
            }
            if (p.y > 3f && best == "THE MANSION") return "THE MANSION — UPSTAIRS";
            if (p.y < -3f && best == "THE MANSION") return "THE MANSION — BASEMENT";
            return best;
        }
    }

    /// <summary>
    /// The camera: picks a shot for a focus character and flies to it, with cuts between shots. Character shots are a
    /// third-person action game's: over the shoulder at head height a couple of metres back (GTA, God of War), tracking
    /// shots in front of a runner, shot/reverse-shot over a shoulder in a fight, slow push-in close-ups for the cards,
    /// with depth of field on the subject and a little handheld drift. Walls make it swap shoulders or change angle.
    /// </summary>
    sealed class ShowcaseDirector
    {
        public enum Shot { Orbit, Card, Chase, Duel, Hide, Leak, Gate, Follow, Wide, Fixed }
        public readonly Camera Cam;
        public NetworkPlayerCharacter Focus, Diddy;
        public Shot Current;
        public float ShotStarted;
        /// <summary>What the current shot is about (null for an establishing shot), and the character the lens sits behind
        /// (the foreground of an over-the-shoulder shot). The shot audit measures framing against these.</summary>
        public NetworkPlayerCharacter SubjectActor, NearActor;
        public Vector3 SubjectPoint;
        public int Variant => _variant;
        private readonly System.Random _rng = new System.Random(11);
        private Vector3 _pos, _posVelocity, _look, _lookVelocity;
        private float _fov = 60f, _fovVelocity, _side = 1f, _orbitAngle, _orbitSpeed, _orbitRadius = 40f, _orbitHeight = 30f;
        private Vector3 _orbitCentre, _anchor;
        private bool _snap = true;
        public int Cuts;
        /// <summary>How far apart the chase shot frames the guest and Diddy at most (metres): lower is tighter.</summary>
        public float MaxSeparation = 22f;
        private Vector3 _fixedPos, _fixedLook; private float _fixedFov = 50f;
        /// <summary>Depth of field on the subject. Only for recordings that lay their overlay on after post-processing
        /// (ShowcaseEpisode); an overlay drawn by the same camera would be blurred with the background.</summary>
        public bool Lens;
        // Which way each character is heading (smoothed), for cameras that sit behind or in front of a runner.
        private readonly Dictionary<NetworkPlayerCharacter, (Vector3 last, Vector3 heading)> _tracks = new Dictionary<NetworkPlayerCharacter, (Vector3, Vector3)>();
        private int _variant, _logged = -1, _rapid; private float _blockedFor;
        private readonly UnityEngine.Rendering.Universal.DepthOfField _dof;
        private float _focusDistance = 3f, _focusVelocity;

        public ShowcaseDirector(Camera cam)
        {
            Cam = cam;
            // Depth of field on whatever the shot is about: a global volume on a layer this camera reads.
            var data = cam.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            int mask = data ? (int)data.volumeLayerMask : 1, layer = 0;
            while (layer < 31 && (mask & (1 << layer)) == 0) layer++;
            var go = new GameObject("Showcase lens") { layer = layer }; go.transform.SetParent(cam.transform, false);
            var volume = go.AddComponent<UnityEngine.Rendering.Volume>(); volume.isGlobal = true; volume.priority = 500f;
            volume.profile = ScriptableObject.CreateInstance<UnityEngine.Rendering.VolumeProfile>();
            _dof = volume.profile.Add<UnityEngine.Rendering.Universal.DepthOfField>(true);
            _dof.mode.value = UnityEngine.Rendering.Universal.DepthOfFieldMode.Off;
        }

        private static Vector3 Flat(Vector3 v) { v.y = 0; return v; }
        private static Vector3 Chest(NetworkPlayerCharacter c) => c.transform.position + Vector3.up * 1.25f;
        private static Vector3 Head(NetworkPlayerCharacter c) => c.transform.position + Vector3.up * 1.58f;
        private static Vector3 Right(Vector3 forward) => Vector3.Cross(Vector3.up, forward).normalized;

        /// <param name="variant">Chase: 0 over Diddy's shoulder, 1 tracking in front of the runner. Duel: 0 over the
        /// guest's shoulder, 1 over Diddy's. -1 picks one at random.</param>
        /// <summary>A cut the automatic director asks for: refused inside 0.65 s of the last cut (Flint's shortest allowed
        /// shot), and when it would only repeat the shot already showing.</summary>
        public bool TryCut(Shot shot, NetworkPlayerCharacter focus, float now, Vector3 anchor = default)
        {
            if (Cuts > 0 && now - ShotStarted < .65f) return false;
            if (shot == Current && focus == Focus && (shot != Shot.Hide && shot != Shot.Leak && shot != Shot.Gate || anchor == _anchor)) return false;
            Cut(shot, focus, now, anchor); return true;
        }

        public void Cut(Shot shot, NetworkPlayerCharacter focus, float now, Vector3 anchor = default, int variant = -1)
        {
            if (Cuts > 3 && now - ShotStarted < .1f && _rapid++ < 3) Debug.LogWarning($"[Director] rapid cut to {shot} on {(focus ? focus.name : "-")} {now - ShotStarted:F2} s after the last\n{new System.Diagnostics.StackTrace(1, true)}");
            Current = shot; Focus = focus; ShotStarted = now; _anchor = anchor; _snap = true; Cuts++; _blockedFor = 0f; _solve = true; _fresh = true; _drift = 0f;
            // Mostly the right shoulder, like the games; now and then the left for variety.
            _side = _rng.Next(4) == 0 ? -1f : 1f;
            _variant = variant >= 0 ? variant : _rng.Next(2);
            if (shot == Shot.Orbit || shot == Shot.Card || shot == Shot.Wide) _orbitAngle = (float)_rng.NextDouble() * 360f;
        }

        // Where a character is going: their running direction when they move, else the way they face.
        private Vector3 Heading(NetworkPlayerCharacter c, float dt)
        {
            if (!c) return Vector3.forward;
            Vector3 p = c.transform.position, facing = Flat(c.transform.forward).normalized;
            if (!_tracks.TryGetValue(c, out var t) || _snap) t = (p, facing.sqrMagnitude > .01f ? facing : Vector3.forward);
            Vector3 moved = Flat(p - t.last);
            Vector3 want = moved.magnitude > .02f && moved.magnitude < 2f ? moved.normalized : facing.sqrMagnitude > .01f ? facing : t.heading;
            t.heading = Vector3.Slerp(t.heading, want, 1f - Mathf.Exp(-3.2f * dt)).normalized; t.last = p;
            _tracks[c] = t;
            return t.heading;
        }

        // An over-the-shoulder camera on `from`, facing `forward`: a couple of metres back, at head height, to one side.
        private static void OverShoulder(Vector3 head, Vector3 forward, float back, float side, float rise, out Vector3 camera)
        {
            camera = head - forward * back + Right(forward) * side + Vector3.up * rise;
        }

        /// <summary>A camera that stays where it is put (a closet door, a doorway) and looks at a point.</summary>
        public void CutFixed(Vector3 position, Vector3 lookAt, float fov, float now)
        {
            _fixedPos = position; _fixedLook = lookAt; _fixedFov = fov; Cut(Shot.Fixed, null, now);
        }

        public void Orbit(Vector3 centre, float radius, float height, float degreesPerSecond, float now)
        {
            _orbitCentre = centre; _orbitRadius = radius; _orbitHeight = height; _orbitSpeed = degreesPerSecond; Cut(Shot.Orbit, null, now);
        }

        // ------------------------------------------------------------------ the camera solver
        // A rig is where the lens sits relative to the character it is behind: back, side (metres; for the hero shot the
        // azimuth in degrees) and rise. The solver tries rigs and keeps the one that sees the subject best.

        private struct Rig { public float back, side, rise; public int mode; public Rig(float b, float s, float r, int m = 0) { back = b; side = s; rise = r; mode = m; } }

        private struct Layout
        {
            public Vector3 want, look, subjectPoint; public Vector3? pivot; public float fov, shake, aperture, focal, smooth, lookSmooth;
            public NetworkPlayerCharacter subject, near;
        }

        private Rig _rig; private bool _solve = true; private float _badFor, _lastSolve = -9f, _drift, _lineSeen = -9f;
        private int _lineSide; private NetworkPlayerCharacter _lineFocus;
        /// <summary>Change angle after this long on one character shot, so nothing just sits there (0 = never).</summary>
        public float MaxHold;
        private readonly RaycastHit[] _rays = new RaycastHit[16]; private readonly Collider[] _near = new Collider[16];

        private static bool Rigged(Shot kind) => kind == Shot.Follow || kind == Shot.Chase || kind == Shot.Duel || kind == Shot.Wide;
        private static float AspectRatio => 16f / 9f;

        private Rig Nominal()
        {
            switch (Current)
            {
                case Shot.Chase: return _variant == 0 ? new Rig(2.3f, .78f, .14f) : new Rig(2.6f, .45f, -.08f);
                case Shot.Duel: return new Rig(1.7f, .7f, .04f);
                case Shot.Wide: return new Rig(3.4f, 0f, 0f);
                default: return new Rig(2.05f, .62f, .1f);
            }
        }

        private IEnumerable<Rig> Candidates()
        {
            switch (Current)
            {
                case Shot.Follow:
                    foreach (float back in new[] { 2.05f, 1.7f, 2.7f, 3.4f }) foreach (float side in new[] { .62f, -.62f, 1.0f, -1.0f }) foreach (float rise in new[] { .1f, .45f, .9f, 1.5f }) yield return new Rig(back, side, rise);
                    break;
                case Shot.Chase when _variant == 0:
                    foreach (float back in new[] { 2.3f, 1.8f, 3.0f, 4.0f }) foreach (float side in new[] { .78f, 1.2f, 1.7f, -.78f, -1.2f, -1.7f }) foreach (float rise in new[] { .14f, .5f, 1f }) yield return new Rig(back, side, rise);
                    foreach (float dist in new[] { 4.5f, 6f, 8f }) foreach (float side in new[] { 1f, -1f }) foreach (float rise in new[] { .4f, 1.1f }) yield return new Rig(dist, side, rise, 1);
                    break;
                case Shot.Chase:
                    foreach (float front in new[] { 2.6f, 3.4f, 4.4f }) foreach (float side in new[] { .45f, -.45f, 1.0f, -1.0f }) foreach (float rise in new[] { -.08f, .35f, .8f }) yield return new Rig(front, side, rise);
                    break;
                case Shot.Duel:
                    foreach (float back in new[] { 1.7f, 1.3f, 2.3f, 3.0f }) foreach (float side in new[] { .7f, 1.0f, 1.4f, 1.9f, -.7f, -1.0f, -1.4f, -1.9f }) foreach (float rise in new[] { .04f, .3f, .7f }) yield return new Rig(back, side, rise);
                    foreach (float dist in new[] { 3.2f, 4.4f, 6f }) foreach (float side in new[] { 1f, -1f }) foreach (float rise in new[] { .3f, .9f }) yield return new Rig(dist, side, rise, 1);
                    break;
                default:   // Wide: the hero shot from every 45 degrees
                    for (int az = 0; az < 360; az += 45) foreach (float back in new[] { 3.4f, 4.6f }) foreach (float rise in new[] { 0f, .7f }) yield return new Rig(back, az, rise);
                    break;
            }
        }

        private static float[] BodyHeights(NetworkPlayerCharacter c) => !c.IsAlive.Value || c.IsDowned || c.IsKnockedDown ? new[] { .6f, .4f, .25f, .1f } : new[] { 1.62f, 1.2f, .94f, .5f };

        /// <summary>Where the lens goes and what it looks at, for a rig; no state changes (except the heading tracker at dt 0).</summary>
        private Layout Compose(Rig r, float dt)
        {
            var L = new Layout { fov = 50f, smooth = .14f, lookSmooth = .1f, shake = .35f, aperture = 4f, focal = 50f };
            switch (Current)
            {
                case Shot.Chase:
                {
                    Vector3 run = Heading(Focus, dt);
                    Vector3 g = Head(Focus), d = Diddy ? Head(Diddy) : g - run * 6f;
                    Vector3 axis = Flat(g - d); float apart = axis.magnitude;
                    if (r.mode == 1)
                    {
                        // Side-on two-shot: both of them in frame from the side, the camera keeping pace.
                        Vector3 dir = axis.sqrMagnitude > .01f ? axis.normalized : run, mid = (g + d) * .5f;
                        L.want = mid + Right(dir) * r.side * Mathf.Max(r.back, apart * .7f + 1.5f) + Vector3.up * r.rise;
                        L.look = mid - Vector3.up * .15f; L.fov = 48f; L.pivot = null; L.shake = .7f; L.aperture = 3.2f; L.subject = Focus; L.subjectPoint = g; break;
                    }
                    if (_variant == 0)
                    {
                        // Over Diddy's shoulder, the guest running ahead of him.
                        Vector3 dir = axis.sqrMagnitude > .01f ? axis.normalized : run; OverShoulder(d, dir, r.back, r.side, r.rise, out L.want);
                        L.look = Vector3.Lerp(g - Vector3.up * .2f, d + dir * 5f, apart > 8f ? 0f : .25f); L.pivot = d;
                        L.fov = apart > 12f ? 40f : 50f; L.focal = apart > 12f ? 70f : 50f; L.near = Diddy;
                    }
                    else
                    {
                        // Tracking in front of the runner, Diddy coming up behind them.
                        L.want = g + run * r.back + Right(run) * r.side + Vector3.up * r.rise;
                        L.look = Vector3.Lerp(g - Vector3.up * .1f, d, .28f); L.pivot = g; L.fov = 52f;
                    }
                    L.shake = .8f; L.aperture = 3.2f; L.subject = Focus; L.subjectPoint = g; break;
                }
                case Shot.Duel:
                {
                    // Shot / reverse shot over a shoulder: the axe coming at us over the guest's, or the guest over Diddy's.
                    // On a kill it is always over Diddy's shoulder, looking down at the fall.
                    bool dead = !Focus.IsAlive.Value;
                    if (r.mode == 1 && Diddy)
                    {
                        // Side-on two-shot of the exchange, the camera well out to the side so neither hides the other.
                        Vector3 gp = Head(Focus), dp = Head(Diddy), mid = (gp + dp) * .5f; Vector3 ax = Flat(dp - gp); ax = ax.sqrMagnitude > .01f ? ax.normalized : Heading(Focus, dt);
                        L.want = mid + Right(ax) * r.side * Mathf.Max(r.back, Flat(dp - gp).magnitude * .8f + 1.8f) + Vector3.up * r.rise;
                        L.look = dead ? Focus.transform.position + Vector3.up * .5f : mid - Vector3.up * .15f; L.subjectPoint = L.look; L.pivot = null;
                        L.fov = 46f; L.shake = .5f; L.aperture = 2.8f; L.subject = Focus; break;
                    }
                    bool overGuest = !dead && _variant == 0 && Diddy;
                    var near = overGuest ? Focus : Diddy ? Diddy : Focus; var far = near == Focus ? Diddy : Focus;
                    Vector3 heading = Heading(near, dt);
                    Vector3 a = Head(near), b = far ? Head(far) : a + heading * 3f;
                    Vector3 dir = Flat(b - a); dir = dir.sqrMagnitude > .01f ? dir.normalized : heading;
                    OverShoulder(a, dir, r.back, r.side, dead ? Mathf.Max(r.rise, .25f) : r.rise, out L.want);
                    L.look = dead ? Focus.transform.position + Vector3.up * .45f : b - Vector3.up * .22f; L.subjectPoint = L.look; L.pivot = a;
                    L.fov = 46f; L.shake = .6f; L.aperture = 2.8f; L.near = near; L.subject = dead ? Focus : far; break;
                }
                case Shot.Wide:
                {
                    // Low hero shot, drifting slowly round, looking up at them.
                    float a = (r.side + _drift) * Mathf.Deg2Rad; Vector3 h = Head(Focus);
                    L.want = Focus.transform.position + new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a)) * r.back + Vector3.up * (.95f + r.rise);
                    L.look = L.subjectPoint = h - Vector3.up * .15f; L.pivot = Chest(Focus); L.fov = 40f; L.smooth = .25f; L.shake = .25f; L.aperture = 2.4f; L.focal = 70f; L.subject = Focus; break;
                }
                default: // Follow
                {
                    // Third-person, over the shoulder: the camera swings round behind them as they turn, a beat late.
                    Vector3 h = Head(Focus), dir = Heading(Focus, dt);
                    OverShoulder(h, dir, r.back, r.side, r.rise, out L.want);
                    L.look = h + dir * 7f + Right(dir) * .3f * Mathf.Sign(r.side) - Vector3.up * .45f; L.subjectPoint = h; L.pivot = h; L.fov = 52f; L.shake = .45f; L.subject = Focus; break;
                }
            }
            return L;
        }

        private Vector3 _lastClear; private bool _squeezed;
        // The lens never ends a frame inside scenery: back it toward the head it follows until it is clear, else hold the last clear spot.
        private Vector3 Unstick(Vector3 lens, Vector3? pivot)
        {
            if (!WallNear(lens, .2f)) { _lastClear = lens; return lens; }
            if (pivot.HasValue)
                for (float f = .85f; f >= 0f; f -= .15f) { Vector3 q = Vector3.Lerp(pivot.Value, lens, f); if (!WallNear(q, .2f)) { _lastClear = q; return q; } }
            return _lastClear == Vector3.zero ? lens : _lastClear;
        }

        private bool WallNear(Vector3 p, float radius)
        {
            int n = Physics.OverlapSphereNonAlloc(p, radius, _near, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++) if (_near[i].GetComponentInParent<NetworkPlayerCharacter>() == null) return true;
            return false;
        }

        /// <summary>What a lens sees of the subject: share of the body in the clear (scenery in the way is fatal), the share
        /// hidden behind another character, where it lands in the frame and how tall it stands there.</summary>
        private void Look(Vector3 p, Vector3 look, float fov, NetworkPlayerCharacter subject, out float los, out float personBlock, out Vector3 viewport, out float coverage)
        {
            los = 0f; personBlock = 0f; viewport = new Vector3(.5f, .5f, 1f); coverage = 0f;
            if (subject == null) { los = 1f; return; }
            Vector3 root = subject.transform.position; float[] heights = BodyHeights(subject); int people = 0;
            foreach (float h in heights)
            {
                Vector3 target = root + Vector3.up * h, to = target - p; float distance = to.magnitude; if (distance < .15f) { los += .25f; continue; }
                int hits = Physics.RaycastNonAlloc(p, to / distance, _rays, distance - .1f, ~0, QueryTriggerInteraction.Ignore);
                bool wall = false, person = false;
                for (int i = 0; i < hits; i++)
                {
                    var owner = _rays[i].collider.GetComponentInParent<NetworkPlayerCharacter>();
                    if (owner == subject) continue;
                    if (owner != null) person = true; else wall = true;
                }
                if (wall) continue;
                if (person) people++;
                los += .25f;
            }
            personBlock = people / (float)heights.Length;
            Quaternion rot = Quaternion.LookRotation((look - p).sqrMagnitude > .001f ? look - p : Vector3.forward, Vector3.up);
            float tan = Mathf.Tan(fov * .5f * Mathf.Deg2Rad);
            Vector3 View(Vector3 world)
            {
                Vector3 l = Quaternion.Inverse(rot) * (world - p);
                if (l.z < .1f) return new Vector3(-9f, -9f, l.z);
                return new Vector3(l.x / (l.z * tan * AspectRatio) * .5f + .5f, l.y / (l.z * tan) * .5f + .5f, l.z);
            }
            viewport = View(root + Vector3.up * heights[2]);
            coverage = Mathf.Abs(View(root + Vector3.up * 1.8f).y - View(root).y);
        }

        private static bool InFrame(Vector3 v) => v.z > .1f && v.x > .06f && v.x < .94f && v.y > .1f && v.y < .92f;

        private void CoverageRange(out float min, out float max)
        {
            switch (Current)
            {
                case Shot.Chase: if (_variant == 0) { min = .1f; max = .5f; } else { min = .4f; max = .95f; } break;
                case Shot.Duel: min = .25f; max = .75f; break;
                case Shot.Wide: min = .4f; max = .95f; break;
                default: min = .4f; max = .9f; break;
            }
        }

        private int LateralSide(Vector3 lens)
        {
            if (!Diddy || !Focus) return 0;
            Vector3 axis = Flat(Diddy.transform.position - Focus.transform.position), off = Flat(lens - Focus.transform.position);
            if (axis.sqrMagnitude < .01f || off.magnitude < .45f) return 0;
            return Vector3.Cross(axis, off).y >= 0f ? 1 : -1;
        }

        private float ScoreRig(Rig r, bool fresh)
        {
            var L = Compose(r, 0f);
            if (WallNear(L.want, .32f)) return -1000f;
            float score = 0f;
            if (L.pivot.HasValue)
            {
                // The lens must be able to see back to the head it sits behind (not on the far side of a thin wall).
                Vector3 pivot = L.pivot.Value, to = L.want - pivot; float distance = to.magnitude;
                if (distance > .1f && Room(pivot, L.want) < distance - .02f) return -900f;
            }
            Look(L.want, L.look, L.fov, L.subject, out float los, out float person, out Vector3 view, out float coverage);
            score += 12f * los;
            if (!InFrame(view)) score -= 6f;
            score -= Mathf.Max(0f, person - .25f) * 14f;
            CoverageRange(out float min, out float max);
            if (L.subject != null) score -= coverage < min ? (min - coverage) * 8f : coverage > max ? (coverage - max) * 8f : 0f;
            int lateral = LateralSide(L.want);
            if ((Current == Shot.Chase || Current == Shot.Duel) && _lineSide != 0 && lateral != 0 && lateral != _lineSide) score -= 4f;
            var nominal = Nominal();
            if (r.mode == 1) score -= .6f;   // a side-on two-shot is the way out when the over-the-shoulder is blocked, not the first choice
            else
            {
                score -= Mathf.Abs(r.back - nominal.back) * .35f + (Current == Shot.Wide ? 0f : Mathf.Abs(Mathf.Abs(r.side) - Mathf.Abs(nominal.side)) * .3f) + Mathf.Abs(r.rise - nominal.rise) * .3f;
                if (Current != Shot.Wide && Mathf.Sign(r.side) != Mathf.Sign(nominal.side) * _side) score -= .35f;   // the shoulder this cut was given
            }
            if (!fresh) score -= Mathf.Min(3f, Vector3.Distance(L.want, Cam.transform.position) * .25f);      // staying close to where it is
            if (_avoid.HasValue && Vector3.Distance(L.want, _avoid.Value) < 1.2f) score -= 6f;                  // but not where it just failed
            return score;
        }

        private void SolveRig(float now, bool fresh)
        {
            Rig best = Nominal(); float bestScore = float.NegativeInfinity;
            foreach (var candidate in Candidates()) { float s = ScoreRig(candidate, fresh); if (s > bestScore) { bestScore = s; best = candidate; } }
            if (bestScore < -500f && !_retried) { _retried = true; Escalate(); SolveRig(now, fresh); _retried = false; return; }
            if (bestScore < -500f) best = new Rig(3.4f, 0f, 0f);
            _rig = best; _solve = false; _lastSolve = now; _badFor = 0f; _drift = 0f; _avoid = null;
            if (Current == Shot.Chase || Current == Shot.Duel)
            {
                var L = Compose(_rig, 0f);
                if (_lineFocus != Focus || now - _lineSeen > 3f) { _lineFocus = Focus; _lineSide = LateralSide(L.want); }
            }
        }

        // Cut to another angle on the same thing: the live camera went bad, or nothing has changed for too long.
        private void Recut(float now, bool fresh, bool avoidHere = false)
        {
            _avoid = fresh && !avoidHere ? (Vector3?)null : Cam.transform.position;
            ShotStarted = now; _snap = true; Cuts++; _blockedFor = 0f; _solve = true; _fresh = fresh; _drift = 0f;
            _side = _rng.Next(4) == 0 ? -1f : 1f;
        }

        private bool _fresh = true, _retried; private int _failStreak; private float _lastFailure = -9f; private Vector3? _avoid;

        // The next kind of shot to try when this one keeps failing: tracking in front -> over Diddy's shoulder -> behind the
        // runner -> the low hero shot -> behind the runner again.
        private void Escalate()
        {
            switch (Current)
            {
                case Shot.Chase: if (_variant == 1) _variant = 0; else Current = Shot.Follow; break;
                case Shot.Duel: Current = Shot.Chase; _variant = 0; break;
                case Shot.Follow: Current = Shot.Wide; break;
                default: Current = Shot.Follow; break;
            }
        }

        private bool LiveCameraIsBad(Vector3 lens, Vector3 look, float fov, NetworkPlayerCharacter subject)
        {
            if (WallNear(lens, .2f)) return true;
            if (subject == null) return false;
            Look(lens, look, fov, subject, out float los, out float person, out Vector3 view, out _);
            return los < .5f || !InFrame(view) || person >= .75f;
        }

        // The same character from a different angle: the follow gives way to a low hero shot and back; a chase swaps
        // between behind-Diddy and in-front-of-the-runner; a duel to the other half of the exchange.
        private void CoverAnother(float now)
        {
            switch (Current)
            {
                case Shot.Follow: Current = Shot.Wide; break;
                case Shot.Wide: Current = Shot.Follow; break;
                case Shot.Chase: _variant ^= 1; break;
                case Shot.Duel: _variant ^= 1; break;
            }
            Recut(now, true, true);
        }

        public void Tick(float dt, float now)
        {
            Vector3 want, look, subject; Vector3? pivot = null; float fov = 50f, smooth = .14f, lookSmooth = .1f, shake = .35f, aperture = 4f, focal = 50f;
            if (Focus && !Focus.IsSpawned) Focus = null;
            SubjectActor = NearActor = null;
            if (!Focus && Current != Shot.Orbit && Current != Shot.Fixed && Current != Shot.Leak && Current != Shot.Gate && Current != Shot.Hide) Current = Shot.Orbit;
            if (Rigged(Current))
            {
                // Carried or shoved right up against him: lead him from the front; far apart: from behind him again.
                if (Current == Shot.Chase && Diddy)
                {
                    float apart = Flat(Head(Focus) - Head(Diddy)).magnitude;
                    int wanted = apart < 1.2f ? 1 : apart > 11f ? 0 : _variant;
                    if (wanted != _variant && now - ShotStarted > .8f) { _variant = wanted; Recut(now, true); }
                }
                if (MaxHold > 0f && now - ShotStarted > MaxHold) CoverAnother(now);
                // A guest far away is a speck: follow the guest instead.
                if (Current == Shot.Chase && Diddy && now - ShotStarted > .8f && Flat(Head(Focus) - Head(Diddy)).magnitude > 18f) { Current = Shot.Follow; Recut(now, true); }
                if (Current == Shot.Wide) _drift += 7f * dt * _side;
                if (_solve) SolveRig(now, _fresh);
                var L = Compose(_rig, dt);
                want = L.want; look = L.look; subject = L.subjectPoint; pivot = L.pivot; fov = L.fov; smooth = L.smooth; lookSmooth = L.lookSmooth;
                shake = L.shake; aperture = L.aperture; focal = L.focal; SubjectActor = L.subject; NearActor = L.near;
                if (Current == Shot.Chase || Current == Shot.Duel) _lineSeen = now;
            }
            else if (MaxHold > 0f && (Current == Shot.Hide || Current == Shot.Leak || Current == Shot.Gate) && Focus && now - ShotStarted > MaxHold * .8f)
            {
                Current = Shot.Follow; Recut(now, true); return;
            }
            else switch (Current)
            {
                case Shot.Orbit:
                {
                    // Establishing aerial over a place (no lens blur, no shake).
                    _orbitAngle += _orbitSpeed * dt; float a = _orbitAngle * Mathf.Deg2Rad;
                    want = _orbitCentre + new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a)) * _orbitRadius + Vector3.up * _orbitHeight; look = subject = _orbitCentre;
                    fov = 55f; smooth = .05f; lookSmooth = .05f; shake = .12f; aperture = 0f; break;
                }
                case Shot.Card:
                {
                    // Close-up, a little below eye level, pushing in slowly on a front three-quarter.
                    float t = Mathf.Clamp01((now - ShotStarted) / 2.6f);
                    Vector3 h = Head(Focus) - Vector3.up * .06f, face = Flat(Focus.transform.forward).normalized;
                    want = h + Quaternion.Euler(0, 24f * _side, 0) * face * Mathf.Lerp(2.05f, 1.6f, Mathf.SmoothStep(0f, 1f, t)) - Vector3.up * .16f;
                    look = subject = h; pivot = h; fov = 34f; smooth = .05f; lookSmooth = .05f; shake = .18f; aperture = 2f; focal = 85f; SubjectActor = Focus; break;
                }
                case Shot.Hide:
                {
                    Vector3 spot = _anchor != default ? _anchor : Focus.transform.position; Vector3 toward = Diddy ? Flat(Diddy.transform.position - spot) : Vector3.forward;
                    toward = toward.sqrMagnitude > .01f ? toward.normalized : Vector3.forward;
                    want = spot + Right(toward) * _side * 1.9f + toward * .9f + Vector3.up * 1.45f;
                    look = Vector3.Lerp(spot + Vector3.up * 1.1f, Diddy ? Head(Diddy) : spot, .45f); subject = Diddy ? Head(Diddy) : spot; fov = 50f; smooth = .4f; shake = .3f; break;
                }
                case Shot.Leak:
                {
                    // From the booth's open side (where the caller stands), a little off to one side.
                    Vector3 phone = _anchor; var m = MatchStateNetwork.Instance;
                    int tip = m != null && Flat(m.TipLine(0) - phone).sqrMagnitude <= Flat(m.TipLine(1) - phone).sqrMagnitude ? 0 : 1;
                    Vector3 street = m != null ? Quaternion.Euler(0f, m.TipYaw(tip), 0f) * Vector3.forward : new Vector3(0, 0, phone.z > 0 ? -1 : 1);
                    Vector3 side = Vector3.Cross(Vector3.up, street) * _side;
                    want = phone + street * 3.2f + side * 1.6f + Vector3.up * 1.65f; look = subject = phone + Vector3.up * 1.1f + side * .3f; fov = 48f; smooth = .4f; break;
                }
                case Shot.Gate:
                {
                    Vector3 gate = _anchor; Vector3 inward = Flat(Vector3.zero - gate); inward = inward.sqrMagnitude > .01f ? inward.normalized : Vector3.forward;
                    Vector3 side = Vector3.Cross(Vector3.up, inward) * _side;
                    want = gate + inward * 8f + side * 3f + Vector3.up * 2.4f; look = subject = gate + inward * 2f + Vector3.up * 1.4f; fov = 55f; smooth = .5f; break;
                }
                default: // Fixed
                    want = _fixedPos; look = subject = _fixedLook; fov = _fixedFov; smooth = .3f; lookSmooth = .2f; shake = .25f; break;
            }

            Vector3 intended = want;
            if (pivot.HasValue) want = ClearOnly(pivot.Value, want);
            else if (Current != Shot.Orbit) { want = Resolve(look, want); want.y = Mathf.Max(want.y, look.y - 1.1f); }
            if (_snap) { _pos = want; _look = look; _fov = fov; _posVelocity = _lookVelocity = Vector3.zero; _focusDistance = Vector3.Distance(want, subject); _snap = false; }
            else
            {
                _pos = Vector3.SmoothDamp(_pos, want, ref _posVelocity, smooth, 45f, dt);
                _look = Vector3.SmoothDamp(_look, look, ref _lookVelocity, lookSmooth, 60f, dt);
                _fov = Mathf.SmoothDamp(_fov, fov, ref _fovVelocity, .4f, 80f, dt);
            }
            // A smoothed camera can drift into a wall: keep the final position clear too.
            Vector3 finalPos = Current == Shot.Orbit ? _pos : pivot.HasValue ? ClearOnly(pivot.Value, _pos) : Resolve(_look, _pos);
            if (Current != Shot.Orbit && Current != Shot.Card) finalPos = OutOfBodies(finalPos);
            if (Current != Shot.Orbit) finalPos = Unstick(finalPos, pivot);
            // Squeezed in by walls to well under the distance the shot wanted: a shot of someone's shoulder, not the scene.
            _squeezed = pivot.HasValue && Rigged(Current) && Vector3.Distance(finalPos, pivot.Value) < Vector3.Distance(intended, pivot.Value) * .65f - .05f;
            if (_logged != Cuts) { _logged = Cuts; Debug.Log($"[Director] cut {Cuts} {Current}/{_variant} on {(Focus ? Focus.name : "-")}: camera {finalPos:F2} look {_look:F2} fov {_fov:F0}"); }
            Cam.transform.position = finalPos;
            var rotation = Quaternion.LookRotation((_look - finalPos).sqrMagnitude > .001f ? _look - finalPos : Vector3.forward, Vector3.up);
            // Handheld: a slow, small wander (stronger in a chase).
            float n1 = Mathf.PerlinNoise(now * .55f, 3.1f) - .5f, n2 = Mathf.PerlinNoise(7.7f, now * .5f) - .5f, n3 = Mathf.PerlinNoise(now * .35f, 11.3f) - .5f;
            Cam.transform.rotation = rotation * Quaternion.Euler(n1 * 2f * shake, n2 * 2f * shake, n3 * .8f * shake);
            Cam.fieldOfView = _fov;
            if (dt > 0f) SetLens(subject, finalPos, aperture, focal, dt);

            // The live camera has gone bad (a wall, someone stepped in front, the subject ran out of frame): after a moment,
            // cut to a better angle, never slide through the scenery.
            if (dt > 0f && Rigged(Current) && SubjectActor != null)
            {
                if (_squeezed) _badFor += dt * 3f;
                else if (LiveCameraIsBad(finalPos, _look, _fov, SubjectActor)) _badFor += dt; else _badFor = Mathf.Max(0f, _badFor - dt * 2f);
                if (_badFor > .25f && now - ShotStarted > .65f)
                {
                    // Twice in a row the best angle of this kind went bad: this kind of shot does not work here.
                    if (now - _lastFailure < 3f) { if (++_failStreak >= 2) { Escalate(); _failStreak = 0; } } else _failStreak = 1;
                    _lastFailure = now; Recut(now, false);
                }
            }
        }

        private void SetLens(Vector3 subject, Vector3 camera, float aperture, float focal, float dt)
        {
            if (!Lens || aperture <= 0f) { _dof.mode.value = UnityEngine.Rendering.Universal.DepthOfFieldMode.Off; return; }
            // Gaussian background blur, not Bokeh: Bokeh in the club hung the integrated GPU (DXGI device hung) mid-take.
            // A wider "aperture" (smaller number) blurs more and starts closer behind the subject.
            _dof.mode.value = UnityEngine.Rendering.Universal.DepthOfFieldMode.Gaussian;
            float distance = Mathf.Max(.5f, Vector3.Distance(camera, subject));
            _focusDistance = Mathf.SmoothDamp(_focusDistance, distance, ref _focusVelocity, .12f, 60f, dt);
            float open = Mathf.Clamp01((5.6f - aperture) / 3.6f) * (focal >= 70f ? 1f : .85f);
            _dof.gaussianStart.value = _focusDistance + Mathf.Lerp(4f, 1.2f, open) + _focusDistance * .4f;
            _dof.gaussianEnd.value = _dof.gaussianStart.value + Mathf.Lerp(16f, 7f, open);
            _dof.gaussianMaxRadius.value = Mathf.Lerp(.6f, 1.5f, open);
            _dof.highQualitySampling.value = true;
        }

        // Never inside a person. Characters are not walls to the sphere casts and the ambient crowd has no colliders at
        // all, so a close camera on a packed dance floor could end up in someone's hair: a screen of layered transparent
        // hair at 5 cm hung the GPU (DXGI device hung) twice in the club. Push the lens out to a body's width.
        private AmbientNpc[] _crowd;
        private Vector3 OutOfBodies(Vector3 camera)
        {
            const float clearance = .6f;
            _crowd ??= Object.FindObjectsByType<AmbientNpc>(FindObjectsSortMode.None);
            void Push(Vector3 feet)
            {
                if (camera.y < feet.y - .2f || camera.y > feet.y + 2.1f) return;
                Vector3 away = Flat(camera - feet); float d = away.magnitude;
                if (d >= clearance) return;
                away = d > .01f ? away / d : Flat(Cam.transform.position - feet).normalized;
                if (away.sqrMagnitude < .01f) away = Vector3.forward;
                camera = new Vector3(feet.x, camera.y, feet.z) + away * clearance;
            }
            for (int pass = 0; pass < 2; pass++)
            {
                foreach (var a in NetworkPlayerCharacter.MechanicsActors) if (a && a.IsSpawned && a.IsAlive.Value && !a.IsHidden.Value) Push(a.transform.position);
                foreach (var n in _crowd) if (n && n.isActiveAndEnabled) Push(n.transform.position);
            }
            return camera;
        }

        // How far a camera can sit from a head along a line before something solid is in the way (sphere, so it never
        // pokes its nose into a wall); characters do not count.
        private static float Room(Vector3 pivot, Vector3 wanted)
        {
            Vector3 delta = wanted - pivot; float distance = delta.magnitude;
            if (distance < .05f) return distance;
            float nearest = distance;
            foreach (var hit in Physics.SphereCastAll(pivot, .2f, delta / distance, distance, ~0, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider.GetComponentInParent<NetworkPlayerCharacter>() != null) continue;
                nearest = Mathf.Min(nearest, hit.distance);
            }
            // A cast skips whatever it starts inside: a head already against a wall has no room at all.
            var touching = Physics.OverlapSphere(pivot, .16f, ~0, QueryTriggerInteraction.Ignore);
            foreach (var c in touching) if (c.GetComponentInParent<NetworkPlayerCharacter>() == null) return 0f;
            return nearest;
        }

        private static Vector3 ClearOnly(Vector3 pivot, Vector3 wanted)
        {
            Vector3 delta = wanted - pivot; float distance = delta.magnitude;
            if (distance < .05f) return wanted;
            float room = Room(pivot, wanted);
            return room < distance ? pivot + delta / distance * Mathf.Max(.15f, room - .05f) : wanted;
        }

        // Pull the camera in front of the first wall between the thing it is looking at and where it wants to be.
        private Vector3 Resolve(Vector3 focusPoint, Vector3 wanted)
        {
            Vector3 delta = wanted - focusPoint; float distance = delta.magnitude;
            if (distance < .1f) return wanted;
            var hits = Physics.RaycastAll(focusPoint, delta / distance, distance, ~0, QueryTriggerInteraction.Ignore);
            float nearest = distance;
            foreach (var hit in hits)
            {
                if (hit.collider.GetComponentInParent<NetworkPlayerCharacter>() != null) continue;
                if (hit.distance < nearest) nearest = hit.distance;
            }
            return nearest < distance ? focusPoint + delta / distance * Mathf.Max(.8f, nearest - .35f) : wanted;
        }
    }
}
#endif
