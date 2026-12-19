using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Tritone.Content;
using Tritone.Editor.CodeGeneration;
using Tritone.Unity.ContentUpdates;
using UnityEditor;
using UnityEngine;

namespace Tritone.Editor.ContentBuild
{
    /// <summary>
    /// Builds assigned AssetBundles and emits a runtime-compatible versioned content manifest.
    /// </summary>
    public static class ContentBuildPipeline
    {
        /// <summary>
        /// Stores the generated content manifest file name.
        /// </summary>
        public const string ManifestFileName = "manifest.json";

        /// <summary>
        /// Builds all assigned AssetBundles and writes their deterministic content manifest.
        /// </summary>
        /// <param name="options">The complete content build definition.</param>
        /// <returns>The generated manifest and output location.</returns>
        public static ContentBuildResult Build(ContentBuildOptions options)
        {
            ValidateMappings(options.Assets);
            return Build(options, null);
        }

        /// <summary>Builds only the mapped assets without changing project bundle assignments.</summary>
        /// <param name="options">Build settings with at least one explicit asset mapping.</param>
        /// <param name="bundleName">Name of the single output bundle.</param>
        /// <returns>The generated manifest and output location.</returns>
        public static ContentBuildResult BuildSingleBundle(ContentBuildOptions options, string bundleName)
        {
            if (string.IsNullOrWhiteSpace(bundleName) || Path.IsPathRooted(bundleName) ||
                bundleName.Contains(":") || bundleName.Contains("\\") ||
                Array.Exists(bundleName.Split('/'), part => string.IsNullOrWhiteSpace(part) || part == "." || part == "..") ||
                string.Equals(bundleName, ManifestFileName, StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("A relative bundle name distinct from the manifest is required.", nameof(bundleName));
            if (options.Assets == null || options.Assets.Length == 0)
                throw new ArgumentException("At least one mapped asset is required.", nameof(options));

            AssetBundleBuild bundle = new()
            {
                assetBundleName = bundleName,
                assetNames      = CollectAssetPaths(options.Assets)
            };
            return Build(options, new[] { bundle });
        }

        private static void ValidateMappings(ContentBuildAsset[] assets)
        {
            if (assets == null)
                throw new ArgumentException("Content build options must be initialized.", nameof(assets));
            var addresses = new HashSet<string>(StringComparer.Ordinal);
            foreach (var asset in assets)
            {
                if (string.IsNullOrWhiteSpace(asset.Address) || string.IsNullOrWhiteSpace(asset.AssetPath))
                    throw new ArgumentException("Each content mapping requires an address and an asset path.", nameof(assets));
                if (!addresses.Add(asset.Address))
                    throw new InvalidOperationException($"Content asset address '{asset.Address}' is duplicated.");
            }
        }

        internal static string[] CollectAssetPaths(ContentBuildAsset[] assets)
        {
            ValidateMappings(assets);
            var paths = new HashSet<string>(StringComparer.Ordinal);
            foreach (var asset in assets)
                paths.Add(asset.AssetPath);
            var sorted = new string[paths.Count];
            paths.CopyTo(sorted);
            Array.Sort(sorted, StringComparer.Ordinal);
            return sorted;
        }

        private static ContentBuildResult Build(ContentBuildOptions options, AssetBundleBuild[] builds)
        {
            var outputPath = Path.GetFullPath(options.OutputPath);
            Directory.CreateDirectory(outputPath);
            var unityManifest = builds == null
                ? BuildPipeline.BuildAssetBundles(outputPath, options.BundleOptions, options.Target)
                : BuildPipeline.BuildAssetBundles(outputPath, builds, options.BundleOptions, options.Target);
            if (!unityManifest)
                throw new InvalidOperationException("Unity did not produce an AssetBundle manifest.");

            var manifest = CreateManifest(options.Version, outputPath, unityManifest, options.Assets, builds?[0].assetNames);
            var manifestPath = Path.Combine(outputPath, ManifestFileName);
            var serializer = new UnityJsonContentManifestSerializer();
            GeneratedFileWriter.WriteIfChanged(manifestPath, serializer.Serialize(manifest));
            return new ContentBuildResult(manifest, manifestPath);
        }

        /// <summary>
        /// Creates a runtime content manifest from one completed Unity AssetBundle build.
        /// </summary>
        /// <param name="version">The manifest version label.</param>
        /// <param name="outputPath">The complete AssetBundle output directory.</param>
        /// <param name="unityManifest">Unity's completed AssetBundle dependency manifest.</param>
        /// <param name="configuredAssets">Explicit public address mappings, or an empty array to use asset paths.</param>
        /// <returns>A validated runtime content manifest.</returns>
        /// <param name="explicitPaths">Input paths for a single explicitly built bundle.</param>
        internal static ContentManifest CreateManifest(string version,
                                                       string outputPath,
                                                       AssetBundleManifest unityManifest,
                                                       ContentBuildAsset[] configuredAssets,
                                                       string[] explicitPaths = null)
        {
            var bundleNames = unityManifest.GetAllAssetBundles();
            Array.Sort(bundleNames, StringComparer.Ordinal);
            var bundles = new ContentBundle[bundleNames.Length];
            var bundleByAssetPath = new Dictionary<string, string>(StringComparer.Ordinal);
            for (var i = 0; i < bundleNames.Length; i++)
            {
                var bundleName = bundleNames[i];
                var filePath = Path.Combine(outputPath, bundleName);
                if (!File.Exists(filePath))
                    throw new FileNotFoundException($"Built AssetBundle '{bundleName}' is missing.", filePath);

                var dependencies = unityManifest.GetDirectDependencies(bundleName);
                Array.Sort(dependencies, StringComparer.Ordinal);
                bundles[i] = new ContentBundle(bundleName, bundleName, ComputeSha256(filePath), new FileInfo(filePath).Length, dependencies);

                var assetPaths = explicitPaths ?? AssetDatabase.GetAssetPathsFromAssetBundle(bundleName);
                foreach (var assetPath in assetPaths)
                {
                    if (!bundleByAssetPath.TryAdd(assetPath, bundleName))
                        throw new InvalidOperationException($"Asset '{assetPath}' is included in multiple AssetBundles.");
                }
            }

            var assets = CreateAssets(bundleByAssetPath, configuredAssets);
            return new ContentManifest(version, bundles, assets);
        }

        /// <summary>
        /// Creates deterministic addressed asset entries from bundle assignments and optional mappings.
        /// </summary>
        /// <param name="bundleByAssetPath">The built bundle name for every included asset path.</param>
        /// <param name="configuredAssets">Explicit public address mappings, or an empty array to use asset paths.</param>
        /// <returns>Sorted runtime content asset entries.</returns>
        internal static ContentAsset[] CreateAssets(Dictionary<string, string> bundleByAssetPath, ContentBuildAsset[] configuredAssets)
        {
            var assets = new ContentAsset[configuredAssets.Length == 0 ? bundleByAssetPath.Count : configuredAssets.Length];
            if (configuredAssets.Length == 0)
            {
                var assetPaths = new string[bundleByAssetPath.Count];
                bundleByAssetPath.Keys.CopyTo(assetPaths, 0);
                Array.Sort(assetPaths, StringComparer.Ordinal);
                for (var i = 0; i < assetPaths.Length; i++)
                {
                    var assetPath = assetPaths[i];
                    assets[i] = new ContentAsset(assetPath, bundleByAssetPath[assetPath], assetPath);
                }
                return assets;
            }

            var sortedAssets = (ContentBuildAsset[])configuredAssets.Clone();
            Array.Sort(sortedAssets, CompareAssets);
            for (var i = 0; i < sortedAssets.Length; i++)
            {
                var asset = sortedAssets[i];
                if (!bundleByAssetPath.TryGetValue(asset.AssetPath, out var bundleName))
                    throw new InvalidOperationException($"Content address '{asset.Address}' references asset '{asset.AssetPath}' that is not included in a built AssetBundle.");
                assets[i] = new ContentAsset(asset.Address, bundleName, asset.AssetPath);
            }
            return assets;
        }

        /// <summary>
        /// Compares public asset mappings by address and then by asset path.
        /// </summary>
        /// <param name="left">The left mapping.</param>
        /// <param name="right">The right mapping.</param>
        /// <returns>A signed ordering value.</returns>
        private static int CompareAssets(ContentBuildAsset left, ContentBuildAsset right)
        {
            var result = string.Compare(left.Address, right.Address, StringComparison.Ordinal);
            return result != 0 ? result : string.Compare(left.AssetPath, right.AssetPath, StringComparison.Ordinal);
        }

        /// <summary>
        /// Computes a lowercase SHA-256 hash without loading a complete bundle into memory.
        /// </summary>
        /// <param name="filePath">The complete bundle file path.</param>
        /// <returns>The lowercase hexadecimal SHA-256 hash.</returns>
        private static string ComputeSha256(string filePath)
        {
            using var stream = File.OpenRead(filePath);
            using var algorithm = SHA256.Create();
            var hash = algorithm.ComputeHash(stream);
            var text = new StringBuilder(hash.Length * 2);
            foreach (var value in hash)
                text.Append(value.ToString("x2"));
            return text.ToString();
        }
    }
}
