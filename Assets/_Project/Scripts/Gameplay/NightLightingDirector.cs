using System.Collections.Generic;
using ProjectHollywood.Config;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// Presentation-only night lighting for the Detroit level (NightLightingRules), on every peer that renders:
    /// <list type="bullet">
    /// <item>Indoors / outdoors: a few rays around the camera decide whether the view is inside a building, and the scene
    /// ambient and fog blend toward the indoor palette through GameplayBrightness (which the blackout also dims).</item>
    /// <item>Lamp glow: outdoor fixtures get a soft halo in the mist and street lamps a faint shaft of light, two combined
    /// meshes in all, whose brightness follows each lamp's light (so they die with the blackout).</item>
    /// <item>Outdoors the moon carries more of the light, with solid shadows, and the sky's ambient less.</item>
    /// <item>Wet road: street lamps beside the damp street asphalt are mirrored in it (one combined mesh).</item>
    /// </list>
    /// </summary>
    public sealed class NightLightingDirector : MonoBehaviour
    {
        private static readonly int GlowFogId = Shader.PropertyToID("_LampGlowFog");

        private Camera _camera, _farCamera;
        private Bounds[] _indoorZones = System.Array.Empty<Bounds>();
        private float _authoredFar;
        private float _nextProbe, _nextCamera, _nextLevels, _weight, _applied = -1f;
        private bool _indoors;

        private readonly List<(Light light, float baseIntensity, int firstVertex, int vertexCount)> _halos = new List<(Light, float, int, int)>();
        private readonly List<(Light light, float baseIntensity, int firstVertex, int vertexCount)> _shafts = new List<(Light, float, int, int)>();
        private readonly List<(Light light, float baseIntensity, int firstVertex, int vertexCount)> _reflections = new List<(Light, float, int, int)>();
        private Mesh _haloMesh, _shaftMesh, _reflectionMesh;
        private Color[] _haloColors, _shaftColors, _reflectionColors;
        private Color[] _haloTint, _shaftTint, _reflectionTint;

        /// <summary>How far indoors the view is now (0-1).</summary>
        public float IndoorWeight => _weight;
        public bool Indoors => _indoors;
        public int HaloCount => _halos.Count;
        public int ShaftCount => _shafts.Count;
        /// <summary>Street lamps mirrored in the wet road.</summary>
        public int ReflectionCount => _reflections.Count;
        /// <summary>Review tools: one line per mirrored lamp (where it is, the road's height and footprint).</summary>
        public readonly List<string> ReflectionSurvey = new List<string>();
        /// <summary>The halos' mean brightness against their lamps as dressed (1 = as built, 0 = all dark).</summary>
        public float MeanHaloLevel
        {
            get
            {
                if (_halos.Count == 0) return 0f;
                float sum = 0f; foreach (var halo in _halos) sum += _haloColors[halo.firstVertex].a;
                return sum / _halos.Count;
            }
        }
        public static NightLightingDirector Instance { get; private set; }
        /// <summary>Review tools: judge indoors from here instead of the main camera.</summary>
        public Transform viewOverride;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            OnSceneLoaded(SceneManager.GetActiveScene(), LoadSceneMode.Single);
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null || !scene.isLoaded) return;
            bool night = false;
            foreach (var root in scene.GetRootGameObjects())
                if (root.name == NightLightingRules.SceneMarker || root.name == NightLightingRules.DayMarker) { night = true; break; }
            if (!night) return;
            foreach (var root in scene.GetRootGameObjects()) if (root.GetComponent<NightLightingDirector>() != null) return;
            var go = new GameObject("Night lighting");
            SceneManager.MoveGameObjectToScene(go, scene);
            go.AddComponent<NightLightingDirector>();
        }

        private void Start()
        {
            Instance = this;
            _indoorZones = NightLightingRules.IndoorZones(gameObject.scene.name);
            foreach (var root in gameObject.scene.GetRootGameObjects()) if (root.name == NightLightingRules.DayMarker) { _day = true; break; }
            // By day the sun and the sky stay as authored and nothing glows: only the indoor blend applies.
            if (!_day)
                foreach (var light in FindObjectsByType<Light>(FindObjectsSortMode.None))
                    if (light.type == LightType.Directional && light.isActiveAndEnabled)
                    {
                        light.intensity *= NightLightingRules.MoonGain;
                        light.shadowStrength = NightLightingRules.MoonShadowStrength;
                    }
            GameplayBrightness.Indoor = IndoorPalette;
            GameplayBrightness.OutdoorScale = OutdoorScale;
            GameplayBrightness.Apply();
            if (!_day) BuildGlow();
        }

        /// <summary>A daytime level (NightLightingRules.DayMarker): no moon, no lamp glow, the daylit indoor palette.</summary>
        public bool Daylight => _day;
        private bool _day;
        private IndoorAmbient IndoorPalette => _day ? NightLightingRules.DayIndoor : NightLightingRules.Indoor;
        private Vector3 OutdoorScale => _day ? Vector3.one : NightLightingRules.OutdoorAmbient;

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (_haloMesh) Destroy(_haloMesh);
            if (_farCamera) _farCamera.farClipPlane = _authoredFar;
            if (_shaftMesh) Destroy(_shaftMesh);
            if (_reflectionMesh) Destroy(_reflectionMesh);
        }

        private void LateUpdate()
        {
            float now = Time.unscaledTime;
            if (viewOverride == null && (_camera == null || !_camera.isActiveAndEnabled))
            {
                if (now < _nextCamera) return;
                _nextCamera = now + 1f;
                _camera = Camera.main;
                if (_camera == null) return;
            }
            if (now >= _nextProbe)
            {
                _nextProbe = now + NightLightingRules.ProbeInterval;
                var view = viewOverride != null ? viewOverride.position : _camera.transform.position;
                _indoors = InIndoorZone(view) || ProbeIndoors(view);
            }
            _weight = Mathf.MoveTowards(_weight, _indoors ? 1f : 0f, Time.unscaledDeltaTime / NightLightingRules.BlendSeconds);
            // A late active-scene change makes GameplayBrightness forget the palette and weight (it treats it as a new scene):
            // put them back, and re-apply, whenever that happened.
            if (!GameplayBrightness.Indoor.HasValue)
            {
                GameplayBrightness.Indoor = IndoorPalette; GameplayBrightness.OutdoorScale = OutdoorScale;
                _applied = -1f;
            }
            // Rebuilding the ambient is cheap but not free: only when the blend has moved, in steps.
            if (Mathf.Abs(_weight - _applied) >= .04f || (_weight != _applied && (_weight == 0f || _weight == 1f)))
            {
                _applied = _weight;
                GameplayBrightness.IndoorWeight = _weight;
                GameplayBrightness.Apply();
            }
            Shader.SetGlobalFloat(GlowFogId, RenderSettings.fog ? RenderSettings.fogDensity * NightLightingRules.GlowFogShare : 0f);
            // Draw distance follows the mist: past where it is opaque nothing shows, so nothing is drawn there (a large
            // saving on a phone, and invisible). Indoors the haze thins and the view reaches the scene's full distance again.
            if (_camera != null)
            {
                if (_camera != _farCamera) { _farCamera = _camera; _authoredFar = _camera.farClipPlane; }
                _camera.farClipPlane = NightLightingRules.FarClip(RenderSettings.fog ? RenderSettings.fogDensity : 0f, _authoredFar);
            }
            if (now >= _nextLevels) { _nextLevels = now + NightLightingRules.LevelInterval; UpdateLevels(); }
        }

        /// <summary>Is <paramref name="at"/> inside one of this level's rooms whose ceiling has no collision (NightLightingRules.IndoorZones)?</summary>
        public bool InIndoorZone(Vector3 at)
        {
            foreach (var zone in _indoorZones) if (zone.Contains(at)) return true;
            return false;
        }

        /// <summary>Is <paramref name="at"/> inside a building: a ceiling over and around it, and walls on most sides.</summary>
        public static bool ProbeIndoors(Vector3 at)
        {
            const int mask = Physics.DefaultRaycastLayers;
            int ceilings = 0;
            for (int i = 0; i < 5; i++)
            {
                Vector3 from = i == 0 ? at : at + Quaternion.Euler(0f, 45f + 90f * i, 0f) * Vector3.forward * NightLightingRules.CeilingSpread;
                if (Physics.Raycast(from, Vector3.up, NightLightingRules.CeilingReach, mask, QueryTriggerInteraction.Ignore)) ceilings++;
                if (i == 1 && ceilings == 0) return false;   // nothing overhead at all: outdoors, skip the rest
            }
            if (ceilings < NightLightingRules.CeilingsForIndoors) return false;
            int walls = 0;
            for (int i = 0; i < NightLightingRules.WallRays; i++)
            {
                float a = i * Mathf.PI * 2f / NightLightingRules.WallRays;
                if (Physics.Raycast(at, new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)), NightLightingRules.WallReach, mask, QueryTriggerInteraction.Ignore)) walls++;
            }
            return NightLightingRules.IsIndoors(ceilings, walls);
        }

        // ------------------------------------------------------------------ lamp glow

        private void BuildGlow()
        {
            var haloVerts = new List<Vector3>(); var haloCorners = new List<Vector2>(); var haloSizes = new List<Vector2>(); var haloTris = new List<int>();
            var shaftVerts = new List<Vector3>(); var shaftNormals = new List<Vector3>(); var shaftAlong = new List<Vector2>(); var shaftTris = new List<int>();
            var haloTint = new List<Color>(); var shaftTint = new List<Color>();
            var reflectionVerts = new List<Vector3>(); var reflectionCorners = new List<Vector2>(); var reflectionRoads = new List<Vector2>();
            var reflectionFootprints = new List<Vector4>();
            var reflectionTris = new List<int>(); var reflectionTint = new List<Color>();
            var roads = WetRoads();
            foreach (var light in FindObjectsByType<Light>(FindObjectsSortMode.None))
            {
                // A lamp the phone light budget has parked still gets its glow: far lamps keep looking lit.
                if (!(light.isActiveAndEnabled || PhoneLightBudget.IsParked(light)) || light.type == LightType.Directional || light.intensity <= 0f) continue;
                if (!(NightLightingRules.GlowFor(light.name) is NightLightingRules.GlowStyle style)) continue;
                light.intensity = NightLightingRules.DressedIntensity(style, light.intensity);
                Color tint = light.color * style.strength; tint.a = 1f;
                Vector3 p = light.transform.position;

                int first = haloVerts.Count;
                foreach (var corner in new[] { new Vector2(-1, -1), new Vector2(1, -1), new Vector2(1, 1), new Vector2(-1, 1) })
                { haloVerts.Add(p); haloCorners.Add(corner); haloSizes.Add(new Vector2(style.radius, style.nudge)); haloTint.Add(tint); }
                haloTris.AddRange(new[] { first, first + 1, first + 2, first, first + 2, first + 3 });
                _halos.Add((light, light.intensity, first, 4));

                if (style.shaft && light.type == LightType.Spot && Vector3.Dot(light.transform.forward, Vector3.down) > .7f)
                {
                    int start = shaftVerts.Count;
                    AddShaft(light, shaftVerts, shaftNormals, shaftAlong, shaftTris);
                    for (int i = start; i < shaftVerts.Count; i++) shaftTint.Add(tint);
                    if (shaftVerts.Count > start) _shafts.Add((light, light.intensity, start, shaftVerts.Count - start));
                }

                // Street lamps beside wet road are mirrored in it: the colour carries the lamp's intensity (with a floor, see
                // NightLightingRules.ReflectedIntensity), so the shader's highlight falls off with distance from the lamp.
                if (style.shaft && roads.Count > 0 && RoadBeside(p, roads, out float road, out Bounds footprint))
                {
                    footprint = StreetAround(footprint, roads);
                    int start = reflectionVerts.Count;
                    Color lit = light.color * NightLightingRules.ReflectedIntensity(light.intensity); lit.a = 1f;
                    var area = new Vector4(footprint.min.x, footprint.min.z, footprint.max.x, footprint.max.z);
                    foreach (var corner in new[] { new Vector2(-1, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(-1, 1) })
                    {
                        reflectionVerts.Add(p); reflectionCorners.Add(corner); reflectionRoads.Add(new Vector2(road, 0f));
                        reflectionFootprints.Add(area); reflectionTint.Add(lit);
                    }
                    ReflectionSurvey.Add($"{light.name} at {p:F1}: road {road:F2} m, footprint x {area.x:F1}..{area.z:F1} z {area.y:F1}..{area.w:F1}");
                    reflectionTris.AddRange(new[] { start, start + 1, start + 2, start, start + 2, start + 3 });
                    _reflections.Add((light, light.intensity, start, 4));
                }
            }
            _haloTint = haloTint.ToArray(); _shaftTint = shaftTint.ToArray(); _reflectionTint = reflectionTint.ToArray();
            _haloColors = new Color[_haloTint.Length]; _shaftColors = new Color[_shaftTint.Length]; _reflectionColors = new Color[_reflectionTint.Length];
            if (_halos.Count > 0)
            {
                _haloMesh = new Mesh { name = "Lamp halos", indexFormat = haloVerts.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                _haloMesh.SetVertices(haloVerts); _haloMesh.SetUVs(0, haloCorners); _haloMesh.SetUVs(1, haloSizes);
                _haloMesh.SetColors(_haloTint); _haloMesh.SetTriangles(haloTris, 0);
                var b = _haloMesh.bounds; b.Expand(4f); _haloMesh.bounds = b;
                Part("Lamp halos", _haloMesh, GlowMaterial("Lighting/LampHalo", "ProjectHollywood/Lamp halo"));
            }
            if (_shafts.Count > 0)
            {
                _shaftMesh = new Mesh { name = "Lamp shafts", indexFormat = shaftVerts.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                _shaftMesh.SetVertices(shaftVerts); _shaftMesh.SetNormals(shaftNormals); _shaftMesh.SetUVs(0, shaftAlong);
                _shaftMesh.SetColors(_shaftTint); _shaftMesh.SetTriangles(shaftTris, 0);
                _shaftMesh.RecalculateBounds();
                Part("Lamp shafts", _shaftMesh, GlowMaterial("Lighting/LampShaft", "ProjectHollywood/Lamp shaft"));
            }
            if (_reflections.Count > 0)
            {
                _reflectionMesh = new Mesh { name = "Lamp reflections" };
                _reflectionMesh.SetVertices(reflectionVerts); _reflectionMesh.SetUVs(0, reflectionCorners); _reflectionMesh.SetUVs(1, reflectionRoads);
                _reflectionMesh.SetUVs(2, reflectionFootprints);
                _reflectionMesh.SetColors(_reflectionTint); _reflectionMesh.SetTriangles(reflectionTris, 0);
                // The shader lays each quad on the road between the viewer and its lamp, wherever the viewer stands.
                _reflectionMesh.bounds = new Bounds(_reflectionMesh.bounds.center, new Vector3(4000f, 400f, 4000f));
                Part("Lamp reflections", _reflectionMesh, GlowMaterial("Lighting/LampReflection", "ProjectHollywood/Lamp reflection"));
            }
            UpdateLevels();
        }

        // Bounds of every renderer drawn with the wet street asphalt (renderers switched off for a merged copy keep theirs).
        private static List<Bounds> WetRoads()
        {
            var roads = new List<Bounds>();
            var materials = new List<Material>();
            foreach (var renderer in FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                renderer.GetSharedMaterials(materials);
                foreach (var material in materials)
                    if (material != null && NightLightingRules.IsWetRoad(material.name)) { roads.Add(renderer.bounds); break; }
            }
            return roads;
        }

        // The wet road beside a street lamp: the lowest level street surface within reach of the lamp's foot, and the
        // footprint of the road piece it belongs to (the smallest one that holds it).
        private static bool RoadBeside(Vector3 lamp, List<Bounds> roads, out float height, out Bounds footprint)
        {
            height = 0f; footprint = default;
            const int mask = Physics.DefaultRaycastLayers;
            if (!Physics.Raycast(lamp, Vector3.down, out var foot, 30f, mask, QueryTriggerInteraction.Ignore)) return false;
            float best = float.MaxValue;
            for (int ring = 1; ring <= 3; ring++)
                for (int i = 0; i < 12; i++)
                {
                    float angle = i * Mathf.PI / 6f, reach = NightLightingRules.RoadSearch * ring / 3f;
                    var from = foot.point + new Vector3(Mathf.Sin(angle) * reach, 1.5f, Mathf.Cos(angle) * reach);
                    if (!Physics.Raycast(from, Vector3.down, out var hit, 4f, mask, QueryTriggerInteraction.Ignore) || hit.normal.y < .95f) continue;
                    if (hit.point.y < best && OnRoad(hit.point, roads, out var piece)) { best = hit.point.y; footprint = piece; }
                }
            if (best == float.MaxValue) return false;
            height = best;
            return true;
        }

        // A street drawn as a piece per lane mirrors the lamp across all of it: the piece grows by the road pieces it touches
        // at its height while their joint footprint stays close to what they cover (a crossing street would add lawn corners).
        private static Bounds StreetAround(Bounds piece, List<Bounds> roads)
        {
            static float Area(Bounds b) => b.size.x * b.size.z;
            static float Overlap(Bounds a, Bounds b) =>
                Mathf.Max(0f, Mathf.Min(a.max.x, b.max.x) - Mathf.Max(a.min.x, b.min.x)) * Mathf.Max(0f, Mathf.Min(a.max.z, b.max.z) - Mathf.Max(a.min.z, b.min.z));
            for (bool grew = true; grew;)
            {
                grew = false;
                var reach = piece; reach.Expand(new Vector3(2f, 0f, 2f));
                foreach (var other in roads)
                {
                    if (Mathf.Abs(other.max.y - piece.max.y) > NightLightingRules.RoadTolerance || Overlap(reach, other) <= 0f) continue;
                    if (other.min.x >= piece.min.x && other.max.x <= piece.max.x && other.min.z >= piece.min.z && other.max.z <= piece.max.z) continue;
                    var joint = piece; joint.Encapsulate(other);
                    if (Area(joint) > (Area(piece) + Area(other) - Overlap(piece, other)) * NightLightingRules.StreetJoinSlack) continue;
                    piece = joint; grew = true;
                }
            }
            return piece;
        }

        private static bool OnRoad(Vector3 p, List<Bounds> roads, out Bounds piece)
        {
            piece = default; float smallest = float.MaxValue;
            foreach (var b in roads)
                if (p.x >= b.min.x - .05f && p.x <= b.max.x + .05f && p.z >= b.min.z - .05f && p.z <= b.max.z + .05f &&
                    Mathf.Abs(p.y - b.max.y) <= NightLightingRules.RoadTolerance && b.size.x * b.size.z < smallest)
                { smallest = b.size.x * b.size.z; piece = b; }
            return smallest < float.MaxValue;
        }

        // A cone from just under the lamp head to the ground below it, open at both ends; uv.x runs 0 at the lamp to 1.
        private static void AddShaft(Light light, List<Vector3> verts, List<Vector3> normals, List<Vector2> along, List<int> tris)
        {
            const int sides = 20;
            Vector3 axis = light.transform.forward, apex = light.transform.position + axis * .12f;
            float length = Physics.Raycast(apex, axis, out var hit, light.range, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ? hit.distance : light.range * .6f;
            if (length < 1f) return;
            float spread = Mathf.Tan(Mathf.Deg2Rad * light.spotAngle * .5f) * .72f;
            Vector3 side = Vector3.Cross(axis, Mathf.Abs(axis.y) > .9f ? Vector3.forward : Vector3.up).normalized, up = Vector3.Cross(side, axis);
            int first = verts.Count;
            float[] rings = { 0f, .35f, 1f };
            foreach (float t in rings)
            {
                float radius = .14f + length * t * spread;
                for (int i = 0; i <= sides; i++)
                {
                    float a = i * Mathf.PI * 2f / sides;
                    Vector3 out0 = side * Mathf.Cos(a) + up * Mathf.Sin(a);
                    verts.Add(apex + axis * (length * t) + out0 * radius);
                    normals.Add((out0 - axis * spread).normalized);
                    along.Add(new Vector2(t, 0f));
                }
            }
            for (int r = 0; r < rings.Length - 1; r++)
                for (int i = 0; i < sides; i++)
                {
                    int a = first + r * (sides + 1) + i, b = a + sides + 1;
                    tris.AddRange(new[] { a, b, a + 1, a + 1, b, b + 1 });
                }
        }

        private void Part(string name, Mesh mesh, Material material)
        {
            if (material == null) return;
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off; renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }

        private static Material GlowMaterial(string resource, string shader)
        {
            var material = Resources.Load<Material>(resource);
            if (material != null) return material;
            var found = Shader.Find(shader);
            return found != null ? new Material(found) { name = shader } : null;
        }

        private void UpdateLevels()
        {
            if (_haloMesh != null && Refresh(_halos, _haloTint, _haloColors)) _haloMesh.SetColors(_haloColors);
            if (_shaftMesh != null && Refresh(_shafts, _shaftTint, _shaftColors)) _shaftMesh.SetColors(_shaftColors);
            if (_reflectionMesh != null && Refresh(_reflections, _reflectionTint, _reflectionColors)) _reflectionMesh.SetColors(_reflectionColors);
        }

        private static bool Refresh(List<(Light light, float baseIntensity, int firstVertex, int vertexCount)> lamps, Color[] tint, Color[] colors)
        {
            bool changed = false;
            foreach (var (light, baseIntensity, firstVertex, vertexCount) in lamps)
            {
                float level = NightLightingRules.Level(light != null && (light.isActiveAndEnabled || PhoneLightBudget.IsParked(light)), light != null ? light.intensity : 0f, baseIntensity);
                if (Mathf.Abs(colors[firstVertex].a - level) < .01f) continue;
                changed = true;
                for (int i = firstVertex; i < firstVertex + vertexCount; i++) { var c = tint[i]; c.a = level; colors[i] = c; }
            }
            return changed;
        }
    }
}
