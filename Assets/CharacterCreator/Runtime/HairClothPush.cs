using System.Collections.Generic;
using UnityEngine;

namespace SlopCreator.Characters
{
    /// <summary>
    /// Long hair over clothes. Hairstyles are grown around the bare body, so locs and braids lie on the skin; a tee, hoodie or jacket stands
    /// 1-5 cm off it and the strands then hang INSIDE the garment (dark streaks on a white shirt). Every hair mesh therefore carries a shape,
    /// <see cref="Shape"/> (tools/blender_scripts/make_hair.py), that lifts the strands lying over the chest, belly, back and shoulders outward
    /// along the body's surface by <see cref="Unit"/> meters at weight 1 (nothing near the neck and head, nothing for glued hair). This class
    /// measures how far the worn tops stand off the body and sets the shape's weight to match: a tank top barely lifts, an oversized hoodie
    /// lifts a lot, a bare chest nothing. The weight lives in <see cref="CharacterBlendshapes"/>, so a hairstyle chosen later gets it too.
    /// </summary>
    public static class HairClothPush
    {
        public const string Shape = "HairClothPush";
        /// <summary>Meters of lift at weight 1: make_hair.py CLOTH_PUSH_UNIT (keep both the same).</summary>
        public const float Unit = 0.025f;
        /// <summary>
        /// The whole lift under a hoodie (make_hair.py hood_push, 2026-11-29): the hood lies down on the upper back and stands out up to
        /// ~7 cm, where <see cref="Shape"/> does nothing (it leaves the neck alone), so braids and locs ran into the hood and came out under
        /// it. At weight 1 it lifts the torso like <see cref="Shape"/> at <see cref="HoodLift"/> and bends the strands out over the hood.
        /// </summary>
        public const string HoodShape = "HairHoodPush";
        /// <summary>The torso lift built into <see cref="HoodShape"/> (make_hair.py HOOD_PUSH_TORSO: keep both the same).</summary>
        public const float HoodLift = 0.032f;
        /// <summary>
        /// Hair over a standing collar (2026-12-02: the lavender puffer's collar sat on the braids at the nape and they came out under it):
        /// at weight 1 the strands round the neck move <see cref="CollarUnit"/> m out from the neck's axis (make_hair.py collar_push), spread
        /// along each strand. Its weight is how far the worn collar stands off the neck (<see cref="CollarStandOff"/>).
        /// </summary>
        public const string CollarShape = "HairCollarPush";
        /// <summary>make_hair.py COLLAR_PUSH_UNIT (keep both the same).</summary>
        public const float CollarUnit = 0.030f;
        /// <summary>A collar this close to the neck (a crew or a jersey's neck band) leaves the hair alone.</summary>
        const float CollarFree = 0.010f;
        /// <summary>
        /// Hair settled by XPBD directly over a fur-hooded puffer (tools/blender_scripts/hair_sim.py + fur_ruff.py): carries the full
        /// drape over the puffer torso, shoulders, and compressed fur ruff in one exact pose, replacing the linear HoodPush + FurUnderHair
        /// press/cut-strip workaround whenever the hair mesh provides it.
        /// </summary>
        public const string RuffShape = "HairRuffPush";
        /// <summary>
        /// Fallback peak height (m) for hair meshes that predate <see cref="RuffShape"/>.
        /// </summary>
        const float HoodPeak = 0.070f;

        /// <summary>Whether a worn model is a top whose hood lies down on the back (every hoodie: garment_fit.add_hoodie_details).</summary>
        public static bool Hooded(GameObject model) => model != null && model.name.StartsWith("hoodie_", System.StringComparison.OrdinalIgnoreCase);
        /// <summary>Which share of the garment's torso vertices must stand off no further than the lift (0.7: most strands clear it).</summary>
        const float Share = 0.7f;
        const float Cell = 0.02f, MaxDistance = 0.12f;

        public const string FitHeavy = "HairClothFit_Heavy";
        public const string FitMuscle = "HairClothFit_Muscle";
        public const string FitBust = "HairClothFit_Bust";
        public const string FitBelly = "HairClothFit_Belly";

        /// <summary>
        /// The fit to the worn garment itself (2026-12-06, the owner's screenshots of the black puffer: braids into the high stand collar at
        /// the nape and out under it, locs behind the open front panel). The shapes above only lift by numbers measured on the garment (the
        /// torso's 70th percentile, the collar's 85th) along fixed directions, and the collar band of <see cref="CollarShape"/> fades out
        /// 6.5-9.5 cm over the neck where a tall stand collar still stands (neck + 8.4 cm, 2.6 cm over the Head bone). This one casts rays
        /// from the hair at the worn outerwear / standing collar (out from the neck's axis round the neck, out from the torso below it) and
        /// lifts every strand still under the cloth to <see cref="BaseClearance"/> outside it, rising gradually up the strand above the
        /// collar so it falls over the collar's top (<see cref="ComputeBaseFit"/>). Baked into the fitted copy's vertices (no weight to
        /// keep); the body-shape fits are measured on top of it. Only hanging hair (a mesh with <see cref="CollarShape"/>), only under
        /// outerwear or a standing collar, and only when strands are really under the cloth: plain tees make no copy.
        /// </summary>
        public const string FitBase = "HairClothFit_Base";
        const int BaseBit = 16;
        /// <summary>Switch for <see cref="FitBase"/> (look-dev, before / after).</summary>
        public static bool BaseFit = true;
        /// <summary>How far outside the cloth a lifted strand ends (m).</summary>
        public const float BaseClearance = 0.006f;

        static readonly (string bodyShape, string fitShape, int bit)[] FitShapes =
        {
            ("BodyHeavy", FitHeavy, 1),
            ("BodyBodybuilderSize", FitMuscle, 2),
            ("BodySuperBreast", FitBust, 4),
            ("BodyPregnant", FitBelly, 8),
        };

        /// <summary>On a hair part with a fitted copy: its count on the (shared) copy and on the cached deltas it was built from go with
        /// the part. ExecuteAlways (2026-12-04, work/hair_memory) like <see cref="OwnedMesh"/>: without it OnDestroy never ran in edit
        /// mode, so every character an editor batch made and destroyed (sheets, scans, films) left its copy behind (DontSave, never
        /// unloaded: 58 MB for box braids).</summary>
        [ExecuteAlways]
        sealed class HairFitHost : MonoBehaviour
        {
            public Mesh origMesh;
            public Mesh fittedMesh;
            public GameObject primaryModel;
            public int fittedMask;
            /// <summary>The hood state the fit was made for (part of every fit key: a hoodie swapped for a tee under the same outerwear
            /// keeps the primary model but needs another fit).</summary>
            public bool hooded;
            /// <summary>The fit deltas this hair part holds (FitDeltaCache entries counted as used while it lives).</summary>
            public readonly List<FitKey> keys = new List<FitKey>();
            /// <summary>The shared copy <see cref="fittedMesh"/> is (<see cref="AcquireFitted"/>): null when there is none, or for a copy
            /// made before a domain reload (entering play mode keeps the mesh, not this).</summary>
            [System.NonSerialized] internal FittedMesh shared;

            void OnDestroy()
            {
#if UNITY_EDITOR
                // the edit-mode scene torn down to enter play mode comes back with its references: keep the copy as before
                if (!Application.isPlaying && UnityEditor.EditorApplication.isPlayingOrWillChangePlaymode) return;
#endif
                ReleaseFitted();
            }

            /// <summary>Lets go of the fitted copy (counted down: other characters may still wear it) and of the cached deltas it was
            /// built from.</summary>
            public void ReleaseFitted()
            {
                if (keys.Count > 0) ReleaseFits(keys);
                if (fittedMesh == null && shared == null) return;
                if (shared != null) ReleaseFittedMesh(shared);
                // a copy made before a domain reload has no count: destroyed unless another hair part still shows it
                else if (!WornElsewhere(fittedMesh, this)) Kill(fittedMesh);
                shared = null;
                fittedMesh = null;
                fittedMask = 0;
            }
        }

        // Caches (2026-12-04, work/hair_memory/STATUS.md). Keyed by EntityId, never by the Mesh / model itself: a static dictionary
        // holding the object kept every hair and garment model a character ever wore loaded for the whole game (Resources.UnloadUnusedAssets
        // could not let them go). The stand-off values are a float per garment mesh (cleared past MaxStandOffs entries); the fit deltas
        // (a Vector3 per hair vertex, ~2-15 MB each) count the hair parts that use them and are dropped once none does, beyond
        // FitCacheBudgetBytes of recently used ones kept for the next character in the same hair and top.
        static readonly Dictionary<EntityId, float> Cache = new Dictionary<EntityId, float>();
        const int MaxStandOffs = 4096;

        internal readonly struct FitKey : System.IEquatable<FitKey>
        {
            public readonly EntityId hair, top;
            public readonly string bodyShape;
            public readonly bool hooded;

            public FitKey(Mesh hair, GameObject top, string bodyShape, bool hooded)
            {
                this.hair = hair != null ? hair.GetEntityId() : EntityId.None;
                this.top = top != null ? top.GetEntityId() : EntityId.None;
                this.bodyShape = bodyShape ?? "";
                this.hooded = hooded;
            }

            public bool Equals(FitKey o) => hair == o.hair && top == o.top && hooded == o.hooded && bodyShape == o.bodyShape;
            public override bool Equals(object o) => o is FitKey k && Equals(k);
            public override int GetHashCode() => System.HashCode.Combine(hair, top, bodyShape, hooded);
        }

        sealed class FitEntry
        {
            public Vector3[] delta;
            public int users;
            public long used;
        }

        static readonly Dictionary<FitKey, FitEntry> FitDeltaCache = new Dictionary<FitKey, FitEntry>();
        static long _fitClock;

        /// <summary>How much of the fit deltas no character uses any more stays cached (bytes; 0 = drop each as soon as it is unused).
        /// Setting it trims at once (2026-12-07: a lowered budget used to keep the idle entries until the next release, which then
        /// dropped deltas cached long before).</summary>
        public static long FitCacheBudgetBytes
        {
            get => _fitCacheBudget;
            set
            {
                _fitCacheBudget = value;
                TrimFits();
            }
        }
        static long _fitCacheBudget = 48L << 20;

        /// <summary>Fit deltas cached now, in use and not: for memory reports and tests.</summary>
        public static (int entries, int used, long bytes, long unusedBytes) FitCacheStats
        {
            get
            {
                int n = 0, used = 0;
                long bytes = 0, unused = 0;
                foreach (var e in FitDeltaCache.Values)
                {
                    n++;
                    long b = Bytes(e);
                    bytes += b;
                    if (e.users > 0) used++;
                    else unused += b;
                }
                return (n, used, bytes, unused);
            }
        }

        static long Bytes(FitEntry e) => e.delta != null ? e.delta.LongLength * 12L : 0L;

        /// <summary>The delta for a key (computed the first time), counted as used until <see cref="ReleaseFits"/>.</summary>
        static Vector3[] AcquireFit(FitKey key, System.Func<Vector3[]> compute)
        {
            if (!FitDeltaCache.TryGetValue(key, out var e))
            {
                e = new FitEntry { delta = compute() };
                FitDeltaCache[key] = e;
            }
            e.users++;
            e.used = ++_fitClock;
            return e.delta;
        }

        static void ReleaseFits(List<FitKey> keys)
        {
            foreach (var k in keys)
                if (FitDeltaCache.TryGetValue(k, out var e) && e.users > 0) e.users--;
            keys.Clear();
            TrimFits();
        }

        /// <summary>Drops the oldest unused deltas until the unused ones fit <see cref="FitCacheBudgetBytes"/> (and at most 256 stay).</summary>
        static void TrimFits()
        {
            long unused = 0;
            int idle = 0;
            foreach (var e in FitDeltaCache.Values)
                if (e.users == 0)
                {
                    unused += Bytes(e);
                    idle++;
                }
            if (unused <= FitCacheBudgetBytes && idle <= 256) return;
            var order = new List<KeyValuePair<FitKey, FitEntry>>();
            foreach (var kv in FitDeltaCache)
                if (kv.Value.users == 0) order.Add(kv);
            order.Sort((a, b) => a.Value.used.CompareTo(b.Value.used));
            foreach (var kv in order)
            {
                if (unused <= FitCacheBudgetBytes && idle <= 256) break;
                unused -= Bytes(kv.Value);
                idle--;
                FitDeltaCache.Remove(kv.Key);
            }
        }

        // Fitted copies, shared (2026-12-05, work/spawn_share/STATUS.md). Everyone in the same hair over the same top (primary model),
        // with the same hood state and the same body shapes fitted, wears ONE copy: the hair mesh with the same cached deltas added, so
        // the same bits a copy of their own would hold. Before, every character made its own: a silk press is a 90 MB copy and ~130 ms
        // of a spawn (Object.Instantiate of the hair mesh ~95 ms, the fit shapes ~30 ms). A copy counts the hair parts wearing it; the
        // last IdleFittedMeshes no one wears any more stay for the next character in that hair and top.

        internal readonly struct FittedKey : System.IEquatable<FittedKey>
        {
            public readonly EntityId hair, top;
            public readonly bool hooded;
            public readonly int mask;

            public FittedKey(Mesh hair, GameObject top, bool hooded, int mask)
            {
                this.hair = hair != null ? hair.GetEntityId() : EntityId.None;
                this.top = top != null ? top.GetEntityId() : EntityId.None;
                this.hooded = hooded;
                this.mask = mask;
            }

            public bool Equals(FittedKey o) => hair == o.hair && top == o.top && hooded == o.hooded && mask == o.mask;
            public override bool Equals(object o) => o is FittedKey k && Equals(k);
            public override int GetHashCode() => System.HashCode.Combine(hair, top, hooded, mask);
        }

        internal sealed class FittedMesh
        {
            public Mesh mesh;
            public FittedKey key;
            /// <summary>The fit shapes added, in order, and their deltas: the fit cache's own arrays (compared by identity: a delta
            /// computed again is another array, and then a new copy is made from it, as before).</summary>
            public string[] shapes;
            public Vector3[][] deltas;
            public int users;
            public long used;
            /// <summary>Still the copy for its key in <see cref="Fitted"/> (an unlisted one goes when its last wearer does).</summary>
            public bool listed;
        }

        static readonly Dictionary<FittedKey, FittedMesh> Fitted = new Dictionary<FittedKey, FittedMesh>();

        /// <summary>How many fitted copies no character wears any more stay for the next character in that hair and top (each one a copy
        /// of the whole hair mesh, 15-90 MB, so one by default: a character despawned and spawned again; 0 = destroy each as soon as no one
        /// wears it). <see cref="ReleaseUnused"/> (SlopCharacters.ReleaseUnused) lets them go now.</summary>
        public static int IdleFittedMeshes = 1;

        /// <summary>Fitted copies alive now: how many, how many are worn and by how many hair parts, how many are idle.</summary>
        public static (int copies, int worn, int wearers, int idle) FittedStats
        {
            get
            {
                int n = 0, worn = 0, wearers = 0, idle = 0;
                foreach (var e in Fitted.Values)
                {
                    if (e.mesh == null) continue;
                    n++;
                    if (e.users > 0) { worn++; wearers += e.users; }
                    else idle++;
                }
                return (n, worn, wearers, idle);
            }
        }

        /// <summary>Lets go of every fitted copy and fit delta no character uses now (a scene change, low memory): the next character
        /// in that hair and top makes them again.</summary>
        public static void ReleaseUnused()
        {
            int keep = IdleFittedMeshes;
            long budget = _fitCacheBudget;
            IdleFittedMeshes = 0;
            _fitCacheBudget = 0;
            try
            {
                TrimFitted();
                TrimFits();
            }
            finally
            {
                IdleFittedMeshes = keep;
                _fitCacheBudget = budget;
            }
        }

        /// <summary>The hair mesh a fitted copy was made from (its own id for any other mesh): the strand build reads the same colors,
        /// UVs and triangles from either.</summary>
        public static EntityId SourceId(Mesh mesh)
        {
            if (mesh == null) return EntityId.None;
            foreach (var e in Fitted.Values)
                if (e.mesh == mesh) return e.key.hair;
            return mesh.GetEntityId();
        }

        /// <summary>The copy for this hair, top, hood and set of fitted body shapes, with these deltas: the one already made (counted
        /// once more) or a new one.</summary>
        static FittedMesh AcquireFitted(Mesh orig, GameObject top, bool hooded, int mask, List<(string fitShape, Vector3[] d)> deltas)
        {
            var key = new FittedKey(orig, top, hooded, mask);
            if (Fitted.TryGetValue(key, out var e))
            {
                if (e.mesh != null && SameDeltas(e, deltas))
                {
                    e.users++;
                    e.used = ++_fitClock;
                    return e;
                }
                Unlist(e);   // destroyed elsewhere, or made from deltas since dropped and computed again: a new copy takes the key
            }
            var copy = Object.Instantiate(orig);
            copy.name = orig.name + " (cloth-fit)";
            copy.hideFlags = HideFlags.DontSave;
            var shapes = new string[deltas.Count];
            var arrays = new Vector3[deltas.Count][];
            for (int d = 0; d < deltas.Count; d++)
            {
                if (deltas[d].fitShape == FitBase)
                {
                    // the garment fit is always on: in the copy's own vertices (the follow / lift shapes are deltas, they ride on it)
                    var v = copy.vertices;
                    var bd = deltas[d].d;
                    for (int i = 0; i < v.Length && i < bd.Length; i++) v[i] += bd[i];
                    copy.vertices = v;
                    copy.RecalculateBounds();
                }
                else copy.AddBlendShapeFrame(deltas[d].fitShape, 100f, deltas[d].d, null, null);
                shapes[d] = deltas[d].fitShape;
                arrays[d] = deltas[d].d;
            }
            e = new FittedMesh { mesh = copy, key = key, shapes = shapes, deltas = arrays, users = 1, used = ++_fitClock, listed = true };
            Fitted[key] = e;
            TrimFitted();
            return e;
        }

        static bool SameDeltas(FittedMesh e, List<(string fitShape, Vector3[] d)> deltas)
        {
            if (e.shapes == null || e.shapes.Length != deltas.Count) return false;
            for (int d = 0; d < deltas.Count; d++)
                if (e.shapes[d] != deltas[d].fitShape || !ReferenceEquals(e.deltas[d], deltas[d].d)) return false;
            return true;
        }

        static void ReleaseFittedMesh(FittedMesh e)
        {
            if (e.users > 0) e.users--;
            e.used = ++_fitClock;
            if (e.users > 0) return;
            if (!e.listed || e.mesh == null) Kill(e);
            else TrimFitted();
        }

        /// <summary>Destroys the idle copies used longest ago beyond <see cref="IdleFittedMeshes"/>.</summary>
        static void TrimFitted()
        {
            int keep = Mathf.Max(0, IdleFittedMeshes);
            int idle = 0;
            foreach (var e in Fitted.Values)
                if (e.users == 0) idle++;
            if (idle <= keep) return;
            var order = new List<FittedMesh>();
            foreach (var e in Fitted.Values)
                if (e.users == 0) order.Add(e);
            order.Sort((a, b) => a.used.CompareTo(b.used));
            for (int i = 0; i < order.Count && idle > keep; i++, idle--) Kill(order[i]);
        }

        /// <summary>Takes a copy off its key; one nobody wears goes now, a worn one when its last wearer lets go.</summary>
        static void Unlist(FittedMesh e)
        {
            if (Fitted.TryGetValue(e.key, out var now) && now == e) Fitted.Remove(e.key);
            e.listed = false;
            if (e.users <= 0) Kill(e);
        }

        static void Kill(FittedMesh e)
        {
            if (Fitted.TryGetValue(e.key, out var now) && now == e) Fitted.Remove(e.key);
            e.listed = false;
            Kill(e.mesh);
            e.mesh = null;
            e.deltas = null;
        }

        static void Kill(Mesh m)
        {
            if (m == null) return;
            if (Application.isPlaying) Object.Destroy(m); else Object.DestroyImmediate(m);
        }

        /// <summary>Whether another hair part still shows this mesh (for a copy from before a domain reload, which has no count).</summary>
        static bool WornElsewhere(Mesh mesh, HairFitHost self)
        {
            if (mesh == null) return false;
            foreach (var h in Object.FindObjectsByType<HairFitHost>(FindObjectsInactive.Include))
                if (h != null && h != self && h.fittedMesh == mesh) return true;
            return false;
        }

        /// <summary>Set the shape's weight from the tops worn now. <paramref name="layers"/>: the parts slot and the model of each worn top
        /// or outer layer (empty = nothing worn over the torso: no lift).</summary>
        public static void Update(GameObject character, CharacterParts parts, IEnumerable<(string partSlot, GameObject model)> layers, bool hoodUnderHair = false)
        {
            FarShapes.RestoreAll(character); // far copies off: this reads and copies the renderers' own meshes (FarShapes)
            var shapes = character.GetComponent<CharacterBlendshapes>();
            if (shapes == null) return;
            float standOff = 0f, collar = 0f, ruff = 0f;
            bool hooded = false;
            GameObject topModel = null, outerModel = null;
            IReadOnlyList<SkinnedMeshRenderer> topWorn = null, outerWorn = null;
            var body = BodyBind.BodyRenderer(character);
            var bind = BodyBind.Of(body);
            if (body != null && bind != null && parts != null && layers != null)
            {
                foreach (var (slot, model) in layers)
                {
                    var worn = parts.Get(slot);
                    if (worn.Count == 0 || model == null) continue;
                    if (slot == "ClothOuterwear") { outerModel = model; outerWorn = worn; }
                    else if (slot == "ClothTop" && topModel == null) { topModel = model; topWorn = worn; }
                    bool hood = Hooded(model);
                    hooded |= hood;
                    var sources = model.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                    for (int i = 0; i < sources.Length; i++)
                    {
                        var part = worn[Mathf.Min(i, worn.Count - 1)];
                        standOff = Mathf.Max(standOff, StandOff(sources[i].sharedMesh, part, body, bind));
                        // a hoodie's roll round the neck is in the hood shape already (and is cut away under long hair)
                        if (!hood) collar = Mathf.Max(collar, CollarStandOff(sources[i].sharedMesh, part, body, bind, sources[i].sharedMaterials));
                        ruff = Mathf.Max(ruff, RuffStandOff(sources[i], part, body, bind));
                    }
                }
            }
            var primaryModel = outerModel != null ? outerModel : topModel;
            var primaryWorn = outerWorn != null ? outerWorn : topWorn;
            // under a hoodie the hood shape carries the lift; the cloth shape only adds what a thicker layer over it still needs. Under long
            // braids / locs / twists the hood is left out (HoodTrim) and the hair hangs over the hoodie like over any top
            hooded &= !hoodUnderHair;
            bool useRuff = ruff > 0.02f && shapes.Has(RuffShape);
            if (useRuff)
            {
                // Real XPBD-settled pose directly over the fur-hooded puffer (with FurUnderLongHair compressed): no linear stack needed.
                shapes.Set(RuffShape, 1f);
                shapes.Set(HoodShape, 0f);
                shapes.Set(Shape, 0f);
                shapes.Set(CollarShape, 0f);
                UpdateBodyFit(parts, shapes, body, bind, null, null, 0f, 0f, 0f, false);
                return;
            }
            shapes.Set(RuffShape, 0f);
            float hoodWeight = hooded ? 1f : 0f;
            // Fallback for hairstyles that do not carry HairRuffPush yet
            if (ruff > 0.02f) hoodWeight = Mathf.Max(hoodWeight, Mathf.Min(Mathf.Clamp(ruff / HoodPeak, 0f, 1.5f), Mathf.Max(1f, standOff / HoodLift)));
            float clothWeight = Mathf.Clamp((standOff - HoodLift * hoodWeight) / Unit, 0f, 2f);
            float collarWeight = Mathf.Clamp((collar - CollarFree) / CollarUnit, 0f, 3f);
            shapes.Set(HoodShape, hoodWeight);
            shapes.Set(Shape, clothWeight);
            shapes.Set(CollarShape, collarWeight);
            if (LogFits && (standOff > 0f || collar > 0f))
                Debug.Log($"[HairClothPush] {(primaryModel != null ? primaryModel.name : "-")}: torso stands {standOff * 100f:0.0} cm off, collar {collar * 100f:0.0} cm " +
                          $"-> {Shape} {clothWeight:0.00}, {CollarShape} {collarWeight:0.00}, {HoodShape} {hoodWeight:0.00}");
            // the garment fit (FitBase): under outerwear or a standing collar
            bool baseWanted = BaseFit && primaryModel != null && (primaryModel == outerModel || collarWeight > 0.05f);
            UpdateBodyFit(parts, shapes, body, bind, primaryModel, primaryWorn, clothWeight, hoodWeight, collarWeight, baseWanted);
        }

        /// <summary>Whether a mesh carries a shape (importer prefixes ignored).</summary>
        static bool HasShape(Mesh m, string shape)
        {
            if (m == null) return false;
            for (int s = 0; s < m.blendShapeCount; s++)
                if (CharacterBlendshapes.CleanName(m.GetBlendShapeName(s)) == shape) return true;
            return false;
        }

        static readonly Dictionary<EntityId, float> CollarCache = new Dictionary<EntityId, float>();
        static readonly Dictionary<EntityId, float> RuffCache = new Dictionary<EntityId, float>();

        static void Remember(Dictionary<EntityId, float> cache, Mesh mesh, float value)
        {
            if (cache.Count >= MaxStandOffs) cache.Clear();
            cache[mesh.GetEntityId()] = value;
        }

        /// <summary>Whether a worn piece has a fur trim (a material named *Fur*).</summary>
        public static bool HasFur(SkinnedMeshRenderer src) =>
            src != null && src.sharedMaterials != null && System.Array.Exists(src.sharedMaterials, m => m != null && m.name.Contains("Fur"));

        /// <summary>How far a garment's fur trim stands off the skin behind and beside the neck (meters, 90th percentile of the fur's
        /// vertices from 8 cm under the neck's base to 10 cm up, behind the front of the neck, within 18 cm of the middle; 0 without fur).
        /// Measured once per garment mesh, in the bind pose.</summary>
        public static float RuffStandOff(SkinnedMeshRenderer src, SkinnedMeshRenderer worn, SkinnedMeshRenderer body, BodyBind bind)
        {
            var mesh = src != null ? src.sharedMesh : null;
            if (mesh == null || worn == null || !mesh.isReadable || !HasFur(src)) return 0f;
            if (RuffCache.TryGetValue(mesh.GetEntityId(), out var known)) return known;
            float result = 0f;
            var toBody = PersonalFace.PartToBody(worn, mesh, body, bind);
            if (toBody.HasValue)
            {
                var neck = bind.Bone("Neck");
                float lo = neck.y - 0.08f, hi = neck.y + 0.10f;
                var grid = new Dictionary<Vector3Int, List<Vector3>>();
                foreach (var v in bind.Vertices)
                {
                    if (v.y < lo - 0.12f || v.y > hi + 0.12f || Mathf.Abs(v.x - neck.x) > 0.32f) continue;
                    var key = Key(v);
                    if (!grid.TryGetValue(key, out var list)) grid[key] = list = new List<Vector3>();
                    list.Add(v);
                }
                var verts = mesh.vertices;
                var fur = new HashSet<int>();
                var mats = src.sharedMaterials;
                for (int s = 0; s < mesh.subMeshCount && s < mats.Length; s++)
                    if (mats[s] != null && mats[s].name.Contains("Fur"))
                        foreach (int t in mesh.GetTriangles(s)) fur.Add(t);
                var distances = new List<float>();
                var M = toBody.Value;
                foreach (int i in fur)
                {
                    var p = M.MultiplyPoint3x4(verts[i]);
                    if (p.y < lo || p.y > hi || p.z > neck.z + 0.02f || Mathf.Abs(p.x - neck.x) > 0.18f) continue;
                    distances.Add(Nearest(grid, p));
                }
                if (distances.Count >= 30)
                {
                    distances.Sort();
                    result = distances[Mathf.RoundToInt((distances.Count - 1) * 0.90f)];
                }
                Debug.Log($"[HairClothPush] {mesh.name}: fur trim stands {result * 100f:0.0} cm off the skin behind the neck ({distances.Count} points)");
            }
            Remember(RuffCache, mesh, result);
            return result;
        }

        /// <summary>How far a garment's collar stands off the neck (meters, 85th percentile of its vertices from 3 cm under the neck's base
        /// to 10 cm up whose nearest skin is the neck itself: a standing collar or a fur ruff counts, a tee's shoulders do not; 0 when it has
        /// none). Measured once per garment mesh, in the bind pose.</summary>
        public static float CollarStandOff(Mesh mesh, SkinnedMeshRenderer worn, SkinnedMeshRenderer body, BodyBind bind, Material[] materials = null)
        {
            if (mesh == null || worn == null || !mesh.isReadable) return 0f;
            if (CollarCache.TryGetValue(mesh.GetEntityId(), out var known)) return known;
            float result = 0f;
            var toBody = PersonalFace.PartToBody(worn, mesh, body, bind);
            if (toBody.HasValue)
            {
                var neck = bind.Bone("Neck");
                float lo = neck.y - 0.03f, hi = neck.y + 0.10f;
                var grid = new Dictionary<Vector3Int, List<Vector3>>();
                foreach (var v in bind.Vertices)
                {
                    if (v.y < lo - 0.12f || v.y > hi + 0.12f || new Vector2(v.x - neck.x, v.z - neck.z).magnitude > 0.32f) continue;
                    var key = Key(v);
                    if (!grid.TryGetValue(key, out var list)) grid[key] = list = new List<Vector3>();
                    list.Add(v);
                }
                var distances = new List<float>();
                var verts = mesh.vertices;
                var M = toBody.Value;
                // (a fur ruff is measured on its own: RuffStandOff)
                var fur = new HashSet<int>();
                if (materials != null)
                    for (int s = 0; s < mesh.subMeshCount && s < materials.Length; s++)
                        if (materials[s] != null && materials[s].name.Contains("Fur"))
                            foreach (int t in mesh.GetTriangles(s)) fur.Add(t);
                for (int i = 0; i < verts.Length; i++)
                {
                    if (fur.Contains(i)) continue;
                    var p = M.MultiplyPoint3x4(verts[i]);
                    if (p.y < lo || p.y > hi || new Vector2(p.x - neck.x, p.z - neck.z).magnitude > 0.20f) continue;
                    float d = Nearest(grid, p, out var skin);
                    // only cloth over the neck (its nearest skin on the neck, not the shoulder top)
                    if (skin.y < neck.y - 0.015f || new Vector2(skin.x - neck.x, skin.z - neck.z).magnitude > 0.085f) continue;
                    distances.Add(d);
                }
                if (distances.Count >= 30)
                {
                    distances.Sort();
                    result = distances[Mathf.RoundToInt((distances.Count - 1) * 0.85f)];
                }
            }
            Remember(CollarCache, mesh, result);
            return result;
        }

        /// <summary>How far a garment's torso stands off the body skin (meters, <see cref="Share"/> of its vertices over the chest, belly
        /// and back are no further than this). Measured once per garment mesh, in the bind pose.</summary>
        public static float StandOff(Mesh mesh, SkinnedMeshRenderer worn, SkinnedMeshRenderer body, BodyBind bind)
        {
            if (mesh == null || worn == null || !mesh.isReadable) return 0f;
            if (Cache.TryGetValue(mesh.GetEntityId(), out var known)) return known;
            var toBody = PersonalFace.PartToBody(worn, mesh, body, bind);
            float result = toBody.HasValue ? Measure(mesh.vertices, toBody.Value, bind) : 0f;
            Remember(Cache, mesh, result);
            return result;
        }

        static Vector3[] ShapeDeltas(Mesh m, string shape)
        {
            if (string.IsNullOrEmpty(shape) || m == null) return null;
            for (int s = 0; s < m.blendShapeCount; s++)
            {
                if (CharacterBlendshapes.CleanName(m.GetBlendShapeName(s)) != shape) continue;
                var d = new Vector3[m.vertexCount];
                m.GetBlendShapeFrameVertices(s, m.GetBlendShapeFrameCount(s) - 1, d, null, null);
                return d;
            }
            return null;
        }

        static void UpdateBodyFit(CharacterParts parts, CharacterBlendshapes shapes, SkinnedMeshRenderer body, BodyBind bind,
            GameObject primaryModel, IReadOnlyList<SkinnedMeshRenderer> primaryWorn, float clothWeight, float hoodWeight, float collarWeight,
            bool baseWanted)
        {
            if (parts == null || shapes == null) return;
            var hairWorn = parts.Get("Hair");
            if (hairWorn.Count == 0) return;

            int bodyMask = 0;
            for (int f = 0; f < FitShapes.Length; f++)
                if (shapes.Get(FitShapes[f].bodyShape) > 0.02f) bodyMask |= FitShapes[f].bit;

            bool hooded = hoodWeight > 0.5f;
            bool changed = false;
            for (int i = 0; i < hairWorn.Count; i++)
            {
                var r = hairWorn[i];
                if (r == null || r.sharedMesh == null) continue;

                var host = r.GetComponent<HairFitHost>();
                // the hair's own mesh (a fitted copy shown now stands for the mesh it was made from); only hanging hair gets the garment fit
                var own = host != null && (r.sharedMesh == host.origMesh || r.sharedMesh == host.fittedMesh) ? host.origMesh : r.sharedMesh;
                int activeMask = bodyMask | (baseWanted && HasShape(own, CollarShape) ? BaseBit : 0);
                if (primaryModel == null || body == null || bind == null || primaryWorn == null || primaryWorn.Count == 0)
                {
                    if (host != null)
                    {
                        if (r.sharedMesh == host.fittedMesh && host.origMesh != null)
                        {
                            r.sharedMesh = host.origMesh;
                            changed = true;
                        }
                        // no longer shown: let go of the copy and its deltas (2026-12-07: they stayed counted as worn until the character
                        // went; a character putting the same top on again finds the idle copy, IdleFittedMeshes)
                        if (r.sharedMesh != host.fittedMesh) host.ReleaseFitted();
                        host.primaryModel = null;
                    }
                    continue;
                }

                if (host == null)
                {
                    if (activeMask == 0) continue;
                    host = r.gameObject.AddComponent<HairFitHost>();
                    host.origMesh = r.sharedMesh;
                }
                else if (r.sharedMesh != host.origMesh && r.sharedMesh != host.fittedMesh)
                {
                    host.ReleaseFitted();
                    host.origMesh = r.sharedMesh;
                    host.primaryModel = null;
                }

                if (activeMask == 0 && host.fittedMesh == null)
                {
                    host.primaryModel = primaryModel;
                    continue;
                }

                bool sameLook = host.primaryModel == primaryModel && host.hooded == hooded;
                int targetMask = sameLook ? (host.fittedMask | activeMask) : activeMask;
                if (targetMask == 0)
                {
                    if (r.sharedMesh == host.fittedMesh && host.origMesh != null)
                    {
                        r.sharedMesh = host.origMesh;
                        changed = true;
                    }
                    if (r.sharedMesh != host.fittedMesh) host.ReleaseFitted();
                    host.primaryModel = primaryModel;
                    host.hooded = hooded;
                    continue;
                }

                if (sameLook && host.fittedMesh != null && (activeMask & ~host.fittedMask) == 0 && r.sharedMesh == host.fittedMesh)
                    continue;

                // the deltas the new copy is built from count as used (AcquireFit) before the old copy lets go of its own, so one both
                // share is never dropped in between
                var deltas = new List<(string fitShape, Vector3[] d)>();
                var keys = new List<FitKey>();
                // the garment fit first: the body-shape fits are measured with it applied (their key says so)
                Vector3[] baseDelta = null;
                if ((targetMask & BaseBit) != 0)
                {
                    var key = new FitKey(host.origMesh, primaryModel, "base", hooded);
                    baseDelta = AcquireFit(key, () => ComputeBaseFit(host.origMesh, r, primaryModel, primaryWorn, body, bind,
                        clothWeight, hoodWeight, collarWeight));
                    keys.Add(key);
                    if (baseDelta != null) deltas.Add((FitBase, baseDelta));
                }
                var under = baseDelta;
                for (int f = 0; f < FitShapes.Length; f++)
                {
                    if ((targetMask & FitShapes[f].bit) == 0) continue;
                    var bodyShape = FitShapes[f].bodyShape;
                    var key = new FitKey(host.origMesh, primaryModel, under != null ? bodyShape + "+base" : bodyShape, hooded);
                    var delta = AcquireFit(key, () => ComputeFitDelta(host.origMesh, r, primaryModel, primaryWorn, body, bind,
                        bodyShape, clothWeight, hoodWeight, collarWeight, under));
                    keys.Add(key);
                    if (delta != null) deltas.Add((FitShapes[f].fitShape, delta));
                }

                if (deltas.Count == 0)
                {
                    ReleaseFits(keys);   // no copy is built from them
                    if (r.sharedMesh == host.fittedMesh && host.origMesh != null)
                    {
                        r.sharedMesh = host.origMesh;
                        changed = true;
                    }
                    if (r.sharedMesh != host.fittedMesh) host.ReleaseFitted();   // the old look's copy is no longer shown
                    host.primaryModel = primaryModel;
                    host.hooded = hooded;
                    host.fittedMask = targetMask;
                    continue;
                }

                // the copy (shared: AcquireFitted) is counted before the old one lets go, so one both use is never destroyed in between
                var fitted = AcquireFitted(host.origMesh, primaryModel, hooded, targetMask, deltas);
                host.ReleaseFitted();
                host.keys.AddRange(keys);
                host.shared = fitted;
                host.fittedMesh = fitted.mesh;
                host.primaryModel = primaryModel;
                host.hooded = hooded;
                host.fittedMask = targetMask;
                r.sharedMesh = fitted.mesh;
                changed = true;
            }
            if (changed) shapes.Build(true);
        }

        // ---------- the fit to the body shapes ----------
        // 2026-12-05 (work/spawn_speed/STATUS.md): a first spawn in long card hair under a jacket spent ~32 s here (a woman in a silk press
        // with two body shapes). Most of it was finding the hair's neighbours, again for every shape: a HashSet<long> of edge keys with
        // long's own hash (lo ^ hi) goes quadratic (LongKeys); then a HashSet per ray. The same math, arranged to run fast: the neighbours
        // and seams are read once per hair mesh (HairTopology), the triangles also sit in 1 cm height bands (a ray is level, and it can
        // only meet a triangle within a fraction of a millimetre of the triangle's own heights: FitYPad / FitYSlack keep more), each ray
        // still tests only triangles of the old 4 cm cells, in the old Vector3 steps (RayTriangle), and the rays and the smoothing passes
        // run on every core. The deltas come out the same to the bit (work/spawn_speed: the old code next to this one, 29 of 29 fits).

        /// <summary>Cells across (x, z) of the garment's triangles, as the fit always used them (m).</summary>
        const float FitCell = 0.04f;
        /// <summary>Height bands of the garment's triangles (m): a ray only looks in the band of its own height.</summary>
        const float FitBand = 0.01f;
        /// <summary>A triangle is in every band within FitYPad + FitYSlack x its height of its heights (m): a ray meets it, with the
        /// test's slack at its edges, within ~0.1 mm of them (the slack covers the rounding on the thinnest slivers the fit keeps).</summary>
        const float FitYPad = 0.002f, FitYSlack = 0.12f;

        /// <summary>A hair mesh's vertices, its neighbours (in the order its triangles first name them: the smoothing adds them up in
        /// that order) and its seams (vertices at one position, rounded to 0.01 mm), read once per mesh for every top and body shape.</summary>
        sealed class HairTopology
        {
            public int vertexCount;
            public long indexCount;
            public Vector3[] verts;
            public int[] adjStart, adj;
            public int[] seamStart, seam;
        }

        /// <summary>The last few hair meshes' topologies (~12 MB for a 300k-vertex card style).</summary>
        static readonly LruCache<EntityId, HairTopology> Topologies = new LruCache<EntityId, HairTopology>(4);

        static HairTopology TopologyOf(Mesh mesh)
        {
            long indices = 0;
            for (int sm = 0; sm < mesh.subMeshCount; sm++) indices += mesh.GetIndexCount(sm);
            var id = mesh.GetEntityId();
            if (Topologies.TryGetValue(id, out var known) && known.vertexCount == mesh.vertexCount && known.indexCount == indices) return known;

            var verts = mesh.vertices;
            int n = verts.Length;
            // each edge once, added to both ends in the order the triangles name it
            var lists = new List<int>[n];
            var edgeKeys = new HashSet<long>(LongKeys.Instance);
            void AddEdge(int a, int b)
            {
                if (a == b) return;
                int lo = a < b ? a : b, hi = a < b ? b : a;
                long ek = ((long)lo << 32) | (uint)hi;
                if (!edgeKeys.Add(ek)) return;
                (lists[a] ??= new List<int>()).Add(b);
                (lists[b] ??= new List<int>()).Add(a);
            }
            for (int sm = 0; sm < mesh.subMeshCount; sm++)
            {
                var tris = mesh.GetTriangles(sm);
                for (int t = 0; t + 2 < tris.Length; t += 3)
                {
                    AddEdge(tris[t], tris[t + 1]);
                    AddEdge(tris[t + 1], tris[t + 2]);
                    AddEdge(tris[t + 2], tris[t]);
                }
            }
            var adjStart = new int[n + 1];
            for (int i = 0; i < n; i++) adjStart[i + 1] = adjStart[i] + (lists[i] != null ? lists[i].Count : 0);
            var adj = new int[adjStart[n]];
            for (int i = 0; i < n; i++) lists[i]?.CopyTo(adj, adjStart[i]);

            var groups = new Dictionary<Vector3Int, List<int>>(n);
            for (int i = 0; i < n; i++)
            {
                var p = verts[i];
                var pk = new Vector3Int(Mathf.RoundToInt(p.x * 100000f), Mathf.RoundToInt(p.y * 100000f), Mathf.RoundToInt(p.z * 100000f));
                if (!groups.TryGetValue(pk, out var g)) groups[pk] = g = new List<int>(2);
                g.Add(i);
            }
            var seamStart = new List<int> { 0 };
            var seam = new List<int>();
            foreach (var g in groups.Values)
            {
                if (g.Count < 2) continue;
                seam.AddRange(g);
                seamStart.Add(seam.Count);
            }
            var topo = new HairTopology
            {
                vertexCount = n, indexCount = indices, verts = verts,
                adjStart = adjStart, adj = adj, seamStart = seamStart.ToArray(), seam = seam.ToArray(),
            };
            Topologies[id] = topo;
            return topo;
        }

        /// <summary>Every vertex of a seam takes the seam's largest value.</summary>
        static void SyncSeams(float[] arr, HairTopology topo)
        {
            var start = topo.seamStart;
            var seam = topo.seam;
            for (int g = 0; g + 1 < start.Length; g++)
            {
                float m = 0f;
                for (int k = start[g]; k < start[g + 1]; k++) if (arr[seam[k]] > m) m = arr[seam[k]];
                for (int k = start[g]; k < start[g + 1]; k++) arr[seam[k]] = m;
            }
        }

        /// <summary>The garment triangles a fit ray can meet, by (x, z) cell of <see cref="FitCell"/> and height band of
        /// <see cref="FitBand"/>.</summary>
        sealed class FitGrid
        {
            public int x0, z0, y0, nx, nz, ny;
            /// <summary>The triangles of cell ((x - x0) * ny + (band - y0)) * nz + (z - z0): cells[start[c] .. start[c + 1]).</summary>
            public int[] start, cells;
            /// <summary>Per triangle its corners a, b, c (3 per triangle) and its unit normal, as the test always read them.</summary>
            public Vector3[] corner, normal;
            /// <summary>Per triangle its lowest height - pad and highest height + pad (2 per triangle).</summary>
            public float[] span;
            /// <summary>Per triangle the old 4 cm cells of its lowest and highest point (a ray tests no triangle the old grid didn't).</summary>
            public int[] cellY;
            public int count;

            public int Cell(int x, int band, int z) => ((x - x0) * ny + (band - y0)) * nz + (z - z0);
        }

        /// <summary>Each worker's own "tested this ray" stamps (a HashSet per ray was a third of the old fit's time).</summary>
        sealed class RayScratch
        {
            public readonly int[] stamp;
            public int id;
            public long rays, tests;
            public RayScratch(int triangles) => stamp = new int[System.Math.Max(1, triangles)];
        }

        const int FitChunk = 2048;

        /// <summary>body(from, to) over [0, n) in chunks, on every core when there is more than one chunk.</summary>
        static void ForChunks(int n, System.Action<int, int> body)
        {
            int chunks = (n + FitChunk - 1) / FitChunk;
            if (chunks <= 1)
            {
                if (n > 0) body(0, n);
                return;
            }
            System.Threading.Tasks.Parallel.For(0, chunks, c => body(c * FitChunk, System.Math.Min(n, (c + 1) * FitChunk)));
        }

        static Vector3[] ComputeFitDelta(Mesh hairMesh, SkinnedMeshRenderer hairSmr, GameObject primaryModel, IReadOnlyList<SkinnedMeshRenderer> primaryWorn,
            SkinnedMeshRenderer body, BodyBind bind, string bodyShape, float clothWeight, float hoodWeight, float collarWeight,
            Vector3[] baseDelta = null)
        {
            if (hairMesh == null || hairSmr == null || !hairMesh.isReadable || primaryModel == null || primaryWorn == null || primaryWorn.Count == 0) return null;
            var hairToBody = PersonalFace.PartToBody(hairSmr, hairMesh, body, bind);
            if (!hairToBody.HasValue) return null;
            var clock = System.Diagnostics.Stopwatch.StartNew();

            var bodyDeltas = ShapeDeltas(bind.mesh, bodyShape);
            var hShapeDeltas = ShapeDeltas(hairMesh, bodyShape);
            var bodyVerts = (Vector3[])bind.Vertices.Clone();
            if (bodyDeltas != null)
            {
                for (int i = 0; i < bodyVerts.Length && i < bodyDeltas.Length; i++)
                    bodyVerts[i] += bind.meshToBody.MultiplyVector(bodyDeltas[i]);
            }

            float hipY = bind.Bone("Hips").y;
            float armY = bind.Bone("LeftUpperArm").y;
            float neckY = bind.Has("Neck") ? bind.Bone("Neck").y : armY + 0.06f;
            float headY = bind.Has("Head") ? bind.Bone("Head").y : neckY + 0.08f;
            float chestY = bind.Has("Chest") ? bind.Bone("Chest").y : hipY + 0.25f;
            float halfArm = Mathf.Abs(bind.Bone("RightUpperArm").x - bind.Bone("LeftUpperArm").x) * 0.5f;
            float low = hipY - 0.06f;
            float high = headY;
            float halfTri = halfArm + 0.035f;
            float halfHair = halfArm + 0.055f;

            float minZ = float.MaxValue, maxZ = float.MinValue;
            foreach (var v in bodyVerts)
            {
                if (Mathf.Abs(v.x) < 0.05f && Mathf.Abs(v.y - chestY) < 0.03f)
                {
                    if (v.z < minZ) minZ = v.z;
                    if (v.z > maxZ) maxZ = v.z;
                }
            }
            float midZ = minZ < maxZ ? (minZ + maxZ) * 0.5f : (bind.Has("Chest") ? bind.Bone("Chest").z : 0f);

            // shaped garment triangles inside the torso + shoulder zone (not the horizontal T-pose sleeves)
            var grid = BuildFitGrid(primaryWorn, body, bind, bodyShape, low, high, armY, halfTri, bodyDeltas != null, out bool anyGarmentShape);
            if (!anyGarmentShape || grid == null || grid.count == 0) return null;
            long gridMs = clock.ElapsedMilliseconds;

            var topo = TopologyOf(hairMesh);
            long topoMs = clock.ElapsedMilliseconds - gridMs;
            var hOrig = topo.verts;
            int n = hOrig.Length;
            var hClothDelta = clothWeight > 1e-4f ? ShapeDeltas(hairMesh, Shape) : null;
            var hHoodDelta = hoodWeight > 1e-4f ? ShapeDeltas(hairMesh, HoodShape) : null;
            var hCollarDelta = collarWeight > 1e-4f ? ShapeDeltas(hairMesh, CollarShape) : null;
            var hPts = new Vector3[n];
            var hM = hairToBody.Value;
            ForChunks(n, (from, to) =>
            {
                for (int i = from; i < to; i++)
                {
                    var p = hOrig[i];
                    if (hShapeDeltas != null && i < hShapeDeltas.Length) p += hShapeDeltas[i];
                    if (hClothDelta != null && i < hClothDelta.Length) p += clothWeight * hClothDelta[i];
                    if (hHoodDelta != null && i < hHoodDelta.Length) p += hoodWeight * hHoodDelta[i];
                    if (hCollarDelta != null && i < hCollarDelta.Length) p += collarWeight * hCollarDelta[i];
                    if (baseDelta != null && i < baseDelta.Length) p += baseDelta[i];
                    hPts[i] = hM.MultiplyPoint3x4(p);
                }
            });

            const float ClearMargin = 0.010f;
            const float MaxRay = 0.105f;
            var need = new float[n];
            var dirs = new Vector3[n];
            var isBack = new bool[n];
            long rays = 0, tests = 0;
            int chunks = (n + FitChunk - 1) / FitChunk;
            System.Threading.Tasks.Parallel.For(0, chunks, () => new RayScratch(grid.count), (c, _, w) =>
            {
                var corner = grid.corner;
                var normal = grid.normal;
                var span = grid.span;
                var cellY = grid.cellY;
                var start = grid.start;
                var cells = grid.cells;
                var stamp = w.stamp;
                int end = System.Math.Min(n, (c + 1) * FitChunk);
                for (int i = c * FitChunk; i < end; i++)
                {
                    var h = hPts[i];
                    // back hair is tested up to 1.5 cm under the Head bone (a muscular / heavy tee's raised trapezius poked into the locs
                    // at the nape), front hair only up to the neck base
                    bool back = h.z < midZ - 0.01f;
                    isBack[i] = back;
                    float topLimit = back ? headY - 0.015f : neckY + 0.010f;
                    if (h.y < low || h.y > topLimit || Mathf.Abs(h.x) > halfHair) continue;
                    var d = new Vector3(h.x * 0.35f, 0f, h.z - midZ);
                    if (d.sqrMagnitude < 1e-6f) continue;
                    d.Normalize();
                    dirs[i] = d;
                    // above the shoulder line the ray is 5 cm long (10.5 cm below it)
                    float rayLen = h.y > armY + 0.02f ? 0.050f : MaxRay;
                    var o = h - ClearMargin * d;
                    var e = o + rayLen * d;
                    w.rays++;
                    // the ray is level (d.y = 0): only the band of its height holds triangles it can meet
                    int band = Mathf.FloorToInt(o.y / FitBand);
                    if (band < grid.y0 || band >= grid.y0 + grid.ny) continue;
                    int x0 = System.Math.Max(grid.x0, Mathf.FloorToInt(Mathf.Min(o.x, e.x) / FitCell));
                    int x1 = System.Math.Min(grid.x0 + grid.nx - 1, Mathf.FloorToInt(Mathf.Max(o.x, e.x) / FitCell));
                    int z0 = System.Math.Max(grid.z0, Mathf.FloorToInt(Mathf.Min(o.z, e.z) / FitCell));
                    int z1 = System.Math.Min(grid.z0 + grid.nz - 1, Mathf.FloorToInt(Mathf.Max(o.z, e.z) / FitCell));
                    int y0 = Mathf.FloorToInt((Mathf.Min(o.y, e.y) - 0.005f) / FitCell);
                    int y1 = Mathf.FloorToInt((Mathf.Max(o.y, e.y) + 0.005f) / FitCell);
                    int rayId = ++w.id;
                    float oy = o.y;
                    float maxT = 0f;
                    for (int x = x0; x <= x1; x++)
                        for (int z = z0; z <= z1; z++)
                        {
                            int cell = grid.Cell(x, band, z);
                            for (int k = start[cell], kEnd = start[cell + 1]; k < kEnd; k++)
                            {
                                int ti = cells[k];
                                if (stamp[ti] == rayId) continue;
                                stamp[ti] = rayId;
                                if (oy < span[2 * ti] || oy > span[2 * ti + 1] || cellY[2 * ti + 1] < y0 || cellY[2 * ti] > y1) continue;
                                w.tests++;
                                // the test as it always was, in its Vector3 steps: the editor's Mono keeps float locals at double precision
                                // and rounds at every Vector3, so the same math on float locals came out an ulp apart (work/spawn_speed)
                                int c3 = 3 * ti;
                                if (Mathf.Abs(Vector3.Dot(normal[ti], d)) >= 0.40f &&
                                    RayTriangle(o, d, corner[c3], corner[c3 + 1], corner[c3 + 2], rayLen, out float t) && t > maxT)
                                    maxT = t;
                            }
                        }
                    if (maxT > 0f) need[i] = maxT;
                }
                return w;
            }, w =>
            {
                System.Threading.Interlocked.Add(ref rays, w.rays);
                System.Threading.Interlocked.Add(ref tests, w.tests);
            });
            float anyRaw = 0f;
            for (int i = 0; i < n; i++) if (need[i] > anyRaw) anyRaw = need[i];
            long rayMs = clock.ElapsedMilliseconds - gridMs - topoMs;
            if (anyRaw < 1e-4f) return null;

            var rayed = new bool[n];
            for (int i = 0; i < n; i++) rayed[i] = dirs[i].sqrMagnitude >= 1e-6f;
            var adjStart = topo.adjStart;
            var adj = topo.adj;
            SyncSeams(need, topo);

            var tmp = new float[n];
            for (int pass = 0; pass < 4; pass++)
            {
                System.Array.Copy(need, tmp, n);
                var src = need;
                var dst = tmp;
                ForChunks(n, (from, to) =>
                {
                    for (int i = from; i < to; i++)
                    {
                        if (!rayed[i]) continue;
                        float best = dst[i];
                        for (int k = adjStart[i], kEnd = adjStart[i + 1]; k < kEnd; k++)
                        {
                            float p = src[adj[k]] * 0.90f;
                            if (p > best) best = p;
                        }
                        dst[i] = best;
                    }
                });
                (need, tmp) = (tmp, need);
                SyncSeams(need, topo);
            }

            var minNeed = (float[])need.Clone();
            for (int pass = 0; pass < 8; pass++)
            {
                System.Array.Copy(need, tmp, n);
                var src = need;
                var dst = tmp;
                ForChunks(n, (from, to) =>
                {
                    for (int i = from; i < to; i++)
                    {
                        if (!rayed[i]) continue;
                        int k0 = adjStart[i], kEnd = adjStart[i + 1];
                        if (k0 == kEnd) continue;
                        float sum = src[i];
                        int cnt = 1;
                        for (int k = k0; k < kEnd; k++)
                        {
                            sum += src[adj[k]];
                            cnt++;
                        }
                        dst[i] = Mathf.Max(minNeed[i], sum / cnt);
                    }
                });
                (need, tmp) = (tmp, need);
                SyncSeams(need, topo);
            }

            var bodyToHair = hM.inverse;
            var delta = new Vector3[n];
            float maxSq = 0f;
            for (int i = 0; i < n; i++)
            {
                float d = need[i];
                if (d < 1e-5f || !rayed[i]) continue;
                // back: full lift up to 5 cm under the Head bone, none at the test's top (1.5 cm under it); front: fades out between
                // the shoulder line and the neck base
                float u = isBack[i]
                    ? Mathf.Clamp01((headY - 0.015f - hPts[i].y) / 0.035f)
                    : Mathf.Clamp01((neckY + 0.010f - hPts[i].y) / Mathf.Max(0.055f, neckY - armY));
                float fade = u * u * (3f - 2f * u);
                if (fade <= 0f) continue;
                var v = bodyToHair.MultiplyVector(dirs[i] * (d * fade));
                delta[i] = v;
                float sq = v.sqrMagnitude;
                if (sq > maxSq) maxSq = sq;
            }
            if (LogFits)
                Debug.Log($"[HairClothPush] fit {hairMesh.name} over {primaryModel.name} ({bodyShape}): {n} hair vertices, {rays} rays, {tests} triangle " +
                          $"tests, {grid.count} triangles; {clock.ElapsedMilliseconds} ms (garment {gridMs}, hair topology {topoMs}, rays {rayMs})");
            return maxSq >= 1e-8f ? delta : null;
        }

        /// <summary>The collar band of <see cref="ComputeBaseFit"/>: hair within this of the neck's axis (m).</summary>
        const float NeckRing = 0.16f;
        /// <summary>Hair this far over the garment's highest point round the neck can still be moved (the lift runs up the strand).</summary>
        const float BaseRise = 0.07f;
        /// <summary>The garment fit's lift falls off by this many meters per meter of strand away from where the cloth needs it (a strand
        /// leaves the head above a tall collar and slants out over its top instead of stepping out at it).</summary>
        const float BaseSlope = 0.6f;

        static float Smooth01(float u)
        {
            u = Mathf.Clamp01(u);
            return u * u * (3f - 2f * u);
        }

        /// <summary>Per vertex: whether it belongs to a piece of the mesh (connected by its triangles) that one of the lift shapes moves
        /// anywhere. make_hair never moves glued hair (caps, root beds, volumes, laid edges) in those shapes, and they are pieces of their
        /// own: the garment fit leaves them on the scalp.</summary>
        static bool[] FreePieces(HairTopology topo, params Vector3[][] lifts)
        {
            int n = topo.vertexCount;
            var moved = new bool[n];
            foreach (var d in lifts)
            {
                if (d == null) continue;
                for (int i = 0; i < n && i < d.Length; i++)
                    if (d[i].sqrMagnitude > 1e-8f) moved[i] = true;
            }
            var seen = new bool[n];
            var free = new bool[n];
            var stack = new Stack<int>();
            var piece = new List<int>();
            var adjStart = topo.adjStart;
            var adj = topo.adj;
            for (int s = 0; s < n; s++)
            {
                if (seen[s]) continue;
                piece.Clear();
                bool any = false;
                seen[s] = true;
                stack.Push(s);
                while (stack.Count > 0)
                {
                    int v = stack.Pop();
                    piece.Add(v);
                    any |= moved[v];
                    for (int k = adjStart[v]; k < adjStart[v + 1]; k++)
                    {
                        int u = adj[k];
                        if (seen[u]) continue;
                        seen[u] = true;
                        stack.Push(u);
                    }
                }
                if (any) foreach (int v in piece) free[v] = true;
            }
            return free;
        }

        /// <summary>The garment fit (<see cref="FitBase"/>): a delta per hair vertex (hair mesh space) that takes every free strand still
        /// under the worn garment out to <see cref="BaseClearance"/> over it, or null when no strand is really under it. Rays as in
        /// <see cref="ComputeFitDelta"/> (level, from 1 cm inside the hair, the farthest cloth they meet), but round the neck, within
        /// <see cref="NeckRing"/> of its axis, they go straight out from that axis and reach 8 cm (a stand collar wraps the neck), and the
        /// test reaches up to the garment's own top. The lift then spreads along each strand, falling off by <see cref="BaseSlope"/> per meter
        /// of strand (up to <see cref="BaseRise"/> over the collar's top), is smoothed without going under what each vertex needs, and fades
        /// in from the root (vertex color G) so roots stay on the scalp. Hair at collar height in front of the neck needs nothing of its
        /// own (the collar's front ends: pushed there, the front locks bunched up).</summary>
        static Vector3[] ComputeBaseFit(Mesh hairMesh, SkinnedMeshRenderer hairSmr, GameObject primaryModel, IReadOnlyList<SkinnedMeshRenderer> primaryWorn,
            SkinnedMeshRenderer body, BodyBind bind, float clothWeight, float hoodWeight, float collarWeight)
        {
            if (hairMesh == null || hairSmr == null || !hairMesh.isReadable || primaryModel == null || primaryWorn == null || primaryWorn.Count == 0) return null;
            if (!bind.Has("Neck") || !bind.Has("Head")) return null;
            var hairToBody = PersonalFace.PartToBody(hairSmr, hairMesh, body, bind);
            if (!hairToBody.HasValue) return null;
            var clock = System.Diagnostics.Stopwatch.StartNew();

            float hipY = bind.Bone("Hips").y;
            float armY = bind.Bone("LeftUpperArm").y;
            var neckB = bind.Bone("Neck");
            var headB = bind.Bone("Head");
            float neckY = neckB.y, headY = headB.y;
            float chestY = bind.Has("Chest") ? bind.Bone("Chest").y : hipY + 0.25f;
            float halfArm = Mathf.Abs(bind.Bone("RightUpperArm").x - bind.Bone("LeftUpperArm").x) * 0.5f;
            float low = hipY - 0.06f;
            float halfTri = halfArm + 0.035f;
            float halfHair = halfArm + 0.055f;
            float minZ = float.MaxValue, maxZ = float.MinValue;
            foreach (var v in bind.Vertices)
            {
                if (Mathf.Abs(v.x) < 0.05f && Mathf.Abs(v.y - chestY) < 0.03f)
                {
                    if (v.z < minZ) minZ = v.z;
                    if (v.z > maxZ) maxZ = v.z;
                }
            }
            float midZ = minZ < maxZ ? (minZ + maxZ) * 0.5f : (bind.Has("Chest") ? bind.Bone("Chest").z : 0f);
            // the neck's axis (x, z) at a height: through the Neck and Head bones
            float spanY = Mathf.Max(0.02f, headY - neckY);
            Vector2 AxisAt(float y)
            {
                float t = Mathf.Clamp((y - neckY) / spanY, -1f, 2.5f);
                return new Vector2(Mathf.LerpUnclamped(neckB.x, headB.x, t), Mathf.LerpUnclamped(neckB.z, headB.z, t));
            }

            // the garment as worn (no body shape), up to well over the head bone (a stand collar rises past it)
            var grid = BuildFitGrid(primaryWorn, body, bind, null, low, headY + 0.12f, armY, halfTri, true, out _);
            if (grid == null || grid.count == 0) return null;
            float collarTop = neckY;
            for (int k = 0; k < grid.corner.Length; k++)
            {
                var c = grid.corner[k];
                if (c.y <= collarTop) continue;
                var ax = AxisAt(c.y);
                if ((new Vector2(c.x, c.z) - ax).sqrMagnitude < NeckRing * NeckRing) collarTop = c.y;
            }
            float top = collarTop + BaseRise;
            long gridMs = clock.ElapsedMilliseconds;

            var topo = TopologyOf(hairMesh);
            var hOrig = topo.verts;
            int n = hOrig.Length;
            var dCloth = ShapeDeltas(hairMesh, Shape);
            var dHood = ShapeDeltas(hairMesh, HoodShape);
            var dCollar = ShapeDeltas(hairMesh, CollarShape);
            var free = FreePieces(topo, dCloth, dHood, dCollar);
            var cols = hairMesh.colors;
            bool hasCols = cols != null && cols.Length == n;
            var hPts = new Vector3[n];
            var hM = hairToBody.Value;
            ForChunks(n, (from, to) =>
            {
                for (int i = from; i < to; i++)
                {
                    var p = hOrig[i];
                    if (dCloth != null && clothWeight > 1e-4f && i < dCloth.Length) p += clothWeight * dCloth[i];
                    if (dHood != null && hoodWeight > 1e-4f && i < dHood.Length) p += hoodWeight * dHood[i];
                    if (dCollar != null && collarWeight > 1e-4f && i < dCollar.Length) p += collarWeight * dCollar[i];
                    hPts[i] = hM.MultiplyPoint3x4(p);
                }
            });
            long prepMs = clock.ElapsedMilliseconds - gridMs;

            const float Margin = 0.010f;
            var need = new float[n];
            var dirs = new Vector3[n];
            var gate = new float[n];
            long rays = 0, tests = 0, under = 0;
            int chunks = (n + FitChunk - 1) / FitChunk;
            System.Threading.Tasks.Parallel.For(0, chunks, () => new RayScratch(grid.count), (c, _, w) =>
            {
                var corner = grid.corner;
                var normal = grid.normal;
                var span = grid.span;
                var start = grid.start;
                var cells = grid.cells;
                var stamp = w.stamp;
                int end = System.Math.Min(n, (c + 1) * FitChunk);
                long myUnder = 0;
                for (int i = c * FitChunk; i < end; i++)
                {
                    if (!free[i]) continue;
                    var h = hPts[i];
                    if (h.y < low || h.y > top || Mathf.Abs(h.x) > halfHair) continue;
                    float g = hasCols ? Smooth01((cols[i].g - 0.004f) / 0.026f) : 1f;
                    if (g <= 0f) continue;
                    var ax = AxisAt(h.y);
                    var radial = new Vector3(h.x - ax.x, 0f, h.z - ax.y);
                    float r = radial.magnitude;
                    var d = new Vector3(h.x * 0.35f, 0f, h.z - midZ);
                    d = d.sqrMagnitude > 1e-6f ? d.normalized : Vector3.zero;
                    float wc = r < NeckRing && r > 1e-4f ? Smooth01((h.y - (neckY - 0.07f)) / 0.05f) : 0f;
                    if (wc > 0f) d = Vector3.Lerp(d, radial / r, wc);
                    if (d.sqrMagnitude < 1e-6f) continue;
                    d.Normalize();
                    dirs[i] = d;
                    gate[i] = g;
                    if (h.y > collarTop + 0.005f) continue;   // nothing of the garment above its top
                    float rayLen = wc > 0f ? 0.080f : (h.y > armY + 0.02f ? 0.050f : 0.105f);
                    var o = h - Margin * d;
                    var e = o + rayLen * d;
                    w.rays++;
                    int band = Mathf.FloorToInt(o.y / FitBand);
                    if (band < grid.y0 || band >= grid.y0 + grid.ny) continue;
                    int x0 = System.Math.Max(grid.x0, Mathf.FloorToInt(Mathf.Min(o.x, e.x) / FitCell));
                    int x1 = System.Math.Min(grid.x0 + grid.nx - 1, Mathf.FloorToInt(Mathf.Max(o.x, e.x) / FitCell));
                    int z0 = System.Math.Max(grid.z0, Mathf.FloorToInt(Mathf.Min(o.z, e.z) / FitCell));
                    int z1 = System.Math.Min(grid.z0 + grid.nz - 1, Mathf.FloorToInt(Mathf.Max(o.z, e.z) / FitCell));
                    int rayId = ++w.id;
                    float oy = o.y;
                    float maxT = 0f;
                    for (int x = x0; x <= x1; x++)
                        for (int z = z0; z <= z1; z++)
                        {
                            int cell = grid.Cell(x, band, z);
                            for (int k = start[cell], kEnd = start[cell + 1]; k < kEnd; k++)
                            {
                                int ti = cells[k];
                                if (stamp[ti] == rayId) continue;
                                stamp[ti] = rayId;
                                if (oy < span[2 * ti] || oy > span[2 * ti + 1]) continue;
                                w.tests++;
                                int c3 = 3 * ti;
                                if (Mathf.Abs(Vector3.Dot(normal[ti], d)) >= 0.40f &&
                                    RayTriangle(o, d, corner[c3], corner[c3 + 1], corner[c3 + 2], rayLen, out float t) && t > maxT)
                                    maxT = t;
                            }
                        }
                    if (maxT <= 0f) continue;
                    float s = maxT - Margin;   // how far the outermost cloth is beyond the hair (negative: the hair is outside it)
                    if (s > -BaseClearance) need[i] = s + BaseClearance;
                    // not at the collar's front ends (collar height, in front of the neck): pushed out there, the front locks bunched
                    // up at the tips; they hang as the build laid them. The chest under the collar is still fitted.
                    float front = Smooth01((h.z - ax.y - 0.015f) / 0.035f) * Smooth01((h.y - (neckY - 0.07f)) / 0.05f);
                    need[i] *= 1f - front;
                    if (s > 0.002f && front < 0.5f) myUnder++;
                }
                if (myUnder > 0) System.Threading.Interlocked.Add(ref under, myUnder);
                return w;
            }, w =>
            {
                System.Threading.Interlocked.Add(ref rays, w.rays);
                System.Threading.Interlocked.Add(ref tests, w.tests);
            });
            float maxNeed = 0f;
            for (int i = 0; i < n; i++) if (need[i] > maxNeed) maxNeed = need[i];
            long rayMs = clock.ElapsedMilliseconds - gridMs - prepMs;
            if (LogFits)
                Debug.Log($"[HairClothPush] garment fit {hairMesh.name} over {primaryModel.name}: top {100f * (collarTop - neckY):0.0} cm over the neck, " +
                          $"{under} hair vertices under the cloth, most {1000f * maxNeed:0} mm; {rays} rays, {tests} tests");
            if (under < 16 || maxNeed < 0.004f) return null;

            // along the strands: the lift falls off with distance, smoothed without going under what each vertex needs
            var list = new List<int>();
            for (int i = 0; i < n; i++) if (gate[i] > 0f) list.Add(i);
            var idx = list.ToArray();
            var adjStart = topo.adjStart;
            var adj = topo.adj;
            var tmp = new float[n];
            for (int pass = 0; pass < 32; pass++)
            {
                System.Array.Copy(need, tmp, n);
                var src = need;
                var dst = tmp;
                ForChunks(idx.Length, (from, to) =>
                {
                    for (int q = from; q < to; q++)
                    {
                        int i = idx[q];
                        float best = dst[i];
                        var p = hPts[i];
                        for (int k = adjStart[i], kEnd = adjStart[i + 1]; k < kEnd; k++)
                        {
                            int j = adj[k];
                            float v = src[j] - BaseSlope * Vector3.Distance(p, hPts[j]);
                            if (v > best) best = v;
                        }
                        dst[i] = best;
                    }
                });
                (need, tmp) = (tmp, need);
                SyncSeams(need, topo);
            }
            var floor = (float[])need.Clone();
            for (int pass = 0; pass < 6; pass++)
            {
                System.Array.Copy(need, tmp, n);
                var src = need;
                var dst = tmp;
                ForChunks(idx.Length, (from, to) =>
                {
                    for (int q = from; q < to; q++)
                    {
                        int i = idx[q];
                        int k0 = adjStart[i], kEnd = adjStart[i + 1];
                        if (k0 == kEnd) continue;
                        float sum = src[i];
                        int cnt = 1;
                        for (int k = k0; k < kEnd; k++)
                        {
                            sum += src[adj[k]];
                            cnt++;
                        }
                        dst[i] = Mathf.Max(floor[i], sum / cnt);
                    }
                });
                (need, tmp) = (tmp, need);
                SyncSeams(need, topo);
            }

            var bodyToHair = hM.inverse;
            var delta = new Vector3[n];
            int moved = 0;
            foreach (int i in idx)
            {
                float d = Mathf.Min(need[i], 0.09f);
                if (d < 1e-5f) continue;
                float fade = Smooth01((top - hPts[i].y) / 0.025f) * gate[i];
                if (fade <= 0f) continue;
                delta[i] = bodyToHair.MultiplyVector(dirs[i] * (d * fade));
                moved++;
            }
            if (LogFits)
                Debug.Log($"[HairClothPush] garment fit {hairMesh.name}: moves {moved} of {n} vertices; {clock.ElapsedMilliseconds} ms (garment {gridMs}, " +
                          $"hair {prepMs}, rays {rayMs})");
            return delta;
        }

        /// <summary>Log a line per fit made (how long it took and where).</summary>
        public static bool LogFits = true;

        /// <summary>Moller-Trumbore with the fit's slack at the edges, as the fit always used it (keep its Vector3 steps: see the ray
        /// loop).</summary>
        static bool RayTriangle(Vector3 o, Vector3 d, Vector3 a, Vector3 b, Vector3 c, float maxT, out float t)
        {
            t = 0f;
            var e1 = b - a;
            var e2 = c - a;
            var p = Vector3.Cross(d, e2);
            float det = Vector3.Dot(e1, p);
            if (Mathf.Abs(det) < 1e-8f) return false;
            float inv = 1f / det;
            var s = o - a;
            float u = Vector3.Dot(s, p) * inv;
            if (u < -1e-4f || u > 1.0001f) return false;
            var q = Vector3.Cross(s, e1);
            float v = Vector3.Dot(d, q) * inv;
            if (v < -1e-4f || u + v > 1.0001f) return false;
            t = Vector3.Dot(e2, q) * inv;
            return t > 0f && t <= maxT;
        }

        /// <summary>The worn garment's triangles in the torso and shoulder zone, shaped by <paramref name="bodyShape"/>, in the body
        /// frame, the same triangles and filters as always. <paramref name="anyGarmentShape"/>: the body or a garment piece carries the
        /// shape (no fit without one).</summary>
        static FitGrid BuildFitGrid(IReadOnlyList<SkinnedMeshRenderer> primaryWorn, SkinnedMeshRenderer body, BodyBind bind, string bodyShape,
            float low, float high, float armY, float halfTri, bool bodyHasShape, out bool anyGarmentShape)
        {
            anyGarmentShape = bodyHasShape;
            var corner = new List<Vector3>();
            var normal = new List<Vector3>();
            var span = new List<float>();
            var ranges = new List<int>();   // x0, x1, z0, z1, band0, band1 per triangle
            var cellY = new List<int>();    // the old 4 cm cells of the lowest and highest point
            for (int r = 0; r < primaryWorn.Count; r++)
            {
                var gsmr = primaryWorn[r];
                if (gsmr == null || gsmr.sharedMesh == null || !gsmr.sharedMesh.isReadable) continue;
                var gm = gsmr.sharedMesh;
                var gToBody = PersonalFace.PartToBody(gsmr, gm, body, bind);
                if (!gToBody.HasValue) continue;
                var gmVerts = gm.vertices;
                var gmDelta = ShapeDeltas(gm, bodyShape);
                if (gmDelta != null) anyGarmentShape = true;
                var gM = gToBody.Value;
                var pts = new Vector3[gmVerts.Length];
                for (int i = 0; i < gmVerts.Length; i++)
                {
                    var gv = gmVerts[i] + (gmDelta != null && i < gmDelta.Length ? gmDelta[i] : Vector3.zero);
                    pts[i] = gM.MultiplyPoint3x4(gv);
                }
                for (int sm = 0; sm < gm.subMeshCount; sm++)
                {
                    var tris = gm.GetTriangles(sm);
                    for (int t = 0; t + 2 < tris.Length; t += 3)
                    {
                        var a = pts[tris[t]];
                        var b = pts[tris[t + 1]];
                        var c = pts[tris[t + 2]];
                        float maxY = Mathf.Max(a.y, Mathf.Max(b.y, c.y));
                        float minY = Mathf.Min(a.y, Mathf.Min(b.y, c.y));
                        if (maxY < low - 0.04f || minY > high + 0.04f) continue;
                        float minAbsX = Mathf.Min(Mathf.Abs(a.x), Mathf.Min(Mathf.Abs(b.x), Mathf.Abs(c.x)));
                        float maxAbsX = Mathf.Max(Mathf.Abs(a.x), Mathf.Max(Mathf.Abs(b.x), Mathf.Abs(c.x)));
                        if (minAbsX > halfTri || (maxAbsX > halfTri + 0.05f && maxY > armY - 0.08f && minY < armY + 0.08f)) continue;
                        var triN = Vector3.Cross(b - a, c - a);
                        if (triN.sqrMagnitude < 1e-12f) continue;
                        triN.Normalize();
                        if (Mathf.Abs(triN.y) > 0.88f) continue;

                        float pad = FitYPad + FitYSlack * (maxY - minY);
                        float lo = minY - pad, hi = maxY + pad;
                        corner.Add(a); corner.Add(b); corner.Add(c);
                        normal.Add(triN);
                        span.Add(lo); span.Add(hi);
                        ranges.Add(Mathf.FloorToInt(Mathf.Min(a.x, Mathf.Min(b.x, c.x)) / FitCell));
                        ranges.Add(Mathf.FloorToInt(Mathf.Max(a.x, Mathf.Max(b.x, c.x)) / FitCell));
                        ranges.Add(Mathf.FloorToInt(Mathf.Min(a.z, Mathf.Min(b.z, c.z)) / FitCell));
                        ranges.Add(Mathf.FloorToInt(Mathf.Max(a.z, Mathf.Max(b.z, c.z)) / FitCell));
                        ranges.Add(Mathf.FloorToInt(lo / FitBand));
                        ranges.Add(Mathf.FloorToInt(hi / FitBand));
                        cellY.Add(Mathf.FloorToInt(minY / FitCell));
                        cellY.Add(Mathf.FloorToInt(maxY / FitCell));
                    }
                }
            }
            int count = normal.Count;
            if (count == 0) return new FitGrid { count = 0 };

            int gx0 = int.MaxValue, gx1 = int.MinValue, gz0 = int.MaxValue, gz1 = int.MinValue, gy0 = int.MaxValue, gy1 = int.MinValue;
            for (int t = 0; t < count; t++)
            {
                int q = t * 6;
                gx0 = System.Math.Min(gx0, ranges[q]); gx1 = System.Math.Max(gx1, ranges[q + 1]);
                gz0 = System.Math.Min(gz0, ranges[q + 2]); gz1 = System.Math.Max(gz1, ranges[q + 3]);
                gy0 = System.Math.Min(gy0, ranges[q + 4]); gy1 = System.Math.Max(gy1, ranges[q + 5]);
            }
            var grid = new FitGrid
            {
                x0 = gx0, z0 = gz0, y0 = gy0, nx = gx1 - gx0 + 1, nz = gz1 - gz0 + 1, ny = gy1 - gy0 + 1,
                corner = corner.ToArray(), normal = normal.ToArray(), span = span.ToArray(), cellY = cellY.ToArray(), count = count,
            };
            int cellCount = grid.nx * grid.ny * grid.nz;
            var start = new int[cellCount + 1];
            for (int t = 0; t < count; t++)
            {
                int q = t * 6;
                for (int x = ranges[q]; x <= ranges[q + 1]; x++)
                    for (int y = ranges[q + 4]; y <= ranges[q + 5]; y++)
                        for (int z = ranges[q + 2]; z <= ranges[q + 3]; z++)
                            start[grid.Cell(x, y, z) + 1]++;
            }
            for (int c = 0; c < cellCount; c++) start[c + 1] += start[c];
            var fill = (int[])start.Clone();
            var cells = new int[start[cellCount]];
            for (int t = 0; t < count; t++)
            {
                int q = t * 6;
                for (int x = ranges[q]; x <= ranges[q + 1]; x++)
                    for (int y = ranges[q + 4]; y <= ranges[q + 5]; y++)
                        for (int z = ranges[q + 2]; z <= ranges[q + 3]; z++)
                            cells[fill[grid.Cell(x, y, z)]++] = t;
            }
            grid.start = start;
            grid.cells = cells;
            return grid;
        }

        static float Measure(Vector3[] vertices, Matrix4x4 toBody, BodyBind bind)
        {
            // Upper/mid torso (chest to just under the shoulder joints, between the shoulder joints): where long hair actually lies,
            // ignoring boxy hip hems (a boxy crew tee can flare ~8 cm at the waist while sitting ~1-2.5 cm off the upper back).
            float low = bind.Has("Chest") ? bind.Bone("Chest").y - 0.02f : bind.Bone("Hips").y + 0.14f;
            float high = bind.Bone("LeftUpperArm").y - 0.02f;
            float half = Mathf.Abs(bind.Bone("RightUpperArm").x - bind.Bone("LeftUpperArm").x) * 0.5f - 0.03f;
            var grid = new Dictionary<Vector3Int, List<Vector3>>();
            foreach (var v in bind.Vertices)
            {
                if (v.y < low - 0.12f || v.y > high + 0.12f || Mathf.Abs(v.x) > half + 0.10f) continue;
                var key = Key(v);
                if (!grid.TryGetValue(key, out var list)) grid[key] = list = new List<Vector3>();
                list.Add(v);
            }
            var distances = new List<float>();
            int step = Mathf.Max(1, vertices.Length / 4000);
            for (int i = 0; i < vertices.Length; i += step)
            {
                var p = toBody.MultiplyPoint3x4(vertices[i]);
                if (p.y < low || p.y > high || Mathf.Abs(p.x) > half) continue;
                distances.Add(Nearest(grid, p));
            }
            if (distances.Count < 20) return 0f;
            distances.Sort();
            return distances[Mathf.RoundToInt((distances.Count - 1) * Share)];
        }

        internal static Vector3Int Key(Vector3 p) => new Vector3Int(Mathf.FloorToInt(p.x / Cell), Mathf.FloorToInt(p.y / Cell), Mathf.FloorToInt(p.z / Cell));

        /// <summary>Distance to the nearest body vertex, looking outward ring by ring (a vertex found within one cell of the search
        /// radius can't be beaten by one in the next ring).</summary>
        static float Nearest(Dictionary<Vector3Int, List<Vector3>> grid, Vector3 p) => Nearest(grid, p, out _);

        internal static float Nearest(Dictionary<Vector3Int, List<Vector3>> grid, Vector3 p, out Vector3 nearest)
        {
            var c = Key(p);
            float best = MaxDistance;
            nearest = p;
            int rings = Mathf.CeilToInt(MaxDistance / Cell);
            for (int r = 0; r <= rings; r++)
            {
                for (int x = -r; x <= r; x++)
                    for (int y = -r; y <= r; y++)
                        for (int z = -r; z <= r; z++)
                        {
                            if (Mathf.Max(Mathf.Abs(x), Mathf.Max(Mathf.Abs(y), Mathf.Abs(z))) != r) continue; // (only this ring's shell)
                            if (!grid.TryGetValue(new Vector3Int(c.x + x, c.y + y, c.z + z), out var list)) continue;
                            foreach (var v in list)
                            {
                                float dv = (v - p).magnitude;
                                if (dv < best)
                                {
                                    best = dv;
                                    nearest = v;
                                }
                            }
                        }
                if (best <= r * Cell) break;
            }
            return best;
        }
    }
}
