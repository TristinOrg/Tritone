using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.NetworkInformation;
using AfterHours.Bootstrap;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings.GroupSchemas;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.SceneManagement;
using Debug = UnityEngine.Debug;

namespace AfterHours.Editor
{
    /// <summary>Prepares the imported demos before they enter Play Mode.</summary>
    [InitializeOnLoad]
    internal static class AfterHoursPlayModePreparation
    {
        private const string SampleScenes = "Assets/AfterHours/Scenes/";
        private const string BuildStamp = "Library/Tritone/AfterHoursProviders.txt";
        private static readonly List<Process> Services = new();

        static AfterHoursPlayModePreparation()
        {
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
            EditorApplication.quitting += StopServices;
            AssemblyReloadEvents.beforeAssemblyReload += StopServices;
        }

        private static void OnPlayModeStateChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredEditMode)
            {
                StopServices();
                return;
            }
            if (Application.isBatchMode)
                return;

            var startScene = EditorSceneManager.playModeStartScene;
            string path = startScene != null
                ? AssetDatabase.GetAssetPath(startScene)
                : SceneManager.GetActiveScene().path;
            if (!path.StartsWith(SampleScenes, StringComparison.Ordinal))
                return;

            try
            {
                if (state == PlayModeStateChange.ExitingEditMode)
                {
                    AfterHoursSceneSetup.RegisterSampleScenes();
                    PrepareProviders();
                }
                else if (state == PlayModeStateChange.EnteredPlayMode)
                {
                    StartService("relay.js", 27831, "AFTER_HOURS_RELAY_PORT");
                    StartService("content-host.js", 27832, "AFTER_HOURS_CONTENT_PORT");
                }
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"Tritone sample setup could not finish: {exception.Message}");
            }
        }

        internal static void PrepareProviders()
        {
            string stamp = GetBuildStamp();
            if (stamp != null && File.Exists(BuildStamp) && File.ReadAllText(BuildStamp) == stamp)
                return;

            AfterHoursContentAuthoring.PrepareProviderLabs();
            AfterHoursContentAuthoring.BuildAddressablesContent();
            AfterHoursContentAuthoring.BuildLocalBundleAndManifest();

            stamp = GetBuildStamp();
            if (stamp == null)
                throw new InvalidDataException("The sample build did not produce all required provider files.");

            Directory.CreateDirectory(Path.GetDirectoryName(BuildStamp));
            File.WriteAllText(BuildStamp, stamp);
        }

        private static string GetBuildStamp()
        {
            var settings = AddressableAssetSettingsDefaultObject.GetSettings(false);
            var group = settings?.FindGroup(AfterHoursContentAuthoring.GroupName);
            var schema = group?.GetSchema<BundledAssetGroupSchema>();
            if (schema == null)
                return null;

            string pattern = schema.BundleNaming is BundledAssetGroupSchema.BundleNamingStyle.OnlyHash or
                BundledAssetGroupSchema.BundleNamingStyle.FileNameHash ? "*.bundle" : "afterhourslocalcontent*.bundle";
            string outputs = GetOutputStamp(Addressables.BuildPath, AfterHoursAssetBundleBootstrap.ContentRoot,
                                            schema.BuildPath.GetValue(settings), pattern);
            if (outputs == null)
                return null;

            return string.Join("|", "v3", EditorUserBuildSettings.activeBuildTarget, PlayerSettings.bundleVersion,
                settings.activeProfileId, settings.currentHash,
                AssetDatabase.GetAssetDependencyHash(AfterHoursContentAuthoring.ClueTablePath),
                AssetDatabase.GetAssetDependencyHash(AfterHoursContentAuthoring.SystemsPanelPath), outputs);
        }

        internal static string GetOutputStamp(string addressablesRoot, string bundleRoot,
                                              string groupRoot = null, string pattern = "afterhourslocalcontent*.bundle")
        {
            if (!Directory.Exists(addressablesRoot))
                return null;

            string[] catalogs = Directory.GetFiles(addressablesRoot, "catalog.*");
            if (!Array.Exists(catalogs, path => Path.GetExtension(path) is ".json" or ".bin" or ".bundle"))
                return null;

            groupRoot ??= addressablesRoot;
            if (!Directory.Exists(groupRoot))
                return null;
            string[] bundles = Directory.GetFiles(groupRoot, pattern, SearchOption.AllDirectories);
            if (bundles.Length == 0)
                return null;

            List<string> paths = new(catalogs)
            {
                Path.Combine(addressablesRoot, "settings.json"),
                Path.Combine(bundleRoot, "manifest.json"),
                Path.Combine(bundleRoot, "after-hours-case-data")
            };
            paths.AddRange(bundles);
            paths.Sort(StringComparer.Ordinal);

            List<string> entries = new();
            foreach (string path in paths)
            {
                FileInfo file = new(path);
                if (!file.Exists || file.Length == 0)
                    return null;
                entries.Add($"{path}:{file.Length}:{file.LastWriteTimeUtc.Ticks}");
            }
            return string.Join("|", entries);
        }

        private static void StartService(string script, int port, string portVariable)
        {
            foreach (var endpoint in IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners())
                if (endpoint.Port == port)
                    return;

            string scriptPath = Path.GetFullPath(Path.Combine("Assets/AfterHours/LocalServices", script));
            ProcessStartInfo start = new("node", $"\"{scriptPath}\"")
            {
                WorkingDirectory = Path.GetDirectoryName(Application.dataPath),
                CreateNoWindow = true,
                UseShellExecute = false
            };
            start.EnvironmentVariables[portVariable] = port.ToString();
            if (script == "content-host.js")
                start.EnvironmentVariables["AFTER_HOURS_CONTENT_ROOT"] = Path.GetFullPath(AfterHoursAssetBundleBootstrap.ContentRoot);
            try
            {
                var process = Process.Start(start);
                if (process != null)
                    Services.Add(process);
            }
            catch (System.ComponentModel.Win32Exception)
            {
                Debug.LogWarning($"The Tritone sample could not start {script}. Install Node.js and restart Unity to enable the local server demos.");
            }
        }

        private static void StopServices()
        {
            foreach (var process in Services)
            {
                try
                {
                    if (!process.HasExited)
                        process.Kill();
                }
                catch (InvalidOperationException) { }
                finally
                {
                    process.Dispose();
                }
            }
            Services.Clear();
        }
    }
}
