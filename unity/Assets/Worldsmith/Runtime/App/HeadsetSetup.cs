using UnityEngine;
#if WS_PICO_XR && WS_PXR_EXTRAS && UNITY_ANDROID && !UNITY_EDITOR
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

        /// <summary>
        /// Video see-through. The project setting turns it on at launch; PICO's guidance is to turn it on
        /// again when the app resumes. PXR_Manager.EnableVideoSeeThrough could not be checked against the SDK
        /// sources here, so the call compiles only when the project defines WS_PXR_EXTRAS.
        /// </summary>
        public static void EnsurePassthrough()
        {
#if WS_PICO_XR && WS_PXR_EXTRAS && UNITY_ANDROID && !UNITY_EDITOR
            try { PXR_Manager.EnableVideoSeeThrough = true; }
            catch (System.Exception e) { Debug.LogWarning($"[Worldsmith] Could not turn on passthrough: {e.Message}"); }
#endif
        }
    }
}
