using AfterHours.Generated.Tables;
using AfterHours.UI;
using Tritone.Kernel;
using Tritone.Tables;
using Tritone.Unity;
using Tritone.Unity.Assets;
using Tritone.Unity.Tables;
using static AfterHours.Models.AfterHoursFeatureCatalog;

namespace AfterHours.Bootstrap
{
    /// <summary>Loads a typed table through Tritone without starting the RPG.</summary>
    public sealed class AfterHoursDataWorkshopBootstrap : TritoneBootstrap
    {
        private AfterHoursFeatureLabController mController;

        protected override void Configure(GameApplicationBuilder builder) => builder.UseAssets().UseTables();

        protected override void Awake()
        {
            AfterHoursInputSource.EnsureEventSystem();
            base.Awake();
            mController = new AfterHoursFeatureLabController("DataWorkshop", LoadTable, ResetResult);
            mController.ShowFor(this);
        }

        private void LoadTable()
        {
            using (var tables = Application.Services.GetRequired<ITableService>().CreateScope())
            {
                var clues = tables.Load<string, ClueRow>(ClueTable.Path);
                var first = clues.Count > 0 ? clues.GetAt(0) : null;
                mController.SetVisualCount(clues.Count);
                string value = first == null
                    ? Localize("TABLE LOADED / 0 rows / no sample row found.", "数据表已加载，表中没有数据。", "テーブルを読み込みました。データはありません。")
                    : string.Format(Localize("TABLE LOADED / {0} rows\nFIRST ROW / {1} — {2}",
                                             "已加载 {0} 行数据\n第一行 / {1} — {2}",
                                             "{0} 行を読み込みました\n先頭行 / {1} — {2}"), clues.Count, first.Id, first.Title);
                mController.SetResult(value);
            }
        }

        private void ResetResult() => mController?.ResetResult();

        protected override void OnDestroy()
        {
            mController?.Dispose();
            mController = null;
            base.OnDestroy();
        }
    }
}
