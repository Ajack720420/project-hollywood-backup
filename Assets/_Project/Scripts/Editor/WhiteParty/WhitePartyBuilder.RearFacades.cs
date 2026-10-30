#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace ProjectHollywood.Editor.WhiteParty
{
    // In-place entry (like RebuildSnowCapsForOpenScene) for the 2026-10-29 model upgrade: the city blocks' undressed faces
    // (DetailedSides only dresses faces turned towards the map centre) that the play area can in fact see — from the
    // townhouse terrace and fire escape, the winter garden, the side alleys — get the same modelled pre-war facade as their
    // fronts: same style and seed per building, a rusticated base, fire escapes. The old box keeps its plain cornice on
    // those faces, so the rebuilt face has none of its own.
    public static partial class WhitePartyBuilder
    {
        public readonly struct CityFace
        {
            public readonly int block, side; public readonly Vector3 origin, along; public readonly float len, height;
            public CityFace(int block, int side, Vector3 origin, Vector3 along, float len, float height)
            { this.block = block; this.side = side; this.origin = origin; this.along = along; this.len = len; this.height = height; }
            public Vector3 Outward => Vector3.Cross(Vector3.up, along);
            public Vector3 P(float u, float y, float d) => origin + along * u + Vector3.up * y + Outward * d;
        }

        /// <summary>Every city-block face the builder left as the old textured box, less those a neighbour stands against.</summary>
        public static IEnumerable<CityFace> UndressedCityFaces()
        {
            int block = 0;
            foreach (var (x0, z0, x1, z1, h, _) in CityBlocks)
            {
                var sides = DetailedSides(x0, z0, x1, z1, h);
                foreach (var (f, len, side) in FacesOf(x0, z0, x1, z1)) if (!sides[side] && !Covered(f.P(len * .5f, h - 1f, .6f))) yield return new CityFace(block, side, f.o, f.a, len, h);
                block++;
            }
        }

        /// <summary>Inside a city block's volume (the navmesh has pockets in some of them; a ray starting there sees through its box).</summary>
        public static bool InsideCityBlock(Vector3 p) =>
            CityBlocks.Any(b => p.x > b.x0 && p.x < b.x1 && p.z > b.z0 && p.z < b.z1 && p.y < b.h);

        /// <summary>Builds modelled facades on the given undressed faces under <paramref name="parent"/>; returns how many.</summary>
        public static int BuildRearFacadesForOpenScene(Transform parent, ICollection<(int block, int side)> faces)
        {
            Material Saved(string name) => AssetDatabase.LoadAssetAtPath<Material>(Mats + "/WP_" + name + ".mat") ?? throw new InvalidOperationException("Missing material WP_" + name);
            snow = Saved("Snow"); iron = Saved("Iron"); glassDark = Saved("GlassDark"); warmWindow = Saved("WarmWindow");
            cream = Saved("Cream"); graffiti = Saved("Graffiti"); brick = Saved("Brick"); limestone = Saved("Limestone");
            ArchitectureMaterials();
            // Every mesh saved here is named WP_Rear_* (FireEscape's fixed "Fire escape" would otherwise land on the full
            // build's WP_Fire_escape assets), and re-application in one process refills the same assets.
            foreach (var key in meshNames.Keys.Where(k => k.StartsWith("WP_Rear_", StringComparison.Ordinal)).ToList()) meshNames.Remove(key);
            var previousSnowRoot = snowRoot; snowRoot = parent; meshTag = "Rear_";
            int block = 0, built = 0;
            try
            {
                foreach (var (x0, z0, x1, z1, h, facade) in CityBlocks)
                {
                    int here = block++;
                    if (!faces.Any(f => f.block == here)) continue;
                    int kind = facade;
                    var r = new System.Random(9100 + here * 37);   // the building's own style, as CityFacades draws it
                    if (here % 4 == 3) kind = 3;
                    var st = StyleFor(kind, r); st.bevel = 0f; st.lit = .4f; st.frieze = false;
                    var fx = new Fx(); var g = Group(parent, $"City block {here:00} rear facades");
                    foreach (var (f, len, side) in FacesOf(x0, z0, x1, z1))
                    {
                        if (!faces.Contains((here, side))) continue;
                        PrewarFace(fx, f, len, 0f, h, st, GroundKind.Base, r, g, cornice: false);
                        built++;
                    }
                    var wallMat = kind == 0 ? archBrickRed : kind == 1 ? archBrickBuff : kind == 3 ? archAshlar : archBrickBrown;
                    var trimMat = kind == 0 ? archCastStone : kind == 2 ? archTerracotta : archLimestone;
                    fx.Emit(g, $"City block {here:00} rear", wallMat, trimMat, kind == 0 ? cream : kind == 2 ? archSashGreen : archSashBlack);
                }
                CreatePendingMeshes();
            }
            finally { snowRoot = previousSnowRoot; meshTag = ""; }
            return built;
        }
    }
}
#endif
