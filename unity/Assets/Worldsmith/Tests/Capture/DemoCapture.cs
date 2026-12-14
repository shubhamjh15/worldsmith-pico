using System;
using System.Collections;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Worldsmith.App;
using Worldsmith.World;

namespace Worldsmith.Tests
{
    /// <summary>
    /// Films the real app, not a mock-up: loads the Worldsmith scene in play mode, runs the same demo a
    /// judge would (open the atlas, pick a Showcase seed, watch the island fold up, rain, sun, night, the
    /// chronicle) and writes every frame from a slow camera move to disk, plus 4K stills at the key moments.
    /// Time is locked to 30 frames a second, so the footage is smooth however slow the machine renders.
    /// What it can't show is passthrough: the island sits on a plain dark table instead of a real room,
    /// and every frame is labelled an in-engine render where it is used.
    ///
    /// Run it from the Test Runner (PlayMode, category Capture) or in CI with .github/workflows/capture.yml.
    /// Frames go to capture/frames, stills to capture/stills, both next to the unity folder.
    /// </summary>
    public sealed class DemoCapture
    {
        private const int Fps = 30;
        private const int FrameW = 2560, FrameH = 1440;   // downscaled to 1080p by ffmpeg, which smooths every edge
        private const int StillW = 3840, StillH = 2160;
        private const string Seed = "A fishing village built on the slopes of a sleeping volcano";

        private Camera _cam;
        private RenderTexture _frameRt, _stillRt;
        private Texture2D _frameTex, _stillTex;
        private string _frames, _stills;
        private int _frame;
        private Transform _anchor;

        [UnityTest, Category("Capture"), Timeout(3600000)]
        public IEnumerator FilmTheDemo()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                Assert.Ignore("No graphics device (the editor ran with -nographics), so there is nothing to film.");

            var root = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "capture"));
            _frames = Path.Combine(root, "frames");
            _stills = Path.Combine(root, "stills");
            Directory.CreateDirectory(_frames);
            Directory.CreateDirectory(_stills);

            Time.captureFramerate = Fps;
            SceneManager.LoadScene("Worldsmith");
            yield return null;
            yield return null;

            var boot = UnityEngine.Object.FindAnyObjectByType<WorldsmithBootstrap>();
            Assert.IsNotNull(boot, "The Worldsmith scene has no WorldsmithBootstrap.");
            var app = boot.App;
            Assert.IsNotNull(app, "The bootstrap did not build the app.");

            // The bootstrap moves the atlas in front of the head after up to two seconds; let it settle first.
            for (var i = 0; i < Fps * 2 + 10; i++) yield return null;
            _anchor = boot.transform;

            // The headset camera would render passthrough; switch it off and film with our own.
            foreach (var c in UnityEngine.Object.FindObjectsByType<Camera>(FindObjectsSortMode.None)) c.enabled = false;
            BuildSet();

            // 1. The open atlas with its seed cards, the camera drifting in.
            yield return Shot(4f, t => Orbit(-28f + 6f * t, 0.86f - 0.08f * t, 0.42f, 0.06f));
            Still("01-atlas-open");

            // 2. A seed is chosen, exactly as a pinch on its card would choose it.
            var submit = typeof(WorldsmithApp).GetMethod("Submit", BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.IsNotNull(submit, "WorldsmithApp.Submit was renamed; update the capture.");
            submit.Invoke(app, new object[] { Seed });

            // 3. The island folds up out of the page.
            yield return Shot(7f, t => Orbit(-22f + 16f * t, 0.78f - 0.1f * t, 0.36f, 0.05f), at: 4.5f, still: "02-island-unfolding");
            Still("03-island-risen");

            // 4. Living: a slow half orbit while the villagers go about their day.
            yield return Shot(9f, t => Orbit(-6f + 70f * Ease(t), 0.68f, 0.34f + 0.04f * Mathf.Sin(t * Mathf.PI), 0.05f), at: 5f, still: "04-village-living");

            // 5. Rain over the fields, then the sun breaking through.
            var director = app.director;
            var island = director.island;
            var farm = director.CurrentWorld?.structures?.Find(s => s.kind == "farm");
            var rainAt = farm != null ? island.transform.TransformPoint(island.CellToLocal(farm.cell)) : island.transform.position;
            app.weather?.Rain(rainAt);
            yield return Shot(4f, t => Orbit(64f - 10f * t, 0.6f, 0.3f, 0.05f), at: 1.5f, still: "05-rain");
            app.weather?.Sun();
            yield return Shot(3f, t => Orbit(54f - 12f * t, 0.6f - 0.04f * t, 0.3f, 0.05f));

            // 6. Time runs forward to night: lanterns and windows light up from inside the paper.
            if (director.Simulation != null)
            {
                var hours = Mathf.Repeat(21f - director.Simulation.Hour, 24f);
                director.FastForward(hours);
            }
            yield return Shot(6f, t => Orbit(42f - 40f * Ease(t), 0.58f, 0.26f + 0.06f * t, 0.05f), at: 3f, still: "06-night-lanterns");

            // 7. Close in on the villagers, low, at their eye level.
            yield return Shot(4f, t => Orbit(2f - 14f * t, 0.42f, 0.14f, 0.03f), at: 2f, still: "07-villagers-close");

            // 8. The chronicle: the atlas keeps the history of everything the giant did.
            app.Flow.OpenChronicle();
            yield return Shot(5f, t => Orbit(-12f - 14f * t, 0.74f - 0.12f * t, 0.5f - 0.06f * t, 0.0f), at: 3.5f, still: "08-chronicle");

            Time.captureFramerate = 0;
            Debug.Log($"[DemoCapture] Wrote {_frame} frames to {_frames} and stills to {_stills}.");
            Assert.Greater(_frame, Fps * 30, "Too few frames were written.");
        }

        /// <summary>A plain dark table and a soft fill, so the paper reads the way it does on a real desk.</summary>
        private void BuildSet()
        {
            var table = GameObject.CreatePrimitive(PrimitiveType.Cube);
            table.name = "Capture table";
            UnityEngine.Object.Destroy(table.GetComponent<Collider>());
            table.transform.position = _anchor.position + Vector3.down * 0.03f;
            table.transform.rotation = _anchor.rotation;
            table.transform.localScale = new Vector3(4f, 0.04f, 4f);
            var r = table.GetComponent<Renderer>();
            r.sharedMaterial = FolioMaterials.Paper;
            var block = new MaterialPropertyBlock();
            block.SetColor("_BaseColor", new Color(0.23f, 0.19f, 0.17f)); // walnut, a shade warmer than the ink
            r.SetPropertyBlock(block);

            var go = new GameObject("Capture camera");
            _cam = go.AddComponent<Camera>();
            _cam.clearFlags = CameraClearFlags.SolidColor;
            _cam.backgroundColor = new Color(0.07f, 0.065f, 0.075f);
            _cam.fieldOfView = 32f;
            _cam.nearClipPlane = 0.01f;
            _cam.farClipPlane = 20f;
            _cam.allowMSAA = true;
            _cam.enabled = false; // rendered by hand, once per captured frame

            _frameRt = new RenderTexture(FrameW, FrameH, 24, RenderTextureFormat.ARGB32) { antiAliasing = 8 };
            _stillRt = new RenderTexture(StillW, StillH, 24, RenderTextureFormat.ARGB32) { antiAliasing = 8 };
            _frameTex = new Texture2D(FrameW, FrameH, TextureFormat.RGB24, false);
            _stillTex = new Texture2D(StillW, StillH, TextureFormat.RGB24, false);
        }

        /// <summary>Runs for the given seconds of game time, moving the camera and writing a frame each step.</summary>
        private IEnumerator Shot(float seconds, Action<float> move, float at = -1f, string still = null)
        {
            var frames = Mathf.RoundToInt(seconds * Fps);
            var stillFrame = at >= 0f ? Mathf.RoundToInt(at * Fps) : -1;
            for (var i = 0; i < frames; i++)
            {
                move(i / (float)(frames - 1));
                // Let the app run its frame first (WaitForEndOfFrame never fires in a batch-mode editor).
                yield return null;
                Write(_frameRt, _frameTex, Path.Combine(_frames, $"f{_frame++:00000}.jpg"), jpg: true);
                if (i == stillFrame && still != null) Still(still);
            }
        }

        private void Still(string name) => Write(_stillRt, _stillTex, Path.Combine(_stills, name + ".png"), jpg: false);

        private void Write(RenderTexture rt, Texture2D tex, string path, bool jpg)
        {
            _cam.targetTexture = rt;
            _cam.Render();
            var previous = RenderTexture.active;
            RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0, false);
            tex.Apply(false);
            RenderTexture.active = previous;
            _cam.targetTexture = null;
            File.WriteAllBytes(path, jpg ? tex.EncodeToJPG(95) : tex.EncodeToPNG());
        }

        /// <summary>
        /// Places the camera on a circle around the island: yaw in degrees from straight in front of the
        /// player, horizontal distance and height in metres, and how far above the page to look.
        /// </summary>
        private void Orbit(float yaw, float distance, float height, float lookUp)
        {
            var target = _anchor.position + _anchor.up * lookUp;
            // Yaw 0 is where the player sits: on the anchor's -z side, looking along +z.
            var dir = Quaternion.AngleAxis(yaw, _anchor.up) * -_anchor.forward;
            _cam.transform.position = target + dir * distance + _anchor.up * height;
            _cam.transform.LookAt(target, _anchor.up);
        }

        private static float Ease(float t) => t * t * (3f - 2f * t);
    }
}
