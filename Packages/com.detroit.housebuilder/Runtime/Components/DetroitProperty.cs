using System.Collections.Generic;
using UnityEngine;

namespace DetroitHouseBuilder
{
    /// <summary>
    /// Root of one generated property (PROPERTY_###). Holds the spec, seeds, locks and the last plan,
    /// so the property can be regenerated deterministically or section by section.
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [SelectionBase]   // clicking any generated piece in the Scene view selects the property first
    public class DetroitProperty : MonoBehaviour
    {
        public const int HistoryLimit = 50;

        public PropertySpec spec = new PropertySpec();
        public SeedSet seeds = new SeedSet();
        public SectionLocks locks = new SectionLocks();

        [Header("Data")]
        public KitCatalog catalog;
        public MaterialLibrary materials;
        public RanchArchetype archetype;
        public bool buildColliders = true;

        [Header("Result (read-only)")]
        public PropertyPlan plan = new PropertyPlan();
        public List<ValidationIssue> issues = new List<ValidationIssue>();
        public int lastSpawnCount;
        public float lastGenerateMs;
        public List<string> missingPieces = new List<string>();
        public List<Section> lastRebuilt = new List<Section>();

        [Header("History")]
        [Tooltip("Master seeds generated so far (newest last), for stepping back and forth.")]
        public List<int> seedHistory = new List<int>();
        public int historyIndex = -1;
        [Tooltip("Starred variants: spec + seeds, reproducible on the same kit.")]
        public List<SavedVariant> favorites = new List<SavedVariant>();

        /// <summary>Bumped on every generation (editor caches key off it).</summary>
        [System.NonSerialized] public int generation;

        public static readonly Section[] AllSections =
        {
            Section.House, Section.Driveway, Section.Sidewalk, Section.Garage, Section.FrontYard, Section.Backyard, Section.Fences,
        };

        /// <summary>Plan + build every unlocked section.</summary>
        public void Generate() => GenerateSections(AllSections, null);

        /// <summary>
        /// New master seed, then generate. Stream overrides left by earlier re-rolls are cleared so the
        /// whole property follows the new seed; locks are the way to keep a section.
        /// </summary>
        public void Randomize(int newSeed)
        {
            seeds.ClearOverrides();
            seeds.master = newSeed;
            Generate();
        }

        public bool CanStepHistory(int dir)
        {
            int i = historyIndex + dir;
            return i >= 0 && i < seedHistory.Count;
        }

        /// <summary>Back (-1) or forward (+1) through previously generated master seeds.</summary>
        public bool StepHistory(int dir)
        {
            if (!CanStepHistory(dir)) return false;
            historyIndex += dir;
            seeds.ClearOverrides();
            seeds.master = seedHistory[historyIndex];
            Generate();
            return true;
        }

        void RecordSeed()
        {
            if (historyIndex >= 0 && historyIndex < seedHistory.Count && seedHistory[historyIndex] == seeds.master) return;
            // a new seed after stepping back drops the "forward" branch, like browser history
            if (historyIndex < seedHistory.Count - 1) seedHistory.RemoveRange(historyIndex + 1, seedHistory.Count - historyIndex - 1);
            seedHistory.Add(seeds.master);
            if (seedHistory.Count > HistoryLimit) seedHistory.RemoveRange(0, seedHistory.Count - HistoryLimit);
            historyIndex = seedHistory.Count - 1;
        }

        /// <summary>One-line description of the current result (for lists, tooltips, favorites).</summary>
        public string Summary()
        {
            if (plan == null || !plan.valid) return "not generated";
            var h = plan.house;
            string garage = plan.garage.enabled ? (plan.garage.cars == 2 ? "2-car" : "1-car") : "no garage";
            string kind = h.IsRanch ? h.variant.ToString() : h.style;
            return $"{kind} {h.width:F1}x{h.depth:F1} m, {h.roof.type} {h.roof.pitchId}, {garage}, {spec.condition}";
        }

        /// <summary>Star the current result.</summary>
        public SavedVariant SaveFavorite(string name = null)
        {
            var v = new SavedVariant
            {
                name = string.IsNullOrEmpty(name) ? $"Seed {seeds.master}" : name,
                spec = spec.Clone(),
                seeds = seeds.Clone(),
                summary = Summary(),
            };
            favorites.Add(v);
            return v;
        }

        /// <summary>Restore a starred variant (spec + seeds) and generate it.</summary>
        public void ApplyFavorite(SavedVariant v)
        {
            if (v == null) return;
            spec = v.spec.Clone();
            seeds = v.seeds.Clone();
            Generate();
        }

        /// <summary>
        /// Regenerate one area with a fresh stream seed, keeping everything upstream of it fixed.
        /// </summary>
        public void Regenerate(Section section, int newStreamSeed)
        {
            // a locked section keeps its plan, objects and seed
            if (section == Section.Vegetation ? locks.frontYard : locks.IsLocked(section)) return;
            var temp = locks.Clone();
            var build = new List<Section>();
            switch (section)
            {
                case Section.House:
                    seeds.overrideHouse = true; seeds.house = newStreamSeed;
                    build.AddRange(AllSections);
                    break;
                case Section.Garage:
                    // pin the derived driveway stream: the drive adapts to the new garage but keeps its own choices
                    if (!seeds.overrideDriveway) { seeds.driveway = (int)seeds.Driveway; seeds.overrideDriveway = true; }
                    seeds.overrideGarage = true; seeds.garage = newStreamSeed;
                    temp.house = temp.materials = temp.frontYard = true;
                    build.AddRange(new[] { Section.Garage, Section.Driveway, Section.Sidewalk, Section.Fences, Section.Backyard });
                    break;
                case Section.Driveway:
                case Section.Sidewalk:
                    seeds.overrideDriveway = true; seeds.driveway = newStreamSeed;
                    temp.house = temp.materials = temp.garage = temp.frontYard = true;
                    build.AddRange(new[] { Section.Driveway, Section.Sidewalk, Section.Fences, Section.Backyard });
                    break;
                case Section.FrontYard:
                case Section.Vegetation:
                    // fences are replanned for the new walks (gates) but keep their own stream
                    if (!seeds.overrideFence) { seeds.fence = (int)seeds.Fence; seeds.overrideFence = true; }
                    seeds.overrideYard = true; seeds.yard = newStreamSeed;
                    temp.house = temp.materials = temp.garage = temp.driveway = temp.backyard = true;
                    build.AddRange(new[] { Section.FrontYard, Section.Fences });
                    break;
                case Section.Backyard:
                case Section.Clutter:
                    seeds.overrideClutter = true; seeds.clutter = newStreamSeed;
                    temp.house = temp.materials = temp.garage = temp.driveway = temp.frontYard = temp.fence = true;
                    build.Add(Section.Backyard);
                    break;
                case Section.Fences:
                    seeds.overrideFence = true; seeds.fence = newStreamSeed;
                    temp.house = temp.materials = temp.garage = temp.driveway = temp.frontYard = temp.backyard = true;
                    build.Add(Section.Fences);
                    break;
            }
            GenerateSections(build, temp);
        }

        /// <summary>
        /// Hand-pick the material of one role (e.g. R_Brick = Brick_Brown variant 1). Locks MATERIALS so the
        /// choice survives later generations, and rebuilds with every plan kept.
        /// </summary>
        public void SetMaterial(string role, string id, int variant)
        {
            if (plan == null || !plan.valid) Generate();
            plan.palette.Set(role, id, variant);
            locks.materials = true;
            RebuildKeepingPlans();
        }

        /// <summary>Rebuild all unlocked sections from the stored plans (geometry and palette unchanged).</summary>
        public void RebuildKeepingPlans()
        {
            var temp = locks.Clone();
            temp.house = temp.garage = temp.driveway = temp.frontYard = temp.backyard = temp.fence = temp.roof = temp.materials = true;
            GenerateSections(AllSections, temp, locks);
        }

        /// <summary>Drop hand-picked materials: unlock MATERIALS and re-plan the palette from the material seed.</summary>
        public void ResetMaterials()
        {
            locks.materials = false;
            var temp = locks.Clone();
            temp.house = temp.garage = temp.driveway = temp.frontYard = temp.backyard = temp.fence = temp.roof = true;
            GenerateSections(AllSections, temp, locks);
        }

        /// <summary>New material palette only (plans kept), rebuild unlocked sections.</summary>
        public void RegenerateMaterials(int newSeed)
        {
            seeds.overrideMaterial = true;
            seeds.material = newSeed;
            var temp = locks.Clone();
            temp.house = temp.garage = temp.driveway = temp.frontYard = temp.backyard = temp.fence = true;
            temp.roof = true;
            GenerateSections(AllSections, temp, locks);
        }

        void GenerateSections(IEnumerable<Section> requested, SectionLocks planLocks, SectionLocks buildLocks = null)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var planL = planLocks ?? locks;
            var buildL = buildLocks ?? (planLocks ?? locks);
            var newIssues = new List<ValidationIssue>();
            var newPlan = PropertyPlanner.Plan(spec, seeds, planL, plan, catalog, materials, archetype, newIssues);
            var rebuild = PropertyBuilder.SectionsToRebuild(buildL, requested);
            // the user's locks always win for building (never rebuild a locked section)
            rebuild.RemoveWhere(s => locks.IsLocked(s));
            PropertyBuilder.Build(transform, newPlan, spec, seeds, rebuild, catalog, materials, out var spawner, buildColliders);
            lastRebuilt = new List<Section>(rebuild);
            plan = newPlan;
            issues = newIssues;
            lastSpawnCount = spawner.SpawnCount;
            missingPieces = new List<string>(spawner.Missing);
            if (spawner.Missing.Count > 0)
                issues.Add(new ValidationIssue(IssueSeverity.Warning, "KIT", $"{spawner.Missing.Count} kit pieces missing: {string.Join(", ", spawner.Missing.GetRange(0, Mathf.Min(6, spawner.Missing.Count)))}"));
            RecordSeed();
            generation++;
            lastGenerateMs = (float)clock.Elapsed.TotalMilliseconds;
        }

        public int ErrorCount
        {
            get { int n = 0; foreach (var i in issues) if (i.severity == IssueSeverity.Error) n++; return n; }
        }

        void OnDrawGizmosSelected()
        {
            if (plan == null || !plan.valid) return;
            var m = Gizmos.matrix;
            Gizmos.matrix = transform.localToWorldMatrix;
            var lot = plan.lot;
            Gizmos.color = new Color(1f, 0.85f, 0.2f, 0.9f);
            DrawRect(new LotRect(0, 0, lot.width, lot.depth), 0.05f);
            Gizmos.color = new Color(0.4f, 0.8f, 1f, 0.6f);
            DrawRect(new LotRect(0, lot.CurbZ, lot.width, 0), 0.05f);
            Gizmos.color = new Color(1f, 0.3f, 0.3f, 0.8f);
            DrawRect(plan.house.Footprint, 0.1f);
            if (plan.garage.enabled) DrawRect(plan.garage.Footprint, 0.1f);
            Gizmos.color = new Color(0.7f, 0.7f, 0.7f, 0.8f);
            if (plan.driveway.enabled) { DrawRect(plan.driveway.Lane, 0.08f); if (!plan.driveway.pad.IsEmpty) DrawRect(plan.driveway.pad, 0.08f); }
            Gizmos.color = new Color(0.2f, 1f, 0.3f, 0.9f);
            foreach (var run in plan.fences.runs)
                for (int i = 0; i + 1 < run.points.Count; i++)
                    Gizmos.DrawLine(new Vector3(run.points[i].x, 0.3f, run.points[i].y), new Vector3(run.points[i + 1].x, 0.3f, run.points[i + 1].y));
            Gizmos.matrix = m;
        }

        static void DrawRect(LotRect r, float y)
        {
            Vector3 a = new Vector3(r.xMin, y, r.zMin), b = new Vector3(r.xMax, y, r.zMin), c = new Vector3(r.xMax, y, r.zMax), d = new Vector3(r.xMin, y, r.zMax);
            Gizmos.DrawLine(a, b); Gizmos.DrawLine(b, c); Gizmos.DrawLine(c, d); Gizmos.DrawLine(d, a);
        }
    }
}
