using System.Collections.Generic;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectHollywood.UI
{
    // The pause menu's CONTROLLER page: a drawing of the pad with every button labelled for the side you're on (ControllerMapRules).
    public sealed partial class PlayerMenuUI
    {
        // The pad sits in the middle of the page, in this part of it (x0, y0, x1, y1 of the map's own rect).
        private const float PadX0 = .29f, PadY0 = .2f, PadX1 = .71f, PadY1 = .8f;
        // How much narrower a circle has to be drawn across than up, for the page's shape.
        private const float RoundX = .68f;

        private static Vector2 OnPad(float u, float v) => new Vector2(Mathf.Lerp(PadX0, PadX1, u), Mathf.Lerp(PadY0, PadY1, v));

        private static Vector2 ControlAt(PadControl control)
        {
            switch (control)
            {
                case PadControl.L2: return OnPad(.2f, .95f);
                case PadControl.L1: return OnPad(.2f, .82f);
                case PadControl.R2: return OnPad(.8f, .95f);
                case PadControl.R1: return OnPad(.8f, .82f);
                case PadControl.DPad: return OnPad(.2f, .54f);
                case PadControl.LeftStick: return OnPad(.36f, .38f);
                case PadControl.RightStick: return OnPad(.64f, .38f);
                case PadControl.North: return OnPad(.8f, .615f);
                case PadControl.South: return OnPad(.8f, .465f);
                case PadControl.West: return OnPad(.8f - .075f * RoundX, .54f);
                case PadControl.East: return OnPad(.8f + .075f * RoundX, .54f);
                case PadControl.Share: return OnPad(.33f, .72f);
                case PadControl.Options: return OnPad(.67f, .72f);
                default: return OnPad(.5f, .5f);
            }
        }

        private void ShowControllerMap()
        {
            Build("CONTROLLER", Page.ControllerMap);
            var match = MatchStateNetwork.Instance;
            bool inMatch = match != null && match.IsSpawned && match.Phase.Value == MatchPhase.Playing && NetworkPlayerCharacter.LocalPlayer != null && NetworkPlayerCharacter.LocalPlayer.IsSpawned;
            bool diddy = HangoutLive ? false : inMatch ? LocalIsDiddy : _guideDiddy;
            var map = new GameObject("Controller map", typeof(RectTransform)).GetComponent<RectTransform>();
            map.SetParent(_panel, false);
            map.anchorMin = new Vector2(.02f, .165f); map.anchorMax = new Vector2(.98f, .895f);
            map.offsetMin = map.offsetMax = Vector2.zero;
            DrawControllerMap(map, diddy);
            // A hangout has no Diddy: its buttons are a guest's, and the things only it has get a line.
            if (HangoutLive)
            {
                diddy = false;
                var extra = Label($"AT A HANGOUT: [{GameControls.PadName(PadLayout.Wheel)}] changes gun · [{GameControls.PadName(PadLayout.Swing)}] slaps · [{GameControls.PadName(PadLayout.Use)}] gets in a car · in a car [{GameControls.PadName(PadLayout.Fire)}] gas, [{GameControls.PadName(PadLayout.Focus)}] reverse, [{GameControls.PadName(PadLayout.Item)}] horn, [{GameControls.PadName(PadLayout.Right)}] radio",
                    .28f, .065f, .955f, .15f, 13);
                extra.alignment = TextAnchor.MiddleLeft;
            }
            else if (!inMatch)
            {
                Button flip = null;
                flip = Button("ControllerMapSideButton", diddy ? "SHOWING DIDDY · SWITCH" : "SHOWING GUEST · SWITCH", .3f, .065f, .7f, .15f, () =>
                {
                    _guideDiddy = !_guideDiddy;
                    ShowControllerMap();
                });
            }
            Button("ControllerMapBackButton", "BACK", .045f, .065f, .26f, .15f, Back);
            Finish("ControllerMapBackButton");
        }

        private void DrawControllerMap(RectTransform map, bool diddy)
        {
            bool playStation = GameControls.PlayStation || !GameControls.UsingController;
            var body = HudKit.Fill(HudKit.Make<HudStrokes>(map, "Pad outline"));
            body.thickness = 2.2f; body.color = HudKit.Paper;
            body.Draw(PadStrokes(playStation));
            var leads = new List<Vector2[]>();
            Column(map, ControllerMapRules.Left(diddy), true, playStation, leads);
            Column(map, ControllerMapRules.Right(diddy), false, playStation, leads);
            var lines = HudKit.Fill(HudKit.Make<HudStrokes>(map, "Leader lines"));
            lines.thickness = 1.2f; lines.color = new Color(HudKit.Gold.r, HudKit.Gold.g, HudKit.Gold.b, .5f);
            lines.Draw(leads.ToArray());
            lines.transform.SetSiblingIndex(0);
        }

        private void Column(RectTransform map, PadLine[] column, bool left, bool playStation, List<Vector2[]> leads)
        {
            const float top = 1f, bottom = 0f, x0Left = 0f, x1Left = .265f, x0Right = .735f, x1Right = 1f;
            float height = (top - bottom) / column.Length;
            for (int i = 0; i < column.Length; i++)
            {
                float y1 = top - i * height, y0 = y1 - height;
                var text = UiFactory.CreateText(map, "Pad " + column[i].control, "", 14,
                    left ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft, HudKit.Paper,
                    new Vector2(left ? x0Left : x0Right, y0), new Vector2(left ? x1Left : x1Right, y1), Vector2.zero, Vector2.zero);
                text.raycastTarget = false;
                text.horizontalOverflow = HorizontalWrapMode.Wrap;
                text.resizeTextForBestFit = true; text.resizeTextMinSize = 9; text.resizeTextMaxSize = 14;
                text.text = $"<color=#E6C27A><b>{ControllerMapRules.Name(column[i].control, playStation)}</b></color>\n{column[i].action}";
                float x = left ? x1Left + .004f : x0Right - .004f, y = (y0 + y1) * .5f;
                leads.Add(new[] { new Vector2(x, y), ControlAt(column[i].control) });
            }
        }

        private static Vector2[] Circle(float u, float v, float radius, int steps = 18)
        {
            var points = new Vector2[steps + 1];
            for (int i = 0; i <= steps; i++)
            {
                float a = i * Mathf.PI * 2f / steps;
                points[i] = OnPad(u + Mathf.Cos(a) * radius * RoundX, v + Mathf.Sin(a) * radius);
            }
            return points;
        }

        private static Vector2[] Loop(params float[] uv)
        {
            var points = new Vector2[uv.Length / 2 + 1];
            for (int i = 0; i < uv.Length / 2; i++) points[i] = OnPad(uv[i * 2], uv[i * 2 + 1]);
            points[points.Length - 1] = points[0];
            return points;
        }

        // A controller drawn in lines: body with its grips, triggers and bumpers, touchpad, D-pad, face buttons and sticks.
        private static Vector2[][] PadStrokes(bool playStation)
        {
            var strokes = new List<Vector2[]>();
            float[] half = { .5f, .78f, .24f, .78f, .15f, .76f, .09f, .66f, .05f, .46f, .03f, .24f, .06f, .07f, .13f, .02f, .2f, .06f, .27f, .22f, .34f, .3f, .5f, .3f };
            int count = half.Length / 2;
            var outline = new Vector2[count * 2 - 1];
            for (int i = 0; i < count; i++)
            {
                outline[i] = OnPad(half[i * 2], half[i * 2 + 1]);
                outline[outline.Length - 1 - i] = OnPad(1f - half[i * 2], half[i * 2 + 1]);
            }
            strokes.Add(outline);
            foreach (float mirror in new[] { 0f, 1f })
            {
                float U(float u) => mirror > .5f ? 1f - u : u;
                strokes.Add(Loop(U(.13f), .86f, U(.27f), .86f, U(.25f), .99f, U(.15f), .99f));
                strokes.Add(Loop(U(.12f), .79f, U(.28f), .79f, U(.28f), .85f, U(.12f), .85f));
            }
            strokes.Add(Loop(.38f, .56f, .62f, .56f, .62f, .78f, .38f, .78f));
            // The D-pad: a plus.
            const float cu = .2f, cv = .54f, arm = .058f, wide = .024f;
            float au = arm * RoundX, wu = wide * RoundX;
            strokes.Add(Loop(cu - wu, cv + arm, cu + wu, cv + arm, cu + wu, cv + wide, cu + au, cv + wide, cu + au, cv - wide, cu + wu, cv - wide,
                cu + wu, cv - arm, cu - wu, cv - arm, cu - wu, cv - wide, cu - au, cv - wide, cu - au, cv + wide, cu - wu, cv + wide));
            // Face buttons with their marks.
            const float fu = .8f, fv = .54f, gap = .075f, r = .037f;
            float gu = gap * RoundX;
            strokes.Add(Circle(fu, fv + gap, r)); strokes.Add(Circle(fu, fv - gap, r)); strokes.Add(Circle(fu - gu, fv, r)); strokes.Add(Circle(fu + gu, fv, r));
            if (playStation)
            {
                const float g = .018f;
                float gx = g * RoundX;
                strokes.Add(Loop(fu - gx, fv + gap - g * .7f, fu + gx, fv + gap - g * .7f, fu, fv + gap + g));                              // triangle
                strokes.Add(new[] { OnPad(fu - gx, fv - gap - g), OnPad(fu + gx, fv - gap + g) });                                          // cross
                strokes.Add(new[] { OnPad(fu - gx, fv - gap + g), OnPad(fu + gx, fv - gap - g) });
                strokes.Add(Loop(fu - gu - gx, fv - g, fu - gu + gx, fv - g, fu - gu + gx, fv + g, fu - gu - gx, fv + g));                  // square
                strokes.Add(Circle(fu + gu, fv, g, 12));                                                                                    // circle
            }
            foreach (float u in new[] { .36f, .64f })
            {
                strokes.Add(Circle(u, .38f, .075f));
                strokes.Add(Circle(u, .38f, .04f, 14));
            }
            strokes.Add(Loop(.315f, .7f, .345f, .7f, .345f, .745f, .315f, .745f));
            strokes.Add(Loop(.655f, .7f, .685f, .7f, .685f, .745f, .655f, .745f));
            return strokes.ToArray();
        }
    }
}
