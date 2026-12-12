using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;
using Worldsmith.Core;
using Worldsmith.Core.Net;

namespace Worldsmith.Net
{
    /// <summary>
    /// Talks to the Worldsmith Relay. Every call reports failure through onError instead of throwing,
    /// so the experience can fall back to Showcase content and never breaks live.
    /// </summary>
    public sealed class RelayClient
    {
        [Serializable] private class WorldRequest { public string seed; }
        [Serializable] private class WorldResponse { public WorldSpec world; public string[] issues; }
        [Serializable] private class TickEnvelope { public List<VillagerIntent> intents; public string chronicle; public string[] issues; }

        private readonly RelaySettings _settings;

        public RelayClient(RelaySettings settings)
        {
            _settings = settings;
        }

        public bool IsAvailable => _settings != null && _settings.IsConfigured;

        public IEnumerator CreateWorld(string seed, Action<WorldSpec> onWorld, Action<string> onError)
        {
            var body = JsonUtility.ToJson(new WorldRequest { seed = seed });
            string text = null;
            string error = null;
            yield return Post("/v1/world", body, _settings.worldTimeoutSeconds, t => text = t, e => error = e);
            if (error != null) { onError?.Invoke(error); yield break; }

            WorldResponse parsed = null;
            try { parsed = JsonUtility.FromJson<WorldResponse>(text); }
            catch (Exception e) { error = "Could not read the world: " + e.Message; }
            if (error == null && (parsed == null || parsed.world == null || parsed.world.villagers == null || parsed.world.villagers.Count == 0))
                error = "The world came back empty.";
            if (error != null) { onError?.Invoke(error); yield break; }

            if (parsed.issues != null && parsed.issues.Length > 0)
                Debug.Log($"[Worldsmith] Relay repaired the world: {string.Join("; ", parsed.issues)}");
            onWorld?.Invoke(parsed.world);
        }

        public IEnumerator Tick(VillageSimulation sim, IList<string> recentEvents, Action<TickResponse> onTick, Action<string> onError)
        {
            var body = TickRequestJson.Build(sim, recentEvents);
            string text = null;
            string error = null;
            yield return Post("/v1/tick", body, _settings.tickTimeoutSeconds, t => text = t, e => error = e);
            if (error != null) { onError?.Invoke(error); yield break; }

            TickEnvelope parsed = null;
            try { parsed = JsonUtility.FromJson<TickEnvelope>(text); }
            catch (Exception e) { error = "Could not read the village turn: " + e.Message; }
            if (error == null && parsed == null) error = "The village turn came back empty.";
            if (error != null) { onError?.Invoke(error); yield break; }

            onTick?.Invoke(new TickResponse
            {
                intents = parsed.intents ?? new List<VillagerIntent>(),
                chronicle = parsed.chronicle,
            });
        }

        private IEnumerator Post(string path, string json, float timeoutSeconds, Action<string> onText, Action<string> onError)
        {
            if (!IsAvailable) { onError("Relay not configured."); yield break; }

            var url = _settings.baseUrl.TrimEnd('/') + path;
            using (var req = new UnityWebRequest(url, UnityWebRequest.kHttpVerbPOST))
            {
                req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));
                req.downloadHandler = new DownloadHandlerBuffer();
                req.SetRequestHeader("content-type", "application/json");
                req.SetRequestHeader("x-worldsmith-key", _settings.clientKey ?? "");
                req.timeout = Mathf.CeilToInt(timeoutSeconds);

                yield return req.SendWebRequest();

                if (req.result != UnityWebRequest.Result.Success)
                {
                    onError(req.responseCode == 429
                        ? "The world is busy. Try again in a moment."
                        : $"Relay error {req.responseCode}: {req.error}");
                    yield break;
                }
                onText(req.downloadHandler.text);
            }
        }
    }
}
