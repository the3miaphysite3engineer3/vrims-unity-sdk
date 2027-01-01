using System;
using System.IO;
using System.IO.Compression;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

namespace VRiMS.Developer.Editor
{
    internal static class ReplayExportPreflight
    {
        internal static void RequireTemplate(string template)
        {
            if (!template.StartsWith("PROJECT:", StringComparison.Ordinal))
                throw new InvalidOperationException("Select a project WebXR template with VRiMS replay controls.");
            RequireControls(Path.Combine(Application.dataPath, "WebGLTemplates", template.Substring(8)));
            const string runtime = "Packages/com.vrims.developer/Runtime/";
            var bridge = AssetImporter.GetAtPath(runtime + "Plugins/WebGL/VrimsGhostReplay.jslib") as PluginImporter;
            if (!AssetDatabase.LoadAssetAtPath<MonoScript>(runtime + "VrimsGhostReplay.cs") ||
                !AssetDatabase.LoadAssetAtPath<Shader>(runtime + "Resources/VRiMSReplayMarker.shader") ||
                !bridge || !bridge.GetCompatibleWithPlatform(BuildTarget.WebGL))
                throw new InvalidOperationException("Missing VRiMS ghost renderer or WebGL bridge. Reinstall the VRiMS SDK.");
        }

        internal static void RequireCompiledBridge(string root)
        {
            var symbols = PlayerSettings.GetScriptingDefineSymbols(NamedBuildTarget.WebGL);
            if (Array.IndexOf(symbols.Split(';'), "VRIMS_EXTERNAL_GHOST_REPLAY") >= 0) return;
            if (PlayerSettings.WebGL.compressionFormat == WebGLCompressionFormat.Brotli)
            {
                Debug.LogWarning("Verify ghost playback in a browser. This exporter cannot inspect Brotli-compressed JavaScript.");
                return;
            }
            foreach (var file in Directory.EnumerateFiles(Path.Combine(root, "Build"), "*.framework.js*"))
            {
                using var input = File.OpenRead(file);
                bool gzip = input.ReadByte() == 0x1f && input.ReadByte() == 0x8b;
                input.Position = 0;
                using var reader = new StreamReader(gzip
                    ? (Stream)new GZipStream(input, CompressionMode.Decompress) : input);
                if (reader.ReadToEnd().Contains("vrims-ghost-state")) return;
            }
            throw new InvalidOperationException("WebGL omitted the VRiMS ghost bridge. Check the SDK runtime assembly and WebGL plugin before exporting again.");
        }

        internal static void RequireControls(string root)
        {
            string index = Path.Combine(root, "index.html");
            string html = File.Exists(index) ? File.ReadAllText(index) : "";
            const string controls = "TemplateData/vrims-replay-controls.";
            if (!html.Contains("vrims-replay") || !html.Contains("VrimsReplayControls.attach") ||
                !html.Contains(controls + "js") || !html.Contains(controls + "css") ||
                !File.Exists(Path.Combine(root, controls + "js")) || !File.Exists(Path.Combine(root, controls + "css")))
                throw new InvalidOperationException("WebXR replay controls are incomplete. Run VRiMS > Setup Developer Project to reinstall the template.");
        }
    }
}
