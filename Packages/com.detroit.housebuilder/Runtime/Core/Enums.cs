namespace DetroitHouseBuilder
{
    /// <summary>Detroit house types. Mixed picks one by lot width (the way real blocks mix them).</summary>
    public enum HouseType { DetroitRanch, BrickBungalow, TwoStory, Duplex, FrameBungalow, Cottage, Mixed }

    /// <summary>
    /// Concrete style of a non-ranch house. Auto = chosen from the house type. A specific style
    /// also decides the type (e.g. TwoFlat is a Duplex).
    /// </summary>
    public enum StoryStyle
    {
        Auto,
        SideGableBungalow,     // 1.5-story brick, steep side gable, front dormer, porch under the roof sweep
        FrontGableBungalow,    // 1.5-story, front-facing gable, full-width porch with its own roof
        CraftsmanFrame,        // 1.5-story frame (siding), wide front gable dormer, tapered columns on brick piers
        Foursquare,            // 2-story box, hip roof + front dormer, full-width hip porch
        BrickAndSiding,        // 2-story, brick below / siding above, hip roof, porch on brick piers
        Colonial,              // 2-story side gable, symmetrical, center door with a gable portico, shutters
        TwoFlat,               // 2-story stacked flats, two front doors, double-decker porch
        WorkerCottage,         // narrow 1.5-story frame front gable, small shed-roof porch
    }

    public enum RanchVariant { Random, ClassicHip, NarrowHip, SideGable }

    public enum DrivewaySide { Right, Left, None }

    public enum GarageType { OneCar, TwoCar, None }

    public enum GarageAccess { Auto, Driveway, Alley }

    public enum GarageMaterial { Auto, Siding, Brick, Wood }

    public enum GarageRoof { Auto, Gable, Hip }

    public enum FenceStyle { None, ChainLink, AgedChainLink, BlackChainLink, BlackMetal, DecorativeMetal, WoodPrivacy, OldWoodPicket, MixedRepaired }

    public enum FenceCoverage { None, Front, Side, Rear, FullProperty, Backyard }

    public enum PropertyCondition { Renovated, WellMaintained, Average, Aged, Weathered, Distressed }

    public enum BackyardPreset { Clean, Average, Family, Workshop, Overgrown, Minimal }

    public enum LawnState { Auto, Maintained, Worn, Patchy, Overgrown }

    public enum VegetationDensity { None, Light, Medium, Heavy }

    public enum RoofChoice { Auto, Hip, Gable }

    public enum PitchChoice { Auto, P3, P4, P5 }

    public enum ExteriorChoice { Auto, DetroitRed, DarkRed, OrangeRed, Brown, AgedBrick, PaintedBrick }

    public enum AccentChoice { Auto, None, LimestoneSills, LimestoneWainscot, LimestoneEntry, WaterTable }

    public enum PorchChoice { Auto, ConcreteStoop, BrickStoop, BrickCheekStoop, IronColumnCanopy, AwningStoop }

    public enum BedWindowChoice { Auto, DoubleHungPair, DoubleHung, Slider, HighRibbon }

    public enum PictureWindowChoice { Auto, W240, W280, W320 }

    public enum DrivewayMaterial { Auto, Concrete, AgedConcrete, CrackedConcrete, Repaired, Asphalt, TwoStrip }

    public enum FrontWalkChoice { Auto, SidewalkToStoop, DrivewayToStoop, Both }

    public enum HedgeChoice { Auto, None, FrontLine, FrontAndSide }

    public enum ChimneyChoice { Auto, Interior, Exterior, None }

    public enum SecurityChoice { Auto, None, SecurityDoor, DoorAndBars }

    /// <summary>Generated sections (each is a child of the PROPERTY root and can be locked).</summary>
    public enum Section { House, FrontYard, Backyard, Driveway, Garage, Fences, Sidewalk, Vegetation, Clutter }

    public enum Facade { Front, Right, Rear, Left }

    public enum OpeningKind { Window, Door, Basement }

    public enum IssueSeverity { Info, Warning, Error }
}
