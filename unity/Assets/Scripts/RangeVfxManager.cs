using System;
using System.Collections.Generic;
using UnityEngine;

namespace StackBAGG.Downrange.WebDemo
{
    /// <summary>
    /// Lightweight billboard VFX system for WebGL (zero ParticleSystemModule bloat):
    /// handles muzzle flash + downwind smoke puffs, flying copper tracer heads,
    /// and material-specific impact bursts (drywall dust, wood splinters, AR500 sparks, dirt plumes).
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
        }

        private readonly Shader _unlitShader;
        private readonly int _vfxLayer;
        private Texture2D _smokeTex;
        private Texture2D _flashStarTex;
        private Material _bulletHeadMat;

        private readonly List<ParticleItem> _particles = new List<ParticleItem>(96);
        private readonly Dictionary<int, Transform> _bulletHeads = new Dictionary<int, Transform>();
        private uint _rng = 987654321U;

        public RangeVfxManager(Shader unlitShader, int vfxLayer)
        {
            _unlitShader = unlitShader != null ? unlitShader : Shader.Find("Sprites/Default");
            _vfxLayer = vfxLayer;
            _smokeTex = GenerateSoftPuffTexture(64);
            _flashStarTex = GenerateMuzzleStarTexture(64);
            _bulletHeadMat = new Material(_unlitShader);
            _bulletHeadMat.color = new Color(1.0f, 0.78f, 0.32f, 1.0f);
        }

        public void Dispose()
        {
            ClearAll();
            if (_smokeTex != null) UnityEngine.Object.Destroy(_smokeTex);
            if (_flashStarTex != null) UnityEngine.Object.Destroy(_flashStarTex);
            if (_bulletHeadMat != null) UnityEngine.Object.Destroy(_bulletHeadMat);
        }

        public void SpawnMuzzleBlast(Vector3 muzzlePos, Vector3 forward, bool suppressed, bool braked, float recoilNs, float windMps)
        {
            float scale = Mathf.Clamp(0.28f + Mathf.Sqrt(Mathf.Max(0.5f, recoilNs)) * 0.14f, 0.28f, 0.75f);
            Vector3 flashPos = muzzlePos + forward * 0.42f;

            // 1. Primary amber-white muzzle flash star (dramatically suppressed when wearing a suppressor)
            float flashScale = suppressed ? scale * 0.30f : (braked ? scale * 1.15f : scale);
            Color flashCol = suppressed ? new Color(1.0f, 0.85f, 0.55f, 0.42f) : new Color(1.0f, 0.88f, 0.42f, 0.96f);
            SpawnQuad(flashPos, forward * 1.5f, 0f, 6f, 0.065f, flashScale * 0.7f, flashScale * 1.25f, flashCol, _flashStarTex, false);

            // Side-vented muzzle brake flash plumes
            if (braked && !suppressed)
            {
                Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;
                SpawnQuad(flashPos + right * 0.18f, right * 4.5f, 0f, 8f, 0.07f, flashScale * 0.45f, flashScale * 0.9f, new Color(1.0f, 0.76f, 0.30f, 0.88f), _flashStarTex, false);
                SpawnQuad(flashPos - right * 0.18f, -right * 4.5f, 0f, 8f, 0.07f, flashScale * 0.45f, flashScale * 0.9f, new Color(1.0f, 0.76f, 0.30f, 0.88f), _flashStarTex, false);
            }

            // 2. Soft rising propellant smoke puffs drifting with crosswind
            int puffCount = suppressed ? 2 : 3;
            for (int i = 0; i < puffCount; i++)
            {
                Vector3 drift = forward * Next(1.2f, 3.2f) + new Vector3(windMps * 0.35f + Next(-0.5f, 0.5f), Next(0.4f, 1.1f), Next(-0.3f, 0.3f));
                Color smokeCol = new Color(0.86f, 0.88f, 0.92f, suppressed ? 0.20f : 0.28f);
                SpawnQuad(flashPos + forward * (0.1f * i), drift, -0.4f, 2.2f, Next(0.45f, 0.85f), 0.14f, 0.65f + scale * 0.5f, smokeCol, _smokeTex, false);
            }
        }

        public void SpawnImpactBurst(Vector3 point, Vector3 normal, Vector3 inDir, ImpactVfxType type, bool piercedExit)
        {
            Vector3 n = normal.sqrMagnitude > 0.001f ? normal.normalized : -inDir.normalized;

            if (type == ImpactVfxType.SteelSparks)
            {
                // Bright radial orange-gold sparks bouncing off AR500 armor
                for (int i = 0; i < 10; i++)
                {
                    Vector3 rand = new Vector3(Next(-1f, 1f), Next(-0.4f, 1.1f), Next(-1f, 1f)).normalized;
                    Vector3 dir = (n * 0.75f + rand * 0.85f).normalized;
                    float spd = Next(3.5f, 9.5f);
                    Color sparkCol = (i % 2 == 0)
                        ? new Color(1.0f, 0.92f, 0.52f, 1.0f)
                        : new Color(1.0f, 0.58f, 0.16f, 0.95f);
                    SpawnQuad(point + n * 0.03f, dir * spd, 12f, 1.5f, Next(0.22f, 0.48f), 0.09f, 0.02f, sparkCol, _flashStarTex, false);
                }
                return;
            }

            if (type == ImpactVfxType.DrywallDust)
            {
                // White gypsum dust cloud on entry and (if penetrated) rear exit
                int puffs = piercedExit ? 6 : 4;
                for (int i = 0; i < puffs; i++)
                {
                    bool exitSide = piercedExit && (i >= 3);
                    Vector3 baseDir = exitSide ? inDir.normalized : n;
                    Vector3 vel = baseDir * Next(1.2f, 4.2f) + new Vector3(Next(-1.2f, 1.2f), Next(-0.3f, 1.1f), Next(-0.6f, 0.6f));
                    Vector3 pos = point + (exitSide ? inDir.normalized * 0.08f : n * 0.04f);
                    SpawnQuad(pos, vel, 0.8f, 3.5f, Next(0.45f, 0.85f), 0.14f, 0.72f, new Color(0.96f, 0.95f, 0.92f, 0.55f), _smokeTex, false);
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
                    Color col = (i % 2 == 0) ? new Color(0.84f, 0.66f, 0.40f, 0.90f) : new Color(0.76f, 0.68f, 0.52f, 0.55f);
                    SpawnQuad(pos, vel, 8.5f, 2.0f, Next(0.32f, 0.62f), 0.08f, 0.24f, col, _smokeTex, false);
                }
                return;
            }

            // DirtPlume (berm / ground impact)
            for (int i = 0; i < 6; i++)
            {
                Vector3 vel = new Vector3(Next(-1.8f, 1.8f), Next(1.8f, 5.2f), Next(-1.8f, 1.8f));
                Color dirtCol = (i % 2 == 0) ? new Color(0.58f, 0.46f, 0.34f, 0.65f) : new Color(0.70f, 0.60f, 0.46f, 0.45f);
                SpawnQuad(point + Vector3.up * 0.08f, vel, 4.5f, 2.2f, Next(0.55f, 1.05f), 0.25f, 1.35f, dirtCol, _smokeTex, false);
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

        public void Tick(float dt, Camera activeCam)
        {
            if (_particles.Count == 0) return;
            Quaternion camRot = activeCam != null ? activeCam.transform.rotation : Quaternion.identity;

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
                p.Go.transform.position += p.Vel * dt;
                p.Go.transform.rotation = camRot;

                float u = p.Age / p.Duration;
                float sc = Mathf.Lerp(p.StartScale, p.EndScale, u);
                p.Go.transform.localScale = new Vector3(sc, sc, 1f);
                if (p.Mat != null)
                {
                    Color c = p.BaseColor;
                    c.a = p.BaseColor.a * (1f - u) * (1f - u * 0.4f);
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

            foreach (Transform tr in _bulletHeads.Values)
            {
                if (tr != null) UnityEngine.Object.Destroy(tr.gameObject);
            }
            _bulletHeads.Clear();
        }

        private void SpawnQuad(Vector3 pos, Vector3 vel, float gravity, float drag, float duration, float startScale, float endScale, Color col, Texture2D tex, bool stretch)
        {
            if (_particles.Count >= 90)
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
                StretchAlongVel = stretch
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

        private float Next(float min, float max)
        {
            _rng ^= _rng << 13;
            _rng ^= _rng >> 17;
            _rng ^= _rng << 5;
            return min + (max - min) * ((_rng & 0xFFFF) / 65535f);
        }
    }
}
