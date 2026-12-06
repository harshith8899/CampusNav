using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.XR.Management.Metadata;
using UnityEngine;
using UnityEngine.Rendering;

namespace CampusNav.EditorTools
{
    /// <summary>
    /// Builds Builds/CampusNav.apk. From the menu (CampusNav > Build > Android APK)
    /// or from a terminal:
    ///   Unity.exe -batchmode -quit -projectPath . -buildTarget Android
    ///     -executeMethod CampusNav.EditorTools.AndroidBuild.BuildApk -logFile build.log
    /// Also applies the settings ARCore needs, so a fresh checkout builds the same way.
    /// </summary>
    public static class AndroidBuild
    {
        public const string ApkPath = "Builds/CampusNav.apk";
        private const string ScenePath = "Assets/Scenes/NavigationScene.unity";

        [MenuItem("CampusNav/Build/Android APK")]
        public static void BuildApk()
        {
            try
            {
                ApplyArSettings();

                Directory.CreateDirectory(Path.GetDirectoryName(ApkPath));
                EditorUserBuildSettings.buildAppBundle = false;
                BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = new[] { ScenePath },
                    locationPathName = ApkPath,
                    target = BuildTarget.Android,
                    targetGroup = BuildTargetGroup.Android,
                    options = BuildOptions.None,
                });

                Debug.Log($"CampusNav build: {report.summary.result}, {report.summary.totalSize / (1024f * 1024f):0.0} MB, " +
                          $"{report.summary.totalErrors} errors, {report.summary.totalTime}");
                if (Application.isBatchMode) EditorApplication.Exit(report.summary.result == BuildResult.Succeeded ? 0 : 1);
            }
            catch (Exception e)
            {
                Debug.LogError("CampusNav build failed: " + e);
                if (Application.isBatchMode) EditorApplication.Exit(1);
            }
        }

        private static void ApplyArSettings()
        {
            XRLoaderBootstrap.RunOnce();
            if (!XRPackageMetadataStore.IsLoaderAssigned("UnityEngine.XR.ARCore.ARCoreLoader", BuildTargetGroup.Android))
            {
                throw new InvalidOperationException("ARCore loader is not enabled for Android (XR Plug-in Management).");
            }

            PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android, "com.dsce.campusnav");
            PlayerSettings.SetScriptingBackend(BuildTargetGroup.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel24;
            // ARCore (AR Foundation 5) renders the camera feed with OpenGL ES 3, not Vulkan.
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.OpenGLES3 });
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.Portrait;
            AssetDatabase.SaveAssets();
        }
    }
}
