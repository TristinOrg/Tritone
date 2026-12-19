using System;
using System.Collections.Generic;
using System.IO;
using AfterHours.Bootstrap;
using AfterHours.Editor;
using AfterHours.Models;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace AfterHours.Tests
{
    /// <summary>Verifies the sample catalog, scene registration, and scene bootstraps.</summary>
    public sealed class AfterHoursFeatureCatalogTests
    {
        [Test]
        public void FeatureScenesResolveByTheirBootstrapNameAndTheirFeatureId()
        {
            var catalog = AfterHoursFeatureCatalog.Load();
            foreach (var feature in catalog.Features)
            {
                if (string.IsNullOrEmpty(feature.ScenePath))
                    continue;

                var name = Path.GetFileNameWithoutExtension(feature.ScenePath);
                Assert.That(feature.ExpectedEn, Is.Not.Empty, name);
                Assert.That(feature.ExpectedZh, Is.Not.Empty, name);
                Assert.That(feature.ExpectedJa, Is.Not.Empty, name);
                Assert.That(feature.ActionEn, Is.Not.Empty, name);
                Assert.That(feature.ActionZh, Is.Not.Empty, name);
                Assert.That(feature.ActionJa, Is.Not.Empty, name);
                Assert.That(catalog.Find(name), Is.SameAs(catalog.Find(feature.Id)), name);
            }
            Assert.That(catalog.Find(null), Is.Null);
        }

        [Test]
        public void PopupPrefabHasVisibleGeometryAndReceivesClicks()
        {
            var popup = Resources.Load<GameObject>("UI/SystemsPanel");
            Assert.That(popup, Is.Not.Null);
            var rect = popup.GetComponent<RectTransform>();
            Assert.That(rect.sizeDelta.x, Is.GreaterThan(0f));
            Assert.That(rect.sizeDelta.y, Is.GreaterThan(0f));
            Assert.That(rect.localScale.x, Is.GreaterThan(0f));
            Assert.That(rect.localScale.y, Is.GreaterThan(0f));
            Assert.That(popup.GetComponent<Canvas>().overrideSorting, Is.True);
            Assert.That(popup.GetComponent<GraphicRaycaster>(), Is.Not.Null);
        }

        private static readonly string[] RequiredFeatureIds =
        {
            "application-composition", "module-contexts-scopes", "diagnostics-logging",
            "main-thread-dispatch", "flows-transitions", "models-state", "entities-systems",
            "events", "timers", "tweens", "scene-modules-switching", "input", "audio",
            "ui-composition-generation", "pooling-ownership", "saves", "settings", "localization",
            "tables-generation-compilation", "network-tcp-messages", "protocol-handshake-reconnect",
            "resources-provider", "addressables-provider", "assetbundle-provider",
            "content-update-transactions", "editor-content-build", "editor-code-generation",
            "editor-provider-setup", "editor-addressables-build", "editor-ui-view-generation",
            "editor-ui-view-binding", "editor-network-code-generation", "editor-table-validation-and-generation",
            "editor-scene-authoring", "editor-active-platform-content-build"
        };

        [Test]
        public void ProviderCacheRequiresCurrentTargetSettingsAndCompleteFiles()
        {
            string root   = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            string target = Path.Combine(root, "Windows");
            string bundle = Path.Combine(root, "after-hours-case-data");
            try
            {
                Directory.CreateDirectory(target);
                File.WriteAllText(Path.Combine(root, "settings.json"), "other platform");
                File.WriteAllText(Path.Combine(root, "manifest.json"), "manifest");
                File.WriteAllText(Path.Combine(target, "catalog.hash"), "hash");
                File.WriteAllText(bundle, "complete");
                Assert.IsNull(AfterHoursPlayModePreparation.GetOutputStamp(target, root));

                File.WriteAllText(Path.Combine(target, "settings.json"), "active platform");
                Assert.IsNull(AfterHoursPlayModePreparation.GetOutputStamp(target, root));
                File.WriteAllText(Path.Combine(target, "catalog.json"), "catalog");
                Assert.IsNull(AfterHoursPlayModePreparation.GetOutputStamp(target, root));
                string localBundle = Path.Combine(target, "afterhourslocalcontent_assets.bundle");
                File.WriteAllText(localBundle, "local content");
                string stamp = AfterHoursPlayModePreparation.GetOutputStamp(target, root);
                Assert.IsNotNull(stamp);
                Assert.AreEqual(stamp, AfterHoursPlayModePreparation.GetOutputStamp(target, root));

                File.WriteAllText(bundle, "bad");
                Assert.AreNotEqual(stamp, AfterHoursPlayModePreparation.GetOutputStamp(target, root));
                File.WriteAllText(bundle, string.Empty);
                Assert.IsNull(AfterHoursPlayModePreparation.GetOutputStamp(target, root));
            }
            finally
            {
                if (Directory.Exists(root))
                    Directory.Delete(root, true);
            }
        }

        [Test]
        public void RegisteringAgainPreservesHostScenesAndEnablesOneHub()
        {
            EditorBuildSettingsScene startup  = new("Assets/Startup.unity", true);
            EditorBuildSettingsScene disabled = new("Assets/Disabled.unity", false);
            EditorBuildSettingsScene hub      = new("Assets/AfterHours/Scenes/SampleHub.unity", false);
            var first  = AfterHoursSceneSetup.MergeBuildScenes(new[] { hub, startup, disabled, hub });
            var second = AfterHoursSceneSetup.MergeBuildScenes(first);

            Assert.That(second.Length, Is.EqualTo(first.Length));
            Assert.That(second[0], Is.SameAs(startup));
            Assert.That(second[1], Is.SameAs(disabled));
            Assert.That(second[1].enabled, Is.False);
            Assert.That(second[2].path, Is.EqualTo(hub.path));
            Assert.That(second[2].enabled, Is.True);
            Assert.That(Array.FindAll(second, scene => scene.path == hub.path), Has.Length.EqualTo(1));
        }

        [Test]
        public void BuildSettingsIncludeSampleHubAndFeatureScenes()
        {
            var previousScenes = EditorBuildSettings.scenes;
            try
            {
                EditorBuildSettings.scenes = Array.Empty<EditorBuildSettingsScene>();
                AfterHoursSceneSetup.RegisterSampleScenes();
                var first = EditorBuildSettings.scenes[0];
                Assert.That(first.path, Is.EqualTo("Assets/AfterHours/Scenes/SampleHub.unity"));
                Assert.That(first.enabled, Is.True);
                AllFeatureDestinationsAreIndependentAndValid();
            }
            finally
            {
                EditorBuildSettings.scenes = previousScenes;
            }
        }

        private static void AllFeatureDestinationsAreIndependentAndValid()
        {
            var catalog = AfterHoursFeatureCatalog.Load();
            Assert.That(catalog.Features, Is.Not.Empty, "The catalog must contain demo and workflow routes.");
            var registered = new HashSet<string>(StringComparer.Ordinal);
            foreach (var entry in EditorBuildSettings.scenes)
                if (entry.enabled)
                    registered.Add(entry.path);

            var seen = new HashSet<string>(StringComparer.Ordinal);
            var scenePaths = new HashSet<string>(StringComparer.Ordinal);
            foreach (var feature in catalog.Features)
            {
                Assert.That(feature, Is.Not.Null);
                Assert.That(seen.Add(feature.Id), Is.True, "Duplicate feature id: " + feature.Id);
                Assert.That(string.IsNullOrWhiteSpace(feature.GroupId), Is.False, feature.Id + " has no group.");
                Assert.That(string.IsNullOrWhiteSpace(feature.TitleEn), Is.False, feature.Id + " has no English title.");
                Assert.That(string.IsNullOrWhiteSpace(feature.TitleZh), Is.False, feature.Id + " has no Chinese title.");
                Assert.That(string.IsNullOrWhiteSpace(feature.TitleJa), Is.False, feature.Id + " has no Japanese title.");
                Assert.That(string.IsNullOrWhiteSpace(feature.SummaryEn), Is.False, feature.Id + " has no English guidance.");
                Assert.That(string.IsNullOrWhiteSpace(feature.SummaryZh), Is.False, feature.Id + " has no Chinese guidance.");
                Assert.That(string.IsNullOrWhiteSpace(feature.SummaryJa), Is.False, feature.Id + " has no Japanese guidance.");
                Assert.That(string.IsNullOrWhiteSpace(feature.PrerequisiteEn), Is.False, feature.Id + " has no English prerequisite guidance.");
                Assert.That(string.IsNullOrWhiteSpace(feature.PrerequisiteZh), Is.False, feature.Id + " has no Chinese prerequisite guidance.");
                Assert.That(string.IsNullOrWhiteSpace(feature.PrerequisiteJa), Is.False, feature.Id + " has no Japanese prerequisite guidance.");

                bool hasScene = !string.IsNullOrWhiteSpace(feature.ScenePath);
                bool hasEditorRoute = !string.IsNullOrWhiteSpace(feature.EditorMenuPath);
                Assert.That(hasScene ^ hasEditorRoute, Is.True,
                            feature.Id + " must have exactly one scene or Editor menu destination.");
                if (hasEditorRoute)
                    Assert.That(feature.EditorMenuPath.StartsWith("Tritone/"), Is.True,
                                feature.Id + " must point to an exact Tritone menu command.");
                if (hasScene)
                {
                    Assert.That(scenePaths.Add(feature.ScenePath), Is.True,
                                $"Each runtime feature needs its own scene: {feature.Id} reuses {feature.ScenePath}.");
                    Assert.That(AssetDatabase.LoadAssetAtPath<SceneAsset>(feature.ScenePath), Is.Not.Null,
                                feature.Id + " points to a missing scene: " + feature.ScenePath);
                    Assert.That(registered, Does.Contain(feature.ScenePath), feature.Id);
                    Assert.That(feature.ScenePath, Does.Not.Contain("AfterHoursEntry"), feature.Id);
                }
            }

            foreach (string id in RequiredFeatureIds)
                Assert.That(seen.Contains(id), Is.True, "Missing documented Tritone capability: " + id);

            Assert.That(scenePaths, Has.Count.EqualTo(25));
        }

        private static IEnumerable<string> SceneNames()
        {
            yield return "SampleHub";
            foreach (var feature in AfterHoursFeatureCatalog.Load().Features)
                if (!string.IsNullOrEmpty(feature.ScenePath))
                    yield return Path.GetFileNameWithoutExtension(feature.ScenePath);
        }

        [TestCaseSource(nameof(SceneNames))]
        public void SceneStartsItsOwnFeature(string sceneName)
        {
            string path = $"Assets/AfterHours/Scenes/{sceneName}.unity";
            var scene = SceneManager.GetSceneByPath(path);
            bool openedHere = !scene.isLoaded;
            if (openedHere)
                scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);

            try
            {
                if (sceneName == "SampleHub")
                {
                    Assert.That(FindOnRoot<AfterHoursHubBootstrap>(scene), Is.Not.Null);
                    return;
                }

                var feature = AfterHoursFeatureCatalog.Load().Find(sceneName);
                Assert.That(feature.ScenePath, Is.EqualTo(scene.path));
                var bootstrap = FindOnRoot<Tritone.Unity.TritoneBootstrap>(scene);
                var expectedType = sceneName switch
                {
                    "EcsLab" => typeof(AfterHoursEcsLabBootstrap),
                    "TimerLab" => typeof(AfterHoursCoreServicesLabBootstrap),
                    "UiLab" => typeof(AfterHoursUiLabBootstrap),
                    "DataWorkshop" => typeof(AfterHoursDataWorkshopBootstrap),
                    "ContentWorkshop" => typeof(AfterHoursContentBootstrap),
                    "AddressablesDesk" => typeof(AfterHoursAddressablesBootstrap),
                    "BundleDesk" => typeof(AfterHoursAssetBundleBootstrap),
                    "NetworkDesk" or "ProtocolLab" => typeof(AfterHoursNetworkBootstrap),
                    _ => typeof(AfterHoursFocusedLabBootstrap)
                };
                Assert.That(bootstrap, Is.TypeOf(expectedType), feature.Id);
                if (bootstrap is AfterHoursNetworkBootstrap network)
                    Assert.That(network.ObservesProtocol, Is.EqualTo(sceneName == "ProtocolLab"));
                if (bootstrap is AfterHoursFocusedLabBootstrap focused)
                    Assert.That(focused.FeatureId, Is.EqualTo(feature.Id));
                if (bootstrap is AfterHoursEcsLabBootstrap)
                    Assert.That(FindOnRoot<AfterHoursFeatureLabBootstrap>(scene).LabId, Is.EqualTo(sceneName));
            }
            finally
            {
                if (openedHere && scene.IsValid() && scene.isLoaded)
                    EditorSceneManager.CloseScene(scene, true);
            }
        }

        private static T FindOnRoot<T>(Scene scene) where T : Component
        {
            foreach (var root in scene.GetRootGameObjects())
                if (root.TryGetComponent<T>(out var component))
                    return component;

            return null;
        }
    }
}
