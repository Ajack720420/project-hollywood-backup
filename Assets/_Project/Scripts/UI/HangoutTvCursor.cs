using UnityEngine;
using UnityEngine.UI;

namespace ProjectHollywood.UI
{
    /// <summary>
    /// The mouse arrow drawn over the HANGOUT TV's page while a controller drives it (PlayerMenuUI.HangoutTv). Drawn once into a
    /// small sprite (a white arrow with a black outline, so it shows on light and dark pages alike).
    /// </summary>
    public static class HangoutTvCursor
    {
        private static Sprite s_sprite;

        /// <summary>A cursor under <paramref name="parent"/> (the picture): move it by setting its anchors to (u, 1 - v).</summary>
        public static RectTransform Create(Transform parent)
        {
            var go = new GameObject("HangoutTvCursor", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(.5f, .5f);
            rect.pivot = new Vector2(.09f, .94f);   // the arrow's tip
            rect.sizeDelta = new Vector2(36f, 36f);
            rect.anchoredPosition = Vector2.zero;
            var image = go.GetComponent<Image>();
            image.sprite = Arrow();
            image.raycastTarget = false;
            return rect;
        }

        private static Sprite Arrow()
        {
            if (s_sprite != null) return s_sprite;
            const int size = 32;
            // An arrow, tip at the top left (pixel units, y up).
            var poly = new[] { new Vector2(3f, 30f), new Vector2(3f, 5f), new Vector2(9f, 11f), new Vector2(14f, 1f), new Vector2(18f, 3f), new Vector2(13f, 13f), new Vector2(21f, 13f) };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    var p = new Vector2(x + .5f, y + .5f);
                    bool inside = false; float edge = float.MaxValue;
                    for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
                    {
                        var a = poly[i]; var b = poly[j];
                        if (a.y > p.y != b.y > p.y && p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y) + a.x) inside = !inside;
                        var ab = b - a; float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
                        edge = Mathf.Min(edge, Vector2.Distance(p, a + ab * t));
                    }
                    pixels[y * size + x] = inside ? new Color32(255, 255, 255, 255) : edge < 1.7f ? new Color32(0, 0, 0, 255) : new Color32(0, 0, 0, 0);
                    if (inside && edge < 1.2f) pixels[y * size + x] = new Color32(40, 40, 40, 255);
                }
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, name = "Hangout TV cursor" };
            texture.SetPixels32(pixels); texture.Apply(false);
            s_sprite = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(.09f, .94f), 100f);
            return s_sprite;
        }
    }
}
