using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace VRiMS.Developer.Editor
{
    /// <summary>
    /// One-menu-item setup for a fresh Unity project: adds the ORamaVR and OpenUPM
    /// scoped registries, installs the Creator, WebXR and URP packages, and applies
    /// the project settings the VRiMS player expects. ORamaVR software and
    /// credentials are never bundled; developers sign in with their own account.
    /// </summary>
    public static class DeveloperProjectSetup
    {
        const string CreatorPackage = "com.oramavr.mages.core";
        const string CreatorVersion = "5.5.6";
        const string WebXrPackage = "com.de-panther.webxr";
        const string WebXrVersion = "0.25.0";
        const string WebXrInteractionsPackage = "com.de-panther.webxr-interactions";
        const string UrpPackage = "com.unity.render-pipelines.universal";
        const string UrpVersion = "17.3.0";
        const string OramaRegistryUrl = "https://npm-registry.oramavr.com";
        const string OpenUpmUrl = "https://package.openupm.com";
        const string WebXrLoaderPath = "Packages/com.de-panther.webxr/Runtime/XRPlugin/WebXRLoader.cs";
        const string WebXrLoaderGuid = "b6dc105203eb445fa37284ce6e2e4353";
        const string OpenXrLoaderPath = "Packages/com.unity.xr.openxr/Runtime/OpenXRLoader.cs";
        const string OpenXrLoaderGuid = "d3552e428dc7646a88de3ed3650f87da";
        const string XrSettingsPath = "Assets/XR/XRGeneralSettingsPerBuildTarget.asset";
        const string UrpAssetPath = "Assets/Settings/VRiMSUniversalRenderPipeline.asset";
        const string RequiredUnityVersion = "6000.3.10f1";
        const string CreatorSampleName = "Empty Creator Scene";
        const string CreatorSampleFolder = "EmptyScene";

        /// <summary>Built-in module packages a default Unity project ships with; Creator (JARIA), WebXR
        /// interactions and the VRiMS exporters fail to compile when a stripped manifest omits them.</summary>
        static readonly string[] BuiltinModules = {
            "accessibility", "adaptiveperformance", "ai", "androidjni", "animation", "assetbundle",
            "audio", "cloth", "director", "imageconversion", "imgui", "jsonserialize",
            "particlesystem", "physics", "physics2d", "screencapture", "terrain", "terrainphysics",
            "tilemap", "ui", "uielements", "umbra", "unityanalytics", "unitywebrequest",
            "unitywebrequestassetbundle", "unitywebrequestaudio", "unitywebrequesttexture",
            "unitywebrequestwww", "vectorgraphics", "vehicles", "video", "vr", "wind", "xr",
        };

        [MenuItem("VRiMS/Setup Developer Project")]
        public static void SetupMenu()
        {
            string report = Run();
            Debug.Log("[VRiMS developer setup]\n" + report);
            if (!Application.isBatchMode)
                EditorUtility.DisplayDialog("VRiMS developer setup", report, "Close");
        }

        [MenuItem("VRiMS/Setup Standard OpenXR Project")]
        public static void SetupOpenXrMenu()
        {
            string report = RunOpenXr();
            Debug.Log("[VRiMS OpenXR setup]\n" + report);
            if (!Application.isBatchMode)
                EditorUtility.DisplayDialog("VRiMS standard OpenXR setup", report, "Close");
        }

        /// <summary>Command-line pass 1: write the manifest entries, then exit so Unity can resolve.</summary>
        public static void SetupPackagesFromCommandLine()
        {
            var lines = new List<string>();
            bool changed = EnsureManifest(lines);
            if (changed) AssetDatabase.Refresh();
            string report = string.Join("\n", lines);
            Debug.Log("[VRiMS setup packages]\n" + report);
            EditorApplication.Exit(report.Contains("[ERROR]") ? 2 : 0);
        }

        /// <summary>Command-line pass 2: apply configuration after packages resolved.</summary>
        public static void SetupFromCommandLine()
        {
            string report = Run();
            Debug.Log("[VRiMS setup report]\n" + report);
            EditorApplication.Exit(report.Contains("[ERROR]") ? 2 : 0);
        }

        static string Run()
        {
            var lines = new List<string>();
            CheckEnvironment(lines);
            if (EnsureManifest(lines))
            {
                AssetDatabase.Refresh();
                lines.Add("");
                lines.Add("Packages were added. Unity is downloading them now; let the import finish, then run VRiMS > Setup Developer Project again for the remaining configuration.");
                return string.Join("\n", lines);
            }
            CheckUnityVersion(lines);
            ConfigureRenderPipeline(lines);
            ConfigureColorSpace(lines);
            ConfigureWebGlTemplate(lines);
            ImportTextMeshProEssentials(lines);
            ConfigureXrPlugInManagement(lines);
            ImportCreatorSample(lines);
            lines.Add("");
            lines.Add("Finish by signing in at ORamaVR Creator > Panel with your own ORamaVR account to activate the Creator licence.");
            return string.Join("\n", lines);
        }

        static string RunOpenXr()
        {
            var lines = new List<string>();
            CheckEnvironment(lines);
            if (EnsureOpenXrManifest(lines))
            {
                AssetDatabase.Refresh();
                lines.Add("");
                lines.Add("Packages were added. Unity is downloading them now; let the import finish, then run VRiMS > Setup Standard OpenXR Project again for the remaining configuration.");
                return string.Join("\n", lines);
            }
            CheckUnityVersion(lines);
            ConfigureRenderPipeline(lines);
            ConfigureColorSpace(lines);
            ConfigureWebGlTemplate(lines);
            ImportTextMeshProEssentials(lines);
            ConfigureOpenXrPlugInManagement(lines);
            lines.Add("");
            lines.Add("Standard OpenXR project configured. No ORamaVR Creator licence is required. Use VRiMS > Export Open Scene as Paired WebXR Quest Pico and Windows ZIP for all four targets. The scene still needs compatible player, input and replay integration.");
            return string.Join("\n", lines);
        }

        static bool EnsureOpenXrManifest(List<string> lines)
        {
            string projectRoot = Directory.GetParent(Application.dataPath).FullName;
            string manifestPath = Path.Combine(projectRoot, "Packages", "manifest.json");
            string text = File.ReadAllText(manifestPath);
            string original = text;
            text = EnsureOpenXrDependencies(text, lines);
            text = EnsureDependency(text, "com.unity.xr.legacyinputhelpers", "2.1.13", lines);
            text = EnsureDependency(text, UrpPackage, UrpVersion, lines);
            text = EnsureDependency(text, "com.unity.ugui", "2.0.0", lines);
            text = EnsureDependency(text, WebXrPackage, WebXrVersion, lines);
            text = EnsureDependency(text, WebXrInteractionsPackage, WebXrVersion, lines);
            int modulesAdded = 0;
            foreach (string module in BuiltinModules)
            {
                string before = text;
                text = EnsureDependency(text, "com.unity.modules." + module, "1.0.0", null);
                if (text != before) modulesAdded++;
            }
            lines.Add(modulesAdded > 0
                ? "[OK] Added " + modulesAdded + " missing built-in Unity module packages."
                : "[OK] Built-in Unity modules present.");
            text = EnsureRegistries(text, lines, false);
            if (text != original)
            {
                File.WriteAllText(manifestPath, text);
                return true;
            }
            return false;
        }

        static string EnsureOpenXrDependencies(string text, List<string> lines)
        {
            text = EnsureDependency(text, "com.unity.xr.openxr", "1.16.1", lines);
            text = EnsureDependency(text, "com.unity.xr.management", "4.5.4", lines);
            return EnsureDependency(text, "com.unity.xr.interaction.toolkit", "3.4.1", lines);
        }

        static void ConfigureOpenXrPlugInManagement(List<string> lines)
        {
            if (UnityEditor.PackageManager.PackageInfo.FindForAssetPath("Packages/com.unity.xr.management/package.json") == null)
            {
                lines.Add("[WARN] XR Plug-in Management is not installed yet; run setup again after Unity downloads it.");
                return;
            }
            try
            {
                var containerType = FindLoadedType("UnityEditor.XR.Management.XRGeneralSettingsPerBuildTarget");
                if (containerType == null)
                    throw new InvalidOperationException("XR management editor types not found.");
                var getOrCreate = containerType.GetMethod("GetOrCreate", BindingFlags.Static | BindingFlags.NonPublic);
                var container = getOrCreate?.Invoke(null, null);
                if (container == null)
                    throw new InvalidOperationException("XR settings container missing.");
                EnsureTargetSettings(lines, containerType, container, BuildTargetGroup.Standalone, OpenXrLoaderPath, OpenXrLoaderGuid, "OpenXR");
                EnsureTargetSettings(lines, containerType, container, BuildTargetGroup.Android, OpenXrLoaderPath, OpenXrLoaderGuid, "OpenXR");
                EnsureTargetSettings(lines, containerType, container, BuildTargetGroup.WebGL, WebXrLoaderPath, WebXrLoaderGuid, "WebXR Export");
                InitializeOpenXrFeatures(lines);
            }
            catch (Exception e)
            {
                lines.Add("[TODO] XR Plug-in Management could not be configured (" + e.Message + "). Open Project Settings > XR Plug-in Management once, then run VRiMS > Setup Standard OpenXR Project again.");
            }
        }

        static void CheckEnvironment(List<string> lines)
        {
            string allUsersProfile = Environment.GetEnvironmentVariable("ALLUSERSPROFILE");
            if (string.IsNullOrEmpty(allUsersProfile))
            {
                lines.Add("[WARN] The ALLUSERSPROFILE environment variable is missing in this Unity process. Unity Package Manager fails with 'The \"path\" argument must be of type string' when a launch shell omits it. Set $env:ALLUSERSPROFILE = $env:ProgramData before launching Unity from that shell.");
            }
            else
            {
                lines.Add("[OK] Unity process environment checked (ALLUSERSPROFILE present).");
            }
        }

        static void CheckUnityVersion(List<string> lines)
        {
            if (Application.unityVersion == RequiredUnityVersion)
                lines.Add("[OK] Unity " + RequiredUnityVersion + " matches the current VRiMS player.");
            else
                lines.Add("[WARN] Unity is " + Application.unityVersion + "; the VRiMS Windows player was built with " + RequiredUnityVersion + ". The exporters refuse other versions.");
        }

        static bool EnsureManifest(List<string> lines)
        {
            string projectRoot = Directory.GetParent(Application.dataPath).FullName;
            string manifestPath = Path.Combine(projectRoot, "Packages", "manifest.json");
            string text = File.ReadAllText(manifestPath);
            string original = text;
            text = EnsureDependency(text, CreatorPackage, CreatorVersion, lines);
            // Creator and OpenXR are used together: ensure the same XR packages as
            // the standard pathway even when the starter package is not installed as
            // a manifest dependency (for example, when its source was copied in).
            text = EnsureOpenXrDependencies(text, lines);
            text = EnsureDependency(text, WebXrPackage, WebXrVersion, lines);
            text = EnsureDependency(text, WebXrInteractionsPackage, WebXrVersion, lines);
            text = EnsureDependency(text, UrpPackage, UrpVersion, lines);
            text = EnsureDependency(text, "com.unity.ugui", "2.0.0", lines);
            text = EnsureDependency(text, "com.unity.xr.legacyinputhelpers", "2.1.13", lines);
            int modulesAdded = 0;
            foreach (string module in BuiltinModules)
            {
                string before = text;
                text = EnsureDependency(text, "com.unity.modules." + module, "1.0.0", null);
                if (text != before) modulesAdded++;
            }
            lines.Add(modulesAdded > 0
                ? "[OK] Added " + modulesAdded + " missing built-in Unity module packages (Creator and WebXR fail to compile without them)."
                : "[OK] Built-in Unity modules present.");
            text = EnsureRegistries(text, lines);
            if (text != original)
            {
                File.WriteAllText(manifestPath, text);
                return true;
            }
            return false;
        }

        static string EnsureDependency(string text, string package, string version, List<string> lines)
        {
            var existing = Regex.Match(text, "\"" + Regex.Escape(package) + "\"\\s*:\\s*\"([^\"]*)\"");
            if (existing.Success)
            {
                string installed = existing.Groups[1].Value;
                if (installed != version && lines != null)
                    lines.Add("[WARN] " + package + " is at " + installed + "; the starter expects " + version + ". Mixed versions may be incompatible with the VRiMS player.");
                return text;
            }
            var dependencies = Regex.Match(text, "\"dependencies\"\\s*:\\s*\\{");
            if (!dependencies.Success)
            {
                lines?.Add("[ERROR] Packages/manifest.json has no dependencies block.");
                return text;
            }
            int insertAt = dependencies.Index + dependencies.Length;
            text = text.Insert(insertAt, "\n    \"" + package + "\": \"" + version + "\",");
            // Handle an empty dependencies block: drop the now-trailing comma.
            text = Regex.Replace(text, "(\"" + Regex.Escape(package) + "\": \"" + version + "\"),\\s*}", "$1\n  }");
            lines?.Add("[OK] Added " + package + " " + version + " to the manifest.");
            return text;
        }

        static string EnsureRegistries(string text, List<string> lines, bool includeOrama = true)
        {
            bool hasOrama = text.Contains(OramaRegistryUrl);
            bool hasOpenUpm = text.Contains(OpenUpmUrl);
            if ((!includeOrama || hasOrama) && hasOpenUpm)
            {
                lines.Add(includeOrama ? "[OK] ORamaVR and OpenUPM scoped registries already present." : "[OK] OpenUPM scoped registry already present.");
                return text;
            }
            var blocks = new List<string>();
            if (includeOrama && !hasOrama)
            {
                blocks.Add(
                    "    {\n" +
                    "      \"name\": \"ORamaVR\",\n" +
                    "      \"url\": \"" + OramaRegistryUrl + "\",\n" +
                    "      \"scopes\": [\n" +
                    "        \"com.oramavr.mages.core\",\n" +
                    "        \"com.oramavr.mages.experimental\"\n" +
                    "      ]\n" +
                    "    }");
            }
            if (!hasOpenUpm)
            {
                blocks.Add(
                    "    {\n" +
                    "      \"name\": \"OpenUPM\",\n" +
                    "      \"url\": \"" + OpenUpmUrl + "\",\n" +
                    "      \"scopes\": [\n" +
                    "        \"com.de-panther\"\n" +
                    "      ]\n" +
                    "    }");
            }
            string block = string.Join(",\n", blocks);
            var section = Regex.Match(text, "\"scopedRegistries\"\\s*:\\s*\\[");
            if (section.Success)
            {
                int insertAt = section.Index + section.Length;
                text = text.Insert(insertAt, "\n" + block + ",");
                // If the array was empty, drop the now-trailing comma.
                int scan = insertAt + 1 + block.Length + 1;
                while (scan < text.Length && char.IsWhiteSpace(text[scan])) scan++;
                if (scan < text.Length && text[scan] == ']')
                    text = text.Remove(insertAt + 1 + block.Length, 1);
            }
            else
            {
                int closing = text.LastIndexOf('}');
                if (closing < 0)
                {
                    lines.Add("[ERROR] Packages/manifest.json is not valid JSON.");
                    return text;
                }
                text = text.Insert(closing, ",\n  \"scopedRegistries\": [\n" + block + "\n  ]");
            }
            lines.Add("[OK] Added scoped registries to the manifest.");
            return text;
        }

        static void ConfigureRenderPipeline(List<string> lines)
        {
            if (UnityEditor.PackageManager.PackageInfo.FindForAssetPath("Packages/" + UrpPackage + "/package.json") == null)
            {
                lines.Add("[WARN] Universal Render Pipeline is not installed yet; run setup again after Unity downloads it.");
                return;
            }
            var current = GraphicsSettings.defaultRenderPipeline;
            if (current != null)
            {
                lines.Add("[OK] Render pipeline already assigned: " + current.name + ".");
                return;
            }
            try
            {
                var urpType = Type.GetType("UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset, Unity.RenderPipelines.Universal.Runtime");
                var rendererType = Type.GetType("UnityEngine.Rendering.Universal.UniversalRendererData, Unity.RenderPipelines.Universal.Runtime");
                if (urpType == null || rendererType == null)
                    throw new InvalidOperationException("URP types not found.");
                Directory.CreateDirectory("Assets/Settings");
                if (AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(UrpAssetPath) != null)
                    AssetDatabase.DeleteAsset(UrpAssetPath);
                var asset = ScriptableObject.CreateInstance(urpType);
                AssetDatabase.CreateAsset(asset, UrpAssetPath);
                var renderer = ScriptableObject.CreateInstance(rendererType);
                AssetDatabase.AddObjectToAsset(renderer, asset);
                // m_RendererDataList is typed ScriptableRendererData[]; build the array of
                // the concrete runtime type so reflection assignment is allowed.
                var rendererList = Array.CreateInstance(rendererType, 1);
                rendererList.SetValue(renderer, 0);
                urpType.GetField("m_RendererDataList", BindingFlags.Instance | BindingFlags.NonPublic)
                    ?.SetValue(asset, rendererList);
                EditorUtility.SetDirty(asset);
                GraphicsSettings.defaultRenderPipeline = (RenderPipelineAsset)asset;
                AssetDatabase.SaveAssets();
                lines.Add("[OK] Created and assigned a Universal Render Pipeline asset (" + UrpAssetPath + ").");
            }
            catch (Exception e)
            {
                lines.Add("[WARN] Could not create a URP asset automatically (" + e.Message + "). Create one via Assets > Create > Rendering > URP Asset and assign it in Project Settings > Graphics.");
            }
        }

        static void ConfigureColorSpace(List<string> lines)
        {
            if (PlayerSettings.colorSpace == ColorSpace.Linear)
            {
                lines.Add("[OK] Color space is Linear.");
                return;
            }
            bool hasScenes = Directory.GetFiles("Assets", "*.unity", SearchOption.AllDirectories).Length > 0;
            if (hasScenes)
            {
                lines.Add("[WARN] Color space is Gamma. WebXR Export and ORamaVR Creator expect Linear on Unity 6. Switch it in Project Settings > Player > Other Settings after reviewing existing scenes.");
            }
            else
            {
                PlayerSettings.colorSpace = ColorSpace.Linear;
                lines.Add("[OK] Color space set to Linear.");
            }
        }

        static void ConfigureWebGlTemplate(List<string> lines)
        {
            string current = PlayerSettings.WebGL.template ?? string.Empty;
            if (current.IndexOf("WebXR", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                lines.Add("[OK] WebGL template: " + current + ".");
                return;
            }
            var packageInfo = UnityEditor.PackageManager.PackageInfo.FindForAssetPath("Packages/" + WebXrPackage + "/package.json");
            if (packageInfo == null)
            {
                lines.Add("[WARN] WebXR Export is not installed yet; its WebGL template cannot be selected.");
                return;
            }
            // The templates ship under Hidden~/ and only exist once copied into Assets/WebGLTemplates
            // (what the package's Window > WebXR > Copy WebGLTemplates does). Copy them directly so
            // the template becomes selectable without the manual menu step.
            string templatesSource = Path.Combine(packageInfo.resolvedPath, "Hidden~", "WebGLTemplates");
            string templatesDest = Path.Combine(Application.dataPath, "WebGLTemplates");
            if (Directory.Exists(templatesSource) && !Directory.Exists(Path.Combine(templatesDest, "WebXRFullView2020")))
            {
                try
                {
                    CopyDirectory(templatesSource, templatesDest);
                    AssetDatabase.Refresh();
                    lines.Add("[OK] Copied the WebXR WebGL templates into Assets/WebGLTemplates.");
                }
                catch (Exception e)
                {
                    lines.Add("[WARN] Could not copy the WebXR templates (" + e.Message + "). Run Window > WebXR > Copy WebGLTemplates manually.");
                }
            }
            // Overlay the VRiMS replay controls so ghost replay works in WebXR builds.
            string templateDir = Path.Combine(templatesDest, "WebXRFullView2020");
            string templateDataDest = Path.Combine(templateDir, "TemplateData");
            if (Directory.Exists(templateDir))
            {
                try
                {
                    // The SDK may be installed via Package Manager (Library/PackageCache) or as a local folder.
                    var vrimsPkg = UnityEditor.PackageManager.PackageInfo.FindForAssetPath("Packages/com.vrims.developer/package.json");
                    string pkgRoot = vrimsPkg != null ? vrimsPkg.resolvedPath : null;
                    string[] candidates = new[]
                    {
                        pkgRoot != null ? Path.Combine(pkgRoot, "TemplateData") : null,
                        Path.Combine(Application.dataPath, "..", "developer-sdk", "TemplateData"),
                        Path.Combine(Directory.GetParent(Application.dataPath).FullName, "developer-sdk", "TemplateData"),
                    };
                    string src = null;
                    foreach (var c in candidates) { if (c != null && Directory.Exists(c)) { src = c; break; } }
                    if (src != null && Directory.Exists(templateDataDest))
                    {
                        foreach (var f in new[] { "vrims-replay-controls.css", "vrims-replay-controls.js" })
                        {
                            string s = Path.Combine(src, f);
                            if (File.Exists(s))
                                File.Copy(s, Path.Combine(templateDataDest, f), true);
                        }
                        string idx = Path.Combine(src, "WebXRTemplate-index.html");
                        if (File.Exists(idx))
                            File.Copy(idx, Path.Combine(templateDir, "index.html"), true);
                        lines.Add("[OK] VRiMS replay controls installed into the WebXR template.");
                    }
                    else
                    {
                        lines.Add("[WARN] VRiMS SDK TemplateData not found; replay controls not copied. Copy developer-sdk/TemplateData manually.");
                    }
                }
                catch (Exception e)
                {
                    lines.Add("[WARN] Could not install VRiMS replay controls (" + e.Message + ").");
                }
            }
            try
            {
                PlayerSettings.WebGL.template = "PROJECT:WebXRFullView2020";
                string applied = PlayerSettings.WebGL.template ?? string.Empty;
                if (applied.IndexOf("WebXR", StringComparison.OrdinalIgnoreCase) >= 0 &&
                    Directory.Exists(Path.Combine(Application.dataPath, "WebGLTemplates", "WebXRFullView2020")))
                    lines.Add("[OK] WebGL template set to " + applied + ".");
                else
                    lines.Add("[WARN] The WebXR template was not applied. Select it in Project Settings > Player > WebGL > Resolution and Presentation > WebGL Template.");
            }
            catch (Exception e)
            {
                lines.Add("[WARN] WebGL template selection failed (" + e.Message + "). Select it in Project Settings > Player > WebGL > Resolution and Presentation.");
            }
        }

        static void CopyDirectory(string source, string destination)
        {
            Directory.CreateDirectory(destination);
            foreach (string file in Directory.GetFiles(source))
                File.Copy(file, Path.Combine(destination, Path.GetFileName(file)), true);
            foreach (string sub in Directory.GetDirectories(source))
                CopyDirectory(sub, Path.Combine(destination, Path.GetFileName(sub)));
        }

        static Type FindLoadedType(string fullName)
        {
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                var type = assembly.GetType(fullName, false);
                if (type != null)
                    return type;
            }
            return null;
        }

        static void ImportCreatorSample(List<string> lines)
        {
            var creator = UnityEditor.PackageManager.PackageInfo.FindForAssetPath("Packages/" + CreatorPackage + "/package.json");
            if (creator == null)
            {
                lines.Add("[WARN] ORamaVR Creator is not installed yet; the sample scene cannot be imported.");
                return;
            }
            string sampleDest = Path.Combine("Assets", "Samples", creator.displayName, creator.version, CreatorSampleName);
            if (Directory.Exists(sampleDest))
            {
                lines.Add("[OK] Creator sample scene already imported (" + sampleDest.Replace('\\', '/') + ").");
                return;
            }
            string sampleSource = Path.Combine(creator.resolvedPath, "Samples~", CreatorSampleFolder);
            if (!Directory.Exists(sampleSource))
            {
                lines.Add("[WARN] Creator sample sources missing at " + sampleSource + ". Import 'Empty Creator Scene' from Package Manager > Samples manually.");
                return;
            }
            try
            {
                CopyDirectory(sampleSource, sampleDest);
                AssetDatabase.Refresh();
                lines.Add("[OK] Imported the '" + CreatorSampleName + "' sample into " + sampleDest.Replace('\\', '/') + ".");
            }
            catch (Exception e)
            {
                lines.Add("[WARN] Could not import the Creator sample (" + e.Message + "). Import it from Package Manager > ORamaVR Creator - Core > Samples.");
            }
        }

        static void ImportTextMeshProEssentials(List<string> lines)
        {
            // TMP essentials are imported as project assets; check them by path rather
            // than touching TMP_Settings, whose static initializer can throw in batch mode.
            string tmpSettingsAsset = "Assets/TextMesh Pro/Resources/TMP Settings.asset";
            if (AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(tmpSettingsAsset) != null)
            {
                lines.Add("[OK] TextMesh Pro essentials present.");
                return;
            }
            var ugui = UnityEditor.PackageManager.PackageInfo.FindForAssetPath("Packages/com.unity.ugui/package.json");
            if (ugui == null)
            {
                lines.Add("[WARN] TextMesh Pro is not installed yet; run setup again after Unity downloads it.");
                return;
            }
            string essentials = Path.Combine(ugui.resolvedPath, "Package Resources", "TMP Essential Resources.unitypackage");
            if (!File.Exists(essentials))
            {
                lines.Add("[WARN] TMP essentials not found in the package. Run Window > TextMeshPro > Import TMP Essential Resources manually.");
                return;
            }
            try
            {
                AssetDatabase.ImportPackage(essentials, false);
                AssetDatabase.Refresh();
            }
            catch (Exception e)
            {
                lines.Add("[WARN] TMP essentials import failed (" + e.Message + "); falling back to direct extraction.");
            }
            if (AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(tmpSettingsAsset) != null)
            {
                lines.Add("[OK] Imported TextMesh Pro essential resources.");
                return;
            }
            if (ExtractUnityPackage(essentials, lines))
                AssetDatabase.Refresh();
            if (AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(tmpSettingsAsset) != null)
                lines.Add("[OK] Imported TextMesh Pro essential resources (direct extraction).");
            else
                lines.Add("[WARN] TMP essentials are still missing. Run Window > TextMeshPro > Import TMP Essential Resources manually.");
        }

        /// <summary>A .unitypackage is a gzipped tar of per-asset folders containing
        /// <c>asset</c>, <c>asset.meta</c> and a <c>pathname</c> file; Windows 10+ ships tar.exe.</summary>
        static bool ExtractUnityPackage(string packagePath, List<string> lines)
        {
            string tar = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "tar.exe");
            if (!File.Exists(tar))
            {
                lines.Add("[WARN] No tar.exe available to extract " + Path.GetFileName(packagePath) + ".");
                return false;
            }
            string work = Path.Combine(Path.GetTempPath(), "vrims-package-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(work);
                var start = new System.Diagnostics.ProcessStartInfo
                {
                    FileName = tar,
                    Arguments = "-xf \"" + packagePath + "\" -C \"" + work + "\"",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                };
                using (var process = System.Diagnostics.Process.Start(start))
                {
                    if (process == null || !process.WaitForExit(120000))
                        throw new InvalidOperationException("tar extraction timed out.");
                }
                int restored = 0;
                foreach (string entry in Directory.GetDirectories(work))
                {
                    string pathname = Path.Combine(entry, "pathname");
                    if (!File.Exists(pathname)) continue;
                    string target = File.ReadAllText(pathname).Trim().Replace('/', Path.DirectorySeparatorChar);
                    if (string.IsNullOrEmpty(target) || !target.StartsWith("Assets"))
                        continue;
                    string targetAbsolute = Path.Combine(Directory.GetParent(Application.dataPath).FullName, target);
                    Directory.CreateDirectory(Path.GetDirectoryName(targetAbsolute));
                    string assetFile = Path.Combine(entry, "asset");
                    if (File.Exists(assetFile))
                    {
                        File.Copy(assetFile, targetAbsolute, true);
                        restored++;
                    }
                    string assetMeta = Path.Combine(entry, "asset.meta");
                    if (File.Exists(assetMeta))
                        File.Copy(assetMeta, targetAbsolute + ".meta", true);
                }
                lines.Add("Restored " + restored + " TMP essentials files by direct extraction.");
                return restored > 0;
            }
            catch (Exception e)
            {
                lines.Add("[WARN] Could not extract " + Path.GetFileName(packagePath) + " (" + e.Message + ").");
                return false;
            }
            finally
            {
                try { Directory.Delete(work, true); } catch { /* temp best effort */ }
            }
        }

        static void ConfigureXrPlugInManagement(List<string> lines)
        {
            if (UnityEditor.PackageManager.PackageInfo.FindForAssetPath("Packages/com.unity.xr.management/package.json") == null)
            {
                lines.Add("[WARN] XR Plug-in Management is not installed yet; run setup again after Unity downloads it.");
                return;
            }
            try
            {
                var containerType = FindLoadedType("UnityEditor.XR.Management.XRGeneralSettingsPerBuildTarget");
                if (containerType == null)
                    throw new InvalidOperationException("XR management editor types not found.");
                var getOrCreate = containerType.GetMethod("GetOrCreate", BindingFlags.Static | BindingFlags.NonPublic);
                var container = getOrCreate?.Invoke(null, null);
                if (container == null)
                    throw new InvalidOperationException("XR settings container missing.");
                EnsureTargetSettings(lines, containerType, container, BuildTargetGroup.WebGL, WebXrLoaderPath, WebXrLoaderGuid, "WebXR Export");
                EnsureTargetSettings(lines, containerType, container, BuildTargetGroup.Standalone, OpenXrLoaderPath, OpenXrLoaderGuid, "OpenXR");
                EnsureTargetSettings(lines, containerType, container, BuildTargetGroup.Android, OpenXrLoaderPath, OpenXrLoaderGuid, "OpenXR");
                InitializeOpenXrFeatures(lines);
                lines.Add("[INFO] Choose and validate the OpenXR feature and interaction profiles for the target headset; setup does not replace an existing headset configuration.");
            }
            catch (Exception e)
            {
                lines.Add("[TODO] XR Plug-in Management could not be configured (" + e.Message + "). Open Project Settings > XR Plug-in Management once, then run VRiMS > Setup Developer Project again.");
            }
        }

        static void InitializeOpenXrFeatures(List<string> lines)
        {
            // OpenXR keeps its own feature settings separate from XR management.
            // They must exist before BuildPipeline starts its preprocess hooks.
            UnityEditor.XR.OpenXR.Features.FeatureHelpers.RefreshFeatures(BuildTargetGroup.Standalone);
            UnityEditor.XR.OpenXR.Features.FeatureHelpers.RefreshFeatures(BuildTargetGroup.Android);
            AssetDatabase.SaveAssets();
            lines.Add("[OK] OpenXR feature settings initialized for Windows and Android.");
        }

        static void EnsureTargetSettings(List<string> lines, Type containerType, object container, BuildTargetGroup group, string loaderPath, string loaderGuid, string label)
        {
            try
            {
                bool hasSettings = (bool)(containerType.GetMethod("HasSettingsForBuildTarget")?.Invoke(container, new object[] { group }) ?? false);
                if (!hasSettings)
                    containerType.GetMethod("CreateDefaultSettingsForBuildTarget")?.Invoke(container, new object[] { group });
                bool hasManager = (bool)(containerType.GetMethod("HasManagerSettingsForBuildTarget")?.Invoke(container, new object[] { group }) ?? false);
                if (!hasManager)
                    containerType.GetMethod("CreateDefaultManagerSettingsForBuildTarget")?.Invoke(container, new object[] { group });
                AssetDatabase.SaveAssets();
                EnableLoader(lines, group.ToString(), loaderPath, loaderGuid, label);
            }
            catch (Exception e)
            {
                lines.Add("[TODO] XR Plug-in Management setup failed for " + group + " (" + e.Message + "). Enable " + label + " manually in Project Settings > XR Plug-in Management.");
            }
        }

        static void EnableLoader(List<string> lines, string target, string loaderPath, string loaderGuid, string label)
        {
            try
            {
                var settings = FindTargetSettings(target);
                if (settings == null)
                {
                    lines.Add("[TODO] XR Plug-in Management has no " + target + " settings yet. Run setup again after opening Project Settings > XR Plug-in Management.");
                    return;
                }
                var settingsSo = new SerializedObject(settings);
                var managerInstance = settingsSo.FindProperty("m_LoaderManagerInstance")?.objectReferenceValue;
                if (managerInstance == null)
                {
                    lines.Add("[TODO] XR Plug-in Management has no loader manager for " + target + ". Enable " + label + " manually in Project Settings > XR Plug-in Management.");
                    return;
                }
                var managerSo = new SerializedObject(managerInstance);
                var loaders = managerSo.FindProperty("m_Loaders");
                if (loaders == null)
                {
                    lines.Add("[TODO] Could not read the XR loader list for " + target + ". Enable " + label + " manually in Project Settings > XR Plug-in Management.");
                    return;
                }
                // XR Plug-in Management stores persistent loader instances, not script
                // references; a MonoScript assignment serializes as null.
                var script = AssetDatabase.LoadAssetAtPath<MonoScript>(loaderPath);
                var loaderType = script?.GetClass();
                if (loaderType == null || !typeof(ScriptableObject).IsAssignableFrom(loaderType))
                {
                    lines.Add("[TODO] Could not load the " + label + " loader class (" + loaderPath + "). Enable it manually in Project Settings > XR Plug-in Management for " + target + ".");
                    return;
                }
                // Drop null entries left over from earlier attempts.
                for (int i = loaders.arraySize - 1; i >= 0; i--)
                {
                    if (loaders.GetArrayElementAtIndex(i).objectReferenceValue == null)
                        loaders.DeleteArrayElementAtIndex(i);
                }
                bool alreadyEnabled = false;
                string otherLoader = null;
                for (int i = 0; i < loaders.arraySize; i++)
                {
                    var reference = loaders.GetArrayElementAtIndex(i).objectReferenceValue;
                    if (reference == null) continue;
                    if (reference.GetType() == loaderType) alreadyEnabled = true;
                    else otherLoader = reference.GetType().Name;
                }
                if (otherLoader != null)
                {
                    lines.Add("[TODO] " + target + " already has " + otherLoader + " configured" +
                        (alreadyEnabled ? " alongside " + label : "") +
                        ". Review its XR loaders in Project Settings; setup did not replace them.");
                    return;
                }
                var initOnStart = settingsSo.FindProperty("m_InitManagerOnStart");
                if (initOnStart != null && initOnStart.intValue == 0)
                {
                    initOnStart.intValue = 1;
                    settingsSo.ApplyModifiedPropertiesWithoutUndo();
                }
                if (alreadyEnabled)
                {
                    lines.Add("[OK] " + label + " loader already enabled for " + target + ".");
                    return;
                }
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
                // Verify the write took: a silent null would hand the developer a build
                // that never initializes XR.
                var managerSoCheck = new SerializedObject(managerInstance);
                bool stored = false;
                var loadersCheck = managerSoCheck.FindProperty("m_Loaders");
                for (int i = 0; i < loadersCheck.arraySize; i++)
                {
                    var reference = loadersCheck.GetArrayElementAtIndex(i).objectReferenceValue;
                    if (reference != null && reference.GetType() == loaderType)
                        stored = true;
                }
                if (stored)
                    lines.Add("[OK] Enabled the " + label + " loader for " + target + " (" + loaderAssetPath + ").");
                else
                    lines.Add("[TODO] The " + label + " loader reference did not persist. Enable it manually in Project Settings > XR Plug-in Management for " + target + ".");
            }
            catch (Exception e)
            {
                lines.Add("[TODO] XR Plug-in Management check failed for " + target + " (" + e.Message + "). Enable " + label + " manually in Project Settings > XR Plug-in Management.");
            }
        }

        static UnityEngine.Object FindTargetSettings(string target)
        {
            if (!File.Exists(XrSettingsPath)) return null;
            foreach (var obj in AssetDatabase.LoadAllAssetsAtPath(XrSettingsPath))
            {
                if (obj != null && obj.name == target + " Settings")
                    return obj;
            }
            return null;
        }
    }
}
