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
    /// Features procedural 512x512 reactive bullseye targets that stamp real caliber-scaled bullet holes,
    /// a toggleable top-right Picture-in-Picture close-up target camera, 4 main camera views,
    /// and a responsive native HTML/CSS/JS control deck via SendMessage + DownrangeBridge.jslib.
    /// </summary>
    public class RangeSandboxController : MonoBehaviour
    {
        [Tooltip("Referenced so Unity WebGL retains the Sprites/Default shader for bullet trails and target faces.")]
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
            public float SizeM;
            public Vector3 Position;
            public GameObject BackerObject;
            public Renderer FrameRenderer;
            public Color FrameBaseColor;
            public Texture2D FaceTexture;
            public Color32[] FacePixels;
            public float FlashTimer;
            public int HitCount;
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
            public int targetYards;
            public bool isHighArc;
            public float pitchDeg;
            public float yawDeg;
            public float crosswindMph;
            public bool highHotAir;
            public bool suppressor;
            public bool muzzleBrake;
            public bool slowMo;
            public int cameraMode;
            public bool scopeEnabled;
            public bool scopeVisible;
            public float scopeLeftPct;
            public float scopeTopPct;
            public float scopeWidthPct;
            public float scopeHeightPct;
            public string shotSummary;
            public string impactSummary;
            public bool hasHit;
            public bool hitTargetBoard;
            public bool hitBullseye;
            public string hitTarget;
            public string hitRing;
            public double hitDistYd;
            public double hitTofS;
            public double hitSpeedFps;
            public double hitEnergyFtLb;
            public double hitEnergyJ;
            public string hitOutcome;
            public double hitDriftIn;
            public double hitRadiusIn;
            public int impactSeq;
        }

        private const int TargetTexSize = 512;
        private const int MaxImpactMarkers = 40;
        private const int MaxTrails = 48;
        private const int TrailLayer = 2; // Built-in "Ignore Raycast" layer — hidden from Scope Cam so trails never clip its lens

        private struct ImpactFlash
        {
            public GameObject Go;
            public Material Mat;
            public float Age;
            public float Duration;
            public float BaseScale;
        }

        private BallisticWorld _world;
        private FirearmEmitter _emitter;
        private Camera _cam;
        private Camera _scopeCam;
        private Transform _windFlagPivot;
        private Material _trailMaterial;
        private Shader _unlitSpriteShader;
        private Color32[] _cleanBullseyeTemplate;
        private Texture2D _flashTexture;

        private readonly List<LoadPreset> _presets = new List<LoadPreset>(13);
        private TargetStation[] _targets;

        private int _selectedLoad;
        private int _selectedTargetIndex = 1; // 100 yd bullseye default
        private bool _isHighArc;
        private CameraMode _cameraMode = CameraMode.Bench;
        private bool _scopeEnabled = true;

        private bool _highHotAir;
        private float _crosswindMph;
        private bool _suppressor;
        private bool _muzzleBrake;
        private bool _slowMo;
        private float _pitchDeg;
        private float _yawDeg;

        private readonly Dictionary<int, LineRenderer> _trails = new Dictionary<int, LineRenderer>();
        private readonly Dictionary<int, List<Vector3>> _trailPoints = new Dictionary<int, List<Vector3>>();
        private readonly Dictionary<int, double> _projectileDiametersM = new Dictionary<int, double>();
        private readonly Queue<GameObject> _impactMarkers = new Queue<GameObject>();
        private readonly Queue<int> _trailOrder = new Queue<int>();
        private readonly List<ImpactFlash> _impactFlashes = new List<ImpactFlash>(16);

        private int _trackedProjectileId = -1;
        private Vector3 _trackedPosition = new Vector3(0f, 1.524f, 0f);
        private bool _hasTrackedProjectile;

        private int _lastScreenW = -1;
        private int _lastScreenH = -1;
        private float _scopeLeftPct;
        private float _scopeTopPct;
        private float _scopeWidthPct;
        private float _scopeHeightPct;

        private string _shotSummary = "Zeroed on 100 yd bullseye. Tap FIRE to punch holes on target.";
        private string _impactSummary = "Watch hits live in the top-right target scope.";
        private bool _hasHit;
        private bool _hitTargetBoard;
        private bool _hitBullseye;
        private string _hitTarget = "";
        private string _hitRing = "";
        private double _hitDistYd;
        private double _hitTofS;
        private double _hitSpeedFps;
        private double _hitEnergyFtLb;
        private double _hitEnergyJ;
        private string _hitOutcome = "";
        private double _hitDriftIn;
        private double _hitRadiusIn;
        private int _impactSeq;

        private static readonly Color GoldSupersonic = new Color(0.95f, 0.78f, 0.28f, 1f);
        private static readonly Color CyanSubsonic = new Color(0.40f, 0.82f, 0.98f, 0.85f);

        private void Start()
        {
            BuildPresets();
            _cleanBullseyeTemplate = GenerateBullseyeTemplate(TargetTexSize);
            _flashTexture = GenerateImpactFlashTexture(64);
            BuildProceduralRange();
            SetupSimulation();
            UpdateScopeCamera(forceEmit: false);
            SelectLoad(6, autoZero: true); // .223 Rem 55 gr FMJ zeroed on 100 yd bullseye
        }

        private void OnDestroy()
        {
            if (_targets != null)
            {
                for (int i = 0; i < _targets.Length; i++)
                {
                    if (_targets[i].FaceTexture != null) Destroy(_targets[i].FaceTexture);
                }
            }
            if (_flashTexture != null) Destroy(_flashTexture);
            ClearImpactFlashes();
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
                UpdateScopeCamera(forceEmit: false);
                EmitTelemetry();
            }
        }

        public void JsSetScopeEnabled(string flagStr)
        {
            _scopeEnabled = ParseBool(flagStr);
            UpdateScopeCamera(forceEmit: false);
            EmitTelemetry();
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

        // ===== Catalog =====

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

        // ===== Procedural Bullseye Texture & Reactive Bullet Hole Stamping =====

        private static Color32[] GenerateBullseyeTemplate(int size)
        {
            Color32[] pixels = new Color32[size * size];
            Color32 paper = new Color32(244, 240, 230, 255);
            Color32 gridLine = new Color32(204, 198, 184, 255);
            Color32 crossHair = new Color32(148, 144, 134, 255);
            Color32 darkBorder = new Color32(34, 41, 56, 255);
            Color32 ringBlack = new Color32(24, 30, 42, 255);
            Color32 ringBlackOuter = new Color32(34, 42, 58, 255);
            Color32 bullOrange = new Color32(236, 68, 26, 255);
            Color32 whiteLine = new Color32(246, 244, 238, 255);
            Color32 darkRingLine = new Color32(42, 48, 60, 255);

            float half = size * 0.5f;
            int gridStep = size / 8;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    // Outer dark cardboard border
                    if (x < 6 || x >= size - 6 || y < 6 || y >= size - 6)
                    {
                        pixels[y * size + x] = darkBorder;
                        continue;
                    }

                    float dx = (x + 0.5f - half) / half;
                    float dy = (y + 0.5f - half) / half;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);

                    Color32 col = paper;

                    // Subtle sight-in 8x8 grid on outer paper
                    if ((x % gridStep == 0) || (y % gridStep == 0))
                    {
                        col = gridLine;
                    }
                    if (Mathf.Abs(x - half) < 1.2f || Mathf.Abs(y - half) < 1.2f)
                    {
                        col = crossHair;
                    }

                    // Concentric scoring rings
                    if (r <= 0.025f)
                    {
                        col = whiteLine; // X center pin
                    }
                    else if (r <= 0.13f)
                    {
                        col = bullOrange; // 10-ring bullseye
                    }
                    else if (r <= 0.145f)
                    {
                        col = whiteLine;
                    }
                    else if (r <= 0.28f)
                    {
                        col = ringBlack; // 9-ring
                    }
                    else if (r <= 0.292f)
                    {
                        col = whiteLine;
                    }
                    else if (r <= 0.44f)
                    {
                        col = ringBlackOuter; // 8-ring
                    }
                    else if (Mathf.Abs(r - 0.59f) <= 0.008f || Mathf.Abs(r - 0.74f) <= 0.008f || Mathf.Abs(r - 0.88f) <= 0.010f)
                    {
                        col = darkRingLine; // 7, 6, 5 outer scoring rings
                    }

                    // Crisp subtle cross ticks through the black rings so center aligns visually
                    if (r > 0.15f && r < 0.43f && (Mathf.Abs(x - half) < 0.9f || Mathf.Abs(y - half) < 0.9f))
                    {
                        col = new Color32(95, 104, 120, 255);
                    }

                    pixels[y * size + x] = col;
                }
            }
            return pixels;
        }

        private static Texture2D GenerateImpactFlashTexture(int size)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            Color32[] pix = new Color32[size * size];
            float half = size * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f - half) / half;
                    float dy = (y + 0.5f - half) / half;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float ring = Mathf.Exp(-Mathf.Pow((r - 0.58f) / 0.16f, 2f));
                    float core = Mathf.Clamp01(1f - r / 0.45f);
                    float alpha = Mathf.Clamp01(Mathf.Max(ring * 0.95f, core * 0.65f)) * (r <= 1f ? 1f : 0f);
                    pix[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(alpha * 255f));
                }
            }
            tex.SetPixels32(pix);
            tex.Apply(false);
            return tex;
        }

        private void ResetTargetTexture(ref TargetStation station)
        {
            if (station.FaceTexture == null || station.FacePixels == null) return;
            Array.Copy(_cleanBullseyeTemplate, station.FacePixels, _cleanBullseyeTemplate.Length);
            station.FaceTexture.SetPixels32(station.FacePixels);
            station.FaceTexture.Apply(false);
            station.HitCount = 0;
        }

        private static string StampBulletHole(ref TargetStation station, Vector3 worldHit, double bulletDiameterM, out bool isBullseye, out double radiusInches)
        {
            float localX = (worldHit.x - station.Position.x) / station.SizeM;
            float localY = (worldHit.y - station.Position.y) / station.SizeM;
            float u = Mathf.Clamp01(localX + 0.5f);
            float v = Mathf.Clamp01(localY + 0.5f);

            float dxM = worldHit.x - station.Position.x;
            float dyM = worldHit.y - station.Position.y;
            double distM = Math.Sqrt(dxM * dxM + dyM * dyM);
            radiusInches = distM / BallisticMath.MetersPerInch;

            float rNorm = Mathf.Sqrt(localX * localX + localY * localY) * 2.0f; // 0 at center, 1 at edge
            isBullseye = rNorm <= 0.145f;
            string ringLabel = rNorm <= 0.145f ? "BULLSEYE"
                : (rNorm <= 0.292f ? "9-Ring"
                : (rNorm <= 0.44f ? "8-Ring"
                : (rNorm <= 0.59f ? "7-Ring"
                : (rNorm <= 0.74f ? "6-Ring" : "Outer"))));

            if (station.FaceTexture == null || station.FacePixels == null) return ringLabel;

            int cx = Mathf.RoundToInt(u * (TargetTexSize - 1));
            int cy = Mathf.RoundToInt(v * (TargetTexSize - 1));

            // Real caliber-scaled radius with a readable floor so small calibers at 300–500 yd pop clearly in Scope Cam
            float physicalRadiusPx = (float)((bulletDiameterM * 0.5 / station.SizeM) * TargetTexSize);
            float holeR = Mathf.Clamp(physicalRadiusPx * 1.35f, 6.5f, 22f);
            float rimR = holeR * 1.25f;
            float haloR = holeR * 1.95f;

            int bound = Mathf.CeilToInt(haloR + 3f);
            int minX = Math.Max(1, cx - bound);
            int maxX = Math.Min(TargetTexSize - 2, cx + bound);
            int minY = Math.Max(1, cy - bound);
            int maxY = Math.Min(TargetTexSize - 2, cy + bound);

            Color32 holeCore = new Color32(10, 12, 16, 255);
            Color32 scorchRim = new Color32(46, 48, 52, 255);
            Color32 reactiveHalo = new Color32(218, 250, 70, 255); // Shoot-N-C style high-vis reactive splatter ring

            for (int y = minY; y <= maxY; y++)
            {
                int dy = y - cy;
                for (int x = minX; x <= maxX; x++)
                {
                    int dx = x - cx;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    // Subtle deterministic edge roughness so bullet holes look authentically punched
                    int h = ((x * 73856093) ^ (y * 19349663) ^ (station.HitCount * 83492791)) & 255;
                    float jitter = ((h / 255f) - 0.5f) * 1.8f;
                    float d = dist + jitter;

                    int idx = y * TargetTexSize + x;
                    if (d <= holeR)
                    {
                        station.FacePixels[idx] = holeCore;
                    }
                    else if (d <= rimR)
                    {
                        station.FacePixels[idx] = scorchRim;
                    }
                    else if (d <= haloR)
                    {
                        // Do not overwrite an existing black hole core from an overlapping tight group!
                        Color32 existing = station.FacePixels[idx];
                        if (existing.r > 22 || existing.g > 24 || existing.b > 28)
                        {
                            station.FacePixels[idx] = reactiveHalo;
                        }
                    }
                }
            }

            station.HitCount++;
            station.FaceTexture.SetPixels32(station.FacePixels);
            station.FaceTexture.Apply(false);
            return ringLabel;
        }

        // ===== Procedural Range & Spotting Scope Camera =====

        private void BuildProceduralRange()
        {
            _unlitSpriteShader = TrailShaderKeepAlive != null && TrailShaderKeepAlive.shader != null
                ? TrailShaderKeepAlive.shader
                : Shader.Find("Sprites/Default");
            if (_unlitSpriteShader == null) _unlitSpriteShader = Shader.Find("Unlit/Color");

            _trailMaterial = new Material(_unlitSpriteShader);

            // Heavy stop-surface specs so rifle rounds never punch through range targets/berms or skip-ricochet into the void.
            SurfaceSpec targetBackerStop = new SurfaceSpec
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

            // Solid side berms
            GameObject leftBerm = CreateRangeBox("SideBermLeft", new Vector3(-22f, 6.0f, 260f), new Vector3(12f, 12f, 540f), new Color(0.31f, 0.26f, 0.20f), withCollider: true);
            AttachCustomSurface(leftBerm, earthBackstop);
            GameObject rightBerm = CreateRangeBox("SideBermRight", new Vector3(22f, 6.0f, 260f), new Vector3(12f, 12f, 540f), new Color(0.31f, 0.26f, 0.20f), withCollider: true);
            AttachCustomSurface(rightBerm, earthBackstop);

            // Tall backstop berm at 550 yd (~503 m)
            GameObject berm = CreateRangeBox("BackstopBerm", new Vector3(0f, 20f, 515f), new Vector3(110f, 40f, 24f), new Color(0.38f, 0.30f, 0.22f));
            AttachCustomSurface(berm, earthBackstop);

            // Shooting bench
            CreateRangeBox("ShootingBench", new Vector3(0f, 0.55f, 0.4f), new Vector3(1.6f, 1.1f, 1.2f), new Color(0.26f, 0.22f, 0.18f), withCollider: false);

            // White yardage lane strips
            int[] stripYards = { 25, 50, 100, 200, 300, 500 };
            for (int i = 0; i < stripYards.Length; i++)
            {
                float z = stripYards[i] * (float)BallisticMath.MetersPerYard;
                CreateRangeBox($"YardStrip_{stripYards[i]}yd", new Vector3(0f, 0.025f, z), new Vector3(14f, 0.015f, 0.25f), new Color(0.78f, 0.78f, 0.74f), withCollider: false);
            }

            // Reactive Bullseye target stations at 25, 100, 300, and 500 yd
            int[] targetYards = { 25, 100, 300, 500 };
            float[] targetXs = { -2.0f, 0.0f, 3.0f, -3.4f };
            float[] targetSizes = { 0.52f, 0.62f, 0.96f, 1.32f };
            Color frameColor = new Color(0.24f, 0.20f, 0.16f);

            _targets = new TargetStation[targetYards.Length];
            for (int i = 0; i < targetYards.Length; i++)
            {
                float z = targetYards[i] * (float)BallisticMath.MetersPerYard;
                float x = targetXs[i];
                float sz = targetSizes[i];
                Vector3 pos = new Vector3(x, 1.524f, z);

                // Solid target backer board (owns BoxCollider + stop surface)
                GameObject backer = CreateRangeBox($"Target_{targetYards[i]}yd", pos, new Vector3(sz + 0.06f, sz + 0.06f, 0.10f), frameColor, withCollider: true);
                AttachCustomSurface(backer, targetBackerStop);

                // Front Quad displaying the 512x512 procedural bullseye texture (faces -Z toward shooter & scope cam)
                Texture2D tex = new Texture2D(TargetTexSize, TargetTexSize, TextureFormat.RGBA32, false);
                tex.wrapMode = TextureWrapMode.Clamp;
                tex.filterMode = FilterMode.Bilinear;
                tex.anisoLevel = 4;
                Color32[] pix = new Color32[TargetTexSize * TargetTexSize];

                GameObject face = GameObject.CreatePrimitive(PrimitiveType.Quad);
                face.name = $"BullseyeFace_{targetYards[i]}yd";
                Collider faceCol = face.GetComponent<Collider>();
                if (faceCol != null) Destroy(faceCol);
                face.transform.position = new Vector3(pos.x, pos.y, pos.z - 0.056f);
                face.transform.rotation = Quaternion.identity;
                face.transform.localScale = new Vector3(sz, sz, 1f);
                Renderer faceRenderer = face.GetComponent<Renderer>();
                Material faceMat = new Material(_unlitSpriteShader);
                faceMat.mainTexture = tex;
                faceRenderer.material = faceMat;

                // Dual wooden/steel upright target posts
                float postOffset = sz * 0.42f;
                CreateRangeBox($"PostL_{targetYards[i]}yd", new Vector3(x - postOffset, 0.76f, z + 0.06f), new Vector3(0.06f, 1.52f, 0.06f), new Color(0.20f, 0.18f, 0.16f), withCollider: false);
                CreateRangeBox($"PostR_{targetYards[i]}yd", new Vector3(x + postOffset, 0.76f, z + 0.06f), new Vector3(0.06f, 1.52f, 0.06f), new Color(0.20f, 0.18f, 0.16f), withCollider: false);

                _targets[i] = new TargetStation
                {
                    Yards = targetYards[i],
                    SizeM = sz,
                    Position = pos,
                    BackerObject = backer,
                    FrameRenderer = backer.GetComponent<Renderer>(),
                    FrameBaseColor = frameColor,
                    FaceTexture = tex,
                    FacePixels = pix,
                    FlashTimer = 0f,
                    HitCount = 0
                };
                ResetTargetTexture(ref _targets[i]);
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
            _cam.depth = 0;
            _cam.clearFlags = CameraClearFlags.SolidColor;
            _cam.backgroundColor = new Color(0.10f, 0.16f, 0.25f);
            _cam.farClipPlane = 4500f;
            _cam.nearClipPlane = 0.15f;

            // Create top-right Picture-in-Picture Target Spotting Scope Camera
            GameObject scopeGo = new GameObject("TargetScopeCamera");
            _scopeCam = scopeGo.AddComponent<Camera>();
            _scopeCam.depth = 10;
            _scopeCam.clearFlags = CameraClearFlags.SolidColor;
            _scopeCam.backgroundColor = new Color(0.07f, 0.10f, 0.16f);
            _scopeCam.cullingMask = ~(1 << TrailLayer);
            _scopeCam.fieldOfView = 38f;
            _scopeCam.nearClipPlane = 0.05f;
            _scopeCam.farClipPlane = 40f;

            // Ensure all procedurally created static BoxColliders are registered in PhysX broadphase immediately.
            Physics.SyncTransforms();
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
            BoxCollider box = go.GetComponent<BoxCollider>();
            if (!withCollider)
            {
                if (box != null) Destroy(box);
            }
            else if (box == null)
            {
                go.AddComponent<BoxCollider>();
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
            UpdateScopeCamera(forceEmit: false);
            _shotSummary = $"Zeroed {_presets[_selectedLoad].Label} on {target.Yards} yd bullseye ({_pitchDeg:F2}° elev).";
            EmitTelemetry();
        }

        private void SetHighAngleSafetyArc()
        {
            _yawDeg = 0f;
            _pitchDeg = 33f;
            _isHighArc = true;
            _cameraMode = CameraMode.SideArc;
            ApplyRuntimeConfig();
            UpdateScopeCamera(forceEmit: false);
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
                    int id = _world.SpawnProjectile(in fullShot, in st, shotSeed ^ (ulong)(p + 1));
                    if (id >= 0)
                    {
                        _projectileDiametersM[id] = fullShot.BulletDiameterM;
                        lastId = id;
                    }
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
                    _projectileDiametersM.Remove(oldId);
                }

                GameObject go = new GameObject($"Trail_{id}");
                go.layer = TrailLayer;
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

            TargetStation sel = _targets[_selectedTargetIndex];
            double driftIn = (evt.Point.x - sel.Position.x) / BallisticMath.MetersPerInch;

            int hitTargetIdx = -1;
            if (evt.Collider != null)
            {
                for (int i = 0; i < _targets.Length; i++)
                {
                    if (_targets[i].BackerObject == evt.Collider.gameObject)
                    {
                        hitTargetIdx = i;
                        break;
                    }
                }
            }

            bool isTargetBoard = hitTargetIdx >= 0;
            bool isBullseye = false;
            double radiusIn = 0.0;
            string ringLabel = "";

            if (isTargetBoard)
            {
                double diaM = _projectileDiametersM.TryGetValue(evt.ProjectileId, out double d)
                    ? d
                    : _presets[_selectedLoad].Ammo.BulletDiameterIn * BallisticMath.MetersPerInch;
                ringLabel = StampBulletHole(ref _targets[hitTargetIdx], evt.Point, diaM, out isBullseye, out radiusIn);
                _targets[hitTargetIdx].FlashTimer = 0.4f;
                SpawnTargetHitFlash(_targets[hitTargetIdx], evt.Point, isBullseye);
                driftIn = (evt.Point.x - _targets[hitTargetIdx].Position.x) / BallisticMath.MetersPerInch;
            }
            else
            {
                SpawnMissMarker(evt.Point);
            }

            _hasHit = true;
            _hitTargetBoard = isTargetBoard;
            _hitBullseye = isBullseye;
            _hitTarget = isTargetBoard ? $"{_targets[hitTargetIdx].Yards} yd Target" : (evt.Collider != null ? evt.Collider.name : "Range");
            _hitRing = ringLabel;
            _hitDistYd = distYd;
            _hitTofS = evt.StateAtImpact.TimeS;
            _hitSpeedFps = fps;
            _hitEnergyFtLb = energyFtLb;
            _hitEnergyJ = energyJ;
            _hitOutcome = evt.Impact.Outcome.ToString();
            _hitDriftIn = driftIn;
            _hitRadiusIn = radiusIn;
            _impactSeq++;

            if (evt.ProjectileId == _trackedProjectileId)
            {
                _trackedPosition = evt.Point;
            }

            _impactSummary = isTargetBoard
                ? $"{ringLabel} on {_hitTarget} ({radiusIn:F1}\" from center) | {evt.StateAtImpact.TimeS:F2}s | {fps:F0} fps"
                : $"Hit {_hitTarget} @ {distYd:F1} yd | {evt.StateAtImpact.TimeS:F2}s | {fps:F0} fps | {_hitOutcome}";

            EmitTelemetry();
        }

        private void SpawnTargetHitFlash(TargetStation station, Vector3 worldHit, bool isBullseye)
        {
            GameObject flash = GameObject.CreatePrimitive(PrimitiveType.Quad);
            flash.name = "TargetHitFlash";
            Collider col = flash.GetComponent<Collider>();
            if (col != null) Destroy(col);
            float faceZ = station.Position.z - 0.068f;
            float half = station.SizeM * 0.48f;
            float clampedX = Mathf.Clamp(worldHit.x, station.Position.x - half, station.Position.x + half);
            float clampedY = Mathf.Clamp(worldHit.y, station.Position.y - half, station.Position.y + half);
            flash.transform.position = new Vector3(clampedX, clampedY, faceZ);
            flash.transform.rotation = Quaternion.identity;

            float baseScale = Mathf.Clamp(station.SizeM * (isBullseye ? 0.16f : 0.11f), 0.055f, 0.22f);
            flash.transform.localScale = new Vector3(baseScale, baseScale, 1f);

            Material mat = new Material(_unlitSpriteShader);
            mat.mainTexture = _flashTexture;
            mat.color = isBullseye ? new Color(1.0f, 0.94f, 0.45f, 0.95f) : new Color(0.92f, 1.0f, 0.42f, 0.85f);
            Renderer r = flash.GetComponent<Renderer>();
            if (r != null) r.material = mat;

            _impactFlashes.Add(new ImpactFlash
            {
                Go = flash,
                Mat = mat,
                Age = 0f,
                Duration = 0.24f,
                BaseScale = baseScale
            });
        }

        private void ClearImpactFlashes()
        {
            for (int i = 0; i < _impactFlashes.Count; i++)
            {
                if (_impactFlashes[i].Go != null) Destroy(_impactFlashes[i].Go);
                if (_impactFlashes[i].Mat != null) Destroy(_impactFlashes[i].Mat);
            }
            _impactFlashes.Clear();
        }

        private void SpawnMissMarker(Vector3 point)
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
            dot.transform.localScale = Vector3.one * 0.24f;
            Renderer r = dot.GetComponent<Renderer>();
            if (r != null)
            {
                r.material.color = new Color(0.45f, 0.85f, 1.0f);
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
            _projectileDiametersM.Clear();

            while (_impactMarkers.Count > 0)
            {
                GameObject m = _impactMarkers.Dequeue();
                if (m != null) Destroy(m);
            }
            ClearImpactFlashes();

            // Patch every bullseye target clean again!
            if (_targets != null)
            {
                for (int i = 0; i < _targets.Length; i++)
                {
                    ResetTargetTexture(ref _targets[i]);
                }
            }

            _hasTrackedProjectile = false;
            _hasHit = false;
            _hitTargetBoard = false;
            _hitBullseye = false;
            _hitRing = "";
            _impactSummary = "Range & targets cleared.";
            EmitTelemetry();
        }

        private bool IsScopeActuallyVisible()
        {
            return _scopeEnabled && _cameraMode != CameraMode.TargetSpotter && !_isHighArc;
        }

        private void UpdateScopeCamera(bool forceEmit)
        {
            if (_scopeCam == null || _targets == null || _targets.Length == 0) return;

            bool visible = IsScopeActuallyVisible();
            _scopeCam.enabled = visible;

            int sw = Mathf.Max(1, Screen.width);
            int sh = Mathf.Max(1, Screen.height);
            bool sizeChanged = (sw != _lastScreenW || sh != _lastScreenH);
            _lastScreenW = sw;
            _lastScreenH = sh;

            // Compute a crisp square PiP viewport in the top-right corner of the canvas
            float marginPx = Mathf.Clamp(Mathf.Min(sw, sh) * 0.028f, 8f, 16f);
            float boxPx = Mathf.Min(sw * 0.38f, sh * 0.44f);
            boxPx = Mathf.Clamp(boxPx, 96f, 260f);

            float wNorm = boxPx / sw;
            float hNorm = boxPx / sh;
            float xNorm = 1f - wNorm - (marginPx / sw);
            float yNorm = 1f - hNorm - (marginPx / sh); // Unity viewport Y=0 is bottom

            _scopeCam.rect = new Rect(xNorm, yNorm, wNorm, hNorm);

            _scopeLeftPct = xNorm * 100f;
            _scopeTopPct = (1f - (yNorm + hNorm)) * 100f; // CSS top%
            _scopeWidthPct = wNorm * 100f;
            _scopeHeightPct = hNorm * 100f;

            // Frame the currently selected bullseye tightly edge-to-edge
            TargetStation target = _targets[_selectedTargetIndex];
            float camDist = (target.SizeM * 0.62f) / Mathf.Tan(_scopeCam.fieldOfView * 0.5f * Mathf.Deg2Rad);
            Vector3 faceCenter = new Vector3(target.Position.x, target.Position.y, target.Position.z - 0.056f);
            _scopeCam.transform.position = faceCenter + new Vector3(0f, 0f, -camDist);
            _scopeCam.transform.rotation = Quaternion.LookRotation(Vector3.forward, Vector3.up);

            if (forceEmit && sizeChanged)
            {
                EmitTelemetry();
            }
        }

        private void EmitTelemetry()
        {
            LoadPreset cur = _presets[_selectedLoad];
            EffectiveShot eff = _emitter.ResolveCurrentShot();
            TargetStation selTarget = _targets[_selectedTargetIndex];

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
                targetYards = selTarget.Yards,
                isHighArc = _isHighArc,
                pitchDeg = _pitchDeg,
                yawDeg = _yawDeg,
                crosswindMph = _crosswindMph,
                highHotAir = _highHotAir,
                suppressor = _suppressor,
                muzzleBrake = _muzzleBrake,
                slowMo = _slowMo,
                cameraMode = (int)_cameraMode,
                scopeEnabled = _scopeEnabled,
                scopeVisible = IsScopeActuallyVisible(),
                scopeLeftPct = _scopeLeftPct,
                scopeTopPct = _scopeTopPct,
                scopeWidthPct = _scopeWidthPct,
                scopeHeightPct = _scopeHeightPct,
                shotSummary = _shotSummary,
                impactSummary = _impactSummary,
                hasHit = _hasHit,
                hitTargetBoard = _hitTargetBoard,
                hitBullseye = _hitBullseye,
                hitTarget = _hitTarget,
                hitRing = _hitRing,
                hitDistYd = _hitDistYd,
                hitTofS = _hitTofS,
                hitSpeedFps = _hitSpeedFps,
                hitEnergyFtLb = _hitEnergyFtLb,
                hitEnergyJ = _hitEnergyJ,
                hitOutcome = _hitOutcome,
                hitDriftIn = _hitDriftIn,
                hitRadiusIn = _hitRadiusIn,
                impactSeq = _impactSeq
            };
            Downrange_OnTelemetry(JsonUtility.ToJson(payload));
        }

        private void Update()
        {
            // Subtle frame flash on target board hit
            if (_targets != null)
            {
                float dt = Time.unscaledDeltaTime;
                for (int i = 0; i < _targets.Length; i++)
                {
                    if (_targets[i].FlashTimer > 0f)
                    {
                        _targets[i].FlashTimer = Mathf.Max(0f, _targets[i].FlashTimer - dt);
                        float t = _targets[i].FlashTimer / 0.4f;
                        if (_targets[i].FrameRenderer != null)
                        {
                            _targets[i].FrameRenderer.material.color = Color.Lerp(_targets[i].FrameBaseColor, new Color(0.98f, 0.85f, 0.30f), t);
                        }
                    }
                }
            }

            // Animate and retire target hit flashes so impacts pop cleanly in the Scope Cam
            if (_impactFlashes.Count > 0)
            {
                float dt = Time.unscaledDeltaTime;
                for (int i = _impactFlashes.Count - 1; i >= 0; i--)
                {
                    ImpactFlash fl = _impactFlashes[i];
                    fl.Age += dt;
                    if (fl.Age >= fl.Duration || fl.Go == null)
                    {
                        if (fl.Go != null) Destroy(fl.Go);
                        if (fl.Mat != null) Destroy(fl.Mat);
                        _impactFlashes.RemoveAt(i);
                        continue;
                    }
                    float u = fl.Age / fl.Duration;
                    float scale = fl.BaseScale * (0.65f + u * 1.15f);
                    fl.Go.transform.localScale = new Vector3(scale, scale, 1f);
                    if (fl.Mat != null)
                    {
                        Color c = fl.Mat.color;
                        c.a = (1f - u) * (1f - u);
                        fl.Mat.color = c;
                    }
                    _impactFlashes[i] = fl;
                }
            }

            if (_windFlagPivot != null && _crosswindMph > 0.5f)
            {
                float baseBend = Mathf.Clamp(_crosswindMph * 3.2f, 0f, 82f);
                float flutter = Mathf.Sin(Time.unscaledTime * (4f + _crosswindMph * 0.4f)) * Mathf.Min(6f, _crosswindMph * 0.35f);
                _windFlagPivot.localRotation = Quaternion.Euler(0f, 0f, baseBend + flutter);
            }

            UpdateCamera();
            UpdateScopeCamera(forceEmit: true);
        }

        private void UpdateCamera()
        {
            if (_cam == null) return;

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
                    TargetStation st = _targets[_selectedTargetIndex];
                    Vector3 tp = st.Position;
                    float spotDist = Mathf.Max(1.8f, st.SizeM * 2.5f);
                    desiredPos = new Vector3(tp.x + st.SizeM * 0.35f, tp.y + 0.15f, tp.z - spotDist);
                    lookAt = tp;
                    break;

                case CameraMode.FollowShot:
                    if (_hasTrackedProjectile)
                    {
                        desiredPos = _trackedPosition + new Vector3(-2.6f, 1.4f, -6.2f);
                        lookAt = _trackedPosition + new Vector3(0f, 0f, 4f);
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
