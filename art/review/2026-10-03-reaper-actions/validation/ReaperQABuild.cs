using System;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>Builds only the separate Reaper QA player and restores editor settings afterwards.</summary>
public static class ReaperQABuild
{
    private static readonly string[] Scenes = { "Assets/Scenes/GameStartScene.unity", "Assets/Scenes/GamePlayScene.unity" };
    private const string Company = "CodexValidation";
    private const string Product = "INSPECTOR-Reaper-QA";
    private const string BundleId = "com.codexvalidation.inspector.reaper20261003";

    [Serializable] private sealed class BuildRecord
    {
        public string result, target, architecture, unityVersion, company, product, bundleId, output, completedUtc, error;
        public bool development;
        public int errors, warnings;
        public ulong bytes;
        public string[] scenes, errorMessages;
    }

    [MenuItem("Tools/INSPECTOR/Build Reaper QA Player")]
    public static void BuildMenu() { Build(); }

    public static bool Build()
    {
        bool passed = false;
        string originalCompany = PlayerSettings.companyName;
        string originalProduct = PlayerSettings.productName;
        string originalBundleId = PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Standalone);
        int originalWidth = PlayerSettings.defaultScreenWidth;
        int originalHeight = PlayerSettings.defaultScreenHeight;
        bool originalNativeResolution = PlayerSettings.defaultIsNativeResolution;
        bool originalRunInBackground = PlayerSettings.runInBackground;
        FullScreenMode originalFullscreen = PlayerSettings.fullScreenMode;
        PropertyInfo architectureProperty = null;
        object originalArchitecture = null;
        string output = ResolveOutputPath();
        string reportPath = ResolveReportPath(output);
        try
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Stop Play Mode before building the QA player.");
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Standalone, BuildTarget.StandaloneOSX)) throw new InvalidOperationException("Mac standalone build support is unavailable.");
            foreach (string scene in Scenes) if (AssetDatabase.LoadAssetAtPath<SceneAsset>(scene) == null) throw new InvalidOperationException("Missing build scene: " + scene);
            architectureProperty = FindMacArchitectureProperty();
            if (architectureProperty == null) throw new InvalidOperationException("Mac architecture settings unavailable.");
            originalArchitecture = architectureProperty.GetValue(null);
            string arm64 = Enum.GetNames(architectureProperty.PropertyType).FirstOrDefault(name => name.Equals("ARM64", StringComparison.OrdinalIgnoreCase));
            if (arm64 == null) throw new InvalidOperationException("Native ARM64 architecture is unavailable.");
            architectureProperty.SetValue(null, Enum.Parse(architectureProperty.PropertyType, arm64));

            PlayerSettings.companyName = Company;
            PlayerSettings.productName = Product;
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Standalone, BundleId);
            PlayerSettings.defaultScreenWidth = 1920;
            PlayerSettings.defaultScreenHeight = 1080;
            PlayerSettings.defaultIsNativeResolution = false;
            PlayerSettings.runInBackground = true;
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes = Scenes, locationPathName = output, target = BuildTarget.StandaloneOSX, options = BuildOptions.None });
            var record = new BuildRecord { result = report.summary.result.ToString(), target = BuildTarget.StandaloneOSX.ToString(), architecture = arm64, unityVersion = Application.unityVersion, company = PlayerSettings.companyName, product = PlayerSettings.productName, bundleId = PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Standalone), output = output, development = (report.summary.options & BuildOptions.Development) != 0, errors = report.summary.totalErrors, warnings = report.summary.totalWarnings, bytes = report.summary.totalSize, scenes = Scenes, completedUtc = DateTime.UtcNow.ToString("O") };
            record.errorMessages = report.steps.SelectMany(step => step.messages).Where(message => message.type == LogType.Error || message.type == LogType.Exception || message.type == LogType.Assert).Select(message => message.content).Distinct().ToArray();
            Directory.CreateDirectory(Path.GetDirectoryName(reportPath));
            File.WriteAllText(reportPath, JsonUtility.ToJson(record, true));
            passed = report.summary.result == BuildResult.Succeeded;
            Debug.Log("[ReaperQABuild] " + record.result + " — " + output);
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            Directory.CreateDirectory(Path.GetDirectoryName(reportPath));
            File.WriteAllText(reportPath, JsonUtility.ToJson(new BuildRecord { result = "Failed", target = BuildTarget.StandaloneOSX.ToString(), architecture = "ARM64", unityVersion = Application.unityVersion, company = Company, product = Product, bundleId = BundleId, output = output, scenes = Scenes, completedUtc = DateTime.UtcNow.ToString("O"), error = exception.ToString() }, true));
        }
        finally
        {
            PlayerSettings.companyName = originalCompany;
            PlayerSettings.productName = originalProduct;
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Standalone, originalBundleId);
            PlayerSettings.defaultScreenWidth = originalWidth;
            PlayerSettings.defaultScreenHeight = originalHeight;
            PlayerSettings.defaultIsNativeResolution = originalNativeResolution;
            PlayerSettings.runInBackground = originalRunInBackground;
            PlayerSettings.fullScreenMode = originalFullscreen;
            if (architectureProperty != null && originalArchitecture != null) architectureProperty.SetValue(null, originalArchitecture);
            AssetDatabase.SaveAssets();
            if (Application.isBatchMode) EditorApplication.Exit(passed ? 0 : 1);
        }
        return passed;
    }

    public static void RunBatch() { Build(); }

    private static string ResolveOutputPath()
    {
        string configured = Environment.GetEnvironmentVariable("INSPECTOR_REAPER_QA_APP");
        return Path.GetFullPath(string.IsNullOrWhiteSpace(configured) ? "Builds/INSPECTOR-Reaper-QA.app" : configured);
    }

    private static string ResolveReportPath(string output)
    {
        string configured = Environment.GetEnvironmentVariable("INSPECTOR_REAPER_QA_BUILD_REPORT");
        return Path.GetFullPath(string.IsNullOrWhiteSpace(configured) ? Path.Combine(Path.GetDirectoryName(output), "reaper-qa-build-report.json") : configured);
    }

    private static PropertyInfo FindMacArchitectureProperty()
    {
        var type = AppDomain.CurrentDomain.GetAssemblies().Select(assembly => assembly.GetType("UnityEditor.OSXStandalone.UserBuildSettings")).FirstOrDefault(candidate => candidate != null);
        return type?.GetProperty("architecture", BindingFlags.Public | BindingFlags.Static);
    }
}
