using UnityEngine;

namespace ProjectHollywood.Editor
{
    /// <summary>What a renderer does in the occlusion bake.</summary>
    public enum OcclusionRole
    {
        /// <summary>Moves at runtime: culled by its live bounds against the baked walls, never baked itself.</summary>
        Neither,
        /// <summary>Static and hidden by walls, but hides nothing (see-through, small, or switched off at times).</summary>
        Occludee,
        /// <summary>Static and solid: hides what's behind it, and is hidden itself.</summary>
        Occluder,
    }

    /// <summary>Why a renderer got its role (the bake report counts these).</summary>
    public enum OcclusionReason { Moves, Hidden, SeeThrough, Small, Solid }

    /// <summary>
    /// The occlusion bake's rules (OcclusionCullingBake), kept free of the editor so the headless tests can check them.
    /// A wrongly baked occluder shows up as a hole in the world: a door leaf baked shut keeps hiding the room behind it
    /// once it swings open, glass hides what's behind the window, and a fence piece the receipt mode hides keeps hiding
    /// the road through the opened gate. So anything that moves stays out of the bake, and anything see-through, small or
    /// switched off at times is hidden by walls but hides nothing.
    /// </summary>
    public static class OcclusionBakeRules
    {
        /// <summary>Unity's render queue where alpha-tested (cutout) materials start; from there on, you can see through.</summary>
        public const int SeeThroughQueue = 2450;

        /// <summary>An occluder needs a face at least this big both ways (metres): thin trim and props hide too little.</summary>
        public const float SmallestFace = 1f;

        /// <summary>The view volume reaches this far past the walkable area (metres), for the orbit camera.</summary>
        public const float ViewMargin = 4f;

        /// <summary>...and this high above the highest walkable floor (metres).</summary>
        public const float ViewHeight = 8f;

        public static bool SeeThrough(int renderQueue) => renderQueue >= SeeThroughQueue;

        /// <summary>The second-largest of a box's three sizes: how big its broadest face is the narrow way.</summary>
        public static float Face(float x, float y, float z)
        {
            float big = Mathf.Max(x, Mathf.Max(y, z)), small = Mathf.Min(x, Mathf.Min(y, z));
            return x + y + z - big - small;
        }

        public static OcclusionReason Classify(bool moves, bool hidden, bool seeThrough, float x, float y, float z)
        {
            if (moves) return OcclusionReason.Moves;
            if (hidden) return OcclusionReason.Hidden;
            if (seeThrough) return OcclusionReason.SeeThrough;
            return Face(x, y, z) < SmallestFace ? OcclusionReason.Small : OcclusionReason.Solid;
        }

        public static OcclusionRole Role(OcclusionReason reason) =>
            reason == OcclusionReason.Moves ? OcclusionRole.Neither : reason == OcclusionReason.Solid ? OcclusionRole.Occluder : OcclusionRole.Occludee;

        /// <summary>
        /// Umbra's resolution for a map (metres): the smallest wall that can hide anything, and the widest gap still treated
        /// as closed. Finer costs bake time and data. The Mansion is all rooms; Detroit is streets, yards and houses.
        /// </summary>
        public static void BakeSettings(string sceneName, out float smallestOccluder, out float smallestHole, out float backfaceThreshold)
        {
            smallestOccluder = sceneName == "Mansion" ? 1.5f : 3f;
            smallestHole = .25f;
            backfaceThreshold = 100f;
        }

        /// <summary>The box cameras use: the walkable area, widened by ViewMargin and raised by ViewHeight.</summary>
        public static void ViewVolume(Vector3 walkMin, Vector3 walkMax, out Vector3 center, out Vector3 size)
        {
            float minY = walkMin.y - 1f, maxY = walkMax.y + ViewHeight;
            size = new Vector3(walkMax.x - walkMin.x + 2f * ViewMargin, maxY - minY, walkMax.z - walkMin.z + 2f * ViewMargin);
            center = new Vector3((walkMin.x + walkMax.x) * .5f, (minY + maxY) * .5f, (walkMin.z + walkMax.z) * .5f);
        }
    }
}
