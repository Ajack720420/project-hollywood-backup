using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;

namespace SlopCreator.Characters
{
    /// <summary>
    /// Revertable GPU individual-strand hair renderer and XPBD physics host for a character.
    /// <para>
    /// Extracts live guide curves from existing <c>Hair:*</c> meshes (zero extra FBX/disk bloat), runs real per-strand XPBD physics
    /// (<see cref="HairStrandSim"/>), and renders thousands of individual geometric strands, 3-strand braided plaits, 2-strand twists,
    /// coiled locs/afro fibers, 3D backlit flyaways, and skin-conforming laid edges / baby hairs via <c>SlopCreator/HairStrand</c>.
    /// </para>
    /// <para>
    /// Setting mode to <see cref="HairStrandMode.Legacy"/> (per-recipe, via UI, or globally via <see cref="HairStrandSystem.RevertAllToLegacy"/>)
    /// instantaneously restores every original <c>Hair:*</c> submesh material and hands control back to the original 15-node <see cref="HairSway"/>.
    /// </para>
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(32120)]
    [AddComponentMenu("Slop Creator/Hair Strand Renderer")]
    public class HairStrandRenderer : MonoBehaviour
    {
        const string ChildName = "HairStrands:GPU";
        const string StrandShaderName = "SlopCreator/HairStrand";
        const string InvisibleShaderName = "SlopCreator/Invisible";

        // Cached shared shaders / invisible swap material
        static Shader _strandShader;
        static Material _invisibleMat;

        // Live state driven by CharacterRecipeApplier / CharacterAppearance
        HairStrandMode _activeMode = HairStrandMode.Legacy;
        HairEdgesMode _activeEdges = HairEdgesMode.None;
        float _activeFlyaways = HairStrandSystem.DefaultFlyaways;
        string _styleId = "";
        bool _isFemale;
        float _hairlineSlider;
        string _hairlineShape = "";
        string _artStyle = "";
        string _recipeStrandMode = "";
        string _recipeEdgesMode = "";
        float _recipeFlyaways = -1f;
        float _hairDensity; // painted hair density (ResolveEdges gives women's painted cuts natural baby hairs from it)
        CharacterRecipe _lastRecipe;

        Color _hairColor = new Color(0.08f, 0.06f, 0.05f, 1f);
        Color _tipColor = new Color(0.08f, 0.06f, 0.05f, 1f);
        float _tipLength;
        bool _allowTipDye = true;

        // Runtime GPU resources (all cleaned up in DisposeGpuResources / OnDestroy)
        GameObject _renderObj;
        MeshFilter _meshFilter;
        MeshRenderer _meshRenderer;
        Mesh _mesh;
        Material _opaqueMat;
        Material _blendMat;
        MaterialPropertyBlock _mpb;

        GraphicsBuffer _guideBuffer;
        // Motion vectors (2026-12-06, work/motion_vectors): the nodes drawn at the last render (the guide buffer is swapped with this one
        // at the first upload after a render), the head / carry written now and the ones drawn at the last render
        GraphicsBuffer _guidePrevBuffer;
        bool _drawnSinceUpload, _uploadedSinceDrawn, _motionReset = true;
        int _motionFrame = -10;
        Matrix4x4 _curHead = Matrix4x4.identity, _curCarry = Matrix4x4.identity, _drawnHead = Matrix4x4.identity, _drawnCarry = Matrix4x4.identity;
        float _curCarryOn, _drawnCarryOn;
        GraphicsBuffer _staticBuffer;
        GraphicsBuffer _strandBuffer;

        // Simulation & groom state
        readonly HairStrandSim _sim = new HairStrandSim();
        ExtractedHairGroom _groom;
        HairStrandExtractor.HeadFrame _headFrame;
        bool _hasValidGroom;
        bool _gpuDirty;
        bool _inMotionStep;
        Vector3 _lastUploadedHeadPos;
        Quaternion _lastUploadedHeadRot;
        bool _hasUploadedPose;

        // Lossless backup of original Hair:* sharedMaterials for instant 100% revert
        readonly Dictionary<SkinnedMeshRenderer, Material[]> _savedMaterials = new Dictionary<SkinnedMeshRenderer, Material[]>();
        readonly List<SkinnedMeshRenderer> _hairScratch = new List<SkinnedMeshRenderer>();

        // Static before-render hook so EditMode / batch PhotoMatchPreview snaps strands to posed skeleton (e.g. CreatorPose.Relax)
        static readonly HashSet<HairStrandRenderer> LiveRenderers = new HashSet<HairStrandRenderer>();
        static bool _renderHooked;

        // Distance levels (HairStrandLod, 2026-12-06): the level drawn now and the thinner ribbons this groom has used (held until the
        // groom is rebuilt or the renderer goes, so a character crossing a limit or seen by two cameras never rebuilds one)
        int _lod;
        Ribbon[] _lodRibbons;

        // Physics rate by level (HairStrandLod.SimEvery, 2026-12-06, work/strand_sim): frames left until the next step, the time and
        // frames since the last one, whether the nodes on the GPU are being carried with the head (_GuideCarry) and this renderer's
        // phase (characters on the same rate step on different frames)
        int _simWait;
        float _simDebt;
        int _debtFrames;
        bool _carrying;
        Vector3 _carryHeadPos;
        int _simPhase;
        static int s_simPhases;
        static int s_gameCameraFrame = -10;

        // Shader property IDs
        static readonly int GuideNodesId = Shader.PropertyToID("_GuideNodes");
        static readonly int StaticNodesId = Shader.PropertyToID("_StaticNodes");
        static readonly int StrandsId = Shader.PropertyToID("_Strands");
        static readonly int GuideNodesPerStrandId = Shader.PropertyToID("_GuideNodesPerStrand");
        static readonly int StaticNodesPerStrandId = Shader.PropertyToID("_StaticNodesPerStrand");
        static readonly int HeadToWorldId = Shader.PropertyToID("_HeadToWorld");
        static readonly int WorldToHeadAnatId = Shader.PropertyToID("_WorldToHeadAnat");
        static readonly int HairColorId = Shader.PropertyToID("_HairColor");
        static readonly int TipColorId = Shader.PropertyToID("_TipColor");
        static readonly int TipLengthId = Shader.PropertyToID("_TipLength");
        static readonly int AllowTipDyeId = Shader.PropertyToID("_AllowTipDye");
        static readonly int SpecExp1Id = Shader.PropertyToID("_SpecExp1");
        static readonly int SpecStrength1Id = Shader.PropertyToID("_SpecStrength1");
        static readonly int SpecStrength2Id = Shader.PropertyToID("_SpecStrength2");
        static readonly int TranslucencyId = Shader.PropertyToID("_Translucency");
        static readonly int AmbientSheenId = Shader.PropertyToID("_AmbientSheen");
        static readonly int RootDarkenId = Shader.PropertyToID("_RootDarken");
        static readonly int WidthScaleId = Shader.PropertyToID("_WidthScale");
        static readonly int AlphaBoostId = Shader.PropertyToID("_AlphaBoost");
        static readonly int HatClipOnId = Shader.PropertyToID("_HatClipOn");
        static readonly int HatCenterId = Shader.PropertyToID("_HatCenter");
        static readonly int HatRim0Id = Shader.PropertyToID("_HatRim0");
        static readonly int HatRim1Id = Shader.PropertyToID("_HatRim1");
        static readonly int HatRim2Id = Shader.PropertyToID("_HatRim2");
        static readonly int HatRim3Id = Shader.PropertyToID("_HatRim3");
        static readonly int GuideCarryId = Shader.PropertyToID("_GuideCarry");
        static readonly int GuideCarryOnId = Shader.PropertyToID("_GuideCarryOn");
        static readonly int GuideNodesPrevId = Shader.PropertyToID("_GuideNodesPrev");
        static readonly int HeadToWorldPrevId = Shader.PropertyToID("_HeadToWorldPrev");
        static readonly int GuideCarryPrevId = Shader.PropertyToID("_GuideCarryPrev");
        static readonly int GuideCarryOnPrevId = Shader.PropertyToID("_GuideCarryOnPrev");
        static readonly int SharedCoverageId = Shader.PropertyToID("_SlopStrandSharedCoverage");

        /// <summary>false (default): every opaque strand covers MSAA samples (D3D11 / D3D12: SV_Coverage) or dither cells of its own, picked
        /// from its index, so strands lying over each other add up (<c>HairStrandPass.hlsl</c>, 2026-12-06, work/strand_veil). true = the old
        /// shared coverage: hardware alpha-to-coverage / one screen-space dither gave every strand with the same alpha the same samples, and
        /// long hair over a white tee or the face read as a see-through checker veil at a few hundred px. On D3D11 / D3D12 with MSAA the
        /// shader writes its own sample mask (which turns hardware alpha-to-coverage off), so true there draws the same samples for every
        /// strand in the shader: the old behaviour, not the old pixels (noise instead of the hardware's 2x2 pattern); without MSAA it is the
        /// old dither exactly. A global shader float: it applies to every character at once.</summary>
        public static bool SharedCoverage
        {
            get => Shader.GetGlobalFloat(SharedCoverageId) > 0.5f;
            set => Shader.SetGlobalFloat(SharedCoverageId, value ? 1f : 0f);
        }

        // Public diagnostics for tests & inspector inspection
        public HairStrandMode ActiveMode => _activeMode;
        /// <summary>The hairstyle the strands were built for (recipe hair.style).</summary>
        public string StyleId => _styleId;
        public HairEdgesMode ActiveEdges => _activeEdges;
        public bool IsStrandEngineActive => _activeMode != HairStrandMode.Legacy && _hasValidGroom;
        public bool ReplacesLegacySway => _activeMode == HairStrandMode.Strands && _hasValidGroom && _sim.GuideCount > 0;
        public int SimulatedGuideCount => _sim.GuideCount;
        public int SimulatedNodeCount => _sim.SimulatedNodeCount;
        public int TotalStrandCount => _groom != null ? _groom.TotalStrandCount : 0;
        public int MainStrandCount => _groom != null ? _groom.MainStrandCount : 0;
        public int FlyawayStrandCount => _groom != null ? _groom.FlyawayStrandCount : 0;
        public int BabyHairStrandCount => _groom != null ? _groom.BabyHairStrandCount : 0;
        public float MedianGuideRadius { get; private set; }
        public HairStrandSim Simulator => _sim;
        public int SavedLegacyRendererCount => _savedMaterials.Count;
        /// <summary>The distance level drawn now (<see cref="HairStrandLod"/>; 0 = every strand).</summary>
        public int LodLevel => _lod;
        /// <summary>The character's height in pixels on the last game camera that rendered it (float.MaxValue before any).</summary>
        public float LastScreenHeight { get; private set; } = float.MaxValue;
        /// <summary>The ribbon mesh drawn now (the full one on level 0).</summary>
        public Mesh DrawnMesh => _meshFilter != null ? _meshFilter.sharedMesh : null;
        /// <summary>Physics steps taken (every rate; diagnostics, tests).</summary>
        public int PhysicsSteps { get; private set; }
        /// <summary>Frames the physics skipped on a slow rate, the hair carried with the head instead (diagnostics, tests).</summary>
        public int CarriedFrames { get; private set; }
        /// <summary>The GPU draws the last step's nodes carried with the head now (between steps of a slow rate).</summary>
        public bool CarryingNow => _carrying;
        /// <summary>The physics rate the last by-level frame used (1 = every frame).</summary>
        public int SimEveryNow { get; private set; } = 1;

        void OnEnable()
        {
            HairStrandSystem.Register(this);
            LiveRenderers.Add(this);
            _simPhase = s_simPhases++;
            if (!_renderHooked)
            {
                RenderPipelineManager.beginContextRendering += OnBeginContextRendering;
                RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;
                _renderHooked = true;
            }
            // OnDisable gave the legacy hair its materials back: hide its replaced submeshes again, or both draw once LateUpdate turns
            // the strand renderer back on (SetActive(false) -> SetActive(true) showed the cards and the strands together)
            if (_groom != null && _hasValidGroom) ApplyLegacySubmeshVisibility();
        }

        void OnDisable()
        {
            LiveRenderers.Remove(this);
            HairStrandSystem.Unregister(this);
            RestoreAllLegacyMaterials();
            if (_meshRenderer != null) _meshRenderer.enabled = false;
        }

        void OnDestroy()
        {
            LiveRenderers.Remove(this);
            HairStrandSystem.Unregister(this);
            RestoreAllLegacyMaterials();
            DisposeGpuResources();
            if (_renderObj != null)
            {
                if (Application.isPlaying) Destroy(_renderObj);
                else DestroyImmediate(_renderObj);
                _renderObj = null;
            }
        }

        static void OnBeginContextRendering(ScriptableRenderContext ctx, List<Camera> cameras)
        {
            foreach (var r in LiveRenderers)
                if (r != null && r.isActiveAndEnabled)
                {
                    r.EnsureReadyForRender();
                    r.PrepareMotion();
                }
        }

        /// <summary>Every game camera, right before it renders: each character's strands on the level its size on that screen calls for.</summary>
        static void OnBeginCameraRendering(ScriptableRenderContext ctx, Camera camera)
        {
            if (camera == null || camera.cameraType != CameraType.Game) return;
            s_gameCameraFrame = Time.frameCount;
            foreach (var r in LiveRenderers)
                if (r != null && r.isActiveAndEnabled) r.EvaluateLod(camera);
        }

        /// <summary>Puts the strands on the level the camera's view of the character calls for (tests call it with a camera of their own).</summary>
        public void EvaluateLod(Camera camera)
        {
            if (camera == null) return;
            float px = ClothLod.ScreenHeight(camera, transform.position, transform.lossyScale.y);
            LastScreenHeight = px;
            int want = HairStrandLod.Pick(px, _lod);
            if (want != _lod) SetLod(want);
        }

        /// <summary>Draws level <paramref name="level"/> now (look-dev, tests; the game picks by size).</summary>
        public void SetLod(int level)
        {
            _lod = Mathf.Clamp(level, 0, HairStrandLod.Levels.Length - 1);
            ApplyLod();
        }

        /// <summary>The ribbon, shadows and strand coverage of the current level on the strand renderer (level 0: the full ribbon, as built).</summary>
        void ApplyLod()
        {
            if (_ribbon == null || _meshFilter == null || _meshRenderer == null) return;
            var mesh = _ribbon.mesh;
            if (_lod > 0)
            {
                _lodRibbons ??= new Ribbon[HairStrandLod.Levels.Length];
                var r = _lodRibbons[_lod];
                if (r == null || r.mesh == null)
                {
                    var L = HairStrandLod.Levels[_lod];
                    var k = _ribbon.key;
                    if (r != null) ReleaseRibbon(r);
                    r = _lodRibbons[_lod] = AcquireRibbon(k.opaque, k.blend,
                        HairStrandLod.Segments(k.segOpaque, _lod), HairStrandLod.Segments(k.segBlend, _lod), L.stride, L.blendStride);
                }
                mesh = r.mesh;
            }
            _mesh = mesh;
            // Hybrid hair (braids, twists, locs, cornrows: the mesh is the hair, the strands add flyaways and laid edges) draws no strands
            // once the character is small (2026-12-08, HairStrandLod.HybridDrawsBelow): no mesh = nothing drawn, and an unseen strand
            // renderer gets the off-screen physics rate by itself (StepPhysicsByLevel). Never by enabled / forceRenderingOff: games own those.
            if (_activeMode == HairStrandMode.Hybrid && LastScreenHeight > 0f && _lod > 0 &&
                HairStrandLod.Levels[_lod].below <= HairStrandLod.HybridDrawsBelow) mesh = null;
            if (_meshFilter.sharedMesh != mesh) _meshFilter.sharedMesh = mesh;
            var level = HairStrandLod.Levels[_lod];
            var shadows = level.shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            // ShadowsOnly is the game's: it hides a body its camera is inside of (Hollywood's close camera); switched back here, the
            // flyaways and laid edges floated in the air without their head (2026-12-10)
            var drawn = _meshRenderer.shadowCastingMode;
            if (drawn != shadows && drawn != ShadowCastingMode.ShadowsOnly) _meshRenderer.shadowCastingMode = shadows;
            // the opaque strands' coverage (ApplyStyleTuning sets 1 on every build; this material is the character's own)
            if (_opaqueMat != null) _opaqueMat.SetFloat(AlphaBoostId, _lod > 0 && level.coverage > 0f ? level.coverage : 1f);
        }

        void ReleaseLodRibbons()
        {
            if (_lodRibbons == null) return;
            for (int i = 0; i < _lodRibbons.Length; i++)
                if (_lodRibbons[i] != null) { ReleaseRibbon(_lodRibbons[i]); _lodRibbons[i] = null; }
        }

        /// <summary>Configure and rebuild/revert from a full <see cref="CharacterRecipe"/>.</summary>
        public void ConfigureFromRecipe(CharacterRecipe recipe)
        {
            _lastRecipe = recipe;
            if (recipe == null)
            {
                RevertToLegacy();
                return;
            }

            PullRecipeFields(recipe);
            SyncFromState(forceRebuild: true);
        }

        void PullRecipeFields(CharacterRecipe recipe)
        {
            if (recipe == null) return;
            var h = recipe.hair ?? new HairSettings();
            _styleId = h.style ?? "";
            _isFemale = recipe.bodyType == "Female";
            _hairlineSlider = Mathf.Clamp(h.hairline, -1f, 1f);
            _hairlineShape = HairStyles.NormalizeHairlineShape(h.hairlineShape);
            _artStyle = recipe.style ?? "";
            _recipeStrandMode = h.strandMode ?? "";
            _recipeEdgesMode = h.edges ?? "";
            _recipeFlyaways = h.flyaways;
            _hairDensity = h.density;
        }

        /// <summary>Re-resolve active mode/edges/flyaways (e.g. after changing <see cref="HairStrandSystem.GlobalMode"/>) and rebuild or revert.</summary>
        public void SyncFromState(bool forceRebuild)
        {
            FarShapes.RestoreAll(gameObject); // far copies off: this reads and copies the renderers' own meshes (FarShapes)
            HairStrandExtractor.TimingStart();
            if (_lastRecipe != null) PullRecipeFields(_lastRecipe);
            var tempRecipe = new CharacterRecipe
            {
                bodyType = _isFemale ? "Female" : "Male",
                style = _artStyle,
                hair = new HairSettings
                {
                    style = _styleId,
                    hairline = _hairlineSlider,
                    hairlineShape = _hairlineShape,
                    strandMode = _recipeStrandMode,
                    edges = _recipeEdgesMode,
                    flyaways = _recipeFlyaways,
                    density = _hairDensity,
                },
            };

            HairStrandMode targetMode = HairStrandSystem.ResolveMode(tempRecipe);
            if (targetMode == HairStrandMode.Legacy)
            {
                RevertToLegacy();
                return;
            }

            CollectHairRenderers(_hairScratch);
            // Restore original materials BEFORE inspecting or baking so extraction always sees true original material roles!
            RestoreAllLegacyMaterials();

            var cat = HairStrandSystem.ClassifyStyle(_styleId, _hairScratch);
            // Sculpted tube styles (braids, twists, locs, cornrows) keep their textured sculpted tubes/4C frizz halos
            // in Hybrid mode by default (augmented with 3D backlit flyaways & laid edges) unless explicitly set to "strands".
            if (string.IsNullOrWhiteSpace(_recipeStrandMode) && targetMode == HairStrandMode.Strands && HairStrandSystem.DefaultsToHybrid(cat))
                targetMode = HairStrandMode.Hybrid;

            HairEdgesMode targetEdges = HairStrandSystem.ResolveEdges(tempRecipe, cat);
            float targetFly = HairStrandSystem.ResolveFlyaways(tempRecipe);

            // If bald or completely unsupported and no edges wanted, stay cleanly idle
            if (_hairScratch.Count == 0 && targetEdges == HairEdgesMode.None)
            {
                RevertToLegacy();
                return;
            }

            _activeMode = targetMode;
            _activeEdges = targetEdges;
            _activeFlyaways = targetFly;
            HairStrandExtractor.Mark("resolve");

            if (!forceRebuild && _hasValidGroom) return;
            RebuildGroom();
        }

        /// <summary>Instantly revert this character back to 100% original legacy hair meshes &amp; 15-node HairSway.</summary>
        public void RevertToLegacy()
        {
            _activeMode = HairStrandMode.Legacy;
            _activeEdges = HairEdgesMode.None;
            _hasValidGroom = false;
            _groom = null;
            RestoreAllLegacyMaterials();
            if (_meshRenderer != null) _meshRenderer.enabled = false;
            DisposeGpuResources();
        }

        /// <summary>Sync hair &amp; dyed-tip linear colors from <see cref="CharacterAppearance"/> (always via SetVector, never SetColor).</summary>
        public void SetColors(Color hairColorSrgb, Color tipColorSrgb, float tipLength, bool allowTipDye)
        {
            _hairColor = hairColorSrgb;
            _tipColor = tipColorSrgb;
            _tipLength = Mathf.Clamp(tipLength, 0f, 0.85f);
            _allowTipDye = allowTipDye;
            ApplyMaterialProperties();
        }

        /// <summary>Reset XPBD simulation to current posed skeleton (called by HairSway.ResetState and MotionPreview).</summary>
        public void ResetPhysicsState()
        {
            if (!_hasValidGroom) return;
            _sim.ResetToPose();
            ClearCarry();
            _motionReset = true;   // a snap to the pose: no motion from where the hair was
            UploadDynamicGuideBuffer();
            SyncRendererVisibilityAndAccessories();
            _hasUploadedPose = true;
            if (_headFrame.headBone != null)
            {
                _lastUploadedHeadPos = _headFrame.headBone.position;
                _lastUploadedHeadRot = _headFrame.headBone.rotation;
            }
        }

        /// <summary>Advance real per-strand XPBD simulation by <paramref name="dt"/> seconds, now, whatever the level (MotionPreview via
        /// HairSway.Step, tests). After frames a slow rate skipped, the step takes their time too (<see cref="HairStrandSim.StepCarried"/>).</summary>
        public void StepPhysics(float dt)
        {
            if (!_hasValidGroom || _activeMode == HairStrandMode.Legacy) return;
            _sim.Substeps = HairStrandSim.DefaultSubsteps;
            _sim.GuideStride = 1;
            StepNow(_simDebt + dt, _debtFrames + 1);
        }

        /// <summary>The game's frame (LateUpdate, HairSway's LateUpdate): steps the physics at the rate the character's level calls for
        /// (<see cref="HairStrandLod.SimEvery"/>; off screen: no game camera drew it last frame while game cameras were rendering). On a
        /// slow rate the frames between steps only carry the last step's hair with the head; at rate 1 it is <see cref="StepPhysics"/>.</summary>
        public void StepPhysicsByLevel(float dt)
        {
            if (!_hasValidGroom || _activeMode == HairStrandMode.Legacy) return;
            bool offScreen = s_gameCameraFrame >= Time.frameCount - 1 && _meshRenderer != null && !_meshRenderer.isVisible;
            // off screen nobody sees it: the last level's physics (fewest substeps and guides) at the off-screen rate
            int physicsLevel = offScreen ? HairStrandLod.Levels.Length - 1 : _lod;
            StepPhysicsAtRate(dt, HairStrandLod.SimEvery(_lod, offScreen), HairStrandLod.SubstepsAt(physicsLevel), HairStrandLod.GuideStrideAt(physicsLevel));
        }

        /// <summary>A frame of <paramref name="dt"/> seconds at a physics rate of a step every <paramref name="every"/> frames (the
        /// game: <see cref="StepPhysicsByLevel"/>; look-dev: MotionPreview <c>-motionSimEvery</c> films a far character's rate up close).
        /// 1 with 3 substeps = <see cref="StepPhysics"/>. <paramref name="substeps"/>: of each step (1..3); <paramref name="guideStride"/>:
        /// every n-th guide simulated, the rest following (<see cref="HairStrandSim.GuideStride"/>).</summary>
        public void StepPhysicsAtRate(float dt, int every, int substeps = HairStrandSim.DefaultSubsteps, int guideStride = 1)
        {
            if (!_hasValidGroom || _activeMode == HairStrandMode.Legacy) return;
            _sim.Substeps = substeps;
            _sim.GuideStride = guideStride;
            if (every <= 1)
            {
                SimEveryNow = 1;
                StepNow(_simDebt + dt, _debtFrames + 1);
                return;
            }
            // a cut or a teleport between steps: the hair snaps to the pose, as a step every frame would (Step's own test sees one
            // frame's move; StepCarried only the frames' move together)
            Vector3 headPos = _headFrame.headBone != null ? _headFrame.headBone.position : Vector3.zero;
            bool jumped = _carrying && (headPos - _carryHeadPos).sqrMagnitude > HairStrandSim.TeleportDist * HairStrandSim.TeleportDist;
            _carryHeadPos = headPos;
            if (jumped)
            {
                ResetPhysicsState();
                return;
            }
            if (SimEveryNow <= 1) _simWait = _simPhase % every;   // coming onto a slow rate: characters spread over its frames
            SimEveryNow = every;
            _simDebt += dt;
            _debtFrames++;
            if (++_simWait >= every) StepNow(_simDebt, _debtFrames);
            else Carry();
        }

        /// <summary>One physics step over <paramref name="frames"/> frames' time <paramref name="dt"/>, then the nodes to the GPU (the old
        /// StepPhysics body; one frame = <see cref="HairStrandSim.Step"/>, as always).</summary>
        void StepNow(float dt, int frames)
        {
            ClearCarry();
            _inMotionStep = true;
            try
            {
                if (frames > 1) _sim.StepCarried(dt, frames);
                else _sim.Step(dt);
                PhysicsSteps++;
                long tMark = HairStrandSim.Timings != null ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
                UploadDynamicGuideBuffer();
                HairStrandSim.Mark("upload", ref tMark);
                SyncRendererVisibilityAndAccessories();
                HairStrandSim.Mark("sync", ref tMark);
                if (_headFrame.headBone != null)
                {
                    _lastUploadedHeadPos = _headFrame.headBone.position;
                    _lastUploadedHeadRot = _headFrame.headBone.rotation;
                    _hasUploadedPose = true;
                }
            }
            finally
            {
                _inMotionStep = false;
            }
        }

        /// <summary>A frame between steps: the GPU draws the last step's nodes moved rigidly from that step's head to the head now.</summary>
        void Carry()
        {
            _carrying = true;
            CarriedFrames++;
            if (_meshRenderer == null) return;
            _mpb ??= new MaterialPropertyBlock();
            _meshRenderer.GetPropertyBlock(_mpb);
            WriteHeadMatrices(_mpb);
            _meshRenderer.SetPropertyBlock(_mpb);
            SyncRendererVisibilityAndAccessories();
            // the GPU draws the hair for this head now (EnsureReadyForRender, edit mode: no snap to the pose)
            if (_headFrame.headBone != null)
            {
                _lastUploadedHeadPos = _headFrame.headBone.position;
                _lastUploadedHeadRot = _headFrame.headBone.rotation;
                _hasUploadedPose = true;
            }
        }

        /// <summary>Back to the nodes as they are (a step, a reset, a new groom): no carry, no time owed.</summary>
        void ClearCarry()
        {
            _carrying = false;
            _simDebt = 0f;
            _debtFrames = 0;
            _simWait = 0;
        }

        void LateUpdate()
        {
            if (!Application.isPlaying) return;
            if (!_hasValidGroom || _activeMode == HairStrandMode.Legacy) return;
            // If HairSway is driving us via Step(dt) inside MotionPreview or its own LateUpdate, avoid double-stepping in the same frame!
            if (TryGetComponent<HairSway>(out var sway) && sway.isActiveAndEnabled) return;
            StepPhysicsByLevel(Time.deltaTime);
        }

        /// <summary>Called right before URP renders any camera: keeps EditMode / PhotoMatchPreview snaps synced after CreatorPose.Relax.</summary>
        internal void EnsureReadyForRender()
        {
            if (!_hasValidGroom || _activeMode == HairStrandMode.Legacy || _inMotionStep) return;
            if (_headFrame.headBone == null) return;

            bool headMoved = !_hasUploadedPose ||
                             (_headFrame.headBone.position - _lastUploadedHeadPos).sqrMagnitude > 1e-7f ||
                             Quaternion.Angle(_headFrame.headBone.rotation, _lastUploadedHeadRot) > 0.05f;

            if (!Application.isPlaying && (headMoved || _gpuDirty))
            {
                // EditMode / batch studio render: snap cleanly to the newly posed Head/body (e.g. CreatorPose.Relax)!
                ResetPhysicsState();
            }
            else if (_gpuDirty)
            {
                UploadDynamicGuideBuffer();
                SyncRendererVisibilityAndAccessories();
            }
        }

        // ------------------------------------------------------------------ groom build & GPU buffers

        void RebuildGroom()
        {
            CollectHairRenderers(_hairScratch);

            // Extract live guide splines, geometric strands, 3D flyaways, and skin-projected laid edges / baby hairs
            _groom = HairStrandExtractor.Extract(
                gameObject,
                _hairScratch,
                _styleId,
                _isFemale,
                _hairlineSlider,
                _activeMode,
                _activeEdges,
                _activeFlyaways,
                out _headFrame,
                _hairlineShape);

            if (_groom == null || _groom.TotalStrandCount == 0 || _headFrame.headBone == null)
            {
                MedianGuideRadius = 0f;
                _hasValidGroom = false;
                if (_meshRenderer != null) _meshRenderer.enabled = false;
                RestoreAllLegacyMaterials();
                DisposeGpuResources(); // the last groom's buffers, materials and shared ribbon go too (they stayed held)
                return;
            }
            MedianGuideRadius = _groom.MedianGuideRadius;

            // Initialize per-strand XPBD simulator
            _sim.Initialize(gameObject, _headFrame, _groom.guides);
            ClearCarry();
            HairStrandExtractor.Mark("sim init");

            // Build GPU buffers & procedural 2-submesh strand mesh (Submesh 0 = A2C main strands, Submesh 1 = smooth alpha-blended edges & flyaways)
            if (!BuildGpuResources())
            {
                RevertToLegacy();
                return;
            }

            HairStrandExtractor.Mark("gpu resources");
            _hasValidGroom = true;
            ApplyLegacySubmeshVisibility();
            ApplyStyleTuning();
            if (_lod > 0) ApplyLod();   // a rebuilt groom keeps the level its character was on (new counts: new thinner ribbons)
            ApplyMaterialProperties();
            UploadDynamicGuideBuffer();
            SyncRendererVisibilityAndAccessories();
            HairStrandExtractor.Mark("apply");

            if (_headFrame.headBone != null)
            {
                _lastUploadedHeadPos = _headFrame.headBone.position;
                _lastUploadedHeadRot = _headFrame.headBone.rotation;
                _hasUploadedPose = true;
            }

            // Copy colors immediately if CharacterAppearance is present
            if (TryGetComponent<CharacterAppearance>(out var app))
            {
                SetColors(app.hairColor, app.hairTipColor, app.hairTipLength, HairStyles.SupportsDyedTips(_styleId));
            }
        }

        bool BuildGpuResources()
        {
            DisposeGpuResources();

            if (_strandShader == null) _strandShader = Shader.Find(StrandShaderName);
            if (_strandShader == null)
            {
                Debug.LogWarning($"[HairStrandRenderer] Shader '{StrandShaderName}' not found; falling back to Legacy hair.");
                return false;
            }

            // Ensure child renderer object parented to Head bone so frustum bounds stay locked to the head
            if (_renderObj == null)
            {
                var existing = _headFrame.headBone.Find(ChildName);
                _renderObj = existing != null ? existing.gameObject : new GameObject(ChildName);
                _renderObj.transform.SetParent(_headFrame.headBone, false);
                _renderObj.transform.localPosition = Vector3.zero;
                _renderObj.transform.localRotation = Quaternion.identity;
                _renderObj.transform.localScale = Vector3.one;
                _renderObj.hideFlags = HideFlags.DontSaveInEditor | HideFlags.DontSaveInBuild;
                // TryGetComponent, not `GetComponent() ?? AddComponent()`: in the editor a missing component comes back as a
                // fake-null object that `??` keeps, and the next use threw MissingComponentException in every batch (2026-12-03, B)
                if (!_renderObj.TryGetComponent(out _meshFilter)) _meshFilter = _renderObj.AddComponent<MeshFilter>();
                if (!_renderObj.TryGetComponent(out _meshRenderer)) _meshRenderer = _renderObj.AddComponent<MeshRenderer>();
            }
            else if (_renderObj.transform.parent != _headFrame.headBone)
            {
                _renderObj.transform.SetParent(_headFrame.headBone, false);
                _renderObj.transform.localPosition = Vector3.zero;
                _renderObj.transform.localRotation = Quaternion.identity;
                _renderObj.transform.localScale = Vector3.one;
            }

            // Create opaque/A2C material (Submesh 0) and smooth alpha-blended material (Submesh 1)
            _opaqueMat = new Material(_strandShader)
            {
                name = "M_HairStrand_Opaque (Runtime)",
                hideFlags = HideFlags.DontSaveInEditor | HideFlags.DontSaveInBuild,
            };
            _opaqueMat.DisableKeyword("_STRAND_BLEND");
            _opaqueMat.SetFloat("_StrandBlend", 0f);
            _opaqueMat.SetFloat("_SrcBlend", (float)BlendMode.One);
            _opaqueMat.SetFloat("_DstBlend", (float)BlendMode.Zero);
            _opaqueMat.SetFloat("_ZWriteMode", 1f);
            _opaqueMat.SetFloat("_AlphaToMask", 1f);
            _opaqueMat.renderQueue = (int)RenderQueue.AlphaTest;

            _blendMat = new Material(_strandShader)
            {
                name = "M_HairStrand_Blend (Runtime)",
                hideFlags = HideFlags.DontSaveInEditor | HideFlags.DontSaveInBuild,
            };
            _blendMat.EnableKeyword("_STRAND_BLEND");
            _blendMat.SetFloat("_StrandBlend", 1f);
            _blendMat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            _blendMat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            _blendMat.SetFloat("_ZWriteMode", 0f);
            _blendMat.SetFloat("_AlphaToMask", 0f);
            _blendMat.renderQueue = (int)RenderQueue.Transparent;

            // Upload immutable StrandDesc buffer (opaque strands followed by blended edges/flyaways)
            int opaqueCount = _groom.opaqueStrands.Count;
            int blendCount = _groom.blendStrands.Count;
            int totalStrands = opaqueCount + blendCount;
            var allStrands = new StrandDescGpu[Mathf.Max(1, totalStrands)];
            for (int i = 0; i < opaqueCount; i++) allStrands[i] = _groom.opaqueStrands[i];
            for (int i = 0; i < blendCount; i++) allStrands[opaqueCount + i] = _groom.blendStrands[i];

            _strandBuffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, allStrands.Length, Marshal.SizeOf<StrandDescGpu>());
            _strandBuffer.SetData(allStrands);

            // Allocate dynamic guide node buffer (always >= 1 element for D3D12 validity)
            int guideNodeCount = Mathf.Max(1, _sim.SimulatedNodeCount);
            _guideBuffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, guideNodeCount, Marshal.SizeOf<GuideNodeGpu>());
            if (_sim.GpuNodes != null && _sim.GpuNodes.Length > 0)
                _guideBuffer.SetData(_sim.GpuNodes);
            else
                _guideBuffer.SetData(new GuideNodeGpu[1]);

            // Upload static skin-conforming node buffer (laid edges / baby hairs / crown flyaways)
            int staticCount = Mathf.Max(1, _groom.staticNodes.Count);
            _staticBuffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, staticCount, Marshal.SizeOf<StaticNodeGpu>());
            if (_groom.staticNodes.Count > 0)
                _staticBuffer.SetData(_groom.staticNodes);
            else
                _staticBuffer.SetData(new StaticNodeGpu[1]);
            HairStrandExtractor.Mark("gpu buffers");

            // The procedural 2-submesh strand ribbon mesh (positions store (t, side, 0); uv0.x stores strandIndex): nothing in it is this
            // character's, so it is shared by everyone with the same strand counts and segments (AcquireRibbon)
            int segOpaque = Mathf.Clamp(_groom.OpaqueSegments, 6, 16);
            int segBlend = Mathf.Clamp(_groom.BlendSegments, 5, 10);
            _ribbon = AcquireRibbon(opaqueCount, blendCount, segOpaque, segBlend);
            _mesh = _ribbon.mesh;

            _meshFilter.sharedMesh = _mesh;
            _meshRenderer.sharedMaterials = new[] { _opaqueMat, _blendMat };
            _meshRenderer.shadowCastingMode = ShadowCastingMode.On;
            _meshRenderer.receiveShadows = true;
            _meshRenderer.lightProbeUsage = LightProbeUsage.BlendProbes;
            _meshRenderer.motionVectorGenerationMode = MotionVectorGenerationMode.Object;   // the strand shader's own MotionVectors pass
            _meshRenderer.enabled = true;
            _gpuDirty = true;
            _motionReset = true;
            return true;
        }

        // ------------------------------------------------------------------ ribbon meshes, shared

        // 2026-12-05 (work/spawn_share/STATUS.md): a ribbon holds nothing of its character (each vertex is (t, side, 0) and its strand's
        // index; the shader reads the rest from the character's buffers), so everyone with the same strand counts and segments draws the
        // same one. Before, every character built its own: a silk press 14 MB and 10-30 ms of a spawn. Counted by the renderers drawing it;
        // the last IdleRibbons no one draws any more stay for the next character with those counts.
        sealed class Ribbon
        {
            public Mesh mesh;
            public (int opaque, int blend, int segOpaque, int segBlend, int stride, int blendStride) key;
            public int users;
            public long used;
        }

        static readonly Dictionary<(int opaque, int blend, int segOpaque, int segBlend, int stride, int blendStride), Ribbon> Ribbons =
            new Dictionary<(int opaque, int blend, int segOpaque, int segBlend, int stride, int blendStride), Ribbon>();
        static long _ribbonClock;
        Ribbon _ribbon;

        /// <summary>How many ribbon meshes no character draws any more stay for the next one with the same strand counts (5-20 MB each;
        /// 0 = destroy each as soon as no one draws it).</summary>
        public static int IdleRibbons = 2;

        /// <summary>Ribbon meshes alive now: how many, how many are drawn and by how many characters.</summary>
        public static (int ribbons, int drawn, int users) RibbonStats
        {
            get
            {
                int n = 0, drawn = 0, users = 0;
                foreach (var r in Ribbons.Values)
                {
                    if (r.mesh == null) continue;
                    n++;
                    if (r.users > 0) { drawn++; users += r.users; }
                }
                return (n, drawn, users);
            }
        }

        /// <summary>Destroys the ribbon meshes no character draws now (a scene change, low memory).</summary>
        public static void ReleaseUnusedRibbons()
        {
            int keep = IdleRibbons;
            IdleRibbons = 0;
            try { TrimRibbons(); }
            finally { IdleRibbons = keep; }
        }

        static Ribbon AcquireRibbon(int opaque, int blend, int segOpaque, int segBlend, int stride = 1, int blendStride = 1)
        {
            var key = (opaque, blend, segOpaque, segBlend, stride, blendStride);
            if (!Ribbons.TryGetValue(key, out var r) || r.mesh == null)
            {
                r = new Ribbon { mesh = BuildRibbon(opaque, blend, segOpaque, segBlend, stride, blendStride), key = key };
                Ribbons[key] = r;
            }
            r.users++;
            r.used = ++_ribbonClock;
            TrimRibbons();
            return r;
        }

        static void ReleaseRibbon(Ribbon r)
        {
            if (r.users > 0) r.users--;
            r.used = ++_ribbonClock;
            if (r.users > 0) return;
            if (!Ribbons.TryGetValue(r.key, out var now) || now != r) KillRibbon(r);   // replaced (its mesh was destroyed elsewhere)
            else TrimRibbons();
        }

        /// <summary>Destroys the idle ribbons used longest ago beyond <see cref="IdleRibbons"/>.</summary>
        static void TrimRibbons()
        {
            int keep = Mathf.Max(0, IdleRibbons);
            int idle = 0;
            foreach (var r in Ribbons.Values)
                if (r.users == 0) idle++;
            if (idle <= keep) return;
            var order = new List<Ribbon>();
            foreach (var r in Ribbons.Values)
                if (r.users == 0) order.Add(r);
            order.Sort((a, b) => a.used.CompareTo(b.used));
            for (int i = 0; i < order.Count && idle > keep; i++, idle--) KillRibbon(order[i]);
        }

        static void KillRibbon(Ribbon r)
        {
            if (Ribbons.TryGetValue(r.key, out var now) && now == r) Ribbons.Remove(r.key);
            if (r.mesh != null)
            {
                if (Application.isPlaying) Destroy(r.mesh);
                else DestroyImmediate(r.mesh);
            }
            r.mesh = null;
        }

        /// <summary>The strand ribbon mesh for these counts (built as before 2026-12-05, now once per counts: <see cref="AcquireRibbon"/>):
        /// a quad strip per strand, positions (t, side, 0), uv0.x the strand's index, opaque strands in submesh 0, blended ones in 1.
        /// A distance level (<see cref="HairStrandLod"/>, 2026-12-06) draws every <paramref name="stride"/>-th opaque strand and every
        /// <paramref name="blendStride"/>-th blended one (0 = none) of the same buffers; strides 1 / 1 build the full ribbon exactly as before.</summary>
        static Mesh BuildRibbon(int opaqueStrands, int blendStrands, int segOpaque, int segBlend, int stride = 1, int blendStride = 1)
        {
                stride = Mathf.Max(1, stride);
                int opaqueCount = (opaqueStrands + stride - 1) / stride;
                int blendCount = blendStride > 0 ? (blendStrands + blendStride - 1) / blendStride : 0;
                int vertsOpaque = opaqueCount * (segOpaque + 1) * 2;
                int vertsBlend = blendCount * (segBlend + 1) * 2;
                int totalVerts = vertsOpaque + vertsBlend;

                var positions = new Vector3[totalVerts];
                var uvs = new Vector2[totalVerts];
                var indicesOpaque = new int[opaqueCount * segOpaque * 6];
                var indicesBlend = new int[blendCount * segBlend * 6];

                int vWrite = 0, iWrite = 0;
                for (int s = 0; s < opaqueCount; s++)
                {
                    int baseV = vWrite;
                    float sFloat = s * stride;
                    for (int k = 0; k <= segOpaque; k++)
                    {
                        float t = k / (float)segOpaque;
                        positions[vWrite] = new Vector3(t, -1f, 0f);
                        uvs[vWrite] = new Vector2(sFloat, 0f);
                        vWrite++;
                        positions[vWrite] = new Vector3(t, 1f, 0f);
                        uvs[vWrite] = new Vector2(sFloat, 1f);
                        vWrite++;
                    }
                    for (int k = 0; k < segOpaque; k++)
                    {
                        int v0 = baseV + k * 2;
                        indicesOpaque[iWrite++] = v0;
                        indicesOpaque[iWrite++] = v0 + 1;
                        indicesOpaque[iWrite++] = v0 + 2;
                        indicesOpaque[iWrite++] = v0 + 1;
                        indicesOpaque[iWrite++] = v0 + 3;
                        indicesOpaque[iWrite++] = v0 + 2;
                    }
                }

                iWrite = 0;
                for (int b = 0; b < blendCount; b++)
                {
                    int baseV = vWrite;
                    float sFloat = opaqueStrands + b * blendStride;
                    for (int k = 0; k <= segBlend; k++)
                    {
                        float t = k / (float)segBlend;
                        positions[vWrite] = new Vector3(t, -1f, 0f);
                        uvs[vWrite] = new Vector2(sFloat, 0f);
                        vWrite++;
                        positions[vWrite] = new Vector3(t, 1f, 0f);
                        uvs[vWrite] = new Vector2(sFloat, 1f);
                        vWrite++;
                    }
                    for (int k = 0; k < segBlend; k++)
                    {
                        int v0 = baseV + k * 2;
                        indicesBlend[iWrite++] = v0;
                        indicesBlend[iWrite++] = v0 + 1;
                        indicesBlend[iWrite++] = v0 + 2;
                        indicesBlend[iWrite++] = v0 + 1;
                        indicesBlend[iWrite++] = v0 + 3;
                        indicesBlend[iWrite++] = v0 + 2;
                    }
                }

                var mesh = new Mesh
                {
                    name = "HairStrands_ProceduralMesh",
                    indexFormat = IndexFormat.UInt32,
                    hideFlags = HideFlags.DontSaveInEditor | HideFlags.DontSaveInBuild,
                };
                mesh.vertices = positions;
                mesh.uv = uvs;
                mesh.subMeshCount = 2;
                mesh.SetTriangles(indicesOpaque, 0, calculateBounds: false);
                mesh.SetTriangles(indicesBlend, 1, calculateBounds: false);
                // Generous head-centered bounds prevent frustum culling at close-up or dynamic hair motion
                mesh.bounds = new Bounds(new Vector3(0f, -0.12f, 0f), new Vector3(1.5f, 1.8f, 1.5f));
            return mesh;
        }

        void DisposeGpuResources()
        {
            _guideBuffer?.Dispose(); _guideBuffer = null;
            _guidePrevBuffer?.Dispose(); _guidePrevBuffer = null;
            _drawnSinceUpload = _uploadedSinceDrawn = false;
            _motionReset = true;
            _staticBuffer?.Dispose(); _staticBuffer = null;
            _strandBuffer?.Dispose(); _strandBuffer = null;
            ReleaseLodRibbons();
            if (_ribbon != null)
            {
                ReleaseRibbon(_ribbon);   // shared: destroyed after its last user (beyond the idle ones kept)
                _ribbon = null;
            }
            _mesh = null;
            if (_meshFilter != null) _meshFilter.sharedMesh = null;
            if (_opaqueMat != null)
            {
                if (Application.isPlaying) Destroy(_opaqueMat);
                else DestroyImmediate(_opaqueMat);
                _opaqueMat = null;
            }
            if (_blendMat != null)
            {
                if (Application.isPlaying) Destroy(_blendMat);
                else DestroyImmediate(_blendMat);
                _blendMat = null;
            }
        }

        void ApplyStyleTuning()
        {
            if (_opaqueMat == null || _blendMat == null || _groom == null) return;
            // Style-specific Marschner gloss & translucency tuning calibrated per hair texture
            var cat = _groom.category;
            bool isLocs = cat == HairMeshCategory.Locs;
            bool isAfro = cat == HairMeshCategory.VolumeAfro;
            bool isBraidOrTwist = cat == HairMeshCategory.Braids || cat == HairMeshCategory.Twists;
            bool isWavyOrCurly = cat == HairMeshCategory.CardsWavy || cat == HairMeshCategory.CardsCurly;

            float exp1 = isLocs ? 42f : isAfro ? 50f : isBraidOrTwist ? 92f : isWavyOrCurly ? 115f : 135f;
            float spec1 = isLocs ? 0.055f : isAfro ? 0.10f : isBraidOrTwist ? 0.16f : isWavyOrCurly ? 0.20f : 0.24f;
            float spec2 = isLocs ? 0.075f : isAfro ? 0.14f : isBraidOrTwist ? 0.16f : isWavyOrCurly ? 0.26f : 0.28f;
            float trans = isLocs ? 0.22f : isAfro ? 0.30f : isBraidOrTwist ? 0.28f : isWavyOrCurly ? 0.38f : 0.40f;
            float ambSheen = isLocs ? 0.015f : isAfro ? 0.015f : isBraidOrTwist ? 0.012f : 0.011f;
            float rootDark = isLocs ? 0.30f : 0.38f;

            _opaqueMat.SetFloat(SpecExp1Id, exp1);
            _opaqueMat.SetFloat(SpecStrength1Id, spec1);
            _opaqueMat.SetFloat(SpecStrength2Id, spec2);
            _opaqueMat.SetFloat(TranslucencyId, trans);
            _opaqueMat.SetFloat(AmbientSheenId, ambSheen);
            _opaqueMat.SetFloat(RootDarkenId, rootDark);
            _opaqueMat.SetFloat(WidthScaleId, 1.0f);
            _opaqueMat.SetFloat(AlphaBoostId, 1.0f);

            // Blended material: fine gossamer backlit flyaways & sleek gelled laid edges
            _blendMat.SetFloat(SpecExp1Id, 120f);
            _blendMat.SetFloat(SpecStrength1Id, isLocs ? 0.12f : 0.26f);
            _blendMat.SetFloat(SpecStrength2Id, isLocs ? 0.14f : 0.24f);
            _blendMat.SetFloat(TranslucencyId, isLocs ? 0.42f : 0.78f);
            _blendMat.SetFloat(AmbientSheenId, 0.014f);
            _blendMat.SetFloat(WidthScaleId, 1.0f);
            _blendMat.SetFloat(AlphaBoostId, 1.0f);
        }

        void ApplyMaterialProperties()
        {
            if (_meshRenderer == null || _strandBuffer == null || _guideBuffer == null || _staticBuffer == null) return;
            _mpb ??= new MaterialPropertyBlock();
            _meshRenderer.GetPropertyBlock(_mpb);

            _mpb.SetBuffer(GuideNodesId, _guideBuffer);
            _mpb.SetBuffer(StaticNodesId, _staticBuffer);
            _mpb.SetBuffer(StrandsId, _strandBuffer);
            _mpb.SetFloat(GuideNodesPerStrandId, HairStrandSystem.NodesPerGuide);
            _mpb.SetFloat(StaticNodesPerStrandId, HairStrandSystem.NodesPerStaticStrand);

            // CRITICAL PROJECT RULE: ALWAYS pass linear colors via SetVector (NEVER SetColor -> double-linearization bug!)
            Color hairLin = _hairColor.linear;
            Color tipLin = _tipColor.linear;
            _mpb.SetVector(HairColorId, new Vector4(hairLin.r, hairLin.g, hairLin.b, 1f));
            _mpb.SetVector(TipColorId, new Vector4(tipLin.r, tipLin.g, tipLin.b, 1f));
            _mpb.SetFloat(TipLengthId, _tipLength);
            _mpb.SetFloat(AllowTipDyeId, _allowTipDye ? 1f : 0f);

            WriteHeadMatrices(_mpb);
            if (_motionReset) WriteMotionPrev(_mpb, _guideBuffer, _curHead, _curCarry, _curCarryOn);   // never a disposed buffer
            _meshRenderer.SetPropertyBlock(_mpb);
        }

        void UploadDynamicGuideBuffer()
        {
            if (_guideBuffer == null || _meshRenderer == null) return;
            if (_sim.GpuNodes != null && _sim.GpuNodes.Length > 0 && _sim.GpuNodes.Length == _guideBuffer.count)
            {
                // motion vectors: the nodes the last render drew stay in the other buffer (the first upload after a render swaps)
                if (_drawnSinceUpload)
                {
                    if (_guidePrevBuffer == null || _guidePrevBuffer.count != _guideBuffer.count)
                    {
                        _guidePrevBuffer?.Dispose();
                        _guidePrevBuffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, _guideBuffer.count, Marshal.SizeOf<GuideNodeGpu>());
                    }
                    (_guideBuffer, _guidePrevBuffer) = (_guidePrevBuffer, _guideBuffer);
                    _drawnSinceUpload = false;
                }
                _guideBuffer.SetData(_sim.GpuNodes);
                _uploadedSinceDrawn = true;
            }

            _mpb ??= new MaterialPropertyBlock();
            _meshRenderer.GetPropertyBlock(_mpb);
            _mpb.SetBuffer(GuideNodesId, _guideBuffer);
            WriteHeadMatrices(_mpb);
            _meshRenderer.SetPropertyBlock(_mpb);
            _gpuDirty = false;
        }

        /// <summary>Motion vectors (2026-12-06, work/motion_vectors): once a frame, right before the first render, last render's nodes, head
        /// and carry go to the strand shader's MotionVectors pass (_GuideNodesPrev, _HeadToWorldPrev, _GuideCarryPrev, _GuideCarryOnPrev) and
        /// what this render draws is kept for the next frame. After a reset, a new groom or a frame without a render: no motion of the
        /// hair's own (the previous state = this one). Only TAA / motion blur cameras draw the pass; nothing else reads these.</summary>
        void PrepareMotion()
        {
            int f = Time.frameCount;
            if (_motionFrame == f || !_hasValidGroom || _activeMode == HairStrandMode.Legacy) return;
            if (_meshRenderer == null || _guideBuffer == null) return;
            bool fresh = _motionReset || _motionFrame != f - 1;
            var prevNodes = !fresh && _uploadedSinceDrawn && _guidePrevBuffer != null ? _guidePrevBuffer : _guideBuffer;
            _mpb ??= new MaterialPropertyBlock();
            _meshRenderer.GetPropertyBlock(_mpb);
            if (fresh) WriteMotionPrev(_mpb, _guideBuffer, _curHead, _curCarry, _curCarryOn);
            else WriteMotionPrev(_mpb, prevNodes, _drawnHead, _drawnCarry, _drawnCarryOn);
            _meshRenderer.SetPropertyBlock(_mpb);
            _drawnHead = _curHead;
            _drawnCarry = _curCarry;
            _drawnCarryOn = _curCarryOn;
            _uploadedSinceDrawn = false;
            _drawnSinceUpload = true;
            _motionFrame = f;
            _motionReset = false;
        }

        static void WriteMotionPrev(MaterialPropertyBlock mpb, GraphicsBuffer nodes, Matrix4x4 head, Matrix4x4 carry, float carryOn)
        {
            mpb.SetBuffer(GuideNodesPrevId, nodes);
            mpb.SetMatrix(HeadToWorldPrevId, head);
            mpb.SetMatrix(GuideCarryPrevId, carry);
            mpb.SetFloat(GuideCarryOnPrevId, carryOn);
        }

        void WriteHeadMatrices(MaterialPropertyBlock mpb)
        {
            if (_headFrame.headBone == null) return;
            Matrix4x4 h2w = _headFrame.headBone.localToWorldMatrix;
            mpb.SetMatrix(HeadToWorldId, h2w);
            _curHead = h2w;
            // Between the steps of a slow physics rate the guide nodes ride along with the head (HairStrandPass.hlsl SampleGuide)
            if (_carrying)
            {
                _curCarry = h2w * _sim.SteppedHeadToWorld.inverse;
                _curCarryOn = 1f;
                mpb.SetMatrix(GuideCarryId, _curCarry);
                mpb.SetFloat(GuideCarryOnId, 1f);
            }
            else
            {
                _curCarryOn = 0f;
                mpb.SetFloat(GuideCarryOnId, 0f);
            }

            // World -> anatomical head-centered coordinates (for hat rim clipping)
            Vector3 oW = h2w.MultiplyPoint3x4(_headFrame.originLocal);
            Vector3 rW = _headFrame.headBone.TransformDirection(_headFrame.rightLocal).normalized;
            Vector3 uW = _headFrame.headBone.TransformDirection(_headFrame.upLocal).normalized;
            Vector3 fW = _headFrame.headBone.TransformDirection(_headFrame.fwdLocal).normalized;
            // HatHairClip's rim heights are in the body frame (bind pose, without the character's own scale): a tall or short
            // character (recipe heightScale on the root) is measured in the same units, or the cut slid ~1.4 cm at 0.88 / 1.12
            float k = 1f / Mathf.Max(1e-4f, transform.lossyScale.y);
            var w2a = Matrix4x4.identity;
            w2a.SetRow(0, new Vector4(rW.x, rW.y, rW.z, -Vector3.Dot(rW, oW)) * k);
            w2a.SetRow(1, new Vector4(uW.x, uW.y, uW.z, -Vector3.Dot(uW, oW)) * k);
            w2a.SetRow(2, new Vector4(fW.x, fW.y, fW.z, -Vector3.Dot(fW, oW)) * k);
            w2a.SetRow(3, new Vector4(0f, 0f, 0f, 1f));
            mpb.SetMatrix(WorldToHeadAnatId, w2a);
        }

        // ------------------------------------------------------------------ lossless legacy submesh hiding & restoration

        void CollectHairRenderers(List<SkinnedMeshRenderer> result)
        {
            result.Clear();
            foreach (var smr in GetComponentsInChildren<SkinnedMeshRenderer>(true))
                if (smr != null && smr.name.StartsWith("Hair:", StringComparison.Ordinal))
                    result.Add(smr);
        }

        static Material InvisibleMaterial()
        {
            if (_invisibleMat != null) return _invisibleMat;
            var sh = Shader.Find(InvisibleShaderName);
            if (sh == null) return null;
            _invisibleMat = new Material(sh)
            {
                name = "M_HairStrand_InvisibleSwap (Runtime)",
                hideFlags = HideFlags.DontSaveInEditor | HideFlags.DontSaveInBuild,
            };
            return _invisibleMat;
        }

        void ApplyLegacySubmeshVisibility()
        {
            if (_groom == null || _activeMode == HairStrandMode.Legacy)
            {
                RestoreAllLegacyMaterials();
                return;
            }

            var inv = InvisibleMaterial();
            if (inv == null) return;

            bool replaceCardsAndTubes = _activeMode == HairStrandMode.Strands && _groom.MainStrandCount > 0;
            bool replaceFuzz = _activeMode == HairStrandMode.Strands && _activeFlyaways > 0.02f;
            bool replaceEdges = _activeEdges != HairEdgesMode.None && _groom.BabyHairStrandCount > 0;

            CollectHairRenderers(_hairScratch);
            foreach (var smr in _hairScratch)
            {
                var orig = smr.sharedMaterials;
                if (orig == null || orig.Length == 0) continue;

                // Record original untouched materials once so revert is 100% lossless
                if (!_savedMaterials.ContainsKey(smr))
                {
                    var backup = new Material[orig.Length];
                    Array.Copy(orig, backup, orig.Length);
                    _savedMaterials[smr] = backup;
                }

                var src = _savedMaterials[smr];
                var swapped = new Material[src.Length];
                bool anyChanged = false;

                for (int i = 0; i < src.Length; i++)
                {
                    var role = HairStrandExtractor.ClassifyMaterial(src[i]);
                    bool hide = false;
                    if (role == HairStrandExtractor.SubmeshRole.LegacyEdges && replaceEdges) hide = true;
                    else if (role == HairStrandExtractor.SubmeshRole.LegacyFuzz && replaceFuzz) hide = true;
                    else if (replaceCardsAndTubes &&
                             (role == HairStrandExtractor.SubmeshRole.Cards ||
                              role == HairStrandExtractor.SubmeshRole.BraidTubes ||
                              role == HairStrandExtractor.SubmeshRole.TwistTubes ||
                              role == HairStrandExtractor.SubmeshRole.LocTubes))
                        hide = true;

                    swapped[i] = hide ? inv : src[i];
                    if (hide) anyChanged = true;
                }

                smr.sharedMaterials = anyChanged ? swapped : src;
            }
        }

        /// <summary>Restore all legacy <c>Hair:*</c> renderers to their exact original <c>sharedMaterials</c>.</summary>
        public void RestoreAllLegacyMaterials()
        {
            if (_savedMaterials.Count == 0) return;
            foreach (var kv in _savedMaterials)
            {
                if (kv.Key != null && kv.Value != null)
                    kv.Key.sharedMaterials = kv.Value;
            }
            _savedMaterials.Clear();
        }

        /// <summary>Mirror headwear hiding and HatHairClip rim uniforms from <c>Hair:*</c> renderers onto our strand renderer.</summary>
        void SyncRendererVisibilityAndAccessories()
        {
            if (_meshRenderer == null) return;
            CollectHairRenderers(_hairScratch);

            // If the hairstyle has Hair:* renderers and ALL of them are disabled (e.g. beanie over an afro), hide strands too!
            if (_hairScratch.Count > 0)
            {
                bool anyEnabled = false;
                SkinnedMeshRenderer firstEnabled = null;
                foreach (var smr in _hairScratch)
                {
                    if (smr.enabled && smr.gameObject.activeInHierarchy)
                    {
                        anyEnabled = true;
                        if (firstEnabled == null) firstEnabled = smr;
                    }
                }
                _meshRenderer.enabled = anyEnabled;
                if (!anyEnabled) return;

                // Mirror HatHairClip rim clipping uniforms from the hair renderer's MaterialPropertyBlock
                if (firstEnabled != null)
                {
                    var srcMpb = new MaterialPropertyBlock();
                    firstEnabled.GetPropertyBlock(srcMpb);
                    float clipOn = srcMpb.GetFloat(HatClipOnId);
                    _mpb ??= new MaterialPropertyBlock();
                    _meshRenderer.GetPropertyBlock(_mpb);
                    _mpb.SetFloat(HatClipOnId, clipOn);
                    if (clipOn > 0.5f)
                    {
                        _mpb.SetVector(HatCenterId, srcMpb.GetVector(HatCenterId));
                        _mpb.SetVector(HatRim0Id, srcMpb.GetVector(HatRim0Id));
                        _mpb.SetVector(HatRim1Id, srcMpb.GetVector(HatRim1Id));
                        _mpb.SetVector(HatRim2Id, srcMpb.GetVector(HatRim2Id));
                        _mpb.SetVector(HatRim3Id, srcMpb.GetVector(HatRim3Id));
                    }
                    _meshRenderer.SetPropertyBlock(_mpb);
                }
            }
            else
            {
                _meshRenderer.enabled = _hasValidGroom && _activeMode != HairStrandMode.Legacy;
            }
        }
    }
}
