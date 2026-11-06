using System.Collections.Generic;
using ProjectHollywood.Gameplay;
using UnityEngine;

namespace ProjectHollywood.UI
{
    /// <summary>
    /// A controller button's own mark as line art for HudStrokes (the rect's 0..1 space): PlayStation's four shapes in their colours,
    /// and the D-pad with the arm that matters. Xbox's letters stay type, in their colours. Built once; the ticket HUD asks every frame.
    /// </summary>
    public static class PadGlyphs
    {
        private static readonly Color Green = new Color(.42f, .86f, .6f), Red = new Color(.98f, .42f, .42f), Blue = new Color(.47f, .68f, 1f), Pink = new Color(.96f, .55f, .8f), Yellow = new Color(.98f, .84f, .36f);

        private static Vector2[] Ring(int sides, float radius = .46f, float turn = 0f)
        {
            var points = new Vector2[sides + 1];
            for (int i = 0; i <= sides; i++)
            {
                float a = (turn + i / (float)sides) * Mathf.PI * 2f;
                points[i] = new Vector2(.5f + Mathf.Sin(a) * radius, .5f + Mathf.Cos(a) * radius);
            }
            return points;
        }

        private static readonly Vector2[][] Triangle = { Ring(3) };
        private static readonly Vector2[][] Circle = { Ring(16) };
        private static readonly Vector2[][] Square = { Ring(4, .5f, .125f) };
        private static readonly Vector2[][] Cross = { new[] { new Vector2(.1f, .1f), new Vector2(.9f, .9f) }, new[] { new Vector2(.1f, .9f), new Vector2(.9f, .1f) } };

        private static Vector2[][] Dpad(PadDir dir)
        {
            const float w = .17f, n = .02f, f = .98f;
            var plus = new[]
            {
                new Vector2(.5f - w, f), new Vector2(.5f + w, f), new Vector2(.5f + w, .5f + w), new Vector2(f, .5f + w), new Vector2(f, .5f - w), new Vector2(.5f + w, .5f - w),
                new Vector2(.5f + w, n), new Vector2(.5f - w, n), new Vector2(.5f - w, .5f - w), new Vector2(n, .5f - w), new Vector2(n, .5f + w), new Vector2(.5f - w, .5f + w), new Vector2(.5f - w, f)
            };
            Vector2 a = dir switch { PadDir.Up => new Vector2(.5f, .95f), PadDir.Down => new Vector2(.5f, .05f), PadDir.Left => new Vector2(.05f, .5f), _ => new Vector2(.95f, .5f) };
            return new[] { plus, new[] { new Vector2(.5f, .5f), a } };
        }

        private static readonly Dictionary<string, (Vector2[][] strokes, Color colour)> Labels = new Dictionary<string, (Vector2[][], Color)>
        {
            { PadLayout.Name(new PadBinding(PadControl.North), true), (Triangle, Green) }, { PadLayout.Name(new PadBinding(PadControl.East), true), (Circle, Red) },
            { PadLayout.Name(new PadBinding(PadControl.South), true), (Cross, Blue) }, { PadLayout.Name(new PadBinding(PadControl.West), true), (Square, Pink) },
            { PadLayout.Ticket(PadLayout.Vision, true), (Dpad(PadDir.Up), HudKit.Gold) }, { PadLayout.Ticket(PadLayout.Down, true), (Dpad(PadDir.Down), HudKit.Gold) },
            { PadLayout.Ticket(PadLayout.Left, true), (Dpad(PadDir.Left), HudKit.Gold) }, { PadLayout.Ticket(PadLayout.Right, true), (Dpad(PadDir.Right), HudKit.Gold) },
        };

        /// <summary>The mark for a prompt's button name, or null for one that stays type ("R2", "A").</summary>
        public static Vector2[][] ForLabel(string label, out Color colour)
        {
            if (label != null && Labels.TryGetValue(label, out var found)) { colour = found.colour; return found.strokes; }
            colour = HudKit.Gold;
            return null;
        }

        /// <summary>Xbox's letters in their buttons' colours.</summary>
        public static bool LetterColour(string label, out Color colour)
        {
            switch (label)
            {
                case "A": colour = Green; return true;
                case "B": colour = Red; return true;
                case "X": colour = Blue; return true;
                case "Y": colour = Yellow; return true;
                default: colour = HudKit.Gold; return false;
            }
        }
    }
}
