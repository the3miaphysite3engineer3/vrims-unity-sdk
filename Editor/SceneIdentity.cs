using System;
using System.Collections.Generic;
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

        /// <summary>The manifest that ships in a package, plus the per-file digests
        /// needed to name what moved between two fingerprints.</summary>
        internal sealed class Fingerprint
        {
            internal Manifest Manifest;
            internal readonly Dictionary<string, string> Digests = new Dictionary<string, string>(StringComparer.Ordinal);
            internal string SceneSha256 => Manifest.sceneSha256;
        }

        static readonly HashSet<string> Excluded = new HashSet<string>(StringComparer.Ordinal) {
            // Generated from this hash and embedded in native players. Excluding
            // this one file avoids a self-referential fingerprint.
            "Assets/VRiMS/Compatibility/Resources/vrims-player-identity.json",
            // Unity Performance Testing's TestRunBuilder writes these before a
            // player build and removes them (and their metadata) during cleanup.
            "Assets/Resources/PerformanceTestRunInfo.json",
            "Assets/Resources/PerformanceTestRunSettings.json",
            // ORamaVR Creator rewrites these from its build preprocessors on every
            // player build: the licence limits are encrypted afresh, the baked
            // developer credentials are re-saved, and the path cache is rebuilt
            // from assets that are fingerprinted on their own. They are build
            // outputs, not source; hashing them made every Creator player build
            // report that its own scene had changed mid-export.
            "Assets/Resources/MAGES/config.bytes",
            "Assets/Resources/MAGES/MagesClientCredentials.asset",
            "Assets/Resources/MAGES/PathReferences.asset"
        };

        internal static Fingerprint Create(string scene)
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
                .Where(p => !Excluded.Contains(p))
                .Where(p => p.StartsWith("Assets/", StringComparison.Ordinal) || p.StartsWith("Packages/", StringComparison.Ordinal))
                .OrderBy(p => p, StringComparer.Ordinal).ToArray();
            if (!dependencies.Contains(scene)) throw new InvalidOperationException("Scene dependencies unavailable.");
            var identity = new Fingerprint();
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
                string meta = sourcePath + ".meta";
                if (!File.Exists(meta)) throw new InvalidOperationException("Missing scene dependency metadata: " + path);
                AppendEntry(identity, writer, hashed, path, sourcePath, meta);
            }
            // Runtime code can resolve Resources and packages by name without a
            // serialized scene reference. Pin the package graph in the identity too.
            foreach (string path in new[] { "Packages/manifest.json", "Packages/packages-lock.json" })
            {
                if (!File.Exists(path)) throw new InvalidOperationException("Missing package graph: " + path);
                AppendEntry(identity, writer, hashed, path, path, null);
            }
            writer.Flush();
            hashed.FlushFinalBlock();
            identity.Manifest = new Manifest { unityVersion = Application.unityVersion, scene = scene,
                sceneSha256 = Hex(hash.Hash) };
            return identity;
        }

        /// <summary>Names the entries that differ between two fingerprints, so a failed
        /// identity guard points at the cause instead of only at another export.</summary>
        internal static string DescribeChanges(Fingerprint earlier, Fingerprint later)
        {
            var changes = earlier.Digests.Keys.Union(later.Digests.Keys).OrderBy(path => path, StringComparer.Ordinal)
                .Where(path => !earlier.Digests.TryGetValue(path, out var before) || !later.Digests.TryGetValue(path, out var after) || before != after)
                .Select(path => (!earlier.Digests.ContainsKey(path) ? "added " : !later.Digests.ContainsKey(path) ? "removed " : "changed ") + path)
                .ToList();
            const int shown = 10;
            return changes.Count == 0 ? "no fingerprinted file differs"
                : string.Join("; ", changes.Take(shown)) + (changes.Count > shown ? "; and " + (changes.Count - shown) + " more" : "");
        }

        // Feeds one entry to the identity hash and, in parallel, to a digest of its
        // own, so a failed guard can name the files instead of only asking for a retry.
        static void AppendEntry(Fingerprint identity, BinaryWriter writer, Stream hashed, string path, string sourcePath, string meta)
        {
            using var fileHash = SHA256.Create();
            using var filed = new CryptoStream(Stream.Null, fileHash, CryptoStreamMode.Write);
            using var file = new BinaryWriter(filed, Encoding.UTF8, true);
            writer.Write(path);
            file.Write(path);
            bool bundle = path.EndsWith(".asset", StringComparison.OrdinalIgnoreCase)
                && AssetDatabase.GetMainAssetTypeAtPath(path)?.FullName == "MAGES.Bundle";
            AppendFile(writer, hashed, file, filed, sourcePath, bundle);
            if (meta != null) AppendFile(writer, hashed, file, filed, meta);
            file.Flush();
            filed.FlushFinalBlock();
            identity.Digests.Add(path, Hex(fileHash.Hash));
        }

        // Creator saves its bundles when restoring scene graphs after a player build.
        // Unity 6 folds the type field of older, wrapped module references onto one
        // line. Preserve the complete reference, including its GUID and file ID.
        static string BundleText(string yaml)
        {
            return System.Text.RegularExpressions.Regex.Replace(yaml.Replace("\r\n", "\n"),
                @"(?m)^(  [A-Za-z0-9_]+Module: \{fileID: -?\d+, guid: [0-9a-f]{32},)\n    (type: \d+\})$", "$1 $2");
        }

        static Stream FingerprintInput(string path, bool bundle)
        {
            if (bundle)
            {
                byte[] bytes = File.ReadAllBytes(path);
                if (bytes.Length >= 6 && Encoding.ASCII.GetString(bytes, 0, 6) == "%YAML ")
                {
                    var utf8 = new UTF8Encoding(false, true);
                    return new MemoryStream(utf8.GetBytes(BundleText(utf8.GetString(bytes))));
                }
                return new MemoryStream(bytes);
            }
            return File.OpenRead(path);
        }

        static void AppendFile(BinaryWriter writer, Stream target, BinaryWriter file, Stream filed, string path, bool bundle = false)
        {
            using var input = FingerprintInput(path, bundle);
            writer.Write(input.Length);
            file.Write(input.Length);
            writer.Flush();
            file.Flush();
            var buffer = new byte[81920];
            int read;
            while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
            {
                target.Write(buffer, 0, read);
                filed.Write(buffer, 0, read);
            }
        }

        static string Hex(byte[] hash) => BitConverter.ToString(hash).Replace("-", "").ToLowerInvariant();
    }
}
