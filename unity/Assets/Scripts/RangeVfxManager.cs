using System;
using System.Collections.Generic;
using UnityEngine;

namespace StackBAGG.Downrange.WebDemo
{
    /// <summary>
    /// Lightweight procedural VFX system for WebGL (zero ParticleSystemModule bloat):
    /// - Muzzle flash star + dynamic 55 ms warm Point Light illuminating bench & bay posts
    /// - Downwind propellant smoke puffs & spinning 3D ejected brass casings / red shotgun hulls
    /// - Velocity-stretched hot steel spark streaks, drywall dust, wood chips & dirt plumes
    /// - Flying copper tracer heads & supersonic Mach vapor rings in Slow-Mo / Follow views
    /// </summary>
    public sealed class RangeVfxManager : IDisposable
    {
        public enum ImpactVfxType
        {
            DrywallDust = 0,
            WoodChips = 1,
            SteelSparks = 2,
            DirtPlume = 3
        }

        private struct ParticleItem
        {
            public GameObject Go;
            public Material Mat;
            public Vector3 Vel;
            public float Gravity;
            public float Drag;
            public float Age;
            public float Duration;
            public float StartScale;
            public float EndScale;
            public Color BaseColor;
            public bool StretchAlongVel;
            public bool FixedFacing;
        }

        private struct EjectedCasing
        {
            public GameObject Go;
            public Vector3 Vel;
            public Vector3 SpinEuler;
            public float Age;
            public float Duration;
            public bool Bounced;
        }

        private readonly Shader _unlitShader;
        private readonly int _vfxLayer;
        private Texture2D _smokeTex;
        private Texture2D _flashStarTex;
        private Texture2D _vaporRingTex;
        private Material _bulletHeadMat;
        private Material _brassMat;
        private Material _shotHullMat;

        private Light _muzzleLight;
        private float _muzzleLightTimer;
        private float _muzzleLightPeak;
        private const float MuzzleLightDuration = 0.065f;

        private readonly List<ParticleItem> _particles = new List<ParticleItem>(120);
        private readonly List<EjectedCasing> _casings = new List<EjectedCasing>(24);
        private readonly Dictionary<int, Transform> _bulletHeads = new Dictionary<int, Transform>();
        private uint _rng = 987654321U;

        public RangeVfxManager(Shader unlitShader, int vfxLayer)
        {
            _unlitShader = unlitShader != null ? unlitShader : Shader.Find("Sprites/Default");
            _vfxLayer = vfxLayer;
            _smokeTex = GenerateSoftPuffTexture(64);
            _flashStarTex = GenerateMuzzleStarTexture(64);
            _vaporRingTex = GenerateVaporRingTexture(64);

            _bulletHeadMat = new Material(_unlitShader);
            _bulletHeadMat.color = new Color(1.0f, 0.78f, 0.32f, 1.0f);

            Shader std = Shader.Find("Standard");
            if (std == null) std = _unlitShader;
            _brassMat = new Material(std);
            _brassMat.color = new Color(0.90f, 0.72f, 0.24f, 1f);
            if (_brassMat.HasProperty("_Glossiness")) _brassMat.SetFloat("_Glossiness", 0.72f);
            if (_brassMat.HasProperty("_Metallic")) _brassMat.SetFloat("_Metallic", 0.88f);

            _shotHullMat = new Material(std);
            _shotHullMat.color = new Color(0.76f, 0.14f, 0.12f, 1f);
            if (_shotHullMat.HasProperty("_Glossiness")) _shotHullMat.SetFloat("_Glossiness", 0.38f);

            // Dynamic muzzle flash point light illuminating firearm, bench, and pavilion posts for ~55 ms
            GameObject lightGo = new GameObject("DynamicMuzzleLight");
            _muzzleLight = lightGo.AddComponent<Light>();
            _muzzleLight.type = LightType.Point;
            _muzzleLight.color = new Color(1.0f, 0.76f, 0.36f);
            _muzzleLight.range = 8.5f;
            _muzzleLight.intensity = 0f;
            _muzzleLight.shadows = LightShadows.None;
            _muzzleLight.enabled = false;
        }

        public void Dispose()
        {
            ClearAll();
            if (_smokeTex != null) UnityEngine.Object.Destroy(_smokeTex);
            if (_flashStarTex != null) UnityEngine.Object.Destroy(_flashStarTex);
            if (_vaporRingTex != null) UnityEngine.Object.Destroy(_vaporRingTex);
            if (_bulletHeadMat != null) UnityEngine.Object.Destroy(_bulletHeadMat);
            if (_brassMat != null) UnityEngine.Object.Destroy(_brassMat);
            if (_shotHullMat != null) UnityEngine.Object.Destroy(_shotHullMat);
            if (_muzzleLight != null) UnityEngine.Object.Destroy(_muzzleLight.gameObject);
        }

        public void SpawnMuzzleBlast(Vector3 muzzlePos, Vector3 forward, bool suppressed, bool braked, float recoilNs, float windMps)
        {
            float scale = Mathf.Clamp(0.24f + Mathf.Sqrt(Mathf.Max(0.5f, recoilNs)) * 0.13f, 0.24f, 0.68f);
            Vector3 flashPos = muzzlePos + forward * 0.10f;

            // 1. Primary amber-white muzzle flash star (dramatically suppressed when wearing a suppressor)
            float flashScale = suppressed ? scale * 0.28f : (braked ? scale * 1.12f : scale);
            Color flashCol = suppressed ? new Color(1.0f, 0.85f, 0.55f, 0.38f) : new Color(1.0f, 0.89f, 0.44f, 0.96f);
            SpawnQuad(flashPos, forward * 1.6f, 0f, 6f, 0.060f, flashScale * 0.68f, flashScale * 1.25f, flashCol, _flashStarTex, stretch: false, fixedFacing: false);

            // Side-vented muzzle brake flash plumes
            if (braked && !suppressed)
            {
                Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;
                SpawnQuad(flashPos + right * 0.12f, right * 4.8f, 0f, 8f, 0.065f, flashScale * 0.42f, flashScale * 0.88f, new Color(1.0f, 0.76f, 0.30f, 0.90f), _flashStarTex, stretch: true, fixedFacing: false);
                SpawnQuad(flashPos - right * 0.12f, -right * 4.8f, 0f, 8f, 0.065f, flashScale * 0.42f, flashScale * 0.88f, new Color(1.0f, 0.76f, 0.30f, 0.90f), _flashStarTex, stretch: true, fixedFacing: false);
            }

            // 2. Dynamic warm muzzle flash point light
            if (_muzzleLight != null)
            {
                _muzzleLight.transform.position = flashPos + Vector3.up * 0.08f;
                _muzzleLightPeak = suppressed
                    ? Mathf.Clamp(0.75f + scale * 0.6f, 0.7f, 1.3f)
                    : Mathf.Clamp(3.2f + scale * 3.6f, 3.2f, 6.0f);
                _muzzleLightTimer = MuzzleLightDuration;
                _muzzleLight.intensity = _muzzleLightPeak;
                _muzzleLight.enabled = true;
            }

            // 3. Soft rising propellant smoke puffs drifting with crosswind
            int puffCount = suppressed ? 2 : 3;
            for (int i = 0; i < puffCount; i++)
            {
                Vector3 drift = forward * Next(1.1f, 3.0f) + new Vector3(windMps * 0.35f + Next(-0.45f, 0.45f), Next(0.4f, 1.0f), Next(-0.25f, 0.25f));
                Color smokeCol = new Color(0.86f, 0.88f, 0.92f, suppressed ? 0.18f : 0.27f);
                SpawnQuad(flashPos + forward * (0.09f * i), drift, -0.4f, 2.2f, Next(0.45f, 0.85f), 0.12f, 0.60f + scale * 0.45f, smokeCol, _smokeTex, stretch: false, fixedFacing: false);
            }
        }

        public void SpawnEjectedCasing(Vector3 portPos, Vector3 rightDir, bool isShotgunHull)
        {
            if (_casings.Count >= 18)
            {
                if (_casings[0].Go != null) UnityEngine.Object.Destroy(_casings[0].Go);
                _casings.RemoveAt(0);
            }

            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = isShotgunHull ? "EjectedShotHull" : "EjectedBrass";
            go.layer = _vfxLayer;
            Collider col = go.GetComponent<Collider>();
            if (col != null) UnityEngine.Object.Destroy(col);
            go.transform.position = portPos;
            go.transform.rotation = Quaternion.Euler(Next(0f, 180f), Next(0f, 180f), Next(0f, 180f));
            go.transform.localScale = isShotgunHull
                ? new Vector3(0.021f, 0.034f, 0.021f)
                : new Vector3(0.011f, 0.022f, 0.011f);
            Renderer r = go.GetComponent<Renderer>();
            r.sharedMaterial = isShotgunHull ? _shotHullMat : _brassMat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            Vector3 rNorm = rightDir.sqrMagnitude > 0.01f ? rightDir.normalized : Vector3.right;
            Vector3 vel = rNorm * Next(1.45f, 2.35f) + Vector3.up * Next(1.15f, 1.85f) + Vector3.back * Next(0.15f, 0.55f);

            _casings.Add(new EjectedCasing
            {
                Go = go,
                Vel = vel,
                SpinEuler = new Vector3(Next(520f, 920f), Next(-480f, 480f), Next(460f, 840f)),
                Age = 0f,
                Duration = 2.0f,
                Bounced = false
            });
        }

        public void SpawnVaporRing(Vector3 pos, Vector3 forwardDir)
        {
            if (_particles.Count >= 95) return;
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = "SupersonicVaporRing";
            go.layer = _vfxLayer;
            Collider c = go.GetComponent<Collider>();
            if (c != null) UnityEngine.Object.Destroy(c);
            go.transform.position = pos;
            go.transform.rotation = Quaternion.LookRotation(forwardDir.sqrMagnitude > 1e-4f ? forwardDir.normalized : Vector3.forward, Vector3.up);
            go.transform.localScale = new Vector3(0.18f, 0.18f, 1f);

            Material mat = new Material(_unlitShader);
            mat.mainTexture = _vaporRingTex;
            Color col = new Color(0.84f, 0.94f, 1.0f, 0.36f);
            mat.color = col;
            Renderer r = go.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            _particles.Add(new ParticleItem
            {
                Go = go,
                Mat = mat,
                Vel = Vector3.zero,
                Gravity = 0f,
                Drag = 0f,
                Age = 0f,
                Duration = 0.24f,
                StartScale = 0.16f,
                EndScale = 0.85f,
                BaseColor = col,
                StretchAlongVel = false,
                FixedFacing = true
            });
        }

        public void SpawnImpactBurst(Vector3 point, Vector3 normal, Vector3 inDir, ImpactVfxType type, bool piercedExit)
        {
            Vector3 n = normal.sqrMagnitude > 0.001f ? normal.normalized : -inDir.normalized;

            if (type == ImpactVfxType.SteelSparks)
            {
                // Velocity-stretched molten orange-gold spark streaks bouncing off AR500 armor / bullseye steel
                for (int i = 0; i < 14; i++)
                {
                    Vector3 rand = new Vector3(Next(-1f, 1f), Next(-0.35f, 1.15f), Next(-1f, 1f)).normalized;
                    Vector3 dir = (n * 0.72f + rand * 0.92f).normalized;
                    float spd = Next(4.5f, 12.5f);
                    Color sparkCol = (i % 3 == 0)
                        ? new Color(1.0f, 0.98f, 0.72f, 1.0f)
                        : ((i % 3 == 1)
                            ? new Color(1.0f, 0.82f, 0.32f, 1.0f)
                            : new Color(1.0f, 0.48f, 0.12f, 0.96f));
                    SpawnQuad(point + n * 0.03f, dir * spd, 12.5f, 1.6f, Next(0.20f, 0.48f), 0.045f, 0.015f, sparkCol, _flashStarTex, stretch: true, fixedFacing: false);
                }
                return;
            }

            if (type == ImpactVfxType.DrywallDust)
            {
                int puffs = piercedExit ? 6 : 4;
                for (int i = 0; i < puffs; i++)
                {
                    bool exitSide = piercedExit && (i >= 3);
                    Vector3 baseDir = exitSide ? inDir.normalized : n;
                    Vector3 vel = baseDir * Next(1.2f, 4.2f) + new Vector3(Next(-1.2f, 1.2f), Next(-0.3f, 1.1f), Next(-0.6f, 0.6f));
                    Vector3 pos = point + (exitSide ? inDir.normalized * 0.08f : n * 0.04f);
                    SpawnQuad(pos, vel, 0.8f, 3.5f, Next(0.45f, 0.85f), 0.14f, 0.72f, new Color(0.96f, 0.95f, 0.92f, 0.55f), _smokeTex, stretch: false, fixedFacing: false);
                }
                return;
            }

            if (type == ImpactVfxType.WoodChips)
            {
                int count = piercedExit ? 8 : 5;
                for (int i = 0; i < count; i++)
                {
                    bool exitSide = piercedExit && (i >= 4);
                    Vector3 baseDir = exitSide ? inDir.normalized : n;
                    Vector3 vel = baseDir * Next(2.0f, 6.2f) + new Vector3(Next(-1.6f, 1.6f), Next(0.2f, 2.0f), Next(-0.8f, 0.8f));
                    Vector3 pos = point + (exitSide ? inDir.normalized * 0.08f : n * 0.04f);
                    Color col = (i % 2 == 0) ? new Color(0.84f, 0.66f, 0.40f, 0.92f) : new Color(0.76f, 0.68f, 0.52f, 0.55f);
                    SpawnQuad(pos, vel, 8.5f, 2.0f, Next(0.32f, 0.62f), 0.07f, 0.20f, col, _smokeTex, stretch: (i % 2 == 0), fixedFacing: false);
                }
                return;
            }

            // DirtPlume (berm / ground impact)
            for (int i = 0; i < 7; i++)
            {
                Vector3 vel = new Vector3(Next(-2.0f, 2.0f), Next(2.0f, 5.8f), Next(-2.0f, 2.0f));
                Color dirtCol = (i % 2 == 0) ? new Color(0.56f, 0.44f, 0.32f, 0.68f) : new Color(0.70f, 0.59f, 0.45f, 0.46f);
                SpawnQuad(point + Vector3.up * 0.08f, vel, 4.8f, 2.1f, Next(0.55f, 1.08f), 0.26f, 1.45f, dirtCol, _smokeTex, stretch: false, fixedFacing: false);
            }
        }

        public void UpdateBulletHead(int projectileId, Vector3 from, Vector3 to, bool highArcScale = false)
        {
            if (!_bulletHeads.TryGetValue(projectileId, out Transform tr) || tr == null)
            {
                GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                go.name = $"BulletHead_{projectileId}";
                go.layer = _vfxLayer;
                Collider col = go.GetComponent<Collider>();
                if (col != null) UnityEngine.Object.Destroy(col);
                Renderer r = go.GetComponent<Renderer>();
                r.sharedMaterial = _bulletHeadMat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                tr = go.transform;
                _bulletHeads[projectileId] = tr;
            }

            tr.localScale = highArcScale
                ? new Vector3(1.4f, 1.4f, 4.0f)
                : new Vector3(0.055f, 0.055f, 0.19f);
            tr.position = to;
            Vector3 seg = to - from;
            if (seg.sqrMagnitude > 1e-6f)
            {
                tr.rotation = Quaternion.LookRotation(seg.normalized, Vector3.up);
            }
        }

        public void RemoveBulletHead(int projectileId)
        {
            if (_bulletHeads.TryGetValue(projectileId, out Transform tr))
            {
                if (tr != null) UnityEngine.Object.Destroy(tr.gameObject);
                _bulletHeads.Remove(projectileId);
            }
        }

        public void Tick(float dt, float unscaledDt, Camera activeCam)
        {
            // 1. Decay dynamic muzzle flash light cleanly in real time
            if (_muzzleLight != null && _muzzleLightTimer > 0f)
            {
                _muzzleLightTimer = Mathf.Max(0f, _muzzleLightTimer - unscaledDt);
                if (_muzzleLightTimer <= 0f)
                {
                    _muzzleLight.intensity = 0f;
                    _muzzleLight.enabled = false;
                }
                else
                {
                    float u = _muzzleLightTimer / MuzzleLightDuration;
                    _muzzleLight.intensity = _muzzleLightPeak * u * u;
                }
            }

            // 2. Update spinning 3D ejected brass casings / shotgun hulls with bench bounce
            if (_casings.Count > 0)
            {
                const float benchTopY = 1.23f;
                for (int i = _casings.Count - 1; i >= 0; i--)
                {
                    EjectedCasing c = _casings[i];
                    c.Age += dt;
                    if (c.Age >= c.Duration || c.Go == null)
                    {
                        if (c.Go != null) UnityEngine.Object.Destroy(c.Go);
                        _casings.RemoveAt(i);
                        continue;
                    }

                    c.Vel += Vector3.down * (9.81f * dt);
                    Vector3 pos = c.Go.transform.position + c.Vel * dt;
                    // Bounce crisply if landing over the shooting bench surface
                    if (!c.Bounced && pos.y <= benchTopY && pos.x > -0.78f && pos.x < 1.05f && pos.z > -0.95f && pos.z < 0.52f)
                    {
                        pos.y = benchTopY;
                        c.Vel.y = Mathf.Abs(c.Vel.y) * 0.36f;
                        c.Vel.x *= 0.55f;
                        c.Vel.z *= 0.55f;
                        c.SpinEuler *= 0.45f;
                        c.Bounced = true;
                    }
                    else if (pos.y < 0.06f)
                    {
                        pos.y = 0.06f;
                        c.Vel *= 0.2f;
                        c.SpinEuler *= 0.1f;
                    }

                    c.Go.transform.position = pos;
                    c.Go.transform.Rotate(c.SpinEuler * dt, Space.Self);
                    _casings[i] = c;
                }
            }

            // 3. Update billboard / velocity-stretched spark & dust quads
            if (_particles.Count == 0) return;
            Quaternion camRot = activeCam != null ? activeCam.transform.rotation : Quaternion.identity;
            Vector3 camPos = activeCam != null ? activeCam.transform.position : Vector3.zero;

            for (int i = _particles.Count - 1; i >= 0; i--)
            {
                ParticleItem p = _particles[i];
                p.Age += dt;
                if (p.Age >= p.Duration || p.Go == null)
                {
                    if (p.Go != null) UnityEngine.Object.Destroy(p.Go);
                    if (p.Mat != null) UnityEngine.Object.Destroy(p.Mat);
                    _particles.RemoveAt(i);
                    continue;
                }

                p.Vel += Vector3.down * (p.Gravity * dt);
                p.Vel *= Mathf.Exp(-p.Drag * dt);
                Vector3 pos = p.Go.transform.position + p.Vel * dt;
                p.Go.transform.position = pos;

                float u = p.Age / p.Duration;
                float sc = Mathf.Lerp(p.StartScale, p.EndScale, u);

                if (p.StretchAlongVel && p.Vel.sqrMagnitude > 0.25f)
                {
                    Vector3 velDir = p.Vel.normalized;
                    Vector3 toCam = (camPos - pos).normalized;
                    if (toCam.sqrMagnitude < 1e-4f) toCam = Vector3.back;
                    Vector3 side = Vector3.Cross(velDir, toCam);
                    if (side.sqrMagnitude > 1e-4f)
                    {
                        Vector3 quadNormal = Vector3.Cross(side.normalized, velDir).normalized;
                        p.Go.transform.rotation = Quaternion.LookRotation(quadNormal, velDir);
                    }
                    float streakLen = Mathf.Clamp(sc * (2.6f + p.Vel.magnitude * 0.42f), sc * 2.2f, 0.62f);
                    p.Go.transform.localScale = new Vector3(sc * 0.85f, streakLen, 1f);
                }
                else if (p.FixedFacing)
                {
                    p.Go.transform.localScale = new Vector3(sc, sc, 1f);
                }
                else
                {
                    p.Go.transform.rotation = camRot;
                    p.Go.transform.localScale = new Vector3(sc, sc, 1f);
                }

                if (p.Mat != null)
                {
                    Color c = p.BaseColor;
                    c.a = p.BaseColor.a * (1f - u) * (1f - u * 0.35f);
                    p.Mat.color = c;
                }
                _particles[i] = p;
            }
        }

        public void ClearAll()
        {
            for (int i = 0; i < _particles.Count; i++)
            {
                if (_particles[i].Go != null) UnityEngine.Object.Destroy(_particles[i].Go);
                if (_particles[i].Mat != null) UnityEngine.Object.Destroy(_particles[i].Mat);
            }
            _particles.Clear();

            for (int i = 0; i < _casings.Count; i++)
            {
                if (_casings[i].Go != null) UnityEngine.Object.Destroy(_casings[i].Go);
            }
            _casings.Clear();

            foreach (Transform tr in _bulletHeads.Values)
            {
                if (tr != null) UnityEngine.Object.Destroy(tr.gameObject);
            }
            _bulletHeads.Clear();

            if (_muzzleLight != null)
            {
                _muzzleLightTimer = 0f;
                _muzzleLight.intensity = 0f;
                _muzzleLight.enabled = false;
            }
        }

        private void SpawnQuad(Vector3 pos, Vector3 vel, float gravity, float drag, float duration, float startScale, float endScale, Color col, Texture2D tex, bool stretch, bool fixedFacing)
        {
            if (_particles.Count >= 105)
            {
                if (_particles[0].Go != null) UnityEngine.Object.Destroy(_particles[0].Go);
                if (_particles[0].Mat != null) UnityEngine.Object.Destroy(_particles[0].Mat);
                _particles.RemoveAt(0);
            }

            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = "VfxQuad";
            go.layer = _vfxLayer;
            Collider c = go.GetComponent<Collider>();
            if (c != null) UnityEngine.Object.Destroy(c);
            go.transform.position = pos;
            go.transform.localScale = new Vector3(startScale, startScale, 1f);

            Material mat = new Material(_unlitShader);
            mat.mainTexture = tex;
            mat.color = col;
            Renderer r = go.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            _particles.Add(new ParticleItem
            {
                Go = go,
                Mat = mat,
                Vel = vel,
                Gravity = gravity,
                Drag = drag,
                Age = 0f,
                Duration = duration,
                StartScale = startScale,
                EndScale = endScale,
                BaseColor = col,
                StretchAlongVel = stretch,
                FixedFacing = fixedFacing
            });
        }

        private static Texture2D GenerateSoftPuffTexture(int size)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            Color32[] px = new Color32[size * size];
            float half = size * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f - half) / half;
                    float dy = (y + 0.5f - half) / half;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(1f - r);
                    a = a * a * (3f - 2f * a);
                    px[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false);
            return tex;
        }

        private static Texture2D GenerateMuzzleStarTexture(int size)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            Color32[] px = new Color32[size * size];
            float half = size * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f - half) / half;
                    float dy = (y + 0.5f - half) / half;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float ang = Mathf.Atan2(dy, dx);
                    float rays = 0.62f + 0.38f * Mathf.Pow(Mathf.Abs(Mathf.Cos(ang * 3f)), 2f);
                    float core = Mathf.Clamp01(1f - r / rays);
                    float a = Mathf.Pow(core, 1.6f);
                    px[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false);
            return tex;
        }

        private static Texture2D GenerateVaporRingTexture(int size)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            Color32[] px = new Color32[size * size];
            float half = size * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f - half) / half;
                    float dy = (y + 0.5f - half) / half;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float ring = Mathf.Exp(-Mathf.Pow((r - 0.72f) / 0.14f, 2f));
                    px[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(Mathf.Clamp01(ring) * 255f));
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false);
            return tex;
        }

        private float Next(float min, float max)
        {
            _rng ^= _rng << 13;
            _rng ^= _rng >> 17;
            _rng ^= _rng << 5;
            return min + (max - min) * ((_rng & 0xFFFF) / 65535f);
        }
    }
}
