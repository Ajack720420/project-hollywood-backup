using System;
using UnityEngine;

namespace DetroitHouseBuilder
{
    /// <summary>Everything the user controls. "Auto" values are resolved by the planners with seeded weights.</summary>
    [Serializable]
    public class PropertySpec
    {
        [Header("Property")]
        [Tooltip("Mixed = a Detroit mix by lot width: bungalows, two-flats, foursquares, colonials, cottages and ranches.")]
        public HouseType houseType = HouseType.Mixed;
        [Tooltip("Specific style for bungalows, two-stories, two-flats and cottages (Auto = from the house type).")]
        public StoryStyle style = StoryStyle.Auto;
        public RanchVariant ranchVariant = RanchVariant.Random;
        [Tooltip("Lot frontage in meters (Detroit: 30-60 ft = 9.1-18.3 m).")]
        public float lotWidth = 15.24f;
        [Tooltip("Lot depth in meters (Detroit: 100-135 ft = 30.5-41.1 m).")]
        public float lotDepth = 36.58f;
        [Tooltip("0 = automatic (archetype range).")]
        public float frontSetback = 0f;
        [Tooltip("Side setback on the non-driveway side. 0 = automatic.")]
        public float sideSetback = 0f;
        [Tooltip("House width override (0 = automatic).")]
        public float houseWidth = 0f;
        [Tooltip("House depth override (0 = automatic).")]
        public float houseDepth = 0f;
        public DrivewaySide drivewaySide = DrivewaySide.Right;
        public GarageType garage = GarageType.OneCar;
        public GarageAccess garageAccess = GarageAccess.Auto;
        public PropertyCondition condition = PropertyCondition.Average;
        public bool hasAlley = true;
        public float treeLawnWidth = DetroitDims.TreeLawnDefault;

        [Header("House")]
        public RoofChoice roof = RoofChoice.Auto;
        public PitchChoice pitch = PitchChoice.Auto;
        public ExteriorChoice exterior = ExteriorChoice.Auto;
        public AccentChoice accent = AccentChoice.Auto;
        public PorchChoice porch = PorchChoice.Auto;
        public PictureWindowChoice pictureWindow = PictureWindowChoice.Auto;
        public BedWindowChoice bedroomWindows = BedWindowChoice.Auto;
        public ChimneyChoice chimney = ChimneyChoice.Auto;
        public SecurityChoice security = SecurityChoice.Auto;
        public bool windowAwnings = false;
        [Tooltip("Window air conditioners in some bedroom double-hung windows (more on older houses).")]
        public bool windowAC = true;

        [Header("Garage")]
        public GarageMaterial garageMaterial = GarageMaterial.Auto;
        public GarageRoof garageRoof = GarageRoof.Auto;

        [Header("Yard")]
        public LawnState frontLawn = LawnState.Auto;
        public BackyardPreset backyard = BackyardPreset.Average;
        public FenceCoverage fenceCoverage = FenceCoverage.Backyard;
        public FenceStyle frontFence = FenceStyle.None;
        public FenceStyle rearFence = FenceStyle.ChainLink;
        public VegetationDensity vegetation = VegetationDensity.Medium;
        public bool streetTree = true;
        public DrivewayMaterial driveway = DrivewayMaterial.Auto;
        public FrontWalkChoice frontWalk = FrontWalkChoice.Auto;
        [Tooltip("Hedge along the front lot line (never together with a front fence). Auto = by condition.")]
        public HedgeChoice frontHedge = HedgeChoice.Auto;
        public bool includePublicRightOfWay = true;

        public PropertySpec Clone() => (PropertySpec)MemberwiseClone();
    }

    /// <summary>
    /// Master seed + optional per-stream overrides. Driveway and fence streams derive from the garage
    /// and yard streams unless overridden, so re-rolling one of them never disturbs its parent.
    /// </summary>
    [Serializable]
    public class SeedSet
    {
        public int master = 34821;
        public bool overrideHouse, overrideMaterial, overrideYard, overrideGarage, overrideClutter, overrideDriveway, overrideFence;
        public int house, material, yard, garage, clutter, driveway, fence;

        public uint House => overrideHouse ? (uint)house : DetRandom.Hash((uint)master, "house");
        public uint Material => overrideMaterial ? (uint)material : DetRandom.Hash((uint)master, "material");
        public uint Yard => overrideYard ? (uint)yard : DetRandom.Hash((uint)master, "yard");
        public uint Garage => overrideGarage ? (uint)garage : DetRandom.Hash((uint)master, "garage");
        public uint Clutter => overrideClutter ? (uint)clutter : DetRandom.Hash((uint)master, "clutter");
        public uint Fence => overrideFence ? (uint)fence : DetRandom.Hash(Yard, "fence");
        public uint Driveway => overrideDriveway ? (uint)driveway : DetRandom.Hash(Garage, "driveway");
        public uint Vegetation => DetRandom.Hash(Yard, "vegetation");

        public bool AnyOverride => overrideHouse || overrideMaterial || overrideYard || overrideGarage || overrideClutter || overrideDriveway || overrideFence;

        /// <summary>Back to "everything derives from master".</summary>
        public void ClearOverrides()
        {
            overrideHouse = overrideMaterial = overrideYard = overrideGarage = overrideClutter = overrideDriveway = overrideFence = false;
        }

        public SeedSet Clone() => (SeedSet)MemberwiseClone();
    }

    [Serializable]
    public class SectionLocks
    {
        public bool house, roof, materials, garage, frontYard, backyard, fence, driveway;

        public bool IsLocked(Section s)
        {
            switch (s)
            {
                case Section.House: return house;
                case Section.Garage: return garage;
                case Section.FrontYard: return frontYard;
                case Section.Backyard: return backyard;
                case Section.Clutter: return backyard;
                case Section.Fences: return fence;
                case Section.Driveway: return driveway;
                case Section.Sidewalk: return driveway;
                case Section.Vegetation: return frontYard && backyard;
                default: return false;
            }
        }

        public SectionLocks Clone() => (SectionLocks)MemberwiseClone();
    }
}
