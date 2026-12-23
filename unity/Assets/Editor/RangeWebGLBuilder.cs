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
        const string sceneDir = "Assets/Scenes";
        const string scenePath = "Assets/Scenes/Range.unity";
        const string matPath = "Assets/TrailKeepAlive.mat";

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

        // Generate the clean procedural Range scene.
        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        GameObject lightGo = new GameObject("Directional Light");
        Light sun = lightGo.AddComponent<Light>();
        sun.type = LightType.Directional;
        sun.intensity = 1.15f;
        sun.color = new Color(1.0f, 0.96f, 0.90f);
        lightGo.transform.rotation = Quaternion.Euler(42f, -28f, 0f);

        GameObject camGo = new GameObject("Main Camera");
        camGo.tag = "MainCamera";
        Camera cam = camGo.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.10f, 0.16f, 0.25f);
        cam.transform.position = new Vector3(0f, 2.05f, -3.4f);
        cam.farClipPlane = 4500f;

        GameObject root = new GameObject("DownRangeSandbox");
        RangeSandboxController controller = root.AddComponent<RangeSandboxController>();
        controller.TrailShaderKeepAlive = trailMat;

        // Keep Standard shader and BoxCollider in WebGL build for runtime GameObject.CreatePrimitive calls.
        GameObject keepAlive = GameObject.CreatePrimitive(PrimitiveType.Cube);
        keepAlive.name = "ShaderKeepAlive";
        keepAlive.transform.position = new Vector3(0f, -200f, 0f);
        keepAlive.transform.localScale = Vector3.one * 0.01f;
        BoxCollider keepCol = keepAlive.GetComponent<BoxCollider>();
        if (keepCol != null) keepCol.enabled = false;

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
        PlayerSettings.bundleVersion = "0.5.0";
        PlayerSettings.defaultWebScreenWidth = 1280;
        PlayerSettings.defaultWebScreenHeight = 720;
        PlayerSettings.runInBackground = true;

        PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
        PlayerSettings.WebGL.decompressionFallback = true;
        PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.ExplicitlyThrownExceptionsOnly;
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
            options = BuildOptions.None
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
