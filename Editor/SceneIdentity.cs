using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace VRiMS.Developer.Editor
{
    /// Fingerprints source files, not target-dependent imported artifacts.
    internal static class SceneIdentity
    {
        [Serializable] internal class Manifest
        {
            public int schema = 1;
            public string unityVersion;
            public string scene;
            public string sceneSha256;
        }

        internal static Manifest Create(string scene)
        {
            // Runtime-generated scenes can reference no scripts in the scene asset at all.
            // Include project code and assembly definitions so paired exports notice changes
            // to procedural models and behaviour as well as serialized scene dependencies.
            var dependencies = AssetDatabase.GetDependencies(scene, true)
                .Concat(AssetDatabase.GetAllAssetPaths().Where(p => p.StartsWith("Assets/", StringComparison.Ordinal)
                    && (p.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) || p.EndsWith(".asmdef", StringComparison.OrdinalIgnoreCase)
                        || p.EndsWith(".asmref", StringComparison.OrdinalIgnoreCase)
                        || ((p.IndexOf("/Resources/", StringComparison.OrdinalIgnoreCase) >= 0
                             || p.StartsWith("Assets/StreamingAssets/", StringComparison.OrdinalIgnoreCase)) && File.Exists(p)))))
                .Distinct(StringComparer.Ordinal)
                // Generated from this hash and embedded in native players. Excluding
                // this one file avoids a self-referential fingerprint.
                .Where(p => !string.Equals(p, "Assets/VRiMS/Compatibility/Resources/vrims-player-identity.json", StringComparison.Ordinal))
                .Where(p => p.StartsWith("Assets/", StringComparison.Ordinal) || p.StartsWith("Packages/", StringComparison.Ordinal))
                .OrderBy(p => p, StringComparer.Ordinal).ToArray();
            if (!dependencies.Contains(scene)) throw new InvalidOperationException("Scene dependencies unavailable.");
            using var hash = SHA256.Create();
            using var hashed = new CryptoStream(Stream.Null, hash, CryptoStreamMode.Write);
            using var writer = new BinaryWriter(hashed, Encoding.UTF8, true);
            foreach (string path in dependencies)
            {
                string sourcePath = path;
                if (path.StartsWith("Packages/", StringComparison.Ordinal))
                {
                    var package = UnityEditor.PackageManager.PackageInfo.FindForAssetPath(path);
                    if (package == null) throw new InvalidOperationException("Cannot resolve scene package: " + path);
                    sourcePath = Path.Combine(package.resolvedPath, path.Substring(("Packages/" + package.name + "/").Length));
                }
                if (!File.Exists(sourcePath)) throw new InvalidOperationException("Cannot fingerprint scene dependency: " + path);
                writer.Write(path);
                AppendFile(writer, hashed, sourcePath);
                string meta = sourcePath + ".meta";
                if (!File.Exists(meta)) throw new InvalidOperationException("Missing scene dependency metadata: " + path);
                AppendFile(writer, hashed, meta);
            }
            // Runtime code can resolve Resources and packages by name without a
            // serialized scene reference. Pin the package graph in the identity too.
            foreach (string path in new[] { "Packages/manifest.json", "Packages/packages-lock.json" })
            {
                if (!File.Exists(path)) throw new InvalidOperationException("Missing package graph: " + path);
                writer.Write(path);
                AppendFile(writer, hashed, path);
            }
            writer.Flush();
            hashed.FlushFinalBlock();
            return new Manifest { unityVersion = Application.unityVersion, scene = scene,
                sceneSha256 = BitConverter.ToString(hash.Hash).Replace("-", "").ToLowerInvariant() };
        }

        static void AppendFile(BinaryWriter writer, Stream target, string path)
        {
            using var input = File.OpenRead(path);
            writer.Write(input.Length);
            writer.Flush();
            input.CopyTo(target);
        }
    }
}
