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
    /// Features:
    /// - 512x512 procedural reactive bullseye targets stamping per-load color-coded, caliber-scaled bullet holes
    /// - Live per-load group stats (Extreme Spread in inches & MOA, Mean Point of Impact) + Hold Zero mode
    /// - Toggleable over-penetration safety barriers (Drywall, 4" Pine Wood, AR500 Armor) 5 yd ahead of target
    /// - Toggleable top-right Picture-in-Picture close-up target camera + 4 main camera views
    /// </summary>
    public class RangeSandboxController : MonoBehaviour
    {
        [Tooltip("Referenced so Unity WebGL retains the Sprites/Default shader for bullet trails and target faces.")]
        public Material TrailShaderKeepAlive;

#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")]
        private static extern void Downrange_OnTelemetry(string json);
        [DllImport("__Internal")]
        private static extern float Downrange_GetCanvasDpr();
#else
        private static void Downrange_OnTelemetry(string json) { }
        private static float Downrange_GetCanvasDpr() => 1.0f;
#endif

        private enum CameraMode
        {
            Bench = 0,
            SideArc = 1,
            TargetSpotter = 2,
            FollowShot = 3
        }

        private enum BarrierMode
        {
            None = 0,
            Drywall = 1,
            PineWood = 2,
            Ar500Armor = 3
        }

        private struct LoadPreset
        {
            public string Label;
            public string ShortLabel;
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
            public Transform VisualPivot;
            public Renderer FrameRenderer;
            public Color FrameBaseColor;
            public Texture2D FaceTexture;
            public Color32[] HolePixels;
            public Color32[] FacePixels;
            public float FlashTimer;
            public float ShudderTimer;
            public int HitCount;
        }

        private struct ImpactFlash
        {
            public GameObject Go;
            public Material Mat;
            public float Age;
            public float Duration;
            public float BaseScale;
        }

        private struct BarrierPassInfo
        {
            public string BarrierName;
            public double RetainedPct;
        }

        private readonly struct GroupSeriesKey : IEquatable<GroupSeriesKey>
        {
            public readonly int LoadIndex;
            public readonly int BarrierModeInt;
            public readonly int WindMph;
            public readonly bool HighHotAir;
            public readonly bool Suppressor;
            public readonly bool MuzzleBrake;

            public GroupSeriesKey(int loadIndex, int barrierModeInt, int windMph, bool highHotAir, bool suppressor, bool muzzleBrake)
            {
                LoadIndex = loadIndex;
                BarrierModeInt = barrierModeInt;
                WindMph = windMph;
                HighHotAir = highHotAir;
                Suppressor = suppressor;
                MuzzleBrake = muzzleBrake;
            }

            public bool Equals(GroupSeriesKey other) =>
                LoadIndex == other.LoadIndex &&
                BarrierModeInt == other.BarrierModeInt &&
                WindMph == other.WindMph &&
                HighHotAir == other.HighHotAir &&
                Suppressor == other.Suppressor &&
                MuzzleBrake == other.MuzzleBrake;

            public override bool Equals(object obj) => obj is GroupSeriesKey other && Equals(other);

            public override int GetHashCode()
            {
                unchecked
                {
                    int h = LoadIndex * 397 ^ BarrierModeInt;
                    h = (h * 397) ^ WindMph;
                    h = (h * 397) ^ (HighHotAir ? 1 : 0);
                    h = (h * 397) ^ (Suppressor ? 2 : 0);
                    h = (h * 397) ^ (MuzzleBrake ? 4 : 0);
                    return h;
                }
            }
        }

        private readonly struct TargetGroupKey : IEquatable<TargetGroupKey>
        {
            public readonly int TargetIndex;
            public readonly GroupSeriesKey Series;

            public TargetGroupKey(int targetIndex, GroupSeriesKey series)
            {
                TargetIndex = targetIndex;
                Series = series;
            }

            public bool Equals(TargetGroupKey other) => TargetIndex == other.TargetIndex && Series.Equals(other.Series);
            public override bool Equals(object obj) => obj is TargetGroupKey other && Equals(other);
            public override int GetHashCode() => unchecked((TargetIndex * 397) ^ Series.GetHashCode());
        }

        private struct TrailTrack
        {
            public LineRenderer Lr;
            public Vector3 LastCommitted;
            public int CommittedCount;
            public bool IsHighArc;
            public Color BaseColor;
            public bool TransonicCrossed;
        }

        private struct ActiveFlightInfo
        {
            public ProjectileState InitialState;
            public EffectiveShot Shot;
            public GroupSeriesKey Setup;
            public bool HadWind;
            public bool IsHighArc;
            public Vector3 LastPos;
            public double SimTimeS;
            public float NextVaporZ;
        }

        [Serializable]
        private struct GroupStatPayload
        {
            public int loadIndex;
            public string shortLabel;
            public string colorHex;
            public int count;
            public double spreadIn;
            public double spreadMoa;
            public double meanXIn;
            public double meanYIn;
        }

        [Serializable]
        private struct TelemetryPayload
        {
            public bool ready;
            public int loadIndex;
            public string loadLabel;
            public string firearmLabel;
            public string currentLoadColorHex;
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
            public bool holdZero;
            public int barrierMode;
            public string barrierName;
            public float pitchDeg;
            public float yawDeg;
            public float crosswindMph;
            public bool highHotAir;
            public bool suppressor;
            public bool muzzleBrake;
            public bool slowMo;
            public bool goldenHour;
            public bool groupRings;
            public int cameraMode;
            public bool scopeEnabled;
            public bool scopeVisible;
            public float scopeLeftPct;
            public float scopeTopPct;
            public float scopeWidthPct;
            public float scopeHeightPct;
            public string shotSummary;
            public string impactSummary;
            public bool inFlight;
            public bool timedOut;
            public double flightDistYd;
            public double flightAltFt;
            public double flightTofS;
            public bool hasHit;
            public bool hitTargetBoard;
            public bool hitBullseye;
            public bool hitBarrier;
            public string hitBarrierName;
            public bool piercedBarrier;
            public double barrierRetainedPct;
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
            public GroupStatPayload[] groups;
        }

        private const int TargetTexSize = 512;
        private const int BarrierTexSize = 256;
        private const int MaxImpactMarkers = 40;
        private const int MaxTrails = 48;
        private const int MaxTrailVertices = 240;
        private const int TrailLayer = 2; // Built-in "Ignore Raycast" layer — hidden from Scope Cam

        // High-contrast, colorblind-friendly string palette for side-by-side load comparison
        private static readonly Color32[] StringHaloColors =
        {
            new Color32(218, 250, 70, 255),  // Chartreuse / Neon Yellow
            new Color32(56, 189, 248, 255),  // Electric Cyan
            new Color32(244, 114, 182, 255), // Hot Magenta / Pink
            new Color32(251, 146, 60, 255)   // Vivid Tangerine
        };

        private static readonly string[] StringColorHexes =
        {
            "#dafa46",
            "#38bdf8",
            "#f472b6",
            "#fb923c"
        };

        private BallisticWorld _world;
        private FirearmEmitter _emitter;
        private ModificationProfile _supModProfile;
        private ModificationProfile _brakeModProfile;
        private ModificationProfile[] _modSingleSup;
        private ModificationProfile[] _modSingleBrake;
        private ModificationProfile[] _modBoth;
        private Camera _cam;
        private Camera _scopeCam;
        private Light _sunLight;
        private RangeProceduralArt _art;
        private RangeFirearmRig _firearmRig;
        private RangeVfxManager _vfx;
        private Material _trailMaterial;
        private Shader _unlitSpriteShader;
        private Color32[] _cleanBullseyeTemplate;
        private Texture2D _flashTexture;
        private bool _isReady;

        private Vector3 _camBasePos = new Vector3(0.28f, 1.84f, -1.90f);
        private Quaternion _camBaseRot = Quaternion.identity;
        private float _recoilPitch;
        private float _recoilKickZ;

        // Reusable Barrier Assembly (Drywall / Pine Wood / AR500 Armor)
        private GameObject _barrierRoot;
        private GameObject _barrierColliderObj;
        private BallisticSurface _barrierSurface;
        private Renderer _barrierFaceRenderer;
        private Texture2D _barrierTexture;
        private Color32[] _barrierPixels;
        private Color32[] _drywallTemplate;
        private Color32[] _woodTemplate;
        private Color32[] _armorTemplate;
        private float _barrierWidthM = 1.45f;
        private float _barrierHeightM = 1.80f;
        private int _barrierHitCount;

        private readonly List<LoadPreset> _presets = new List<LoadPreset>(13);
        private TargetStation[] _targets;

        private int _selectedLoad;
        private int _selectedTargetIndex = 1; // 100 yd bullseye default
        private bool _isHighArc;
        private bool _holdZero;
        private BarrierMode _barrierMode = BarrierMode.None;
        private CameraMode _cameraMode = CameraMode.Bench;
        private bool _scopeEnabled = true;

        private bool _highHotAir;
        private float _crosswindMph;
        private bool _suppressor;
        private bool _muzzleBrake;
        private bool _slowMo;
        private bool _goldenHour;
        private bool _groupRings = true;
        private float _pitchDeg;
        private float _yawDeg;

        private readonly Dictionary<int, TrailTrack> _trails = new Dictionary<int, TrailTrack>();
        private readonly Dictionary<int, ActiveFlightInfo> _activeFlights = new Dictionary<int, ActiveFlightInfo>();
        private readonly Dictionary<int, double> _projectileDiametersM = new Dictionary<int, double>();
        private readonly Dictionary<int, GroupSeriesKey> _projectileSetups = new Dictionary<int, GroupSeriesKey>();
        private readonly Dictionary<int, BarrierPassInfo> _projectileBarrierPasses = new Dictionary<int, BarrierPassInfo>();
        private readonly Dictionary<GroupSeriesKey, int> _setupColorSlots = new Dictionary<GroupSeriesKey, int>();
        private readonly Dictionary<TargetGroupKey, List<Vector2>> _targetGroups = new Dictionary<TargetGroupKey, List<Vector2>>();
        private readonly List<GroupSeriesKey> _firedSetupOrder = new List<GroupSeriesKey>(8);
        private readonly Queue<GameObject> _impactMarkers = new Queue<GameObject>();
        private readonly Queue<int> _trailOrder = new Queue<int>();
        private readonly List<ImpactFlash> _impactFlashes = new List<ImpactFlash>(16);

        private int _trackedProjectileId = -1;
        private Vector3 _trackedPosition = new Vector3(0f, 1.524f, 0f);
        private bool _hasTrackedProjectile;

        private int _lastScreenW = -1;
        private int _lastScreenH = -1;
        private float _jsCanvasDpr = 0f;
        private float _lastScopeDpr = -1f;
        private float _scopeLeftPct;
        private float _scopeTopPct;
        private float _scopeWidthPct;
        private float _scopeHeightPct;

        private string _shotSummary = "Zeroed on 100 yd bullseye. Tap FIRE to punch holes on target.";
        private string _impactSummary = "Switch loads without clearing to compare color-coded 5-shot spreads.";
        private bool _inFlight;
        private bool _timedOut;
        private double _flightDistYd;
        private double _flightAltFt;
        private double _flightTofS;
        private float _flightUiTimer;
        private bool _hasHit;
        private bool _hitTargetBoard;
        private bool _hitBullseye;
        private bool _hitBarrier;
        private string _hitBarrierName = "";
        private bool _piercedBarrier;
        private double _barrierRetainedPct;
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

        private void Awake()
        {
            if (_presets.Count == 0)
            {
                BuildPresets();
            }
        }

        private void Start()
        {
            if (_presets.Count == 0)
            {
                BuildPresets();
            }
            _cleanBullseyeTemplate = GenerateBullseyeTemplate(TargetTexSize);
            _drywallTemplate = GenerateBarrierTemplate(BarrierTexSize, BarrierMode.Drywall);
            _woodTemplate = GenerateBarrierTemplate(BarrierTexSize, BarrierMode.PineWood);
            _armorTemplate = GenerateBarrierTemplate(BarrierTexSize, BarrierMode.Ar500Armor);
            _flashTexture = GenerateImpactFlashTexture(64);
            BuildProceduralRange();
            SetupSimulation();
            UpdateScopeCamera(forceEmit: false);
            _isReady = true;
            SelectLoad(6, autoZero: true); // .223 Rem 55 gr FMJ zeroed on 100 yd bullseye + emits ready:true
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
            if (_barrierTexture != null) Destroy(_barrierTexture);
            if (_flashTexture != null) Destroy(_flashTexture);
            if (_supModProfile != null) Destroy(_supModProfile);
            if (_brakeModProfile != null) Destroy(_brakeModProfile);
            ClearImpactFlashes();
            _vfx?.Dispose();
            _firearmRig?.Dispose();
            _art?.Dispose();
        }

        // ===== Public JS SendMessage Entrypoints =====

        public void JsSelectLoad(string indexStr)
        {
            if (!_isReady) return;
            if (int.TryParse(indexStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out int idx))
            {
                SelectLoad(idx, autoZero: !_holdZero);
            }
        }

        public void JsZeroTarget(string targetIdxStr)
        {
            if (!_isReady) return;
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

        public void JsSetHoldZero(string flagStr)
        {
            if (!_isReady) return;
            _holdZero = ParseBool(flagStr);
            _shotSummary = _holdZero
                ? "Hold Zero ON: switching loads keeps current elevation so you can compare drop."
                : "Hold Zero OFF: switching loads auto-zeros onto your selected target.";
            EmitTelemetry();
        }

        public void JsSetBarrierMode(string modeIdxStr)
        {
            if (!_isReady) return;
            if (!int.TryParse(modeIdxStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out int m)) return;
            _barrierMode = (BarrierMode)Mathf.Clamp(m, 0, 3);
            if (_barrierMode != BarrierMode.None && _isHighArc)
            {
                ZeroToTarget(0); // Switch out of 33 deg arc to 25 yd so barrier is immediately visible
            }
            else
            {
                PositionAndResetBarrier();
                UpdateAllTrailsForCamera();
                EmitTelemetry();
            }
        }

        public void JsSetPitch(string degStr)
        {
            if (!_isReady) return;
            if (float.TryParse(degStr, NumberStyles.Float, CultureInfo.InvariantCulture, out float deg))
            {
                _pitchDeg = Mathf.Clamp(deg, -1.5f, 35f);
                _isHighArc = _pitchDeg >= 20f;
                ApplyRuntimeConfig();
                PositionAndResetBarrier();
                EmitTelemetry();
            }
        }

        public void JsSetYaw(string degStr)
        {
            if (!_isReady) return;
            if (float.TryParse(degStr, NumberStyles.Float, CultureInfo.InvariantCulture, out float deg))
            {
                _yawDeg = Mathf.Clamp(deg, -12f, 12f);
                ApplyRuntimeConfig();
                EmitTelemetry();
            }
        }

        public void JsSetCrosswind(string mphStr)
        {
            if (!_isReady) return;
            if (float.TryParse(mphStr, NumberStyles.Float, CultureInfo.InvariantCulture, out float mph))
            {
                _crosswindMph = Mathf.Clamp(Mathf.Round(mph), 0f, 25f);
                ApplyRuntimeConfig();
                EmitTelemetry();
            }
        }

        public void JsSetHighHotAir(string flagStr)
        {
            if (!_isReady) return;
            _highHotAir = ParseBool(flagStr);
            ApplyRuntimeConfig();
            EmitTelemetry();
        }

        public void JsSetSuppressor(string flagStr)
        {
            if (!_isReady) return;
            _suppressor = ParseBool(flagStr);
            ApplyRuntimeConfig();
            EmitTelemetry();
        }

        public void JsSetMuzzleBrake(string flagStr)
        {
            if (!_isReady) return;
            _muzzleBrake = ParseBool(flagStr);
            ApplyRuntimeConfig();
            EmitTelemetry();
        }

        public void JsSetSlowMo(string flagStr)
        {
            if (!_isReady) return;
            _slowMo = ParseBool(flagStr);
            ApplyRuntimeConfig();
            EmitTelemetry();
        }

        public void JsSetGoldenHour(string flagStr)
        {
            if (!_isReady) return;
            _goldenHour = ParseBool(flagStr);
            _art?.ApplyLightingPreset(_sunLight, _cam, _goldenHour);
            EmitTelemetry();
        }

        public void JsSetGroupRings(string flagStr)
        {
            if (!_isReady) return;
            _groupRings = ParseBool(flagStr);
            if (_targets != null)
            {
                for (int i = 0; i < _targets.Length; i++)
                {
                    RefreshTargetFaceWithGroupOverlays(i);
                }
            }
            EmitTelemetry();
        }

        public void JsSetCameraMode(string modeIdxStr)
        {
            if (!_isReady) return;
            if (int.TryParse(modeIdxStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out int m))
            {
                _cameraMode = (CameraMode)Mathf.Clamp(m, 0, 3);
                UpdateAllTrailsForCamera();
                UpdateScopeCamera(forceEmit: false);
                EmitTelemetry();
            }
        }

        public void JsSetCanvasDpr(string dprStr)
        {
            if (!_isReady) return;
            if (float.TryParse(dprStr, NumberStyles.Float, CultureInfo.InvariantCulture, out float dpr) && dpr > 0.25f)
            {
                _jsCanvasDpr = Mathf.Clamp(dpr, 0.5f, 4.0f);
                UpdateScopeCamera(forceEmit: true);
            }
        }

        public void JsSetScopeEnabled(string flagStr)
        {
            if (!_isReady) return;
            _scopeEnabled = ParseBool(flagStr);
            UpdateScopeCamera(forceEmit: false);
            EmitTelemetry();
        }

        public void JsFire(string countStr)
        {
            if (!_isReady) return;
            int count = 1;
            if (int.TryParse(countStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed))
            {
                count = Mathf.Clamp(parsed, 1, 10);
            }
            FireShots(count);
        }

        public void JsClear(string unused)
        {
            if (!_isReady) return;
            ClearRange();
        }

        private static bool ParseBool(string s) =>
            s == "1" || string.Equals(s, "true", StringComparison.OrdinalIgnoreCase);

        // ===== Per-Setup Color Assignment & Group Stats =====

        private GroupSeriesKey BuildCurrentSetupKey()
        {
            int barrierInt = _isHighArc ? 0 : (int)_barrierMode;
            return new GroupSeriesKey(
                _selectedLoad,
                barrierInt,
                Mathf.RoundToInt(_crosswindMph),
                _highHotAir,
                _suppressor,
                _muzzleBrake);
        }

        private string FormatSetupGroupLabel(GroupSeriesKey setup)
        {
            string baseLabel = setup.LoadIndex >= 0 && setup.LoadIndex < _presets.Count
                ? _presets[setup.LoadIndex].ShortLabel
                : "Load";
            List<string> tags = null;
            if (setup.BarrierModeInt == (int)BarrierMode.Drywall) (tags ??= new List<string>(3)).Add("Drywall");
            else if (setup.BarrierModeInt == (int)BarrierMode.PineWood) (tags ??= new List<string>(3)).Add("Wood");
            else if (setup.BarrierModeInt == (int)BarrierMode.Ar500Armor) (tags ??= new List<string>(3)).Add("AR500");

            if (setup.Suppressor && setup.MuzzleBrake) (tags ??= new List<string>(3)).Add("Sup+Brk");
            else if (setup.Suppressor) (tags ??= new List<string>(3)).Add("Sup");
            else if (setup.MuzzleBrake) (tags ??= new List<string>(3)).Add("Brake");

            if (setup.WindMph > 0) (tags ??= new List<string>(3)).Add($"{setup.WindMph}mph");
            if (setup.HighHotAir) (tags ??= new List<string>(3)).Add("5k ft");

            return tags == null ? baseLabel : $"{baseLabel} · {string.Join(" · ", tags)}";
        }

        private int GetOrAssignColorSlot(GroupSeriesKey setup)
        {
            if (!_setupColorSlots.TryGetValue(setup, out int slot))
            {
                slot = _firedSetupOrder.Count % StringHaloColors.Length;
                _setupColorSlots[setup] = slot;
                _firedSetupOrder.Add(setup);
            }
            return slot;
        }

        private string PeekCurrentSetupColorHex()
        {
            GroupSeriesKey setup = BuildCurrentSetupKey();
            if (_setupColorSlots.TryGetValue(setup, out int slot))
            {
                return StringColorHexes[slot];
            }
            int nextSlot = _firedSetupOrder.Count % StringHaloColors.Length;
            return StringColorHexes[nextSlot];
        }

        private void RecordTargetGroupHit(int targetIdx, GroupSeriesKey setup, float xIn, float yIn)
        {
            GetOrAssignColorSlot(setup);
            TargetGroupKey key = new TargetGroupKey(targetIdx, setup);
            if (!_targetGroups.TryGetValue(key, out List<Vector2> hits))
            {
                hits = new List<Vector2>(16);
                _targetGroups[key] = hits;
            }
            hits.Add(new Vector2(xIn, yIn));
        }

        private GroupStatPayload[] BuildSelectedTargetGroups()
        {
            if (_targets == null || _targets.Length == 0 || _firedSetupOrder.Count == 0)
            {
                return Array.Empty<GroupStatPayload>();
            }

            TargetStation target = _targets[_selectedTargetIndex];
            double inchesPerMoa = (target.Yards / 100.0) * 1.04719755;
            List<GroupStatPayload> list = new List<GroupStatPayload>(4);

            for (int i = 0; i < _firedSetupOrder.Count; i++)
            {
                GroupSeriesKey setup = _firedSetupOrder[i];
                TargetGroupKey key = new TargetGroupKey(_selectedTargetIndex, setup);
                if (!_targetGroups.TryGetValue(key, out List<Vector2> hits) || hits.Count == 0)
                {
                    continue;
                }

                double sumX = 0.0, sumY = 0.0;
                for (int h = 0; h < hits.Count; h++)
                {
                    sumX += hits[h].x;
                    sumY += hits[h].y;
                }
                double meanX = sumX / hits.Count;
                double meanY = sumY / hits.Count;

                double maxDistSq = 0.0;
                for (int a = 0; a < hits.Count; a++)
                {
                    for (int b = a + 1; b < hits.Count; b++)
                    {
                        double dx = hits[a].x - hits[b].x;
                        double dy = hits[a].y - hits[b].y;
                        double d2 = dx * dx + dy * dy;
                        if (d2 > maxDistSq) maxDistSq = d2;
                    }
                }
                double spreadIn = Math.Sqrt(maxDistSq);
                double spreadMoa = inchesPerMoa > 1e-6 ? spreadIn / inchesPerMoa : 0.0;
                int slot = _setupColorSlots.TryGetValue(setup, out int s) ? s : 0;

                list.Add(new GroupStatPayload
                {
                    loadIndex = setup.LoadIndex,
                    shortLabel = FormatSetupGroupLabel(setup),
                    colorHex = StringColorHexes[slot],
                    count = hits.Count,
                    spreadIn = spreadIn,
                    spreadMoa = spreadMoa,
                    meanXIn = meanX,
                    meanYIn = meanY
                });
            }

            return list.ToArray();
        }

        // ===== Catalog =====

        private void BuildPresets()
        {
            // BaseDispersionMoa & AmmoDispersionMoa are 1-axis angular standard deviations (sigma, MOA); avg 5-shot ES ~ 3.06 * sigma_eff
            AddPreset("9mm Luger 115 gr FMJ", "9mm 115gr", "4.0 in Compact Pistol",
                new FirearmSpec { BarrelLengthIn = 4.02, TwistRateIn = 9.84, MassKg = 0.67, SightHeightIn = 0.65, BaseDispersionMoa = 0.95 },
                new AmmoSpec { DragModel = DragModel.G1, BcImperial = 0.12, BulletWeightGr = 115, BulletDiameterIn = 0.355, MuzzleVelocityFps = 1180, MvSdFps = 18, TestBarrelIn = 4.0, VelocityPerInchFps = 35, PowderChargeGr = 4.5, GasVelocityMps = 1220, PelletCount = 1, AmmoDispersionMoa = 0.70 });

            AddPreset("9mm Luger 124 gr FMJ", "9mm 124gr", "4.5 in Duty Pistol",
                new FirearmSpec { BarrelLengthIn = 4.49, TwistRateIn = 9.84, MassKg = 0.71, SightHeightIn = 0.65, BaseDispersionMoa = 0.85 },
                new AmmoSpec { DragModel = DragModel.G1, BcImperial = 0.15, BulletWeightGr = 124, BulletDiameterIn = 0.355, MuzzleVelocityFps = 1150, MvSdFps = 16, TestBarrelIn = 4.0, VelocityPerInchFps = 32, PowderChargeGr = 4.3, GasVelocityMps = 1220, PelletCount = 1, AmmoDispersionMoa = 0.65 });

            AddPreset(".45 ACP 230 gr FMJ", ".45 230gr", "5.0 in Full-Size Pistol",
                new FirearmSpec { BarrelLengthIn = 5.0, TwistRateIn = 16.0, MassKg = 1.11, SightHeightIn = 0.7, BaseDispersionMoa = 0.80 },
                new AmmoSpec { DragModel = DragModel.G1, BcImperial = 0.19, BulletWeightGr = 230, BulletDiameterIn = 0.451, MuzzleVelocityFps = 890, MvSdFps = 14, TestBarrelIn = 5.0, VelocityPerInchFps = 25, PowderChargeGr = 5.0, GasVelocityMps = 1220, PelletCount = 1, AmmoDispersionMoa = 0.60 });

            AddPreset(".357 Mag 158 gr JSP", ".357 158gr", "4.0 in Service Revolver",
                new FirearmSpec { BarrelLengthIn = 4.0, TwistRateIn = 18.75, MassKg = 1.13, SightHeightIn = 0.75, BaseDispersionMoa = 0.78 },
                new AmmoSpec { DragModel = DragModel.G1, BcImperial = 0.20, BulletWeightGr = 158, BulletDiameterIn = 0.357, MuzzleVelocityFps = 1240, MvSdFps = 22, TestBarrelIn = 4.0, VelocityPerInchFps = 55, PowderChargeGr = 13.5, GasVelocityMps = 1280, PelletCount = 1, AmmoDispersionMoa = 0.65 });

            AddPreset(".38 Special 130 gr FMJ", ".38 130gr", "4.0 in Service Revolver",
                new FirearmSpec { BarrelLengthIn = 4.0, TwistRateIn = 18.75, MassKg = 1.13, SightHeightIn = 0.75, BaseDispersionMoa = 0.78 },
                new AmmoSpec { DragModel = DragModel.G1, BcImperial = 0.17, BulletWeightGr = 130, BulletDiameterIn = 0.357, MuzzleVelocityFps = 890, MvSdFps = 16, TestBarrelIn = 4.0, VelocityPerInchFps = 28, PowderChargeGr = 4.0, GasVelocityMps = 1220, PelletCount = 1, AmmoDispersionMoa = 0.65 });

            AddPreset(".22 LR 40 gr RN", ".22 LR", "18.5 in Rimfire Rifle",
                new FirearmSpec { BarrelLengthIn = 18.5, TwistRateIn = 16.0, MassKg = 2.27, SightHeightIn = 1.5, BaseDispersionMoa = 0.52 },
                new AmmoSpec { DragModel = DragModel.G1, BcImperial = 0.13, BulletWeightGr = 40, BulletDiameterIn = 0.223, MuzzleVelocityFps = 1235, MvSdFps = 15, TestBarrelIn = 18.5, VelocityPerInchFps = 15, PowderChargeGr = 1.5, GasVelocityMps = 1220, PelletCount = 1, AmmoDispersionMoa = 0.45 });

            AddPreset(".223 Rem 55 gr FMJ", ".223 55gr", "16.0 in Carbine",
                new FirearmSpec { BarrelLengthIn = 16.0, TwistRateIn = 7.0, MassKg = 3.1, SightHeightIn = 2.6, BaseDispersionMoa = 0.48 },
                new AmmoSpec { DragModel = DragModel.G1, BcImperial = 0.269, BulletWeightGr = 55, BulletDiameterIn = 0.224, MuzzleVelocityFps = 3240, MvSdFps = 26, TestBarrelIn = 24.0, VelocityPerInchFps = 35, PowderChargeGr = 25.0, GasVelocityMps = 1430, PelletCount = 1, AmmoDispersionMoa = 0.42 });

            AddPreset(".308 Win 150 gr FMJ", ".308 150gr", "22.0 in Bolt Rifle",
                new FirearmSpec { BarrelLengthIn = 22.0, TwistRateIn = 10.0, MassKg = 2.86, SightHeightIn = 1.75, BaseDispersionMoa = 0.32 },
                new AmmoSpec { DragModel = DragModel.G1, BcImperial = 0.408, BulletWeightGr = 150, BulletDiameterIn = 0.308, MuzzleVelocityFps = 2820, MvSdFps = 22, TestBarrelIn = 24.0, VelocityPerInchFps = 28, PowderChargeGr = 44.0, GasVelocityMps = 1430, PelletCount = 1, AmmoDispersionMoa = 0.36 });

            AddPreset("6.5 Creedmoor 140 gr Match", "6.5 CM", "22.0 in Precision Bolt",
                new FirearmSpec { BarrelLengthIn = 22.0, TwistRateIn = 8.0, MassKg = 3.4, SightHeightIn = 1.8, BaseDispersionMoa = 0.22 },
                new AmmoSpec { DragModel = DragModel.G1, BcImperial = 0.578, BulletWeightGr = 140, BulletDiameterIn = 0.264, MuzzleVelocityFps = 2675, MvSdFps = 12, TestBarrelIn = 24.0, VelocityPerInchFps = 25, PowderChargeGr = 41.5, GasVelocityMps = 1430, PelletCount = 1, AmmoDispersionMoa = 0.16 });

            AddPreset("7.62x39mm 124 gr FMJ", "7.62x39", "16.3 in Intermediate Rifle",
                new FirearmSpec { BarrelLengthIn = 16.3, TwistRateIn = 9.45, MassKg = 3.45, SightHeightIn = 1.9, BaseDispersionMoa = 0.82 },
                new AmmoSpec { DragModel = DragModel.G1, BcImperial = 0.298, BulletWeightGr = 124, BulletDiameterIn = 0.311, MuzzleVelocityFps = 2350, MvSdFps = 28, TestBarrelIn = 20.0, VelocityPerInchFps = 25, PowderChargeGr = 25.5, GasVelocityMps = 1400, PelletCount = 1, AmmoDispersionMoa = 0.62 });

            AddPreset("12 ga 00 Buckshot (8 pellets)", "00 Buck", "20.0 in Pump Shotgun",
                new FirearmSpec { BarrelLengthIn = 20.0, TwistRateIn = 0.0, MassKg = 3.29, SightHeightIn = 0.75, BaseDispersionMoa = 0.90 },
                new AmmoSpec { DragModel = DragModel.GS, BcImperial = 0.0717401286, BulletWeightGr = 54.7, BulletDiameterIn = 0.33, MuzzleVelocityFps = 1325, MvSdFps = 25, TestBarrelIn = 28.0, VelocityPerInchFps = 10, PowderChargeGr = 28.0, GasVelocityMps = 1220, PelletCount = 8, AmmoDispersionMoa = 0.75, BasePatternMoa = 30.0 });

            AddPreset("12 ga 1 oz Rifled Slug", "12ga Slug", "20.0 in Pump Shotgun",
                new FirearmSpec { BarrelLengthIn = 20.0, TwistRateIn = 0.0, MassKg = 3.29, SightHeightIn = 0.75, BaseDispersionMoa = 0.90 },
                new AmmoSpec { DragModel = DragModel.G1, BcImperial = 0.11, BulletWeightGr = 437.5, BulletDiameterIn = 0.729, MuzzleVelocityFps = 1610, MvSdFps = 22, TestBarrelIn = 30.0, VelocityPerInchFps = 15, PowderChargeGr = 34.0, GasVelocityMps = 1220, PelletCount = 1, AmmoDispersionMoa = 1.05 });

            AddPreset("12 ga #7.5 Birdshot (16 sample)", "#7.5 Shot", "28.0 in Field Shotgun",
                new FirearmSpec { BarrelLengthIn = 28.0, TwistRateIn = 0.0, MassKg = 3.4, SightHeightIn = 0.55, BaseDispersionMoa = 0.90 },
                new AmmoSpec { DragModel = DragModel.GS, BcImperial = 0.0197863079, BulletWeightGr = 1.25, BulletDiameterIn = 0.095, MuzzleVelocityFps = 1145, MvSdFps = 20, TestBarrelIn = 28.0, VelocityPerInchFps = 8, PowderChargeGr = 18.0, GasVelocityMps = 1220, PelletCount = 350, AmmoDispersionMoa = 0.75, BasePatternMoa = 42.0 },
                visualPelletCap: 16);
        }

        private void AddPreset(string label, string shortLabel, string firearmLabel, FirearmSpec fw, AmmoSpec am, int visualPelletCap = 0)
        {
            _presets.Add(new LoadPreset
            {
                Label = label,
                ShortLabel = shortLabel,
                FirearmLabel = firearmLabel,
                Firearm = fw,
                Ammo = am,
                VisualPelletCap = visualPelletCap
            });
        }

        // ===== Procedural Textures (Bullseye, Barriers, Hit Flash) & Bullet Hole Stamping =====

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
                    if (x < 6 || x >= size - 6 || y < 6 || y >= size - 6)
                    {
                        pixels[y * size + x] = darkBorder;
                        continue;
                    }

                    float dx = (x + 0.5f - half) / half;
                    float dy = (y + 0.5f - half) / half;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);

                    Color32 col = paper;
                    if ((x % gridStep == 0) || (y % gridStep == 0)) col = gridLine;
                    if (Mathf.Abs(x - half) < 1.2f || Mathf.Abs(y - half) < 1.2f) col = crossHair;

                    if (r <= 0.025f) col = whiteLine;
                    else if (r <= 0.13f) col = bullOrange;
                    else if (r <= 0.145f) col = whiteLine;
                    else if (r <= 0.28f) col = ringBlack;
                    else if (r <= 0.292f) col = whiteLine;
                    else if (r <= 0.44f) col = ringBlackOuter;
                    else if (Mathf.Abs(r - 0.59f) <= 0.008f || Mathf.Abs(r - 0.74f) <= 0.008f || Mathf.Abs(r - 0.88f) <= 0.010f)
                    {
                        col = darkRingLine;
                    }

                    if (r > 0.15f && r < 0.43f && (Mathf.Abs(x - half) < 0.9f || Mathf.Abs(y - half) < 0.9f))
                    {
                        col = new Color32(95, 104, 120, 255);
                    }

                    pixels[y * size + x] = col;
                }
            }
            return pixels;
        }

        private static Color32[] GenerateBarrierTemplate(int size, BarrierMode mode)
        {
            Color32[] pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    bool border = x < 5 || x >= size - 5 || y < 5 || y >= size - 5;
                    Color32 col;
                    if (mode == BarrierMode.Drywall)
                    {
                        col = border ? new Color32(168, 160, 144, 255) : new Color32(232, 229, 220, 255);
                        if (!border && Math.Abs(x - size / 2) <= 2) col = new Color32(212, 208, 198, 255); // joint seam
                        if (!border && Math.Abs(x - size / 2) <= 14 && (y % 48 == 24)) col = new Color32(180, 178, 170, 255); // drywall screw marks
                    }
                    else if (mode == BarrierMode.PineWood)
                    {
                        int plank = (y / 32) % 3;
                        byte baseR = (byte)(184 - plank * 12);
                        byte baseG = (byte)(138 - plank * 10);
                        byte baseB = (byte)(82 - plank * 8);
                        int grain = (((x * 13 + y * 5) ^ (y * 29)) & 15) - 7;
                        col = border
                            ? new Color32(110, 78, 44, 255)
                            : (y % 32 < 2
                                ? new Color32(105, 74, 42, 255)
                                : new Color32(
                                    (byte)Mathf.Clamp(baseR + grain, 0, 255),
                                    (byte)Mathf.Clamp(baseG + grain, 0, 255),
                                    (byte)Mathf.Clamp(baseB + grain, 0, 255),
                                    255));
                    }
                    else // AR500 Armor Plate
                    {
                        int brush = (((y * 37) ^ (x * 7)) & 11) - 5;
                        col = border
                            ? new Color32(212, 175, 55, 255) // high-vis gold warning edge on ballistic plate
                            : new Color32(
                                (byte)Mathf.Clamp(58 + brush, 0, 255),
                                (byte)Mathf.Clamp(66 + brush, 0, 255),
                                (byte)Mathf.Clamp(78 + brush, 0, 255),
                                255);
                        // Corner armor bolts
                        bool bolt = ((x > 14 && x < 24) || (x > size - 24 && x < size - 14)) &&
                                    ((y > 14 && y < 24) || (y > size - 24 && y < size - 14));
                        if (bolt) col = new Color32(140, 148, 160, 255);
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
            if (station.FaceTexture == null || station.FacePixels == null || station.HolePixels == null) return;
            Array.Copy(_cleanBullseyeTemplate, station.HolePixels, _cleanBullseyeTemplate.Length);
            Array.Copy(_cleanBullseyeTemplate, station.FacePixels, _cleanBullseyeTemplate.Length);
            station.FaceTexture.SetPixels32(station.FacePixels);
            station.FaceTexture.Apply(false);
            station.HitCount = 0;
        }

        private void RefreshTargetFaceWithGroupOverlays(int targetIdx)
        {
            if (_targets == null || targetIdx < 0 || targetIdx >= _targets.Length) return;
            TargetStation station = _targets[targetIdx];
            if (station.FaceTexture == null || station.FacePixels == null || station.HolePixels == null) return;

            Array.Copy(station.HolePixels, station.FacePixels, station.HolePixels.Length);

            if (_groupRings && _firedSetupOrder.Count > 0)
            {
                float pxPerInch = (float)(BallisticMath.MetersPerInch / station.SizeM) * TargetTexSize;
                float halfPx = (TargetTexSize - 1) * 0.5f;

                for (int i = 0; i < _firedSetupOrder.Count; i++)
                {
                    GroupSeriesKey setup = _firedSetupOrder[i];
                    TargetGroupKey key = new TargetGroupKey(targetIdx, setup);
                    if (!_targetGroups.TryGetValue(key, out List<Vector2> hits) || hits.Count < 2)
                    {
                        continue;
                    }

                    // Compute Mean Point of Impact (centroid) & Extreme Spread bounding circle
                    float sumX = 0f, sumY = 0f;
                    for (int h = 0; h < hits.Count; h++)
                    {
                        sumX += hits[h].x;
                        sumY += hits[h].y;
                    }
                    float meanXIn = sumX / hits.Count;
                    float meanYIn = sumY / hits.Count;

                    int bestA = 0, bestB = 1;
                    float maxDistSq = -1f;
                    for (int a = 0; a < hits.Count; a++)
                    {
                        for (int b = a + 1; b < hits.Count; b++)
                        {
                            float d2 = (hits[a] - hits[b]).sqrMagnitude;
                            if (d2 > maxDistSq)
                            {
                                maxDistSq = d2;
                                bestA = a;
                                bestB = b;
                            }
                        }
                    }

                    Vector2 circleCenterIn = 0.5f * (hits[bestA] + hits[bestB]);
                    float circleRadiusIn = 0.5f * Mathf.Sqrt(Mathf.Max(0f, maxDistSq));
                    // Expand slightly if any third point falls outside the diameter pair
                    for (int h = 0; h < hits.Count; h++)
                    {
                        float dist = (hits[h] - circleCenterIn).magnitude;
                        if (dist > circleRadiusIn) circleRadiusIn = dist;
                    }

                    int slot = _setupColorSlots.TryGetValue(setup, out int s) ? s : 0;
                    Color32 col = StringHaloColors[slot];

                    float cxPx = halfPx + circleCenterIn.x * pxPerInch;
                    float cyPx = halfPx + circleCenterIn.y * pxPerInch;
                    float rPx = Mathf.Max(14f, circleRadiusIn * pxPerInch + 8f);
                    DrawDashedOverlayRing(station.FacePixels, TargetTexSize, cxPx, cyPx, rPx, col);

                    // Only draw the subtle center "+" MPI marker when the group is wide enough that it will not obscure bullet holes
                    if (rPx >= 28f)
                    {
                        float mpiX = halfPx + meanXIn * pxPerInch;
                        float mpiY = halfPx + meanYIn * pxPerInch;
                        DrawMpiCrosshair(station.FacePixels, TargetTexSize, Mathf.RoundToInt(mpiX), Mathf.RoundToInt(mpiY), col);
                    }
                }
            }

            station.FaceTexture.SetPixels32(station.FacePixels);
            station.FaceTexture.Apply(false);
        }

        private static void BlendPixel(Color32[] pixels, int texSize, int x, int y, Color32 src, float alpha)
        {
            if (x < 6 || x >= texSize - 6 || y < 6 || y >= texSize - 6) return;
            int idx = y * texSize + x;
            Color32 dst = pixels[idx];
            float inv = 1f - alpha;
            pixels[idx] = new Color32(
                (byte)Mathf.Clamp(Mathf.RoundToInt(dst.r * inv + src.r * alpha), 0, 255),
                (byte)Mathf.Clamp(Mathf.RoundToInt(dst.g * inv + src.g * alpha), 0, 255),
                (byte)Mathf.Clamp(Mathf.RoundToInt(dst.b * inv + src.b * alpha), 0, 255),
                255);
        }

        private static void DrawDashedOverlayRing(Color32[] pixels, int texSize, float cx, float cy, float radiusPx, Color32 col)
        {
            int minX = Mathf.Max(6, Mathf.FloorToInt(cx - radiusPx - 4f));
            int maxX = Mathf.Min(texSize - 7, Mathf.CeilToInt(cx + radiusPx + 4f));
            int minY = Mathf.Max(6, Mathf.FloorToInt(cy - radiusPx - 4f));
            int maxY = Mathf.Min(texSize - 7, Mathf.CeilToInt(cy + radiusPx + 4f));
            Color32 dark = new Color32(12, 16, 24, 255);
            int dashCount = Mathf.Clamp(Mathf.RoundToInt(radiusPx * 0.28f), 10, 32);

            for (int y = minY; y <= maxY; y++)
            {
                float dy = y - cy;
                for (int x = minX; x <= maxX; x++)
                {
                    float dx = x - cx;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float diff = Mathf.Abs(dist - radiusPx);
                    if (diff > 3.2f) continue;

                    float ang = Mathf.Atan2(dy, dx) + Mathf.PI;
                    float dashPhase = (ang / (Mathf.PI * 2f)) * dashCount;
                    bool onDash = (dashPhase - Mathf.Floor(dashPhase)) < 0.62f;
                    if (!onDash) continue;

                    if (diff <= 1.6f)
                    {
                        BlendPixel(pixels, texSize, x, y, col, 0.88f);
                    }
                    else
                    {
                        BlendPixel(pixels, texSize, x, y, dark, 0.55f);
                    }
                }
            }
        }

        private static void DrawMpiCrosshair(Color32[] pixels, int texSize, int cx, int cy, Color32 col)
        {
            Color32 dark = new Color32(10, 14, 22, 255);
            const int arm = 6;
            // Compact, delicate MPI "+" that leaves surrounding bullet holes clearly readable
            for (int d = -arm - 1; d <= arm + 1; d++)
            {
                for (int w = -1; w <= 1; w++)
                {
                    BlendPixel(pixels, texSize, cx + d, cy + w, dark, 0.48f);
                    BlendPixel(pixels, texSize, cx + w, cy + d, dark, 0.48f);
                }
            }
            for (int d = -arm; d <= arm; d++)
            {
                BlendPixel(pixels, texSize, cx + d, cy, col, 0.92f);
                BlendPixel(pixels, texSize, cx, cy + d, col, 0.92f);
            }
        }

        private static void StampHolePixels(
            Texture2D tex,
            Color32[] pixels,
            int texSize,
            float u,
            float v,
            float holeRadiusPx,
            Color32 reactiveHalo,
            int seedCounter,
            bool upload = true)
        {
            if (tex == null || pixels == null) return;
            int cx = Mathf.RoundToInt(Mathf.Clamp01(u) * (texSize - 1));
            int cy = Mathf.RoundToInt(Mathf.Clamp01(v) * (texSize - 1));

            float holeR = holeRadiusPx;
            float rimR = holeR * 1.25f;
            float haloR = holeR * 2.0f;

            int bound = Mathf.CeilToInt(haloR + 3f);
            int minX = Math.Max(1, cx - bound);
            int maxX = Math.Min(texSize - 2, cx + bound);
            int minY = Math.Max(1, cy - bound);
            int maxY = Math.Min(texSize - 2, cy + bound);

            Color32 holeCore = new Color32(10, 12, 16, 255);
            Color32 scorchRim = new Color32(46, 48, 52, 255);

            for (int y = minY; y <= maxY; y++)
            {
                int dy = y - cy;
                for (int x = minX; x <= maxX; x++)
                {
                    int dx = x - cx;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    int h = ((x * 73856093) ^ (y * 19349663) ^ (seedCounter * 83492791)) & 255;
                    float jitter = ((h / 255f) - 0.5f) * 1.8f;
                    float d = dist + jitter;

                    int idx = y * texSize + x;
                    if (d <= holeR)
                    {
                        pixels[idx] = holeCore;
                    }
                    else if (d <= rimR)
                    {
                        pixels[idx] = scorchRim;
                    }
                    else if (d <= haloR)
                    {
                        Color32 existing = pixels[idx];
                        if (existing.r > 22 || existing.g > 24 || existing.b > 28)
                        {
                            pixels[idx] = reactiveHalo;
                        }
                    }
                }
            }

            if (upload)
            {
                tex.SetPixels32(pixels);
                tex.Apply(false);
            }
        }

        private static string StampTargetBulletHole(
            ref TargetStation station,
            Vector3 worldHit,
            double bulletDiameterM,
            Color32 haloColor,
            out bool isBullseye,
            out double radiusInches,
            out float offsetXIn,
            out float offsetYIn)
        {
            float localX = (worldHit.x - station.Position.x) / station.SizeM;
            float localY = (worldHit.y - station.Position.y) / station.SizeM;
            float u = Mathf.Clamp01(localX + 0.5f);
            float v = Mathf.Clamp01(localY + 0.5f);

            float dxM = worldHit.x - station.Position.x;
            float dyM = worldHit.y - station.Position.y;
            offsetXIn = (float)(dxM / BallisticMath.MetersPerInch);
            offsetYIn = (float)(dyM / BallisticMath.MetersPerInch);
            radiusInches = Math.Sqrt(dxM * dxM + dyM * dyM) / BallisticMath.MetersPerInch;

            float rNorm = Mathf.Sqrt(localX * localX + localY * localY) * 2.0f;
            isBullseye = rNorm <= 0.145f;
            string ringLabel = rNorm <= 0.145f ? "BULLSEYE"
                : (rNorm <= 0.292f ? "9-Ring"
                : (rNorm <= 0.44f ? "8-Ring"
                : (rNorm <= 0.59f ? "7-Ring"
                : (rNorm <= 0.74f ? "6-Ring" : "Outer"))));

            float physicalRadiusPx = (float)((bulletDiameterM * 0.5 / station.SizeM) * TargetTexSize);
            float holeR = Mathf.Clamp(physicalRadiusPx * 1.35f, 6.5f, 22f);

            StampHolePixels(station.FaceTexture, station.HolePixels, TargetTexSize, u, v, holeR, haloColor, station.HitCount, upload: false);
            station.HitCount++;
            return ringLabel;
        }

        private void StampBarrierMark(Vector3 worldHit, double bulletDiameterM, Color32 haloColor, bool penetrated)
        {
            if (_barrierColliderObj == null || _barrierTexture == null || _barrierPixels == null) return;
            Vector3 bp = _barrierColliderObj.transform.position;
            float u = Mathf.Clamp01(((worldHit.x - bp.x) / _barrierWidthM) + 0.5f);
            float v = Mathf.Clamp01(((worldHit.y - bp.y) / _barrierHeightM) + 0.5f);
            float physicalRadiusPx = (float)((bulletDiameterM * 0.5 / _barrierWidthM) * BarrierTexSize);
            float holeR = Mathf.Clamp(physicalRadiusPx * 1.5f, 4.5f, 14f);
            Color32 markHalo = penetrated ? haloColor : new Color32(255, 220, 90, 255);
            StampHolePixels(_barrierTexture, _barrierPixels, BarrierTexSize, u, v, holeR, markHalo, _barrierHitCount++);
        }

        // ===== Procedural Range, Barrier Assembly & Spotting Scope =====

        private void BuildProceduralRange()
        {
            _unlitSpriteShader = TrailShaderKeepAlive != null && TrailShaderKeepAlive.shader != null
                ? TrailShaderKeepAlive.shader
                : Shader.Find("Sprites/Default");
            if (_unlitSpriteShader == null) _unlitSpriteShader = Shader.Find("Unlit/Color");

            _trailMaterial = new Material(_unlitSpriteShader);
            _art = new RangeProceduralArt(_unlitSpriteShader);
            _vfx = new RangeVfxManager(_unlitSpriteShader, TrailLayer);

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

            Material turfMat = _art.CreateTurfMaterial(new Vector2(1000f, 2000f));
            Material gravelMat = _art.CreateGravelMaterial(new Vector2(3.5f, 130f));
            Material sideBermMat = _art.CreateDirtMaterial(new Vector2(1f, 1f));
            Material backstopMat = _art.CreateDirtMaterial(new Vector2(1f, 1f));
            Material grassCrestMat = _art.CreateTurfMaterial(new Vector2(12f, 2f));
            Material postWoodMat = _art.CreateWoodMaterial(new Vector2(1f, 3f), new Color(0.68f, 0.56f, 0.42f));

            // 10 km wide x 20 km long ground collider ensures max-range 33-deg arcs at +/-12 deg yaw + 25 mph wind always hit ground
            GameObject ground = CreateRangeBox("RangeFloor", new Vector3(0f, -1.0f, 9500f), new Vector3(10000f, 2f, 20000f), Color.white);
            ground.GetComponent<Renderer>().sharedMaterial = turfMat;
            AttachCustomSurface(ground, earthBackstop);

            GameObject lane = CreateRangeBox("RangeLane", new Vector3(0f, 0.01f, 255f), new Vector3(14f, 0.02f, 520f), Color.white, withCollider: false);
            lane.GetComponent<Renderer>().sharedMaterial = gravelMat;
            lane.isStatic = true;

            // Sloped trapezoidal earthen side & backstop berms + grassy crests + overhead timber safety baffles
            GameObject[] bermColliders = _art.BuildSlopedBermsAndBaffles(sideBermMat, backstopMat, grassCrestMat, postWoodMat);
            for (int i = 0; i < bermColliders.Length; i++)
            {
                AttachCustomSurface(bermColliders[i], earthBackstop);
            }

            // Procedural equirectangular sky dome + clouds, covered timber shooting bay, yardage signs, 3 wind flags, layered ridges & 3-tier pines
            _art.BuildSkyAndScenery(TrailLayer);

            // Stylized 5-platform benchrest firearm rig anchored to exact muzzle boreline (0, 1.524, 0)
            _firearmRig = new RangeFirearmRig(_art, new Vector3(0f, 1.524f, 0f));

            int[] stripYards = { 25, 50, 100, 200, 300, 500 };
            for (int i = 0; i < stripYards.Length; i++)
            {
                float z = stripYards[i] * (float)BallisticMath.MetersPerYard;
                CreateRangeBox($"YardStrip_{stripYards[i]}yd", new Vector3(0f, 0.025f, z), new Vector3(14f, 0.015f, 0.25f), new Color(0.86f, 0.85f, 0.80f), withCollider: false);
            }

            // Reactive Bullseye target stations at 25, 100, 300, and 500 yd
            int[] targetYards = { 25, 100, 300, 500 };
            float[] targetXs = { -2.0f, 0.0f, 3.0f, -3.4f };
            float[] targetSizes = { 0.52f, 0.62f, 0.96f, 1.32f };
            Color frameColor = new Color(0.32f, 0.26f, 0.20f);

            _targets = new TargetStation[targetYards.Length];
            for (int i = 0; i < targetYards.Length; i++)
            {
                float z = targetYards[i] * (float)BallisticMath.MetersPerYard;
                float x = targetXs[i];
                float sz = targetSizes[i];
                Vector3 pos = new Vector3(x, 1.524f, z);

                // Static physics collider backer keeps multi-shot ballistics coordinates rock-solid,
                // while a child visual pivot provides tactile damped recoil shudder on bullet impact
                GameObject backer = new GameObject($"Target_{targetYards[i]}yd");
                backer.transform.position = pos;
                BoxCollider backerCol = backer.AddComponent<BoxCollider>();
                backerCol.size = new Vector3(sz + 0.06f, sz + 0.06f, 0.10f);
                AttachCustomSurface(backer, targetBackerStop);

                GameObject visualPivot = new GameObject($"TargetVisualPivot_{targetYards[i]}yd");
                visualPivot.transform.SetParent(backer.transform, false);
                visualPivot.transform.localPosition = new Vector3(0f, -sz * 0.5f, 0f);

                GameObject frameVisual = CreateRangeBox($"TargetFrame_{targetYards[i]}yd", Vector3.zero, new Vector3(sz + 0.06f, sz + 0.06f, 0.10f), frameColor, withCollider: false);
                frameVisual.transform.SetParent(visualPivot.transform, false);
                frameVisual.transform.localPosition = new Vector3(0f, sz * 0.5f, 0f);

                Texture2D tex = new Texture2D(TargetTexSize, TargetTexSize, TextureFormat.RGBA32, false);
                tex.wrapMode = TextureWrapMode.Clamp;
                tex.filterMode = FilterMode.Bilinear;
                tex.anisoLevel = 4;
                Color32[] holePix = new Color32[TargetTexSize * TargetTexSize];
                Color32[] pix = new Color32[TargetTexSize * TargetTexSize];

                GameObject face = GameObject.CreatePrimitive(PrimitiveType.Quad);
                face.name = $"BullseyeFace_{targetYards[i]}yd";
                Collider faceCol = face.GetComponent<Collider>();
                if (faceCol != null) Destroy(faceCol);
                face.transform.SetParent(visualPivot.transform, false);
                face.transform.localPosition = new Vector3(0f, sz * 0.5f, -0.056f);
                face.transform.localRotation = Quaternion.identity;
                face.transform.localScale = new Vector3(sz, sz, 1f);
                Renderer faceRenderer = face.GetComponent<Renderer>();
                Material faceMat = new Material(_unlitSpriteShader);
                faceMat.mainTexture = tex;
                faceRenderer.material = faceMat;

                float postOffset = sz * 0.42f;
                GameObject postL = CreateRangeBox($"PostL_{targetYards[i]}yd", new Vector3(x - postOffset, 0.76f, z + 0.06f), new Vector3(0.06f, 1.52f, 0.06f), Color.white, withCollider: false);
                postL.GetComponent<Renderer>().sharedMaterial = postWoodMat;
                GameObject postR = CreateRangeBox($"PostR_{targetYards[i]}yd", new Vector3(x + postOffset, 0.76f, z + 0.06f), new Vector3(0.06f, 1.52f, 0.06f), Color.white, withCollider: false);
                postR.GetComponent<Renderer>().sharedMaterial = postWoodMat;

                _targets[i] = new TargetStation
                {
                    Yards = targetYards[i],
                    SizeM = sz,
                    Position = pos,
                    BackerObject = backer,
                    VisualPivot = visualPivot.transform,
                    FrameRenderer = frameVisual.GetComponent<Renderer>(),
                    FrameBaseColor = frameColor,
                    FaceTexture = tex,
                    HolePixels = holePix,
                    FacePixels = pix,
                    FlashTimer = 0f,
                    ShudderTimer = 0f,
                    HitCount = 0
                };
                ResetTargetTexture(ref _targets[i]);
            }

            // Build reusable Over-Penetration Safety Barrier (positioned 5 yd ahead of selected target)
            BuildBarrierAssembly(postWoodMat);

            // Configure main camera & outdoor lighting
            _cam = Camera.main;
            if (_cam == null)
            {
                GameObject camGo = new GameObject("RangeCamera");
                camGo.tag = "MainCamera";
                _cam = camGo.AddComponent<Camera>();
            }
            _cam.depth = 0;
            _cam.clearFlags = CameraClearFlags.SolidColor;
            _cam.farClipPlane = 5500f;
            _cam.nearClipPlane = 0.15f;
            _camBasePos = _cam.transform.position;
            _camBaseRot = _cam.transform.rotation;

            _sunLight = UnityEngine.Object.FindAnyObjectByType<Light>();
            _art.ApplyLightingPreset(_sunLight, _cam, _goldenHour);
            if (_art.SkyDomeTransform != null)
            {
                _art.SkyDomeTransform.position = _cam.transform.position;
            }

            // Top-right Picture-in-Picture Target Spotting Scope Camera
            GameObject scopeGo = new GameObject("TargetScopeCamera");
            _scopeCam = scopeGo.AddComponent<Camera>();
            _scopeCam.depth = 10;
            _scopeCam.clearFlags = CameraClearFlags.SolidColor;
            _scopeCam.backgroundColor = new Color(0.07f, 0.10f, 0.16f);
            _scopeCam.cullingMask = ~(1 << TrailLayer);
            _scopeCam.fieldOfView = 38f;
            _scopeCam.nearClipPlane = 0.05f;
            _scopeCam.farClipPlane = 40f;

            Physics.SyncTransforms();
        }

        private void BuildBarrierAssembly(Material studWoodMat)
        {
            _barrierRoot = new GameObject("SafetyBarrierRoot");

            // Thin 4 cm collider ensures BallisticWorld's 6 cm penetration nudge always clears cleanly in 1 hit
            _barrierColliderObj = CreateRangeBox("SafetyBarrier", new Vector3(0f, 1.25f, 0f), new Vector3(_barrierWidthM, _barrierHeightM, 0.04f), new Color(0.4f, 0.38f, 0.35f), withCollider: true);
            _barrierColliderObj.transform.SetParent(_barrierRoot.transform, false);
            _barrierSurface = _barrierColliderObj.AddComponent<BallisticSurface>();
            _barrierSurface.Preset = SurfacePreset.Custom;

            _barrierTexture = new Texture2D(BarrierTexSize, BarrierTexSize, TextureFormat.RGBA32, false);
            _barrierTexture.wrapMode = TextureWrapMode.Clamp;
            _barrierTexture.filterMode = FilterMode.Bilinear;
            _barrierPixels = new Color32[BarrierTexSize * BarrierTexSize];

            GameObject frontFace = GameObject.CreatePrimitive(PrimitiveType.Quad);
            frontFace.name = "SafetyBarrierFace";
            Collider fc = frontFace.GetComponent<Collider>();
            if (fc != null) Destroy(fc);
            frontFace.transform.SetParent(_barrierRoot.transform, false);
            frontFace.transform.localPosition = new Vector3(0f, 1.25f, -0.024f);
            frontFace.transform.localScale = new Vector3(_barrierWidthM, _barrierHeightM, 1f);
            _barrierFaceRenderer = frontFace.GetComponent<Renderer>();
            Material bMat = new Material(_unlitSpriteShader);
            bMat.mainTexture = _barrierTexture;
            _barrierFaceRenderer.material = bMat;

            // Left & right support studs
            GameObject studL = CreateRangeBox("BarrierStudL", new Vector3(-_barrierWidthM * 0.52f, 1.1f, 0f), new Vector3(0.08f, 2.2f, 0.09f), Color.white, withCollider: false);
            studL.transform.SetParent(_barrierRoot.transform, false);
            if (studWoodMat != null) studL.GetComponent<Renderer>().sharedMaterial = studWoodMat;
            GameObject studR = CreateRangeBox("BarrierStudR", new Vector3(_barrierWidthM * 0.52f, 1.1f, 0f), new Vector3(0.08f, 2.2f, 0.09f), Color.white, withCollider: false);
            studR.transform.SetParent(_barrierRoot.transform, false);
            if (studWoodMat != null) studR.GetComponent<Renderer>().sharedMaterial = studWoodMat;

            _barrierRoot.SetActive(false);
        }

        private string GetBarrierDisplayName()
        {
            switch (_barrierMode)
            {
                case BarrierMode.Drywall: return "Drywall Wall";
                case BarrierMode.PineWood: return "Wood 4\" Wall";
                case BarrierMode.Ar500Armor: return "AR500 Armor";
                default: return "None";
            }
        }

        private void PositionAndResetBarrier()
        {
            if (_barrierRoot == null || _targets == null || _targets.Length == 0) return;

            bool active = _barrierMode != BarrierMode.None && !_isHighArc;
            _barrierRoot.SetActive(active);
            if (!active)
            {
                Physics.SyncTransforms();
                return;
            }

            TargetStation sel = _targets[_selectedTargetIndex];
            // Place 4.5 m (5 yd) in front of the active bullseye target, leaving clear sightline for Scope Cam
            float barrierZ = Mathf.Max(6f, sel.Position.z - 4.5f);
            _barrierWidthM = Mathf.Max(1.35f, sel.SizeM * 1.45f);
            _barrierHeightM = Mathf.Max(1.65f, sel.SizeM * 1.65f);

            _barrierRoot.transform.position = new Vector3(sel.Position.x, 0f, barrierZ);
            _barrierColliderObj.transform.localPosition = new Vector3(0f, sel.Position.y, 0f);
            _barrierColliderObj.transform.localScale = new Vector3(_barrierWidthM, _barrierHeightM, 0.04f);

            if (_barrierFaceRenderer != null)
            {
                _barrierFaceRenderer.transform.localPosition = new Vector3(0f, sel.Position.y, -0.024f);
                _barrierFaceRenderer.transform.localScale = new Vector3(_barrierWidthM, _barrierHeightM, 1f);
            }

            Color32[] srcTemplate;
            switch (_barrierMode)
            {
                case BarrierMode.Drywall:
                    srcTemplate = _drywallTemplate;
                    _barrierSurface.CustomSpec = new SurfaceSpec
                    {
                        HardnessJPerCm2 = 40.0,
                        ThicknessCm = 2.54, // 2 sheets of 1/2" interior drywall
                        RicochetMaxGrazingDeg = 0.0,
                        RicochetSpeedRetention = 0.0,
                        ExitScatterDeg = 1.2
                    };
                    break;
                case BarrierMode.PineWood:
                    srcTemplate = _woodTemplate;
                    _barrierSurface.CustomSpec = new SurfaceSpec
                    {
                        HardnessJPerCm2 = 85.0,
                        ThicknessCm = 10.0, // ~4" solid pine framing with Poncelet v^2 drag
                        RicochetMaxGrazingDeg = 0.0,
                        RicochetSpeedRetention = 0.0,
                        ExitScatterDeg = 2.6,
                        DragJPerCm2Mps2 = 0.0019
                    };
                    break;
                default: // Ar500Armor
                    srcTemplate = _armorTemplate;
                    _barrierSurface.CustomSpec = new SurfaceSpec
                    {
                        HardnessJPerCm2 = 150000.0,
                        ThicknessCm = 2.5,
                        RicochetMaxGrazingDeg = 0.0,
                        RicochetSpeedRetention = 0.0,
                        ExitScatterDeg = 0.0
                    };
                    break;
            }

            Array.Copy(srcTemplate, _barrierPixels, srcTemplate.Length);
            _barrierTexture.SetPixels32(_barrierPixels);
            _barrierTexture.Apply(false);
            _barrierHitCount = 0;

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
            _world.OnProjectileExpired += HandleExpired;

            GameObject emitterGo = new GameObject("MuzzleEmitter");
            emitterGo.transform.position = new Vector3(0f, 1.524f, 0f);
            _emitter = emitterGo.AddComponent<FirearmEmitter>();
            _emitter.World = _world;
            _emitter.Firearm = ScriptableObject.CreateInstance<FirearmProfile>();
            _emitter.Ammo = ScriptableObject.CreateInstance<AmmoProfile>();

            // Preallocate reusable ModificationProfiles (avoids native ScriptableObject leaks on slider drags)
            _supModProfile = ScriptableObject.CreateInstance<ModificationProfile>();
            _supModProfile.Spec = ModSpec.Default;
            _supModProfile.Spec.DeltaMassKg = 0.42;
            _supModProfile.Spec.MuzzleVelocityDeltaFps = 20.0;
            _supModProfile.Spec.GasRecoilMultiplier = 0.72;
            _supModProfile.Spec.AudioTag = AudioTag.Suppressed;

            _brakeModProfile = ScriptableObject.CreateInstance<ModificationProfile>();
            _brakeModProfile.Spec = ModSpec.Default;
            _brakeModProfile.Spec.DeltaMassKg = 0.11;
            _brakeModProfile.Spec.GasRecoilMultiplier = 0.65;
            _brakeModProfile.Spec.AudioTag = AudioTag.Braked;

            _modSingleSup = new[] { _supModProfile };
            _modSingleBrake = new[] { _brakeModProfile };
            _modBoth = new[] { _supModProfile, _brakeModProfile };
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
                _shotSummary = $"Loaded {_presets[_selectedLoad].ShortLabel} (Hold Zero: keeping {_pitchDeg:F2}° elev).";
                EmitTelemetry();
            }
        }

        private void ApplyRuntimeConfig()
        {
            if (_presets.Count == 0 || _emitter == null || _world == null) return;
            LoadPreset preset = _presets[_selectedLoad];
            _emitter.Firearm.Spec = preset.Firearm;
            _emitter.Ammo.Spec = preset.Ammo;

            if (_suppressor && _muzzleBrake)
            {
                _emitter.Modifications = _modBoth;
            }
            else if (_suppressor)
            {
                _emitter.Modifications = _modSingleSup;
            }
            else if (_muzzleBrake)
            {
                _emitter.Modifications = _modSingleBrake;
            }
            else
            {
                _emitter.Modifications = null;
            }

            double windMps = _crosswindMph * 0.44704;
            _world.RuntimeEnvironment = new EnvironmentSpec
            {
                ElevationM = _highHotAir ? 5000.0 * BallisticMath.MetersPerFoot : 0.0,
                GroundTempC = _highHotAir ? 30.0 : 15.0,
                WindMps = new BallisticVec3(windMps, 0.0, 0.0)
            };

            _emitter.transform.rotation = Quaternion.Euler(-_pitchDeg, _yawDeg, 0f);
            if (_firearmRig != null)
            {
                FirearmVisualStyle style = GetVisualStyleForLoad(_selectedLoad, out bool tacticalBolt);
                _firearmRig.Configure(style, tacticalBolt, _suppressor, _muzzleBrake);
                _firearmRig.SetAim(_pitchDeg, _yawDeg);
            }
            Time.timeScale = _slowMo ? 0.15f : 1.0f;
            EffectiveShot curEff = _emitter.ResolveCurrentShot();
            _art?.UpdateChronoReadout(Mathf.RoundToInt((float)(curEff.MuzzleVelocityMps / BallisticMath.MetersPerFoot)));
            _art?.UpdateAtmosphere(_crosswindMph, Time.unscaledTime, _cam);
        }

        private static FirearmVisualStyle GetVisualStyleForLoad(int loadIdx, out bool tacticalBolt)
        {
            tacticalBolt = false;
            switch (loadIdx)
            {
                case 0:
                case 1:
                case 2:
                    return FirearmVisualStyle.Pistol;
                case 3:
                case 4:
                    return FirearmVisualStyle.Revolver;
                case 5:
                case 7:
                    return FirearmVisualStyle.BoltRifle;
                case 8:
                    tacticalBolt = true; // 6.5 Creedmoor Precision Bolt
                    return FirearmVisualStyle.BoltRifle;
                case 6:
                case 9:
                    return FirearmVisualStyle.Carbine;
                default: // 10, 11, 12 = 12 ga Shotguns
                    return FirearmVisualStyle.Shotgun;
            }
        }

        private void ZeroToTarget(int targetIdx)
        {
            if (_targets == null || _targets.Length == 0 || _emitter == null) return;
            _selectedTargetIndex = Mathf.Clamp(targetIdx, 0, _targets.Length - 1);
            _isHighArc = false;
            _hasHit = false;
            _timedOut = false;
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
            PositionAndResetBarrier();
            UpdateAllTrailsForCamera();
            UpdateScopeCamera(forceEmit: false);
            _shotSummary = $"Zeroed {_presets[_selectedLoad].Label} on {target.Yards} yd bullseye ({_pitchDeg:F2}° elev).";
            EmitTelemetry();
        }

        private void SetHighAngleSafetyArc()
        {
            if (_presets.Count == 0) return;
            _yawDeg = 0f;
            _pitchDeg = 33f;
            _isHighArc = true;
            _slowMo = false; // Ensure 25-38 s high-angle flight runs at 1x real-time instead of 3+ min
            _hasHit = false;
            _timedOut = false;
            _cameraMode = CameraMode.SideArc;
            ApplyRuntimeConfig();
            PositionAndResetBarrier();
            UpdateAllTrailsForCamera();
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
            if (_presets.Count == 0 || _emitter == null || _world == null) return;
            LoadPreset preset = _presets[_selectedLoad];
            EffectiveShot fullShot = _emitter.ResolveCurrentShot();
            EnvironmentSpec env = _world.CurrentEnvironment;
            Vector3 muzzlePos = _emitter.transform.position;
            Vector3 aimDir = _emitter.transform.forward;

            // Clear stale previous hit readout immediately when a new shot begins
            _hasHit = false;
            _timedOut = false;

            // Lock in this setup's color slot (separating barrier, wind, air, or muzzle-device changes into distinct groups)
            GroupSeriesKey shotSetup = BuildCurrentSetupKey();
            GetOrAssignColorSlot(shotSetup);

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
                        _projectileSetups[id] = shotSetup;
                        _activeFlights[id] = new ActiveFlightInfo
                        {
                            InitialState = st,
                            Shot = fullShot,
                            Setup = shotSetup,
                            HadWind = _crosswindMph > 0.001f,
                            IsHighArc = _isHighArc,
                            LastPos = muzzlePos,
                            SimTimeS = 0.0,
                            NextVaporZ = 14f
                        };
                        lastId = id;
                    }
                }
            }

            if (lastId >= 0)
            {
                _trackedProjectileId = lastId;
                _trackedPosition = muzzlePos;
                _hasTrackedProjectile = true;
                _inFlight = true;
                _flightDistYd = 0.0;
                _flightAltFt = muzzlePos.y / BallisticMath.MetersPerFoot;
                _flightTofS = 0.0;
                _flightUiTimer = 0f;
            }

            // Muzzle flash + dynamic muzzle light + brass ejection + physically scaled firearm & camera recoil kick
            float recoilNs = Mathf.Max(0.4f, (float)fullShot.Recoil.ImpulseNs);
            Vector3 visualMuzzle = _firearmRig != null ? _firearmRig.GetVisualMuzzleWorldPos() : muzzlePos;
            _vfx?.SpawnMuzzleBlast(visualMuzzle, aimDir, _suppressor, _muzzleBrake, recoilNs, (float)(_crosswindMph * 0.44704));
            if (_firearmRig != null)
            {
                _firearmRig.ApplyRecoil(recoilNs);
                if (_firearmRig.EjectsShells)
                {
                    _vfx?.SpawnEjectedCasing(_firearmRig.GetEjectionPortWorldPos(), _firearmRig.GetRightDir(), _firearmRig.IsShotgun);
                }
            }
            float recoilSqrt = Mathf.Sqrt(recoilNs);
            _recoilPitch = Mathf.Min(4.2f, _recoilPitch + Mathf.Clamp(recoilSqrt * 0.78f, 0.35f, 3.4f));
            _recoilKickZ = Mathf.Min(0.24f, _recoilKickZ + Mathf.Clamp(recoilSqrt * 0.042f, 0.02f, 0.18f));

            double mvFps = fullShot.MuzzleVelocityMps / BallisticMath.MetersPerFoot;
            string groupLabel = count > 1 ? $"{count}-shot group" : "Fired";
            _shotSummary =
                $"{groupLabel}: {mvFps:F0} fps | Recoil {fullShot.Recoil.ImpulseNs:F2} N·s ({fullShot.Recoil.EnergyJ:F1} J) | {fullShot.AudioTag}";
            EmitTelemetry();
        }

        private Color GetProjectileColor(int id)
        {
            GroupSeriesKey setup = _projectileSetups.TryGetValue(id, out GroupSeriesKey sKey) ? sKey : BuildCurrentSetupKey();
            int slot = _setupColorSlots.TryGetValue(setup, out int s) ? s : 0;
            Color32 c = StringHaloColors[slot];
            return new Color(c.r / 255f, c.g / 255f, c.b / 255f, 1f);
        }

        private Color32 GetProjectileColor32(int id)
        {
            GroupSeriesKey setup = _projectileSetups.TryGetValue(id, out GroupSeriesKey sKey) ? sKey : BuildCurrentSetupKey();
            int slot = _setupColorSlots.TryGetValue(setup, out int s) ? s : 0;
            return StringHaloColors[slot];
        }

        private void ApplyTrailStyleForCamera(in TrailTrack track)
        {
            if (track.Lr == null) return;

            // In Target view (without a barrier), hide trails so wide close-up bands never obstruct the bullseye;
            // in Target+Barrier or Follow views, thin & fade trails so trajectories stay subtle beside the lens.
            if (_cameraMode == CameraMode.TargetSpotter && _barrierMode == BarrierMode.None)
            {
                track.Lr.enabled = false;
                return;
            }

            track.Lr.enabled = true;
            float startW, endW, a0, aMid, aEnd;

            if (_cameraMode == CameraMode.TargetSpotter)
            {
                startW = track.IsHighArc ? 0.25f : 0.0045f;
                endW = track.IsHighArc ? 0.60f : 0.0065f;
                a0 = 0.06f; aMid = 0.28f; aEnd = 0.44f;
            }
            else if (_cameraMode == CameraMode.FollowShot)
            {
                startW = track.IsHighArc ? 0.28f : 0.006f;
                endW = track.IsHighArc ? 0.72f : 0.011f;
                a0 = 0.05f; aMid = 0.20f; aEnd = 0.34f;
            }
            else
            {
                startW = track.IsHighArc ? 0.55f : 0.014f;
                endW = track.IsHighArc ? 1.65f : 0.026f;
                a0 = 0.16f; aMid = 0.70f; aEnd = 0.96f;
            }

            track.Lr.startWidth = startW;
            track.Lr.endWidth = endW;

            Color tipCol = Color.Lerp(track.BaseColor, Color.white, track.TransonicCrossed ? 0.72f : 0.45f);
            Gradient grad = new Gradient();
            grad.SetKeys(
                new[]
                {
                    new GradientColorKey(track.BaseColor, 0f),
                    new GradientColorKey(track.BaseColor, 0.72f),
                    new GradientColorKey(tipCol, 1f)
                },
                new[]
                {
                    new GradientAlphaKey(a0, 0f),
                    new GradientAlphaKey(aMid, 0.65f),
                    new GradientAlphaKey(aEnd, 1f)
                });
            track.Lr.colorGradient = grad;
        }

        private void UpdateAllTrailsForCamera()
        {
            foreach (TrailTrack track in _trails.Values)
            {
                ApplyTrailStyleForCamera(in track);
            }
        }

        private void HandleSegment(int id, Vector3 from, Vector3 to)
        {
            if (id == _trackedProjectileId)
            {
                _trackedPosition = to;
            }

            bool highArcShot = _isHighArc;
            if (_activeFlights.TryGetValue(id, out ActiveFlightInfo fl))
            {
                fl.LastPos = to;
                double subDt = Time.fixedDeltaTime / Mathf.Max(1, _world != null ? _world.SubStepsPerFixedUpdate : 3);
                fl.SimTimeS += subDt;
                if (_crosswindMph > 0.001f) fl.HadWind = true;
                highArcShot = fl.IsHighArc;

                // Subtle supersonic Mach vapor rings in Slow-Mo or Follow Shot view
                if (!highArcShot && (_slowMo || _cameraMode == CameraMode.FollowShot) && to.z >= fl.NextVaporZ)
                {
                    Vector3 seg = to - from;
                    float segSpeed = subDt > 1e-6 ? seg.magnitude / (float)subDt : 0f;
                    if (segSpeed > 343f)
                    {
                        _vfx?.SpawnVaporRing(to, seg);
                    }
                    fl.NextVaporZ = to.z + 14f;
                }
                _activeFlights[id] = fl;
            }

            _vfx?.UpdateBulletHead(id, from, to, highArcShot);

            if (!_trails.TryGetValue(id, out TrailTrack track) || track.Lr == null)
            {
                while (_trailOrder.Count >= MaxTrails)
                {
                    int oldId = _trailOrder.Dequeue();
                    if (_trails.TryGetValue(oldId, out TrailTrack oldTrack))
                    {
                        if (oldTrack.Lr != null) Destroy(oldTrack.Lr.gameObject);
                        _trails.Remove(oldId);
                    }
                    _vfx?.RemoveBulletHead(oldId);
                    _projectileDiametersM.Remove(oldId);
                    _projectileSetups.Remove(oldId);
                    _projectileBarrierPasses.Remove(oldId);
                    if (oldId != _trackedProjectileId)
                    {
                        _activeFlights.Remove(oldId);
                    }
                }

                Color trailColor = GetProjectileColor(id);
                GameObject go = new GameObject($"Trail_{id}");
                go.layer = TrailLayer;
                LineRenderer lr = go.AddComponent<LineRenderer>();
                lr.material = _trailMaterial;
                lr.positionCount = 2;
                lr.SetPosition(0, from);
                lr.SetPosition(1, to);

                track = new TrailTrack
                {
                    Lr = lr,
                    LastCommitted = from,
                    CommittedCount = 1,
                    IsHighArc = highArcShot,
                    BaseColor = trailColor,
                    TransonicCrossed = false
                };
                ApplyTrailStyleForCamera(in track);
                _trails[id] = track;
                _trailOrder.Enqueue(id);
                return;
            }

            // O(1) decimated trail update: always slide tip vertex; commit a new vertex only when segment threshold reached
            track.Lr.SetPosition(track.CommittedCount, to);
            float minStep = track.IsHighArc ? 14f : Mathf.Max(0.45f, to.z * 0.015f);
            if (track.CommittedCount < MaxTrailVertices - 1 && (to - track.LastCommitted).sqrMagnitude >= minStep * minStep)
            {
                track.CommittedCount++;
                track.Lr.positionCount = track.CommittedCount + 1;
                track.Lr.SetPosition(track.CommittedCount, to);
                track.LastCommitted = to;
                _trails[id] = track;
            }
        }

        private void HandleTransonic(int id, Vector3 pos, ProjectileState state)
        {
            if (_trails.TryGetValue(id, out TrailTrack track) && track.Lr != null)
            {
                track.TransonicCrossed = true;
                _trails[id] = track;
                ApplyTrailStyleForCamera(in track);
            }
        }

        private void HandleExpired(int id, ProjectileState state)
        {
            _vfx?.RemoveBulletHead(id);
            _activeFlights.Remove(id);
            _inFlight = _activeFlights.Count > 0;
            if (!_inFlight && !_hasHit)
            {
                _timedOut = true;
                double yd = state.Position.Z / BallisticMath.MetersPerYard;
                _shotSummary = $"Shot timed out after {state.TimeS:F0} s ({yd:F0} yd downrange).";
                EmitTelemetry();
            }
        }

        private double ComputeAerodynamicWindDriftInches(int projectileId, in ProjectileState impactState, bool ignoreActualX)
        {
            if (!_activeFlights.TryGetValue(projectileId, out ActiveFlightInfo fl))
            {
                return 0.0;
            }
            if (!fl.HadWind && _crosswindMph <= 0.001f)
            {
                return 0.0;
            }

            double targetT = Math.Max(0.0, impactState.TimeS);
            if (targetT <= 1e-6) return 0.0;

            double stepDt = Time.fixedDeltaTime / Mathf.Max(1, _world != null ? _world.SubStepsPerFixedUpdate : 3);
            if (stepDt <= 1e-5) stepDt = 0.0066667;

            EnvironmentSpec curEnv = _world != null ? _world.CurrentEnvironment : EnvironmentSpec.SeaLevel;
            EnvironmentSpec zeroWindEnv = curEnv;
            zeroWindEnv.WindMps = BallisticVec3.Zero;

            ProjectileState zeroSt = fl.InitialState;
            double t = 0.0;
            int guard = 0;
            while (t < targetT - 1e-7 && zeroSt.Active && guard++ < 20000)
            {
                double dt = Math.Min(stepDt, targetT - t);
                BallisticMath.StepRk4(ref zeroSt, in fl.Shot, in zeroWindEnv, dt);
                t += dt;
            }

            double withWindX;
            if (!ignoreActualX)
            {
                withWindX = impactState.Position.X;
            }
            else
            {
                ProjectileState windSt = fl.InitialState;
                double tw = 0.0;
                int gw = 0;
                while (tw < targetT - 1e-7 && windSt.Active && gw++ < 20000)
                {
                    double dt = Math.Min(stepDt, targetT - tw);
                    BallisticMath.StepRk4(ref windSt, in fl.Shot, in curEnv, dt);
                    tw += dt;
                }
                withWindX = windSt.Position.X;
            }

            double driftIn = (withWindX - zeroSt.Position.X) / BallisticMath.MetersPerInch;
            return Math.Abs(driftIn) < 1e-4 ? 0.0 : driftIn;
        }

        private void HandleImpact(ProjectileImpactEvent evt)
        {
            double distYd = evt.Point.z / BallisticMath.MetersPerYard;
            double fps = evt.StateAtImpact.SpeedMps / BallisticMath.MetersPerFoot;
            double energyJ = evt.Impact.ImpactEnergyJ;
            double energyFtLb = energyJ * 0.737562;
            GroupSeriesKey projSetup = _projectileSetups.TryGetValue(evt.ProjectileId, out GroupSeriesKey sk) ? sk : BuildCurrentSetupKey();
            int projLoadIdx = projSetup.LoadIndex;
            Color32 haloColor = GetProjectileColor32(evt.ProjectileId);
            Color flashTint = GetProjectileColor(evt.ProjectileId);
            double diaM = _projectileDiametersM.TryGetValue(evt.ProjectileId, out double d)
                ? d
                : _presets[projLoadIdx].Ammo.BulletDiameterIn * BallisticMath.MetersPerInch;

            Vector3 inDir = new Vector3(
                (float)evt.StateAtImpact.Velocity.X,
                (float)evt.StateAtImpact.Velocity.Y,
                (float)evt.StateAtImpact.Velocity.Z);
            if (inDir.sqrMagnitude < 1e-4f) inDir = Vector3.forward;

            // 1. Check Over-Penetration Safety Barrier strike first
            if (_barrierColliderObj != null && evt.Collider != null && evt.Collider.gameObject == _barrierColliderObj)
            {
                bool pierced = evt.Impact.Outcome == ImpactOutcome.Penetrated;
                double retainedPct = energyJ > 1e-6 ? Math.Max(0.0, (evt.Impact.RemainingEnergyJ / energyJ) * 100.0) : 0.0;
                string bName = GetBarrierDisplayName();

                StampBarrierMark(evt.Point, diaM, haloColor, pierced);
                SpawnSurfaceFlash(evt.Point + new Vector3(0f, 0f, -0.03f), pierced ? 0.16f : 0.24f, pierced ? flashTint : new Color(1.0f, 0.88f, 0.35f, 0.95f));
                RangeVfxManager.ImpactVfxType barrierVfx = _barrierMode == BarrierMode.Drywall
                    ? RangeVfxManager.ImpactVfxType.DrywallDust
                    : (_barrierMode == BarrierMode.PineWood
                        ? RangeVfxManager.ImpactVfxType.WoodChips
                        : RangeVfxManager.ImpactVfxType.SteelSparks);
                _vfx?.SpawnImpactBurst(evt.Point, evt.Normal, inDir, barrierVfx, pierced);
                double barrierDriftIn = ComputeAerodynamicWindDriftInches(evt.ProjectileId, in evt.StateAtImpact, ignoreActualX: false);
                if (!pierced)
                {
                    _vfx?.RemoveBulletHead(evt.ProjectileId);
                    _activeFlights.Remove(evt.ProjectileId);
                }

                if (pierced)
                {
                    _projectileBarrierPasses[evt.ProjectileId] = new BarrierPassInfo
                    {
                        BarrierName = bName,
                        RetainedPct = retainedPct
                    };
                }

                _hasHit = true;
                _timedOut = false;
                _inFlight = _activeFlights.Count > 0;
                _hitTargetBoard = false;
                _hitBullseye = false;
                _hitBarrier = true;
                _hitBarrierName = bName;
                _piercedBarrier = pierced;
                _barrierRetainedPct = retainedPct;
                _hitTarget = bName;
                _hitRing = pierced ? $"PIERCED ({retainedPct:F0}% E)" : "STOPPED";
                _hitDistYd = distYd;
                _hitTofS = evt.StateAtImpact.TimeS;
                _hitSpeedFps = fps;
                _hitEnergyFtLb = pierced ? evt.Impact.RemainingEnergyJ * 0.737562 : energyFtLb;
                _hitEnergyJ = pierced ? evt.Impact.RemainingEnergyJ : energyJ;
                _hitOutcome = evt.Impact.Outcome.ToString();
                _hitDriftIn = barrierDriftIn;
                _hitRadiusIn = 0.0;
                _impactSeq++;

                if (!pierced && evt.ProjectileId == _trackedProjectileId)
                {
                    _trackedPosition = evt.Point;
                }

                _impactSummary = pierced
                    ? $"PIERCED {bName} ({retainedPct:F0}% energy left) — continuing downrange!"
                    : $"STOPPED by {bName} @ {distYd:F1} yd ({energyFtLb:F0} ft-lb absorbed)";

                EmitTelemetry();
                return;
            }

            // 2. Check Bullseye Target Board or Ground/Berm strike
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

            bool cameThroughBarrier = _projectileBarrierPasses.TryGetValue(evt.ProjectileId, out BarrierPassInfo passInfo);
            double driftIn = ComputeAerodynamicWindDriftInches(evt.ProjectileId, in evt.StateAtImpact, ignoreActualX: cameThroughBarrier);

            _vfx?.RemoveBulletHead(evt.ProjectileId);
            _activeFlights.Remove(evt.ProjectileId);

            if (isTargetBoard)
            {
                GroupSeriesKey recordedSetup = cameThroughBarrier
                    ? projSetup
                    : new GroupSeriesKey(projSetup.LoadIndex, 0, projSetup.WindMph, projSetup.HighHotAir, projSetup.Suppressor, projSetup.MuzzleBrake);
                int recordedSlot = GetOrAssignColorSlot(recordedSetup);
                Color32 holeHalo = StringHaloColors[recordedSlot];
                Color holeFlash = new Color(holeHalo.r / 255f, holeHalo.g / 255f, holeHalo.b / 255f, 1f);

                ringLabel = StampTargetBulletHole(
                    ref _targets[hitTargetIdx],
                    evt.Point,
                    diaM,
                    holeHalo,
                    out isBullseye,
                    out radiusIn,
                    out float offsetXIn,
                    out float offsetYIn);
                RecordTargetGroupHit(hitTargetIdx, recordedSetup, offsetXIn, offsetYIn);
                RefreshTargetFaceWithGroupOverlays(hitTargetIdx);
                _targets[hitTargetIdx].FlashTimer = 0.4f;
                _targets[hitTargetIdx].ShudderTimer = 0.32f;
                SpawnTargetHitFlash(_targets[hitTargetIdx], evt.Point, isBullseye, holeFlash);
                if (isBullseye)
                {
                    _vfx?.SpawnImpactBurst(evt.Point, Vector3.back, inDir, RangeVfxManager.ImpactVfxType.SteelSparks, false);
                }
            }
            else
            {
                _vfx?.SpawnImpactBurst(evt.Point, evt.Normal, inDir, RangeVfxManager.ImpactVfxType.DirtPlume, false);
                SpawnMissMarker(evt.Point);
            }

            _hasHit = true;
            _timedOut = false;
            _inFlight = _activeFlights.Count > 0;
            _hitTargetBoard = isTargetBoard;
            _hitBullseye = isBullseye;
            _hitBarrier = false;
            _hitBarrierName = cameThroughBarrier ? passInfo.BarrierName : "";
            _piercedBarrier = cameThroughBarrier;
            _barrierRetainedPct = cameThroughBarrier ? passInfo.RetainedPct : 0.0;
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

            if (isTargetBoard)
            {
                _impactSummary = cameThroughBarrier
                    ? $"Pierced {passInfo.BarrierName} ({passInfo.RetainedPct:F0}% E) → {ringLabel} on {_hitTarget}"
                    : $"{ringLabel} on {_hitTarget} ({radiusIn:F1}\" off center) | {fps:F0} fps";
            }
            else
            {
                _impactSummary = $"Hit {_hitTarget} @ {distYd:F1} yd | {evt.StateAtImpact.TimeS:F2}s | {fps:F0} fps";
            }

            EmitTelemetry();
        }

        private void SpawnTargetHitFlash(TargetStation station, Vector3 worldHit, bool isBullseye, Color tint)
        {
            float faceZ = station.Position.z - 0.068f;
            float half = station.SizeM * 0.48f;
            float clampedX = Mathf.Clamp(worldHit.x, station.Position.x - half, station.Position.x + half);
            float clampedY = Mathf.Clamp(worldHit.y, station.Position.y - half, station.Position.y + half);
            float baseScale = Mathf.Clamp(station.SizeM * (isBullseye ? 0.16f : 0.11f), 0.055f, 0.22f);
            Color col = isBullseye ? new Color(1.0f, 0.94f, 0.45f, 0.95f) : new Color(tint.r, tint.g, tint.b, 0.9f);
            SpawnSurfaceFlash(new Vector3(clampedX, clampedY, faceZ), baseScale, col);
        }

        private void SpawnSurfaceFlash(Vector3 pos, float baseScale, Color col)
        {
            GameObject flash = GameObject.CreatePrimitive(PrimitiveType.Quad);
            flash.name = "SurfaceHitFlash";
            Collider colComp = flash.GetComponent<Collider>();
            if (colComp != null) Destroy(colComp);
            flash.transform.position = pos;
            flash.transform.rotation = Quaternion.identity;
            flash.transform.localScale = new Vector3(baseScale, baseScale, 1f);

            Material mat = new Material(_unlitSpriteShader);
            mat.mainTexture = _flashTexture;
            mat.color = col;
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
            foreach (TrailTrack track in _trails.Values)
            {
                if (track.Lr != null) Destroy(track.Lr.gameObject);
            }
            _trails.Clear();
            _activeFlights.Clear();
            _trailOrder.Clear();
            _projectileDiametersM.Clear();
            _projectileSetups.Clear();
            _projectileBarrierPasses.Clear();
            _setupColorSlots.Clear();
            _targetGroups.Clear();
            _firedSetupOrder.Clear();

            while (_impactMarkers.Count > 0)
            {
                GameObject m = _impactMarkers.Dequeue();
                if (m != null) Destroy(m);
            }
            ClearImpactFlashes();
            _vfx?.ClearAll();

            if (_targets != null)
            {
                for (int i = 0; i < _targets.Length; i++)
                {
                    ResetTargetTexture(ref _targets[i]);
                }
            }

            PositionAndResetBarrier();

            _hasTrackedProjectile = false;
            _inFlight = false;
            _timedOut = false;
            _hasHit = false;
            _hitTargetBoard = false;
            _hitBullseye = false;
            _hitBarrier = false;
            _piercedBarrier = false;
            _hitRing = "";
            _impactSummary = "Range, targets & groups cleared.";
            EmitTelemetry();
        }

        private bool IsScopeActuallyVisible()
        {
            return _scopeEnabled && _cameraMode != CameraMode.TargetSpotter && !_isHighArc;
        }

        private float GetEffectiveCanvasDpr()
        {
            if (_jsCanvasDpr > 0.25f) return _jsCanvasDpr;
            float domDpr = Downrange_GetCanvasDpr();
            return domDpr > 0.25f ? Mathf.Clamp(domDpr, 0.5f, 4.0f) : 1.0f;
        }

        private void UpdateScopeCamera(bool forceEmit)
        {
            if (_scopeCam == null || _targets == null || _targets.Length == 0) return;

            bool visible = IsScopeActuallyVisible();
            _scopeCam.enabled = visible;

            int sw = Mathf.Max(1, Screen.width);
            int sh = Mathf.Max(1, Screen.height);
            float dpr = GetEffectiveCanvasDpr();
            bool sizeChanged = (sw != _lastScreenW || sh != _lastScreenH || Mathf.Abs(dpr - _lastScopeDpr) > 0.01f);
            _lastScreenW = sw;
            _lastScreenH = sh;
            _lastScopeDpr = dpr;

            // Clamp inset box & margin in CSS pixels, then scale to device pixels so DPR 1/2/3 match consistently
            float cssW = sw / dpr;
            float cssH = sh / dpr;
            float marginCss = Mathf.Clamp(Mathf.Min(cssW, cssH) * 0.028f, 8f, 16f);
            float boxCss = Mathf.Min(cssW * 0.38f, cssH * 0.44f);
            boxCss = Mathf.Clamp(boxCss, 96f, 260f);

            float marginPx = marginCss * dpr;
            float boxPx = boxCss * dpr;

            float wNorm = boxPx / sw;
            float hNorm = boxPx / sh;
            float xNorm = 1f - wNorm - (marginPx / sw);
            float yNorm = 1f - hNorm - (marginPx / sh);

            _scopeCam.rect = new Rect(xNorm, yNorm, wNorm, hNorm);

            _scopeLeftPct = xNorm * 100f;
            _scopeTopPct = (1f - (yNorm + hNorm)) * 100f;
            _scopeWidthPct = wNorm * 100f;
            _scopeHeightPct = hNorm * 100f;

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
            if (_presets.Count == 0 || _emitter == null || _targets == null || _targets.Length == 0) return;
            LoadPreset cur = _presets[_selectedLoad];
            EffectiveShot eff = _emitter.ResolveCurrentShot();
            TargetStation selTarget = _targets[_selectedTargetIndex];

            TelemetryPayload payload = new TelemetryPayload
            {
                ready = _isReady,
                loadIndex = _selectedLoad,
                loadLabel = cur.Label,
                firearmLabel = cur.FirearmLabel,
                currentLoadColorHex = PeekCurrentSetupColorHex(),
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
                holdZero = _holdZero,
                barrierMode = (int)_barrierMode,
                barrierName = GetBarrierDisplayName(),
                pitchDeg = _pitchDeg,
                yawDeg = _yawDeg,
                crosswindMph = _crosswindMph,
                highHotAir = _highHotAir,
                suppressor = _suppressor,
                muzzleBrake = _muzzleBrake,
                slowMo = _slowMo,
                goldenHour = _goldenHour,
                groupRings = _groupRings,
                cameraMode = (int)_cameraMode,
                scopeEnabled = _scopeEnabled,
                scopeVisible = IsScopeActuallyVisible(),
                scopeLeftPct = _scopeLeftPct,
                scopeTopPct = _scopeTopPct,
                scopeWidthPct = _scopeWidthPct,
                scopeHeightPct = _scopeHeightPct,
                shotSummary = _shotSummary,
                impactSummary = _impactSummary,
                inFlight = _inFlight,
                timedOut = _timedOut,
                flightDistYd = _flightDistYd,
                flightAltFt = _flightAltFt,
                flightTofS = _flightTofS,
                hasHit = _hasHit,
                hitTargetBoard = _hitTargetBoard,
                hitBullseye = _hitBullseye,
                hitBarrier = _hitBarrier,
                hitBarrierName = _hitBarrierName,
                piercedBarrier = _piercedBarrier,
                barrierRetainedPct = _barrierRetainedPct,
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
                impactSeq = _impactSeq,
                groups = BuildSelectedTargetGroups()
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
                        float t = _targets[i].FlashTimer / 0.4f;
                        if (_targets[i].FrameRenderer != null)
                        {
                            _targets[i].FrameRenderer.material.color = Color.Lerp(_targets[i].FrameBaseColor, new Color(0.98f, 0.85f, 0.30f), t);
                        }
                    }
                    if (_targets[i].ShudderTimer > 0f && _targets[i].VisualPivot != null)
                    {
                        _targets[i].ShudderTimer = Mathf.Max(0f, _targets[i].ShudderTimer - dt);
                        float s = _targets[i].ShudderTimer / 0.32f;
                        float pitchKick = Mathf.Sin((1f - s) * Mathf.PI * 3.5f) * s * 2.8f;
                        _targets[i].VisualPivot.localRotation = Quaternion.Euler(pitchKick, 0f, 0f);
                    }
                }
            }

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

            float udt = Time.unscaledDeltaTime;
            float recoilDecay = Mathf.Exp(-14f * udt);
            _recoilPitch *= recoilDecay;
            _recoilKickZ *= recoilDecay;
            if (_recoilPitch < 0.002f) _recoilPitch = 0f;
            if (_recoilKickZ < 0.0005f) _recoilKickZ = 0f;

            _firearmRig?.Tick(udt);
            _art?.UpdateAtmosphere(_crosswindMph, Time.unscaledTime, _cam);
            _vfx?.Tick(Time.deltaTime, udt, _cam);

            // Live airborne telemetry (~4 Hz) and explicit 60 s timeout notice if BallisticWorld retires a shot silently
            if (_world != null && _world.ActiveCount == 0 && _activeFlights.Count > 0)
            {
                foreach (int remId in _activeFlights.Keys)
                {
                    _vfx?.RemoveBulletHead(remId);
                }
                _activeFlights.Clear();
                _inFlight = false;
                if (!_hasHit)
                {
                    _timedOut = true;
                    _shotSummary = $"Shot timed out after {_world.MaxFlightTimeSeconds:F0} s ({_flightDistYd:F0} yd downrange).";
                    EmitTelemetry();
                }
            }
            else if (_activeFlights.TryGetValue(_trackedProjectileId, out ActiveFlightInfo trackedFl))
            {
                _inFlight = true;
                _flightDistYd = trackedFl.LastPos.z / BallisticMath.MetersPerYard;
                _flightAltFt = Math.Max(0.0, trackedFl.LastPos.y / BallisticMath.MetersPerFoot);
                _flightTofS = trackedFl.SimTimeS;
                _flightUiTimer += udt;
                if (!_hasHit && _flightUiTimer >= 0.25f)
                {
                    _flightUiTimer = 0f;
                    EmitTelemetry();
                }
            }

            UpdateCamera();
            if (_art != null && _cam != null)
            {
                if (_art.SkyDomeTransform != null) _art.SkyDomeTransform.position = _cam.transform.position;
                if (_art.CloudLayerTransform != null) _art.CloudLayerTransform.position = new Vector3(_cam.transform.position.x, 0f, _cam.transform.position.z);
            }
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
                    if (_isHighArc && _hasTrackedProjectile)
                    {
                        float zTrack = Mathf.Max(260f, _trackedPosition.z);
                        float dOut = Mathf.Clamp(440f + _trackedPosition.z * 0.28f, 440f, 1450f);
                        float camY = Mathf.Clamp(115f + _trackedPosition.y * 0.35f, 115f, 480f);
                        float lookY = Mathf.Clamp(45f + _trackedPosition.y * 0.55f, 20f, 620f);
                        desiredPos = new Vector3(-dOut, camY, zTrack * 0.85f);
                        lookAt = new Vector3(0f, lookY, zTrack);
                    }
                    else
                    {
                        float zFocus = _isHighArc ? 300f : Mathf.Max(55f, _targets[_selectedTargetIndex].Position.z * 0.52f);
                        float distOut = _isHighArc ? 440f : Mathf.Max(56f, _targets[_selectedTargetIndex].Position.z * 0.62f);
                        desiredPos = new Vector3(-distOut, _isHighArc ? 115f : 34f, zFocus - (_isHighArc ? 0f : 16f));
                        lookAt = new Vector3(0f, _isHighArc ? 55f : 3.5f, zFocus);
                    }
                    break;

                case CameraMode.TargetSpotter:
                    TargetStation st = _targets[_selectedTargetIndex];
                    Vector3 tp = st.Position;
                    if (_barrierMode != BarrierMode.None && !_isHighArc)
                    {
                        // Angle slightly from the side when a barrier is active so you see BOTH the barrier AND the bullseye behind it!
                        desiredPos = new Vector3(tp.x + 4.2f, tp.y + 0.9f, tp.z - 6.8f);
                        lookAt = new Vector3(tp.x, tp.y, tp.z - 2.2f);
                    }
                    else
                    {
                        float spotDist = Mathf.Max(1.8f, st.SizeM * 2.5f);
                        desiredPos = new Vector3(tp.x + st.SizeM * 0.35f, tp.y + 0.15f, tp.z - spotDist);
                        lookAt = tp;
                    }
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

                default: // Bench — three-quarter benchrest perspective showcasing firearm, bench props & clear firing lane
                    desiredPos = new Vector3(0.28f, 1.84f, -1.90f);
                    if (_isHighArc)
                    {
                        lookAt = new Vector3(0f, 12f, 22f);
                    }
                    else
                    {
                        lookAt = _targets[_selectedTargetIndex].Position;
                    }
                    break;
            }

            float lerpT = 1f - Mathf.Exp(-6f * Time.unscaledDeltaTime);
            _camBasePos = Vector3.Lerp(_camBasePos, desiredPos, lerpT);
            Quaternion targetRot = Quaternion.LookRotation((lookAt - _camBasePos).normalized, Vector3.up);
            _camBaseRot = Quaternion.Slerp(_camBaseRot, targetRot, lerpT);

            if (_cameraMode == CameraMode.Bench)
            {
                _cam.transform.position = _camBasePos - (_camBaseRot * Vector3.forward) * _recoilKickZ;
                _cam.transform.rotation = _camBaseRot * Quaternion.Euler(-_recoilPitch, 0f, 0f);
            }
            else
            {
                _cam.transform.position = _camBasePos;
                _cam.transform.rotation = _camBaseRot;
            }
        }
    }
}
