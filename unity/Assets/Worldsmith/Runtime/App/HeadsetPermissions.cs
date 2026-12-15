using UnityEngine;
#if UNITY_ANDROID && !UNITY_EDITOR
using UnityEngine.Android;
#endif

namespace Worldsmith.App
{
    /// <summary>
    /// The PICO runtime permissions Worldsmith uses: spatial data (reading the room the player scanned) and
    /// eye tracking (gaze). The PICO build step declares both in the manifest when the project settings turn
    /// on scene capture and eye tracking; on the headset the player is still asked once. Both are asked
    /// together at launch, before a world is written, so a system dialog never interrupts the creation
    /// moment. Off Android nothing needs asking and both read as granted.
    /// </summary>
    public static class HeadsetPermissions
    {
        public const string SpatialData = "com.picovr.permission.SPATIAL_DATA";
        public const string EyeTracking = "com.picovr.permission.EYE_TRACKING";

        public enum Answer { NotAsked, Waiting, Granted, Denied }

        // Written by Android's permission callbacks, read on the main thread.
        private static volatile int _spatial, _eyes;

        public static Answer SpatialDataAnswer => (Answer)_spatial;
        public static Answer EyeTrackingAnswer => (Answer)_eyes;

        /// <summary>True when the permission is already granted (always true off Android).</summary>
        public static bool IsGranted(string permission)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            return Permission.HasUserAuthorizedPermission(permission);
#else
            return true;
#endif
        }

        /// <summary>Asks for every permission not yet granted, in one go, and logs each answer.</summary>
        public static void RequestAtLaunch() => Request(SpatialData, EyeTracking);

        /// <summary>Asks for the given permissions that are not granted and not already being asked for.</summary>
        public static void Request(params string[] permissions)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            var ask = new System.Collections.Generic.List<string>();
            foreach (var p in permissions)
            {
                if (IsGranted(p)) { Set(p, Answer.Granted); continue; }
                if (Get(p) == Answer.Waiting) continue;
                Set(p, Answer.Waiting);
                ask.Add(p);
            }
            if (ask.Count == 0) { Debug.Log($"[Worldsmith] Permissions: spatial data {SpatialDataAnswer}, eye tracking {EyeTrackingAnswer}."); return; }
            try
            {
                var callbacks = new PermissionCallbacks();
                callbacks.PermissionGranted += p => { Set(p, Answer.Granted); Debug.Log($"[Worldsmith] Permission granted: {p}"); };
                callbacks.PermissionDenied += p => { Set(p, Answer.Denied); Debug.Log($"[Worldsmith] Permission denied: {p}"); };
                Debug.Log($"[Worldsmith] Asking for permissions: {string.Join(", ", ask)}");
                Permission.RequestUserPermissions(ask.ToArray(), callbacks);
            }
            catch (System.Exception e)
            {
                foreach (var p in ask) Set(p, Answer.Denied);
                Debug.LogWarning($"[Worldsmith] Could not ask for permissions: {e.Message}");
            }
#else
            foreach (var p in permissions) Set(p, Answer.Granted);
#endif
        }

        private static Answer Get(string permission) =>
            permission == SpatialData ? (Answer)_spatial : permission == EyeTracking ? (Answer)_eyes : Answer.NotAsked;

        private static void Set(string permission, Answer answer)
        {
            if (permission == SpatialData) _spatial = (int)answer;
            else if (permission == EyeTracking) _eyes = (int)answer;
        }
    }
}
