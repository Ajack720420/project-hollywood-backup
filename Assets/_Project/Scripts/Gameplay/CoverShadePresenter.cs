using System.Collections.Generic;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// On Diddy's screen only: a guest crouched in cover (StealthRules) sinks into the shadows — their body is drawn dark,
    /// fading in and out as they settle or move — unless he is right on top of them. Everyone else sees them as normal.
    /// Presentation only; it tints through a property block and puts each renderer's own colour back afterwards.
    /// </summary>
    [DefaultExecutionOrder(220)]
    public sealed class CoverShadePresenter : MonoBehaviour
    {
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly int LegacyColor = Shader.PropertyToID("_Color");

        private sealed class Shade
        {
            public float weight;
            public Renderer[] renderers;
            public Color[] colors;
            public GameObject root;
        }

        private readonly Dictionary<NetworkPlayerCharacter, Shade> _shades = new Dictionary<NetworkPlayerCharacter, Shade>();
        private readonly List<NetworkPlayerCharacter> _gone = new List<NetworkPlayerCharacter>();
        private MaterialPropertyBlock _block;

        private void LateUpdate()
        {
            var local = NetworkPlayerCharacter.LocalPlayer;
            bool diddyView = local != null && local.IsSpawned && local.Role.Value == PlayerRole.Hunter;
            float dt = Time.deltaTime;
            foreach (var guest in NetworkPlayerCharacter.MechanicsActors)
            {
                if (guest == null || !guest.IsSpawned || guest.Role.Value != PlayerRole.Survivor || !guest.survivorVisualRoot) continue;
                bool shaded = diddyView && guest.InCover.Value && guest.IsAlive.Value &&
                    Vector3.Distance(local.transform.position, guest.transform.position) > StealthRules.CoverAlwaysSeen;
                if (!_shades.TryGetValue(guest, out var shade))
                {
                    if (!shaded) continue;
                    _shades[guest] = shade = new Shade();
                }
                shade.weight = Mathf.MoveTowards(shade.weight, shaded ? 1f : 0f, dt / (shaded ? .35f : .2f));
                Apply(guest, shade);
            }
            _gone.Clear();
            foreach (var pair in _shades) if (pair.Key == null || pair.Value.weight <= 0f) _gone.Add(pair.Key);
            foreach (var guest in _gone) { if (_shades.TryGetValue(guest, out var done)) Clear(done); _shades.Remove(guest); }
        }

        private void Apply(NetworkPlayerCharacter guest, Shade shade)
        {
            // The body (or the character's look) changed: find the renderers and their own colours again.
            if (shade.renderers == null || shade.root != guest.survivorVisualRoot || shade.renderers.Length == 0 || !shade.renderers[0])
            {
                shade.root = guest.survivorVisualRoot;
                shade.renderers = shade.root.GetComponentsInChildren<Renderer>(true);
                shade.colors = new Color[shade.renderers.Length];
                for (int i = 0; i < shade.renderers.Length; i++)
                {
                    var material = shade.renderers[i] ? shade.renderers[i].sharedMaterial : null;
                    shade.colors[i] = material == null ? Color.white : material.HasProperty(BaseColor) ? material.GetColor(BaseColor)
                        : material.HasProperty(LegacyColor) ? material.GetColor(LegacyColor) : Color.white;
                }
            }
            _block ??= new MaterialPropertyBlock();
            float dark = Mathf.Lerp(1f, StealthRules.CoverShade, Mathf.SmoothStep(0f, 1f, shade.weight));
            for (int i = 0; i < shade.renderers.Length; i++)
            {
                var r = shade.renderers[i];
                if (!r) continue;
                Color own = shade.colors[i];
                Color tint = new Color(own.r * dark, own.g * dark, own.b * dark, own.a);
                r.GetPropertyBlock(_block);
                _block.SetColor(BaseColor, tint);
                _block.SetColor(LegacyColor, tint);
                r.SetPropertyBlock(_block);
            }
        }

        // Fully shaded back out: drop the override, so the body batches with the SRP Batcher again (a renderer carrying a
        // property block can't). Nothing else puts a block on a guest's body.
        private static void Clear(Shade shade)
        {
            if (shade.renderers == null) return;
            foreach (var r in shade.renderers) if (r) r.SetPropertyBlock(null);
        }

        private void OnDestroy()
        {
            foreach (var pair in _shades) Clear(pair.Value);
        }
    }
}
