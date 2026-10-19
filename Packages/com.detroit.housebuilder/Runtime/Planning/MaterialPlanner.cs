using System.Collections.Generic;

namespace DetroitHouseBuilder
{
    /// <summary>Chooses the property's material palette (one shared library material per role).</summary>
    public static class MaterialPlanner
    {
        /// <summary>1910s-1930s Detroit brick leans darker: dark reds, browns and "tapestry" mixes.</summary>
        static readonly List<WeightedString> OlderBricks = new List<WeightedString>
        {
            new WeightedString("Brick_DarkRed", 0.30f), new WeightedString("Brick_Brown", 0.26f), new WeightedString("Brick_DetroitRed", 0.22f),
            new WeightedString("Brick_Aged", 0.12f), new WeightedString("Brick_OrangeRed", 0.06f), new WeightedString("Brick_Painted", 0.04f),
        };

        public static MaterialPalette Plan(PropertySpec spec, RanchArchetype a, DetRandom rng, MaterialLibrary lib, bool olderHouse = false)
        {
            var p = new MaterialPalette();
            var cond = spec.condition;
            int V(string id) => lib != null ? rng.Range(0, System.Math.Max(1, lib.VariantCount(id))) : rng.Range(0, 4);
            void Set(string role, string id) => p.Set(role, id, V(id));

            // brick
            string brick;
            switch (spec.exterior)
            {
                case ExteriorChoice.DetroitRed: brick = "Brick_DetroitRed"; break;
                case ExteriorChoice.DarkRed: brick = "Brick_DarkRed"; break;
                case ExteriorChoice.OrangeRed: brick = "Brick_OrangeRed"; break;
                case ExteriorChoice.Brown: brick = "Brick_Brown"; break;
                case ExteriorChoice.AgedBrick: brick = "Brick_Aged"; break;
                case ExteriorChoice.PaintedBrick: brick = "Brick_Painted"; break;
                default:
                    var opts = new List<WeightedString>(olderHouse ? OlderBricks : a.bricks);
                    if (cond == PropertyCondition.Renovated) opts.Add(new WeightedString("Brick_Painted", 0.12f));
                    if (cond >= PropertyCondition.Weathered) opts.Add(new WeightedString("Brick_Aged", 0.25f));
                    brick = RanchArchetype.Pick(rng, opts);
                    break;
            }
            Set("R_Brick", brick);

            string stone = rng.Chance(0.7f) ? "Limestone_Light" : "Limestone_Gray";
            Set("R_Sill", stone);
            Set("R_Accent", rng.Chance(0.5f) ? "Stone_Accent" : stone);

            string trim = RanchArchetype.Pick(rng, a.trims);
            Set("R_Trim", "Paint_" + trim);
            Set("R_Gutter", trim == "White" ? "Aluminum_White" : trim == "Almond" ? "Aluminum_Almond" : trim == "Brown" ? "Aluminum_Brown" : "Paint_Black");
            string frame = RanchArchetype.Pick(rng, a.windowFrames);
            if (cond == PropertyCondition.Renovated && rng.Chance(0.4f)) frame = "Black";
            Set("R_WinFrame", "Paint_" + frame);
            Set("R_Door", "Paint_" + RanchArchetype.Pick(rng, a.doorColors));
            Set("R_Iron", "Metal_BlackPaint");
            Set("R_Awning", RanchArchetype.Pick(rng, a.awnings));

            // roof
            var shingles = new List<WeightedString>(a.shingles);
            if (cond >= PropertyCondition.Aged) shingles.Add(new WeightedString("Shingle_Weathered", 0.35f + 0.15f * (cond - PropertyCondition.Aged)));
            if (cond == PropertyCondition.Renovated) shingles = new List<WeightedString> { new WeightedString("Shingle_Dark", 0.7f), new WeightedString("Shingle_Brown", 0.3f) };
            Set("R_Roof", RanchArchetype.Pick(rng, shingles));

            // concrete by condition
            string conc, walk, drive;
            switch (cond)
            {
                case PropertyCondition.Renovated: conc = walk = drive = "Concrete_New"; break;
                case PropertyCondition.WellMaintained: conc = "Concrete_Aged"; walk = "Concrete_Aged"; drive = rng.Chance(0.5f) ? "Concrete_New" : "Concrete_Aged"; break;
                case PropertyCondition.Average: conc = "Concrete_Aged"; walk = rng.Chance(0.3f) ? "Concrete_Cracked" : "Concrete_Aged"; drive = rng.Chance(0.4f) ? "Concrete_Oily" : "Concrete_Aged"; break;
                case PropertyCondition.Aged: conc = "Concrete_Aged"; walk = "Concrete_Cracked"; drive = rng.Chance(0.5f) ? "Concrete_Oily" : "Concrete_Cracked"; break;
                default: conc = rng.Chance(0.5f) ? "Concrete_Cracked" : "Concrete_Patched"; walk = "Concrete_Cracked"; drive = rng.Chance(0.5f) ? "Concrete_Patched" : "Concrete_Cracked"; break;
            }
            Set("R_Concrete", conc);
            Set("R_Walk", walk);
            Set("R_Drive", drive);
            Set("R_Foundation", "Concrete_Parged");

            // garage / fences / misc
            Set("R_GarageDoor", rng.Chance(0.75f) ? "GarageDoor_White" : (rng.Chance(0.5f) ? "GarageDoor_Almond" : "GarageDoor_Brown"));
            string[] sidings = { "Siding_White", "Siding_Beige", "Siding_LightGray", "Siding_Cream", "Siding_DarkGray", "Siding_Blue", "Siding_Green" };
            float[] sw = { 0.26f, 0.2f, 0.16f, 0.12f, 0.1f, 0.08f, 0.08f };
            Set("R_Siding", sidings[rng.WeightedIndex(sw)]);
            Set("R_GarageWall", sidings[rng.WeightedIndex(sw)]);
            Set("R_ChainLink", cond >= PropertyCondition.Aged ? "ChainLink_Aged" : "ChainLink_Galv");
            Set("R_FenceMetal", cond >= PropertyCondition.Aged ? "Metal_Rust" : "Metal_Galvanized");
            Set("R_FenceWood", cond >= PropertyCondition.Aged ? "Wood_Weathered" : "Wood_Cedar");
            Set("R_FencePicket", cond >= PropertyCondition.Aged ? "Wood_Weathered" : "Wood_PaintedWhite");
            Set("R_CartBody", rng.Chance(0.6f) ? "Plastic_Black" : "Plastic_Gray");
            Set("R_CartLid", "Plastic_Black");
            Set("R_Plastic", rng.Chance(0.6f) ? "Plastic_White" : "Plastic_Green");
            Set("R_ShedWall", rng.Chance(0.5f) ? "Awning_White" : "Awning_Green");
            Set("R_ShedRoof", "Metal_Galvanized");
            Set("R_Glass", "Glass_Clear");
            Set("R_Mulch", rng.Chance(0.55f) ? "Mulch_Red" : "Mulch_Dark");
            // last, so earlier picks are unchanged for existing seeds
            string[] shutters = { "Paint_Black", "Paint_Green", "Paint_Red", "Paint_Navy" };
            Set("R_Shutter", shutters[rng.WeightedIndex(new[] { 0.5f, 0.25f, 0.13f, 0.12f })]);
            // older-house finishes: porch ceiling, gable shakes / stucco, lattice, half-timbers, cornice
            Set("R_PorchCeiling", new[] { "Beadboard_White", "Beadboard_Blue", "Beadboard_Stained" }[rng.WeightedIndex(new[] { 0.55f, 0.25f, 0.2f })]);
            string[] shakes = { "Shakes_Green", "Shakes_Brown", "Shakes_Cedar", "Shakes_Gray", "Shakes_Cream", "Shakes_White", "Shakes_Red", "Shakes_Slate" };
            Set("R_Shakes", shakes[rng.WeightedIndex(new[] { 0.2f, 0.18f, 0.14f, 0.14f, 0.1f, 0.1f, 0.07f, 0.07f })]);
            Set("R_Stucco", new[] { "Stucco_Cream", "Stucco_White", "Stucco_Tan", "Stucco_Gray" }[rng.WeightedIndex(new[] { 0.4f, 0.25f, 0.2f, 0.15f })]);
            Set("R_Lattice", new[] { "Lattice_White", "Lattice_Green", "Lattice_Brown" }[rng.WeightedIndex(new[] { 0.6f, 0.25f, 0.15f })]);
            Set("R_Timber", new[] { "Paint_Brown", "Paint_Black", "Wood_Weathered", "Paint_DarkGreen" }[rng.WeightedIndex(new[] { 0.45f, 0.2f, 0.2f, 0.15f })]);
            Set("R_Cornice", rng.Chance(0.5f) ? "Paint_" + trim : new[] { "Paint_Brown", "Paint_DarkGreen", "Paint_Black", "Paint_Cream" }[rng.Range(0, 4)]);
            Set("R_PorchSwing", new[] { "Wood_PaintedWhite", "Wood_Cedar", "Wood_PaintedGreen", "Wood_Weathered", "Wood_PaintedGray" }[rng.WeightedIndex(new[] { 0.35f, 0.2f, 0.18f, 0.15f, 0.12f })]);
            Set("R_PorchChair", new[] { "Paint_Red", "Paint_Green", "Paint_Turquoise", "Paint_White", "Paint_Yellow", "Paint_Mint" }[rng.WeightedIndex(new[] { 0.24f, 0.2f, 0.18f, 0.16f, 0.12f, 0.1f })]);
            Set("R_PorchFloor", new[] { "PorchFloor_Gray", "PorchFloor_Battleship", "PorchFloor_Red", "PorchFloor_Green" }[rng.WeightedIndex(new[] { 0.45f, 0.25f, 0.15f, 0.15f })]);
            // older houses often kept (or refinished) a stained wood front door
            if (olderHouse && rng.Chance(0.45f)) Set("R_Door", rng.Chance(0.6f) ? "Wood_StainedOak" : "Wood_StainedDark");
            return p;
        }
    }
}
