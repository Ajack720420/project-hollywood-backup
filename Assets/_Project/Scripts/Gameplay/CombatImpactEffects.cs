using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// Short particle bursts for confirmed hits and oil splashes. Presentation only: it is spawned on
    /// every peer from an event the server already decided, and never reads or writes gameplay state.
    /// The particle systems are assembled in code; the starburst art and materials live in
    /// Resources/Vfx (built by Tools > Project Hollywood > Build Combat VFX Materials). If a material
    /// is missing that layer is skipped, so absent art costs the effect and nothing else.
    /// Axe hits bleed (BloodRules): droplets thrown out through the wound and back at the attacker, a red mist, and
    /// splats painted on the scenery around (BloodDecals). With the blood switched off they keep the old sparks.
    /// </summary>
    public static class CombatImpactEffects
    {
        private const string MaterialFolder = "Vfx/";
        private static readonly Dictionary<string, Material> Materials = new Dictionary<string, Material>();

        public static float LifetimeOf(ImpactEffectKind kind)
        {
            switch (kind)
            {
                case ImpactEffectKind.Elimination: return 1.3f;
                case ImpactEffectKind.AxeHit: return BloodDecals.Enabled ? 1.0f : .85f;
                case ImpactEffectKind.OilSplash:
                case ImpactEffectKind.GreaseRepel: return 1.0f;
                default: return .85f;
            }
        }

        /// <summary>Spawns the effect and returns its root, or null when nothing can be shown (headless, missing art).</summary>
        public static GameObject Play(ImpactEffectKind kind, Vector3 position, Vector3 direction)
        {
            if (!Application.isPlaying || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return null;
            direction.y = 0f;
            direction = direction.sqrMagnitude > .0001f ? direction.normalized : Vector3.forward;
            // Sparks leave the wound back toward the attacker, which is also where the camera usually is.
            Vector3 spray = (-direction + Vector3.up * .35f).normalized;

            var root = new GameObject("Impact_" + kind);
            root.transform.position = position;
            bool gore = BloodRules.Bleeds(kind) && BloodDecals.Enabled;
            switch (kind)
            {
                case ImpactEffectKind.AxeHit when gore:
                    Flash(root.transform, "Vfx_FlashRed", 1.1f, .1f);
                    Blood(root.transform, kind, direction);
                    Sparks(root.transform, 5, new Vector2(4f, 8f), spray, 40f, 1.3f, new Vector2(.03f, .06f),
                        Colours(new Color(1f, .95f, .8f), new Color(1f, .6f, .2f), new Color(.5f, .05f, .02f)));
                    break;
                case ImpactEffectKind.Elimination when gore:
                    Flash(root.transform, "Vfx_FlashRed", 1.6f, .14f);
                    Blood(root.transform, kind, direction);
                    Puff(root.transform, 5, new Vector2(.5f, 1f), new Color(.2f, .15f, .15f, .4f), .9f, .16f);
                    break;
                case ImpactEffectKind.AxeHit:
                    Flash(root.transform, "Vfx_FlashRed", 1.7f, .16f);
                    Sparks(root.transform, 16, new Vector2(3.5f, 8f), spray, 50f, 1.3f, new Vector2(.05f, .09f),
                        Colours(new Color(1f, .95f, .75f), new Color(1f, .55f, .15f), new Color(.5f, .05f, .02f)));
                    break;
                case ImpactEffectKind.BatStun:
                    Flash(root.transform, "Vfx_FlashElectric", 2f, .18f);
                    Sparks(root.transform, 14, new Vector2(4f, 9f), spray, 55f, 1.1f, new Vector2(.04f, .08f),
                        Colours(Color.white, new Color(1f, .9f, .3f), new Color(.9f, .55f, .1f)));
                    break;
                case ImpactEffectKind.Elimination:
                    Flash(root.transform, "Vfx_FlashHot", 2.4f, .22f);
                    Sparks(root.transform, 34, new Vector2(4f, 11f), spray, 70f, 1.3f, new Vector2(.05f, .1f),
                        Colours(new Color(1f, .95f, .75f), new Color(1f, .5f, .12f), new Color(.45f, .04f, .02f)));
                    Puff(root.transform, 7, new Vector2(.5f, 1.1f), new Color(.2f, .17f, .17f, .5f), .9f, .14f);
                    break;
                case ImpactEffectKind.OilSplash:
                    Sparks(root.transform, 24, new Vector2(2.5f, 6.5f), Vector3.up, 60f, 2.2f, new Vector2(.05f, .11f),
                        Colours(new Color(1f, .95f, .55f), new Color(.95f, .75f, .2f), new Color(.7f, .45f, .05f)));
                    Puff(root.transform, 4, new Vector2(.35f, .7f), new Color(.95f, .8f, .35f, .28f), .7f, 0f);
                    break;
                // Shop items: each reads differently from the bat/axe/oil it stands in for.
                case ImpactEffectKind.SpatulaSmack: // flat steel slap: a wide, low fan of white-grey flecks and a greasy puff
                    Flash(root.transform, "Vfx_FlashElectric", 1.4f, .14f);
                    Sparks(root.transform, 20, new Vector2(3f, 7f), (spray + Vector3.down * .25f).normalized, 80f, 1.6f, new Vector2(.04f, .07f),
                        Colours(Color.white, new Color(.82f, .84f, .86f), new Color(.45f, .45f, .48f)));
                    Puff(root.transform, 3, new Vector2(.3f, .55f), new Color(.85f, .75f, .45f, .3f), .55f, 0f);
                    break;
                case ImpactEffectKind.GreaseRepel: // the baby oil sheets off: a golden ring flung outward and up
                    Sparks(root.transform, 30, new Vector2(3f, 6f), Vector3.up, 85f, 1.8f, new Vector2(.05f, .1f),
                        Colours(new Color(1f, .92f, .5f), new Color(1f, .7f, .15f), new Color(.75f, .4f, .05f)));
                    Puff(root.transform, 5, new Vector2(.45f, .9f), new Color(1f, .78f, .3f, .3f), .8f, 0f);
                    break;
                case ImpactEffectKind.Splinters: // a barricade chopped or smashed: wood chips flung out and a cloud of dust
                    Droplets(root.transform, "Splinters", 26, new Vector2(2f, 6f), (direction + Vector3.up * .8f).normalized, 70f, new Vector2(.03f, .07f),
                        Colours(new Color(.78f, .6f, .38f), new Color(.6f, .43f, .25f), new Color(.4f, .28f, .16f)));
                    Puff(root.transform, 5, new Vector2(.5f, 1f), new Color(.55f, .48f, .4f, .45f), 1f, 0f);
                    break;
                case ImpactEffectKind.HelmetBlock: // axe glances off the helmet: a cold, tight burst of white-blue sparks
                    Flash(root.transform, "Vfx_FlashElectric", 1.6f, .12f);
                    Sparks(root.transform, 18, new Vector2(5f, 10f), (spray + Vector3.up * .5f).normalized, 35f, 1.2f, new Vector2(.03f, .06f),
                        Colours(Color.white, new Color(.7f, .85f, 1f), new Color(.3f, .45f, .8f)));
                    break;
            }
            foreach (var system in root.GetComponentsInChildren<ParticleSystem>()) system.Play(false);
            Object.Destroy(root, LifetimeOf(kind) + .2f);
            return root;
        }

        // Droplets out through the wound and along the swing, a back-spatter at the attacker, a hanging red mist, then splats
        // on the walls and floor where the spray lands.
        private static void Blood(Transform root, ImpactEffectKind kind, Vector3 direction)
        {
            int droplets = BloodRules.DropletCount(kind);
            bool kill = kind == ImpactEffectKind.Elimination;
            var wet = Colours(new Color(.62f, .03f, .03f), new Color(.42f, .015f, .015f), new Color(.22f, .01f, .01f));
            Droplets(root, "Blood", droplets, new Vector2(2.5f, kill ? 8f : 6.5f), (direction + Vector3.up * .3f).normalized, 38f, new Vector2(.035f, .075f), wet);
            Droplets(root, "Blood", droplets / 3, new Vector2(1.5f, 4f), (-direction + Vector3.up * .6f).normalized, 50f, new Vector2(.03f, .06f), wet);
            Droplets(root, "Blood", kill ? 12 : 6, new Vector2(1f, 3f), (direction + Vector3.up).normalized, 30f, new Vector2(.08f, .14f), wet); // heavy gobs
            Puff(root, kill ? 6 : 4, new Vector2(.35f, kill ? .9f : .65f), new Color(.45f, .02f, .02f, .55f), kill ? 1.1f : .8f, 0f);
            BloodDecals.Splatter(root.position, direction, BloodRules.SplatCount(kind), Random.Range(0, int.MaxValue));
        }

        private static void Droplets(Transform root, string name, int count, Vector2 speed, Vector3 axis, float coneAngle, Vector2 size, Gradient colours)
        {
            var material = LoadMaterial("Vfx_BloodDrop");
            if (material == null || count <= 0) return;
            var system = NewSystem(root, name, material, .9f);
            system.transform.rotation = Quaternion.LookRotation(axis);
            var main = system.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(.45f, .9f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed.x, speed.y);
            main.startSize = new ParticleSystem.MinMaxCurve(size.x, size.y);
            main.gravityModifier = 1.6f; main.maxParticles = count;
            Burst(system, count);
            var shape = system.shape; shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone; shape.angle = coneAngle; shape.radius = .06f;
            var fade = system.colorOverLifetime; fade.enabled = true; fade.color = colours;
            var shrink = system.sizeOverLifetime; shrink.enabled = true;
            shrink.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, .55f)));
            var renderer = system.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Stretch; renderer.velocityScale = .025f; renderer.lengthScale = 1.3f;
        }

        private static Material LoadMaterial(string name)
        {
            if (!Materials.TryGetValue(name, out var material) || material == null)
                Materials[name] = material = Resources.Load<Material>(MaterialFolder + name);
            return material;
        }

        private static ParticleSystem NewSystem(Transform parent, string name, Material material, float duration)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var system = go.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear); // a new system auto-plays; configure it idle
            var main = system.main;
            main.playOnAwake = false; main.loop = false; main.duration = duration;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var emission = system.emission; emission.rateOverTime = 0f;
            var shape = system.shape; shape.enabled = false;
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = false;
            renderer.maxParticleSize = 1f;
            return system;
        }

        private static void Burst(ParticleSystem system, int count) =>
            system.emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });

        private static Gradient Colours(Color first, Color middle, Color last)
        {
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(first, 0f), new GradientColorKey(middle, .35f), new GradientColorKey(last, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(.9f, .5f), new GradientAlphaKey(0f, 1f) });
            return gradient;
        }

        private static void Flash(Transform root, string materialName, float size, float life)
        {
            var material = LoadMaterial(materialName);
            if (material == null) return;
            var system = NewSystem(root, "Flash", material, life);
            var main = system.main;
            main.startLifetime = life; main.startSpeed = 0f; main.startSize = size; main.maxParticles = 1;
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            Burst(system, 1);
            var grow = system.sizeOverLifetime; grow.enabled = true;
            grow.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, .45f), new Keyframe(.3f, 1f), new Keyframe(1f, .9f)));
            var fade = system.colorOverLifetime; fade.enabled = true;
            var alpha = new Gradient();
            alpha.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(.85f, .45f), new GradientAlphaKey(0f, 1f) });
            fade.color = alpha;
        }

        private static void Sparks(Transform root, int count, Vector2 speed, Vector3 axis, float coneAngle, float gravity, Vector2 size, Gradient colours)
        {
            var material = LoadMaterial("Vfx_Spark");
            if (material == null) return;
            var system = NewSystem(root, "Sparks", material, .5f);
            system.transform.rotation = Quaternion.LookRotation(axis);
            var main = system.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(.25f, .5f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed.x, speed.y);
            main.startSize = new ParticleSystem.MinMaxCurve(size.x, size.y);
            main.gravityModifier = gravity; main.maxParticles = count;
            Burst(system, count);
            var shape = system.shape; shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone; shape.angle = coneAngle; shape.radius = .05f;
            var fade = system.colorOverLifetime; fade.enabled = true; fade.color = colours;
            var renderer = system.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Stretch; renderer.velocityScale = .04f; renderer.lengthScale = 1.6f;
        }

        private static void Puff(Transform root, int count, Vector2 size, Color tint, float life, float delay)
        {
            var material = LoadMaterial("Vfx_Puff");
            if (material == null) return;
            var system = NewSystem(root, "Puff", material, life);
            var main = system.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(life * .6f, life);
            main.startSpeed = new ParticleSystem.MinMaxCurve(.2f, .8f);
            main.startSize = new ParticleSystem.MinMaxCurve(size.x, size.y);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.gravityModifier = -.15f; main.maxParticles = count;
            main.startDelay = delay; // let the flash fade first so the smoke does not grey out its core
            Burst(system, count);
            var shape = system.shape; shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere; shape.radius = .15f;
            var grow = system.sizeOverLifetime; grow.enabled = true;
            grow.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, .5f), new Keyframe(1f, 1.4f)));
            var fade = system.colorOverLifetime; fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(tint, 0f), new GradientColorKey(tint, 1f) },
                new[] { new GradientAlphaKey(tint.a, 0f), new GradientAlphaKey(tint.a * .6f, .4f), new GradientAlphaKey(0f, 1f) });
            fade.color = gradient;
        }
    }
}
