using AfterHours.Models;
using AfterHours.Bootstrap;
using UnityEngine;
using UnityEngine.UI;
using System;

namespace AfterHours.UI
{
    /// <summary>Gives each feature scene a consistent, readable guide instead of an empty canvas.</summary>
    public sealed class AfterHoursFeatureLabController
    {
        private static readonly Color Ink = new Color(0.035f, 0.055f, 0.063f, 1f);
        private static readonly Color Panel = new Color(0.075f, 0.105f, 0.115f, 1f);
        private static readonly Color Card = new Color(0.105f, 0.145f, 0.155f, 1f);
        private static readonly Color Paper = new Color(0.91f, 0.89f, 0.82f, 1f);
        private static readonly Color Muted = new Color(0.56f, 0.68f, 0.68f, 1f);
        private static readonly Color Signal = new Color(0.28f, 0.79f, 0.73f, 1f);

        private readonly string mLabId;
        private string mLocale;
        private GameObject mRoot;
        private Tritone.Unity.TritoneBootstrap mOwner;
        private Text mEcsReadout;
        private int mLastCount = -1;
        private int mLastPercent = -1;
        private float mNextPulseTime;
        private Text mResult;
        private RectTransform mProgress;
        private Image[] mStages;
        private Image[] mTiles;
        private Text mVisualValue;
        private AfterHoursFeatureCatalog.Feature mFeature;
        private readonly Action mRunDemo;
        private readonly Action mResetDemo;

        public AfterHoursFeatureLabController(string labId, Action runDemo = null, Action resetDemo = null)
        {
            mLabId = labId ?? string.Empty;
            mRunDemo = runDemo;
            mResetDemo = resetDemo;
        }

        public void Show(int sortingOrder = 0) => ShowFor(null, sortingOrder);

        internal void ShowFor(Tritone.Unity.TritoneBootstrap owner, int sortingOrder = 0)
        {
            mOwner = owner;
            mLastCount = mLastPercent = -1;
            mLocale = AfterHoursFeatureCatalog.CurrentLocale;
            mFeature = AfterHoursFeatureCatalog.Load().Find(mLabId);
            var canvas = new GameObject("After Hours Feature Lab", typeof(RectTransform), typeof(Canvas),
                                        typeof(CanvasScaler), typeof(GraphicRaycaster));
            mRoot = canvas;
            var guideCanvas = canvas.GetComponent<Canvas>();
            guideCanvas.renderMode   = RenderMode.ScreenSpaceOverlay;
            guideCanvas.sortingOrder = sortingOrder;
            var scaler = canvas.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 800f);
            scaler.matchWidthOrHeight = 0.5f;

            var background = Rect("Background", canvas.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            background.gameObject.AddComponent<Image>().color = Ink;
            var header = Rect("Header", background, new Vector2(0.055f, 0.78f), new Vector2(0.945f, 0.955f), Vector2.zero, Vector2.zero);
            header.gameObject.AddComponent<Image>().color = Panel;
            Text(Rect("Eyebrow", header, new Vector2(0.025f, 0.65f), new Vector2(0.9f, 0.95f), Vector2.zero, Vector2.zero),
                 "TRITONE", 15, Signal, TextAnchor.MiddleLeft, true);
            Text(Rect("Title", header, new Vector2(0.025f, 0.22f), new Vector2(0.9f, 0.70f), Vector2.zero, Vector2.zero),
                 mFeature?.Title(mLocale) ?? mLabId, 32, Paper, TextAnchor.MiddleLeft, true);

            var body = Rect("Guide", background, new Vector2(0.055f, 0.2f), new Vector2(0.945f, 0.75f), Vector2.zero, Vector2.zero);
            body.gameObject.AddComponent<Image>().color = Card;
            var visual = CreateVisual(body);
            float guideEdge = visual ? 0.51f : 0.96f;
            Text(Rect("Purpose", body, new Vector2(0.035f, 0.65f), new Vector2(guideEdge, 0.96f), Vector2.zero, Vector2.zero),
                 mFeature?.Summary(mLocale) ?? mLabId, 18, Paper, TextAnchor.MiddleLeft, true);
            var directions = Text(Rect("Try", body, new Vector2(0.035f, 0.39f), new Vector2(guideEdge, 0.64f), Vector2.zero, Vector2.zero),
                                  Localized("Expected", "预期结果", "期待する結果") + "\n" + mFeature?.Expected(mLocale),
                                  16, Muted, TextAnchor.UpperLeft);
            directions.resizeTextForBestFit = true;
            directions.resizeTextMinSize = 12;
            directions.resizeTextMaxSize = 16;
            Text(Rect("Result Label", body, new Vector2(0.035f, 0.30f), new Vector2(0.96f, 0.38f), Vector2.zero, Vector2.zero),
                 Localized("RESULT", "运行结果", "実行結果"), 13, Signal, TextAnchor.MiddleLeft);
            mResult = Text(Rect("Result", body, new Vector2(0.035f, 0.15f), new Vector2(0.96f, 0.30f), Vector2.zero, Vector2.zero),
                           ReadyText(), 15, Paper, TextAnchor.MiddleLeft, true);
            if (mLabId == "EcsLab")
            {
                mResult.gameObject.SetActive(false);
                AddEcsControls(body);
            }
            else
                AddDemoControls(body);

            var footer = Rect("Footer", background, new Vector2(0.055f, 0.07f), new Vector2(0.945f, 0.16f), Vector2.zero, Vector2.zero);
            footer.gameObject.AddComponent<Image>().color = Panel;
            var buttonRect = Rect("Back To Hub", footer, new Vector2(0.70f, 0.12f), new Vector2(0.985f, 0.88f), Vector2.zero, Vector2.zero);
            var button = buttonRect.gameObject.AddComponent<Image>();
            button.color = Signal;
            var back = buttonRect.gameObject.AddComponent<Button>();
            back.onClick.AddListener(ReturnToHub);
            Text(buttonRect, Localized("BACK TO SAMPLE HUB", "返回示例目录", "サンプル一覧へ戻る"), 14, Ink, TextAnchor.MiddleCenter, true);
            Text(Rect("Help", footer, new Vector2(0.02f, 0.12f), new Vector2(0.68f, 0.88f), Vector2.zero, Vector2.zero),
                 mFeature?.Prerequisite(mLocale) ?? string.Empty,
                 13, Muted, TextAnchor.MiddleLeft);
        }

        public void Tick()
        {
            if (mEcsReadout == null) return;
            AfterHours.Modules.AfterHoursEcsLabWorld.Read(out var count, out var pulse);
            if (count == mLastCount && Time.unscaledTime < mNextPulseTime)
                return;

            mNextPulseTime = Time.unscaledTime + 0.1f;
            SetVisualCount(count);
            mEcsReadout.text = mLocale switch
            {
                "zh-CN" => $"场景 World / {count:00} 个实体 / 系统脉冲 {pulse:0.00}",
                "ja-JP" => $"Scene World / Entity {count:00} / System Pulse {pulse:0.00}",
                _ => $"SCENE WORLD / {count:00} ENTITIES / SYSTEM PULSE {pulse:0.00}"
            };
        }

        public void SetResult(string value)
        {
            if (mResult != null)
                mResult.text = value ?? string.Empty;
        }

        public void SetProgress(float progress)
        {
            if (mProgress != null)
            {
                progress = Mathf.Clamp01(progress);
                if (mProgress.anchorMax.x != progress)
                    mProgress.anchorMax = new Vector2(progress, 1f);
                int percent = Mathf.RoundToInt(progress * 100f);
                if (mLabId != "audio" && percent != mLastPercent)
                {
                    mLastPercent = percent;
                    SetVisualValue($"{percent}%");
                }
            }
        }

        public void SetVisualCount(int count)
        {
            if (mTiles == null || count == mLastCount)
                return;
            mLastCount = count;
            for (int i = 0; i < mTiles.Length; i++)
                mTiles[i].color = i < count ? Signal : Card;
            SetVisualValue(count.ToString());
        }

        public void SetVisualValue(string value)
        {
            if (mVisualValue != null && mVisualValue.text != value)
                mVisualValue.text = value;
        }

        public void ResetResult()
        {
            SetResult(ReadyText());
            SetProgress(0f);
            SetStage(mLabId is "scene-modules-switching" or "module-contexts-scopes" or "settings" ? 0 : -1);
            if (mTiles != null)
                SetVisualCount(0);
            else if (mProgress == null)
                SetVisualValue("—");
        }

        private bool CreateVisual(RectTransform body)
        {
            string[] stages = mLabId switch
            {
                "pooling-ownership" => new[] { Localized("RENT", "租用", "借りる"), Localized("RETURN", "归还", "返却"), Localized("REUSE", "复用", "再利用") },
                "events" => new[] { Localized("PUBLISH", "发布", "発行"), Localized("EVENT", "事件", "イベント"), Localized("RECEIVE", "接收", "受信") },
                "input" => new[] { Localized("INPUT", "输入", "入力"), "INTERACT", Localized("SUBSCRIBER", "订阅者", "購読者") },
                "flows-transitions" => new[] { "READY", "RUNNING" },
                "scene-modules-switching" => new[] { "LOBBY", "ROUND" },
                "module-contexts-scopes" => new[] { Localized("LISTENING", "监听中", "受信中"), Localized("DISPOSED", "已解绑", "解除済み") },
                "main-thread-dispatch" => new[] { Localized("QUEUED", "排队", "待機中"), Localized("EXECUTED", "已执行", "実行済み") },
                "settings" => new[] { "0", "1", "2", "3" },
                "application-composition" => new[] { "UNITY", "TRITONE", "MODULE" },
                "NetworkDesk" => new[] { Localized("SEND", "发送", "送信"), "ACK" },
                "protocol-handshake-reconnect" => new[] { Localized("OFFLINE", "离线", "オフライン"), Localized("CONNECTING", "连接中", "接続中"), Localized("ONLINE", "在线", "オンライン") },
                _ => null
            };
            bool tiles = mLabId is "EcsLab" or "models-state" or "saves" or "diagnostics-logging" or "DataWorkshop";
            bool progress = mLabId is "TimerLab" or "tweens" or "ContentWorkshop" or "audio";
            bool preview = mLabId is "localization" or "resources-provider" or "AddressablesDesk" or "BundleDesk";
            if (stages == null && !tiles && !progress && !preview)
                return false;

            var visual = Rect("Live Visual", body, new Vector2(0.53f, 0.39f), new Vector2(0.96f, 0.95f), Vector2.zero, Vector2.zero);
            visual.gameObject.AddComponent<Image>().color = Ink;
            bool hasGraphic = tiles || progress || stages != null;
            var value = Rect("Visual Value", visual, new Vector2(0.04f, hasGraphic ? 0.38f : 0.08f),
                             new Vector2(0.96f, 0.95f), Vector2.zero, Vector2.zero);
            mVisualValue = Text(value, hasGraphic ? string.Empty : "—", 26, Signal, TextAnchor.MiddleCenter, true);
            mVisualValue.resizeTextForBestFit = true;
            mVisualValue.resizeTextMinSize = 12;
            mVisualValue.resizeTextMaxSize = 26;

            if (stages != null)
            {
                AddStages(visual, stages);
                if (mLabId is "scene-modules-switching" or "module-contexts-scopes")
                    SetStage(0);
            }
            if (tiles)
                AddTiles(visual);
            if (progress)
            {
                var track = Rect("Progress Track", visual, new Vector2(0.08f, 0.14f), new Vector2(0.92f, 0.33f), Vector2.zero, Vector2.zero);
                track.gameObject.AddComponent<Image>().color = Card;
                mProgress = Rect("Progress Fill", track, Vector2.zero, Vector2.up, Vector2.zero, Vector2.zero);
                mProgress.gameObject.AddComponent<Image>().color = Signal;
                SetProgress(0f);
            }
            return true;
        }

        private void AddTiles(RectTransform visual)
        {
            mTiles = new Image[10];
            for (int i = 0; i < mTiles.Length; i++)
            {
                float left = 0.05f + i * 0.09f;
                var tile = Rect($"Unit {i + 1}", visual, new Vector2(left, 0.14f),
                                new Vector2(left + 0.074f, 0.38f), Vector2.zero, Vector2.zero);
                mTiles[i] = tile.gameObject.AddComponent<Image>();
            }
            SetVisualCount(0);
        }

        private void AddStages(RectTransform visual, params string[] labels)
        {
            mStages = new Image[labels.Length];
            for (int i = 0; i < labels.Length; i++)
            {
                float width = 0.92f / labels.Length;
                float left = 0.04f + width * i;
                var cell = Rect(labels[i], visual, new Vector2(left, 0.12f),
                                new Vector2(left + width - 0.015f, 0.39f), Vector2.zero, Vector2.zero);
                mStages[i] = cell.gameObject.AddComponent<Image>();
                var caption = Text(cell, labels[i], 13, Paper, TextAnchor.MiddleCenter, true);
                caption.resizeTextForBestFit = true;
                caption.resizeTextMinSize = 9;
                caption.resizeTextMaxSize = 13;
            }
            SetStage(-1);
        }

        public void SetStage(int index)
        {
            if (mStages == null)
                return;
            for (int i = 0; i < mStages.Length; i++)
                mStages[i].color = i == index ? new Color(0.10f, 0.48f, 0.39f) : Panel;
        }

        private void AddDemoControls(RectTransform body)
        {
            var runRect = Rect("Run Demo", body, new Vector2(0.035f, 0.025f), new Vector2(0.48f, 0.14f), Vector2.zero, Vector2.zero);
            runRect.gameObject.AddComponent<Image>().color = Signal;
            runRect.gameObject.AddComponent<Button>().onClick.AddListener(() => mRunDemo?.Invoke());
            Text(runRect, mFeature?.ActionLabel(mLocale) ?? mLabId, 13, Ink, TextAnchor.MiddleCenter, true);

            var resetRect = Rect("Reset Demo", body, new Vector2(0.52f, 0.025f), new Vector2(0.96f, 0.14f), Vector2.zero, Vector2.zero);
            resetRect.gameObject.AddComponent<Image>().color = Panel;
            resetRect.gameObject.AddComponent<Button>().onClick.AddListener(() => mResetDemo?.Invoke());
            Text(resetRect, Localized("RESET", "重置", "リセット"), 13, Paper, TextAnchor.MiddleCenter, true);
        }

        private void AddEcsControls(RectTransform body)
        {
            var readoutRect = Rect("Entity Readout", body, new Vector2(0.035f, 0.15f), new Vector2(0.96f, 0.30f), Vector2.zero, Vector2.zero);
            mEcsReadout = Text(readoutRect, Localized("SCENE WORLD / STARTING...", "场景 World / 正在启动…", "Scene World / 起動中…"),
                               12, Signal, TextAnchor.MiddleLeft, true);
            ActionButton(body, "Spawn Entity", mFeature?.ActionLabel(mLocale) ?? mLabId,
                         AfterHours.Modules.AfterHoursEcsLabWorld.Spawn,
                         new Vector2(0.47f, 0.025f), new Vector2(0.69f, 0.14f));
            ActionButton(body, "Reset World", Localized("RESET WORLD", "重置 World", "World をリセット"),
                         AfterHours.Modules.AfterHoursEcsLabWorld.Reset,
                         new Vector2(0.72f, 0.025f), new Vector2(0.96f, 0.14f));
        }

        private static void ActionButton(Transform parent, string name, string caption, UnityEngine.Events.UnityAction callback,
                                         Vector2 anchorMin, Vector2 anchorMax)
        {
            var rect = Rect(name, parent, anchorMin, anchorMax, Vector2.zero, Vector2.zero);
            rect.gameObject.AddComponent<Image>().color = Signal;
            rect.gameObject.AddComponent<Button>().onClick.AddListener(callback);
            Text(rect, caption, 12, Ink, TextAnchor.MiddleCenter, true);
        }

        private string ReadyText() => mLabId == "EcsLab"
            ? Localized("SCENE WORLD / READY", "场景 World / 就绪", "Scene World / Ready")
            : Localized("READY / choose the highlighted action.", "就绪 / 点击高亮按钮。", "準備完了 / 強調表示のボタンを押してください。");

        private void ReturnToHub()
        {
            if (!AfterHoursHubBootstrap.TryReturn(mOwner))
            {
                SetResult(Localized("Register the sample scenes from the Tritone / After Hours menu first.",
                                    "请先从 Tritone / After Hours 菜单注册示例场景。",
                                    "先に Tritone / After Hours メニューでサンプルシーンを登録してください。"));
            }
        }

        private static RectTransform Rect(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.offsetMin = offsetMin;
            rect.offsetMax = offsetMax;
            return rect;
        }

        private static Text Text(RectTransform parent, string value, int size, Color color, TextAnchor anchor, bool bold = false)
        {
            var rect = Rect("Text", parent, Vector2.zero, Vector2.one, new Vector2(14f, 8f), new Vector2(-14f, -8f));
            var text = rect.gameObject.AddComponent<Text>();
            text.raycastTarget = false;
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.text = value;
            text.fontSize = size;
            text.color = color;
            text.alignment = anchor;
            text.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            return text;
        }

        private static string Localized(string english, string chinese, string japanese)
        {
            return AfterHoursFeatureCatalog.Localize(english, chinese, japanese);
        }

        public void Dispose()
        {
            if (mRoot != null) UnityEngine.Object.Destroy(mRoot);
            mRoot = null;
            mOwner = null;
            mEcsReadout = null;
        }
    }
}
