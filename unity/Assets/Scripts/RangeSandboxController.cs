using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using UnityEngine;
using StackBAGG.Downrange;

namespace StackBAGG.Downrange.WebDemo
{
    /// <summary>
    /// Interactive 3D ballistics range sandbox for range.stackbagg.com.
    /// Driven by responsive native HTML/CSS/JS controls via Unity SendMessage + DownrangeBridge.jslib
    /// for crisp mobile and desktop usability (zero legacy IMGUI).
    /// </summary>
    public class RangeSandboxController : MonoBehaviour
    {
        [Tooltip("Referenced so Unity WebGL retains the Sprites/Default shader for bullet trails.")]
        public Material TrailShaderKeepAlive;

#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")]
        private static extern void Downrange_OnTelemetry(string json);
#else
        private static void Downrange_OnTelemetry(string json) { }
#endif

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

        [Serializable]
        private struct TelemetryPayload
        {
            public int loadIndex;
            public string loadLabel;
            public string firearmLabel;
            public string dragModel;
            public double bc;
            public double weightGr;
            public double mvFps;
            public double barrelIn;
            public double recoilNs;
            public double recoilJ;
            public string audioTag;
            public int targetIndex;
            public bool isHighArc;
            public float pitchDeg;
            public float yawDeg;
            public float crosswindMph;
            public bool highHotAir;
            public bool suppressor;
            public bool muzzleBrake;
            public bool slowMo;
            public int cameraMode;
            public string shotSummary;
            public string impactSummary;
            public bool hasHit;
            public bool hitSteel;
            public string hitTarget;
            public double hitDistYd;
            public double hitTofS;
            public double hitSpeedFps;
            public double hitEnergyFtLb;
            public double hitEnergyJ;
            public string hitOutcome;
            public double hitDriftIn;
            public int impactSeq;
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
        private bool _isHighArc;
        private CameraMode _cameraMode = CameraMode.Bench;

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

        private string _shotSummary = "Zeroed on 100 yd AR500 steel. Tap FIRE to launch a round.";
        private string _impactSummary = "Try Side Arc + Slow-Mo, or add 15 mph crosswind to watch wind drift.";
        private bool _hasHit;
        private bool _hitSteel;
        private string _hitTarget = "";
        private double _hitDistYd;
        private double _hitTofS;
        private double _hitSpeedFps;
        private double _hitEnergyFtLb;
        private double _hitEnergyJ;
        private string _hitOutcome = "";
        private double _hitDriftIn;
        private int _impactSeq;

        private static readonly Color GoldSupersonic = new Color(0.95f, 0.78f, 0.28f, 1f);
        private static readonly Color CyanSubsonic = new Color(0.40f, 0.82f, 0.98f, 0.85f);

        private void Start()
        {
            BuildPresets();
            BuildProceduralRange();
            SetupSimulation();
            SelectLoad(6, autoZero: true); // .223 Rem 55 gr FMJ zeroed on 100 yd steel
        }

        // ===== Public JS SendMessage Entrypoints =====

        public void JsSelectLoad(string indexStr)
        {
            if (int.TryParse(indexStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out int idx))
            {
                SelectLoad(idx, autoZero: true);
            }
        }

        public void JsZeroTarget(string targetIdxStr)
        {
            if (!int.TryParse(targetIdxStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out int idx)) return;
            if (idx == 4)
            {
                SetHighAngleSafetyArc();
            }
            else
            {
                ZeroToTarget(idx);
            }
        }

        public void JsSetPitch(string degStr)
        {
            if (float.TryParse(degStr, NumberStyles.Float, CultureInfo.InvariantCulture, out float deg))
            {
                _pitchDeg = Mathf.Clamp(deg, -1.5f, 35f);
                _isHighArc = _pitchDeg >= 20f;
                ApplyRuntimeConfig();
                EmitTelemetry();
            }
        }

        public void JsSetYaw(string degStr)
        {
            if (float.TryParse(degStr, NumberStyles.Float, CultureInfo.InvariantCulture, out float deg))
            {
                _yawDeg = Mathf.Clamp(deg, -12f, 12f);
                ApplyRuntimeConfig();
                EmitTelemetry();
            }
        }

        public void JsSetCrosswind(string mphStr)
        {
            if (float.TryParse(mphStr, NumberStyles.Float, CultureInfo.InvariantCulture, out float mph))
            {
                _crosswindMph = Mathf.Clamp(Mathf.Round(mph), 0f, 25f);
                ApplyRuntimeConfig();
                EmitTelemetry();
            }
        }

        public void JsSetHighHotAir(string flagStr)
        {
            _highHotAir = ParseBool(flagStr);
            ApplyRuntimeConfig();
            EmitTelemetry();
        }

        public void JsSetSuppressor(string flagStr)
        {
            _suppressor = ParseBool(flagStr);
            ApplyRuntimeConfig();
            EmitTelemetry();
        }

        public void JsSetMuzzleBrake(string flagStr)
        {
            _muzzleBrake = ParseBool(flagStr);
            ApplyRuntimeConfig();
            EmitTelemetry();
        }

        public void JsSetSlowMo(string flagStr)
        {
            _slowMo = ParseBool(flagStr);
            ApplyRuntimeConfig();
            EmitTelemetry();
        }

        public void JsSetCameraMode(string modeIdxStr)
        {
            if (int.TryParse(modeIdxStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out int m))
            {
                _cameraMode = (CameraMode)Mathf.Clamp(m, 0, 3);
                EmitTelemetry();
            }
        }

        public void JsFire(string countStr)
        {
            int count = 1;
            if (int.TryParse(countStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed))
            {
                count = Mathf.Clamp(parsed, 1, 10);
            }
            FireShots(count);
        }

        public void JsClear(string unused)
        {
            ClearRange();
        }

        private static bool ParseBool(string s) =>
            s == "1" || string.Equals(s, "true", StringComparison.OrdinalIgnoreCase);

        // ===== Catalog & Procedural Range =====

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

            // Heavy stop-surface specs so rifle rounds never punch through range steel/berms or skip-ricochet into the void.
            SurfaceSpec rangeSteelStop = new SurfaceSpec
            {
                HardnessJPerCm2 = 150000.0,
                ThicknessCm = 2.5,
                RicochetMaxGrazingDeg = 0.0,
                RicochetSpeedRetention = 0.0,
                ExitScatterDeg = 0.0
            };
            SurfaceSpec earthBackstop = new SurfaceSpec
            {
                HardnessJPerCm2 = 500000.0,
                ThicknessCm = 500.0,
                RicochetMaxGrazingDeg = 0.0,
                RicochetSpeedRetention = 0.0,
                ExitScatterDeg = 0.0
            };

            // Extended range floor (covers -500 m to +15,500 m so even 33 deg high-angle safety arcs land & stop cleanly)
            GameObject ground = CreateRangeBox("RangeFloor", new Vector3(0f, -1.0f, 7500f), new Vector3(2400f, 2f, 16000f), new Color(0.22f, 0.27f, 0.20f));
            AttachCustomSurface(ground, earthBackstop);

            // Center gravel shooting lane
            GameObject lane = CreateRangeBox("RangeLane", new Vector3(0f, 0.01f, 255f), new Vector3(14f, 0.02f, 520f), new Color(0.32f, 0.30f, 0.26f), withCollider: false);
            lane.isStatic = true;

            // Solid side berms (stop errant high-wind or wide-azimuth shots)
            GameObject leftBerm = CreateRangeBox("SideBermLeft", new Vector3(-22f, 6.0f, 260f), new Vector3(12f, 12f, 540f), new Color(0.31f, 0.26f, 0.20f), withCollider: true);
            AttachCustomSurface(leftBerm, earthBackstop);
            GameObject rightBerm = CreateRangeBox("SideBermRight", new Vector3(22f, 6.0f, 260f), new Vector3(12f, 12f, 540f), new Color(0.31f, 0.26f, 0.20f), withCollider: true);
            AttachCustomSurface(rightBerm, earthBackstop);

            // Tall backstop berm at 550 yd (~503 m)
            GameObject berm = CreateRangeBox("BackstopBerm", new Vector3(0f, 20f, 515f), new Vector3(110f, 40f, 24f), new Color(0.38f, 0.30f, 0.22f));
            AttachCustomSurface(berm, earthBackstop);

            // Shooting bench
            CreateRangeBox("ShootingBench", new Vector3(0f, 0.55f, 0.4f), new Vector3(1.6f, 1.1f, 1.2f), new Color(0.26f, 0.22f, 0.18f), withCollider: false);

            // White yardage strips
            int[] stripYards = { 25, 50, 100, 200, 300, 500 };
            for (int i = 0; i < stripYards.Length; i++)
            {
                float z = stripYards[i] * (float)BallisticMath.MetersPerYard;
                CreateRangeBox($"YardStrip_{stripYards[i]}yd", new Vector3(0f, 0.025f, z), new Vector3(14f, 0.015f, 0.25f), new Color(0.78f, 0.78f, 0.74f), withCollider: false);
            }

            // AR500 Steel targets at 25, 100, 300, 500 yd
            int[] targetYards = { 25, 100, 300, 500 };
            float[] targetXs = { -1.9f, 0.0f, 2.9f, -3.2f };
            float[] plateSizes = { 0.48f, 0.60f, 0.92f, 1.30f };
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

                GameObject plate = CreateRangeBox($"AR500_{targetYards[i]}yd", pos, new Vector3(sz, sz * 1.15f, 0.14f), plateColors[i]);
                AttachCustomSurface(plate, rangeSteelStop);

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

            // Animated wind flag at 50 yd
            float flagZ = 50f * (float)BallisticMath.MetersPerYard;
            CreateRangeBox("WindFlagPole", new Vector3(5.6f, 2.2f, flagZ), new Vector3(0.09f, 4.4f, 0.09f), new Color(0.75f, 0.78f, 0.82f), withCollider: false);
            GameObject pivot = new GameObject("WindFlagPivot");
            pivot.transform.position = new Vector3(5.6f, 4.25f, flagZ);
            _windFlagPivot = pivot.transform;
            GameObject ribbon = CreateRangeBox("WindFlagRibbon", Vector3.zero, new Vector3(0.06f, 1.7f, 0.38f), new Color(0.94f, 0.22f, 0.20f), withCollider: false);
            ribbon.transform.SetParent(_windFlagPivot, false);
            ribbon.transform.localPosition = new Vector3(0f, -0.85f, 0f);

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

        private static void AttachCustomSurface(GameObject go, SurfaceSpec spec)
        {
            BallisticSurface surf = go.AddComponent<BallisticSurface>();
            surf.Preset = SurfacePreset.Custom;
            surf.CustomSpec = spec;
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
            emitterGo.transform.position = new Vector3(0f, 1.524f, 0f);
            _emitter = emitterGo.AddComponent<FirearmEmitter>();
            _emitter.World = _world;
            _emitter.Firearm = ScriptableObject.CreateInstance<FirearmProfile>();
            _emitter.Ammo = ScriptableObject.CreateInstance<AmmoProfile>();
        }

        private void SelectLoad(int index, bool autoZero)
        {
            _selectedLoad = ((index % _presets.Count) + _presets.Count) % _presets.Count;
            ApplyRuntimeConfig();
            if (autoZero)
            {
                int targetIdx = _presets[_selectedLoad].Ammo.DragModel == DragModel.GS ? 0 : _selectedTargetIndex;
                ZeroToTarget(targetIdx);
            }
            else
            {
                EmitTelemetry();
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
            _isHighArc = false;
            TargetStation target = _targets[_selectedTargetIndex];
            Vector3 muzzle = _emitter.transform.position;
            Vector3 toTarget = target.Position - muzzle;

            _yawDeg = Mathf.Atan2(toTarget.x, toTarget.z) * Mathf.Rad2Deg;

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
            _shotSummary = $"Zeroed {_presets[_selectedLoad].Label} on {target.Yards} yd steel ({_pitchDeg:F2}° elev).";
            EmitTelemetry();
        }

        private void SetHighAngleSafetyArc()
        {
            _yawDeg = 0f;
            _pitchDeg = 33f;
            _isHighArc = true;
            _cameraMode = CameraMode.SideArc;
            ApplyRuntimeConfig();
            _shotSummary = $"33° max-range safety arc ready for {_presets[_selectedLoad].Label}. Tap FIRE!";
            EmitTelemetry();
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
            string groupLabel = count > 1 ? $"{count}-shot group" : "Fired";
            _shotSummary =
                $"{groupLabel}: {mvFps:F0} fps | Recoil {fullShot.Recoil.ImpulseNs:F2} N·s ({fullShot.Recoil.EnergyJ:F1} J) | {fullShot.AudioTag}";
            EmitTelemetry();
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
                lr.startWidth = 0.06f;
                lr.endWidth = 0.028f;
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

            TargetStation sel = _targets[_selectedTargetIndex];
            double driftIn = (evt.Point.x - sel.Position.x) / BallisticMath.MetersPerInch;
            bool isSteel = evt.Collider != null && evt.Collider.name.StartsWith("AR500_");

            _hasHit = true;
            _hitSteel = isSteel;
            _hitTarget = evt.Collider != null ? evt.Collider.name : "Range";
            _hitDistYd = distYd;
            _hitTofS = evt.StateAtImpact.TimeS;
            _hitSpeedFps = fps;
            _hitEnergyFtLb = energyFtLb;
            _hitEnergyJ = energyJ;
            _hitOutcome = evt.Impact.Outcome.ToString();
            _hitDriftIn = driftIn;
            _impactSeq++;

            if (evt.ProjectileId == _trackedProjectileId)
            {
                _trackedPosition = evt.Point;
            }

            _impactSummary =
                $"Hit {_hitTarget} @ {distYd:F1} yd | {evt.StateAtImpact.TimeS:F2}s | {fps:F0} fps | {energyFtLb:F0} ft-lb | {_hitOutcome}";

            if (isSteel)
            {
                _impactSummary += $" | X {driftIn:+0.0;-0.0;0.0} in";
                for (int i = 0; i < _targets.Length; i++)
                {
                    if (_targets[i].PlateRenderer != null && _targets[i].PlateRenderer.gameObject == evt.Collider.gameObject)
                    {
                        _targets[i].FlashTimer = 0.45f;
                        break;
                    }
                }
            }

            SpawnImpactMarker(evt.Point, isSteel);
            EmitTelemetry();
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
            dot.transform.localScale = Vector3.one * (isSteelHit ? 0.11f : 0.26f);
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
            _hasHit = false;
            _hitSteel = false;
            _impactSummary = "Range cleared.";
            EmitTelemetry();
        }

        private void EmitTelemetry()
        {
            LoadPreset cur = _presets[_selectedLoad];
            EffectiveShot eff = _emitter.ResolveCurrentShot();
            TelemetryPayload payload = new TelemetryPayload
            {
                loadIndex = _selectedLoad,
                loadLabel = cur.Label,
                firearmLabel = cur.FirearmLabel,
                dragModel = cur.Ammo.DragModel.ToString(),
                bc = cur.Ammo.BcImperial,
                weightGr = cur.Ammo.BulletWeightGr,
                mvFps = eff.MuzzleVelocityMps / BallisticMath.MetersPerFoot,
                barrelIn = eff.EffectiveBarrelIn,
                recoilNs = eff.Recoil.ImpulseNs,
                recoilJ = eff.Recoil.EnergyJ,
                audioTag = eff.AudioTag.ToString(),
                targetIndex = _selectedTargetIndex,
                isHighArc = _isHighArc,
                pitchDeg = _pitchDeg,
                yawDeg = _yawDeg,
                crosswindMph = _crosswindMph,
                highHotAir = _highHotAir,
                suppressor = _suppressor,
                muzzleBrake = _muzzleBrake,
                slowMo = _slowMo,
                cameraMode = (int)_cameraMode,
                shotSummary = _shotSummary,
                impactSummary = _impactSummary,
                hasHit = _hasHit,
                hitSteel = _hitSteel,
                hitTarget = _hitTarget,
                hitDistYd = _hitDistYd,
                hitTofS = _hitTofS,
                hitSpeedFps = _hitSpeedFps,
                hitEnergyFtLb = _hitEnergyFtLb,
                hitEnergyJ = _hitEnergyJ,
                hitOutcome = _hitOutcome,
                hitDriftIn = _hitDriftIn,
                impactSeq = _impactSeq
            };
            Downrange_OnTelemetry(JsonUtility.ToJson(payload));
        }

        private void Update()
        {
            if (_targets != null)
            {
                float dt = Time.unscaledDeltaTime;
                for (int i = 0; i < _targets.Length; i++)
                {
                    if (_targets[i].FlashTimer > 0f)
                    {
                        _targets[i].FlashTimer = Mathf.Max(0f, _targets[i].FlashTimer - dt);
                        float t = _targets[i].FlashTimer / 0.45f;
                        if (_targets[i].PlateRenderer != null)
                        {
                            _targets[i].PlateRenderer.material.color = Color.Lerp(_targets[i].BaseColor, Color.white, t);
                        }
                    }
                }
            }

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

            // Adapt vertical FOV cleanly on portrait mobile screens so steel targets & wind flag stay framed.
            float aspect = Screen.height > 0 ? (float)Screen.width / Screen.height : 1.77f;
            _cam.fieldOfView = aspect < 1.0f ? Mathf.Clamp(72f - (aspect - 0.5f) * 28f, 58f, 78f) : 54f;

            Vector3 desiredPos;
            Vector3 lookAt;

            switch (_cameraMode)
            {
                case CameraMode.SideArc:
                    float zFocus = _isHighArc ? 300f : Mathf.Max(60f, _targets[_selectedTargetIndex].Position.z * 0.55f);
                    float distOut = _isHighArc ? 440f : Mathf.Max(68f, _targets[_selectedTargetIndex].Position.z * 0.68f);
                    desiredPos = new Vector3(-distOut, _isHighArc ? 115f : 22f, zFocus);
                    lookAt = new Vector3(0f, _isHighArc ? 55f : 4f, zFocus);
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
    }
}
