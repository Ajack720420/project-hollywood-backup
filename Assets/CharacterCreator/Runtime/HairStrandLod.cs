using UnityEngine;

namespace SlopCreator.Characters
{
    /// <summary>
    /// Distance levels of the GPU strand hair (2026-12-06, <c>work/strand_lod/STATUS.md</c>). A short 3D cut (waves_360) draws 5,500
    /// main strands a head plus flyaways and laid edges, a silk press ~12,800, each as a ribbon of 12-16 segments in four passes; the shader widens a strand to at least ~1.4 px
    /// and lowers its coverage to match (<c>HairStrandPass.hlsl</c>), so on a character a few hundred pixels tall every strand is that
    /// 1.4 px ribbon and each hair pixel is drawn dozens of times. A level draws every <see cref="Level.stride"/>-th strand of the same
    /// groom (strands are laid in random order inside each card / guide, so a stride thins them evenly), with fewer segments along each
    /// and, far away, without the flyaways and laid edges. The groom and its buffers are the same on every level: the ribbon mesh
    /// <see cref="HairStrandRenderer"/> draws changes (shared by everyone with the same counts, like the full one), picked per game
    /// camera right before it renders by how tall the character is on that camera's screen (<see cref="ClothLod.ScreenHeight"/>).
    /// Level 0 is the full ribbon, bit for bit: close-ups (the creator's face and upper-body shots, cutscenes) are unchanged.
    /// The physics (2026-12-06, <c>work/strand_sim/STATUS.md</c>) steps every frame on screen with fewer substeps on the far levels
    /// (<see cref="Level.substeps"/>) and every <see cref="OffScreenSimEvery"/>-th frame when no game camera drew the hair.
    /// </summary>
    public static class HairStrandLod
    {
        /// <summary>The switch. False = every character draws all its strands.</summary>
        public static bool Enabled = true;
        /// <summary>Quality knob: above 1 characters drop to thinner levels sooner (their screen heights are divided by it).</summary>
        public static float Scale = 1f;
        /// <summary>Look-dev and tests: 0 or more puts every strand renderer on that level whatever the camera sees; -1 = by size.</summary>
        public static int Force = -1;
        /// <summary>A level comes back only when the character is this much taller than the limit that dropped it (no flicker).</summary>
        public const float Hysteresis = 1.15f;

        /// <summary>One level: used while the character is shorter than <see cref="below"/> pixels (level 0 has no limit).</summary>
        public struct Level
        {
            /// <summary>Character height on screen (px) under which this level is used.</summary>
            public float below;
            /// <summary>Every stride-th opaque strand is drawn (1 = all).</summary>
            public int stride;
            /// <summary>Share of the strand's segments kept (1 = all; at least 5 stay).</summary>
            public float segments;
            /// <summary>Every blendStride-th flyaway / laid-edge strand is drawn; 0 = none.</summary>
            public int blendStride;
            /// <summary>The strands cast shadows.</summary>
            public bool shadows;
            /// <summary>Coverage of each opaque strand drawn (the shader's _AlphaBoost; 1 = as built), filling in for the dropped strands.
            /// Since every strand covers samples of its own (2026-12-06, work/strand_veil) the strands add up, so dropping half or more of them
            /// lightens long hair: 1.15 / 2.0 / 2.5 on levels 1-3 came closest to every strand (work/strand_veil levels.py: mean |diff| over
            /// seven looks 1.67 -> ~1.45 at the game's level, the curly long hair's level 3 5.95 -> 4.16; higher on level 1 darkened the afro).
            /// (Before that fix, boosting only darkened long hair: strands of the same alpha covered the same samples and never added up.)</summary>
            public float coverage;
            /// <summary>The physics steps every simEvery-th frame (1 = every frame); in between, the last step's hair rides along with the
            /// head (shader <c>_GuideCarry</c>) and the next step catches up with the frames' time (<see cref="HairStrandSim.StepCarried"/>).
            /// 1 on every level: carried, the hair loses its lag behind the head and reads as glued on (work/strand_sim rate3.txt, long
            /// silk press in the probe's motion: swing 79 mm every frame, 26 mm every 2nd, 20 mm every 4th). Off screen only
            /// (<see cref="OffScreenSimEvery"/>).</summary>
            public int simEvery;
            /// <summary>Substeps of each physics step (3 = as built; <see cref="HairStrandSim.Substeps"/>). Fewer keep the swing (silk
            /// press 79 mm: 2 substeps 91, 1 substep 74; the motion calmer, 40 -> 36 / 23 mm a frame) at 74 % / 47 % of the physics.</summary>
            public int substeps;
            /// <summary>Every guideStride-th guide of each kind and side is simulated, the others follow their nearest simulated one
            /// (<see cref="HairStrandSim.GuideStride"/>; 1 = every guide, as built). work/strand_sim guides2.txt, silk press at 1 substep:
            /// swing 74 mm with every guide, 71 every 2nd, 70 every 4th; physics 1.14 -> 0.94 / 0.85 ms; hair in the body less, not more
            /// (the followers get a collision pass of their own: without it the nodes in the body tripled).</summary>
            public int guideStride;
        }

        /// <summary>Substeps of a physics step of a character on <paramref name="level"/> (3 = as built).</summary>
        public static int SubstepsAt(int level)
        {
            if (!Enabled || !SimByLevel) return HairStrandSim.DefaultSubsteps;
            int s = Levels[Mathf.Clamp(level, 0, Levels.Length - 1)].substeps;
            return s <= 0 ? HairStrandSim.DefaultSubsteps : Mathf.Min(s, HairStrandSim.DefaultSubsteps);
        }

        /// <summary>Guide stride of a physics step of a character on <paramref name="level"/> (1 = every guide simulated, as built).</summary>
        public static int GuideStrideAt(int level)
        {
            if (!Enabled || !SimByLevel) return 1;
            return Mathf.Clamp(Levels[Mathf.Clamp(level, 0, Levels.Length - 1)].guideStride, 1, HairStrandSim.MaxGuideStride);
        }

        /// <summary>The physics switch: false = every character's hair physics steps every frame with every substep whatever its level.</summary>
        public static bool SimByLevel = true;
        /// <summary>The physics rate of a character whose hair no camera drew last frame while game cameras were rendering (behind the
        /// camera, out of the frustum): every this many frames.</summary>
        public const int OffScreenSimEvery = 8;

        /// <summary>How many frames apart the hair physics of a character on <paramref name="level"/> steps (1 = every frame);
        /// <paramref name="offScreen"/>: no camera drew it last frame.</summary>
        public static int SimEvery(int level, bool offScreen)
        {
            if (!Enabled || !SimByLevel) return 1;
            int every = Levels[Mathf.Clamp(level, 0, Levels.Length - 1)].simEvery;
            if (offScreen) every = Mathf.Max(every, OffScreenSimEvery);
            return Mathf.Max(1, every);
        }

        /// <summary>The levels, nearest first. Limits set from look-check renders (<c>HairStrandLodShots</c>, work/strand_lod).</summary>
        /// <summary>Hybrid hair (the mesh is the hair, the strands only add flyaways and laid edges) draws no strands on levels whose limit is
        /// this or lower (2026-12-08: six braided men at street distance, ~300 px, paid 4.6 ms of the PC's GPU for flyaways a pixel wide).
        /// 0 = always draw them.</summary>
        public static float HybridDrawsBelow = 450f;

        public static readonly Level[] Levels =
        {
            new Level { below = float.MaxValue, stride = 1, segments = 1f, blendStride = 1, shadows = true, coverage = 1f, simEvery = 1, substeps = 3, guideStride = 1 },
            new Level { below = 900f, stride = 2, segments = 0.75f, blendStride = 1, shadows = true, coverage = 1.15f, simEvery = 1, substeps = 2, guideStride = 1 },
            new Level { below = 450f, stride = 4, segments = 0.5f, blendStride = 2, shadows = true, coverage = 2f, simEvery = 1, substeps = 1, guideStride = 2 },
            new Level { below = 220f, stride = 8, segments = 0.5f, blendStride = 0, shadows = true, coverage = 2.5f, simEvery = 1, substeps = 1, guideStride = 4 },
        };

        /// <summary>The level for a character <paramref name="px"/> pixels tall that is on <paramref name="current"/> now (with
        /// <see cref="Hysteresis"/> on the way back up).</summary>
        public static int Pick(float px, int current)
        {
            int last = Levels.Length - 1;
            if (!Enabled) return 0;
            if (Force >= 0) return Mathf.Min(Force, last);
            px /= Mathf.Max(0.01f, Scale);
            int want = Mathf.Clamp(current, 0, last);
            while (want < last && px < Levels[want + 1].below) want++;
            while (want > 0 && px > Levels[want].below * Hysteresis) want--;
            return want;
        }

        /// <summary>Segments along a strand on a level (never under 5, never more than the full ribbon has).</summary>
        public static int Segments(int full, int level) =>
            level <= 0 ? full : Mathf.Clamp(Mathf.RoundToInt(full * Levels[Mathf.Min(level, Levels.Length - 1)].segments), Mathf.Min(5, full), full);
    }
}
