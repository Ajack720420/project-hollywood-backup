using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SlopCreator.Characters
{
    /// <summary>
    /// What a character wears. Every worn piece is a skinned part on the body's own skeleton (CharacterParts, slot "Cloth&lt;Slot&gt;"),
    /// and the body zones it covers are not drawn. A piece without a model for this body is kept in the recipe but hides nothing, so a
    /// recipe can name clothes that do not exist yet and the body stays whole.
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public class CharacterOutfit : MonoBehaviour
    {
        public ClothingLibrary library;

        BodyZone _hidden;
        bool _hairHidden;
        // serialized (2026-12-07): a baked prefab keeps following the head under its hat / glasses
        [SerializeField] bool _hairAccessoryFit;
        MaterialPropertyBlock _mpb;
        readonly Dictionary<ClothingSlot, GameObject> _attached = new Dictionary<ClothingSlot, GameObject>(); // model worn per slot
        GameObject _attachedUnder; // the outerwear model the attached top was trimmed for (LayerTrim), null = whole
        readonly Dictionary<ClothingSlot, bool> _attachedHoodless = new Dictionary<ClothingSlot, bool>(); // worn without the hood (HoodTrim)
        GameObject _attachedCover; // the top the attached bottom was tucked under (LayerTuck), null = as built
        bool _attachedCoverLayered; // whether the top over that bottom was tucked under outerwear (UnderOuterwear)
        string _lastHairStyle;

        // what is measured on worn pieces is keyed by EntityId (AssetKey, LruCache): keyed by the Mesh, these static caches kept every
        // garment ever worn loaded, and clothing loads on demand since 2026-12-04 (work/clothing_memory/STATUS.md)
        static readonly LruCache<(EntityId, EntityId), BodyZone> _safeZones = new LruCache<(EntityId, EntityId), BodyZone>(1024);

        static readonly int HiddenZones = Shader.PropertyToID("_HiddenZones");
        static readonly int UnderwearTop = Shader.PropertyToID("_UnderwearTop");
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        static readonly int SockStripeId = Shader.PropertyToID("_SockStripe");
        static readonly int SockTopVId = Shader.PropertyToID("_SockTopV");

        /// <summary>Stripe colour of a striped sock when the outfit names none (classic red on white).</summary>
        public const string DefaultSockStripe = "#B3202A";
        static readonly int BrandMap = Shader.PropertyToID("_BrandMap");
        static readonly int PrintMode = Shader.PropertyToID("_PrintMode");
        static readonly int PrintAspect = Shader.PropertyToID("_PrintAspect");

        /// <summary>Body zones not drawn right now.</summary>
        public BodyZone Hidden => _hidden;

        public static string PartSlot(ClothingSlot slot) => "Cloth" + slot;

        /// <summary>How long the last <see cref="Apply"/>'s steps took (milliseconds, in order): what wearing a new combination costs on
        /// the main thread (Editor/HairMemoryReport.SpawnSteps prints it). A step that took under 1 ms is left out.</summary>
        public readonly List<(string step, long ms)> LastApplySteps = new List<(string step, long ms)>();

        readonly System.Diagnostics.Stopwatch _stepClock = new System.Diagnostics.Stopwatch();

        void StepDone(string step)
        {
            long ms = _stepClock.ElapsedMilliseconds;
            if (ms > 0) LastApplySteps.Add((step, ms));
            _stepClock.Restart();
        }

        /// <summary>A top is worn (the painted underwear top stays off under it: CharacterAppearance reads this too).</summary>
        public bool WearsTop { get; private set; }

        public void Apply(CharacterRecipe recipe)
        {
            LastApplySteps.Clear();
            _stepClock.Restart();
            // pieces on a lower level of detail are whole again while the outfit measures and attaches (the next render picks levels)
            if (TryGetComponent<ClothLod>(out var lodHost)) lodHost.Restore();
            FarShapes.RestoreAll(gameObject); // the hair's own mesh, not its far copy, is what the hair-over-clothes fit reads

            var worn = new Dictionary<ClothingSlot, (ClothingLibrary.Item item, OutfitSetting set, GameObject model)>();
            if (library != null && recipe.outfit != null)
                recipe.outfit.RemoveAll(set => library.Find(set.id) is { } item && !item.Fits(recipe.bodyType));
            if (library != null && recipe.outfit != null)
                foreach (var set in recipe.outfit)
                {
                    var item = library.Find(set.id);
                    if (item == null || !item.Fits(recipe.bodyType)) continue;
                    var model = item.Model(recipe.bodyType, set.fit);
                    if (model != null) worn[item.slot] = (item, set, model);
                }
            StepDone("models");

            var hidden = BodyZone.None;
            SkinnedMeshRenderer hat = null, eyewear = null;
            CharacterParts parts = null;
            foreach (ClothingSlot slot in System.Enum.GetValues(typeof(ClothingSlot)))
            {
                string partSlot = PartSlot(slot);
                if (!worn.TryGetValue(slot, out var w))
                {
                    if (TryGetComponent(out parts) && parts.Get(partSlot).Count > 0) parts.Remove(partSlot);
                    _attached.Remove(slot);
                    if (slot == ClothingSlot.Top) _attachedUnder = null;
                    _attachedHoodless.Remove(slot);
                    if (slot == ClothingSlot.Bottom) { _attachedCover = null; _attachedCoverLayered = false; }
                    continue;
                }
                if (!TryGetComponent(out parts)) parts = gameObject.AddComponent<CharacterParts>();
                var model = w.model;
                var renderers = parts.Get(partSlot);
                // the same piece in another colorway: tint it again instead of attaching it again (that rebuilds the blendshape cache)
                // a top under outerwear wears a copy without the triangles the outerwear covers (LayerTrim): attached again when the
                // outerwear comes, goes or changes
                GameObject under = slot == ClothingSlot.Top && worn.TryGetValue(ClothingSlot.Outerwear, out var outer) ? outer.model : null;
                // a hoodie under long braids, locs or twists is worn without the hood behind the neck (HoodTrim): attached again when the
                // hairstyle comes or goes. Fur-hooded puffers no longer cut/press triangles at runtime; they use the smooth FurUnderLongHair
                // blendshape baked by fur_ruff.py together with the hair's XPBD HairRuffPush shape.
                bool hoodless = (slot == ClothingSlot.Top || slot == ClothingSlot.Outerwear) && HairClothPush.Hooded(model) && HairStyles.HidesHood(recipe.hair?.style);
                // trousers / shorts under a top are tucked in under it (LayerTuck): attached again when the top or its outerwear-tuck changes
                GameObject cover = slot == ClothingSlot.Bottom ? (worn.TryGetValue(ClothingSlot.Top, out var overTop) ? overTop.model : worn.TryGetValue(ClothingSlot.Outerwear, out var overJacket) ? overJacket.model : null) : null;
                bool coverLayered = slot == ClothingSlot.Bottom && worn.ContainsKey(ClothingSlot.Top) && worn.ContainsKey(ClothingSlot.Outerwear);
                if (renderers.Count == 0 || renderers.Any(r => r == null) || !_attached.TryGetValue(slot, out var current) || current != model ||
                    (slot == ClothingSlot.Top && _attachedUnder != under) || (_attachedHoodless.TryGetValue(slot, out var wasHoodless) ? wasHoodless : false) != hoodless ||
                    (slot == ClothingSlot.Bottom && (_attachedCover != cover || _attachedCoverLayered != coverLayered)))
                {
                    var bodySmr = BodyBind.BodyRenderer(gameObject);
                    var bodyBind = (under != null || hoodless || cover != null) && bodySmr != null ? BodyBind.Of(bodySmr) : null;
                    renderers = (under != null || hoodless || cover != null) && bodyBind != null
                        ? parts.Attach(partSlot, model, src =>
                        {
                            StepDone("attach " + slot);
                            // what goes under the outerwear / tucks in / leaves the hood out is measured once per garment pair (cached); the
                            // copy made from it is shared by the characters in the same look (GarmentCopies, 2026-12-05: each made its own)
                            var kept = under != null ? LayerTrim.KeptUnder(src, under, bodySmr, bodyBind) : null;
                            var tuck = under == null && cover != null ? LayerTuck.Measured(src, cover, bodySmr, bodyBind, coverLayered) : null;
                            StepDone(under != null ? "layer trim " + slot : cover != null ? "layer tuck " + slot : "copy " + slot);
                            HoodTrim.Trim hood = null;
                            if (hoodless && HairClothPush.Hooded(model))
                            {
                                hood = HoodTrim.Measured(src, bodySmr, bodyBind);
                                StepDone("hood trim " + slot);
                            }
                            var mesh = GarmentCopies.Wear(src.sharedMesh, under, kept, cover, coverLayered, tuck, hood);
                            StepDone("garment copy " + slot);
                            return mesh;
                        })
                        : parts.Attach(partSlot, model);
                    StepDone("attach " + slot);
                    _attached[slot] = model;
                    if (slot == ClothingSlot.Top) _attachedUnder = under;
                    _attachedHoodless[slot] = hoodless;
                    if (slot == ClothingSlot.Bottom) { _attachedCover = cover; _attachedCoverLayered = coverLayered; }
                }
                var way = w.item.GetColorway(w.set.colorway);
                var sock = !string.IsNullOrEmpty(w.set.sock) && ColorUtility.TryParseHtmlString(w.set.sock, out var sc) ? sc : Color.clear;
                string sockStyle = w.set.sockStyle ?? "";
                var stripe = sockStyle == "striped" && ColorUtility.TryParseHtmlString(
                    string.IsNullOrEmpty(w.set.sockStripe) ? DefaultSockStripe : w.set.sockStripe, out var stc) ? stc : Color.clear;
                foreach (var smr in renderers) Tint(smr, way, w.item.repeatPrint, w.item.alloverPrint, sock, sockStyle == "noshow", stripe);
                // heavy pieces (shoes, jewelry) swap to smaller meshes of their own when the character is small on screen (ClothLod)
                if (ClothLod.Eligible(slot)) ClothLod.Apply(gameObject, slot, partSlot, renderers, w.item.Lods(recipe.bodyType, w.set.fit));
                // garments: far levels made at run time from index lists, every shape kept live (ClothLod.ApplyFar)
                else if (ClothLod.FarEligible(slot)) ClothLod.ApplyFar(gameObject, partSlot, renderers, w.item.FarLods(recipe.bodyType, w.set.fit));
                var itemHides = w.item.hides;
                if (renderers.Count > 0 && ((itemHides & (BodyZone.MidThighs | BodyZone.Forearms)) != 0 || ((itemHides & BodyZone.Shoulders) != 0 && (itemHides & BodyZone.UpperArms) == 0)))
                {
                    var bSmr = BodyBind.BodyRenderer(gameObject);
                    var bBind = bSmr != null ? BodyBind.Of(bSmr) : null;
                    var srcSmr = model.GetComponentInChildren<SkinnedMeshRenderer>(true);
                    itemHides = SafeHides(itemHides, srcSmr != null ? srcSmr.sharedMesh : renderers[0].sharedMesh, renderers[0], bSmr, bBind);
                    StepDone("safe hides " + slot);
                }
                hidden |= itemHides;
                if (w.item.hidesHair && renderers.Count > 0) hat = renderers[0];
                if (slot == ClothingSlot.Eyewear && renderers.Count > 0) eyewear = renderers[0];
            }
            // When a Top is layered under open-front Outerwear, engage its UnderOuterwear auto-tuck blendshape
            // so sleeves, back, and sides tuck cleanly inside the jacket while chest front, hem peek, and hood stay natural!
            bool layered = worn.ContainsKey(ClothingSlot.Top) && worn.ContainsKey(ClothingSlot.Outerwear);
            bool compressFur = HairStyles.HidesHood(recipe.hair?.style);
            if (TryGetComponent(out parts))
            {
                foreach (var smr in parts.Get(PartSlot(ClothingSlot.Top)))
                {
                    SetBlendshape(smr, "UnderOuterwear", layered ? 100f : 0f);
                    SetBlendshape(smr, "FurUnderLongHair", compressFur ? 100f : 0f);
                }
                foreach (var smr in parts.Get(PartSlot(ClothingSlot.Outerwear)))
                    SetBlendshape(smr, "FurUnderLongHair", compressFur ? 100f : 0f);
            }
            StepDone("tint and shapes");
            // skin deep under what is worn is not drawn, vertex by vertex (SkinCover, 2026-12-04): the zones are too coarse where a
            // garment covers one only in part (the heavy shoulder came through the tee's sleeve cap in every walk step)
            UpdateCover(worn);
            StepDone(Application.isPlaying ? "skin cover (started on worker threads)" : "skin cover");
            // Hide painted default underwear top whenever any 3D Top (e.g. scooped ribbed crop tank) is worn
            WearsTop = worn.ContainsKey(ClothingSlot.Top);
            var body = BodyBind.BodyRenderer(gameObject);
            if (body != null)
            {
                _mpb ??= new MaterialPropertyBlock();
                body.GetPropertyBlock(_mpb, 0);
                // and only when the character wears the default underwear at all (2026-12-07: underwear = false still showed it)
                bool underwearOn = !TryGetComponent<CharacterAppearance>(out var lookNow) || lookNow.underwear;
                bool showDefaultTop = !WearsTop && underwearOn && string.Equals(recipe.bodyType, "Female", System.StringComparison.OrdinalIgnoreCase);
                _mpb.SetFloat(UnderwearTop, showDefaultTop ? 1f : 0f);
                body.SetPropertyBlock(_mpb, 0);
            }
            // a bottom under a top wears its tuck (LayerTuck: the shape is only on the tucked copy)
            if (TryGetComponent<CharacterBlendshapes>(out var tuckShapes))
                tuckShapes.Set(LayerTuck.Shape, worn.ContainsKey(ClothingSlot.Bottom) && (worn.ContainsKey(ClothingSlot.Top) || worn.ContainsKey(ClothingSlot.Outerwear)) ? 1f : 0f);
            // long hair rides on top of what is worn over the torso (HairClothPush)
            string hairStyle = recipe.hair?.style;
            _lastHairStyle = hairStyle;
            StepDone("body underwear and tuck shape");
            HairClothPush.Update(gameObject, TryGetComponent(out parts) ? parts : null,
                worn.Where(kv => kv.Key == ClothingSlot.Top || kv.Key == ClothingSlot.Outerwear).Select(kv => (PartSlot(kv.Key), kv.Value.model)),
                HairStyles.HidesHood(hairStyle));
            StepDone("hair over clothes");
            // headwear: long hanging styles (braids, locs, cornrows) are tucked under the rim and cut inside the hat; volume/upward styles
            // hide their mesh (painted fade stays). Glasses: hanging strands drape over the temple arms, volume styles groove around them.
            bool hideHair = hat != null && !HairStyles.FitsUnderHat(hairStyle);
            Show(hidden, hideHair);
            var activeHat = hideHair ? null : hat;
            var activeGlasses = hideHair ? null : eyewear;
            HatHairClip.Apply(gameObject, activeHat, activeGlasses, hairStyle);
            _hairAccessoryFit = activeHat != null || activeGlasses != null;
            StepDone("hair under hat / glasses");
            // GarmentPose also drives the seated tuck of a bottom worn under a top (LayerTuck.SeatShape), drafted or not, and the
            // puffers' underarm shading (GarmentPose.ArmShade), whatever else is worn
            bool tucked = worn.ContainsKey(ClothingSlot.Bottom) && (worn.ContainsKey(ClothingSlot.Top) || worn.ContainsKey(ClothingSlot.Outerwear));
            bool shaded = TryGetComponent<CharacterBlendshapes>(out var wornShapes) && wornShapes.Has(GarmentPose.ArmShade[0]);
            if (!TryGetComponent<GarmentPose>(out var fitting) &&
                (worn.Values.Any(w => !string.IsNullOrEmpty(w.item.defaultFit)) || tucked || shaded))
                fitting = gameObject.AddComponent<GarmentPose>();
            if (fitting != null)
            {
                bool waistLayer = false;
                bool wideBottom = false;
                if (worn.TryGetValue(ClothingSlot.Top, out var top) &&
                    worn.TryGetValue(ClothingSlot.Bottom, out var bottom))
                {
                    // Engage waist-layer clearance whenever a drafted top carrying ClothLayerWaist is worn over ANY bottom
                    // (not only a single hardcoded waistLayerBottom pair!), using the wider envelope for baggy/cargo/skate bottoms.
                    waistLayer = top.item.waistLayerBottom == bottom.item.id ||
                                 (TryGetComponent<CharacterBlendshapes>(out var bs) && bs.Has(GarmentPose.LayerWaist));
                    if (waistLayer)
                    {
                        string fit = bottom.item.HasFit(recipe.bodyType, bottom.set.fit) ? bottom.set.fit : bottom.item.defaultFit;
                        string bid = bottom.item.id ?? "";
                        wideBottom = fit == "baggy" || fit == "oversized" ||
                                     bid.Contains("skate") || bid.Contains("cargo") || bid.Contains("sweat") || bid.Contains("jorts");
                    }
                }
                fitting.Refresh(waistLayer, wideBottom, layered);
            }
            StepDone("garment pose");
            // chains lie on the skin: lift them onto whatever top is worn now (NecklaceFit); a watch under a long sleeve is not drawn
            bool chain = worn.ContainsKey(ClothingSlot.Neck);
            if (!TryGetComponent<NecklaceFit>(out var necklace) && chain) necklace = gameObject.AddComponent<NecklaceFit>();
            if (necklace != null) necklace.Solve();
            StepDone("chain fit");
            if (parts != null || TryGetComponent(out parts))
            {
                TuckWatches(parts);
                // rings are not worn over gloves: under a glove they are not drawn (they would poke through the leather)
                bool gloved = worn.ContainsKey(ClothingSlot.Hands);
                foreach (var ring in parts.Get(PartSlot(ClothingSlot.Rings)))
                    if (ring != null) ring.enabled = !gloved;
            }
            // runtime keep-out (2026-12-04 prototype, off unless ClothKeepOut.Enabled): the worn tops, outerwear and bottoms check the
            // posed body every frame and move out where skin came through
            ClothKeepOut.Sync(gameObject);
            StepDone("watches, rings, keep-out");
            _stepClock.Stop();
        }

        /// <summary>Hair is tucked under a hat or fitted round glasses (<see cref="HatHairClip"/>): the tuck follows the head every frame.</summary>
        public bool FitsHairToHeadwear => _hairAccessoryFit;

        CharacterRig _rig;

        void LateUpdate()
        {
            // CharacterRig updates the tuck after the late pose writers (a game's pose copy, head turns): from here it was a frame behind
            if (_hairAccessoryFit && !RigFinishesPose()) HatHairClip.UpdatePose(gameObject);
            if (_coverPending) PollCover();
        }

        bool RigFinishesPose() => (_rig != null || TryGetComponent(out _rig)) && _rig.isActiveAndEnabled;

        Texture2D _coverMap;
        readonly List<SkinCover.Request> _cover = new List<SkinCover.Request>();   // per worn garment: SkinCover's measurement
        byte _coverMask;
        bool _coverPending;   // a garment is still being measured (worker threads in play mode): applied as each one finishes
        int _coverDone;
        static readonly ClothingSlot[] CoverSlots = { ClothingSlot.Top, ClothingSlot.Outerwear, ClothingSlot.Bottom };

        /// <summary>Share of the body's vertices hidden under the worn garments right now (SkinCover; tests, reports).</summary>
        public float CoverShare { get; private set; }

        /// <summary>A worn garment's skin cover is still being measured (until then it hides its zones only, as before SkinCover).</summary>
        public bool CoverPending => _coverPending;

        /// <summary>The skin deep under each worn top, outerwear and bottom (SkinCover) goes to the skin shader as a per-vertex map.
        /// Each garment is measured on its source mesh (the trimmed / tucked / hoodless copies share its vertices). In play mode the
        /// measuring runs on worker threads: what is measured already is applied now, the rest as it finishes (LateUpdate).</summary>
        void UpdateCover(Dictionary<ClothingSlot, (ClothingLibrary.Item item, OutfitSetting set, GameObject model)> worn)
        {
            var body = BodyBind.BodyRenderer(gameObject);
            if (body == null) return;
            _cover.Clear();
            var bind = SkinCover.Enabled ? BodyBind.Of(body) : null;
            if (bind != null && TryGetComponent<CharacterParts>(out var parts))
                foreach (var slot in CoverSlots)
                {
                    if (!worn.TryGetValue(slot, out var w) || w.model == null) continue;
                    var sources = w.model.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                    foreach (var smr in parts.Get(PartSlot(slot)))
                    {
                        if (smr == null) continue;
                        string srcName = smr.name.Substring(smr.name.IndexOf(':') + 1);
                        var src = System.Array.Find(sources, s => s.name == srcName);
                        if (src == null || src.sharedMesh == null) continue;
                        var req = SkinCover.Measure(smr, src.sharedMesh, src.sharedMaterials, body, bind);
                        if (req != null) _cover.Add(req);
                    }
                }
            ApplyCover(body);
        }

        /// <summary>The worn garments' cover (those measured so far) for the shapes the body wears now (<see cref="SkinCover.Mask"/>)
        /// to the skin shader.</summary>
        void ApplyCover(SkinnedMeshRenderer body)
        {
            _mpb ??= new MaterialPropertyBlock();
            TryGetComponent<CharacterBlendshapes>(out var shapes);
            _coverMask = SkinCover.Mask(shapes);
            byte[] hide = null, shrink = null;
            _coverPending = false;
            _coverDone = 0;
            foreach (var req in _cover)
            {
                if (!req.Done)
                {
                    _coverPending = true;
                    continue;
                }
                _coverDone++;
                var c = req.Result;
                if (c == null || c.bits == null) continue;
                if (hide == null)
                {
                    hide = new byte[c.bits.Length];
                    shrink = new byte[c.bits.Length];
                }
                SkinCover.Combine(c, _coverMask, hide, shrink);
            }
            CoverShare = SkinCover.Share(hide);
            SkinCover.Apply(body, hide, shrink, ref _coverMap, _mpb);
        }

        void PollCover()
        {
            int done = 0;
            foreach (var req in _cover) if (req.Done) done++;
            if (done == _coverDone) return;
            var body = BodyBind.BodyRenderer(gameObject);
            if (body != null) ApplyCover(body);
            else _coverPending = false;
        }

        /// <summary>Waits for the worn garments' skin cover (worker threads in play mode) and applies it: the baker, tests.</summary>
        public void FinishCover()
        {
            foreach (var req in _cover) req.Wait();
            var body = BodyBind.BodyRenderer(gameObject);
            if (body != null) ApplyCover(body);
        }

        /// <summary>Body sliders moved: a build shape coming or going changes which skin the worn clothes hide (no new measuring).</summary>
        public void RefreshCover()
        {
            TryGetComponent<CharacterBlendshapes>(out var shapes);
            if (SkinCover.Mask(shapes) == _coverMask) return;
            var body = BodyBind.BodyRenderer(gameObject);
            if (body != null) ApplyCover(body);
        }

        void OnDestroy() => SkinCover.Kill(_coverMap);

        static readonly LruCache<(EntityId sleeve, EntityId watch), bool> Covers = new LruCache<(EntityId, EntityId), bool>(1024);

        /// <summary>A watch under a long sleeve (a hoodie or puffer cuff reaches the wrist) is hidden instead of poking through the cuff.</summary>
        void TuckWatches(CharacterParts parts)
        {
            // the watch and the bracelet (2026-11-27) both hide under a long sleeve's cuff
            var watches = parts.Get(PartSlot(ClothingSlot.Wrist)).Concat(parts.Get(PartSlot(ClothingSlot.Bracelet))).ToList();
            if (watches.Count == 0) return;
            var body = BodyBind.BodyRenderer(gameObject);
            var bind = BodyBind.Of(body);
            var sleeves = new List<SkinnedMeshRenderer>();
            sleeves.AddRange(parts.Get(PartSlot(ClothingSlot.Top)));
            sleeves.AddRange(parts.Get(PartSlot(ClothingSlot.Outerwear)));
            foreach (var watch in watches)
            {
                if (watch == null) continue;
                bool covered = false;
                if (body != null && bind != null)
                    foreach (var sleeve in sleeves)
                        if (sleeve != null && Covered(sleeve, watch, body, bind)) covered = true;
                watch.enabled = !covered;
            }
        }

        static bool Covered(SkinnedMeshRenderer sleeve, SkinnedMeshRenderer watch, SkinnedMeshRenderer body, BodyBind bind)
        {
            Mesh s = sleeve.sharedMesh, w = watch.sharedMesh;
            if (s == null || w == null || !s.isReadable || !w.isReadable) return false;
            var key = (s.GetEntityId(), w.GetEntityId());
            if (Covers.TryGetValue(key, out var known)) return known;
            bool result = false;
            var toS = PersonalFace.PartToBody(sleeve, s, body, bind);
            var toW = PersonalFace.PartToBody(watch, w, body, bind);
            if (toS.HasValue && toW.HasValue)
            {
                var wv = w.vertices;
                var c = Vector3.zero;
                foreach (var v in wv) c += toW.Value.MultiplyPoint3x4(v);
                c /= Mathf.Max(1, wv.Length);
                float r = 0f;
                foreach (var v in wv) r = Mathf.Max(r, (toW.Value.MultiplyPoint3x4(v) - c).magnitude);
                // sleeve cloth round the piece: just outside its own reach (a loose bracelet is centred on the arm's axis, and an
                // oversized cuff stands off it; at 0.8 r only the watch, centred up toward its case, was ever found covered)
                float within = r * 1.15f;
                int inside = 0, round = 0, past = 0;
                foreach (var v in s.vertices)
                {
                    var p = toS.Value.MultiplyPoint3x4(v);
                    float away = (p - c).sqrMagnitude;
                    if (away < within * within) inside++;
                    // a hanging cuff stands further off (Editor/ClothDrape): cloth round the piece that reaches past its middle toward the hand
                    if (away < within * within * 4f) { round++; if (Mathf.Abs(p.x) > Mathf.Abs(c.x) + r * 0.25f) past++; }
                }
                result = inside >= 12 || (round >= 24 && past >= 12);
            }
            Covers[key] = result;
            return result;
        }

        static void SetBlendshape(SkinnedMeshRenderer smr, string shapeName, float weight)
        {
            var mesh = smr != null ? smr.sharedMesh : null;
            if (mesh == null) return;
            for (int i = 0; i < mesh.blendShapeCount; i++)
                if (CharacterBlendshapes.CleanName(mesh.GetBlendShapeName(i)) == shapeName)
                {
                    smr.SetBlendShapeWeight(i, weight);
                    return;
                }
        }

        static readonly Dictionary<(SkinnedMeshRenderer, int), Material> _sockOriginal = new();   // pruned of destroyed renderers (ShowSock)
        static readonly LruCache<(EntityId, int), float> _sockTop = new LruCache<(EntityId, int), float>(1024);
        static Material _invisible;

        /// <summary>No-show socks: the sock's material slot gets SlopCreator/Invisible (no colour, depth or shadow), and the original
        /// comes back when another style is picked. Named *Sock* so Tint still finds the slot.</summary>
        static void ShowSock(SkinnedMeshRenderer smr, int i, bool show)
        {
            var mats = smr.sharedMaterials;
            var key = (smr, i);
            if (!show)
            {
                if (_invisible == null)
                {
                    var shader = Shader.Find("SlopCreator/Invisible");
                    if (shader == null) return;
                    _invisible = new Material(shader) { name = "M_Cloth_Sock_Hidden", hideFlags = HideFlags.DontSave };
                }
                if (mats[i] == _invisible) return;
                // entries of characters that are gone would hold their sock material (and the dictionary would grow with every NPC)
                // (pruned on every hide: past 64 only, up to 64 dead entries held their garments' materials and textures)
                if (_sockOriginal.Count > 0)
                    foreach (var dead in _sockOriginal.Keys.Where(k => k.Item1 == null).ToList()) _sockOriginal.Remove(dead);
                _sockOriginal[key] = mats[i];
                mats[i] = _invisible;
                smr.sharedMaterials = mats;
            }
            else if (_invisible != null && mats[i] == _invisible && _sockOriginal.TryGetValue(key, out var original))
            {
                mats[i] = original;
                smr.sharedMaterials = mats;
                _sockOriginal.Remove(key);
            }
        }

        /// <summary>UV v of a sock's top edge: sneakers.py lays the sock's UVs in metres from its lowest ring up, so the top is the
        /// highest v of the sock's submesh. 0 when the mesh can't be read (no stripes then).</summary>
        static float SockTopV(Mesh mesh, int sub)
        {
            if (mesh == null) return 0f;
            if (_sockTop.TryGetValue((mesh.GetEntityId(), sub), out var top)) return top;
            top = 0f;
            if (mesh.isReadable)
            {
                var uv = new List<Vector2>();
                mesh.GetUVs(0, uv);
                if (uv.Count > 0)
                {
                    top = float.MinValue;
                    foreach (var k in mesh.GetIndices(sub)) top = Mathf.Max(top, uv[k].y);
                    if (top == float.MinValue) top = 0f; // an empty submesh: no stripes, as for an unreadable mesh
                }
            }
            _sockTop[(mesh.GetEntityId(), sub)] = top;
            return top;
        }

        /// <summary>The colorway goes on the piece's main fabric only: the material with the most triangles (the leather of a sneaker, the
        /// fleece of a hoodie). Soles, trims and hardware keep their own material color.</summary>
        static void Tint(SkinnedMeshRenderer smr, ClothingLibrary.Colorway way, bool repeat, bool allover = false, Color sock = default,
            bool hideSock = false, Color sockStripe = default)
        {
            // (other materials only get a block when their name asks for a colorway colour, below)
            var mpb = new MaterialPropertyBlock();
            var linear = (way?.color ?? Color.gray).linear;
            mpb.SetVector(BaseColor, new Vector4(linear.r, linear.g, linear.b, 1f)); // already linear: SetVector, never SetColor
            if (way?.print != null)
            {
                mpb.SetTexture(BrandMap, way.print);
                mpb.SetFloat(PrintMode, allover ? 3f : (repeat ? 2f : 1f));
                mpb.SetFloat(PrintAspect, (float)way.print.width / way.print.height);
            }
            int main = MainFabric(smr);
            smr.SetPropertyBlock(mpb, main);
            // multi-colour pieces (the sneakers, 2026-11-27): materials are coloured by name. *Accent2* -> accent2, *Accent* ->
            // accent, other *Main* materials (a sneaker's rubber outsole, its laces) -> the colorway colour. A clear accent leaves
            // the material its own colour (an empty block clears what an earlier colorway set).
            var mats = smr.sharedMaterials;
            var mesh = smr.sharedMesh;
            for (int i = 0; mesh != null && i < mats.Length && i < mesh.subMeshCount; i++)
            {
                if (i == main || mats[i] == null) continue;
                string n = mats[i].name;
                if (n.Contains("Sock"))
                {
                    // the sneakers' crew sock (2026-11-28): the outfit entry's own sock colour, clear = the material's white;
                    // sock styles: no-show swaps in a material that draws nothing, striped paints two bands under the top edge
                    ShowSock(smr, i, !hideSock);
                    var sb = new MaterialPropertyBlock();
                    if (sock.a > 0f)
                    {
                        var sl = sock.linear;
                        sb.SetVector(BaseColor, new Vector4(sl.r, sl.g, sl.b, 1f));
                    }
                    if (sockStripe.a > 0f)
                    {
                        var st = sockStripe.linear;
                        sb.SetVector(SockStripeId, new Vector4(st.r, st.g, st.b, 1f));
                        sb.SetFloat(SockTopVId, SockTopV(mesh, i));
                    }
                    smr.SetPropertyBlock(sb, i);
                    continue;
                }
                var c = way == null ? Color.clear
                    : n.Contains("Accent2") ? way.accent2 : n.Contains("Accent") ? way.accent : n.Contains("Main") ? way.color : Color.clear;
                if (!n.Contains("Accent") && !n.Contains("Main")) continue;
                var block = new MaterialPropertyBlock();
                if (c.a > 0f)
                {
                    var lin = c.linear;
                    block.SetVector(BaseColor, new Vector4(lin.r, lin.g, lin.b, 1f));
                }
                smr.SetPropertyBlock(block, i);
            }
        }

        /// <summary>Index of the material that covers most of the piece (most triangles). Stones and lenses never count: a ring's pave
        /// outnumbers its gold, and the colorway (yellow, white or rose gold) belongs on the metal. A material named *Main (the
        /// sneakers' M_Cloth_ShoeLeatherMain / SuedeMain; not their laces) wins outright: a colour-blocked high-top has more
        /// accent leather than main.</summary>
        public static int MainFabric(SkinnedMeshRenderer smr)
        {
            var mesh = smr != null ? ClothLod.Full(smr) : null; // the piece's own mesh, not a lower level of detail
            if (mesh == null) return 0;
            int best = 0;
            uint most = 0;
            var mats = smr.sharedMaterials;
            for (int i = 0; i < mesh.subMeshCount && i < mats.Length; i++)
                if (mats[i] != null && mats[i].name.EndsWith("Main") && !mats[i].name.Contains("Lace"))
                    return i;
            for (int i = 0; i < mesh.subMeshCount && i < mats.Length; i++)
            {
                var shader = mats[i] != null ? mats[i].shader : null;
                if (shader != null && (shader.name == "SlopCreator/Gem" || shader.name == "SlopCreator/Lens")) continue;
                uint n = mesh.GetIndexCount(i);
                if (n <= most) continue;
                most = n;
                best = i;
            }
            return best;
        }

        /// <summary>Re-evaluate long-hair torso lift after body shape sliders change without rebuilding outfit parts.</summary>
        public void RefreshHairPush()
        {
            TryGetComponent<CharacterParts>(out var parts);
            var layers = new List<(string, GameObject)>(2);
            if (_attached.TryGetValue(ClothingSlot.Top, out var top) && top != null) layers.Add((PartSlot(ClothingSlot.Top), top));
            if (_attached.TryGetValue(ClothingSlot.Outerwear, out var outer) && outer != null) layers.Add((PartSlot(ClothingSlot.Outerwear), outer));
            HairClothPush.Update(gameObject, parts, layers, HairStyles.HidesHood(_lastHairStyle));
        }

        static BodyZone SafeHides(BodyZone hides, Mesh srcMesh, SkinnedMeshRenderer worn, SkinnedMeshRenderer body, BodyBind bind)
        {
            if (srcMesh == null || !srcMesh.isReadable || worn == null || body == null || bind == null) return hides;
            if ((hides & (BodyZone.MidThighs | BodyZone.Forearms)) == 0 && ((hides & BodyZone.Shoulders) == 0 || (hides & BodyZone.UpperArms) != 0)) return hides;
            var zoneKey = (srcMesh.GetEntityId(), AssetKey.Of(bind.mesh));
            if (!_safeZones.TryGetValue(zoneKey, out var drop))
            {
                drop = BodyZone.None;
                var toBody = PersonalFace.PartToBody(worn, srcMesh, body, bind);
                if (toBody.HasValue)
                {
                    var verts = srcMesh.vertices;
                    var M = toBody.Value;
                    if (bind.Has("RightLowerLeg") && bind.Has("Hips"))
                    {
                        float hipsY = bind.Bone("Hips").y, kneeY = bind.Bone("RightLowerLeg").y, minY = float.MaxValue;
                        for (int i = 0; i < verts.Length; i++)
                        {
                            var p = M.MultiplyPoint3x4(verts[i]);
                            if (Mathf.Abs(p.x) > 0.02f && p.y < hipsY && p.y < minY) minY = p.y;
                        }
                        if (minY > kneeY + BodyZones.MidThighKnee - 0.030f) drop |= BodyZone.MidThighs;
                    }
                    if (bind.Has("RightUpperArm") && bind.Has("RightLowerArm"))
                    {
                        var uArm = bind.Bone("RightUpperArm");
                        var lArm = bind.Bone("RightLowerArm");
                        float uX = Mathf.Abs(uArm.x), lX = Mathf.Abs(lArm.x);
                        float shoulderEnd = Mathf.Lerp(uX, lX, BodyZones.ShoulderArmFraction);
                        var binMax = new float[8];
                        var binHas = new bool[8];
                        for (int i = 0; i < verts.Length; i++)
                        {
                            var p = M.MultiplyPoint3x4(verts[i]);
                            float sx = uArm.x >= 0f ? p.x : -p.x;
                            if (sx <= uX + 0.05f) continue;
                            int b = Mathf.Clamp(Mathf.FloorToInt((Mathf.Atan2(p.y - uArm.y, p.z - uArm.z) + Mathf.PI) / (2f * Mathf.PI) * 8f), 0, 7);
                            if (!binHas[b] || sx > binMax[b]) { binMax[b] = sx; binHas[b] = true; }
                        }
                        int count = 0;
                        float minRimX = float.MaxValue;
                        for (int b = 0; b < 8; b++)
                            if (binHas[b]) { count++; if (binMax[b] < minRimX) minRimX = binMax[b]; }
                        if (count < 4 || minRimX < shoulderEnd + 0.020f) drop |= BodyZone.Shoulders;
                        // a long sleeve: the Forearms zone stops 2 cm short of the wrist joint, about where the drafted sleeves end
                        // (94 % of the forearm) and above where a wide cuff lets you look in: a gap with the hand's jagged top under
                        // every jacket cuff (2026-12-09). Only a sleeve that reaches past the wrist hides the whole forearm; under the
                        // others SkinCover hides the skin deep in the sleeve.
                        if (bind.Has("RightHand") && (count < 8 || minRimX < Mathf.Abs(bind.Bone("RightHand").x) + 0.015f)) drop |= BodyZone.Forearms;
                    }
                }
                _safeZones[zoneKey] = drop;
            }
            return hides & ~drop;
        }

        /// <summary>Hide these body zones (and the hair meshes) now.</summary>
        public void Show(BodyZone hidden, bool hideHair)
        {
            _hidden = hidden;
            var body = BodyBind.BodyRenderer(gameObject);
            if (body != null)
            {
                _mpb ??= new MaterialPropertyBlock();
                body.GetPropertyBlock(_mpb, 0);
                _mpb.SetFloat(HiddenZones, (int)hidden);
                body.SetPropertyBlock(_mpb, 0);
            }
            if (!hideHair && !_hairHidden) return;
            foreach (var r in GetComponentsInChildren<SkinnedMeshRenderer>(true).Where(r => r.name.StartsWith("Hair:"))) r.enabled = !hideHair;
            _hairHidden = hideHair;
        }
    }
}
