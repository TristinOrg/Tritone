using System;
using System.Collections;
using AfterHours.Generated.UI;
using AfterHours.Models;
using NUnit.Framework;
using Tritone.Unity;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AfterHours.Tests.PlayMode
{
    /// <summary>Exercises the actual Hub, controls, results and teardown of each independent scene.</summary>
    public sealed class FeatureSceneTests
    {
        private const string Hub = "Assets/AfterHours/Scenes/SampleHub.unity";
        private const string Guide = "After Hours Feature Lab/Background/Guide/";
        private static readonly string[] Scenes =
        {
            "ApplicationLab", "FlowLab", "ModelLab", "ScopeLab", "DiagnosticsLab", "DispatcherLab",
            "EventLab", "TweenLab", "TimerLab", "SceneModuleLab", "InputLab", "AudioLab", "SaveLab",
            "SettingsLab", "LocalizationLab", "EcsLab", "UiLab", "PoolLab", "DataWorkshop", "ResourcesLab",
            "ContentWorkshop", "AddressablesDesk", "BundleDesk", "NetworkDesk", "ProtocolLab"
        };

        [UnityTest]
        public IEnumerator RunResetAndReturn([ValueSource(nameof(Scenes))] string sceneName)
        {
            if (SceneManager.GetActiveScene().path != Hub)
                yield return SceneManager.LoadSceneAsync(Hub);

            var list = Find<ScrollRect>("Feature Index");
            list.verticalNormalizedPosition = 0.4f;
            if (sceneName == "ApplicationLab")
            {
                var card = GameObject.Find("Feature - application-composition");
                Click("Language - zh-CN");
                Assert.That(GameObject.Find("Feature - application-composition"), Is.SameAs(card));
                Assert.That(Find<Text>("Feature - application-composition/Title/Text").text, Is.EqualTo("应用生命周期"));
                Click("Language - ja-JP");
                Assert.That(Find<Text>("Feature - application-composition/Title/Text").text, Is.EqualTo("アプリのライフサイクル"));
                Click("Language - en-US");
                Assert.That(list.verticalNormalizedPosition, Is.EqualTo(0.4f).Within(0.01f));
            }
            var catalog = AfterHoursFeatureCatalog.Load();
            var feature = catalog.Find(sceneName);
            Assert.That(feature, Is.Not.Null, sceneName);
            Click("Feature - " + feature.Id);
            yield return WaitFor(() => SceneManager.GetActiveScene().path == feature.ScenePath, sceneName);
            yield return null;

            Assert.That(Object.FindObjectsOfType<TritoneBootstrap>(), Has.Length.EqualTo(1), sceneName);
            Assert.That(Object.FindObjectsOfType<EventSystem>(), Has.Length.EqualTo(1), sceneName);
            Assert.That(AfterHoursFeatureCatalog.Load(), Is.SameAs(catalog));
            Assert.That(Find<Text>("After Hours Feature Lab/Background/Header/Title/Text").text, Is.EqualTo(feature.TitleEn));
            Assert.That(Find<Text>(Guide + "Try/Text").text, Does.Contain(feature.ExpectedEn));
            bool ecs = sceneName == "EcsLab";
            var result = Find<Text>(Guide + (ecs ? "Entity Readout/Text" : "Result/Text"));
            var run = Find<Button>(Guide + (ecs ? "Spawn Entity" : "Run Demo"));
            var reset = Find<Button>(Guide + (ecs ? "Reset World" : "Reset Demo"));
            Assert.That(run.GetComponentInChildren<Text>().text, Is.EqualTo(feature.ActionEn));
            Assert.That(run.interactable && reset.interactable, Is.True, sceneName);
            Assert.That(run.transform.position.x, Is.LessThan(reset.transform.position.x), sceneName);

            foreach (var expected in ExpectedResults(sceneName))
            {
                run.onClick.Invoke();
                yield return WaitFor(() => result.text.Contains(expected), sceneName + " expected " + expected, result);
            }

            if (sceneName == "UiLab")
            {
                var popup = Object.FindObjectOfType<SystemsPanelView>();
                Assert.That(popup, Is.Not.Null);
                popup.CloseButton.onClick.Invoke();
                Assert.That(result.text, Does.Contain("WINDOW CLOSED"));
                run.onClick.Invoke();
                Assert.That(Object.FindObjectsOfType<SystemsPanelView>(), Has.Length.EqualTo(1));
            }

            reset.onClick.Invoke();
            string ready = ecs ? "00 ENTITIES" : "READY";
            yield return WaitFor(() => result.text.Contains(ready), sceneName + " reset", result);
            yield return null;
            Assert.That(result.text, Does.Contain(ready), sceneName + " stale callback after reset");
            if (sceneName == "ProtocolLab" || sceneName == "ModelLab" || sceneName == "ScopeLab" ||
                sceneName == "NetworkDesk" || sceneName == "ContentWorkshop" || sceneName == "SaveLab")
            {
                run.onClick.Invoke();
                string expected = sceneName == "SaveLab" ? "counter: 1." : ExpectedResults(sceneName)[0];
                yield return WaitFor(() => result.text.Contains(expected), sceneName + " repeat", result);
                reset.onClick.Invoke();
                yield return WaitFor(() => result.text.Contains(ready), sceneName + " second reset", result);
            }
            Click("After Hours Feature Lab/Background/Footer/Back To Hub");
            yield return WaitFor(() => SceneManager.GetActiveScene().path == Hub, sceneName + " return");
            yield return null;
            Assert.That(Find<ScrollRect>("Feature Index").verticalNormalizedPosition, Is.EqualTo(0.4f).Within(0.01f));
            Assert.That(TritoneBootstrap.Current, Is.Null, sceneName);
            Assert.That(Object.FindObjectsOfType<EventSystem>(), Has.Length.EqualTo(1), sceneName);
        }

        private static string[] ExpectedResults(string sceneName)
        {
            return sceneName switch
            {
                "ApplicationLab" => new[] { "Module action #1", "Module action #2" },
                "FlowLab" => new[] { "Active flow: Running", "Ready is active" },
                "ModelLab" => new[] { "count: 1", "count: 2" },
                "ScopeLab" => new[] { "signal #1", "Signal #2 had no listener" },
                "DiagnosticsLab" => new[] { "Event #1", "Event #2" },
                "DispatcherLab" => new[] { "Callback #1 ran" },
                "EventLab" => new[] { "signal #1", "signal #2" },
                "TweenLab" => new[] { "completed at 100%" },
                "TimerLab" => new[] { "TIMER FIRED" },
                "SceneModuleLab" => new[] { "Round started", "Lobby started" },
                "InputLab" => new[] { "Interact received #1" },
                "AudioLab" => new[] { "Playing chime #1" },
                "SaveLab" => new[] { "Saved and reloaded" },
                "SettingsLab" => new[] { "Stored value" },
                "LocalizationLab" => new[] { "ja-JP", "en-US" },
                "EcsLab" => new[] { "03 ENTITIES" },
                "UiLab" => new[] { "popup is on screen" },
                "PoolLab" => new[] { "Object rented", "Returned", "Same object instance: True" },
                "DataWorkshop" => new[] { "ticket-stub-117" },
                "ResourcesLab" => new[] { "released its reference" },
                "ContentWorkshop" => new[] { "UPDATE COMPLETE" },
                "AddressablesDesk" or "BundleDesk" => new[] { "ASSET LOADED / clues" },
                "NetworkDesk" => new[] { "RELAY_ACK for case last-stop" },
                "ProtocolLab" => new[] { "Protocol accepted" },
                _ => throw new ArgumentException(sceneName)
            };
        }

        [UnityTearDown]
        public IEnumerator ReleaseFailedScene()
        {
            var bootstrap = Object.FindObjectOfType<TritoneBootstrap>();
            if (bootstrap != null)
            {
                Object.Destroy(bootstrap.gameObject);
                yield return null;
            }
        }

        private static T Find<T>(string path) where T : Component
        {
            var element = GameObject.Find(path);
            Assert.That(element, Is.Not.Null, path);
            var component = element.GetComponent<T>();
            Assert.That(component, Is.Not.Null, path);
            return component;
        }

        private static void Click(string path) => Find<Button>(path).onClick.Invoke();

        private static IEnumerator WaitFor(Func<bool> condition, string operation, Text output = null)
        {
            float deadline = Time.realtimeSinceStartup + 15f;
            while (!condition())
            {
                if (Time.realtimeSinceStartup >= deadline)
                    Assert.Fail($"{operation} timed out. Last result was '{output?.text}'.");
                yield return null;
            }
        }
    }
}
