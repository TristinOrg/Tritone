using System;
using System.Threading;
using System.Threading.Tasks;
using Catalog = AfterHours.Models.AfterHoursFeatureCatalog;
using AfterHours.UI;
using Tritone.Audio;
using Tritone.Diagnostics;
using Tritone.Dispatching;
using Tritone.Events;
using Tritone.Flows;
using Tritone.Kernel;
using Tritone.Models;
using Tritone.Tweening;
using Tritone.Unity;
using Tritone.Unity.Assets;
using Tritone.Unity.Audio;
using Tritone.Unity.Input;
using Tritone.Unity.Localization;
using Tritone.Unity.Pooling;
using Tritone.Unity.Saves;
using Tritone.Unity.Settings;
using Tritone.Unity.Tables;
using UnityEngine;

namespace AfterHours.Bootstrap
{
    /// <summary>Starts the feature selected by this scene and hosts its interactive guide.</summary>
    public sealed class AfterHoursFocusedLabBootstrap : TritoneBootstrap
    {
        [SerializeField] private string mFeatureId;

        private AfterHoursFeatureLabController mController;
        private FocusedLabModule mDemo;
        private bool mBusy;
        private float[] mAudioSamples;

        public string FeatureId => mFeatureId;

        protected override void Configure(GameApplicationBuilder builder)
        {
            SampleInputSource input = mFeatureId == "input" ? new SampleInputSource() : null;
            switch (mFeatureId)
            {
                case "diagnostics-logging":
                    builder.UseRuntimeDiagnostics(ELogLevel.Debug, 32);
                    break;
                case "main-thread-dispatch":
                    builder.UseMainThreadDispatcher();
                    break;
                case "flows-transitions":
                    builder.AddFlow<ReadyFlow>().AddFlow<RunningFlow>();
                    break;
                case "models-state":
                    builder.AddApplicationModel<CounterModel>();
                    break;
                case "scene-modules-switching":
                    builder.AddSceneModule<LobbyModule>().AddSceneModule<RoundModule>()
                           .UseInitialSceneModule<LobbyModule>();
                    break;
                case "tweens":
                    builder.UseTweens();
                    break;
                case "pooling-ownership":
                    builder.UsePools();
                    break;
                case "resources-provider":
                    builder.UseAssets();
                    break;
                case "input":
                    builder.UseInput(input);
                    break;
                case "audio":
                    builder.UseAssets().UseAudio();
                    break;
                case "saves":
                    builder.UseSaves();
                    break;
                case "settings":
                    builder.UseSaves().UseSettings("tritone-sample-settings");
                    break;
                case "localization":
                    builder.UseAssets().UseTables()
                           .UseLocalization("en-US", language => $"Localization/{language}");
                    break;
            }

            mDemo = new FocusedLabModule(mFeatureId, ShowResult, ShowProgress, ShowStage, ShowCount, ShowValue, input);
            builder.AddModule(mDemo);
        }

        protected override void Awake()
        {
            AfterHoursInputSource.EnsureEventSystem();

            base.Awake();
            mController = new AfterHoursFeatureLabController(mFeatureId, RunDemo, ResetDemo);
            mController.ShowFor(this);
            if (mFeatureId == "audio")
                mAudioSamples = new float[256];
        }

        protected override void Update()
        {
            base.Update();
            if (mAudioSamples == null)
                return;

            AudioListener.GetOutputData(mAudioSamples, 0);
            float peak = 0f;
            foreach (float sample in mAudioSamples)
                peak = Mathf.Max(peak, Mathf.Abs(sample));
            mController?.SetProgress(peak);
        }

        private async void RunDemo()
        {
            if (mBusy)
                return;
            mBusy = true;
            try
            {
                await mDemo.RunAsync();
            }
            catch (Exception exception)
            {
                ShowResult(Format("Run failed. {0}", "运行失败。{0}", "実行できませんでした。{0}", exception.Message));
            }
            finally
            {
                mBusy = false;
            }
        }

        private async void ResetDemo()
        {
            if (mBusy)
                return;
            mBusy = true;
            try
            {
                await mDemo.ResetAsync();
                mController?.ResetResult();
            }
            catch (Exception exception)
            {
                ShowResult(Format("Reset failed. {0}", "重置失败。{0}", "リセットできませんでした。{0}", exception.Message));
            }
            finally
            {
                mBusy = false;
            }
        }

        private static string Format(string english, string chinese, string japanese, object value)
        {
            return string.Format(Catalog.Localize(english, chinese, japanese), value);
        }

        private void ShowResult(string result) => mController?.SetResult(result);
        private void ShowProgress(float progress) => mController?.SetProgress(progress);
        private void ShowStage(int stage) => mController?.SetStage(stage);
        private void ShowCount(int count) => mController?.SetVisualCount(count);
        private void ShowValue(string value) => mController?.SetVisualValue(value);

        protected override void OnDestroy()
        {
            mController?.Dispose();
            mController = null;
            base.OnDestroy();
        }

        /// <summary>Owns the API calls and state exercised by a focused demo.</summary>
        private sealed class FocusedLabModule : ModuleBase
        {
            private const string SaveSlot = "tritone-sample-counter";
            private const string SettingKey = "sample-level";

            private readonly string mFeature;
            private readonly Action<string> mReport;
            private readonly Action<float> mProgress;
            private readonly Action<int> mStage;
            private readonly Action<int> mVisualCount;
            private readonly Action<string> mVisualValue;
            private readonly SampleInputSource mInput;
            private readonly Event<int> mSignal = new();
            private ModuleScope mListenerScope;
            private TweenHandle mTween;
            private DispatchHandle mDispatch;
            private int mCount;
            private bool mAlternate;
            private AudioHandle mSound;
            private PooledMarker mRented;
            private PooledMarker mReturned;

            internal FocusedLabModule(string feature, Action<string> report, Action<float> progress,
                                      Action<int> stage, Action<int> visualCount, Action<string> visualValue,
                                      SampleInputSource input)
            {
                mFeature     = feature;
                mReport      = report;
                mProgress    = progress;
                mStage       = stage;
                mVisualCount = visualCount;
                mVisualValue = visualValue;
                mInput       = input;
            }

            protected override void OnStart()
            {
                if (mFeature == "events")
                    BindEvent(mSignal, value => ReportArrival(Format("Listener received signal #{0}.",
                        "监听器收到信号 #{0}。", "シグナル #{0} を受信しました。", value)));
                if (mFeature == "input")
                    BindInput("Interact", () => ReportArrival(Format("Interact received #{0}.",
                        "收到 Interact 输入 #{0}。", "Interact 入力 #{0} を受信しました。", ++mCount)));
                if (mFeature == "module-contexts-scopes")
                    AttachListener();
            }

            private void ReportArrival(string result)
            {
                mStage(2);
                mVisualValue($"#{mCount}");
                mReport(result);
            }

            private void AttachListener()
            {
                mListenerScope = new ModuleScope();
                mListenerScope.Own(mSignal.Bind(value =>
                {
                    mVisualValue($"#{value}");
                    mReport(Format("Listener received signal #{0}. Click again to dispose its scope.",
                                   "监听器收到信号 #{0}。再次点击会释放作用域。", "シグナル #{0} を受信しました。次の操作でスコープを解放します。", value));
                }));
            }

            private void PublishScopedSignal()
            {
                if (mCount == 1)
                {
                    mListenerScope.Dispose();
                    mListenerScope = null;
                    mStage(1);
                    mVisualValue(Catalog.Localize("0 listeners", "0 个监听器", "リスナー 0 件"));
                }

                mSignal.Publish(++mCount);
                if (mListenerScope == null)
                    mReport(Format("Signal #{0} had no listener. Reset to listen again.",
                                   "信号 #{0} 没有监听器。重置后可重新接收。", "シグナル #{0} のリスナーはありません。リセットで再登録します。", mCount));
            }

            internal async Task RunAsync()
            {
                switch (mFeature)
                {
                    case "application-composition":
                        var application = Context.Services.GetRequired<GameApplication>();
                        mStage(2);
                        mVisualValue(application.State.ToString());
                        mReport($"{application.State}  ·  " + Format("Module action #{0}", "模块操作 #{0}", "モジュール操作 #{0}", ++mCount));
                        break;
                    case "module-contexts-scopes":
                        PublishScopedSignal();
                        break;
                    case "flows-transitions":
                        mAlternate = !mAlternate;
                        if (mAlternate)
                            await SwitchFlowAsync<RunningFlow>();
                        else
                            await SwitchFlowAsync<ReadyFlow>();
                        mStage(mAlternate ? 1 : 0);
                        mVisualValue(mAlternate ? "Running" : "Ready");
                        mReport(mAlternate
                            ? Catalog.Localize("Active flow: Running.", "当前流程为 Running。", "Running に切り替えました。")
                            : Catalog.Localize("Running exited. Ready is active.", "Running 已退出，当前流程为 Ready。", "Running を終了し、Ready に戻りました。"));
                        break;
                    case "models-state":
                        var model = GetModel<CounterModel>();
                        mVisualCount(++model.Count);
                        mReport(Format("Shared model count: {0}.", "共享模型计数为 {0}。", "共有モデルのカウントは {0} です。", model.Count));
                        break;
                    case "diagnostics-logging":
                        var diagnostics = Context.Services.GetRequired<IRuntimeDiagnosticsService>();
                        Logger.Info($"Sample diagnostic event #{++mCount}");
                        mVisualCount(diagnostics.Logs.Count);
                        mReport(string.Format(Catalog.Localize("Event #{0} · {1} buffered logs · Frame {2}",
                            "事件 #{0} · 缓存日志 {1} 条 · 采样帧 {2}", "イベント #{0} · 保存ログ {1} 件 · フレーム {2}"),
                            mCount, diagnostics.Logs.Count, diagnostics.Snapshot.FrameIndex));
                        break;
                    case "main-thread-dispatch":
                        if (IsMainThreadDispatchPending(mDispatch))
                            break;
                        mReport(Catalog.Localize("Queued for the next frame.", "已排队，将在下一帧执行。", "次のフレームで実行します。"));
                        mStage(0);
                        mDispatch = PostToMainThread(() =>
                        {
                            mStage(1);
                            mVisualValue(Format("Thread {0}", "线程 {0}", "スレッド {0}", Environment.CurrentManagedThreadId));
                            mReport(Format("Callback #{0} ran on the Unity thread.", "回调 #{0} 在 Unity 主线程执行。",
                                           "Unity のメインスレッドでコールバック #{0} を実行しました。", ++mCount));
                        });
                        break;
                    case "events":
                        mSignal.Publish(++mCount);
                        break;
                    case "tweens":
                        CancelTween(mTween);
                        mProgress(0f);
                        mReport(Catalog.Localize("Tween running…", "补间进行中…", "補間中…"));
                        mTween = Tween(0f, 1f, 1.25, mProgress, completed: () =>
                            mReport(Catalog.Localize("Tween completed at 100%.", "补间完成，进度 100%。", "補間が 100% に達しました。")));
                        break;
                    case "scene-modules-switching":
                        mAlternate = !mAlternate;
                        if (mAlternate)
                            SwitchModule<RoundModule>();
                        else
                            SwitchModule<LobbyModule>();
                        mStage(mAlternate ? 1 : 0);
                        mVisualValue(mAlternate ? "Round" : "Lobby");
                        mReport(mAlternate
                            ? Catalog.Localize("Lobby stopped → Round started.", "Lobby 已停止，Round 已启动。", "Lobby を終了し、Round を開始しました。")
                            : Catalog.Localize("Round stopped → Lobby started.", "Round 已停止，Lobby 已启动。", "Round を終了し、Lobby を開始しました。"));
                        break;
                    case "input":
                        mInput.PressInteract();
                        break;
                    case "audio":
                        if (mCount > 0)
                            StopSound(mSound);
                        mSound = PlaySound("Audio/TritoneSampleChime");
                        mVisualValue(Catalog.Localize("CHIME", "提示音", "チャイム"));
                        mReport(Format("Playing chime #{0}.", "正在播放提示音 #{0}。", "チャイム #{0} を再生しています。", ++mCount));
                        break;
                    case "saves":
                        TryLoadSave<CounterSave>(SaveSlot, out var save);
                        save ??= new CounterSave();
                        save.Count++;
                        Save(SaveSlot, save);
                        int savedCount = LoadSave<CounterSave>(SaveSlot).Count;
                        mVisualCount(savedCount);
                        mReport(Format("Saved and reloaded counter: {0}.", "保存后读回的计数为 {0}。",
                                       "保存後に読み込んだ値は {0} です。", savedCount));
                        break;
                    case "settings":
                        int level = Settings.GetInt(SettingKey);
                        Settings.SetInt(SettingKey, (level + 1) % 4);
                        int current = Settings.GetInt(SettingKey);
                        mStage(current);
                        mVisualValue(Format("Level {0}", "等级 {0}", "レベル {0}", current));
                        mReport(Catalog.Localize("Stored value", "已保存的数值", "保存値") + $"  {level} → {current}");
                        break;
                    case "localization":
                        mAlternate = !mAlternate;
                        await SetLanguageAsync(mAlternate ? "ja-JP" : "en-US");
                        string localized = Localize("office.open");
                        mVisualValue(localized);
                        mReport($"office.open  ·  {(mAlternate ? "ja-JP" : "en-US")}\n{localized}");
                        break;
                    case "pooling-ownership":
                        AdvancePoolDemo();
                        break;
                    case "resources-provider":
                        var asset = await LoadAssetAsync<TextAsset>("Tables/clues");
                        if (asset == null)
                            throw new InvalidOperationException("The clue text asset could not be loaded.");
                        var size = asset.text.Length;
                        mVisualValue($"{asset.name}\n{size}" + Catalog.Localize(" characters", " 个字符", " 文字"));
                        ReleaseAsset(asset);
                        mReport(Catalog.Localize("Resources loaded Tables/clues and released its reference.",
                            "已从 Resources 加载 Tables/clues 并释放引用。", "Resources から Tables/clues を読み込み、参照を解放しました。"));
                        break;
                    default:
                        throw new InvalidOperationException($"Unknown feature: {mFeature}");
                }
            }

            private void AdvancePoolDemo()
            {
                if (mRented != null)
                {
                    mReturned = mRented;
                    Return(ref mRented);
                    mStage(1);
                    mVisualValue(Catalog.Localize("IN POOL", "池中", "プール内"));
                    mReport(Catalog.Localize("Returned. Click again to compare instances.",
                        "已归还。再次点击可比较实例。", "返却しました。再度押すとインスタンスを比較できます。"));
                    return;
                }

                mRented = Rent<PooledMarker>();
                if (mReturned == null)
                {
                    mStage(0);
                    mVisualValue(Catalog.Localize("RENTED", "已租用", "使用中"));
                    mReport(Catalog.Localize("Object rented. Click again to return it.", "已租用，再次点击可归还。", "借りました。もう一度押すと返却します。"));
                    return;
                }

                mStage(2);
                bool reused = ReferenceEquals(mReturned, mRented);
                mVisualValue(reused ? Catalog.Localize("REUSED", "已复用", "再利用") : Catalog.Localize("NEW INSTANCE", "新实例", "新規"));
                mReport(Format("Same object instance: {0}.", "是否为同一实例？{0}", "同じインスタンスかどうかを確認しました。{0}", reused));
            }

            internal async Task ResetAsync()
            {
                switch (mFeature)
                {
                    case "module-contexts-scopes":
                        mListenerScope?.Dispose();
                        AttachListener();
                        break;
                    case "flows-transitions": ExitFlow(); break;
                    case "models-state": ResetModel<CounterModel>(); break;
                    case "main-thread-dispatch": CancelMainThreadDispatch(mDispatch); break;
                    case "input": mInput.Reset(); break;
                    case "tweens": CancelTween(mTween); break;
                    case "pooling-ownership":
                        if (mRented != null)
                            Return(ref mRented);
                        mReturned = null;
                        break;
                    case "scene-modules-switching": SwitchModule<LobbyModule>(); break;
                    case "audio": if (mCount > 0) StopSound(mSound); break;
                    case "saves": DeleteSave(SaveSlot); break;
                    case "settings": Settings.SetInt(SettingKey, 0); break;
                    case "localization": await SetLanguageAsync("en-US"); break;
                }

                mCount = 0;
                mAlternate = false;
            }

            protected override void OnStop() => mListenerScope?.Dispose();
        }

        /// <summary>Maps the scene's button and optional keyboard input to one Tritone action.</summary>
        private sealed class SampleInputSource : IInputSource
        {
            private bool mInteractPressed;

            internal void Reset() => mInteractPressed = false;
            internal void PressInteract() => mInteractPressed = true;

            public bool GetButtonDown(string action)
            {
                if (action != "Interact")
                    return false;

                bool pressed = mInteractPressed;
                mInteractPressed = false;
#if ENABLE_LEGACY_INPUT_MANAGER
                return pressed || Input.GetKeyDown(KeyCode.E);
#else
                return pressed;
#endif
            }

            public float GetAxis(string action) => 0f;
        }

        /// <summary>Stores shared state that Tritone can reset independently of the UI.</summary>
        private sealed class CounterModel : IModel
        {
            internal int Count;
            public void Initialize() => Reset();
            public void Reset() => Count = 0;
            public void Dispose() { }
        }

        /// <summary>Provides the ready state in the flow transition demo.</summary>
        private class ReadyFlow : IFlow
        {
            public Task EnterAsync(CancellationToken cancellationToken) => Task.CompletedTask;
            public void Update(in FrameTime time) { }
            public void Exit() { }
            public void Dispose() { }
        }

        /// <summary>Provides the running state in the flow transition demo.</summary>
        private sealed class RunningFlow : ReadyFlow { }

        /// <summary>Represents the initial scene module in the switching demo.</summary>
        private sealed class LobbyModule : ModuleBase { }

        /// <summary>Represents the second scene module in the switching demo.</summary>
        private sealed class RoundModule : ModuleBase { }

        /// <summary>Provides a reference type to rent and return in the pooling demo.</summary>
        private sealed class PooledMarker { }

        /// <summary>Stores one value in the sample's isolated save slot.</summary>
        [Serializable]
        private sealed class CounterSave
        {
            public int Count;
        }
    }
}
