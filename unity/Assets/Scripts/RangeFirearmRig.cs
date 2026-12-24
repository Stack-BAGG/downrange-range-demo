using System;
using UnityEngine;

namespace StackBAGG.Downrange.WebDemo
{
    public enum FirearmVisualStyle
    {
        Carbine = 0,
        BoltRifle = 1,
        Shotgun = 2,
        Pistol = 3,
        Revolver = 4
    }

    /// <summary>
    /// Stylized zero-asset procedural 3D benchrest firearm rig anchored cleanly to the exact muzzle boreline.
    /// Automatically switches between 5 silhouettes (Carbine, Bolt Rifle, Shotgun, Semi-Auto Pistol, Revolver),
    /// tracks elevation/azimuth (including 33 deg safety arc), visibly mounts Suppressor & Muzzle Brake,
    /// and recoils rearward + pitches up proportionally to impulse on every shot.
    /// </summary>
    public sealed class RangeFirearmRig : IDisposable
    {
        private readonly GameObject _aimPivot;
        private readonly Transform _recoilRoot;

        private readonly GameObject[] _styleRoots = new GameObject[5];
        private readonly GameObject _suppressorObj;
        private readonly GameObject _brakeObj;

        private readonly Material _matteMetalMat;
        private readonly Material _bluedSteelMat;
        private readonly Material _brushedSteelMat;
        private readonly Material _polymerMat;
        private readonly Material _walnutMat;
        private readonly Material _tacticalStockMat;
        private readonly Material _titaniumMat;
        private readonly Material _opticLensMat;
        private readonly Material _brassBeadMat;

        private FirearmVisualStyle _currentStyle = FirearmVisualStyle.Carbine;
        private bool _hasSuppressor;
        private bool _hasBrake;
        private float _recoilBackZ;
        private float _recoilFlipDeg;
        private float _muzzleLocalZ;
        private Vector3 _ejectLocalPos = new Vector3(0.032f, 0.012f, -0.45f);

        private Renderer[] _boltStockRenderers;

        public bool EjectsShells => _currentStyle != FirearmVisualStyle.Revolver;
        public bool IsShotgun => _currentStyle == FirearmVisualStyle.Shotgun;

        public RangeFirearmRig(RangeProceduralArt art, Vector3 muzzleWorldPos)
        {
            _matteMetalMat = art.CreateSolidPbrMaterial(new Color(0.14f, 0.16f, 0.19f), 0.44f, 0.72f);
            _bluedSteelMat = art.CreateSolidPbrMaterial(new Color(0.11f, 0.13f, 0.17f), 0.62f, 0.82f);
            _brushedSteelMat = art.CreateSolidPbrMaterial(new Color(0.58f, 0.61f, 0.66f), 0.68f, 0.85f);
            _polymerMat = art.CreateSolidPbrMaterial(new Color(0.16f, 0.17f, 0.19f), 0.18f, 0.05f);
            _walnutMat = art.CreateWoodMaterial(new Vector2(2f, 1f), new Color(0.54f, 0.34f, 0.20f));
            _tacticalStockMat = art.CreateSolidPbrMaterial(new Color(0.24f, 0.28f, 0.24f), 0.16f, 0.08f);
            _titaniumMat = art.CreateSolidPbrMaterial(new Color(0.26f, 0.28f, 0.30f), 0.50f, 0.78f);
            _opticLensMat = art.CreateSolidPbrMaterial(new Color(0.12f, 0.32f, 0.46f), 0.90f, 0.35f);
            _brassBeadMat = art.CreateSolidPbrMaterial(new Color(0.92f, 0.76f, 0.24f), 0.75f, 0.90f);

            _aimPivot = new GameObject("BenchFirearmRig");
            _aimPivot.transform.position = muzzleWorldPos;

            GameObject recoilGo = new GameObject("RecoilRoot");
            recoilGo.transform.SetParent(_aimPivot.transform, false);
            _recoilRoot = recoilGo.transform;

            _styleRoots[(int)FirearmVisualStyle.Carbine] = BuildCarbine(_recoilRoot);
            _styleRoots[(int)FirearmVisualStyle.BoltRifle] = BuildBoltRifle(_recoilRoot);
            _styleRoots[(int)FirearmVisualStyle.Shotgun] = BuildShotgun(_recoilRoot);
            _styleRoots[(int)FirearmVisualStyle.Pistol] = BuildPistol(_recoilRoot);
            _styleRoots[(int)FirearmVisualStyle.Revolver] = BuildRevolver(_recoilRoot);

            _suppressorObj = BuildSuppressor(_recoilRoot);
            _brakeObj = BuildMuzzleBrake(_recoilRoot);

            Configure(FirearmVisualStyle.Carbine, tacticalBolt: false, suppressor: false, muzzleBrake: false);
        }

        public void Dispose()
        {
            if (_aimPivot != null) UnityEngine.Object.Destroy(_aimPivot);
            DestroyMat(_matteMetalMat);
            DestroyMat(_bluedSteelMat);
            DestroyMat(_brushedSteelMat);
            DestroyMat(_polymerMat);
            DestroyMat(_walnutMat);
            DestroyMat(_tacticalStockMat);
            DestroyMat(_titaniumMat);
            DestroyMat(_opticLensMat);
            DestroyMat(_brassBeadMat);
        }

        private static void DestroyMat(Material m)
        {
            if (m != null) UnityEngine.Object.Destroy(m);
        }

        public void Configure(FirearmVisualStyle style, bool tacticalBolt, bool suppressor, bool muzzleBrake)
        {
            _currentStyle = style;
            _hasSuppressor = suppressor;
            _hasBrake = muzzleBrake;

            for (int i = 0; i < _styleRoots.Length; i++)
            {
                if (_styleRoots[i] != null)
                {
                    _styleRoots[i].SetActive(i == (int)style);
                }
            }

            if (style == FirearmVisualStyle.BoltRifle && _boltStockRenderers != null)
            {
                Material stockMat = tacticalBolt ? _tacticalStockMat : _walnutMat;
                for (int i = 0; i < _boltStockRenderers.Length; i++)
                {
                    if (_boltStockRenderers[i] != null) _boltStockRenderers[i].sharedMaterial = stockMat;
                }
            }

            switch (style)
            {
                case FirearmVisualStyle.Carbine:
                    _muzzleLocalZ = 0.0f;
                    _ejectLocalPos = new Vector3(0.032f, 0.008f, -0.45f);
                    break;
                case FirearmVisualStyle.BoltRifle:
                    _muzzleLocalZ = 0.05f;
                    _ejectLocalPos = new Vector3(0.034f, 0.012f, -0.54f);
                    break;
                case FirearmVisualStyle.Shotgun:
                    _muzzleLocalZ = 0.08f;
                    _ejectLocalPos = new Vector3(0.032f, 0.005f, -0.52f);
                    break;
                case FirearmVisualStyle.Pistol:
                    _muzzleLocalZ = -0.02f;
                    _ejectLocalPos = new Vector3(0.022f, 0.016f, -0.11f);
                    break;
                default: // Revolver
                    _muzzleLocalZ = -0.02f;
                    _ejectLocalPos = new Vector3(0.025f, 0.005f, -0.14f);
                    break;
            }

            // Position & toggle muzzle attachments cleanly at bare muzzle tip
            bool showBrake = muzzleBrake && !suppressor;
            if (_brakeObj != null)
            {
                _brakeObj.SetActive(showBrake);
                _brakeObj.transform.localPosition = new Vector3(0f, 0f, _muzzleLocalZ + 0.030f);
            }
            if (_suppressorObj != null)
            {
                _suppressorObj.SetActive(suppressor);
                _suppressorObj.transform.localPosition = new Vector3(0f, 0f, _muzzleLocalZ + 0.084f);
            }
        }

        public void SetAim(float pitchDeg, float yawDeg)
        {
            if (_aimPivot != null)
            {
                _aimPivot.transform.rotation = Quaternion.Euler(-pitchDeg, yawDeg, 0f);
            }
        }

        public void ApplyRecoil(float recoilNs)
        {
            float s = Mathf.Sqrt(Mathf.Max(0.4f, recoilNs));
            _recoilBackZ = Mathf.Min(0.095f, _recoilBackZ + Mathf.Clamp(s * 0.022f, 0.012f, 0.075f));
            _recoilFlipDeg = Mathf.Min(9.5f, _recoilFlipDeg + Mathf.Clamp(s * 2.1f, 1.0f, 7.2f));
        }

        public void Tick(float unscaledDt)
        {
            if (_recoilRoot == null) return;
            float decay = Mathf.Exp(-15f * unscaledDt);
            _recoilBackZ *= decay;
            _recoilFlipDeg *= decay;
            if (_recoilBackZ < 0.0004f) _recoilBackZ = 0f;
            if (_recoilFlipDeg < 0.01f) _recoilFlipDeg = 0f;

            _recoilRoot.localPosition = new Vector3(0f, 0f, -_recoilBackZ);
            _recoilRoot.localRotation = Quaternion.Euler(-_recoilFlipDeg, 0f, 0f);
        }

        public Vector3 GetVisualMuzzleWorldPos()
        {
            if (_recoilRoot == null) return Vector3.zero;
            float tipZ = _muzzleLocalZ + (_hasSuppressor ? 0.172f : (_hasBrake ? 0.064f : 0.01f));
            return _recoilRoot.TransformPoint(new Vector3(0f, 0f, tipZ));
        }

        public Vector3 GetEjectionPortWorldPos()
        {
            if (_recoilRoot == null) return Vector3.zero;
            return _recoilRoot.TransformPoint(_ejectLocalPos);
        }

        public Vector3 GetRightDir()
        {
            return _aimPivot != null ? _aimPivot.transform.right : Vector3.right;
        }

        // ===== Procedural Platform Builders (Boreline along local +Z, muzzle near z=0) =====

        private GameObject BuildCarbine(Transform parent)
        {
            GameObject root = new GameObject("Style_Carbine");
            root.transform.SetParent(parent, false);

            // Free-float barrel along Z (-0.38..0.0)
            AddCylZ(root.transform, "Barrel", new Vector3(0f, 0f, -0.19f), 0.011f, 0.39f, _bluedSteelMat);
            // Ventilated tactical handguard
            AddBox(root.transform, "Handguard", new Vector3(0f, -0.005f, -0.23f), new Vector3(0.044f, 0.050f, 0.27f), _matteMetalMat);
            // Upper & lower receiver
            AddBox(root.transform, "UpperReceiver", new Vector3(0f, 0.006f, -0.46f), new Vector3(0.046f, 0.052f, 0.21f), _matteMetalMat);
            AddBox(root.transform, "LowerReceiver", new Vector3(0f, -0.030f, -0.47f), new Vector3(0.042f, 0.042f, 0.18f), _matteMetalMat);
            // Top Picatinny rail
            AddBox(root.transform, "TopRail", new Vector3(0f, 0.036f, -0.35f), new Vector3(0.022f, 0.010f, 0.42f), _bluedSteelMat);
            // Curved 30-rd magazine
            GameObject mag = AddBox(root.transform, "Magazine", new Vector3(0f, -0.115f, -0.415f), new Vector3(0.028f, 0.145f, 0.062f), _polymerMat);
            mag.transform.localRotation = Quaternion.Euler(11f, 0f, 0f);
            // Angled pistol grip
            GameObject grip = AddBox(root.transform, "PistolGrip", new Vector3(0f, -0.095f, -0.545f), new Vector3(0.032f, 0.105f, 0.044f), _polymerMat);
            grip.transform.localRotation = Quaternion.Euler(-22f, 0f, 0f);
            // Buffer tube & collapsible buttstock
            AddCylZ(root.transform, "BufferTube", new Vector3(0f, 0.002f, -0.66f), 0.017f, 0.20f, _matteMetalMat);
            AddBox(root.transform, "Buttstock", new Vector3(0f, -0.024f, -0.755f), new Vector3(0.044f, 0.115f, 0.165f), _polymerMat);
            // Low-power variable optic (LPVO) + mount
            AddBox(root.transform, "OpticMount", new Vector3(0f, 0.052f, -0.45f), new Vector3(0.026f, 0.024f, 0.09f), _matteMetalMat);
            AddCylZ(root.transform, "OpticTube", new Vector3(0f, 0.072f, -0.46f), 0.018f, 0.22f, _bluedSteelMat);
            AddCylZ(root.transform, "OpticLens", new Vector3(0f, 0.072f, -0.348f), 0.015f, 0.006f, _opticLensMat);

            return root;
        }

        private GameObject BuildBoltRifle(Transform parent)
        {
            GameObject root = new GameObject("Style_BoltRifle");
            root.transform.SetParent(parent, false);

            // Long heavy tapered barrel (-0.46..+0.05)
            AddCylZ(root.transform, "Barrel", new Vector3(0f, 0f, -0.205f), 0.012f, 0.51f, _bluedSteelMat);
            // Cylindrical bolt-action receiver
            AddCylZ(root.transform, "Receiver", new Vector3(0f, 0f, -0.53f), 0.020f, 0.21f, _bluedSteelMat);
            // Protruding right-side bolt handle + knob
            GameObject handle = AddBox(root.transform, "BoltHandle", new Vector3(0.036f, -0.006f, -0.59f), new Vector3(0.048f, 0.010f, 0.012f), _brushedSteelMat);
            handle.transform.localRotation = Quaternion.Euler(0f, 0f, -24f);
            AddSphere(root.transform, "BoltKnob", new Vector3(0.062f, -0.020f, -0.59f), 0.018f, _bluedSteelMat);

            // Stock assembly (swappable walnut vs tactical olive)
            GameObject stockHolder = new GameObject("StockParts");
            stockHolder.transform.SetParent(root.transform, false);

            GameObject forend = AddBox(stockHolder.transform, "Forend", new Vector3(0f, -0.026f, -0.34f), new Vector3(0.046f, 0.044f, 0.44f), _walnutMat);
            GameObject grip = AddBox(stockHolder.transform, "GripWrist", new Vector3(0f, -0.056f, -0.61f), new Vector3(0.038f, 0.052f, 0.12f), _walnutMat);
            grip.transform.localRotation = Quaternion.Euler(-22f, 0f, 0f);
            GameObject butt = AddBox(stockHolder.transform, "Buttstock", new Vector3(0f, -0.042f, -0.78f), new Vector3(0.044f, 0.118f, 0.26f), _walnutMat);
            AddBox(root.transform, "RecoilPad", new Vector3(0f, -0.042f, -0.916f), new Vector3(0.045f, 0.118f, 0.018f), _polymerMat);

            _boltStockRenderers = new[]
            {
                forend.GetComponent<Renderer>(),
                grip.GetComponent<Renderer>(),
                butt.GetComponent<Renderer>()
            };

            // Precision magnified rifle scope + twin rings
            AddBox(root.transform, "RingFront", new Vector3(0f, 0.036f, -0.45f), new Vector3(0.028f, 0.038f, 0.018f), _matteMetalMat);
            AddBox(root.transform, "RingRear", new Vector3(0f, 0.036f, -0.58f), new Vector3(0.028f, 0.038f, 0.018f), _matteMetalMat);
            AddCylZ(root.transform, "ScopeBody", new Vector3(0f, 0.054f, -0.51f), 0.016f, 0.30f, _bluedSteelMat);
            AddCylZ(root.transform, "ScopeObjective", new Vector3(0f, 0.054f, -0.34f), 0.025f, 0.07f, _bluedSteelMat);
            AddCylZ(root.transform, "ScopeEye", new Vector3(0f, 0.054f, -0.655f), 0.021f, 0.055f, _bluedSteelMat);
            AddCylZ(root.transform, "ScopeLens", new Vector3(0f, 0.054f, -0.304f), 0.022f, 0.005f, _opticLensMat);

            return root;
        }

        private GameObject BuildShotgun(Transform parent)
        {
            GameObject root = new GameObject("Style_Shotgun");
            root.transform.SetParent(parent, false);

            // Long blued barrel + parallel under-barrel magazine tube + brass front bead
            AddCylZ(root.transform, "Barrel", new Vector3(0f, 0f, -0.20f), 0.013f, 0.56f, _bluedSteelMat);
            AddCylZ(root.transform, "MagTube", new Vector3(0f, -0.027f, -0.25f), 0.012f, 0.44f, _matteMetalMat);
            AddBox(root.transform, "BarrelClamp", new Vector3(0f, -0.014f, -0.05f), new Vector3(0.028f, 0.044f, 0.022f), _matteMetalMat);
            AddSphere(root.transform, "BrassBead", new Vector3(0f, 0.016f, 0.065f), 0.007f, _brassBeadMat);
            // Ribbed walnut pump forend
            AddCylZ(root.transform, "PumpForend", new Vector3(0f, -0.027f, -0.24f), 0.023f, 0.19f, _walnutMat);
            // Receiver
            AddBox(root.transform, "Receiver", new Vector3(0f, -0.012f, -0.55f), new Vector3(0.042f, 0.062f, 0.19f), _bluedSteelMat);
            // Walnut wrist & buttstock
            GameObject wrist = AddBox(root.transform, "Wrist", new Vector3(0f, -0.044f, -0.68f), new Vector3(0.036f, 0.048f, 0.11f), _walnutMat);
            wrist.transform.localRotation = Quaternion.Euler(-24f, 0f, 0f);
            AddBox(root.transform, "Buttstock", new Vector3(0f, -0.048f, -0.82f), new Vector3(0.042f, 0.118f, 0.24f), _walnutMat);
            AddBox(root.transform, "ButtPad", new Vector3(0f, -0.048f, -0.946f), new Vector3(0.043f, 0.118f, 0.016f), _polymerMat);

            return root;
        }

        private GameObject BuildPistol(Transform parent)
        {
            GameObject root = new GameObject("Style_Pistol");
            root.transform.SetParent(parent, false);

            // Slide + barrel crown
            AddBox(root.transform, "Slide", new Vector3(0f, 0.004f, -0.11f), new Vector3(0.032f, 0.034f, 0.195f), _bluedSteelMat);
            AddCylZ(root.transform, "BarrelTip", new Vector3(0f, 0.002f, -0.014f), 0.008f, 0.025f, _brushedSteelMat);
            // Polymer lower frame + trigger guard
            AddBox(root.transform, "Frame", new Vector3(0f, -0.020f, -0.115f), new Vector3(0.030f, 0.022f, 0.180f), _polymerMat);
            AddBox(root.transform, "TriggerGuard", new Vector3(0f, -0.042f, -0.115f), new Vector3(0.016f, 0.028f, 0.056f), _polymerMat);
            // Ergonomic angled grip
            GameObject grip = AddBox(root.transform, "Grip", new Vector3(0f, -0.078f, -0.185f), new Vector3(0.030f, 0.115f, 0.052f), _polymerMat);
            grip.transform.localRotation = Quaternion.Euler(-18f, 0f, 0f);
            // High-visibility iron sights
            AddBox(root.transform, "FrontSight", new Vector3(0f, 0.025f, -0.025f), new Vector3(0.006f, 0.010f, 0.012f), _brassBeadMat);
            AddBox(root.transform, "RearSightL", new Vector3(-0.010f, 0.025f, -0.196f), new Vector3(0.007f, 0.009f, 0.010f), _matteMetalMat);
            AddBox(root.transform, "RearSightR", new Vector3(0.010f, 0.025f, -0.196f), new Vector3(0.007f, 0.009f, 0.010f), _matteMetalMat);

            return root;
        }

        private GameObject BuildRevolver(Transform parent)
        {
            GameObject root = new GameObject("Style_Revolver");
            root.transform.SetParent(parent, false);

            // Heavy ribbed barrel + underlug
            AddBox(root.transform, "BarrelRib", new Vector3(0f, -0.006f, -0.072f), new Vector3(0.020f, 0.036f, 0.125f), _brushedSteelMat);
            AddCylZ(root.transform, "BarrelTube", new Vector3(0f, 0.002f, -0.072f), 0.011f, 0.130f, _brushedSteelMat);
            AddBox(root.transform, "FrontSight", new Vector3(0f, 0.018f, -0.024f), new Vector3(0.006f, 0.012f, 0.016f), _matteMetalMat);
            // Top strap + frame + revolving cylinder
            AddBox(root.transform, "TopStrap", new Vector3(0f, 0.014f, -0.165f), new Vector3(0.024f, 0.014f, 0.078f), _brushedSteelMat);
            AddBox(root.transform, "LowerFrame", new Vector3(0f, -0.034f, -0.165f), new Vector3(0.022f, 0.026f, 0.076f), _brushedSteelMat);
            AddCylZ(root.transform, "Cylinder", new Vector3(0f, -0.008f, -0.162f), 0.022f, 0.048f, _brushedSteelMat);
            // Hammer spur + curved walnut revolver grip
            GameObject hammer = AddBox(root.transform, "Hammer", new Vector3(0f, 0.012f, -0.212f), new Vector3(0.010f, 0.026f, 0.016f), _matteMetalMat);
            hammer.transform.localRotation = Quaternion.Euler(-34f, 0f, 0f);
            GameObject grip = AddBox(root.transform, "WalnutGrip", new Vector3(0f, -0.075f, -0.228f), new Vector3(0.030f, 0.105f, 0.046f), _walnutMat);
            grip.transform.localRotation = Quaternion.Euler(-28f, 0f, 0f);

            return root;
        }

        private GameObject BuildSuppressor(Transform parent)
        {
            GameObject root = new GameObject("Attachment_Suppressor");
            root.transform.SetParent(parent, false);
            AddCylZ(root.transform, "CanBody", Vector3.zero, 0.020f, 0.168f, _titaniumMat);
            AddCylZ(root.transform, "MountCollar", new Vector3(0f, 0f, -0.076f), 0.022f, 0.022f, _matteMetalMat);
            AddCylZ(root.transform, "EndCap", new Vector3(0f, 0f, 0.084f), 0.017f, 0.008f, _bluedSteelMat);
            return root;
        }

        private GameObject BuildMuzzleBrake(Transform parent)
        {
            GameObject root = new GameObject("Attachment_MuzzleBrake");
            root.transform.SetParent(parent, false);
            AddBox(root.transform, "BrakeBody", Vector3.zero, new Vector3(0.032f, 0.026f, 0.062f), _matteMetalMat);
            AddBox(root.transform, "Port1", new Vector3(0f, 0f, -0.012f), new Vector3(0.034f, 0.013f, 0.014f), _bluedSteelMat);
            AddBox(root.transform, "Port2", new Vector3(0f, 0f, 0.014f), new Vector3(0.034f, 0.013f, 0.014f), _bluedSteelMat);
            return root;
        }

        private static GameObject AddBox(Transform parent, string name, Vector3 pos, Vector3 scale, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            Collider c = go.GetComponent<Collider>();
            if (c != null) UnityEngine.Object.Destroy(c);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            return go;
        }

        private static GameObject AddCylZ(Transform parent, string name, Vector3 pos, float radius, float length, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            Collider c = go.GetComponent<Collider>();
            if (c != null) UnityEngine.Object.Destroy(c);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            go.transform.localScale = new Vector3(radius * 2f, length * 0.5f, radius * 2f);
            go.GetComponent<Renderer>().sharedMaterial = mat;
            return go;
        }

        private static GameObject AddSphere(Transform parent, string name, Vector3 pos, float dia, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = name;
            Collider c = go.GetComponent<Collider>();
            if (c != null) UnityEngine.Object.Destroy(c);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = Vector3.one * dia;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            return go;
        }
    }
}
