using AfterHours.UI;
using UnityEngine;
using UnityEngine.UI;

namespace AfterHours.Bootstrap
{
    /// <summary>Owns the standalone launcher; feature scenes start their own isolated profiles.</summary>
    public sealed class AfterHoursHubBootstrap : MonoBehaviour
    {
        private AfterHoursHubController mController;

        private void Awake()
        {
            AfterHoursInputSource.EnsureEventSystem();
            mController = new AfterHoursHubController();
            mController.Show();
        }

        private void OnDestroy()
        {
            mController?.Dispose();
            mController = null;
        }
    }
}
