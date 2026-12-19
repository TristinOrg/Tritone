using System;
using AfterHours.UI;
using Tritone.Assets;
using Tritone.Kernel;
using Tritone.Unity;
using UnityEngine;
using static AfterHours.Models.AfterHoursFeatureCatalog;

namespace AfterHours.Bootstrap
{
    /// <summary>Shared one-action shell for optional provider profiles.</summary>
    public abstract class AfterHoursOptionalProfileBootstrap : TritoneBootstrap
    {
        private AfterHoursFeatureLabController mController;
        private IAssetScope mAssets;

        protected abstract string LabId { get; }
        protected abstract void ConfigureProfile(GameApplicationBuilder builder);

        protected override void Configure(GameApplicationBuilder builder) => ConfigureProfile(builder);

        protected override void Awake()
        {
            AfterHoursInputSource.EnsureEventSystem();
            base.Awake();
            mController = new AfterHoursFeatureLabController(LabId, RunProbe, ResetProbe);
            mController.ShowFor(this);
        }

        protected virtual async void RunProbe()
        {
            if (mAssets != null)
                return;

            var scope = mAssets = Application.Services.GetRequired<IAssetService>().CreateScope();
            try
            {
                var asset = await scope.LoadAsync<TextAsset>("Tables/clues");
                if (mAssets != scope)
                    return;
                if (asset == null)
                    throw new InvalidOperationException("The sample clue asset could not be resolved.");

                int length = asset.text.Length;
                string size = length + Localize(" characters", " 个字符", " 文字");
                SetVisualValue($"{asset.name}\n{size}");
                SetResult($"{Localize("ASSET LOADED", "资源已加载", "アセットを読み込みました")} / {asset.name} / {size}");
            }
            catch (Exception exception)
            {
                if (mAssets != scope)
                    return;
                ReleaseAssets();
                SetResult(Localize("ASSET LOAD FAILED / Check the Unity Console for provider setup errors.",
                                   "资源加载失败，请在 Unity 控制台查看配置错误。", "読み込みに失敗しました。Unity コンソールで設定を確認してください。")
                          + "\n" + exception.Message);
            }
        }

        protected virtual void ResetProbe()
        {
            ReleaseAssets();
            ResetVisual();
        }

        private void ReleaseAssets()
        {
            var scope = mAssets;
            mAssets = null;
            scope?.Dispose();
        }

        protected void SetResult(string value) => mController?.SetResult(value);
        protected void SetVisualValue(string value) => mController?.SetVisualValue(value);
        protected void SetVisualStage(int stage) => mController?.SetStage(stage);
        protected void SetVisualProgress(float progress) => mController?.SetProgress(progress);
        protected void ResetVisual() => mController?.ResetResult();

        protected override void OnDestroy()
        {
            mController?.Dispose();
            mController = null;
            ReleaseAssets();
            base.OnDestroy();
        }
    }
}
