using System;
using System.Threading;
using System.Threading.Tasks;
using AfterHours.Models;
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
                ShowResult($"Could not run the demonstration.\n{exception.Message}");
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
                ShowResult($"Could not reset the demonstration.\n{exception.Message}");
            }
            finally
            {
                mBusy = false;
            }
        }

        private static string Format(string english, string chinese, string japanese, object value)
        {
            return string.Format(AfterHoursFeatureCatalog.Localize(english, chinese, japanese), value);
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
                    BindEvent(mSignal, value => ReportArrival($"Listener received signal #{value}."));
                if (mFeature == "input")
                    BindInput("Interact", () => ReportArrival($"Interact received #{++mCount}. Tritone dispatched the named input action."));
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
                    mVisualValue(AfterHoursFeatureCatalog.Localize("0 listeners", "0 个监听器", "リスナー 0 件"));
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
                        mReport($"Unity bootstrap → GameApplication → {GetType().Name}\nApplication state: {application.State} · Module action #{++mCount}");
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
                        mReport(mAlternate ? "Active flow: Running. Click again to enter Ready." : "Active flow: Ready. Running has exited.");
                        break;
                    case "models-state":
                        var model = GetModel<CounterModel>();
                        mVisualCount(++model.Count);
                        mReport($"Shared model count: {model.Count}. The module reads and updates the same application-owned instance.");
                        break;
                    case "diagnostics-logging":
                        var diagnostics = Context.Services.GetRequired<IRuntimeDiagnosticsService>();
                        Logger.Info($"Sample diagnostic event #{++mCount}");
                        mVisualCount(diagnostics.Logs.Count);
                        mReport($"Recorded event #{mCount} · Buffered logs: {diagnostics.Logs.Count}\nSampled frame: {diagnostics.Snapshot.FrameIndex}");
                        break;
                    case "main-thread-dispatch":
                        if (IsMainThreadDispatchPending(mDispatch))
                            break;
                        mReport("Callback queued. Waiting for Tritone's next update.");
                        mStage(0);
                        mDispatch = PostToMainThread(() =>
                        {
                            mStage(1);
                            mVisualValue($"Thread {Environment.CurrentManagedThreadId}");
                            mReport($"Callback #{++mCount} ran on Unity thread {Environment.CurrentManagedThreadId}.");
                        });
                        break;
                    case "events":
                        mSignal.Publish(++mCount);
                        break;
                    case "tweens":
                        CancelTween(mTween);
                        mTween = Tween(0f, 1f, 1.25, value =>
                        {
                            mProgress(value);
                            mReport($"Tritone interpolated the value to {value:P0}.");
                        });
                        break;
                    case "scene-modules-switching":
                        mAlternate = !mAlternate;
                        if (mAlternate)
                            SwitchModule<RoundModule>();
                        else
                            SwitchModule<LobbyModule>();
                        mStage(mAlternate ? 1 : 0);
                        mVisualValue(mAlternate ? "Round" : "Lobby");
                        mReport(mAlternate ? "Lobby stopped → Round started." : "Round stopped → Lobby started.");
                        break;
                    case "input":
                        mInput.PressInteract();
                        break;
                    case "audio":
                        if (mCount > 0)
                            StopSound(mSound);
                        mSound = PlaySound("Audio/TritoneSampleChime");
                        mVisualValue("♪  CHIME");
                        mReport($"Playing chime #{++mCount} through Tritone's sound channel.");
                        break;
                    case "saves":
                        TryLoadSave<CounterSave>(SaveSlot, out var save);
                        save ??= new CounterSave();
                        save.Count++;
                        Save(SaveSlot, save);
                        int savedCount = LoadSave<CounterSave>(SaveSlot).Count;
                        mVisualCount(savedCount);
                        mReport($"Saved and reloaded counter: {savedCount}. Re-enter this scene to continue counting.");
                        break;
                    case "settings":
                        int level = Settings.GetInt(SettingKey);
                        Settings.SetInt(SettingKey, (level + 1) % 4);
                        int current = Settings.GetInt(SettingKey);
                        mStage(current);
                        mVisualValue($"Level {current}");
                        mReport($"Stored sample setting: {level} → {current}. Values cycle from 0 to 3.");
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
                        mVisualValue($"{asset.name}\n{size} characters");
                        ReleaseAsset(asset);
                        mReport($"Resources loaded {size} characters from Tables/clues. The scope released its reference.");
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
                    mVisualValue("IN POOL");
                    mReport("Returned to the pool. Click again to rent and compare the instance.");
                    return;
                }

                mRented = Rent<PooledMarker>();
                if (mReturned == null)
                {
                    mStage(0);
                    mVisualValue("RENTED");
                    mReport("Object rented. Click again to return it.");
                    return;
                }

                mStage(2);
                bool reused = ReferenceEquals(mReturned, mRented);
                mVisualValue(reused ? "REUSED" : "NEW INSTANCE");
                mReport($"Rented again. Same object instance: {reused}.");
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
