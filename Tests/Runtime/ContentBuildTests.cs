using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using Tritone.Content;
using Tritone.Editor.ContentBuild;
using Tritone.Unity.ContentUpdates;
using UnityEditor;

namespace Tritone.Tests
{
    /// <summary>
    /// Verifies deterministic editor content build configuration and asset mapping.
    /// </summary>
    public sealed class ContentBuildTests
    {
        /// <summary>
        /// Verifies that explicit public addresses are sorted and resolved to their assigned bundles.
        /// </summary>
        [Test]
        public void CreateAssets_WithExplicitAddressesReturnsDeterministicMappings()
        {
            var bundles = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                { "Assets/UI/Login.prefab", "ui" },
                { "Assets/Core/Config.asset", "core" }
            };
            var configuredAssets = new[]
            {
                new ContentBuildAsset("UI/Login", "Assets/UI/Login.prefab"),
                new ContentBuildAsset("Config/Core", "Assets/Core/Config.asset")
            };

            var assets = ContentBuildPipeline.CreateAssets(bundles, configuredAssets);

            Assert.AreEqual(2, assets.Length);
            Assert.AreEqual("Config/Core", assets[0].Address);
            Assert.AreEqual("core", assets[0].BundleName);
            Assert.AreEqual("UI/Login", assets[1].Address);
            Assert.AreEqual("ui", assets[1].BundleName);
        }

        /// <summary>
        /// Verifies that missing AssetBundle assignments stop manifest generation.
        /// </summary>
        [Test]
        public void CreateAssets_WithUnassignedAssetThrows()
        {
            var configuredAssets = new[]
            {
                new ContentBuildAsset("UI/Login", "Assets/UI/Login.prefab")
            };

            try
            {
                ContentBuildPipeline.CreateAssets(new Dictionary<string, string>(), configuredAssets);
                Assert.Fail("An unassigned content asset should stop manifest generation.");
            }
            catch (InvalidOperationException)
            {
            }
        }

        /// <summary>
        /// Verifies that build options own an immutable snapshot of configured address mappings.
        /// </summary>
        [Test]
        public void Constructor_ClonesConfiguredAssets()
        {
            var configuredAssets = new[]
            {
                new ContentBuildAsset("UI/Login", "Assets/UI/Login.prefab")
            };
            var options = new ContentBuildOptions("1", "Build", BuildTarget.StandaloneWindows64, assets: configuredAssets);

            configuredAssets[0] = new ContentBuildAsset("Changed", "Assets/Changed.asset");

            Assert.AreEqual("UI/Login", options.Assets[0].Address);
        }

        [Test]
        public void BuildSingleBundle_RejectsMissingMappings()
        {
            ContentBuildOptions options = new("1", "Build", BuildTarget.StandaloneWindows64);
            Assert.Throws<ArgumentException>(() => ContentBuildPipeline.BuildSingleBundle(options, "demo"));
        }

        /// <summary>
        /// Verifies the complete Unity AssetBundle build, hash, mapping, and JSON manifest output.
        /// </summary>
        [Test]
        public void Build_WithAssignedAssetWritesCompatibleManifest()
        {
            var testId = Guid.NewGuid().ToString("N");
            var testAssetFolder = "Assets/TritoneContentBuildTests-" + testId;
            var testAssetPath = testAssetFolder + "/payload.txt";
            var bundleName = "tests/content-" + testId;
            var outputPath = Path.Combine(Path.GetTempPath(), "TritoneContentBuildTests", testId);
            try
            {
                Directory.CreateDirectory(testAssetFolder);
                File.WriteAllText(testAssetPath, "tritone-content-build");
                AssetDatabase.ImportAsset(testAssetPath, ImportAssetOptions.ForceSynchronousImport);
                var importer = AssetImporter.GetAtPath(testAssetPath);
                Assert.IsNotNull(importer);
                importer.assetBundleName = bundleName;
                importer.SaveAndReimport();

                var mappings = new[] { new ContentBuildAsset("Tests/Payload", testAssetPath) };
                var result = ContentBuildPipeline.Build(new ContentBuildOptions("test-1", outputPath, BuildTarget.StandaloneWindows64, assets: mappings));
                var serialized = File.ReadAllText(result.ManifestPath);
                var restored = new UnityJsonContentManifestSerializer().Deserialize(serialized);

                Assert.AreEqual("test-1", restored.Version);
                Assert.IsTrue(restored.TryGetBundle(bundleName, out var bundle));
                Assert.AreEqual(64, bundle.Hash.Length);
                Assert.Greater(bundle.Size, 0);
                Assert.AreEqual("Tests/Payload", restored.Assets[0].Address);
                Assert.AreEqual(bundleName, restored.Assets[0].BundleName);

                var aliases = new[] { mappings[0], new ContentBuildAsset("Tests/PayloadAlias", testAssetPath) };
                ContentBuildOptions options = new("test-2", Path.Combine(outputPath, "isolated"),
                                                  BuildTarget.StandaloneWindows64, assets: aliases);
                var isolated = ContentBuildPipeline.BuildSingleBundle(options, "demo");
                Assert.AreEqual(1, isolated.Manifest.Bundles.Count);
                Assert.AreEqual(2, isolated.Manifest.Assets.Count);
                Assert.AreEqual("demo", isolated.Manifest.Assets[0].BundleName);
                Assert.AreEqual(bundleName, AssetImporter.GetAtPath(testAssetPath).assetBundleName);
            }
            finally
            {
                AssetDatabase.DeleteAsset(testAssetFolder);
                AssetDatabase.RemoveAssetBundleName(bundleName, false);
                if (Directory.Exists(outputPath))
                    Directory.Delete(outputPath, true);
            }
        }

        [Test]
        public void SingleBundle_SortsUniqueInputsWithoutLosingAliases()
        {
            var assets = new[]
            {
                new ContentBuildAsset("Second", "Assets/B.txt"),
                new ContentBuildAsset("First", "Assets/A.txt"),
                new ContentBuildAsset("Alias", "Assets/A.txt")
            };
            CollectionAssert.AreEqual(new[] { "Assets/A.txt", "Assets/B.txt" }, ContentBuildPipeline.CollectAssetPaths(assets));
            Assert.AreEqual("Second", assets[0].Address);
            assets[2] = assets[1];
            Assert.Throws<InvalidOperationException>(() => ContentBuildPipeline.CollectAssetPaths(assets));
            assets[2] = default;
            Assert.Throws<ArgumentException>(() => ContentBuildPipeline.CollectAssetPaths(assets));
        }

        [TestCase("../demo")]
        [TestCase("manifest.json")]
        public void SingleBundle_InvalidNamesFailBeforeBuilding(string name)
        {
            var mappings = new[] { new ContentBuildAsset("First", "Assets/A.txt") };
            var options = new ContentBuildOptions("1", "Build", BuildTarget.StandaloneWindows64, assets: mappings);
            Assert.Throws<ArgumentException>(() => ContentBuildPipeline.BuildSingleBundle(options, name));
        }
    }
}
