using UnityEngine;

namespace Worldsmith.Net
{
    /// <summary>
    /// Where the Worldsmith Relay lives. The client key is a shared secret that only stops casual abuse;
    /// the real API keys stay on the relay and never ship in the APK.
    /// Leave baseUrl empty to run in Showcase mode only.
    /// </summary>
    [CreateAssetMenu(menuName = "Worldsmith/Relay Settings", fileName = "RelaySettings")]
    public sealed class RelaySettings : ScriptableObject
    {
        public string baseUrl = "";
        public string clientKey = "";
        [Min(1f)] public float worldTimeoutSeconds = 45f;
        [Min(1f)] public float tickTimeoutSeconds = 15f;

        public bool IsConfigured => !string.IsNullOrWhiteSpace(baseUrl);
    }
}
