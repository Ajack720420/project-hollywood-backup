using System;
using System.Collections.Generic;
using UnityEngine;

namespace DetroitHouseBuilder
{
    /// <summary>
    /// A saved property configuration (spec, optionally with its seeds). Create one from the builder
    /// window (Tools > Save as Preset) or via Create > Detroit House Builder > Property Preset.
    /// </summary>
    [CreateAssetMenu(menuName = "Detroit House Builder/Property Preset", fileName = "PropertyPreset")]
    public class PropertyPreset : ScriptableObject
    {
        [TextArea(2, 4)] public string description;
        public PropertySpec spec = new PropertySpec();
        [Tooltip("Also restore the seeds, so the preset reproduces one exact property instead of a style.")]
        public bool includeSeeds;
        public SeedSet seeds = new SeedSet();

        public void ApplyTo(DetroitProperty p)
        {
            p.spec = spec.Clone();
            if (includeSeeds) p.seeds = seeds.Clone();
        }
    }

    /// <summary>A variant the user starred: enough to reproduce it exactly on the same kit.</summary>
    [Serializable]
    public class SavedVariant
    {
        public string name;
        public PropertySpec spec = new PropertySpec();
        public SeedSet seeds = new SeedSet();
        public string summary;
    }

    /// <summary>Built-in starting points: the common ranch situations, each older house style, and conditions.</summary>
    public static class BuiltInPresets
    {
        public struct Preset
        {
            public string name, description;
            public Action<PropertySpec> apply;
            public Preset(string n, string d, Action<PropertySpec> a) { name = n; description = d; apply = a; }
        }

        public static readonly Preset[] All =
        {
            new Preset("Classic 50 ft brick ranch", "The common case: 50 x 120 ft lot, side drive, 1-car garage, chain-link backyard.",
                s => { s.houseType = HouseType.DetroitRanch; }),
            new Preset("Narrow 40 ft ranch", "Deep narrow-front ranch on a 40 x 120 ft lot with a side drive.",
                s => { s.houseType = HouseType.DetroitRanch; s.lotWidth = 12.19f; s.lotDepth = 36.58f; s.ranchVariant = RanchVariant.NarrowHip; }),
            new Preset("Wide 60 ft ranch, 2-car garage", "Broad hip ranch on a 60 x 125 ft lot with a brick 2-car garage.",
                s => { s.houseType = HouseType.DetroitRanch; s.lotWidth = 18.29f; s.lotDepth = 38.10f; s.ranchVariant = RanchVariant.ClassicHip; s.garage = GarageType.TwoCar; s.garageMaterial = GarageMaterial.Brick; }),
            new Preset("Brick bungalow", "1.5-story side-gable bungalow: brick piers, cross-gable porch, shed or gable dormer, shake gables.",
                s => { s.houseType = HouseType.BrickBungalow; s.style = StoryStyle.SideGableBungalow; s.lotWidth = 12.19f; }),
            new Preset("Front-gable bungalow", "Brick bungalow gable-end to the street with a lower porch gable and Craftsman braces.",
                s => { s.houseType = HouseType.BrickBungalow; s.style = StoryStyle.FrontGableBungalow; s.lotWidth = 12.19f; }),
            new Preset("Craftsman frame bungalow", "Sided 1.5-story with an engaged porch: tapered columns on brick piers, lattice skirt, big dormer.",
                s => { s.houseType = HouseType.FrameBungalow; s.style = StoryStyle.CraftsmanFrame; s.lotWidth = 12.19f; }),
            new Preset("Foursquare", "Two-story brick box with a hip roof, hip dormer and a full-width porch.",
                s => { s.houseType = HouseType.TwoStory; s.style = StoryStyle.Foursquare; s.lotWidth = 12.19f; }),
            new Preset("Brick-and-siding two-story", "Brick first floor, siding above, hip roof and a full-width porch.",
                s => { s.houseType = HouseType.TwoStory; s.style = StoryStyle.BrickAndSiding; s.lotWidth = 12.19f; }),
            new Preset("Center-hall colonial", "Symmetric two-story on a 50 ft lot: portico, 6-over-6 sashes, shutters, cornice returns.",
                s => { s.houseType = HouseType.TwoStory; s.style = StoryStyle.Colonial; s.lotWidth = 15.24f; }),
            new Preset("Two-flat (double-decker)", "Up-and-down duplex on a 35 ft lot: two front doors, stacked porches, alley garage.",
                s => { s.houseType = HouseType.Duplex; s.style = StoryStyle.TwoFlat; s.lotWidth = 10.67f; s.drivewaySide = DrivewaySide.None; s.garageAccess = GarageAccess.Alley; s.hasAlley = true; }),
            new Preset("Worker's cottage", "Narrow 1.5-story frame cottage on a 35 ft lot with a shed or half-hip porch.",
                s => { s.houseType = HouseType.Cottage; s.style = StoryStyle.WorkerCottage; s.lotWidth = 10.67f; s.drivewaySide = DrivewaySide.None; s.garageAccess = GarageAccess.Alley; s.hasAlley = true; }),
            new Preset("Well kept, black metal fence", "Maintained lawn, flower beds, black metal front fence, new concrete.",
                s => { s.condition = PropertyCondition.WellMaintained; s.frontFence = FenceStyle.BlackMetal; s.fenceCoverage = FenceCoverage.FullProperty; s.vegetation = VegetationDensity.Heavy; }),
            new Preset("Renovated flip", "Painted brick, new roof and concrete, wood privacy fence out back.",
                s => { s.condition = PropertyCondition.Renovated; s.exterior = ExteriorChoice.PaintedBrick; s.rearFence = FenceStyle.WoodPrivacy; s.security = SecurityChoice.None; }),
            new Preset("Aged, chain-link everywhere", "Older owner: aged chain-link front and back, security door and bars.",
                s => { s.condition = PropertyCondition.Aged; s.frontFence = FenceStyle.AgedChainLink; s.rearFence = FenceStyle.AgedChainLink; s.fenceCoverage = FenceCoverage.FullProperty; s.security = SecurityChoice.DoorAndBars; }),
            new Preset("Distressed", "Neglected: patchy lawn, overgrown backyard, repaired fences, cracked flatwork.",
                s => { s.condition = PropertyCondition.Distressed; s.backyard = BackyardPreset.Overgrown; s.rearFence = FenceStyle.MixedRepaired; s.vegetation = VegetationDensity.Heavy; }),
            new Preset("Alley garage, no driveway", "No curb cut: the garage opens onto the rear alley.",
                s => { s.drivewaySide = DrivewaySide.None; s.garageAccess = GarageAccess.Alley; s.hasAlley = true; }),
            new Preset("Family backyard", "Picnic table, slide, grill, raised garden and a clothesline behind a maintained house.",
                s => { s.condition = PropertyCondition.WellMaintained; s.backyard = BackyardPreset.Family; }),
        };

        /// <summary>Fresh default spec with the preset applied (lot and style only; seeds untouched).</summary>
        public static PropertySpec Build(int index)
        {
            var s = new PropertySpec();
            All[index].apply(s);
            return s;
        }

        public static List<string> Names()
        {
            var r = new List<string>();
            foreach (var p in All) r.Add(p.name);
            return r;
        }
    }
}
