using System;
using UnityEngine;

namespace StackBAGG.Downrange.WebDemo
{
    /// <summary>
    /// Zero-asset procedural outdoor range art:
    /// - Procedural albedo + tangent-space normal maps (_BumpMap) for micro-shaded wood, dirt, gravel, turf & canvas
    /// - 2D equirectangular sky dome with directional sun disc, horizon atmospheric bloom, wispy cirrus & drifting 3D clouds
    /// - Sloped trapezoidal earthen side & backstop berms with grass crests, impact-scar aprons & overhead timber baffles
    /// - Multi-layered jagged mountain ridge horizon & 3-tier evergreen pine forest
    /// - Detailed covered timber shooting bay with corrugated roof, knee braces, sculpted sandbags, chronograph & ammo can
    /// - 3 downrange segmented windsocks (50, 150, 300 yd)
    /// </summary>
    public sealed class RangeProceduralArt : IDisposable
    {
        public Transform SkyDomeTransform { get; private set; }
        public Transform CloudLayerTransform { get; private set; }

        private Transform[][] _windsockRigs;
        private readonly Transform[] _cloudPuffs = new Transform[12];
        private readonly Vector3[] _cloudBasePos = new Vector3[12];
        private readonly float[] _cloudSpeedScale = new float[12];

        private Material _skyMat;
        private Material _cloudMat;
        private Texture2D _daySkyTex;
        private Texture2D _sunsetSkyTex;
        private Texture2D _cloudTex;

        private Texture2D _turfTex;
        private Texture2D _turfNorm;
        private Texture2D _gravelTex;
        private Texture2D _gravelNorm;
        private Texture2D _dirtTex;
        private Texture2D _dirtNorm;
        private Texture2D _woodTex;
        private Texture2D _woodNorm;
        private Texture2D _canvasTex;
        private Texture2D _canvasNorm;
        private Texture2D _corrugatedTex;
        private Texture2D _corrugatedNorm;
        private Texture2D _chronoScreenTex;

        private readonly Texture2D[] _signTextures = new Texture2D[6];
        private Mesh _skyDomeMesh;
        private Mesh _pineConeMesh;
        private Mesh _sandbagMesh;
        private Mesh _sideBermMesh;
        private Mesh _backstopBermMesh;
        private readonly Mesh[] _ridgeMeshes = new Mesh[3];

        private readonly Shader _standardShader;
        private readonly Shader _unlitShader;

        private static readonly Vector3 DaySunEuler = new Vector3(42f, -36f, 0f);
        private static readonly Vector3 SunsetSunEuler = new Vector3(13f, 152f, 0f);
        private int _lastChronoFps = -1;

        public RangeProceduralArt(Shader unlitShader)
        {
            _unlitShader = unlitShader != null ? unlitShader : Shader.Find("Sprites/Default");
            _standardShader = Shader.Find("Standard");
            if (_standardShader == null) _standardShader = _unlitShader;

            Vector3 daySunDir = -(Quaternion.Euler(DaySunEuler) * Vector3.forward);
            Vector3 sunsetSunDir = -(Quaternion.Euler(SunsetSunEuler) * Vector3.forward);

            _daySkyTex = GenerateSkyDomeTexture(
                384, 192, daySunDir,
                new Color(0.13f, 0.37f, 0.72f),
                new Color(0.46f, 0.70f, 0.91f),
                new Color(0.86f, 0.92f, 0.97f),
                new Color(0.50f, 0.58f, 0.54f),
                new Color(1.00f, 0.98f, 0.88f),
                goldenHour: false);

            _sunsetSkyTex = GenerateSkyDomeTexture(
                384, 192, sunsetSunDir,
                new Color(0.11f, 0.17f, 0.36f),
                new Color(0.56f, 0.33f, 0.39f),
                new Color(0.97f, 0.65f, 0.37f),
                new Color(0.36f, 0.27f, 0.24f),
                new Color(1.00f, 0.86f, 0.56f),
                goldenHour: true);

            _cloudTex = GenerateCloudPuffTexture(96);

            GenerateTurfTextures(256, out _turfTex, out _turfNorm);
            GenerateGravelTextures(256, out _gravelTex, out _gravelNorm);
            GenerateDirtBermTextures(256, out _dirtTex, out _dirtNorm);
            GenerateWoodTextures(256, out _woodTex, out _woodNorm);
            GenerateCanvasTextures(128, out _canvasTex, out _canvasNorm);
            GenerateCorrugatedTextures(128, out _corrugatedTex, out _corrugatedNorm);
            _chronoScreenTex = GenerateChronoDisplayTexture(128, 64);
        }

        public void Dispose()
        {
            DestroyObj(_daySkyTex);
            DestroyObj(_sunsetSkyTex);
            DestroyObj(_cloudTex);
            DestroyObj(_turfTex);
            DestroyObj(_turfNorm);
            DestroyObj(_gravelTex);
            DestroyObj(_gravelNorm);
            DestroyObj(_dirtTex);
            DestroyObj(_dirtNorm);
            DestroyObj(_woodTex);
            DestroyObj(_woodNorm);
            DestroyObj(_canvasTex);
            DestroyObj(_canvasNorm);
            DestroyObj(_corrugatedTex);
            DestroyObj(_corrugatedNorm);
            DestroyObj(_chronoScreenTex);
            DestroyObj(_skyMat);
            DestroyObj(_cloudMat);
            DestroyObj(_skyDomeMesh);
            DestroyObj(_pineConeMesh);
            DestroyObj(_sandbagMesh);
            DestroyObj(_sideBermMesh);
            DestroyObj(_backstopBermMesh);
            for (int i = 0; i < _ridgeMeshes.Length; i++) DestroyObj(_ridgeMeshes[i]);
            for (int i = 0; i < _signTextures.Length; i++) DestroyObj(_signTextures[i]);
        }

        private static void DestroyObj(UnityEngine.Object obj)
        {
            if (obj != null) UnityEngine.Object.Destroy(obj);
        }

        public Material CreateTurfMaterial(Vector2 tiling)
        {
            return CreateTexturedPbrMat(_turfTex, _turfNorm, tiling, Color.white, 0.08f, 0.55f);
        }

        public Material CreateGravelMaterial(Vector2 tiling)
        {
            return CreateTexturedPbrMat(_gravelTex, _gravelNorm, tiling, Color.white, 0.06f, 0.85f);
        }

        public Material CreateDirtMaterial(Vector2 tiling)
        {
            return CreateTexturedPbrMat(_dirtTex, _dirtNorm, tiling, Color.white, 0.04f, 0.90f);
        }

        public Material CreateWoodMaterial(Vector2 tiling, Color tint)
        {
            return CreateTexturedPbrMat(_woodTex, _woodNorm, tiling, tint, 0.16f, 0.65f);
        }

        public Material CreateCanvasMaterial(Vector2 tiling, Color tint)
        {
            return CreateTexturedPbrMat(_canvasTex, _canvasNorm, tiling, tint, 0.06f, 0.70f);
        }

        public Material CreateSolidPbrMaterial(Color col, float gloss, float metallic = 0f)
        {
            Material m = new Material(_standardShader);
            m.color = col;
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", gloss);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
            return m;
        }

        private Material CreateTexturedPbrMat(Texture2D albedo, Texture2D normal, Vector2 tiling, Color tint, float gloss, float bumpScale)
        {
            Material m = new Material(_standardShader);
            m.mainTexture = albedo;
            m.mainTextureScale = tiling;
            m.color = tint;
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", gloss);
            if (normal != null && m.HasProperty("_BumpMap"))
            {
                m.SetTexture("_BumpMap", normal);
                m.SetTextureScale("_BumpMap", tiling);
                if (m.HasProperty("_BumpScale")) m.SetFloat("_BumpScale", bumpScale);
                m.EnableKeyword("_NORMALMAP");
            }
            return m;
        }

        /// <summary>
        /// Builds realistic trapezoidal sloped earthen side & backstop berms with grass crests,
        /// dark downrange impact-scar patches, and overhead wooden safety baffles.
        /// Returns thick BoxCollider hosts aligned flush with the sloped berm faces.
        /// </summary>
        public GameObject[] BuildSlopedBermsAndBaffles(Material sideDirtMat, Material backstopDirtMat, Material grassCrestMat, Material timberMat)
        {
            GameObject root = new GameObject("RangeBermsAndBaffles");

            // 1. Sloped Side Berms (Left & Right, z = -10..520 m, height 9.5 m)
            _sideBermMesh = CreateTrapezoidBermMesh(530f, bottomWidth: 21f, topWidth: 5.5f, height: 9.5f);

            GameObject leftVisual = CreateMeshObject(root.transform, "SideBermLeftVisual", _sideBermMesh, new Vector3(-25.0f, 0f, 255f), Quaternion.identity, Vector3.one, sideDirtMat, castShadows: true);
            GameObject rightVisual = CreateMeshObject(root.transform, "SideBermRightVisual", _sideBermMesh, new Vector3(25.0f, 0f, 255f), Quaternion.identity, Vector3.one, sideDirtMat, castShadows: true);
            leftVisual.isStatic = true;
            rightVisual.isStatic = true;

            // Grassy crest strips crowning the side berms
            CreateDecorBox(root.transform, "SideBermLeftCrest", new Vector3(-25.0f, 9.52f, 255f), new Vector3(5.6f, 0.12f, 530f), grassCrestMat, castShadows: false);
            CreateDecorBox(root.transform, "SideBermRightCrest", new Vector3(25.0f, 9.52f, 255f), new Vector3(5.6f, 0.12f, 530f), grassCrestMat, castShadows: false);

            // Solid angled BoxColliders flush with inner 50-deg dirt slopes so bullets trigger dirt plumes right on the visible face
            GameObject leftCol = CreateInvisibleBoxCollider(root.transform, "SideBermLeft", new Vector3(-21.2f, 3.6f, 255f), Quaternion.Euler(0f, 0f, -50f), new Vector3(7.5f, 15.0f, 532f));
            GameObject rightCol = CreateInvisibleBoxCollider(root.transform, "SideBermRight", new Vector3(21.2f, 3.6f, 255f), Quaternion.Euler(0f, 0f, 50f), new Vector3(7.5f, 15.0f, 532f));

            // 2. Sloped Backstop Berm (z toe at 496 m -> 26 m crest at 525 m, width 118 m)
            _backstopBermMesh = CreateTrapezoidBermMesh(118f, bottomWidth: 66f, topWidth: 12f, height: 26f);
            GameObject backVisual = CreateMeshObject(
                root.transform,
                "BackstopBermVisual",
                _backstopBermMesh,
                new Vector3(0f, 0f, 529f),
                Quaternion.Euler(0f, 90f, 0f),
                Vector3.one,
                backstopDirtMat,
                castShadows: true);
            backVisual.isStatic = true;

            CreateDecorBox(root.transform, "BackstopGrassCrest", new Vector3(0f, 26.05f, 529f), new Vector3(118f, 0.25f, 12.2f), grassCrestMat, castShadows: false);

            // Subtle dark impact-scar dirt aprons on the lower backstop face behind each target lane
            Material scarMat = CreateSolidPbrMaterial(new Color(0.28f, 0.21f, 0.15f), 0.03f);
            float[] scarXs = { -3.4f, -2.0f, 0.0f, 3.0f };
            for (int i = 0; i < scarXs.Length; i++)
            {
                GameObject scar = CreateDecorBox(
                    root.transform,
                    $"BermImpactScar_{i}",
                    new Vector3(scarXs[i], 2.2f, 498.5f),
                    new Vector3(2.4f, 3.6f, 0.25f),
                    scarMat,
                    castShadows: false);
                scar.transform.localRotation = Quaternion.Euler(-43.8f, 0f, 0f);
            }

            // Backstop colliders: angled front slope plane + solid core block behind it
            GameObject backFrontCol = CreateInvisibleBoxCollider(root.transform, "BackstopBerm", new Vector3(0f, 11.2f, 514.5f), Quaternion.Euler(-43.8f, 0f, 0f), new Vector3(120f, 39f, 8.0f));
            GameObject backCoreCol = CreateInvisibleBoxCollider(root.transform, "BackstopBerm", new Vector3(0f, 13.0f, 534f), Quaternion.identity, new Vector3(120f, 26f, 32f));

            // 3. Classic Outdoor Range Overhead Timber Safety Baffles (visual only — zero colliders so 33° arcs fly cleanly!)
            Material baffleSteelMat = CreateSolidPbrMaterial(new Color(0.18f, 0.21f, 0.25f), 0.35f, 0.5f);
            float[] baffleZs = { 21.5f, 62.0f };
            for (int i = 0; i < baffleZs.Length; i++)
            {
                float bz = baffleZs[i];
                float h = i == 0 ? 5.6f : 7.0f;
                float span = 18.6f;
                CreateDecorBox(root.transform, $"BafflePostL_{i}", new Vector3(-span * 0.5f, h * 0.5f, bz), new Vector3(0.26f, h, 0.26f), baffleSteelMat, castShadows: true);
                CreateDecorBox(root.transform, $"BafflePostR_{i}", new Vector3(span * 0.5f, h * 0.5f, bz), new Vector3(0.26f, h, 0.26f), baffleSteelMat, castShadows: true);
                GameObject plank = CreateDecorBox(root.transform, $"BaffleBeam_{i}", new Vector3(0f, h - 0.55f, bz), new Vector3(span + 0.5f, 1.05f, 0.22f), timberMat, castShadows: true);
                plank.transform.localRotation = Quaternion.Euler(14f, 0f, 0f);
                CreateDecorBox(root.transform, $"BaffleCap_{i}", new Vector3(0f, h + 0.04f, bz), new Vector3(span + 0.6f, 0.14f, 0.36f), baffleSteelMat, castShadows: false);
            }

            return new[] { leftCol, rightCol, backFrontCol, backCoreCol };
        }

        public void BuildSkyAndScenery(int vfxLayer)
        {
            BuildSkyDome(vfxLayer);
            BuildCloudLayer(vfxLayer);
            BuildShootingBay();
            BuildYardageSigns();
            BuildWindFlags();
            BuildHorizonMountainsAndTrees();
        }

        public void ApplyLightingPreset(Light sun, Camera mainCam, bool goldenHour)
        {
            QualitySettings.shadows = ShadowQuality.All;
            QualitySettings.shadowResolution = ShadowResolution.Medium;
            QualitySettings.shadowDistance = 145f;
            QualitySettings.pixelLightCount = 4;

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;

            if (goldenHour)
            {
                if (_skyMat != null) _skyMat.mainTexture = _sunsetSkyTex;
                if (_cloudMat != null) _cloudMat.color = new Color(1.0f, 0.80f, 0.56f, 0.76f);
                if (mainCam != null) mainCam.backgroundColor = new Color(0.75f, 0.49f, 0.34f);
                if (sun != null)
                {
                    sun.transform.rotation = Quaternion.Euler(SunsetSunEuler);
                    sun.intensity = 1.32f;
                    sun.color = new Color(1.0f, 0.74f, 0.44f);
                    sun.shadows = LightShadows.Soft;
                    sun.shadowStrength = 0.65f;
                }
                RenderSettings.ambientSkyColor = new Color(0.36f, 0.31f, 0.48f);
                RenderSettings.ambientEquatorColor = new Color(0.74f, 0.50f, 0.37f);
                RenderSettings.ambientGroundColor = new Color(0.28f, 0.22f, 0.17f);
                RenderSettings.fogColor = new Color(0.78f, 0.55f, 0.41f);
                RenderSettings.fogDensity = 0.00058f;
            }
            else
            {
                if (_skyMat != null) _skyMat.mainTexture = _daySkyTex;
                if (_cloudMat != null) _cloudMat.color = new Color(0.99f, 0.99f, 1.0f, 0.78f);
                if (mainCam != null) mainCam.backgroundColor = new Color(0.64f, 0.80f, 0.93f);
                if (sun != null)
                {
                    sun.transform.rotation = Quaternion.Euler(DaySunEuler);
                    sun.intensity = 1.14f;
                    sun.color = new Color(1.0f, 0.97f, 0.90f);
                    sun.shadows = LightShadows.Soft;
                    sun.shadowStrength = 0.56f;
                }
                RenderSettings.ambientSkyColor = new Color(0.52f, 0.68f, 0.88f);
                RenderSettings.ambientEquatorColor = new Color(0.62f, 0.68f, 0.72f);
                RenderSettings.ambientGroundColor = new Color(0.30f, 0.28f, 0.23f);
                RenderSettings.fogColor = new Color(0.75f, 0.84f, 0.93f);
                RenderSettings.fogDensity = 0.00048f;
            }
        }

        public void UpdateAtmosphere(float crosswindMph, float unscaledTime, Camera activeCam)
        {
            // Animate all 3 downrange windsocks with staggered phase offsets
            if (_windsockRigs != null)
            {
                float norm = Mathf.Clamp01(crosswindMph / 20f);
                float baseTilt = Mathf.Lerp(12f, 88f, Mathf.Pow(norm, 0.7f));
                for (int r = 0; r < _windsockRigs.Length; r++)
                {
                    Transform[] segs = _windsockRigs[r];
                    if (segs == null) continue;
                    float rigOffset = r * 1.7f;
                    for (int i = 0; i < segs.Length; i++)
                    {
                        if (segs[i] == null) continue;
                        float segTilt = i == 0 ? baseTilt : Mathf.Lerp(2f, -3f, norm);
                        float phase = unscaledTime * (5.0f + crosswindMph * 0.45f) - i * 0.9f + rigOffset;
                        float ripple = norm > 0.02f ? Mathf.Sin(phase) * (2.5f + norm * 6.5f) : Mathf.Sin(unscaledTime * 1.4f + i + rigOffset) * 0.8f;
                        float yawWave = norm > 0.02f ? Mathf.Cos(phase * 0.8f) * (2.0f + norm * 4.5f) : 0f;
                        segs[i].localRotation = Quaternion.Euler(yawWave, 0f, segTilt + ripple);
                    }
                }
            }

            // Gently drift high-altitude clouds along +X wind axis and billboard toward camera
            if (CloudLayerTransform != null)
            {
                float driftSpeed = 1.6f + crosswindMph * 0.42f;
                Quaternion camRot = activeCam != null ? activeCam.transform.rotation : Quaternion.identity;
                for (int i = 0; i < _cloudPuffs.Length; i++)
                {
                    Transform c = _cloudPuffs[i];
                    if (c == null) continue;
                    Vector3 bp = _cloudBasePos[i];
                    float x = bp.x + ((unscaledTime * driftSpeed * _cloudSpeedScale[i]) % 1200f);
                    if (x > 600f) x -= 1200f;
                    c.localPosition = new Vector3(x, bp.y, bp.z);
                    c.rotation = camRot;
                }
            }
        }

        private void BuildSkyDome(int vfxLayer)
        {
            _skyDomeMesh = CreateInsideOutSphereMesh(32, 16, 4200f);
            GameObject dome = new GameObject("OutdoorSkyDome");
            dome.layer = vfxLayer;
            dome.AddComponent<MeshFilter>().sharedMesh = _skyDomeMesh;
            MeshRenderer mr = dome.AddComponent<MeshRenderer>();
            _skyMat = new Material(_unlitShader);
            _skyMat.mainTexture = _daySkyTex;
            mr.sharedMaterial = _skyMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            SkyDomeTransform = dome.transform;
        }

        private void BuildCloudLayer(int vfxLayer)
        {
            GameObject layer = new GameObject("OutdoorCloudLayer");
            layer.layer = vfxLayer;
            _cloudMat = new Material(_unlitShader);
            _cloudMat.mainTexture = _cloudTex;
            _cloudMat.color = new Color(0.98f, 0.99f, 1.0f, 0.56f);

            uint rng = 774291U;
            for (int i = 0; i < _cloudPuffs.Length; i++)
            {
                float x = NextRange(ref rng, -520f, 520f);
                float y = NextRange(ref rng, 72f, 148f);
                float z = NextRange(ref rng, 420f, 940f);
                float w = NextRange(ref rng, 95f, 210f);
                float h = w * NextRange(ref rng, 0.26f, 0.38f);

                GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
                quad.name = $"CloudPuff_{i}";
                quad.layer = vfxLayer;
                Collider col = quad.GetComponent<Collider>();
                if (col != null) UnityEngine.Object.Destroy(col);
                quad.transform.SetParent(layer.transform, false);
                quad.transform.localPosition = new Vector3(x, y, z);
                quad.transform.localScale = new Vector3(w, h, 1f);
                Renderer r = quad.GetComponent<Renderer>();
                r.sharedMaterial = _cloudMat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;

                _cloudPuffs[i] = quad.transform;
                _cloudBasePos[i] = new Vector3(x, y, z);
                _cloudSpeedScale[i] = NextRange(ref rng, 0.65f, 1.35f);
            }
            CloudLayerTransform = layer.transform;
        }

        private void BuildShootingBay()
        {
            GameObject bay = new GameObject("ShootingBay");
            Material timberMat = CreateWoodMaterial(new Vector2(1f, 3f), new Color(0.76f, 0.61f, 0.45f));
            Material roofMat = CreateTexturedPbrMat(_corrugatedTex, _corrugatedNorm, new Vector2(8f, 4f), new Color(0.46f, 0.49f, 0.53f), 0.32f, 0.9f);
            Material benchMat = CreateWoodMaterial(new Vector2(2f, 2f), new Color(0.86f, 0.72f, 0.54f));
            Material metalMat = CreateSolidPbrMaterial(new Color(0.16f, 0.18f, 0.22f), 0.42f, 0.65f);
            Material gunmetalMat = CreateSolidPbrMaterial(new Color(0.24f, 0.27f, 0.32f), 0.48f, 0.72f);
            Material bagMat = CreateCanvasMaterial(new Vector2(3f, 3f), new Color(0.78f, 0.70f, 0.53f));
            Material brassMat = CreateSolidPbrMaterial(new Color(0.86f, 0.68f, 0.24f), 0.68f, 0.85f);
            Material concreteMat = CreateGravelMaterial(new Vector2(5f, 3f));
            concreteMat.color = new Color(0.74f, 0.74f, 0.72f);

            // Concrete firing line pad + subtle yellow safety firing-line stripe
            CreateDecorBox(bay.transform, "FiringPad", new Vector3(0f, 0.025f, -0.75f), new Vector3(11.4f, 0.05f, 5.8f), concreteMat, castShadows: false);
            CreateDecorBox(bay.transform, "SafetyLineStripe", new Vector3(0f, 0.052f, 1.75f), new Vector3(11.2f, 0.008f, 0.14f), CreateSolidPbrMaterial(new Color(0.86f, 0.68f, 0.16f), 0.15f), castShadows: false);

            // 4 sturdy timber pavilion posts + angled wooden knee braces framing the Bench view
            float[] px = { -3.5f, 3.5f };
            float[] pz = { -3.0f, 1.85f };
            for (int ix = 0; ix < px.Length; ix++)
            {
                for (int iz = 0; iz < pz.Length; iz++)
                {
                    CreateDecorBox(bay.transform, $"BayPost_{ix}_{iz}", new Vector3(px[ix], 1.82f, pz[iz]), new Vector3(0.22f, 3.64f, 0.22f), timberMat);
                    CreateDecorBox(bay.transform, $"PostFoot_{ix}_{iz}", new Vector3(px[ix], 0.11f, pz[iz]), new Vector3(0.28f, 0.14f, 0.28f), metalMat, castShadows: false);

                    // Diagonal knee brace into fascia beam
                    float inward = ix == 0 ? 0.38f : -0.38f;
                    GameObject brace = CreateDecorBox(bay.transform, $"BayBrace_{ix}_{iz}", new Vector3(px[ix] + inward, 3.12f, pz[iz]), new Vector3(0.11f, 0.92f, 0.11f), timberMat);
                    brace.transform.localRotation = Quaternion.Euler(0f, 0f, ix == 0 ? -42f : 42f);
                }
            }

            // Overhead corrugated metal pavilion roof + exposed timber rafters & fascia
            CreateDecorBox(bay.transform, "BayRoof", new Vector3(0f, 3.72f, -0.55f), new Vector3(7.9f, 0.14f, 5.8f), roofMat);
            CreateDecorBox(bay.transform, "BayFrontFascia", new Vector3(0f, 3.52f, 2.22f), new Vector3(7.9f, 0.26f, 0.16f), timberMat);
            for (int r = -3; r <= 3; r++)
            {
                CreateDecorBox(bay.transform, $"BayRafter_{r}", new Vector3(r * 1.1f, 3.54f, -0.55f), new Vector3(0.10f, 0.18f, 5.4f), timberMat, castShadows: false);
            }

            // Shooting bench tabletop aligned cleanly beneath boreline (y = 1.524) + heavy steel legs & crossbars
            const float benchY = 1.18f;
            CreateDecorBox(bay.transform, "BenchTop", new Vector3(0.12f, benchY, -0.22f), new Vector3(1.85f, 0.08f, 1.48f), benchMat);
            CreateDecorBox(bay.transform, "BenchEdgeTrim", new Vector3(0.12f, benchY, 0.525f), new Vector3(1.86f, 0.085f, 0.03f), metalMat, castShadows: false);
            CreateDecorBox(bay.transform, "BenchLegFL", new Vector3(-0.68f, benchY * 0.5f, 0.38f), new Vector3(0.08f, benchY, 0.08f), metalMat);
            CreateDecorBox(bay.transform, "BenchLegFR", new Vector3(0.92f, benchY * 0.5f, 0.38f), new Vector3(0.08f, benchY, 0.08f), metalMat);
            CreateDecorBox(bay.transform, "BenchLegBL", new Vector3(-0.68f, benchY * 0.5f, -0.82f), new Vector3(0.08f, benchY, 0.08f), metalMat);
            CreateDecorBox(bay.transform, "BenchLegBR", new Vector3(0.92f, benchY * 0.5f, -0.82f), new Vector3(0.08f, benchY, 0.08f), metalMat);
            CreateDecorBox(bay.transform, "BenchCrossL", new Vector3(-0.68f, 0.34f, -0.22f), new Vector3(0.05f, 0.05f, 1.20f), metalMat, castShadows: false);
            CreateDecorBox(bay.transform, "BenchCrossR", new Vector3(0.92f, 0.34f, -0.22f), new Vector3(0.05f, 0.05f, 1.20f), metalMat, castShadows: false);

            // Sculpted pillowed canvas shooting bags (front tripod rest + sculpted rest bag, rear squeeze bag)
            _sandbagMesh = CreateSculptedSandbagMesh(12, 8);
            // Adjustable steel front tripod rest pedestal beneath front bag (cradle aligns snugly at y ~ 1.49 m)
            CreateDecorBox(bay.transform, "FrontRestBase", new Vector3(0f, benchY + 0.055f, -0.14f), new Vector3(0.32f, 0.03f, 0.28f), gunmetalMat);
            CreateDecorBox(bay.transform, "FrontRestPost", new Vector3(0f, benchY + 0.130f, -0.14f), new Vector3(0.06f, 0.13f, 0.06f), gunmetalMat);
            CreateDecorBox(bay.transform, "FrontRestCradle", new Vector3(0f, benchY + 0.195f, -0.14f), new Vector3(0.26f, 0.025f, 0.16f), metalMat);
            CreateMeshObject(bay.transform, "FrontRestBag", _sandbagMesh, new Vector3(0f, benchY + 0.255f, -0.14f), Quaternion.identity, new Vector3(0.24f, 0.13f, 0.19f), bagMat, castShadows: true);

            // Rear canvas rabbit-ear sandbag cradling rifle/shotgun buttstock cleanly at y ~ 1.43 m
            CreateMeshObject(bay.transform, "RearRestBag", _sandbagMesh, new Vector3(0f, benchY + 0.150f, -0.78f), Quaternion.identity, new Vector3(0.21f, 0.22f, 0.18f), bagMat, castShadows: true);

            // Compact pocket Doppler Radar Chronograph on mini-tripod sitting beside the rifle (Garmin Xero / LabRadar style)
            GameObject chrono = new GameObject("TabletopRadarChronograph");
            chrono.transform.SetParent(bay.transform, false);
            chrono.transform.localPosition = new Vector3(0.45f, benchY + 0.04f, -0.02f);
            chrono.transform.localRotation = Quaternion.Euler(0f, -14f, 0f);

            // Folding 3-leg mini-tripod + neck stem
            for (int leg = 0; leg < 3; leg++)
            {
                float yaw = leg * 120f + 30f;
                GameObject legPivot = new GameObject($"TripodLegPivot_{leg}");
                legPivot.transform.SetParent(chrono.transform, false);
                legPivot.transform.localPosition = new Vector3(0f, 0.055f, 0f);
                legPivot.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
                GameObject legBar = CreateDecorBox(legPivot.transform, $"Leg_{leg}", new Vector3(0f, -0.028f, 0.036f), new Vector3(0.011f, 0.078f, 0.011f), metalMat, castShadows: false);
                legBar.transform.localRotation = Quaternion.Euler(46f, 0f, 0f);
            }
            CreateDecorBox(chrono.transform, "TripodCollar", new Vector3(0f, 0.062f, 0f), new Vector3(0.026f, 0.024f, 0.026f), gunmetalMat, castShadows: false);

            // Compact matte-charcoal Doppler radar wedge housing + top bezel + forward copper-gold radar emitter patch
            Material radarBodyMat = CreateSolidPbrMaterial(new Color(0.13f, 0.16f, 0.21f), 0.36f, 0.35f);
            Material radarPatchMat = CreateSolidPbrMaterial(new Color(0.76f, 0.56f, 0.22f), 0.45f, 0.65f);
            GameObject radarHead = new GameObject("RadarHead");
            radarHead.transform.SetParent(chrono.transform, false);
            radarHead.transform.localPosition = new Vector3(0f, 0.125f, 0f);
            radarHead.transform.localRotation = Quaternion.Euler(-8f, 0f, 0f);
            CreateDecorBox(radarHead.transform, "RadarHousing", Vector3.zero, new Vector3(0.132f, 0.102f, 0.048f), radarBodyMat);
            CreateDecorBox(radarHead.transform, "RadarBezel", new Vector3(0f, 0.052f, 0f), new Vector3(0.134f, 0.008f, 0.050f), radarPatchMat, castShadows: false);
            // Front Doppler emitter window aimed downrange (+Z)
            CreateDecorBox(radarHead.transform, "RadarEmitterFace", new Vector3(0f, 0f, 0.025f), new Vector3(0.104f, 0.076f, 0.004f), radarPatchMat, castShadows: false);
            // Live amber OLED velocity readout facing shooter (-Z)
            GameObject screen = GameObject.CreatePrimitive(PrimitiveType.Quad);
            screen.name = "ChronoScreen";
            Collider scCol = screen.GetComponent<Collider>();
            if (scCol != null) UnityEngine.Object.Destroy(scCol);
            screen.transform.SetParent(radarHead.transform, false);
            screen.transform.localPosition = new Vector3(0f, 0.002f, -0.0255f);
            screen.transform.localScale = new Vector3(0.108f, 0.060f, 1f);
            Renderer sr = screen.GetComponent<Renderer>();
            Material sm = new Material(_unlitShader);
            sm.mainTexture = _chronoScreenTex;
            sr.sharedMaterial = sm;
            sr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            // Detailed olive-drab metal ammo can with lid lip, carry latch & gold stencil
            Material oliveMat = CreateSolidPbrMaterial(new Color(0.21f, 0.28f, 0.19f), 0.24f, 0.35f);
            Material oliveLidMat = CreateSolidPbrMaterial(new Color(0.18f, 0.24f, 0.16f), 0.26f, 0.38f);
            CreateDecorBox(bay.transform, "AmmoCanBody", new Vector3(0.74f, benchY + 0.145f, -0.34f), new Vector3(0.18f, 0.21f, 0.32f), oliveMat);
            CreateDecorBox(bay.transform, "AmmoCanLid", new Vector3(0.74f, benchY + 0.258f, -0.34f), new Vector3(0.195f, 0.032f, 0.335f), oliveLidMat);
            CreateDecorBox(bay.transform, "AmmoCanLatch", new Vector3(0.74f, benchY + 0.21f, -0.175f), new Vector3(0.05f, 0.07f, 0.018f), metalMat, castShadows: false);
            CreateDecorBox(bay.transform, "AmmoCanStencil", new Vector3(0.648f, benchY + 0.16f, -0.34f), new Vector3(0.004f, 0.04f, 0.16f), CreateSolidPbrMaterial(new Color(0.84f, 0.70f, 0.26f), 0.12f), castShadows: false);

            // Small brass-tray + neat standing cartridges on the bench
            CreateDecorBox(bay.transform, "BrassTray", new Vector3(0.46f, benchY + 0.048f, -0.38f), new Vector3(0.18f, 0.016f, 0.14f), metalMat, castShadows: false);
            for (int c = 0; c < 4; c++)
            {
                GameObject rd = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                rd.name = $"BenchCartridge_{c}";
                Collider rc = rd.GetComponent<Collider>();
                if (rc != null) UnityEngine.Object.Destroy(rc);
                rd.transform.SetParent(bay.transform, false);
                rd.transform.localPosition = new Vector3(0.41f + c * 0.026f, benchY + 0.082f, -0.38f);
                rd.transform.localScale = new Vector3(0.012f, 0.028f, 0.012f);
                Renderer rdr = rd.GetComponent<Renderer>();
                rdr.sharedMaterial = brassMat;
                rdr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        private void BuildYardageSigns()
        {
            GameObject root = new GameObject("YardageSigns");
            Material postMat = CreateSolidPbrMaterial(new Color(0.20f, 0.22f, 0.26f), 0.32f, 0.5f);
            int[] yards = { 25, 50, 100, 200, 300, 500 };

            for (int i = 0; i < yards.Length; i++)
            {
                float z = yards[i] * (float)BallisticMath.MetersPerYard;
                float x = -7.6f;
                float scale = i < 2 ? 1.0f : (i < 4 ? 1.35f : 1.85f);
                float postH = 1.25f * scale;

                CreateDecorBox(root.transform, $"SignPost_{yards[i]}", new Vector3(x, postH * 0.5f, z), new Vector3(0.08f * scale, postH, 0.08f * scale), postMat);
                CreateDecorBox(root.transform, $"SignBack_{yards[i]}", new Vector3(x, postH, z + 0.04f), new Vector3(0.86f * scale, 0.44f * scale, 0.05f), postMat);

                Texture2D signTex = GenerateYardageSignTexture(yards[i]);
                _signTextures[i] = signTex;

                GameObject face = GameObject.CreatePrimitive(PrimitiveType.Quad);
                face.name = $"SignFace_{yards[i]}yd";
                Collider c = face.GetComponent<Collider>();
                if (c != null) UnityEngine.Object.Destroy(c);
                face.transform.SetParent(root.transform, false);
                face.transform.position = new Vector3(x, postH, z + 0.008f);
                face.transform.localScale = new Vector3(0.82f * scale, 0.40f * scale, 1f);
                Renderer r = face.GetComponent<Renderer>();
                Material mat = new Material(_unlitShader);
                mat.mainTexture = signTex;
                r.material = mat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        private void BuildWindFlags()
        {
            // Place 3 matching downrange windsocks at 50, 150, and 300 yd so crosswind is legible down the lane
            GameObject root = new GameObject("WindsockAssemblies");
            Material poleMat = CreateSolidPbrMaterial(new Color(0.82f, 0.84f, 0.88f), 0.42f, 0.65f);
            Material orangeMat = CreateSolidPbrMaterial(new Color(0.96f, 0.31f, 0.12f), 0.12f);
            Material whiteMat = CreateSolidPbrMaterial(new Color(0.95f, 0.95f, 0.93f), 0.12f);

            int[] flagYards = { 50, 150, 300 };
            float[] flagXs = { 6.6f, 8.2f, 9.2f };
            float[] flagScales = { 1.0f, 1.25f, 1.55f };

            _windsockRigs = new Transform[flagYards.Length][];

            for (int r = 0; r < flagYards.Length; r++)
            {
                float z = flagYards[r] * (float)BallisticMath.MetersPerYard;
                float x = flagXs[r];
                float sc = flagScales[r];
                float poleH = 4.6f * sc;

                GameObject rig = new GameObject($"Windsock_{flagYards[r]}yd");
                rig.transform.SetParent(root.transform, false);
                CreateDecorBox(rig.transform, "Pole", new Vector3(x, poleH * 0.5f, z), new Vector3(0.09f * sc, poleH, 0.09f * sc), poleMat, castShadows: r == 0);

                const int segCount = 5;
                Transform[] segs = new Transform[segCount];
                Transform parent = rig.transform;
                Vector3 nextLocalPos = new Vector3(x, poleH - 0.15f * sc, z);

                for (int i = 0; i < segCount; i++)
                {
                    GameObject pivot = new GameObject($"Seg_{i}");
                    pivot.transform.SetParent(parent, false);
                    pivot.transform.localPosition = nextLocalPos;

                    float radius = Mathf.Lerp(0.28f, 0.12f, i / (float)(segCount - 1)) * sc;
                    float segLen = 0.42f * sc;
                    GameObject cyl = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    cyl.name = $"Mesh_{i}";
                    Collider col = cyl.GetComponent<Collider>();
                    if (col != null) UnityEngine.Object.Destroy(col);
                    cyl.transform.SetParent(pivot.transform, false);
                    cyl.transform.localPosition = new Vector3(0f, -segLen * 0.5f, 0f);
                    cyl.transform.localScale = new Vector3(radius * 2f, segLen * 0.5f, radius * 2f);
                    Renderer mr = cyl.GetComponent<Renderer>();
                    mr.sharedMaterial = (i % 2 == 0) ? orangeMat : whiteMat;
                    mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

                    segs[i] = pivot.transform;
                    parent = pivot.transform;
                    nextLocalPos = new Vector3(0f, -segLen * 0.94f, 0f);
                }
                _windsockRigs[r] = segs;
            }
        }

        private void BuildHorizonMountainsAndTrees()
        {
            GameObject root = new GameObject("OutdoorHorizon");
            _pineConeMesh = CreateConeMesh(8, 1f, 2.8f);

            // 3 layered jagged mountain ridge bands fading softly into atmospheric fog
            Material[] ridgeMats =
            {
                CreateSolidPbrMaterial(new Color(0.20f, 0.30f, 0.24f), 0.02f), // Near wooded foothills
                CreateSolidPbrMaterial(new Color(0.28f, 0.37f, 0.42f), 0.02f), // Mid alpine ridge
                CreateSolidPbrMaterial(new Color(0.38f, 0.46f, 0.54f), 0.02f)  // High distant peaks
            };
            float[] ridgeZs = { 660f, 920f, 1320f };
            float[] ridgeWidths = { 1350f, 2100f, 3000f };
            float[] ridgeHeights = { 78f, 155f, 235f };
            uint[] ridgeSeeds = { 4109U, 8821U, 19457U };

            for (int i = 0; i < 3; i++)
            {
                _ridgeMeshes[i] = CreateMountainRidgeMesh(44, ridgeWidths[i], ridgeHeights[i], 115f + i * 55f, ridgeSeeds[i]);
                GameObject ridge = CreateMeshObject(
                    root.transform,
                    $"MountainRidgeLayer_{i}",
                    _ridgeMeshes[i],
                    new Vector3(0f, -4f, ridgeZs[i]),
                    Quaternion.identity,
                    Vector3.one,
                    ridgeMats[i],
                    castShadows: false);
                ridge.isStatic = true;
            }

            // 3-tier evergreen pine forest lining the side berm outer crests & cresting behind the backstop
            Material pineMatA = CreateSolidPbrMaterial(new Color(0.13f, 0.25f, 0.15f), 0.04f);
            Material pineMatB = CreateSolidPbrMaterial(new Color(0.17f, 0.31f, 0.17f), 0.04f);
            Material pineMatC = CreateSolidPbrMaterial(new Color(0.11f, 0.22f, 0.14f), 0.04f);
            Material trunkMat = CreateSolidPbrMaterial(new Color(0.26f, 0.19f, 0.13f), 0.05f);

            uint rng = 133791U;
            for (int i = 0; i < 82; i++)
            {
                float x, yBase, z;
                if (i < 54)
                {
                    bool leftSide = (i % 2 == 0);
                    z = 16f + (i / 2) * 18.8f + NextRange(ref rng, -5f, 5f);
                    float distFromCenter = NextRange(ref rng, 25f, 56f);
                    x = (leftSide ? -1f : 1f) * distFromCenter;
                    // Trees near the berm crest sit on the berm slope; outer ones sit on ground
                    yBase = distFromCenter < 33f ? Mathf.Lerp(8.8f, 0.5f, (distFromCenter - 25f) / 8f) : 0f;
                }
                else
                {
                    x = NextRange(ref rng, -110f, 110f);
                    z = NextRange(ref rng, 558f, 625f);
                    yBase = 0f;
                }

                float h = NextRange(ref rng, 6.2f, 13.0f);
                float r = h * NextRange(ref rng, 0.23f, 0.33f);

                GameObject tree = new GameObject($"Pine_{i}");
                tree.transform.SetParent(root.transform, false);
                tree.transform.position = new Vector3(x, yBase, z);

                CreateDecorBox(tree.transform, "Trunk", new Vector3(0f, h * 0.15f, 0f), new Vector3(r * 0.24f, h * 0.32f, r * 0.24f), trunkMat, castShadows: false);

                Material foliage = (i % 3 == 0) ? pineMatB : ((i % 3 == 1) ? pineMatA : pineMatC);
                for (int tier = 0; tier < 3; tier++)
                {
                    GameObject cone = new GameObject($"Crown_{tier}");
                    cone.transform.SetParent(tree.transform, false);
                    float tierY = h * (tier == 0 ? 0.19f : (tier == 1 ? 0.42f : 0.63f));
                    float tierScaleR = r * (tier == 0 ? 1.04f : (tier == 1 ? 0.78f : 0.52f));
                    float tierScaleH = (h * (tier == 0 ? 0.46f : (tier == 1 ? 0.42f : 0.39f))) / 2.8f;
                    cone.transform.localPosition = new Vector3(0f, tierY, 0f);
                    cone.transform.localRotation = Quaternion.Euler(0f, tier * 24f + i * 19f, 0f);
                    cone.transform.localScale = new Vector3(tierScaleR, tierScaleH, tierScaleR);
                    cone.AddComponent<MeshFilter>().sharedMesh = _pineConeMesh;
                    MeshRenderer mr = cone.AddComponent<MeshRenderer>();
                    mr.sharedMaterial = foliage;
                    mr.shadowCastingMode = z < 115f ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
                }
            }
        }

        private static GameObject CreateMeshObject(Transform parent, string name, Mesh mesh, Vector3 pos, Quaternion rot, Vector3 scale, Material mat, bool castShadows)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot;
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = castShadows ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }

        private static GameObject CreateInvisibleBoxCollider(Transform parent, string name, Vector3 pos, Quaternion rot, Vector3 size)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot;
            BoxCollider box = go.AddComponent<BoxCollider>();
            box.size = size;
            return go;
        }

        private static GameObject CreateDecorBox(Transform parent, string name, Vector3 localPos, Vector3 scale, Material mat, bool castShadows = true)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            Collider col = go.GetComponent<Collider>();
            if (col != null) UnityEngine.Object.Destroy(col);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;
            Renderer r = go.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = castShadows ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }

        // ===== Procedural Mesh Generators =====

        private static Mesh CreateTrapezoidBermMesh(float lengthZ, float bottomWidth, float topWidth, float height)
        {
            // Extruded trapezoid running along Z with proper flat-face normals and world-scaled UVs
            float hz = lengthZ * 0.5f;
            float bw = bottomWidth * 0.5f;
            float tw = topWidth * 0.5f;
            float slopeLen = Mathf.Sqrt((bw - tw) * (bw - tw) + height * height);

            // 5 faces (left slope, right slope, top flat, front endcap, back endcap) with unshared verts for crisp normals
            Vector3 pBL0 = new Vector3(-bw, 0f, -hz);
            Vector3 pBR0 = new Vector3(bw, 0f, -hz);
            Vector3 pTL0 = new Vector3(-tw, height, -hz);
            Vector3 pTR0 = new Vector3(tw, height, -hz);

            Vector3 pBL1 = new Vector3(-bw, 0f, hz);
            Vector3 pBR1 = new Vector3(bw, 0f, hz);
            Vector3 pTL1 = new Vector3(-tw, height, hz);
            Vector3 pTR1 = new Vector3(tw, height, hz);

            Vector3[] verts =
            {
                // Right slope (+X facing)
                pBR0, pTR0, pTR1, pBR1,
                // Left slope (-X facing)
                pBL1, pTL1, pTL0, pBL0,
                // Top crest (+Y facing)
                pTL0, pTL1, pTR1, pTR0,
                // Front endcap (-Z facing)
                pBL0, pTL0, pTR0, pBR0,
                // Back endcap (+Z facing)
                pBR1, pTR1, pTL1, pBL1
            };

            float uZ = lengthZ / 12f;
            float vS = slopeLen / 6f;
            float vT = topWidth / 6f;
            Vector2[] uvs =
            {
                new Vector2(0f, 0f), new Vector2(0f, vS), new Vector2(uZ, vS), new Vector2(uZ, 0f),
                new Vector2(0f, 0f), new Vector2(0f, vS), new Vector2(uZ, vS), new Vector2(uZ, 0f),
                new Vector2(0f, 0f), new Vector2(uZ, 0f), new Vector2(uZ, vT), new Vector2(0f, vT),
                new Vector2(0f, 0f), new Vector2(0.5f, vS), new Vector2(1.5f, vS), new Vector2(2f, 0f),
                new Vector2(0f, 0f), new Vector2(0.5f, vS), new Vector2(1.5f, vS), new Vector2(2f, 0f)
            };

            int[] tris = new int[5 * 6];
            for (int f = 0; f < 5; f++)
            {
                int b = f * 4;
                int t = f * 6;
                tris[t] = b; tris[t + 1] = b + 1; tris[t + 2] = b + 2;
                tris[t + 3] = b; tris[t + 4] = b + 2; tris[t + 5] = b + 3;
            }

            Mesh mesh = new Mesh { name = "TrapezoidBerm" };
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh CreateMountainRidgeMesh(int segments, float widthX, float maxHeight, float depthZ, uint seed)
        {
            // Continuous jagged mountain ridgeline: front slope + rear drop for clean directional sun shading
            int cols = segments + 1;
            Vector3[] verts = new Vector3[cols * 3];
            int[] tris = new int[segments * 12];

            for (int i = 0; i <= segments; i++)
            {
                float t = i / (float)segments;
                float x = (t - 0.5f) * widthX;
                float edgeFade = Mathf.Sin(t * Mathf.PI);
                float wave1 = 0.52f + 0.48f * Mathf.Sin(t * Mathf.PI * 5.2f + seed * 0.13f);
                float wave2 = 0.5f + 0.5f * Mathf.Sin(t * Mathf.PI * 13.7f + seed * 0.41f);
                float peakJitter = 0.72f + 0.52f * ((Hash2D(i, (int)seed, 919) % 1000) / 1000f);
                float h = maxHeight * Mathf.Pow(edgeFade, 0.55f) * (0.48f * wave1 + 0.28f * wave2 + 0.24f) * peakJitter;
                float crestZ = (Mathf.Sin(t * Mathf.PI * 9f + seed) * 0.25f) * depthZ;

                verts[i] = new Vector3(x, 0f, -depthZ * 0.5f);              // front base
                verts[cols + i] = new Vector3(x, h, crestZ);               // ridge crest
                verts[cols * 2 + i] = new Vector3(x, 0f, depthZ * 0.5f);   // back base
            }

            int ti = 0;
            for (int i = 0; i < segments; i++)
            {
                int f0 = i;
                int f1 = i + 1;
                int c0 = cols + i;
                int c1 = cols + i + 1;
                int b0 = cols * 2 + i;
                int b1 = cols * 2 + i + 1;

                // Front-facing slope (-Z)
                tris[ti++] = f0; tris[ti++] = c0; tris[ti++] = c1;
                tris[ti++] = f0; tris[ti++] = c1; tris[ti++] = f1;
                // Back-facing slope (+Z)
                tris[ti++] = c0; tris[ti++] = b0; tris[ti++] = b1;
                tris[ti++] = c0; tris[ti++] = b1; tris[ti++] = c1;
            }

            Mesh mesh = new Mesh { name = "MountainRidge" };
            mesh.vertices = verts;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh CreateSculptedSandbagMesh(int lonSegs, int latSegs)
        {
            // Pillowed benchrest sandbag with flattened bottom, rounded body, and subtle top V-saddle cradle
            int vertCount = (lonSegs + 1) * (latSegs + 1);
            Vector3[] verts = new Vector3[vertCount];
            Vector2[] uvs = new Vector2[vertCount];

            int vi = 0;
            for (int y = 0; y <= latSegs; y++)
            {
                float v = y / (float)latSegs;
                float phi = (v - 0.5f) * Mathf.PI;
                float cosPhi = Mathf.Cos(phi);
                float sinPhi = Mathf.Sin(phi);
                for (int x = 0; x <= lonSegs; x++)
                {
                    float u = x / (float)lonSegs;
                    float theta = u * Mathf.PI * 2f;
                    float sx = Mathf.Cos(theta) * cosPhi;
                    float sy = sinPhi;
                    float sz = Mathf.Sin(theta) * cosPhi;

                    // Squarish pillow puff + flat base + subtle central saddle dip along X=0 on top
                    float px = Mathf.Sign(sx) * Mathf.Pow(Mathf.Abs(sx), 0.78f) * 0.5f;
                    float pz = Mathf.Sign(sz) * Mathf.Pow(Mathf.Abs(sz), 0.80f) * 0.5f;
                    float py = sy < 0f ? sy * 0.42f : sy * 0.52f;
                    if (sy > 0.2f)
                    {
                        float centerDip = Mathf.Exp(-px * px * 26f) * 0.14f * (sy - 0.2f);
                        py -= centerDip;
                    }
                    verts[vi] = new Vector3(px, py, pz);
                    uvs[vi] = new Vector2(u * 2f, v * 2f);
                    vi++;
                }
            }

            int[] tris = new int[lonSegs * latSegs * 6];
            int ti = 0;
            for (int y = 0; y < latSegs; y++)
            {
                for (int x = 0; x < lonSegs; x++)
                {
                    int i0 = y * (lonSegs + 1) + x;
                    int i1 = i0 + 1;
                    int i2 = i0 + (lonSegs + 1);
                    int i3 = i2 + 1;
                    tris[ti++] = i0; tris[ti++] = i2; tris[ti++] = i1;
                    tris[ti++] = i1; tris[ti++] = i2; tris[ti++] = i3;
                }
            }

            Mesh mesh = new Mesh { name = "SculptedSandbag" };
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh CreateInsideOutSphereMesh(int lonSegs, int latSegs, float radius)
        {
            Mesh mesh = new Mesh { name = "SkyDomeMesh" };
            int vertCount = (lonSegs + 1) * (latSegs + 1);
            Vector3[] verts = new Vector3[vertCount];
            Vector2[] uvs = new Vector2[vertCount];

            int vi = 0;
            for (int y = 0; y <= latSegs; y++)
            {
                float v = y / (float)latSegs;
                float phi = (v - 0.5f) * Mathf.PI;
                float cosPhi = Mathf.Cos(phi);
                float sinPhi = Mathf.Sin(phi);
                for (int x = 0; x <= lonSegs; x++)
                {
                    float u = x / (float)lonSegs;
                    float theta = u * Mathf.PI * 2f;
                    verts[vi] = new Vector3(Mathf.Cos(theta) * cosPhi, sinPhi, Mathf.Sin(theta) * cosPhi) * radius;
                    uvs[vi] = new Vector2(u, v);
                    vi++;
                }
            }

            int[] tris = new int[lonSegs * latSegs * 6];
            int ti = 0;
            for (int y = 0; y < latSegs; y++)
            {
                for (int x = 0; x < lonSegs; x++)
                {
                    int i0 = y * (lonSegs + 1) + x;
                    int i1 = i0 + 1;
                    int i2 = i0 + (lonSegs + 1);
                    int i3 = i2 + 1;
                    tris[ti++] = i0; tris[ti++] = i1; tris[ti++] = i2;
                    tris[ti++] = i1; tris[ti++] = i3; tris[ti++] = i2;
                }
            }

            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh CreateConeMesh(int sides, float radius, float height)
        {
            Mesh mesh = new Mesh { name = "LowPolyCone" };
            Vector3[] verts = new Vector3[sides + 2];
            int[] tris = new int[sides * 3];

            verts[0] = new Vector3(0f, height, 0f);
            for (int i = 0; i <= sides; i++)
            {
                float a = (i / (float)sides) * Mathf.PI * 2f;
                verts[i + 1] = new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius);
            }

            int ti = 0;
            for (int i = 0; i < sides; i++)
            {
                tris[ti++] = 0;
                tris[ti++] = i + 2;
                tris[ti++] = i + 1;
            }

            mesh.vertices = verts;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        // ===== Procedural Sky, Clouds & Albedo+Normal Texture Generators =====

        private static Texture2D GenerateSkyDomeTexture(
            int width,
            int height,
            Vector3 sunDirNorm,
            Color zenith,
            Color mid,
            Color horizon,
            Color groundHaze,
            Color sunTint,
            bool goldenHour)
        {
            Texture2D tex = new Texture2D(width, height, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Repeat;
            tex.filterMode = FilterMode.Bilinear;
            Color32[] px = new Color32[width * height];
            Vector3 sun = sunDirNorm.normalized;

            for (int y = 0; y < height; y++)
            {
                float v = y / (float)(height - 1);
                float phi = (v - 0.5f) * Mathf.PI;
                float cosPhi = Mathf.Cos(phi);
                float sinPhi = Mathf.Sin(phi);

                Color baseCol;
                if (v < 0.49f)
                {
                    baseCol = Color.Lerp(groundHaze, horizon, Mathf.SmoothStep(0f, 1f, v / 0.49f));
                }
                else if (v < 0.67f)
                {
                    baseCol = Color.Lerp(horizon, mid, Mathf.SmoothStep(0f, 1f, (v - 0.49f) / 0.18f));
                }
                else
                {
                    baseCol = Color.Lerp(mid, zenith, Mathf.SmoothStep(0f, 1f, (v - 0.67f) / 0.33f));
                }

                for (int x = 0; x < width; x++)
                {
                    float u = x / (float)width;
                    float theta = u * Mathf.PI * 2f;
                    Vector3 dir = new Vector3(Mathf.Cos(theta) * cosPhi, sinPhi, Mathf.Sin(theta) * cosPhi);

                    Color c = baseCol;
                    if (sinPhi > -0.04f)
                    {
                        float dot = Mathf.Clamp(Vector3.Dot(dir, sun), -1f, 1f);
                        float sunAngle = Mathf.Acos(dot);

                        // Broad Mie atmospheric scatter glow around sun + horizon warm bloom
                        float broadGlow = Mathf.Pow(Mathf.Max(0f, dot), goldenHour ? 5f : 9f) * (goldenHour ? 0.58f : 0.25f);
                        float tightHalo = Mathf.Exp(-sunAngle * sunAngle / (goldenHour ? 0.012f : 0.006f)) * (goldenHour ? 0.85f : 0.65f);
                        float disc = Mathf.Clamp01(1f - sunAngle / (goldenHour ? 0.042f : 0.028f));
                        disc = disc * disc * (3f - 2f * disc);

                        c += sunTint * (broadGlow + tightHalo);
                        c = Color.Lerp(c, Color.white, disc * 0.95f);

                        // Subtle high-altitude wispy cirrus clouds
                        if (sinPhi > 0.08f && sinPhi < 0.82f)
                        {
                            float w1 = Mathf.Sin(theta * 5f + sinPhi * 14f) * Mathf.Cos(theta * 3f - sinPhi * 9f);
                            float w2 = Mathf.Sin(theta * 11f - sinPhi * 22f + 1.3f);
                            float wisp = Mathf.Clamp01((w1 * 0.65f + w2 * 0.35f) - 0.34f) * 1.45f;
                            float altFade = Mathf.Sin(((sinPhi - 0.08f) / 0.74f) * Mathf.PI);
                            Color wispCol = goldenHour ? new Color(1.0f, 0.78f, 0.58f) : new Color(0.96f, 0.98f, 1.0f);
                            c = Color.Lerp(c, wispCol, Mathf.Clamp01(wisp * altFade * 0.32f));
                        }
                    }

                    px[y * width + x] = new Color32(
                        ClampByte(Mathf.RoundToInt(c.r * 255f)),
                        ClampByte(Mathf.RoundToInt(c.g * 255f)),
                        ClampByte(Mathf.RoundToInt(c.b * 255f)),
                        255);
                }
            }

            tex.SetPixels32(px);
            tex.Apply(false);
            return tex;
        }

        private static Texture2D GenerateCloudPuffTexture(int size)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            Color32[] px = new Color32[size * size];

            Vector3[] lobes =
            {
                new Vector3(0.50f, 0.52f, 0.34f),
                new Vector3(0.32f, 0.44f, 0.26f),
                new Vector3(0.68f, 0.44f, 0.25f),
                new Vector3(0.20f, 0.38f, 0.18f),
                new Vector3(0.80f, 0.38f, 0.17f),
                new Vector3(0.42f, 0.62f, 0.22f),
                new Vector3(0.58f, 0.60f, 0.20f)
            };

            for (int y = 0; y < size; y++)
            {
                float ny = (y + 0.5f) / size;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x + 0.5f) / size;
                    float density = 0f;
                    for (int l = 0; l < lobes.Length; l++)
                    {
                        float dx = (nx - lobes[l].x) / lobes[l].z;
                        float dy = (ny - lobes[l].y) / (lobes[l].z * 0.78f);
                        float d = Mathf.Sqrt(dx * dx + dy * dy);
                        float k = Mathf.Clamp01(1f - d);
                        density = Mathf.Max(density, k * k * (3f - 2f * k));
                    }
                    // Soft flat cloud bottom + sunlit top tint
                    float flatBottom = Mathf.SmoothStep(0.18f, 0.34f, ny);
                    float a = Mathf.Clamp01(density * flatBottom);
                    byte shade = ClampByte(Mathf.RoundToInt(Mathf.Lerp(212f, 255f, ny)));
                    px[y * size + x] = new Color32(shade, shade, ClampByte(shade + 4), ClampByte(Mathf.RoundToInt(a * 255f)));
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false);
            return tex;
        }

        private static Texture2D GenerateNormalMapFromHeights(float[] h, int size, float strength)
        {
            Texture2D norm = new Texture2D(size, size, TextureFormat.RGBA32, true, true);
            norm.wrapMode = TextureWrapMode.Repeat;
            norm.anisoLevel = 4;
            Color32[] px = new Color32[size * size];

            for (int y = 0; y < size; y++)
            {
                int ym = (y - 1 + size) % size;
                int yp = (y + 1) % size;
                for (int x = 0; x < size; x++)
                {
                    int xm = (x - 1 + size) % size;
                    int xp = (x + 1) % size;
                    float dx = (h[y * size + xp] - h[y * size + xm]) * strength;
                    float dy = (h[yp * size + x] - h[ym * size + x]) * strength;
                    Vector3 n = new Vector3(-dx, -dy, 1f).normalized;
                    byte nxByte = ClampByte(Mathf.RoundToInt((n.x * 0.5f + 0.5f) * 255f));
                    byte nyByte = ClampByte(Mathf.RoundToInt((n.y * 0.5f + 0.5f) * 255f));
                    byte nzByte = ClampByte(Mathf.RoundToInt((n.z * 0.5f + 0.5f) * 255f));
                    // Store nx in both R and A so both UNITY_NO_DXT5nm (RGB) and DXT5nm (AG) unpack identically
                    px[y * size + x] = new Color32(nxByte, nyByte, nzByte, nxByte);
                }
            }

            norm.SetPixels32(px);
            norm.Apply(true);
            return norm;
        }

        private static void GenerateTurfTextures(int size, out Texture2D albedo, out Texture2D normal)
        {
            albedo = new Texture2D(size, size, TextureFormat.RGBA32, true);
            albedo.wrapMode = TextureWrapMode.Repeat;
            albedo.anisoLevel = 4;
            Color32[] px = new Color32[size * size];
            float[] heights = new float[size * size];

            for (int y = 0; y < size; y++)
            {
                int stripe = ((y / 32) % 2 == 0) ? 5 : -4;
                for (int x = 0; x < size; x++)
                {
                    int n1 = Hash2D(x, y, 17) % 21 - 10;
                    int n2 = Hash2D(x >> 2, y >> 2, 53) % 15 - 7;
                    byte r = ClampByte(74 + n1 + n2 + stripe);
                    byte g = ClampByte(106 + n1 + n2 + stripe);
                    byte b = ClampByte(58 + (n1 >> 1) + (n2 >> 1));
                    px[y * size + x] = new Color32(r, g, b, 255);
                    heights[y * size + x] = (n1 + n2) / 36f;
                }
            }
            albedo.SetPixels32(px);
            albedo.Apply(true);
            normal = GenerateNormalMapFromHeights(heights, size, 1.4f);
        }

        private static void GenerateGravelTextures(int size, out Texture2D albedo, out Texture2D normal)
        {
            albedo = new Texture2D(size, size, TextureFormat.RGBA32, true);
            albedo.wrapMode = TextureWrapMode.Repeat;
            albedo.anisoLevel = 4;
            Color32[] px = new Color32[size * size];
            float[] heights = new float[size * size];

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    int pebble = Hash2D(x >> 1, y >> 1, 97) % 29 - 14;
                    int fine = Hash2D(x, y, 131) % 15 - 7;
                    byte r = ClampByte(104 + pebble + fine);
                    byte g = ClampByte(98 + pebble + fine);
                    byte b = ClampByte(86 + pebble + fine);
                    px[y * size + x] = new Color32(r, g, b, 255);
                    heights[y * size + x] = (pebble * 1.4f + fine) / 42f;
                }
            }
            albedo.SetPixels32(px);
            albedo.Apply(true);
            normal = GenerateNormalMapFromHeights(heights, size, 2.6f);
        }

        private static void GenerateDirtBermTextures(int size, out Texture2D albedo, out Texture2D normal)
        {
            albedo = new Texture2D(size, size, TextureFormat.RGBA32, true);
            albedo.wrapMode = TextureWrapMode.Repeat;
            albedo.anisoLevel = 4;
            Color32[] px = new Color32[size * size];
            float[] heights = new float[size * size];

            for (int y = 0; y < size; y++)
            {
                float strata = Mathf.Sin(y * 0.14f) * 12f + Mathf.Cos(y * 0.05f) * 8f;
                int sInt = Mathf.RoundToInt(strata);
                for (int x = 0; x < size; x++)
                {
                    int grit = Hash2D(x, y, 211) % 23 - 11;
                    int clod = Hash2D(x >> 2, y >> 1, 251) % 15 - 7;
                    byte r = ClampByte(134 + sInt + grit + clod);
                    byte g = ClampByte(104 + (sInt * 3 / 4) + grit + clod);
                    byte b = ClampByte(72 + (sInt / 2) + (grit * 3 / 4));
                    px[y * size + x] = new Color32(r, g, b, 255);
                    heights[y * size + x] = (strata + grit + clod * 1.3f) / 44f;
                }
            }
            albedo.SetPixels32(px);
            albedo.Apply(true);
            normal = GenerateNormalMapFromHeights(heights, size, 2.8f);
        }

        private static void GenerateWoodTextures(int size, out Texture2D albedo, out Texture2D normal)
        {
            albedo = new Texture2D(size, size, TextureFormat.RGBA32, true);
            albedo.wrapMode = TextureWrapMode.Repeat;
            albedo.anisoLevel = 4;
            Color32[] px = new Color32[size * size];
            float[] heights = new float[size * size];

            for (int y = 0; y < size; y++)
            {
                bool seam = (y % 64) < 2;
                for (int x = 0; x < size; x++)
                {
                    float wave = Mathf.Sin((x * 0.05f) + Mathf.Sin(y * 0.18f) * 2.2f) * 10f;
                    int grain = Hash2D(x >> 2, y, 307) % 11 - 5;
                    int d = seam ? -42 : (Mathf.RoundToInt(wave) + grain);
                    px[y * size + x] = new Color32(ClampByte(168 + d), ClampByte(126 + d), ClampByte(84 + d), 255);
                    heights[y * size + x] = seam ? -0.9f : (wave + grain) / 28f;
                }
            }
            albedo.SetPixels32(px);
            albedo.Apply(true);
            normal = GenerateNormalMapFromHeights(heights, size, 2.2f);
        }

        private static void GenerateCanvasTextures(int size, out Texture2D albedo, out Texture2D normal)
        {
            albedo = new Texture2D(size, size, TextureFormat.RGBA32, true);
            albedo.wrapMode = TextureWrapMode.Repeat;
            Color32[] px = new Color32[size * size];
            float[] heights = new float[size * size];

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    int weave = (((x & 2) == 0) ^ ((y & 2) == 0)) ? 8 : -8;
                    int n = Hash2D(x, y, 401) % 9 - 4;
                    px[y * size + x] = new Color32(ClampByte(205 + weave + n), ClampByte(192 + weave + n), ClampByte(158 + weave + n), 255);
                    heights[y * size + x] = (weave + n * 0.5f) / 20f;
                }
            }
            albedo.SetPixels32(px);
            albedo.Apply(true);
            normal = GenerateNormalMapFromHeights(heights, size, 1.8f);
        }

        private static void GenerateCorrugatedTextures(int size, out Texture2D albedo, out Texture2D normal)
        {
            albedo = new Texture2D(size, size, TextureFormat.RGBA32, true);
            albedo.wrapMode = TextureWrapMode.Repeat;
            Color32[] px = new Color32[size * size];
            float[] heights = new float[size * size];

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float rib = Mathf.Sin((x / (float)size) * Mathf.PI * 16f);
                    int n = Hash2D(x, y, 613) % 9 - 4;
                    int v = Mathf.RoundToInt(178 + rib * 24f + n);
                    px[y * size + x] = new Color32(ClampByte(v), ClampByte(v + 3), ClampByte(v + 8), 255);
                    heights[y * size + x] = rib;
                }
            }
            albedo.SetPixels32(px);
            albedo.Apply(true);
            normal = GenerateNormalMapFromHeights(heights, size, 2.4f);
        }

        public void UpdateChronoReadout(int fps)
        {
            int clamped = Mathf.Clamp(fps, 0, 9999);
            if (_chronoScreenTex == null || clamped == _lastChronoFps) return;
            _lastChronoFps = clamped;
            RenderChronoDisplay(_chronoScreenTex, clamped);
        }

        private static Texture2D GenerateChronoDisplayTexture(int w, int h)
        {
            Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            RenderChronoDisplay(tex, 2960);
            return tex;
        }

        private static void RenderChronoDisplay(Texture2D tex, int fps)
        {
            int w = tex.width;
            int h = tex.height;
            Color32[] px = new Color32[w * h];
            Color32 bg = new Color32(12, 20, 26, 255);
            Color32 border = new Color32(44, 62, 78, 255);
            Color32 amber = new Color32(246, 198, 72, 255);
            Color32 dim = new Color32(84, 178, 212, 255);

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    bool edge = x < 3 || x >= w - 3 || y < 3 || y >= h - 3;
                    px[y * w + x] = edge ? border : bg;
                }
            }
            string digits = fps.ToString();
            int totalW = digits.Length * 24 - 4;
            int cx = (w - totalW) / 2;
            for (int i = 0; i < digits.Length; i++)
            {
                DrawGlyph5x7(px, w, h, digits[i], cx, 18, 4, amber);
                cx += 24;
            }
            for (int x = 14; x < w - 14; x++)
            {
                px[10 * w + x] = dim;
                px[11 * w + x] = dim;
            }
            tex.SetPixels32(px);
            tex.Apply(false);
        }

        private static Texture2D GenerateYardageSignTexture(int yards)
        {
            const int w = 128;
            const int h = 64;
            Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            Color32[] px = new Color32[w * h];

            Color32 bg = new Color32(20, 28, 42, 255);
            Color32 border = new Color32(226, 184, 58, 255);
            Color32 fg = new Color32(246, 244, 236, 255);
            Color32 unitCol = new Color32(226, 184, 58, 255);

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    bool edge = x < 4 || x >= w - 4 || y < 4 || y >= h - 4;
                    px[y * w + x] = edge ? border : bg;
                }
            }

            string text = yards.ToString();
            int scale = 4;
            int charW = 5 * scale;
            int spacing = scale;
            int unitW = 2 * (5 * 2 + 2);
            int totalW = text.Length * (charW + spacing) + unitW + 4;
            int curX = (w - totalW) / 2;
            int baseY = (h - 7 * scale) / 2;

            for (int i = 0; i < text.Length; i++)
            {
                DrawGlyph5x7(px, w, h, text[i], curX, baseY, scale, fg);
                curX += charW + spacing;
            }
            curX += 4;
            DrawGlyph5x7(px, w, h, 'Y', curX, baseY + 2, 2, unitCol);
            DrawGlyph5x7(px, w, h, 'D', curX + 12, baseY + 2, 2, unitCol);

            tex.SetPixels32(px);
            tex.Apply(false);
            return tex;
        }

        private static void DrawGlyph5x7(Color32[] px, int w, int h, char ch, int x0, int y0, int scale, Color32 col)
        {
            byte[] rows = GetGlyphRows(ch);
            for (int r = 0; r < 7; r++)
            {
                byte bits = rows[r];
                int pyTop = (6 - r) * scale;
                for (int c = 0; c < 5; c++)
                {
                    if (((bits >> (4 - c)) & 1) == 0) continue;
                    for (int sy = 0; sy < scale; sy++)
                    {
                        int yy = y0 + pyTop + sy;
                        if (yy < 0 || yy >= h) continue;
                        for (int sx = 0; sx < scale; sx++)
                        {
                            int xx = x0 + c * scale + sx;
                            if (xx >= 0 && xx < w) px[yy * w + xx] = col;
                        }
                    }
                }
            }
        }

        private static byte[] GetGlyphRows(char ch)
        {
            switch (ch)
            {
                case '0': return new byte[] { 0x0E, 0x11, 0x13, 0x15, 0x19, 0x11, 0x0E };
                case '1': return new byte[] { 0x04, 0x0C, 0x04, 0x04, 0x04, 0x04, 0x0E };
                case '2': return new byte[] { 0x0E, 0x11, 0x01, 0x06, 0x08, 0x10, 0x1F };
                case '3': return new byte[] { 0x0E, 0x11, 0x01, 0x06, 0x01, 0x11, 0x0E };
                case '4': return new byte[] { 0x02, 0x06, 0x0A, 0x12, 0x1F, 0x02, 0x02 };
                case '5': return new byte[] { 0x1F, 0x10, 0x1E, 0x01, 0x01, 0x11, 0x0E };
                case '6': return new byte[] { 0x0E, 0x10, 0x1E, 0x11, 0x11, 0x11, 0x0E };
                case '7': return new byte[] { 0x1F, 0x01, 0x02, 0x04, 0x08, 0x08, 0x08 };
                case '8': return new byte[] { 0x0E, 0x11, 0x11, 0x0E, 0x11, 0x11, 0x0E };
                case '9': return new byte[] { 0x0E, 0x11, 0x11, 0x0F, 0x01, 0x02, 0x0C };
                case 'Y': return new byte[] { 0x11, 0x11, 0x0A, 0x04, 0x04, 0x04, 0x04 };
                case 'D': return new byte[] { 0x1E, 0x11, 0x11, 0x11, 0x11, 0x11, 0x1E };
                default: return new byte[] { 0, 0, 0, 0, 0, 0, 0 };
            }
        }

        private static int Hash2D(int x, int y, int seed)
        {
            unchecked
            {
                int h = (x * 374761393) ^ (y * 668265263) ^ (seed * 1442695041);
                h = (h ^ (h >> 13)) * 1274126177;
                return (h ^ (h >> 16)) & 0x7FFFFFFF;
            }
        }

        private static float NextRange(ref uint s, float min, float max)
        {
            s ^= s << 13;
            s ^= s >> 17;
            s ^= s << 5;
            return min + (max - min) * ((s & 0xFFFF) / 65535f);
        }

        private static byte ClampByte(int v) => (byte)(v < 0 ? 0 : (v > 255 ? 255 : v));
    }
}
