using System;
using System.Collections.Generic;
using AfterHours.Models;
using static AfterHours.Models.AfterHoursFeatureCatalog;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace AfterHours.UI
{
    /// <summary>Builds a compact, searchable-at-a-glance launcher from the feature catalog.</summary>
    public sealed class AfterHoursHubController : IDisposable
    {
        private static readonly Color Ink = new Color(0.035f, 0.055f, 0.063f, 1f);
        private static readonly Color Panel = new Color(0.075f, 0.105f, 0.115f, 1f);
        private static readonly Color Card = new Color(0.105f, 0.145f, 0.155f, 1f);
        private static readonly Color Paper = new Color(0.91f, 0.89f, 0.82f, 1f);
        private static readonly Color Muted = new Color(0.56f, 0.68f, 0.68f, 1f);
        private static readonly Color Signal = new Color(0.28f, 0.79f, 0.73f, 1f);

        private static float sScrollPosition = 1f;
        private ScrollRect mList;
        private GameObject mRoot;
        private Text mStatus;
        private readonly List<Action<string>> mLanguageBindings = new();
        private string mLocale;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetNavigation() => sScrollPosition = 1f;

        public void Show()
        {
            mLocale = AfterHoursFeatureCatalog.CurrentLocale;
            var catalog = AfterHoursFeatureCatalog.Load();
            var canvasObject = new GameObject("After Hours Sample Hub", typeof(RectTransform), typeof(Canvas),
                                                typeof(CanvasScaler), typeof(GraphicRaycaster));
            mRoot = canvasObject;
            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 800f);
            scaler.matchWidthOrHeight = 0.5f;

            var background = Rect("Background", canvasObject.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            background.gameObject.AddComponent<Image>().color = Ink;

            var header = Rect("Header", background, new Vector2(0.055f, 0.79f), new Vector2(0.945f, 0.955f), Vector2.zero, Vector2.zero);
            header.gameObject.AddComponent<Image>().color = Panel;
            var label = Rect("Label", header, new Vector2(0.025f, 0.73f), new Vector2(0.7f, 0.98f), Vector2.zero, Vector2.zero);
            Text(label, "TRITONE   /   FEATURE PLAYGROUND", 16, Signal, TextAnchor.MiddleLeft);
            AddLanguageOption(header, "English", "en-US", 0.69f);
            AddLanguageOption(header, "简体中文", "zh-CN", 0.79f);
            AddLanguageOption(header, "日本語", "ja-JP", 0.89f);
            var title = Rect("Title", header, new Vector2(0.025f, 0.31f), new Vector2(0.7f, 0.78f), Vector2.zero, Vector2.zero);
            var titleLabel = Text(title, string.Empty, 34, Paper, TextAnchor.MiddleLeft, true);
            var subtitle = Rect("Subtitle", header, new Vector2(0.025f, 0.045f), new Vector2(0.94f, 0.32f), Vector2.zero, Vector2.zero);
            var subtitleLabel = Text(subtitle, string.Empty, 16, Muted, TextAnchor.MiddleLeft);

            var footer = Rect("Footer", background, new Vector2(0.055f, 0.035f), new Vector2(0.945f, 0.09f), Vector2.zero, Vector2.zero);
            footer.gameObject.AddComponent<Image>().color = Panel;
            mStatus = Text(footer, string.Empty, 14, Muted, TextAnchor.MiddleLeft);
            mLanguageBindings.Add(_ =>
            {
                titleLabel.text = Localize("Feature scenes", "独立功能场景", "機能別のシーン");
                subtitleLabel.text = Localize("Open a scene, try its controls and compare the result with the expected behavior.",
                                              "选择场景，按提示操作，对照预期结果。",
                                              "シーンを開き、操作して期待どおりに動くかを確認します。");
                mStatus.text = Localize("Scroll to browse. Returning here keeps your place.", "上下滚动浏览场景。返回目录时会保留当前位置。", "スクロールして選択できます。一覧に戻っても位置は変わりません。");
            });

            var scrollRect = new GameObject("Feature Index", typeof(RectTransform), typeof(Image), typeof(ScrollRect)).GetComponent<ScrollRect>();
            scrollRect.transform.SetParent(background, false);
            SetRect((RectTransform)scrollRect.transform, new Vector2(0.055f, 0.115f), new Vector2(0.945f, 0.765f), Vector2.zero, Vector2.zero);
            scrollRect.GetComponent<Image>().color = new Color(Ink.r, Ink.g, Ink.b, 0f);
            scrollRect.horizontal = false;
            scrollRect.movementType = ScrollRect.MovementType.Clamped;

            var viewport = Rect("Viewport", scrollRect.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            viewport.gameObject.AddComponent<RectMask2D>();
            var content = Rect("Content", viewport, new Vector2(0f, 1f), new Vector2(1f, 1f), Vector2.zero, Vector2.zero);
            content.pivot = new Vector2(0.5f, 1f);
            content.anchoredPosition = Vector2.zero;
            var vertical = content.gameObject.AddComponent<VerticalLayoutGroup>();
            vertical.spacing = 10f;
            vertical.padding = new RectOffset(2, 2, 2, 14);
            vertical.childControlWidth = true;
            vertical.childControlHeight = true;
            vertical.childForceExpandWidth = true;
            vertical.childForceExpandHeight = false;
            var fit = content.gameObject.AddComponent<ContentSizeFitter>();
            fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scrollRect.viewport = viewport;
            scrollRect.content = content;
            Populate(content, catalog.Features);
            RefreshLabels();
            Canvas.ForceUpdateCanvases();
            mList = scrollRect;
            mList.verticalNormalizedPosition = sScrollPosition;
        }

        private void AddLanguageOption(RectTransform header, string label, string locale, float left)
        {
            var option = Rect("Language - " + locale, header, new Vector2(left, 0.65f),
                              new Vector2(left + 0.095f, 0.94f), Vector2.zero, Vector2.zero);
            var image = option.gameObject.AddComponent<Image>();
            option.gameObject.AddComponent<Button>().onClick.AddListener(() => ChangeLanguage(locale));
            var caption = Text(option, label, 15, Paper, TextAnchor.MiddleCenter);
            mLanguageBindings.Add(current =>
            {
                bool selected = current == locale;
                image.color = selected ? Card : Color.clear;
                caption.color = selected ? Signal : Paper;
                caption.fontStyle = selected ? FontStyle.Bold : FontStyle.Normal;
            });
        }

        private void ChangeLanguage(string locale)
        {
            if (mLocale == locale)
                return;

            mLocale = locale;
            SetLocale(locale);
            RefreshLabels();
        }

        private void RefreshLabels()
        {
            foreach (var refresh in mLanguageBindings)
                refresh(mLocale);
        }

        private void Populate(Transform content, IReadOnlyList<AfterHoursFeatureCatalog.Feature> features)
        {
            var groupOrder = new List<string>();
            var groups = new Dictionary<string, List<AfterHoursFeatureCatalog.Feature>>(StringComparer.Ordinal);
            foreach (var feature in features)
            {
                if (!string.IsNullOrWhiteSpace(feature.EditorMenuPath) || string.IsNullOrWhiteSpace(feature.ScenePath))
                    continue;
                if (!groups.TryGetValue(feature.GroupId, out var list))
                {
                    list = new List<AfterHoursFeatureCatalog.Feature>();
                    groups.Add(feature.GroupId, list);
                    groupOrder.Add(feature.GroupId);
                }
                list.Add(feature);
            }

            foreach (var groupId in groupOrder)
            {
                var group = groups[groupId];
                var heading = Rect("Group - " + groupId, content, Vector2.zero, Vector2.one, Vector2.zero, new Vector2(0f, 34f));
                heading.gameObject.AddComponent<LayoutElement>().preferredHeight = 34f;
                var groupLabel = Text(heading, string.Empty, 16, Signal, TextAnchor.MiddleLeft, true);
                var first = group[0];
                mLanguageBindings.Add(locale => groupLabel.text = first.GroupTitle(locale).ToUpperInvariant());
                foreach (var feature in group)
                    CreateCard(content, feature);
            }
        }

        private void CreateCard(Transform parent, AfterHoursFeatureCatalog.Feature feature)
        {
            var card = Rect("Feature - " + feature.Id, parent, Vector2.zero, Vector2.one, Vector2.zero, new Vector2(0f, 92f));
            card.gameObject.AddComponent<Image>().color = Card;
            card.gameObject.AddComponent<LayoutElement>().preferredHeight = 92f;

            var action = card.gameObject.AddComponent<Button>();
            action.transition = Selectable.Transition.ColorTint;
            var colors = action.colors;
            colors.highlightedColor = new Color(0.15f, 0.23f, 0.235f, 1f);
            colors.pressedColor = Signal;
            action.colors = colors;
            action.onClick.AddListener(() => Open(feature));

            var titleRect = Rect("Title", card, new Vector2(0.025f, 0.57f), new Vector2(0.78f, 0.93f), Vector2.zero, Vector2.zero);
            var title = Text(titleRect, string.Empty, 18, Paper, TextAnchor.MiddleLeft, true);
            var summaryRect = Rect("Summary", card, new Vector2(0.027f, 0.25f), new Vector2(0.79f, 0.59f), Vector2.zero, Vector2.zero);
            var summary = Text(summaryRect, string.Empty, 13, Muted, TextAnchor.MiddleLeft);
            var prerequisiteRect = Rect("Prerequisite", card, new Vector2(0.027f, 0.04f), new Vector2(0.78f, 0.26f), Vector2.zero, Vector2.zero);
            var prerequisite = Text(prerequisiteRect, string.Empty, 11, Signal, TextAnchor.MiddleLeft);
            var routeRect = Rect("Route", card, new Vector2(0.80f, 0.1f), new Vector2(0.97f, 0.9f), Vector2.zero, Vector2.zero);
            var route = Text(routeRect, string.Empty, 13, Signal, TextAnchor.MiddleCenter, true);
            var fileName = System.IO.Path.GetFileName(feature.ScenePath);
            mLanguageBindings.Add(locale =>
            {
                title.text = feature.Title(locale);
                summary.text = feature.Summary(locale);
                prerequisite.text = feature.Prerequisite(locale);
                route.text = fileName + "\n" + Localize("OPEN ↗", "打开 ↗", "開く ↗");
            });
        }

        private void Open(AfterHoursFeatureCatalog.Feature feature)
        {
            int sceneIndex = SceneUtility.GetBuildIndexByScenePath(feature.ScenePath);
            if (sceneIndex < 0)
            {
                SetStatus(Localize("Register the scenes with Tritone / After Hours / Open Sample Hub.",
                                   "请运行 Tritone / After Hours / Open Sample Hub 来注册场景。",
                                   "Tritone / After Hours / Open Sample Hub でシーンを登録してください。"));
                return;
            }
            sScrollPosition = Mathf.Clamp01(mList.verticalNormalizedPosition);
            SceneManager.LoadScene(sceneIndex);
        }

        private void SetStatus(string value)
        {
            if (mStatus != null) mStatus.text = value;
            Debug.Log("[After Hours] " + value);
        }

        private static RectTransform Rect(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            SetRect(rect, anchorMin, anchorMax, offsetMin, offsetMax);
            return rect;
        }

        private static void SetRect(RectTransform rect, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
        {
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.offsetMin = offsetMin;
            rect.offsetMax = offsetMax;
        }

        private static Text Text(RectTransform parent, string value, int size, Color color, TextAnchor anchor, bool bold = false)
        {
            var rect = Rect("Text", parent, Vector2.zero, Vector2.one, new Vector2(10f, 2f), new Vector2(-10f, -2f));
            var text = rect.gameObject.AddComponent<Text>();
            text.raycastTarget = false;
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.text = value;
            text.fontSize = size;
            if (size >= 13)
            {
                text.resizeTextForBestFit = true;
                text.resizeTextMinSize = 11;
                text.resizeTextMaxSize = size;
            }
            text.color = color;
            text.alignment = anchor;
            text.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            return text;
        }

        public void Dispose()
        {
            if (mRoot != null) UnityEngine.Object.Destroy(mRoot);
            mRoot = null;
            mList = null;
            mStatus = null;
            mLanguageBindings.Clear();
        }
    }
}
