using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.XR.OpenXR;

namespace VRiMS.Developer.Editor
{
    /// <summary>
    /// Meta Quest (standalone Android, ARM64) export tools. The Quest DLC mirrors the
    /// Windows package format with an android-arm64 manifest. The website accepts
    /// it as a Quest simulation delivery subject to the existing review workflow.
    /// The APK preview bakes the open scene into a sideloadable APK for on-headset
    /// testing without any player or DLC infrastructure.
    /// </summary>
    public static class QuestExporter
    {
        const string RequiredUnityVersion = "6000.3.10f1";
        const string Platform = "android-arm64";
        const string OpenXrLoaderPath = "Packages/com.unity.xr.openxr/Runtime/OpenXRLoader.cs";
        const string XrSettingsPath = "Assets/XR/XRGeneralSettingsPerBuildTarget.asset";

        [Serializable]
        class Manifest
        {
            public int schema = 1;
            public string platform = Platform;
            public string unityVersion;
            public string scene;
            public string bundleSha256;
            public string sceneSha256;
        }

        [MenuItem("VRiMS/Export Open Scene as Quest DLC (Android)")]
        public static void ExportQuestDlc()
        {
            string scene = SavedScene();
            string destination = EditorUtility.SaveFilePanel("Export Quest simulation", "", "QuestSimulation", "zip");
            if (string.IsNullOrEmpty(destination)) return;
            ExportQuestDlcTo(scene, destination);
        }

        public static void ExportQuestDlcTo(string scene, string destination)
        {
            ExportAndroidDlcTo(scene, destination, Platform);
        }

        internal static void ExportAndroidDlcTo(string scene, string destination, string platform)
        {
            SimulationExporter.RequireCanonicalProjectPath();
            if (platform != Platform && platform != "android-pico-arm64")
                throw new ArgumentException("Unknown Android DLC platform", nameof(platform));
            ReplayExportPreflight.WarnIfUnverified();
            string work = Path.Combine(Path.GetTempPath(), "vrims-android-" + Guid.NewGuid());
            string staged = destination + ".tmp";
            var previousTarget = EditorUserBuildSettings.activeBuildTarget;
            var previousGroup = EditorUserBuildSettings.selectedBuildTargetGroup;
            var log = new BuildLog();
            var identity = SceneIdentity.Create(scene);
            try
            {
                Directory.CreateDirectory(work);
                AssetBundleManifest build;
                Application.logMessageReceived += log.Capture;
                try
                {
                    build = BuildPipeline.BuildAssetBundles(work, new[] {
                        new AssetBundleBuild { assetBundleName = "simulation.bundle", assetNames = new[] { scene } }
                    }, BuildAssetBundleOptions.ChunkBasedCompression, BuildTarget.Android);
                }
                finally
                {
                    Application.logMessageReceived -= log.Capture;
                }
                // Unity can still return a manifest after logging build errors.
                if (build == null || log.CreatorInactive || log.Errors.Count != 0)
                    throw new Exception((platform == "android-pico-arm64" ? "Pico" : "Quest") + " DLC build failed or logged errors. Check the Unity Console and Android Build Support, fix the errors and export again.");
                SimulationExporter.RequireSuccessfulBundleBuild(build, platform == "android-pico-arm64" ? "Pico" : "Quest", work, BuildTarget.Android);
                string bundle = Path.Combine(work, "simulation.bundle");
                string hash;
                using (var input = File.OpenRead(bundle))
                using (var sha = SHA256.Create())
                    hash = BitConverter.ToString(sha.ComputeHash(input)).Replace("-", "").ToLowerInvariant();
                var after = SceneIdentity.Create(scene);
                if (after.SceneSha256 != identity.SceneSha256)
                    throw new Exception("Scene assets changed during export (" + SceneIdentity.DescribeChanges(identity, after) + "); export both platforms again.");
                var manifest = new Manifest { platform = platform, unityVersion = Application.unityVersion, scene = scene, bundleSha256 = hash, sceneSha256 = identity.SceneSha256 };
                using (var file = File.Create(staged))
                using (var zip = new ZipArchive(file, ZipArchiveMode.Create))
                {
                    using (var writer = new StreamWriter(zip.CreateEntry("manifest.json").Open()))
                        writer.Write(JsonUtility.ToJson(manifest, true));
                    var entry = zip.CreateEntry("simulation.bundle", System.IO.Compression.CompressionLevel.NoCompression);
                    using var input = File.OpenRead(bundle);
                    using var output = entry.Open();
                    input.CopyTo(output);
                }
                if (new FileInfo(staged).Length > SimulationExporter.MaxUploadBytes)
                    throw new Exception((platform == "android-pico-arm64" ? "Pico" : "Quest") + " ZIP is " + SimulationExporter.Size(staged) + ", above the VRiMS 5 GiB upload limit.");
                File.Copy(staged, destination, true);
                Debug.Log("VRiMS Quest DLC exported: " + destination + ". " + log.Summary.Split('\n')[0]);
            }
            finally
            {
                if (EditorUserBuildSettings.activeBuildTarget != previousTarget)
                {
                    EditorUserBuildSettings.SwitchActiveBuildTargetAsync(previousGroup, previousTarget);
                    Debug.Log("VRiMS: switching the editor back to " + previousTarget + "; let the asset reimport finish.");
                }
                if (File.Exists(staged)) File.Delete(staged);
                if (Directory.Exists(work)) Directory.Delete(work, true);
            }
        }

        [MenuItem("VRiMS/Build Open Scene as Quest APK (Preview)")]
        public static void BuildQuestApk()
        {
            SimulationExporter.RequireCanonicalProjectPath();
            string scene = SavedScene();
            string destination = EditorUtility.SaveFilePanel("Build Quest APK", "", "vrims-quest", "apk");
            if (string.IsNullOrEmpty(destination)) return;
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
                throw new InvalidOperationException("Switch Unity to Android and wait for reimport before building the Quest APK. If the project uses Creator, activate its licence first.");
            SimulationExporter.RequireClearSimulationStaging(Application.dataPath);
            EnsureAndroidXr();
            var target = NamedBuildTarget.Android;
            var previousTarget = EditorUserBuildSettings.activeBuildTarget;
            var previousGroup = EditorUserBuildSettings.selectedBuildTargetGroup;
            var previousBackend = PlayerSettings.GetScriptingBackend(target);
            var previousStripping = PlayerSettings.GetManagedStrippingLevel(target);
            var previousArchitectures = PlayerSettings.Android.targetArchitectures;
            var log = new BuildLog();
            try
            {
                PlayerSettings.SetScriptingBackend(target, ScriptingImplementation.IL2CPP);
                PlayerSettings.SetManagedStrippingLevel(target, ManagedStrippingLevel.Disabled);
                PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
                Application.logMessageReceived += log.Capture;
                BuildReport report;
                try
                {
                    report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                    {
                        scenes = new[] { scene },
                        target = BuildTarget.Android,
                        locationPathName = destination,
                        options = BuildOptions.None
                    });
                }
                finally
                {
                    Application.logMessageReceived -= log.Capture;
                }
                if (report.summary.result != BuildResult.Succeeded || log.CreatorInactive)
                    throw new Exception("Quest APK build failed. Fix the errors in the Unity Console and build again: " + report.summary.result +
                        (log.CreatorInactive ? " (Creator reported HasValidLicense = False)" : "") + "\n" + log.Summary);
                Debug.Log("VRiMS Quest APK built: " + destination + " (" + new FileInfo(destination).Length + " bytes). Install with adb install -r and launch it from the Quest library. " + log.Summary.Split('\n')[0]);
            }
            finally
            {
                PlayerSettings.SetScriptingBackend(target, previousBackend);
                PlayerSettings.SetManagedStrippingLevel(target, previousStripping);
                PlayerSettings.Android.targetArchitectures = previousArchitectures;
                // Burst leaves its AOT backup (about a gigabyte) beside the output path, named after it without the extension.
                string burstBackup = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(destination)),
                    Path.GetFileNameWithoutExtension(destination) + "_BackUpThisFolder_ButDontShipItWithYourGame");
                if (Directory.Exists(burstBackup)) Directory.Delete(burstBackup, true);
                AssetDatabase.SaveAssets();
                if (EditorUserBuildSettings.activeBuildTarget != previousTarget)
                {
                    EditorUserBuildSettings.SwitchActiveBuildTargetAsync(previousGroup, previousTarget);
                    Debug.Log("VRiMS: switching the editor back to " + previousTarget + "; let the asset reimport finish.");
                }
            }
        }

        /// <summary>Collects error-level messages logged during a build so a partial
        /// artifact is not silently published when Unity returns a manifest.</summary>
        sealed class BuildLog
        {
            public readonly List<string> Errors = new List<string>();
            public bool CreatorInactive { get; private set; }

            public void Capture(string condition, string stackTrace, LogType type)
            {
                if (condition.Contains("HasValidLicense = False")) CreatorInactive = true;
                if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert) return;
                string first = condition.Split('\n')[0].Trim();
                if (!Errors.Contains(first)) Errors.Add(first);
            }

            public string Summary => Errors.Count == 0 ? "No error-level log messages." :
                Errors.Count + " error-level log message(s):\n" + string.Join("\n", Errors.Select(e => "- " + e));
        }

        /// <summary>Creates the Android XR Plug-in Management settings, enables the OpenXR
        /// loader with XR initialized on start, and turns on the Quest/Oculus interaction
        /// profiles and the Meta Quest feature for Android. Mirrors the setup script's
        /// persistent-loader pattern, verified against XR Plug-in Management 4.5.4.</summary>
        static void EnsureAndroidXr()
        {
            var containerType = FindLoadedType("UnityEditor.XR.Management.XRGeneralSettingsPerBuildTarget");
            if (containerType == null)
                throw new InvalidOperationException("XR Plug-in Management is not installed. Run VRiMS > Setup Developer Project first.");
            var container = containerType.GetMethod("GetOrCreate", BindingFlags.Static | BindingFlags.NonPublic)?.Invoke(null, null);
            if (container == null)
                throw new InvalidOperationException("XR settings container missing.");
            if (!(bool)(containerType.GetMethod("HasSettingsForBuildTarget")?.Invoke(container, new object[] { BuildTargetGroup.Android }) ?? false))
                containerType.GetMethod("CreateDefaultSettingsForBuildTarget")?.Invoke(container, new object[] { BuildTargetGroup.Android });
            if (!(bool)(containerType.GetMethod("HasManagerSettingsForBuildTarget")?.Invoke(container, new object[] { BuildTargetGroup.Android }) ?? false))
                containerType.GetMethod("CreateDefaultManagerSettingsForBuildTarget")?.Invoke(container, new object[] { BuildTargetGroup.Android });
            AssetDatabase.SaveAssets();

            var settings = FindGroupSettings("Android");
            if (settings == null)
                throw new InvalidOperationException("XR Plug-in Management has no Android settings; open Project Settings > XR Plug-in Management once and retry.");
            var settingsSo = new SerializedObject(settings);
            var initOnStart = settingsSo.FindProperty("m_InitManagerOnStart");
            if (initOnStart != null && initOnStart.intValue == 0)
            {
                // A standalone headset has no launcher menu; XR must come up on start.
                initOnStart.intValue = 1;
                settingsSo.ApplyModifiedPropertiesWithoutUndo();
            }
            var managerInstance = settingsSo.FindProperty("m_LoaderManagerInstance")?.objectReferenceValue;
            if (managerInstance == null)
                throw new InvalidOperationException("XR Plug-in Management has no loader manager for Android; open Project Settings > XR Plug-in Management and retry.");
            var managerSo = new SerializedObject(managerInstance);
            var loaders = managerSo.FindProperty("m_Loaders");
            if (loaders == null)
                throw new InvalidOperationException("Could not read the XR loader list for Android.");
            // XR Plug-in Management stores persistent loader instances, not script
            // references; a MonoScript assignment serializes as null.
            var script = AssetDatabase.LoadAssetAtPath<MonoScript>(OpenXrLoaderPath);
            var loaderType = script?.GetClass();
            if (loaderType == null || !typeof(ScriptableObject).IsAssignableFrom(loaderType))
                throw new InvalidOperationException("Could not load the OpenXR loader class (" + OpenXrLoaderPath + ").");
            for (int i = loaders.arraySize - 1; i >= 0; i--)
            {
                if (loaders.GetArrayElementAtIndex(i).objectReferenceValue == null)
                    loaders.DeleteArrayElementAtIndex(i);
            }
            bool enabled = false;
            for (int i = 0; i < loaders.arraySize; i++)
            {
                var reference = loaders.GetArrayElementAtIndex(i).objectReferenceValue;
                if (reference != null && reference.GetType() == loaderType)
                {
                    enabled = true;
                    break;
                }
            }
            if (!enabled)
            {
                Directory.CreateDirectory("Assets/XR/Loaders");
                string loaderAssetPath = "Assets/XR/Loaders/" + loaderType.Name + ".asset";
                var loaderInstance = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(loaderAssetPath);
                if (loaderInstance == null)
                {
                    loaderInstance = ScriptableObject.CreateInstance(loaderType);
                    loaderInstance.name = loaderType.Name;
                    AssetDatabase.CreateAsset(loaderInstance, loaderAssetPath);
                }
                loaders.arraySize++;
                loaders.GetArrayElementAtIndex(loaders.arraySize - 1).objectReferenceValue = loaderInstance;
                managerSo.ApplyModifiedPropertiesWithoutUndo();
                AssetDatabase.SaveAssets();
            }
            var openXr = OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Android);
            if (openXr == null)
                throw new InvalidOperationException("OpenXR has no Android settings; open Project Settings > XR Plug-in Management > Android once and retry.");
            bool hasMetaFeature = false;
            bool hasTouchProfile = false;
            foreach (var feature in openXr.GetFeatures())
            {
                string name = feature.GetType().Name;
                if (name == "MetaQuestFeature") hasMetaFeature = true;
                if (name == "OculusTouchControllerProfile") hasTouchProfile = true;
                if (name == "OculusQuestFeature" && feature.enabled)
                {
                    feature.enabled = false;
                    EditorUtility.SetDirty(feature);
                }
                else if (name == "MetaQuestFeature" || name == "OculusTouchControllerProfile" ||
                         name == "MetaQuestTouchProControllerProfile" || name == "MetaQuestTouchPlusControllerProfile")
                {
                    if (!feature.enabled)
                    {
                        feature.enabled = true;
                        EditorUtility.SetDirty(feature);
                    }
                }
            }
            if (!hasMetaFeature || !hasTouchProfile)
                throw new InvalidOperationException("The installed OpenXR package does not expose the required Meta Quest and Oculus Touch features.");
            EditorUtility.SetDirty(openXr);
            AssetDatabase.SaveAssets();
            Debug.Log("VRiMS: Android XR configured with OpenXR, XR init on start and the Quest/Oculus interaction profiles.");
        }

        static UnityEngine.Object FindGroupSettings(string target)
        {
            if (!File.Exists(XrSettingsPath)) return null;
            foreach (var obj in AssetDatabase.LoadAllAssetsAtPath(XrSettingsPath))
            {
                if (obj != null && obj.name == target + " Settings")
                    return obj;
            }
            return null;
        }

        static Type FindLoadedType(string fullName)
        {
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                var type = assembly.GetType(fullName, false);
                if (type != null) return type;
            }
            return null;
        }

        static string SavedScene()
        {
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.isDirty || string.IsNullOrEmpty(scene.path))
                throw new InvalidOperationException("Save the simulation scene before exporting.");
            if (Application.unityVersion != RequiredUnityVersion)
                throw new InvalidOperationException("Use Unity " + RequiredUnityVersion + " for this VRiMS player version.");
            return scene.path;
        }
    }
}
