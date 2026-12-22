using System;
using System.Collections.Generic;
using UnityEngine;
using StackBAGG.Downrange;

namespace StackBAGG.Downrange.WebDemo
{
    /// <summary>
    /// Interactive 3D ballistics range sandbox for range.stackbagg.com.
    /// Zero external art assets — procedurally builds the range, 25–500 yd AR500 steel targets,
    /// wind flag, supersonic/subsonic trails, auto-zero solver, and 4 camera views.
    /// </summary>
    public class RangeSandboxController : MonoBehaviour
    {
        [Tooltip("Referenced so Unity WebGL retains the Sprites/Default shader for bullet trails.")]
        public Material TrailShaderKeepAlive;

        private enum CameraMode
        {
            Bench = 0,
            SideArc = 1,
            TargetSpotter = 2,
            FollowShot = 3
        }

        private struct LoadPreset
        {
            public string Label;
            public string FirearmLabel;
            public FirearmSpec Firearm;
            public AmmoSpec Ammo;
            public int VisualPelletCap;
        }

        private struct TargetStation
        {
            public int Yards;
            public Vector3 Position;
            public Renderer PlateRenderer;
            public Color BaseColor;
            public float FlashTimer;
        }

        private BallisticWorld _world;
        private FirearmEmitter _emitter;
        private Camera _cam;
        private Transform _windFlagPivot;
        private Material _trailMaterial;

        private readonly List<LoadPreset> _presets = new List<LoadPreset>(13);
        private TargetStation[] _targets;

        private int _selectedLoad;
        private int _selectedTargetIndex = 1; // 100 yd steel default
        private CameraMode _cameraMode = CameraMode.Bench;
        private bool _hudVisible = true;

        private bool _highHotAir;
        private float _crosswindMph;
        private bool _suppressor;
        private bool _muzzleBrake;
        private bool _slowMo;
        private float _pitchDeg;
        private float _yawDeg;

        private readonly Dictionary<int, LineRenderer> _trails = new Dictionary<int, LineRenderer>();
        private readonly Dictionary<int, List<Vector3>> _trailPoints = new Dictionary<int, List<Vector3>>();
        private readonly Queue<GameObject> _impactMarkers = new Queue<GameObject>();
        private const int MaxImpactMarkers = 40;
        private const int MaxTrails = 48;
        private readonly Queue<int> _trailOrder = new Queue<int>();

        private int _trackedProjectileId = -1;
        private Vector3 _trackedPosition = new Vector3(0f, 1.524f, 0f);
        private bool _hasTrackedProjectile;

        private string _shotSummary = "Zeroed on 100 yd AR500 steel. Press FIRE to launch a round.";
        private string _impactSummary = "Tip: Try Side Arc + Slow-Mo, or add 15 mph crosswind to see real drag & drift.";

        private GUIStyle _panelStyle;
        private GUIStyle _titleStyle;
        private GUIStyle _labelStyle;
        private GUIStyle _mutedStyle;
        private GUIStyle _telemetryStyle;
        private GUIStyle _buttonStyle;
        private GUIStyle _activeButtonStyle;
        private GUIStyle _fireButtonStyle;
        private Texture2D _panelTex;
        private Texture2D _btnTex;
        private Texture2D _btnActiveTex;
        private Texture2D _fireTex;
        private bool _stylesReady;

        private static readonly Color GoldSupersonic = new Color(0.95f, 0.78f, 0.28f, 1f);
        private static readonly Color CyanSubsonic = new Color(0.40f, 0.82f, 0.98f, 0.85f);

        private void Start()
        {
            BuildPresets();
            BuildProceduralRange();
            SetupSimulation();
            SelectLoad(6, autoZero: true); // Start with .223 Rem 55 gr FMJ zeroed on 100 yd steel
        }

        private void OnDestroy()
        {
            if (_panelTex != null) Destroy(_panelTex);
            if (_btnTex != null) Destroy(_btnTex);
            if (_btnActiveTex != null) Destroy(_btnActiveTex);
            if (_fireTex != null) Destroy(_fireTex);
        }

        private void BuildPresets()
        {
            AddPreset("9mm Luger 115 gr FMJ", "4.0 in Compact Pistol",
                new FirearmSpec { BarrelLengthIn = 4.02, TwistRateIn = 9.84, MassKg = 0.67, SightHeightIn = 0.65, BaseDispersionMoa = 2.1 },
                new AmmoSpec { DragModel = DragModel.G1, BcImperial = 0.12, BulletWeightGr = 115, BulletDiameterIn = 0.355, MuzzleVelocityFps = 1180, MvSdFps = 18, TestBarrelIn = 4.0, VelocityPerInchFps = 35, PowderChargeGr = 4.5, GasVelocityMps = 1220, PelletCount = 1, AmmoDispersionMoa = 1.6 });

            AddPreset("9mm Luger 124 gr FMJ", "4.5 in Duty Pistol",
                new FirearmSpec { BarrelLengthIn = 4.49, TwistRateIn = 9.84, MassKg = 0.71, SightHeightIn = 0.65, BaseDispersionMoa = 1.9 },
                new AmmoSpec { DragModel = DragModel.G1, BcImperial = 0.15, BulletWeightGr = 124, BulletDiameterIn = 0.355, MuzzleVelocityFps = 1150, MvSdFps = 16, TestBarrelIn = 4.0, VelocityPerInchFps = 32, PowderChargeGr = 4.3, GasVelocityMps = 1220, PelletCount = 1, AmmoDispersionMoa = 1.5 });

            AddPreset(".45 ACP 230 gr FMJ", "5.0 in Full-Size Pistol",
                new FirearmSpec { BarrelLengthIn = 5.0, TwistRateIn = 16.0, MassKg = 1.11, SightHeightIn = 0.7, BaseDispersionMoa = 1.8 },
                new AmmoSpec { DragModel = DragModel.G1, BcImperial = 0.19, BulletWeightGr = 230, BulletDiameterIn = 0.451, MuzzleVelocityFps = 890, MvSdFps = 14, TestBarrelIn = 5.0, VelocityPerInchFps = 25, PowderChargeGr = 5.0, GasVelocityMps = 1220, PelletCount = 1, AmmoDispersionMoa = 1.4 });

            AddPreset(".357 Mag 158 gr JSP", "4.0 in Service Revolver",
                new FirearmSpec { BarrelLengthIn = 4.0, TwistRateIn = 18.75, MassKg = 1.13, SightHeightIn = 0.75, BaseDispersionMoa = 1.9 },
                new AmmoSpec { DragModel = DragModel.G1, BcImperial = 0.20, BulletWeightGr = 158, BulletDiameterIn = 0.357, MuzzleVelocityFps = 1240, MvSdFps = 22, TestBarrelIn = 4.0, VelocityPerInchFps = 55, PowderChargeGr = 13.5, GasVelocityMps = 1280, PelletCount = 1, AmmoDispersionMoa = 1.5 });

            AddPreset(".38 Special 130 gr FMJ", "4.0 in Service Revolver",
                new FirearmSpec { BarrelLengthIn = 4.0, TwistRateIn = 18.75, MassKg = 1.13, SightHeightIn = 0.75, BaseDispersionMoa = 1.9 },
                new AmmoSpec { DragModel = DragModel.G1, BcImperial = 0.17, BulletWeightGr = 130, BulletDiameterIn = 0.357, MuzzleVelocityFps = 890, MvSdFps = 16, TestBarrelIn = 4.0, VelocityPerInchFps = 28, PowderChargeGr = 4.0, GasVelocityMps = 1220, PelletCount = 1, AmmoDispersionMoa = 1.5 });

            AddPreset(".22 LR 40 gr RN", "18.5 in Rimfire Rifle",
                new FirearmSpec { BarrelLengthIn = 18.5, TwistRateIn = 16.0, MassKg = 2.27, SightHeightIn = 1.5, BaseDispersionMoa = 1.3 },
                new AmmoSpec { DragModel = DragModel.G1, BcImperial = 0.13, BulletWeightGr = 40, BulletDiameterIn = 0.223, MuzzleVelocityFps = 1235, MvSdFps = 15, TestBarrelIn = 18.5, VelocityPerInchFps = 15, PowderChargeGr = 1.5, GasVelocityMps = 1220, PelletCount = 1, AmmoDispersionMoa = 1.1 });

            AddPreset(".223 Rem 55 gr FMJ", "16.0 in Carbine",
                new FirearmSpec { BarrelLengthIn = 16.0, TwistRateIn = 7.0, MassKg = 3.1, SightHeightIn = 2.6, BaseDispersionMoa = 1.4 },
                new AmmoSpec { DragModel = DragModel.G1, BcImperial = 0.269, BulletWeightGr = 55, BulletDiameterIn = 0.224, MuzzleVelocityFps = 3240, MvSdFps = 26, TestBarrelIn = 24.0, VelocityPerInchFps = 35, PowderChargeGr = 25.0, GasVelocityMps = 1430, PelletCount = 1, AmmoDispersionMoa = 1.2 });

            AddPreset(".308 Win 150 gr FMJ", "22.0 in Bolt Rifle",
                new FirearmSpec { BarrelLengthIn = 22.0, TwistRateIn = 10.0, MassKg = 2.86, SightHeightIn = 1.75, BaseDispersionMoa = 0.9 },
                new AmmoSpec { DragModel = DragModel.G1, BcImperial = 0.408, BulletWeightGr = 150, BulletDiameterIn = 0.308, MuzzleVelocityFps = 2820, MvSdFps = 22, TestBarrelIn = 24.0, VelocityPerInchFps = 28, PowderChargeGr = 44.0, GasVelocityMps = 1430, PelletCount = 1, AmmoDispersionMoa = 1.0 });

            AddPreset("6.5 Creedmoor 140 gr Match", "22.0 in Precision Bolt",
                new FirearmSpec { BarrelLengthIn = 22.0, TwistRateIn = 8.0, MassKg = 3.4, SightHeightIn = 1.8, BaseDispersionMoa = 0.65 },
                new AmmoSpec { DragModel = DragModel.G1, BcImperial = 0.578, BulletWeightGr = 140, BulletDiameterIn = 0.264, MuzzleVelocityFps = 2675, MvSdFps = 12, TestBarrelIn = 24.0, VelocityPerInchFps = 25, PowderChargeGr = 41.5, GasVelocityMps = 1430, PelletCount = 1, AmmoDispersionMoa = 0.45 });

            AddPreset("7.62x39mm 124 gr FMJ", "16.3 in Intermediate Rifle",
                new FirearmSpec { BarrelLengthIn = 16.3, TwistRateIn = 9.45, MassKg = 3.45, SightHeightIn = 1.9, BaseDispersionMoa = 2.2 },
                new AmmoSpec { DragModel = DragModel.G1, BcImperial = 0.298, BulletWeightGr = 124, BulletDiameterIn = 0.311, MuzzleVelocityFps = 2350, MvSdFps = 28, TestBarrelIn = 20.0, VelocityPerInchFps = 25, PowderChargeGr = 25.5, GasVelocityMps = 1400, PelletCount = 1, AmmoDispersionMoa = 1.6 });

            AddPreset("12 ga 00 Buckshot (8 pellets)", "20.0 in Pump Shotgun",
                new FirearmSpec { BarrelLengthIn = 20.0, TwistRateIn = 0.0, MassKg = 3.29, SightHeightIn = 0.75, BaseDispersionMoa = 2.5 },
                new AmmoSpec { DragModel = DragModel.GS, BcImperial = 0.0717401286, BulletWeightGr = 54.7, BulletDiameterIn = 0.33, MuzzleVelocityFps = 1325, MvSdFps = 25, TestBarrelIn = 28.0, VelocityPerInchFps = 10, PowderChargeGr = 28.0, GasVelocityMps = 1220, PelletCount = 8, AmmoDispersionMoa = 2.0, BasePatternMoa = 30.0 });

            AddPreset("12 ga 1 oz Rifled Slug", "20.0 in Pump Shotgun",
                new FirearmSpec { BarrelLengthIn = 20.0, TwistRateIn = 0.0, MassKg = 3.29, SightHeightIn = 0.75, BaseDispersionMoa = 2.5 },
                new AmmoSpec { DragModel = DragModel.G1, BcImperial = 0.11, BulletWeightGr = 437.5, BulletDiameterIn = 0.729, MuzzleVelocityFps = 1610, MvSdFps = 22, TestBarrelIn = 30.0, VelocityPerInchFps = 15, PowderChargeGr = 34.0, GasVelocityMps = 1220, PelletCount = 1, AmmoDispersionMoa = 2.8 });

            AddPreset("12 ga #7.5 Birdshot (16 sample)", "28.0 in Field Shotgun",
                new FirearmSpec { BarrelLengthIn = 28.0, TwistRateIn = 0.0, MassKg = 3.4, SightHeightIn = 0.55, BaseDispersionMoa = 2.5 },
                new AmmoSpec { DragModel = DragModel.GS, BcImperial = 0.0197863079, BulletWeightGr = 1.25, BulletDiameterIn = 0.095, MuzzleVelocityFps = 1145, MvSdFps = 20, TestBarrelIn = 28.0, VelocityPerInchFps = 8, PowderChargeGr = 18.0, GasVelocityMps = 1220, PelletCount = 350, AmmoDispersionMoa = 2.0, BasePatternMoa = 42.0 },
                visualPelletCap: 16);
        }

        private void AddPreset(string label, string firearmLabel, FirearmSpec fw, AmmoSpec am, int visualPelletCap = 0)
        {
            _presets.Add(new LoadPreset
            {
                Label = label,
                FirearmLabel = firearmLabel,
                Firearm = fw,
                Ammo = am,
                VisualPelletCap = visualPelletCap
            });
        }

        private void BuildProceduralRange()
        {
            Shader trailShader = TrailShaderKeepAlive != null && TrailShaderKeepAlive.shader != null
                ? TrailShaderKeepAlive.shader
                : Shader.Find("Sprites/Default");
            _trailMaterial = new Material(trailShader != null ? trailShader : Shader.Find("Unlit/Color"));

            // Range floor (0 to 560 m)
            GameObject ground = CreateRangeBox("RangeFloor", new Vector3(0f, -0.5f, 275f), new Vector3(90f, 1f, 600f), new Color(0.22f, 0.27f, 0.20f));
            ground.AddComponent<BallisticSurface>().Preset = SurfacePreset.DirtBerm;

            // Center gravel shooting lane
            GameObject lane = CreateRangeBox("RangeLane", new Vector3(0f, 0.01f, 255f), new Vector3(14f, 0.02f, 520f), new Color(0.32f, 0.30f, 0.26f), withCollider: false);
            lane.isStatic = true;

            // Side berms for visual framing
            CreateRangeBox("SideBermLeft", new Vector3(-24f, 2.5f, 260f), new Vector3(10f, 5f, 540f), new Color(0.31f, 0.26f, 0.20f), withCollider: false);
            CreateRangeBox("SideBermRight", new Vector3(24f, 2.5f, 260f), new Vector3(10f, 5f, 540f), new Color(0.31f, 0.26f, 0.20f), withCollider: false);

            // Backstop berm at 550 yd (~503 m)
            GameObject berm = CreateRangeBox("BackstopBerm", new Vector3(0f, 12f, 512f), new Vector3(90f, 24f, 18f), new Color(0.38f, 0.30f, 0.22f));
            berm.AddComponent<BallisticSurface>().Preset = SurfacePreset.DirtBerm;

            // Shooting bench visual reference
            CreateRangeBox("ShootingBench", new Vector3(0f, 0.55f, 0.4f), new Vector3(1.6f, 1.1f, 1.2f), new Color(0.26f, 0.22f, 0.18f), withCollider: false);

            // White yardage lane strips at 25, 50, 100, 200, 300, 500 yd
            int[] stripYards = { 25, 50, 100, 200, 300, 500 };
            for (int i = 0; i < stripYards.Length; i++)
            {
                float z = stripYards[i] * (float)BallisticMath.MetersPerYard;
                CreateRangeBox($"YardStrip_{stripYards[i]}yd", new Vector3(0f, 0.025f, z), new Vector3(14f, 0.015f, 0.22f), new Color(0.75f, 0.75f, 0.72f), withCollider: false);
            }

            // AR500 Steel targets at 25, 100, 300, 500 yd
            int[] targetYards = { 25, 100, 300, 500 };
            float[] targetXs = { -2.2f, 0.0f, 3.2f, -3.5f };
            float[] plateSizes = { 0.45f, 0.55f, 0.85f, 1.20f };
            Color[] plateColors =
            {
                new Color(0.95f, 0.44f, 0.14f),
                new Color(0.96f, 0.58f, 0.15f),
                new Color(0.96f, 0.73f, 0.18f),
                new Color(0.95f, 0.86f, 0.30f)
            };

            _targets = new TargetStation[targetYards.Length];
            for (int i = 0; i < targetYards.Length; i++)
            {
                float z = targetYards[i] * (float)BallisticMath.MetersPerYard;
                float x = targetXs[i];
                float sz = plateSizes[i];
                Vector3 pos = new Vector3(x, 1.524f, z);

                GameObject plate = CreateRangeBox($"AR500_{targetYards[i]}yd", pos, new Vector3(sz, sz * 1.15f, 0.08f), plateColors[i]);
                plate.AddComponent<BallisticSurface>().Preset = SurfacePreset.Ar500Steel;

                // Steel post stand
                CreateRangeBox($"Post_{targetYards[i]}yd", new Vector3(x, 0.76f, z + 0.09f), new Vector3(0.09f, 1.52f, 0.09f), new Color(0.18f, 0.20f, 0.24f), withCollider: false);

                _targets[i] = new TargetStation
                {
                    Yards = targetYards[i],
                    Position = pos,
                    PlateRenderer = plate.GetComponent<Renderer>(),
                    BaseColor = plateColors[i],
                    FlashTimer = 0f
                };
            }

            // Wind flag at 50 yd on the right edge of the lane
            float flagZ = 50f * (float)BallisticMath.MetersPerYard;
            CreateRangeBox("WindFlagPole", new Vector3(6.2f, 2.2f, flagZ), new Vector3(0.08f, 4.4f, 0.08f), new Color(0.75f, 0.78f, 0.82f), withCollider: false);
            GameObject pivot = new GameObject("WindFlagPivot");
            pivot.transform.position = new Vector3(6.2f, 4.25f, flagZ);
            _windFlagPivot = pivot.transform;
            GameObject ribbon = CreateRangeBox("WindFlagRibbon", Vector3.zero, new Vector3(0.05f, 1.6f, 0.35f), new Color(0.92f, 0.20f, 0.18f), withCollider: false);
            ribbon.transform.SetParent(_windFlagPivot, false);
            ribbon.transform.localPosition = new Vector3(0f, -0.8f, 0f);

            // Configure main camera
            _cam = Camera.main;
            if (_cam == null)
            {
                GameObject camGo = new GameObject("RangeCamera");
                camGo.tag = "MainCamera";
                _cam = camGo.AddComponent<Camera>();
            }
            _cam.clearFlags = CameraClearFlags.SolidColor;
            _cam.backgroundColor = new Color(0.10f, 0.16f, 0.25f);
            _cam.farClipPlane = 4500f;
            _cam.nearClipPlane = 0.15f;
        }

        private static GameObject CreateRangeBox(string name, Vector3 pos, Vector3 scale, Color color, bool withCollider = true)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.position = pos;
            go.transform.localScale = scale;
            if (!withCollider)
            {
                Collider col = go.GetComponent<Collider>();
                if (col != null) Destroy(col);
            }
            Renderer r = go.GetComponent<Renderer>();
            if (r != null)
            {
                r.material.color = color;
            }
            return go;
        }

        private void SetupSimulation()
        {
            _world = gameObject.AddComponent<BallisticWorld>();
            _world.MaxActiveProjectiles = 512;
            _world.SubStepsPerFixedUpdate = 3;
            _world.OnProjectileSegment += HandleSegment;
            _world.OnProjectileImpact += HandleImpact;
            _world.OnTransonicCrossing += HandleTransonic;

            GameObject emitterGo = new GameObject("MuzzleEmitter");
            emitterGo.transform.position = new Vector3(0f, 1.524f, 0f); // 5 ft muzzle height
            _emitter = emitterGo.AddComponent<FirearmEmitter>();
            _emitter.World = _world;
            _emitter.Firearm = ScriptableObject.CreateInstance<FirearmProfile>();
            _emitter.Ammo = ScriptableObject.CreateInstance<AmmoProfile>();
        }

        private void SelectLoad(int index, bool autoZero)
        {
            _selectedLoad = (index + _presets.Count) % _presets.Count;
            ApplyRuntimeConfig();
            if (autoZero)
            {
                int targetIdx = _presets[_selectedLoad].Ammo.DragModel == DragModel.GS ? 0 : _selectedTargetIndex;
                ZeroToTarget(targetIdx);
            }
        }

        private void ApplyRuntimeConfig()
        {
            LoadPreset preset = _presets[_selectedLoad];
            _emitter.Firearm.Spec = preset.Firearm;
            _emitter.Ammo.Spec = preset.Ammo;

            List<ModificationProfile> mods = new List<ModificationProfile>(2);
            if (_suppressor)
            {
                ModificationProfile sup = ScriptableObject.CreateInstance<ModificationProfile>();
                sup.Spec = ModSpec.Default;
                sup.Spec.DeltaMassKg = 0.42;
                sup.Spec.MuzzleVelocityDeltaFps = 20.0;
                sup.Spec.GasRecoilMultiplier = 0.72;
                sup.Spec.AudioTag = AudioTag.Suppressed;
                mods.Add(sup);
            }
            if (_muzzleBrake)
            {
                ModificationProfile brake = ScriptableObject.CreateInstance<ModificationProfile>();
                brake.Spec = ModSpec.Default;
                brake.Spec.DeltaMassKg = 0.11;
                brake.Spec.GasRecoilMultiplier = 0.65;
                brake.Spec.AudioTag = AudioTag.Braked;
                mods.Add(brake);
            }
            _emitter.Modifications = mods.Count > 0 ? mods.ToArray() : null;

            double windMps = _crosswindMph * 0.44704;
            _world.RuntimeEnvironment = new EnvironmentSpec
            {
                ElevationM = _highHotAir ? 5000.0 * BallisticMath.MetersPerFoot : 0.0,
                GroundTempC = _highHotAir ? 30.0 : 15.0,
                WindMps = new BallisticVec3(windMps, 0.0, 0.0)
            };

            _emitter.transform.rotation = Quaternion.Euler(-_pitchDeg, _yawDeg, 0f);
            Time.timeScale = _slowMo ? 0.15f : 1.0f;
            UpdateWindFlag();
        }

        private void UpdateWindFlag()
        {
            if (_windFlagPivot == null) return;
            float bendDeg = Mathf.Clamp(_crosswindMph * 3.2f, 0f, 82f);
            _windFlagPivot.localRotation = Quaternion.Euler(0f, 0f, bendDeg);
        }

        private void ZeroToTarget(int targetIdx)
        {
            _selectedTargetIndex = Mathf.Clamp(targetIdx, 0, _targets.Length - 1);
            TargetStation target = _targets[_selectedTargetIndex];
            Vector3 muzzle = _emitter.transform.position;
            Vector3 toTarget = target.Position - muzzle;

            _yawDeg = Mathf.Atan2(toTarget.x, toTarget.z) * Mathf.Rad2Deg;

            // Solve elevation angle in calm sea-level air via 16-step bisection so user immediately
            // observes wind drift & altitude shifts when toggling environmental sliders.
            EffectiveShot shot = _emitter.ResolveCurrentShot();
            EnvironmentSpec calm = EnvironmentSpec.SeaLevel;
            double targetDistHoriz = Math.Sqrt(toTarget.x * toTarget.x + toTarget.z * toTarget.z);
            double lo = -1.0;
            double hi = 18.0;
            for (int iter = 0; iter < 16; iter++)
            {
                double mid = 0.5 * (lo + hi);
                double yAtTarget = EvaluateHeightAtRange(in shot, in calm, muzzle.y, mid, targetDistHoriz);
                if (yAtTarget < target.Position.y) lo = mid; else hi = mid;
            }
            _pitchDeg = (float)(0.5 * (lo + hi));
            ApplyRuntimeConfig();
            _shotSummary = $"Zeroed {_presets[_selectedLoad].Label} on {target.Yards} yd steel ({_pitchDeg:F2} deg elev).";
        }

        private void SetHighAngleSafetyArc()
        {
            _yawDeg = 0f;
            _pitchDeg = 33f;
            _cameraMode = CameraMode.SideArc;
            ApplyRuntimeConfig();
            _shotSummary = $"33 deg max-range safety arc set for {_presets[_selectedLoad].Label}. Press FIRE!";
        }

        private static double EvaluateHeightAtRange(in EffectiveShot shot, in EnvironmentSpec env, double muzzleY, double elevDeg, double rangeM)
        {
            double rad = elevDeg * (Math.PI / 180.0);
            BallisticVec3 dir = new BallisticVec3(0.0, Math.Sin(rad), Math.Cos(rad));
            ProjectileState st = BallisticMath.InitProjectile(in shot, new BallisticVec3(0.0, muzzleY, 0.0), in dir, in env);
            const double dt = 0.005;
            for (int i = 0; i < 6000 && st.Active; i++)
            {
                double prevZ = st.Position.Z;
                double prevY = st.Position.Y;
                BallisticMath.StepRk4(ref st, in shot, in env, dt);
                if (st.Position.Z >= rangeM)
                {
                    double f = (rangeM - prevZ) / Math.Max(1e-9, st.Position.Z - prevZ);
                    return prevY + (st.Position.Y - prevY) * f;
                }
                if (st.Position.Y < -5.0) return -5.0;
            }
            return st.Position.Y;
        }

        private void FireShots(int count)
        {
            LoadPreset preset = _presets[_selectedLoad];
            EffectiveShot fullShot = _emitter.ResolveCurrentShot();
            EnvironmentSpec env = _world.CurrentEnvironment;
            Vector3 muzzlePos = _emitter.transform.position;
            Vector3 aimDir = _emitter.transform.forward;

            int pelletsToSpawn = preset.VisualPelletCap > 0
                ? Math.Min(fullShot.PelletCount, preset.VisualPelletCap)
                : Math.Max(1, fullShot.PelletCount);

            int lastId = -1;
            for (int s = 0; s < count; s++)
            {
                ulong shotSeed = _emitter.SeedCounter++;
                for (int p = 0; p < pelletsToSpawn; p++)
                {
                    ProjectileState st = BallisticMath.SampleShot(
                        in fullShot,
                        BallisticVec3.FromUnity(muzzlePos),
                        BallisticVec3.FromUnity(aimDir),
                        in env,
                        shotSeed,
                        p);
                    lastId = _world.SpawnProjectile(in fullShot, in st, shotSeed ^ (ulong)(p + 1));
                }
            }

            if (lastId >= 0)
            {
                _trackedProjectileId = lastId;
                _trackedPosition = muzzlePos;
                _hasTrackedProjectile = true;
            }

            double mvFps = fullShot.MuzzleVelocityMps / BallisticMath.MetersPerFoot;
            string groupLabel = count > 1 ? $"{count}-shot group" : "Shot";
            _shotSummary =
                $"{groupLabel}: {mvFps:F0} fps | Barrel {fullShot.EffectiveBarrelIn:F1} in | " +
                $"Recoil {fullShot.Recoil.ImpulseNs:F2} N*s ({fullShot.Recoil.EnergyJ:F1} J) | {fullShot.AudioTag}";
        }

        private void HandleSegment(int id, Vector3 from, Vector3 to)
        {
            if (id == _trackedProjectileId)
            {
                _trackedPosition = to;
            }

            if (!_trails.TryGetValue(id, out LineRenderer lr))
            {
                while (_trailOrder.Count >= MaxTrails)
                {
                    int oldId = _trailOrder.Dequeue();
                    if (_trails.TryGetValue(oldId, out LineRenderer oldLr))
                    {
                        if (oldLr != null) Destroy(oldLr.gameObject);
                        _trails.Remove(oldId);
                    }
                    _trailPoints.Remove(oldId);
                }

                GameObject go = new GameObject($"Trail_{id}");
                lr = go.AddComponent<LineRenderer>();
                lr.startWidth = 0.055f;
                lr.endWidth = 0.025f;
                lr.material = _trailMaterial;
                lr.startColor = GoldSupersonic;
                lr.endColor = GoldSupersonic;
                _trails[id] = lr;
                _trailPoints[id] = new List<Vector3>(128) { from };
                _trailOrder.Enqueue(id);
            }

            List<Vector3> pts = _trailPoints[id];
            pts.Add(to);
            lr.positionCount = pts.Count;
            lr.SetPositions(pts.ToArray());
        }

        private void HandleTransonic(int id, Vector3 pos, ProjectileState state)
        {
            if (_trails.TryGetValue(id, out LineRenderer lr) && lr != null)
            {
                lr.endColor = CyanSubsonic;
            }
        }

        private void HandleImpact(ProjectileImpactEvent evt)
        {
            double distYd = evt.Point.z / BallisticMath.MetersPerYard;
            double fps = evt.StateAtImpact.SpeedMps / BallisticMath.MetersPerFoot;
            double energyJ = evt.Impact.ImpactEnergyJ;
            double energyFtLb = energyJ * 0.737562;

            // Compute lateral deviation from aimed target X if hitting near a target
            TargetStation sel = _targets[_selectedTargetIndex];
            double driftIn = (evt.Point.x - sel.Position.x) / BallisticMath.MetersPerInch;

            _impactSummary =
                $"Hit {evt.Collider.name} @ {distYd:F1} yd | TOF {evt.StateAtImpact.TimeS:F2} s | " +
                $"{fps:F0} fps | {energyFtLb:F0} ft-lb ({energyJ:F0} J) | {evt.Impact.Outcome}";

            if (evt.Collider != null && evt.Collider.name.StartsWith("AR500_"))
            {
                _impactSummary += $" | X-offset {driftIn:+0.0;-0.0;0.0} in";
                for (int i = 0; i < _targets.Length; i++)
                {
                    if (_targets[i].PlateRenderer != null && _targets[i].PlateRenderer.gameObject == evt.Collider.gameObject)
                    {
                        _targets[i].FlashTimer = 0.4f;
                        break;
                    }
                }
            }

            SpawnImpactMarker(evt.Point, evt.Collider != null && evt.Collider.name.StartsWith("AR500_"));
        }

        private void SpawnImpactMarker(Vector3 point, bool isSteelHit)
        {
            while (_impactMarkers.Count >= MaxImpactMarkers)
            {
                GameObject old = _impactMarkers.Dequeue();
                if (old != null) Destroy(old);
            }
            GameObject dot = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            dot.name = "ImpactDot";
            Collider col = dot.GetComponent<Collider>();
            if (col != null) Destroy(col);
            dot.transform.position = point;
            dot.transform.localScale = Vector3.one * (isSteelHit ? 0.10f : 0.24f);
            Renderer r = dot.GetComponent<Renderer>();
            if (r != null)
            {
                r.material.color = isSteelHit ? new Color(1.0f, 0.96f, 0.40f) : new Color(0.45f, 0.85f, 1.0f);
            }
            _impactMarkers.Enqueue(dot);
        }

        private void ClearRange()
        {
            _world.ClearAll();
            foreach (LineRenderer lr in _trails.Values)
            {
                if (lr != null) Destroy(lr.gameObject);
            }
            _trails.Clear();
            _trailPoints.Clear();
            _trailOrder.Clear();

            while (_impactMarkers.Count > 0)
            {
                GameObject m = _impactMarkers.Dequeue();
                if (m != null) Destroy(m);
            }
            _hasTrackedProjectile = false;
            _impactSummary = "Range cleared.";
        }

        private void Update()
        {
            // Animate steel target hit flashes
            if (_targets != null)
            {
                float dt = Time.unscaledDeltaTime;
                for (int i = 0; i < _targets.Length; i++)
                {
                    if (_targets[i].FlashTimer > 0f)
                    {
                        _targets[i].FlashTimer = Mathf.Max(0f, _targets[i].FlashTimer - dt);
                        float t = _targets[i].FlashTimer / 0.4f;
                        if (_targets[i].PlateRenderer != null)
                        {
                            _targets[i].PlateRenderer.material.color = Color.Lerp(_targets[i].BaseColor, Color.white, t);
                        }
                    }
                }
            }

            // Subtle wind flag flutter
            if (_windFlagPivot != null && _crosswindMph > 0.5f)
            {
                float baseBend = Mathf.Clamp(_crosswindMph * 3.2f, 0f, 82f);
                float flutter = Mathf.Sin(Time.unscaledTime * (4f + _crosswindMph * 0.4f)) * Mathf.Min(6f, _crosswindMph * 0.35f);
                _windFlagPivot.localRotation = Quaternion.Euler(0f, 0f, baseBend + flutter);
            }

            UpdateCamera();
        }

        private void UpdateCamera()
        {
            if (_cam == null) return;
            Vector3 desiredPos;
            Vector3 lookAt;

            switch (_cameraMode)
            {
                case CameraMode.SideArc:
                    float zFocus = _pitchDeg > 12f ? 300f : Mathf.Max(60f, _targets[_selectedTargetIndex].Position.z * 0.55f);
                    float distOut = _pitchDeg > 12f ? 420f : Mathf.Max(65f, _targets[_selectedTargetIndex].Position.z * 0.65f);
                    desiredPos = new Vector3(-distOut, _pitchDeg > 12f ? 110f : 22f, zFocus);
                    lookAt = new Vector3(0f, _pitchDeg > 12f ? 55f : 4f, zFocus);
                    break;

                case CameraMode.TargetSpotter:
                    Vector3 tp = _targets[_selectedTargetIndex].Position;
                    desiredPos = new Vector3(tp.x + 2.4f, tp.y + 1.1f, tp.z - 8.5f);
                    lookAt = tp;
                    break;

                case CameraMode.FollowShot:
                    if (_hasTrackedProjectile)
                    {
                        desiredPos = _trackedPosition + new Vector3(-3.2f, 1.8f, -7.5f);
                        lookAt = _trackedPosition + new Vector3(0f, 0f, 8f);
                    }
                    else
                    {
                        desiredPos = new Vector3(0f, 2.0f, -3.5f);
                        lookAt = _targets[_selectedTargetIndex].Position;
                    }
                    break;

                default: // Bench
                    desiredPos = new Vector3(0f, 2.05f, -3.4f);
                    lookAt = _targets[_selectedTargetIndex].Position;
                    break;
            }

            float lerpT = 1f - Mathf.Exp(-6f * Time.unscaledDeltaTime);
            _cam.transform.position = Vector3.Lerp(_cam.transform.position, desiredPos, lerpT);
            Quaternion targetRot = Quaternion.LookRotation((lookAt - _cam.transform.position).normalized, Vector3.up);
            _cam.transform.rotation = Quaternion.Slerp(_cam.transform.rotation, targetRot, lerpT);
        }

        private void EnsureStyles()
        {
            if (_stylesReady) return;
            _stylesReady = true;

            _panelTex = MakeTex(new Color(0.06f, 0.09f, 0.15f, 0.88f));
            _btnTex = MakeTex(new Color(0.14f, 0.19f, 0.29f, 0.95f));
            _btnActiveTex = MakeTex(new Color(0.83f, 0.68f, 0.21f, 0.95f));
            _fireTex = MakeTex(new Color(0.84f, 0.34f, 0.12f, 0.98f));

            _panelStyle = new GUIStyle(GUI.skin.box);
            _panelStyle.normal.background = _panelTex;
            _panelStyle.padding = new RectOffset(12, 12, 10, 10);

            _titleStyle = new GUIStyle(GUI.skin.label);
            _titleStyle.fontStyle = FontStyle.Bold;
            _titleStyle.fontSize = 14;
            _titleStyle.normal.textColor = new Color(0.95f, 0.80f, 0.35f);

            _labelStyle = new GUIStyle(GUI.skin.label);
            _labelStyle.fontSize = 12;
            _labelStyle.wordWrap = true;
            _labelStyle.normal.textColor = new Color(0.94f, 0.96f, 0.98f);

            _mutedStyle = new GUIStyle(GUI.skin.label);
            _mutedStyle.fontSize = 11;
            _mutedStyle.wordWrap = true;
            _mutedStyle.normal.textColor = new Color(0.66f, 0.74f, 0.84f);

            _telemetryStyle = new GUIStyle(GUI.skin.label);
            _telemetryStyle.fontSize = 11;
            _telemetryStyle.wordWrap = true;
            _telemetryStyle.normal.textColor = new Color(0.55f, 0.90f, 1.0f);

            _buttonStyle = new GUIStyle(GUI.skin.button);
            _buttonStyle.normal.background = _btnTex;
            _buttonStyle.hover.background = _btnTex;
            _buttonStyle.normal.textColor = Color.white;
            _buttonStyle.hover.textColor = new Color(0.95f, 0.80f, 0.35f);
            _buttonStyle.fontSize = 12;

            _activeButtonStyle = new GUIStyle(_buttonStyle);
            _activeButtonStyle.normal.background = _btnActiveTex;
            _activeButtonStyle.hover.background = _btnActiveTex;
            _activeButtonStyle.normal.textColor = new Color(0.06f, 0.09f, 0.15f);
            _activeButtonStyle.hover.textColor = new Color(0.06f, 0.09f, 0.15f);
            _activeButtonStyle.fontStyle = FontStyle.Bold;

            _fireButtonStyle = new GUIStyle(_buttonStyle);
            _fireButtonStyle.normal.background = _fireTex;
            _fireButtonStyle.hover.background = _fireTex;
            _fireButtonStyle.fontStyle = FontStyle.Bold;
            _fireButtonStyle.fontSize = 13;
        }

        private static Texture2D MakeTex(Color col)
        {
            Texture2D tex = new Texture2D(1, 1);
            tex.SetPixel(0, 0, col);
            tex.Apply();
            return tex;
        }

        private void OnGUI()
        {
            EnsureStyles();

            if (!_hudVisible)
            {
                if (GUI.Button(new Rect(14, 14, 128, 30), "Show Controls", _activeButtonStyle))
                {
                    _hudVisible = true;
                }
                return;
            }

            float panelW = Mathf.Min(360f, Screen.width - 24f);
            float panelH = Mathf.Min(540f, Screen.height - 24f);
            GUILayout.BeginArea(new Rect(12, 12, panelW, panelH), _panelStyle);

            GUILayout.BeginHorizontal();
            GUILayout.Label("DOWN RANGE 3D SANDBOX", _titleStyle);
            if (GUILayout.Button("Hide", _buttonStyle, GUILayout.Width(52)))
            {
                _hudVisible = false;
            }
            GUILayout.EndHorizontal();

            LoadPreset cur = _presets[_selectedLoad];
            GUILayout.Label($"{cur.Label}  ({cur.FirearmLabel})", _labelStyle);
            GUILayout.Label(
                $"{cur.Ammo.DragModel} BC {cur.Ammo.BcImperial:F3} | {cur.Ammo.BulletWeightGr:F1} gr | Nominal Estimate",
                _mutedStyle);

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("< Prev Load", _buttonStyle)) SelectLoad(_selectedLoad - 1, autoZero: true);
            if (GUILayout.Button("Next Load >", _buttonStyle)) SelectLoad(_selectedLoad + 1, autoZero: true);
            GUILayout.EndHorizontal();

            GUILayout.Space(4);
            GUILayout.Label("Zero Target / Safety Arc:", _mutedStyle);
            GUILayout.BeginHorizontal();
            for (int i = 0; i < _targets.Length; i++)
            {
                GUIStyle st = (_selectedTargetIndex == i && _pitchDeg < 20f) ? _activeButtonStyle : _buttonStyle;
                if (GUILayout.Button($"{_targets[i].Yards}yd", st)) ZeroToTarget(i);
            }
            if (GUILayout.Button("33° Arc", _pitchDeg >= 20f ? _activeButtonStyle : _buttonStyle))
            {
                SetHighAngleSafetyArc();
            }
            GUILayout.EndHorizontal();

            GUILayout.Label($"Elevation: {_pitchDeg:F2}°  |  Azimuth: {_yawDeg:F2}°", _mutedStyle);
            float newPitch = GUILayout.HorizontalSlider(_pitchDeg, -1.5f, 35f);
            float newYaw = GUILayout.HorizontalSlider(_yawDeg, -12f, 12f);
            if (!Mathf.Approximately(newPitch, _pitchDeg) || !Mathf.Approximately(newYaw, _yawDeg))
            {
                _pitchDeg = newPitch;
                _yawDeg = newYaw;
                ApplyRuntimeConfig();
            }

            GUILayout.Space(4);
            GUILayout.Label($"Crosswind (+X): {_crosswindMph:F0} mph", _mutedStyle);
            float newWind = GUILayout.HorizontalSlider(_crosswindMph, 0f, 25f);
            if (!Mathf.Approximately(newWind, _crosswindMph))
            {
                _crosswindMph = Mathf.Round(newWind);
                ApplyRuntimeConfig();
            }

            GUILayout.BeginHorizontal();
            bool nextHot = GUILayout.Toggle(_highHotAir, " Denver 5k ft / 86°F");
            bool nextSlow = GUILayout.Toggle(_slowMo, " Slow-Mo (0.15x)");
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            bool nextSup = GUILayout.Toggle(_suppressor, " Suppressor");
            bool nextBrake = GUILayout.Toggle(_muzzleBrake, " Muzzle Brake");
            GUILayout.EndHorizontal();

            if (nextHot != _highHotAir || nextSlow != _slowMo || nextSup != _suppressor || nextBrake != _muzzleBrake)
            {
                _highHotAir = nextHot;
                _slowMo = nextSlow;
                _suppressor = nextSup;
                _muzzleBrake = nextBrake;
                ApplyRuntimeConfig();
            }

            GUILayout.Space(4);
            GUILayout.Label("Camera View:", _mutedStyle);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Bench", _cameraMode == CameraMode.Bench ? _activeButtonStyle : _buttonStyle)) _cameraMode = CameraMode.Bench;
            if (GUILayout.Button("Side Arc", _cameraMode == CameraMode.SideArc ? _activeButtonStyle : _buttonStyle)) _cameraMode = CameraMode.SideArc;
            if (GUILayout.Button("Target", _cameraMode == CameraMode.TargetSpotter ? _activeButtonStyle : _buttonStyle)) _cameraMode = CameraMode.TargetSpotter;
            if (GUILayout.Button("Follow", _cameraMode == CameraMode.FollowShot ? _activeButtonStyle : _buttonStyle)) _cameraMode = CameraMode.FollowShot;
            GUILayout.EndHorizontal();

            GUILayout.Space(6);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("FIRE", _fireButtonStyle, GUILayout.Height(34))) FireShots(1);
            if (GUILayout.Button("5-SHOT", _buttonStyle, GUILayout.Height(34), GUILayout.Width(76))) FireShots(5);
            if (GUILayout.Button("CLEAR", _buttonStyle, GUILayout.Height(34), GUILayout.Width(68))) ClearRange();
            GUILayout.EndHorizontal();

            GUILayout.Space(6);
            GUILayout.Label(_shotSummary, _labelStyle);
            GUILayout.Label(_impactSummary, _telemetryStyle);
            GUILayout.Label("Trails: Gold = Supersonic (Mach >= 1) | Blue = Subsonic", _mutedStyle);

            GUILayout.EndArea();
        }
    }
}
