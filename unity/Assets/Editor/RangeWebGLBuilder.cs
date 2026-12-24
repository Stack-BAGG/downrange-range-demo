using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using StackBAGG.Downrange.WebDemo;

public static class RangeWebGLBuilder
{
    public static void BuildProductionWebGL()
    {
        BuildWebGLInternal(development: false);
    }

    public static void BuildDevelopmentWebGL()
    {
        BuildWebGLInternal(development: true);
    }

    private static void BuildWebGLInternal(bool development)
    {
        const string sceneDir = "Assets/Scenes";
        const string scenePath = "Assets/Scenes/Range.unity";
        const string matPath = "Assets/TrailKeepAlive.mat";
        const string normalMatPath = "Assets/StandardNormalKeepAlive.mat";
        const string normalTexPath = "Assets/FlatNormalKeepAlive.png";

        Directory.CreateDirectory(sceneDir);

        // Retain Sprites/Default shader for runtime LineRenderer trails in WebGL.
        Shader trailShader = Shader.Find("Sprites/Default");
        Material trailMat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (trailMat == null)
        {
            trailMat = new Material(trailShader != null ? trailShader : Shader.Find("Unlit/Color"));
            AssetDatabase.CreateAsset(trailMat, matPath);
            AssetDatabase.SaveAssets();
        }

        // Retain Standard + _NORMALMAP shader variant so runtime procedural normal maps render in WebGL.
        if (!File.Exists(Path.Combine(Application.dataPath, "FlatNormalKeepAlive.png")))
        {
            Texture2D flatNorm = new Texture2D(4, 4, TextureFormat.RGBA32, false);
            Color32[] nPx = new Color32[16];
            for (int i = 0; i < nPx.Length; i++) nPx[i] = new Color32(128, 128, 255, 255);
            flatNorm.SetPixels32(nPx);
            flatNorm.Apply();
            File.WriteAllBytes(Path.Combine(Application.dataPath, "FlatNormalKeepAlive.png"), flatNorm.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(flatNorm);
            AssetDatabase.ImportAsset(normalTexPath, ImportAssetOptions.ForceSynchronousImport);
            TextureImporter importer = AssetImporter.GetAtPath(normalTexPath) as TextureImporter;
            if (importer != null)
            {
                importer.textureType = TextureImporterType.NormalMap;
                importer.SaveAndReimport();
            }
        }
        Texture2D keepNormTex = AssetDatabase.LoadAssetAtPath<Texture2D>(normalTexPath);
        Material normalMat = AssetDatabase.LoadAssetAtPath<Material>(normalMatPath);
        if (normalMat == null)
        {
            normalMat = new Material(Shader.Find("Standard"));
            AssetDatabase.CreateAsset(normalMat, normalMatPath);
        }
        if (keepNormTex != null)
        {
            normalMat.SetTexture("_BumpMap", keepNormTex);
            normalMat.SetFloat("_BumpScale", 1.0f);
            normalMat.EnableKeyword("_NORMALMAP");
            EditorUtility.SetDirty(normalMat);
            AssetDatabase.SaveAssets();
        }

        // Generate the clean procedural Range scene.
        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        GameObject lightGo = new GameObject("Directional Light");
        Light sun = lightGo.AddComponent<Light>();
        sun.type = LightType.Directional;
        sun.intensity = 1.28f;
        sun.color = new Color(1.0f, 0.97f, 0.91f);
        sun.shadows = LightShadows.Soft;
        sun.shadowStrength = 0.58f;
        lightGo.transform.rotation = Quaternion.Euler(44f, -32f, 0f);

        GameObject camGo = new GameObject("Main Camera");
        camGo.tag = "MainCamera";
        Camera cam = camGo.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.66f, 0.80f, 0.92f);
        cam.transform.position = new Vector3(0.28f, 1.84f, -1.90f);
        cam.farClipPlane = 5500f;

        // Bake exponential-squared outdoor horizon fog & trilight ambient into the scene so
        // Unity WebGL shader stripping retains FOG_EXP2 variants for runtime lighting presets.
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = new Color(0.75f, 0.84f, 0.92f);
        RenderSettings.fogDensity = 0.00058f;
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.55f, 0.70f, 0.88f);
        RenderSettings.ambientEquatorColor = new Color(0.66f, 0.72f, 0.76f);
        RenderSettings.ambientGroundColor = new Color(0.32f, 0.30f, 0.25f);

        GameObject root = new GameObject("DownRangeSandbox");
        RangeSandboxController controller = root.AddComponent<RangeSandboxController>();
        controller.TrailShaderKeepAlive = trailMat;

        // Keep Standard (+ _NORMALMAP) shader, Point Light (FORWARDADD) and BoxCollider in WebGL build.
        GameObject keepAlive = GameObject.CreatePrimitive(PrimitiveType.Cube);
        keepAlive.name = "ShaderKeepAlive";
        keepAlive.transform.position = new Vector3(0f, -200f, 0f);
        keepAlive.transform.localScale = Vector3.one * 0.01f;
        Renderer keepR = keepAlive.GetComponent<Renderer>();
        if (keepR != null && normalMat != null) keepR.sharedMaterial = normalMat;
        BoxCollider keepCol = keepAlive.GetComponent<BoxCollider>();
        if (keepCol != null) keepCol.enabled = false;

        GameObject pointKeepAlive = new GameObject("MuzzleLightKeepAlive");
        pointKeepAlive.transform.position = new Vector3(0f, -200f, 0f);
        Light pointL = pointKeepAlive.AddComponent<Light>();
        pointL.type = LightType.Point;
        pointL.intensity = 0f;
        pointL.range = 6f;

        EditorSceneManager.SaveScene(scene, scenePath);
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(scenePath, true) };

        // Force pure WebGL 2 (OpenGLES3) and disable experimental Emscripten JSPI (-sJSPI=0),
        // which otherwise wraps invoke_* calls in WebAssembly.Suspending and throws SuspendError
        // on iOS Safari touch events (touchEventHandlerFunc outside WebAssembly.promising).
        PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.WebGL, false);
        PlayerSettings.SetGraphicsAPIs(BuildTarget.WebGL, new[] { GraphicsDeviceType.OpenGLES3 });
        PlayerSettings.WebGL.emscriptenArgs = "-sJSPI=0 -sASYNCIFY=0";

        // Configure Unity WebGL for Cloudflare Workers Static Assets:
        // Gzip + decompressionFallback produces compact *.unityweb files (~6 MB total) that work
        // on every static host without Content-Encoding proxy conflicts.
        PlayerSettings.companyName = "StackBAGG";
        PlayerSettings.productName = "DownRange3D";
        PlayerSettings.bundleVersion = "0.9.1";
        PlayerSettings.defaultWebScreenWidth = 1280;
        PlayerSettings.defaultWebScreenHeight = 720;
        PlayerSettings.runInBackground = true;

        QualitySettings.shadows = ShadowQuality.All;
        QualitySettings.shadowResolution = ShadowResolution.Medium;
        QualitySettings.shadowDistance = 145f;
        QualitySettings.pixelLightCount = 4;

        PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
        PlayerSettings.WebGL.decompressionFallback = true;
        PlayerSettings.WebGL.exceptionSupport = development
            ? WebGLExceptionSupport.FullWithStacktrace
            : WebGLExceptionSupport.ExplicitlyThrownExceptionsOnly;
        PlayerSettings.WebGL.debugSymbolMode = development
            ? WebGLDebugSymbolMode.Embedded
            : WebGLDebugSymbolMode.Off;
        PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.WebGL, ManagedStrippingLevel.Minimal);

        string outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "BuildOut", "downrange"));
        if (Directory.Exists(outDir))
        {
            Directory.Delete(outDir, true);
        }

        BuildPlayerOptions options = new BuildPlayerOptions
        {
            scenes = new[] { scenePath },
            locationPathName = outDir,
            target = BuildTarget.WebGL,
            options = development ? BuildOptions.Development : BuildOptions.None
        };

        BuildReport report = BuildPipeline.BuildPlayer(options);
        BuildSummary summary = report.summary;

        Debug.Log(
            $"[RangeWebGLBuilder] Result={summary.result} | Size={summary.totalSize} bytes | " +
            $"Time={summary.totalTime.TotalSeconds:F1}s | Errors={summary.totalErrors} | Warnings={summary.totalWarnings}");

        if (summary.result != BuildResult.Succeeded)
        {
            EditorApplication.Exit(1);
        }
    }
}
