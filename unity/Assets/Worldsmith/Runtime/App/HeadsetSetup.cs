using UnityEngine;
#if WS_PICO_XR && UNITY_ANDROID && !UNITY_EDITOR
using ByteDance.PICO.XR;
#endif

namespace Worldsmith.App
{
    /// <summary>Camera and passthrough settings the app applies at launch and again on every resume.</summary>
    public static class HeadsetSetup
    {
        /// <summary>
        /// Clip planes for a world on a table, and in a headset a transparent black clear so passthrough
        /// shows behind the paper (the scene builder sets the same; this keeps a hand-made scene right too).
        /// The editor's flat camera keeps its own background.
        /// </summary>
        public static void ConfigureCamera(float nearClip, float farClip)
        {
            var cam = Camera.main;
            if (cam == null) return;
            cam.nearClipPlane = nearClip;
            cam.farClipPlane = Mathf.Max(nearClip + 0.1f, farClip);
            if (UnityEngine.XR.XRSettings.isDeviceActive)
            {
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
            }
        }

#if WS_PICO_XR && UNITY_ANDROID && !UNITY_EDITOR
        private static bool _watchingVst;
#endif

        /// <summary>
        /// Video see-through. The project setting's "Video Seethrough" box only writes the enable_vst flag into
        /// the manifest (PXR_BuildProcessor); the camera feed itself starts when the app sets
        /// PXR_Manager.EnableVideoSeeThrough (checked against PICO-Unity-SDK 6.3.2 at the commit pinned in
        /// Packages/manifest.json). PICO's guidance is to set it in Start and again when the app resumes.
        /// That property only calls the compositor when its value changes, so once it is already on this
        /// tells the compositor again directly, the same call PXR_Manager makes on resume.
        /// <paramref name="why"/> goes into the log line, e.g. "launch" or "resume".
        /// </summary>
        public static void EnsurePassthrough(string why)
        {
#if WS_PICO_XR && UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                if (!_watchingVst)
                {
                    _watchingVst = true;
                    PXR_Manager.VstDisplayStatusChanged += status => Debug.Log($"[Worldsmith] Passthrough display: {status}.");
                }
                if (!PXR_Manager.EnableVideoSeeThrough)
                {
                    PXR_Manager.EnableVideoSeeThrough = true;
                    Debug.Log($"[Worldsmith] Passthrough on ({why}): EnableVideoSeeThrough={PXR_Manager.EnableVideoSeeThrough}.");
                }
                else
                {
                    var result = PXR_Plugin.Boundary.UPxr_SetSeeThroughBackground(true);
                    Debug.Log($"[Worldsmith] Passthrough on again ({why}): EnableVideoSeeThrough=True, compositor returned {result}.");
                }
            }
            catch (System.Exception e) { Debug.LogWarning($"[Worldsmith] Could not turn on passthrough ({why}): {e.Message}"); }
#else
            if (UnityEngine.XR.XRSettings.isDeviceActive)
                Debug.Log($"[Worldsmith] Passthrough ({why}): not available in this build (no PICO XR SDK on Android).");
#endif
        }

        /// <summary>
        /// Asks the headset for a display refresh rate (90 Hz for a smoother world on the table) when it
        /// offers that rate, and logs what it offers and what it runs at. Left at the PICO default (72 Hz)
        /// otherwise. Uses PXR_Plugin.System's refresh-rate calls (checked against PICO-Unity-SDK 6.3.2).
        /// Frame times at 90 Hz have not been measured on a headset yet.
        /// </summary>
        public static void RequestRefreshRate(float hz)
        {
#if WS_PICO_XR && UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                var offered = PXR_Plugin.System.UPxr_GetDisplayFrequenciesAvailable();
                var supported = false;
                foreach (var rate in offered) if (Mathf.Abs(rate - hz) < 0.5f) supported = true;
                var list = string.Join(", ", System.Array.ConvertAll(offered, r => r.ToString("0")));
                if (!supported)
                {
                    Debug.Log($"[Worldsmith] Display: {hz:0} Hz not offered (offers {list}); staying at {PXR_Plugin.System.UPxr_GetSystemDisplayFrequency():0} Hz.");
                    return;
                }
                var result = PXR_Plugin.System.UPxr_SetSystemDisplayFrequency(hz);
                Debug.Log($"[Worldsmith] Display: asked for {hz:0} Hz (offers {list}), result {result}, now {PXR_Plugin.System.UPxr_GetSystemDisplayFrequency():0} Hz.");
            }
            catch (System.Exception e) { Debug.LogWarning($"[Worldsmith] Could not set the display refresh rate: {e.Message}"); }
#endif
        }
    }
}
