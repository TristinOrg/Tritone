using System;
using System.IO;
using Tritone.Content;
using Tritone.Kernel;
using Tritone.Unity.ContentUpdates;
using static AfterHours.Models.AfterHoursFeatureCatalog;

namespace AfterHours.Bootstrap
{
    /// <summary>Optional Resources profile with transactional content updates enabled.</summary>
    public sealed class AfterHoursContentBootstrap : AfterHoursOptionalProfileBootstrap
    {
        private IContentUpdateScope mUpdate;

        protected override string LabId => "ContentWorkshop";

        protected override void ConfigureProfile(GameApplicationBuilder builder)
        {
            string contentRoot = Path.Combine(UnityEngine.Application.persistentDataPath, "AfterHoursContent");
            var options = new ContentUpdateOptions(
                "http://127.0.0.1:27832/manifest.json", "http://127.0.0.1:27832/", contentRoot,
                "manifest.json", retryCount: 1, requestTimeoutSeconds: 5);
            builder.UseContentAssets(options);
        }

        protected override async void RunProbe()
        {
            if (mUpdate != null)
                return;

            var scope = mUpdate = Application.Services.GetRequired<IContentUpdateService>().CreateScope();
            try
            {
                ResetVisual();
                SetResult(Localize("CHECKING / contacting the optional local content host...",
                                   "正在连接本地内容服务…", "ローカルコンテンツサーバーに接続中…"));
                var result = await scope.UpdateAsync(progress =>
                {
                    if (scope != mUpdate)
                        return;
                    if (progress.TotalBytes > 0)
                        SetVisualProgress((float)((double)progress.CompletedBytes / progress.TotalBytes));
                    SetResult($"{Localize("CONTENT UPDATE", "更新内容", "コンテンツ更新")} / {progress.Stage} / " +
                              $"{progress.CompletedBytes} / {progress.TotalBytes}{Localize(" bytes", " 字节", " バイト")}");
                });
                if (scope != mUpdate)
                    return;

                SetVisualProgress(1f);
                SetResult(Localize("UPDATE COMPLETE / ", "更新完成，当前版本 / ", "更新完了、バージョン / ") + result.ActiveManifest?.Version);
            }
            catch (Exception exception)
            {
                if (scope == mUpdate)
                    SetResult(Localize("UPDATE UNAVAILABLE / Start the optional local content host.",
                                       "无法更新，请启动本地内容服务。", "更新できません。ローカルコンテンツサーバーを起動してください。")
                              + "\n" + exception.Message);
            }
            finally
            {
                if (scope == mUpdate)
                    ReleaseUpdate();
            }
        }

        private void ReleaseUpdate()
        {
            var scope = mUpdate;
            mUpdate = null;
            scope?.Dispose();
        }

        protected override void ResetProbe()
        {
            ReleaseUpdate();
            ResetVisual();
        }

        protected override void OnDestroy()
        {
            ReleaseUpdate();
            base.OnDestroy();
        }
    }
}
