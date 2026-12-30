using System.Linq;
using UnityEditor;
using UnityEngine;

namespace VRiMS.Developer.Editor
{
    /// Source-presence hint only; compatible scene anchors and deployed player
    /// must still be checked in a real attempt on both targets.
    internal static class ReplayExportPreflight
    {
        internal static void WarnIfUnverified()
        {
            bool Has(string name) => AssetDatabase.FindAssets(name + " t:MonoScript")
                .Select(AssetDatabase.GUIDToAssetPath)
                .Any(path => System.IO.Path.GetFileNameWithoutExtension(path) == name);
            if (!Has("VrimsGhostReplay") || !Has("QuestTelemetry") || !Has("ChestSceneReplay"))
                Debug.LogWarning("VRiMS: scene identity can be checked, but this project has no verified VRiMS recording/replay integration. Exporting alone does not enable instrument capture or ghost playback. Integrate and test the scene and compatible native player before releasing.");
        }
    }
}
