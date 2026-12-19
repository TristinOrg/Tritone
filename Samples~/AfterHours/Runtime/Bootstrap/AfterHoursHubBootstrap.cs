using AfterHours.UI;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace AfterHours.Bootstrap
{
    /// <summary>Owns the standalone launcher; feature scenes start their own isolated profiles.</summary>
    public sealed class AfterHoursHubBootstrap : MonoBehaviour
    {
        private AfterHoursHubController mController;

        internal const string ScenePath = "Assets/AfterHours/Scenes/SampleHub.unity";

        internal static bool TryReturn(Tritone.Unity.TritoneBootstrap owner)
        {
            var index = SceneUtility.GetBuildIndexByScenePath(ScenePath);
            if (index < 0)
                return false;
            if (owner != null)
                Destroy(owner.gameObject);
            SceneManager.LoadScene(index);
            return true;
        }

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
