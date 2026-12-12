using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;
using Worldsmith.Core;

namespace Worldsmith.World
{
    /// <summary>
    /// Loads the bundled Showcase worlds from StreamingAssets/Showcase. On Android, StreamingAssets live inside
    /// the APK, so they are read through UnityWebRequest rather than File IO.
    /// These worlds let judges run the full experience with no keys or network.
    /// </summary>
    public static class ShowcaseLibrary
    {
        public static readonly string[] Files = { "ember-cove.json", "glass-reef.json", "dune-lanterns.json" };

        public static IEnumerator LoadAll(Action<List<WorldSpec>> onLoaded)
        {
            var worlds = new List<WorldSpec>();
            foreach (var file in Files)
            {
                var path = Path.Combine(Application.streamingAssetsPath, "Showcase", file);
                if (!path.Contains("://")) path = "file://" + path;
                using (var req = UnityWebRequest.Get(path))
                {
                    yield return req.SendWebRequest();
                    if (req.result != UnityWebRequest.Result.Success)
                    {
                        Debug.LogWarning($"[Worldsmith] Showcase world {file} missing: {req.error}");
                        continue;
                    }
                    WorldSpec world = null;
                    try { world = JsonUtility.FromJson<WorldSpec>(req.downloadHandler.text); }
                    catch (Exception e) { Debug.LogWarning($"[Worldsmith] Showcase world {file} unreadable: {e.Message}"); }
                    if (world != null) worlds.Add(world);
                }
            }
            onLoaded?.Invoke(worlds);
        }
    }
}
