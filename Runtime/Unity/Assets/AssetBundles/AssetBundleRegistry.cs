using System;
using System.Collections.Generic;

namespace Tritone.Unity.Assets.AssetBundles
{
    /// <summary>
    /// Composes logical asset addresses and bundle dependencies before provider startup.
    /// </summary>
    public sealed class AssetBundleRegistry
    {
        /// <summary>
        /// Stores bundle definitions by stable logical name.
        /// </summary>
        private readonly Dictionary<string, BundleDefinition> mBundles = new(StringComparer.Ordinal);

        /// <summary>
        /// Stores asset definitions by public load address.
        /// </summary>
        private readonly Dictionary<string, AssetDefinition> mAssets = new(StringComparer.Ordinal);

        /// <summary>
        /// Indicates whether a provider has made this registry immutable.
        /// </summary>
        private bool mSealed;

        /// <summary>
        /// Adds one logical bundle and its direct dependencies.
        /// </summary>
        /// <param name="bundleName">The stable logical bundle name.</param>
        /// <param name="fileName">The file name passed to the configured bundle source.</param>
        /// <param name="dependencies">The logical names of bundles required before this bundle.</param>
        /// <returns>This registry so feature registrations can be chained.</returns>
        public AssetBundleRegistry AddBundle(string bundleName,
                                             string fileName,
                                             params string[] dependencies)
        {
            ThrowIfSealed();
            ValidateName(bundleName, nameof(bundleName));
            ValidateName(fileName, nameof(fileName));
            if (mBundles.ContainsKey(bundleName))
                throw new InvalidOperationException($"AssetBundle '{bundleName}' is already registered.");

            var dependencyCopy = dependencies == null || dependencies.Length == 0
                ? Array.Empty<string>()
                : (string[])dependencies.Clone();
            for (int i = 0, cnt = dependencyCopy.Length; i < cnt; i++)
                ValidateName(dependencyCopy[i], nameof(dependencies));

            mBundles.Add(bundleName, new BundleDefinition(bundleName, fileName, dependencyCopy));
            return this;
        }

        /// <summary>
        /// Adds one public asset address mapped to an asset inside a logical bundle.
        /// </summary>
        /// <param name="address">The address passed to LoadAsset.</param>
        /// <param name="bundleName">The logical bundle containing the asset.</param>
        /// <param name="assetName">The exact asset name passed to the bundle handle.</param>
        /// <returns>This registry so feature registrations can be chained.</returns>
        public AssetBundleRegistry AddAsset(string address,
                                            string bundleName,
                                            string assetName)
        {
            ThrowIfSealed();
            ValidateName(address, nameof(address));
            ValidateName(bundleName, nameof(bundleName));
            ValidateName(assetName, nameof(assetName));
            if (mAssets.ContainsKey(address))
                throw new InvalidOperationException($"Asset address '{address}' is already registered.");

            mAssets.Add(address, new AssetDefinition(bundleName, assetName));
            return this;
        }

        /// <summary>
        /// Seals this registry only after validating every reference.
        /// </summary>
        internal AssetBundleRegistrySnapshot CreateSnapshot()
        {
            ThrowIfSealed();
            AssetBundleRegistrySnapshot snapshot = new(mBundles, mAssets);
            mSealed = true;
            return snapshot;
        }

        /// <summary>
        /// Rejects registry changes after provider construction.
        /// </summary>
        private void ThrowIfSealed()
        {
            if (mSealed)
                throw new InvalidOperationException("The AssetBundle registry is sealed and cannot be modified.");
        }

        /// <summary>
        /// Rejects missing registry identifiers.
        /// </summary>
        private static void ValidateName(string value, string parameterName)
        {
            if (string.IsNullOrWhiteSpace(value))
                throw new ArgumentException("AssetBundle registry values cannot be null, empty, or whitespace.", parameterName);
        }
    }

    /// <summary>
    /// Stores one immutable logical bundle definition.
    /// </summary>
    internal sealed class BundleDefinition
    {
        /// <summary>
        /// Stores the stable logical bundle name.
        /// </summary>
        internal readonly string BundleName;

        /// <summary>
        /// Stores the source-specific bundle file name.
        /// </summary>
        internal readonly string FileName;

        /// <summary>
        /// Stores direct logical bundle dependencies.
        /// </summary>
        internal readonly string[] Dependencies;

        /// <summary>
        /// Initializes one immutable bundle definition.
        /// </summary>
        internal BundleDefinition(string bundleName, string fileName, string[] dependencies)
        {
            BundleName   = bundleName;
            FileName     = fileName;
            Dependencies = dependencies;
        }
    }

    /// <summary>
    /// Stores one immutable logical asset definition.
    /// </summary>
    internal sealed class AssetDefinition
    {
        /// <summary>
        /// Stores the logical containing bundle name.
        /// </summary>
        internal readonly string BundleName;

        /// <summary>
        /// Stores the exact name passed to the bundle handle.
        /// </summary>
        internal readonly string AssetName;

        /// <summary>
        /// Initializes one immutable asset definition.
        /// </summary>
        internal AssetDefinition(string bundleName, string assetName)
        {
            BundleName = bundleName;
            AssetName  = assetName;
        }
    }

    /// <summary>
    /// Provides an immutable validated registry to one provider instance.
    /// </summary>
    internal sealed class AssetBundleRegistrySnapshot
    {
        /// <summary>
        /// Stores bundle definitions by logical name.
        /// </summary>
        private readonly Dictionary<string, BundleDefinition> mBundles;

        /// <summary>
        /// Stores asset definitions by public address.
        /// </summary>
        private readonly Dictionary<string, AssetDefinition> mAssets;

        /// <summary>
        /// Caches dependency-first orders only for requested root bundles.
        /// </summary>
        private readonly Dictionary<string, string[]> mLoadOrders = new(StringComparer.Ordinal);

        /// <summary>
        /// Validates the entire graph once, including bundles without asset addresses.
        /// </summary>
        internal AssetBundleRegistrySnapshot(Dictionary<string, BundleDefinition> bundles,
                                             Dictionary<string, AssetDefinition> assets)
        {
            // The registry forbids mutation after a successful snapshot.
            mBundles = bundles;
            mAssets  = assets;

            Dictionary<string, bool> completed = new(mBundles.Count, StringComparer.Ordinal);
            List<(BundleDefinition Bundle, int NextDependency)> path = new();
            foreach (var bundleName in mBundles.Keys)
                Visit(bundleName, completed, path);

            foreach (var pair in mAssets)
            {
                if (!mBundles.ContainsKey(pair.Value.BundleName))
                    throw new InvalidOperationException($"Asset '{pair.Key}' references missing bundle '{pair.Value.BundleName}'.");
            }
        }

        /// <summary>
        /// Gets one required asset definition.
        /// </summary>
        internal AssetDefinition GetAsset(string address)
        {
            if (!mAssets.TryGetValue(address, out var definition))
                throw new InvalidOperationException($"Asset address '{address}' is not registered in the AssetBundle registry.");
            return definition;
        }

        /// <summary>
        /// Gets one required bundle definition.
        /// </summary>
        internal BundleDefinition GetBundle(string bundleName)
        {
            return mBundles[bundleName];
        }

        /// <summary>
        /// Gets the dependency-first unique order for one asset bundle.
        /// </summary>
        internal string[] GetLoadOrder(string bundleName)
        {
            if (mLoadOrders.TryGetValue(bundleName, out var cached))
                return cached;

            if (mBundles[bundleName].Dependencies.Length == 0)
                cached = new[] { bundleName };
            else
            {
                List<string> order = new();
                Visit(bundleName, new(StringComparer.Ordinal), new(), order);
                cached = order.ToArray();
            }

            mLoadOrders.Add(bundleName, cached);
            return cached;
        }

        /// <summary>
        /// Walks dependencies in declaration order, optionally collecting each finished bundle once.
        /// </summary>
        private void Visit(string bundleName,
                           Dictionary<string, bool> completed,
                           List<(BundleDefinition Bundle, int NextDependency)> path,
                           List<string> order = null)
        {
            Enter(bundleName);
            while (path.Count > 0)
            {
                int last = path.Count - 1;
                var (bundle, next) = path[last];
                if (next < bundle.Dependencies.Length)
                {
                    path[last] = (bundle, next + 1);
                    Enter(bundle.Dependencies[next]);
                    continue;
                }

                path.RemoveAt(last);
                completed[bundle.BundleName] = true;
                order?.Add(bundle.BundleName);
            }

            void Enter(string name)
            {
                if (completed.TryGetValue(name, out var done))
                {
                    if (done)
                        return;

                    // An unfinished bundle is already on the active path.
                    var cycle = path.ConvertAll(frame => frame.Bundle.BundleName);
                    cycle.Add(name);
                    throw new InvalidOperationException($"AssetBundle dependency cycle detected: {string.Join(" -> ", cycle)}.");
                }

                if (!mBundles.TryGetValue(name, out var definition))
                    throw new InvalidOperationException($"AssetBundle dependency '{name}' is not registered.");

                completed.Add(name, false);
                path.Add((definition, 0));
            }
        }
    }
}
