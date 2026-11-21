using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectHollywood.Gameplay
{
    /// <summary>Keeps saved and runtime lettering on the same depth-tested font atlas.</summary>
    [ExecuteAlways, RequireComponent(typeof(TextMesh))]
    public sealed class WorldSignTypography : MonoBehaviour
    {
        private void OnEnable()
        {
            var text = GetComponent<TextMesh>();
            if (text.font == null) return;
            text.font.RequestCharactersInTexture(text.text, text.fontSize, text.fontStyle);
            GetComponent<MeshRenderer>().sharedMaterial = WorldTypography.MaterialFor(text.font);
        }
    }

    public static class WorldTypography
    {
        private static readonly Dictionary<Font, Material> Materials = new Dictionary<Font, Material>();
        private static bool _bound;

        public static Font Face(string context, string text)
        {
            string key = (context + " " + text).ToLowerInvariant();
            bool estate = text.Length <= 48 && !text.Contains("\n") && (key.Contains("estate") || key.Contains("chateau") || key.Contains("lodge") || key.Contains("concierge") || key.Contains("wine") || key.Contains("maison") || key.Contains("cristal lake") || key.Contains("vuitton") || key.Contains("chanel"));
            string name = estate ? "HollywoodEstate-Bold" : text.Length > 70 || text.Contains("\n") ? "Barlow-Medium" : "BarlowCondensed-SemiBold";
            return Resources.Load<Font>("WorldTypography/" + name);
        }

        public static Material MaterialFor(Font font)
        {
            if (!_bound) { Font.textureRebuilt += RefreshAtlas; _bound = true; }
            if (!Materials.TryGetValue(font, out var material) || material == null)
            {
                string key = font.name.Contains("Estate") ? "Estate" : font.name.Contains("Condensed") ? "Condensed" : "Label";
                material = Resources.Load<Material>("WorldTypography/Sign" + key);
                if (material == null) material = new Material(Shader.Find("ProjectHollywood/World sign text")) { name = "World lettering " + key };
                Materials[font] = material;
            }
            material.mainTexture = font.material.mainTexture;
            material.color = Color.white;
            return material;
        }

        private static void RefreshAtlas(Font font)
        {
            if (Materials.TryGetValue(font, out var material) && material != null) material.mainTexture = font.material.mainTexture;
        }

        public static void Apply(TextMesh text)
        {
            if (text == null || string.IsNullOrWhiteSpace(text.text)) return;
            string context = "";
            for (var p = text.transform; p != null; p = p.parent)
            {
                // These lockups have individually fitted type and should survive a general font refresh.
                if (p.name.StartsWith("Landmark identity: ")) return;
                context += "/" + p.name;
            }
            var font = Face(context, text.text);
            if (font == null) return;
            var renderer = text.GetComponent<MeshRenderer>();
            var before = renderer.localBounds.size;
            text.font = font; text.fontSize = 96; text.fontStyle = FontStyle.Normal;
            font.RequestCharactersInTexture(text.text, 96, FontStyle.Normal);
            renderer.sharedMaterial = MaterialFor(font);
            var after = renderer.localBounds.size;
            if (before.x > .0001f && before.y > .0001f && after.x > .0001f && after.y > .0001f)
                text.characterSize *= Mathf.Min(before.x / after.x, before.y / after.y);
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            if (!text.GetComponent<WorldSignTypography>()) text.gameObject.AddComponent<WorldSignTypography>();
        }
    }
}
