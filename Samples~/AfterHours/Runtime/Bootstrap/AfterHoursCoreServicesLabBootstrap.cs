using AfterHours.UI;
using Tritone.Dispatching;
using Tritone.Diagnostics;
using Tritone.Kernel;
using Tritone.Timing;
using Tritone.Unity;
using UnityEngine;
using static AfterHours.Models.AfterHoursFeatureCatalog;

namespace AfterHours.Bootstrap
{
    /// <summary>Demonstrates a Tritone-owned one-shot timer without starting the RPG.</summary>
    public sealed class AfterHoursCoreServicesLabBootstrap : TritoneBootstrap
    {
        private AfterHoursFeatureLabController mController;
        private ITimerScope mTimers;
        private float mStartedAt = -1f;

        protected override void Configure(GameApplicationBuilder builder)
        {
            builder.UseTimers().UseMainThreadDispatcher()
                   .UseRuntimeDiagnostics(ELogLevel.Debug, 64, 0.5d);
        }

        protected override void Awake()
        {
            AfterHoursInputSource.EnsureEventSystem();
            base.Awake();
            mTimers = Application.Services.GetRequired<ITimerService>().CreateScope();
            mController = new AfterHoursFeatureLabController("TimerLab", RunProbe, ResetProbe);
            mController.ShowFor(this);
        }

        private void RunProbe()
        {
            mController.SetResult(Localize("TIMER SCHEDULED / waiting 1 second…",
                                           "计时器已启动，等待 1 秒…", "タイマーを開始しました。1 秒お待ちください…"));
            mStartedAt = Time.unscaledTime;
            mController.SetProgress(0f);
            mTimers.SetTimer(new TimerKey("sample-delay"), 1d,
                () =>
                {
                    mStartedAt = -1f;
                    mController?.SetProgress(1f);
                    mController?.SetResult(Localize("TIMER FIRED / Tritone delivered the scheduled callback.",
                                                    "计时结束，Tritone 已执行回调。", "時間になり、Tritone がコールバックを実行しました。"));
                },
                ETimerTimeMode.Unscaled);
        }

        protected override void Update()
        {
            base.Update();
            if (mStartedAt >= 0f)
                mController?.SetProgress(Time.unscaledTime - mStartedAt);
        }

        private void ResetProbe()
        {
            mTimers?.CancelAllTimers();
            mStartedAt = -1f;
            mController?.ResetResult();
        }

        protected override void OnDestroy()
        {
            mTimers?.Dispose();
            mTimers = null;
            mController?.Dispose();
            mController = null;
            base.OnDestroy();
        }
    }
}
