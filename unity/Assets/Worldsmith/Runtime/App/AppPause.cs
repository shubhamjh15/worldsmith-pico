using UnityEngine;

namespace Worldsmith.App
{
    /// <summary>
    /// Headset off, the system menu up or a system dialog in front: the village holds still and asks the
    /// relay nothing (a village turn still waiting is dropped). On resume, and when focus comes back from the
    /// system menu, passthrough and the camera are set again. WorldsmithApp adds this next to itself.
    /// </summary>
    public sealed class AppPause : MonoBehaviour
    {
        public WorldsmithApp app;

        private bool _paused;
        private bool _unfocused;

        private void OnApplicationPause(bool paused)
        {
            _paused = paused;
            Apply();
            if (!paused && app != null) app.Resumed();
        }

        private void OnApplicationFocus(bool focused)
        {
            // The PICO system menu takes focus without pausing the app. The editor's game view loses focus
            // whenever the inspector is clicked, so there focus changes nothing.
            if (Application.isEditor) return;
            var wasUnfocused = _unfocused;
            _unfocused = !focused;
            Apply();
            // Back from the system menu: see-through and the camera are set again, as after a pause.
            if (focused && wasUnfocused && !_paused && app != null) app.Resumed();
        }

        private void Apply()
        {
            if (app != null && app.director != null) app.director.Paused = _paused || _unfocused;
        }
    }
}
