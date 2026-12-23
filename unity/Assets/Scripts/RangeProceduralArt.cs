using System;
using UnityEngine;

namespace StackBAGG.Downrange.WebDemo
{
    /// <summary>
    /// Zero-asset procedural outdoor range art, textures, sky dome, timber shooting bay,
    /// numbered yardage signs, mountain horizon, pine tree line, and segmented windsock.
    /// Keeps WebGL bundle tiny (~0 KB extra data) while eliminating flat untextured primitives.
    /// </summary>
    public sealed class RangeProceduralArt : IDisposable
    {
        public Transform SkyDomeTransform { get; private set; }
        public Transform[] WindsockSegments { get; private set; }

        private Material _skyMat;
        private Texture2D _daySkyTex;
        private Texture2D _sunsetSkyTex;
        private Texture2D _turfTex;
        private Texture2D _gravelTex;
        private Texture2D _dirtTex;
        private Texture2D _woodTex;
        private Texture2D _canvasTex;
        private readonly Texture2D[] _signTextures = new Texture2D[6];
        private Mesh _skyDomeMesh;
        private Mesh _pineConeMesh;

        private readonly Shader _standardShader;
        private readonly Shader _unlitShader;

        public RangeProceduralArt(Shader unlitShader)
        {
            _unlitShader = unlitShader != null ? unlitShader : Shader.Find("Sprites/Default");
            _standardShader = Shader.Find("Standard");
            if (_standardShader == null) _standardShader = _unlitShader;

            _daySkyTex = GenerateSkyGradient(
                new Color32(36, 98, 178, 255),
                new Color32(120, 182, 232, 255),
                new Color32(226, 238, 248, 255),
                new Color32(142, 162, 152, 255));

            _sunsetSkyTex = GenerateSkyGradient(
                new Color32(26, 44, 88, 255),
                new Color32(142, 84, 96, 255),
                new Color32(246, 172, 102, 255),
                new Color32(94, 72, 66, 255));

            _turfTex = GenerateTurfTexture(256);
            _gravelTex = GenerateGravelTexture(256);
            _dirtTex = GenerateDirtBermTexture(256);
            _woodTex = GenerateWoodTexture(256);
            _canvasTex = GenerateCanvasTexture(128);
        }

        public void Dispose()
        {
            DestroyObj(_daySkyTex);
            DestroyObj(_sunsetSkyTex);
            DestroyObj(_turfTex);
            DestroyObj(_gravelTex);
            DestroyObj(_dirtTex);
            DestroyObj(_woodTex);
            DestroyObj(_canvasTex);
            DestroyObj(_skyMat);
            DestroyObj(_skyDomeMesh);
            DestroyObj(_pineConeMesh);
            for (int i = 0; i < _signTextures.Length; i++) DestroyObj(_signTextures[i]);
        }

        private static void DestroyObj(UnityEngine.Object obj)
        {
            if (obj != null) UnityEngine.Object.Destroy(obj);
        }

        public Material CreateTurfMaterial(Vector2 tiling)
        {
            Material m = new Material(_standardShader);
            m.mainTexture = _turfTex;
            m.mainTextureScale = tiling;
            m.color = Color.white;
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", 0.08f);
            return m;
        }

        public Material CreateGravelMaterial(Vector2 tiling)
        {
            Material m = new Material(_standardShader);
            m.mainTexture = _gravelTex;
            m.mainTextureScale = tiling;
            m.color = Color.white;
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", 0.05f);
            return m;
        }

        public Material CreateDirtMaterial(Vector2 tiling)
        {
            Material m = new Material(_standardShader);
            m.mainTexture = _dirtTex;
            m.mainTextureScale = tiling;
            m.color = Color.white;
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", 0.04f);
            return m;
        }

        public Material CreateWoodMaterial(Vector2 tiling, Color tint)
        {
            Material m = new Material(_standardShader);
            m.mainTexture = _woodTex;
            m.mainTextureScale = tiling;
            m.color = tint;
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", 0.16f);
            return m;
        }

        public void BuildSkyAndScenery()
        {
            BuildSkyDome();
            BuildShootingBay();
            BuildYardageSigns();
            BuildSegmentedWindsock();
            BuildHorizonMountainsAndTrees();
        }

        public void ApplyLightingPreset(Light sun, Camera mainCam, bool goldenHour)
        {
            QualitySettings.shadows = ShadowQuality.All;
            QualitySettings.shadowResolution = ShadowResolution.Medium;
            QualitySettings.shadowDistance = 135f;

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;

            if (goldenHour)
            {
                if (_skyMat != null) _skyMat.mainTexture = _sunsetSkyTex;
                if (mainCam != null) mainCam.backgroundColor = new Color(0.75f, 0.50f, 0.36f);
                if (sun != null)
                {
                    sun.transform.rotation = Quaternion.Euler(17f, -44f, 0f);
                    sun.intensity = 1.35f;
                    sun.color = new Color(1.0f, 0.78f, 0.50f);
                    sun.shadows = LightShadows.Soft;
                    sun.shadowStrength = 0.65f;
                }
                RenderSettings.ambientSkyColor = new Color(0.36f, 0.32f, 0.48f);
                RenderSettings.ambientEquatorColor = new Color(0.68f, 0.48f, 0.38f);
                RenderSettings.ambientGroundColor = new Color(0.24f, 0.20f, 0.16f);
                RenderSettings.fogColor = new Color(0.76f, 0.56f, 0.44f);
                RenderSettings.fogDensity = 0.00072f;
            }
            else
            {
                if (_skyMat != null) _skyMat.mainTexture = _daySkyTex;
                if (mainCam != null) mainCam.backgroundColor = new Color(0.66f, 0.80f, 0.92f);
                if (sun != null)
                {
                    sun.transform.rotation = Quaternion.Euler(44f, -32f, 0f);
                    sun.intensity = 1.28f;
                    sun.color = new Color(1.0f, 0.97f, 0.91f);
                    sun.shadows = LightShadows.Soft;
                    sun.shadowStrength = 0.58f;
                }
                RenderSettings.ambientSkyColor = new Color(0.55f, 0.70f, 0.88f);
                RenderSettings.ambientEquatorColor = new Color(0.66f, 0.72f, 0.76f);
                RenderSettings.ambientGroundColor = new Color(0.32f, 0.30f, 0.25f);
                RenderSettings.fogColor = new Color(0.75f, 0.84f, 0.92f);
                RenderSettings.fogDensity = 0.00058f;
            }
        }

        public void UpdateWindsock(float crosswindMph, float unscaledTime)
        {
            if (WindsockSegments == null || WindsockSegments.Length == 0) return;
            float norm = Mathf.Clamp01(crosswindMph / 20f);
            float baseTilt = Mathf.Lerp(12f, 88f, Mathf.Pow(norm, 0.7f));
            for (int i = 0; i < WindsockSegments.Length; i++)
            {
                if (WindsockSegments[i] == null) continue;
                float segTilt = i == 0 ? baseTilt : Mathf.Lerp(2f, -3f, norm);
                float phase = unscaledTime * (5.0f + crosswindMph * 0.45f) - i * 0.9f;
                float ripple = norm > 0.02f ? Mathf.Sin(phase) * (2.5f + norm * 6.5f) : Mathf.Sin(unscaledTime * 1.4f + i) * 0.8f;
                float yawWave = norm > 0.02f ? Mathf.Cos(phase * 0.8f) * (2.0f + norm * 4.5f) : 0f;
                WindsockSegments[i].localRotation = Quaternion.Euler(yawWave, 0f, segTilt + ripple);
            }
        }

        private void BuildSkyDome()
        {
            _skyDomeMesh = CreateInsideOutSphereMesh(24, 14, 1800f);
            GameObject dome = new GameObject("OutdoorSkyDome");
            MeshFilter mf = dome.AddComponent<MeshFilter>();
            mf.sharedMesh = _skyDomeMesh;
            MeshRenderer mr = dome.AddComponent<MeshRenderer>();
            _skyMat = new Material(_unlitShader);
            _skyMat.mainTexture = _daySkyTex;
            mr.sharedMaterial = _skyMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            SkyDomeTransform = dome.transform;
        }

        private void BuildShootingBay()
        {
            GameObject bay = new GameObject("ShootingBay");
            Material timberMat = CreateWoodMaterial(new Vector2(1f, 3f), new Color(0.76f, 0.62f, 0.46f));
            Material roofMat = CreateWoodMaterial(new Vector2(3f, 2f), new Color(0.42f, 0.36f, 0.30f));
            Material benchMat = CreateWoodMaterial(new Vector2(2f, 2f), new Color(0.88f, 0.74f, 0.56f));
            Material metalMat = CreateSolidMat(new Color(0.18f, 0.20f, 0.24f), 0.35f);
            Material bagMat = new Material(_standardShader);
            bagMat.mainTexture = _canvasTex;
            bagMat.color = new Color(0.76f, 0.68f, 0.52f);
            if (bagMat.HasProperty("_Glossiness")) bagMat.SetFloat("_Glossiness", 0.05f);

            // Concrete firing line pad
            CreateDecorBox(bay.transform, "FiringPad", new Vector3(0f, 0.02f, -0.6f), new Vector3(11f, 0.04f, 5.4f), CreateSolidMat(new Color(0.56f, 0.56f, 0.54f), 0.08f));

            // 4 sturdy timber pavilion posts framing the bench view nicely
            float[] px = { -3.4f, 3.4f };
            float[] pz = { -2.8f, 1.8f };
            for (int ix = 0; ix < px.Length; ix++)
            {
                for (int iz = 0; iz < pz.Length; iz++)
                {
                    CreateDecorBox(bay.transform, $"BayPost_{ix}_{iz}", new Vector3(px[ix], 1.75f, pz[iz]), new Vector3(0.20f, 3.5f, 0.20f), timberMat);
                }
            }

            // Overhead timber canopy (above Bench camera at y=2.05)
            CreateDecorBox(bay.transform, "BayRoof", new Vector3(0f, 3.55f, -0.5f), new Vector3(7.6f, 0.16f, 5.4f), roofMat);
            CreateDecorBox(bay.transform, "BayFrontFascia", new Vector3(0f, 3.36f, 2.15f), new Vector3(7.6f, 0.24f, 0.14f), timberMat);

            // Shooting bench tabletop + steel legs
            CreateDecorBox(bay.transform, "BenchTop", new Vector3(0f, 1.02f, 0.35f), new Vector3(1.55f, 0.09f, 1.25f), benchMat);
            CreateDecorBox(bay.transform, "BenchLegFL", new Vector3(-0.62f, 0.50f, 0.85f), new Vector3(0.08f, 1.0f, 0.08f), metalMat);
            CreateDecorBox(bay.transform, "BenchLegFR", new Vector3(0.62f, 0.50f, 0.85f), new Vector3(0.08f, 1.0f, 0.08f), metalMat);
            CreateDecorBox(bay.transform, "BenchLegBL", new Vector3(-0.62f, 0.50f, -0.15f), new Vector3(0.08f, 1.0f, 0.08f), metalMat);
            CreateDecorBox(bay.transform, "BenchLegBR", new Vector3(0.62f, 0.50f, -0.15f), new Vector3(0.08f, 1.0f, 0.08f), metalMat);

            // Front and rear canvas shooting rest sandbags on the bench
            CreateDecorBox(bay.transform, "FrontRestBag", new Vector3(0f, 1.15f, 0.72f), new Vector3(0.32f, 0.18f, 0.24f), bagMat);
            CreateDecorBox(bay.transform, "RearRestBag", new Vector3(0f, 1.12f, 0.08f), new Vector3(0.22f, 0.13f, 0.18f), bagMat);

            // Subtle ammo box sitting to the right on the bench
            CreateDecorBox(bay.transform, "AmmoCan", new Vector3(0.55f, 1.19f, 0.45f), new Vector3(0.18f, 0.24f, 0.30f), CreateSolidMat(new Color(0.24f, 0.31f, 0.22f), 0.22f));
        }

        private void BuildYardageSigns()
        {
            GameObject root = new GameObject("YardageSigns");
            Material postMat = CreateSolidMat(new Color(0.20f, 0.22f, 0.26f), 0.25f);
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

        private void BuildSegmentedWindsock()
        {
            float flagZ = 50f * (float)BallisticMath.MetersPerYard;
            GameObject root = new GameObject("WindsockAssembly");
            Material poleMat = CreateSolidMat(new Color(0.82f, 0.84f, 0.88f), 0.35f);
            Material orangeMat = CreateSolidMat(new Color(0.95f, 0.30f, 0.12f), 0.10f);
            Material whiteMat = CreateSolidMat(new Color(0.94f, 0.94f, 0.92f), 0.10f);

            CreateDecorBox(root.transform, "WindsockPole", new Vector3(6.4f, 2.4f, flagZ), new Vector3(0.09f, 4.8f, 0.09f), poleMat);

            const int segCount = 5;
            WindsockSegments = new Transform[segCount];
            Transform parent = root.transform;
            Vector3 nextLocalPos = new Vector3(6.4f, 4.65f, flagZ);

            for (int i = 0; i < segCount; i++)
            {
                GameObject pivot = new GameObject($"WindsockSeg_{i}");
                pivot.transform.SetParent(parent, false);
                pivot.transform.localPosition = nextLocalPos;

                float radius = Mathf.Lerp(0.28f, 0.12f, i / (float)(segCount - 1));
                float segLen = 0.42f;
                GameObject cyl = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                cyl.name = $"WindsockMesh_{i}";
                Collider col = cyl.GetComponent<Collider>();
                if (col != null) UnityEngine.Object.Destroy(col);
                cyl.transform.SetParent(pivot.transform, false);
                cyl.transform.localPosition = new Vector3(0f, -segLen * 0.5f, 0f);
                cyl.transform.localScale = new Vector3(radius * 2f, segLen * 0.5f, radius * 2f);
                Renderer r = cyl.GetComponent<Renderer>();
                r.sharedMaterial = (i % 2 == 0) ? orangeMat : whiteMat;

                WindsockSegments[i] = pivot.transform;
                parent = pivot.transform;
                nextLocalPos = new Vector3(0f, -segLen * 0.94f, 0f);
            }
        }

        private void BuildHorizonMountainsAndTrees()
        {
            GameObject root = new GameObject("OutdoorHorizon");
            _pineConeMesh = CreateConeMesh(7, 1f, 2.8f);

            Material farRidgeMat = CreateSolidMat(new Color(0.32f, 0.40f, 0.46f), 0.02f);
            Material midRidgeMat = CreateSolidMat(new Color(0.24f, 0.34f, 0.28f), 0.03f);
            Material pineMatA = CreateSolidMat(new Color(0.14f, 0.27f, 0.16f), 0.04f);
            Material pineMatB = CreateSolidMat(new Color(0.18f, 0.32f, 0.18f), 0.04f);
            Material trunkMat = CreateSolidMat(new Color(0.28f, 0.20f, 0.14f), 0.05f);

            // Distant scenic mountain ridge silhouettes behind the 550 yd backstop berm
            Vector4[] ridges =
            {
                new Vector4(-320f, 820f, 260f, 115f),
                new Vector4(-110f, 900f, 320f, 155f),
                new Vector4(145f, 860f, 300f, 138f),
                new Vector4(360f, 800f, 260f, 108f),
                new Vector4(-210f, 650f, 190f, 68f),
                new Vector4(220f, 660f, 200f, 74f)
            };
            for (int i = 0; i < ridges.Length; i++)
            {
                GameObject peak = new GameObject($"MountainRidge_{i}");
                peak.transform.SetParent(root.transform, false);
                peak.transform.position = new Vector3(ridges[i].x, -4f, ridges[i].y);
                peak.transform.rotation = Quaternion.Euler(0f, i * 27f, 0f);
                peak.transform.localScale = new Vector3(ridges[i].z, ridges[i].w / 2.8f, ridges[i].z * 0.65f);
                peak.AddComponent<MeshFilter>().sharedMesh = _pineConeMesh;
                MeshRenderer mr = peak.AddComponent<MeshRenderer>();
                mr.sharedMaterial = i < 4 ? farRidgeMat : midRidgeMat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            // Stylized evergreen pine tree lines flanking the side berms & cresting behind the backstop
            uint rng = 133791U;
            for (int i = 0; i < 64; i++)
            {
                float x, z;
                if (i < 42)
                {
                    bool leftSide = (i % 2 == 0);
                    z = 18f + (i / 2) * 24f + NextRange(ref rng, -6f, 6f);
                    x = (leftSide ? -1f : 1f) * NextRange(ref rng, 26f, 52f);
                }
                else
                {
                    // Tree line behind the backstop berm
                    x = NextRange(ref rng, -95f, 95f);
                    z = NextRange(ref rng, 535f, 590f);
                }

                float h = NextRange(ref rng, 5.5f, 11.5f);
                float r = h * NextRange(ref rng, 0.24f, 0.34f);

                GameObject tree = new GameObject($"Pine_{i}");
                tree.transform.SetParent(root.transform, false);
                tree.transform.position = new Vector3(x, 0f, z);

                // Trunk
                CreateDecorBox(tree.transform, "Trunk", new Vector3(0f, h * 0.16f, 0f), new Vector3(r * 0.26f, h * 0.32f, r * 0.26f), trunkMat, castShadows: false);

                // 2 stacked foliage cones
                Material foliage = (i % 3 == 0) ? pineMatB : pineMatA;
                for (int tier = 0; tier < 2; tier++)
                {
                    GameObject cone = new GameObject($"Crown_{tier}");
                    cone.transform.SetParent(tree.transform, false);
                    float tierY = h * (tier == 0 ? 0.24f : 0.48f);
                    float tierScaleR = r * (tier == 0 ? 1.0f : 0.72f);
                    float tierScaleH = (h * (tier == 0 ? 0.56f : 0.52f)) / 2.8f;
                    cone.transform.localPosition = new Vector3(0f, tierY, 0f);
                    cone.transform.localRotation = Quaternion.Euler(0f, tier * 30f + i * 19f, 0f);
                    cone.transform.localScale = new Vector3(tierScaleR, tierScaleH, tierScaleR);
                    cone.AddComponent<MeshFilter>().sharedMesh = _pineConeMesh;
                    MeshRenderer mr = cone.AddComponent<MeshRenderer>();
                    mr.sharedMaterial = foliage;
                    mr.shadowCastingMode = z < 110f ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
                }
            }
        }

        private Material CreateSolidMat(Color col, float gloss)
        {
            Material m = new Material(_standardShader);
            m.color = col;
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", gloss);
            return m;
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
                float phi = (v - 0.5f) * Mathf.PI; // -pi/2 (bottom) to +pi/2 (top)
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
                    // Winding reversed so inside faces are visible from inside the dome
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

            verts[0] = new Vector3(0f, height, 0f); // apex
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

        // ===== Procedural Texture Generators =====

        private static Texture2D GenerateSkyGradient(Color32 zenith, Color32 mid, Color32 horizon, Color32 groundHaze)
        {
            const int h = 256;
            Texture2D tex = new Texture2D(2, h, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            Color32[] px = new Color32[2 * h];
            for (int y = 0; y < h; y++)
            {
                float v = y / (float)(h - 1); // 0 bottom, 0.5 horizon, 1 zenith
                Color32 c;
                if (v < 0.48f)
                {
                    c = Color32.Lerp(groundHaze, horizon, Mathf.SmoothStep(0f, 1f, v / 0.48f));
                }
                else if (v < 0.66f)
                {
                    c = Color32.Lerp(horizon, mid, Mathf.SmoothStep(0f, 1f, (v - 0.48f) / 0.18f));
                }
                else
                {
                    c = Color32.Lerp(mid, zenith, Mathf.SmoothStep(0f, 1f, (v - 0.66f) / 0.34f));
                }
                px[y * 2] = c;
                px[y * 2 + 1] = c;
            }
            tex.SetPixels32(px);
            tex.Apply(false);
            return tex;
        }

        private static Texture2D GenerateTurfTexture(int size)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, true);
            tex.wrapMode = TextureWrapMode.Repeat;
            tex.anisoLevel = 4;
            Color32[] px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                int stripe = ((y / 32) % 2 == 0) ? 5 : -4;
                for (int x = 0; x < size; x++)
                {
                    int n1 = Hash2D(x, y, 17) % 21 - 10;
                    int n2 = Hash2D(x >> 2, y >> 2, 53) % 15 - 7;
                    byte r = ClampByte(74 + n1 + n2 + stripe);
                    byte g = ClampByte(104 + n1 + n2 + stripe);
                    byte b = ClampByte(58 + (n1 >> 1) + (n2 >> 1));
                    px[y * size + x] = new Color32(r, g, b, 255);
                }
            }
            tex.SetPixels32(px);
            tex.Apply(true);
            return tex;
        }

        private static Texture2D GenerateGravelTexture(int size)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, true);
            tex.wrapMode = TextureWrapMode.Repeat;
            tex.anisoLevel = 4;
            Color32[] px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    int pebble = Hash2D(x >> 1, y >> 1, 97) % 29 - 14;
                    int fine = Hash2D(x, y, 131) % 15 - 7;
                    byte r = ClampByte(132 + pebble + fine);
                    byte g = ClampByte(124 + pebble + fine);
                    byte b = ClampByte(108 + pebble + fine);
                    px[y * size + x] = new Color32(r, g, b, 255);
                }
            }
            tex.SetPixels32(px);
            tex.Apply(true);
            return tex;
        }

        private static Texture2D GenerateDirtBermTexture(int size)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, true);
            tex.wrapMode = TextureWrapMode.Repeat;
            tex.anisoLevel = 4;
            Color32[] px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                int strata = Mathf.RoundToInt(Mathf.Sin(y * 0.14f) * 12f + Mathf.Cos(y * 0.05f) * 8f);
                for (int x = 0; x < size; x++)
                {
                    int grit = Hash2D(x, y, 211) % 23 - 11;
                    int clod = Hash2D(x >> 2, y >> 1, 251) % 15 - 7;
                    byte r = ClampByte(136 + strata + grit + clod);
                    byte g = ClampByte(106 + (strata * 3 / 4) + grit + clod);
                    byte b = ClampByte(74 + (strata / 2) + (grit * 3 / 4));
                    px[y * size + x] = new Color32(r, g, b, 255);
                }
            }
            tex.SetPixels32(px);
            tex.Apply(true);
            return tex;
        }

        private static Texture2D GenerateWoodTexture(int size)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, true);
            tex.wrapMode = TextureWrapMode.Repeat;
            Color32[] px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                bool seam = (y % 64) < 2;
                for (int x = 0; x < size; x++)
                {
                    int wave = Mathf.RoundToInt(Mathf.Sin((x * 0.05f) + Mathf.Sin(y * 0.18f) * 2.2f) * 10f);
                    int grain = Hash2D(x >> 2, y, 307) % 11 - 5;
                    int d = seam ? -38 : (wave + grain);
                    px[y * size + x] = new Color32(ClampByte(168 + d), ClampByte(126 + d), ClampByte(84 + d), 255);
                }
            }
            tex.SetPixels32(px);
            tex.Apply(true);
            return tex;
        }

        private static Texture2D GenerateCanvasTexture(int size)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Repeat;
            Color32[] px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    int weave = (((x & 2) == 0) ^ ((y & 2) == 0)) ? 7 : -7;
                    int n = Hash2D(x, y, 401) % 9 - 4;
                    px[y * size + x] = new Color32(ClampByte(205 + weave + n), ClampByte(192 + weave + n), ClampByte(158 + weave + n), 255);
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false);
            return tex;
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
            int unitW = 2 * (5 * 2 + 2); // "YD" at scale 2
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
                case '5': return new byte[] { 0x1F, 0x10, 0x1E, 0x01, 0x01, 0x11, 0x0E };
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
