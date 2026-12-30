using System;
using System.Linq;
using UnityEditor;
using UnityEditor.XR.OpenXR.Features;
using UnityEngine;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features;

namespace VRiMS.Developer.Editor
{
    /// <summary>Explicit player-target configuration. Android vendor features must not be mixed.</summary>
    public static class OpenXrTargetProfiles
    {
        [MenuItem("VRiMS/OpenXR Profiles/Configure Quest")]
        public static void Quest() => RunMenu("Quest");
        [MenuItem("VRiMS/OpenXR Profiles/Configure Pico")]
        public static void Pico() => RunMenu("Pico");
        [MenuItem("VRiMS/OpenXR Profiles/Configure Windows SteamVR")]
        public static void Windows() => RunMenu("Windows");

        static void RunMenu(string target)
        {
            try
            {
                string result = Configure(target);
                Debug.Log("[VRiMS OpenXR] " + result);
                if (!Application.isBatchMode) EditorUtility.DisplayDialog("VRiMS OpenXR", result, "OK");
            }
            catch (Exception e)
            {
                Debug.LogError("[VRiMS OpenXR] " + e.Message);
                if (!Application.isBatchMode) EditorUtility.DisplayDialog("VRiMS OpenXR", e.Message, "OK");
                else throw;
            }
        }

        public static string Configure(string target)
        {
            bool android = target == "Quest" || target == "Pico";
            if (!android && target != "Windows") throw new ArgumentException("Unknown target: " + target);
            var group = android ? BuildTargetGroup.Android : BuildTargetGroup.Standalone;
            // XR Plug-in Management and OpenXR keep separate settings assets. The
            // feature refresh initializes the latter in a freshly set-up project.
            FeatureHelpers.RefreshFeatures(group);
            var settings = OpenXRSettings.GetSettingsForBuildTargetGroup(group);
            if (settings == null) throw new InvalidOperationException("OpenXR settings are missing for " + group + ". Run VRiMS > Setup Developer Project and resolve any loader conflicts first.");
            var features = settings.GetFeatures().Where(x => x != null).ToArray();
            string[] required = target == "Quest" ? new[] { "MetaQuestFeature", "OculusTouchControllerProfile" }
                : target == "Pico" ? new[] { "PICOFeature", "PICO4ControllerProfile" }
                : new[] { "HTCViveControllerProfile", "ValveIndexControllerProfile" };
            string[] optional = target == "Quest" ? new[] { "MetaQuestTouchProControllerProfile", "MetaQuestTouchPlusControllerProfile" }
                : target == "Pico" ? new[] { "PICONeo3ControllerProfile", "PICO4UltraControllerProfile", "PICOG3ControllerProfile" }
                : new[] { "OculusTouchControllerProfile", "KHRSimpleControllerProfile" };
            foreach (string name in required)
                if (!features.Any(f => f.GetType().Name == name))
                    throw new InvalidOperationException("Required " + target + " feature " + name + " is unavailable. " +
                        (target == "Pico" ? "Install and enable the PICO OpenXR SDK for this project first." : "Install the matching Unity OpenXR package and reimport it."));
            if (android)
            {
                // OpenXR build hooks can inspect serialized feature subassets even
                // if an older feature is no longer in the active features array.
                var serialized = AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GetAssetPath(settings))
                    .OfType<OpenXRFeature>().Where(f => f.name.EndsWith(" Android", StringComparison.Ordinal));
                var incompatible = features.Concat(serialized).Distinct().Where(f => f.enabled &&
                    (target == "Quest" ? (f.GetType().Namespace ?? "").StartsWith("ByteDance.PICO", StringComparison.Ordinal) || f.GetType().Name == "OculusQuestFeature"
                    : f.GetType().Name == "MetaQuestFeature" || f.GetType().Name == "OculusQuestFeature")).ToArray();
                if (incompatible.Length != 0)
                    throw new InvalidOperationException("Conflicting Android OpenXR features are enabled: " + string.Join(", ", incompatible.Select(f => f.GetType().Name)) + ". Review them in Project Settings > XR Plug-in Management > OpenXR before configuring " + target + ". No features were changed.");
            }
            foreach (var feature in features)
                if (required.Contains(feature.GetType().Name) || optional.Contains(feature.GetType().Name))
                {
                    feature.enabled = true;
                    EditorUtility.SetDirty(feature);
                }
            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssets();
            return target + " OpenXR features and available controller profiles enabled. Check the active OpenXR loader, vendor setup and actual headset bindings before building a player.";
        }
    }
}
