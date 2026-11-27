using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Profile;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR.OpenXR;

/// <summary>
/// One-step Meta Quest build. Applies the settings Quest needs, then builds an
/// ARM64 APK to Builds/VRMotorRehabCPR.apk. Use Tools > Build Meta Quest APK, or
/// from the command line: -executeMethod QuestBuild.BuildFromCommandLine
/// </summary>
public static class QuestBuild
{
    private const string OutputPath = "Builds/VRMotorRehabCPR.apk";
    private const string PackageName = "com.vrmotorrehab.cpr";
    private const string MobilePipelinePath = "Assets/Settings/Mobile_RPAsset.asset";

    [MenuItem("Tools/Build Meta Quest APK")]
    public static void BuildFromMenu()
    {
        var report = Build();
        EditorUtility.DisplayDialog("Meta Quest build", Describe(report), "OK");
    }

    // For automation inside an open editor: reports to the log instead of a dialog
    public static void BuildAndLog()
    {
        Debug.Log("[QuestBuild] " + Describe(Build()));
    }

    public static void BuildFromCommandLine()
    {
        var report = Build();
        Debug.Log("[QuestBuild] " + Describe(report));
        EditorApplication.Exit(report.summary.result == BuildResult.Succeeded ? 0 : 1);
    }

    private static BuildReport Build()
    {
        // A build profile holds its own copy of these settings, so use the plain Android target
        if (BuildProfile.GetActiveBuildProfile() != null)
            BuildProfile.SetActiveBuildProfile(null);

        if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
            EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android);

        // OpenXR's pre-build validation reads this group and fails if it is still Standalone
        EditorUserBuildSettings.selectedBuildTargetGroup = BuildTargetGroup.Android;

        ApplyPlayerSettings();
        ApplyRenderSettings();
        ApplyOpenXRSettings();
        AssetDatabase.SaveAssets();

        Directory.CreateDirectory(Path.GetDirectoryName(OutputPath));
        var options = new BuildPlayerOptions
        {
            scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
            locationPathName = OutputPath,
            target = BuildTarget.Android,
            targetGroup = BuildTargetGroup.Android,
            options = BuildOptions.None
        };
        return BuildPipeline.BuildPlayer(options);
    }

    private static void ApplyPlayerSettings()
    {
        EditorUserBuildSettings.buildAppBundle = false;
        PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, PackageName);
        PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
        PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel29;
        PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevel34;
        PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
        PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.Vulkan });
        PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;
    }

    // VR-appropriate rendering: sharp text and edges, no HDR buffer, short shadow range
    private static void ApplyRenderSettings()
    {
        var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(MobilePipelinePath);
        if (pipeline == null)
        {
            Debug.LogWarning("[QuestBuild] Mobile pipeline asset not found at " + MobilePipelinePath);
            return;
        }
        pipeline.supportsHDR = false;
        pipeline.msaaSampleCount = 4;
        pipeline.renderScale = 1f;
        pipeline.shadowDistance = 8f;
        EditorUtility.SetDirty(pipeline);
    }

    // Reads controller and hand poses as late as possible, so they lag less behind real movement
    private static void ApplyOpenXRSettings()
    {
        var settings = OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Android);
        if (settings == null) return;
        settings.latencyOptimization = OpenXRSettings.LatencyOptimization.PrioritizeInputPolling;
        EditorUtility.SetDirty(settings);
    }

    private static string Describe(BuildReport report)
    {
        var s = report.summary;
        if (s.result != BuildResult.Succeeded)
            return "Build " + s.result + " with " + s.totalErrors + " error(s). See the Console.";
        // The report's totalSize counts uncompressed content, so measure the APK itself
        long bytes = new FileInfo(OutputPath).Length;
        return "Build succeeded: " + Path.GetFullPath(OutputPath) + " (" + (bytes / (1024 * 1024)) + " MB)";
    }
}
