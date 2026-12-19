using System;
using System.Collections;
using System.Threading.Tasks;
using NUnit.Framework;
using Tritone.Assets;
using Tritone.Kernel;
using Tritone.UI;
using Tritone.Unity.Assets;
using Tritone.Unity.Pooling;
using Tritone.Unity.UI;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Tritone.PlayMode.Tests
{
    public sealed class WindowCompositionTests
    {
        [UnityTest]
        public IEnumerator ActivePrefab_CanSpawnItemsOnFirstEnable()
        {
            GameObject templates = new("Templates");
            templates.SetActive(false);
            GameObject root = new("Root", typeof(RectTransform), typeof(UIRoot));
            try
            {
                var uiRoot = root.GetComponent<UIRoot>();
                uiRoot.Normal = root.GetComponent<RectTransform>();
                var window = CreateTemplate<CompositionWindow>(templates.transform);
                var item = CreateTemplate<CompositionItem>(templates.transform);
                using var app = new GameApplicationBuilder()
                    .UseAssets(new PrefabProvider(window, item))
                    .UsePools()
                    .UseUI(uiRoot)
                    .Build();
                app.Start();
                var ui = app.Services.GetRequired<IUIService>();
                using var scope = ui.CreateScope();
                scope.AddWindow(typeof(CompositionWindow), "Window", EUILayer.Normal, EUIWindowLifetime.Module);
                var opened = (CompositionWindow)ui.OpenWindow(typeof(CompositionWindow));
                Assert.IsTrue(opened.Item && opened.Item.gameObject.activeInHierarchy);
                Assert.IsTrue(window.activeSelf);

                var first = opened.Item;
                Assert.IsTrue(ui.CloseWindow(typeof(CompositionWindow)));
                Assert.IsFalse(first.gameObject.activeSelf);
                ui.OpenWindow(typeof(CompositionWindow));
                Assert.AreSame(first, opened.Item);
                Assert.IsTrue(opened.Item.gameObject.activeInHierarchy);
            }
            finally
            {
                Object.Destroy(root);
                Object.Destroy(templates);
            }
            yield return null;
        }

        private static GameObject CreateTemplate<T>(Transform parent) where T : Component
        {
            GameObject template = new(typeof(T).Name);
            template.transform.SetParent(parent, false);
            template.AddComponent<CompositionView>();
            template.AddComponent<T>();
            return template;
        }

        private sealed class PrefabProvider : IAssetProvider
        {
            private readonly GameObject mWindow;
            private readonly GameObject mItem;

            internal PrefabProvider(GameObject window, GameObject item)
            {
                mWindow = window;
                mItem   = item;
            }

            public object Load(string path, Type assetType) => path == "Window" ? mWindow : mItem;
            public Task<object> LoadAsync(string path, Type assetType) => Task.FromResult(Load(path, assetType));
            public void Release(object asset) { }
        }
    }

    public sealed class CompositionWindow : UIWindow<CompositionView>
    {
        internal CompositionItem Item { get; private set; }

        protected override void OnInitialize() => AddItemTemplate<CompositionItem>("Item");
        protected override void OnOpen() => Item = CreateItem<CompositionItem>(transform);
    }

    public sealed class CompositionItem : UIItem<CompositionView> { }
    public sealed class CompositionView : UIView { }
}
