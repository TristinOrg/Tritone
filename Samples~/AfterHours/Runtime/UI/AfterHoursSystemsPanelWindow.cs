using System;
using AfterHours.Generated.UI;
using Tritone.Unity.UI;
using UnityEngine.UI;
using static AfterHours.Models.AfterHoursFeatureCatalog;

namespace AfterHours.UI
{
    /// <summary>A Tritone-managed popup backed by a generator-authored typed prefab view.</summary>
    public sealed class AfterHoursSystemsPanelWindow : UIWindow<SystemsPanelView>
    {
        public event Action Closed;

        protected override void OnBindEvents()
        {
            BindButton(mView.CloseButton, Close);
        }

        protected override void OnOpen()
        {
            mView.BodyText.text = Localize(
                "TRITONE POPUP\n\nThis window renders above the guide on the Popup layer.\n\nClick CLOSE to exercise the generated button binding.",
                "TRITONE 弹窗\n\n窗口位于 Popup 层，显示在操作指南上方。\n\n点击「关闭」，测试自动生成的按钮绑定。",
                "TRITONE ポップアップ\n\nガイドの上にある Popup レイヤーに表示しています。\n\n「閉じる」で自動生成されたボタンの動作を確認できます。");
            var label = mView.CloseButton.GetComponentInChildren<Text>();
            if (label != null)
                label.text = Localize("CLOSE", "关闭", "閉じる");
        }

        protected override void OnClose() => Closed?.Invoke();
    }
}
