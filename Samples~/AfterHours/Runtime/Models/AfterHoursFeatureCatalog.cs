using System;
using System.Collections.Generic;
using UnityEngine;

namespace AfterHours.Models
{
    /// <summary>Localized, data-backed index for every capability demonstrated by After Hours.</summary>
    public sealed class AfterHoursFeatureCatalog
    {
        [Serializable]
        private sealed class Payload { public Feature[] Features; }

        /// <summary>Describes one localized scene or editor workflow.</summary>
        [Serializable]
        public sealed class Feature
        {
            public string Id;
            public string GroupId;
            public string GroupTitleEn;
            public string GroupTitleZh;
            public string GroupTitleJa;
            public string TitleEn;
            public string TitleZh;
            public string TitleJa;
            public string SummaryEn;
            public string SummaryZh;
            public string SummaryJa;
            public string PrerequisiteEn;
            public string PrerequisiteZh;
            public string PrerequisiteJa;
            public string ExpectedEn;
            public string ExpectedZh;
            public string ExpectedJa;
            public string ScenePath;
            public string EditorMenuPath;
            public string ActionEn;
            public string ActionZh;
            public string ActionJa;

            public string GroupTitle(string locale) => Localize(locale, GroupTitleEn, GroupTitleZh, GroupTitleJa);
            public string Title(string locale) => Localize(locale, TitleEn, TitleZh, TitleJa);
            public string Summary(string locale) => Localize(locale, SummaryEn, SummaryZh, SummaryJa);
            public string Prerequisite(string locale) => Localize(locale, PrerequisiteEn, PrerequisiteZh, PrerequisiteJa);
            public string Expected(string locale) => Localize(locale, ExpectedEn, ExpectedZh, ExpectedJa);
            public string ActionLabel(string locale) => Localize(locale, ActionEn, ActionZh, ActionJa);
        }

        private static AfterHoursFeatureCatalog sRuntimeCatalog;
        private readonly Dictionary<string, Feature> mIndex = new(StringComparer.Ordinal);

        private AfterHoursFeatureCatalog(Feature[] features)
        {
            Features = Array.AsReadOnly(features);
            foreach (var feature in features)
            {
                mIndex.Add(feature.Id, feature);
                if (!string.IsNullOrEmpty(feature.ScenePath))
                    mIndex.TryAdd(System.IO.Path.GetFileNameWithoutExtension(feature.ScenePath), feature);
            }
        }

        public IReadOnlyList<Feature> Features { get; }

        public Feature Find(string id)
        {
            return id != null && mIndex.TryGetValue(id, out var feature) ? feature : null;
        }

        public static AfterHoursFeatureCatalog Load()
        {
            if (Application.isPlaying && sRuntimeCatalog != null)
                return sRuntimeCatalog;

            var asset = Resources.Load<TextAsset>("FeatureIndex/feature-index");
            if (asset == null)
            {
                Debug.LogError("After Hours Feature Index is missing. Re-import the After Hours sample.");
                return new AfterHoursFeatureCatalog(Array.Empty<Feature>());
            }

            var payload = JsonUtility.FromJson<Payload>(asset.text);
            var catalog = new AfterHoursFeatureCatalog(payload?.Features ?? Array.Empty<Feature>());
            if (Application.isPlaying)
                sRuntimeCatalog = catalog;
            return catalog;
        }

        public static string CurrentLocale { get; private set; } = "en-US";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetSession()
        {
            sRuntimeCatalog = null;
            CurrentLocale = "en-US";
        }

        public static void SetLocale(string locale) => CurrentLocale = locale;

        /// <summary>Uses the Hub language for action results and controls in every lab.</summary>
        public static string Localize(string english, string chinese, string japanese)
        {
            return Localize(CurrentLocale, english, chinese, japanese);
        }

        private static string Localize(string locale, string english, string chinese, string japanese)
        {
            if (locale == "zh-CN" && !string.IsNullOrEmpty(chinese)) return chinese;
            if (locale == "ja-JP" && !string.IsNullOrEmpty(japanese)) return japanese;
            return english ?? string.Empty;
        }
    }
}
