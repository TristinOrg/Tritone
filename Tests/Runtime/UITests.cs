using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using NUnit.Framework;
using Tritone.Assets;
using Tritone.Kernel;
using Tritone.UI;
using Tritone.Unity.Assets;
using Tritone.Unity.Pooling;
using Tritone.Unity.UI;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Tritone.Tests
{
    /// <summary>
    /// Verifies dynamic window registration, loading, ownership, and hot-update replacement.
    /// </summary>
    public sealed class UITests
    {
        /// <summary>
        /// Verifies that multiple owners share one loaded window until the final owner exits.
        /// </summary>
        [Test]
        public void WindowOwners_ShareAndReleaseOneLoadedWindow()
        {
            using UITestEnvironment environment = new();
            var firstScope  = environment.UIService.CreateScope();
            var secondScope = environment.UIService.CreateScope();
            firstScope.AddWindow(typeof(UITestWindow),
                                 "UI/TestWindow",
                                 EUILayer.Normal,
                                 EUIWindowLifetime.Module);
            secondScope.AddWindow(typeof(UITestWindow),
                                  "UI/TestWindow",
                                  EUILayer.Normal,
                                  EUIWindowLifetime.Module);

            var first  = environment.UIService.OpenWindow(typeof(UITestWindow));
            var second = environment.UIService.OpenWindow(typeof(UITestWindow));

            Assert.AreSame(first, second);
            Assert.AreEqual(1, environment.Provider.LoadCount);

            firstScope.Dispose();
            Assert.IsNotNull(environment.UIService.GetWindow(typeof(UITestWindow)));
            Assert.AreEqual(0, environment.Provider.ReleaseCount);

            secondScope.Dispose();
            Assert.IsNull(environment.UIService.GetWindow(typeof(UITestWindow)));
            Assert.AreEqual(1, environment.Provider.ReleaseCount);
        }

        /// <summary>
        /// Verifies that a fully released type can be registered again with a hot-update path.
        /// </summary>
        [Test]
        public void WindowDefinition_CanUseNewPathAfterFinalOwnerExits()
        {
            using UITestEnvironment environment = new();
            var firstScope = environment.UIService.CreateScope();
            firstScope.AddWindow(typeof(UITestWindow),
                                 "UI/TestWindowV1",
                                 EUILayer.Normal,
                                 EUIWindowLifetime.Module);
            environment.UIService.OpenWindow(typeof(UITestWindow));
            firstScope.Dispose();

            var secondScope = environment.UIService.CreateScope();
            secondScope.AddWindow(typeof(UITestWindow),
                                  "UI/TestWindowV2",
                                  EUILayer.Popup,
                                  EUIWindowLifetime.Module);
            environment.Root.Popup = environment.Root.Normal;
            environment.UIService.OpenWindow(typeof(UITestWindow));

            Assert.AreEqual(2, environment.Provider.LoadCount);
            Assert.AreEqual(1, environment.Provider.ReleaseCount);
            secondScope.Dispose();
            Assert.AreEqual(2, environment.Provider.ReleaseCount);
        }

        /// <summary>
        /// Verifies that active modules cannot silently register conflicting definitions.
        /// </summary>
        [Test]
        public void WindowDefinition_RejectsConflictingActiveRegistration()
        {
            using UITestEnvironment environment = new();
            var firstScope  = environment.UIService.CreateScope();
            var secondScope = environment.UIService.CreateScope();
            firstScope.AddWindow(typeof(UITestWindow),
                                 "UI/TestWindow",
                                 EUILayer.Normal,
                                 EUIWindowLifetime.Module);

            Assert.Throws<InvalidOperationException>(() =>
                secondScope.AddWindow(typeof(UITestWindow),
                                      "UI/ConflictingWindow",
                                      EUILayer.Normal,
                                      EUIWindowLifetime.Module));

            secondScope.Dispose();
            firstScope.Dispose();
        }

        [Test]
        public void WindowSorting_AppendingAChildKeepsLaterWindowsInFront()
        {
            using UITestEnvironment environment = new();
            GameObject overlay = new("Overlay");
            overlay.SetActive(false);
            try
            {
                overlay.AddComponent<UITestView>();
                overlay.AddComponent<SortingOverlay>();
                environment.Provider.AddPrefab("UI/Overlay", overlay);
                using var scope = environment.UIService.CreateScope();
                scope.AddWindow(typeof(UITestWindow), "UI/Base", EUILayer.Normal, EUIWindowLifetime.Module);
                scope.AddWindow(typeof(SortingOverlay), "UI/Overlay", EUILayer.Normal, EUIWindowLifetime.Module);
                var lower = (UITestWindow)environment.UIService.OpenWindow(typeof(UITestWindow));
                var upper = (SortingOverlay)environment.UIService.OpenWindow(typeof(SortingOverlay));
                var baseView = lower.GetComponent<UITestView>();
                var topView = upper.GetComponent<UITestView>();
                var first = AddSortingNode(baseView);
                var last = AddSortingNode(topView);
                environment.UIService.OpenWindow(typeof(SortingOverlay));
                GameObject child = new("Child", typeof(SortingTestView));
                child.transform.SetParent(lower.transform, false);
                var childView = child.GetComponent<SortingTestView>();
                var middle = AddSortingNode(childView);

                baseView.AddSubView(childView);
                Assert.Less(first.sortingOrder, middle.sortingOrder);
                Assert.Less(middle.sortingOrder, last.sortingOrder);
            }
            finally
            {
                Object.DestroyImmediate(overlay);
            }
        }

        private static SpriteRenderer AddSortingNode(UIView view)
        {
            var renderer = view.gameObject.AddComponent<SpriteRenderer>();
            view.SortingNodes = new[] { new UISortingNode { Target = renderer } };
            return renderer;
        }

        [Test]
        public void ScopeDisposal_RemovesWindowEvenIfProviderReleaseFails()
        {
            using UITestEnvironment environment = new();
            using var scope = environment.UIService.CreateScope();
            scope.AddWindow(typeof(UITestWindow), "UI/TestWindow", EUILayer.Normal, EUIWindowLifetime.Module);
            environment.UIService.OpenWindow(typeof(UITestWindow));
            environment.Provider.FailRelease = true;
            Assert.Throws<AggregateException>(scope.Dispose);
            Assert.DoesNotThrow(scope.Dispose);
            Assert.AreEqual(0, environment.Root.Normal.childCount);

            using var replacement = environment.UIService.CreateScope();
            replacement.AddWindow(typeof(UITestWindow), "UI/Changed", EUILayer.Normal, EUIWindowLifetime.Module);
        }

        [Test]
        public void Stop_BlocksRegistrationAndAllowsLateScopeDisposal()
        {
            using UITestEnvironment environment = new();
            using var scope = environment.UIService.CreateScope();
            scope.AddWindow(typeof(UITestWindow), "UI/TestWindow", EUILayer.Normal, EUIWindowLifetime.Module);
            environment.Application.Stop();
            Assert.Throws<ObjectDisposedException>(() => environment.UIService.CreateScope());
            Assert.Throws<ObjectDisposedException>(() =>
                scope.AddWindow(typeof(UITestWindow), "UI/TestWindow", EUILayer.Normal, EUIWindowLifetime.Module));
            Assert.DoesNotThrow(scope.Dispose);
        }

        /// <summary>
        /// Verifies that concurrent asynchronous opens share one provider request and instance.
        /// </summary>
        [Test]
        public void OpenWindowAsync_MergesConcurrentRequests()
        {
            using UITestEnvironment environment = new(true);
            var scope = environment.UIService.CreateScope();
            scope.AddWindow(typeof(UITestWindow),
                            "UI/AsyncWindow",
                            EUILayer.Normal,
                            EUIWindowLifetime.Module);

            var firstTask  = environment.UIService.OpenWindowAsync(typeof(UITestWindow));
            var secondTask = environment.UIService.OpenWindowAsync(typeof(UITestWindow));
            Assert.AreEqual(1, environment.Provider.LoadAsyncCount);

            environment.Provider.CompleteAsync("UI/AsyncWindow");
            var first  = firstTask.GetAwaiter().GetResult();
            var second = secondTask.GetAwaiter().GetResult();

            Assert.AreSame(first, second);
            scope.Dispose();
            Assert.AreEqual(1, environment.Provider.ReleaseCount);
        }

        /// <summary>
        /// Verifies that preprocessed Canvas and Renderer nodes receive consecutive runtime orders.
        /// </summary>
        [Test]
        public void UIView_AppliesPreprocessedSortingOrder()
        {
            GameObject rootObject     = new("SortingView", typeof(RectTransform), typeof(Canvas), typeof(SortingTestView));
            GameObject canvasObject   = new("Canvas", typeof(RectTransform), typeof(Canvas));
            GameObject rendererObject = new("Renderer", typeof(SpriteRenderer));
            canvasObject.transform.SetParent(rootObject.transform, false);
            rendererObject.transform.SetParent(rootObject.transform, false);
            var view     = rootObject.GetComponent<SortingTestView>();
            var canvas   = canvasObject.GetComponent<Canvas>();
            var renderer = rendererObject.GetComponent<SpriteRenderer>();
            view.SortingNodes = new[]
            {
                new UISortingNode { Target = canvas, RelativeOrder = 0, HierarchyDepth = 1 },
                new UISortingNode { Target = renderer, RelativeOrder = 1, HierarchyDepth = 1 }
            };

            var order = 42;
            view.ApplySortingOrder(ref order);

            Assert.IsTrue(canvas.overrideSorting);
            Assert.AreEqual(42, canvas.sortingOrder);
            Assert.AreEqual(43, renderer.sortingOrder);
            Assert.AreEqual(44, order);
            Object.DestroyImmediate(rootObject);
        }

        /// <summary>
        /// Verifies that dynamically appended child views continue the owning view's sorting sequence.
        /// </summary>
        [Test]
        public void UIView_AppendsDynamicChildSortingOrder()
        {
            GameObject rootObject  = new("RootView", typeof(RectTransform), typeof(SortingTestView));
            GameObject rootCanvas  = new("RootCanvas", typeof(RectTransform), typeof(Canvas));
            GameObject childObject = new("ChildView", typeof(RectTransform), typeof(SortingTestView));
            GameObject childCanvas = new("ChildCanvas", typeof(RectTransform), typeof(Canvas));
            rootCanvas.transform.SetParent(rootObject.transform, false);
            childObject.transform.SetParent(rootObject.transform, false);
            childCanvas.transform.SetParent(childObject.transform, false);
            var rootView  = rootObject.GetComponent<SortingTestView>();
            var childView = childObject.GetComponent<SortingTestView>();
            rootView.SortingNodes  = new[] { new UISortingNode { Target = rootCanvas.GetComponent<Canvas>() } };
            childView.SortingNodes = new[] { new UISortingNode { Target = childCanvas.GetComponent<Canvas>() } };

            var order = 100;
            rootView.ApplySortingOrder(ref order);
            rootView.AddSubView(childView);

            Assert.AreEqual(100, rootCanvas.GetComponent<Canvas>().sortingOrder);
            Assert.AreEqual(101, childCanvas.GetComponent<Canvas>().sortingOrder);
            Object.DestroyImmediate(rootObject);
        }

        /// <summary>
        /// Verifies window-owned items use pools while panels retain one instance per window activity.
        /// </summary>
        [Test]
        public void WindowComposition_ReusesItemsAndPanels()
        {
            using UITestEnvironment environment = new();
            GameObject itemPrefab = new("UITestItemPrefab");
            itemPrefab.SetActive(false);
            itemPrefab.AddComponent<UITestItemView>();
            itemPrefab.AddComponent<UITestItem>();
            Assert.IsNotNull(itemPrefab.GetComponent<UITestItem>());
            GameObject panelPrefab = new("UITestPanelPrefab");
            panelPrefab.SetActive(false);
            panelPrefab.AddComponent<UITestPanelView>();
            panelPrefab.AddComponent<UITestPanel>();
            environment.Provider.AddPrefab("UI/TestItem", itemPrefab);
            environment.Provider.AddPrefab("UI/TestPanel", panelPrefab);
            var scope = environment.UIService.CreateScope();
            scope.AddWindow(typeof(UITestWindow), "UI/TestWindow", EUILayer.Normal, EUIWindowLifetime.Module);
            var window = (UITestWindow)environment.UIService.OpenWindow(typeof(UITestWindow));
            window.ConfigureTestComposition();

            var firstItem       = window.CreateTestItem(window.transform);
            var firstItemObject = firstItem.gameObject;
            Assert.IsTrue(window.ReleaseTestItem(ref firstItem));
            var secondItem = window.CreateTestItem(window.transform);
            var firstPanel = window.OpenTestPanel();
            var secondPanel = window.OpenTestPanel();

            Assert.AreSame(firstItemObject, secondItem.gameObject);
            Assert.AreSame(firstPanel, secondPanel);
            Assert.IsTrue(window.CloseTestPanel());
            Assert.IsFalse(firstPanel.gameObject.activeSelf);
            Assert.AreEqual(3, environment.Provider.LoadCount);

            environment.UIService.CloseWindow(typeof(UITestWindow));
            Assert.IsFalse(secondItem.gameObject.activeInHierarchy);
            scope.Dispose();
            Assert.AreEqual(3, environment.Provider.ReleaseCount);
            Object.DestroyImmediate(itemPrefab);
            Object.DestroyImmediate(panelPrefab);
        }

        /// <summary>
        /// Verifies that closing and reopening a window recreates its activity from retained prefabs.
        /// </summary>
        [Test]
        public void WindowComposition_RepeatedOpenCloseReusesPrefabsAndInstances()
        {
            using UITestEnvironment environment = new();
            GameObject itemPrefab = new("UITestItemPrefab");
            itemPrefab.SetActive(false);
            itemPrefab.AddComponent<UITestItemView>();
            itemPrefab.AddComponent<UITestItem>();
            GameObject panelPrefab = new("UITestPanelPrefab");
            panelPrefab.SetActive(false);
            panelPrefab.AddComponent<UITestPanelView>();
            panelPrefab.AddComponent<UITestPanel>();
            environment.Provider.AddPrefab("UI/TestItem", itemPrefab);
            environment.Provider.AddPrefab("UI/TestPanel", panelPrefab);
            var scope = environment.UIService.CreateScope();
            scope.AddWindow(typeof(UITestWindow), "UI/TestWindow", EUILayer.Normal, EUIWindowLifetime.Module);
            var window           = (UITestWindow)environment.UIService.OpenWindow(typeof(UITestWindow));
            window.ConfigureTestComposition();
            var firstItem        = window.CreateTestItem(window.transform);
            var firstItemObject  = firstItem.gameObject;
            var firstPanel       = window.OpenTestPanel();
            var firstPanelObject = firstPanel.gameObject;

            Assert.IsTrue(environment.UIService.CloseWindow(typeof(UITestWindow)));
            Assert.IsFalse(window.CloseTestPanel());
            environment.UIService.OpenWindow(typeof(UITestWindow));
            var secondItem  = window.CreateTestItem(window.transform);
            var secondPanel = window.OpenTestPanel();

            Assert.AreSame(firstItemObject, secondItem.gameObject);
            Assert.AreSame(firstPanelObject, secondPanel.gameObject);
            Assert.AreEqual(3, environment.Provider.LoadCount);
            scope.Dispose();
            Assert.AreEqual(3, environment.Provider.ReleaseCount);
            Object.DestroyImmediate(itemPrefab);
            Object.DestroyImmediate(panelPrefab);
        }

        /// <summary>
        /// Verifies that a panel can use another active panel as its deterministic parent.
        /// </summary>
        [Test]
        public void WindowComposition_NestedPanelUsesConfiguredParent()
        {
            using UITestEnvironment environment = new();
            GameObject panelPrefab = new("UITestPanelPrefab");
            panelPrefab.SetActive(false);
            panelPrefab.AddComponent<UITestPanelView>();
            panelPrefab.AddComponent<UITestPanel>();
            GameObject nestedPrefab = new("UITestNestedPanelPrefab");
            nestedPrefab.SetActive(false);
            nestedPrefab.AddComponent<UITestNestedPanelView>();
            nestedPrefab.AddComponent<UITestNestedPanel>();
            environment.Provider.AddPrefab("UI/TestPanel", panelPrefab);
            environment.Provider.AddPrefab("UI/TestNestedPanel", nestedPrefab);
            var scope = environment.UIService.CreateScope();
            scope.AddWindow(typeof(UITestWindow), "UI/TestWindow", EUILayer.Normal, EUIWindowLifetime.Module);
            var window      = (UITestWindow)environment.UIService.OpenWindow(typeof(UITestWindow));
            window.ConfigureTestComposition();
            var parentPanel = window.OpenTestPanel();
            window.AddTestNestedPanel(parentPanel.transform);
            var nestedPanel = window.OpenTestNestedPanel();

            Assert.AreSame(parentPanel.transform, nestedPanel.transform.parent);
            Assert.IsTrue(window.CloseTestNestedPanel());
            Assert.IsTrue(parentPanel.gameObject.activeSelf);
            scope.Dispose();
            Object.DestroyImmediate(panelPrefab);
            Object.DestroyImmediate(nestedPrefab);
        }

        /// <summary>
        /// Verifies that invalid composition prefabs release their asset references immediately.
        /// </summary>
        [Test]
        public void WindowComposition_MissingComponentsRollBackAssetReferences()
        {
            using UITestEnvironment environment = new();
            GameObject invalidItemPrefab  = new("InvalidItemPrefab");
            GameObject invalidPanelPrefab = new("InvalidPanelPrefab");
            environment.Provider.AddPrefab("UI/TestItem", invalidItemPrefab);
            environment.Provider.AddPrefab("UI/TestPanel", invalidPanelPrefab);
            var scope = environment.UIService.CreateScope();
            scope.AddWindow(typeof(UITestWindow), "UI/TestWindow", EUILayer.Normal, EUIWindowLifetime.Module);
            var window = (UITestWindow)environment.UIService.OpenWindow(typeof(UITestWindow));
            window.ConfigureTestComposition();

            Assert.Throws<InvalidOperationException>(() => window.CreateTestItem(window.transform));
            Assert.Throws<InvalidOperationException>(() => window.OpenTestPanel());
            Assert.AreEqual(2, environment.Provider.ReleaseCount);

            scope.Dispose();
            Assert.AreEqual(3, environment.Provider.ReleaseCount);
            Object.DestroyImmediate(invalidItemPrefab);
            Object.DestroyImmediate(invalidPanelPrefab);
        }

        /// <summary>
        /// Verifies that a failed asynchronous load can be retried without retaining failed state.
        /// </summary>
        [Test]
        public void OpenWindowAsync_LoadFailureCanBeRetried()
        {
            using UITestEnvironment environment = new(true);
            var scope = environment.UIService.CreateScope();
            scope.AddWindow(typeof(UITestWindow), "UI/AsyncWindow", EUILayer.Normal, EUIWindowLifetime.Module);
            var failedTask = environment.UIService.OpenWindowAsync(typeof(UITestWindow));

            environment.Provider.FailAsync("UI/AsyncWindow", new InvalidOperationException("Test load failure."));
            Assert.Throws<InvalidOperationException>(() => failedTask.GetAwaiter().GetResult());

            var retryTask = environment.UIService.OpenWindowAsync(typeof(UITestWindow));
            environment.Provider.CompleteAsync("UI/AsyncWindow");
            Assert.IsInstanceOf<UITestWindow>(retryTask.GetAwaiter().GetResult());
            Assert.AreEqual(2, environment.Provider.LoadAsyncCount);
            scope.Dispose();
            Assert.AreEqual(1, environment.Provider.ReleaseCount);
        }

        /// <summary>
        /// Verifies that releasing the final owner invalidates an in-flight asynchronous open.
        /// </summary>
        [Test]
        public void OpenWindowAsync_FinalOwnerReleaseInvalidatesInFlightLoad()
        {
            using UITestEnvironment environment = new(true);
            var scope = environment.UIService.CreateScope();
            scope.AddWindow(typeof(UITestWindow), "UI/AsyncWindow", EUILayer.Normal, EUIWindowLifetime.Module);
            var openTask = environment.UIService.OpenWindowAsync(typeof(UITestWindow));

            scope.Dispose();
            environment.Provider.CompleteAsync("UI/AsyncWindow");

            Assert.Throws<InvalidOperationException>(() => openTask.GetAwaiter().GetResult());
            Assert.AreEqual(1, environment.Provider.ReleaseCount);
            Assert.IsNull(environment.UIService.GetWindow(typeof(UITestWindow)));
        }
    }

    /// <summary>
    /// Owns one isolated UI application and all Unity objects created for a test.
    /// </summary>
    internal sealed class UITestEnvironment : IDisposable
    {
        // Stores the application under test.
        internal readonly GameApplication Application;

        // Stores the deterministic asset provider.
        internal readonly UIAssetProvider Provider;

        // Stores the UI service under test.
        internal readonly IUIService UIService;

        // Stores the configured UI root.
        internal readonly UIRoot Root;

        // Stores the source window prefab.
        private readonly GameObject mPrefabObject;

        // Stores the UI root GameObject.
        private readonly GameObject mRootObject;

        /// <summary>
        /// Creates and starts one isolated asset and UI application.
        /// </summary>
        internal UITestEnvironment(bool delayAsyncLoads = false)
        {
            mPrefabObject = new("UITestWindowPrefab");
            mPrefabObject.SetActive(false);
            mPrefabObject.AddComponent<UITestView>();
            mPrefabObject.AddComponent<UITestWindow>();

            mRootObject = new("UITestRoot");
            Root        = mRootObject.AddComponent<UIRoot>();
            GameObject normalObject = new("Normal", typeof(RectTransform));
            normalObject.transform.SetParent(mRootObject.transform, false);
            Root.Normal = normalObject.GetComponent<RectTransform>();

            Provider = new(mPrefabObject, delayAsyncLoads);
            GameApplicationBuilder builder = new();
            Application = builder
                .UseAssets(Provider)
                .UsePools()
                .UseUI(Root)
                .Build();
            Application.Start();
            UIService = Application.Services.GetRequired<IUIService>();
        }

        /// <summary>
        /// Stops the application and destroys all source test objects.
        /// </summary>
        public void Dispose()
        {
            Application.Stop();
            Object.DestroyImmediate(mRootObject);
            Object.DestroyImmediate(mPrefabObject);
        }
    }

    /// <summary>
    /// Provides deterministic GameObject assets for UI loading tests.
    /// </summary>
    internal sealed class UIAssetProvider : IAssetProvider
    {
        // Stores the prefab returned for every configured test path.
        private readonly GameObject mPrefab;

        /// <summary>
        /// Stores path-specific prefabs used by composition tests.
        /// </summary>
        private readonly Dictionary<string, GameObject> mPrefabs = new(StringComparer.Ordinal);

        // Stores incomplete asynchronous requests by path.
        private readonly Dictionary<string, TaskCompletionSource<object>> mPendingLoads = new(StringComparer.Ordinal);

        // Indicates whether asynchronous requests wait for explicit completion.
        private readonly bool mDelayAsyncLoads;

        // Gets the number of synchronous provider loads.
        internal int LoadCount { get; private set; }

        // Gets the number of asynchronous provider loads.
        internal int LoadAsyncCount { get; private set; }

        // Gets the number of provider releases.
        internal int ReleaseCount { get; private set; }
        internal bool FailRelease { get; set; }

        /// <summary>
        /// Initializes one provider returning a stable window prefab.
        /// </summary>
        internal UIAssetProvider(GameObject prefab, bool delayAsyncLoads)
        {
            mPrefab          = prefab;
            mDelayAsyncLoads = delayAsyncLoads;
        }

        /// <inheritdoc />
        public object Load(string path, Type assetType)
        {
            LoadCount++;
            return mPrefabs.TryGetValue(path, out var prefab) ? prefab : mPrefab;
        }

        /// <inheritdoc />
        public Task<object> LoadAsync(string path, Type assetType)
        {
            LoadAsyncCount++;
            if (!mDelayAsyncLoads)
                return Task.FromResult((object)GetPrefab(path));

            TaskCompletionSource<object> completion = new();
            mPendingLoads.Add(path, completion);
            return completion.Task;
        }

        /// <inheritdoc />
        public void Release(object asset)
        {
            ReleaseCount++;
            if (FailRelease)
                throw new InvalidOperationException("Test UI release failed.");
        }

        /// <summary>
        /// Completes one delayed provider request.
        /// </summary>
        internal void CompleteAsync(string path)
        {
            var completion = mPendingLoads[path];
            mPendingLoads.Remove(path);
            completion.SetResult(GetPrefab(path));
        }

        /// <summary>
        /// Fails one delayed provider request with the supplied exception.
        /// </summary>
        /// <param name="path">The pending provider path.</param>
        /// <param name="exception">The deterministic load failure.</param>
        internal void FailAsync(string path, Exception exception)
        {
            var completion = mPendingLoads[path];
            mPendingLoads.Remove(path);
            completion.SetException(exception);
        }

        /// <summary>
        /// Registers one path-specific prefab.
        /// </summary>
        /// <param name="path">The provider path.</param>
        /// <param name="prefab">The prefab returned for the path.</param>
        internal void AddPrefab(string path, GameObject prefab)
        {
            mPrefabs.Add(path, prefab);
        }

        /// <summary>
        /// Gets a path-specific prefab or the default window prefab.
        /// </summary>
        /// <param name="path">The requested provider path.</param>
        /// <returns>The configured prefab.</returns>
        private GameObject GetPrefab(string path)
        {
            return mPrefabs.TryGetValue(path, out var prefab) ? prefab : mPrefab;
        }
    }

    /// <summary>
    /// Provides an empty strongly typed view for UI tests.
    /// </summary>
    public sealed class UITestView : UIView
    {
    }

    /// <summary>
    /// Provides a view used to verify preprocessed sorting metadata.
    /// </summary>
    public sealed class SortingTestView : UIView
    {
    }

    public sealed class SortingOverlay : UIWindow<UITestView> { }

    /// <summary>
    /// Provides one concrete cached window for UI tests.
    /// </summary>
    public sealed class UITestWindow : UIWindow<UITestView>
    {
        /// <inheritdoc />
        protected override void OnInitialize()
        {
            ConfigureTestComposition();
        }

        /// <summary>
        /// Registers composition explicitly when EditMode does not invoke MonoBehaviour initialization.
        /// </summary>
        internal void ConfigureTestComposition()
        {
            AddItemTemplate<UITestItem>("UI/TestItem");
            AddPanel<UITestPanel>("UI/TestPanel");
        }

        /// <summary>
        /// Creates one test item.
        /// </summary>
        /// <param name="parent">The item parent.</param>
        /// <returns>The created item.</returns>
        internal UITestItem CreateTestItem(Transform parent)
        {
            return CreateItem<UITestItem>(parent);
        }

        /// <summary>
        /// Releases one test item.
        /// </summary>
        /// <param name="item">The item to release and clear.</param>
        /// <returns>True when the item was released.</returns>
        internal bool ReleaseTestItem(ref UITestItem item)
        {
            return ReleaseItem(ref item);
        }

        /// <summary>
        /// Opens the test panel.
        /// </summary>
        /// <returns>The test panel.</returns>
        internal UITestPanel OpenTestPanel()
        {
            return OpenPanel<UITestPanel>();
        }

        /// <summary>
        /// Closes the test panel.
        /// </summary>
        /// <returns>True when the panel was closed.</returns>
        internal bool CloseTestPanel()
        {
            return ClosePanel<UITestPanel>();
        }

        /// <summary>
        /// Registers one nested panel below the supplied parent.
        /// </summary>
        /// <param name="parent">The parent panel transform.</param>
        internal void AddTestNestedPanel(Transform parent)
        {
            AddPanel<UITestNestedPanel>("UI/TestNestedPanel", parent);
        }

        /// <summary>
        /// Opens the nested test panel.
        /// </summary>
        /// <returns>The nested test panel.</returns>
        internal UITestNestedPanel OpenTestNestedPanel()
        {
            return OpenPanel<UITestNestedPanel>();
        }

        /// <summary>
        /// Closes the nested test panel.
        /// </summary>
        /// <returns>True when the nested panel was closed.</returns>
        internal bool CloseTestNestedPanel()
        {
            return ClosePanel<UITestNestedPanel>();
        }
    }

    /// <summary>
    /// Provides an empty view for a reusable test item.
    /// </summary>
    public sealed class UITestItemView : UIView
    {
    }

    /// <summary>
    /// Provides one concrete reusable test item.
    /// </summary>
    public sealed class UITestItem : UIItem<UITestItemView>
    {
    }

    /// <summary>
    /// Provides an empty view for a test panel.
    /// </summary>
    public sealed class UITestPanelView : UIView
    {
    }

    /// <summary>
    /// Provides one concrete single-instance test panel.
    /// </summary>
    public sealed class UITestPanel : UIPanel<UITestPanelView>
    {
    }

    /// <summary>
    /// Provides an empty view for a nested test panel.
    /// </summary>
    public sealed class UITestNestedPanelView : UIView
    {
    }

    /// <summary>
    /// Provides one concrete nested test panel.
    /// </summary>
    public sealed class UITestNestedPanel : UIPanel<UITestNestedPanelView>
    {
    }

}
