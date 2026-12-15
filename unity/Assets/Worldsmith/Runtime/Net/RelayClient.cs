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
    /// so the experience can fall back to Showcase content and never breaks live. After a run of failures
    /// it stays offline for a while (a circuit breaker), so a dead network costs one timeout, not one per turn.
    /// </summary>
    public sealed class RelayClient
    {
        [Serializable] private class WorldRequest { public string seed; }
        [Serializable] private class WorldResponse { public WorldSpec world; public string[] issues; }
        [Serializable] private class TickEnvelope { public List<VillagerIntent> intents; public string chronicle; public string[] issues; }

        /// <summary>A village turn that takes longer than this (seconds) is dropped and the offline brain decides.</summary>
        public const float TickTimeoutSeconds = 6f;
        /// <summary>Consecutive failures that open the breaker.</summary>
        public const int FailuresToTrip = 3;
        /// <summary>Seconds the relay is left alone once the breaker opens.</summary>
        public const float OfflineSeconds = 60f;

        private readonly RelaySettings _settings;
        private readonly List<UnityWebRequest> _inFlight = new List<UnityWebRequest>();
        // Village turns aborted by a pause while their coroutine still runs: aborted but not yet disposed, so
        // the waiting coroutine wakes up normally and releases them itself (see Post's finally).
        private readonly List<UnityWebRequest> _aborted = new List<UnityWebRequest>();
        private int _failures;
        private float _offlineUntil = float.NegativeInfinity;

        public RelayClient(RelaySettings settings)
        {
            _settings = settings;
        }

        /// <summary>A relay address is set at all.</summary>
        public bool IsConfigured => _settings != null && _settings.IsConfigured;

        /// <summary>The breaker opened after repeated failures and has not yet cooled down.</summary>
        public bool IsResting => Time.realtimeSinceStartup < _offlineUntil;

        /// <summary>Worth calling now: configured and not resting after repeated failures.</summary>
        public bool IsAvailable => IsConfigured && !IsResting;

        private const string WorldPath = "/v1/world";
        private const string TickPath = "/v1/tick";

        /// <summary>
        /// Aborts and releases every request still waiting, e.g. when the world is cleared or the app closes.
        /// The callers stop the coroutines that were waiting first, so nothing resumes on a disposed request.
        /// </summary>
        public void Cancel()
        {
            CancelWhere(null, dispose: true);
            foreach (var req in _aborted.ToArray()) Release(req);
            _aborted.Clear();
        }

        /// <summary>
        /// Aborts only village turns still waiting (e.g. when the app pauses). A world being written is left
        /// alone: dropping it would quietly open a Showcase world instead of the one the player wrote.
        /// The request is aborted but not disposed: its coroutine keeps running, so it must wake up (an aborted
        /// request completes), report "Cancelled." and release the request itself.
        /// </summary>
        public void CancelTicks() => CancelWhere(TickPath, dispose: false);

        private void CancelWhere(string pathSuffix, bool dispose)
        {
            if (_inFlight.Count == 0) return;
            // Copy first: a coroutine resuming later must find its request gone from _inFlight.
            var pending = _inFlight.ToArray();
            foreach (var req in pending)
            {
                if (pathSuffix != null && (req.url == null || !req.url.EndsWith(pathSuffix, StringComparison.Ordinal))) continue;
                _inFlight.Remove(req);
                if (dispose) { Release(req); continue; }
                _aborted.Add(req);
                try { req.Abort(); }
                catch (Exception e) { Debug.LogWarning($"[Worldsmith] Could not cancel a relay request: {e.Message}"); }
            }
        }

        private static void Release(UnityWebRequest req)
        {
            try { req.Abort(); req.Dispose(); }
            catch (Exception e) { Debug.LogWarning($"[Worldsmith] Could not cancel a relay request: {e.Message}"); }
        }

        public IEnumerator CreateWorld(string seed, Action<WorldSpec> onWorld, Action<string> onError)
        {
            if (!IsAvailable) { onError?.Invoke(IsConfigured ? "The relay is resting after repeated failures." : "Relay not configured."); yield break; }
            var body = JsonUtility.ToJson(new WorldRequest { seed = seed });
            string text = null;
            string error = null;
            yield return Post(WorldPath, body, _settings.worldTimeoutSeconds, t => text = t, e => error = e);
            if (error != null) { onError?.Invoke(error); yield break; }

            WorldResponse parsed = null;
            try { parsed = JsonUtility.FromJson<WorldResponse>(text); }
            catch (Exception e) { error = "Could not read the world: " + e.Message; }
            if (error == null && (parsed == null || parsed.world == null || parsed.world.villagers == null || parsed.world.villagers.Count == 0))
                error = "The world came back empty.";
            if (error != null) { Failed(); onError?.Invoke(error); yield break; }

            if (parsed.issues != null && parsed.issues.Length > 0)
                Debug.Log($"[Worldsmith] Relay repaired the world: {string.Join("; ", parsed.issues)}");
            onWorld?.Invoke(parsed.world);
        }

        public IEnumerator Tick(VillageSimulation sim, IList<string> recentEvents, Action<TickResponse> onTick, Action<string> onError)
        {
            if (!IsAvailable) { onError?.Invoke(IsConfigured ? "The relay is resting after repeated failures." : "Relay not configured."); yield break; }
            if (sim == null) { onError?.Invoke("No village to send."); yield break; }
            var body = TickRequestJson.Build(sim, recentEvents);
            string text = null;
            string error = null;
            yield return Post(TickPath, body, Mathf.Min(_settings.tickTimeoutSeconds, TickTimeoutSeconds), t => text = t, e => error = e);
            if (error != null) { onError?.Invoke(error); yield break; }

            TickEnvelope parsed = null;
            try { parsed = JsonUtility.FromJson<TickEnvelope>(text); }
            catch (Exception e) { error = "Could not read the village turn: " + e.Message; }
            if (error == null && parsed == null) error = "The village turn came back empty.";
            if (error != null) { Failed(); onError?.Invoke(error); yield break; }

            onTick?.Invoke(new TickResponse
            {
                intents = parsed.intents ?? new List<VillagerIntent>(),
                chronicle = parsed.chronicle,
            });
        }

        private IEnumerator Post(string path, string json, float timeoutSeconds, Action<string> onText, Action<string> onError)
        {
            if (!IsConfigured) { onError("Relay not configured."); yield break; }

            var url = _settings.baseUrl.TrimEnd('/') + path;
            var req = new UnityWebRequest(url, UnityWebRequest.kHttpVerbPOST);
            _inFlight.Add(req);
            try
            {
                req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json ?? ""));
                req.downloadHandler = new DownloadHandlerBuffer();
                req.SetRequestHeader("content-type", "application/json");
                req.SetRequestHeader("x-worldsmith-key", _settings.clientKey ?? "");
                req.timeout = Mathf.Max(1, Mathf.CeilToInt(timeoutSeconds));

                yield return req.SendWebRequest();

                // CancelTicks() aborted it: report quietly, it is not the relay's fault.
                if (!_inFlight.Contains(req)) { onError("Cancelled."); yield break; }

                if (req.result != UnityWebRequest.Result.Success)
                {
                    Failed();
                    onError(req.responseCode == 429
                        ? "The world is busy. Try again in a moment."
                        : $"Relay error {req.responseCode}: {req.error}");
                    yield break;
                }
                _failures = 0;
                onText(req.downloadHandler.text);
            }
            finally
            {
                // Runs when this iterator finishes, including on every yield break above. Unity does NOT run it when
                // the coroutine is stopped (StopAllCoroutines never disposes the iterator), so a stopped request is
                // released by Cancel() instead, which WorldDirector.StopWork calls; such a request is gone from
                // both lists already, so it is never disposed twice. A request CancelTicks() aborted is released here.
                if (_inFlight.Remove(req) | _aborted.Remove(req)) req.Dispose(); // | not ||: leave neither list holding it
            }
        }

        private void Failed()
        {
            _failures++;
            if (_failures < FailuresToTrip) return;
            _failures = 0;
            _offlineUntil = Time.realtimeSinceStartup + OfflineSeconds;
            Debug.Log($"[Worldsmith] Relay failed {FailuresToTrip} times in a row; staying offline for {OfflineSeconds:0} s.");
        }
    }
}
