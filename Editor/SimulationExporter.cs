using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace VRiMS.Developer.Editor
{
    public static class SimulationExporter
    {
        [Serializable]
        private class Manifest
        {
            public int schema = 1;
            public string platform = "windows-x64";
            public string unityVersion;
            public string scene;
            public string bundleSha256;
            public string sceneSha256;
        }

        // Mirrors the VRiMS upload limit for one ZIP and for each native package inside it.
        internal const long MaxUploadBytes = 5L << 30;

        [MenuItem("VRiMS/Export Open Scene as Windows DLC")]
        public static void ExportWindows()
        {
            string scene = SavedScene();
            string destination = EditorUtility.SaveFilePanel("Export Windows simulation", "", "WindowsSimulation", "zip");
            if (string.IsNullOrEmpty(destination)) return;
            ExportWindowsTo(scene, destination);
        }

        public static void ExportWindowsTo(string scene, string destination)
        {
            RequireCanonicalProjectPath();
            ReplayExportPreflight.WarnIfUnverified();
            string work = Path.Combine(Path.GetTempPath(), "vrims-export-" + Guid.NewGuid());
            string staged = destination + ".tmp";
            var target = NamedBuildTarget.Standalone;
            var backend = PlayerSettings.GetScriptingBackend(target);
            var stripping = PlayerSettings.GetManagedStrippingLevel(target);
            var identity = SceneIdentity.Create(scene);
            int buildErrors = 0;
            void CaptureBuildError(string condition, string stackTrace, LogType type)
            {
                if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
                    buildErrors++;
            }
            try
            {
                Directory.CreateDirectory(work);
                PlayerSettings.SetScriptingBackend(target, ScriptingImplementation.Mono2x);
                PlayerSettings.SetManagedStrippingLevel(target, ManagedStrippingLevel.Disabled);
                AssetBundleManifest build;
                Application.logMessageReceived += CaptureBuildError;
                try
                {
                    build = BuildPipeline.BuildAssetBundles(work, new[] {
                        new AssetBundleBuild { assetBundleName = "simulation.bundle", assetNames = new[] { scene } }
                    }, BuildAssetBundleOptions.ChunkBasedCompression, BuildTarget.StandaloneWindows64);
                }
                finally
                {
                    Application.logMessageReceived -= CaptureBuildError;
                }
                if (build == null || buildErrors != 0)
                    throw new Exception("Windows DLC build failed. Fix the errors in the Unity Console before exporting.");
                RequireSuccessfulBundleBuild(build, "Windows", work, BuildTarget.StandaloneWindows64);
                string bundle = Path.Combine(work, "simulation.bundle");
                string hash;
                using (var input = File.OpenRead(bundle))
                using (var sha = SHA256.Create())
                    hash = BitConverter.ToString(sha.ComputeHash(input)).Replace("-", "").ToLowerInvariant();
                var after = SceneIdentity.Create(scene);
                if (after.SceneSha256 != identity.SceneSha256)
                    throw new Exception("Scene assets changed during export (" + SceneIdentity.DescribeChanges(identity, after) + "); export all platforms again.");
                var manifest = new Manifest { unityVersion = Application.unityVersion, scene = scene, bundleSha256 = hash, sceneSha256 = identity.SceneSha256 };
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
                if (new FileInfo(staged).Length > MaxUploadBytes)
                    throw new Exception("Windows ZIP is " + Size(staged) + ", above the VRiMS 5 GiB upload limit.");
                File.Copy(staged, destination, true);
                Debug.Log("VRiMS Windows DLC exported: " + destination);
            }
            finally
            {
                PlayerSettings.SetScriptingBackend(target, backend);
                PlayerSettings.SetManagedStrippingLevel(target, stripping);
                if (File.Exists(staged)) File.Delete(staged);
                if (Directory.Exists(work)) Directory.Delete(work, true);
            }
        }

        [MenuItem("VRiMS/Export Open Scene as WebXR ZIP")]
        public static void ExportWebXR()
        {
            string scene = SavedScene();
            string destination = EditorUtility.SaveFilePanel("Export WebXR simulation", "", "WebXRSimulation", "zip");
            if (string.IsNullOrEmpty(destination)) return;
            ExportWebXRTo(scene, destination);
        }

        [MenuItem("VRiMS/Export Open Scene as Paired WebXR Quest Pico and Windows ZIP")]
        public static void ExportPaired()
        {
            string scene = SavedScene();
            string destination = EditorUtility.SaveFilePanel("Export paired simulation", "", "VRiMSPairedSimulation", "zip");
            if (string.IsNullOrEmpty(destination)) return;
            ExportPairedTo(scene, destination);
        }

        public static void ExportPairedTo(string scene, string destination)
        {
            string work = Path.Combine(Path.GetTempPath(), "vrims-pair-" + Guid.NewGuid());
            string staged = destination + ".tmp";
            try
            {
                Directory.CreateDirectory(work);
                var before = SceneIdentity.Create(scene);
                string web = Path.Combine(work, "web.zip"), quest = Path.Combine(work, "quest.zip"), pico = Path.Combine(work, "pico.zip"), windows = Path.Combine(work, "windows.zip");
                ExportWebXRTo(scene, web);
                QuestExporter.ExportQuestDlcTo(scene, quest);
                QuestExporter.ExportAndroidDlcTo(scene, pico, "android-pico-arm64");
                ExportWindowsTo(scene, windows);
                var after = SceneIdentity.Create(scene);
                if (after.SceneSha256 != before.SceneSha256)
                    throw new Exception("Scene dependencies changed between exports (" + SceneIdentity.DescribeChanges(before, after) + "). Export the pair again.");
                using (var output = ZipFile.Open(staged, ZipArchiveMode.Create))
                {
                    using (var input = ZipFile.OpenRead(web))
                        foreach (var entry in input.Entries)
                        {
                            var copy = output.CreateEntry("WebXR/" + entry.FullName, System.IO.Compression.CompressionLevel.Optimal);
                            using var source = entry.Open();
                            using var target = copy.Open();
                            source.CopyTo(target);
                        }
                    output.CreateEntryFromFile(quest, "QuestSimulation.zip", System.IO.Compression.CompressionLevel.NoCompression);
                    output.CreateEntryFromFile(pico, "PicoSimulation.zip", System.IO.Compression.CompressionLevel.NoCompression);
                    output.CreateEntryFromFile(windows, "WindowsSimulation.zip", System.IO.Compression.CompressionLevel.NoCompression);
                }
                if (new FileInfo(staged).Length > MaxUploadBytes)
                    throw new Exception("Paired ZIP is " + Size(staged) + ", above the VRiMS 5 GiB upload limit (WebXR " + Size(web) +
                        ", Quest " + Size(quest) + ", Pico " + Size(pico) + ", Windows " + Size(windows) + "). Export fewer platforms together or reduce the scene's assets.");
                File.Copy(staged, destination, true);
                Debug.Log("VRiMS paired simulation exported: " + destination);
            }
            finally
            {
                if (File.Exists(staged)) File.Delete(staged);
                if (Directory.Exists(work)) Directory.Delete(work, true);
            }
        }

        [MenuItem("VRiMS/Export Open Scene as Paired WebXR and Pico ZIP")]
        public static void ExportPairedPico()
        {
            string scene = SavedScene();
            string destination = EditorUtility.SaveFilePanel("Export paired WebXR and Pico simulation", "", "VRiMSPicoPairedSimulation", "zip");
            if (string.IsNullOrEmpty(destination)) return;
            ExportPairedPicoTo(scene, destination);
        }

        public static void ExportPairedPicoTo(string scene, string destination)
        {
            string work = Path.Combine(Path.GetTempPath(), "vrims-pico-pair-" + Guid.NewGuid());
            string staged = destination + ".tmp";
            try
            {
                Directory.CreateDirectory(work);
                var before = SceneIdentity.Create(scene);
                string web = Path.Combine(work, "web.zip"), pico = Path.Combine(work, "pico.zip");
                ExportWebXRTo(scene, web);
                QuestExporter.ExportAndroidDlcTo(scene, pico, "android-pico-arm64");
                var after = SceneIdentity.Create(scene);
                if (after.SceneSha256 != before.SceneSha256)
                    throw new Exception("Scene dependencies changed between exports (" + SceneIdentity.DescribeChanges(before, after) + "). Export both platforms again.");
                using (var output = ZipFile.Open(staged, ZipArchiveMode.Create))
                {
                    using (var input = ZipFile.OpenRead(web))
                        foreach (var entry in input.Entries)
                        {
                            var copy = output.CreateEntry("WebXR/" + entry.FullName, System.IO.Compression.CompressionLevel.Optimal);
                            using var source = entry.Open();
                            using var target = copy.Open();
                            source.CopyTo(target);
                        }
                    output.CreateEntryFromFile(pico, "PicoSimulation.zip", System.IO.Compression.CompressionLevel.NoCompression);
                }
                if (new FileInfo(staged).Length > MaxUploadBytes)
                    throw new Exception("Paired ZIP is " + Size(staged) + ", above the VRiMS 5 GiB upload limit (WebXR " + Size(web) + ", Pico " + Size(pico) + "). Reduce the scene's assets.");
                File.Copy(staged, destination, true);
                Debug.Log("VRiMS paired WebXR and Pico simulation exported: " + destination);
            }
            finally
            {
                if (File.Exists(staged)) File.Delete(staged);
                if (Directory.Exists(work)) Directory.Delete(work, true);
            }
        }

        // AR Foundation temporarily moves these Resources assets during player builds.
        // A stale destination causes the move to fail while Unity still reports success.
        internal static void RequireClearSimulationStaging(string assets)
        {
            if (BuildPipeline.isBuildingPlayer)
                throw new InvalidOperationException("Wait for the current player build to finish before exporting.");

            var stale = new List<string>();
            foreach (var source in new[] {
                "XR/Resources/XRSimulationRuntimeSettings.asset",
                "XR/UserSimulationSettings/Resources/XRSimulationPreferences.asset"
            })
            {
                var temporary = "XR/Temp/" + Path.GetFileName(source);
                var active = Path.Combine(assets, source);
                var path = Path.Combine(assets, temporary);
                if (!File.Exists(active) || !File.Exists(path)) continue;

                // Check both pairs before moving either. Only the class label can change
                // when Unity upgrades the same serialized settings to a newer version.
                var guid = SettingsGuid(path);
                var activeGuid = SettingsGuid(active);
                if (guid == null || activeGuid == null || guid == activeGuid ||
                    AssetDatabase.GUIDToAssetPath(guid) != "Assets/" + temporary ||
                    AssetDatabase.GUIDToAssetPath(activeGuid) != "Assets/" + source ||
                    SettingsText(path) != SettingsText(active) ||
                    File.ReadAllText(path + ".meta").Replace("\nguid: " + guid, "\nguid: " + activeGuid).Replace("\r\n", "\n") !=
                    File.ReadAllText(active + ".meta").Replace("\r\n", "\n"))
                    throw StagingConflict(source, temporary, "Settings or metadata differ or cannot be verified.");
                var reference = FindSettingsReference(assets, "Assets/" + temporary, guid);
                if (reference != null)
                    throw StagingConflict(source, temporary, "Temporary settings referenced by " + reference + ".");
                stale.Add(path);
            }
            if (stale.Count == 0) return;

            var backup = Path.Combine(Directory.GetParent(assets).FullName, "VRiMS-XR-Backups", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(backup);
            var moved = new Stack<string>();
            try
            {
                foreach (var path in stale)
                foreach (var file in new[] { path, path + ".meta" })
                {
                    File.Move(file, Path.Combine(backup, Path.GetFileName(file)));
                    moved.Push(file);
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                foreach (var file in moved)
                    File.Move(Path.Combine(backup, Path.GetFileName(file)), file);
                throw new IOException("Cannot archive XR Simulation settings in " + backup, e);
            }
            Debug.Log("VRiMS archived duplicate XR Simulation settings and metadata in " + backup);
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            foreach (var path in stale)
                if (File.Exists(path) || File.Exists(path + ".meta"))
                    throw new InvalidOperationException("XR Simulation staging was recreated during import. Check " + path);
        }

        static InvalidOperationException StagingConflict(string source, string temporary, string reason) =>
            new InvalidOperationException($"XR Simulation staging conflict between Assets/{source} and Assets/{temporary}. " +
                reason + " Compare both assets and their GUID references before moving either asset and its .meta outside Assets.");

        static string SettingsGuid(string path)
        {
            if (!File.Exists(path + ".meta")) return null;
            var match = System.Text.RegularExpressions.Regex.Match(File.ReadAllText(path + ".meta"),
                @"(?m)^guid: ([0-9a-f]{32})\r?$");
            return match.Success ? match.Groups[1].Value : null;
        }

        static string SettingsText(string path)
        {
            var text = File.ReadAllText(path).Replace("\r\n", "\n");
            var name = Path.GetFileNameWithoutExtension(path);
            if (!text.StartsWith("%YAML ", StringComparison.Ordinal) || !text.Contains("\n  m_Name: " + name + "\n"))
                throw new InvalidOperationException("Cannot verify XR Simulation settings in " + path);
            return text.Replace("\n  m_EditorClassIdentifier: Unity.XR.Simulation::UnityEngine.XR.Simulation." + name + "\n",
                "\n  m_EditorClassIdentifier: \n");
        }

        static string FindSettingsReference(string assets, string temporary, string guid)
        {
            // Unity tracks serialized references even for binary scenes and prefabs.
            foreach (var path in AssetDatabase.GetAllAssetPaths())
            {
                if (path == temporary || AssetDatabase.IsValidFolder(path)) continue;
                if (Array.IndexOf(AssetDatabase.GetDependencies(path, false), temporary) >= 0) return path;
            }
            var settings = Path.Combine(Directory.GetParent(assets).FullName, "ProjectSettings");
            foreach (var file in Directory.EnumerateFiles(settings, "*", SearchOption.AllDirectories))
                if (File.ReadAllText(file).IndexOf(guid, StringComparison.OrdinalIgnoreCase) >= 0) return file;
            return null;
        }

        public static void ExportWebXRTo(string scene, string destination)
        {
            RequireCanonicalProjectPath();
            RequireClearSimulationStaging(Application.dataPath);
            ReplayExportPreflight.WarnIfUnverified();
            if (UnityEditor.PackageManager.PackageInfo.FindForAssetPath("Packages/com.de-panther.webxr/package.json") == null)
                throw new InvalidOperationException("Install WebXR Export and configure the WebXR loader, template and scene before exporting.");
            string template = PlayerSettings.WebGL.template ?? string.Empty;
            if (template.IndexOf("WebXR", StringComparison.OrdinalIgnoreCase) < 0)
                throw new InvalidOperationException(
                    "The WebGL template '" + template + "' has no WebXR glue. Run VRiMS > Setup Developer Project, or select Project Settings > Player > WebGL > Resolution and Presentation > WebGL Template > WebXRFullView2020 before exporting.");
            // Ensure the VRiMS replay controls are present in the template.
            string templateRoot = Path.Combine(Application.dataPath, "WebGLTemplates", "WebXRFullView2020");
            if (Directory.Exists(templateRoot) && !File.Exists(Path.Combine(templateRoot, "TemplateData", "vrims-replay-controls.js")))
                throw new InvalidOperationException("The WebXR template is missing vrims-replay-controls.js. Run VRiMS > Setup Developer Project to install the replay controls.");
            string work = Path.Combine(Path.GetTempPath(), "vrims-webxr-" + Guid.NewGuid());
            string staged = destination + ".tmp";
            var original = PlayerSettings.WebGL.exceptionSupport;
            var originalCaching = PlayerSettings.WebGL.dataCaching;
            var identity = SceneIdentity.Create(scene);
            try
            {
                Directory.CreateDirectory(work);
                PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.FullWithStacktrace;
                PlayerSettings.WebGL.dataCaching = false;
                var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                    scenes = new[] { scene },
                    target = BuildTarget.WebGL,
                    locationPathName = work,
                    extraScriptingDefines = CreatorBuildDefines(),
                    options = BuildOptions.None
                });
                if (report.summary.result != BuildResult.Succeeded)
                    throw new Exception("WebXR build failed: " + report.summary.result);
                if (!File.Exists(Path.Combine(work, "index.html")))
                    throw new Exception("WebXR export is missing index.html.");
                var after = SceneIdentity.Create(scene);
                if (after.SceneSha256 != identity.SceneSha256)
                    throw new Exception("Scene assets changed during export (" + SceneIdentity.DescribeChanges(identity, after) + "); export both platforms again.");
                File.WriteAllText(Path.Combine(work, "vrims-scene.json"), JsonUtility.ToJson(identity.Manifest, true));
                ZipFile.CreateFromDirectory(work, staged, System.IO.Compression.CompressionLevel.Optimal, false);
                if (new FileInfo(staged).Length > MaxUploadBytes)
                    throw new Exception("WebXR ZIP is " + Size(staged) + ", above the VRiMS 5 GiB upload limit.");
                File.Copy(staged, destination, true);
                Debug.Log("VRiMS WebXR ZIP exported: " + destination);
            }
            finally
            {
                PlayerSettings.WebGL.exceptionSupport = original;
                PlayerSettings.WebGL.dataCaching = originalCaching;
                if (File.Exists(staged)) File.Delete(staged);
                if (Directory.Exists(work)) Directory.Delete(work, true);
            }
        }

        private static string SavedScene()
        {
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.isDirty || string.IsNullOrEmpty(scene.path))
                throw new InvalidOperationException("Save the simulation scene before exporting.");
            if (Application.unityVersion != "6000.3.10f1")
                throw new InvalidOperationException("Use Unity 6000.3.10f1 for this VRiMS player version.");
            return scene.path;
        }

        internal static string[] CreatorBuildDefines()
        {
            return UnityEditor.PackageManager.PackageInfo.FindForAssetPath("Packages/com.oramavr.mages.core/package.json") != null
                ? new[] { "VRIMS_CREATOR_BUILD" } : Array.Empty<string>();
        }

        internal static void RequireCanonicalProjectPath()
        {
            if (Application.platform == RuntimePlatform.WindowsEditor && HasShortProjectPath(Environment.GetCommandLineArgs()))
                throw new InvalidOperationException("Unity was started with a Windows short (8.3) project path. Close this editor and reopen the project using its full path before exporting; short aliases can cause TypeDB assembly-index errors.");
        }

        internal static bool HasShortProjectPath(string[] args)
        {
            for (int i = 0; i + 1 < args.Length; i++)
            {
                if (!string.Equals(args[i], "-projectPath", StringComparison.OrdinalIgnoreCase)) continue;
                return System.Text.RegularExpressions.Regex.IsMatch(args[i + 1], @"(?:^|[\\/])[^\\/]*~[0-9]+(?:[\\/]|$)");
            }
            return false;
        }

        // GiB with two decimals from 1 GiB up, whole MiB below, so an over-limit
        // message can say what weighs what.
        internal static string Size(string path)
        {
            long bytes = new FileInfo(path).Length;
            return bytes >= (1L << 30) ? (bytes / 1073741824.0).ToString("F2") + " GiB" : ((bytes + 524288) / 1048576) + " MiB";
        }

        internal static void RequireSuccessfulBundleBuild(AssetBundleManifest manifest, string platform, string outputDirectory, BuildTarget target)
        {
            // Unity can return a manifest and write a bundle even when its asset
            // bundle BuildReport says Failure. Never publish that partial result.
            if (manifest == null)
                throw new InvalidOperationException(platform + " DLC build returned no asset-bundle manifest.");
            var report = BuildReport.GetLatestReport();
            RequireSuccessfulBundleReport(report, platform, outputDirectory, target);
        }

        internal static void RequireSuccessfulBundleReport(BuildReport report, string platform, string outputDirectory, BuildTarget target)
        {
            if (report == null)
                throw new InvalidOperationException(platform + " DLC build produced no Unity build report; export was stopped.");
            string reportedPath = report.summary.outputPath;
            var pathComparison = Application.platform == RuntimePlatform.WindowsEditor ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            if (string.IsNullOrEmpty(reportedPath) ||
                !string.Equals(Path.GetFullPath(reportedPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                    Path.GetFullPath(outputDirectory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar), pathComparison) ||
                report.summary.platform != target)
                throw new InvalidOperationException(platform + " DLC build report does not match the current output and target; export was stopped.");
            if (report.summary.result != BuildResult.Succeeded || report.summary.totalErrors != 0)
                throw new InvalidOperationException(platform + " DLC build report is " + report.summary.result +
                    " with " + report.summary.totalErrors + " error(s). Fix the Unity build errors and export again.");
        }
    }
}
