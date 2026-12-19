using System;
using System.IO;
using Tritone.Content;
using Tritone.Kernel;
using Tritone.Unity.ContentUpdates;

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
                SetResult("CHECKING / contacting the optional local content host...");
                var result = await scope.UpdateAsync(progress =>
                {
                    if (scope != mUpdate)
                        return;
                    if (progress.TotalBytes > 0)
                        SetVisualProgress((float)((double)progress.CompletedBytes / progress.TotalBytes));
                    SetResult($"CONTENT UPDATE / {progress.Stage} / {progress.CompletedBytes} / {progress.TotalBytes} bytes");
                });
                if (scope != mUpdate)
                    return;

                SetVisualProgress(1f);
                SetResult($"UPDATE COMPLETE / {result.ActiveManifest?.Version ?? "active content"}");
            }
            catch (Exception exception)
            {
                if (scope == mUpdate)
                    SetResult("UPDATE UNAVAILABLE / Start the optional local content host.\n" + exception.Message);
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
