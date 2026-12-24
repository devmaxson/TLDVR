using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Management;

namespace TLDVR.Runtime.Editor
{

public static class BuildRuntime
{
    private const string LoaderTypeName = "UnityEngine.XR.OpenXR.OpenXRLoader";
    private const string ScenePath = "Assets/TLDVRRuntime.unity";
    private const string SettingsPath = "Assets/XR/TLDVRXRSettings.asset";
    private const string OutputPath = "Build/TLDVRRuntime.exe";

    public static void BuildWindowsRuntime()
    {
        ConfigureOpenXr();
        EnsureBootstrapScene();

        PlayerSettings.SetScriptingBackend(
            NamedBuildTarget.Standalone,
            ScriptingImplementation.Mono2x);
        PlayerSettings.SetArchitecture(NamedBuildTarget.Standalone, 1);
        PlayerSettings.productName = "TLDVRRuntime";
        PlayerSettings.companyName = "TLDVR";

        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = new[] { ScenePath },
            locationPathName = OutputPath,
            target = BuildTarget.StandaloneWindows64,
            options = BuildOptions.Development
        });

        if (report.summary.result != BuildResult.Succeeded)
        {
            throw new InvalidOperationException(
                $"Runtime build failed: {report.summary.result} ({report.summary.totalErrors} errors)");
        }

        Debug.Log($"TLDVR runtime build completed: {Path.GetFullPath(OutputPath)}");
    }

    private static void ConfigureOpenXr()
    {
        Directory.CreateDirectory("Assets/XR");
        var perBuildTarget = AssetDatabase.LoadAssetAtPath<XRGeneralSettingsPerBuildTarget>(SettingsPath);
        if (perBuildTarget == null)
        {
            perBuildTarget = ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>();
            AssetDatabase.CreateAsset(perBuildTarget, SettingsPath);
        }

        var settings = perBuildTarget.SettingsForBuildTarget(BuildTargetGroup.Standalone);
        if (settings == null)
        {
            settings = ScriptableObject.CreateInstance<XRGeneralSettings>();
            settings.name = "TLDVR Standalone Settings";
            perBuildTarget.SetSettingsForBuildTarget(BuildTargetGroup.Standalone, settings);
            AssetDatabase.AddObjectToAsset(settings, perBuildTarget);
        }

        settings.InitManagerOnStart = true;
        var manager = settings.AssignedSettings;
        if (manager == null)
        {
            manager = ScriptableObject.CreateInstance<XRManagerSettings>();
            manager.name = "TLDVR OpenXR Providers";
            settings.AssignedSettings = manager;
            AssetDatabase.AddObjectToAsset(manager, perBuildTarget);
        }

        EditorBuildSettings.AddConfigObject(XRGeneralSettings.k_SettingsKey, perBuildTarget, true);

        if (!manager.activeLoaders.Any(loader => loader != null && loader.GetType().FullName == LoaderTypeName)
            && !XRPackageMetadataStore.AssignLoader(manager, LoaderTypeName, BuildTargetGroup.Standalone))
        {
            throw new InvalidOperationException("Could not assign the Unity OpenXR loader.");
        }

        EditorUtility.SetDirty(settings);
        EditorUtility.SetDirty(manager);
        EditorUtility.SetDirty(perBuildTarget);
        AssetDatabase.SaveAssets();
    }

    private static void EnsureBootstrapScene()
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var cameraObject = new GameObject("Runtime Dependency Camera");
        cameraObject.AddComponent<Camera>();
        SceneManager.MoveGameObjectToScene(cameraObject, scene);
        EditorSceneManager.SaveScene(scene, ScenePath);
    }
}
}
