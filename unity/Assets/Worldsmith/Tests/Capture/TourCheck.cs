using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Worldsmith.App;

namespace Worldsmith.Tests
{
    /// <summary>
    /// Plays the guided tour in the editor, through the same injected gestures a headset launch with the "tour" extra
    /// uses, and writes what happened to capture/tour.txt. It never fails the run itself, so a tour problem can't mark the
    /// film failed: capture.yml's "Check the guided tour" step reads the file and reports it on its own.
    /// </summary>
    public class TourCheck
    {
        private const float MostSeconds = 240f;

        [UnityTest, Category("Capture"), Timeout(600000)]
        public IEnumerator GuidedTourPlaysThrough()
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "capture"));
            Directory.CreateDirectory(root);
            var report = Path.Combine(root, "tour.txt");
            var lines = new List<string>();
            void Heard(string message, string stack, LogType type)
            {
                if (message.Contains("Guided tour") || type == LogType.Exception) lines.Add($"{type}: {message}");
            }

            Time.captureFramerate = 0; // real time, as on a headset
            Application.logMessageReceived += Heard;
            try
            {
                SceneManager.LoadScene("Worldsmith");
                yield return null;
                yield return null;
                var boot = Object.FindAnyObjectByType<WorldsmithBootstrap>();
                var app = boot != null ? boot.App : null;
                if (app == null)
                {
                    File.WriteAllText(report, "RESULT: FAIL\nThe Worldsmith scene built no app.\n");
                    yield break;
                }
                app.creationWatchdogSeconds = 3600f; // a software renderer is slow; the watchdog counts real time
                var tour = app.GetComponent<WorldsmithTour>() ?? app.gameObject.AddComponent<WorldsmithTour>();
                tour.app = app;

                var started = Time.realtimeSinceStartup;
                while (!tour.Over && Time.realtimeSinceStartup - started < MostSeconds) yield return null;
                var seconds = Time.realtimeSinceStartup - started;

                var ok = tour.Over && !tour.Stopped && tour.Skipped == 0;
                var head = ok ? "RESULT: PASS" : "RESULT: FAIL";
                var why = !tour.Over ? $"not finished after {MostSeconds:0} s"
                    : tour.Stopped ? "stopped as if the player took over (an intent arrived that the tour didn't inject)"
                    : $"{tour.Skipped} moves skipped";
                File.WriteAllText(report, $"{head}\n{(ok ? "Every move took" : why)} in {seconds:0} s; final state {app.Flow.State}.\n"
                                          + string.Join("\n", lines) + "\n");
                Debug.Log($"[TourCheck] {head}: {(ok ? "every move took" : why)} ({seconds:0} s).");
            }
            finally
            {
                Application.logMessageReceived -= Heard;
            }
        }
    }
}
