using Tritone.Unity.Input;
using UnityEngine;
using UnityEngine.EventSystems;

namespace AfterHours.Bootstrap
{
    /// <summary>Maps familiar keyboard controls onto Tritone's named input scope.</summary>
    public sealed class AfterHoursInputSource : IInputSource
    {
        /// <summary>Reuses host input or creates a scene-local module for the active backend.</summary>
        internal static void EnsureEventSystem()
        {
            if (Object.FindObjectOfType<EventSystem>() != null)
                return;

#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
            // Input System is optional, so a hard assembly reference would break legacy projects.
            var module = System.Type.GetType("UnityEngine.InputSystem.UI.InputSystemUIInputModule, Unity.InputSystem");
            if (module == null)
            {
                Debug.LogError("The sample needs an Input System UI module or the legacy input manager.");
                return;
            }
#else
            var module = typeof(StandaloneInputModule);
#endif
            new GameObject("After Hours Event System", typeof(EventSystem), module);
        }

        public bool GetButtonDown(string action)
        {
#if ENABLE_LEGACY_INPUT_MANAGER
            switch (action)
            {
                case "Interact": return Input.GetKeyDown(KeyCode.E) || Input.GetKeyDown(KeyCode.Return);
                case "Inspect": return Input.GetKeyDown(KeyCode.Q);
                case "OpenManual": return Input.GetKeyDown(KeyCode.Tab);
                case "BasicStrike": return Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Alpha1);
                case "Pause": return Input.GetKeyDown(KeyCode.Escape);
                default: return false;
            }
#else
            return false;
#endif
        }

        public float GetAxis(string action)
        {
#if ENABLE_LEGACY_INPUT_MANAGER
            if (action != "Horizontal")
                return 0f;
            float value = 0f;
            if (Input.GetKey(KeyCode.LeftArrow) || Input.GetKey(KeyCode.A)) value -= 1f;
            if (Input.GetKey(KeyCode.RightArrow) || Input.GetKey(KeyCode.D)) value += 1f;
            return value;
#else
            return 0f;
#endif
        }
    }
}
