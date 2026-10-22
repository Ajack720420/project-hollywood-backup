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

        public ShowcaseEncoder(string outFile, int width, int height, int fps)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outFile)));
            var info = new ProcessStartInfo(Ffmpeg,
                $"-y -loglevel error -f rawvideo -pix_fmt rgb24 -s {width}x{height} -r {fps} -i - -vf vflip " +
                $"-c:v libx264 -preset veryfast -crf 16 -pix_fmt yuv420p -movflags +faststart \"{Path.GetFullPath(outFile)}\"")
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
        public void Add(float t, string type, bool loud = true) => _lines.Add(string.Format(CultureInfo.InvariantCulture, "{0:F3},{1},{2}", t, type, loud ? 1 : 0));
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

    /// <summary>The camera: picks a shot for a focus character and flies to it, with cuts between shots.</summary>
    sealed class ShowcaseDirector
    {
        public enum Shot { Orbit, Card, Chase, Duel, Hide, Leak, Gate, Follow, Wide }
        public readonly Camera Cam;
        public NetworkPlayerCharacter Focus, Diddy;
        public Shot Current;
        public float ShotStarted;
        private readonly System.Random _rng = new System.Random(11);
        private Vector3 _pos, _posVelocity, _look, _lookVelocity;
        private float _fov = 60f, _fovVelocity, _side = 1f, _orbitAngle, _orbitSpeed, _orbitRadius = 40f, _orbitHeight = 30f;
        private Vector3 _orbitCentre, _anchor;
        private Vector3 _heading = Vector3.forward;
        private bool _snap = true;
        public int Cuts;

        public ShowcaseDirector(Camera cam) { Cam = cam; }

        private static Vector3 Flat(Vector3 v) { v.y = 0; return v; }
        private static Vector3 Chest(NetworkPlayerCharacter c) => c.transform.position + Vector3.up * 1.25f;

        public void Cut(Shot shot, NetworkPlayerCharacter focus, float now, Vector3 anchor = default)
        {
            Current = shot; Focus = focus; ShotStarted = now; _anchor = anchor; _snap = true; Cuts++;
            _side = _rng.Next(2) == 0 ? -1f : 1f;
            if (shot == Shot.Orbit || shot == Shot.Card || shot == Shot.Wide) _orbitAngle = (float)_rng.NextDouble() * 360f;
        }

        public void Orbit(Vector3 centre, float radius, float height, float degreesPerSecond, float now)
        {
            _orbitCentre = centre; _orbitRadius = radius; _orbitHeight = height; _orbitSpeed = degreesPerSecond; Cut(Shot.Orbit, null, now);
        }

        public void Tick(float dt, float now)
        {
            Vector3 want, look; float fov = 58f, smooth = .35f, lookSmooth = .22f;
            switch (Current)
            {
                case Shot.Orbit:
                {
                    _orbitAngle += _orbitSpeed * dt; float a = _orbitAngle * Mathf.Deg2Rad;
                    want = _orbitCentre + new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a)) * _orbitRadius + Vector3.up * _orbitHeight; look = _orbitCentre; fov = 55f; smooth = .05f; lookSmooth = .05f; break;
                }
                case Shot.Card:
                {
                    // Front three-quarter on the face, drifting slowly round.
                    float drift = (now - ShotStarted) * 6f * _side; Vector3 c = Focus ? Chest(Focus) + Vector3.up * .15f : Vector3.zero;
                    Vector3 face = Focus ? Flat(Focus.transform.forward).normalized : Vector3.forward;
                    want = c + Quaternion.Euler(0, 28f * _side + drift, 0) * face * 2.9f + Vector3.up * .05f;
                    look = c; fov = 40f; smooth = .05f; lookSmooth = .05f; break;
                }
                case Shot.Chase:
                {
                    Vector3 f = Chest(Focus), d = Diddy ? Chest(Diddy) : f + Vector3.forward * 6f; Vector3 axis = Flat(d - f); float sep = Mathf.Clamp(axis.magnitude, 3f, 22f);
                    axis = axis.sqrMagnitude > .01f ? axis.normalized : Vector3.forward; Vector3 side = Vector3.Cross(Vector3.up, axis) * _side; Vector3 mid = (f + d) * .5f;
                    want = mid + side * (4.6f + sep * .38f) - axis * 1.2f + Vector3.up * (1.5f + sep * .07f); look = mid - Vector3.up * .15f; fov = 56f; smooth = .3f; break;
                }
                case Shot.Duel:
                {
                    Vector3 f = Chest(Focus), d = Diddy ? Chest(Diddy) : f + Vector3.forward * 3f; Vector3 axis = Flat(d - f); axis = axis.sqrMagnitude > .01f ? axis.normalized : Vector3.forward;
                    Vector3 side = Vector3.Cross(Vector3.up, axis) * _side; Vector3 mid = (f + d) * .5f;
                    want = mid + side * 3.7f - axis * .4f + Vector3.down * .25f; look = mid + Vector3.up * .1f; fov = 46f; smooth = .22f; break;
                }
                case Shot.Hide:
                {
                    Vector3 spot = _anchor != default ? _anchor : Focus.transform.position; Vector3 toward = Diddy ? Flat(Diddy.transform.position - spot) : Vector3.forward;
                    toward = toward.sqrMagnitude > .01f ? toward.normalized : Vector3.forward; Vector3 side = Vector3.Cross(Vector3.up, toward) * _side;
                    want = spot + side * 3.3f + toward * 1.2f + Vector3.up * 1.5f; look = Vector3.Lerp(spot, Diddy ? Diddy.transform.position : spot, .3f) + Vector3.up * 1.1f; fov = 52f; smooth = .5f; break;
                }
                case Shot.Leak:
                {
                    // From the booth's open side (where the caller stands), a little off to one side.
                    Vector3 phone = _anchor; var m = MatchStateNetwork.Instance;
                    int tip = m != null && Flat(m.TipLine(0) - phone).sqrMagnitude <= Flat(m.TipLine(1) - phone).sqrMagnitude ? 0 : 1;
                    Vector3 street = m != null ? Quaternion.Euler(0f, m.TipYaw(tip), 0f) * Vector3.forward : new Vector3(0, 0, phone.z > 0 ? -1 : 1);
                    Vector3 side = Vector3.Cross(Vector3.up, street) * _side;
                    want = phone + street * 5.2f + side * 2.6f + Vector3.up * 1.9f; look = phone + Vector3.up * 1.1f + side * .4f; fov = 50f; smooth = .5f; break;
                }
                case Shot.Gate:
                {
                    Vector3 gate = _anchor; Vector3 inward = Flat(Vector3.zero - gate); inward = inward.sqrMagnitude > .01f ? inward.normalized : Vector3.forward;
                    Vector3 side = Vector3.Cross(Vector3.up, inward) * _side;
                    want = gate + inward * 12f + side * 4f + Vector3.up * 4.8f; look = gate + inward * 3f + Vector3.up * 1.4f; fov = 58f; smooth = .6f; break;
                }
                case Shot.Wide:
                {
                    _orbitAngle += 5f * dt; Vector3 f = Focus ? Chest(Focus) : _orbitCentre; float a = _orbitAngle * Mathf.Deg2Rad;
                    want = f + new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a)) * 13f + Vector3.up * 8.5f; look = f; fov = 52f; smooth = .8f; break;
                }
                default: // Follow
                {
                    Vector3 f = Chest(Focus); Vector3 v = Focus ? Flat(Focus.transform.forward) : Vector3.forward;
                    _heading = Vector3.Slerp(_heading, v.sqrMagnitude > .01f ? v.normalized : _heading, 1f - Mathf.Exp(-2.5f * dt));
                    want = f - _heading * 6f + Vector3.up * 3.1f + Vector3.Cross(Vector3.up, _heading) * .8f * _side; look = f + _heading * 3f + Vector3.down * .3f; fov = 60f; smooth = .45f; break;
                }
            }
            if (Current != Shot.Orbit) { want = Resolve(look, want); want.y = Mathf.Max(want.y, look.y - 1.1f); }
            if (_snap) { _pos = want; _look = look; _fov = fov; _posVelocity = _lookVelocity = Vector3.zero; _snap = false; }
            else
            {
                _pos = Vector3.SmoothDamp(_pos, want, ref _posVelocity, smooth, 45f, dt);
                _look = Vector3.SmoothDamp(_look, look, ref _lookVelocity, lookSmooth, 60f, dt);
                _fov = Mathf.SmoothDamp(_fov, fov, ref _fovVelocity, .4f, 80f, dt);
            }
            // A smoothed camera can drift into a wall: keep the final position clear too.
            Vector3 finalPos = Current == Shot.Orbit ? _pos : Resolve(_look, _pos);
            Cam.transform.position = finalPos;
            Cam.transform.rotation = Quaternion.LookRotation((_look - finalPos).sqrMagnitude > .001f ? _look - finalPos : Vector3.forward, Vector3.up);
            Cam.fieldOfView = _fov;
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
