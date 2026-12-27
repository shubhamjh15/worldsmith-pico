using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Worldsmith.App;
using Worldsmith.Book;
using Worldsmith.Core.Audio;
using Worldsmith.Core.Flow;
using Worldsmith.Core.Interaction;
using Worldsmith.Input;
using Worldsmith.World;
using TextCover = Worldsmith.Core.Design.TextCover;
using ReadingTime = Worldsmith.Core.Design.ReadingTime;
using VerticalCrop = Worldsmith.Core.Design.VerticalCrop;
using CropSpan = Worldsmith.Core.Design.VerticalCrop.Span;
using RainOver = Worldsmith.Core.Design.RainOver;
using SlipMotion = Worldsmith.Core.Design.SlipMotion;
using FrameVoid = Worldsmith.Core.Design.FrameVoid;
using SafeTop = Worldsmith.Core.Design.SafeTop;
using Contrast = Worldsmith.Core.Design.Contrast;
using EndFraming = Worldsmith.Core.Design.EndFraming;
using Point3D = Worldsmith.Core.Design.Point3D;
using SpeakerNudge = Worldsmith.Core.Design.SpeakerNudge;
using SlipSide = Worldsmith.Core.Design.SlipSide;

namespace Worldsmith.Tests
{
    /// <summary>
    /// Films the real app, not a mock-up: loads the Worldsmith scene in play mode, runs the same demo a
    /// judge would (open the atlas, pick a Showcase seed, watch the island fold up, look at a villager,
    /// whisper to them, rain over a building, sun, night, day 2 and 3 with the bridge and the outpost,
    /// the chronicle, then a new page and two more Showcase worlds rising in turn) and writes every frame
    /// from a slow camera move to disk, plus 4K stills at the key moments. Pinches and palms go in through
    /// GestureInput.Inject, the same path a tracked hand takes,
    /// and the gaze comes from a tiny "viewer" camera that GazeInput reads as the player's head.
    /// Time is locked to 30 frames a second, so the footage is smooth however slow the machine renders, and the
    /// sound is recorded in step with it (FilmSound): capture/audio.wav, which the workflow lays under the video.
    /// What it can't show is passthrough: the island sits on a plain walnut table instead of a real room,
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
        private const float TableSize = 40f;
        // The desk the atlas lies on, one walnut all film: round 21's judges saw it change from espresso (66, 51, 44) in act
        // one to tan (135, 95, 65) in the coda, two colours (0.23 for the endless table, 0.50 once the room opened). Now
        // the endless table and the room's desk are one colour, between the two, painted the same way (PaintDesk): lit as
        // the room with a little light of its own, so the sun's angle and the hour move it little.
        private static readonly Color DeskColour = new Color(0.34f, 0.26f, 0.19f);
        // The camera's clear colour, should anything show past the endless table: the desk's own colour seen far off.
        private const float DeskHorizon = 0.8f;
        // The room for the expansion shots: the desk, so it reads as a desk against the room and the drop beyond its
        // edge, and a floor well below it, darker than anything on the desk but never black: round 21's floor
        // (0.075) went to black under the dawn light and read as a void, 21% of the bridge shot's first frame. Lit as the
        // room (FolioMaterials.LitAsRoom) and with a little light of its own (RoomGlow), it stays dark boards at every hour.
        private static readonly Color FloorColour = new Color(0.15f, 0.125f, 0.11f);
        // The room's walls round the desk (PaperRoom): card panels in a muted warm paper, every other one a shade darker
        // as the panels of a folding screen are, with an ink seam between them, a dark skirting board, a paler band of card
        // under the ceiling with an ink line along its foot, and the ceiling. Quieter than the desk, so the eye stays on it.
        private static readonly Color WallPaper = new Color(0.33f, 0.29f, 0.25f);
        private static readonly Color WallSkirting = new Color(0.20f, 0.16f, 0.14f);
        private static readonly Color WallBand = new Color(0.42f, 0.38f, 0.33f);
        private static readonly Color CeilingPaper = new Color(0.30f, 0.27f, 0.24f);
        private static readonly Color RoomInk = new Color(0.12f, 0.106f, 0.14f);
        private const float WallFoldShade = 0.92f;  // every other panel's colour, times this
        private const float RoomGlow = 0.15f;       // the room's own light (the paper shader's _Emission), so no hour blacks it out
        private const float WallCard = 0.02f, WallSeam = 0.006f, WallTrim = 0.03f, RoomInkLine = 0.004f;
        private const string Seed = "A fishing village built on the slopes of a sleeping volcano";

        private Camera _cam;
        private RenderTexture _frameRt, _stillRt;
        private Texture2D _frameTex, _stillTex;
        private string _frames, _stills;
        private int _frame;
        private Transform _anchor;
        private WorldsmithApp _app;
        private DayCycleView _day;
        private Transform _table;
        private Camera _viewer;        // stands in for the player's head: Camera.main for gaze, cards and labels
        private Transform _lookAt;     // what the viewer looks at; null looks up into empty air
        private FilmSound _sound;      // the soundtrack, one frame of audio kept for every frame written

        [UnityTest, Category("Capture"), Timeout(6600000)]
        public IEnumerator FilmTheDemo()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                Assert.Ignore("No graphics device (the editor ran with -nographics), so there is nothing to film.");

            var root = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "capture"));
            _frames = Path.Combine(root, "frames");
            _stills = Path.Combine(root, "stills");
            Directory.CreateDirectory(_frames);
            Directory.CreateDirectory(_stills);
            File.WriteAllText(Path.Combine(root, "shots.txt"), "");
            File.WriteAllText(Path.Combine(root, "crops.txt"), "");

            Time.captureFramerate = Fps;
            SceneManager.LoadScene("Worldsmith");
            yield return null;
            yield return null;

            var boot = UnityEngine.Object.FindAnyObjectByType<WorldsmithBootstrap>();
            Assert.IsNotNull(boot, "The Worldsmith scene has no WorldsmithBootstrap.");
            var app = boot.App;
            Assert.IsNotNull(app, "The bootstrap did not build the app.");
            _app = app;

            // The bootstrap moves the atlas in front of the head after up to two seconds; let it settle first.
            for (var i = 0; i < Fps * 2 + 10; i++) yield return null;
            _anchor = boot.transform;
            // From here the atlas stays put: the film moves around it, the atlas never moves under the set.
            boot.placeInView = false;
            // Frames take far longer than real time on a software renderer, and the creation watchdog counts
            // real time: give it room, or it calls a healthy creation stuck and closes the world mid-shot.
            app.creationWatchdogSeconds = 3600f;
            // The Glass Reef rings as a hand or cursor passes over it, but the editor's mouse counts as a pointer that is
            // always there, wherever the runner left it: off, so the film never hears a chime nobody cued.
            app.ringCrystalsOnHover = false;
            // The dune town's caravan sets out on the film's cue (FilmCaravan), not as the village clock passes its hour,
            // which would send it off unfilmed during the rise.
            BiomeDressing.CaravanOnCue = true;
            // The villagers' brain: offline, as in CI, or the live relay when RELAY_URL is set (ChooseBrain).
            ChooseBrain(app.director);

            // The day clock. At the app's pace (half an hour a second) the village reaches dusk before the
            // rain shot, so the light is held at late morning for every shot but the night one, and the
            // village's own clock is slowed so the villagers stay up and at work until then (it still runs,
            // so they keep walking). The night shot lets the light go dark; day 2 is held at morning again.
            _day = UnityEngine.Object.FindAnyObjectByType<DayCycleView>();
            if (_day == null) Debug.LogWarning("[DemoCapture] No DayCycleView: the light follows the village clock.");
            HoldDaylight();
            app.director.hoursPerSecond = FilmHoursPerSecond;

            // The headset camera would render passthrough; switch it off and film with our own.
            foreach (var c in UnityEngine.Object.FindObjectsByType<Camera>()) c.enabled = false;
            BuildSet();
            // The viewer stands at the film camera but looks up into empty air (Follow), so gaze rests on no one by
            // accident; the speech slips are placed for the frame the film shows instead. Round 11 placed them for the
            // viewer's empty sky, so the rainbow's arc was never in their view and a slip hung across it for 123 frames.
            VillagerView.SlipCamera = _cam;
            // The ghost hand judges what it covers (words, a card's neighbours) from the frame the film shows too.
            GhostHand.ViewCamera = _cam;
            HideComfortTag();
            LogSet("set built");
            // The ear: one AudioListener that rides with the film camera; every frame written keeps its frame of sound.
            _sound = new GameObject("Capture ear").AddComponent<FilmSound>();
            _sound.Begin(app.sound, Fps);
            FolioAudio.Played += NoteSoundForStills;

            // 1. The open atlas with its seed cards, the camera drifting in. High enough that the left page's
            //    words read and every card on the right page shows whole, and far enough back (and near enough the
            //    reader's own side, so the cards' lines don't slant into each other) that the whole book is in the frame
            //    with its quill and both tabs, so FitBook has nothing to chase and no tab is ever taken down.
            //    A page settles as the film opens, so the first seconds aren't silent under the open atlas (played on the
            //    shot's second frame: the first frame's sound is rendered before any frame is kept).
            var opened = false;
            Action<float> atlasCamera = t => OrbitAt(OnBook(0f, 0.03f, 0f), -14f + 6f * t, 1f - 0.06f * t, 0.62f);
            yield return Shot(4f, t =>
            {
                if (!opened && t > 0f && app.sound != null) { opened = true; app.sound.PageTurn(app.book.transform.position); }
                atlasCamera(t);
            }, mark: "atlas", fit: true, plan: new ShotPath().Then(4f, atlasCamera, fit: true));
            Still("01-atlas-open");

            // 2. The choice that starts the story, shown: a cut in to the seed cards, pushing in until they fill the middle
            //    of the frame; the ghost hand reaches in from the right and takes the chosen card by an outer corner, the card lifts
            //    and brightens under it and presses in as the pinch closes (with the pinch's tick); only then is the seed
            //    chosen, exactly as a pinch on its card would choose it, and the page goes blank for the island to rise.
            //    Round 6 cut from the wide straight to a blank page: no hand, no pinch, no card picked.
            var submit = typeof(WorldsmithApp).GetMethod("Submit", BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.IsNotNull(submit, "WorldsmithApp.Submit was renamed; update the capture.");
            var chosen = SeedCard(Seed);
            if (chosen == null) Debug.LogWarning("[DemoCapture] Seed: no card on the page carries the seed; pushing in on the cards without a pinch.");
            SeedFraming(out var seedAim, out var seedNear, out var seedFar);
            var pressed = false;
            yield return Shot(SeedShotSeconds, t =>
            {
                var pushed = Ease(Mathf.Clamp01(t * SeedShotSeconds / SeedPushSeconds));
                _cam.transform.position = Vector3.Lerp(seedFar, seedNear, pushed);
                _cam.transform.LookAt(seedAim, _anchor.up);
            }, at: SeedHandAt + GhostHand.LoopSeconds * SeedPressAt + 0.1f, still: "01b-seed-pinch", mark: "seed", afterFrame: i =>
            {
                if (chosen == null) return;
                var sec = i / (float)Fps;
                if (sec >= SeedHandAt && !_ghostOn) ShowGhostOnCard(chosen);
                if (sec >= SeedHandAt + GhostHand.LoopSeconds * 0.3f) chosen.SetHover(true);
                if (!pressed && sec >= SeedHandAt + GhostHand.LoopSeconds * SeedPressAt)
                {
                    pressed = true;
                    chosen.Pulse();
                    if (app.sound != null) app.sound.Tick(chosen.transform.position);
                }
            });
            HideGhost();
            var pinchNote = chosen == null ? "no card to pinch"
                : "the ghost hand pinched the card \"" + chosen.Text + "\" " + (pressed ? "and it pressed in" : "but the pinch never closed");
            Debug.Log($"[DemoCapture] Seed: {pinchNote}; pushed in to {Vector3.Distance(seedNear, seedAim):F2} m from the cards.");
            if (!pressed && app.sound != null) app.sound.Tick(app.book.transform.position);
            submit.Invoke(app, new object[] { Seed });
            UseLiveBrain(app.director);
            // Round 19 (the film of 5c5b14a): the creation's first frame caught the other seed cards still folding away, and
            // from its angle the volcano already standing on the page sliced the "I" of "Islands of singing crystal". The
            // cards fold away unfilmed first (at most CardsFoldFrames), so the cut opens on the page the world rises from.
            // Round 19's judges (V5): the film of c6196c7 still opened on the "Pinch a card" hint slip fading on the right
            // page (8% of its area at frame 180, gone ten frames later), so the slip's fade is waited out with the cards.
            var folding = 0;
            bool StillLeaving() => AnyCardLeaving() || (app.coachView != null && app.coachView.Leaving);
            while (folding < CardsFoldFrames && StillLeaving()) { folding++; yield return null; }
            Debug.Log($"[DemoCapture] Seed: the other cards and the hint slip folded away over {folding} unfilmed frames before the creation's cut" +
                      $"{(StillLeaving() ? $" (still leaving after {CardsFoldFrames}: cards {AnyCardLeaving()}, slip {app.coachView != null && app.coachView.Leaving})" : "")}.");

            // 3. The island folds up out of the page. Aimed a little left of the spine and from higher up, so the
            //    seed sentence, the island's name and the hint on the left page stay inside the frame.
            yield return Shot(7f, t => OrbitAt(OnBook(-0.03f, 0.03f, -0.01f), -20f + 14f * t, 0.9f - 0.08f * t, 0.5f), at: 4.5f, still: "02-island-unfolding", mark: "creation", fit: true);
            Still("03-island-risen");

            // 4. Living: a slow orbit while the villagers go about their day, from off the island's near corner round toward
            //    the reader's seat, the village large on the right and the seed sentence and the world's name whole on the left.
            //    Round 11 orbited round the far side of the island instead: its path cut the left page, and the plan kept the
            //    seed sentence and the name down for the whole shot.
            yield return Shot(7f, t => OrbitAt(OnBook(0.02f, 0.03f, 0f), -50f + 30f * Ease(t), 0.72f, 0.36f + 0.03f * Mathf.Sin(t * Mathf.PI)),
                              at: 4f, still: "04-village-living", mark: "living", fit: true);
            LogSet("village living");
            Assert.AreEqual(ExperienceState.Living, app.Flow.State, "The world closed before the village could be filmed.");

            var director = app.director;
            var island = director.island;
            var gestures = app.gestures;
            Assert.IsNotNull(gestures, "The app has no GestureInput.");
            // The villager to follow: the first one a camera low over the island can see without a roof in the way.
            VillagerView hero = null;
            var heroYaw = 0f;
            // Villagers spend much of the day at their doors, so wait (unfilmed) for one to step into the
            // open: a clear side and at least a hand's breadth from every house.
            var waited = 0;
            for (; waited < Fps * 3 && hero == null; waited += 5)
            {
                foreach (var v in director.Villagers)
                    if (v != null && ClearYaw(v.transform, GazeDistance, GazeHeight, out heroYaw)) { hero = v; break; }
                if (hero == null) for (var i = 0; i < 5; i++) yield return null;
            }
            Debug.Log($"[DemoCapture] Waited {waited / (float)Fps:F1} s for a villager in the open.");
            if (hero == null)
                foreach (var v in director.Villagers)
                    if (v != null && ClearYaw(v.transform, GazeDistance, GazeHeight, out heroYaw)) { hero = v; break; }
            if (hero == null)
            {
                // Nobody has a clear side: take the villager farthest from any building.
                var best = -1f;
                foreach (var v in director.Villagers)
                {
                    if (v == null) continue;
                    var near = float.MaxValue;
                    foreach (var b in BuildingBoxes()) near = Mathf.Min(near, Mathf.Sqrt(b.SqrDistance(Head(v.transform))));
                    if (near > best) { best = near; hero = v; }
                }
            }
            if (hero != null)
            {
                var near = float.MaxValue;
                foreach (var b in BuildingBoxes()) near = Mathf.Min(near, Mathf.Sqrt(b.SqrDistance(Head(hero.transform))));
                Debug.Log($"[DemoCapture] Nearest building to {hero.name}'s head: {near:F3} m.");
            }
            Debug.Log($"[DemoCapture] Following {(hero != null ? hero.name : "nobody")} from yaw {heroYaw:F0}.");
            if (hero == null) DropSightColliders();

            if (hero != null)
            {
                // 5. The gaze: the viewer looks at one villager; they stop, turn and look up at the giant.
                //    Four seconds of looking is a stare, which the village writes down. Filmed close and low,
                //    from a side with nothing in front of them, and held until they speak.
                _lookAt = hero.transform;
                // No ghost eye here: this close it fills the frame, and the gaze ring and the "!" already show
                // that the villager is being looked at. The ghost hand still shows the pinch below.
                // Until the villager notices and stops, they may walk on; every few frames the camera checks it
                // still sees them and, if a house has come between, eases round to the nearest clear side.
                var aimYaw = heroYaw;
                var gazeFrame = 0;
                var turns = 0;
                // Every frame of the shot, the villager watched must be the hero: round 6 gave the "!" and the ring to a
                // passer-by at the lens's edge for about 3 s and only checked the hero once, after the shot.
                var heroTarget = hero.GetComponent<HandTargetable>();
                var heroId = heroTarget != null ? heroTarget.id : null;
                int heroWatched = 0, heroResting = 0, otherResting = 0, otherRun = 0, otherLongest = 0, missRun = 0, missLongest = 0;
                string otherWho = null;
                var noticeFrames = Mathf.CeilToInt((GazeAttention.NoticeAfter + 0.2f) * Fps);
                var gazeYaw0 = heroYaw;
                var gazePlan = new ShotPath().Then(6.5f, t => OrbitAt(Head(hero.transform), gazeYaw0 - 6f + 12f * t, GazeDistance + 0.03f * (1f - t), GazeHeight));
                Action<int> watch = i =>
                {
                    var eyes = app.gaze;
                    if (eyes == null || heroId == null) return;
                    var watched = eyes.Watched;
                    var resting = eyes.RestingOn != null ? eyes.RestingOn.id : null;
                    if (watched == heroId) heroWatched++;
                    if (resting == heroId) heroResting++;
                    else if (resting != null) otherResting++;
                    if (watched != null && watched != heroId)
                    {
                        if (++otherRun > otherLongest) { otherLongest = otherRun; otherWho = watched; }
                    }
                    else otherRun = 0;
                    // Once the hero has had time to notice, they are the one watched on every frame.
                    if (i >= noticeFrames && watched != heroId) missLongest = Mathf.Max(missLongest, ++missRun);
                    else missRun = 0;
                };
                //    The hero's line is the shot's payoff: round 7 took it down as soon as the close frame cut it. Now the
                //    shot draws back (and up a little) as far as the slip needs (GazePull), the slip is kept up while it does
                //    (HushCutSlips spares _keepSlip), and the shot runs on (at most GazeMoreSeconds) until the slip has been
                //    seen whole for GazeLineSeconds. The line itself waits (HoldGazeLine) until the camera has drawn back for
                //    it, so the slip opens in a frame that already holds it: round 12 opened it huge and cut, then snapped back.
                _gazePull = 0f;
                _gazePullVel = 0f;
                _gazeWords = null;
                _gazeLineOut = false;
                _gazeHeldFrames = 0;
                _keepSlip = hero;
                _gazeHero = hero;
                _eachFrame = () => HoldGazeLine(hero);
                int heroSpoke = 0, heroSlipShown = 0;
                Action<float> gazeMove = t =>
                {
                    var head = Head(hero.transform);
                    var dist = GazeDistance + 0.03f * (1f - t);
                    if (gazeFrame++ % 6 == 0)
                    {
                        Physics.SyncTransforms();
                        var dir = Quaternion.AngleAxis(heroYaw - 6f + 12f * t, _anchor.up) * -_anchor.forward;
                        if (!Clear(head + dir * dist + _anchor.up * GazeHeight, head, hero.transform)
                            && ClearYaw(hero.transform, dist, GazeHeight, out var y)) { aimYaw = y; turns++; }
                    }
                    heroYaw = Mathf.LerpAngle(heroYaw, aimYaw, 0.12f);
                    var aim = Framed(hero, head);
                    var yaw = heroYaw - 6f + 12f * t;
                    OrbitAt(aim, yaw, dist, GazeHeight);
                    GazePull(hero);
                    OrbitAt(aim, yaw, dist + _gazePull, GazeHeight + _gazePull * 0.4f);
                };
                Action<int> watchAndLine = i =>
                {
                    watch(i);
                    if (!hero.Speaking) return;
                    heroSpoke++;
                    if (SlipWhole(hero)) heroSlipShown++;
                };
                yield return Shot(6.5f, gazeMove, at: 6f, still: "05-gaze", mark: "gaze", plan: gazePlan, afterFrame: watchAndLine);
                var gazeMore = 0;
                var lineFrames = Mathf.RoundToInt(GazeLineSeconds * Fps);
                while ((hero.Speaking || (_gazeWords != null && !_gazeLineOut)) && heroSlipShown < lineFrames && gazeMore < Mathf.RoundToInt(GazeMoreSeconds * Fps))
                {
                    var index = Mathf.RoundToInt(6.5f * Fps) + gazeMore;
                    yield return Shot(1f / Fps, _ => gazeMove(1f), continues: true, afterFrame: _ => watchAndLine(index));
                    gazeMore++;
                }
                //    The whisper's reach is a cut to the reader's side: round 9 cut to it with the hero's line still up and
                //    now tiny. The gaze holds (its own last frame, the line kept) until the line has closed by itself, at most
                //    GazeLineEndSeconds; a line still up then is taken down before the cut.
                var lineEnd = 0;
                //    Round 21: the gaze ran 9.8 s, most of it the hero's seven words held for their full 4.5 s. Once the line
                //    has been seen whole long enough to read (GazeReadSeconds), it rolls away as a done line does.
                var readFrames = Mathf.RoundToInt(GazeReadSeconds(_gazeWords) * Fps);
                var letGo = false;
                while (hero.Speaking && lineEnd < Mathf.RoundToInt(GazeLineEndSeconds * Fps))
                {
                    if (!letGo && heroSlipShown >= readFrames)
                    {
                        letGo = true;
                        hero.CloseSpeechWithin(0f);
                        Debug.Log($"[DemoCapture] Gaze: {hero.name}'s line read whole for {heroSlipShown / (float)Fps:F1} s; it rolls away now.");
                    }
                    var index = Mathf.RoundToInt(6.5f * Fps) + gazeMore;
                    yield return Shot(1f / Fps, _ => gazeMove(1f), continues: true, afterFrame: _ => watchAndLine(index));
                    gazeMore++;
                    lineEnd++;
                }
                if (hero.Speaking)
                {
                    Debug.LogWarning($"[DemoCapture] Gaze: {hero.name}'s line was still up {GazeLineEndSeconds:F1} s on; taken down before the cut.");
                    WorldsmithApp.HushVillager(hero);
                }
                else if (lineEnd > 0) Debug.Log($"[DemoCapture] Gaze: held {lineEnd / (float)Fps:F1} s more for {hero.name}'s line to close before the cut.");
                _keepSlip = null;
                _gazeHero = null;
                _eachFrame = null;
                if (_gazeWords != null && !_gazeLineOut)
                    Debug.LogWarning($"[DemoCapture] Gaze: {hero.name}'s line was still held at the shot's end; it was never shown.");
                var gazeFrames = Mathf.RoundToInt(6.5f * Fps) + gazeMore;
                var lineNote = $"{hero.name}'s line up for {heroSpoke / (float)Fps:F1} s, shown whole for {heroSlipShown / (float)Fps:F1} s" +
                               $"{(gazeMore > 0 ? $" (the shot ran {gazeMore / (float)Fps:F1} s on for it)" : "")}, the camera drawn back at most {_gazePullMost:F2} m";
                if (heroSpoke == 0)
                {
                    // Round 18: a gaze with no line at all only warned, while a line shown too briefly failed. The offline brain
                    // always answers the stare, so with it silence fails the film too; the live relay words its own turns, so
                    // with it the miss still only warns (as the faith question's does).
                    Debug.LogWarning($"[DemoCapture] Gaze: {hero.name} never spoke in the gaze shot; the line could not be shown.");
                    if (!_liveBrain) _subjectFailures.Add($"gaze: {hero.name} never spoke in the gaze shot");
                }
                else if (heroSlipShown < lineFrames)
                {
                    Debug.LogWarning($"[DemoCapture] Gaze: {lineNote}, under {GazeLineSeconds:F1} s.");
                    _subjectFailures.Add($"gaze: {lineNote}, under {GazeLineSeconds:F1} s");
                }
                else Debug.Log($"[DemoCapture] Gaze: {lineNote}.");
                Debug.Log($"[DemoCapture] Gaze: shot turned to a clear side {turns} times; {hero.name} watched on {heroWatched} of {gazeFrames} frames " +
                          $"(the gaze rested on them on {heroResting}, on another villager on {otherResting}); longest look at another villager " +
                          $"{otherLongest} frames{(otherWho != null ? $" ({otherWho})" : "")}; longest gap in the hero's watch after the notice {missLongest} frames; " +
                          $"watched at the end: {hero.IsWatched}.");
                if (app.gaze == null || heroId == null)
                    Debug.LogWarning("[DemoCapture] Gaze: no gaze input or no villager id; the watch could not be checked.");
                else
                {
                    if (otherLongest > WrongGazeFrames)
                        _subjectFailures.Add($"gaze: another villager ({otherWho}) was watched for {otherLongest} frames in a row, not {hero.name}");
                    if (missLongest > WrongGazeFrames)
                        _subjectFailures.Add($"gaze: {hero.name} went unwatched for {missLongest} frames in a row after noticing the viewer");
                }
                DropSightColliders();

                // 6. A whisper: a pinch on the villager brings three cards; a pinch on one, and they act on it.
                //    The ghost hand reaches in and pinches first, showing the gesture.
                //    Filmed from the reader's side of the book (the gaze shot's clear side can be behind it,
                //    where every word on the page reads upside down), higher up, so roofs don't hide the cards.
                var readerYaw = Mathf.Clamp(Mathf.DeltaAngle(0f, heroYaw), -40f, 40f);
                // The hand pinches the paper doll from just above its head, and higher still if a roof stands on the
                // reader's side, so it never lies across the village; with no clear height it isn't shown at all.
                var readerDir = Quaternion.AngleAxis(readerYaw, _anchor.up) * -_anchor.forward;
                if (PinchHeight(hero, readerDir, out var pinchUp)) ShowGhost(GhostGesture.Pinch, hero.transform, _anchor.up * pinchUp);
                Action<float> reach = t => OrbitAt(Head(hero.transform) + _anchor.up * 0.07f, readerYaw + 2f * t, 0.42f, 0.2f);
                // The pinch and the cards after it are one camera move: planned as one, so no label leaves between them.
                var whisperPlan = new ShotPath().Then(0.9f, reach).Then(WhisperShotSeconds + WhisperFoldMaxSeconds, t =>
                {
                    reach(1f);
                    var readerEnd = _cam.transform.position;
                    var fanHead = Head(hero.transform);
                    var fanLine = readerEnd - fanHead;
                    if (fanLine.sqrMagnitude < 1e-6f) fanLine = -_anchor.forward;
                    _cam.transform.position = readerEnd + fanLine.normalized * 0.16f * Ease(Mathf.Clamp01(t * (WhisperShotSeconds + WhisperFoldMaxSeconds)));
                    _cam.transform.LookAt(fanHead, _anchor.up);
                });
                yield return Shot(0.9f, reach, mark: "reach", plan: whisperPlan);
                HideGhost();
                // Round 18: the cards the film takes are the hero's own. Rounds 10 and 17 filmed the hand pinching Mara and the
                // fan of her neighbour Ilsa opening instead (Ilsa's day 1 cards, "Start before dawn...", where Mara's hold
                // "Ilsa talks about you when you leave.", the mischief card whose reply is the film's best joke). The pinch is
                // now aimed only along a ray the app's own pick lands on the hero (Reaches), and checked after it: should the
                // fan still open for someone else, the hero is pinched again, which opens theirs in its place.
                LogWhisperDeck(director, hero);
                Tap(hero.transform);
                var listener = WhisperListener();
                if (listener != null && listener != hero)
                {
                    Debug.LogWarning($"[DemoCapture] Whisper: the pinch on {hero.name} opened {listener.name}'s cards; pinching {hero.name} again.");
                    Tap(hero.transform);
                    listener = WhisperListener();
                    if (listener != null && listener != hero)
                    {
                        // A neighbour answering a whisper the hand gave the hero reads as a mistake on screen: it fails the film.
                        Debug.LogWarning($"[DemoCapture] Whisper: the cards are still {listener.name}'s, not {hero.name}'s.");
                        _subjectFailures.Add($"whisper: the pinch on {hero.name} opened {listener.name}'s cards");
                    }
                }
                // The cards float between the reader and the villager, so once they show the camera stays where
                // the reader was (the fan faces them) and steps back along its line of sight, aimed between the
                // fan and the villager, so the whole fan and the villager share the frame.
                var readerAt = _cam.transform.position;
                _fanAim = null;
                // The choice, shown as the seed's was: once the fan is up the ghost hand reaches in and takes the card by an outer
                // corner (the one that names a neighbour, "Ilsa talks about you when you leave.", which makes the best reply),
                // the card lifts and presses in as the pinch closes, and only then is it picked, exactly as a pinch on it
                // would pick it. The camera then holds while the fan folds away (WhisperFoldMinSeconds, and until the last
                // card has gone, at most WhisperFoldMaxSeconds), so the reply shot never opens on a flash of huge cards
                // folding past the frame's edge (round 7, 0:29.9).
                CardView card = null;
                var cardPressed = false;
                var pressedAt = -1;
                var heroName = hero.name;
                Action<float> fanCamera = t => FrameFan(readerAt, Head(hero.transform), 0.16f * Ease(Mathf.Clamp01(t * WhisperShotSeconds / 1f)));
                yield return Shot(WhisperShotSeconds, fanCamera, at: 2f, still: "06-whisper-cards", mark: "whisper", continues: true, afterFrame: i =>
                {
                    var sec = i / (float)Fps;
                    // Once the picked card takes off the hand lets go of it at once: round 9 kept it on the card in flight, where
                    // it lost the card's size and corner and jumped up over the card's face as a fist.
                    if (cardPressed && card != null && card.Flying && _ghostOn) HideGhost();
                    if (sec < WhisperHandAt || cardPressed) return;
                    if (card == null)
                    {
                        card = WhisperCardToTake(island.transform, director.CurrentWorld?.villagers, heroName);
                        if (card == null) return;
                    }
                    if (!_ghostOn) ShowGhostOnCard(card);
                    if (sec >= WhisperHandAt + GhostHand.LoopSeconds * 0.3f) card.SetHover(true);
                    if (sec >= WhisperHandAt + GhostHand.LoopSeconds * SeedPressAt)
                    {
                        cardPressed = true;
                        pressedAt = i;
                        card.Pulse();
                        Tap(card.transform);
                    }
                });
                if (card == null) card = WhisperCardToTake(island.transform, director.CurrentWorld?.villagers, heroName);
                if (card != null && !cardPressed)
                {
                    // The hand never got to close (no cards until late): pick it now, still in the whisper shot.
                    cardPressed = true;
                    Tap(card.transform);
                }
                if (card == null)
                {
                    // Round 18: a film without its whisper only warned. The cards come from Core, not the brain, so none at all
                    // fails the film.
                    Debug.LogWarning("[DemoCapture] No whisper cards appeared; filming on without a whisper.");
                    _subjectFailures.Add($"whisper: no cards appeared for {heroName}");
                }
                else Debug.Log($"[DemoCapture] Whisper: the ghost hand pinched \"{card.Text}\"{(pressedAt >= 0 ? $" at {pressedAt / (float)Fps:F2} s into the whisper shot" : " (no hand: picked at the shot's end)")}.");
                // Hold on the fan while it folds: the hand lets go and leaves, the picked card flies into the villager. The hand
                // goes on the first fold frame (round 9 kept it to the fourth, and it jumped over the card as the card flew).
                var folded = 0;
                var foldMin = Mathf.RoundToInt(WhisperFoldMinSeconds * Fps);
                var foldMax = Mathf.RoundToInt(WhisperFoldMaxSeconds * Fps);
                while (card != null && folded < foldMax && (folded < foldMin || WhisperCardsShowing(island.transform)))
                {
                    if (folded == 0) HideGhost();
                    yield return Shot(1f / Fps, _ => fanCamera(1f), continues: true);
                    folded++;
                }
                HideGhost();
                if (card != null)
                    Debug.Log($"[DemoCapture] Whisper: held {folded / (float)Fps:F2} s while the fan folded{(WhisperCardsShowing(island.transform) ? "; some of it was still up at the cut" : "")}.");
                _lookAt = null; // look away, so the villager goes back to work
                _framed = Head(hero.transform);
                _framedVel = Vector3.zero;
                yield return Shot(5f, t => OrbitAt(Framed(hero, Head(hero.transform)), 6f + 18f * t, 0.34f, 0.17f), at: 2.5f, still: "07-whisper-reply", mark: "reply");
            }

            // 7. Rain over a named building, as a palm held over it brings it; then the sun once the weather
            //    can change again. Rain into a drought breaks it, and sun after rain stands a paper rainbow over the
            //    island, which a villager calls out.
            var farm = director.CurrentWorld?.structures?.Find(s => s.kind == "farm")
                       ?? (director.CurrentWorld?.structures != null && director.CurrentWorld.structures.Count > 0 ? director.CurrentWorld.structures[0] : null);
            var place = farm != null ? island.FindStructure(farm.id) : null;
            var palmAt = place != null ? place.position : island.transform.position;
            if (director.Simulation?.Drought != null) Debug.Log("[DemoCapture] The rain falls into a drought.");
            // The ghost hand lays a flat palm over the spot first, as the coach would show it.
            ShowGhost(GhostGesture.PalmDown, palmAt);
            // Low and aimed between the roofs and the cloud, so the streaks fall across the frame against the room
            // and land in rings on the island top. The palm's beat before it is filmed from higher (RainPalmHeight, about 27
            // degrees down), so the flat palm reads as lying over the roofs, not as a hand raised to the lens (round 9: from
            // 13 degrees up it read as a wave or a "stop"); the camera eases down to RainHeight as the rain starts.
            // Round 18: the palm's beat is filmed 30% nearer (RainPalmDistance and RainPalmHeight, the same 27 degrees down),
            // since round 10's flat palm stood only 11% of the frame high, small and cream on a cream island; the camera
            // eases out to the rain's own distance as it comes down.
            var rainAim = palmAt + _anchor.up * 0.1f;
            Action<float> rainCamera = t =>
            {
                var drop = Ease(Mathf.Clamp01(t * RainShotSeconds / RainDropSeconds));
                OrbitAt(rainAim, 64f - 12f * t, Mathf.Lerp(RainPalmDistance, RainDistance, drop), Mathf.Lerp(RainPalmHeight, RainHeight, drop));
            };
            _handsTallest = 0f;
            yield return Shot(1.2f, t => rainCamera(0f), mark: "rain-palm",
                              plan: new ShotPath().Then(1.2f, t => rainCamera(0f)).Then(RainShotSeconds, rainCamera),
                              afterFrame: _ => NoteHandsHeight());
            NotePalmSize("rain");
            Palm(palmAt, palmUp: false);
            var rainedAt = Time.time;
            yield return Shot(RainShotSeconds, t => { if (t > 0.15f) HideGhost(); rainCamera(t); }, at: 2f, still: "08-rain", mark: "rain", continues: true);

            // 8. Close in on the villagers on the island top, a little above their eye level, while the rain
            //    passes. Aimed at where the villagers are, not at the page, which framed the island's underside. Two
            //    seconds: round 12 held it four, with nothing happening (the weather's cooldown now runs on in the
            //    sun-palm shot instead).
            var crowd = Crowd(director);
            var weather = UnityEngine.Object.FindAnyObjectByType<WeatherView>();
            // Round 22's judges: the shower stopped on the close's cut and every umbrella folded as the close began, so the
            // close showed neither rain nor umbrellas. The shower (WeatherView.seconds) now outlasts the close, and is
            // cleared only after it.
            //    Round 14's close kept its push-in framing though the slip didn't fit: "I'd never. Not about you." touched the
            //    frame's top and sat in its top-left corner, held there by KeepSlipsInFrame's turn, and when the line went the
            //    turn let go at full speed. Now the close draws back along its line of sight (ClosePull, as the faith close
            //    does) until the slips up on its cut sit CloseSlipSafe inside the frame, their middles inside the turn's own
            //    margins, so it doesn't have to turn for them at all.
            //    Round 22's close letterboxed in the vertical: its island stood 0.64 of the frame wide and Ilsa's slip sat at
            //    its left (0.21), so no square crop kept the slip whole and 85.5% of the island. The slips are what the close
            //    is about, so they are its subject: a crop holds them with the world's own words, the island's rim let go.
            CropSubjectNext("the close's speech slips", t => t.name == "Caption" && _closeKeep.Contains(t.GetComponentInParent<VillagerView>()));
            yield return FilmRainClose(director, crowd);
            if (weather != null) weather.ClearRain(); // the shower has had its shots; no streaks left over for the sun
            var talking = new HashSet<VillagerView>();
            foreach (var v in director.Villagers) if (v != null && v.Speaking) talking.Add(v);

            //    The sun, with its gesture (round 7 had none: the rainbow just appeared). A held shot framed as the rain shot
            //    ended, over the same spot: the ghost hand opens palm up and rises as if lifting the sky, and as it does the
            //    palm is given (the same PalmOver a tracked hand sends) and the sun comes out, so the rainbow that follows has
            //    a cause on screen.
            //    Nearer than the rain shot's camera by as much as the flat palm is shorter on screen than the upright one was,
            //    so the hand stands as tall in the frame as the rain palm (round 12: 8% of the frame). The palm is given once
            //    the weather can change again (GestureRouter.WeatherCooldown after the rain), the shot running on for it.
            //    The coach's hint slip goes down here, before the sun, and stays down through the rainbow, the shrine, the
            //    night and days 2 and 3 (it comes back for the chronicle): round 16's rainbow close drew back onto "They wrote
            //    about you. Pinch the Chronicle ribbon to read it.", which the coach had just put up, and the frame cut it.
            var coach = _app.coachView != null ? _app.coachView.gameObject : null;
            var coachWasOn = coach != null && coach.activeSelf;
            if (coach != null) coach.SetActive(false);
            var sunPalmAim = palmAt + _anchor.up * 0.1f;
            Action<float> sunPalmCamera = t => OrbitAt(sunPalmAim, 52f - 4f * t, SunPalmDistance, SunPalmHeight);
            ResetRainbowLine(talking);
            // From the sun on, the faith question the giant's deed raises ("What do you think it means, Ilsa?") is listened
            // for, and its answer counted while it is on screen (WatchFaith), up to the end of the night.
            WatchFaith(director, true);
            ShowGhost(GhostGesture.PalmUp, palmAt);
            var sunGiven = false;
            var cooldownLeft = GestureRouter.WeatherCooldown + 0.1f - (Time.time - rainedAt);
            var sunAt = Mathf.Max(SunPalmAt, cooldownLeft + 0.05f);
            var sunPalmSeconds = Mathf.Max(SunPalmSeconds, sunAt + 0.6f);
            _eachFrame = HoldRainbowLine;
            _handsTallest = 0f;
            yield return Shot(sunPalmSeconds, sunPalmCamera, mark: "sun-palm", afterFrame: i =>
            {
                NoteHandsHeight();
                if (sunGiven || i / (float)Fps < sunAt || Time.time - rainedAt < GestureRouter.WeatherCooldown + 0.1f) return;
                sunGiven = true;
                Palm(palmAt, palmUp: true);
            });
            NotePalmSize("sun-palm");
            if (!sunGiven)
            {
                // Never sooner than the weather can change, or the palm would be ignored and no rainbow come.
                while (Time.time - rainedAt < GestureRouter.WeatherCooldown + 0.1f)
                    yield return Shot(1f / Fps, _ => sunPalmCamera(1f), continues: true);
                Palm(palmAt, palmUp: true);
            }
            HideGhost();

            //    The sun, and the rainbow inking in: lower than the old sun shot, so the arc stands against the room
            //    instead of lying flat on the page. Held until the arc is whole and a villager who wasn't already
            //    talking speaks up (the rainbow's line), at most four seconds. The line waits for the arc: while it inks
            //    every slip is kept down, and a rainbow line said meanwhile is held and said again the moment the arc is
            //    whole (HoldRainbowLine), so the words never go up over a half-drawn arc and then sit on it (round 7).
            //    The rainbow's tenet raises a shrine on the island as the sun comes out: the shot leans its aim a little
            //    toward it and holds until the shrine has been seen whole, in frame, clear of every speech slip and in
            //    plain sight (ShrineClear), for ShrineHoldSeconds (round 10's sun shot gave it a few pixels by the speaker).
            var islandTop = island.transform.position + island.transform.up * island.TopY;
            var shrine = NewestShrine(island.transform);
            var sunAim = islandTop + _anchor.up * 0.05f;
            if (shrine != null)
            {
                var foot = shrine.position;
                sunAim = Vector3.Lerp(sunAim, foot + _anchor.up * 0.05f, ShrineAimPull);
            }
            VillagerView speaker = null;
            var sunFrames = 0;
            var shrineFrames = 0;
            var shrineHold = Mathf.RoundToInt(ShrineHoldSeconds * Fps);
            var sunMin = Mathf.RoundToInt(1.9f * Fps);
            var sunMax = Mathf.RoundToInt(4f * Fps);
            //    The rainbow's line is read in the wide: round 9 cut 0.9 s after it went up, and the close then cut it with its
            //    frame. The shot runs on (held where its move ended, at most RainbowMoreSeconds) until the line has been seen
            //    whole for RainbowLineSeconds.
            var sunMost = sunMax + Mathf.RoundToInt(RainbowMoreSeconds * Fps);
            var rainbowLineFrames = Mathf.RoundToInt(RainbowLineSeconds * Fps);
            int rainbowLineSeen = 0, rainbowLineWide = 0;
            Action<float> sunCamera = u => OrbitAt(sunAim, 34f - 10f * u, 0.56f - 0.04f * u, 0.17f);
            while (sunFrames < sunMost
                   && (sunFrames < sunMin
                       || (speaker != null && speaker.Speaking && rainbowLineSeen < rainbowLineFrames)
                       || (sunFrames < sunMax && (speaker == null || (shrine != null && shrineFrames < shrineHold)))))
            {
                var k = Mathf.Min(1f, sunFrames / (float)sunMax);
                yield return Shot(1f / Fps, _ => sunCamera(k), mark: sunFrames == 0 ? "sun" : null,
                                  plan: sunFrames == 0
                                      ? new ShotPath().Then(sunMax / (float)Fps, sunCamera).Then((sunMost - sunMax) / (float)Fps, _ => sunCamera(1f))
                                      : null,
                                  continues: sunFrames > 0, afterFrame: _ =>
                                  {
                                      NoteRainbowCover();
                                      if (speaker != null && SlipWhole(speaker)) rainbowLineSeen++;
                                  });
                if (sunFrames == Mathf.RoundToInt(1.6f * Fps)) Still("09b-rainbow");
                if (shrine != null && ShrineClear(shrine)) shrineFrames++;
                sunFrames++;
                if (speaker == null && _rainbowSpeaker != null && _rainbowSpeaker.Speaking) speaker = _rainbowSpeaker;
                if (speaker == null && !RainbowInking())
                    foreach (var v in director.Villagers)
                        if (v != null && v.Speaking && !talking.Contains(v)) { speaker = v; break; }
            }
            if (shrine != null)
            {
                var held = $"[DemoCapture] Shrine: \"{shrine.name}\" in frame, in plain sight, at least {ShrineLeastHeight:P0} of the frame high and clear of the speech slips for {shrineFrames / (float)Fps:F1} s of the sun shot";
                if (shrineFrames >= shrineHold) Debug.Log(held + ".");
                else Debug.LogWarning(held + $", under the {ShrineHoldSeconds:F1} s it should have{(_shrineWhy != null ? $" (last: {_shrineWhy})" : "")}.");
            }
            else Debug.Log("[DemoCapture] Shrine: none rose with the sun.");
            rainbowLineWide = rainbowLineSeen;
            var arc = app.weather != null ? app.weather.Rainbow : null;
            Debug.Log($"[DemoCapture] {(arc != null ? $"A rainbow stands over the island (radius {arc.OuterRadius:F3} m)" : "No rainbow after the sun")}; " +
                      $"{(speaker != null ? speaker.name + " speaks up" : "nobody spoke up")} after {sunFrames / (float)Fps:F1} s" +
                      $"{(_rainbowWords != null ? $"; the line \"{_rainbowWords}\" was held {(_rainbowSaidAgain ? "and said once the arc was whole" : "and never said again")}" : "")}.");

            //    Close on whoever spoke, from the side away from the rainbow, so the arc stands behind them with their
            //    words; low and a little back, so the arc's crown and feet both stay in the frame. The line is kept up
            //    (_keepSlip) and the camera draws back along its line of sight as far as the slip and the arc need
            //    (RainbowPull), never back in while the line is up: round 9's close cut the slip with its frame, so it was
            //    taken down and the close played with no line.
            var said = speaker != null ? speaker.transform : null;
            var sayAt = said != null ? Head(said) : crowd;
            var sayYaw = 6f;
            if (arc != null)
            {
                var away = Vector3.ProjectOnPlane(sayAt - arc.Foot, _anchor.up);
                if (away.sqrMagnitude > 1e-4f) sayYaw = Vector3.SignedAngle(-_anchor.forward, away.normalized, _anchor.up);
            }
            _framed = sayAt;
            _framedVel = Vector3.zero;
            Func<Vector3> sayAim = () =>
            {
                var head = said != null ? Head(said) : crowd;
                return (speaker != null ? Framed(speaker, head) : head) + _anchor.up * 0.025f;
            };
            Action<float> rainbowClose = t => OrbitAt(sayAim(), sayYaw - 5f + 10f * t, RainbowCloseDistance, RainbowCloseHeight);
            // The draw-back is only known as the shot plays, so the plan also plays it out: at the close's first, middle and
            // last yaw, the camera drawn back from none to the most it may (RainbowPullMax). Round 41 and 42 planned the close
            // without it; drawn back 0.15 m, the camera brought the world's name under the island into frame and then cut it,
            // so the name was taken down mid-shot (frames 1544-1546) and the film failed.
            Func<float, Action<float>> rainbowBack = yawAt => t =>
            {
                var back = 1f + RainbowPullMax * t / RainbowCloseDistance;
                OrbitAt(sayAim(), sayYaw - 5f + 10f * yawAt, RainbowCloseDistance * back, RainbowCloseHeight * back);
            };
            _keepSlip = speaker;
            _rainbowPull = _rainbowPullVel = _rainbowPullMost = 0f;
            var closeFrame = 0;
            // Round 22's judges: the vertical letterboxed the rainbow close, its island 0.68 of the frame wide, wider than a
            // square crop can keep enough of. The close is about the arc and what the villager says of it, so its subject is
            // the speaker's slip; the subject crop holds the whole arc with it and lets the island's rim go.
            var sayer = speaker;
            CropSubjectNext("the rainbow and what the villager says of it",
                t => t.name == "Caption" && sayer != null && t.GetComponentInParent<VillagerView>() == sayer);
            yield return Shot(4f, t =>
            {
                var aim = sayAim();
                var yaw = sayYaw - 5f + 10f * t;
                if (closeFrame == 0 && speaker != null && speaker.Speaking)
                {
                    // On the cut the slip still hangs where the wide put it for the wide's view; it would pick its spot for
                    // this view only in the frame's own update, after the draw-back was measured, so round 15's close opened
                    // with the slip cut by the top of the frame and drew back for it over the next frames. Now the slip is
                    // placed for the close first, the draw-back measured, and both again from where that puts the camera,
                    // until the draw-back holds, so the close opens already framed round the whole slip and the arc.
                    for (var pass = 0; pass < 4; pass++)
                    {
                        var before = _rainbowPull;
                        var from = 1f + _rainbowPull / RainbowCloseDistance;
                        OrbitAt(aim, yaw, RainbowCloseDistance * from, RainbowCloseHeight * from);
                        speaker.PlaceSlipNow();
                        OrbitAt(aim, yaw, RainbowCloseDistance, RainbowCloseHeight);
                        RainbowPull(speaker, arc, snap: true);
                        if (pass > 0 && _rainbowPull - before < 0.002f) break;
                    }
                    closeFrame++;
                }
                else
                {
                    OrbitAt(aim, yaw, RainbowCloseDistance, RainbowCloseHeight);
                    RainbowPull(speaker, arc, snap: closeFrame++ == 0);
                }
                // Back along the line from the aim, as PullNeeded measures it.
                var back = 1f + _rainbowPull / RainbowCloseDistance;
                OrbitAt(aim, yaw, RainbowCloseDistance * back, RainbowCloseHeight * back);
            }, at: 1.5f, still: "09c-rainbow-said", mark: "rainbow", plan: new ShotPath().Then(4f, rainbowClose).Then(0.4f, rainbowBack(0f)).Then(0.4f, rainbowBack(0.5f)).Then(0.4f, rainbowBack(1f)), afterFrame: _ =>
            {
                NoteRainbowCover();
                if (speaker != null && SlipWhole(speaker)) rainbowLineSeen++;
            });
            _keepSlip = null;
            _eachFrame = null;
            LogRainbowCover();
            if (speaker != null)
            {
                var rainbowNote = $"{speaker.name}'s line seen whole for {rainbowLineWide / (float)Fps:F1} s in the wide and " +
                                  $"{(rainbowLineSeen - rainbowLineWide) / (float)Fps:F1} s in the close (drawn back at most {_rainbowPullMost:F2} m)";
                if (rainbowLineWide < rainbowLineFrames)
                {
                    Debug.LogWarning($"[DemoCapture] Rainbow: {rainbowNote}; under {RainbowLineSeconds:F1} s in the wide.");
                    _subjectFailures.Add($"rainbow: {rainbowNote}; under {RainbowLineSeconds:F1} s in the wide");
                }
                else Debug.Log($"[DemoCapture] Rainbow: {rainbowNote}.");
            }

            //    The shrine, seen: after the rainbow line, a 1.6 s push-in on the shrine the tenet raised, from a side where
            //    nothing stands between it and the camera (ShrineSide), held still. Round 7 logged a shrine "in frame and
            //    clear" that was a few fingertips behind a villager's elbow: this shot has to show it, in plain sight and big
            //    enough to read, for at least half its length, or the film fails.
            shrine = NewestShrine(island.transform);
            if (shrine != null)
            {
                var shrineAt = ShrineCentre(shrine);
                var shrineYaw = ShrineSide(shrine, shrineAt, sayYaw);
                // Round 10's push-in sped up into the cut (a frame difference of 23 at 1719, still 15 at 1728): its turn ran at
                // one speed to the last frame and its push only slowed in the last few. Now the turn and the push share one
                // ease (ShrineEase) that comes to rest ShrineSettleFrames before the cut, so the camera all but stops over the
                // shot's last six frames.
                var pushFrames = Mathf.RoundToInt(ShrinePushSeconds * Fps);
                Action<float> shrineCamera = t =>
                {
                    var e = ShrineEase(t, pushFrames);
                    OrbitAt(shrineAt, shrineYaw + 6f * e, Mathf.Lerp(ShrinePushFrom, ShrinePushTo, e), Mathf.Lerp(0.1f, 0.07f, e));
                };
                var seen = 0;
                _steady = true;
                yield return Shot(ShrinePushSeconds, shrineCamera, at: ShrinePushSeconds * 0.8f, still: "09d-shrine", mark: "shrine",
                                  afterFrame: _ => { if (ShrineClear(shrine)) seen++; });
                _steady = false;
                Debug.Log($"[DemoCapture] Shrine: the push-in showed \"{shrine.name}\" whole, in plain sight and clear of the slips on {seen} of {pushFrames} frames" +
                          $"{(seen * 2 < pushFrames && _shrineWhy != null ? $" (last miss: {_shrineWhy})" : "")}.");
                if (seen * 2 < pushFrames)
                    _subjectFailures.Add($"shrine: the push-in showed \"{shrine.name}\" on only {seen} of {pushFrames} frames ({_shrineWhy ?? "unknown"})");
            }
            DropSightColliders();

            // 9. Time runs forward to night: lanterns and windows light up from inside the paper.
            //    Two ghost hands, the size of the rain palm, meet all but touching low over the open paper beside the island,
            //    pinch, and pull 12 cm apart over 1.2 s to the tick of a clock, in a 3 s shot held still for them: the gesture
            //    that moves time. Where they do it, and the framing they are filmed in, are chosen on screen (StretchSpot):
            //    over the pages (never past their edge into the room: round 6 filmed two specks floating beyond the far edge),
            //    on no words at all (the footer's day included, as wide as "Night N" will be), and as little as it can over the
            //    island or a rainbow, nearest the island among equals. Round 11's low framing had no such spot at all (the
            //    hands stood across "Day 1"), and round 12's answer, 74 degrees down from a metre off, made the island a flat
            //    map and the hands 3% of the frame; so the framings look down on the open left page from the reader's side
            //    at no more than 55 degrees, near enough that the hands stand at least 9% of the frame high (a gate of the
            //    film's own), the island kept in the frame. Night then eases out from
            //    the same framing, so the two are one camera move, and their labels are planned as one. The coach's own
            //    stretch hands are kept out of the sun and rainbow shots. Held still: no turn toward a speech slip here.
            //    The coach's hint slip has been down since the sun (round 15 left "They wrote about you. Pinch the Chronicle
            //    ribbon to read it." on the page under the faith answer, at twice the answer's size), and stays down here.
            var stretchAt = StretchSpot(out var stretchFraming);
            var stretchHold = StretchHold(stretchFraming);
            var nightCamera = NightFrom(stretchFraming);
            ShowGhost(GhostGesture.Stretch, stretchAt);
            var ticks = 0;
            var pullFrom = GhostHand.StretchPullFrom * GhostHand.StretchLoopSeconds;
            _steady = true;
            _handsTallest = 0f;
            var stretchIsland = 1f;
            //    The hands are held over the village now, where the villagers' slips hang: a line said under them waits
            //    (HoldLinesUnderHands) and is said again the moment the hands have gone, so no words are filmed under a hand.
            _heldUnderHands.Clear();
            _eachFrame = HoldLinesUnderHands;
            yield return Shot(GhostHand.StretchLoopSeconds, stretchHold, mark: "stretch", plan: StretchPlan(stretchFraming),
                              afterFrame: i =>
                              {
                                  // A clock ticks four times, quickening a little in loudness, while the hands pull apart.
                                  var sec = i / (float)Fps;
                                  if (ticks < 4 && sec >= pullFrom + ticks * GhostHand.StretchPullSeconds / 3f)
                                  {
                                      if (app.sound != null) app.sound.Tick(stretchAt, 0.2f + 0.05f * ticks);
                                      ticks++;
                                  }
                                  NoteHandOverPaper();
                                  NoteHandsHeight();
                                  stretchIsland = Mathf.Min(stretchIsland, IslandInFrame());
                              });
            _steady = false;
            HideGhost();
            _eachFrame = null;
            SayLinesHeldUnderHands();
            // Round 12's hands were 3% of the frame high: a stretch whose hands never stand StretchLeastHands high fails.
            Debug.Log($"[DemoCapture] Stretch: filmed {stretchFraming.Elevation:F0} degrees down; the hands stood at most {_handsTallest:P0} of the frame high.");
            if (_handsTallest < StretchLeastHands)
                _subjectFailures.Add($"stretch: the ghost hands stood at most {_handsTallest:P0} of the frame high, under {StretchLeastHands:P0}");
            // Round 9's stretch ran the island off the frame's edge: what the hands act on stays whole in the shot.
            Debug.Log($"[DemoCapture] Stretch: the island's outline was at least {stretchIsland:P0} inside the frame.");
            if (stretchIsland < StretchIslandWhole)
                _subjectFailures.Add($"stretch: only {stretchIsland:P0} of the island's outline was inside the frame, under {StretchIslandWhole:P0}");
            if (stretchFraming.Elevation > StretchMostElevation + 0.5f)
                _subjectFailures.Add($"stretch: filmed {stretchFraming.Elevation:F0} degrees down, steeper than {StretchMostElevation:F0}");
            Debug.Log($"[DemoCapture] Stretch: {ticks} clock ticks; the hands' least share over the paper while shown {(_handOverPaper <= 1f ? _handOverPaper.ToString("P0") : "n/a")}.");
            // Round 6's stretch hands floated in the dark past the page's far edge: a hand mostly off the paper fails the film.
            if (_handOverPaper < HandOverPaperLeast)
                _subjectFailures.Add($"stretch: the ghost hands were only {_handOverPaper:P0} over the paper at their worst frame");
            // The village goes to 20:00 (still up, lanterns lit) and the light runs from the stretch's own hour into night
            // over the first half of the shot, then follows the village clock. Round 20's judges (1797 to 1798): it started
            // at 16:30, so the sun dropped and long shadows fell across the page on the night's first frame, the camera
            // still where the stretch held it, and the one camera move read as a jump cut.
            var duskFrom = _day != null ? _day.Hour : HeldHour;
            if (director.Simulation != null)
                director.FastForward(Mathf.Repeat(NightHour - director.Simulation.Hour, 24f));
            //    The night wide is the lanterns' shot, and says nothing: round 11's showed "What's it like, being a farmer,
            //    Ilsa?" where the faith question belongs. Every slip is kept down through it (lines carried over from the
            //    stretch on its first frame, small talk after), the faith question too, which the village now asks after
            //    dark: it is heard (OnVillagerSpoke), the village holds its turns (FaithHoldVillage), and the close asks it.
            _faithNight = true;
            // The village's own owl waits through the night's faith scene: the one call there is the one put under the answer
            // (NoteFaithAnswer). Round 12 (A1) heard two, at 1:07.2 and 1:10.3, and neither carried.
            if (_app.sound != null) _app.sound.OwlsHeld = true;
            if (_faithAsked && FaithStillOwed()) FaithHoldVillage("for the close, the question asked before the night");
            _eachFrame = HushAllSlips;
            yield return Shot(NightSeconds, t =>
            {
                if (_day != null) _day.HourOverride = t < 0.5f ? Mathf.Lerp(duskFrom, NightHour, Ease(t / 0.5f)) : (float?)null;
                nightCamera(t);
            }, at: 3f, still: "10-night-lanterns", mark: "night", fit: true, continues: true);
            //    The faith question, answered on screen: round 12 asked "What do you think it means, Ilsa?" at dusk and cut
            //    to dawn before Ilsa could answer, and round 15 showed the answer for 1.5 s, small, in the book-wide frame and
            //    cut it off with the slip still up. The night shot runs on, wide (at most FaithMoreSeconds, held as it ended),
            //    until the question has been asked; then it cuts in to the asker and the one asked and pushes in on them
            //    (FilmFaith), which asks the question on its first frame and gives the answer once it has been read; it is
            //    held until the answer has been seen whole for FaithAnswerSeconds (a third of a second a word) and its slip
            //    has closed by itself. A question asked and never seen answered fails the film, and so does one seen whole
            //    for under FaithQuestionGate in the close.
            var faithMore = 0;
            while (!_faithAsked && faithMore < Mathf.RoundToInt(FaithMoreSeconds * Fps))
            {
                yield return Shot(1f / Fps, _ =>
                {
                    if (_day != null) _day.HourOverride = null;
                    nightCamera(1f);
                }, fit: true, continues: true);
                faithMore++;
            }
            _eachFrame = null;
            var faithClose = 0;
            if (_faithAsked && FaithStillOwed())
            {
                if (_day != null) _day.HourOverride = null;
                var asker = _faithAskerView;
                var asked = _faithAnswerer != null ? _faithAnswerer : _faithPending;
                if (asker != null && asked != null && asker != asked)
                {
                    var closeStart = _frame;
                    yield return FilmFaith(asker, asked);
                    faithClose = _frame - closeStart;
                }
                else
                {
                    // Nobody to frame the two of them by: the wide runs on as before until the answer is read and closed,
                    // and says a held answer at once.
                    _faithClosing = true;
                    _faithSayFrom = _frame;
                    var more = 0;
                    while (FaithStillOwed() && more < Mathf.RoundToInt(FaithCloseMostSeconds * Fps))
                    {
                        yield return Shot(1f / Fps, _ => nightCamera(1f), fit: true, continues: true);
                        more++;
                        faithMore++;
                    }
                    _faithClosing = false;
                }
            }
            FaithReleaseVillage();
            _faithNight = false;
            if (_app.sound != null) _app.sound.OwlsHeld = false;
            WatchFaith(director, false);
            var faithNote = _faithAsked
                ? $"{_faithAsker ?? "someone"} asked {_faithAskedOf}; {(_faithAnswerer != null ? $"{_faithAnswerer.name} answered ({_faithWords} words)" : "no answer came")}, " +
                  $"seen whole for {_faithSeen / (float)Fps:F1} s{(faithMore > 0 ? $" (the night ran {faithMore / (float)Fps:F1} s on for it)" : "")}" +
                  $"{(faithClose > 0 ? $" in a {faithClose / (float)Fps:F1} s close on the two of them" : "")}"
                : "the faith question was never asked";
            // Round 9 judged the night silent: the question was chance, and "never asked" only warned. The offline brain now
            // asks it on the first turn after the rainbow, so a film without it fails. The live relay words its own lines and
            // may never say the offline brain's sentence, so with it the miss only warns.
            if (!_faithAsked)
            {
                Debug.LogWarning($"[DemoCapture] Faith: {faithNote}.");
                if (!_liveBrain) _subjectFailures.Add($"faith: {faithNote}, so it was never answered on screen");
            }
            else if (_faithSeen < FaithAnswerFrames)
            {
                Debug.LogWarning($"[DemoCapture] Faith: {faithNote}, under {FaithAnswerSeconds:F1} s.");
                _subjectFailures.Add($"faith: the question was not answered on screen ({faithNote}, under {FaithAnswerSeconds:F1} s)");
            }
            else Debug.Log($"[DemoCapture] Faith: {faithNote}.");
            // Round 11 answered a question nobody was seen asking: the question must be seen whole in the close too.
            if (_faithAsked && _faithQuestionSeen < Mathf.RoundToInt(FaithQuestionGate * Fps))
            {
                var seenNote = $"the question \"{_faithQuestionText}\" was seen whole for {_faithQuestionSeen / (float)Fps:F1} s in the close, under {FaithQuestionGate:F1} s";
                Debug.LogWarning($"[DemoCapture] Faith: {seenNote}.");
                _subjectFailures.Add($"faith: {seenNote}");
            }

            // 10. Day 2: the village leaves the book. With no room scan the room is the paper fallback: the
            //     village raises a paper table beyond the desk's edge, then lays a rope bridge out to it plank by
            //     plank while a porter walks the planks with the next one. The camera stands back far enough to hold the
            //     island's edge, the drop past the desk and the far table together, and dollies with the build, the
            //     hint slip and the ghost hand out of the way; on day 3 it starts on the bridge and pushes in on the
            //     outpost at the far end.
            var built = director.expansion;
            if (built != null) { built.buildSeconds = BridgeSeconds; built.tableSeconds = TableRiseSeconds; }
            OpenTheRoom();
            _steady = true;
            if (director.Simulation != null)
                director.FastForward(Mathf.Repeat(8f - director.Simulation.Hour, 24f) + 0.25f);
            // Dawn, not a jump: round 7 cut from the blue night straight to full day. The bridge shot opens in the last of
            // the night (DawnFromHour, as dark as the night shot ended) and the light comes up through sunrise over its first
            // DawnSeconds, evenly as seen (DawnHour), while the paper table rises; the sun then climbs to the held morning
            // over MorningSeconds, and it holds as before.
            if (_day != null) _day.HourOverride = DawnFromHour;
            //     The room is built before the cut, not on it: round 9's bridge shot opened on two frames of black void, the
            //     room's paper floor and the far table still being made over the first frames after the crossing began. Round 14
            //     (V10) still saw the far table grow up out of the floor over the shot's first 7 frames and a blank slip unroll
            //     into "Careful on the bridge, please.": frames now run unfilmed (and unheard) until the crossing has begun, the
            //     far table stands (TableStands of its height) and no speaking villager's slip is still unrolling, at most
            //     RoomWarmFrames. The shot is shortened by the table's rise seen unfilmed, so it still ends where the build does.
            var warm = 0;
            var risenSeconds = 0f;
            if (built != null)
            {
                var begun = -1;
                var tableUp = false;
                var slipsOpen = false;
                for (; warm < RoomWarmFrames; warm++)
                {
                    if (begun < 0 && built.TryLatest(out _, out _, out _, out _)) begun = warm;
                    tableUp = built.LatestTableRisen >= TableStands;
                    slipsOpen = !SlipUnrolling(director);
                    if (begun >= 0 && warm - begun >= 2 && tableUp && slipsOpen) break;
                    yield return null;
                }
                if (begun >= 0) risenSeconds = Mathf.Min(TableRiseSeconds, built.LatestTableAge);
                var roomNote = $"[DemoCapture] Bridge: the room built over {warm} unfilmed frames before the cut" +
                             $" (the far table {built.LatestTableRisen:P0} up, {risenSeconds:F2} s of its rise unfilmed" +
                             $"{(slipsOpen ? "" : ", a slip still unrolling")})" +
                             $"{(begun < 0 ? "; no crossing had begun by then" : "")}.";
                if (begun < 0 || !tableUp || !slipsOpen) Debug.LogWarning(roomNote);
                else Debug.Log(roomNote);
            }
            var bridgeSeconds = Mathf.Max(BridgeSeconds + 0.4f, TableRiseSeconds + BridgeSeconds + 0.4f - risenSeconds);
            var bridgeStill = Mathf.Max(0.5f, TableRiseSeconds + BridgeSeconds * 0.86f - risenSeconds);
            // The vertical keeps the bridge whole: round 18's 4:5 crop kept the island and its slip and cut the bridge off
            // at the frame's edge, the crossing the shot is about out of it.
            CropWholeNext("the bridge, from the island to the far table");
            yield return Shot(bridgeSeconds, t =>
                              {
                                  if (_day != null)
                                      _day.HourOverride = DawnHour(t * bridgeSeconds);
                                  FollowBuild(t);
                                  // No new line in the bridge's last BridgeQuietTail: the push in on the outpost carries a
                                  // line said there out of the frame before it can be read (round 24: "Look how far the
                                  // bridge reaches." whole 0.5 s, then cut by the frame's edge).
                                  _quietTail = t * bridgeSeconds >= bridgeSeconds - BridgeQuietTail;
                              },
                              at: bridgeStill, still: "11-bridge", mark: "bridge",
                              plan: new ShotPath().Then(bridgeSeconds, FollowBuild).Then(4f, PushInOnOutpost));
            _quietTail = false;
            HoldDaylight();
            LogExpansion("bridge");
            director.FastForward(24f);
            yield return FilmOutpost(director);
            _steady = false;
            if (coach != null && coachWasOn) coach.SetActive(true);

            // 11. The chronicle: a pinch on the Chronicle ribbon opens the village's history.
            //     It is day 3, and the village is home: each villager stands at their own house's door, not four brim to
            //     brim at the well beside the page's words (round 11). The clock stands still while the chronicle is read
            //     (WorldsmithApp sets the director's Running off), so they stay there for the shot; a few unfilmed frames
            //     let them settle into their places first. The crowding check (NoteCrowd) holds every wide to it.
            var wasRunning = director.Running;
            director.Running = false;
            var home = ScatterHome(director);
            for (var i = 0; i < ScatterFrames; i++) yield return null;
            var ribbon = Ribbon(BookView.ChronicleId);
            if (ribbon != null) Tap(ribbon.transform, fromAbove: false);
            // A ribbon hidden from this angle is opened the way the ribbon would open it, page sound and all.
            if (app.Flow.State != ExperienceState.Reading && app.Flow.OpenChronicle() && app.sound != null)
                app.sound.PageTurn(app.book.transform.position);
            if (app.Flow.State != ExperienceState.Reading) director.Running = wasRunning;
            Debug.Log($"[DemoCapture] Chronicle: {home} villagers sent home to their doors over {ScatterFrames} unfilmed frames.");
            //     Long enough that the page is read whole before the film turns to a new page.
            Action<float> chronicleCamera = t => Orbit(-12f - 14f * t, 0.74f - 0.12f * t, 0.5f - 0.06f * t, 0.0f);
            //     Its subject is the page's day entries: the vertical crops round them, not round the island (round 26's
            //     cropped 4:5 round the island and let the whole chronicle go).
            CropSubjectNext("the chronicle's day entries", t => BookView.ChronicleOpen && t.name == "Left text" && t.GetComponentInParent<BookView>() != null);
            yield return Shot(ChronicleSeconds, chronicleCamera, at: 3.5f, still: "13-chronicle", mark: "chronicle", fit: true);

            // 12. More worlds: the same book makes more than one. Round 13's judges saw only Ember Cove ("One world"). Two
            //     other Showcase worlds rise in turn (FilmAnotherWorld), each in about four seconds: the hand pinches the New
            //     page ribbon and the page clears on camera, the turn heard with it (round 16 turned it between shots, heard
            //     and not seen); the island folds up and is named in a wide shot; then a push in on its landmark, so the
            //     worlds read as different kinds of place. Each turn is its own shot, cut to: the book as the reader sees it,
            //     looked down on from in front, with the New page tab kept in the frame (round 11's turn carried on
            //     from the chronicle shot, whose plan kept the tab off, so the ribbon was never seen).
            var newPage = typeof(WorldsmithApp).GetMethod("RequestNewPage", BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.IsNotNull(newPage, "WorldsmithApp.RequestNewPage was renamed; update the capture.");
            var others = MoreShowcaseWorlds(MoreWorldCount);
            if (others.Count < MoreWorldCount)
                _subjectFailures.Add($"more worlds: only {others.Count} other Showcase worlds to film, not {MoreWorldCount}");
            Action<float> closing = _ => chronicleCamera(1f);
            var closingFit = true;
            MoreWorld lastWorld = null;
            Action<float> lastWide = null;
            for (var k = 0; k < others.Count; k++)
            {
                var world = new MoreWorld
                {
                    Mark = MoreWorldMarks[k], Still = MoreWorldStills[k],
                    Title = others[k].title.Trim(), Seed = others[k].seed, Spec = others[k],
                };
                _moreWorlds.Add(world);
                // Round 10 filmed a black wedge of the room's floor past the desk's far right corner through both worlds (up to
                // 3.3% of the frame): the arc is turned, as little as it takes, until its whole drift keeps the frame on the desk.
                var worldAim = OnBook(-0.03f, 0.03f, -0.01f);
                Action<float, float> worldPose = (yaw, t) => OrbitAt(worldAim, yaw, 0.88f - 0.05f * t, 0.5f);
                var (yawFrom, yawTo) = YawsOnDesk(world.Mark, MoreWorldYaws[k].start, MoreWorldYaws[k].end, worldPose);
                Action<float> worldCamera = t => worldPose(Mathf.Lerp(yawFrom, yawTo, Ease(t)), t);
                // The turn: from where SearchTurnPose finds, drifting the way the wide shot will.
                _turnSide = Mathf.Sign(yawTo - yawFrom);
                Action<float> turnCamera = PlaceTurn;
                yield return FilmAnotherWorld(world, submit, newPage, turnCamera, worldCamera);
                if (world.Filmed && world.Closing != null) { closing = world.Closing; closingFit = world.ClosingFit; }
                if (world.Filmed) { lastWorld = world; lastWide = _ => worldCamera(1f); }
            }

            //     From the end page through the fade no hint is up (EndHold): round 12's film faded out on the coach's "Pinch
            //     with both hands and pull apart to move time.", which the coach put up on the fade's first frame (the fade
            //     carries on the end page's shot, so no plan took it down), and the page's help line sat on the world's name.
            //     The coach's slip, the ghost hand and the page's help line stay down to the last frame (KeepHintsOff), and a
            //     hint seen in the film's last EndHintFreeSeconds fails it (JudgeEndHints).
            HushAllSlips();
            KeepHintsOff();
            _eachFrame = EndHold;

            //     The last world's page, named, held EndPageSeconds: cut back from the push in on its landmark to its wide
            //     view, its name and seed on the page, no line up (round 11 ended fading out on a dark top-down of roofs).
            if (lastWorld != null && lastWide != null)
            {
                // The name's ink, darkened for the end (round 24 measured the footer's dim ink at 3.8:1 on the night-greyed
                // page): the book's main ink, from the end page on.
                var endName = EndNameText(lastWorld.Title);
                var endInkWas = endName != null ? endName.color : Color.clear;
                if (endName != null)
                {
                    _endInk = (endName, endInkWas);
                    endName.color = new Color(FolioPalette.Ink.r, FolioPalette.Ink.g, FolioPalette.Ink.b, endName.color.a);
                }
                var nameBefore = lastWorld.NameShown;
                yield return Shot(EndPageSeconds, lastWide, mark: "end-page", fit: true);
                var nameHeld = lastWorld.NameShown - nameBefore;
                Debug.Log($"[DemoCapture] End: {lastWorld.Title}'s named page held {EndPageSeconds:F1} s, its name whole {nameHeld / (float)Fps:F1} s of it.");
                if (nameHeld < Mathf.RoundToInt(EndPageSeconds * SubjectShare * Fps))
                    _subjectFailures.Add($"end: the name {lastWorld.Title} was whole {nameHeld / (float)Fps:F1} s of the {EndPageSeconds:F1} s hold on its page");
                closing = lastWide;
                closingFit = true;

                //     Then a cut in on the name, held EndNameSeconds: round 23's film ended on the name as a grey footer about
                //     2% of the frame high, the smallest words on its last page. The close (EndNameClose) comes in square on to
                //     the words, so the name reads level as the film's title, its ink now the book's darkest.
                var name = endName;
                var nameClose = name != null ? EndNameClose(name) : null;
                if (nameClose == null) _subjectFailures.Add($"end: no plate with the name {lastWorld.Title} under its island to close in on");
                else
                {
                    int whole = 0, frames = 0;
                    var least = float.MaxValue;
                    var tilt = 0f;
                    var contrast = 0f;
                    var measured = false;
                    float inkLum = 0f, paperLum = 0f;
                    var measureAt = Mathf.Max(2, Mathf.RoundToInt(EndNameSeconds * Fps) / 2);
                    _cropKeepText = name; // the vertical keeps the whole name in its crop (round 24 cut it to "terns of the Long")
                    CropSubjectNext($"the name {lastWorld.Title}", t => t == name);
                    yield return Shot(EndNameSeconds, nameClose, mark: "end-name", afterFrame: i =>
                    {
                        frames++;
                        least = Mathf.Min(least, LineTall(name));
                        tilt = Mathf.Max(tilt, Mathf.Abs(BaselineTilt(name)));
                        if (Showing(name) && ScreenRect(name, out var rect) && Inside(rect, TextSafe)) whole++;
                        // The name's contrast on screen, from the frame just written (this one's camera has drifted a hair).
                        if (i == measureAt && !measured) measured = MeasureNameContrast(name, out contrast, out inkLum, out paperLum);
                    });
                    Debug.Log($"[DemoCapture] End: closed in on \"{lastWorld.Title}\" for {EndNameSeconds:F1} s, its line at least {least:P1} of the frame high " +
                              $"(cap height about two thirds of it, {EndNameTall:P1} to pass), whole in the safe area {whole / (float)Fps:F1} s of it, level to {tilt:F2} degrees.");
                    Debug.Log(measured
                        ? $"[DemoCapture] End: the name's ink measured on screen at {contrast:F1}:1 against its page (ink {inkLum:F3}, paper {paperLum:F3} relative luminance; at least {Contrast.Readable:F1}:1 to pass)."
                        : "[DemoCapture] End: the name's contrast could not be measured on screen (too few pixels).");
                    if (measured && contrast < Contrast.Readable)
                        _subjectFailures.Add($"end: the name {lastWorld.Title} stood at {contrast:F1}:1 against its page, under {Contrast.Readable:F1}:1");
                    if (tilt > EndNameMostTilt)
                        _subjectFailures.Add($"end: the name {lastWorld.Title} ran {tilt:F1} degrees off level in its close, over {EndNameMostTilt:F1}");
                    if (least < EndNameTall)
                        _subjectFailures.Add($"end: the name {lastWorld.Title} stood {least:P1} of the frame high in its close, under {EndNameTall:P1}");
                    if (whole < Mathf.RoundToInt(frames * SubjectShare))
                        _subjectFailures.Add($"end: the name {lastWorld.Title} was whole in its close {whole / (float)Fps:F1} s of {EndNameSeconds:F1} s");
                    closing = _ => nameClose(1f);
                    closingFit = false;

                    //     Then the world with its name (round 24 ended on the close, a bare grey page corner): from the close
                    //     the camera draws back and up over EndRackSeconds on one S-curve, square on to the words all the way so
                    //     they stay level and whole, to one designed framing from in front of the page (EndDesigned): the name
                    //     low in the frame, the lit island whole above and beside it, the inkwell out where it can be; held, and
                    //     the fade over that. Since round 20 the name is printed under its island on the right page (it was
                    //     the left page's footer, half a book away, so the island and the name could not both stand large in
                    //     one frame). It is still smaller there than in the close, where it was read at full size.
                    var rack = EndDesigned(name, nameClose, out var rackNote);
                    var designed = rack != null;
                    if (rack == null)
                    {
                        // Rounds 25 to 30 found no level framing searching outward from the close. Then the draw back goes
                        // toward the end page's own wide (which held the name whole beside its lit island), as near the name
                        // as keeps the island whole (EndRackNear), and the wide itself only when nothing nearer holds both.
                        // Since round 31 this path is held to the same gates as the designed one below, so a film that
                        // ends here on a leaning or small name, or a cut island, fails.
                        Debug.LogWarning($"[DemoCapture] End: no designed framing holds \"{lastWorld.Title}\" low and level with its island whole above it ({rackNote}); drawing back toward the end page's wide instead, only as far as it takes.");
                        rack = EndRackNear(name, nameClose, lastWide, out var nearNote);
                        if (rack != null) rackNote = nearNote;
                        else
                        {
                            // Round 26's end: all the way back to the end page's wide.
                            Debug.LogWarning($"[DemoCapture] End: no nearer framing holds \"{lastWorld.Title}\" and its island ({nearNote}); drawing back to the end page's wide.");
                            rack = EndRackTo(nameClose, lastWide);
                            rackNote = "back to the end page's wide";
                        }
                    }
                    if (rack != null)
                    {
                        int rackWhole = 0, rackFrames = 0, islandWhole = 0, holdFrames = 0, holdIsland = 0;
                        var rackLeast = float.MaxValue;
                        var holdLeast = float.MaxValue;
                        var holdTilt = 0f;
                        var rackTilt = 0f;
                        var holdFrom = Mathf.RoundToInt(EndRackSeconds * Fps);
                        _cropKeepText = null;
                        // The vertical keeps the name and the island in one crop if one holds both; else it follows the
                        // name, square or 4:5 as the camera draws back and 9:16 over the hold, so the phone's last image is
                        // the name at a readable size (round 26 letterboxed it: a band with the name 15 px tall).
                        CropSubjectNext($"the name {lastWorld.Title}", t => t == name, follow: name, followSwitchSeconds: EndRackSeconds);
                        _plan = null;         // a plan of its own for the page's other words, as the frame widens
                        yield return Shot(EndWorldSeconds, rack, mark: "end-world", continues: true, afterFrame: k =>
                        {
                            rackFrames++;
                            rackLeast = Mathf.Min(rackLeast, LineTall(name));
                            rackTilt = Mathf.Max(rackTilt, Mathf.Abs(BaselineTilt(name)));
                            if (Showing(name) && ScreenRect(name, out var rect) && Inside(rect, TextSafe)) rackWhole++;
                            var islandOn = IslandPoints(_endIsland);
                            if (islandOn && WholeSpan(_endIsland, out _)) islandWhole++;
                            if (k < holdFrom) return;
                            // The hold: the island's box whole and EndIslandInset inside the frame, and the name's size.
                            holdFrames++;
                            if (islandOn && IslandInset(EndIslandInset, out _)) holdIsland++;
                            holdLeast = Mathf.Min(holdLeast, LineTall(name));
                            holdTilt = Mathf.Max(holdTilt, Mathf.Abs(BaselineTilt(name)));
                        });
                        Debug.Log($"[DemoCapture] End: drew back from the name to {lastWorld.Title}'s lit island over {EndRackSeconds:F1} s and held {EndWorldSeconds - EndRackSeconds:F1} s " +
                                  $"({(designed ? "one designed framing: " : "")}{rackNote}); " +
                                  $"the name whole in the safe area {rackWhole / (float)Fps:F1} s of {EndWorldSeconds:F1} s, at least {rackLeast:P1} of the frame high, level to {rackTilt:F2} degrees; " +
                                  $"the island whole in the frame {islandWhole / (float)Fps:F1} s of it; over the {holdFrames / (float)Fps:F1} s hold the name at least {holdLeast:P1} high " +
                                  $"({EndWideNameLeast:P1} to pass), level to {holdTilt:F1} degrees, the island whole {EndIslandInset:P0} inside the frame on {holdIsland} of {holdFrames} frames.");
                        // The same gates whichever way the end was found (round 30's fallback was only warned: its name 3.0%
                        // high and leaning 3.3 degrees, its island cut for a third of the move).
                        var how = designed ? "" : " (drawn back toward the end page's wide: no designed framing held)";
                        if (holdFrames > 0 && holdIsland < holdFrames)
                            _subjectFailures.Add($"end: the island of {lastWorld.Title} was whole {EndIslandInset:P0} inside the frame on only {holdIsland} of the hold's {holdFrames} frames{how}");
                        if (holdFrames > 0 && holdLeast < EndWideNameLeast)
                            _subjectFailures.Add($"end: the name {lastWorld.Title} stood {holdLeast:P1} of the frame high in the last image, under {EndWideNameLeast:P1}{how}");
                        if (rackTilt > EndNameMostTilt)
                            _subjectFailures.Add($"end: the name {lastWorld.Title} ran {rackTilt:F1} degrees off level as the camera drew back, over {EndNameMostTilt:F1}{how}");
                        if (rackWhole < Mathf.RoundToInt(rackFrames * SubjectShare))
                            _subjectFailures.Add($"end: the name {lastWorld.Title} was whole {rackWhole / (float)Fps:F1} s of the {EndWorldSeconds:F1} s draw back to its island{how}");
                        closing = _ => rack(1f);
                    }
                }
            }

            //     The film ends on a fade to black over FilmFade.FadeOutSeconds, the sound with it (FilmSound), held on the
            //     last world's named page, with no villager's line up (round 16 faded out on "Are you all right, Kesh?").
            //     The fade comes last, after every world.
            var fadeFrames = Mathf.RoundToInt(FilmFade.FadeOutSeconds * Fps);
            yield return Shot(FilmFade.FadeOutSeconds, closing, fit: closingFit, continues: true,
                              afterFrame: i => _fadeLevel = FilmFade.Level((fadeFrames - 1 - i) / (double)Fps));
            _fadeLevel = 1f;
            if (_endInk.name != null) _endInk.name.color = _endInk.was; // the book's own ink back once the film is over
            _eachFrame = null;
            _moreNow = null;
            JudgeCut();
            JudgeEndHints();
            GiveHintsBack();
            JudgeReading();
            Debug.Log($"[DemoCapture] Cuts: {_cutsJudged} measured against the frames after them; {_cutVoids} opened nearly empty.");
            Debug.Log($"[DemoCapture] Desk: the more worlds' camera tilted over its aim to stay on the desk on {_deskTiltFrames} frames (at most {_deskTiltMost:F1} degrees, held short on {_deskTiltHeld} to keep the book framed), " +
                      $"drawn in on {_deskInFrames} frames (at most {_deskInMost:F2} m, held short on {_deskInHeld} to keep the book framed); " +
                      $"the turn shots panned onto the desk on {_deskPanFrames} frames (at most {_deskPanMost:F1} degrees; on {_deskPanShort} the floor along the edges stayed over {DeskPanAim:P1}, the pan held by the book's framing or its most); " +
                      $"{_deskVoidFrames} frames checked for floor past the desk's edge in a corner, at worst {_deskVoidWorst:P1} of the frame" +
                      $"{(_deskVoidWorstShot != null ? $" ({_deskVoidWorstShot})" : "")}.");
            LogDeskFloor();
            LogTurnBook();
            Debug.Log($"[DemoCapture] Void: {_voidFrames} frames checked for empty black in the top band and the corners, at worst {_voidWorst:P1} of the frame" +
                      $"{(_voidWorstShot != null ? $" ({_voidWorstShot})" : "")}; {_voidFailed.Count} shots over {FrameVoid.MostShare:P1}.");

            FinishCrop();
            LogTextCheck();
            LogSlipMotion();
            LogSubjects();
            Debug.Log($"[DemoCapture] Crowding: heads looked at in {_crowdFrames} wide frames, overlapping in {_crowdSeen}; " +
                      $"{_crowdLasting.Count} pairs lasted more than {Worldsmith.Core.Design.Crowding.HeadOverlapFrames} frames" +
                      $"{(_crowdLasting.Count > 0 ? ": " + string.Join("; ", _crowdLasting) : "")}.");
            LogWantedStills();
            FolioAudio.Played -= NoteSoundForStills;
            VillagerView.SlipCamera = null;
            BiomeDressing.CaravanOnCue = false;
            GhostHand.ViewCamera = null;
            Time.captureFramerate = 0;
            Time.timeScale = 1f;
            FilmShadows(false);
            // The soundtrack is written even when it is flawed (to listen to); then a flawed one fails the test here.
            // A flawed soundtrack's failure waits for the others (round 18: the sound's Assert.Fail came first and hid the
            // caravan's cut in the same film), so one film names every failure.
            string wav = null, soundFailure = null;
            try { wav = _sound.Finish(Path.Combine(root, "audio.wav"), _frame); }
            catch (AssertionException e) { soundFailure = e.Message; }
            Debug.Log($"[DemoCapture] Wrote {_frame} frames to {_frames}, stills to {_stills} and the soundtrack to {wav ?? "nowhere"}.");
            Assert.Greater(_frame, Fps * 30, "Too few frames were written.");
            // Words the film cut, covered or crashed together for more than a moment fail it too, so a bad film can't ship
            // quietly; the log lines above name each one with its shot and frame.
            // So do a label taken down mid-shot (the shot's plan missed it) and a gaze that rests on the wrong villager.
            var failures = new List<string>();
            if (_textLasting.Count > 0)
                failures.Add($"Text: {_textLasting.Count} problems lasted more than {LastingFrames} frames or showed in a shot's first {OpeningFrames}: {string.Join("; ", _textLasting)}");
            if (_labelDrops.Count > 0)
                failures.Add($"Labels: {_labelDrops.Count} taken down mid-shot: {string.Join("; ", _labelDrops)}");
            failures.AddRange(_subjectFailures);
            if (soundFailure != null) failures.Add(soundFailure.Replace("[DemoCapture] ", ""));
            if (_crowdLasting.Count > 0)
                failures.Add($"Crowding: {_crowdLasting.Count} pairs of villagers' heads overlapped by more than {Worldsmith.Core.Design.Crowding.HeadOverlapMost:P0} " +
                             $"for more than {Worldsmith.Core.Design.Crowding.HeadOverlapFrames} frames in a wide: {string.Join("; ", _crowdLasting)}");
            if (_slipJumps.Count > 0)
                failures.Add($"Slip motion: {_slipJumps.Count} times a whole slip moved more than {SlipMotion.MostShare:P0} of the frame's width in one frame: {string.Join("; ", _slipJumps)}");
            if (failures.Count > 0) Assert.Fail("[DemoCapture] " + string.Join(" | ", failures));
        }

        /// <summary>What the village has built beside the book, so a bridge that doesn't show can be explained.</summary>
        private void LogExpansion(string when)
        {
            var built = _app.director.expansion;
            if (built == null) { Debug.Log($"[DemoCapture] {when}: no expansion view."); return; }
            var island = _app.director.island != null ? _app.director.island.transform.position : Vector3.zero;
            Debug.Log($"[DemoCapture] {when}: island at {island.ToString("F3")}, {built.transform.childCount} crossings");
            foreach (Transform child in built.transform)
            {
                var b = new Bounds(child.position, Vector3.zero);
                var n = 0;
                foreach (var r in child.GetComponentsInChildren<Renderer>()) { if (n++ == 0) b = r.bounds; else b.Encapsulate(r.bounds); }
                Debug.Log($"[DemoCapture]   {child.name}: active {child.gameObject.activeInHierarchy}, {n} renderers, centre {b.center.ToString("F3")}, size {b.size.ToString("F3")}");
            }
        }

        /// <summary>Where the atlas, its pages and the island are, so a film that misses them can be explained.</summary>
        private void LogSet(string when)
        {
            var book = _app.book.transform;
            Debug.Log($"[DemoCapture] {when}: anchor {_anchor.position:F3} up {_anchor.up:F2}, atlas {book.position:F3}, state {_app.Flow.State}");
            foreach (var r in book.GetComponentsInChildren<Renderer>(true))
            {
                if (!r.name.Contains("page") && !r.name.Contains("Cover") && !r.name.Contains("table")) continue;
                Debug.Log($"[DemoCapture]   {r.name}: shown {r.enabled && r.gameObject.activeInHierarchy}, top {r.bounds.max.y:F3}, size {r.bounds.size:F3}, shader {(r.sharedMaterial != null ? r.sharedMaterial.shader.name : "none")}");
            }
            var island = _app.director != null && _app.director.island != null ? _app.director.island.transform : null;
            if (island != null)
            {
                var rs = island.GetComponentsInChildren<Renderer>();
                Debug.Log($"[DemoCapture]   island at {island.position:F3} with {rs.Length} renderers");
            }
        }

        /// <summary>A plain walnut table, lit evenly (PaintDesk), so the paper reads the way it does on a real desk.</summary>
        private void BuildSet()
        {
            var table = GameObject.CreatePrimitive(PrimitiveType.Cube);
            table.name = "Capture table";
            _table = table.transform;
            UnityEngine.Object.Destroy(table.GetComponent<Collider>());
            // The table rides with the atlas, its top just under the open cover (1.3 cm below the pages' base),
            // so it can never slice through the pages or the island.
            table.transform.SetParent(_app.book.transform, false);
            table.transform.localPosition = new Vector3(0f, -0.0145f - 0.02f, 0f);
            table.transform.localRotation = Quaternion.identity;
            // Wide enough that no shot, however low, sees past its edge into the clear colour (a black band
            // along the top of low shots, a black corner in the wide ones).
            table.transform.localScale = new Vector3(TableSize, 0.04f, TableSize);
            var r = table.GetComponent<Renderer>();
            r.sharedMaterial = FolioMaterials.Paper;
            PaintDesk(r, _app.book.transform.position);

            var go = new GameObject("Capture camera");
            _cam = go.AddComponent<Camera>();
            _cam.clearFlags = CameraClearFlags.SolidColor;
            // Should anything still show past the table, it is the table's own colour seen far off, not black.
            _cam.backgroundColor = new Color(DeskColour.r * DeskHorizon, DeskColour.g * DeskHorizon, DeskColour.b * DeskHorizon);
            _cam.fieldOfView = 32f;
            _cam.aspect = FrameW / (float)FrameH; // frames and stills are both 16:9
            _cam.nearClipPlane = 0.01f;
            _cam.farClipPlane = TableSize * 1.5f;
            _cam.allowMSAA = true;
            _cam.enabled = false; // rendered by hand, once per captured frame

            // The player's head, as the app sees it: Camera.main. It renders nothing worth keeping (a tiny
            // texture, no layers), but gaze, cards and labels turn to it, so it rides along with the film camera.
            var head = new GameObject("Capture viewer") { tag = "MainCamera" };
            _viewer = head.AddComponent<Camera>();
            _viewer.cullingMask = 0;
            _viewer.clearFlags = CameraClearFlags.SolidColor;
            _viewer.nearClipPlane = 0.01f;
            _viewer.farClipPlane = TableSize * 1.5f;
            _viewer.targetTexture = new RenderTexture(32, 32, 16);

            FilmShadows(true);

            _frameRt = new RenderTexture(FrameW, FrameH, 24, RenderTextureFormat.ARGB32) { antiAliasing = 8 };
            _stillRt = new RenderTexture(StillW, StillH, 24, RenderTextureFormat.ARGB32) { antiAliasing = 8 };
            _frameTex = new Texture2D(FrameW, FrameH, TextureFormat.RGB24, false);
            _stillTex = new Texture2D(StillW, StillH, TextureFormat.RGB24, false);
        }

        /// <summary>
        /// Runs for the given seconds of game time, moving the camera and writing a frame each step.
        /// Before the first frame the book's labels (tabs, hints, page words) are decided for the whole shot from its own
        /// camera path (PlanLabels): <paramref name="plan"/> when given (a shot whose camera move carries on into the next,
        /// or whose move does more than place the camera), else <paramref name="move"/> itself. A shot that
        /// <paramref name="continues"/> the one before it (the same camera move, filmed in pieces) keeps that shot's plan.
        /// <paramref name="afterFrame"/> runs on each frame once the app has run it, with the frame's index in the shot.
        /// </summary>
        private IEnumerator Shot(float seconds, Action<float> move, float at = -1f, string still = null, string mark = null, bool fit = false,
                                 ShotPath plan = null, bool continues = false, Action<int> afterFrame = null)
        {
            // Where each shot starts, by frame, so the trailer can be cut from the film without guessing: every cut, not
            // only the marked ones (round 11's shots.txt left out five hard cuts, the night close and the coda's inner
            // shots among them). A cut with no mark of its own is named for the marked shot before it, numbered:
            // "night.1", "night.2". A marked shot that carries on the one before is still written, as before.
            if (mark != null) { _shotName = mark; _shotPart = 0; _markFrame = _frame; }
            if (mark != null || !continues)
            {
                var label = mark ?? $"{_shotName}.{++_shotPart}";
                _shotLabel = label;
                File.AppendAllText(Path.Combine(Path.GetDirectoryName(_frames), "shots.txt"), $"{label} {_frame}\n");
                StartCrop(label);
                // The soundtrack is checked for a click on every one of these (FilmSound.MarkCut, FilmSplice).
                if (_sound != null) _sound.MarkCut(_frame);
            }
            if (!continues) _shotStart = _frame; // a cut: the text check holds the next OpeningFrames frames to no problem at all
            var frames = Mathf.RoundToInt(seconds * Fps);
            var stillFrame = at >= 0f ? Mathf.RoundToInt(at * Fps) : -1;
            var stillPending = still != null && stillFrame >= 0 && stillFrame < frames;
            if (!continues || _plan == null) PlanLabels(plan ?? new ShotPath().Then(seconds, move, fit));
            for (var i = 0; i < frames; i++)
            {
                move(frames > 1 ? i / (float)(frames - 1) : 1f);
                // The ghost hand is the film's own: shown only where the film puts it (ShowGhost), so the coach's
                // demonstrations can't land on a seed card, lie across the village or crown the rainbow.
                if (!_ghostOn && GhostHand.Current != null) GhostHand.Current.Hide();
                // Slips snap into the frame only on a cut; a shot that carries on the one before (the gaze's run-on) eases
                // them, so a slip never jumps mid-shot (round 12 snapped one as the gaze's run-on began).
                if (!_steady) KeepSlipsInFrame(snap: i == 0 && !continues);
                // A wide shot keeps the book's tabs and page words inside the frame (FitBook). It settles at once on a
                // cut, but a shot that carries on the one before it eases in from where that one left the camera (round 11
                // jumped from the stretch's framing to night's on the first night frame), and a shot without it lets go.
                if (fit) FitBook(snap: i == 0 && !continues);
                else LetGoOfFit();
                KeepOnDesk(snap: i == 0 && !continues);
                PushInOnBook(snap: i == 0 && !continues);
                PanOntoDesk(snap: i == 0 && !continues);
                Follow();
                // On a cut the slips on show pick their spots afresh for the new frame, rather than keep the spot they had
                // for the last shot's view until their next check (the rainbow gate allows a slip two frames on the arc).
                if (i == 0 && !continues) VillagerView.PlaceSlipsAgain();
                if (_sound != null) _sound.Follow(_cam.transform, Subject());
                // Let the app run its frame first (WaitForEndOfFrame never fires in a batch-mode editor), its village taking
                // no turn while a line on screen is still being read (NoteReading).
                HoldTurnsForReading(_holdForReading || _quietTail);
                yield return null;
                HoldTurnsForReading(false);
                // A speech slip the frame's edge would cut comes down rather than be filmed in half; the page's own words,
                // hints and tabs keep to the shot's plan (KeepLabelsToPlan).
                HushCutSlips();
                _eachFrame?.Invoke();
                if (_faithWatching) HoldFaithAnswer();
                KeepLabelsToPlan();
                if (fit) NoteSubjects();
                if (fit) NoteCrowd();
                if (fit) _cropBook = true;
                CheckText();
                NoteReading();
                NoteHints();
                CheckSlipMotion();
                if (_faithWatching) NoteFaithAnswer();
                afterFrame?.Invoke(i);
                NoteCropFollow();
                Write(_frameRt, _frameTex, Path.Combine(_frames, $"f{_frame++:00000}.jpg"), jpg: true);
                NoteCutLight();
                NoteDeskVoid();
                NoteVoid();
                if (_sound != null) _sound.Keep = true; // this frame's sound goes with this frame
                // Never a still on a slip mid-roll (round 14 saved 09-villagers-close on a blank rolling card): it waits until
                // every slip on show is whole or gone, as long as the shot lasts.
                if (stillPending && i >= stillFrame && !SlipsRolling())
                {
                    Still(still);
                    stillPending = false;
                    if (i > stillFrame) Debug.Log($"[DemoCapture] Still: {still} waited {i - stillFrame} frames for a slip to finish rolling.");
                }
                WantedStills();
                _planAt++;
            }
            if (stillPending)
                Debug.LogWarning($"[DemoCapture] Still: {still} not saved: a slip was still rolling from its frame to the shot's end.");
        }

        /// <summary>
        /// A shot's camera path for planning its labels: one or more parts in turn, each so many seconds of a camera move
        /// (given t from 0 to 1 over the part) with or without FitBook, as Shot would film them. A move used here only
        /// places the camera (and the capture's own aim fields, which planning puts back): no sound, no gestures, no light.
        /// </summary>
        private sealed class ShotPath
        {
            public readonly List<(int frames, Action<float> move, bool fit)> Parts = new List<(int, Action<float>, bool)>();

            public ShotPath Then(float seconds, Action<float> move, bool fit = false)
            {
                Parts.Add((Mathf.Max(1, Mathf.RoundToInt(seconds * Fps)), move, fit));
                return this;
            }

            public int Frames
            {
                get
                {
                    var n = 0;
                    foreach (var part in Parts) n += part.frames;
                    return n;
                }
            }
        }

        private Vector2 _nudge; // degrees of yaw and pitch added to the shot's aim to keep speech in frame
        private float _nudgeEase; // how far a let-go of that turn has eased in (0 to 1)
        private const int NudgeEaseFrames = 6;

        /// <summary>
        /// Turns the camera a little (at most 10 degrees, eased) when a speech slip that is partly in frame
        /// would be cut by an edge, so the words stay inside the safe area. Measured from the shot's own aim
        /// every frame, so it settles instead of chasing itself; slips well out of frame are left alone.
        /// </summary>
        private void KeepSlipsInFrame(bool snap)
        {
            var goal = Vector2.zero;
            var villagers = _app != null && _app.director != null ? _app.director.Villagers : null;
            if (villagers != null)
            {
                var hFov = Camera.VerticalToHorizontalFieldOfView(_cam.fieldOfView, _cam.aspect);
                foreach (var v in villagers)
                {
                    if (v == null) continue;
                    // The words they say, and the "!" they hold up when they notice the giant (round 5 cut it at the edge).
                    if (v.Speaking) KeepInSafeArea(v.SpeechCentre, hFov, ref goal);
                    // The "!" is a big sign at the gaze's range: its corners, not just its middle, stay in (round 8 cut its top).
                    foreach (var mark in v.GetComponentsInChildren<TMP_Text>())
                    {
                        if (mark == null || mark.name == "Caption" || !Showing(mark)) continue;
                        KeepInSafeArea(mark.transform.position, hFov, ref goal);
                        _markCorners.Clear();
                        if (TextCorners(mark, _markCorners))
                            foreach (var c in _markCorners) KeepInSafeArea(c, hFov, ref goal, MarkSafe, MarkSafe);
                    }
                }
            }
            goal = Vector2.ClampMagnitude(goal, 10f);
            if (snap)
            {
                _nudge = goal;
                _nudgeEase = 0f;
            }
            else
            {
                // Turning to keep words in goes at once, as before. Letting go (the goal less of a turn than the one held)
                // eases in over NudgeEaseFrames: round 14's rain close let go of a 10 degree turn as its line rolled up,
                // its first frame the fastest (one frame's change jumped from 2.8 to 20.1).
                var step = Vector2.Lerp(_nudge, goal, 0.15f) - _nudge;
                if (goal.sqrMagnitude < _nudge.sqrMagnitude - 1e-4f)
                {
                    _nudgeEase = Mathf.Min(1f, _nudgeEase + 1f / NudgeEaseFrames);
                    step *= _nudgeEase;
                }
                else _nudgeEase = 0f;
                _nudge += step;
            }
            if (_nudge.sqrMagnitude < 1e-6f) return;
            var t = _cam.transform;
            t.rotation = Quaternion.AngleAxis(_nudge.x, _anchor.up) * Quaternion.AngleAxis(_nudge.y, t.right) * t.rotation;
        }

        /// <summary>
        /// Widens the turn (degrees of yaw and pitch) KeepSlipsInFrame wants so the point sits inside the safe area
        /// (<paramref name="safeX"/>, <paramref name="safeY"/> in from the edges; SafeX and SafeY when not given).
        /// </summary>
        private void KeepInSafeArea(Vector3 at, float hFov, ref Vector2 goal, float safeX = SafeX, float safeY = SafeY)
        {
            var p = _cam.WorldToViewportPoint(at);
            if (p.z <= 0f || p.x < -0.3f || p.x > 1.3f || p.y < -0.3f || p.y > 1.3f) return;
            var dx = p.x < safeX ? p.x - safeX : p.x > 1f - safeX ? p.x - (1f - safeX) : 0f;
            var dy = p.y < safeY ? p.y - safeY : p.y > 1f - safeY ? p.y - (1f - safeY) : 0f;
            var yaw = dx * hFov;
            var pitch = -dy * _cam.fieldOfView;
            if (Mathf.Abs(yaw) > Mathf.Abs(goal.x)) goal.x = yaw;
            if (Mathf.Abs(pitch) > Mathf.Abs(goal.y)) goal.y = pitch;
        }

        // A slip's centre is kept this far in from the edges (as a fraction of the frame), which leaves room
        // for the slip itself on either side.
        private const float SafeX = 0.2f, SafeY = 0.16f;
        // A held-up mark's corners are kept this far in (TextSafe and a little more).
        private const float MarkSafe = 0.05f;
        private readonly List<Vector3> _markCorners = new List<Vector3>();

        private bool _ghostOn;   // the film is showing the ghost hand on purpose this shot
        private Transform _ghostOver; // what the ghost hand acts on, when it follows something (a villager)
        // What the film's subject checks found wrong (the wrong villager watched): each fails the film at the end.
        private readonly List<string> _subjectFailures = new List<string>();
        /// <summary>Frames in a row the gaze shot may watch someone other than its hero (or no one, once noticed) before it fails.</summary>
        private const int WrongGazeFrames = 6;

        // ---- the seed choice ---------------------------------------------------------------------------------
        private const float SeedShotSeconds = 2.0f;  // the push-in, the pinch and a beat on the pressed card
        private const float SeedPushSeconds = 1.2f;  // the push-in itself, eased
        private const float SeedHandAt = 0.45f;      // when the ghost hand starts to reach in, seconds into the shot
        private const float SeedPressAt = 0.47f;     // where in the hand's loop (GhostHand.LoopSeconds) the pinch has closed
        private const float SeedYaw = -6f;           // a little from the reader's left, so the hand from the right is seen whole
        private const float SeedElevation = 50f;     // degrees above the page: the cards lean back 18 degrees off it, so their faces read
        private const float SeedSafe = 0.14f;        // the cards are kept this far in from the frame's edges when pushed in
        private const float SeedFarther = 0.22f;     // metres further back along the same line the shot cuts in at

        /// <summary>The seed card on the page that carries <paramref name="seed"/>, or null.</summary>
        private CardView SeedCard(string seed)
        {
            var island = _app.director != null && _app.director.island != null ? _app.director.island.transform : null;
            foreach (var c in CardView.Live)
                if (c != null && c.Text == seed && (island == null || !c.transform.IsChildOf(island))) return c;
            return null;
        }

        /// <summary>
        /// The seed shot's camera: aimed at the middle of the seed cards on the page, from the reader's side and
        /// SeedElevation up, as near as keeps every card's face SeedSafe inside the frame (<paramref name="near"/>), cutting
        /// in SeedFarther further back along the same line (<paramref name="far"/>) to push in from.
        /// </summary>
        private void SeedFraming(out Vector3 aim, out Vector3 near, out Vector3 far)
        {
            var corners = new Vector3[4];
            var points = new List<Vector3>();
            var island = _app.director != null && _app.director.island != null ? _app.director.island.transform : null;
            foreach (var c in CardView.Live)
            {
                if (c == null || string.IsNullOrEmpty(c.Text) || (island != null && c.transform.IsChildOf(island))) continue;
                c.FaceCorners(corners);
                points.AddRange(corners);
            }
            if (points.Count == 0) points.Add(OnBook(0.18f, 0.03f, 0.05f)); // no cards: the right page's middle
            var sum = Vector3.zero;
            foreach (var p in points) sum += p;
            aim = sum / points.Count;
            var up = _anchor.up;
            var flat = Quaternion.AngleAxis(SeedYaw, up) * -_anchor.forward;
            var dir = (flat * Mathf.Cos(SeedElevation * Mathf.Deg2Rad) + up * Mathf.Sin(SeedElevation * Mathf.Deg2Rad)).normalized;
            // Start close, then draw back along the line until every card corner is inside the frame with SeedSafe to spare.
            _cam.transform.position = aim + dir * 0.2f;
            _cam.transform.LookAt(aim, up);
            var pull = PullNeeded(points, SeedSafe);
            near = aim + dir * (0.2f + Mathf.Max(0f, pull));
            far = near + dir * SeedFarther;
        }
        private string _shotName = "opening";
        private int _markFrame;   // the frame the last marked shot began on

        // ---- stills chosen by what is on screen ----------------------------------------------------------------------
        // Round 14's judges asked for four moments the capture never saved, each found here by what is happening rather than
        // by a frame number, so they stay on their moment as the film around them changes: the faith close with the answer
        // whole (about 1:10, frame 2100), the leaf mid-turn with the old island still on it (2678), the Glass Reef's push in
        // at the height of its sing (2763) and the caravan crossing (3000). Like every still, none is saved while a slip is
        // mid-roll.
        private readonly HashSet<string> _wantedTaken = new HashSet<string>();
        private int _glassFrame = -1;   // the frame the Glass Reef sang on (its glass struck), or -1
        private int _reefStillWaited;   // frames still 17 passed over for something cut at an edge
        private EdgeGuard _landmarkGuard; // the landmark push in's edge guard while it films, or null
        /// <summary>Seconds the faith answer must have stood whole before its still.</summary>
        private const float FaithStillAfter = 1.5f;
        /// <summary>How far through the new page's turn the leaf's still is taken: the leaf 50 to 77 degrees up, the old island
        /// on it and seen, never upright (round 15, V4: still 16 was saved at 2653 on the upright leaf, the island hidden). A
        /// frame a little short of the window is taken when the next would already be past it (LeafStillEarly).</summary>
        private const float LeafStillAt = 0.28f, LeafStillUntil = 0.43f, LeafStillEarly = 0.15f;
        /// <summary>Seconds after the glass is struck that the reef's sing is at its height (CrystalSing's swell).</summary>
        private static readonly float ReefStillAfter = Worldsmith.Core.Design.CrystalSing.SwellRise +
                                                       0.5f * (Worldsmith.Core.Design.CrystalSing.SwellHold + Worldsmith.Core.Design.CrystalSing.SwellSpread);
        /// <summary>Seconds into the caravan's shot for its still: the camels mid-dune.</summary>
        private const float CaravanStillAt = 1.25f;
        private static readonly string[] WantedNames = { "15-faith-answer", "16-leaf-turn", "17-reef-sing", "18-caravan" };

        private void NoteSoundForStills(FolioAudio.Heard h)
        {
            if (h.Name == "Glass" && _glassFrame < 0) _glassFrame = _frame;
        }

        /// <summary>After each frame is written: saves any of the wanted stills whose moment it is.</summary>
        private void WantedStills()
        {
            if (_app == null) return;
            var book = _app.book;
            // The leaf's still first: the turn lasts a dozen frames and the old world's villagers ride the leaf, so a slip
            // still rolling on them is part of the picture, not a blank card (round 25's film never saved this one).
            Want("16-leaf-turn", book != null && book.NewPageTurning && book.OldWorldOnLeaf != null && LeafStillNow(book));
            if (SlipsRolling()) return;
            var written = _frame - 1;
            Want("15-faith-answer", _faithClosing && FaithAnswerUp && _faithAnswerer != null && SlipWhole(_faithAnswerer) &&
                                    _faithSeen >= Mathf.RoundToInt(FaithStillAfter * Fps));
            // The reef's still on a clean frame (round 16, V3: still 17 was saved on a building cut by the right edge and a
            // roof by the bottom): from the sing's height, the first frame of the push in with no building or villager cut by
            // any edge (EdgeCutNow, as the edge guard measures it), as late as the push's end.
            var reefAt = _glassFrame + Mathf.RoundToInt(ReefStillAfter * Fps);
            if (_glassFrame >= 0 && written >= reefAt && _landmarkGuard != null && !_wantedTaken.Contains("17-reef-sing"))
            {
                if (EdgeCutNow(topOrBottom: true) != null) _reefStillWaited++;
                else
                {
                    Want("17-reef-sing", true);
                    if (_reefStillWaited > 0) Debug.Log($"[DemoCapture] Still: 17-reef-sing waited {_reefStillWaited} frames for one with nothing cut at an edge.");
                }
            }
            var caravanAt = _markFrame + Mathf.RoundToInt(CaravanStillAt * Fps);
            Want("18-caravan", _shotName == "caravan" && written >= caravanAt && written <= caravanAt + Fps);
        }

        /// <summary>Whether the frame just written is the leaf's still: in the window, or a little short of it when the next
        /// frame (one film frame on, at the leaf's own pace) would already be past it.</summary>
        private static bool LeafStillNow(Worldsmith.Book.BookView book)
        {
            var e = book.NewPageTurn;
            if (e >= LeafStillAt && e < LeafStillUntil) return true;
            if (e < LeafStillEarly || e >= LeafStillAt) return false;
            var step = Mathf.Min(Mathf.Max(Time.timeScale, 1f) / Fps, Worldsmith.Core.Design.Motion.MaxDeltaTime);
            return book.NewPageTurnAfter(step) >= LeafStillUntil;
        }

        private void Want(string name, bool ready)
        {
            if (!ready || _wantedTaken.Contains(name)) return;
            _wantedTaken.Add(name);
            Still(name);
            Debug.Log($"[DemoCapture] Still: {name} at frame {_frame - 1}.");
        }

        private void LogWantedStills()
        {
            foreach (var name in WantedNames)
                if (!_wantedTaken.Contains(name))
                    Debug.LogWarning($"[DemoCapture] Still: {name} was never saved; its moment never came with no slip mid-roll" +
                                     $"{(name == "17-reef-sing" ? " and nothing cut at an edge" : "")}.");
        }

        /// <summary>Whether any villager's slip is mid-roll, opening or closing (VillagerView.SlipRolling).</summary>
        private bool SlipsRolling()
        {
            var villagers = _app != null && _app.director != null ? _app.director.Villagers : null;
            if (villagers == null) return false;
            foreach (var v in villagers) if (v != null && v.SlipRolling) return true;
            return false;
        }
        private string _shotLabel = "opening"; // the cut now filming as shots.txt names it ("night", "night.2")

        // ---- crowding -------------------------------------------------------------------------------------------
        // In every wide (a shot that keeps the book in frame), each pair of standing villagers on screen is measured: each
        // head as a box on screen (a ball as wide as the figure's body, just under the head's top), and the share of the
        // smaller box the other covers. Two heads over Crowding.HeadOverlapMost for more than Crowding.HeadOverlapFrames
        // frames in a row fail the film (round 11's chronicle shot showed four villagers brim to brim at the well).

        /// <summary>Unfilmed frames for villagers sent home before the chronicle to walk the last of the way into their places.</summary>
        private const int ScatterFrames = 10;
        private readonly Dictionary<string, int> _crowdRuns = new Dictionary<string, int>();
        private readonly HashSet<string> _crowdNow = new HashSet<string>();
        private readonly List<string> _crowdGone = new List<string>();
        private readonly List<string> _crowdLasting = new List<string>();
        private readonly List<(VillagerView view, Rect box)> _heads = new List<(VillagerView, Rect)>();
        private int _crowdFrames, _crowdSeen;

        /// <summary>
        /// Sends every villager with a home to its door cell (VillageSimulation.DoorCell), its walk dropped, and puts
        /// the figure there at once; the view then takes its own place in the cell, clear of walls and of the others.
        /// Returns how many were sent.
        /// </summary>
        private static int ScatterHome(WorldDirector director)
        {
            var sim = director != null ? director.Simulation : null;
            var world = director != null ? director.CurrentWorld : null;
            var island = director != null ? director.island : null;
            if (sim == null || world == null || island == null) return 0;
            var sent = 0;
            foreach (var v in director.Villagers)
            {
                if (v == null || v.State == null || v.State.Plan == null) continue;
                var house = world.FindStructure(v.State.Plan.home);
                if (house == null) continue;
                var cell = sim.DoorCell(house.cell);
                v.State.Path.Clear();
                v.State.Cell = cell;
                if (v.transform.parent == island.transform)
                    v.transform.localPosition = island.CellToLocal(cell) + Vector3.up * island.TopY;
                sent++;
            }
            return sent;
        }

        /// <summary>One wide frame's look at the villagers' heads (see the crowding note above).</summary>
        private void NoteCrowd()
        {
            _crowdFrames++;
            _heads.Clear();
            foreach (var v in VillagerView.Live)
            {
                if (v == null || !v.isActiveAndEnabled) continue;
                var r = v.FootRadius;
                var up = v.transform.up;
                // Standing: the head's top is at least a body's width over the feet (a doll still rising isn't yet a head).
                if (!(r > 0f) || Vector3.Dot(v.HeadTop - v.transform.position, up) < 2f * r) continue;
                var centre = v.HeadTop - up * r;
                var c = _cam.WorldToViewportPoint(centre);
                if (c.z <= _cam.nearClipPlane || c.x < 0f || c.x > 1f || c.y < 0f || c.y > 1f) continue;
                var e = _cam.WorldToViewportPoint(centre + _cam.transform.right * r);
                var f = _cam.WorldToViewportPoint(centre + _cam.transform.up * r);
                var rx = Mathf.Abs(e.x - c.x);
                var ry = Mathf.Abs(f.y - c.y);
                _heads.Add((v, Rect.MinMaxRect(c.x - rx, c.y - ry, c.x + rx, c.y + ry)));
            }
            _crowdNow.Clear();
            for (var a = 0; a < _heads.Count; a++)
                for (var b = a + 1; b < _heads.Count; b++)
                {
                    var p = _heads[a].box;
                    var q = _heads[b].box;
                    if (!Worldsmith.Core.Design.Crowding.HeadsCrowd(p.xMin, p.yMin, p.xMax, p.yMax, q.xMin, q.yMin, q.xMax, q.yMax)) continue;
                    var one = _heads[a].view.name;
                    var two = _heads[b].view.name;
                    var key = $"{_shotName}: {(string.CompareOrdinal(one, two) < 0 ? one + " and " + two : two + " and " + one)}";
                    _crowdNow.Add(key);
                    _crowdRuns.TryGetValue(key, out var run);
                    _crowdRuns[key] = ++run;
                    if (run == 1) _crowdSeen++;
                    if (run > Worldsmith.Core.Design.Crowding.HeadOverlapFrames && !_crowdLasting.Contains(key))
                    {
                        _crowdLasting.Add(key);
                        var share = Worldsmith.Core.Design.Crowding.OverlapShare(p.xMin, p.yMin, p.xMax, p.yMax, q.xMin, q.yMin, q.xMax, q.yMax);
                        Debug.LogWarning($"[DemoCapture] Crowding: lasting, fails the film: {key}, heads overlapping {share:P0} (frames {_frame - run + 1} to {_frame}).");
                    }
                }
            _crowdGone.Clear();
            foreach (var key in _crowdRuns.Keys) if (!_crowdNow.Contains(key)) _crowdGone.Add(key);
            foreach (var key in _crowdGone) _crowdRuns.Remove(key);
        }
        private int _shotPart;   // cuts since the last marked shot, for the names of unmarked ones in shots.txt

        private void ShowGhost(GhostGesture gesture, Vector3 at)
        {
            _ghostOn = true;
            _ghostOver = null;
            GhostHand.Ensure().Show(gesture, at);
        }

        private void ShowGhost(GhostGesture gesture, Transform follow, Vector3 offset)
        {
            _ghostOn = true;
            _ghostOver = follow;
            GhostHand.Ensure().Show(gesture, follow, offset);
        }

        /// <summary>
        /// The ghost hand pinches a card by its outer corner (GhostHand.ShowPinch), following it as it lifts: its words are
        /// checked like any others, so a hand that lies over them fails the film (round 12 let the pinched card's own words
        /// lie under the hand).
        /// </summary>
        private void ShowGhostOnCard(CardView card)
        {
            _ghostOn = true;
            _ghostOver = null;
            GhostHand.Ensure().ShowPinch(card);
        }

        private void HideGhost()
        {
            _ghostOn = false;
            _ghostOver = null;
            if (GhostHand.Current != null) GhostHand.Current.Hide();
        }

        /// <summary>
        /// How high above a villager's feet the ghost hand's pinch goes: just over the paper doll's head, and at least
        /// 4 cm over every roof along the way the hand reaches in from (the reader's side, as far as the house-sized hand
        /// on a villager, GhostHand.VillagerScale, and its reach in), so the hand hovers over the village instead of lying in
        /// it. False when that would be more than 15 cm up: then no hand is shown.
        /// </summary>
        private bool PinchHeight(VillagerView v, Vector3 readerDir, out float height)
        {
            var feet = v.transform.position;
            height = Vector3.Dot(v.HeadTop - feet, _anchor.up) + 0.025f;
            var reach = Vector3.ProjectOnPlane(readerDir, _anchor.up).normalized * (0.17f * GhostHand.VillagerScale + 0.03f);
            foreach (var b in BuildingBoxes())
            {
                // Distance on the table from the building to the line the hand lies along.
                var c = Vector3.ProjectOnPlane(b.center - feet, _anchor.up);
                var along = reach.sqrMagnitude > 1e-8f ? Mathf.Clamp01(Vector3.Dot(c, reach) / reach.sqrMagnitude) : 0f;
                var off = (c - reach * along).magnitude - Mathf.Max(b.extents.x, b.extents.z);
                if (off > 0.03f) continue;
                height = Mathf.Max(height, Vector3.Dot(b.max - feet, _anchor.up) + 0.04f);
            }
            if (height <= 0.15f) return true;
            Debug.Log($"[DemoCapture] No ghost pinch on {v.name}: the roofs beside them would put the hand {height:F2} m up.");
            return false;
        }

        /// <summary>The comfort ribbon's tag ("Comfort: off") is a setting, not part of the story: off the film's table.</summary>
        private static void HideComfortTag()
        {
            var comfort = Ribbon(BookView.ComfortId);
            if (comfort != null) comfort.gameObject.SetActive(false);
            else Debug.LogWarning("[DemoCapture] No comfort ribbon to hide.");
        }

        private readonly Vector3[] _slipCorners = new Vector3[4];
        // The gaze shot's hero's line: how far back the shot may draw for it, how long it must be seen whole, and how much
        // longer the shot may run for that.
        private const float GazePullMax = 0.3f, GazeLineSeconds = 1.5f, GazeMoreSeconds = 2.5f;
        private float _gazePull, _gazePullMost, _gazePullVel;
        // The hero's line, held while the camera draws back for it (HoldGazeLine): the words, where the slip stood (from
        // the hero's feet), whether it has been said again, and how long it has waited.
        private string _gazeWords;
        private readonly Vector3[] _gazeSlipFrom = new Vector3[4];
        private bool _gazeLineOut;
        private int _gazeHeldFrames;
        // How long the gaze's draw-back takes to ease out for the line and back in after it (SmoothDamp's smooth times),
        // and the longest the line is held for it.
        // Round 9's 0.35 s draw-back was nearly a snap (a whip on film): 0.7 s, and the line held a little longer for it.
        private const float GazePullOutSeconds = 0.7f, GazePullInSeconds = 1.1f, GazeHoldMostSeconds = 1.5f;
        // How long the gaze may hold, past its line's GazeLineSeconds, for the line to close before the cut to the reach.
        private const float GazeLineEndSeconds = 3.2f;
        /// <summary>
        /// How long the gaze's line is held whole before it may roll away: a second, and a third of a second a word, at
        /// least GazeReadLeast (and never under GazeLineSeconds, the gate it must pass).
        /// </summary>
        private static float GazeReadSeconds(string words)
        {
            var count = string.IsNullOrWhiteSpace(words) ? 8 : words.Split((char[])null, StringSplitOptions.RemoveEmptyEntries).Length;
            return Mathf.Max(GazeReadLeast, GazeLineSeconds + 0.5f, 1f + 0.3f * count);
        }

        private const float GazeReadLeast = 2.6f;
        private VillagerView _keepSlip;
        // A second slip kept the same way: the faith close keeps the question's as well as the answer's.
        private VillagerView _keepSlipToo;
        private int _keepSlipCut;
        private const int KeepSlipCutFrames = 6;

        /// <summary>
        /// Eases the gaze shot's draw-back (_gazePull) toward what the hero's slip needs to sit inside the frame with 5% to
        /// spare, measured from the shot's own place (the camera as it is now, not drawn back); back in slowly when it is
        /// down. A spring (SmoothDamp), never a jump: round 12 drew back by a third of the way each frame, a snap in four
        /// frames. While the line is held (HoldGazeLine), the slip it will show is where it stood when it was first said; once
        /// it is out, the draw-back only grows until the slip closes.
        /// </summary>
        private void GazePull(VillagerView hero)
        {
            var goal = 0f;
            var held = _gazeWords != null && !_gazeLineOut;
            if (held || (hero.Speaking && hero.TrySlipCorners(_slipCorners)))
            {
                _pullPoints.Clear();
                if (held)
                    for (var i = 0; i < 4; i++) _pullPoints.Add(hero.transform.position + _gazeSlipFrom[i]);
                else _pullPoints.AddRange(_slipCorners);
                _pullPoints.Add(hero.HeadTop);
                goal = Mathf.Min(GazePullMax, PullNeeded(_pullPoints, 0.05f) * 1.15f);
            }
            // Once the line is out, never back in while it is up: round 9 pushed back in the moment it showed (the live slip
            // asks less room than the held one), shrinking the very space drawn back for it.
            if (_gazeLineOut && hero.Speaking) goal = Mathf.Max(goal, _gazePull);
            _gazePullGoal = goal;
            _keptPullGoal = goal;
            _gazePull = Mathf.SmoothDamp(_gazePull, goal, ref _gazePullVel, goal > _gazePull ? GazePullOutSeconds : GazePullInSeconds,
                                         Mathf.Infinity, 1f / Fps);
            _gazePullMost = Mathf.Max(_gazePullMost, _gazePull);
            _keptPull = _gazePull;
            _keptPullMost = GazePullMax;
        }

        // How far the shot keeping a slip up (_keepSlip) has drawn back for it, and the most it may.
        private float _keptPull, _keptPullMost;
        // What that draw-back is easing toward this frame: once it has caught up (and is short of the most), the slip it is
        // for has been given room to sit inside the frame (SafeAreaFails).
        private float _keptPullGoal;

        // The rainbow's line: how long it must be seen whole in the sun wide, and how much longer the wide may run for it;
        // the rainbow close's place before it draws back, and the most it may draw back for the line and the arc.
        private const float RainbowLineSeconds = 2f, RainbowMoreSeconds = 2.5f;
        private const float RainbowCloseDistance = 0.36f, RainbowCloseHeight = 0.06f, RainbowPullMax = 0.4f;
        private float _rainbowPull, _rainbowPullVel, _rainbowPullMost;
        private readonly List<Vector3> _arcPoints = new List<Vector3>();

        /// <summary>
        /// Eases the rainbow close's draw-back (_rainbowPull) toward what the speaker's slip (5% to spare) and the arc (2%)
        /// need to sit inside the frame, measured from the shot's own place; settled at once on the cut (snap), a spring
        /// after it, and never back in while the line is up.
        /// </summary>
        private void RainbowPull(VillagerView speaker, RainbowView arc, bool snap)
        {
            var goal = 0f;
            if (speaker != null && speaker.Speaking && speaker.TrySlipCorners(_slipCorners))
            {
                _pullPoints.Clear();
                _pullPoints.AddRange(_slipCorners);
                _pullPoints.Add(speaker.HeadTop);
                goal = PullNeeded(_pullPoints, 0.05f) * 1.15f;
            }
            if (ArcPoints(arc, _arcPoints)) goal = Mathf.Max(goal, PullNeeded(_arcPoints, 0.02f) * 1.15f);
            if (speaker != null && speaker.Speaking) goal = Mathf.Max(goal, _rainbowPull);
            goal = Mathf.Min(RainbowPullMax, goal);
            _keptPullGoal = goal;
            if (snap)
            {
                _rainbowPull = goal;
                _rainbowPullVel = 0f;
            }
            else
                _rainbowPull = Mathf.SmoothDamp(_rainbowPull, goal, ref _rainbowPullVel, goal > _rainbowPull ? GazePullOutSeconds : GazePullInSeconds,
                                                Mathf.Infinity, 1f / Fps);
            _rainbowPullMost = Mathf.Max(_rainbowPullMost, _rainbowPull);
            _keptPull = _rainbowPull;
            _keptPullMost = RainbowPullMax;
        }

        /// <summary>A few dozen points along the arc's strips (their own vertices), in the world; false with no arc showing.</summary>
        private bool ArcPoints(RainbowView arc, List<Vector3> into)
        {
            into.Clear();
            if (arc == null || !arc.Showing) return false;
            var vertices = _arcVertices;
            foreach (var mf in arc.GetComponentsInChildren<MeshFilter>())
            {
                var r = mf.GetComponent<Renderer>();
                if (mf.sharedMesh == null || r == null || !r.enabled) continue;
                vertices.Clear();
                mf.sharedMesh.GetVertices(vertices);
                var step = Mathf.Max(1, vertices.Count / 16);
                var toWorld = mf.transform.localToWorldMatrix;
                for (var i = 0; i < vertices.Count; i += step) into.Add(toWorld.MultiplyPoint3x4(vertices[i]));
            }
            return into.Count > 0;
        }

        private float _gazePullGoal;

        /// <summary>
        /// The gaze hero's first line is held, as the rainbow's is: the frame they first say it, it is taken down (before
        /// the frame is checked or written) and its words and place kept; GazePull draws the camera back for that place;
        /// and once the camera is back (within 6% of the way, with the slip as it would hang now inside the frame, or after
        /// GazeHoldMostSeconds at most), the hero says it again, word for word, into a frame that already holds it.
        /// </summary>
        private void HoldGazeLine(VillagerView hero)
        {
            if (hero == null || _gazeLineOut) return;
            if (_gazeWords == null)
            {
                if (!hero.Speaking) return;
                var words = SpokenWords(hero);
                if (string.IsNullOrWhiteSpace(words) || !hero.TrySlipCorners(_slipCorners)) return;
                _gazeWords = words;
                for (var i = 0; i < 4; i++) _gazeSlipFrom[i] = _slipCorners[i] - hero.transform.position;
                _gazeHeldFrames = 0;
                WorldsmithApp.HushVillager(hero);
                Debug.Log($"[DemoCapture] Gaze: {hero.name} spoke at frame {_frame}; the line is held while the camera draws back for it.");
                return;
            }
            // Anything else said meanwhile waits too: the held line comes first.
            if (hero.Speaking) WorldsmithApp.HushVillager(hero);
            // Round 19: where the held slip will hang is read again every frame from the frame as it now stands
            // (TryPreviewSlip, nothing shown), so GazePull and Framed make room for the slip the line will really open on.
            // Round 17 kept the corners from the close frame of its first saying: drawn back, the volcano stood on that
            // side, the line went up on the other, cut by the frame's edge, and came down after six frames.
            var inside = false;
            if (hero.TryPreviewSlip(_gazeWords, _slipCorners))
            {
                for (var i = 0; i < 4; i++) _gazeSlipFrom[i] = _slipCorners[i] - hero.transform.position;
                inside = CornersInFrame(_slipCorners, 0.03f);
            }
            _gazeHeldFrames++;
            // Said once the camera is back and the slip, hung for this very frame, sits inside it.
            var back = inside && _gazePull >= _gazePullGoal - Mathf.Max(0.01f, 0.06f * _gazePullGoal);
            if (!back && _gazeHeldFrames < Mathf.RoundToInt(GazeHoldMostSeconds * Fps)) return;
            _gazeLineOut = true;
            hero.Speak(_gazeWords);
            Debug.Log($"[DemoCapture] Gaze: the camera drew back {_gazePull:F2} m of {_gazePullGoal:F2} m in {_gazeHeldFrames / (float)Fps:F2} s; " +
                      $"{hero.name} says the held line now.");
        }

        private readonly List<Vector3> _pullPoints = new List<Vector3>();

        /// <summary>Whether every corner is in front of the camera and inside the frame, <paramref name="margin"/> in from each edge.</summary>
        private bool CornersInFrame(Vector3[] corners, float margin)
        {
            foreach (var c in corners)
            {
                var p = _cam.WorldToViewportPoint(c);
                if (p.z <= _cam.nearClipPlane || p.x < margin || p.x > 1f - margin || p.y < margin || p.y > 1f - margin) return false;
            }
            return true;
        }

        /// <summary>Whether a villager's slip is up and wholly inside the frame (a hair in from each edge) this frame.</summary>
        private bool SlipWhole(VillagerView v)
        {
            if (v == null || !v.Speaking || !v.TrySlipCorners(_slipCorners)) return false;
            foreach (var c in _slipCorners)
            {
                var p = _cam.WorldToViewportPoint(c);
                if (p.z <= _cam.nearClipPlane || p.x < 0.01f || p.x > 0.99f || p.y < 0.01f || p.y > 0.99f) return false;
            }
            // Whole means seen, too: not standing behind a roof or the volcano as the camera sees it.
            var caption = CaptionOf(v);
            if (caption == null) return true;
            var share = HiddenShare(caption, v, out var middle);
            return !TooHidden(share, middle);
        }

        /// <summary>A villager's words (their "Caption" text), or null.</summary>
        private static TMP_Text CaptionOf(VillagerView v)
        {
            foreach (var t in v.GetComponentsInChildren<TMP_Text>(true))
                if (t != null && t.name == "Caption") return t;
            return null;
        }

        private int _slipsHushed;

        /// <summary>
        /// A speech slip partly in the frame but cut by its edge (the bridge shot opened on "…it lovely?" cut in half)
        /// is taken down from this frame on, the way a newer speaker takes it down. Slips wholly out of frame are left.
        /// </summary>
        private void HushCutSlips()
        {
            var keptCut = false;
            var live = VillagerView.Live;
            for (var i = live.Count - 1; i >= 0; i--)
            {
                var v = live[i];
                if (v == null || !v.Speaking || !v.TrySlipCorners(_slipCorners)) continue;
                int inside = 0, outside = 0;
                foreach (var c in _slipCorners)
                {
                    var p = _cam.WorldToViewportPoint(c);
                    if (p.z > 0f && p.x >= 0.01f && p.x <= 0.99f && p.y >= 0.01f && p.y <= 0.99f) inside++;
                    else outside++;
                }
                // Shots that turn to keep speech in frame (KeepSlipsInFrame) only lose a slip that is mostly cut off;
                // steady shots, which don't turn, lose any slip the edge cuts.
                if (inside == 0 || outside == 0 || (!_steady && inside > outside)) continue;
                // The gaze shot's hero (and the rainbow close's speaker) keeps their line while the shot draws back for it
                // (GazePull, RainbowPull: _keptPull of _keptPullMost); taken down once the
                // shot has drawn back as far as it may and the slip is still cut, or it has been cut KeepSlipCutFrames in a
                // row (well under the text check's LastingFrames).
                if ((v == _keepSlip || v == _keepSlipToo) && _keepSlipCut < KeepSlipCutFrames && (v.SpeakingFor < 0.5f || _keptPull < _keptPullMost - 0.01f))
                {
                    keptCut = true;
                    continue;
                }
                WorldsmithApp.HushVillager(v);
                _slipsHushed++;
                Debug.Log($"[DemoCapture] Text: {_shotName}: {v.name}'s slip would be cut by the frame at frame {_frame}; taken down.");
            }
            _keepSlipCut = keptCut ? _keepSlipCut + 1 : 0;
        }

        // ---- reading time: a villager's line is not cut before it can be read ------------------------------------
        // Round 12's film put "Rest, Kesh. The Date Grove will keep." up for 0.9 s at the end of the third world's wide, and
        // the cut to the push in took it down: seven words need about 2.3 s. Each line is followed from the frame its slip
        // is whole on screen (SlipWhole, its words fully unrolled) to the frame it is not: a line whole on the last frame of
        // one shot and gone on the first frame of the next was cut by the cut, and fails the film if it had been whole on
        // screen for less than ReadingTime (0.33 s a word, at least 1.5 s). A line that ends by itself, or is replaced by
        // the villager's next line, or comes down mid-shot (HushCutSlips) is not cut by a cut. Shots that end on a line
        // hold for it where they can (the more worlds' wide shots: LinesToRead).
        // Round 13's film put "Talking about me again, Ilsa?" up whole for 0.4 s before the village's next turn replaced it
        // with "Listen. Rain on the roofs.", and the gate (cuts only) passed it. Now a line whole on screen when anything
        // else takes it down (another villager's turn, the speaker's own next line, a hush) before its reading time fails
        // the film too, unless the same villager says the same words again later (a line the film holds back and says
        // again: the rainbow's, the stretch's). Lines never whole on screen (chatter out of the frame) are not judged. And
        // while a line on screen is still being read, the village takes no turns (WorldDirector.HoldTurns, each filmed
        // frame only), so the next voice waits for it.
        private sealed class LineSeen
        {
            public string Words;
            public int Need;     // frames whole on screen it needs (ReadingTime.Frames)
            public int Whole;    // frames it has been whole on screen so far
            public bool WholeLast; // whole on the last filmed frame
            public bool Read;    // whole for Need frames: nothing can cut it short now
        }

        private readonly Dictionary<VillagerView, LineSeen> _lines = new Dictionary<VillagerView, LineSeen>();
        private readonly List<VillagerView> _linesGone = new List<VillagerView>();
        private readonly List<string> _linesCut = new List<string>();
        private readonly List<(VillagerView who, string words, string note)> _linesDown = new List<(VillagerView, string, string)>();
        private bool _holdForReading;
        /// <summary>Set by a shot whose last stretch is no place to start a line (the bridge's tail); turns are held while set.</summary>
        private bool _quietTail;
        private const float BridgeQuietTail = 2.6f;
        private int _linesSeen, _linesRead;

        /// <summary>
        /// Notes a line whole on screen that <paramref name="how"/> took down before its reading time; it fails the film
        /// at the end unless the same villager says the same words again first.
        /// </summary>
        private void NoteLineDown(VillagerView v, LineSeen line, string how)
        {
            var name = v != null ? v.name : "a villager";
            var note = $"{_shotLabel} at frame {_frame}: {name}'s \"{line.Words}\" whole {line.Whole / (float)Fps:F1} s of the " +
                       $"{line.Need / (float)Fps:F1} s its {ReadingTime.Words(line.Words)} words need, then {how}";
            _linesDown.Add((v, line.Words, note));
            Debug.LogWarning($"[DemoCapture] Reading: {note}.");
            line.Read = true; // judged: counted once
        }

        private string DownNotes()
        {
            var notes = new List<string>();
            foreach (var d in _linesDown) notes.Add(d.note);
            return string.Join("; ", notes);
        }

        /// <summary>The filmed frame's hold on the village's turns while a line on screen is being read (none between frames).</summary>
        private void HoldTurnsForReading(bool hold)
        {
            var director = _app != null ? _app.director : null;
            if (director != null) director.HoldTurns = hold;
        }

        /// <summary>Follows each villager's line on screen this frame (before it is written), and notes a line a cut, or anything else, took down unread.</summary>
        private void NoteReading()
        {
            var cut = _frame == _shotStart; // the first frame of a new shot
            var live = VillagerView.Live;
            for (var i = 0; i < live.Count; i++)
            {
                var v = live[i];
                if (v == null || !v.Speaking) continue;
                var words = SpokenWords(v)?.Trim() ?? "";
                if (_lines.TryGetValue(v, out var seen) && seen.Words == words) continue;
                // A new line (or the villager's next one, which takes the last one's place: not a cut, but it took the last
                // one down if that was on screen and unread).
                if (seen != null && seen.WholeLast && !seen.Read) NoteLineDown(v, seen, "replaced by their next line");
                // The same words said again by the same villager: the earlier showing is not judged, this one is.
                _linesDown.RemoveAll(d => d.who == v && d.words == words);
                _lines[v] = new LineSeen { Words = words, Need = ReadingTime.Frames(words, Fps) };
            }
            _linesGone.Clear();
            foreach (var pair in _lines)
            {
                var v = pair.Key;
                var line = pair.Value;
                var up = v != null && v.Speaking && (SpokenWords(v)?.Trim() ?? "") == line.Words;
                var whole = up && v.SlipOpen >= 0.999f && SlipWhole(v);
                if (line.WholeLast && !whole && cut && !line.Read)
                {
                    var name = v != null ? v.name : "a villager";
                    var note = $"{_shotLabel} at frame {_frame}: {name}'s \"{line.Words}\" whole {line.Whole / (float)Fps:F1} s of the " +
                               $"{line.Need / (float)Fps:F1} s its {ReadingTime.Words(line.Words)} words need";
                    _linesCut.Add(note);
                    Debug.LogWarning($"[DemoCapture] Reading: the cut into {_shotLabel} (frame {_frame}) took down {name}'s line " +
                                     $"\"{line.Words}\" after {line.Whole / (float)Fps:F1} s whole on screen; its {ReadingTime.Words(line.Words)} " +
                                     $"words need {line.Need / (float)Fps:F1} s.");
                    line.Read = true; // judged: counted once
                }
                else if (line.WholeLast && !up && !line.Read)
                    NoteLineDown(v, line, v == null ? "its villager was gone" : "taken down mid-shot");
                if (whole)
                {
                    if (line.Whole++ == 0) _linesSeen++;
                    if (!line.Read && line.Whole >= line.Need) { line.Read = true; _linesRead++; }
                }
                line.WholeLast = whole;
                if (!up) _linesGone.Add(v);
            }
            foreach (var v in _linesGone) _lines.Remove(v);
            // Held while any line still up has been whole on screen and is not yet read.
            _holdForReading = false;
            foreach (var pair in _lines)
                if (pair.Value.Whole > 0 && !pair.Value.Read) _holdForReading = true;
        }

        /// <summary>
        /// Whether a line now whole on screen has not yet been there its reading time (so a cut now would take it down
        /// unread). <paramref name="unread"/> gets each such villager.
        /// </summary>
        private bool LinesToRead(HashSet<VillagerView> unread)
        {
            unread?.Clear();
            var any = false;
            foreach (var pair in _lines)
                if (pair.Key != null && pair.Value.WholeLast && !pair.Value.Read)
                {
                    any = true;
                    unread?.Add(pair.Key);
                }
            return any;
        }

        /// <summary>The reading gate, at the film's end: every line a cut took down before its reading time fails it.</summary>
        private void JudgeReading()
        {
            Debug.Log($"[DemoCapture] Reading: {_linesSeen} villager lines seen whole on screen, {_linesRead} of them for their reading time " +
                      $"({ReadingTime.PerWord:F2} s a word, at least {ReadingTime.Least:F1} s); {_linesCut.Count} taken down by a cut sooner" +
                      $"{(_linesCut.Count > 0 ? ": " + string.Join("; ", _linesCut) : "")}; {_linesDown.Count} taken down sooner otherwise, and not said again" +
                      $"{(_linesDown.Count > 0 ? ": " + DownNotes() : "")}.");
            if (_linesCut.Count > 0)
                _subjectFailures.Add($"reading: {_linesCut.Count} villager lines cut before {ReadingTime.PerWord:F2} s a word: {string.Join("; ", _linesCut)}");
            if (_linesDown.Count > 0)
                _subjectFailures.Add($"reading: {_linesDown.Count} villager lines taken down before {ReadingTime.PerWord:F2} s a word: " +
                                     DownNotes());
        }

        // ---- no hint at the film's end ---------------------------------------------------------------------------
        // Round 12's film ended on a tutorial: the coach put "Pinch with both hands and pull apart to move time." up on the
        // fade's first frame and it stayed through the whole fade, over the last world's named page. From the end page on,
        // the coach's slip, the ghost hand and the page's help line are kept down (KeepHintsOff), and any of them seen in
        // the film's last EndHintFreeSeconds fails it (JudgeEndHints).
        private const float EndHintFreeSeconds = 3f;
        private readonly List<(int frame, string shot, string what)> _hintFrames = new List<(int, string, string)>();

        /// <summary>The page's gesture help line ("Pinch the Chronicle ribbon to read what they wrote.").</summary>
        private static bool HelpLine(TMP_Text t) => t != null && t.name == "Help";

        /// <summary>Each frame of the end page and the fade: no line up and no hint.</summary>
        private void EndHold()
        {
            HushAllSlips();
            KeepHintsOff();
        }

        /// <summary>
        /// Takes every hint down: the coach's slip (its whole view, so it can't put up its next hint either), the ghost
        /// hand, and the page's help line (faded out where it is, so the page keeps its framing).
        /// </summary>
        private void KeepHintsOff()
        {
            if (_app.coachView != null && _app.coachView.gameObject.activeSelf)
            {
                _app.coachView.gameObject.SetActive(false);
                _endCoachOff = true;
            }
            var ghost = GhostHand.Current;
            if (_ghostOn || (ghost != null && ghost.Gesture != GhostGesture.None)) HideGhost();
            // The hand is switched off at once, not left to fade: round 22's film showed it fading on the end page's first 4
            // frames. Off, it also can't act out a new hint's gesture with the coach's view down (WorldsmithApp.ShowHint
            // calls Demonstrate), which a hand that ran its frame before the film hid would show.
            if (ghost != null && ghost.gameObject.activeSelf)
            {
                ghost.gameObject.SetActive(false);
                _endGhostOff = true;
            }
            if (_app.book != null)
                foreach (var t in _app.book.GetComponentsInChildren<TMP_Text>())
                    if (HelpLine(t) && t.alpha > 0f)
                    {
                        if (!_endHelpOff.ContainsKey(t)) _endHelpOff[t] = t.alpha;
                        t.alpha = 0f;
                    }
        }

        private bool _endCoachOff, _endGhostOff;
        private readonly Dictionary<TMP_Text, float> _endHelpOff = new Dictionary<TMP_Text, float>(); // with the alpha each had

        /// <summary>After the last frame: the hints KeepHintsOff took down are given back, for whatever runs after the film.</summary>
        private void GiveHintsBack()
        {
            if (_endCoachOff && _app.coachView != null) _app.coachView.gameObject.SetActive(true);
            if (_endGhostOff && GhostHand.Current != null) GhostHand.Current.gameObject.SetActive(true);
            foreach (var pair in _endHelpOff) if (pair.Key != null) pair.Key.alpha = pair.Value;
            _endCoachOff = _endGhostOff = false;
            _endHelpOff.Clear();
        }

        /// <summary>Notes the hint on screen this frame, if any: the coach's slip, the page's help line or the ghost hand.</summary>
        private void NoteHints()
        {
            string what = null;
            if (_app.coachView != null)
                foreach (var t in _app.coachView.GetComponentsInChildren<TMP_Text>())
                    if (LabelUp(t, out _)) { what = $"the coach's \"{Snippet(t)}\""; break; }
            if (what == null && _app.book != null)
                foreach (var t in _app.book.GetComponentsInChildren<TMP_Text>())
                    if (HelpLine(t) && LabelUp(t, out _)) { what = $"the page's help \"{Snippet(t)}\""; break; }
            var ghost = GhostHand.Current;
            if (what == null && ghost != null && ghost.isActiveAndEnabled && ghost.Shown > 0.02f) what = "the ghost hand";
            if (what == null) return;
            // Only the film's end is judged; earlier frames are dropped as they fall out of reach.
            _hintFrames.Add((_frame, _shotLabel, what));
            var from = _frame - Mathf.RoundToInt(EndHintFreeSeconds * Fps);
            if (_hintFrames.Count > 4 * Fps) _hintFrames.RemoveAll(h => h.frame < from);
        }

        /// <summary>The end gate: a hint seen in the film's last EndHintFreeSeconds fails it.</summary>
        private void JudgeEndHints()
        {
            var from = _frame - Mathf.RoundToInt(EndHintFreeSeconds * Fps);
            var seen = _hintFrames.FindAll(h => h.frame >= from);
            if (seen.Count == 0)
            {
                Debug.Log($"[DemoCapture] Hints: none on screen in the film's last {EndHintFreeSeconds:F0} s (frames {from} to {_frame - 1}).");
                return;
            }
            var first = seen[0];
            var note = $"a hint was on screen on {seen.Count} of the last {_frame - from} frames, from frame {first.frame} ({first.shot}): {first.what}";
            Debug.LogWarning($"[DemoCapture] Hints: {note}.");
            _subjectFailures.Add($"end: {note}");
        }

        // ---- the book's own words: tabs, page text and hints --------------------------------------------------
        // A wide shot draws the camera back a little (and turns it a few degrees) so the tab row ("New page",
        // "Chronicle"), the page's words and the island all sit inside the frame (FitBook). What a shot still cuts, a
        // close shot most of all, is kept down for the whole of that shot rather than filmed in half (PlanLabels):
        // round 5 showed "pes" and "ber Cove" at the left edge and a hint across the bottom edge of a close shot.

        private const float FitSafe = 0.05f;       // what FitBook keeps clear of the frame's edges, a fraction of the frame
        // What it keeps clear around the book's words and tabs: more than PlanSafe, or a label FitBook had just framed would
        // still count as crowded and be kept down for the whole shot (round 11 framed the seed sentence 5% in and then hid
        // it for all of the living orbit, because the plan wants 6%).
        private const float FitLabelSafe = 0.075f;
        private const float FitMaxPull = 0.35f;    // metres a wide shot may be drawn back
        private const float FitMaxTurn = 4f;       // degrees a wide shot may be turned
        // The shot's subjects on the page, the seed sentence and the world's name (FitSubject), may draw it back and turn
        // it further: round 7's wide shots hid both for most of the film rather than frame them.
        private const float FitSubjectPull = 0.6f, FitSubjectTurn = 8f;
        private readonly List<bool> _fitSubjects = new List<bool>();
        private readonly List<float> _fitSafes = new List<float>(); // each item's margin: FitLabelSafe for words and tabs, FitSafe for the island
        private float _fitPull;
        private Vector2 _fitTurn;
        /// <summary>A tab FitBook keeps in the frame as a subject (the New page tab through the more worlds' turn), or null.</summary>
        private string _fitTabSubject;
        /// <summary>
        /// Through the more worlds' turn, FitBook frames the New page leaf's whole sweep as a subject (BookView.LeafSweep):
        /// the leaf over the spine, and the old world it carries up to upright. Round 12 (V5) had half the leaf out of the
        /// top of the frame. Its load (BookView.LeafLoad) is measured once, as the turn shot starts, so the frame its plan
        /// played (PlanLabels) is the frame it films.
        /// </summary>
        private bool _fitLeafSweep;
        private Bounds? _fitLeafLoad;
        // The leaf's sweep among FitBook's items this frame (FitItems), or null. It draws the frame back but never turns it:
        // round 14 (V6, 1:32.8) turned the turn shot up toward the middle of the book and the upright leaf, so the book sat
        // at 70% of the frame's height under a band of wall. The turn aims at the middle of the book's own items instead.
        private List<Vector3> _fitLeafItem;
        private readonly List<List<Vector3>> _fitItems = new List<List<Vector3>>();
        private readonly List<Renderer> _hiddenText = new List<Renderer>();

        /// <summary>
        /// Draws a wide shot back along its line of sight (and turns it at most FitMaxTurn degrees toward what it misses)
        /// until the book's tabs and words are inside the frame with FitLabelSafe to spare and the island with FitSafe. Something a pull
        /// of FitMaxPull can't bring in (a tab far round the back of an orbit) is left to PlanLabels. Eased: it moves
        /// out quickly when something is about to be cut and back in slowly, so the shot's own move still reads.
        /// </summary>
        private void FitBook(bool snap)
        {
            var t = _cam.transform;
            FitItems(_fitItems, _fitSubjects, _fitSafes);
            // Only what a pull within reach can bring in counts (further for a subject).
            var subject = false;
            for (var k = _fitItems.Count - 1; k >= 0; k--)
            {
                if (PullNeeded(_fitItems[k], _fitSafes[k]) > (_fitSubjects[k] ? FitSubjectPull : FitMaxPull))
                {
                    _fitItems.RemoveAt(k);
                    _fitSubjects.RemoveAt(k);
                    _fitSafes.RemoveAt(k);
                }
                else if (_fitSubjects[k]) subject = true;
            }

            // Turn toward the middle of what has to be in frame, but only when something is cut.
            var goal = Vector2.zero;
            var cut = false;
            for (var k = 0; k < _fitItems.Count; k++) if (PullNeeded(_fitItems[k], _fitSafes[k]) > 0f) { cut = true; break; }
            if (cut)
            {
                float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
                var bookOnly = _fitLeafItem != null && _fitItems.Count > 1;
                foreach (var item in _fitItems)
                {
                    if (bookOnly && ReferenceEquals(item, _fitLeafItem)) continue;
                    foreach (var w in item)
                    {
                        var p = _cam.WorldToViewportPoint(w);
                        if (p.z <= 0f) continue;
                        x0 = Mathf.Min(x0, p.x); x1 = Mathf.Max(x1, p.x);
                        y0 = Mathf.Min(y0, p.y); y1 = Mathf.Max(y1, p.y);
                    }
                }
                if (x1 > x0 && y1 > y0)
                {
                    var hFov = Camera.VerticalToHorizontalFieldOfView(_cam.fieldOfView, _cam.aspect);
                    goal = new Vector2(((x0 + x1) * 0.5f - 0.5f) * hFov, -((y0 + y1) * 0.5f - 0.5f) * _cam.fieldOfView);
                    goal = Vector2.ClampMagnitude(goal, subject ? FitSubjectTurn : FitMaxTurn);
                }
            }
            _fitTurn = snap ? goal : Vector2.Lerp(_fitTurn, goal, 0.15f);
            if (_fitTurn.sqrMagnitude > 1e-6f)
                t.rotation = Quaternion.AngleAxis(_fitTurn.x, _anchor.up) * Quaternion.AngleAxis(_fitTurn.y, t.right) * t.rotation;

            var pull = 0f;
            for (var k = 0; k < _fitItems.Count; k++) pull = Mathf.Max(pull, PullNeeded(_fitItems[k], _fitSafes[k]));
            pull = Mathf.Min(pull, subject ? FitSubjectPull : FitMaxPull);
            _fitPull = snap ? pull : Mathf.Lerp(_fitPull, pull, pull > _fitPull ? 0.35f : 0.08f);
            if (_fitPull > 1e-4f) t.position -= t.forward * _fitPull;
            _fitThisFrame = true;
        }

        /// <summary>A frame without FitBook: what it had pulled and turned goes, so the next fit frame eases from the shot's own camera.</summary>
        private void LetGoOfFit()
        {
            _fitPull = 0f;
            _fitTurn = Vector2.zero;
            _fitThisFrame = false;
        }

        /// <summary>Whether FitBook framed this frame (so KeepOnDesk mustn't undo it).</summary>
        private bool _fitThisFrame;
        private int _deskInHeld; // frames KeepOnDesk drew in less than it wanted, to keep what FitBook framed

        /// <summary>
        /// How far the camera, at `from` and looking where it looks now, can be drawn in (at most `most`) and still cut
        /// none of FitBook's items more than it does where it is: each item's pull needed may not grow.
        /// </summary>
        private const float DeskFitTilt = 22f; // degrees a fitted more-world frame may tilt, past DeskMostTilt only keeping the fit
        private int _deskTiltHeld;              // frames its tilt was held short of that to keep what FitBook framed

        /// <summary>
        /// How far past DeskMostTilt the camera (at its untilted pose) can tilt, up to `most`, and still cut none of
        /// FitBook's items more than at DeskMostTilt. Never less than DeskMostTilt.
        /// </summary>
        private float TiltKeepingFit(Vector3 pos, Quaternion rot, float most)
        {
            var t = _cam.transform;
            if (_fitItems.Count == 0) return most;
            var pivot = DeskPivot(pos, rot);
            TiltOver(pivot, pos, rot, DeskMostTilt);
            var before = new float[_fitItems.Count];
            for (var k = 0; k < _fitItems.Count; k++) before[k] = PullNeeded(_fitItems[k], _fitSafes[k]);
            bool Keeps(float d)
            {
                TiltOver(pivot, pos, rot, d);
                for (var k = 0; k < _fitItems.Count; k++)
                    if (PullNeeded(_fitItems[k], _fitSafes[k]) > before[k] + 1e-4f) return false;
                return true;
            }
            float result;
            if (Keeps(most)) result = most;
            else
            {
                float lo = DeskMostTilt, hi = most;
                for (var k = 0; k < 10; k++)
                {
                    var mid = (lo + hi) * 0.5f;
                    if (Keeps(mid)) lo = mid;
                    else hi = mid;
                }
                result = lo;
            }
            t.SetPositionAndRotation(pos, rot);
            return result;
        }

        private float InKeepingFit(Vector3 from, float most)
        {
            var t = _cam.transform;
            if (_fitItems.Count == 0) return most;
            t.position = from;
            var before = new float[_fitItems.Count];
            for (var k = 0; k < _fitItems.Count; k++) before[k] = PullNeeded(_fitItems[k], _fitSafes[k]);
            bool Keeps(float d)
            {
                t.position = from + t.forward * d;
                for (var k = 0; k < _fitItems.Count; k++)
                    if (PullNeeded(_fitItems[k], _fitSafes[k]) > before[k] + 1e-4f) return false;
                return true;
            }
            float result;
            if (Keeps(most)) result = most;
            else
            {
                float lo = 0f, hi = most;
                for (var k = 0; k < 10; k++)
                {
                    var mid = (lo + hi) * 0.5f;
                    if (Keeps(mid)) lo = mid;
                    else hi = mid;
                }
                result = lo;
            }
            t.position = from;
            return result;
        }

        /// <summary>
        /// How far the camera must draw back along its line of sight for every point to sit inside the frame with
        /// FitSafe to spare (0 if they already do). Each point needs |x| / z and |y| / z under the frame's half-tangents.
        /// </summary>
        private float PullNeeded(List<Vector3> points, float safe = FitSafe)
        {
            var t = _cam.transform;
            var tanV = Mathf.Tan(_cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
            var tanH = tanV * _cam.aspect;
            var keep = 1f - 2f * safe;
            var need = 0f;
            foreach (var w in points)
            {
                var d = w - t.position;
                var z = Vector3.Dot(d, t.forward);
                var x = Mathf.Abs(Vector3.Dot(d, t.right));
                var y = Mathf.Abs(Vector3.Dot(d, t.up));
                need = Mathf.Max(need, Mathf.Max(x / (keep * tanH), y / (keep * tanV)) - z);
            }
            return need;
        }

        /// <summary>
        /// What a wide shot keeps whole: each tab, each of the book's words on show (the seed cards on the page included),
        /// and the island's footprint; <paramref name="subjects"/> says, item by item, which are the shot's subjects
        /// (FitSubject: the seed sentence and the world's name), and <paramref name="safes"/> the margin each keeps.
        /// </summary>
        private void FitItems(List<List<Vector3>> items, List<bool> subjects, List<float> safes, List<string> names = null)
        {
            _fitLeafItem = null;
            items.Clear();
            subjects.Clear();
            safes.Clear();
            names?.Clear();
            foreach (var id in new[] { BookView.NewPageId, BookView.ChronicleId })
            {
                var tab = Ribbon(id);
                if (tab == null || !tab.gameObject.activeInHierarchy) continue;
                var points = new List<Vector3>();
                foreach (var r in tab.GetComponentsInChildren<Renderer>())
                    if (r.enabled && (r.name == "Tag" || r.GetComponent<TMP_Text>() != null)) AddCorners(r.bounds, points);
                if (points.Count > 0) { items.Add(points); subjects.Add(id == _fitTabSubject); safes.Add(FitLabelSafe); names?.Add($"the {id} tab"); }
            }
            var island = _app.director != null ? _app.director.island : null;
            var texts = new List<TMP_Text>(BookTexts());
            // The seed cards lying on the page too (not the whisper cards, which hang on the island).
            if (_app.book != null)
                foreach (var card in _app.book.GetComponentsInChildren<CardView>())
                    if (card != null && (island == null || !card.transform.IsChildOf(island.transform)))
                        texts.AddRange(card.GetComponentsInChildren<TMP_Text>());
            foreach (var t in texts)
            {
                var r = t.GetComponent<Renderer>();
                if (r == null || !r.enabled || !Showing(t)) continue;
                var points = new List<Vector3>();
                if (TextCorners(t, points)) { items.Add(points); subjects.Add(FitSubject(t)); safes.Add(FitLabelSafe); names?.Add($"text \"{t.name}\""); }
            }
            if (island != null && island.gameObject.activeInHierarchy)
            {
                var points = new List<Vector3>();
                var half = island.islandSize * 0.5f;
                for (var k = 0; k < 8; k++)
                    points.Add(island.transform.TransformPoint(new Vector3(k % 2 == 0 ? -half : half, (k / 4) == 0 ? 0f : island.TopY, (k / 2) % 2 == 0 ? -half : half)));
                items.Add(points);
                subjects.Add(false);
                safes.Add(FitSafe);
                names?.Add("the island");
            }
            if (_fitLeafSweep && _app.book != null)
            {
                var points = new List<Vector3>();
                _app.book.LeafSweep(_fitLeafLoad, points);
                if (points.Count > 0) { items.Add(points); subjects.Add(true); safes.Add(FitSafe); _fitLeafItem = points; names?.Add("the leaf's sweep"); }
            }
        }

        /// <summary>The seed sentence on the left page (its words are the seed) or the world's name under it.</summary>
        private bool FitSubject(TMP_Text t) => SeedLine(t) || NameLine(t);

        /// <summary>The seed sentence of the world on the page now: Seed, then each of the more worlds' own (FilmAnotherWorld).</summary>
        private string _seedNow = Seed;

        private bool SeedLine(TMP_Text t) =>
            t != null && t.name == "Left text" && t.text != null && t.text.IndexOf(_seedNow, StringComparison.OrdinalIgnoreCase) >= 0;

        private static bool NameLine(TMP_Text t) => t != null && t.name == "World name" && !string.IsNullOrWhiteSpace(t.text);

        /// <summary>The eight corners of a box in a transform's own space, in world space.</summary>
        private static void AddCorners(Bounds local, Transform t, List<Vector3> into)
        {
            var c = local.center;
            var e = local.extents;
            for (var k = 0; k < 8; k++)
                into.Add(t.TransformPoint(c + new Vector3((k & 1) == 0 ? -e.x : e.x, (k & 2) == 0 ? -e.y : e.y, (k & 4) == 0 ? -e.z : e.z)));
        }

        private static void AddCorners(Bounds b, List<Vector3> into)
        {
            for (var k = 0; k < 8; k++)
                into.Add(new Vector3(k % 2 == 0 ? b.min.x : b.max.x, (k / 2) % 2 == 0 ? b.min.y : b.max.y, k < 4 ? b.min.z : b.max.z));
        }

        /// <summary>The four world corners of a text's glyphs. False when it has none.</summary>
        private static bool TextCorners(TMP_Text t, List<Vector3> into)
        {
            var b = t.textBounds;
            if (b.size.x <= 0f || b.size.y <= 0f) return false;
            for (var k = 0; k < 4; k++)
                into.Add(t.transform.TransformPoint(new Vector3(k % 2 == 0 ? b.min.x : b.max.x, k < 2 ? b.min.y : b.max.y, 0f)));
            return true;
        }

        private static bool Showing(TMP_Text t) =>
            t != null && t.isActiveAndEnabled && t.alpha >= 0.05f && !string.IsNullOrWhiteSpace(t.text);

        /// <summary>
        /// The book's own words: its page text, hints, footer and tab labels, and the coach's hint slip. Not the cards
        /// (a card is the thing to pinch, and is checked as a card), and nothing on the island (villagers' words have their
        /// own rule, HushCutSlips).
        /// </summary>
        private IEnumerable<TMP_Text> BookTexts()
        {
            var island = _app.director != null && _app.director.island != null ? _app.director.island.transform : null;
            if (_app.book != null)
                foreach (var t in _app.book.GetComponentsInChildren<TMP_Text>())
                {
                    if (t == null || t.GetComponentInParent<CardView>() != null || t.GetComponentInParent<VillagerView>() != null) continue;
                    if (island != null && t.transform.IsChildOf(island)) continue;
                    // The old page on its way over (BookView.LiftOldPage): words the shot before already framed, gone once
                    // the leaf is upright. Not the book's words to plan, fit or take down.
                    if (_app.book.OnOldPage(t.transform)) continue;
                    yield return t;
                }
            if (_app.coachView != null)
                foreach (var t in _app.coachView.GetComponentsInChildren<TMP_Text>())
                    if (t != null) yield return t;
        }

        /// <summary>
        /// What a shot's plan may take down: the book's own words (BookTexts) and, outside the bridge and outpost shots
        /// (which frame the outpost's sign on purpose and draw back for it), the words standing on the built ground: its sign
        /// and its name, the live expansion's or the old world's fading away. Round 16's turn shots cut straight in to the
        /// new page with the old world's "Far Table" sign across the frame's edge and failed the film on the cut's fourth
        /// frame; a sign the shot's camera would cut is kept off for the shot instead, as a tab is.
        /// </summary>
        private IEnumerable<TMP_Text> PlannedTexts()
        {
            foreach (var t in BookTexts()) yield return t;
            if (_shotName == "bridge" || _shotName == "outpost" || _app == null || _app.director == null) yield break;
            var built = _app.director.expansion;
            foreach (var t in UnityEngine.Object.FindObjectsByType<TMP_Text>())
            {
                if (t == null || t.GetComponentInParent<VillagerView>() != null || t.GetComponentInParent<CardView>() != null) continue;
                if (built != null && t.transform.IsChildOf(built.transform) || FadingAway(t.transform)) yield return t;
            }
        }

        // ---- labels per shot ------------------------------------------------------------------------------------
        // Round 6 took a label down at the frame the camera first cut it, so the New page tab and its ribbon popped off
        // mid-shot. Now each shot's labels are decided before its first frame: the shot's whole camera path is played
        // through (PlanLabels, camera only, nothing filmed) and every label that any frame of it would cut, or crowd within
        // PlanSafe of the frame's edge, stays down for the whole shot; the rest stay up for the whole shot. A label that
        // appears during a shot (a new hint, the seed sentence) is checked the same way against the rest of the path as it
        // appears, and either shows to the end of the shot or never shows. A label that is up and is still cut mid-shot
        // (the plan missed it) is taken down, counted, and fails the film.

        /// <summary>
        /// What a label kept up for a whole shot keeps clear of the frame's edges on most planned frames. The rule is a
        /// share, not every frame (round 7 hid the seed sentence for whole wide shots that crowded it for a moment): a
        /// label is kept down only if some frame would bring it within TextSafe of an edge or cut it (PlanCuts), or more
        /// than PlanCrowdShare of the frames would bring it within PlanSafe.
        /// </summary>
        private const float PlanSafe = 0.06f;
        private const float PlanCrowdShare = 0.15f;
        private readonly Dictionary<TMP_Text, int> _crowded = new Dictionary<TMP_Text, int>();

        /// <summary>Whether a planned frame would genuinely cut a label: it would come within TextSafe of an edge.</summary>
        private static bool PlanCuts(Rect rect) => !Inside(rect, TextSafe);
        private ShotPath _plan;          // the shot now filming, for labels
        private int _planAt;             // frames of it filmed so far
        private readonly Dictionary<TMP_Text, string> _labelsUp = new Dictionary<TMP_Text, string>(); // up last frame, with their words
        private readonly List<TMP_Text> _labelsNow = new List<TMP_Text>();
        private int _labelsPlanned, _labelsKeptDown, _labelsDropped;
        private readonly List<string> _labelDrops = new List<string>();

        /// <summary>
        /// Decides the book's labels for a shot about to start: every label on show that the shot's camera path would cut
        /// or crowd at any of its frames is taken down for the whole shot (and the path played again without it, since
        /// FitBook frames what is left, up to three times); the labels taken down for the last shot come back first.
        /// </summary>
        private void PlanLabels(ShotPath plan)
        {
            BringBackLabels();
            _plan = plan;
            _planAt = 0;
            KeepDownFor(plan, null);
            // What is up as the shot starts, so a label that appears later is told from one that was up all along.
            _labelsUp.Clear();
            foreach (var t in BookTexts()) if (LabelUp(t, out _)) _labelsUp[t] = t.text;
        }

        /// <summary>
        /// The planning itself: plays the path and takes down every label it would cut or crowd, up to three times (each
        /// time without what the last took down, since FitBook frames what is left). <paramref name="tried"/>, when given,
        /// makes it a trial for StretchSpot: nothing is logged or counted, and what it took down is listed there (the
        /// caller brings the labels back).
        /// </summary>
        private void KeepDownFor(ShotPath plan, List<TMP_Text> tried)
        {
            var down = new List<TMP_Text>();
            for (var pass = 0; pass < 3; pass++)
            {
                down.Clear();
                _crowded.Clear();
                var frames = 0;
                Simulate(plan, 0, frame =>
                {
                    frames++;
                    foreach (var t in PlannedTexts())
                    {
                        if (down.Contains(t) || !LabelUp(t, out var rect)) continue;
                        if (PlanCuts(rect)) { down.Add(t); continue; }
                        if (Inside(rect, PlanSafe)) continue;
                        _crowded.TryGetValue(t, out var n);
                        _crowded[t] = n + 1;
                    }
                    return true;
                });
                foreach (var pair in _crowded)
                    if (!down.Contains(pair.Key) && pair.Value > PlanCrowdShare * frames) down.Add(pair.Key);
                foreach (var t in down) TakeDown(t, "is kept off for the whole shot: its camera would cut it", quiet: tried != null);
                if (tried != null) tried.AddRange(down);
                else _labelsPlanned += down.Count;
                if (down.Count == 0) break;
            }
        }

        /// <summary>
        /// Shows again every label the last shot's plan kept down (TakeDown), so the next shot's plan, or anything that must
        /// know what the next shot will show (StretchSpot), starts from the book as the app has it. Films nothing.
        /// </summary>
        private void BringBackLabels()
        {
            foreach (var r in _hiddenText) if (r != null) r.enabled = true;
            _hiddenText.Clear();
        }

        /// <summary>
        /// Plays a shot's camera path from frame <paramref name="from"/> to its end, calling <paramref name="visit"/> with
        /// each frame's index (stopping when it returns false), then puts the camera and every aim the moves keep back as
        /// they were. Only the camera moves: nothing is filmed and the app doesn't run.
        /// </summary>
        private void Simulate(ShotPath plan, int from, Func<int, bool> visit)
        {
            var pos = _cam.transform.position;
            var rot = _cam.transform.rotation;
            var fitPull = _fitPull;
            var fitTurn = _fitTurn;
            var fanAim = _fanAim;
            var framed = _framed;
            var framedVel = _framedVel;
            var buildAim = _buildAim;
            var bridgeFrom = _bridgeFrom;
            var bridgeTo = _bridgeTo;
            var haveBridge = _haveBridge;
            try
            {
                var index = 0;
                foreach (var (frames, move, fit) in plan.Parts)
                {
                    for (var i = 0; i < frames; i++, index++)
                    {
                        if (index < from) continue;
                        move(frames > 1 ? i / (float)(frames - 1) : 1f);
                        // As Shot films it: settled on the path's first frame, eased after it, let go without it.
                        if (fit) FitBook(snap: index == 0);
                        else LetGoOfFit();
                        if (!visit(index)) return;
                    }
                }
            }
            finally
            {
                _cam.transform.SetPositionAndRotation(pos, rot);
                _fitPull = fitPull;
                _fitTurn = fitTurn;
                _fanAim = fanAim;
                _framed = framed;
                _framedVel = framedVel;
                _buildAim = buildAim;
                _bridgeFrom = bridgeFrom;
                _bridgeTo = bridgeTo;
                _haveBridge = haveBridge;
            }
        }

        /// <summary>
        /// Holds the shot's plan on the frame just run: what was taken down stays down (the app may have shown it again); a
        /// label just appearing shows only if no frame left in the shot would cut or crowd it (else it never shows); a
        /// label that was up and is now cut by the frame is taken down, counted, and fails the film at the end.
        /// </summary>
        private void KeepLabelsToPlan()
        {
            foreach (var r in _hiddenText) if (r != null && r.enabled) r.enabled = false;
            _labelsNow.Clear();
            foreach (var t in BookTexts())
            {
                if (!LabelUp(t, out var rect)) continue;
                // Up last frame, whatever its words now (a line that grows as it is written is still the same label).
                var wasUp = _labelsUp.ContainsKey(t);
                if (!wasUp && UnderGhostHand(rect))
                {
                    TakeDown(t, "appeared under the ghost hand; kept down until the next shot");
                    _labelsKeptDown++;
                    continue;
                }
                if (!wasUp && (!Inside(rect, TextSafe) || !SurvivesRestOfShot(t)))
                {
                    TakeDown(t, "appeared where the rest of the shot would cut it; kept down until the next shot");
                    _labelsKeptDown++;
                    continue;
                }
                if (wasUp && CutByFrame(rect))
                {
                    TakeDown(t, "was up and the frame cut it mid-shot; TAKEN DOWN MID-SHOT");
                    _labelsDropped++;
                    _labelDrops.Add($"{_shotName}: \"{Snippet(t)}\" at frame {_frame}");
                    continue;
                }
                _labelsNow.Add(t);
            }
            _labelsUp.Clear();
            foreach (var t in _labelsNow) _labelsUp[t] = t.text;
        }

        /// <summary>
        /// Whether the ghost hand, as the text check sees it (HandRects), lies over more than a sliver of a label's rectangle:
        /// a label that appears there (a hint, the footer's day) stays down rather than show under the hand.
        /// </summary>
        private bool UnderGhostHand(Rect rect)
        {
            HandRects(_labelHands);
            var covered = 0f;
            foreach (var hand in _labelHands) covered += OverlapArea(rect, hand);
            return covered > 0.03f * rect.width * rect.height;
        }

        private readonly List<Rect> _labelHands = new List<Rect>();

        /// <summary>Whether a label that has just appeared stays clear of the frame's edges for the rest of the shot's path (PlanSafe's share rule).</summary>
        private bool SurvivesRestOfShot(TMP_Text label)
        {
            if (_plan == null || _planAt + 1 >= _plan.Frames) return true;
            var clear = true;
            int frames = 0, crowded = 0;
            Simulate(_plan, _planAt + 1, frame =>
            {
                frames++;
                if (!LabelUp(label, out var rect)) return true;
                if (PlanCuts(rect)) clear = false;
                else if (!Inside(rect, PlanSafe)) crowded++;
                return clear;
            });
            return clear && crowded <= PlanCrowdShare * frames;
        }

        /// <summary>A label on show with some of it in the frame (or about to be), and its rectangle on screen.</summary>
        private bool LabelUp(TMP_Text t, out Rect rect)
        {
            rect = default;
            if (!Showing(t)) return false;
            var own = t.GetComponent<Renderer>();
            if (own == null || !own.enabled) return false;
            if (!ScreenRect(t, out rect)) return false;
            return !(rect.xMax < 0f || rect.xMin > 1f || rect.yMax < 0f || rect.yMin > 1f);
        }

        private static bool Inside(Rect r, float margin) =>
            r.xMin >= margin && r.xMax <= 1f - margin && r.yMin >= margin && r.yMax <= 1f - margin;

        /// <summary>More than a sliver (2% of its own size) past the frame's edge, as the text check counts a cut.</summary>
        private static bool CutByFrame(Rect r)
        {
            var outX = Mathf.Max(0f, -r.xMin) + Mathf.Max(0f, r.xMax - 1f);
            var outY = Mathf.Max(0f, -r.yMin) + Mathf.Max(0f, r.yMax - 1f);
            return outX > 0.02f * r.width || outY > 0.02f * r.height;
        }

        /// <summary>
        /// Takes a label down with all that goes with it: a hint its whole slip, a tab label its whole bookmark (ribbon, tag
        /// and label: round 8 left a blank paper tag on the table where "New page" had been), a page line itself alone.
        /// </summary>
        private void TakeDown(TMP_Text t, string why, bool quiet = false)
        {
            var coach = t.GetComponentInParent<CoachView>();
            var tab = coach == null ? Bookmark(t) : null;
            var root = coach != null ? coach.transform : tab != null ? tab : t.transform;
            foreach (var r in root.GetComponentsInChildren<Renderer>())
            {
                if (r == null || !r.enabled) continue;
                r.enabled = false;
                _hiddenText.Add(r);
            }
            if (quiet) return;
            var sign = coach == null && tab == null && _app != null && _app.director != null &&
                       (_app.director.expansion != null && t.transform.IsChildOf(_app.director.expansion.transform) || FadingAway(t.transform));
            Debug.Log($"[DemoCapture] Labels: {_shotName}: {(coach != null ? "hint slip" : tab != null ? "tab" : sign ? "sign on the built ground" : "page text")} \"{Snippet(t)}\" {why} (frame {_frame}).");
        }

        // The wide shots' subjects: frames of a wide shot (FitBook) with the seed sentence on the page, and with the world's
        // name under it, against frames with each of them shown whole inside the frame. Fewer than SubjectShare fails.
        private const float SubjectShare = 0.8f;
        private int _seedFrames, _seedShown, _nameFrames, _nameShown;

        private void NoteSubjects()
        {
            if (_app.book == null) return;
            foreach (var t in _app.book.GetComponentsInChildren<TMP_Text>())
            {
                var seed = SeedLine(t);
                if (!seed && !NameLine(t)) continue;
                if (!t.isActiveAndEnabled) continue;
                var r = t.GetComponent<Renderer>();
                var whole = Showing(t) && r != null && r.enabled && ScreenRect(t, out var rect) && Inside(rect, 0f);
                if (_moreNow != null)
                {
                    // One of the more worlds: counted as its own, and its name only once its own title is in the footer
                    // (not the thinking line, not an empty footer while the island rises).
                    if (seed) { _moreNow.SeedFrames++; if (whole) _moreNow.SeedShown++; }
                    else if (t.text.IndexOf(_moreNow.Title, StringComparison.Ordinal) >= 0) { _moreNow.NameFrames++; if (whole) _moreNow.NameShown++; }
                    continue;
                }
                if (seed) { _seedFrames++; if (whole) _seedShown++; }
                else { _nameFrames++; if (whole) _nameShown++; }
            }
        }

        private void LogSubjects()
        {
            foreach (var (what, shown, of) in new[] { ("Seed sentence", _seedShown, _seedFrames), ("World name", _nameShown, _nameFrames) })
            {
                var line = $"{what} on screen {shown / (float)Fps:F1} s of {of / (float)Fps:F1} s of wide shots with it on the page";
                if (of == 0) { Debug.Log($"[DemoCapture] Subjects: {line}."); continue; }
                Debug.Log($"[DemoCapture] Subjects: {line} ({shown / (float)of:P0}).");
                if (shown < SubjectShare * of)
                    _subjectFailures.Add($"{what.ToLowerInvariant()}: on screen {shown / (float)Fps:F1} s of {of / (float)Fps:F1} s, under {SubjectShare:P0}");
            }
            // The more worlds, each on its own: its seed sentence and its name whole in the frame on SubjectShare of the frames
            // with them on the page, and the name for at least MoreWorldNameLeast. A world whose page never turned has
            // already failed the film (FilmAnotherWorld).
            foreach (var w in _moreWorlds)
            {
                if (!w.Filmed) continue;
                foreach (var (what, shown, of) in new[] { ("seed sentence", w.SeedShown, w.SeedFrames), ("name", w.NameShown, w.NameFrames) })
                {
                    var line = $"{w.Mark} \"{w.Title}\": {what} on screen {shown / (float)Fps:F1} s of {of / (float)Fps:F1} s with it on the page";
                    if (of == 0)
                    {
                        Debug.LogWarning($"[DemoCapture] Subjects: {line}.");
                        _subjectFailures.Add($"{w.Mark}: the {what} of {w.Title} never reached the page");
                        continue;
                    }
                    Debug.Log($"[DemoCapture] Subjects: {line} ({shown / (float)of:P0}).");
                    if (shown < SubjectShare * of)
                        _subjectFailures.Add($"{w.Mark}: the {what} of {w.Title} on screen {shown / (float)Fps:F1} s of {of / (float)Fps:F1} s, under {SubjectShare:P0}");
                }
                if (w.NameFrames > 0 && w.NameShown < Mathf.RoundToInt(MoreWorldNameLeast * Fps))
                    _subjectFailures.Add($"{w.Mark}: the name {w.Title} was read whole for {w.NameShown / (float)Fps:F1} s, under {MoreWorldNameLeast:F1} s");
            }
        }

        // ---- more worlds: a new page, and two other Showcase worlds rising in turn ----------------------------------
        // Round 13's film showed one world only. After the chronicle the New page ribbon turns the page and two other
        // Showcase worlds rise, each in about four seconds: the pinch and the page clearing on camera, the ink-to-island
        // moment cut into past its ink blot and played MoreWorldsPace times faster than the first world's, the world's name
        // read whole on the page, and a push in on its landmark.

        private const int MoreWorldCount = 2;
        private static readonly string[] MoreWorldMarks = { "second-world", "third-world" };
        private static readonly string[] MoreWorldStills = { "14a-second-world", "14b-third-world" };
        // Each world's wide shot drifts across the same arc the first world's creation was filmed on (-20 to -6 degrees), the
        // second one way and the third the other, so the seed sentence, the name and the island stay in the frame.
        private static readonly (float start, float end)[] MoreWorldYaws = { (-20f, -12f), (-8f, -16f) };
        /// <summary>
        /// How much faster than the film's clock the more worlds' creation plays: about 6.2 s of ink to island in about
        /// 2.2 s. Under 3, since the director steps the moment by at most Motion.MaxDeltaTime (0.1 s) a frame.
        /// </summary>
        private const float MoreWorldsPace = 2.8f;
        // The turn: the hand reaches for the New page ribbon's tag and its pinch closes at MoreWorldPinchAt (GhostHand's
        // pinch closes 0.7 to 1.0 s into its loop); the page clears then, its leaf turns (BookView.NewPageTurnSeconds), the
        // seed is given and written until the ink is about to bleed, MoreWorldTurnMost at the most.
        private const float MoreWorldTurnMost = 2.2f;
        // The turn shot's camera: looking at a point on the book (_turnAcross across, _turnUp over the page) from _turnRange
        // along the line of sight, _turnPitch degrees down and _turnYaw round, drifting TurnDrift degrees round and TurnCreep
        // in, the way the wide shot will go; the cut into the rise changes the angle as well as the time (a cut, not a jump
        // cut). Where it looks from is searched for as the shot starts (SearchTurnPose). Round 16's films each set it by
        // hand and each missed: from the wide shot's own pose (29 degrees down, 20 round) the book filled 52% of the width
        // and the far right corner saw the floor past the desk (8.7%, 9.0%); from 55 degrees down at 0.86 m the book filled
        // up to 93% and the rising leaf, coming at the camera, left the top (43%); at 1.02 m the fit drew back for the leaf
        // until the book filled 45% and the floor showed on 18% of the edges.
        private const float TurnDrift = 4f, TurnCreep = 0.03f;
        private float _turnPitch = 30f, _turnRange = 1f, _turnYaw, _turnAcross, _turnUp = 0.02f, _turnSide = 1f;
        /// <summary>The film's last shot: the last world's named page, held this long before the close on its name.</summary>
        private const float EndPageSeconds = 1.5f;
        /// <summary>The close on the last world's name, held this long before the fade (which holds on it too).</summary>
        private const float EndNameSeconds = 1.5f;
        /// <summary>
        /// The name's line (ascenders to descenders) in its close: brought to EndNameGoal of the frame high; under
        /// EndNameTall fails the film. Its capitals stand about two thirds of the line, so at least 4% of the frame.
        /// </summary>
        private const float EndNameGoal = 0.068f, EndNameTall = 0.06f;
        /// <summary>
        /// The name's line in the end's last framing (EndDesigned): brought to EndWorldGoal of the frame high where a framing
        /// holds the island whole above it, and never under EndWideNameLeast (round 26 ended on 2.4%, round 30 on 3.0%).
        /// </summary>
        private const float EndWorldGoal = 0.045f;
        /// <summary>
        /// The draw back from the name to the world with it, then the hold on that before the fade, seconds. Round 26 drew
        /// back over 1.4 s and held 0.6 s, the island whole only 1.1 s of the 2.0; the nearer end (EndRackNear) is reached
        /// sooner and held longer.
        /// </summary>
        private const float EndRackSeconds = 1.2f, EndWorldSeconds = 2.0f;
        /// <summary>
        /// The name's line in the end's last framing when it is drawn back to EndRackNear's pose: tried at EndWideNameGoal
        /// first, and a held name under EndWideNameLeast is warned (round 26's stood at 2.4%).
        /// </summary>
        private const float EndWideNameGoal = 0.04f, EndWideNameLeast = 0.035f;
        /// <summary>Steps along the draw back from the close to the end page's wide that EndRackNear tries.</summary>
        private const int EndNearSteps = 30;
        /// <summary>Degrees EndRackNear swings each pose round the page's up, through the point between name and island.</summary>
        private static readonly float[] EndNearOrbits = { 0f, -10f, 10f, -20f, 20f };
        /// <summary>Points along the draw back at which the name is checked whole and level when it is planned.</summary>
        private const int EndRackChecks = 12;
        /// <summary>The most the name's baseline may run off level, degrees, or the film fails.</summary>
        private const float EndNameMostTilt = 1.5f;
        /// <summary>
        /// The highest the name's middle may stand in the last framing (0 the frame's foot, 1 its top): low, about the
        /// frame's lower third (round 30's search wanted its top under 0.42 and found nothing).
        /// </summary>
        private const float EndNameHighest = 0.4f;
        /// <summary>How far inside the frame the island's box stands in the last framing, each side.</summary>
        private const float EndIslandInset = 0.03f;
        /// <summary>The nearest the name's close comes, metres, and how much of its distance it drifts in over the hold.</summary>
        private const float EndNameNearest = 0.08f, EndNameDrift = 0.04f;
        /// <summary>How steeply the name's close looks down on the page, degrees up off its plane.</summary>
        private const float EndNameLook = 62f;

        /// <summary>
        /// The main light's shadow map for the film: FilmShadowResolution texels over two cascades, the nearer FilmShadowSplit
        /// of the shadow distance, in place of the headset's one 1024 map over 1.2 m. At that map a texel was about 2 mm, a
        /// villager a handful of them, so in the low caravan close (round 21, 2905 to 2975) a villager's shadow fell across a
        /// roof as a staircase of dark slats. Set by name on the active pipeline asset (the capture's assembly does not
        /// reference URP), each skipped with a note where the asset has no such setting, and put back when the film is done:
        /// in the editor the asset is the project's own.
        /// </summary>
        private void FilmShadows(bool on)
        {
            var asset = (object)QualitySettings.renderPipeline ?? GraphicsSettings.currentRenderPipeline;
            if (asset == null) return;
            if (on)
            {
                _shadowsWere.Clear();
                Swap(asset, "mainLightShadowmapResolution", FilmShadowResolution);
                Swap(asset, "shadowCascadeCount", 2);
                Swap(asset, "cascade2Split", FilmShadowSplit);
                Debug.Log($"[DemoCapture] Shadows: the film's main light map set on {asset}: " +
                          $"{(_shadowsWere.Count > 0 ? string.Join(", ", _shadowsWere.Keys) : "nothing could be set")}.");
            }
            else
            {
                foreach (var kv in _shadowsWere) Swap(asset, kv.Key, kv.Value, keep: false);
                _shadowsWere.Clear();
            }
        }

        private readonly Dictionary<string, object> _shadowsWere = new Dictionary<string, object>();
        private const int FilmShadowResolution = 4096;
        private const float FilmShadowSplit = 0.3f;

        private void Swap(object asset, string name, object value, bool keep = true)
        {
            try
            {
                var prop = asset.GetType().GetProperty(name, System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
                if (prop == null || !prop.CanWrite || !prop.CanRead)
                {
                    Debug.Log($"[DemoCapture] Shadows: {asset.GetType().Name} has no settable {name}; left as it is.");
                    return;
                }
                if (keep) _shadowsWere[name] = prop.GetValue(asset);
                prop.SetValue(asset, Convert.ChangeType(value, prop.PropertyType));
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[DemoCapture] Shadows: could not set {name}: {e.Message}");
            }
        }

        /// <summary>The book's footer showing the last world's name, or null.</summary>
        private TMP_Text EndNameText(string title)
        {
            foreach (var t in BookTexts())
                if (NameLine(t) && t.isActiveAndEnabled && t.text.IndexOf(title, StringComparison.Ordinal) >= 0) return t;
            return null;
        }

        private readonly List<Vector3> _endIsland = new List<Vector3>();
        private (TMP_Text name, Color was) _endInk;

        /// <summary>
        /// The end as one designed shot (EndFraming.Solve): from the close on the name, one S-curve back and up to a framing
        /// from in front of the page, square on to the words so they read level all the way, the name low in the frame
        /// (its middle under EndNameHighest) and between EndWideNameLeast and EndWorldGoal high, whole and clear of the
        /// edges (PlanSafe, so no plan takes it down), the lit island's box whole EndIslandInset inside the frame above it,
        /// and the inkwell out of the frame where any such framing leaves it out. Round 30's search went outward from the
        /// close at pitches up to 60 degrees and found nothing in 1470 framings; this one tries every pitch from a low look
        /// across the page to steeply down. The framing is measured again with the film's own camera (the name's size,
        /// tilt and place, the island whole, the name whole on the way) before it is kept. Null when none holds, with what
        /// stopped it in <paramref name="note"/>.
        /// </summary>
        private Action<float> EndDesigned(TMP_Text name, Action<float> close, out string note)
        {
            note = null;
            var b = name.textBounds;
            if (b.size.x <= 0f || b.size.y <= 0f) { note = "the name has no size"; return null; }
            if (!IslandPoints(_endIsland) || _endIsland.Count == 0) { note = "no island on show"; return null; }
            var tr = name.transform;
            var page = new EndFraming.Page(P(tr.right), P(tr.up), P(-tr.forward));
            var lens = new EndFraming.Lens(_cam.fieldOfView, _cam.aspect, _cam.nearClipPlane);
            var corners = new Point3D[4];
            for (var k = 0; k < 4; k++)
                corners[k] = P(tr.TransformPoint(new Vector3(k % 2 == 0 ? b.min.x : b.max.x, k < 2 ? b.min.y : b.max.y, 0f)));
            var island = new List<Point3D>(_endIsland.Count);
            foreach (var w in _endIsland) island.Add(P(w));
            var setup = new EndFraming.Setup
            {
                Page = page, Lens = lens, NameCorners = corners,
                LineFoot = P(tr.TransformPoint(new Vector3(b.center.x, b.min.y, 0f))),
                LineTop = P(tr.TransformPoint(new Vector3(b.center.x, b.max.y, 0f))),
                Island = island, KeepOut = InkwellPoints(),
                NameSafe = PlanSafe + 0.005f, NameMiddleHighest = EndNameHighest, IslandInset = EndIslandInset,
                TallLeast = EndWideNameLeast, TallGoal = EndWorldGoal,
            };
            var words = EndFraming.Words(setup);
            var pos0 = _cam.transform.position;
            var rot0 = _cam.transform.rotation;
            try
            {
                // Where the close leaves the camera: the move starts there, square on to the words as the close is.
                close(1f);
                if (!EndFraming.FramingOf(P(_cam.transform.position), P(_cam.transform.forward), words, page, lens, out var from))
                {
                    note = "the close does not look down onto the page";
                    return null;
                }
                setup.From = from;
                var found = EndFraming.Solve(setup);
                if (!found.Found)
                {
                    // A framing that holds both can sit between the grid's steps when the name only just reaches
                    // EndWideNameLeast with the island whole: the search again at half the steps before giving up.
                    setup.PlaceStep *= 0.5;
                    setup.PitchStep *= 0.5;
                    var finer = EndFraming.Solve(setup);
                    if (!finer.Found) { note = $"{found}; at half the steps, {finer}"; return null; }
                    found = finer;
                }
                var to = found.Framing;
                // Measured again with the film's own camera, as the film's gates will measure it.
                Place(EndFraming.PoseOf(to, words, page, lens));
                var tall = LineTall(name);
                var tilt = Mathf.Abs(BaselineTilt(name));
                if (tall < EndWideNameLeast || tilt > EndNameMostTilt * 0.5f || !ScreenRect(name, out var rect) || !Inside(rect, PlanSafe)
                    || !IslandInset(EndIslandInset, out _))
                {
                    note = $"{found}; but the film's camera measured the name {tall:P1} high, {tilt:F1} degrees off level, the island " +
                           $"{(IslandInset(EndIslandInset, out _) ? "whole" : "cut")}";
                    return null;
                }
                for (var k = 1; k < EndRackChecks; k++)
                {
                    Place(EndFraming.PoseOf(EndFraming.Between(from, to, EndFraming.SCurve(k / (double)EndRackChecks)), words, page, lens));
                    if (ScreenRect(name, out var r) && Inside(r, TextSafe) && Mathf.Abs(BaselineTilt(name)) <= EndNameMostTilt * 0.5f) continue;
                    note = $"{found}; but the film's camera lost the name on the way there";
                    return null;
                }
                note = found.ToString();
                return t =>
                {
                    var e = EndFraming.SCurve(Mathf.Clamp01(t * EndWorldSeconds / EndRackSeconds));
                    Place(EndFraming.PoseOf(EndFraming.Between(from, to, e), words, page, lens));
                };
            }
            finally
            {
                _cam.transform.SetPositionAndRotation(pos0, rot0);
            }
        }

        /// <summary>The box of the ink pot by the left page (round 30's end had it cut at the frame's left), or null.</summary>
        private List<Point3D> InkwellPoints()
        {
            if (_app == null || _app.book == null) return null;
            var corners = new List<Vector3>();
            foreach (var r in _app.book.GetComponentsInChildren<Renderer>())
                if (r != null && r.enabled && r.name == "Ink pot") AddCorners(r.bounds, corners);
            if (corners.Count == 0) return null;
            var points = new List<Point3D>(corners.Count);
            foreach (var c in corners) points.Add(P(c));
            return points;
        }

        /// <summary>Puts the film's camera where an EndFraming pose says, looking along its forward, its up the pose's up.</summary>
        private void Place(EndFraming.Pose pose) =>
            _cam.transform.SetPositionAndRotation(V(pose.Position), Quaternion.LookRotation(V(pose.Forward), V(pose.Up)));

        private static Point3D P(Vector3 v) => new Point3D(v.x, v.y, v.z);
        private static Vector3 V(Point3D p) => new Vector3((float)p.X, (float)p.Y, (float)p.Z);

        /// <summary>
        /// The draw back from the name's close toward the end page's wide, ending as near the name as keeps the lit island
        /// whole (round 26 drew all the way back to the wide: the name 2.4% of the frame high and leaning 10 degrees, the
        /// island cut by the frame's right edge half the move). Poses are tried along the straight move from the close to
        /// the wide (EndNearSteps), each also swung round the page's up through a point on the page between the name and the
        /// island (EndNearOrbits), drawn in toward that point and turned toward it, and rolled to level the name's baseline; a pose passes with the name whole and clear of the edges
        /// (PlanSafe) and the island's box whole and EndIslandInset inside the frame, not over the name. Of those whose name
        /// stands at least EndWideNameGoal high (then EndWideNameLeast, then 3%, then any), the levellest, then the one with
        /// name and island biggest, whose name stays whole all the way there from the close. Eased over EndRackSeconds,
        /// then held. Null when no pose passes, with what was tried in <paramref name="note"/>.
        /// </summary>
        private Action<float> EndRackNear(TMP_Text name, Action<float> close, Action<float> wide, out string note)
        {
            note = null;
            if (name == null || close == null || wide == null) { note = "no close or wide to draw back between"; return null; }
            var bounds = name.textBounds;
            if (bounds.size.y <= 0f) { note = "the name has no size"; return null; }
            if (!IslandPoints(_endIsland) || _endIsland.Count == 0) { note = "no island on show"; return null; }
            var nameMid = name.transform.TransformPoint(bounds.center);
            var islandMid = Vector3.zero;
            foreach (var p in _endIsland) islandMid += p;
            islandMid /= _endIsland.Count;
            var pivot = Vector3.Lerp(nameMid, islandMid, 0.5f);
            var pos0 = _cam.transform.position;
            var rot0 = _cam.transform.rotation;
            var found = new List<(Vector3 pos, Quaternion rot, float tall, float tilt, float island, float t, float swing)>();
            Vector3 fromPos, toPos;
            Quaternion fromRot, toRot;
            var tried = 0;
            int nameMisses = 0, islandMisses = 0, wayMisses = 0;
            try
            {
                close(1f);
                fromPos = _cam.transform.position;
                fromRot = _cam.transform.rotation;
                wide(1f);
                toPos = _cam.transform.position;
                toRot = _cam.transform.rotation;
                var face = -name.transform.forward; // the page's up: the side its words are read from
                for (var ti = 0; ti <= EndNearSteps; ti++)
                for (var oi = 0; oi < EndNearOrbits.Length; oi++)
                {
                    var t = ti / (float)EndNearSteps;
                    // Swung round the page's up through the point between name and island: toward the name's side the name
                    // comes nearer and the island stands behind it, so the two sit closer across the frame.
                    var swing = Quaternion.AngleAxis(EndNearOrbits[oi], face);
                    var basePos = pivot + swing * (Vector3.Lerp(fromPos, toPos, t) - pivot);
                    var baseRot = swing * Quaternion.Slerp(fromRot, toRot, t);
                    for (var ki = 0; ki <= 8; ki++)
                    for (var ai = 0; ai <= 2; ai++)
                    {
                        if (ki == 0 && ai > 0) continue; // turning toward the pivot from the path itself only drifts off it
                        var pos = Vector3.Lerp(basePos, pivot, 0.05f * ki);
                        var toward = pivot - pos;
                        if (toward.sqrMagnitude < 1e-6f) continue;
                        var rot = Quaternion.Slerp(baseRot, Quaternion.LookRotation(toward, baseRot * Vector3.up), 0.5f * ai);
                        _cam.transform.SetPositionAndRotation(pos, rot);
                        var lean = BaselineTilt(name);
                        if (Mathf.Abs(lean) >= 89f) { nameMisses++; continue; }
                        for (var ri = 0; ri <= 2; ri++)
                        {
                            tried++;
                            var rolled = rot;
                            if (ri > 0)
                            {
                                // Rolled about the line of sight by half or all of the lean, whichever way levels it.
                                var a = rot * Quaternion.Euler(0f, 0f, lean * 0.5f * ri);
                                var b = rot * Quaternion.Euler(0f, 0f, -lean * 0.5f * ri);
                                _cam.transform.rotation = a;
                                var la = Mathf.Abs(BaselineTilt(name));
                                _cam.transform.rotation = b;
                                rolled = la <= Mathf.Abs(BaselineTilt(name)) ? a : b;
                            }
                            _cam.transform.SetPositionAndRotation(pos, rolled);
                            if (!ScreenRect(name, out var nameRect) || !Inside(nameRect, PlanSafe + 0.005f)) { nameMisses++; continue; }
                            if (!IslandInset(EndIslandInset, out var box)) { islandMisses++; continue; }
                            var overlapX = Mathf.Min(box.xMax, nameRect.xMax) - Mathf.Max(box.xMin, nameRect.xMin);
                            var overlapY = Mathf.Min(box.yMax, nameRect.yMax) - Mathf.Max(box.yMin, nameRect.yMin);
                            if (overlapX > 0f && overlapY > 0f && overlapX * overlapY > 0.1f * nameRect.width * nameRect.height) { islandMisses++; continue; }
                            found.Add((pos, rolled, LineTall(name), Mathf.Abs(BaselineTilt(name)), box.height, t, EndNearOrbits[oi]));
                        }
                    }
                }
                // First the poses that pass the end's gates (level to within EndNameMostTilt, the name at least
                // EndWideNameLeast high); only then the rest, which the gates fail (round 30 ended on one: 3.0%, 3.3 degrees).
                foreach (var (goal, mostTilt) in new[] { (EndWideNameGoal, EndNameMostTilt * 0.8f), (EndWideNameLeast, EndNameMostTilt * 0.8f),
                                                         (EndWideNameGoal, 90f), (EndWideNameLeast, 90f), (0.03f, 90f), (0f, 90f) })
                {
                    var pick = new List<(Vector3 pos, Quaternion rot, float tall, float tilt, float island, float t, float swing)>();
                    foreach (var f in found) if (f.tall >= goal && f.tilt <= mostTilt) pick.Add(f);
                    if (pick.Count == 0) continue;
                    // The levellest (to a degree), then name and island biggest.
                    pick.Sort((x, y) =>
                    {
                        var c = Mathf.Round(x.tilt).CompareTo(Mathf.Round(y.tilt));
                        return c != 0 ? c : (y.tall + y.island).CompareTo(x.tall + x.island);
                    });
                    foreach (var f in pick)
                    {
                        // The name whole all the way there from the close.
                        var way = true;
                        for (var k = 1; k < EndRackChecks && way; k++)
                        {
                            var e = Ease(k / (float)EndRackChecks);
                            _cam.transform.SetPositionAndRotation(Vector3.Lerp(fromPos, f.pos, e), Quaternion.Slerp(fromRot, f.rot, e));
                            way = ScreenRect(name, out var r) && Inside(r, TextSafe);
                        }
                        if (!way) { wayMisses++; continue; }
                        note = $"drawn back {f.t:P0} of the way to the end page's wide, swung {f.swing:F0} degrees round the page and drawn in toward it, the name's line {f.tall:P1} of the frame high and level to " +
                               $"{f.tilt:F1} degrees, the island's box {f.island:P0} of it high and {EndIslandInset:P0} inside; {tried} framings tried, {found.Count} held both";
                        var endP = f.pos;
                        var endR = f.rot;
                        var startP = fromPos;
                        var startR = fromRot;
                        return t =>
                        {
                            var e = Ease(Mathf.Clamp01(t * EndWorldSeconds / EndRackSeconds));
                            _cam.transform.SetPositionAndRotation(Vector3.Lerp(startP, endP, e), Quaternion.Slerp(startR, endR, e));
                        };
                    }
                }
            }
            finally
            {
                _cam.transform.SetPositionAndRotation(pos0, rot0);
            }
            note = $"{tried} framings tried: {nameMisses} lost the name or its place clear of the edges, {islandMisses} the island, {wayMisses} the name on the way there";
            return null;
        }

        /// <summary>
        /// Whether the end's island (_endIsland, as IslandPoints last found it) stands whole in the frame as the camera stands,
        /// its box <paramref name="inset"/> inside every edge and all of it in front of the camera; with that box.
        /// </summary>
        private bool IslandInset(float inset, out Rect box)
        {
            box = default;
            if (_endIsland.Count == 0) return false;
            float x0 = float.MaxValue, x1 = float.MinValue, y0 = float.MaxValue, y1 = float.MinValue;
            foreach (var w in _endIsland)
            {
                var p = _cam.WorldToViewportPoint(w);
                if (p.z <= _cam.nearClipPlane) return false;
                x0 = Mathf.Min(x0, p.x); x1 = Mathf.Max(x1, p.x);
                y0 = Mathf.Min(y0, p.y); y1 = Mathf.Max(y1, p.y);
            }
            box = Rect.MinMaxRect(x0, y0, x1, y1);
            return Inside(box, inset);
        }

        /// <summary>
        /// The draw back from the name's close to a framing of its own (the end page's wide): eased over EndRackSeconds, then
        /// held there to EndWorldSeconds. Null when either camera is missing.
        /// </summary>
        private Action<float> EndRackTo(Action<float> close, Action<float> wide)
        {
            if (close == null || wide == null) return null;
            var pos0 = _cam.transform.position;
            var rot0 = _cam.transform.rotation;
            close(1f);
            var fromPos = _cam.transform.position;
            var fromRot = _cam.transform.rotation;
            wide(1f);
            var toPos = _cam.transform.position;
            var toRot = _cam.transform.rotation;
            _cam.transform.SetPositionAndRotation(pos0, rot0);
            return t =>
            {
                var e = Ease(Mathf.Clamp01(t * EndWorldSeconds / EndRackSeconds));
                _cam.transform.SetPositionAndRotation(Vector3.Lerp(fromPos, toPos, e), Quaternion.Slerp(fromRot, toRot, e));
            };
        }

        /// <summary>How far, in degrees, a text's baseline runs off level on screen (its glyphs' middle line, end to end).</summary>
        private float BaselineTilt(TMP_Text t)
        {
            var b = t.textBounds;
            if (b.size.x <= 0f) return 0f;
            var p0 = _cam.WorldToViewportPoint(t.transform.TransformPoint(new Vector3(b.min.x, b.center.y, 0f)));
            var p1 = _cam.WorldToViewportPoint(t.transform.TransformPoint(new Vector3(b.max.x, b.center.y, 0f)));
            if (p0.z <= _cam.nearClipPlane || p1.z <= _cam.nearClipPlane) return 90f;
            return Mathf.Atan2((p1.y - p0.y) * FrameH, Mathf.Abs(p1.x - p0.x) * FrameW) * Mathf.Rad2Deg;
        }

        private readonly List<float> _contrastLums = new List<float>();

        /// <summary>
        /// The name's contrast on screen: the relative luminance of every other pixel in its rectangle on the frame last
        /// written (Contrast.Measure: the darkest few as the ink, the bulk as the paper). False with no frame or too few pixels.
        /// </summary>
        private bool MeasureNameContrast(TMP_Text name, out float ratio, out float ink, out float paper)
        {
            ratio = 1f;
            ink = paper = 0f;
            if (_frameTex == null || !ScreenRect(name, out var r)) return false;
            var x0 = Mathf.Clamp(Mathf.FloorToInt(r.xMin * FrameW), 0, FrameW - 1);
            var x1 = Mathf.Clamp(Mathf.CeilToInt(r.xMax * FrameW), 0, FrameW - 1);
            var y0 = Mathf.Clamp(Mathf.FloorToInt(r.yMin * FrameH), 0, FrameH - 1);
            var y1 = Mathf.Clamp(Mathf.CeilToInt(r.yMax * FrameH), 0, FrameH - 1);
            if (x1 <= x0 || y1 <= y0) return false;
            var px = _frameTex.GetPixels(x0, y0, x1 - x0, y1 - y0);
            _contrastLums.Clear();
            for (var i = 0; i < px.Length; i += 2) _contrastLums.Add(Contrast.Luminance(px[i].r, px[i].g, px[i].b));
            return Contrast.Measure(_contrastLums, out ratio, out ink, out paper);
        }

        /// <summary>
        /// The close on the name: the camera on the line from where it stands now to the middle of the name's words, at the
        /// distance that makes the line EndNameGoal of the frame high (measured, three times, as it comes in), drifting in
        /// EndNameDrift of that over the shot; null when the name can't be measured.
        /// </summary>
        private Action<float> EndNameClose(TMP_Text name)
        {
            var b = name.textBounds;
            if (b.size.y <= 0f) return null;
            var aim = name.transform.TransformPoint(b.center);
            var most = (_cam.transform.position - aim).magnitude;
            if (most < 1e-3f) return null;
            // Square on to the words, not along the wide's line (round 24's close came in at a slant: the name ran
            // downhill in a corner of the frame over a band of empty desk): from in front of the line, EndNameLook degrees
            // up off the page, the frame's up the words' own up, so the name reads level across the middle of the frame.
            var face = -name.transform.forward;  // the side the words are read from
            var wordsUp = name.transform.up;
            var dir = (Mathf.Cos(EndNameLook * Mathf.Deg2Rad) * -wordsUp + Mathf.Sin(EndNameLook * Mathf.Deg2Rad) * face).normalized;
            var up = wordsUp;
            var distance = most;
            for (var k = 0; k < 3; k++)
            {
                _cam.transform.position = aim + dir * distance;
                _cam.transform.LookAt(aim, up);
                var tall = LineTall(name);
                if (tall <= 0f) return null;
                distance = Mathf.Clamp(distance * tall / EndNameGoal, EndNameNearest, most);
            }
            var d = distance;
            return t =>
            {
                _cam.transform.position = aim + dir * (d * (1f - EndNameDrift * Ease(t)));
                _cam.transform.LookAt(aim, up);
            };
        }

        /// <summary>A text's line on screen, as a share of the frame's height: its glyphs' bottom to top through their middle.</summary>
        private float LineTall(TMP_Text t)
        {
            var b = t.textBounds;
            if (b.size.y <= 0f) return 0f;
            var p0 = _cam.WorldToViewportPoint(t.transform.TransformPoint(new Vector3(b.center.x, b.min.y, 0f)));
            var p1 = _cam.WorldToViewportPoint(t.transform.TransformPoint(new Vector3(b.center.x, b.max.y, 0f)));
            if (p0.z <= _cam.nearClipPlane || p1.z <= _cam.nearClipPlane) return 0f;
            var dx = (p1.x - p0.x) * FrameW;
            var dy = (p1.y - p0.y) * FrameH;
            return Mathf.Sqrt(dx * dx + dy * dy) / FrameH;
        }
        private const float MoreWorldPinchAt = 0.75f;
        private const int MoreWorldLetGoFrames = 4;         // the hand lets go this many frames after the page turns
        private const int MoreWorldPinchAfterCut = 4;       // the pinch (and the leaf's lift) this many frames after the turn's cut
        // The rise is cut into once the ink has bled (its grey blot, the same for every world, played once, for the first
        // world) and the island's first layer is up: CreationSequence.InkBleedEnd and one layer's stagger more, about 60%
        // through the creation. The frames before it run unfilmed and unheard, at most MoreWorldSkipMost.
        private const float MoreWorldCutInto = CreationSequence.LayerStagger;
        private const float MoreWorldSkipMost = 3f;
        private const float MoreWorldWideSeconds = 1.6f;    // the wide shot's drift: the island folding up, standing and named
        private const float MoreWorldNameSeconds = 1.0f;    // the name, read whole on the page, before the push in
        private const float MoreWorldMoreSeconds = 1.5f;    // the most the wide shot is held past its drift waiting for the name
        // The most the wide shot is held past that for a villager's line to be read before the cut (ReadingTime): no longer
        // than a line stays up.
        private const float MoreWorldLineMost = VillagerView.SpeechSeconds;
        private const float MoreWorldStillAfter = 0.5f;     // its still: this long after the name is first whole in the frame
        /// <summary>The least time a more world's name must be whole in the frame, or the film fails.</summary>
        private const float MoreWorldNameLeast = 0.8f;
        // The push in on the landmark: from LandmarkFrom times its distance in to it over MoreWorldLandmarkSeconds, aimed
        // at its middle from LandmarkRise above (height over distance: about 29 degrees), near enough that the landmark and
        // the ground round it (LandmarkContext times its radius, at least LandmarkContextLeast) fill the frame with a tenth
        // to spare. Round 11's dune push in looked down from high (KeepOnDesk tilted it up to 14 degrees more, toward 45):
        // the camera's pitch is held to LandmarkLeastPitch to LandmarkMostPitch on every frame, or the film fails.
        // Round 20's judges: at 1.1 s each the second and third worlds went by in a glimpse, too short to take in a new world.
        private const float MoreWorldLandmarkSeconds = 2f;
        /// <summary>The landmark push's frame the Glass Reef sings out on (round 17, A1: on the cut, its ring was gone before its swell showed).</summary>
        private const int GlassSingFrame = 6;
        private const float LandmarkFrom = 1.45f, LandmarkRise = 0.55f;
        private const float LandmarkLeastPitch = 25f, LandmarkMostPitch = 35f;
        // Round 12 (V6, 1:31.0): that band, right for the Star Stone, turned the Glass Reef's low look up its spires (round
        // 11) into a look down on them. A drawn landmark taller than it is wide (TallLandmark: the reef's spires, a peak) is
        // pushed in on TallLandmarkLower degrees lower, from TallRise (about 13 degrees down, round 13's 10 to 15), its pitch
        // held to the same band moved down as far; when no turn from there has it in plain sight, it goes back to the usual
        // rise and band.
        private const float TallLandmarkLower = 16f;
        private static readonly float TallRise = Mathf.Tan((Mathf.Atan(LandmarkRise) * Mathf.Rad2Deg - TallLandmarkLower) * Mathf.Deg2Rad);
        /// <summary>The push in's rise now (height over distance): LandmarkRise, or TallRise for a tall landmark.</summary>
        private float _landmarkRise = LandmarkRise;
        private const float LandmarkNearest = 0.2f, LandmarkFarthest = 0.55f;
        private const float LandmarkContext = 2.2f, LandmarkContextLeast = 0.05f;
        /// <summary>A world with no drawn landmark (a volcano, a peak, crystals) is pushed in on its tallest kind of building.</summary>
        private static readonly string[] LandmarkKinds = { "monument", "tower", "temple" };

        /// <summary>One of the more worlds: what it is, and its subject counts (NoteSubjects) while it is filmed.</summary>
        private sealed class MoreWorld
        {
            public string Mark, Still, Title;
            public string Seed;      // as the Showcase file has it, so the app finds it among its own
            public Worldsmith.Core.WorldSpec Spec;
            public int SeedFrames, SeedShown, NameFrames, NameShown;
            public bool Filmed;      // the page turned and its seed was given
            public bool StillTaken;
            public Action<float> Closing; // where its last shot left the camera, for the film's fade
            public bool ClosingFit;
        }

        private readonly List<MoreWorld> _moreWorlds = new List<MoreWorld>();
        private MoreWorld _moreNow;  // the more world being filmed, whose subjects NoteSubjects counts; null for the first world

        /// <summary>
        /// Other Showcase worlds to film after the first: the app's own Showcase list (loaded from StreamingAssets/Showcase,
        /// the files ShowcaseWorlds reads for the EditMode tests, which this PlayMode assembly cannot reference), in the
        /// app's order, those of another biome than the first world's first (another climate and landmark: crystal, dunes),
        /// then any other seed.
        /// </summary>
        private List<Worldsmith.Core.WorldSpec> MoreShowcaseWorlds(int count)
        {
            var field = typeof(WorldsmithApp).GetField("_showcase", BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.IsNotNull(field, "WorldsmithApp._showcase was renamed; update the capture.");
            var all = field.GetValue(_app) as List<Worldsmith.Core.WorldSpec>;
            var picked = new List<Worldsmith.Core.WorldSpec>();
            if (all == null) return picked;
            var first = all.Find(w => w != null && w.seed == Seed);
            var firstBiome = first != null ? first.biome : null;
            foreach (var w in all)
                if (picked.Count < count && OtherWorld(w) && !string.Equals(w.biome, firstBiome, StringComparison.OrdinalIgnoreCase)) picked.Add(w);
            foreach (var w in all)
                if (picked.Count < count && OtherWorld(w) && !picked.Contains(w)) picked.Add(w);
            var names = new List<string>();
            foreach (var w in picked) names.Add($"{w.title} ({w.biome})");
            Debug.Log($"[DemoCapture] More worlds: {(names.Count > 0 ? string.Join(", ", names) : "none")} after {(first != null ? first.title : "the first world")} ({firstBiome ?? "no biome"}).");
            return picked;
        }

        private static bool OtherWorld(Worldsmith.Core.WorldSpec w) =>
            w != null && !string.IsNullOrWhiteSpace(w.seed) && !string.IsNullOrWhiteSpace(w.title) && w.seed.Trim() != Seed;

        /// <summary>
        /// Turns to a new page and films one more world rising on it, in about four seconds and three shots. The turn, cut to
        /// on <paramref name="turnCamera"/> (the reader's view of the book, looked down on from in front) with the New page tab
        /// framed as a subject (FitBook), so it is whole on screen when the ghost hand pinches it at MoreWorldPinchAt: two
        /// pinches on the ribbon (the first arms it, the second turns the page with its sound; the ribbon's own call when no
        /// pinch reaches it from here) clear the page, its leaf lifts and folds over (BookView.TurnToNewPage, filmed at the
        /// film's own pace) carrying the old world on it until upright, its whole sweep framed (FitBook, _fitLeafSweep) and
        /// watched (WatchLeaf, JudgeLeaf: no blank leaf, no leaf out of the frame), and the world's seed is given as a picked
        /// card gives it. The turn is filmed until the next frame
        /// would show the ink start to bleed (CreationSequence.InkBleedStart); from there the blot runs unfilmed to
        /// MoreWorldCutInto past its end. The rise, wide on <paramref name="camera"/> until the name has been whole in the
        /// frame MoreWorldNameSeconds. Then a push in on the world's landmark (FilmLandmark), with no line up, and in the
        /// dune town its caravan setting out (FilmCaravan).
        /// A world whose seed is nocturnal is lit at night (NightHour) from the cut into its rise, so its lanterns show.
        /// </summary>
        private IEnumerator FilmAnotherWorld(MoreWorld w, MethodInfo submit, MethodInfo newPage, Action<float> turnCamera,
                                             Action<float> camera)
        {
            var app = _app;
            var director = app.director;
            var nocturnal = w.Spec != null && Worldsmith.Core.WorldBehaviour.For(w.Spec).Nocturnal;
            _seedNow = w.Seed.Trim();
            _moreNow = w;

            // The creation's own clock, so the rise is cut into at the same moment of it for every world.
            CreationSequence sequence = null;
            var creationAt = -1f;
            Action<CreationSequence, float> onCreation = (seq, t) => { sequence = seq; creationAt = t; };
            director.CreationProgress += onCreation;

            // The turn. The hand takes the ribbon by its paper tag (the words it pinches are its target, as in the app's
            // own hints); every other line on the book it steps round (GhostHand.KeepOffWords), and should it still lie
            // over one it lets go early (KeepTurnHandOffWords). The old world's lines come down: the page is about to clear.
            // Round 11's chronicle shot carried on into the turn with "New page" kept off by its plan, so the ribbon was
            // never seen: the turn is its own shot now, cut to, and FitBook keeps the tab in the frame as a subject.
            var ribbon = Ribbon(BookView.NewPageId);
            if (ribbon != null && app.book.TryGetRibbon(BookView.NewPageId, out var tag))
                ShowGhost(GhostGesture.Pinch, ribbon.transform, tag - ribbon.transform.position);
            HushAllSlips();
            _eachFrame = KeepTurnHandOffWords;
            _fitTabSubject = BookView.NewPageId;
            // The leaf's whole sweep is framed too, the world it will carry over included (round 12, V5: half the leaf left
            // the top of the frame), measured now, as the turn's plan is played.
            _fitLeafSweep = true;
            _fitLeafLoad = app.book.LeafLoad(out var leafLoad) ? leafLoad : (Bounds?)null;
            SearchTurnPose(w.Mark);
            var leaf = new LeafWatch();
            // Round 16 (V1, 2627 to 2647 and 2759 to 2779): the turn opened on 0.7 s of a still book while the hand reached
            // in for the ribbon. The hand now reaches in unfilmed (and unheard) before the cut, the camera already where the
            // turn starts, so its pinch, and the leaf with it, comes MoreWorldPinchAfterCut frames into the shot.
            var reachFrames = Mathf.Max(0, Mathf.RoundToInt(MoreWorldPinchAt * Fps) - MoreWorldPinchAfterCut);
            for (var k = 0; k < reachFrames; k++)
            {
                turnCamera(0f);
                HushAllSlips();
                yield return null;
            }
            var pinchFrame = Mathf.RoundToInt(MoreWorldPinchAt * Fps) - reachFrames;
            var mostFrames = Mathf.RoundToInt(MoreWorldTurnMost * Fps);
            // Round 17's judges (V3): the vertical cut of the turn was cropped round where the new island would stand, so the
            // leaf and the old world on it swept out of the window. It follows them now: the ribbon and the old world before
            // the pinch, the leaf (with the old world on it, its first half) as it turns, then back to where the old world
            // stood, the page the new one rises on.
            var turnSpot = new TurnSpotState { Ribbon = ribbon };
            // Round 17 (V2, 2627 to 2635): the first world's rope bridge hung off the book's right edge over the floor as
            // the leaf turned. What the village built beside the book is hidden for the turn, as the outpost's sign is.
            var builtHidden = HideBuilt();
            CropSpotNext("the New page leaf with the old world on it", () => TurnSpot(turnSpot));
            var turnPlan = new ShotPath().Then(MoreWorldTurnMost, turnCamera, true);
            var turnedAt = -1;
            var paced = -1;
            var refused = false;
            var tabWhole = false;
            var blotNext = false;
            var turnedBy = "two pinches on the New page ribbon";
            var turnFrames = 0;
            for (var i = 0; i < mostFrames; i++)
            {
                if (turnedAt < 0 && i > pinchFrame) break; // the page never turned
                if (refused) break;
                // Stop before the frame that would show the ink start to bleed: its grey blot, the same for every world, was
                // filmed once, for the first world (round 11 filmed it a third time under the dune town's long seed).
                // (At the quickened pace, should this frame be the one that quickens it: a frame early at worst.)
                var step = Mathf.Min(Mathf.Max(Time.timeScale, MoreWorldsPace) / Fps, Worldsmith.Core.Design.Motion.MaxDeltaTime);
                blotNext = sequence != null && creationAt + step >= sequence.InkBleedStart;
                if (turnedAt >= 0 && (blotNext || app.Flow.State == ExperienceState.Living)) break;
                // Round 17 (V2, 2640 to 2646): seven frames of a near-blank page ended each turn. The shot holds
                // TurnHoldAfterLand frames once the leaf has landed, then cuts to the rise.
                if (paced >= 0 && i > paced + TurnHoldAfterLand) break;
                var frame = i;
                Action<float> move = _ =>
                {
                    turnCamera(frame / (float)Mathf.Max(1, mostFrames - 1));
                    // Before the app's frame, so the cleared page is what this frame films (a world taken away after it would
                    // still be drawn in it).
                    if (frame == pinchFrame)
                    {
                        for (var press = 0; press < 2 && ribbon != null && app.Flow.State != ExperienceState.Open; press++)
                            Tap(ribbon.transform, fromAbove: false);
                        for (var press = 0; press < 2 && app.Flow.State != ExperienceState.Open; press++)
                        {
                            newPage.Invoke(app, null);
                            turnedBy = "the ribbon's own call (no clear pinch on it from here)";
                        }
                        if (app.Flow.State == ExperienceState.Open)
                        {
                            turnedAt = frame;
                            // The first pinch's note ("pinch the ribbon again") has done its work; left up, it would lie over the new name.
                            app.book.ShowNote("");
                            submit.Invoke(app, new object[] { w.Seed });
                            UseLiveBrain(director);
                            refused = app.Flow.State == ExperienceState.Open;
                            if (!refused) w.Filmed = true;
                        }
                    }
                    // The leaf turns at the film's own pace; only then does the writing quicken (MoreWorldsPace).
                    if (turnedAt >= 0 && !refused && paced < 0 && frame > turnedAt && !app.book.NewPageTurning)
                    {
                        paced = frame;
                        Time.timeScale = MoreWorldsPace;
                    }
                    if (turnedAt >= 0 && frame == turnedAt + MoreWorldLetGoFrames) HideGhost();
                };
                Action<int> tabCheck = _ =>
                {
                    if (frame != pinchFrame) return;
                    var label = ribbon != null ? ribbon.GetComponentInChildren<TMP_Text>() : null;
                    var r = label != null ? label.GetComponent<Renderer>() : null;
                    tabWhole = label != null && r != null && r.enabled && LabelUp(label, out var rect) && Inside(rect, 0f);
                };
                Action<int> afterTurnFrame = k => { tabCheck(k); WatchLeaf(leaf); NoteTurnBook(); };
                yield return Shot(1f / Fps, move, mark: i == 0 ? w.Mark : null, fit: true, plan: i == 0 ? turnPlan : null,
                                  continues: i > 0, afterFrame: afterTurnFrame);
                turnFrames++;
            }
            HideGhost();
            foreach (var r in builtHidden) if (r != null) r.enabled = true;
            _eachFrame = null;
            _fitTabSubject = null;
            _fitLeafSweep = false;
            _fitLeafLoad = null;
            if (turnedAt >= 0 && !tabWhole)
                _subjectFailures.Add($"{w.Mark}: the New page tab was not whole in the frame as the hand pinched it");
            if (turnedAt >= 0 && !refused) JudgeLeaf(w, leaf);
            if (turnedAt < 0 || refused)
            {
                director.CreationProgress -= onCreation;
                Time.timeScale = 1f;
                if (turnedAt < 0)
                {
                    Debug.LogWarning($"[DemoCapture] {w.Mark}: the page did not turn (state {app.Flow.State}), so {w.Title} is not filmed.");
                    _subjectFailures.Add($"{w.Mark}: the page did not turn for {w.Title} (state {app.Flow.State})");
                }
                else
                {
                    Debug.LogWarning($"[DemoCapture] {w.Mark}: the seed \"{w.Seed}\" was refused ({app.Flow.LastError}).");
                    _subjectFailures.Add($"{w.Mark}: the seed of {w.Title} was refused");
                }
                yield break;
            }
            if (paced < 0) Time.timeScale = MoreWorldsPace; // the turn shot ended with the leaf still up (logged below)
            var leafNote = paced >= 0 ? $"its leaf turned in {(paced - turnedAt) / (float)Fps:F2} s" : "its leaf still turning when the shot ended";
            var turnEnd = blotNext ? "just before the ink began to bleed" : app.Flow.State == ExperienceState.Living ? "with the world already standing"
                        : $"at its most, {MoreWorldTurnMost:F1} s, the ink not yet bleeding";

            // The night town is lit at night, its lanterns glowing; a day town at the held morning. Set before the frames
            // run unfilmed, so the light has settled by the cut.
            if (nocturnal && _day != null) _day.HourOverride = NightHour;
            else HoldDaylight();

            // The ink's blot and the first layer run unfilmed (and unheard), then the cut into the rise.
            var skipped = 0;
            var skipMost = Mathf.RoundToInt(MoreWorldSkipMost * Fps);
            while (skipped < skipMost && app.Flow.State != ExperienceState.Living
                   && (sequence == null || creationAt < sequence.InkBleedEnd + MoreWorldCutInto))
            {
                skipped++;
                yield return null;
            }
            director.CreationProgress -= onCreation;
            var cutAt = sequence != null && sequence.Duration > 0f ? creationAt / sequence.Duration : 1f;

            // The rise, wide, until the name has been whole in the frame MoreWorldNameSeconds.
            var start = _frame;
            var landed = -1;
            Action<int> watch = i =>
            {
                // Once the world lives the clock goes back to the film's pace, for the name and the villagers.
                if (landed < 0 && app.Flow.State == ExperienceState.Living) { landed = _frame; Time.timeScale = 1f; }
                if (!w.StillTaken && w.NameShown >= Mathf.RoundToInt(MoreWorldStillAfter * Fps)) { w.StillTaken = true; Still(w.Still); }
            };
            var wideFrames = Mathf.RoundToInt(MoreWorldWideSeconds * Fps);
            var wideMost = wideFrames + Mathf.RoundToInt(MoreWorldMoreSeconds * Fps);
            var nameFrames = Mathf.RoundToInt(MoreWorldNameSeconds * Fps);
            // Then held, at most MoreWorldLineMost, while a villager's line is whole on screen and not yet read (ReadingTime):
            // round 12's third world ended its wide 0.9 s into "Rest, Kesh. The Date Grove will keep." and the push in cut
            // it down. While it holds nobody else starts a line (taken down before its first frame is filmed), so the hold
            // ends once the lines already up have been read.
            var widePlan = new ShotPath().Then(MoreWorldWideSeconds, camera, true)
                                         .Then(MoreWorldMoreSeconds + MoreWorldLineMost, _ => camera(1f), true);
            var wide = 0;
            var lineHeld = 0;
            var lineMost = Mathf.RoundToInt(MoreWorldLineMost * Fps);
            var reading = new HashSet<VillagerView>();
            var eachFrame = _eachFrame;
            while (true)
            {
                if (wide >= wideMost || w.NameShown >= nameFrames)
                {
                    if (lineHeld >= lineMost || !LinesToRead(lineHeld == 0 ? reading : null)) break;
                    if (lineHeld == 0)
                        _eachFrame = () =>
                        {
                            eachFrame?.Invoke();
                            var live = VillagerView.Live;
                            for (var i = live.Count - 1; i >= 0; i--)
                                if (live[i] != null && live[i].Speaking && !reading.Contains(live[i])) WorldsmithApp.HushVillager(live[i]);
                        };
                    lineHeld++;
                }
                var at = Mathf.Clamp01(wide / (float)Mathf.Max(1, wideFrames - 1));
                yield return Shot(1f / Fps, _ => camera(at), fit: true, plan: wide == 0 ? widePlan : null, continues: wide > 0, afterFrame: watch);
                wide++;
            }
            _eachFrame = eachFrame;
            if (lineHeld > 0)
                Debug.Log($"[DemoCapture] {w.Mark}: the wide shot held {lineHeld / (float)Fps:F1} s more for {reading.Count} villager line(s) to be read" +
                          $"{(LinesToRead(null) ? $"; still unread at the most it may hold, {MoreWorldLineMost:F1} s" : "")}.");
            Time.timeScale = 1f;
            if (!w.StillTaken) { w.StillTaken = true; Still(w.Still); }
            var rose = landed >= 0 ? $"stood and was named {(landed - start) / (float)Fps:F1} s into the wide shot" : "never finished rising";
            Debug.Log($"[DemoCapture] {w.Mark}: {w.Title} (\"{w.Seed}\"){(nocturnal ? ", a night town, lit at night" : "")}: the page turned by " +
                      $"{turnedBy}, on camera, {turnedAt} frames after the cut (the hand's reach run unfilmed for {reachFrames} frames before it), " +
                      $"the New page tab {(tabWhole ? "whole" : "NOT whole")} in the frame at the pinch; {leafNote}; " +
                      $"the turn shot ran {turnFrames / (float)Fps:F2} s and ended {turnEnd}; " +
                      $"the rise cut into {cutAt:P0} through ({skipped} frames unfilmed); it {rose}, its name whole " +
                      $"{w.NameShown / (float)Fps:F1} s; the wide shot ran {wide / (float)Fps:F1} s.");

            yield return FilmLandmark(w);
            yield return FilmCaravan(w);
        }

        // ---- the New page leaf: the old world goes over on it ----------------------------------------------------------
        // Round 12 (V5, 1:28.4 and 1:32.8): the old world blinked off a frame before the leaf lifted, so a blank sheet turned,
        // half of it out of the top of the frame. The app now carries the old page over on the leaf (BookView.LiftOldPage,
        // TurnToNewPage) and the turn shot frames the leaf's sweep (FitBook, _fitLeafSweep). Each frame of the turn is
        // measured: in the turn's first half (the leaf short of upright, BookView.OldPageGoesAt) the old world must stand on
        // the leaf with LeafWorldInside of its screen box in the frame, on every frame but LeafBlankMost; and the leaf's
        // paper, whole turn long, may leave the frame by more than LeafCutSlack of its box on at most LeafCutMost frames.
        private const float LeafWorldInside = 0.6f;   // share of the carried world's screen box that must be in the frame
        private const float LeafWorldLeast = 0.02f;   // and its least height, as a share of the frame's: there, not a speck
        private const int LeafBlankMost = 1;          // first-half frames the leaf may be filmed without it (the first frame's own lag)
        private const float LeafCutSlack = 0.02f;     // a sliver of the leaf's box past the edge is not a cut
        private const int LeafCutMost = 2;            // frames the leaf may be cut

        /// <summary>What the turn's frames showed of the New page leaf (WatchLeaf), for JudgeLeaf.</summary>
        private sealed class LeafWatch
        {
            public int FirstHalf, Carried, Turning, Cut;
            public float WorstOut, LeastInside = 1f;
        }

        private readonly List<Vector3> _leafPoints = new List<Vector3>();

        /// <summary>Hides every renderer of what the village built beside the book (its crossings); returns them, to show again.</summary>
        private List<Renderer> HideBuilt()
        {
            var hidden = new List<Renderer>();
            var built = _app != null && _app.director != null ? _app.director.expansion : null;
            if (built == null) return hidden;
            foreach (var r in built.GetComponentsInChildren<Renderer>())
            {
                if (r == null || !r.enabled) continue;
                r.enabled = false;
                hidden.Add(r);
            }
            if (hidden.Count > 0)
                Debug.Log($"[DemoCapture] {_seedNow}: {hidden.Count} piece(s) of what the village built beside the book hidden for the turn.");
            return hidden;
        }

        /// <summary>Frames the turn shot holds on the page once its leaf has landed.</summary>
        private const int TurnHoldAfterLand = 3;

        private sealed class TurnSpotState
        {
            public Component Ribbon;
            public bool Turned;
            public CropSpan World = CropSpan.None;
        }

        private readonly List<Vector3> _spotPoints = new List<Vector3>();

        /// <summary>
        /// What the turn's vertical crop follows on the frame about to be written (FilmAnotherWorld): before the leaf lifts,
        /// the old world and the New page ribbon's tab; as it turns, the leaf's own box with the old world on it (its first
        /// half); once it has turned, the place the old world stood (where the new one rises).
        /// </summary>
        private CropSpan TurnSpot(TurnSpotState state)
        {
            var book = _app != null ? _app.book : null;
            if (book == null || _cam == null) return CropSpan.None;
            var span = CropSpan.None;
            if (book.NewPageTurning)
            {
                state.Turned = true;
                var paper = book.LeafPaper;
                if (paper != null && paper.enabled && paper.gameObject.activeInHierarchy)
                {
                    _spotPoints.Clear();
                    var mesh = paper.GetComponent<MeshFilter>();
                    if (mesh != null && mesh.sharedMesh != null) AddCorners(mesh.sharedMesh.bounds, paper.transform, _spotPoints);
                    else AddCorners(paper.bounds, _spotPoints);
                    if (ViewportBox(_spotPoints, out var leafBox)) span = span.With(new CropSpan(leafBox.xMin, leafBox.xMax));
                }
                var world = book.OldWorldOnLeaf;
                if (world != null && book.NewPageTurn < BookView.OldPageGoesAt)
                {
                    _spotPoints.Clear();
                    foreach (var r in world.GetComponentsInChildren<Renderer>())
                        if (r != null && r.enabled && r.gameObject.activeInHierarchy && !(r is ParticleSystemRenderer)) AddCorners(r.bounds, _spotPoints);
                    if (ViewportBox(_spotPoints, out var worldBox)) span = span.With(new CropSpan(worldBox.xMin, worldBox.xMax));
                }
                return span;
            }
            if (state.Turned) return state.World;
            if (IslandPoints(_spotPoints) && WholeSpan(_spotPoints, out var island) && !island.InFrame().Empty)
            {
                state.World = island.InFrame();
                span = span.With(state.World);
            }
            var label = state.Ribbon != null ? state.Ribbon.GetComponentInChildren<TMP_Text>() : null;
            if (label != null && Showing(label) && ScreenRect(label, out var tab) && tab.yMax >= 0f && tab.yMin <= 1f)
                span = span.With(new CropSpan(tab.xMin, tab.xMax));
            return span;
        }

        /// <summary>Notes this frame's leaf, if a new page's leaf is turning: see the section's note.</summary>
        private void WatchLeaf(LeafWatch watch)
        {
            var book = _app != null ? _app.book : null;
            if (book == null || !book.NewPageTurning) return;
            var e = book.NewPageTurn;
            watch.Turning++;
            if (book.LeafPaper != null && book.LeafPaper.enabled && book.LeafPaper.gameObject.activeInHierarchy)
            {
                // The leaf's own box, turned with it: the world-aligned box round a leaf half over stood far past the paper's
                // corners and counted sky as leaf.
                _leafPoints.Clear();
                var leafMesh = book.LeafPaper.GetComponent<MeshFilter>();
                if (leafMesh != null && leafMesh.sharedMesh != null) AddCorners(leafMesh.sharedMesh.bounds, book.LeafPaper.transform, _leafPoints);
                else AddCorners(book.LeafPaper.bounds, _leafPoints);
                if (ViewportBox(_leafPoints, out var box))
                {
                    var outShare = 1f - InsideShare(box);
                    watch.WorstOut = Mathf.Max(watch.WorstOut, outShare);
                    if (outShare > LeafCutSlack) watch.Cut++;
                }
            }
            if (e >= BookView.OldPageGoesAt) return;
            watch.FirstHalf++;
            var world = book.OldWorldOnLeaf;
            if (world == null) return;
            _leafPoints.Clear();
            foreach (var r in world.GetComponentsInChildren<Renderer>())
                if (r != null && r.enabled && r.gameObject.activeInHierarchy && !(r is ParticleSystemRenderer)) AddCorners(r.bounds, _leafPoints);
            if (!ViewportBox(_leafPoints, out var worldBox)) return;
            var inside = InsideShare(worldBox);
            watch.LeastInside = Mathf.Min(watch.LeastInside, inside);
            if (inside >= LeafWorldInside && worldBox.height >= LeafWorldLeast) watch.Carried++;
        }

        /// <summary>Logs what the turn showed of the leaf, and fails the film for a blank leaf or one that left the frame.</summary>
        private void JudgeLeaf(MoreWorld w, LeafWatch watch)
        {
            Debug.Log($"[DemoCapture] {w.Mark}: the New page leaf turned on {watch.Turning} frames; the old world stood on it, in the frame, " +
                      $"on {watch.Carried} of the {watch.FirstHalf} frames of its first half (at worst {watch.LeastInside:P0} of it in the frame); " +
                      $"the leaf was cut by the frame on {watch.Cut} frames (at worst {watch.WorstOut:P0} of it out).");
            if (watch.Turning == 0)
                _subjectFailures.Add($"{w.Mark}: the New page leaf was never filmed turning");
            else if (watch.Carried < watch.FirstHalf - LeafBlankMost || watch.FirstHalf == 0)
                _subjectFailures.Add($"{w.Mark}: the New page leaf turned blank: the old world stood on it in the frame on {watch.Carried} " +
                                     $"of {watch.FirstHalf} frames of the turn's first half");
            if (watch.Cut > LeafCutMost)
                _subjectFailures.Add($"{w.Mark}: the New page leaf left the frame on {watch.Cut} of {watch.Turning} frames as it turned " +
                                     $"(at worst {watch.WorstOut:P0} of it out)");
        }

        /// <summary>The viewport box (0 to 1 across the frame) round world points in front of the camera; false if none is.</summary>
        private bool ViewportBox(List<Vector3> points, out Rect box)
        {
            box = default;
            float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
            var any = false;
            foreach (var w in points)
            {
                var p = _cam.WorldToViewportPoint(w);
                if (p.z <= 0f) continue;
                any = true;
                x0 = Mathf.Min(x0, p.x); x1 = Mathf.Max(x1, p.x);
                y0 = Mathf.Min(y0, p.y); y1 = Mathf.Max(y1, p.y);
            }
            if (!any) return false;
            box = Rect.MinMaxRect(x0, y0, x1, y1);
            return true;
        }

        /// <summary>The share of a viewport box that lies inside the frame (1 for a box with no area inside it).</summary>
        private static float InsideShare(Rect box)
        {
            var area = box.width * box.height;
            if (area <= 1e-9f) return box.xMin >= 0f && box.xMax <= 1f && box.yMin >= 0f && box.yMax <= 1f ? 1f : 0f;
            var w = Mathf.Max(0f, Mathf.Min(1f, box.xMax) - Mathf.Max(0f, box.xMin));
            var h = Mathf.Max(0f, Mathf.Min(1f, box.yMax) - Mathf.Max(0f, box.yMin));
            return w * h / area;
        }

        /// <summary>
        /// The push in on a more world's landmark (LandmarkOf) for MoreWorldLandmarkSeconds, cut in from the reader's side
        /// nearest the wide shot's own, at the first turn from which the landmark is in plain sight. No line is up in it:
        /// a villager who speaks is hushed before the frame is filmed, through the film's fade too, so no world ends on a
        /// slip. Where the camera ends is the world's Closing, for the fade.
        /// </summary>
        private IEnumerator FilmLandmark(MoreWorld w)
        {
            if (!LandmarkOf(w.Spec, out var centre, out var radius, out var height, out var what))
            {
                Debug.LogWarning($"[DemoCapture] {w.Mark}: no island to push in on.");
                yield break;
            }
            var up = _anchor.up;
            // Aimed at its middle, so the landmark reads whole, foot to top, and not as a roof seen from above.
            var aim = centre;
            var flat = Vector3.ProjectOnPlane(_cam.transform.position - centre, up);
            var baseYaw = flat.sqrMagnitude > 1e-6f ? Vector3.SignedAngle(-_anchor.forward, flat, up) : 0f;
            Physics.SyncTransforms();
            // The first turn from the wide shot's own side from which the landmark is in plain sight, from the push in's start
            // and its end, and the frame keeps on the desk at both (so KeepOnDesk needn't tilt it steeper); failing that, the
            // first in plain sight.
            var turns = new[] { 0f, 15f, -15f, 30f, -30f, 45f, -45f, 60f, -60f, 90f, -90f };
            var yaw = baseYaw;
            var distance = 0f;
            var clear = false;
            var onDesk = false;
            // Each pass at the rise now (_landmarkRise): first the turns that keep the frame on the desk (unless
            // deskFirst is false), then any in plain sight.
            void Find(bool deskFirst)
            {
                yaw = baseYaw;
                distance = LandmarkDistance(aim, centre, radius, height, baseYaw);
                clear = onDesk = false;
                for (var pass = deskFirst ? 0 : 1; pass < 2 && !clear; pass++)
                    foreach (var turn in turns)
                    {
                        if (pass == 1 && Mathf.Abs(turn) > 45f) break;
                        var y = baseYaw + turn;
                        var d = LandmarkDistance(aim, centre, radius, height, y);
                        if (!LandmarkSeen(LandmarkPlace(aim, y, d), centre, radius, height) ||
                            !LandmarkSeen(LandmarkPlace(aim, y, d * LandmarkFrom), centre, radius, height)) continue;
                        var desk = LandmarkOnDesk(aim, y, d) && LandmarkOnDesk(aim, y, d * LandmarkFrom);
                        if (pass == 0 && !desk) continue;
                        yaw = y;
                        distance = d;
                        clear = true;
                        onDesk = desk;
                        break;
                    }
            }
            // A tall landmark is looked at from lower (TallLandmarkLower), from the first turn that has it in plain sight,
            // with the room behind it; otherwise from the usual rise, as every other landmark. Round 13 (V6, 1:31.0): it also
            // had to keep the frame on the desk, which no low turn did, so the reef was still looked down on; the room's
            // walls now stand past the desk (KeepFrameOnDesk is off) and the void gate holds the shot.
            var tall = TallLandmark(what, radius, height);
            var lower = 0f;
            if (tall)
            {
                _landmarkRise = TallRise;
                Find(false);
                if (clear) lower = TallLandmarkLower;
            }
            if (lower <= 0f)
            {
                _landmarkRise = LandmarkRise;
                Find(true);
            }
            var leastPitch = LandmarkLeastPitch - lower;
            var mostPitch = LandmarkMostPitch - lower;
            var landmarkRise = _landmarkRise;
            // Round 14 (V4, 1:31.4): the Glass Reef's push ended with a tall pale building cut by the frame's right edge and a
            // green-roofed one and a villager by its left. Where the end at this yaw has a building or villager cut by a side
            // (LandmarkClearOfEdges, buildings too), or must draw back for one, the yaw is nudged LandmarkNudgeStep at a time,
            // to LandmarkNudgeMost either way, keeping the landmark in plain sight from the push's start and end; the end
            // with nothing cut and the least drawing back wins, then the least nudge.
            var tops = LandmarkTops(centre, height);
            var liftMost = Mathf.Clamp(Mathf.Atan(landmarkRise) * Mathf.Rad2Deg - leastPitch - 0.75f, 0f, LandmarkLiftMost);
            var nudge = 0f;
            var nudgesTried = 0;
            string cutAtEdge = null;
            float pushedTo = distance, topEnd = distance;
            var topFits = true;
            {
                var bestBack = float.MaxValue;
                var found = false;
                for (var step = 0; step <= Mathf.RoundToInt(2f * LandmarkNudgeMost / LandmarkNudgeStep); step++)
                {
                    var n = (step + 1) / 2 * LandmarkNudgeStep * (step % 2 == 1 ? 1f : -1f);
                    var y = yaw + n;
                    var d = step == 0 ? distance : LandmarkDistance(aim, centre, radius, height, y);
                    if (step > 0)
                    {
                        if (clear && (!LandmarkSeen(LandmarkPlace(aim, y, d), centre, radius, height) ||
                                      !LandmarkSeen(LandmarkPlace(aim, y, d * LandmarkFrom), centre, radius, height))) continue;
                        nudgesTried++;
                    }
                    var te = LandmarkTopEnd(aim, y, d, tops, liftMost, out var fits);
                    var end = LandmarkClearOfEdges(aim, y, te, tops, liftMost, Mathf.Max(LandmarkFarthest, te * 1.25f), out var cut, buildings: true, topOrBottom: true);
                    if (step == 0) cutAtEdge = cut;
                    if (cut != null) continue;
                    var back = end - te;
                    if (found && back >= bestBack - 0.005f) continue;
                    found = true;
                    bestBack = back;
                    nudge = n;
                    pushedTo = d;
                    topEnd = te;
                    topFits = fits;
                    cutAtEdge = null;
                    if (back <= 0.005f) break;
                }
                if (!found)
                {
                    topEnd = LandmarkTopEnd(aim, yaw, distance, tops, liftMost, out topFits);
                    LandmarkClearOfEdges(aim, yaw, topEnd, tops, liftMost, Mathf.Max(LandmarkFarthest, topEnd * 1.25f), out cutAtEdge, buildings: true, topOrBottom: true);
                }
                yaw += nudge;
                distance = pushedTo;
            }
            DropSightColliders();
            var from = distance * LandmarkFrom;
            // Round 14 (V4, 1:32.0): the push in ended with the reef's tallest spire's tip out of the top of the frame, and the
            // foreground villager halved at the left edge. The landmark's box measures a stand of crystals far shorter than its
            // middle spire, so the push's end is now set from the landmark's real top (LandmarkTops): tilted up as it needs
            // (SafeTop), at most as far as keeps the pitch band, to keep the top LandmarkTopSafe below the frame's top, and
            // drawn back as far as the top then needs (LandmarkTopEnd); then further back, a little at a time, until no
            // villager is cut by the frame's left or right edge (LandmarkClearOfEdges).
            distance = cutAtEdge == null
                ? LandmarkClearOfEdges(aim, yaw, topEnd, tops, liftMost, Mathf.Max(LandmarkFarthest, topEnd * 1.25f), out _, buildings: true, topOrBottom: true)
                : topEnd;
            var nudgeNote = nudge != 0f ? $"; the yaw nudged {nudge:+0;-0} degrees (of {nudgesTried} nudges tried) to keep the buildings and villagers whole or out at its end"
                : nudgesTried > 0 && cutAtEdge != null ? $"; none of {nudgesTried} yaw nudges kept them clear" : "";
            Debug.Log($"[DemoCapture] {w.Mark}: the push's end at yaw {yaw:F0}{(nudgeNote.Length > 0 ? nudgeNote : "; no nudge needed")}.");
            from = Mathf.Max(from, distance * LandmarkFromLeast);
            var liftUsed = 0f;
            // The camera at t with a nudge: the move, and the edge guard's look ahead (GuardEdges), which eases the yaw aside,
            // the pitch and a short draw back when a building or a walking villager would be cut by an edge in the move's last
            // frames. A nudge keeps the pitch band (no further out of it than the move itself) and the landmark's top as
            // far under the frame's top as LandmarkTopSafe, or as the move itself keeps it (round 16, V3).
            Func<float, Worldsmith.Core.Design.EdgeCut.Nudge, float> pose = (t, n) =>
            {
                var d = Mathf.Lerp(from, distance, Ease(t)) + n.Back;
                OrbitAt(aim, yaw + n.Yaw, d, d * landmarkRise);
                var lift = tops != null ? Mathf.Min(liftMost, LandmarkTopLift(tops)) : 0f;
                if (lift > 0f) _cam.transform.rotation = Quaternion.AngleAxis(-lift, _cam.transform.right) * _cam.transform.rotation;
                if (Mathf.Abs(n.Pitch) > 1e-4f) _cam.transform.rotation = Quaternion.AngleAxis(n.Pitch, _cam.transform.right) * _cam.transform.rotation;
                return lift;
            };
            float PitchOut()
            {
                var p = CameraPitch();
                return Mathf.Max(0f, Mathf.Max(leastPitch - p, p - mostPitch));
            }
            float TopRoom()
            {
                var room = 1f;
                if (tops == null) return room;
                foreach (var top in tops)
                {
                    var v = _cam.WorldToViewportPoint(top);
                    if (v.z > _cam.nearClipPlane) room = Mathf.Min(room, 1f - v.y);
                }
                return room;
            }
            float baseRoom = 1f, basePitchOut = 0f;
            var edges = GuardFor(w.Mark, MoreWorldLandmarkSeconds, (t, n) => pose(t, n), pitchMost: LandmarkGuardPitch,
                                 backMost: LandmarkGuardBack * distance,
                                 measure: () => { baseRoom = TopRoom(); basePitchOut = PitchOut(); },
                                 keeps: () => PitchOut() <= basePitchOut + 1e-3f && TopRoom() >= Mathf.Min(baseRoom, LandmarkTopSafe) - 1e-3f);
            Action<float> move = t => liftUsed = Mathf.Max(liftUsed, pose(t, edges.Now));
            // KeepOnDesk may tilt it only as far as the band's most, and draw it in at most half its nearest distance.
            var rise = Mathf.Atan(landmarkRise) * Mathf.Rad2Deg;
            _deskTiltCap = Mathf.Max(0f, mostPitch - rise);
            _deskInCap = Mathf.Min(DeskMostIn, distance * 0.5f);
            float pitchLeast = float.MaxValue, pitchMost = float.MinValue;
            var topLeast = float.MaxValue;
            Action singNow = null;
            Action<int> pitch = i =>
            {
                if (i + 1 >= GlassSingFrame) singNow?.Invoke();
                GuardEdges(edges, i);
                var p = CameraPitch();
                pitchLeast = Mathf.Min(pitchLeast, p);
                pitchMost = Mathf.Max(pitchMost, p);
                foreach (var top in tops)
                {
                    var v = _cam.WorldToViewportPoint(top);
                    if (v.z > _cam.nearClipPlane) topLeast = Mathf.Min(topLeast, 1f - v.y);
                }
            };
            HushAllSlips();
            _eachFrame = HushAllSlips;
            // The Glass Reef sings out under a soft glass chime: round 12 (V6, 1:31.0) filmed its slow song moving the spires'
            // brightness about 4%, which nobody could see (BiomeDressing.SingOut). Round 17 (A1): sung on the push in's first
            // frame, the chime rang on the cut and was gone before the swell showed; now both start GlassSingFrame frames
            // in, once the eye has found the spire, so the swell and its ring are seen and heard together.
            var sang = false;
            var singTried = false;
            var island = _app.director != null ? _app.director.island : null;
            void Sing()
            {
                if (singTried) return;
                singTried = true;
                if (island == null || !island.SingOut(out var songAt)) return;
                sang = true;
                if (_app.sound != null) _app.sound.Glass(songAt);
            }
            singNow = Sing;
            _landmarkGuard = edges;
            try
            {
                yield return Shot(MoreWorldLandmarkSeconds, move, afterFrame: pitch);
            }
            finally
            {
                _deskTiltCap = DeskMostTilt;
                _deskInCap = DeskMostIn;
                _landmarkGuard = null;
            }
            w.Closing = _ => move(1f);
            w.ClosingFit = false;
            var low = lower > 0f ? $", a tall landmark looked at {lower:F0} degrees lower" : tall ? ", a tall landmark but no lower turn had it in plain sight, so from the usual rise" : "";
            Debug.Log($"[DemoCapture] {w.Mark}: pushed in on {what} from yaw {yaw:F0} ({(clear ? "in plain sight" : "no turn clear of the village; straight on")}" +
                      $"{(clear && !onDesk && lower <= 0f ? ", no clear turn kept on the desk" : "")}{low}), from {from:F2} m to {distance:F2} m, " +
                      $"pitched {pitchLeast:F1} to {pitchMost:F1} degrees down{(sang ? $"; its crystals sang out to {Worldsmith.Core.Design.CrystalSing.SwellMost:F1} over {Worldsmith.Core.Design.CrystalSing.SwellRise:F1} s under a glass chime" : "")}.");
            var topNote = $"{w.Mark}: the top of {what} stood at least {topLeast:P1} below the frame's top (tilted up at most {liftUsed:F1} of {liftMost:F1} degrees); " +
                          $"the push ended at {distance:F2} m ({(topEnd > pushedTo + 1e-3f ? $"drawn back from {pushedTo:F2} m for the top" : "as the landmark's box asked")}" +
                          $"{(distance > topEnd + 1e-3f ? $", from {topEnd:F2} m to keep the buildings and villagers clear of the frame's sides" : "")})";
            if (!topFits || topLeast < LandmarkTopSafe - 0.01f || cutAtEdge != null)
                Debug.LogWarning($"[DemoCapture] {topNote}{(topFits ? "" : "; even drawn back the most the top wanted more lift")}" +
                                 $"{(cutAtEdge != null ? $"; {cutAtEdge} would still be cut by the frame's side" : "")}.");
            else Debug.Log($"[DemoCapture] {topNote}.");
            ReportEdgeGuard(edges);
            if (pitchLeast < leastPitch - 0.5f || pitchMost > mostPitch + 0.5f)
                _subjectFailures.Add($"{w.Mark}: the push in on {what} pitched {pitchLeast:F1} to {pitchMost:F1} degrees down, " +
                                     $"not {leastPitch:F0} to {mostPitch:F0}");
        }

        // ---- the dune town's caravan -----------------------------------------------------------------------------------
        // Round 22's judges: "The extra worlds share one kit". The dune world (Lanterns of the Long Dune) has a caravan of
        // its own (BiomeDressing, Core Caravan): folded camels, the lead with a lit lantern, that set out across the dunes
        // once a day and leave a short trail of footprints. The push in is on the Star Stone, so the caravan gets a brief
        // shot of its own after it: cut to side on to its route from the reader's side at the push in's rise (about 29
        // degrees down), the whole route in the frame, drawing in a little; it sets out on the shot's first frame
        // (BiomeDressing.CaravanOnCue keeps it waiting till then) and walks on through the end page and the fade. No line is
        // up and no sound is added. The frames with the caravan in the frame (CaravanInside of its box, at least
        // CaravanLeast of the frame's height) are counted and logged; too few is a warning, not a failure.
        // Round 13 (V4, 1:38.0): from 0.14 m, at its own walk, the caravan drifted a few percent of the frame in 2.4 s,
        // with the far desk over it. Now it sets out at the pace that brings its lead across in the shot
        // (Caravan.PaceToCross), the camera stands further off (CaravanNearest; about 0.2 m along its line of sight) and is
        // turned CaravanTurn from side on toward the route's far end, so it looks back past the camels at the lit town;
        // it aims at the route's middle, where they walk. The share of the frame the lead walked across is logged, and
        // under CaravanWalkLeast is a warning.
        private const float CaravanSeconds = 2.4f;
        private const float CaravanNearest = 0.17f, CaravanFarthest = 0.3f, CaravanFrom = 1.1f;
        private const float CaravanInside = 0.9f, CaravanLeast = 0.03f, CaravanSeenShare = 0.6f;
        private const float CaravanSafe = 0.12f;        // the route's ends this far inside the frame's edges
        private const float CaravanAimAlong = 0.5f;     // where along the route the camera aims: the middle, which it crosses
        private const float CaravanTall = 0.03f;        // a camel with its lantern up on the highest dune sheet, the island's metres
        private const float CaravanTurn = 25f;          // degrees from side on toward the route's far end: the town behind
        private const float CaravanWalkLeast = 0.2f;    // share of the frame's width the lead should walk across
        // Degrees down the caravan is looked at, lowest first, and how much further out it may stand to keep villagers off the
        // frame's sides.
        private static readonly float[] CaravanPitches = { 15f, 20f, 29f };
        private const float CaravanEdgeMost = 1.3f;

        /// <summary>
        /// The dune town's caravan sets out on camera: see the section's note. Nothing on an island without a caravan.
        /// </summary>
        private IEnumerator FilmCaravan(MoreWorld w)
        {
            var island = _app.director != null ? _app.director.island : null;
            var biome = island != null ? island.Biome : null;
            if (biome == null || !biome.HasCaravan) yield break;
            if (!biome.CaravanRoute(out var from, out var to))
            {
                Debug.LogWarning($"[DemoCapture] Caravan: {w.Title} has a caravan but no route to film.");
                yield break;
            }
            var up = _anchor.up;
            var route = Vector3.ProjectOnPlane(to - from, up);
            if (route.sqrMagnitude < 1e-8f) yield break;
            var heading = route.normalized;
            var tall = CaravanTall * Mathf.Max(1e-4f, island.transform.lossyScale.y);
            var aim = Vector3.Lerp(from, to, CaravanAimAlong) + up * (tall * 0.5f);
            // Side on to the route, from the side of it nearer the reader (yaw 0 looks from the anchor's -z side).
            var side = Vector3.Cross(up, heading);
            if (Vector3.Dot(side, -_anchor.forward) < 0f) side = -side;
            var sideYaw = Vector3.SignedAngle(-_anchor.forward, side, up);

            // Turned toward the route's far end: the camera stands out past the camels and looks back across them at the town.
            var toward = Vector3.Dot(Quaternion.AngleAxis(CaravanTurn, up) * side, heading) >= 0f ? 1f : -1f;

            var rise = _landmarkRise;
            Physics.SyncTransforms();
            // The first turn from which the route's middle is in plain sight; the room stands round the desk, so the frame
            // needn't keep on it (KeepFrameOnDesk), and the void gate holds the shot.
            // Round 14 (V8, 1:38.7): from the push in's rise (about 29 degrees down) the camels read as small brass toys on
            // pale ground. The camera now stands low over the dune (CaravanPitches: about 15 degrees down first), so they
            // stand against the room beyond; higher only when no turn from there has the route in plain sight.
            var turns = new[] { CaravanTurn, CaravanTurn - 15f, CaravanTurn + 15f, 0f, -15f, CaravanTurn + 30f, -30f };
            var yaw = sideYaw + toward * CaravanTurn;
            var distance = 0f;
            var clear = false;
            var pitchUsed = Mathf.Atan(LandmarkRise) * Mathf.Rad2Deg;
            foreach (var pitch in CaravanPitches)
            {
                _landmarkRise = Mathf.Tan(pitch * Mathf.Deg2Rad);
                yaw = sideYaw + toward * CaravanTurn;
                distance = CaravanDistance(aim, from, to, yaw, tall);
                foreach (var turn in turns)
                {
                    var y = sideYaw + toward * turn;
                    var d = CaravanDistance(aim, from, to, y, tall);
                    if (!LandmarkSeen(LandmarkPlace(aim, y, d), aim, 0.01f, tall) ||
                        !LandmarkSeen(LandmarkPlace(aim, y, d * CaravanFrom), aim, 0.01f, tall)) continue;
                    yaw = y;
                    distance = d;
                    clear = true;
                    break;
                }
                pitchUsed = pitch;
                if (clear) break;
            }
            // No villager cut by the frame's sides where the shot ends (round 14: a grey villager at the right edge from 3016):
            // drawn back a centimetre at a time, at most CaravanEdgeMost times as far.
            var edgeFrom = distance;
            distance = LandmarkClearOfEdges(aim, yaw, distance, null, 0f, distance * CaravanEdgeMost, out var edgeCut);
            // Then the town's buildings too, where that can be had within the same draw back (round 15, V5, 1:39.5: a house
            // cut by the right edge from 2984); where it can't, the villagers' end stands and the edge guard eases the yaw.
            string houseCut = null;
            if (edgeCut == null)
            {
                var withHouses = LandmarkClearOfEdges(aim, yaw, distance, null, 0f, edgeFrom * CaravanEdgeMost, out houseCut, buildings: true);
                if (houseCut == null) distance = withHouses;
            }
            DropSightColliders();
            var caravanRise = _landmarkRise;
            var start = distance * CaravanFrom;
            var setOut = false;
            // The camera alone (what the shot's label plan plays through), and the shot's move, which also sends the caravan
            // out on its first frame, before the app's: the departure is filmed from its very start. The edge guard eases the
            // yaw aside when a house or a walking villager would be cut by the frame's side in the move's last frames.
            Action<float, Worldsmith.Core.Design.EdgeCut.Nudge> placeAt = (t, n) =>
            {
                var d = Mathf.Lerp(start, distance, Ease(t)) + n.Back;
                OrbitAt(aim, yaw + n.Yaw, d, d * caravanRise);
                if (Mathf.Abs(n.Pitch) > 1e-4f) _cam.transform.rotation = Quaternion.AngleAxis(n.Pitch, _cam.transform.right) * _cam.transform.rotation;
            };
            var edges = GuardFor("Caravan", CaravanSeconds, placeAt, pitchMost: CaravanGuardPitch, backMost: CaravanGuardBack * distance,
                                 yawMost: CaravanGuardYaw, slack: CaravanGuardSlack);
            Action<float> place = t => placeAt(t, edges.Now);
            var pace = Worldsmith.Core.Design.Caravan.PaceToCross(CaravanSeconds);
            Action<float> move = t =>
            {
                place(t);
                if (!setOut) setOut = biome.SetOut(pace);
            };
            _deskTiltCap = Mathf.Max(0f, LandmarkMostPitch - Mathf.Atan(caravanRise) * Mathf.Rad2Deg);
            _deskInCap = Mathf.Min(DeskMostIn, distance * 0.5f);
            HushAllSlips();
            _eachFrame = HushAllSlips;
            var frames = 0;
            var seen = 0;
            var tallest = 0f;
            var points = new List<Vector3>();
            float walkFrom = float.NaN, walkTo = float.NaN;
            Action<int> watch = i =>
            {
                GuardEdges(edges, i);
                frames++;
                var lead = _cam.WorldToViewportPoint(biome.LanternAt);
                if (lead.z > 0f)
                {
                    if (float.IsNaN(walkFrom)) walkFrom = lead.x;
                    walkTo = lead.x;
                }
                if (!biome.CaravanBox(out var box)) return;
                points.Clear();
                AddCorners(box, points);
                if (!ViewportBox(points, out var rect)) return;
                tallest = Mathf.Max(tallest, rect.height);
                if (InsideShare(rect) >= CaravanInside && rect.height >= CaravanLeast) seen++;
            };
            // Round 18's films (and round 16's fourth): Villager Aru walked in at the right side over the move's last frames,
            // from beyond anything the guard could ease away from, and the shot ended on the cut. The villagers near the
            // frame's sides where the shot ends stand still through it (StandAt), so the draw back above and the guard see
            // them where they will be; the villagers in the middle of the frame walk on.
            var held = HoldNearSides(() => placeAt(1f, default));
            try
            {
                yield return Shot(CaravanSeconds, move, mark: "caravan", plan: new ShotPath().Then(CaravanSeconds, place), afterFrame: watch);
            }
            finally
            {
                foreach (var v in held) if (v != null) v.StandAt(null);
                _deskTiltCap = DeskMostTilt;
                _deskInCap = DeskMostIn;
                _landmarkRise = rise;
            }
            w.Closing = _ => place(1f);
            w.ClosingFit = false;
            var age = biome.CaravanAge;
            var walked = float.IsNaN(walkFrom) ? 0f : Mathf.Abs(walkTo - walkFrom);
            Debug.Log($"[DemoCapture] Caravan: looked at {pitchUsed:F0} degrees down; " +
                      (distance > edgeFrom + 1e-3f ? $"drawn back from {edgeFrom:F2} m to {distance:F2} m to keep the villagers off the frame's sides" :
                       edgeCut != null ? $"{edgeCut} would still be cut by the frame's side" : "no villager at the frame's sides") + ".");
            if (edgeCut != null) Debug.LogWarning($"[DemoCapture] Caravan: {edgeCut} is cut by the frame's side where the shot ends, even drawn back {CaravanEdgeMost:F1} times as far.");
            else if (houseCut != null) Debug.Log($"[DemoCapture] Caravan: {houseCut} would be cut by the frame's side where the shot was planned to end; left to the edge guard.");
            ReportEdgeGuard(edges);
            if (held.Count > 0)
                Debug.Log($"[DemoCapture] Caravan: {held.Count} villagers near the frame's sides stood still through the shot ({string.Join(", ", held.ConvertAll(v => v.name))}).");
            Debug.Log($"[DemoCapture] Caravan: {w.Title}'s caravan {(setOut ? $"set out across the dunes on the shot's first frame, at {pace:F1} times its walk" : "did NOT set out (already out, or the dunes not yet stood)")}, " +
                      $"filmed from yaw {yaw:F0}, {Mathf.Abs(Mathf.DeltaAngle(sideYaw, yaw)):F0} degrees from side on ({(clear ? "in plain sight" : "no turn clear of the village")}), " +
                      $"from {start:F2} m to {distance:F2} m; seen whole in the frame on {seen} of {frames} frames (at most {tallest:P0} of the frame's height), " +
                      $"the lead walked {walked:P0} of the frame across, {(age >= 0f ? $"{age:F1} s out on its clock" : "waiting")}, its lantern lit, " +
                      $"{biome.CaravanPrints} footprints left behind it.");
            if (!setOut || seen < Mathf.RoundToInt(frames * CaravanSeenShare))
                Debug.LogWarning($"[DemoCapture] Caravan: the caravan was seen on only {seen} of {frames} frames{(setOut ? "" : " and never set out")}.");
            if (setOut && walked < CaravanWalkLeast)
                Debug.LogWarning($"[DemoCapture] Caravan: the lead walked only {walked:P0} of the frame across, not {CaravanWalkLeast:P0}.");
        }

        /// <summary>
        /// How far out the caravan's shot ends at this yaw: as near as CaravanNearest, drawn back as far as the whole route,
        /// a camel's height over it, needs to sit CaravanSafe inside the frame; at most CaravanFarthest. Moves the camera.
        /// </summary>
        private float CaravanDistance(Vector3 aim, Vector3 from, Vector3 to, float yaw, float tall)
        {
            OrbitAt(aim, yaw, CaravanNearest, CaravanNearest * _landmarkRise);
            var up = _anchor.up * tall;
            _pullPoints.Clear();
            _pullPoints.Add(from);
            _pullPoints.Add(to);
            _pullPoints.Add(from + up);
            _pullPoints.Add(to + up);
            var pull = PullNeeded(_pullPoints, CaravanSafe);
            var along = Mathf.Sqrt(1f + _landmarkRise * _landmarkRise);
            return Mathf.Clamp(CaravanNearest + pull / along, CaravanNearest, CaravanFarthest);
        }

        /// <summary>Whether the push in's pose at this yaw and distance keeps every corner of the frame on the desk (or the room isn't open). Moves the camera.</summary>
        private bool LandmarkOnDesk(Vector3 aim, float yaw, float distance)
        {
            if (!_roomOpen || _table == null) return true;
            OrbitAt(aim, yaw, distance, distance * _landmarkRise);
            return !CornersPastDesk();
        }

        /// <summary>
        /// Whether a push in's landmark is a tall one, looked at from lower (TallLandmarkLower): a drawn landmark (crystal
        /// spires, a peak) or one taller than it is wide. Never a building (the Star Stone keeps the band that suits it).
        /// </summary>
        private bool TallLandmark(string what, float radius, float height)
        {
            if (what != "its landmark") return false;
            var shape = _app.director != null && _app.director.island != null ? _app.director.island.Shape : null;
            if (shape != null && (shape.Landmark == Worldsmith.Core.Design.Landmark.Crystals || shape.Landmark == Worldsmith.Core.Design.Landmark.Peak))
                return true;
            return height > 2f * radius;
        }

        /// <summary>How far the camera looks down, degrees below the anchor's level.</summary>
        private float CameraPitch()
        {
            var f = _cam.transform.forward;
            return Mathf.Asin(Mathf.Clamp(-Vector3.Dot(f, _anchor.up), -1f, 1f)) * Mathf.Rad2Deg;
        }

        /// <summary>
        /// What a more world's push in is on, in world space: its drawn landmark (the crystals, a peak, a volcano:
        /// IslandBuilder.LandmarkBox), else its tallest kind of building (LandmarkKinds: the dune town's Star Stone), else the
        /// island's middle. <paramref name="radius"/> is its half width and <paramref name="height"/> its height, metres.
        /// </summary>
        private bool LandmarkOf(Worldsmith.Core.WorldSpec spec, out Vector3 centre, out float radius, out float height, out string what)
        {
            centre = default;
            radius = height = 0f;
            what = null;
            var island = _app.director != null ? _app.director.island : null;
            if (island == null) return false;
            var t = island.transform;
            var scale = Mathf.Max(1e-4f, t.lossyScale.y);
            if (island.LandmarkBox(out var box))
            {
                centre = t.TransformPoint(box.center);
                radius = box.extents.x * t.lossyScale.x;
                height = box.size.y * scale;
                what = "its landmark";
                return true;
            }
            if (spec != null && spec.structures != null)
                foreach (var kind in LandmarkKinds)
                    foreach (var s in spec.structures)
                    {
                        if (s == null || !string.Equals(s.kind, kind, StringComparison.OrdinalIgnoreCase)) continue;
                        var piece = island.FindStructure(s.id);
                        if (piece == null) continue;
                        var found = false;
                        var b = default(Bounds);
                        foreach (var r in piece.GetComponentsInChildren<Renderer>())
                        {
                            if (r == null || !r.enabled || r.bounds.size.sqrMagnitude < 1e-10f) continue;
                            if (!found) { b = r.bounds; found = true; }
                            else b.Encapsulate(r.bounds);
                        }
                        if (!found)
                        {
                            var cell = island.CellSize * scale;
                            b = new Bounds(piece.position + _anchor.up * cell, new Vector3(cell, 2f * cell, cell));
                        }
                        centre = b.center;
                        radius = Mathf.Max(b.extents.x, b.extents.z);
                        height = b.size.y;
                        what = string.IsNullOrEmpty(s.name) ? s.kind : s.name;
                        return true;
                    }
            centre = t.TransformPoint(new Vector3(0f, island.TopY, 0f));
            radius = island.islandSize * 0.25f * t.lossyScale.x;
            height = radius;
            what = "the island's middle";
            return true;
        }

        // The landmark's top is kept this far below the frame's top; the push in may tilt up for it at most LandmarkLiftMost
        // degrees (and never out of its pitch band), and starts at least LandmarkFromLeast times as far out as it ends.
        private const float LandmarkTopSafe = 0.05f, LandmarkLiftMost = 4f, LandmarkFromLeast = 1.15f;
        // A villager more than this share of its width past the frame's left or right edge, and not wholly out, is cut.
        private const float LandmarkEdgeCut = 0.15f;
        // By the frame's bottom or top a villager may lose far less (round 17, V5: the reef push's last 8 frames took an
        // orange villager's feet, which 15% let through: feet are a small share of a villager's height and a big share of
        // how it reads). Its box is padded for a hat's brim and a satchel (LandmarkVillagerPad of its width each way, and the
        // same share of its height over its head) and kept under the soles' shadow line.
        private const float LandmarkEdgeCutUpDown = 0.03f, LandmarkVillagerPad = 0.4f;
        // A building more than this share of its box's width past the frame's left or right edge, and not wholly out, is
        // cut (its box is looser than the building, so the share is kept below a villager's).
        private const float LandmarkBuildingCut = 0.1f;
        // The push in's yaw may be nudged this many degrees either way, a step at a time, to keep the buildings and the
        // villagers whole or out at its end without drawing back (or drawing back less).
        private const float LandmarkNudgeStep = 3f, LandmarkNudgeMost = 9f;

        /// <summary>
        /// The landmark's real top, in the world: the top of its box, and for a stand of crystals the tip of every spire
        /// (BiomeDressing's "Spire" pieces), which the box (a low dome round the bed) leaves out.
        /// </summary>
        private List<Vector3> LandmarkTops(Vector3 centre, float height)
        {
            var tops = new List<Vector3> { centre + _anchor.up * (height * 0.5f) };
            var biome = _app.director != null && _app.director.island != null ? _app.director.island.Biome : null;
            if (biome == null || !biome.Sings) return tops;
            foreach (var r in biome.GetComponentsInChildren<Renderer>())
            {
                if (r == null || !r.enabled || r.name != "Spire") continue;
                var b = r.bounds;
                tops.Add(new Vector3(b.center.x, b.max.y, b.center.z));
            }
            return tops;
        }

        /// <summary>Degrees the camera, as it now stands, must tilt up for every top to sit LandmarkTopSafe below the frame's top.</summary>
        private float LandmarkTopLift(List<Vector3> tops)
        {
            var lift = 0f;
            foreach (var top in tops)
            {
                var p = _cam.transform.InverseTransformPoint(top);
                lift = Mathf.Max(lift, SafeTop.LiftDegrees(p.y, p.z, _cam.fieldOfView, LandmarkTopSafe));
            }
            return lift;
        }

        /// <summary>
        /// Where the push in ends so its top needs at most <paramref name="liftMost"/> degrees of tilt: <paramref name="distance"/>
        /// when that does, else the least distance out (to LandmarkFarthest) that does. False in <paramref name="fits"/> when
        /// even LandmarkFarthest needs more. Moves the camera (the shot places it again).
        /// </summary>
        private float LandmarkTopEnd(Vector3 aim, float yaw, float distance, List<Vector3> tops, float liftMost, out bool fits)
        {
            float LiftAt(float d)
            {
                OrbitAt(aim, yaw, d, d * _landmarkRise);
                return LandmarkTopLift(tops);
            }
            fits = true;
            if (LiftAt(distance) <= liftMost) return distance;
            var far = Mathf.Max(distance, LandmarkFarthest);
            if (LiftAt(far) > liftMost) { fits = false; return far; }
            float lo = distance, hi = far;
            for (var k = 0; k < 12; k++)
            {
                var mid = (lo + hi) * 0.5f;
                if (LiftAt(mid) > liftMost) lo = mid;
                else hi = mid;
            }
            return hi;
        }

        /// <summary>
        /// Where the push in ends so no villager is cut by the frame's left or right edge (more than LandmarkEdgeCut of its
        /// width past it, and not wholly out), from the end pose with the top's tilt: <paramref name="distance"/>, or out a
        /// centimetre at a time, at most to <paramref name="most"/>. When none is clear, the
        /// distance it was given, and who is cut there in <paramref name="cut"/>. <paramref name="tops"/> may be null (no tilt).
        /// With <paramref name="buildings"/>, the island's buildings are kept whole or out too (LandmarkBuildingCut); with
        /// <paramref name="topOrBottom"/>, by the frame's bottom and top as well as its sides (EdgeCutNow).
        /// Moves the camera.
        /// </summary>
        private float LandmarkClearOfEdges(Vector3 aim, float yaw, float distance, List<Vector3> tops, float liftMost, float most, out string cut,
                                           bool buildings = false, bool topOrBottom = false)
        {
            var villagers = _app.director != null ? _app.director.Villagers : null;
            cut = null;
            if (buildings) EdgeBuildings();
            else _edgeBuildings.Clear();
            if (villagers == null && _edgeBuildings.Count == 0) return distance;
            string CutAt(float d)
            {
                OrbitAt(aim, yaw, d, d * _landmarkRise);
                var lift = tops != null ? Mathf.Min(liftMost, LandmarkTopLift(tops)) : 0f;
                if (lift > 0f) _cam.transform.rotation = Quaternion.AngleAxis(-lift, _cam.transform.right) * _cam.transform.rotation;
                return EdgeCutNow(topOrBottom);
            }
            var first = CutAt(distance);
            if (first == null) return distance;
            for (var d = distance + 0.01f; d <= most + 1e-4f; d += 0.01f)
                if (CutAt(d) == null) return d;
            cut = first;
            return distance;
        }

        /// <summary>
        /// The first building (of _edgeBuildings, as EdgeBuildings last found them) or villager the camera, as it stands now,
        /// cuts at the frame's left or right edge (more than LandmarkBuildingCut or LandmarkEdgeCut of its width past it, and
        /// not wholly out: EdgeCut), or null. With <paramref name="topOrBottom"/>, one cut as far by the frame's bottom or top
        /// counts too: a villager (round 15, V5: the green villager's body cut by the bottom at the end of the reef push), and
        /// a building (round 16, V3: an orange roof by the bottom left of the reef push and of still 17).
        /// </summary>
        private string EdgeCutNow(bool topOrBottom = false, float slack = 0f, int lead = 0)
        {
            // slack: the box read that much bigger each way, so a pose chosen with it leaves room for a villager still walking.
            Rect Grow(Rect q) => slack > 0f ? Rect.MinMaxRect(q.xMin - slack, q.yMin - slack, q.xMax + slack, q.yMax + slack) : q;
            var right = _cam.transform.right;
            // Round 14 (V4, 1:31.4): a tall pale building at the push's right edge was cut through to its end. A
            // building's box (its world bounds' corners) more than LandmarkBuildingCut past the left or right edge, and
            // not wholly out, is cut, as a villager is.
            foreach (var (name, b) in _edgeBuildings)
            {
                _landmarkPoints.Clear();
                for (var k = 0; k < 8; k++)
                    _landmarkPoints.Add(new Vector3((k & 1) == 0 ? b.min.x : b.max.x, (k & 2) == 0 ? b.min.y : b.max.y, (k & 4) == 0 ? b.min.z : b.max.z));
                if (!ViewRect(_landmarkPoints, out var r)) continue;
                var cut = CutBy(Grow(r), LandmarkBuildingCut, topOrBottom);
                if (cut != null) return cut.Length == 0 ? name : $"{name} (by the frame's {cut})";
            }
            var villagers = _app != null && _app.director != null ? _app.director.Villagers : null;
            if (villagers == null) return null;
            foreach (var v in villagers)
            {
                if (v == null || !v.gameObject.activeInHierarchy) continue;
                // With a lead, where the villager walks to in that many frames at the pace of its last frame (round 16's
                // fourth film: Villager Aru walked in at the caravan's right edge over the last frames, from further out
                // than any slack, after the guard had chosen its pose).
                var step = lead > 0 && _villagerSteps.TryGetValue(v, out var s) ? s * lead : Vector3.zero;
                for (var pass = 0; pass < (step.sqrMagnitude > 1e-10f ? 2 : 1); pass++)
                {
                    var shift = pass == 0 ? Vector3.zero : step;
                    _landmarkPoints.Clear();
                    var half = right * Mathf.Max(0.002f, v.FootRadius * (1f + LandmarkVillagerPad));
                    var tall = v.HeadTop - v.transform.position;
                    var foot = v.transform.position + shift - tall * 0.04f;
                    var top = v.HeadTop + shift + tall * (LandmarkVillagerPad * 0.25f);
                    _landmarkPoints.Add(foot - half);
                    _landmarkPoints.Add(foot + half);
                    _landmarkPoints.Add(top - half);
                    _landmarkPoints.Add(top + half);
                    if (!ViewRect(_landmarkPoints, out var r)) continue;
                    var cut = CutBy(Grow(r), LandmarkEdgeCut, topOrBottom, LandmarkEdgeCutUpDown);
                    if (cut != null) return cut.Length == 0 ? v.name : $"{v.name} (by the frame's {cut})";
                }
            }
            return null;
        }

        /// <summary>
        /// Which edge cuts a box on screen (EdgeCut.IsCut, more than <paramref name="most"/> of it past the edge): "" for a
        /// side, "bottom" or "top" (only with <paramref name="topOrBottom"/>), or null for none. A box wholly off the frame,
        /// across or up and down, is out, not cut.
        /// </summary>
        private static string CutBy(Rect r, float most, bool topOrBottom, float upDownMost = -1f)
        {
            if (r.width <= 1e-5f || r.yMax < 0f || r.yMin > 1f || r.xMax < 0f || r.xMin > 1f) return null;
            if (Worldsmith.Core.Design.EdgeCut.IsCut(Worldsmith.Core.Design.EdgeCut.OutAcross(r.xMin, r.xMax), most)) return "";
            if (!topOrBottom || r.height <= 1e-5f) return null;
            if (!Worldsmith.Core.Design.EdgeCut.IsCut(Worldsmith.Core.Design.EdgeCut.OutUpDown(r.yMin, r.yMax), upDownMost >= 0f ? upDownMost : most)) return null;
            return Worldsmith.Core.Design.EdgeCut.ByBottom(r.yMin, r.yMax) ? "bottom" : "top";
        }

        // ---- edges watched through a move ------------------------------------------------------------------------------
        // Round 15 (V5, 1:30.8 to 1:31.9, 1:39.5 to 1:40.2): the push in and the caravan were checked for cut buildings and
        // villagers only where they were planned to end, before the villagers walked; a tower, a house and two villagers
        // were then cut by the frame's sides (and one by its bottom) in the moves' last frames. Every frame of the move's
        // last EdgeGuardFrom share is now measured as filmed (EdgeCutNow, the frame's bottom and top too), and from
        // EdgeGuardLookFrom on the frame EdgeGuardLead frames ahead is tried with the nudge the move holds now: when it would
        // cut one by any edge, the nudge nearest the one already held that cuts none (EdgeCut.Nudges: yaw EdgeGuardStep at a
        // time, at most EdgeGuardMost either way; pitch EdgeGuardPitchStep at a time, at most the guard's PitchMost; drawn back
        // in EdgeGuardBackSteps steps, at most the guard's BackMost) becomes the aim, and the move eases toward it (SmoothDamp,
        // EdgeGuardEase), so the camera drifts rather than jumps. A nudge must keep the move's own limits (the guard's Keeps:
        // the reef push's pitch band and its landmark's top). Round 16 (V3): the search used to leave the bottom out and try
        // yaw alone, and a cut left in the move's last frames was a warning; a cut left in the last EdgeCut.LastFrames frames
        // now fails the film.
        private const float EdgeGuardFrom = 0.6f, EdgeGuardLookFrom = 0.45f;
        private const int EdgeGuardLead = 8, EdgeGuardLast = Worldsmith.Core.Design.EdgeCut.LastFrames;
        private const float EdgeGuardStep = 1f, EdgeGuardMost = 5f, EdgeGuardPitchStep = 1f;
        private const int EdgeGuardBackSteps = 4;
        private const float EdgeGuardEase = 0.1f, EdgeGuardSpeed = 24f, EdgeGuardBackSpeed = 0.4f;
        private const float EdgeGuardSlack = 0.03f; // of the frame, each way: room left for a villager still walking
        // How far the reef push's guard may pitch (degrees) and draw back (a share of the push's end distance), and the caravan's pitch.
        private const float LandmarkGuardPitch = 3f, LandmarkGuardBack = 0.15f, CaravanGuardPitch = 2f;
        // The caravan's guard turns further and leaves more room. Round 16's third film: Villager Aru, walking the dune
        // town's street at the frame's right edge, was cut on one of the caravan's last 10 frames with the yaw eased 3 of
        // its 5 degrees: a villager walking toward the edge outruns a nudge sized for one standing still. The caravan is
        // filmed side on, so turning up to CaravanGuardYaw keeps the caravan itself well in the frame.
        // Round 18 (the film of eac2041): with villagers measured with their 0.4 pad, Aru was cut again on 1 of the last 10
        // frames, and 3 frames found no nudge within 8 degrees and 0.03 m back. The caravan sits left of middle with room
        // to spare, so the guard may now turn 12 degrees and draw back a quarter of the shot's distance, enough to take a
        // villager at the edge whole into the frame or wholly out of it.
        private const float CaravanGuardYaw = 12f, CaravanGuardSlack = 0.06f, CaravanGuardBack = 0.25f;

        private sealed class EdgeGuard
        {
            public string Name;
            public int Frames;
            /// <summary>Places the camera at t (0 to 1 through the move) with this nudge added.</summary>
            public Action<float, Worldsmith.Core.Design.EdgeCut.Nudge> Pose;
            /// <summary>Whether the camera, as a nudged pose left it, keeps the move's own limits, against what Measure noted
            /// on the un-nudged pose; null: any nudge does.</summary>
            public Func<bool> Keeps;
            /// <summary>Notes what Keeps compares against, on the un-nudged pose (the landmark's top, the pitch band).</summary>
            public Action Measure;
            public float PitchMost, BackMost, YawMost = EdgeGuardMost, Slack = EdgeGuardSlack;
            public float Yaw, Pitch, Back, YawSpeed, PitchSpeed, BackSpeed;
            public Worldsmith.Core.Design.EdgeCut.Nudge Target;
            public float YawMostUsed, PitchMostUsed, BackMostUsed;
            public int Watched, CutFrames, CutLast, Stuck;
            public readonly List<string> Who = new List<string>();
            public Worldsmith.Core.Design.EdgeCut.Nudge Now => new Worldsmith.Core.Design.EdgeCut.Nudge(Yaw, Pitch, Back);
        }

        // A villager whose feet or head stand this near a side of the frame (or past it, up to CaravanHoldOut) is held still.
        private const float CaravanHoldBand = 0.22f, CaravanHoldOut = 0.6f;

        /// <summary>
        /// Stands still (VillagerView.StandAt, where they are now) every villager near the frame's sides on the pose
        /// <paramref name="pose"/> puts the camera at; the camera is put back. The caller lets them go (StandAt(null)).
        /// </summary>
        private List<VillagerView> HoldNearSides(Action pose)
        {
            var held = new List<VillagerView>();
            var villagers = _app != null && _app.director != null ? _app.director.Villagers : null;
            if (villagers == null || _cam == null) return held;
            var pos = _cam.transform.position;
            var rot = _cam.transform.rotation;
            pose();
            foreach (var v in villagers)
            {
                if (v == null || !v.gameObject.activeInHierarchy || v.StandingAt) continue;
                var near = false;
                foreach (var p in new[] { v.transform.position, v.HeadTop })
                {
                    var q = _cam.WorldToViewportPoint(p);
                    if (q.z <= 0f || q.y < -CaravanHoldOut || q.y > 1f + CaravanHoldOut) continue;
                    if ((q.x < CaravanHoldBand && q.x > -CaravanHoldOut) || (q.x > 1f - CaravanHoldBand && q.x < 1f + CaravanHoldOut)) near = true;
                }
                if (!near) continue;
                v.StandAt(v.transform.position);
                held.Add(v);
            }
            _cam.transform.SetPositionAndRotation(pos, rot);
            return held;
        }

        /// <summary>A guard for a move of <paramref name="seconds"/> (see the section's note); the island's buildings are found now.</summary>
        private EdgeGuard GuardFor(string name, float seconds, Action<float, Worldsmith.Core.Design.EdgeCut.Nudge> pose,
                                   float pitchMost = 0f, float backMost = 0f, Action measure = null, Func<bool> keeps = null,
                                   float yawMost = EdgeGuardMost, float slack = EdgeGuardSlack)
        {
            EdgeBuildings();
            return new EdgeGuard
            {
                Name = name, Frames = Mathf.Max(1, Mathf.RoundToInt(seconds * Fps)), Pose = pose,
                PitchMost = Mathf.Max(0f, pitchMost), BackMost = Mathf.Max(0f, backMost), Measure = measure, Keeps = keeps,
                YawMost = Mathf.Max(0f, yawMost), Slack = Mathf.Max(0f, slack),
            };
        }

        /// <summary>After frame <paramref name="i"/> of the guarded move: measures it as filmed, aims the nudge for the frames
        /// ahead and eases toward it. Puts the camera back as it was, so the frame is written as filmed.</summary>
        private void GuardEdges(EdgeGuard g, int i)
        {
            if (g == null || _cam == null) return;
            NoteVillagerSteps(i == 0);
            var last = Mathf.Max(1, g.Frames - 1);
            if (i / (float)last >= EdgeGuardFrom - 1e-4f)
            {
                g.Watched++;
                var cut = EdgeCutNow(topOrBottom: true);
                if (cut != null)
                {
                    g.CutFrames++;
                    if (i >= g.Frames - EdgeGuardLast) g.CutLast++;
                    if (!g.Who.Contains(cut) && g.Who.Count < 6) g.Who.Add(cut);
                }
            }
            var ahead = Mathf.Min(1f, (i + 1 + EdgeGuardLead) / (float)last);
            if (i < g.Frames - 1 && ahead >= EdgeGuardLookFrom)
            {
                var pos = _cam.transform.position;
                var rot = _cam.transform.rotation;
                if (g.Keeps != null)
                {
                    g.Pose(ahead, default);
                    g.Measure?.Invoke();
                }
                var backStep = g.BackMost > 0f ? g.BackMost / EdgeGuardBackSteps : 0f;
                var found = false;
                // First with EdgeGuardSlack to spare (round 16's second film: the push found a clear nudge on every step, but
                // Villager Bram walked on toward the frame's bottom while the camera eased there, and was cut on the move's
                // last 3 frames); then, if nothing clears with room, as before.
                foreach (var slack in g.Slack > EdgeGuardSlack ? new[] { g.Slack, EdgeGuardSlack, 0f } : new[] { g.Slack, 0f })
                {
                    foreach (var n in Worldsmith.Core.Design.EdgeCut.Nudges(g.Target, EdgeGuardStep, g.YawMost, EdgeGuardPitchStep, g.PitchMost, backStep, g.BackMost))
                    {
                        g.Pose(ahead, n);
                        if (EdgeCutNow(topOrBottom: true, slack: slack, lead: Mathf.RoundToInt(ahead * last) - i) != null) continue;
                        if (g.Keeps != null && !g.Keeps()) continue;
                        g.Target = n;
                        found = true;
                        break;
                    }
                    if (found) break;
                }
                if (!found) g.Stuck++;
                _cam.transform.SetPositionAndRotation(pos, rot);
            }
            const float dt = 1f / Fps;
            g.Yaw = Mathf.SmoothDamp(g.Yaw, g.Target.Yaw, ref g.YawSpeed, EdgeGuardEase, EdgeGuardSpeed, dt);
            g.Pitch = Mathf.SmoothDamp(g.Pitch, g.Target.Pitch, ref g.PitchSpeed, EdgeGuardEase, EdgeGuardSpeed, dt);
            g.Back = Mathf.SmoothDamp(g.Back, g.Target.Back, ref g.BackSpeed, EdgeGuardEase, EdgeGuardBackSpeed, dt);
            g.YawMostUsed = Mathf.Max(g.YawMostUsed, Mathf.Abs(g.Yaw));
            g.PitchMostUsed = Mathf.Max(g.PitchMostUsed, Mathf.Abs(g.Pitch));
            g.BackMostUsed = Mathf.Max(g.BackMostUsed, g.Back);
        }

        // Each villager's walk over the last filmed frame of a guarded move, so the guard can look where it will be.
        private readonly Dictionary<VillagerView, Vector3> _villagerSteps = new Dictionary<VillagerView, Vector3>();
        private readonly Dictionary<VillagerView, Vector3> _villagerLast = new Dictionary<VillagerView, Vector3>();

        private void NoteVillagerSteps(bool first)
        {
            if (first) { _villagerSteps.Clear(); _villagerLast.Clear(); }
            var villagers = _app != null && _app.director != null ? _app.director.Villagers : null;
            if (villagers == null) return;
            foreach (var v in villagers)
            {
                if (v == null || !v.gameObject.activeInHierarchy) continue;
                var at = v.transform.position;
                if (_villagerLast.TryGetValue(v, out var was)) _villagerSteps[v] = at - was;
                _villagerLast[v] = at;
            }
        }

        /// <summary>
        /// The guard's line for the editor log; a building or villager still cut by an edge in the move's last
        /// EdgeCut.LastFrames frames fails the film (round 16, V3).
        /// </summary>
        private void ReportEdgeGuard(EdgeGuard g)
        {
            if (g == null) return;
            var moved = new List<string>();
            if (g.YawMostUsed > 0.05f) moved.Add($"the yaw up to {g.YawMostUsed:F1} degrees aside");
            if (g.PitchMostUsed > 0.05f) moved.Add($"the pitch up to {g.PitchMostUsed:F1} degrees");
            if (g.BackMostUsed > 0.0005f) moved.Add($"drawn back up to {g.BackMostUsed:F3} m");
            var line = $"{g.Name}: edges watched on {g.Watched} frames of the move's last {1f - EdgeGuardFrom:P0} (buildings and villagers, every edge); " +
                       (moved.Count > 0 ? $"eased {string.Join(", ", moved)} to keep them whole or out" : "no nudge needed") +
                       $"{(g.Stuck > 0 ? $" ({g.Stuck} frames found no nudge within {g.YawMost:F0} degrees of yaw, {g.PitchMost:F0} of pitch and {g.BackMost:F2} m back that cleared them)" : "")}; " +
                       $"{g.CutFrames} frames with one cut at the frame's edge, {g.CutLast} in the last {EdgeGuardLast}" +
                       $"{(g.Who.Count > 0 ? $" ({string.Join(", ", g.Who)})" : "")}";
            if (!Worldsmith.Core.Design.EdgeCut.FailsAtEnd(g.CutLast))
            {
                Debug.Log($"[DemoCapture] {line}.");
                return;
            }
            Debug.LogWarning($"[DemoCapture] {line}: the move ends on a cut.");
            _subjectFailures.Add($"edges: {line}");
        }

        // Each building on the island (its HandTargetable piece) and the box of its meshes in the world, for LandmarkClearOfEdges.
        private readonly List<(string name, Bounds box)> _edgeBuildings = new List<(string name, Bounds box)>();

        private void EdgeBuildings() => EdgeBuildings(_edgeBuildings);

        private void EdgeBuildings(List<(string name, Bounds box)> into)
        {
            into.Clear();
            if (_app == null) return;
            var island = _app.director != null ? _app.director.island : null;
            if (island == null) return;
            foreach (var t in island.GetComponentsInChildren<HandTargetable>())
            {
                if (t == null || t.kind != TargetKind.Structure || !t.gameObject.activeInHierarchy) continue;
                var found = false;
                var b = default(Bounds);
                foreach (var r in t.GetComponentsInChildren<MeshRenderer>())
                {
                    if (r == null || !r.enabled || r.name == "Outline shell" || r.bounds.size.sqrMagnitude < 1e-10f) continue;
                    if (!found) { b = r.bounds; found = true; }
                    else b.Encapsulate(r.bounds);
                }
                if (found) into.Add(($"the {(string.IsNullOrEmpty(t.displayName) ? "building" : t.displayName)}", b));
            }
        }

        private Vector3 LandmarkPlace(Vector3 aim, float yaw, float distance) =>
            aim + Quaternion.AngleAxis(yaw, _anchor.up) * -_anchor.forward * distance + _anchor.up * (distance * _landmarkRise);

        /// <summary>
        /// How far out the push in ends at this yaw: as near as LandmarkNearest, drawn back as far as the landmark, top to
        /// foot, and the ground round it need to sit inside the frame with a tenth to spare; at most LandmarkFarthest.
        /// Moves the camera (the shot places it again).
        /// </summary>
        private float LandmarkDistance(Vector3 aim, Vector3 centre, float radius, float height, float yaw)
        {
            OrbitAt(aim, yaw, LandmarkNearest, LandmarkNearest * _landmarkRise);
            var up = _anchor.up;
            var reach = Mathf.Max(radius * LandmarkContext, LandmarkContextLeast);
            var foot = centre - up * (height * 0.5f);
            _pullPoints.Clear();
            _pullPoints.Add(centre + up * (height * 0.5f));
            foreach (var side in new[] { _anchor.right, -_anchor.right, _anchor.forward, -_anchor.forward })
            {
                _pullPoints.Add(foot + side * reach);
                _pullPoints.Add(centre + up * (height * 0.5f) + side * radius);
            }
            var pull = PullNeeded(_pullPoints, 0.1f);
            var along = Mathf.Sqrt(1f + _landmarkRise * _landmarkRise);
            return Mathf.Clamp(LandmarkNearest + pull / along, LandmarkNearest, LandmarkFarthest);
        }

        /// <summary>
        /// Whether the landmark is in plain sight from a place: nothing of the island (its real geometry, as Clear sees it)
        /// stands between there and its middle or its upper part, short of the landmark itself (and its own sight colliders).
        /// </summary>
        private bool LandmarkSeen(Vector3 from, Vector3 centre, float radius, float height)
        {
            EnsureSightColliders();
            foreach (var to in new[] { centre, centre + _anchor.up * (height * 0.35f) })
            {
                var d = to - from;
                var reach = d.magnitude - Mathf.Max(radius, 0.01f) * 1.2f;
                if (reach <= 0f) continue;
                if (Physics.Raycast(from, d.normalized, reach, ~((1 << IslandBuilder.LandmarkLayer) | (1 << BiomeDressing.SmokeLayer)), QueryTriggerInteraction.Ignore)) return false;
            }
            return true;
        }

        /// <summary>Takes down every villager's line now up (the page is about to clear, or a shot that must end on none).</summary>
        private void HushAllSlips()
        {
            var live = VillagerView.Live;
            for (var i = live.Count - 1; i >= 0; i--)
                if (live[i] != null && live[i].Speaking) WorldsmithApp.HushVillager(live[i]);
        }

        /// <summary>Takes down every villager's line now up but those of <paramref name="a"/> and <paramref name="b"/>.</summary>
        private void HushAllBut(VillagerView a, VillagerView b)
        {
            var live = VillagerView.Live;
            for (var i = live.Count - 1; i >= 0; i--)
                if (live[i] != null && live[i] != a && live[i] != b && live[i].Speaking) WorldsmithApp.HushVillager(live[i]);
        }

        /// <summary>
        /// Each frame of a page turn (before it is checked or written): the old world's lines come down, and should the hand
        /// on the ribbon lie over any of the book's words but its own tag's, it lets go at once rather than be filmed there.
        /// </summary>
        private void KeepTurnHandOffWords()
        {
            HushAllSlips();
            if (!_ghostOn) return;
            foreach (var t in BookTexts())
            {
                if (_ghostOver != null && t.transform.IsChildOf(_ghostOver)) continue;
                if (!LabelUp(t, out var rect) || !UnderGhostHand(rect)) continue;
                Debug.LogWarning($"[DemoCapture] {_shotName}: the hand on the New page ribbon would lie over \"{Snippet(t)}\" at frame {_frame}; it lets go early.");
                HideGhost();
                return;
            }
        }

        // ---- the villagers' brain: offline, or the live relay with RELAY_URL ---------------------------------------
        // With RELAY_URL set in the environment the villagers' turns go to the live relay at that address (its client key,
        // if any, from RELAY_CLIENT_KEY), for every world filmed; the worlds themselves stay the Showcase ones, so the film
        // keeps its shots. Unset (as in CI), nothing changes: the offline brain decides, as the app does with no relay. A
        // relay turn that fails falls back to the offline brain, as it does in the app. Nothing of either is kept in the repo.
        private const string RelayUrlVariable = "RELAY_URL", RelayKeyVariable = "RELAY_CLIENT_KEY";
        private bool _liveBrain;

        /// <summary>Points the director at the live relay when RELAY_URL is set, and logs which brain the villagers use.</summary>
        private void ChooseBrain(WorldDirector director)
        {
            var url = Environment.GetEnvironmentVariable(RelayUrlVariable);
            if (string.IsNullOrWhiteSpace(url))
            {
                Debug.Log($"[DemoCapture] Brain: the offline brain (OfflineVillageBrain); {RelayUrlVariable} is not set.");
                return;
            }
            var settings = ScriptableObject.CreateInstance<Worldsmith.Net.RelaySettings>();
            settings.baseUrl = url.Trim();
            settings.clientKey = Environment.GetEnvironmentVariable(RelayKeyVariable) ?? "";
            director.relaySettings = settings;
            // The director makes its relay client once, from the settings it had then: give it one for these.
            var relay = typeof(WorldDirector).GetField("_relay", BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.IsNotNull(relay, "WorldDirector._relay was renamed; update the capture.");
            relay.SetValue(director, new Worldsmith.Net.RelayClient(settings));
            _liveBrain = true;
            Debug.Log($"[DemoCapture] Brain: the live relay at the address in {RelayUrlVariable} " +
                      $"(client key {(settings.clientKey.Length > 0 ? "from " + RelayKeyVariable : "not set")}); a turn it fails falls back to the offline brain.");
        }

        /// <summary>
        /// After a seed is given: a Showcase world starts on the offline brain (StartFromShowcase), so with the live relay
        /// chosen the director is told to use it for this world's turns.
        /// </summary>
        private void UseLiveBrain(WorldDirector director)
        {
            if (!_liveBrain || director == null) return;
            var usingRelay = typeof(WorldDirector).GetProperty("UsingRelay", BindingFlags.Public | BindingFlags.Instance);
            var set = usingRelay != null ? usingRelay.GetSetMethod(true) : null;
            Assert.IsNotNull(set, "WorldDirector.UsingRelay was renamed; update the capture.");
            set.Invoke(director, new object[] { true });
        }

        /// <summary>The bookmark (ribbon, tag and label) a tab label belongs to, or null for any other text.</summary>
        private static Transform Bookmark(Component text)
        {
            var target = text != null ? text.GetComponentInParent<HandTargetable>() : null;
            if (target == null || target.kind != TargetKind.Book) return null;
            return target.id == BookView.NewPageId || target.id == BookView.ChronicleId || target.id == BookView.ComfortId ? target.transform : null;
        }

        // ---- the rainbow's line: said once the arc is whole, and kept off the arc -----------------------------------
        // Round 7 put the villager's rainbow line up while the arc was still inking in, and the slip then sat on the arc and
        // on the volcano the line names. Now the line waits for the arc (HoldRainbowLine), and a frame whose slips cover more
        // than RainbowCoverShare of the arc as the camera sees it, or more than half of a named landmark (the volcano, the
        // building the line says the rainbow stands behind), is counted (NoteRainbowCover); too many fail the film.

        /// <summary>Run on every frame of every shot, after the app's frame and before the text check, while set.</summary>
        private Action _eachFrame;
        /// <summary>Seconds the sun palm shot lasts, and how far into it the palm is given (the sun comes out).</summary>
        private const float SunPalmSeconds = 1.2f, SunPalmAt = 0.6f;
        // The sun-palm shot's camera, metres out and up from its aim: the flat palm as tall in the frame as the rain palm.
        private const float SunPalmDistance = 0.6f, SunPalmHeight = 0.15f;
        /// <summary>The close shot on the villagers while the rain passes (round 12: 4 s of nothing happening).</summary>
        private const float CloseSeconds = 2f;
        /// <summary>The least share of the rain close's frames that must show an open umbrella.</summary>
        private const float CloseUmbrellaShare = 0.8f;
        // The rain close's own place (metres out and up from the crowd), how far in from the frame's edges the slips up on its
        // cut are kept, and the most it may draw back for them along its line of sight.
        private const float CloseDistance = 0.24f, CloseHeight = 0.07f, CloseSlipSafe = 0.05f, ClosePullMax = 0.22f;
        private readonly List<VillagerView> _closeKeep = new List<VillagerView>();
        private readonly List<Vector3> _closeCentres = new List<Vector3>();
        private float _closePull, _closePullVel, _closePullMost, _closeWant;

        /// <summary>
        /// The close on the villagers after the rain, a slow orbit round the crowd. Every slip up on its cut with its middle
        /// in the frame is kept (_keepSlip, _keepSlipToo) and the camera draws back along its line of sight as far as they
        /// need (ClosePull): settled on the cut, the slips placed for the drawn-back view first (as the rainbow close does), a
        /// spring after it, never back in for the rest of the shot. Logs how far it drew back and how far inside the slips sat.
        /// </summary>
        private IEnumerator FilmRainClose(WorldDirector director, Vector3 crowd)
        {
            Action<float> place = t => OrbitAt(crowd, 2f - 14f * t, CloseDistance, CloseHeight);
            var line = Mathf.Sqrt(CloseDistance * CloseDistance + CloseHeight * CloseHeight);
            Action<float, float> placeBack = (t, pull) =>
            {
                var back = 1f + pull / line;
                OrbitAt(crowd, 2f - 14f * t, CloseDistance * back, CloseHeight * back);
            };
            // The draw-back is only known as the shot plays, so the plan also plays it out: at the close's first, middle and
            // last yaw, drawn back from none to the most it may (ClosePullMax), as the rainbow's close does (RainbowPullMax).
            // Round 22's film planned only no draw-back and the most: drawn back part way, the camera brought "Ember Cove"
            // and the rain hint into frame and then cut them, so both were taken down mid-shot (frames 1359, 1370).
            Func<float, Action<float>> closeBack = yawAt => t => placeBack(yawAt, ClosePullMax * t);
            _closeKeep.Clear();
            _closePull = _closePullVel = _closePullMost = _closeWant = 0f;
            var frame = 0;
            var leastInside = float.MaxValue;
            Action<float> move = t =>
            {
                place(t);
                if (frame == 0)
                {
                    // The slips up on the cut whose middle the close's own place would show.
                    foreach (var v in director.Villagers)
                    {
                        if (v == null || !v.Speaking) continue;
                        var c = _cam.WorldToViewportPoint(v.SpeechCentre);
                        if (c.z > _cam.nearClipPlane && c.x > -0.05f && c.x < 1.05f && c.y > -0.05f && c.y < 1.05f) _closeKeep.Add(v);
                    }
                    _keepSlip = _closeKeep.Count > 0 ? _closeKeep[0] : null;
                    _keepSlipToo = _closeKeep.Count > 1 ? _closeKeep[1] : null;
                    // Placed for the drawn-back view and measured again, until the draw-back holds.
                    for (var pass = 0; pass < 4; pass++)
                    {
                        var before = _closePull;
                        placeBack(t, _closePull);
                        foreach (var v in _closeKeep) v.PlaceSlipNow();
                        place(t);
                        ClosePull(snap: true);
                        if (pass > 0 && Mathf.Abs(_closePull - before) < 0.002f) break;
                    }
                }
                else ClosePull(snap: false);
                frame++;
                placeBack(t, _closePull);
            };
            var closeFrames = 0;
            var umbrellaFrames = 0;
            Action<int> watch = _ =>
            {
                closeFrames++;
                foreach (var v in director.Villagers)
                    if (v != null && v.UmbrellaOpen > 0.9f) { umbrellaFrames++; break; }
                foreach (var v in _closeKeep)
                {
                    if (v == null || !v.Speaking || !v.TrySlipCorners(_slipCorners)) continue;
                    _landmarkPoints.Clear();
                    _landmarkPoints.AddRange(_slipCorners);
                    if (!ViewRect(_landmarkPoints, out var r)) continue;
                    leastInside = Mathf.Min(leastInside, Mathf.Min(Mathf.Min(r.xMin, 1f - r.xMax), Mathf.Min(r.yMin, 1f - r.yMax)));
                }
            };
            yield return Shot(CloseSeconds, move, at: 0.4f, still: "09-villagers-close", mark: "close",
                              plan: new ShotPath().Then(CloseSeconds, place).Then(0.2f, t => placeBack(t, ClosePullMax))
                                  .Then(0.4f, closeBack(0f)).Then(0.4f, closeBack(0.5f)).Then(0.4f, closeBack(1f)), afterFrame: watch);
            var who = _closeKeep.Count > 0 ? string.Join(" and ", _closeKeep.ConvertAll(v => v.name)) : "nobody";
            var note = $"Close: kept {who}'s slip{(_closeKeep.Count > 1 ? "s" : "")}, drawn back at most {_closePullMost:F2} m of {ClosePullMax:F2} m" +
                       (leastInside < float.MaxValue ? $"; the slips sat at least {leastInside:P1} inside the frame" : "");
            if (_closeWant > ClosePullMax + 1e-3f)
                Debug.LogWarning($"[DemoCapture] {note}; they wanted {_closeWant:F2} m, more than it may draw back, so a slip in the margin is noted, not failed.");
            else Debug.Log($"[DemoCapture] {note}.");
            // The close is the villagers under the shower: round 22's film cut to it as the rain stopped and every umbrella
            // folded on the cut. An open umbrella must show on at least CloseUmbrellaShare of its frames.
            var umbrellaShare = closeFrames > 0 ? umbrellaFrames / (float)closeFrames : 0f;
            Debug.Log($"[DemoCapture] Close: an umbrella stood open on {umbrellaFrames} of {closeFrames} frames ({umbrellaShare:P0}).");
            if (umbrellaShare < CloseUmbrellaShare)
                _subjectFailures.Add($"close: an umbrella stood open on only {umbrellaShare:P0} of its frames, under {CloseUmbrellaShare:P0}: the shower stopped before the villagers were filmed under it");
            _keepSlip = null;
            _keepSlipToo = null;
            _closeKeep.Clear();
        }

        /// <summary>
        /// Eases the rain close's draw-back (_closePull, metres along its line of sight) toward what its kept slips need: their
        /// corners and the heads they hang from CloseSlipSafe inside the frame, and their middles inside KeepSlipsInFrame's
        /// own margins (so the close never turns for them, and no turn lets go at the end); measured from the shot's own
        /// place. Settled at once on the cut (snap), a spring after it, never back in. At most ClosePullMax; what it wanted
        /// past that is kept (_closeWant) for the log and the safe-area rule.
        /// </summary>
        private void ClosePull(bool snap)
        {
            var goal = 0f;
            _pullPoints.Clear();
            _closeCentres.Clear();
            foreach (var v in _closeKeep)
            {
                if (v == null || !v.Speaking || !v.TrySlipCorners(_slipCorners)) continue;
                _pullPoints.AddRange(_slipCorners);
                _pullPoints.Add(v.HeadTop);
                _closeCentres.Add(v.SpeechCentre);
            }
            if (_pullPoints.Count > 0)
                goal = Mathf.Max(PullNeeded(_pullPoints, CloseSlipSafe), PullNeeded(_closeCentres, Mathf.Max(SafeX, SafeY))) * 1.15f;
            // On the cut the passes measure afresh (a slip placed for the drawn-back view may ask less); after it, never back in.
            _closeWant = snap ? goal : Mathf.Max(_closeWant, goal);
            goal = Mathf.Min(ClosePullMax, snap ? goal : Mathf.Max(goal, _closePull));
            if (snap)
            {
                _closePull = goal;
                _closePullVel = 0f;
            }
            else _closePull = Mathf.SmoothDamp(_closePull, goal, ref _closePullVel, GazePullOutSeconds, Mathf.Infinity, 1f / Fps);
            _closePullMost = Mathf.Max(_closePullMost, _closePull);
            _keptPull = _closePull;
            _keptPullGoal = goal;
            _keptPullMost = ClosePullMax;
        }
        /// <summary>The least height a weather palm should stand on screen, a share of the frame (round 12: 8%).</summary>
        private const float PalmLeastHeight = 0.15f;
        /// <summary>
        /// Under this height a weather palm fails the film (round 10's rain palm stood 11% high and only warned). Both palm
        /// shots are measured the same way (NoteHandsHeight: the tallest the ghost hand stood in any frame of the shot); the
        /// sun palm stood 26 to 28% high in rounds 9 and 10, well clear of it.
        /// </summary>
        private const float PalmFailHeight = 0.13f;
        // The rain shot: its length, the camera's height over the aim and its distance out for the palm's beat and for the
        // rain, and how long it takes to come from the one to the other once the rain starts. The palm's beat was 0.68 m out
        // and 0.35 m up until round 18; now 30% nearer at the same 27 degrees down.
        private const float RainShotSeconds = 5f, RainDropSeconds = 1.2f;
        private const float RainPalmDistance = 0.68f * 0.7f, RainPalmHeight = 0.35f * 0.7f;
        private const float RainDistance = 0.68f, RainHeight = 0.16f;

        /// <summary>
        /// Logs how tall the weather palm stood on screen in the shot just filmed (_handsTallest), with a warning under
        /// PalmLeastHeight; under PalmFailHeight it fails the film.
        /// </summary>
        private void NotePalmSize(string shot)
        {
            var note = $"[DemoCapture] {shot}: the palm stood at most {_handsTallest:P0} of the frame high.";
            if (_handsTallest < PalmLeastHeight) Debug.LogWarning(note + $" (under {PalmLeastHeight:P0})");
            else Debug.Log(note);
            if (_handsTallest < PalmFailHeight)
                _subjectFailures.Add($"{shot}: the palm stood at most {_handsTallest:P0} of the frame high, under {PalmFailHeight:P0}");
        }
        /// <summary>The share of the arc's points on screen a frame's slips may cover.</summary>
        private const float RainbowCoverShare = 0.25f;
        /// <summary>Frames the slips may cover more than RainbowCoverShare of the arc: the one a slip goes up on and the next.</summary>
        private const int RainbowCoverFrames = 2;
        /// <summary>The share of a landmark's outline a slip must lie over for the frame to count as covering it.</summary>
        private const float LandmarkCoverShare = 0.5f;
        /// <summary>Frames a slip may cover a landmark.</summary>
        private const int LandmarkCoverFrames = 10;

        private HashSet<VillagerView> _talkingBefore;
        private float _arcSeenAt = -1f;
        private VillagerView _rainbowSpeaker;
        private string _rainbowWords;
        private bool _rainbowSaidAgain;
        private int _arcFrames, _arcCovered, _landmarkCovered;
        private float _arcWorst, _landmarkWorst;
        private string _landmarkWorstName;
        private readonly List<Vector3> _arcVertices = new List<Vector3>();
        private readonly List<Vector3> _landmarkPoints = new List<Vector3>();
        private readonly List<Rect> _slipRects = new List<Rect>();

        private void ResetRainbowLine(HashSet<VillagerView> talking)
        {
            _talkingBefore = talking;
            _arcSeenAt = -1f;
            _rainbowSpeaker = null;
            _rainbowWords = null;
            _rainbowSaidAgain = false;
            _arcFrames = _arcCovered = _landmarkCovered = 0;
            _arcWorst = _landmarkWorst = 0f;
            _landmarkWorstName = null;
        }

        private RainbowView Arc() => _app.weather != null ? _app.weather.Rainbow : null;

        /// <summary>Whether the rainbow is up and still inking in (with two frames to spare), by when the film first saw it.</summary>
        private bool RainbowInking() =>
            Arc() != null && _arcSeenAt >= 0f && Time.time - _arcSeenAt < Worldsmith.Core.Design.RainbowArc.InkSeconds + 2f / Fps;

        /// <summary>
        /// While the arc inks in, every speech slip is kept down; the first line a villager who wasn't already talking
        /// says meanwhile (the rainbow's line) is held, and said again, word for word, the frame the arc is whole.
        /// </summary>
        private void HoldRainbowLine()
        {
            if (Arc() == null) { if (!_rainbowSaidAgain) _arcSeenAt = -1f; return; }
            if (_arcSeenAt < 0f) _arcSeenAt = Time.time;
            if (RainbowInking())
            {
                var live = VillagerView.Live;
                for (var i = live.Count - 1; i >= 0; i--)
                {
                    var v = live[i];
                    if (v == null || !v.Speaking) continue;
                    if (_rainbowWords == null && (_talkingBefore == null || !_talkingBefore.Contains(v)))
                    {
                        var words = SpokenWords(v);
                        if (!string.IsNullOrWhiteSpace(words))
                        {
                            _rainbowSpeaker = v;
                            _rainbowWords = words;
                            Debug.Log($"[DemoCapture] Rainbow: {v.name} spoke up while the arc was still inking in; the line is held until it is whole.");
                        }
                    }
                    WorldsmithApp.HushVillager(v);
                }
                return;
            }
            if (_rainbowWords == null || _rainbowSaidAgain || _rainbowSpeaker == null) return;
            _rainbowSaidAgain = true;
            _rainbowSpeaker.Speak(_rainbowWords);
            Debug.Log($"[DemoCapture] Rainbow: the arc is whole after {Time.time - _arcSeenAt:F2} s; {_rainbowSpeaker.name} says the held line now.");
        }

        // ---- the faith question --------------------------------------------------------------------------------
        // After the giant's deed (the sun, the rainbow) a villager may ask another "What do you think it means, Ilsa?"
        // (OfflineVillageBrain.AskWhatItMeans). The answer is the one asked's next line; it is counted while their slip is
        // up with it and whole in the frame (SlipWhole: in frame and not behind the world).

        /// <summary>
        /// How long the faith question's answer must be seen whole: FaithAnswerPerWord a word of the answer, at least
        /// FaithAnswerLeast (round 15's film showed an eleven-word answer for 1.5 s, under its reading time), and at most
        /// FaithAnswerMost, what a slip up VillagerView.SpeechSeconds can show before it rolls up. How long the night may run
        /// on, wide, for the question to be asked.
        /// </summary>
        private const float FaithAnswerLeast = 2.5f, FaithAnswerPerWord = 0.33f, FaithMoreSeconds = 2.5f;
        private const float FaithAnswerMost = VillagerView.SpeechSeconds - 0.5f;
        private bool _faithWatching, _faithAsked;
        private string _faithAsker, _faithAskedOf;
        private VillagerView _faithAskerView;    // the one who asked
        private VillagerView _faithAnswerer;     // the one asked, once they have spoken since
        private VillagerView _faithPending;      // the one asked, until they speak
        private float _faithAnsweredAt;
        private int _faithSeen, _faithWords;
        private WorldDirector _faithDirector;
        // Round 19: the answer's own words and the question's, as their slips first showed them; whether the answer is
        // held for the close (given before it, or overtaken by another voice); whether the close is filming, the frame from
        // which it may say the held answer, and how often it has said the answer.
        private string _faithAnswerText, _faithQuestionText;
        private bool _faithHeld, _faithClosing;
        private int _faithSayFrom, _faithRetells;
        // The most times the close says the answer.
        private const int FaithRetellsMost = 3;
        // Where the answer's slip will hang, from the answerer's feet, read before it is given (HoldFaithAnswer); whether
        // that is read, and on whom; how long the close has waited to draw back for it, and the most it waits once the
        // question has been read (round 11: 1.0 s).
        private readonly Vector3[] _faithSlipFrom = new Vector3[4];
        private bool _faithPreviewed;
        private VillagerView _faithPreviewOn;
        private int _faithWaitFrames;
        private const float FaithHoldMostSeconds = 1.0f;
        // Round 20: the question in the close. Round 11's film asked it under the rainbow for 1.1 s, where the shrine cut
        // took it down; asked it again in the close as one blank frame; and answered with nobody seen asking. The close now
        // asks it on its first frame, and the answer waits until it has been seen whole for FaithAnswerPerWord a word (at
        // least FaithQuestionLeast); a close that shows it whole for less than FaithQuestionGate fails the film.
        private const float FaithQuestionLeast = 2.1f, FaithQuestionGate = 2f;
        // Whether the night has begun (the question heard from then on holds the village: FaithHoldVillage); whether the
        // capture holds the village's turns now; whether the close has asked the question, when, and the frames it has
        // been seen whole since; whether the close has let the village take the turn that answers it.
        private bool _faithNight, _faithVillageHeld, _faithAskedInClose, _faithTurnCalled;
        private float _faithAskedInCloseAt;
        private int _faithQuestionSeen;

        /// <summary>The frames the question must be seen whole in the close before the answer is asked for.</summary>
        private int FaithQuestionFrames =>
            Mathf.RoundToInt(Mathf.Max(FaithQuestionLeast, FaithAnswerPerWord * WordCount(_faithQuestionText)) * Fps);

        /// <summary>
        /// Whether the question has been read in the close: seen whole for FaithQuestionFrames, or (should something keep
        /// it from being seen whole) up for that long and a second more, so the close never hangs on it. True when the
        /// close has no one to ask it (no asker's view, or no words).
        /// </summary>
        private bool FaithQuestionRead =>
            _faithAskerView == null || _faithQuestionText == null || !_faithAskedInClose || _faithQuestionSeen >= FaithQuestionFrames ||
            Time.time - _faithAskedInCloseAt >= FaithQuestionFrames / (float)Fps + 1f;

        /// <summary>The seconds the answer must be seen whole (its words once it is given; FaithAnswerLeast until then).</summary>
        private float FaithAnswerSeconds =>
            Mathf.Min(FaithAnswerMost, Mathf.Max(FaithAnswerLeast, FaithAnswerPerWord * _faithWords));

        private int FaithAnswerFrames => Mathf.RoundToInt(FaithAnswerSeconds * Fps);

        /// <summary>Whether the answer's slip is up now, carrying the answer (not an older line, nor a newer one of theirs).</summary>
        private bool FaithAnswerUp =>
            _faithAnswerer != null && _faithAnswerer.Speaking && _faithAnswerer.SpeakingFor <= Time.time - _faithAnsweredAt + 0.5f / Fps &&
            (_faithAnswerText == null || SpokenWords(_faithAnswerer) == _faithAnswerText);

        /// <summary>
        /// Whether an answer has been given but not yet seen whole for its time, and the close can still say it (held, or
        /// overtaken by another voice).
        /// </summary>
        private bool FaithAnswerOwed =>
            _faithAnswerer != null && _faithAnswerText != null && _faithSeen < FaithAnswerFrames && _faithRetells < FaithRetellsMost;

        private static int WordCount(string line)
        {
            if (string.IsNullOrWhiteSpace(line)) return 0;
            return line.Split((char[])null, StringSplitOptions.RemoveEmptyEntries).Length;
        }

        /// <summary>Starts (or stops) listening for the faith question and its answer on the director's spoken lines.</summary>
        private void WatchFaith(WorldDirector director, bool on)
        {
            if (on == _faithWatching) return;
            _faithWatching = on;
            if (on)
            {
                _faithDirector = director;
                if (director != null) director.VillagerSpoke += OnVillagerSpoke;
            }
            else if (_faithDirector != null)
            {
                _faithDirector.VillagerSpoke -= OnVillagerSpoke;
                _faithDirector = null;
            }
        }

        private void OnVillagerSpoke(Worldsmith.Core.VillagerState who)
        {
            if (who == null || who.Plan == null || _faithDirector == null) return;
            // Already answered on screen: later questions change nothing.
            if (_faithSeen >= FaithAnswerFrames) return;
            if (_faithPending != null && _faithPending.State == who)
            {
                // The one asked speaks: their answer.
                _faithAnswerer = _faithPending;
                _faithPending = null;
                _faithAnsweredAt = Time.time;
                _faithWords = WordCount(who.Say);
                // The words as the slip shows them (the view says the brain's line made safe), so a retelling matches it.
                _faithAnswerText = (_faithAnswerer.Speaking ? SpokenWords(_faithAnswerer) : who.Say)?.Trim();
                _faithHeld = false;
                _faithRetells = 0;
                Debug.Log($"[DemoCapture] Faith: {_faithAnswerer.name} answers at frame {_frame}: \"{who.Say}\".");
                // In the close, nobody else speaks over the answer: the village holds again until the close ends.
                if (_faithClosing) FaithHoldVillage("while the answer is read");
                return;
            }
            // Round 19: a question asked again by someone else while an answer waits for the close (or while the close
            // films) would take the close from the two it frames, and the answer with it: it changes nothing.
            if (_faithClosing || FaithAnswerOwed) return;
            foreach (var v in _faithDirector.Villagers)
            {
                if (v == null || v.State == null || v.State == who || v.State.Plan == null) continue;
                if (who.Say != Worldsmith.Core.OfflineVillageBrain.AskWhatItMeans(v.State.Plan.name)) continue;
                _faithAsked = true;
                _faithAsker = who.Plan.name;
                _faithAskedOf = v.State.Plan.name;
                _faithAskerView = null;
                foreach (var a in _faithDirector.Villagers) if (a != null && a.State == who) { _faithAskerView = a; break; }
                _faithPending = v;
                _faithAnswerer = null;
                _faithAnswerText = null;
                _faithQuestionText = (_faithAskerView != null && _faithAskerView.Speaking ? SpokenWords(_faithAskerView) : who.Say)?.Trim();
                _faithHeld = false;
                _faithRetells = 0;
                // A new question: its own answer is the one to read (an answer to an earlier asking, partly seen, counts
                // for nothing).
                _faithSeen = 0;
                _faithWords = 0;
                Debug.Log($"[DemoCapture] Faith: {_faithAsker} asks {_faithAskedOf} what it means at frame {_frame}.");
                // Asked before the night shot (the village's clock is past dusk before the film's sky is: the night shot
                // lights the evening over its first half), the question is kept down: the close asks it on its first frame
                // after dark, word for word (FaithAskInClose). Round 12's film showed it for 1.0 s, small, in the rainbow
                // wide before the shrine cut (0:54.5), an echo of the close's question.
                if (!_faithNight && _faithAskerView != null && _faithAskerView.Speaking)
                {
                    WorldsmithApp.HushVillager(_faithAskerView);
                    Debug.Log($"[DemoCapture] Faith: the question is kept down until the close asks it after dark ({_shotName}, frame {_frame}).");
                }
                // Asked in the night: the village holds its turns, so the answer (the one asked's next turn) waits for the
                // close, which asks the question again on screen and then lets the village answer (FaithCallAnswer).
                if (_faithNight) FaithHoldVillage("until the close has asked the question");
                return;
            }
        }

        /// <summary>
        /// Counts this frame if the answer is up and whole in the frame (_faithSeen), and in the close, if the question is
        /// (_faithQuestionSeen: the asker's slip up with the question's words since the close asked it).
        /// </summary>
        private void NoteFaithAnswer()
        {
            if (_faithClosing && _faithAskedInClose && FaithQuestionUp && SlipWhole(_faithAskerView)) _faithQuestionSeen++;
            // The slip must carry the answer, not an older line: it went up at or after the answer was given.
            if (!FaithAnswerUp) return;
            // The owl under the answer, once, so the night's payoff has a sound of its own (FolioAudio.NightCall). Round 12
            // (A1, 1:10.3): called at the answer's first frame at the owl's own gain, it was 1.5 dB over the night's median and
            // went unheard. Now it calls in the gap after the answer's first second (FaithOwlAfter), from the shrine the
            // tenet raised (so it is panned toward it), at OwlCueGain, about 5 dB over the bed; the film mix's ceiling still
            // holds it under FilmMix.CeilingDb over the beds.
            if (_faithClosing && !_faithOwl && _app != null && _app.sound != null)
            {
                if (_faithOwlFrom < 0) _faithOwlFrom = _frame + Mathf.RoundToInt(FaithOwlAfter * Fps);
                else if (_frame >= _faithOwlFrom)
                {
                    var island = _app.director != null && _app.director.island != null ? _app.director.island.transform : null;
                    var shrine = island != null ? NewestShrine(island) : null;
                    var at = shrine != null ? shrine.position + _anchor.up * 0.06f : Vector3.zero;
                    _faithOwl = shrine != null ? _app.sound.NightCall(at, FolioAudio.OwlCueGain) : _app.sound.NightCall();
                    if (_faithOwl)
                        Debug.Log($"[DemoCapture] Faith: the owl called under the answer at frame {_frame}, {FaithOwlAfter:F1} s after it was up, " +
                                  $"{(shrine != null ? $"from the shrine \"{shrine.name}\" at gain {FolioAudio.OwlCueGain:F2}" : "from the island's edge (no shrine)")}.");
                }
            }
            if (SlipWhole(_faithAnswerer)) _faithSeen++;
        }

        private bool _faithOwl;
        private int _faithOwlFrom = -1; // the frame the owl calls on, once the answer is up (FaithOwlAfter)
        private const float FaithOwlAfter = 1f;

        /// <summary>Whether the asker's slip is up now with the question's words, as the close asked it.</summary>
        private bool FaithQuestionUp =>
            _faithAskerView != null && _faithQuestionText != null && _faithAskerView.Speaking &&
            _faithAskerView.SpeakingFor <= Time.time - _faithAskedInCloseAt + 0.5f / Fps && SpokenWords(_faithAskerView) == _faithQuestionText;

        /// <summary>
        /// Whether the faith answer is still owed on screen: the one asked has yet to answer, the answer is up, or it was
        /// given and the close has yet to show it whole (FaithAnswerOwed).
        /// </summary>
        private bool FaithStillOwed() => _faithWatching && (_faithPending != null || FaithAnswerUp || FaithAnswerOwed);

        /// <summary>
        /// Holds the village's turns (WorldDirector.Running off: no clock, no turns), so nobody speaks until the close lets
        /// it (FaithCallAnswer): the one asked answers on their next turn, and in the close another voice would take the
        /// question's slip down (one voice at a time). The villagers stand where they are, under the lit lanterns.
        /// </summary>
        private void FaithHoldVillage(string why)
        {
            if (_faithDirector == null || !_faithDirector.Running) return;
            _faithDirector.Running = false;
            _faithVillageHeld = true;
            Debug.Log($"[DemoCapture] Faith: the village holds its turns at frame {_frame}, {why}.");
        }

        /// <summary>Lets the village's turns run again, if the faith close held them.</summary>
        private void FaithReleaseVillage()
        {
            if (!_faithVillageHeld) return;
            _faithVillageHeld = false;
            if (_faithDirector != null) _faithDirector.Running = true;
        }

        /// <summary>
        /// What the one asked will likely answer, for laying out where its slip will hang before it is said: the answer
        /// already given, or the longer of the two the offline brain would give them (OfflineVillageBrain.Meaning).
        /// </summary>
        private string FaithStandIn(VillagerView asked)
        {
            if (_faithAnswerText != null) return _faithAnswerText;
            var sim = _faithDirector != null ? _faithDirector.Simulation : null;
            if (sim == null || asked == null || asked.State == null || asked.State.Plan == null) return null;
            var temper = Worldsmith.Core.VillageText.TemperOf(asked.State.Plan.personality);
            var a = Worldsmith.Core.OfflineVillageBrain.Meaning(sim, temper, 0);
            var b = Worldsmith.Core.OfflineVillageBrain.Meaning(sim, temper, 1);
            return a == null ? b : b == null || a.Length >= b.Length ? a : b;
        }

        /// <summary>
        /// Reads where the answer's slip will hang on <paramref name="who"/> (nothing shown) for FaithPull to draw back for,
        /// and whether the close is ready for it: the slip inside the frame (3% in) and the draw-back there. True once ready,
        /// or after FaithHoldMostSeconds of waiting.
        /// </summary>
        private bool FaithReadyForAnswer(VillagerView who, string words)
        {
            var inside = false;
            _faithPreviewOn = who;
            _faithPreviewed = who != null && words != null && who.TryPreviewSlip(words, _slipCorners);
            if (_faithPreviewed)
            {
                for (var i = 0; i < 4; i++) _faithSlipFrom[i] = _slipCorners[i] - who.transform.position;
                inside = CornersInFrame(_slipCorners, 0.03f);
            }
            var back = inside && _faithPull >= _faithPullGoal - Mathf.Max(0.01f, 0.06f * _faithPullGoal);
            if (_faithPreviewed && !back && ++_faithWaitFrames < Mathf.RoundToInt(FaithHoldMostSeconds * Fps)) return false;
            if (_faithWaitFrames > 0)
                Debug.Log($"[DemoCapture] Faith: the close waited {_faithWaitFrames / (float)Fps:F2} s for the answer's slip " +
                          $"({(back ? "drawn back for it" : "not yet inside the frame")}).");
            _faithPreviewed = false;
            _faithWaitFrames = 0;
            return true;
        }

        /// <summary>
        /// Each frame while the faith question is listened for (before the frame is checked or written). Round 17's film
        /// heard Pell ask Tobin in the rainbow shot and Tobin answer on the night wide's first frame, where another voice's
        /// "Did you see the sky...?" took the slip down that very frame; round 11's close then asked again as one blank
        /// frame and answered with nobody seen asking. So nothing is left to chance. The village asks after dark now, and
        /// from the question on its turns are held (FaithHoldVillage). The close asks the question on its first frame
        /// (FilmFaith); once it has been read (FaithQuestionRead) and the close has drawn back for the answer's slip (at most
        /// FaithHoldMostSeconds), the village takes the turn in which the one asked answers. An answer given before the
        /// close (by day, should the night never have come in time) is taken down and its words kept, and given, word for
        /// word, at that same point. Should another voice take the answer down before it has been seen whole, it is said
        /// again at once, at most FaithRetellsMost times.
        /// </summary>
        private void HoldFaithAnswer()
        {
            if (_faithClosing && _faithPending != null && !_faithTurnCalled && _faithVillageHeld && _frame >= _faithSayFrom && FaithQuestionRead)
            {
                // The question has been read: the one asked answers on the village's next turn, called now.
                if (!FaithReadyForAnswer(_faithPending, FaithStandIn(_faithPending))) return;
                _faithTurnCalled = true;
                FaithReleaseVillage();
                if (_faithDirector != null) _faithDirector.FastForward(0.01f); // its next turn now, not up to a turn's length later
                Debug.Log($"[DemoCapture] Faith: the question read for {_faithQuestionSeen / (float)Fps:F1} s; the village takes its turn " +
                          $"for {_faithPending.name}'s answer at frame {_frame}.");
                return;
            }
            if (_faithAnswerer == null || _faithAnswerText == null || _faithSeen >= FaithAnswerFrames) return;
            var sayNow = _faithClosing && _frame >= _faithSayFrom && FaithQuestionRead;
            if (!sayNow)
            {
                // Up or already overtaken, it is the close's to say now.
                if (!_faithHeld) Debug.Log($"[DemoCapture] Faith: {_faithAnswerer.name}'s answer is held for the close at frame {_frame} ({_shotName}).");
                _faithHeld = true;
                if (FaithAnswerUp) WorldsmithApp.HushVillager(_faithAnswerer);
                return;
            }
            if (FaithAnswerUp || _faithRetells >= FaithRetellsMost) return;
            // As the gaze's line: where the answer's slip will hang is read from the frame as it stands (nothing shown), the
            // close draws back for it (FaithPull), and the answer is given once that slip sits inside the frame, or after
            // FaithHoldMostSeconds at most.
            if (!FaithReadyForAnswer(_faithAnswerer, _faithAnswerText)) return;
            var what = _faithRetells == 0 && _faithHeld ? "the held answer" : "the answer again";
            _faithRetells++;
            _faithAnswerer.Speak(_faithAnswerText);
            _faithAnsweredAt = Time.time;
            _faithSeen = 0;
            Debug.Log($"[DemoCapture] Faith: {_faithAnswerer.name} gives {what} at frame {_frame} ({_faithRetells} of {FaithRetellsMost}).");
        }

        // The faith close: how long it pushes in, the most it runs, how far it stands at most and at least (before it
        // draws back for a slip), how much further it starts, how high it stands for its distance (about 14 degrees down,
        // so the lit roofs round the two of them show), how much room it keeps above their heads for a slip, how far the
        // aim may follow them as they move, and the most it draws back for the answer's slip.
        // Round 19: the close runs at most 11 s (9 until then), room for the question asked again and the answer after it.
        private const float FaithPushSeconds = 3f, FaithCloseMostSeconds = 11f;
        // How far into the push (a share of it) the close may say the held answer (HoldFaithAnswer).
        private const float FaithSayAt = 0.6f;
        private const float FaithCloseDistance = 0.34f, FaithCloseFarthest = 0.6f, FaithCloseFrom = 1.35f, FaithCloseRise = 0.25f;
        private const float FaithSlipRoom = 0.035f, FaithAimDrift = 0.02f, FaithPullMax = 0.25f;
        // The answer's slip should stand at least this share of the frame high somewhere in the close (logged).
        private const float FaithSlipLeast = 0.06f;
        private Vector3 _faithAim, _faithAimVel;
        private float _faithPull, _faithPullVel, _faithPullMost, _faithSlipTallest, _faithPullGoal;

        /// <summary>
        /// The faith close: a cut in from the night's book-wide frame to the one who asked and the one asked, side by side
        /// from across the line between them on the reader's side (turned to a side where nothing stands between the camera
        /// and either head, and from which the question's and the answer's slips both hang inside the frame), pushing in
        /// over FaithPushSeconds from FaithCloseFrom times as far, then held. The question is asked on its first frame
        /// (FaithAskInClose) and the answer comes once it has been read (HoldFaithAnswer). The aim follows the
        /// two of them a little (FaithAimDrift, a spring), and the camera draws back as far as the answer's slip needs, as
        /// the gaze does (GazePull): a spring, never back in while the answer is up. It runs until the answer has been seen
        /// whole for FaithAnswerSeconds and its slip has closed by itself (FaithStillOwed), at most FaithCloseMostSeconds;
        /// an answer still up then is taken down before the cut. Round 15 showed an eleven-word answer for 1.5 s at the
        /// book-wide's size and cut it off with the slip still up.
        /// </summary>
        private IEnumerator FilmFaith(VillagerView asker, VillagerView asked)
        {
            var up = _anchor.up;
            var aim0 = FaithAim(asker, asked);
            var line = Vector3.ProjectOnPlane(Head(asked.transform) - Head(asker.transform), up);
            var side = line.sqrMagnitude > 1e-6f ? Vector3.Cross(up, line.normalized) : -_anchor.forward;
            if (Vector3.Dot(side, -_anchor.forward) < 0f) side = -side;
            var baseYaw = Vector3.SignedAngle(-_anchor.forward, side, up);

            // A side from which both heads are in plain sight, nearest straight across, and from which the question's slip
            // and the answer's (where they will hang, read with nothing shown: FaithSlipsFit) both sit inside the frame; else
            // the nearest side clear of both; the distance that holds both of them with room for a slip above, measured from
            // there.
            Physics.SyncTransforms();
            var answerWords = FaithStandIn(asked);
            var yaw = baseYaw;
            var distance = FaithCloseDistance;
            var clear = false;
            var fits = false;
            float? clearYaw = null, clearDistance = null;
            foreach (var turn in new[] { 0f, 15f, -15f, 30f, -30f, 45f, -45f })
            {
                var y = baseYaw + turn;
                var d = FaithDistance(asker, asked, aim0, y);
                var from = FaithPlace(aim0, y, d);
                if (turn == 0f) distance = d;
                if (!Clear(from, Head(asker.transform), asker.transform) || !Clear(from, Head(asked.transform), asked.transform)) continue;
                if (clearYaw == null) { clearYaw = y; clearDistance = d; }
                if (!FaithSlipsFit(asker, asked, aim0, y, d, answerWords)) continue;
                yaw = y;
                distance = d;
                clear = fits = true;
                break;
            }
            if (!fits && clearYaw != null)
            {
                yaw = clearYaw.Value;
                distance = clearDistance.Value;
                clear = true;
            }
            DropSightColliders();
            var farFrom = distance * FaithCloseFrom;
            Debug.Log($"[DemoCapture] Faith: the close cuts in on {asker.name} and {asked.name} from yaw {yaw:F0} " +
                      $"({(clear ? "both in plain sight" : "no side clear of both; straight across")}" +
                      $"{(fits ? ", the question's and the answer's slips both inside the frame" : "; no side fits both slips, so the close draws back for them")}), " +
                      $"pushing in from {farFrom:F2} m to {distance:F2} m.");

            // The labels are planned for the push and the hold, and for the aim followed as far as it may go either way.
            var drift = Vector3.Cross(up, (Quaternion.AngleAxis(yaw, up) * -_anchor.forward)).normalized * FaithAimDrift;
            var lift = up * FaithAimDrift;
            var plan = new ShotPath()
                .Then(FaithPushSeconds, t => OrbitFaith(aim0, yaw, Mathf.Lerp(farFrom, distance, Ease(t))))
                .Then(FaithCloseMostSeconds - FaithPushSeconds, _ => OrbitFaith(aim0, yaw, distance));
            foreach (var offset in new[] { drift, -drift, lift, -lift })
                plan.Then(0.2f, t => OrbitFaith(aim0 + offset, yaw, Mathf.Lerp(farFrom, distance, t)));
            // ... and turned as far as it may turn for the one speaking to be seen whole (FaithNudge), either way.
            foreach (var turn in new[] { SpeakerNudge.MostDegrees, -SpeakerNudge.MostDegrees })
                plan.Then(0.2f, t => OrbitFaith(aim0, yaw + turn * t, distance));

            _faithAim = aim0;
            _faithAimVel = Vector3.zero;
            _rimFrames.Clear();
            _faithPull = _faithPullVel = _faithPullMost = 0f;
            _faithSlipTallest = 0f;
            _faithNudge = _faithNudgeVel = _faithNudgeGoal = 0f;
            _faithRise = _faithRiseVel = _faithRiseGoal = 0f;
            _faithNudgeFor = null;
            _faithAnswerHiddenMost = 0f;
            _faithAnswerHiddenFrames = 0;
            _keepSlip = asked;
            _keepSlipToo = asker;
            _faithAskedInClose = false;
            _faithTurnCalled = false;
            _faithQuestionSeen = 0;
            // Only the two of them speak in the close: anyone else's line (the turn that brings the answer brings everyone's)
            // is taken down before the frame is checked or written, and a line it took down is said again (HoldFaithAnswer).
            _eachFrame = () =>
            {
                HushAllBut(asker, asked);
                // The one who asked says nothing else in the close: a line of their own from the answer's turn would stand
                // over the answer (one voice at a time).
                if (asker.Speaking && SpokenWords(asker) != _faithQuestionText) WorldsmithApp.HushVillager(asker);
            };
            // Round 19: the answer is said in the close, once the push is most of the way in (HoldFaithAnswer).
            _faithClosing = true;
            _faithSayFrom = _frame + Mathf.RoundToInt(FaithSayAt * FaithPushSeconds * Fps);
            _faithPreviewed = false;
            _faithWaitFrames = 0;
            _faithPullGoal = 0f;
            Action<float> move = t =>
            {
                var goal = FaithAim(asker, asked);
                goal = aim0 + Vector3.ClampMagnitude(goal - aim0, FaithAimDrift);
                _faithAim = Vector3.SmoothDamp(_faithAim, goal, ref _faithAimVel, 0.8f, Mathf.Infinity, 1f / Fps);
                var d = Mathf.Lerp(farFrom, distance, Ease(t));
                OrbitFaith(_faithAim, yaw + _faithNudge, d, _faithRise);
                // The question, on the close's first frame: said from this frame's camera, so its slip is placed for it.
                if (!_faithAskedInClose) FaithAskInClose(asker);
                FaithPull(asker, asked);
                OrbitFaith(_faithAim, yaw + _faithNudge, d + _faithPull, _faithRise);
                LightTheSpeaker(asker, asked);
                // Round 16 (V6): turned a little, while one of them is rimmed, until that one is seen whole.
                FaithNudge(asker, asked, yaw, d + _faithPull);
                OrbitFaith(_faithAim, yaw + _faithNudge, d + _faithPull, _faithRise);
                NoteFaithAnswerHidden();
            };
            Action<int> watch = _ =>
            {
                if (!FaithAnswerUp || !_faithAnswerer.TrySlipCorners(_slipCorners)) return;
                _landmarkPoints.Clear();
                _landmarkPoints.AddRange(_slipCorners);
                if (ViewRect(_landmarkPoints, out var slip)) _faithSlipTallest = Mathf.Max(_faithSlipTallest, slip.height);
            };
            var frames = Mathf.RoundToInt(FaithPushSeconds * Fps);
            yield return Shot(FaithPushSeconds, move, plan: plan, afterFrame: watch);
            var most = Mathf.RoundToInt(FaithCloseMostSeconds * Fps);
            while (frames < most && FaithStillOwed())
            {
                yield return Shot(1f / Fps, _ => move(1f), continues: true, afterFrame: watch);
                frames++;
            }
            if (FaithAnswerUp)
            {
                Debug.LogWarning($"[DemoCapture] Faith: {_faithAnswerer.name}'s answer was still up {FaithCloseMostSeconds:F1} s into the close; taken down before the cut.");
                WorldsmithApp.HushVillager(_faithAnswerer);
            }
            else if (_faithPending != null)
                Debug.LogWarning($"[DemoCapture] Faith: {asked.name} had not answered {FaithCloseMostSeconds:F1} s into the close.");
            _faithClosing = false;
            _keepSlip = null;
            _keepSlipToo = null;
            _eachFrame = null;
            PutOutRims();
            FaithReleaseVillage();
            if (_faithAnswerer != null && _faithAnswerHiddenFrames > 0)
            {
                var hiddenLine = $"[DemoCapture] Faith: {_faithAnswerer.name}, rimmed for the answer, was at most {_faithAnswerHiddenMost:P0} hidden by " +
                           $"anyone nearer the camera once the close had turned for them (turned {_faithNudgeGoal:+0;-0;0} degrees, " +
                           $"risen {_faithRiseGoal:F2}; clear at {SpeakerNudge.ClearMost:P0} or less, failing over {SpeakerNudge.FailMost:P0}).";
                if (_faithAnswerHiddenMost > SpeakerNudge.ClearMost) Debug.LogWarning(hiddenLine);
                else Debug.Log(hiddenLine);
                if (_faithAnswerHiddenMost > SpeakerNudge.FailMost)
                    _subjectFailures.Add($"faith: {_faithAnswerer.name}, answering, stood {_faithAnswerHiddenMost:P0} hidden by those nearer the camera, over {SpeakerNudge.FailMost:P0}");
            }
            Debug.Log($"[DemoCapture] Faith: the close ran {frames / (float)Fps:F1} s, drawn back at most {_faithPullMost:F2} m; " +
                      $"the question was seen whole for {_faithQuestionSeen / (float)Fps:F1} s; " +
                      $"the answer's slip stood at most {_faithSlipTallest:P0} of the frame high.");
            if (_faithAnswerer != null && _faithSlipTallest < FaithSlipLeast)
                Debug.LogWarning($"[DemoCapture] Faith: the answer's slip stood at most {_faithSlipTallest:P0} of the frame high, under {FaithSlipLeast:P0}.");
        }

        // Round 14 (V11): who speaks in the faith close was read from the slip's tail, not the figure. The one speaking is
        // rimmed in lantern light: past each piece's ink line (PaperDoll.InkRim) a warm band of RimWidth ink lines, in the
        // lanterns' glow (FolioPalette.Glow, lit as a lantern at night), that grows in over RimFrames as they start and
        // goes again as their slip comes down. Built for the close and taken down after it.
        private const float RimWidth = 1.1f;
        private const int RimFrames = 6;
        private const string RimName = "Lantern rim";

        private sealed class LanternRim
        {
            public readonly List<Transform> Shells = new List<Transform>();
            public readonly List<Vector3> Sizes = new List<Vector3>();
            public readonly List<Vector3> Centres = new List<Vector3>();
            public float On;
        }

        private readonly Dictionary<VillagerView, LanternRim> _rims = new Dictionary<VillagerView, LanternRim>();
        private readonly Dictionary<string, int> _rimFrames = new Dictionary<string, int>();
        private static readonly int RimGlowId = Shader.PropertyToID("_Glow");
        private static readonly int RimColourId = Shader.PropertyToID("_BaseColor");

        /// <summary>Rims the one of the two who is speaking now (the answer once it is up, else the question) and lets the other's go.</summary>
        private void LightTheSpeaker(VillagerView asker, VillagerView asked)
        {
            VillagerView speaker = null;
            if (FaithAnswerUp && (_faithAnswerer == asker || _faithAnswerer == asked)) speaker = _faithAnswerer;
            else if (asker != null && asker.Speaking) speaker = asker;
            else if (asked != null && asked.Speaking) speaker = asked;
            foreach (var v in new[] { asker, asked })
            {
                if (v == null) continue;
                var on = v == speaker;
                if (!_rims.TryGetValue(v, out var rim))
                {
                    if (!on) continue;
                    rim = BuildRim(v);
                    _rims[v] = rim;
                }
                rim.On = Mathf.Clamp01(rim.On + (on ? 1f : -1f) / RimFrames);
                PlaceRim(rim);
                if (on)
                {
                    _rimFrames.TryGetValue(v.name, out var n);
                    _rimFrames[v.name] = n + 1;
                }
            }
        }

        // The faith close's turn for the one speaking (SpeakerNudge): where it is, how fast it moves, where it is going, and
        // for whom it was worked out; and how hidden the answerer was at most, once the turn had settled.
        private float _faithNudge, _faithNudgeVel, _faithNudgeGoal;
        // Round 17 (V6): Tobin stayed 18% hidden with no turn within reach clearing them; the close may rise too (SpeakerNudge.Rises).
        private float _faithRise, _faithRiseVel, _faithRiseGoal;
        private VillagerView _faithNudgeFor;
        private float _faithAnswerHiddenMost;
        private int _faithAnswerHiddenFrames;
        private const float FaithNudgeSmooth = 0.25f;
        private readonly List<(SlipSide.Box box, float depth)> _bodyPieces = new List<(SlipSide.Box, float)>();
        private readonly List<SlipSide.Occluder> _bodyCover = new List<SlipSide.Occluder>();

        /// <summary>
        /// Whom the close turns for: the one rimmed now (as LightTheSpeaker picks: the answer's speaker once it is up, else
        /// whoever speaks), except that once the question has been read the one asked comes first, so the close turns for
        /// them before their slip goes up and holds still while it is read.
        /// </summary>
        private VillagerView FaithSpeaker(VillagerView asker, VillagerView asked)
        {
            if (FaithAnswerUp && (_faithAnswerer == asker || _faithAnswerer == asked)) return _faithAnswerer;
            if (asked != null && _faithAskedInClose && FaithQuestionRead && (_faithPending == asked || _faithAnswerer == asked)) return asked;
            if (asker != null && asker.Speaking) return asker;
            if (asked != null && asked.Speaking) return asked;
            return null;
        }

        /// <summary>
        /// Round 16 (V6, 1:08.4): Tobin, rimmed while answering, stood half behind another villager nearer the camera; the
        /// close's yaw was fixed before anyone spoke. When the rimmed speaker changes, the close works out (SpeakerNudge) the
        /// nearest turn, at most SpeakerNudge.MostDegrees from its own yaw, from which that speaker's body is at most
        /// SpeakerNudge.ClearMost hidden by the other villagers and their slip still hangs inside the frame, and eases there
        /// (a spring of FaithNudgeSmooth); with nobody speaking it holds where it is. Moves the camera while it searches (the
        /// caller places it again).
        /// </summary>
        private void FaithNudge(VillagerView asker, VillagerView asked, float yaw, float distance)
        {
            var speaker = FaithSpeaker(asker, asked);
            if (speaker != null && speaker != _faithNudgeFor)
            {
                _faithNudgeFor = speaker;
                var was = _faithNudgeGoal;
                var wasRise = _faithRiseGoal;
                var hiddenNow = 0f;
                (_faithNudgeGoal, _faithRiseGoal) = SpeakerNudge.ChooseRaised((off, rise) =>
                {
                    OrbitFaith(_faithAim, yaw + off, distance, rise);
                    var h = BodyHidden(speaker);
                    if (Mathf.Approximately(off, was) && Mathf.Approximately(rise, wasRise)) hiddenNow = h;
                    return h;
                }, (off, rise) =>
                {
                    OrbitFaith(_faithAim, yaw + off, distance, rise);
                    return FaithSlipsInFrame(asker, asked);
                }, was, wasRise);
                OrbitFaith(_faithAim, yaw + _faithNudgeGoal, distance, _faithRiseGoal);
                var after = BodyHidden(speaker);
                if (!Mathf.Approximately(_faithNudgeGoal, was) || !Mathf.Approximately(_faithRiseGoal, wasRise))
                    Debug.Log($"[DemoCapture] Faith: {speaker.name}, rimmed, stood {hiddenNow:P0} hidden by those nearer the camera; " +
                              $"the close turns {_faithNudgeGoal - was:+0;-0;0} degrees (to {yaw + _faithNudgeGoal:F0}) and rises to " +
                              $"{Mathf.Rad2Deg * Mathf.Atan(FaithCloseRise + _faithRiseGoal):F0} degrees down, where {after:P0} is hidden (frame {_frame}).");
                else if (hiddenNow > SpeakerNudge.ClearMost)
                    Debug.Log($"[DemoCapture] Faith: {speaker.name}, rimmed, stands {hiddenNow:P0} hidden and no turn within " +
                              $"{SpeakerNudge.MostDegrees:0} degrees or rise that keeps their slip in the frame does better (frame {_frame}).");
            }
            _faithNudge = Mathf.SmoothDamp(_faithNudge, _faithNudgeGoal, ref _faithNudgeVel, FaithNudgeSmooth, Mathf.Infinity, 1f / Fps);
            _faithRise = Mathf.SmoothDamp(_faithRise, _faithRiseGoal, ref _faithRiseVel, FaithNudgeSmooth, Mathf.Infinity, 1f / Fps);
        }

        /// <summary>
        /// Whether, from the camera as it stands, every slip of the two that is up hangs inside the frame (3% in), and the
        /// answer's too, read with nothing shown, while it is still to come.
        /// </summary>
        private bool FaithSlipsInFrame(VillagerView asker, VillagerView asked)
        {
            foreach (var v in new[] { asker, asked })
            {
                if (v == null) continue;
                if (v.Speaking)
                {
                    if (v.TrySlipCorners(_slipCorners) && !CornersInFrame(_slipCorners, 0.03f)) return false;
                }
                else if (v == asked && !FaithAnswerUp)
                {
                    var words = FaithStandIn(asked);
                    if (words != null && v.TryPreviewSlip(words, _slipCorners) && !CornersInFrame(_slipCorners, 0.03f)) return false;
                }
            }
            return true;
        }

        /// <summary>Once the turn for the answerer has settled, how hidden they are this frame (the close's log).</summary>
        private void NoteFaithAnswerHidden()
        {
            if (!FaithAnswerUp || _faithAnswerer == null || _faithNudgeFor != _faithAnswerer) return;
            if (Mathf.Abs(_faithNudge - _faithNudgeGoal) > 0.5f || Mathf.Abs(_faithRise - _faithRiseGoal) > 0.02f) return;
            _faithAnswerHiddenMost = Mathf.Max(_faithAnswerHiddenMost, BodyHidden(_faithAnswerer));
            _faithAnswerHiddenFrames++;
        }

        /// <summary>
        /// How much of a villager's body (its inked pieces: the body and the costume worth an ink line) stands behind another
        /// villager's nearer the camera, as the camera stands now: each piece's bounds as a rectangle in the view, against
        /// every other villager's pieces (SpeakerNudge.Hidden).
        /// </summary>
        private float BodyHidden(VillagerView who)
        {
            if (who == null || _cam == null || _faithDirector == null) return 0f;
            _bodyPieces.Clear();
            _bodyCover.Clear();
            foreach (var r in InkedPieces(who))
                if (PieceInView(r.bounds, out var box, out var near, out var middle)) _bodyPieces.Add((box, middle));
            foreach (var other in _faithDirector.Villagers)
            {
                if (other == null || other == who) continue;
                foreach (var r in InkedPieces(other))
                    if (PieceInView(r.bounds, out var box, out var near, out _)) _bodyCover.Add(new SlipSide.Occluder(box, near));
            }
            return SpeakerNudge.Hidden(_bodyPieces, _bodyCover);
        }

        private readonly List<Renderer> _inked = new List<Renderer>();

        /// <summary>A villager's pieces that carry an ink line (as BuildRim rims), shown now; not their slip, words or rim.</summary>
        private List<Renderer> InkedPieces(VillagerView v)
        {
            _inked.Clear();
            foreach (var f in v.GetComponentsInChildren<MeshFilter>(false))
            {
                if (f == null || f.name == PaperDoll.OutlineShellName || f.name == RimName) continue;
                if (f.GetComponentInParent<TMP_Text>(true) != null) continue;
                var inked = false;
                for (var i = 0; i < f.transform.childCount && !inked; i++) inked = f.transform.GetChild(i).name == PaperDoll.OutlineShellName;
                var r = inked ? f.GetComponent<Renderer>() : null;
                if (r != null && r.enabled) _inked.Add(r);
            }
            return new List<Renderer>(_inked);
        }

        /// <summary>
        /// A world box as a rectangle in the film camera's view (viewport units), with its nearest and middle depths from
        /// the eye. False if any of it is behind the camera.
        /// </summary>
        private bool PieceInView(Bounds b, out SlipSide.Box box, out float near, out float middle)
        {
            box = default;
            near = float.MaxValue;
            middle = 0f;
            float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
            for (var i = 0; i < 8; i++)
            {
                var corner = new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z);
                var p = _cam.WorldToViewportPoint(corner);
                if (p.z <= _cam.nearClipPlane) return false;
                x0 = Mathf.Min(x0, p.x); x1 = Mathf.Max(x1, p.x);
                y0 = Mathf.Min(y0, p.y); y1 = Mathf.Max(y1, p.y);
                near = Mathf.Min(near, p.z);
            }
            middle = _cam.WorldToViewportPoint(b.center).z;
            box = new SlipSide.Box(x0, y0, x1, y1);
            return true;
        }

        private LanternRim BuildRim(VillagerView v)
        {
            var rim = new LanternRim();
            var material = FolioMaterials.BackFaces;
            if (material == null) return rim;
            var block = new MaterialPropertyBlock();
            block.SetColor(RimColourId, FolioPalette.Glow);
            block.SetFloat(RimGlowId, 1f);
            foreach (var f in v.GetComponentsInChildren<MeshFilter>(true))
            {
                if (f == null || f.sharedMesh == null || f.name == PaperDoll.OutlineShellName || f.name == RimName) continue;
                if (f.GetComponentInParent<TMP_Text>(true) != null) continue; // the slip and its words
                // Only the pieces that carry an ink line (the body and the costume worth one): no rim round a thread or a rod.
                var inked = false;
                for (var i = 0; i < f.transform.childCount && !inked; i++) inked = f.transform.GetChild(i).name == PaperDoll.OutlineShellName;
                if (!inked) continue;
                var shell = new GameObject(RimName);
                shell.transform.SetParent(f.transform, false);
                shell.AddComponent<MeshFilter>().sharedMesh = f.sharedMesh;
                var r = shell.AddComponent<MeshRenderer>();
                r.sharedMaterial = material;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
                r.SetPropertyBlock(block);
                shell.SetActive(false);
                rim.Shells.Add(shell.transform);
                rim.Sizes.Add(Vector3.Scale(f.sharedMesh.bounds.size, f.transform.localScale));
                rim.Centres.Add(f.sharedMesh.bounds.center);
            }
            Debug.Log($"[DemoCapture] Faith: a lantern rim made for {v.name} round {rim.Shells.Count} pieces" +
                      $"{(rim.Shells.Count == 0 ? " (none carried an ink line, so it shows nothing)" : "")}.");
            return rim;
        }

        /// <summary>Grows each shell of the rim to its share of the band (none, hidden, at 0).</summary>
        private static void PlaceRim(LanternRim rim)
        {
            var e = rim.On * rim.On * (3f - 2f * rim.On);
            // From just past the ink line (a hidden band would fight it for depth) out to its whole width.
            var width = PaperDoll.InkLine * (1f + RimWidth * Mathf.Lerp(0.3f, 1f, e));
            for (var i = 0; i < rim.Shells.Count; i++)
            {
                var shell = rim.Shells[i];
                if (shell == null) continue;
                var show = rim.On > 0f;
                if (shell.gameObject.activeSelf != show) shell.gameObject.SetActive(show);
                if (!show) continue;
                var size = rim.Sizes[i];
                var grow = new Vector3(RimGrow(size.x, width), RimGrow(size.y, width), RimGrow(size.z, width));
                shell.localScale = grow;
                shell.localPosition = rim.Centres[i] - Vector3.Scale(rim.Centres[i], grow);
            }
        }

        private static float RimGrow(float size, float width) => size > 1e-4f ? 1f + 2f * width / size : 1f;

        /// <summary>Takes every lantern rim down after the close, and says whom it lit and for how long.</summary>
        private void PutOutRims()
        {
            foreach (var rim in _rims.Values)
                foreach (var shell in rim.Shells)
                    if (shell != null) UnityEngine.Object.Destroy(shell.gameObject);
            _rims.Clear();
            var lit = new List<string>();
            foreach (var kv in _rimFrames) lit.Add($"{kv.Key} for {kv.Value / (float)Fps:F1} s");
            if (lit.Count > 0) Debug.Log($"[DemoCapture] Faith: the one speaking was rimmed in lantern light ({string.Join(", ", lit)}).");
            else Debug.LogWarning("[DemoCapture] Faith: nobody was rimmed in lantern light in the close (nobody spoke in it).");
            _rimFrames.Clear();
        }

        /// <summary>
        /// The close's first frame: the one who asked says the question (its words as the village first heard them), the
        /// slip placed for this frame's camera at once. Anything still up is taken down by it (one voice at a time).
        /// </summary>
        private void FaithAskInClose(VillagerView asker)
        {
            _faithAskedInClose = true;
            _faithAskedInCloseAt = Time.time;
            if (asker == null || _faithQuestionText == null) return;
            if (asker.Speaking) WorldsmithApp.HushVillager(asker);
            asker.Speak(_faithQuestionText);
            asker.PlaceSlipNow();
            Debug.Log($"[DemoCapture] Faith: {asker.name} asks \"{_faithQuestionText}\" on the close's first frame ({_frame}).");
        }

        /// <summary>
        /// Whether, from the faith close's place at this yaw and distance, the question's slip on the asker and the
        /// answer's on the one asked (<paramref name="answerWords"/>, or a stand-in) would both hang inside the frame, 3% in
        /// from each edge (read with nothing shown: TryPreviewSlip). Moves the camera (the caller's shot places it again).
        /// </summary>
        private bool FaithSlipsFit(VillagerView asker, VillagerView asked, Vector3 aim, float yaw, float distance, string answerWords)
        {
            OrbitFaith(aim, yaw, distance);
            if (_faithQuestionText == null || !asker.TryPreviewSlip(_faithQuestionText, _slipCorners) || !CornersInFrame(_slipCorners, 0.03f))
                return false;
            return answerWords == null || (asked.TryPreviewSlip(answerWords, _slipCorners) && CornersInFrame(_slipCorners, 0.03f));
        }

        /// <summary>Between the two heads, a little above them, where the faith close aims.</summary>
        private Vector3 FaithAim(VillagerView a, VillagerView b) =>
            Vector3.Lerp(Head(a.transform), Head(b.transform), 0.5f) + _anchor.up * 0.012f;

        private Vector3 FaithPlace(Vector3 aim, float yaw, float distance) =>
            aim + Quaternion.AngleAxis(yaw, _anchor.up) * -_anchor.forward * distance + _anchor.up * (distance * FaithCloseRise);

        /// <summary>The faith close's camera: on the line from the aim at this yaw, so drawing back moves along its sight.</summary>
        private void OrbitFaith(Vector3 aim, float yaw, float distance, float rise = 0f) =>
            OrbitAt(aim, yaw, distance, distance * (FaithCloseRise + rise));

        /// <summary>
        /// How far out the faith close stands at this yaw: FaithCloseDistance, drawn back as far as both of them, feet to
        /// FaithSlipRoom over the head, need to sit inside the frame with 12% to spare; at most FaithCloseFarthest.
        /// Moves the camera (the caller's shot places it again).
        /// </summary>
        private float FaithDistance(VillagerView a, VillagerView b, Vector3 aim, float yaw)
        {
            OrbitFaith(aim, yaw, FaithCloseDistance);
            _pullPoints.Clear();
            foreach (var v in new[] { a, b })
            {
                _pullPoints.Add(v.transform.position);
                _pullPoints.Add(v.HeadTop);
                _pullPoints.Add(v.HeadTop + _anchor.up * FaithSlipRoom);
            }
            var pull = PullNeeded(_pullPoints, 0.12f);
            // PullNeeded measures along the line of sight; the orbit's distance is the horizontal part of it.
            var along = Mathf.Sqrt(1f + FaithCloseRise * FaithCloseRise);
            return Mathf.Min(FaithCloseFarthest, FaithCloseDistance + pull / along);
        }

        /// <summary>
        /// Eases the faith close's draw-back (_faithPull, horizontal metres) toward what the answer's slip (and the question's,
        /// while it is up) need to sit inside the frame with 5% to spare, measured from the shot's own place; out quickly, in
        /// slowly, and never back in while the answer is up.
        /// </summary>
        private void FaithPull(VillagerView asker, VillagerView asked)
        {
            var goal = 0f;
            _pullPoints.Clear();
            foreach (var v in new[] { asker, asked })
            {
                if (v == null || !v.Speaking || !v.TrySlipCorners(_slipCorners)) continue;
                _pullPoints.AddRange(_slipCorners);
                _pullPoints.Add(v.HeadTop);
            }
            // The answer about to be given: where its slip will hang (HoldFaithAnswer reads it every frame it waits).
            if (_faithPreviewed && _faithPreviewOn != null && !FaithAnswerUp)
            {
                for (var i = 0; i < 4; i++) _pullPoints.Add(_faithPreviewOn.transform.position + _faithSlipFrom[i]);
                _pullPoints.Add(_faithPreviewOn.HeadTop);
            }
            if (_pullPoints.Count > 0)
                goal = Mathf.Min(FaithPullMax, PullNeeded(_pullPoints, 0.05f) * 1.15f / Mathf.Sqrt(1f + FaithCloseRise * FaithCloseRise));
            if (FaithAnswerUp) goal = Mathf.Max(goal, _faithPull);
            _faithPullGoal = goal;
            _keptPullGoal = goal;
            _faithPull = Mathf.SmoothDamp(_faithPull, goal, ref _faithPullVel, goal > _faithPull ? GazePullOutSeconds : GazePullInSeconds,
                                          Mathf.Infinity, 1f / Fps);
            _faithPullMost = Mathf.Max(_faithPullMost, _faithPull);
            _keptPull = _faithPull;
            _keptPullMost = FaithPullMax;
        }

        private static string SpokenWords(VillagerView v)
        {
            foreach (var t in v.GetComponentsInChildren<TMP_Text>(true))
                if (t != null && t.name == "Caption") return t.text;
            return null;
        }

        /// <summary>
        /// Counts this frame against the rainbow gate when the arc is whole and a slip is up: the share of the arc's points
        /// on screen that lie under a slip, and the share of each landmark's outline (the volcano's tiers, the building the
        /// line names) that does.
        /// </summary>
        private void NoteRainbowCover()
        {
            var arc = Arc();
            if (arc == null || RainbowInking()) return;
            _slipRects.Clear();
            foreach (var v in VillagerView.Live)
            {
                if (v == null || !v.Speaking || !v.TrySlipCorners(_slipCorners)) continue;
                _landmarkPoints.Clear();
                _landmarkPoints.AddRange(_slipCorners);
                if (ViewRect(_landmarkPoints, out var slip)) _slipRects.Add(slip);
            }
            if (_slipRects.Count == 0) return;

            // The arc: its strips' own vertices, a few dozen of each, where the camera sees them.
            int seen = 0, under = 0;
            foreach (var mf in arc.GetComponentsInChildren<MeshFilter>())
            {
                var r = mf.GetComponent<Renderer>();
                if (mf.sharedMesh == null || r == null || !r.enabled) continue;
                _arcVertices.Clear();
                mf.sharedMesh.GetVertices(_arcVertices);
                var step = Mathf.Max(1, _arcVertices.Count / 48);
                var toWorld = mf.transform.localToWorldMatrix;
                for (var i = 0; i < _arcVertices.Count; i += step)
                {
                    var p = _cam.WorldToViewportPoint(toWorld.MultiplyPoint3x4(_arcVertices[i]));
                    if (p.z <= _cam.nearClipPlane || p.x < 0f || p.x > 1f || p.y < 0f || p.y > 1f) continue;
                    seen++;
                    foreach (var rect in _slipRects)
                        if (rect.Contains(new Vector2(p.x, p.y))) { under++; break; }
                }
            }
            if (seen >= 8)
            {
                _arcFrames++;
                var share = under / (float)seen;
                _arcWorst = Mathf.Max(_arcWorst, share);
                if (share > RainbowCoverShare) _arcCovered++;
            }

            // The landmarks.
            var island = _app.director != null ? _app.director.island : null;
            if (island == null) return;
            var worst = 0f;
            string worstName = null;
            _landmarkPoints.Clear();
            foreach (var r in island.GetComponentsInChildren<Renderer>())
                if (r != null && r.enabled && r.name.StartsWith("Volcano", StringComparison.Ordinal)) AddCorners(r.bounds, _landmarkPoints);
            if (LandmarkUnder(_landmarkPoints, out var volcano) && volcano > worst) { worst = volcano; worstName = "the volcano"; }
            var named = _app.director.Simulation != null ? _app.director.Simulation.RainbowPlace : null;
            var place = named != null ? island.FindStructure(named.id) : null;
            if (place != null)
            {
                _landmarkPoints.Clear();
                foreach (var r in place.GetComponentsInChildren<Renderer>())
                    if (r != null && r.enabled && r.bounds.size.sqrMagnitude > 1e-10f) AddCorners(r.bounds, _landmarkPoints);
                if (LandmarkUnder(_landmarkPoints, out var building) && building > worst) { worst = building; worstName = $"the {named.kind}"; }
            }
            if (worst > _landmarkWorst) { _landmarkWorst = worst; _landmarkWorstName = worstName; }
            if (worst > LandmarkCoverShare) _landmarkCovered++;
        }

        /// <summary>The share of a landmark's outline on screen (the points' rectangle) under this frame's slips.</summary>
        private bool LandmarkUnder(List<Vector3> points, out float share)
        {
            share = 0f;
            if (points.Count == 0 || !ViewRect(points, out var at)) return false;
            var area = at.width * at.height;
            if (area <= 1e-6f || at.xMax < 0f || at.xMin > 1f || at.yMax < 0f || at.yMin > 1f) return false;
            var under = 0f;
            foreach (var rect in _slipRects) under += OverlapArea(rect, at);
            share = Mathf.Min(1f, under / area);
            return true;
        }

        /// <summary>Logs the rainbow gate and fails the film if the slips sat on the arc or a landmark too long.</summary>
        private void LogRainbowCover()
        {
            if (_arcFrames == 0)
            {
                Debug.Log("[DemoCapture] Rainbow cover: no frame had a whole arc and a slip on screen together.");
                return;
            }
            Debug.Log($"[DemoCapture] Rainbow cover: over {_arcFrames} frames with the arc whole and a slip up, the slips covered more than " +
                      $"{RainbowCoverShare:P0} of the arc on {_arcCovered} (at worst {_arcWorst:P0}), and more than {LandmarkCoverShare:P0} of a " +
                      $"landmark on {_landmarkCovered} (at worst {_landmarkWorst:P0}{(_landmarkWorstName != null ? " of " + _landmarkWorstName : "")}).");
            if (_arcCovered > RainbowCoverFrames)
                _subjectFailures.Add($"rainbow: a speech slip covered more than {RainbowCoverShare:P0} of the arc on {_arcCovered} frames (at worst {_arcWorst:P0})");
            if (_landmarkCovered > LandmarkCoverFrames)
                _subjectFailures.Add($"rainbow: a speech slip covered {_landmarkWorstName ?? "a landmark"} on {_landmarkCovered} frames (at worst {_landmarkWorst:P0})");
        }

        // ---- the shrine: seen as it rises -------------------------------------------------------------------

        /// <summary>How long the sun shot holds the newly risen shrine in frame and clear of speech slips, at least.</summary>
        private const float ShrineHoldSeconds = 1f;
        /// <summary>How far the sun shot's aim leans from the island's middle toward the shrine (the rainbow stays in).</summary>
        private const float ShrineAimPull = 0.35f;

        /// <summary>The shrine the sun's tenet raised ("Shrine (Sun)"), else the newest shrine on the island, or null.</summary>
        private static Transform NewestShrine(Transform island)
        {
            Transform newest = null;
            foreach (var t in island.GetComponentsInChildren<Transform>())
            {
                if (t == null || !t.name.StartsWith("Shrine (", StringComparison.Ordinal)) continue;
                if (t.name == "Shrine (Sun)") return t;
                newest = t; // children come in the order they were added: the last is the newest
            }
            return newest;
        }

        private readonly List<Vector3> _shrineCorners = new List<Vector3>();

        /// <summary>
        /// Whether the shrine is on screen this frame: all of it inside the frame (TextSafe in from the edges), standing
        /// (past half its height as it pops up), big enough to read (ShrineLeastHeight of the frame high), in plain sight
        /// (ShrineSeen), and no speech slip (its words, with the paper round them) lying over more than a sliver of it.
        /// Why the last frame that failed failed is kept in _shrineWhy for the log.
        /// </summary>
        private bool ShrineClear(Transform shrine)
        {
            if (shrine == null || !shrine.gameObject.activeInHierarchy || shrine.localScale.y < 0.5f) return Miss("not standing yet");
            _shrineCorners.Clear();
            var have = false;
            var box = default(Bounds);
            foreach (var r in shrine.GetComponentsInChildren<Renderer>())
            {
                if (r == null || !r.enabled || r.bounds.size.sqrMagnitude <= 1e-10f) continue;
                AddCorners(r.bounds, _shrineCorners);
                if (have) box.Encapsulate(r.bounds); else { box = r.bounds; have = true; }
            }
            if (!have) return Miss("nothing drawn");
            if (!ViewRect(_shrineCorners, out var at) || !Inside(at, TextSafe)) return Miss("not all in frame");
            var area = at.width * at.height;
            if (area <= 0f) return Miss("not in frame");
            if (at.height < ShrineLeastHeight) return Miss($"{at.height:P1} of the frame high");
            if (!ShrineSeen(shrine, box)) return Miss("behind something");
            var villagers = _app.director != null ? _app.director.Villagers : null;
            if (villagers == null) return true;
            foreach (var v in villagers)
            {
                if (v == null || !v.Speaking) continue;
                foreach (var t in v.GetComponentsInChildren<TMP_Text>())
                {
                    if (t == null || t.name != "Caption" || !Showing(t)) continue;
                    var tr = t.GetComponent<Renderer>();
                    if (tr == null || !tr.enabled || !ScreenRect(t, out var words)) continue;
                    if (OverlapArea(Grow(words, 0.015f), at) > 0.1f * area) return Miss($"under {v.name}'s slip");
                }
            }
            return true;
        }

        /// <summary>The least height of the frame the shrine must fill to count as seen (round 7's was a few pixels).</summary>
        private const float ShrineLeastHeight = 0.04f;
        /// <summary>Of the points ShrineSeen sights, how many must be in plain sight.</summary>
        private const int ShrineSightsNeeded = 3;
        private string _shrineWhy;
        private static readonly RaycastHit[] ShrineHits = new RaycastHit[32];

        private bool Miss(string why)
        {
            _shrineWhy = why;
            return false;
        }

        /// <summary>
        /// Whether the camera sees the shrine itself and not something in front of it: sight lines from the camera to its
        /// middle and to four points around it (most of the way to its edges, across and up as the camera sees them) are
        /// cast against the island's real geometry (EnsureSightColliders), the villagers and the buildings, and at least
        /// ShrineSightsNeeded of them must reach it. The ground's own pick box (the island's whole height) is passed over,
        /// as is anything of the shrine's.
        /// </summary>
        private bool ShrineSeen(Transform shrine, Bounds box)
        {
            EnsureSightColliders();
            var from = _cam.transform.position;
            var right = _cam.transform.right;
            var up = _cam.transform.up;
            var across = 0.6f * Vector3.Dot(box.extents, new Vector3(Mathf.Abs(right.x), Mathf.Abs(right.y), Mathf.Abs(right.z)));
            var high = 0.6f * Vector3.Dot(box.extents, new Vector3(Mathf.Abs(up.x), Mathf.Abs(up.y), Mathf.Abs(up.z)));
            var seen = 0;
            for (var k = 0; k < 5; k++)
            {
                var to = box.center;
                if (k == 1) to += right * across;
                else if (k == 2) to -= right * across;
                else if (k == 3) to += up * high;
                else if (k == 4) to -= up * high;
                if (SightTo(from, to, shrine)) seen++;
                if (seen >= ShrineSightsNeeded) return true;
                if (seen + (4 - k) < ShrineSightsNeeded) return false;
            }
            return seen >= ShrineSightsNeeded;
        }

        private static bool SightTo(Vector3 from, Vector3 to, Transform target)
        {
            var d = to - from;
            var length = d.magnitude - 0.004f;
            if (length <= 0f) return true;
            var n = Physics.RaycastNonAlloc(from, d / d.magnitude, ShrineHits, length, ~0, QueryTriggerInteraction.Collide);
            for (var i = 0; i < n; i++)
            {
                var t = ShrineHits[i].transform;
                if (t == null || t.IsChildOf(target)) continue;
                var pick = ShrineHits[i].collider.GetComponent<HandTargetable>();
                if (pick != null && pick.kind == TargetKind.Ground) continue;
                return false;
            }
            return true;
        }

        /// <summary>The middle of what is drawn of the shrine (its renderers' bounds), or its foot if nothing is.</summary>
        private static Vector3 ShrineCentre(Transform shrine)
        {
            var have = false;
            var box = default(Bounds);
            foreach (var r in shrine.GetComponentsInChildren<Renderer>())
            {
                if (r == null || !r.enabled || r.bounds.size.sqrMagnitude <= 1e-10f) continue;
                if (have) box.Encapsulate(r.bounds); else { box = r.bounds; have = true; }
            }
            return have ? box.center : shrine.position;
        }

        // The push-in on the shrine after the rainbow line: how long, and from how far to how far. Deeper and a little longer
        // than round 12's 0.3 to 0.2 m in 1.2 s, which read as a nudge: from where the island stands round it to the shrine
        // filling the frame's middle.
        private const float ShrinePushSeconds = 1.6f, ShrinePushFrom = 0.4f, ShrinePushTo = 0.16f;
        /// <summary>Frames before the cut the shrine push-in has come to rest by.</summary>
        private const int ShrineSettleFrames = 3;

        /// <summary>
        /// The shrine push-in's ease over a shot of <paramref name="frames"/> frames: smootherstep (no jolt in speed or in its
        /// change at either end), done ShrineSettleFrames before the last frame and held there, so over the last six frames the
        /// camera moves at under a twentieth of its top speed.
        /// </summary>
        private static float ShrineEase(float t, int frames)
        {
            var settle = frames > ShrineSettleFrames + 1 ? 1f - ShrineSettleFrames / (float)(frames - 1) : 1f;
            var u = Mathf.Clamp01(t / settle);
            return u * u * u * (u * (u * 6f - 15f) + 10f);
        }

        /// <summary>
        /// The side to push in on the shrine from: of yaws around the one given (the rainbow shot's), the first whose start
        /// and end of the push-in both see the shrine in plain sight; the one given if none does.
        /// </summary>
        private float ShrineSide(Transform shrine, Vector3 at, float near)
        {
            EnsureSightColliders();
            foreach (var turn in new[] { 0f, 20f, -20f, 40f, -40f, 60f, -60f, 90f, -90f, 120f, -120f, 150f, -150f, 180f })
            {
                var yaw = near + turn;
                var clear = true;
                foreach (var (distance, height) in new[] { (ShrinePushFrom, 0.1f), (ShrinePushTo, 0.07f) })
                {
                    var dir = Quaternion.AngleAxis(yaw, _anchor.up) * -_anchor.forward;
                    var from = at + dir * distance + _anchor.up * height;
                    if (!SightTo(from, at, shrine)) { clear = false; break; }
                }
                if (clear) return yaw;
            }
            Debug.LogWarning("[DemoCapture] Shrine: no side gives the push-in a clear view; pushing in from the rainbow shot's side.");
            return near;
        }

        // ---- the stretch: where the ghost hands pull apart ------------------------------------------------------

        /// <summary>A framing for the stretch: where it aims, from which side (yaw, as OrbitAt), how far out and how high.</summary>
        private struct StretchFraming
        {
            public Vector3 Aim;
            public float Yaw, Distance, Height;

            /// <summary>Degrees the camera looks down on the aim from above the paper.</summary>
            public float Elevation => Mathf.Atan2(Height, Mathf.Max(1e-4f, Distance)) * Mathf.Rad2Deg;
        }

        // The stretch's framings, every one tried: over the reader's side of the open left page (aim across and away on the
        // atlas, degrees above the paper, metres from the aim, yaw), never steeper than StretchMostElevation and near
        // enough that the hands stand StretchLeastHands of the frame high. Round 12 took the first framing with a clear
        // spot, 74 degrees down from a metre off: the island was a flat map and the hands 3% of the frame, cream on cream.
        // Round 11's framing (low, from the night shot's side) is kept after them.
        private static readonly (float across, float away, float elevation, float range, float yaw)[] StretchHigh = StretchHighFramings();

        private static (float, float, float, float, float)[] StretchHighFramings()
        {
            var list = new List<(float, float, float, float, float)>();
            foreach (var elevation in new[] { 55f, 51f, 47f })
                foreach (var range in new[] { 0.64f, 0.74f, 0.86f })
                    foreach (var yaw in new[] { 0f, -12f, 12f })
                        list.Add((-0.14f, -0.02f, elevation, range, yaw));
            // Aimed nearer the spine and from further out, so the island on the right page fits whole beside the hands
            // (round 9's stretch, aimed over the left page, ran the island off the right edge for the whole shot).
            foreach (var across in new[] { -0.05f, 0.03f })
                foreach (var elevation in new[] { 55f, 51f, 47f })
                    foreach (var range in new[] { 0.74f, 0.86f, 0.98f })
                        foreach (var yaw in new[] { 0f, -12f, 12f })
                            list.Add((across, -0.02f, elevation, range, yaw));
            return list.ToArray();
        }

        /// <summary>The steepest the stretch may be filmed, degrees above the paper (round 12: 74, a god's-eye map).</summary>
        private const float StretchMostElevation = 55f;
        /// <summary>The least height of the two hands' outline on screen, a share of the frame: a gesture that reads.</summary>
        private const float StretchLeastHands = 0.09f;
        /// <summary>The least share of the island's top-sheet outline inside the frame for the stretch to hold the island whole.</summary>
        private const float StretchIslandWhole = 0.92f;
        // Costs: per degree of elevation over 45, per share of the frame the hands fall short of 14%, and per share of the
        // island's outline outside the frame (it is what the stretch acts on: it stays in the shot).
        private const float StretchElevationCost = 0.02f, StretchSmallHandsCost = 1f, StretchIslandOutCost = 0.5f;
        private const float StretchAimAcross = -0.05f, StretchAimAway = 0.01f;
        private const float StretchYaw = 24f, StretchDistance = 0.6f, StretchHeight = 0.38f;
        // How much further back (a share of the shot's distance and height) round 11's framing may stand, tried in turn.
        private static readonly float[] StretchWiders = { 0f, 0.12f, 0.24f, 0.36f };
        // Night: where its camera ends up, easing out of the stretch's framing (both pages and the island, the left page's
        // words inside the frame).
        private const float NightSeconds = 5f, NightYaw = -2f, NightDistance = 0.84f;
        private Vector3 NightAim => OnBook(-0.02f, 0.03f, -0.01f);
        // Heights above the paper the stretch may be held at (the hands' pinch is GhostHand.StretchLift above it): low, so
        // the hands are seen against the page under them.
        private static readonly float[] StretchHeights = { 0f, 0.015f, 0.03f };
        // The least share of the hands' outline that must lie over the open pages as the camera sees it.
        private const float StretchOverPaper = 0.9f;
        // What covering each costs, per unit of the frame's area: words are never to be covered (a hard cost of their own),
        // a standing rainbow a little, the island least (the hands act on it: over or beside it is where they belong).
        private const float StretchRainbowWeight = 0.5f, StretchIslandWeight = 0.1f;
        // Per metre between the pinch and the island's top: between two clear spots, the one nearer the island.
        private const float StretchNearIsland = 0.03f;

        /// <summary>
        /// Where the ghost hands' stretch goes, and the framing it is filmed in (<paramref name="framing"/>, from
        /// StretchFramings in turn): the point over the open pages, at one of StretchHeights, from which both hands' whole
        /// reach (pinched together, then pulled GhostHand.StretchHalf apart each side, each hand standing up and out from its
        /// pinch at GhostHand.StretchScale) stays inside the frame, lies over the pages as the camera sees it
        /// (StretchOverPaper of its outline: round 6 put the hands in the void past the far edge), covers no words at all,
        /// and as little as it can of a standing rainbow and the island, nearest the island among equals. The words are
        /// every text on show that the stretch and night shots' own plan keeps up (StretchWords: round 11 counted the hint
        /// and the name the plan then kept down, found no clear spot and stood the hands over "Day 1"). A framing whose plan
        /// would keep the seed sentence or the world's name down is passed over. Open paper means paper: the island's
        /// footprint, as the camera sees it, is not (OverPaper), and no part of the hands' reach may go into the island, a
        /// building or below the paper (IntoThings): round 7 stood them over the village and into a roof. Round 5 put them
        /// on the seed sentence; round 8 on its last words (cost 0.207).
        /// </summary>
        private Vector3 StretchSpot(out StretchFraming framing)
        {
            var up = _anchor.up;
            var island = _app.director != null ? _app.director.island : null;
            var islandTop = island != null ? island.transform.TransformPoint(Vector3.up * island.TopY) : OnBook(0.18f, 0.02f, 0f);
            var reachOver = GhostHand.StretchHalf + 0.17f * GhostHand.StretchScale; // the hands' span either side of the pinch

            var book = _app.book.transform;
            var best = book.TransformPoint(new Vector3(-0.12f, BookPageTop, -0.05f));
            var bestCost = float.MaxValue;
            var bestWords = float.MaxValue;
            var bestSubjects = false;
            var bestIndex = -1;
            var bestBig = false;
            var bestTall = 0f;
            framing = default;
            var handPoints = new List<Vector3>();
            var steep = 0;
            var tried = 0;
            var words = new List<Rect>();
            var others = new List<(Rect rect, float weight)>();
            var corners = new List<Vector3>();
            var offPaper = 0;
            var intoThings = 0;
            var subjectsDown = 0;
            var wordCount = 0;
            var bestWhole = false;
            var bestIslandIn = 0f;
            var bestOnIsland = false;
            var onIslandSpots = 0;
            var notWhole = 0;
            var islandMiddle = island != null ? island.transform.position : islandTop;
            var lifts = new float[StretchHeights.Length + 1];
            var planned = new List<TMP_Text>();
            StretchSolids(island);
            // Round 10 put the hands on the seed sentence (cost 0.0161, "no words covered"): the sun and rainbow shots' plans
            // had kept the page text down, and it was still down here, so the hands were placed as if the page had no words,
            // and then the stretch shot's own plan showed it again under them. The words the stretch must keep clear of are
            // the ones its own shot will show: every label the last plan kept down comes back first, and each framing's own
            // plan is tried (and undone) before its words are taken.
            BringBackLabels();
            var index = 0;
            foreach (var candidate in StretchFramings())
            {
                index++;
                if (candidate.Elevation > StretchMostElevation + 0.01f) { steep++; continue; }
                // Whether the framing holds the whole island (what the stretch acts on): a framing that doesn't can't beat a
                // best that does and has everything else, so it isn't tried further.
                StretchHold(candidate)(0f);
                Follow();
                var islandIn = IslandInFrame();
                var whole = islandIn >= StretchIslandWhole;
                if (!whole) notWhole++;
                if (!whole && bestWhole && bestSubjects && bestBig) continue;
                // The labels this framing's plan would keep down, as PlanLabels will decide them for the shot.
                planned.Clear();
                KeepDownFor(StretchPlan(candidate), planned);
                BringBackLabels();
                var subjects = true;
                foreach (var t in planned) if (FitSubject(t)) subjects = false;
                if (!subjects) subjectsDown++;

                StretchHold(candidate)(0f);
                Follow();
                var cam = _cam.transform.position;
                StretchWords(planned, words);
                others.Clear();
                // The framing's own costs: how steep it looks down, and how much of the island it leaves out of the frame.
                var framingCost = StretchElevationCost * Mathf.Max(0f, candidate.Elevation - 45f);
                if (island != null)
                {
                    corners.Clear();
                    var half = island.islandSize * 0.5f;
                    for (var k = 0; k < 8; k++)
                        corners.Add(island.transform.TransformPoint(new Vector3(k % 2 == 0 ? -half : half, (k / 4) == 0 ? 0f : island.TopY + 0.04f, (k / 2) % 2 == 0 ? -half : half)));
                    if (ViewRect(corners, out var ir))
                    {
                        others.Add((ir, StretchIslandWeight));
                        var area = Mathf.Max(1e-6f, ir.width * ir.height);
                        framingCost += StretchIslandOutCost * (1f - OverlapArea(ir, new Rect(0f, 0f, 1f, 1f)) / area);
                    }
                    else framingCost += StretchIslandOutCost;
                }
                var arc = _app.weather != null ? _app.weather.Rainbow : null;
                if (arc != null)
                    foreach (var r in arc.GetComponentsInChildren<Renderer>())
                    {
                        if (!r.enabled) continue;
                        corners.Clear();
                        AddCorners(r.bounds, corners);
                        if (ViewRect(corners, out var ar)) others.Add((ar, StretchRainbowWeight));
                    }

                var halfW = _app.book.pageWidth - 0.02f;
                var halfD = _app.book.pageDepth * 0.5f - 0.02f;
                for (var across = -halfW; across <= halfW + 1e-4f; across += 0.02f)
                    for (var away = -halfD; away <= halfD + 1e-4f; away += 0.02f)
                    {
                        // The heights tried: low over the paper (StretchHeights), and, over the island, just high enough that
                        // the pinch (the hands' lowest point) clears the roofs and the landmarks it spans (StretchVillageLift).
                        var paperAt = book.TransformPoint(new Vector3(across, BookPageTop, away));
                        var count = 0;
                        foreach (var h in StretchHeights) lifts[count++] = h;
                        if (island != null && StretchVillageLift(island, paperAt, reachOver, out var villageLift)) lifts[count++] = villageLift;
                        for (var li = 0; li < count; li++)
                        {
                            var lift = lifts[li];
                            var at = paperAt + up * lift;
                            var pinch = at + up * GhostHand.StretchLift;
                            // Over the island, the pinch (the hands' lowest point) stays 2.5 cm over the roofs it spans.
                            if (island != null)
                            {
                                var local = island.transform.InverseTransformPoint(pinch);
                                var span = island.islandSize * 0.5f + reachOver;
                                if (Mathf.Abs(local.x) < span && Mathf.Abs(local.z) < span)
                                {
                                    var roofs = island.transform.TransformPoint(new Vector3(local.x, island.RoofTopNear(local, reachOver), local.z));
                                    if (Vector3.Dot(pinch - roofs, up) < 0.025f) continue;
                                }
                            }
                            if (!StretchReach(at, cam, up, corners) || !ViewRect(corners, out var reach)) continue;
                            if (reach.xMin < 0.04f || reach.xMax > 0.96f || reach.yMin < 0.04f || reach.yMax > 0.96f) continue;
                            if (IntoThings(corners)) { intoThings++; continue; }
                            if (OverPaper(corners) < StretchOverPaper) { offPaper++; continue; }
                            tried++;
                            // The hands' own outline (no safety margin) on screen: how tall the gesture reads.
                            var tall = StretchReach(at, cam, up, handPoints, margin: false) && ViewRect(handPoints, out var hands) ? hands.height : 0f;
                            var big = tall >= StretchLeastHands;
                            var covered = 0f;
                            foreach (var rect in words) covered += OverlapArea(reach, rect);
                            var cost = covered > 0f ? 1f + 10f * covered : 0f;
                            foreach (var (rect, weight) in others) cost += weight * OverlapArea(reach, rect);
                            cost += StretchNearIsland * Vector3.Distance(pinch, islandTop);
                            cost += framingCost + StretchSmallHandsCost * Mathf.Max(0f, 0.14f - tall);
                            // Over the island: the hands act on it (round 15 pulled them apart on the empty left page, 25 cm
                            // from the island, a diagram beside the world).
                            var onIsland = island != null && StretchOnIsland(pinch, cam, up, islandMiddle, islandTop);
                            if (onIsland) onIslandSpots++;
                            // A framing that keeps the subjects up beats any that doesn't; then hands big enough to read beat
                            // hands that aren't (both fail the film otherwise); then a framing that holds the whole island beats
                            // one that crops it; then hands over the island beat hands beside it; then the cheaper spot.
                            if ((subjects && !bestSubjects)
                                || (subjects == bestSubjects && ((big && !bestBig)
                                    || (big == bestBig && ((whole && !bestWhole)
                                        || (whole == bestWhole && ((onIsland && !bestOnIsland)
                                            || (onIsland == bestOnIsland && cost < bestCost))))))))
                            {
                                bestCost = cost; bestWords = covered; bestSubjects = subjects; best = at; bestBig = big; bestTall = tall;
                                bestWhole = whole; bestIslandIn = islandIn; bestOnIsland = onIsland;
                                framing = candidate; bestIndex = index; wordCount = words.Count;
                            }
                        }
                    }
            }
            if (bestIndex < 0) framing = StretchFallback();
            // The shot is framed afresh by its own first frame; leave the camera where the chosen framing put it meanwhile.
            StretchHold(framing)(0f);
            var aim = _anchor.InverseTransformPoint(framing.Aim);
            Debug.Log($"[DemoCapture] Stretch hands at {(_anchor.InverseTransformPoint(best)).ToString("F2")} in the atlas's frame, " +
                      $"framing {bestIndex} (aim {aim.ToString("F2")}, yaw {framing.Yaw:F0}, {framing.Distance:F2} m out, {framing.Height:F2} m up, " +
                      $"{framing.Elevation:F0} degrees down; {steep} steeper than {StretchMostElevation:F0} passed over), hands {bestTall:P0} of the frame high " +
                      $"({(bestBig ? "big enough" : $"under {StretchLeastHands:P0}")}), " +
                      $"the island {bestIslandIn:P0} in the frame{(bestWhole ? "" : $", under {StretchIslandWhole:P0}")} ({notWhole} framings cropped it), " +
                      $"{(bestOnIsland ? "over the island" : $"not over the island ({onIslandSpots} spots over it found)")}, " +
                      $"clear of {wordCount} texts ({tried} spots over the paper and clear of the edge tried, {offPaper} off the paper or over the island, " +
                      $"{intoThings} into the island, a building or the paper, {subjectsDown} framings that would keep the seed sentence or the name down, cost {bestCost:F4}, " +
                      $"{(bestWords > 0f ? $"covering {bestWords:F4} of the frame's words" : "no words covered")}).");
            return best;
        }

        /// <summary>The stretch's framings in the order StretchSpot tries them: StretchHigh, then round 11's, further back in turn.</summary>
        private IEnumerable<StretchFraming> StretchFramings()
        {
            foreach (var (across, away, elevation, range, yaw) in StretchHigh)
                yield return new StretchFraming
                {
                    Aim = OnBook(across, 0.03f, away),
                    Yaw = yaw,
                    Distance = range * Mathf.Cos(elevation * Mathf.Deg2Rad),
                    Height = range * Mathf.Sin(elevation * Mathf.Deg2Rad),
                };
            // Aimed at the island itself (a little toward the spine), for the hands held over the village (StretchOnIsland).
            var island = _app.director != null ? _app.director.island : null;
            if (island != null && island.gameObject.activeInHierarchy)
            {
                var middle = island.transform.position - _anchor.position;
                var across = Vector3.Dot(middle, _anchor.right) - 0.04f;
                var away = Vector3.Dot(middle, _anchor.forward);
                foreach (var elevation in new[] { 55f, 49f })
                    foreach (var range in new[] { 0.76f, 0.88f })
                        foreach (var yaw in new[] { 0f, -12f })
                            yield return new StretchFraming
                            {
                                Aim = OnBook(across, 0.03f, away),
                                Yaw = yaw,
                                Distance = range * Mathf.Cos(elevation * Mathf.Deg2Rad),
                                Height = range * Mathf.Sin(elevation * Mathf.Deg2Rad),
                            };
            }
            foreach (var wider in StretchWiders)
                yield return new StretchFraming
                {
                    Aim = OnBook(StretchAimAcross, 0.03f, StretchAimAway),
                    Yaw = StretchYaw,
                    Distance = StretchDistance * (1f + wider),
                    Height = StretchHeight * (1f + wider),
                };
        }

        private StretchFraming StretchFallback()
        {
            foreach (var f in StretchFramings()) return f;
            return default;
        }

        // Over the island: the pinch within StretchOnIslandReach of the island's middle (across the paper), the island's
        // middle between the two hands on screen as they stand pulled apart. Held over the village, the pinch clears the
        // highest roof or landmark its reach spans by StretchVillageClear (the hands' own width under it included), and
        // stands no higher than StretchVillageHighest over the paper.
        private const float StretchOnIslandReach = 0.12f, StretchVillageClear = 0.045f, StretchVillageHighest = 0.16f;
        // What stands up off the island that a hand may not go into, besides the houses (IslandBuilder.RoofTopNear): its
        // landmarks (as IslandBuilder.SolidLandmark names them) and its trees.
        private static readonly string[] StretchSolidNames = { "Volcano", "Crater rim", "Peak", "Spire", "Pine" };
        private readonly List<Bounds> _stretchSolids = new List<Bounds>();

        /// <summary>Gathers the boxes of what stands up off the island (StretchSolidNames), a centimetre wider, for IntoThings.</summary>
        private void StretchSolids(IslandBuilder island)
        {
            _stretchSolids.Clear();
            if (island == null || !island.gameObject.activeInHierarchy) return;
            foreach (var r in island.GetComponentsInChildren<Renderer>())
            {
                if (r == null || !r.enabled || r.GetComponentInParent<VillagerView>() != null) continue;
                foreach (var name in StretchSolidNames)
                    if (r.name.StartsWith(name, StringComparison.Ordinal))
                    {
                        var b = r.bounds;
                        b.Expand(0.02f);
                        _stretchSolids.Add(b);
                        break;
                    }
            }
        }

        /// <summary>
        /// The height over the paper at <paramref name="paperAt"/> from which the stretch's pinch clears, by StretchVillageClear,
        /// the highest roof (IslandBuilder.RoofTopNear) and landmark or tree (StretchSolids) within the hands' reach: the stretch
        /// held over the village. False away from the island, where StretchHeights already serve, and where it would stand
        /// higher than StretchVillageHighest.
        /// </summary>
        private bool StretchVillageLift(IslandBuilder island, Vector3 paperAt, float reachOver, out float lift)
        {
            lift = 0f;
            var up = _anchor.up;
            var local = island.transform.InverseTransformPoint(paperAt);
            var span = island.islandSize * 0.5f + reachOver;
            if (Mathf.Abs(local.x) >= span || Mathf.Abs(local.z) >= span) return false;
            var roofs = island.transform.TransformPoint(new Vector3(local.x, island.RoofTopNear(local, reachOver), local.z));
            var floor = Vector3.Dot(roofs - paperAt, up);
            foreach (var b in _stretchSolids)
            {
                var near = Vector3.ProjectOnPlane(b.ClosestPoint(paperAt) - paperAt, up);
                if (near.magnitude > reachOver) continue;
                floor = Mathf.Max(floor, Vector3.Dot(new Vector3(b.center.x, b.max.y, b.center.z) - paperAt, up));
            }
            lift = floor + StretchVillageClear - GhostHand.StretchLift;
            var low = 0f;
            foreach (var h in StretchHeights) low = Mathf.Max(low, h);
            return lift > low + 0.005f && lift <= StretchVillageHighest;
        }

        // Lines said under the stretching hands, held until the hands have gone (HoldLinesUnderHands), in the order said.
        private readonly List<(VillagerView who, string words)> _heldUnderHands = new List<(VillagerView, string)>();
        private readonly List<Vector3> _heldSlip = new List<Vector3>();

        /// <summary>
        /// Each frame of the stretch (before the frame is checked or written): a speech slip that the ghost hands would lie
        /// over is taken down, its words kept to be said again once the hands have gone (SayLinesHeldUnderHands).
        /// </summary>
        private void HoldLinesUnderHands()
        {
            HandRects(_handRects);
            if (_handRects.Count == 0) return;
            var live = VillagerView.Live;
            for (var i = live.Count - 1; i >= 0; i--)
            {
                var v = live[i];
                if (v == null || !v.Speaking || !v.TrySlipCorners(_slipCorners)) continue;
                _heldSlip.Clear();
                _heldSlip.AddRange(_slipCorners);
                if (!ViewRect(_heldSlip, out var slip)) continue;
                var covered = 0f;
                foreach (var h in _handRects) covered = Mathf.Max(covered, OverlapArea(slip, h));
                if (covered <= 0.01f * slip.width * slip.height) continue;
                var words = SpokenWords(v);
                WorldsmithApp.HushVillager(v);
                if (string.IsNullOrWhiteSpace(words)) continue;
                _heldUnderHands.RemoveAll(h => h.who == v);
                _heldUnderHands.Add((v, words));
                Debug.Log($"[DemoCapture] Stretch: {v.name}'s line would lie under the hands at frame {_frame}; held until they have gone.");
            }
        }

        /// <summary>Says again the newest line held under the stretching hands (one voice at a time), now they have gone.</summary>
        private void SayLinesHeldUnderHands()
        {
            if (_heldUnderHands.Count > 0)
            {
                var (who, words) = _heldUnderHands[_heldUnderHands.Count - 1];
                // A newer line of anyone's since is up: the held one has been overtaken.
                var newer = false;
                foreach (var v in VillagerView.Live) if (v != null && v.Speaking) newer = true;
                if (who != null && who.isActiveAndEnabled && !newer)
                {
                    who.Speak(words);
                    Debug.Log($"[DemoCapture] Stretch: {who.name} says the line held under the hands now.");
                }
            }
            _heldUnderHands.Clear();
        }

        /// <summary>
        /// Whether a stretch pinched at <paramref name="pinch"/> is over the island: within StretchOnIslandReach of its middle
        /// across the paper, and, as the camera at <paramref name="cam"/> sees it (the film camera must stand there), with the
        /// island's middle between the two hands pulled apart. Round 15 pulled them apart on the empty left page.
        /// </summary>
        private bool StretchOnIsland(Vector3 pinch, Vector3 cam, Vector3 up, Vector3 islandMiddle, Vector3 islandTop)
        {
            if (Vector3.ProjectOnPlane(pinch - islandMiddle, up).magnitude > StretchOnIslandReach) return false;
            var toward = Vector3.ProjectOnPlane(pinch - cam, up);
            if (toward.sqrMagnitude < 1e-6f) return false;
            var right = Vector3.Cross(up, toward.normalized);
            var a = _cam.WorldToViewportPoint(pinch - right * GhostHand.StretchHalf);
            var b = _cam.WorldToViewportPoint(pinch + right * GhostHand.StretchHalf);
            var m = _cam.WorldToViewportPoint(islandTop);
            if (a.z <= 0f || b.z <= 0f || m.z <= 0f) return false;
            return m.x > Mathf.Min(a.x, b.x) && m.x < Mathf.Max(a.x, b.x);
        }

        private readonly List<Vector3> _islandOutline = new List<Vector3>();

        /// <summary>
        /// The share of the island's top-sheet outline (its coast, every fourth segment, at the top sheet's height) inside the
        /// frame as the camera stands now; 1 with no island to judge.
        /// </summary>
        private float IslandInFrame()
        {
            var island = _app.director != null ? _app.director.island : null;
            var top = island != null && island.Shape != null ? island.Shape.Top : null;
            if (top == null || top.Length == 0 || !island.gameObject.activeInHierarchy) return 1f;
            _islandOutline.Clear();
            var t = island.transform;
            for (var i = 0; i < top.Length; i += 4)
            {
                var a = Worldsmith.Core.Design.IslandShape.AngleOf(i);
                var r = top[i] * island.islandSize;
                _islandOutline.Add(t.TransformPoint(new Vector3(Mathf.Cos(a) * r, island.TopY, Mathf.Sin(a) * r)));
            }
            var inside = 0;
            foreach (var w in _islandOutline)
            {
                var p = _cam.WorldToViewportPoint(w);
                if (p.z > _cam.nearClipPlane && p.x >= 0.01f && p.x <= 0.99f && p.y >= 0.01f && p.y <= 0.99f) inside++;
            }
            return inside / (float)_islandOutline.Count;
        }

        /// <summary>The stretch shot's camera: held still in its framing.</summary>
        private Action<float> StretchHold(StretchFraming f) => t => OrbitAt(f.Aim, f.Yaw, f.Distance, f.Height);

        /// <summary>
        /// The night shot's camera: out of the stretch's framing over its first half (aim, distance and height), turning
        /// round to NightYaw over the whole shot, so the stretch and night are one camera move.
        /// </summary>
        private Action<float> NightFrom(StretchFraming f)
        {
            var nightAim = NightAim;
            return t =>
            {
                var back = Ease(Mathf.Clamp01(t * 2f));
                var aim = Vector3.Lerp(f.Aim, nightAim, back);
                var distance = Mathf.Lerp(f.Distance, NightDistance, back);
                var height = Mathf.Lerp(f.Height, 0.46f + 0.04f * t, back);
                OrbitAt(aim, Mathf.Lerp(f.Yaw, NightYaw, Ease(t)), distance, height);
            };
        }

        /// <summary>The stretch and night shots' path, planned as one (the night shot carries the stretch's plan on).</summary>
        private ShotPath StretchPlan(StretchFraming f) =>
            new ShotPath().Then(GhostHand.StretchLoopSeconds, StretchHold(f)).Then(NightSeconds, NightFrom(f), fit: true);

        /// <summary>
        /// What the stretching hands must not cover, as rectangles on screen from where the camera stands now (a margin
        /// round each): every text on show except a book label the shot's plan keeps down (<paramref name="planned"/>).
        /// The footer's day counts as wide as its whole box, since Daylight.Footer may turn "Day 1" into "Night 1".
        /// </summary>
        private void StretchWords(List<TMP_Text> planned, List<Rect> into)
        {
            into.Clear();
            var bookTexts = new HashSet<TMP_Text>(BookTexts());
            foreach (var t in UnityEngine.Object.FindObjectsByType<TMP_Text>())
            {
                if (!Showing(t) || planned.Contains(t)) continue;
                var r = t.GetComponent<Renderer>();
                if (r == null || !r.enabled || !ScreenRect(t, out var rect)) continue;
                if (rect.xMax < 0f || rect.xMin > 1f || rect.yMax < 0f || rect.yMin > 1f) continue; // out of the frame
                if (bookTexts.Contains(t) && t.name == "Day" && FooterRect(t, out var box)) rect = Union(rect, box);
                into.Add(Grow(rect, 0.02f));
            }
        }

        /// <summary>A text's whole box (its RectTransform) on screen, at the height of its words.</summary>
        private bool FooterRect(TMP_Text t, out Rect rect)
        {
            rect = default;
            var box = t.rectTransform.rect;
            var b = t.textBounds;
            if (b.size.y <= 0f) return false;
            var points = new List<Vector3>();
            for (var k = 0; k < 4; k++)
                points.Add(t.transform.TransformPoint(new Vector3(k % 2 == 0 ? box.xMin : box.xMax, k < 2 ? b.min.y : b.max.y, 0f)));
            return ViewRect(points, out rect);
        }

        private static Rect Union(Rect a, Rect b) =>
            Rect.MinMaxRect(Mathf.Min(a.xMin, b.xMin), Mathf.Min(a.yMin, b.yMin), Mathf.Max(a.xMax, b.xMax), Mathf.Max(a.yMax, b.yMax));

        /// <summary>
        /// Points around everything the two stretching hands sweep through, for a stretch at <paramref name="at"/>, as GhostHand
        /// draws it: the pinch GhostHand.StretchLift above the point, pulled from GhostHand.StretchStart to StretchHalf each
        /// side, each hand (about 17 cm long at full size, scaled by GhostHand.StretchScale) standing up and out from its
        /// pinch, with a margin all round for its width and the turn it keeps toward the scene.
        /// </summary>
        private static bool StretchReach(Vector3 at, Vector3 viewer, Vector3 up, List<Vector3> into, bool margin = true)
        {
            into.Clear();
            var toward = Vector3.ProjectOnPlane(at - viewer, up);
            if (toward.sqrMagnitude < 1e-6f) return false;
            toward.Normalize();
            var right = Vector3.Cross(up, toward);
            var centre = at + up * GhostHand.StretchLift;
            var length = 0.17f * GhostHand.StretchScale;
            // Half the hand's width, and (unless only its outline is wanted) a centimetre more for its turn toward the scene.
            var around = 0.035f * GhostHand.StretchScale + (margin ? 0.01f : 0f);
            foreach (var half in new[] { GhostHand.StretchStart, GhostHand.StretchHalf })
                foreach (var side in new[] { -1f, 1f })
                {
                    var tip = centre + right * (side * half);
                    // The hand lies the other way from its pinch than its fingers point (GhostHand.StretchFingers): up, out
                    // and a little away from the viewer.
                    var hand = tip - GhostHand.StretchFingers(right, up, toward, side) * length;
                    foreach (var p in new[] { tip, hand })
                        for (var k = 0; k < 8; k++)
                            into.Add(p + up * (k % 2 == 0 ? -around : around) + toward * ((k / 2) % 2 == 0 ? -around : around)
                                       + right * (k < 4 ? -around : around));
                }
            return true;
        }

        /// <summary>The height of the open pages' paper above the book's origin (BookView's 2 cm page blocks).</summary>
        private const float BookPageTop = 0.02f;

        /// <summary>
        /// The share of some world points that lie over the open pages as the film camera sees them: the line from the camera
        /// through each point, carried on to the paper's plane, lands inside the two pages (a little in from their edges). A
        /// point the line meets the paper in front of, or never meets, is over the room, not the paper. The island, standing
        /// on the page, counts as the page: the hands are to act on it (round 15 kept them off it, on the empty left page);
        /// IntoThings keeps them out of its roofs and landmarks.
        /// </summary>
        private float OverPaper(List<Vector3> points)
        {
            if (points.Count == 0) return 0f;
            var book = _app.book.transform;
            var plane = new Plane(book.up, book.TransformPoint(new Vector3(0f, BookPageTop, 0f)));
            var eye = _cam.transform.position;
            var halfW = _app.book.pageWidth - 0.005f;
            var halfD = _app.book.pageDepth * 0.5f - 0.005f;
            var over = 0;
            foreach (var w in points)
            {
                var d = w - eye;
                if (d.sqrMagnitude < 1e-10f) continue;
                var ray = new Ray(eye, d.normalized);
                if (!plane.Raycast(ray, out var along) || along * along < d.sqrMagnitude) continue; // the paper is in front of it
                var hit = ray.GetPoint(along);
                var local = book.InverseTransformPoint(hit);
                if (Mathf.Abs(local.x) > halfW || Mathf.Abs(local.z) > halfD) continue;
                over++;
            }
            return over / (float)points.Count;
        }

        /// <summary>
        /// Whether any of the points (the hands' reach, StretchReach) lies in the island: over its footprint (a little wider)
        /// and under a centimetre above its top sheet or the roofs round it (IslandBuilder.RoofTopNear), or in a landmark or a
        /// tree (StretchSolids); or in a building's box, or under the paper. A hand may stand over the village, never in it
        /// or through the page (round 7 stood one into a roof).
        /// </summary>
        private bool IntoThings(List<Vector3> points)
        {
            var built = _app.director != null ? _app.director.island : null;
            var island = built != null && built.gameObject.activeInHierarchy ? built : null;
            var half = island != null ? island.islandSize * 0.5f * 1.05f + 0.01f : 0f;
            var book = _app.book.transform;
            var paper = book.TransformPoint(new Vector3(0f, BookPageTop, 0f));
            var buildings = BuildingBoxes();
            foreach (var p in points)
            {
                if (Vector3.Dot(p - paper, book.up) < 0f) return true;
                if (island != null)
                {
                    var a = island.transform.InverseTransformPoint(p);
                    if (Mathf.Abs(a.x) < half && Mathf.Abs(a.z) < half && a.y < island.RoofTopNear(a, 0.02f) + 0.01f) return true;
                }
                foreach (var b in _stretchSolids) if (b.Contains(p)) return true;
                foreach (var b in buildings) if (b.Contains(p)) return true;
            }
            return false;
        }

        // The least share of the shown ghost hands' boxes (every piece's corners) that must lie over the paper on every
        // frame of the stretch. Boxes reach past the hand's outline, so this is looser than StretchOverPaper.
        private const float HandOverPaperLeast = 0.5f;
        private float _handOverPaper = 2f; // the least share of the ghost hand over the paper this shot (2: not measured)
        private readonly List<Vector3> _handPoints = new List<Vector3>();

        /// <summary>Measures how much of the ghost hand (every shown piece's box) lies over the open pages this frame.</summary>
        private float _handsTallest;   // the tallest the ghost hands have stood on screen this shot, a share of the frame

        /// <summary>Notes how tall the ghost hand's pieces stand together on screen this frame (_handsTallest).</summary>
        private void NoteHandsHeight()
        {
            HandRects(_handRects);
            if (_handRects.Count == 0) return;
            float y0 = float.MaxValue, y1 = float.MinValue;
            foreach (var r in _handRects) { y0 = Mathf.Min(y0, r.yMin); y1 = Mathf.Max(y1, r.yMax); }
            _handsTallest = Mathf.Max(_handsTallest, Mathf.Clamp01(y1) - Mathf.Clamp01(y0));
        }

        private void NoteHandOverPaper()
        {
            var hand = GhostHand.Current;
            if (!_ghostOn || hand == null) return;
            _handPoints.Clear();
            foreach (var r in hand.GetComponentsInChildren<Renderer>())
                if (r != null && r.enabled && r.bounds.size.sqrMagnitude > 1e-8f) AddCorners(r.bounds, _handPoints);
            if (_handPoints.Count == 0) return;
            _handOverPaper = Mathf.Min(_handOverPaper, OverPaper(_handPoints));
        }

        /// <summary>The viewport rectangle round some world points. False if any is behind the camera.</summary>
        private bool ViewRect(List<Vector3> points, out Rect rect)
        {
            rect = default;
            if (points.Count == 0) return false;
            float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
            foreach (var w in points)
            {
                var p = _cam.WorldToViewportPoint(w);
                if (p.z <= _cam.nearClipPlane) return false;
                x0 = Mathf.Min(x0, p.x); x1 = Mathf.Max(x1, p.x);
                y0 = Mathf.Min(y0, p.y); y1 = Mathf.Max(y1, p.y);
            }
            rect = Rect.MinMaxRect(x0, y0, x1, y1);
            return true;
        }

        private static Rect Grow(Rect r, float by) => Rect.MinMaxRect(r.xMin - by, r.yMin - by, r.xMax + by, r.yMax + by);

        private static float OverlapArea(Rect a, Rect b)
        {
            var dx = Mathf.Min(a.xMax, b.xMax) - Mathf.Max(a.xMin, b.xMin);
            var dy = Mathf.Min(a.yMax, b.yMax) - Mathf.Max(a.yMin, b.yMin);
            return dx > 0f && dy > 0f ? dx * dy : 0f;
        }

        // ---- text check -------------------------------------------------------------------------------------
        // Every few frames, every TextMeshPro text on show is measured on screen. A text the frame's edge cuts, a speech
        // slip or card that overlaps another, or any text the ghost hand lies over is a problem; one that lasts more than
        // LastingFrames frames fails the film (FilmTheDemo asserts at the end), so a cut-off or colliding line is caught
        // by the run, not by a judge. A text that only runs into the safe margin (TextSafe, 3% of the frame), and a card
        // flying off or folding away after a pick, are noted but don't fail it. Every distinct sighting is logged once per shot.

        private const float TextSafe = 0.03f;
        /// <summary>Frames a problem may last (a card flying off, a slip being replaced) before it fails the film.</summary>
        private const int LastingFrames = 10;
        private const int TextEvery = 3;          // frames between checks
        private readonly Dictionary<string, int> _textCounts = new Dictionary<string, int>();
        private readonly HashSet<string> _textLogged = new HashSet<string>();
        private readonly Dictionary<string, int> _textRuns = new Dictionary<string, int>();
        private readonly HashSet<string> _textSeen = new HashSet<string>();
        private readonly List<string> _textLasting = new List<string>();
        private readonly List<string> _textGone = new List<string>();
        private readonly List<(TMP_Text text, Rect rect, string kind)> _shown = new List<(TMP_Text, Rect, string)>();
        private readonly List<Rect> _handRects = new List<Rect>();
        private readonly HashSet<TMP_Text> _leaving = new HashSet<TMP_Text>(); // cards flying off or folding away: on their way out, not a fault
        private readonly List<Vector3> _handCorners = new List<Vector3>();
        private int _textChecks;

        /// <summary>
        /// Frames after a cut in which no text problem at all is let pass, cards on their way out included: a shot that
        /// opens on cut or colliding words is seen as a flash however short (round 7 opened the reply shot on three huge
        /// cards cut by the frame, 5 frames, under LastingFrames). Checked on every one of these frames.
        /// </summary>
        private const int OpeningFrames = 6;
        private int _shotStart;   // the frame the shot now filming was cut to

        private bool Opening => _frame - _shotStart < OpeningFrames;

        /// <summary>
        /// Whether a text running into the safe margin is a problem that can fail the film (when it lasts, as any other).
        /// The rule is the same for every world slip and text in every shot (each is measured against TextSafe and logged),
        /// but it fails the film only where the shot has been given a way to fit it, and has used it:
        /// in the outpost shot, the outpost's own words (its sign) and the line said there (round 13 passed "Far Table" in the
        /// top of the frame for 9 frames as a note; the push lifts and draws back for them);
        /// elsewhere, a slip the shot now filming draws back for (_keepSlip, _keepSlipToo: the gaze's line, the rain close's,
        /// the rainbow close's, the faith close's question and answer), once that draw-back has caught up with what the slip
        /// asks (5% in, more than TextSafe) and is short of the most it may, and nothing turns the camera off the place it
        /// was measured from (KeepSlipsInFrame). Round 14's rain close held "I'd never. Not about you." against the frame's
        /// top for 0.7 s and passed it as a note. A slip still drawing back, or one the shot can't draw back far enough for,
        /// is noted, not failed.
        /// </summary>
        private bool SafeAreaFails(TMP_Text t, string kind)
        {
            if (_shotName == "outpost")
            {
                var built = _app != null && _app.director != null ? _app.director.expansion : null;
                return kind == "slip" || built != null && t.transform.IsChildOf(built.transform);
            }
            // Not on a cut's first frames: the slip picks its spot for the new view in the app's own frame, after the draw-back
            // was measured; from then on it must have stood in the margin on every check for LastingFrames to fail.
            if (kind != "slip" || Opening) return false;
            var v = t.GetComponentInParent<VillagerView>();
            if (v == null || (v != _keepSlip && v != _keepSlipToo)) return false;
            var caughtUp = _keptPull >= _keptPullGoal - 0.002f;
            var room = _keptPull < _keptPullMost - 0.005f;
            var unturned = _steady || _nudge.sqrMagnitude < 0.01f;
            return caughtUp && room && unturned;
        }

        private void CheckText()
        {
            if (_frame % TextEvery != 0 && !Opening) return;
            _textChecks++;
            _textSeen.Clear();
            _shown.Clear();
            _leaving.Clear();
            foreach (var t in UnityEngine.Object.FindObjectsByType<TMP_Text>())
            {
                if (!Showing(t)) continue;
                var r = t.GetComponent<Renderer>();
                if (r == null || !r.enabled) continue;
                if (!ScreenRect(t, out var rect)) continue;
                // On screen at all?
                if (rect.xMax < 0f || rect.xMin > 1f || rect.yMax < 0f || rect.yMin > 1f) continue;
                // A villager's words are its "Caption" (its "!" is just text); a card's words are on a CardView.
                var kind = t.name == "Caption" && t.GetComponentInParent<VillagerView>() != null ? "slip"
                    : t.GetComponentInParent<CardView>() != null ? "card" : "text";
                _shown.Add((t, rect, kind));
                var card = kind == "card" ? t.GetComponentInParent<CardView>() : null;
                if (card != null && card.Leaving) _leaving.Add(t); // flying into a villager, or folding away after a pick
                // Cut: more than a sliver (2% of its own size) past the frame's edge.
                var outX = Mathf.Max(0f, -rect.xMin) + Mathf.Max(0f, rect.xMax - 1f);
                var outY = Mathf.Max(0f, -rect.yMin) + Mathf.Max(0f, rect.yMax - 1f);
                if (outX > 0.02f * rect.width || outY > 0.02f * rect.height)
                    TextProblem(t, kind, "is cut by the frame's edge", serious: Opening || !_leaving.Contains(t));
                else if (rect.xMin < TextSafe || rect.xMax > 1f - TextSafe || rect.yMin < TextSafe || rect.yMax > 1f - TextSafe)
                    TextProblem(t, kind, "runs out of the safe area", serious: SafeAreaFails(t, kind));
                // Hidden: the screen alone can't tell a slip in front of the volcano from one behind it (round 12 filmed
                // three of the five spoken lines sliced by the island's own houses and peak, and passed them).
                if (kind != "text")
                {
                    var hidden = HiddenShare(t, kind == "slip" ? t.GetComponentInParent<VillagerView>() : null, out var points);
                    // Kept as one problem however much of it is hidden from check to check: round 11 keyed each sighting by
                    // its share (7%, then 20%, then 13%), so smoke sliced "Talking about me again, Ilsa?" for 0.7 s as
                    // runs of one that never lasted. The share goes in the log line only.
                    if (TooHidden(hidden, points))
                        TextProblem(t, kind, "is hidden behind the world", serious: Opening || !_leaving.Contains(t),
                                    detail: $"{points} of {_cover.Seen} points on its words, {hidden:P0}, on {_cover.LinesHidden} of {_cover.Lines} lines");
                }
                // Rain over the words: the sight lines above test solid paper, and a drop has none, so round 12's film
                // passed "Listen. Rain on the roofs." with drops across "Listen" for 4 s. Every live drop is seen from the
                // camera onto the slip's plane, and one in front of a word counts if the rain is drawn after the slip.
                if (kind == "slip")
                {
                    var drops = RainOverWords(t, out var word, out var drawn);
                    if (drops > 0)
                        TextProblem(t, kind, "has rain drawn over its words", serious: Opening || !_leaving.Contains(t),
                                    detail: $"{drops} drops across \"{word}\", {drawn}");
                }
            }
            for (var a = 0; a < _shown.Count; a++)
            {
                if (_shown[a].kind == "text") continue;
                for (var b = a + 1; b < _shown.Count; b++)
                {
                    if (_shown[b].kind == "text") continue;
                    if (!Overlap(_shown[a].rect, _shown[b].rect)) continue;
                    TextProblem(_shown[a].text, _shown[a].kind, $"overlaps the {_shown[b].kind} \"{Snippet(_shown[b].text)}\"",
                                serious: Opening || (!_leaving.Contains(_shown[a].text) && !_leaving.Contains(_shown[b].text)));
                }
            }
            // Any words under the ghost hand: each of its pieces (palm, fingers) as a rectangle on screen.
            HandRects(_handRects);
            if (_handRects.Count > 0)
                foreach (var (text, rect, kind) in _shown)
                {
                    // A hand pinching a villager reaches to them: the "!" over their head is the cue, not covered words.
                    if (kind == "text" && _ghostOver != null && text.transform.IsChildOf(_ghostOver)) continue;
                    var covered = 0f;
                    foreach (var h in _handRects) covered = Mathf.Max(covered, OverlapArea(rect, h));
                    if (covered > 0.03f * rect.width * rect.height) TextProblem(text, kind, "lies under the ghost hand", serious: true);
                }

            NoteCrop();

            // A problem not seen this check has ended; one seen in more than LastingFrames frames in a row fails the film.
            _textGone.Clear();
            foreach (var key in _textRuns.Keys) if (!_textSeen.Contains(key)) _textGone.Add(key);
            foreach (var key in _textGone) _textRuns.Remove(key);
        }

        /// <summary>The ghost hand's pieces on screen, while the film shows it (empty otherwise).</summary>
        private void HandRects(List<Rect> into)
        {
            into.Clear();
            var hand = GhostHand.Current;
            if (!_ghostOn || hand == null || !hand.isActiveAndEnabled) return;
            foreach (var r in hand.GetComponentsInChildren<Renderer>())
            {
                if (r == null || !r.enabled || r.bounds.size.sqrMagnitude < 1e-8f) continue;
                _handCorners.Clear();
                // The piece's own box, turned with it (its mesh's bounds through its transform), not the world-aligned box
                // round it: a finger lying across the view has a world box far bigger than the finger, and round 13 failed a
                // card whose corner the fingers held because that empty box lay over its words.
                var mf = r.GetComponent<MeshFilter>();
                if (mf != null && mf.sharedMesh != null) AddCorners(mf.sharedMesh.bounds, r.transform, _handCorners);
                else AddCorners(r.bounds, _handCorners);
                if (ViewRect(_handCorners, out var rect)) into.Add(rect);
            }
        }

        // ---- hidden behind the world --------------------------------------------------------------------------
        // A slip or card is sampled on its words themselves, line by line (TextCover): every word at its line's
        // mid-height, at its first, middle and last letters, and every line at five points across its own width, from
        // TextMeshPro's laid-out letters and lines. A line is drawn from the film camera to each point. Every solid paper
        // piece of the island (the volcano's smoke puffs among them), the expansion and the villagers is tested against
        // those lines by its own triangles (after a quick box test), not by its colliders: round 12's volcano had none, so
        // a test by physics would have passed a slip behind it. What is left out: the words' own slip and card, every
        // other text and card (the overlap check's), the rainbow, see-through pieces, the slip's thread, the ghost hand,
        // and the speaker when they stand behind their own slip.

        /// <summary>
        /// Whether words with these sample points hidden count as hidden behind the world: any point on any line
        /// (TextCover.HiddenMost). Round 11's 5 by 3 grid over the whole text box ran its middle row between the two lines
        /// of a two-line slip and allowed two points in fifteen on its other rows, so the terrain stood over "re" of
        /// "really" for two seconds and passed; points on the words leave no line unlooked at and nothing to allow.
        /// </summary>
        private static bool TooHidden(float share, int hiddenPoints) => TextCover.TooHidden(hiddenPoints);

        /// <summary>The most frames run unfilmed after the seed's pinch for the other cards to fold away.</summary>
        private const int CardsFoldFrames = 30;

        /// <summary>Whether any card is still on its way off the page (folding away, or flying into a villager).</summary>
        private static bool AnyCardLeaving()
        {
            foreach (var c in UnityEngine.Object.FindObjectsByType<CardView>())
                if (c != null && c.isActiveAndEnabled && c.Leaving) return true;
            return false;
        }
        private const int OccludersEvery = 15;    // frames between looking up the world's pieces again
        private readonly List<MeshRenderer> _occluders = new List<MeshRenderer>();
        private readonly List<MeshRenderer> _occluderFound = new List<MeshRenderer>();
        private readonly HashSet<MeshRenderer> _occluderSeen = new HashSet<MeshRenderer>();
        private readonly Dictionary<Mesh, (Vector3[] vertices, int[] triangles)> _meshData = new Dictionary<Mesh, (Vector3[], int[])>();
        private int _occludersAt = int.MinValue, _occludersShot = -1;
        private int _hiddenChecks, _hiddenSeen;
        private readonly List<TextCover.Glyph> _coverGlyphs = new List<TextCover.Glyph>();
        private readonly List<TextCover.Line> _coverLines = new List<TextCover.Line>();
        private readonly List<TextCover.Word> _coverWords = new List<TextCover.Word>();
        private readonly List<TextCover.Point> _coverPoints = new List<TextCover.Point>();
        /// <summary>What the last HiddenShare found: points seen and hidden, and on how many of how many lines.</summary>
        private TextCover.Tally _cover;

        /// <summary>
        /// The share of a slip's or card's words, of the sample points on screen, that something solid in the world stands
        /// in front of, as the film camera sees it (0 when fewer than three points are on screen to judge by), and how
        /// many points that is (<paramref name="hiddenPoints"/>). <paramref name="speaker"/> is the villager the words are
        /// theirs, or null for a card.
        /// </summary>
        private float HiddenShare(TMP_Text text, VillagerView speaker, out int hiddenPoints)
        {
            hiddenPoints = 0;
            _cover = default;
            if (text == null || _cam == null) return 0f;
            var b = text.textBounds;
            if (!(b.size.x > 0f) || !(b.size.y > 0f)) return 0f;
            RefreshOccluders();
            _hiddenChecks++;
            var eye = _cam.transform.position;
            var tt = text.transform;
            // The speaker counts only when they stand in front of their own words: behind them, they are what the slip hangs from.
            var centre = tt.TransformPoint(b.center);
            var skip = speaker != null && (speaker.HeadTop - eye).sqrMagnitude > (centre - eye).sqrMagnitude ? speaker : null;
            CoverPoints(text, b);
            var depth = b.center.z;
            var tally = TextCover.Count(_coverPoints, p =>
            {
                var point = tt.TransformPoint(new Vector3(p.X, p.Y, depth));
                var vp = _cam.WorldToViewportPoint(point);
                if (vp.z <= _cam.nearClipPlane || vp.x < 0f || vp.x > 1f || vp.y < 0f || vp.y > 1f) return null;
                return Blocked(eye, point, skip);
            });
            if (tally.Seen < 3) return 0f;
            _cover = tally;
            if (tally.Hidden > 0) _hiddenSeen++;
            hiddenPoints = tally.Hidden;
            return tally.Share;
        }

        /// <summary>
        /// The points on a text's words (TextCover.Points), in its own space, from TextMeshPro's laid-out letters and
        /// lines: letters past the text's visible count or lines are left out. A text not laid out yet is sampled line by
        /// line over its box instead.
        /// </summary>
        private void CoverPoints(TMP_Text text, Bounds b)
        {
            _coverPoints.Clear();
            var info = text.textInfo;
            var lineCount = 0;
            if (info != null && info.characterInfo != null && info.lineInfo != null)
            {
                lineCount = Mathf.Min(info.lineCount, info.lineInfo.Length);
                _coverLines.Clear();
                for (var l = 0; l < lineCount; l++) _coverLines.Add(new TextCover.Line(info.lineInfo[l].descender, info.lineInfo[l].ascender));
                _coverGlyphs.Clear();
                var count = Mathf.Min(info.characterCount, info.characterInfo.Length);
                for (var i = 0; i < count; i++)
                {
                    var c = info.characterInfo[i];
                    var blank = !c.isVisible || char.IsWhiteSpace(c.character) || i >= text.maxVisibleCharacters || c.lineNumber >= text.maxVisibleLines;
                    _coverGlyphs.Add(new TextCover.Glyph(c.bottomLeft.x, c.topRight.x, c.lineNumber, blank));
                }
                TextCover.Words(_coverGlyphs, _coverWords);
                TextCover.Points(_coverLines, _coverWords, _coverPoints);
            }
            if (_coverPoints.Count == 0) TextCover.BoxPoints(b.min.x, b.min.y, b.max.x, b.max.y, Mathf.Max(1, lineCount), _coverPoints);
        }

        /// <summary>
        /// Whether a solid piece of the world lies on the line from <paramref name="eye"/> to (3 mm short of)
        /// <paramref name="point"/>, <paramref name="skip"/>'s own pieces aside.
        /// </summary>
        /// <summary>The figure a speaker's words hang from (its "Body"), or the villager itself where it has none.</summary>
        private static Transform SpeakerBody(VillagerView v)
        {
            var body = v.transform.Find("Body");
            return body != null ? body : v.transform;
        }

        private bool Blocked(Vector3 eye, Vector3 point, VillagerView skip)
        {
            var line = point - eye;
            var length = line.magnitude;
            if (length < 0.01f) return false;
            var reach = (length - 0.003f) / length; // the segment's share to test: up to just short of the words
            var ray = new Ray(eye, line / length);
            for (var i = 0; i < _occluders.Count; i++)
            {
                var r = _occluders[i];
                if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                // Only the speaker's own body is let off: round 22's film passed a black umbrella rim, twenty times its
                // canopy, standing over the speaker's own words, because everything the speaker held was let off with them.
                if (skip != null && r.transform.IsChildOf(skip.transform) && r.transform.IsChildOf(SpeakerBody(skip))) continue;
                if (!r.bounds.IntersectRay(ray, out var enter) || enter > length * reach) continue;
                var mf = r.GetComponent<MeshFilter>();
                var mesh = mf != null ? mf.sharedMesh : null;
                if (mesh == null) continue;
                if (!mesh.isReadable)
                {
                    // Nothing to test by triangle: its box stands for it, so a piece can't pass by being unreadable.
                    return true;
                }
                if (!_meshData.TryGetValue(mesh, out var data) || data.vertices == null || data.vertices.Length != mesh.vertexCount)
                {
                    data = (mesh.vertices, mesh.triangles);
                    _meshData[mesh] = data;
                }
                // The segment in the piece's own space, where its triangles are; t runs 0..1 along it either way.
                var toLocal = r.transform.worldToLocalMatrix;
                var from = toLocal.MultiplyPoint3x4(eye);
                var along = toLocal.MultiplyPoint3x4(point) - from;
                if (SegmentHitsMesh(from, along, reach, data.vertices, data.triangles)) return true;
            }
            return false;
        }

        /// <summary>Whether the segment from + t * along (0 &lt; t &lt; <paramref name="reach"/>) crosses any triangle of the mesh.</summary>
        private static bool SegmentHitsMesh(Vector3 from, Vector3 along, float reach, Vector3[] vertices, int[] triangles)
        {
            for (var i = 0; i + 2 < triangles.Length; i += 3)
            {
                var a = vertices[triangles[i]];
                var e1 = vertices[triangles[i + 1]] - a;
                var e2 = vertices[triangles[i + 2]] - a;
                // Moller-Trumbore, both faces: paper is seen from either side.
                var p = Vector3.Cross(along, e2);
                var det = Vector3.Dot(e1, p);
                if (det > -1e-20f && det < 1e-20f) continue;
                var inv = 1f / det;
                var s = from - a;
                var u = Vector3.Dot(s, p) * inv;
                if (u < 0f || u > 1f) continue;
                var q = Vector3.Cross(s, e1);
                var v = Vector3.Dot(along, q) * inv;
                if (v < 0f || u + v > 1f) continue;
                var t = Vector3.Dot(e2, q) * inv;
                if (t > 1e-5f && t < reach) return true;
            }
            return false;
        }

        /// <summary>
        /// Looks up the solid paper pieces that can stand in front of words: on every cut and every OccludersEvery frames
        /// (the island grows, the expansion is laid, villagers come and go), never per check. The triangles kept for the
        /// last shot are dropped on a cut, so a mesh rebuilt in place is read afresh.
        /// </summary>
        private void RefreshOccluders()
        {
            var cut = _occludersShot != _shotStart;
            if (!cut && _frame - _occludersAt < OccludersEvery) return;
            _occludersAt = _frame;
            if (cut) { _meshData.Clear(); _occludersShot = _shotStart; }
            _occluders.Clear();
            _occluderSeen.Clear();
            var director = _app != null ? _app.director : null;
            if (director != null)
            {
                if (director.island != null) AddOccluders(director.island.transform);
                if (director.expansion != null) AddOccluders(director.expansion.transform);
            }
            foreach (var v in VillagerView.Live) if (v != null) AddOccluders(v.transform);
        }

        private void AddOccluders(Transform root)
        {
            root.GetComponentsInChildren(false, _occluderFound);
            foreach (var r in _occluderFound)
            {
                if (r == null || !_occluderSeen.Add(r)) continue;
                if (r.shadowCastingMode == ShadowCastingMode.ShadowsOnly || r.forceRenderingOff) continue;
                if ((_cam.cullingMask & (1 << r.gameObject.layer)) == 0) continue;
                var material = r.sharedMaterial;
                if (material == null || material.renderQueue >= (int)RenderQueue.GeometryLast + 1) continue; // see-through
                if (r.name == "Thread" || (r.transform.parent != null && r.transform.parent.name == "Thread")) continue;
                if (r.GetComponentInParent<TMP_Text>(true) != null) continue;      // words, and the slips and signs behind them
                if (r.GetComponentInParent<CardView>(true) != null) continue;      // cards: the overlap check's
                if (r.GetComponentInParent<RainbowView>(true) != null) continue;   // the rainbow: its own gate
                if (r.GetComponentInParent<GhostHand>(true) != null) continue;     // the hand: its own check
                var mf = r.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;
                _occluders.Add(r);
            }
            _occluderFound.Clear();
        }

        // ---- rain over the words ------------------------------------------------------------------------------
        // A speech slip is drawn after the rain (FolioMaterials.WordsQueue), so a drop in front of it is covered by its paper.
        // The check holds the app to that, and looks at the picture, not only at solid paper: every live drop of the weather
        // (the rain and its rings) is taken as its streak (a stretched drop runs along its fall; any other is a dot as wide
        // as it is), seen from the camera onto the slip's own plane, and one whose part in front of the slip falls across a
        // word, on its own line, counts when the rain is drawn after the slip's paper (RainOver). Round 12's film drew the
        // rain over two slips' words for 4 s and passed; now that is a text problem like words hidden behind the world.

        private readonly List<ParticleSystem> _rainSystems = new List<ParticleSystem>();
        private ParticleSystem.Particle[] _drops;
        private readonly List<TextCover.Line> _rainLines = new List<TextCover.Line>();
        private readonly List<TextCover.Word> _rainWords = new List<TextCover.Word>();
        private int _rainChecks, _rainUnder, _rainOver;

        /// <summary>
        /// How many live drops are drawn over the words of <paramref name="text"/> (a villager's caption) as the film camera
        /// sees them; <paramref name="word"/> is the first word they cross, and <paramref name="drawn"/> says how the rain
        /// and the slip are drawn. Drops in front of the words that the slip is drawn over are counted (_rainUnder) but not
        /// returned.
        /// </summary>
        private int RainOverWords(TMP_Text text, out string word, out string drawn)
        {
            word = null;
            drawn = null;
            var weather = _app != null ? _app.weather : null;
            if (weather == null || _cam == null || text == null) return 0;
            var b = text.textBounds;
            if (!(b.size.x > 0f) || !(b.size.y > 0f)) return 0;
            weather.GetComponentsInChildren(false, _rainSystems);
            var live = false;
            foreach (var ps in _rainSystems) if (ps != null && ps.particleCount > 0) { live = true; break; }
            if (!live) { _rainSystems.Clear(); return 0; }
            _rainChecks++;

            // The slip's first piece in the order things are drawn: its paper, or its words should the paper be missing.
            var textRenderer = text.GetComponent<Renderer>();
            var slipOrder = OrderOf(textRenderer);
            var paper = text.transform.Find("Slip");
            var paperRenderer = paper != null ? paper.GetComponent<Renderer>() : null;
            if (paperRenderer != null && paperRenderer.enabled && paperRenderer.gameObject.activeInHierarchy)
            {
                var paperOrder = OrderOf(paperRenderer);
                if (RainOver.Compare(paperOrder, slipOrder) < 0) slipOrder = paperOrder;
            }

            // The words as laid out: each word across its letters and up its own line (TextCover), or the box should the
            // text not be laid out yet.
            CoverPoints(text, b);
            _rainLines.Clear();
            _rainWords.Clear();
            if (_coverWords.Count > 0 && _coverLines.Count > 0)
            {
                _rainLines.AddRange(_coverLines);
                _rainWords.AddRange(_coverWords);
            }
            else
            {
                _rainLines.Add(new TextCover.Line(b.min.y, b.max.y));
                _rainWords.Add(new TextCover.Word(b.min.x, b.max.x, 1, 0));
            }

            var tt = text.transform;
            var eye = Local(tt, _cam.transform.position);
            var plane = b.center.z;
            var across = Mathf.Max(1e-6f, Mathf.Abs(tt.lossyScale.x));
            var over = 0;
            var first = -1;
            foreach (var ps in _rainSystems)
            {
                if (ps == null || ps.particleCount == 0 || !ps.gameObject.activeInHierarchy) continue;
                var r = ps.GetComponent<ParticleSystemRenderer>();
                if (r == null || !r.enabled) continue;
                var dropOrder = OrderOf(r);
                var drawnOver = RainOver.DrawnOver(dropOrder, slipOrder);
                var main = ps.main;
                if (_drops == null || _drops.Length < main.maxParticles) _drops = new ParticleSystem.Particle[Mathf.Max(64, main.maxParticles)];
                var n = ps.GetParticles(_drops);
                var space = main.simulationSpace == ParticleSystemSimulationSpace.World ? null
                    : main.simulationSpace == ParticleSystemSimulationSpace.Custom && main.customSimulationSpace != null ? main.customSimulationSpace
                    : ps.transform;
                var stretch = r.renderMode == ParticleSystemRenderMode.Stretch;
                for (var i = 0; i < n; i++)
                {
                    var drop = _drops[i];
                    var size = drop.GetCurrentSize3D(ps);
                    var width = stretch ? size.x : Mathf.Max(size.x, Mathf.Max(size.y, size.z));
                    var at = space != null ? space.TransformPoint(drop.position) : drop.position;
                    Vector3 from = at, to = at;
                    if (stretch)
                    {
                        var v = drop.totalVelocity;
                        if (space != null) v = space.TransformVector(v);
                        var speed = v.magnitude;
                        if (speed > 1e-6f)
                        {
                            // Its whole length either way of where it is: the streak is drawn along its fall from there.
                            var length = width * r.lengthScale + speed * r.velocityScale;
                            from = at - v / speed * length;
                            to = at + v / speed * length;
                        }
                    }
                    var w = RainOver.Over(eye, Local(tt, from), Local(tt, to), width * 0.5f / across, plane, _rainLines, _rainWords);
                    if (w < 0) continue;
                    if (!drawnOver) { _rainUnder++; continue; }
                    over++;
                    if (first < 0) first = w;
                }
                if (over > 0 && drawn == null) drawn = $"the rain ({dropOrder}) drawn after the slip ({slipOrder})";
            }
            _rainSystems.Clear();
            if (over == 0) return 0;
            _rainOver += over;
            word = WordOf(text, _rainWords[first], _rainWords.Count == 1 && _coverWords.Count == 0);
            return over;
        }

        private static RainOver.Point3 Local(Transform t, Vector3 world)
        {
            var p = t.InverseTransformPoint(world);
            return new RainOver.Point3(p.x, p.y, p.z);
        }

        /// <summary>Where a renderer stands in the draw order: its material's queue, its sorting layer and its order in it.</summary>
        private static RainOver.Order OrderOf(Renderer r)
        {
            if (r == null) return new RainOver.Order((int)RenderQueue.Geometry, 0, 0);
            var m = r.sharedMaterial;
            return new RainOver.Order(m != null ? m.renderQueue : (int)RenderQueue.Geometry, SortingLayer.GetLayerValueFromID(r.sortingLayerID), r.sortingOrder);
        }

        /// <summary>The letters of one laid-out word (TextCover.Word) of a text, for the log; its whole text when it is the box.</summary>
        private static string WordOf(TMP_Text text, TextCover.Word word, bool box)
        {
            if (box) return Snippet(text);
            var info = text.textInfo;
            if (info == null || info.characterInfo == null) return Snippet(text);
            var sb = new System.Text.StringBuilder();
            var count = Mathf.Min(info.characterCount, info.characterInfo.Length);
            for (var i = 0; i < count; i++)
            {
                var c = info.characterInfo[i];
                if (c.lineNumber != word.LineIndex || !c.isVisible || char.IsWhiteSpace(c.character)) continue;
                var mid = (c.bottomLeft.x + c.topRight.x) * 0.5f;
                if (mid >= word.X0 && mid <= word.X1) sb.Append(c.character);
            }
            return sb.Length > 0 ? sb.ToString() : Snippet(text);
        }

        // ---- slips that jump --------------------------------------------------------------------------------
        // Round 12's faith answer leapt about 40% of the frame's width in one frame while it was being read (1:09.2), and
        // nothing checked a slip's motion. Every frame, each villager's slip that is whole (unrolled, its words up) and on
        // screen is followed from the frame before: where it stood then and where it stands now, both seen from the camera
        // as it is now, so the camera's own move is not counted against it (SlipMotion). A step of more than
        // SlipMotion.MostShare of the frame's width fails the film. A cut starts afresh: the slips are placed again for it.

        private readonly Dictionary<VillagerView, (Vector3 centre, string words)> _slipWas = new Dictionary<VillagerView, (Vector3, string)>();
        private readonly Dictionary<VillagerView, (Vector3 centre, string words)> _slipNow = new Dictionary<VillagerView, (Vector3, string)>();
        private readonly List<string> _slipJumps = new List<string>();
        private int _slipSteps;
        private float _slipStepMost;
        private string _slipStepMostAt;

        private void CheckSlipMotion()
        {
            if (_cam == null) return;
            if (_frame == _shotStart) _slipWas.Clear();
            var aspect = _cam.aspect > 0f ? _cam.aspect : FrameW / (float)FrameH;
            _slipNow.Clear();
            foreach (var v in VillagerView.Live)
            {
                if (v == null || !v.Speaking || v.SlipOpen < 1f) continue;
                var centre = v.SpeechCentre;
                var now = _cam.WorldToViewportPoint(centre);
                if (now.z <= _cam.nearClipPlane || now.x < 0f || now.x > 1f || now.y < 0f || now.y > 1f) continue;
                var caption = CaptionOf(v);
                var words = caption != null ? caption.text : null;
                if (_slipWas.TryGetValue(v, out var was) && was.words == words)
                {
                    var then = _cam.WorldToViewportPoint(was.centre);
                    if (then.z > _cam.nearClipPlane)
                    {
                        var step = SlipMotion.Step(then.x, then.y, now.x, now.y, aspect);
                        _slipSteps++;
                        var said = caption != null ? Snippet(caption) : "";
                        if (step > _slipStepMost)
                        {
                            _slipStepMost = step;
                            _slipStepMostAt = $"{_shotName}, frame {_frame}, {v.name}";
                        }
                        if (SlipMotion.Jumps(step))
                        {
                            var told = $"{_shotName}: {v.name}'s slip \"{said}\" moved {step:P1} of the frame's width in one frame (frame {_frame})";
                            _slipJumps.Add(told);
                            Debug.LogWarning($"[DemoCapture] Slip motion: fails the film: {told}.");
                        }
                    }
                }
                _slipNow[v] = (centre, words);
            }
            _slipWas.Clear();
            foreach (var kv in _slipNow) _slipWas[kv.Key] = kv.Value;
        }

        private void LogSlipMotion()
        {
            Debug.Log($"[DemoCapture] Slip motion: whole slips followed over {_slipSteps} frame steps, at most {_slipStepMost:P1} of the frame's width in one frame" +
                      $"{(_slipStepMostAt != null ? $" ({_slipStepMostAt})" : "")}; {_slipJumps.Count} moved more than {SlipMotion.MostShare:P0}" +
                      $"{(_slipJumps.Count > 0 ? ": " + string.Join("; ", _slipJumps) : "")}.");
        }

        /// <summary>The text's glyphs as a viewport rectangle (0..1 across the frame), from its four corners.</summary>
        private bool ScreenRect(TMP_Text t, out Rect rect)
        {
            rect = default;
            var b = t.textBounds;
            if (b.size.x <= 0f || b.size.y <= 0f) return false;
            float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
            for (var k = 0; k < 4; k++)
            {
                var local = new Vector3(k % 2 == 0 ? b.min.x : b.max.x, k < 2 ? b.min.y : b.max.y, 0f);
                var p = _cam.WorldToViewportPoint(t.transform.TransformPoint(local));
                if (p.z <= _cam.nearClipPlane) return false;
                x0 = Mathf.Min(x0, p.x); x1 = Mathf.Max(x1, p.x);
                y0 = Mathf.Min(y0, p.y); y1 = Mathf.Max(y1, p.y);
            }
            rect = Rect.MinMaxRect(x0, y0, x1, y1);
            return true;
        }

        /// <summary>Whether two rectangles overlap by more than a sliver (2% of the smaller one's size each way).</summary>
        private static bool Overlap(Rect a, Rect b)
        {
            var dx = Mathf.Min(a.xMax, b.xMax) - Mathf.Max(a.xMin, b.xMin);
            var dy = Mathf.Min(a.yMax, b.yMax) - Mathf.Max(a.yMin, b.yMin);
            return dx > 0.02f * Mathf.Min(a.width, b.width) && dy > 0.02f * Mathf.Min(a.height, b.height);
        }

        /// <summary>
        /// Notes a problem with a text on show. A run of sightings is kept by the shot, the text and the kind of problem
        /// alone; <paramref name="detail"/> (how much of it, where) changes from check to check, so it goes in the log
        /// lines but never in the key, or a problem that shifts a little would start a new run each time and never last.
        /// </summary>
        private void TextProblem(TMP_Text t, string kind, string problem, bool serious, string detail = null)
        {
            var key = $"{_shotName}: {kind} \"{Snippet(t)}\" {problem}";
            var told = detail != null ? $"{key} ({detail})" : key;
            _textCounts.TryGetValue(_shotName, out var n);
            _textCounts[_shotName] = n + 1;
            if (_textLogged.Add(key)) Debug.LogWarning($"[DemoCapture] Text: {told} (frame {_frame}).");
            if (!serious || !_textSeen.Add(key)) return;
            // In a shot's opening frames nothing is let pass: a flash of cut or colliding words fails the film at once.
            if (Opening)
            {
                var opening = key + $" in the first {OpeningFrames} frames after the cut";
                if (!_textLasting.Contains(opening))
                {
                    _textLasting.Add(opening);
                    Debug.LogWarning($"[DemoCapture] Text: on a cut, fails the film: {opening}{(detail != null ? $" ({detail})" : "")} (frame {_frame}, {_frame - _shotStart} after the cut).");
                }
            }
            _textRuns.TryGetValue(key, out var run);
            _textRuns[key] = ++run;
            // Seen on this many checks in a row: it has lasted (run - 1) * TextEvery + 1 frames at least.
            if ((run - 1) * TextEvery + 1 > LastingFrames && !_textLasting.Contains(key))
            {
                _textLasting.Add(key);
                Debug.LogWarning($"[DemoCapture] Text: lasting, fails the film: {told} (frames {_frame - (run - 1) * TextEvery} to {_frame}).");
            }
        }

        private static string Snippet(TMP_Text t)
        {
            var s = t.GetParsedText();
            if (string.IsNullOrEmpty(s)) s = t.text ?? "";
            s = s.Replace('\n', ' ').Trim();
            return s.Length > 32 ? s.Substring(0, 31) + "…" : s;
        }

        private void LogTextCheck()
        {
            var total = 0;
            var sb = new System.Text.StringBuilder();
            foreach (var kv in _textCounts)
            {
                total += kv.Value;
                sb.Append(sb.Length > 0 ? ", " : "").Append(kv.Key).Append(' ').Append(kv.Value);
            }
            var tall = _cropShots - _cropWide - _cropSquare - _cropPortrait - _cropFollowed;
            Debug.Log($"[DemoCapture] Vertical: {tall} of {_cropShots} shots cropped to 9:16 ({tall - _cropSlip - _cropSubject - _cropIsland916} " +
                      $"round all they show, {_cropSubject} round their subject, {_cropSlip} round a speech slip and its speaker, {_cropIsland916} round the island), " +
                      $"{_cropPortrait} cropped 4:5, {_cropSquare} cropped square ({_cropRoundIsland} of all these round the island, the page's prose let go whole; " +
                      $"{_cropWideHold} keeping at least {CropIslandHoldWide:P1} of a wide island, {_cropByWord} letting the page's prose go word by word), " +
                      $"{_cropFollowed} following their subject across the frame, " +
                      $"{_cropWide} letterboxed whole (at most {VerticalMostWide} to pass); no crop cuts a word; " +
                      $"{_cropSubjects} with a declared subject, kept whole ({_cropSubjectAlone} round it alone, the island let go); " +
                      $"{_cropIslandShots} held the island whole, and their crops kept at least {_cropIslandLeast:P0} of it " +
                      $"(at least {CropIslandKept:P0} to pass, {CropIslandKeptWide:P0} for a 4:5 or square crop); " +
                      $"{_cropHousesNudged} slid off a building they cut, {_cropHousesLeftCut} still showing one cut.");
            if (_cropShots != _cropFinished)
            {
                var what = $"vertical: {_cropFinished} shots cropped but {_cropShots} reported";
                Debug.LogWarning($"[DemoCapture] {what}.");
                _subjectFailures.Add(what);
            }
            if (_cropWide > VerticalMostWide)
            {
                var what = $"vertical: {_cropWide} of {_cropShots} shots letterboxed whole, over {VerticalMostWide}";
                Debug.LogWarning($"[DemoCapture] {what}.");
                _subjectFailures.Add(what);
            }
            Debug.Log($"[DemoCapture] Text check: {total} problem sightings in {_textChecks} checked frames ({_textLogged.Count} distinct)" +
                      $"{(total > 0 ? ": " + sb : "")}; {_slipsHushed} cut slips taken down; labels: {_labelsPlanned} kept off for whole shots, " +
                      $"{_labelsKeptDown} kept down as they appeared, {_labelsDropped} taken down mid-shot" +
                      $"{(_labelDrops.Count > 0 ? " (" + string.Join("; ", _labelDrops) + ")" : "")}; " +
                      $"words looked for behind the world {_hiddenChecks} times, partly hidden {_hiddenSeen} times; " +
                      $"{_textLasting.Count} lasted more than {LastingFrames} frames or showed in a shot's first {OpeningFrames}{(_textLasting.Count > 0 ? ": " + string.Join("; ", _textLasting) : "")}.");
            Debug.Log($"[DemoCapture] Rain: drops looked for in front of slips' words on {_rainChecks} checks; {_rainUnder} sightings of a drop in front of a word " +
                      $"drawn under the slip's paper, {_rainOver} drawn over the words.");
        }

        private void Still(string name) => Write(_stillRt, _stillTex, Path.Combine(_stills, name + ".png"), jpg: false);

        // ---- the vertical cut's crop -------------------------------------------------------------------------
        // The 9:16 copy (capture.yml) is cut from the 16:9 frames shot by shot. For each cut (each line of shots.txt)
        // crops.txt holds where to crop it, from what the shot keeps in view across all its checked frames, as spans
        // across the frame (VerticalCrop). First choice, "view": the camera's aim (the middle of the frame, AimHalf either
        // side) and every text on show. A shot that never keeps the book in frame (a close-up) and is too wide for that
        // lets the page's words at its edges go: it is cropped round its "subject", the aim with the world's own words (a
        // "!", a sign's name), the cards and any speech slip with its speaker; or, with a slip up, round the "slip": the
        // slip's paper and its speaker's figure, with the cards if the window still holds them, letting the island's far
        // side go too (round 21's vertical letterboxed 19 of 28 shots, the gaze, reply and faith closes among them). The
        // window slides as far as it may to cut no other word in half. A shot no window holds, a book wide or a slip far
        // from its speaker, keeps the whole frame letterboxed over a blur ("wide"). Each line: "label start end crop
        // centre why" (centre 0 to 1 across, why "view", "subject" or "slip"), "label start end square centre" (no 9:16
        // window holds it but a square one does: SquareShare) or "label start end wide".
        // Round 11's vertical was the 16:9 frame letterboxed for the whole film.
        // The world is kept too: wherever the 16:9 frame holds the island's box whole (CropIslandKept of it each way), the
        // island, and a standing rainbow held whole, are part of every choice's keep, so a book wide whose words and island
        // can't share a window is letterboxed whole (round 23's square crops kept the page's words and cut the island off:
        // the night wide, the Glass Reef's rise and the end page). A crop that would still keep less than CropIslandKept of
        // the island's box in any of those frames fails the film.
        // Round 24's vertical letterboxed 17 of 30 shots that way, the world a band a third of the phone high, and its square
        // crops cut two words ("le" of the outpost's sign, "ge / opes" of the stretch's sentence). Now a shot whose words and
        // island can't share a window is cropped round the island ("island", "portrait" 4:5 or "square"), CropIslandHold of
        // it kept in every frame, the world's own words and slips whole and the page's prose kept or let go whole; no crop of
        // any kind may cut a word (Clean), and more than VerticalMostWide letterboxed shots fail the film, each one warned
        // with its reason. Lines may also read "label start end portrait centre".
        // Round 26's crops let a shot's point go to keep its island: the chronicle cropped round the island without its day
        // entries, and the end letterboxed its name to 15 px. A shot may now declare a subject (CropSubject) that its crop
        // keeps whole, round it alone if no crop holds it with the island, or following it frame by frame (several lines
        // for one shot); a crop that lets a declared subject go fails the film.

        /// <summary>A 9:16 crop of the full frame height, as a share of the frame's width.</summary>
        private const float CropShare = FrameH * 9f / 16f / FrameW;
        /// <summary>
        /// A square crop of the full frame height, as a share of the frame's width: the second choice for a shot no 9:16
        /// window holds. It fills the vertical cut's full width, 1080 by 1080 over the blur, where the whole 16:9 frame
        /// letterboxed fills 1080 by 608 (round 22's vertical letterboxed 17 of 28 shots, nearly every book wide and close
        /// among them, though most keep under 0.55 of the frame's width).
        /// </summary>
        private const float SquareShare = FrameH / (float)FrameW;
        /// <summary>
        /// A 4:5 crop of the full frame height, as a share of the frame's width: between the two, for a book wide whose
        /// island and its page's prose sit too close for a square window to leave the prose out whole. It fills 1080 by
        /// 1350 of the vertical cut, over the blur.
        /// </summary>
        private const float PortraitShare = FrameH * 4f / 5f / FrameW;
        /// <summary>
        /// The share of the island's box (in every frame that held it whole) a crop round the island keeps: over
        /// CropIslandKept, the gate's, so a crop chosen round the island never fails it.
        /// </summary>
        private const float CropIslandHold = 0.92f;
        /// <summary>
        /// The share of the island's box a 4:5 or square crop round the island keeps when CropIslandHold won't go: a close
        /// whose island stands 0.64 or 0.65 of the frame wide (round 25's rain and rainbow closes, letterboxed) loses its
        /// sea ring's rim on the sides, every word and slip and its speaker still whole. Over CropIslandKeptWide, the gate's
        /// for those crops, so such a crop never fails it.
        /// </summary>
        private const float CropIslandHoldWide = 0.855f;
        /// <summary>
        /// The most shots of the film the vertical cut may letterbox whole, or the film fails. Round 25's film letterboxed 10
        /// of 30 under a gate of 12, each with its reason: the atlas's opening wide (no island, words across both pages), the
        /// whisper's fan of cards and the outpost's sign and slip (no crop holds them and leaves the rest out whole), the
        /// shrine and night closes (islands 0.78 and 0.69 of the frame), the rain and rainbow closes (0.64 and 0.65), and
        /// three book wides whose sentence stands over the island (creation, living, the Glass Reef's rise). Since round 26
        /// a crop sees each text where each check saw it (not one span over the whole shot), a 4:5 or square crop may keep
        /// CropIslandHoldWide of a wide island, and the page's prose may be let go word by word, which can only free crops
        /// the round before found: the rain and rainbow closes should crop square, and some of the book wides; no shot that
        /// cropped and is filmed as before can come to letterbox. Two are not filmed as before: the more worlds' turn shots
        /// now pan onto the desk (PanOntoDesk), which carries their island toward the frame's right side (round 25 cropped
        /// them 4:5 and 9:16; a 4:5 or square crop still holds the island there). So the gate is the round's own count, 10,
        /// with the two or three shots this round should free to spare for them. Since round 19 a turn shot whose leaf no
        /// window can follow is letterboxed too (round 18 letterboxed 8, and its two such turns cropped to an empty page),
        /// and so is the bridge, which no crop holds (CropWholeNext): 11, each one named in the log. Back to 10 once the
        /// rainbow close was cropped round its speaker's slip and the whole arc (Dec 27 film: 10 letterboxed).
        /// </summary>
        private const int VerticalMostWide = 10;
        private const float CropMargin = 0.015f;
        private const float AimHalf = 0.06f;
        /// <summary>A speaker's figure is kept this many foot radii either side of its middle (arms, a tool in hand).</summary>
        private const float CropBodyReach = 1.6f;
        /// <summary>The share of the island's box, each way, inside the frame for it to count as whole, and inside a crop to pass.</summary>
        private const float CropIslandKept = 0.9f;
        /// <summary>
        /// The gate's floor for a 4:5 or square crop (CropIslandHoldWide): lowered from CropIslandKept in round 26, for those
        /// crops only, so a close whose island is wider than a square crop can keep 90% of is cropped and not letterboxed.
        /// A 9:16 crop is still held to CropIslandKept.
        /// </summary>
        private const float CropIslandKeptWide = 0.85f;
        private string _cropLabel;
        private int _cropStart = -1, _cropShots, _cropWide, _cropSlip, _cropSubject, _cropSquare, _cropPortrait, _cropIsland916, _cropRoundIsland;
        private float _cropMin, _cropMax;
        private bool _cropBook;   // the shot kept the book in frame (FitBook) at some point: its page words are its subject
        // What the shot showed, as spans across the frame over all its checked frames: speech slips' paper with their
        // speakers, the cards, every other text that is not the page's own, and each text on its own (to cut none in half).
        private CropSpan _cropSlips, _cropCards, _cropWorld;
        // The island, with a standing rainbow, over the checked frames that hold it whole; and the island's span in each.
        private CropSpan _cropIsland;
        private readonly List<CropSpan> _cropIslandSeen = new List<CropSpan>();
        // A rainbow held whole over the island, over the shot (kept by a crop round the island as the island is), and
        // what such a crop holds: the island in each frame and the rainbow.
        private CropSpan _cropArc = CropSpan.None;
        private readonly List<CropSpan> _cropHeld = new List<CropSpan>();
        private readonly List<Vector3> _cropIslandPoints = new List<Vector3>();
        private int _cropIslandShots;
        private float _cropIslandLeast = 1f;
        // Every text the shot showed, as the checks saw it, each check's span swept over the one before it (so a text moving
        // between checks is covered where it went): whole ("pieces"), and with the page's prose word by word ("word pieces").
        // Round 25 kept one span per text over the whole shot, so a sentence the camera carried across the frame counted as
        // wide as all the places it had been, and a crop round the island had to cut it or leave it out over all of them.
        private readonly Dictionary<TMP_Text, (int check, CropSpan span, List<CropSpan> words)> _cropLast =
            new Dictionary<TMP_Text, (int, CropSpan, List<CropSpan>)>();
        private readonly List<CropSpan> _cropOthers = new List<CropSpan>();
        private readonly List<CropSpan> _cropWordOthers = new List<CropSpan>();
        private readonly HashSet<long> _cropOtherKeys = new HashSet<long>();
        private readonly HashSet<long> _cropWordKeys = new HashSet<long>();
        private readonly List<Worldsmith.Core.Design.VerticalCrop.Glyph> _cropGlyphs = new List<Worldsmith.Core.Design.VerticalCrop.Glyph>();
        private int _cropWideHold, _cropByWord;
        // Shots whose vertical crop was worked out; each must end in a report line (round 17: six shots had none).
        private int _cropFinished;

        /// <summary>
        /// A shot's declared subject for the vertical cut: the texts its crop must keep whole, or the film fails. Round 26's
        /// vertical cropped the chronicle 4:5 round its island and let the page's day entries go, so its 4.5 s chronicle was
        /// an island with none of the writing the shot is for; and it letterboxed the end, its last image a band with the
        /// name 15 px tall. A crop keeps the subject with the island where one window holds both; else round the subject
        /// alone, the island let go; else, for a subject the camera carries across the frame (<see cref="Follow"/>: the end's
        /// name as the camera draws back), a window that follows it frame by frame (VerticalCrop.TryFollow), one tier (9:16,
        /// 4:5 or square, the tightest that holds it) over the first <see cref="FollowSwitch"/> frames, the camera moving,
        /// and one over the rest, the camera still; else the shot is letterboxed whole, the subject kept.
        /// </summary>
        private sealed class CropSubject
        {
            public string What;
            public Func<TMP_Text, bool> Is;
            public TMP_Text Follow;
            public int FollowSwitch = -1;
            /// <summary>A subject that is no text (a turning leaf): its span across the frame on the frame about to be
            /// written, CropSpan.None where it is not on show. The crop follows it frame by frame (FollowSpotCrop).</summary>
            public Func<CropSpan> Spot;
            /// <summary>A shot kept whole, letterboxed, for the reason given (CropWholeNext).</summary>
            public bool Whole;
        }

        private CropSubject _cropSubjectNext, _cropSubjectNow;
        private CropSpan _cropSubjectSpan = CropSpan.None;
        // The followed subject frame by frame, as written: its span across the frame (nothing where it is not on show), the
        // other texts' spans (from the last text check's texts, measured on this frame), and its line's height.
        private readonly List<CropSpan> _cropFollowKeep = new List<CropSpan>();
        private readonly List<IReadOnlyList<CropSpan>> _cropFollowOthers = new List<IReadOnlyList<CropSpan>>();
        private readonly List<float> _cropFollowTall = new List<float>();
        private readonly List<CropSpan> _cropFollowIsland = new List<CropSpan>();
        private int _cropSubjects, _cropSubjectAlone, _cropFollowed;
        /// <summary>The least height, as a share of the vertical's, a followed name should stand at in its last frame.</summary>
        private const float VerticalNameLeast = 0.03f;

        /// <summary>Declares the next shot's subject for its vertical crop; the next StartCrop takes it up for that shot.</summary>
        private void CropSubjectNext(string what, Func<TMP_Text, bool> isIt, TMP_Text follow = null, float followSwitchSeconds = -1f)
        {
            _cropSubjectNext = new CropSubject
            {
                What = what, Is = isIt, Follow = follow,
                FollowSwitch = followSwitchSeconds < 0f ? -1 : Mathf.RoundToInt(followSwitchSeconds * Fps),
            };
        }

        /// <summary>
        /// Declares the next shot's subject as something that is no text, followed by the vertical crop frame by frame:
        /// <paramref name="spot"/> gives its span across the frame on each frame (CropSpan.None where it is not on show).
        /// </summary>
        private void CropSpotNext(string what, Func<CropSpan> spot)
        {
            _cropSubjectNext = new CropSubject { What = what, Spot = spot };
        }

        /// <summary>
        /// Keeps the next shot whole in the vertical, letterboxed: <paramref name="what"/> says what no crop can hold. For a shot
        /// whose point runs across the whole frame (the bridge: the island on the left, the far table on the right, the
        /// crossing between them), where any crop shows one end and cuts the thing the shot is about.
        /// </summary>
        private void CropWholeNext(string what)
        {
            _cropSubjectNext = new CropSubject { What = what, Whole = true };
        }

        /// <summary>Notes the followed subject (and the other texts) on the frame about to be written.</summary>
        private void NoteCropFollow()
        {
            var t = _cropSubjectNow != null ? _cropSubjectNow.Follow : null;
            var spot = _cropSubjectNow != null ? _cropSubjectNow.Spot : null;
            if (_cropStart < 0 || t == null && spot == null) return;
            var keep = CropSpan.None;
            var tall = 0f;
            if (spot != null) keep = spot().InFrame();
            else if (Showing(t) && ScreenRect(t, out var r) && r.yMax >= 0f && r.yMin <= 1f)
            {
                keep = new CropSpan(r.xMin, r.xMax).InFrame();
                tall = LineTall(t);
            }
            var others = new List<CropSpan>();
            foreach (var (text, _, _) in _shown)
            {
                if (text == null || text == t || !Showing(text) || !ScreenRect(text, out var o) || o.yMax < 0f || o.yMin > 1f) continue;
                var span = new CropSpan(o.xMin, o.xMax).InFrame();
                if (!span.Empty) others.Add(span);
            }
            _cropFollowKeep.Add(keep);
            _cropFollowOthers.Add(others);
            _cropFollowTall.Add(tall);
            _cropFollowIsland.Add(IslandPoints(_cropIslandPoints) && WholeSpan(_cropIslandPoints, out var isl) ? isl.InFrame() : CropSpan.None);
        }

        /// <summary>Ends the crop of the shot before (if any) and starts one for the shot <paramref name="label"/> from this frame.</summary>
        private void StartCrop(string label)
        {
            FinishCrop();
            _cropSubjectNow = _cropSubjectNext;
            _cropSubjectNext = null;
            _cropSubjectSpan = CropSpan.None;
            _cropFollowKeep.Clear();
            _cropFollowOthers.Clear();
            _cropFollowTall.Clear();
            _cropFollowIsland.Clear();
            _cropLabel = label;
            _cropStart = _frame;
            _cropMin = 0.5f - AimHalf;
            _cropMax = 0.5f + AimHalf;
            _cropBook = false;
            _cropSlips = _cropCards = _cropWorld = _cropIsland = _cropArc = CropSpan.None;
            _cropIslandSeen.Clear();
            _cropLast.Clear();
            _cropOthers.Clear();
            _cropWordOthers.Clear();
            _cropOtherKeys.Clear();
            _cropWordKeys.Clear();
            _cropHouses.Clear();
            _cropHouseKeys.Clear();
            EdgeBuildings(_cropHouseBoxes);
        }

        // The island's buildings over the shot, each check's span across the frame as the camera stood (not clipped to the
        // frame, so one the film's own frame cuts is known cut): round 30's bridge crop cut the island's houses at its edge.
        private readonly List<(string name, Bounds box)> _cropHouseBoxes = new List<(string name, Bounds box)>();
        private readonly List<CropSpan> _cropHouses = new List<CropSpan>();
        private readonly HashSet<long> _cropHouseKeys = new HashSet<long>();
        private readonly List<Vector3> _cropHousePoints = new List<Vector3>();
        private int _cropHousesNudged, _cropHousesLeftCut;

        /// <summary>Adds each building's span across the frame, as the camera stands, to the shot's houses.</summary>
        private void NoteCropHouses()
        {
            foreach (var (_, b) in _cropHouseBoxes)
            {
                _cropHousePoints.Clear();
                AddCorners(b, _cropHousePoints);
                if (!ViewRect(_cropHousePoints, out var r) || r.width <= 1e-5f || r.yMax < 0f || r.yMin > 1f || r.xMax <= 0f || r.xMin >= 1f) continue;
                var key = (long)Mathf.RoundToInt(r.xMin * 1000f) * 100003L + Mathf.RoundToInt(r.xMax * 1000f);
                if (_cropHouseKeys.Add(key)) _cropHouses.Add(new CropSpan(r.xMin, r.xMax));
            }
        }

        /// <summary>Widens the shot's spans by every text on show this check (the part of it inside the frame) and every slip up.</summary>
        /// <summary>A page's own words a shot is about (the end's close on the name), kept whole in its crop like the world's.</summary>
        private TMP_Text _cropKeepText;

        private void NoteCrop()
        {
            if (_cropStart < 0) return;
            NoteCropHouses();
            foreach (var (text, rect, kind) in _shown)
            {
                var x0 = Mathf.Clamp01(rect.xMin);
                var x1 = Mathf.Clamp01(rect.xMax);
                if (x1 <= x0 || rect.yMax < 0f || rect.yMin > 1f) continue;
                _cropMin = Mathf.Min(_cropMin, x0);
                _cropMax = Mathf.Max(_cropMax, x1);
                var span = new CropSpan(x0, x1);
                NoteCropPieces(text, span);
                if (_cropSubjectNow != null && _cropSubjectNow.Is != null && _cropSubjectNow.Is(text)) _cropSubjectSpan = _cropSubjectSpan.With(span);
                if (kind == "card") _cropCards = _cropCards.With(span);
                else if (kind == "text" && (!OfThePage(text) || text == _cropKeepText)) _cropWorld = _cropWorld.With(span);
            }
            // Each slip up and at least partly in the frame, whole (TrySlipCorners: where it stands whole, also while it
            // rolls), and its speaker's figure.
            foreach (var v in VillagerView.Live)
            {
                if (v == null || !v.Speaking || !v.TrySlipCorners(_slipCorners)) continue;
                var slip = CropSpan.None;
                var behind = false;
                foreach (var c in _slipCorners)
                {
                    var p = _cam.WorldToViewportPoint(c);
                    if (p.z <= _cam.nearClipPlane) { behind = true; break; }
                    slip = slip.With(new CropSpan(p.x, p.x));
                }
                if (behind || slip.Max <= 0f || slip.Min >= 1f) continue;
                _cropSlips = _cropSlips.With(slip.InFrame()).With(FigureSpan(v).InFrame());
            }
            // The island where the frame holds its box whole, and a standing rainbow held whole over it.
            if (IslandPoints(_cropIslandPoints) && WholeSpan(_cropIslandPoints, out var island))
            {
                _cropIsland = _cropIsland.With(island);
                _cropIslandSeen.Add(island);
            }
            if (ArcPoints(Arc(), _cropIslandPoints) && WholeSpan(_cropIslandPoints, out var arc))
            {
                _cropIsland = _cropIsland.With(arc);
                _cropArc = _cropArc.With(arc);
            }
        }

        /// <summary>
        /// Adds a text as this check sees it to the shot's pieces (VerticalCrop's others): whole, swept over its span at the
        /// check before when it was on show then too; and, for the page's prose (ProseOfThePage), word by word, each word swept
        /// the same way. A text whose words can't be measured counts whole in both lists.
        /// </summary>
        private void NoteCropPieces(TMP_Text text, CropSpan span)
        {
            var had = _cropLast.TryGetValue(text, out var last) && last.check == _textChecks - 1;
            AddCropPiece(_cropOthers, _cropOtherKeys, had ? span.With(last.span) : span);
            List<CropSpan> words = null;
            if (ProseOfThePage(text) && TextWords(text, out var now))
            {
                words = now;
                for (var i = 0; i < words.Count; i++)
                    AddCropPiece(_cropWordOthers, _cropWordKeys,
                                 had && last.words != null && i < last.words.Count ? words[i].With(last.words[i]) : words[i]);
            }
            else AddCropPiece(_cropWordOthers, _cropWordKeys, had ? span.With(last.span) : span);
            _cropLast[text] = (_textChecks, span, words);
        }

        /// <summary>Adds a span to a list of pieces once (to a ten-thousandth of the frame), clipped to the frame.</summary>
        private static void AddCropPiece(List<CropSpan> into, HashSet<long> keys, CropSpan span)
        {
            var s = span.InFrame();
            if (s.Empty || s.Width <= 1e-4f) return;
            var key = (long)Mathf.RoundToInt(s.Min * 10000f) * 100003L + Mathf.RoundToInt(s.Max * 10000f);
            if (keys.Add(key)) into.Add(s);
        }

        /// <summary>
        /// The page's prose, which a crop round the island may let go a word at a time: the page's sentence, help and notes
        /// and the coach's hint. Not the world's name in the footer, the day, the tabs' labels, or the words the end closes
        /// on (_cropKeepText), which are kept or let go whole.
        /// </summary>
        private bool ProseOfThePage(TMP_Text t)
        {
            if (t == null || t == _cropKeepText || !OfThePage(t)) return false;
            if (t.GetComponentInParent<CoachView>() != null) return true;
            var n = t.name;
            return n == "Left text" || n == "Help" || n == "Note" || n == "Note (right page)";
        }

        /// <summary>
        /// Each word of a text across the frame (VerticalCrop.Words), from its glyphs' corners; false when it has no glyphs
        /// or any corner is behind the camera.
        /// </summary>
        private bool TextWords(TMP_Text t, out List<CropSpan> words)
        {
            words = null;
            var info = t.textInfo;
            if (info == null || info.characterInfo == null) return false;
            _cropGlyphs.Clear();
            var count = Mathf.Min(info.characterCount, info.characterInfo.Length);
            var tr = t.transform;
            for (var i = 0; i < count; i++)
            {
                var c = info.characterInfo[i];
                if (!c.isVisible)
                {
                    _cropGlyphs.Add(new Worldsmith.Core.Design.VerticalCrop.Glyph(' ', c.lineNumber, CropSpan.None));
                    continue;
                }
                var span = CropSpan.None;
                foreach (var corner in new[] { c.bottomLeft, c.topLeft, c.topRight, c.bottomRight })
                {
                    var p = _cam.WorldToViewportPoint(tr.TransformPoint(corner));
                    if (p.z <= _cam.nearClipPlane) return false;
                    span = span.With(new CropSpan(p.x, p.x));
                }
                _cropGlyphs.Add(new Worldsmith.Core.Design.VerticalCrop.Glyph(c.character, c.lineNumber, span));
            }
            if (_cropGlyphs.Count == 0) return false;
            words = new List<CropSpan>();
            Worldsmith.Core.Design.VerticalCrop.Words(_cropGlyphs, words);
            return words.Count > 0;
        }

        /// <summary>
        /// The island's box in the world: its sea sheet's coast at the page, its top sheet's coast at the top, every fourth
        /// segment, and its landmark's box; false with no island built and on show.
        /// </summary>
        private bool IslandPoints(List<Vector3> into)
        {
            into.Clear();
            var island = _app.director != null ? _app.director.island : null;
            var shape = island != null ? island.Shape : null;
            if (shape == null || shape.Top == null || shape.Sea == null || !island.gameObject.activeInHierarchy
                || island.GetComponentInChildren<Renderer>() == null) return false;
            var t = island.transform;
            for (var i = 0; i < shape.Top.Length; i += 4)
            {
                var a = Worldsmith.Core.Design.IslandShape.AngleOf(i);
                var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * island.islandSize;
                into.Add(t.TransformPoint(dir * shape.Sea[i]));
                into.Add(t.TransformPoint(dir * shape.Top[i] + Vector3.up * island.TopY));
            }
            if (island.LandmarkBox(out var box)) AddCorners(box, t, into);
            return true;
        }

        /// <summary>
        /// The points' span across the frame, when the frame holds their box whole: all in front of the camera and at
        /// least CropIslandKept of their box inside the frame across and up.
        /// </summary>
        private bool WholeSpan(List<Vector3> points, out CropSpan span)
        {
            span = CropSpan.None;
            float y0 = float.MaxValue, y1 = float.MinValue;
            foreach (var w in points)
            {
                var p = _cam.WorldToViewportPoint(w);
                if (p.z <= _cam.nearClipPlane) return false;
                span = span.With(new CropSpan(p.x, p.x));
                y0 = Mathf.Min(y0, p.y);
                y1 = Mathf.Max(y1, p.y);
            }
            var up = new CropSpan(y0, y1);
            return !span.Empty && span.Width > 0f && up.Width > 0f
                   && span.InFrame().Width >= CropIslandKept * span.Width && up.InFrame().Width >= CropIslandKept * up.Width;
        }

        /// <summary>Whether a text is the book's own (its page words, tabs, footer) or the coach's hint on the page.</summary>
        private static bool OfThePage(TMP_Text t) => t.GetComponentInParent<BookView>() != null || t.GetComponentInParent<CoachView>() != null;

        /// <summary>A villager's figure across the frame: feet to head, CropBodyReach foot radii either side.</summary>
        private CropSpan FigureSpan(VillagerView v)
        {
            var span = CropSpan.None;
            var reach = _cam.transform.right * (v.FootRadius * CropBodyReach);
            var feet = v.transform.position;
            var head = v.HeadTop;
            for (var i = 0; i < 4; i++)
            {
                var p = _cam.WorldToViewportPoint((i < 2 ? feet : head) + (i % 2 == 0 ? reach : -reach));
                if (p.z <= _cam.nearClipPlane) continue;
                span = span.With(new CropSpan(p.x, p.x));
            }
            return span;
        }

        /// <summary>Writes the shot now ending to crops.txt: its first and last frames (the last not included) and its crop.</summary>
        private void FinishCrop()
        {
            if (_cropStart < 0) return;
            var start = _cropStart;
            _cropStart = -1;
            if (_frame <= start) return;
            _cropFinished++;
            // Every choice keeps the island wherever the frame held it whole (nothing where it never did).
            var world = _cropIsland.InFrame();
            var view = new CropSpan(_cropMin, _cropMax).With(world);
            var aim = new CropSpan(0.5f - AimHalf, 0.5f + AimHalf).With(world);
            // The world's own words (a sign, the name the end is about, the cards) and every slip with its speaker: kept
            // whole in any crop round the island. The island in each frame that held it whole, and a rainbow held whole.
            var must = _cropWorld.With(_cropSlips).With(_cropCards);
            // A declared subject (CropSubject) is kept whole by every choice below that keeps the island too; failing
            // those, a crop round it alone lets the island go; failing that, a followed subject is followed.
            // A subject that is no text (the turn's leaf, carrying the old world over) is followed frame by frame first.
            if (_cropSubjectNow != null && _cropSubjectNow.Whole)
            {
                Debug.Log($"[DemoCapture] Vertical: {_cropLabel} letterboxed: {_cropSubjectNow.What} runs across the whole frame, and any crop would cut it.");
                _cropShots++;
                _cropWide++;
                File.AppendAllText(Path.Combine(Path.GetDirectoryName(_frames), "crops.txt"), $"{_cropLabel} {start} {_frame} wide\n");
                _cropSubjectNow = null;
                return;
            }
            // Where no window follows it, the shot is letterboxed whole: round 18's judges saw the vertical's turns fall back
            // to a crop round where the island had stood, an empty page with its compass rose once the leaf lifted the old
            // world away. The whole frame keeps the turn, smaller.
            if (_cropSubjectNow != null && _cropSubjectNow.Spot != null)
            {
                if (FollowSpotCrop(start)) return;
                Debug.Log($"[DemoCapture] Vertical: {_cropLabel} letterboxed: no window follows {_cropSubjectNow.What}, and a crop round " +
                          "where the island stood would show the page it leaves empty.");
                _cropShots++;
                _cropWide++;
                File.AppendAllText(Path.Combine(Path.GetDirectoryName(_frames), "crops.txt"), $"{_cropLabel} {start} {_frame} wide\n");
                _cropSubjectNow = null;
                return;
            }
            var subject = _cropSubjectNow != null ? _cropSubjectSpan.InFrame() : CropSpan.None;
            var hasSubject = !subject.Empty;
            var subj = hasSubject ? subject : CropSpan.None;
            if (hasSubject) { must = must.With(subject); _cropSubjects++; }
            else if (_cropSubjectNow != null)
                Debug.LogWarning($"[DemoCapture] Vertical: {_cropLabel}'s subject, {_cropSubjectNow.What}, was never seen in the frame to crop round.");
            var subjectAlone = false;
            _cropHeld.Clear();
            _cropHeld.AddRange(_cropIslandSeen);
            if (!_cropArc.Empty) _cropHeld.Add(_cropArc);
            // Tightest first: 9:16, then 4:5, then square. In each, round all it keeps in view; for a close-up round its
            // subject or its slip and speaker; then round the island, the page's prose let go whole (a book wide whose page
            // words and island can't share the window: round 24 letterboxed 17 of 30 shots, every book wide among them, to a
            // band a third of the phone's height). No crop may cut a word in half (round 24's outpost sign read "le", the
            // stretch's sentence "ge / opes"): a word is kept whole or left out whole, or the shot is letterboxed.
            string why = null;
            var share = CropShare;
            var centre = 0.5f;
            for (var tier = 0; tier < 3 && why == null; tier++)
            {
                share = tier == 0 ? CropShare : tier == 1 ? PortraitShare : SquareShare;
                var kind = tier == 0 ? null : tier == 1 ? "portrait" : "square";
                if (Clean(VerticalCrop.TryCentre(view, share, CropMargin, _cropOthers, out centre), centre, share)) { why = kind ?? "view"; break; }
                if (!_cropBook)
                {
                    // A close-up: round its subject (the aim, the world's own words, the cards, any slip and speaker), the
                    // page's words let go; with a slip up, round the slip and its speaker with the cards, then alone.
                    var slips = _cropSlips.With(world).With(subj);
                    if (Clean(VerticalCrop.TryCentre(slips.With(aim).With(_cropWorld).With(_cropCards), share, CropMargin, _cropOthers, out centre), centre, share))
                    {
                        why = kind ?? (_cropSlips.Empty ? "subject" : "slip");
                        break;
                    }
                    if (!_cropSlips.Empty && (Clean(VerticalCrop.TryCentre(slips.With(_cropCards), share, CropMargin, _cropOthers, out centre), centre, share)
                                              || Clean(VerticalCrop.TryCentre(slips, share, CropMargin, _cropOthers, out centre), centre, share)))
                    {
                        why = kind ?? "slip";
                        break;
                    }
                }
                if (_cropIslandSeen.Count > 0 && VerticalCrop.TryHold(must, _cropHeld, CropIslandHold, share, CropMargin, _cropOthers, out centre))
                {
                    why = kind ?? "island";
                    _cropRoundIsland++;
                }
            }
            // Round 25 still letterboxed 10 of 30 shots this way: closes whose island stands wider than a square crop can
            // keep 92% of (the rain and rainbow closes, 0.64 and 0.65 of the frame), and book wides whose sentence stands over
            // the island (creation, living, the Glass Reef's rise: "every crop that keeps the island would cut a word in
            // half"). Then, in turn: a 4:5 or square crop round the island keeping CropIslandHoldWide of it, every word and
            // slip still whole or out whole; then the same with the page's prose let go a word at a time (each word kept
            // whole or left out whole, never cut), round the island at CropIslandHold and then CropIslandHoldWide, and for a
            // close-up round its subject or its slip. A world's own words, a slip and its speaker are never let go.
            var others = _cropOthers;
            var hold = CropIslandHold;
            var byWord = false;
            for (var pass = 0; pass < 2 && why == null; pass++)
            {
                var pieces = pass == 0 ? _cropOthers : _cropWordOthers;
                for (var step = pass == 0 ? 3 : 0; step < 6 && why == null; step++)
                {
                    // Steps: 9:16, 4:5 and square at CropIslandHold, then 4:5 and square at CropIslandHoldWide.
                    var tier = step < 3 ? step : step - 2;
                    if (step >= 3 && tier == 0) continue;
                    share = tier == 0 ? CropShare : tier == 1 ? PortraitShare : SquareShare;
                    var kind = tier == 0 ? null : tier == 1 ? "portrait" : "square";
                    var keep = step < 3 ? CropIslandHold : CropIslandHoldWide;
                    if (pass == 1 && step < 3 && !_cropBook)
                    {
                        var slips = _cropSlips.With(world).With(subj);
                        if (Clean(VerticalCrop.TryCentre(slips.With(aim).With(_cropWorld).With(_cropCards), share, CropMargin, pieces, out centre), centre, share, pieces)
                            || !_cropSlips.Empty && (Clean(VerticalCrop.TryCentre(slips.With(_cropCards), share, CropMargin, pieces, out centre), centre, share, pieces)
                                                     || Clean(VerticalCrop.TryCentre(slips, share, CropMargin, pieces, out centre), centre, share, pieces)))
                        {
                            why = kind ?? (_cropSlips.Empty ? "subject" : "slip");
                            others = pieces;
                            byWord = true;
                            break;
                        }
                    }
                    if (_cropIslandSeen.Count == 0 || !VerticalCrop.TryHold(must, _cropHeld, keep, share, CropMargin, pieces, out centre)) continue;
                    why = kind ?? "island";
                    _cropRoundIsland++;
                    others = pieces;
                    hold = keep;
                    byWord = pass == 1;
                }
            }
            // Round 26 let the chronicle's day entries go for its island. A shot with a declared subject that no crop above
            // holds with the island is cropped round the subject alone, the island let go: with the world's own words and
            // slips where a window holds them too, then with its slips, then alone; tightest first; every other word kept
            // whole or left out whole, the page's prose word by word if it must.
            for (var k = 0; k < 3 && why == null && hasSubject; k++)
            {
                var keep = k == 0 ? subject.With(_cropWorld).With(_cropSlips) : k == 1 ? subject.With(_cropSlips) : subject;
                // A standing rainbow is never let go with the island: a subject crop holds the whole arc too, or the shot
                // stays letterboxed (round 22's judges asked for the rainbow close cropped round its arc and its speaker).
                keep = keep.With(_cropArc);
                for (var tier = 0; tier < 3 && why == null; tier++)
                {
                    share = tier == 0 ? CropShare : tier == 1 ? PortraitShare : SquareShare;
                    for (var pass = 0; pass < 2; pass++)
                    {
                        var pieces = pass == 0 ? _cropOthers : _cropWordOthers;
                        if (!Clean(VerticalCrop.TryCentre(keep, share, CropMargin, pieces, out centre), centre, share, pieces)) continue;
                        why = tier == 0 ? "subject" : tier == 1 ? "portrait" : "square";
                        others = pieces;
                        byWord = pass == 1;
                        subjectAlone = true;
                        _cropSubjectAlone++;
                        break;
                    }
                }
            }
            // Round 30's bridge crop cut the island's houses at its edge. A crop that shows a building cut (by its own edge,
            // or one the film's frame cuts that it reaches) is slid to the place nearest it that shows fewer cut, where that
            // place still holds whole all the chosen crop held whole, keeps as much of the island and cuts no word.
            var housesNote = "";
            if (why != null && share < 1f && _cropHouses.Count > 0)
            {
                var half0 = share * 0.5f;
                var cutBefore = VerticalCrop.ShownCut(centre, half0, _cropHouses);
                if (cutBefore > 0)
                {
                    var keepAll = CropSpan.None;
                    foreach (var part in new[] { must, subject, _cropSlips, _cropCards, _cropWorld, view, aim })
                        if (!part.InFrame().Empty && VerticalCrop.Whole(part, centre, half0)) keepAll = keepAll.With(part);
                    var least = 1f;
                    foreach (var h in _cropHeld) least = Mathf.Min(least, VerticalCrop.Kept(h, centre, half0));
                    var held = _cropHeld.Count > 0 ? _cropHeld : null;
                    if (VerticalCrop.Nudge(centre, share, keepAll, CropMargin, held, least, others, _cropHouses, out var better)
                        || VerticalCrop.Nudge(centre, share, keepAll, 0f, held, least, others, _cropHouses, out better))
                    {
                        housesNote = $"; slid from {centre:F2} so it shows {VerticalCrop.ShownCut(better, half0, _cropHouses)} building(s) cut, not {cutBefore}";
                        centre = better;
                        _cropHousesNudged++;
                    }
                    var cutAfter = VerticalCrop.ShownCut(centre, half0, _cropHouses);
                    if (cutAfter > 0)
                    {
                        _cropHousesLeftCut++;
                        if (housesNote.Length == 0)
                            housesNote = $"; {cutAfter} building(s) shown cut at its edge (no place that holds what it must shows fewer)";
                    }
                }
            }
            // Still nothing: a subject the camera carries across the frame is followed frame by frame (the end's name).
            if (why == null && hasSubject && FollowCrop(start)) return;
            if (why != null && hold < CropIslandHold) _cropWideHold++;
            if (why != null && byWord) _cropByWord++;
            if (why == null) centre = 0.5f;
            var half = share * 0.5f;
            // The gate: a crop keeps at least CropIslandKept of the island's box in every frame that held it whole
            // (CropIslandKeptWide for a 4:5 or square crop).
            if (_cropIslandSeen.Count > 0 && subjectAlone)
                Debug.Log($"[DemoCapture] Vertical: {_cropLabel} lets its island go for its subject, {_cropSubjectNow.What}: no one crop holds both.");
            else if (_cropIslandSeen.Count > 0)
            {
                _cropIslandShots++;
                var least = 1f;
                var floor = why == "square" || why == "portrait" ? CropIslandKeptWide : CropIslandKept;
                if (why != null)
                    foreach (var island in _cropIslandSeen)
                        least = Mathf.Min(least, VerticalCrop.Kept(island, centre, half));
                _cropIslandLeast = Mathf.Min(_cropIslandLeast, least);
                if (least < floor)
                {
                    var what = $"vertical: {_cropLabel}'s {(why == "square" || why == "portrait" ? why : "9:16")} crop at {centre:F2} keeps {least:P0} of the island, under {floor:P0}";
                    Debug.LogWarning($"[DemoCapture] {what}.");
                    _subjectFailures.Add(what);
                }
            }
            // The subject gate: a crop that lets its shot's declared subject go fails the film (round 26's chronicle).
            if (hasSubject && why != null && !VerticalCrop.Whole(subject, centre, half))
            {
                var what = $"vertical: {_cropLabel}'s crop at {centre:F2} lets its subject go, {_cropSubjectNow.What} ({subject.Min:F2} to {subject.Max:F2})";
                Debug.LogWarning($"[DemoCapture] {what}.");
                _subjectFailures.Add(what);
            }
            // And none cuts a word: TryCentre and TryHold were held to that, so this only reports a slip in the sums.
            var cuts = why == null ? 0 : VerticalCrop.Cuts(centre, half, others);
            if (cuts > 0)
            {
                var what = $"vertical: {_cropLabel}'s crop at {centre:F2} cuts {cuts} word(s) at its edge";
                Debug.LogWarning($"[DemoCapture] {what}.");
                _subjectFailures.Add(what);
            }
            _cropShots++;
            if (why == null) _cropWide++;
            else if (why == "square") _cropSquare++;
            else if (why == "portrait") _cropPortrait++;
            else if (why == "slip") _cropSlip++;
            else if (why == "subject") _cropSubject++;
            else if (why == "island") _cropIsland916++;
            var at = centre.ToString("F4", System.Globalization.CultureInfo.InvariantCulture);
            var line = why == null ? $"{_cropLabel} {start} {_frame} wide"
                : why == "square" || why == "portrait" ? $"{_cropLabel} {start} {_frame} {why} {at}"
                : $"{_cropLabel} {start} {_frame} crop {at} {why}";
            File.AppendAllText(Path.Combine(Path.GetDirectoryName(_frames), "crops.txt"), line + "\n");
            var kept = subjectAlone ? $", round its subject, {_cropSubjectNow.What} ({subject.Min:F2} to {subject.Max:F2}), the island let go"
                : world.Empty ? "" : $", the island ({world.Min:F2} to {world.Max:F2}) kept{(hold < CropIslandHold ? $", at least {hold:P1} of it in every frame" : "")}";
            var prose = byWord ? ", the page's prose let go word by word (each word whole or out whole)" : ", the page's words kept or let go whole";
            if (why == "view")
                Debug.Log($"[DemoCapture] Vertical: {_cropLabel} shows {_cropMin:F2} to {_cropMax:F2} across the frame; cropped to 9:16 at {centre:F2} " +
                          $"round all it shows{(world.Empty ? "" : $", the island ({world.Min:F2} to {world.Max:F2}) kept")}{WorldWords(must)}, no word cut{housesNote}.");
            else if (why == "slip" || why == "subject")
            {
                var round = why == "slip" ? $"its speech slip and speaker ({_cropSlips.Min:F2} to {_cropSlips.Max:F2})"
                    : subjectAlone ? $"its subject, {_cropSubjectNow.What} ({subject.Min:F2} to {subject.Max:F2}), the island let go"
                    : "its aim, the world's words and the cards";
                Debug.Log($"[DemoCapture] Vertical: {_cropLabel} shows {_cropMin:F2} to {_cropMax:F2} across the frame; cropped at {centre:F2} round {round}{(byWord ? prose : "")}, no word cut{housesNote}.");
            }
            else if (why == "island")
                Debug.Log($"[DemoCapture] Vertical: {_cropLabel} keeps {_cropMin:F2} to {_cropMax:F2} across the frame{(_cropBook ? " (a book wide)" : "")}; cropped to 9:16 at {centre:F2} " +
                          $"round the island ({world.Min:F2} to {world.Max:F2}, at least {hold:P0} of it in every frame){WorldWords(must)}{prose}{housesNote}.");
            else if (why == "square" || why == "portrait")
                Debug.Log($"[DemoCapture] Vertical: {_cropLabel} keeps {_cropMin:F2} to {_cropMax:F2} across the frame, wider than a 9:16 crop; " +
                          $"cropped {(why == "square" ? "square" : "4:5")} at {centre:F2}{kept}{WorldWords(must)}{(byWord ? prose : "")}, no word cut{housesNote}.");
            else if (why == null)
                Debug.LogWarning($"[DemoCapture] Vertical: {_cropLabel} letterboxed: {LetterboxReason(must, world, view)}" +
                                 $"{(hasSubject ? $"; its subject, {_cropSubjectNow.What} ({subject.Min:F2} to {subject.Max:F2}), fits no crop of its own and is kept whole" : "")}.");
        }

        /// <summary>
        /// Crops a shot whose declared subject no one window holds by following it (CropSubject.Follow): a window per frame
        /// round the subject (VerticalCrop.TryFollow), no other word cut, at the tightest tier that holds it on every frame
        /// up to CropSubject.FollowSwitch (the camera moving) and, separately, on every frame after (the camera still), so
        /// the window changes size at most once, as the move ends. Writes one crops.txt line for each run of frames that
        /// share a tier and a centre. False (nothing written) when there is nothing to follow or no tier holds it.
        /// </summary>
        private bool FollowCrop(int start)
        {
            var subject = _cropSubjectNow;
            var n = _frame - start;
            if (subject == null || subject.Follow == null || n <= 0) return false;
            if (_cropFollowKeep.Count != n)
            {
                Debug.LogWarning($"[DemoCapture] Vertical: {_cropLabel} noted {_cropFollowKeep.Count} frames of {subject.What} to follow, not its {n}; not followed.");
                return false;
            }
            var split = subject.FollowSwitch < 0 ? n : Mathf.Clamp(subject.FollowSwitch, 0, n);
            var centres = new float[n];
            var shares = new float[2];
            var tiers = new[] { CropShare, PortraitShare, SquareShare };
            var holdWithIsland = false;
            var holdIslandAlone = false;
            for (var part = 0; part < 2; part++)
            {
                var a = part == 0 ? 0 : split;
                var b = part == 0 ? split : n;
                shares[part] = -1f;
                if (b <= a) continue;
                var keep = _cropFollowKeep.GetRange(a, b - a);
                var any = false;
                foreach (var k in keep) any |= !k.InFrame().Empty;
                if (!any) continue; // nothing on show here: it takes the other part's window
                var others = _cropFollowOthers.GetRange(a, b - a);
                var got = new float[b - a];
                // Over the hold (the camera still) the world too where it can be: the subject with the island whole, at a
                // tier that keeps the subject at VerticalNameLeast of the phone's height; else the subject alone with the
                // island kept out whole (no window edge across it); else the subject alone.
                if (part == 1)
                {
                    var both = new List<CropSpan>(b - a);
                    var outs = new List<IReadOnlyList<CropSpan>>(b - a);
                    var whole = true;
                    var least = float.MaxValue;
                    for (var i = a; i < b; i++)
                    {
                        var island = _cropFollowIsland[i];
                        whole &= !island.Empty || _cropFollowKeep[i].Empty;
                        both.Add(_cropFollowKeep[i].Empty ? CropSpan.None : _cropFollowKeep[i].With(island));
                        var o = new List<CropSpan>(_cropFollowOthers[i]);
                        if (!island.Empty) o.Add(island);
                        outs.Add(o);
                        if (!_cropFollowKeep[i].Empty) least = Mathf.Min(least, _cropFollowTall[i]);
                    }
                    foreach (var tier in tiers)
                    {
                        if (!whole || VerticalCrop.TallInVertical(least, tier, FrameW / (float)FrameH) < VerticalNameLeast) continue;
                        if (!VerticalCrop.TryFollow(both, others, tier, CropMargin, got)) continue;
                        shares[part] = tier;
                        Array.Copy(got, 0, centres, a, b - a);
                        holdWithIsland = true;
                        break;
                    }
                    // Round 30's vertical ended on the name alone on a blank page: no one window holds the name with the
                    // island, which stand apart across the landscape frame. Then the hold is framed round the island whole,
                    // the world (as the end page's 9:16 crop frames it), the name let go whole: it was read big in the close
                    // and followed through the draw back.
                    if (shares[part] < 0f && whole)
                    {
                        var isles = new List<CropSpan>(b - a);
                        var notName = new List<IReadOnlyList<CropSpan>>(b - a);
                        for (var i = a; i < b; i++)
                        {
                            isles.Add(_cropFollowIsland[i]);
                            var o = new List<CropSpan>(_cropFollowOthers[i]);
                            if (!_cropFollowKeep[i].Empty) o.Add(_cropFollowKeep[i]);
                            notName.Add(o);
                        }
                        foreach (var tier in tiers)
                        {
                            if (!VerticalCrop.TryFollow(isles, notName, tier, CropMargin, got)) continue;
                            var holds = true;
                            for (var i = a; i < b && holds; i++)
                                holds = _cropFollowIsland[i].Empty || VerticalCrop.Whole(_cropFollowIsland[i], got[i - a], tier * 0.5f);
                            if (!holds) continue;
                            shares[part] = tier;
                            Array.Copy(got, 0, centres, a, b - a);
                            holdIslandAlone = true;
                            break;
                        }
                    }
                    if (shares[part] < 0f)
                        foreach (var tier in tiers)
                        {
                            if (!VerticalCrop.TryFollow(keep, outs, tier, CropMargin, got)) continue;
                            shares[part] = tier;
                            Array.Copy(got, 0, centres, a, b - a);
                            break;
                        }
                }
                if (shares[part] < 0f)
                    foreach (var tier in tiers)
                    {
                        if (!VerticalCrop.TryFollow(keep, others, tier, CropMargin, got)) continue;
                        shares[part] = tier;
                        Array.Copy(got, 0, centres, a, b - a);
                        break;
                    }
                if (shares[part] < 0f)
                {
                    Debug.LogWarning($"[DemoCapture] Vertical: {_cropLabel}: no window follows {subject.What} over frames {start + a} to {start + b} without cutting a word.");
                    return false;
                }
            }
            if (shares[0] < 0f && shares[1] < 0f) return false;
            if (shares[0] < 0f)
            {
                shares[0] = shares[1];
                for (var i = 0; i < split; i++) centres[i] = centres[split];
            }
            if (shares[1] < 0f)
            {
                shares[1] = shares[0];
                for (var i = split; i < n; i++) centres[i] = centres[split - 1];
            }
            Func<float, string> tierName = sh => sh == CropShare ? "9:16" : sh == PortraitShare ? "4:5" : "square";
            var path = Path.Combine(Path.GetDirectoryName(_frames), "crops.txt");
            var lines = new System.Text.StringBuilder();
            var runs = 0;
            var from = 0;
            for (var i = 1; i <= n; i++)
            {
                var sh = shares[from < split ? 0 : 1];
                var at = centres[from].ToString("F4", System.Globalization.CultureInfo.InvariantCulture);
                if (i < n && (i < split) == (from < split) && centres[i].ToString("F4", System.Globalization.CultureInfo.InvariantCulture) == at) continue;
                lines.Append(sh == CropShare ? $"{_cropLabel} {start + from} {start + i} crop {at} subject"
                             : $"{_cropLabel} {start + from} {start + i} {(sh == PortraitShare ? "portrait" : "square")} {at}").Append('\n');
                runs++;
                from = i;
            }
            File.AppendAllText(path, lines.ToString());
            _cropShots++;
            _cropFollowed++;
            // How tall the followed text stands on the phone: where the move starts and in its last frame in the window
            // (the move's last, where the hold is framed round the island alone).
            float tallFirst = 0f, tallLast = 0f;
            var lastIn = holdIslandAlone ? split : n;
            for (var i = 0; i < n && tallFirst <= 0f; i++) tallFirst = VerticalCrop.TallInVertical(_cropFollowTall[i], shares[i < split ? 0 : 1], FrameW / (float)FrameH);
            for (var i = lastIn - 1; i >= 0 && tallLast <= 0f; i--) tallLast = VerticalCrop.TallInVertical(_cropFollowTall[i], shares[i < split ? 0 : 1], FrameW / (float)FrameH);
            var hold = holdWithIsland ? "the island whole with it over the hold"
                : holdIslandAlone ? "the hold framed round the island whole (the world), the name let go whole: no window holds both"
                : "the island let go";
            Debug.Log($"[DemoCapture] Vertical: {_cropLabel}: no one crop holds its subject, {subject.What}, with the island; followed it frame by frame, " +
                      $"{tierName(shares[0])} over the first {split} frames and {tierName(shares[1])} over the last {n - split} ({runs} crops), no word cut, " +
                      $"{hold}; it stands {tallFirst:P1} of the vertical's height as the shot starts and {tallLast:P1} " +
                      $"{(holdIslandAlone ? "as the move ends" : "at its end")} (at least {VerticalNameLeast:P0} wanted).");
            if (tallLast < VerticalNameLeast)
                Debug.LogWarning($"[DemoCapture] Vertical: {_cropLabel}'s last frame with {subject.What} shows it {tallLast:P1} of the vertical's height, under {VerticalNameLeast:P0}.");
            // The vertical's last image holds the world (round 30's ended on the name alone on a blank page).
            if (subject.FollowSwitch >= 0 && !holdWithIsland && !holdIslandAlone)
                Debug.LogWarning($"[DemoCapture] Vertical: {_cropLabel}'s hold holds no island: no window holds it whole without cutting a word, so the vertical ends on {subject.What} alone.");
            return true;
        }

        /// <summary>Frames either side each followed centre is eased over (FollowSpotCrop), so the window glides with its subject.</summary>
        private const int SpotEase = 4;

        /// <summary>
        /// Crops a shot whose subject is no text (CropSubject.Spot: the turn's leaf with the old world on it) by following it:
        /// round 17's judges saw the vertical turns cropped round where the new island would stand, the leaf and the old
        /// island swept out of the window. A window per frame round the subject (VerticalCrop.TryFollow) at the tightest tier
        /// that holds it on every frame with no word cut, eased over SpotEase frames either side where the eased window still
        /// holds it whole and cuts no word. False (nothing written) when it was never on show or no tier holds it.
        /// </summary>
        private bool FollowSpotCrop(int start)
        {
            var subject = _cropSubjectNow;
            var n = _frame - start;
            if (subject == null || subject.Spot == null || n <= 0) return false;
            if (_cropFollowKeep.Count != n)
            {
                Debug.LogWarning($"[DemoCapture] Vertical: {_cropLabel} noted {_cropFollowKeep.Count} frames of {subject.What} to follow, not its {n}; not followed.");
                return false;
            }
            var seen = 0;
            var span = CropSpan.None;
            foreach (var k in _cropFollowKeep)
                if (!k.InFrame().Empty) { seen++; span = span.With(k.InFrame()); }
            if (seen == 0)
            {
                Debug.LogWarning($"[DemoCapture] Vertical: {_cropLabel}'s subject, {subject.What}, was never seen in the frame to follow.");
                return false;
            }
            var centres = new float[n];
            var share = -1f;
            foreach (var tier in new[] { CropShare, PortraitShare, SquareShare })
            {
                if (!VerticalCrop.TryFollow(_cropFollowKeep, _cropFollowOthers, tier, CropMargin, centres)) continue;
                share = tier;
                break;
            }
            if (share < 0f)
            {
                Debug.LogWarning($"[DemoCapture] Vertical: {_cropLabel}: no window follows {subject.What} ({span.Min:F2} to {span.Max:F2} over the shot) without cutting a word.");
                return false;
            }
            var half = share * 0.5f;
            var eased = 0;
            var smooth = new float[n];
            for (var i = 0; i < n; i++)
            {
                float sum = 0f, weight = 0f;
                for (var j = Mathf.Max(0, i - SpotEase); j <= Mathf.Min(n - 1, i + SpotEase); j++)
                {
                    var w = SpotEase + 1 - Mathf.Abs(j - i);
                    sum += centres[j] * w;
                    weight += w;
                }
                var c = Mathf.Clamp(sum / weight, half, 1f - half);
                var keep = _cropFollowKeep[i].InFrame();
                var holds = (keep.Empty || VerticalCrop.Whole(keep, c, half)) && VerticalCrop.Cuts(c, half, _cropFollowOthers[i]) == 0;
                smooth[i] = holds ? c : centres[i];
                if (holds) eased++;
            }
            var path = Path.Combine(Path.GetDirectoryName(_frames), "crops.txt");
            var lines = new System.Text.StringBuilder();
            var runs = 0;
            var from = 0;
            for (var i = 1; i <= n; i++)
            {
                var at = smooth[from].ToString("F4", System.Globalization.CultureInfo.InvariantCulture);
                if (i < n && smooth[i].ToString("F4", System.Globalization.CultureInfo.InvariantCulture) == at) continue;
                lines.Append(share == CropShare ? $"{_cropLabel} {start + from} {start + i} crop {at} subject"
                             : $"{_cropLabel} {start + from} {start + i} {(share == PortraitShare ? "portrait" : "square")} {at}").Append('\n');
                runs++;
                from = i;
            }
            File.AppendAllText(path, lines.ToString());
            _cropShots++;
            _cropFollowed++;
            _cropSubjects++;
            float lo = 1f, hi = 0f;
            foreach (var c in smooth) { lo = Mathf.Min(lo, c); hi = Mathf.Max(hi, c); }
            var tierName = share == CropShare ? "9:16" : share == PortraitShare ? "4:5" : "square";
            Debug.Log($"[DemoCapture] Vertical: {_cropLabel} follows its subject, {subject.What} (on show {seen} of {n} frames, {span.Min:F2} to " +
                      $"{span.Max:F2} across the shot), frame by frame: {tierName}, its centre {smooth[0]:F2} to {smooth[n - 1]:F2} (between {lo:F2} " +
                      $"and {hi:F2}), {runs} crops, eased on {eased} of {n} frames, the subject whole and no word cut on every frame.");
            return true;
        }

        /// <summary>Whether a crop was found and cuts no word in half (a word is kept whole or left out whole).</summary>
        private bool Clean(bool found, float centre, float share) => Clean(found, centre, share, _cropOthers);

        private static bool Clean(bool found, float centre, float share, List<CropSpan> pieces) =>
            found && VerticalCrop.Cuts(centre, share * 0.5f, pieces) == 0;

        private static string WorldWords(CropSpan must) => must.Empty ? "" : $", the world's own words and slips ({must.Min:F2} to {must.Max:F2}) whole";

        /// <summary>Why no crop held a shot, for its letterbox's warning.</summary>
        private string LetterboxReason(CropSpan must, CropSpan world, CropSpan view)
        {
            var spans = $"it keeps {_cropMin:F2} to {_cropMax:F2} across the frame{(_cropBook ? " (a book wide)" : "")}";
            if (_cropIslandSeen.Count == 0)
                return world.Empty && !_cropSlips.Empty
                    ? $"{spans}; its slip and speaker span {_cropSlips.Min:F2} to {_cropSlips.Max:F2}, and no square crop holds them and its other words or leaves those out whole"
                    : $"{spans}, with no island whole in the frame to crop round, and no square crop holds all its words or leaves the others out whole";
            var widest = 0f;
            foreach (var h in _cropIslandSeen) widest = Mathf.Max(widest, h.InFrame().Width);
            if (widest * CropIslandHoldWide > SquareShare + 1e-4f)
                return $"{spans}; the island ({world.Min:F2} to {world.Max:F2}) stands up to {widest:F2} of the frame wide, more than a square crop can keep {CropIslandHoldWide:P1} of";
            if (!_cropArc.Empty && _cropArc.Width * CropIslandHoldWide > SquareShare + 1e-4f)
                return $"{spans}; the island with its rainbow ({world.Min:F2} to {world.Max:F2}) is wider than a square crop";
            if (!must.Empty && !VerticalCrop.TryHold(must, _cropHeld, CropIslandHoldWide, SquareShare, 0f, null, out _))
                return $"{spans}; the world's own words and slips ({must.Min:F2} to {must.Max:F2}) and the island ({world.Min:F2} to {world.Max:F2}) are too far apart for a square crop";
            return $"{spans}; every crop that keeps the island ({world.Min:F2} to {world.Max:F2}) would cut a word in half, even letting the page's prose go word by word";
        }

        /// <summary>The chronicle shot's length (round 13's 6 s less the fade, which now closes the film after the more worlds).</summary>
        private const float ChronicleSeconds = 4.5f;
        /// <summary>How much of the picture a written frame keeps (1 but in the closing fade); stills are never faded.</summary>
        private float _fadeLevel = 1f;

        /// <summary>Darkens the frame just read back toward black by the closing fade (RGB24, scaled in place).</summary>
        private void FadeFrame(Texture2D tex)
        {
            if (_fadeLevel >= 0.999f) return;
            var k = Mathf.Clamp01(_fadeLevel);
            var data = tex.GetRawTextureData<byte>();
            for (var i = 0; i < data.Length; i++) data[i] = (byte)(data[i] * k + 0.5f);
        }

        // ---- the desk's edge: the more worlds keep the frame on the desk ----------------------------------------------
        // Once the room is open (OpenTheRoom) the capture table is a desk with an edge, over a floor near black. Round 10
        // filmed a black wedge of that floor in the top right corner through both more worlds (1:23.8 to 1:30.5, up to 3.3% of
        // the frame), which the cut gate, looking at a cut's first frames only, let through. So for the more worlds the four
        // corners of the frame are cast onto the desk's top: their wide arcs are turned until no pose of the drift sees past
        // its edge (YawsOnDesk), and any frame whose fit still does is drawn in along its line of sight, as little as it takes
        // (KeepOnDesk). Then every frame of their shots is measured (NoteDeskVoid): near-black pixels in a corner of the frame
        // whose ray misses the desk are floor past its edge, and more than DeskVoidMost of the frame fails the film. Since
        // round 22 the floor is dark boards in a walled room, not near black, so this now catches only a black that comes
        // back past the desk; the void gate (NoteVoid) holds every shot of the film to the same.
        private const float DeskMostIn = 0.25f;        // metres the camera may be drawn in to keep the frame on the desk
        /// <summary>
        /// Whether the more worlds' camera is turned, tilted and drawn in to keep the frame on the desk. Off since the room
        /// has boards, walls and a ceiling (BuildWalls) and NoteVoid fails any shot that looks into black: round 22's film
        /// tilted 326 frames up to 22 degrees for a floor that is no longer a void, which sat the book on the frame's bottom
        /// edge under a band of bare desk and cut the dune town's New page tab as the hand pinched it.
        /// </summary>
        private const bool KeepFrameOnDesk = false;
        private const float DeskMostTilt = 14f;        // degrees the camera may tilt up over its aim to keep the frame on the desk
        // What KeepOnDesk may tilt and draw in now: DeskMostTilt and DeskMostIn but in the landmark push in (FilmLandmark),
        // whose pitch is held to LandmarkLeastPitch to LandmarkMostPitch.
        private float _deskTiltCap = DeskMostTilt, _deskInCap = DeskMostIn;
        private const float DeskYawMostTurn = 12f;     // degrees a more world's arc may be turned to keep on the desk
        private const float DeskVoidMost = 0.015f;     // share of the frame a corner's void may take
        private const float DeskVoidReach = 0.4f;      // a corner: where x and y from it, as shares of the frame, add up to less
        private const int DeskVoidStep = 16;           // pixels between samples
        // Round 14 (V6, 1:32.8): the corners alone passed 9.9% of the frame below luma 45 on the floor past the desk's right
        // edge. The dark floor (under DeskFloorLuma, seen past the desk) is now also measured along every edge of the frame,
        // DeskFloorBand deep, in the more worlds' shots, and logged per shot. Round 25 still showed 12.7% and 13.3% of the
        // frame in the turn shots (2655, 2785), as a warning: their fit draws back for the leaf's sweep and the desk ends
        // 10 cm past the page. The turn shots now pan onto the desk (PanOntoDesk), and over DeskFloorMost in any of the more
        // worlds' shots fails the film, once a shot (the wides showed at most 3.4%).
        private const float DeskFloorLuma = 45f / 255f, DeskFloorBand = 0.15f, DeskFloorMost = 0.06f;
        private readonly Dictionary<string, (float share, int frame)> _deskFloorWorst = new Dictionary<string, (float, int)>();

        /// <summary>Keeps the worst share of dark floor along the frame's edges for the shot now filming (NoteDeskVoid).</summary>
        private void NoteDeskFloor(float share)
        {
            var shot = _shotLabel ?? _shotName ?? "";
            if (_deskFloorWorst.TryGetValue(shot, out var worst) && worst.share >= share) return;
            _deskFloorWorst[shot] = (share, _frame - 1);
        }

        /// <summary>Logs the dark floor the more worlds' shots showed along the frame's edges, warning for any over DeskFloorMost.</summary>
        private void LogDeskFloor()
        {
            if (_deskFloorWorst.Count == 0) return;
            var over = new List<string>();
            var all = new List<string>();
            foreach (var kv in _deskFloorWorst)
            {
                var line = $"{kv.Key} {kv.Value.share:P1} (frame {kv.Value.frame})";
                all.Add(line);
                if (kv.Value.share > DeskFloorMost) over.Add(line);
            }
            Debug.Log($"[DemoCapture] Desk: dark floor past the desk along the frame's edges, at worst per shot: {string.Join(", ", all)} (at most {DeskFloorMost:P0} to pass).");
            if (over.Count > 0)
            {
                var what = $"desk: {over.Count} shots showed more than {DeskFloorMost:P0} of the frame in dark floor along an edge: {string.Join(", ", over)}";
                Debug.LogWarning($"[DemoCapture] {what}.");
                _subjectFailures.Add(what);
            }
        }

        // Round 16 (V1): the floor was gone from the turn shots, and so was their subject: the book 52% of the frame's width,
        // off to the right. Beside the floor, the book itself is now measured on every frame of the turn shots (its pages'
        // box on screen, as filmed): at least TurnFrame.LeastWidth of the frame's width and its middle near the frame's
        // (TurnFrame.Centred). The push in (PushInOnBook) aims to meet it; a shot short of it on more than TurnFrame.MissMost
        // frames, which the push could not reach without cutting what the turn must keep whole, fails the film.
        private sealed class TurnBook
        {
            public int Frames, Missed, FirstMiss = -1, PaperMissed;
            public float LeastWidth = float.MaxValue, MostWidth, WorstAcross, WorstUp, LeastPaper = float.MaxValue, MostPaper;
            /// <summary>Whether SearchTurnPose found a pose that covers TurnFrame.LeastPaper; only then is the paper a gate.</summary>
            public bool PaperReachable;
        }
        private readonly Dictionary<string, TurnBook> _turnBooks = new Dictionary<string, TurnBook>();

        /// <summary>Measures the book in the turn shot's frame about to be written (as filmed), for LogTurnBook.</summary>
        private void NoteTurnBook()
        {
            if (!_fitLeafSweep || _app == null || _app.book == null || !BookRect(out var r)) return;
            var shot = _shotName ?? "";
            if (!_turnBooks.TryGetValue(shot, out var b)) _turnBooks[shot] = b = new TurnBook();
            b.Frames++;
            b.PaperReachable |= _turnPaperReachable;
            var paper = PaperNow();
            b.LeastPaper = Mathf.Min(b.LeastPaper, paper);
            b.MostPaper = Mathf.Max(b.MostPaper, paper);
            if (!Worldsmith.Core.Design.TurnFrame.PaperEnough(paper)) b.PaperMissed++;
            var width = Worldsmith.Core.Design.TurnFrame.Width(r.xMin, r.xMax);
            var across = Worldsmith.Core.Design.TurnFrame.OffCentre(r.xMin, r.xMax);
            var up = Worldsmith.Core.Design.TurnFrame.OffCentre(r.yMin, r.yMax);
            b.LeastWidth = Mathf.Min(b.LeastWidth, width);
            b.MostWidth = Mathf.Max(b.MostWidth, width);
            if (Mathf.Abs(across) > Mathf.Abs(b.WorstAcross)) b.WorstAcross = across;
            if (Mathf.Abs(up) > Mathf.Abs(b.WorstUp)) b.WorstUp = up;
            if (Worldsmith.Core.Design.TurnFrame.Meets(r.xMin, r.xMax, r.yMin, r.yMax)) return;
            b.Missed++;
            if (b.FirstMiss < 0) b.FirstMiss = _frame;
        }

        /// <summary>Logs the book's size and place in each turn shot, failing the film for one that missed on too many frames.</summary>
        private void LogTurnBook()
        {
            foreach (var kv in _turnBooks)
            {
                var b = kv.Value;
                var line = $"{kv.Key}: the book filled {b.LeastWidth:P0} to {b.MostWidth:P0} of the frame's width, its middle at worst " +
                           $"{b.WorstAcross:+0.00;-0.00} across and {b.WorstUp:+0.00;-0.00} up of the frame's middle, on {b.Frames} frames; " +
                           $"{b.Missed} under {Worldsmith.Core.Design.TurnFrame.LeastWidth:P0} wide or off centre (more than " +
                           $"{Worldsmith.Core.Design.TurnFrame.CentreMostAcross:F2} across or {Worldsmith.Core.Design.TurnFrame.CentreMostUp:F2} up)" +
                           $"{(b.FirstMiss >= 0 ? $", the first at frame {b.FirstMiss}" : "")} (at most {Worldsmith.Core.Design.TurnFrame.MissMost} to pass); " +
                           $"its pages covered {b.LeastPaper:P0} to {b.MostPaper:P0} of the frame, {b.PaperMissed} frames under " +
                           $"{Worldsmith.Core.Design.TurnFrame.LeastPaper:P0}" +
                           (b.PaperReachable ? $" (at most {Worldsmith.Core.Design.TurnFrame.MissMost} to pass)" : " (no pose the search tried reached it, so not a gate here)");
                var paperFails = b.PaperReachable && Worldsmith.Core.Design.TurnFrame.Fails(b.PaperMissed);
                if (!Worldsmith.Core.Design.TurnFrame.Fails(b.Missed) && !paperFails)
                {
                    Debug.Log($"[DemoCapture] Turn book: {line}.");
                    continue;
                }
                Debug.LogWarning($"[DemoCapture] Turn book: {line}; the push in could not bring it there without cutting what the turn keeps whole.");
                _subjectFailures.Add($"turn book: {line}");
            }
            Debug.Log($"[DemoCapture] Turn book: pushed in on {_turnPushFrames} frames (at most {_turnPushMost:F2} m, turned at most {_turnAimMost:F1} degrees toward the book's middle); " +
                      $"on {_turnPushShort} held short of {Worldsmith.Core.Design.TurnFrame.AimWidth:P0} wide or centred by what the turn keeps whole.");
        }
        private bool _roomOpen;
        private float _deskIn, _deskInMost, _deskVoidWorst, _deskTilt, _deskTiltMost;
        private int _deskInFrames, _deskVoidFrames, _deskTiltFrames;
        private string _deskVoidWorstShot;
        private readonly HashSet<string> _deskVoidFailed = new HashSet<string>();

        /// <summary>Whether the ray through a viewport point misses the desk's top (it goes past its edge, or never comes down to it).</summary>
        private bool PastDesk(Vector2 viewport)
        {
            if (_table == null) return false;
            var ray = _cam.ViewportPointToRay(new Vector3(viewport.x, viewport.y, 0f));
            // In the desk's own frame the cube is a unit box: its top is y = 0.5, its edges x and z = +-0.5.
            var o = _table.InverseTransformPoint(ray.origin);
            var v = _table.InverseTransformVector(ray.direction);
            if (v.y > -1e-6f) return true;
            var t = (0.5f - o.y) / v.y;
            if (t <= 0f) return true;
            var hit = o + v * t;
            return Mathf.Abs(hit.x) > 0.5f || Mathf.Abs(hit.z) > 0.5f;
        }

        /// <summary>
        /// Whether the frame, from where the camera is now, sees more of the floor past the desk than a sliver in a corner.
        /// The desk's top seen from the camera is convex, so if the eight points DeskCornerGive in from each corner along the
        /// frame's edges all land on it, the octagon they make does too, and all that can miss it is a corner triangle with
        /// legs under DeskCornerGive: 0.25% of the frame each, under DeskVoidMost even all four together. Round 20 tested the
        /// exact corners, so a hair of floor in one drew the camera in by up to 0.25 m, undoing FitBook: the dune town's tabs
        /// were taken down and its name was whole for 59% of its shot.
        /// </summary>
        private bool CornersPastDesk()
        {
            foreach (var c in FrameEdgePoints) if (PastDesk(c)) return true;
            return false;
        }

        private const float DeskCornerGive = 0.07f;
        private static readonly Vector2[] FrameEdgePoints =
        {
            new Vector2(DeskCornerGive, 0f), new Vector2(1f - DeskCornerGive, 0f), new Vector2(DeskCornerGive, 1f), new Vector2(1f - DeskCornerGive, 1f),
            new Vector2(0f, DeskCornerGive), new Vector2(0f, 1f - DeskCornerGive), new Vector2(1f, DeskCornerGive), new Vector2(1f, 1f - DeskCornerGive),
        };

        /// <summary>
        /// A more world's wide arc, turned as little as it takes (at most DeskYawMostTurn degrees either way) so that no pose
        /// of its drift sees past the desk; the arc as given when the room isn't open or no such turn does (KeepOnDesk then
        /// tilts, and draws in only if it must). Round 20's second try also tested the turn shot's lead in and let the arc
        /// swing 30 degrees: the second world's seed sentence went off the page's frame, so that was taken back.
        /// </summary>
        private (float start, float end) YawsOnDesk(string mark, float start, float end, Action<float, float> pose)
        {
            if (!KeepFrameOnDesk || !_roomOpen || _table == null) return (start, end);
            var t = _cam.transform;
            var keepPos = t.position;
            var keepRot = t.rotation;
            var chosen = float.NaN;
            for (var step = 0f; step <= DeskYawMostTurn && float.IsNaN(chosen); step += 2f)
                foreach (var turn in step == 0f ? new[] { 0f } : new[] { step, -step })
                {
                    var clear = true;
                    for (var k = 0; k <= 8 && clear; k++)
                    {
                        var u = k / 8f;
                        pose(Mathf.Lerp(start + turn, end + turn, Ease(u)), u);
                        clear = !CornersPastDesk();
                    }
                    if (clear) { chosen = turn; break; }
                }
            t.SetPositionAndRotation(keepPos, keepRot);
            if (float.IsNaN(chosen))
            {
                Debug.LogWarning($"[DemoCapture] {mark}: no turn of the wide arc within {DeskYawMostTurn:F0} degrees keeps the frame on the desk; KeepOnDesk tilts it instead.");
                return (start, end);
            }
            if (chosen != 0f) Debug.Log($"[DemoCapture] {mark}: the wide arc turned {chosen:F0} degrees, so the frame keeps on the desk.");
            return (start + chosen, end + chosen);
        }

        /// <summary>
        /// For the more worlds' shots once the room is open: first tilts the camera up and over the point it looks at, as
        /// little as it takes (at most DeskMostTilt degrees, _deskTiltCap), so it looks down onto the desk more steeply; only if
        /// that isn't enough is it drawn in along its line of sight (at most DeskMostIn, _deskInCap), until no corner of the
        /// frame sees past the desk.
        /// Round 18 only drew in, which undid FitBook's pull back on the more worlds' wide shots: their tabs, hint and the new
        /// world's name ran out of the safe area and were taken down mid-shot (round 18 film, 1:30 to 1:36). A tilt keeps the
        /// book at the same distance, so what FitBook fitted stays fitted. In at once when it must, out slowly.
        /// </summary>
        private void KeepOnDesk(bool snap)
        {
            if (!KeepFrameOnDesk || !_roomOpen || _table == null || _moreNow == null) { _deskIn = 0f; _deskTilt = 0f; return; }
            var t = _cam.transform;
            var fromPos = t.position;
            var fromRot = t.rotation;
            var tiltNeed = 0f;
            // A fitted frame of the more worlds may tilt further (DeskFitTilt), but past DeskMostTilt only as far as it
            // keeps what FitBook framed (TiltKeepingFit): round 20's fourth film held every tab but showed 2.0% of floor in
            // a corner of the dune town's turn at 14 degrees.
            var tiltCap = _fitThisFrame && _deskTiltCap == DeskMostTilt ? DeskFitTilt : _deskTiltCap;
            if (CornersPastDesk())
            {
                var pivot = DeskPivot();
                TiltOver(pivot, fromPos, fromRot, tiltCap);
                if (CornersPastDesk()) tiltNeed = tiltCap;
                else
                {
                    float lo = 0f, hi = tiltCap;
                    for (var k = 0; k < 10; k++)
                    {
                        var mid = (lo + hi) * 0.5f;
                        TiltOver(pivot, fromPos, fromRot, mid);
                        if (CornersPastDesk()) lo = mid;
                        else hi = mid;
                    }
                    tiltNeed = hi;
                }
            }
            _deskTilt = snap ? tiltNeed : Mathf.Max(tiltNeed, Mathf.Lerp(_deskTilt, tiltNeed, 0.08f));
            if (_deskTilt > DeskMostTilt && _deskTiltCap == DeskMostTilt)
            {
                var keep = TiltKeepingFit(fromPos, fromRot, _deskTilt);
                if (keep < _deskTilt - 1e-3f) { _deskTiltHeld++; _deskTilt = keep; }
            }
            if (_deskTilt > 1e-3f)
            {
                TiltOver(DeskPivot(fromPos, fromRot), fromPos, fromRot, _deskTilt);
                _deskTiltFrames++;
                _deskTiltMost = Mathf.Max(_deskTiltMost, _deskTilt);
            }
            else t.SetPositionAndRotation(fromPos, fromRot);
            var from = t.position;
            var need = 0f;
            if (CornersPastDesk())
            {
                t.position = from + t.forward * _deskInCap;
                if (CornersPastDesk()) need = _deskInCap;
                else
                {
                    float lo = 0f, hi = _deskInCap;
                    for (var k = 0; k < 10; k++)
                    {
                        var mid = (lo + hi) * 0.5f;
                        t.position = from + t.forward * mid;
                        if (CornersPastDesk()) lo = mid;
                        else hi = mid;
                    }
                    need = hi;
                }
            }
            _deskIn = snap ? need : Mathf.Max(need, Mathf.Lerp(_deskIn, need, 0.08f));
            // Drawn in no further than keeps what FitBook framed this frame (the tabs, the page's words, the new world's
            // name) as whole as it was: round 20's dune town was drawn in through its page turn and lost both tabs. A
            // sliver of floor left in a corner is judged by NoteDeskVoid instead.
            if (_fitThisFrame && _deskIn > 1e-4f)
            {
                var keep = InKeepingFit(from, _deskIn);
                if (keep < _deskIn - 1e-4f) { _deskInHeld++; _deskIn = keep; }
            }
            t.position = from + t.forward * _deskIn;
            if (_deskIn > 1e-4f)
            {
                _deskInFrames++;
                _deskInMost = Mathf.Max(_deskInMost, _deskIn);
            }
        }

        // ---- the turn shots push in on the book ------------------------------------------------------------------------
        // Round 16 (V1, 1:27.5 and 1:31.9): the turn shots showed a small book adrift on an empty desk, 52% of the frame's
        // width and 41% to 93% across: FitBook only draws back (for the leaf's sweep, the tab, the page's words) and the pan
        // onto the desk carried the book to the right. Now, before that pan, the turn is turned toward the book (its middle
        // across, and the middle of all the turn keeps whole up and down, the leaf's sweep over the book included, so the
        // leaf keeps its room above) and pushed in along its line of sight until the book's pages fill TurnFrame.AimWidth of
        // the frame's width, and on, a centimetre at a time, while the frame still shows floor past the desk along its edges
        // (DeskFloorSeen over DeskPanAim): as far as cuts nothing the pan may not cut (PanItems: FitBook's items, the book's
        // pages, the world's words) any more than FitBook's frame did. Eased like FitBook's pull: in quickly, out slowly;
        // settled on a cut. The pan onto the desk then keeps the book's middle within TurnFrame.CentreMostAcross (PanKeeps).
        private const float TurnPushMost = 0.45f;   // metres the turn may be pushed in
        private const float TurnAimMost = 15f;      // degrees it may be turned toward the book's middle
        private const float TurnPushStep = 0.01f;   // metres a step further in, for the floor
        private float _turnPush, _turnPushMost, _turnAimMost;
        private float _panBookOff = -1f; // how far off the middle across the book was as the pan began; -1 when not held to it
        private Vector2 _turnAim;
        private int _turnPushFrames, _turnPushShort;
        private bool _turnPushOn;
        private readonly List<Vector3> _bookPoints = new List<Vector3>();

        /// <summary>The book's pages' box on screen now (viewport, 0 to 1). False without a book or with a corner behind the camera.</summary>
        private bool BookRect(out Rect rect)
        {
            rect = default;
            var book = _app != null ? _app.book : null;
            if (book == null) return false;
            _bookPoints.Clear();
            AddCorners(new Bounds(new Vector3(0f, 0.01f, 0f), new Vector3(2f * book.pageWidth, 0.02f, book.pageDepth)), book.transform, _bookPoints);
            return ViewRect(_bookPoints, out rect);
        }

        private readonly float[] _paperX = new float[4], _paperY = new float[4];

        /// <summary>
        /// The share of the frame the book's pages cover now, as the quad they are on screen (TurnFrame.FrameShare), not
        /// their box; 0 without a book or with a corner behind the camera.
        /// </summary>
        private float PaperNow()
        {
            var book = _app != null ? _app.book : null;
            if (book == null || _cam == null) return 0f;
            var w = book.pageWidth;
            var d = book.pageDepth * 0.5f;
            for (var k = 0; k < 4; k++)
            {
                var local = new Vector3(k == 0 || k == 3 ? -w : w, 0.02f, k < 2 ? -d : d);
                var v = _cam.WorldToViewportPoint(book.transform.TransformPoint(local));
                if (v.z <= 0f) return 0f;
                _paperX[k] = v.x;
                _paperY[k] = v.y;
            }
            return Worldsmith.Core.Design.TurnFrame.FrameShare(_paperX, _paperY);
        }

        /// <summary>The box on screen round every item the pan keeps (PanItems), or false when none is in front of the camera.</summary>
        private bool PanItemsRect(out Rect rect)
        {
            rect = default;
            var any = false;
            foreach (var item in _panItems)
            {
                if (!ViewRect(item, out var r)) continue;
                rect = any ? Rect.MinMaxRect(Mathf.Min(rect.xMin, r.xMin), Mathf.Min(rect.yMin, r.yMin), Mathf.Max(rect.xMax, r.xMax), Mathf.Max(rect.yMax, r.yMax)) : r;
                any = true;
            }
            return any;
        }

        /// <summary>The turn shot's camera at t (0 to 1 through the shot), from the pose SearchTurnPose chose.</summary>
        private void PlaceTurn(float t)
        {
            var range = _turnRange - TurnCreep * t;
            var pitch = _turnPitch * Mathf.Deg2Rad;
            OrbitAt(OnBook(_turnAcross, _turnUp, 0f), _turnYaw + _turnSide * TurnDrift * (t - 0.5f), range * Mathf.Cos(pitch), range * Mathf.Sin(pitch));
        }

        // What SearchTurnPose tries: pitch, range and yaw round the book, and where on it the camera looks.
        // Round 17's pick sat on three of the grid's edges at once (pitch 18, across -0.09, up +0.08): the grid is wider
        // now, and the log says when the pick still lands on an edge.
        private const float TurnPitchFrom = 14f, TurnPitchTo = 62f, TurnPitchStep = 4f;
        private const float TurnRangeFrom = 0.7f, TurnRangeTo = 1.6f, TurnRangeStep = 0.1f;
        private const float TurnYawMost = 24f, TurnYawStep = 4f;
        private static readonly float[] TurnAcrossTries = { -0.15f, -0.12f, -0.09f, -0.06f, -0.03f, 0f, 0.03f, 0.06f };
        private static readonly float[] TurnUpTries = { -0.06f, -0.03f, 0f, 0.04f, 0.08f, 0.12f, 0.16f };
        // The paper a pose must cover at both ends of the drift: TurnFrame.LeastPaper and a little room for the pans.
        private const float TurnPaperNeed = Worldsmith.Core.Design.TurnFrame.LeastPaper + 0.02f;
        private bool _turnPaperReachable;
        // What it holds a pose to, at the drift's start and end: everything FitBook keeps (the leaf's whole sweep, the New
        // page tab, the page's words, the island) inside its margins; under TurnFloorMost of floor along the edges (the
        // gate is 6%: room for the shot's own pans); the book's middle within TurnSearchAcross and TurnSearchUp of the frame's
        // (the gate's 0.10 and 0.22, less room for the drift); and the book as near AimWidth wide as that leaves.
        private const float TurnFloorMost = 0.04f, TurnSearchAcross = 0.07f, TurnSearchUp = 0.18f;
        // How far inside the gate itself a pose that meets no other need must still keep the book (SearchTurnPose).
        private const float TurnGateRoom = 0.015f;

        /// <summary>
        /// Finds where the turn shot looks from: every pose in the grid above, held to the needs above at both ends of the
        /// drift; of those that meet them all, the one whose book is nearest TurnFrame.AimWidth wide (then the least floor,
        /// the least turned); if none does, the one that misses them least, and the log says by how much.
        /// </summary>
        private void SearchTurnPose(string mark)
        {
            var cam = _cam.transform;
            var pos = cam.position;
            var rot = cam.rotation;
            var itemNames = new List<string>();
            FitItems(_fitItems, _fitSubjects, _fitSafes, itemNames);
            var items = new List<List<Vector3>>(_fitItems);
            // Round 19's judges (V3): 85,789 of 94,640 poses cut something FitBook keeps, and the log could not say what.
            // Each pose that cuts counts against the item it cuts most (the one that binds it).
            var bindsCut = new int[items.Count];
            var safes = new List<float>(_fitSafes);
            var room = _roomOpen && _table != null;
            float bestScore = float.MaxValue, bestW = 0f, bestFloor = 0f, bestMiss = 0f, bestPaper = 0f;
            (float p, float r, float y, float a, float u) best = (_turnPitch, _turnRange, _turnYaw, _turnAcross, _turnUp);
            var tried = 0;
            var meeting = 0;
            // Which needs block the poses (round 18: 0 of 94,640 met them all, and the log couldn't say why): how many
            // poses each need fails, and the most paper any pose reached while meeting every other need. Once one pose meets
            // them all, the poses that cut something skip their other measures, so the counts are then a floor.
            var least0 = Worldsmith.Core.Design.TurnFrame.LeastWidth + 0.03f;
            int failCut = 0, failFloor = 0, failWidth = 0, failAcross = 0, failUp = 0, failPaper = 0;
            var paperElse = -1f;
            (float p, float r, float y) paperElsePose = default;
            for (var p = TurnPitchFrom; p <= TurnPitchTo + 1e-3f; p += TurnPitchStep)
            for (var r = TurnRangeFrom; r <= TurnRangeTo + 1e-3f; r += TurnRangeStep)
            for (var y = -TurnYawMost; y <= TurnYawMost + 1e-3f; y += TurnYawStep)
            foreach (var a in TurnAcrossTries)
            foreach (var u in TurnUpTries)
            {
                _turnPitch = p; _turnRange = r; _turnYaw = y; _turnAcross = a; _turnUp = u;
                float miss = 0f, floor = 0f, leastW = 1f, mostW = 0f, offX = 0f, offY = 0f, paper = 1f;
                var worstItem = -1;
                for (var end = 0; end < 2; end++)
                {
                    PlaceTurn(end);
                    for (var k = 0; k < items.Count; k++)
                    {
                        var need = PullNeeded(items[k], safes[k]);
                        if (need > miss) { miss = need; worstItem = k; }
                    }
                }
                if (miss > 0f && worstItem >= 0) bindsCut[worstItem]++;
                // Once a pose has met every need, one that cuts something can't be chosen: skip the rest of its measures.
                if (meeting > 0 && miss > 0f) { tried++; continue; }
                for (var end = 0; end < 2; end++)
                {
                    PlaceTurn(end);
                    if (room) floor = Mathf.Max(floor, DeskFloorSeen());
                    paper = Mathf.Min(paper, PaperNow());
                    if (BookRect(out var b))
                    {
                        var w = Worldsmith.Core.Design.TurnFrame.Width(b.xMin, b.xMax);
                        leastW = Mathf.Min(leastW, w);
                        mostW = Mathf.Max(mostW, w);
                        offX = Mathf.Max(offX, Mathf.Abs(Worldsmith.Core.Design.TurnFrame.OffCentre(b.xMin, b.xMax)));
                        offY = Mathf.Max(offY, Mathf.Abs(Worldsmith.Core.Design.TurnFrame.OffCentre(b.yMin, b.yMax)));
                    }
                    else leastW = 0f;
                }
                tried++;
                var least = Worldsmith.Core.Design.TurnFrame.LeastWidth + 0.03f;
                var cuts = miss > 0f;
                var floorOver = floor > TurnFloorMost;
                var narrow = leastW < least;
                var offAcross = offX > TurnSearchAcross;
                var offUp = offY > TurnSearchUp;
                if (cuts) failCut++;
                if (floorOver) failFloor++;
                if (narrow) failWidth++;
                if (offAcross) failAcross++;
                if (offUp) failUp++;
                if (paper < TurnPaperNeed) failPaper++;
                if (!cuts && !floorOver && !narrow && !offAcross && !offUp && paper > paperElse)
                {
                    paperElse = paper;
                    paperElsePose = (p, r, y);
                }
                var penalty = miss * 100f + Mathf.Max(0f, floor - TurnFloorMost) * 40f + Mathf.Max(0f, least - leastW) * 20f +
                              Mathf.Max(0f, offX - TurnSearchAcross) * 20f + Mathf.Max(0f, offY - TurnSearchUp) * 10f +
                              Mathf.Max(0f, TurnPaperNeed - paper) * 20f;
                // Past the film's own gates (TurnFrame's width and centring, a little inside them for the shot's push), a
                // pose costs far more than any shortfall in paper: round 21's search, with no pose meeting every need, traded
                // centring for paper and picked a pose whose book sat 0.23 low, and the gate (0.22) failed the film.
                var gatePenalty = Mathf.Max(0f, offY - (Worldsmith.Core.Design.TurnFrame.CentreMostUp - TurnGateRoom)) +
                                  Mathf.Max(0f, offX - (Worldsmith.Core.Design.TurnFrame.CentreMostAcross - TurnGateRoom)) +
                                  Mathf.Max(0f, Worldsmith.Core.Design.TurnFrame.LeastWidth + TurnGateRoom - leastW);
                penalty += gatePenalty * 500f;
                float score;
                if (penalty <= 0f)
                {
                    meeting++;
                    // Of the poses that meet every need, the most paper on screen (the page the viewer reads), then the
                    // book nearest AimWidth wide, the least floor, the least turned.
                    score = -paper + Mathf.Abs((leastW + mostW) * 0.5f - Worldsmith.Core.Design.TurnFrame.AimWidth) * 0.5f + floor * 0.5f + Mathf.Abs(y) * 0.001f;
                }
                else score = 1000f + penalty;
                if (score >= bestScore) continue;
                bestScore = score;
                best = (p, r, y, a, u);
                bestW = (leastW + mostW) * 0.5f;
                bestFloor = floor;
                bestMiss = miss;
                bestPaper = paper;
            }
            (_turnPitch, _turnRange, _turnYaw, _turnAcross, _turnUp) = best;
            _turnPaperReachable = meeting > 0;
            var edges = new List<string>();
            if (Mathf.Abs(_turnPitch - TurnPitchFrom) < 1e-3f || Mathf.Abs(_turnPitch - TurnPitchTo) < 1e-3f) edges.Add("pitch");
            if (Mathf.Abs(_turnRange - TurnRangeFrom) < 1e-3f || Mathf.Abs(_turnRange - TurnRangeTo) < 1e-3f) edges.Add("range");
            if (Mathf.Abs(_turnAcross - TurnAcrossTries[0]) < 1e-4f || Mathf.Abs(_turnAcross - TurnAcrossTries[TurnAcrossTries.Length - 1]) < 1e-4f) edges.Add("across");
            if (Mathf.Abs(_turnUp - TurnUpTries[0]) < 1e-4f || Mathf.Abs(_turnUp - TurnUpTries[TurnUpTries.Length - 1]) < 1e-4f) edges.Add("up");
            cam.SetPositionAndRotation(pos, rot);
            var line = $"{mark}: the turn shot looks from {_turnPitch:F0} degrees down, {_turnRange:F2} m out, {_turnYaw:+0;-0;0} degrees round, " +
                       $"at {_turnAcross:+0.00;-0.00;0} m across and {_turnUp:+0.00;-0.00;0} m over the page; the book {bestW:P0} wide, " +
                       $"{bestFloor:P1} floor along the edges, its pages {bestPaper:P0} of the frame; {meeting} of {tried} poses met every need" +
                       (edges.Count > 0 ? $"; the pick sits on the grid's edge in {string.Join(", ", edges)}" : "; the pick inside the grid on every axis");
            Debug.Log($"[DemoCapture] Turn pose needs, {mark}: of {tried} poses, {failCut} cut something FitBook keeps, " +
                      $"{failFloor} showed over {TurnFloorMost:P0} floor, {failWidth} held the book under {least0:P0} wide, " +
                      $"{failAcross} put its middle over {TurnSearchAcross:F2} across and {failUp} over {TurnSearchUp:F2} up, " +
                      $"{failPaper} covered under {TurnPaperNeed:P0} in paper; meeting every need but the paper, the most paper was " +
                      (paperElse < 0f ? "none (no pose met the others)" :
                          $"{paperElse:P1} (from {paperElsePose.p:F0} degrees down, {paperElsePose.r:F2} m out, {paperElsePose.y:+0;-0;0} degrees round)") + ".");
            var binding = new List<string>();
            for (var k = 0; k < bindsCut.Length; k++)
                if (bindsCut[k] > 0) binding.Add($"{(k < itemNames.Count ? itemNames[k] : $"item {k}")} {bindsCut[k]}");
            binding.Sort((x, y2) => int.Parse(y2.Substring(y2.LastIndexOf(' ') + 1)).CompareTo(int.Parse(x.Substring(x.LastIndexOf(' ') + 1))));
            Debug.Log($"[DemoCapture] Turn pose cuts, {mark}: what binds the poses that cut something, most first: " +
                      (binding.Count > 0 ? string.Join(", ", binding) : "nothing") + ".");
            if (meeting > 0) Debug.Log($"[DemoCapture] Turn pose: {line}.");
            else Debug.LogWarning($"[DemoCapture] Turn pose: {line}; none did, so the nearest (FitBook's pull needed {bestMiss:F3} m).");
        }

        private float BookWidthNow() => BookRect(out var r) ? Worldsmith.Core.Design.TurnFrame.Width(r.xMin, r.xMax) : 0f;

        private void PushInOnBook(bool snap)
        {
            _turnPushOn = false;
            _panBookOff = -1f;
            if (_moreNow == null || !_fitLeafSweep || !_fitThisFrame || _app == null || _app.book == null)
            {
                _turnPush = 0f;
                _turnAim = Vector2.zero;
                return;
            }
            var t = _cam.transform;
            var pos = t.position;
            var rot = t.rotation;
            var up = _anchor.up;
            PanItems();
            var before = new float[_panItems.Count];
            for (var k = 0; k < _panItems.Count; k++) before[k] = PullNeeded(_panItems[k], _panSafes[k]);
            var wordsBefore = new float[_panWords.Count];
            for (var k = 0; k < _panWords.Count; k++) wordsBefore[k] = OutOfSafe(_panWords[k]);
            void Place(Vector2 aim, float push)
            {
                t.rotation = Quaternion.AngleAxis(aim.x, up) * Quaternion.AngleAxis(aim.y, rot * Vector3.right) * rot;
                t.position = pos + t.forward * push;
            }

            // The turn: the book's middle across (not up: the leaf keeps its room above); as much of it as keeps the rest.
            var aimGoal = Vector2.zero;
            var short_ = false;
            if (BookRect(out var book) && PanItemsRect(out var all))
            {
                var hFov = Camera.VerticalToHorizontalFieldOfView(_cam.fieldOfView, _cam.aspect);
                // Across only: round 16's second film also tilted up to the middle of the book and the leaf's sweep, which
                // showed the floor past the desk's far edge (8.4% of the frame along the top, second-world, frame 2640).
                aimGoal = new Vector2(((book.xMin + book.xMax) * 0.5f - 0.5f) * hFov, 0f);
                aimGoal = Vector2.ClampMagnitude(aimGoal, TurnAimMost);
                Place(aimGoal, 0f);
                if (!PanKeeps(before, wordsBefore))
                {
                    float lo = 0f, hi = 1f;
                    for (var k = 0; k < 8; k++)
                    {
                        var mid = (lo + hi) * 0.5f;
                        Place(aimGoal * mid, 0f);
                        if (PanKeeps(before, wordsBefore)) lo = mid;
                        else hi = mid;
                    }
                    aimGoal *= lo;
                    short_ = true;
                }
            }

            // The push: to AimWidth, then on while floor shows along the edges; never past what keeps them.
            Place(aimGoal, 0f);
            var pushGoal = 0f;
            if (BookWidthNow() < Worldsmith.Core.Design.TurnFrame.AimWidth)
            {
                float keep;
                Place(aimGoal, TurnPushMost);
                if (PanKeeps(before, wordsBefore)) keep = TurnPushMost;
                else
                {
                    float lo = 0f, hi = TurnPushMost;
                    for (var k = 0; k < 10; k++)
                    {
                        var mid = (lo + hi) * 0.5f;
                        Place(aimGoal, mid);
                        if (PanKeeps(before, wordsBefore)) lo = mid;
                        else hi = mid;
                    }
                    keep = lo;
                }
                float wide;
                Place(aimGoal, keep);
                if (BookWidthNow() < Worldsmith.Core.Design.TurnFrame.AimWidth) { wide = keep; short_ = true; }
                else
                {
                    float lo = 0f, hi = keep;
                    for (var k = 0; k < 10; k++)
                    {
                        var mid = (lo + hi) * 0.5f;
                        Place(aimGoal, mid);
                        if (BookWidthNow() >= Worldsmith.Core.Design.TurnFrame.AimWidth) hi = mid;
                        else lo = mid;
                    }
                    wide = hi;
                }
                pushGoal = wide;
                Place(aimGoal, pushGoal);
                if (_roomOpen && _table != null && DeskFloorSeen() > DeskPanAim)
                    for (var d = pushGoal + TurnPushStep; d <= keep + 1e-4f; d += TurnPushStep)
                    {
                        Place(aimGoal, d);
                        if (DeskFloorSeen() > DeskPanAim) continue;
                        pushGoal = d;
                        break;
                    }
            }
            if (short_) _turnPushShort++;

            // Eased: in quickly, back slowly; the eased frame must keep them too, or it settles where the goal is.
            var aim = snap ? aimGoal : Vector2.Lerp(_turnAim, aimGoal, 0.25f);
            var push = snap ? pushGoal : Mathf.Lerp(_turnPush, pushGoal, pushGoal > _turnPush ? 0.35f : 0.08f);
            if (!snap)
            {
                Place(aim, push);
                if (!PanKeeps(before, wordsBefore)) { aim = aimGoal; push = pushGoal; }
            }
            _turnAim = aim;
            _turnPush = push;
            Place(aim, push);
            _turnPushOn = true;
            if (push > 1e-4f || aim.sqrMagnitude > 1e-6f)
            {
                _turnPushFrames++;
                _turnPushMost = Mathf.Max(_turnPushMost, push);
                _turnAimMost = Mathf.Max(_turnAimMost, aim.magnitude);
            }
        }

        // ---- the turn shots pan onto the desk ---------------------------------------------------------------------------
        // Round 25 (2655, 2785): the more worlds' turn shots showed 12.7% and 13.3% of the frame in dark floor past the desk's
        // right edge. KeepOnDesk has been off since round 22 (KeepFrameOnDesk: its tilt sat the book on the frame's bottom edge
        // and cut a tab), and no tilt or draw in can help here: the desk ends 10 cm past the right page, and the turn's fit
        // draws back for the leaf's sweep, so the book is small and the edge is in the frame. What can is a pan: the camera
        // turned about its own position, so the book moves toward the frame's right side and the desk's edge out past it,
        // the room to its left filled with desk (where the leaf turns over to). As little as it takes for the floor seen along
        // the frame's edges (cast from the camera onto the desk and the room's floor, DeskFloorSeen) to come under
        // DeskPanAim, at most DeskPanMost degrees, and only as far as cuts nothing FitBook framed (its tabs, words, island and
        // the leaf's sweep) or the book's pages any more than they were, and moves no word of the world's (the far table's
        // sign) further out of the safe area: a word already fading with the old world is let go. Eased like FitBook's pull:
        // out quickly, back slowly; settled on a cut.
        private const float DeskPanAim = 0.015f;
        private const float DeskPanMost = 15f;
        private const float DeskPanStep = 0.5f;
        private float _deskPan, _deskPanMost, _roomFloorY;
        private int _deskPanFrames, _deskPanShort;
        private Vector3 _roomCentre;
        private Quaternion _roomTurn = Quaternion.identity;
        private readonly List<List<Vector3>> _panItems = new List<List<Vector3>>();
        private readonly List<float> _panSafes = new List<float>();
        private readonly List<TMP_Text> _panWords = new List<TMP_Text>();

        private void PanOntoDesk(bool snap)
        {
            if (!_roomOpen || _table == null || _moreNow == null || !_fitLeafSweep || !_fitThisFrame) { _deskPan = 0f; return; }
            var t = _cam.transform;
            var rot = t.rotation;
            var up = _anchor.up;
            var goal = 0f;
            var floor = DeskFloorSeen();
            if (floor > DeskPanAim)
            {
                PanItems();
                var before = new float[_panItems.Count];
                for (var k = 0; k < _panItems.Count; k++) before[k] = PullNeeded(_panItems[k], _panSafes[k]);
                var wordsBefore = new float[_panWords.Count];
                for (var k = 0; k < _panWords.Count; k++) wordsBefore[k] = OutOfSafe(_panWords[k]);
                _panBookOff = _turnPushOn && BookRect(out var bookNow) ? Mathf.Abs(Worldsmith.Core.Design.TurnFrame.OffCentre(bookNow.xMin, bookNow.xMax)) : -1f;
                var best = floor;
                foreach (var side in new[] { 1f, -1f })
                    for (var a = DeskPanStep; a <= DeskPanMost + 1e-3f; a += DeskPanStep)
                    {
                        t.rotation = Quaternion.AngleAxis(side * a, up) * rot;
                        if (!PanKeeps(before, wordsBefore)) break;
                        var seen = DeskFloorSeen();
                        if (seen < best - 1e-4f) { best = seen; goal = side * a; }
                        if (seen <= DeskPanAim) break;
                    }
                if (best > DeskPanAim) _deskPanShort++;
                t.rotation = rot;
                // The eased pan must keep the frame too: where it doesn't (the goal swung to the other side), it settles.
                var eased = snap ? goal : Mathf.Lerp(_deskPan, goal, Mathf.Abs(goal) > Mathf.Abs(_deskPan) ? 0.35f : 0.08f);
                if (!snap && Mathf.Abs(eased) > 1e-3f)
                {
                    t.rotation = Quaternion.AngleAxis(eased, up) * rot;
                    if (!PanKeeps(before, wordsBefore)) eased = goal;
                    t.rotation = rot;
                }
                _panBookOff = -1f;
                _deskPan = eased;
            }
            else _deskPan = snap ? 0f : Mathf.Lerp(_deskPan, 0f, 0.08f);
            if (Mathf.Abs(_deskPan) <= 1e-3f) { _deskPan = 0f; return; }
            t.rotation = Quaternion.AngleAxis(_deskPan, up) * rot;
            _deskPanFrames++;
            _deskPanMost = Mathf.Max(_deskPanMost, Mathf.Abs(_deskPan));
        }

        /// <summary>
        /// What a pan onto the desk may not cut any more than it is: FitBook's items with their margins, and the book's pages
        /// (FitSafe); and the world's own words on show that are not fading with the old world.
        /// </summary>
        private void PanItems()
        {
            _panItems.Clear();
            _panSafes.Clear();
            _panItems.AddRange(_fitItems);
            _panSafes.AddRange(_fitSafes);
            var book = _app != null && _app.book != null ? _app.book : null;
            if (book != null)
            {
                var pages = new List<Vector3>();
                AddCorners(new Bounds(new Vector3(0f, 0.01f, 0f), new Vector3(2f * book.pageWidth, 0.02f, book.pageDepth)), book.transform, pages);
                _panItems.Add(pages);
                _panSafes.Add(FitSafe);
            }
            _panWords.Clear();
            foreach (var w in UnityEngine.Object.FindObjectsByType<TMP_Text>())
            {
                if (!Showing(w) || OfThePage(w) || w.GetComponentInParent<VillagerView>() != null || FadingAway(w.transform)) continue;
                var r = w.GetComponent<Renderer>();
                if (r == null || !r.enabled || !ScreenRect(w, out var rect)) continue;
                if (rect.xMax < 0f || rect.xMin > 1f || rect.yMax < 0f || rect.yMin > 1f) continue;
                _panWords.Add(w);
            }
        }

        /// <summary>Whether a transform is part of the old world's expansion fading away (ExpansionView.FadeOff).</summary>
        private static bool FadingAway(Transform t)
        {
            for (var p = t; p != null; p = p.parent)
                if (p.name == "Expansion (fading away)") return true;
            return false;
        }

        /// <summary>How far a text on screen stands out of the safe area across (0 inside it, more the further out; 1 off screen).</summary>
        private float OutOfSafe(TMP_Text w)
        {
            if (!ScreenRect(w, out var rect)) return 1f;
            return Mathf.Max(0f, Mathf.Max(TextSafe - rect.xMin, rect.xMax - (1f - TextSafe)));
        }

        private bool PanKeeps(float[] before, float[] wordsBefore)
        {
            for (var k = 0; k < _panItems.Count; k++)
                if (PullNeeded(_panItems[k], _panSafes[k]) > before[k] + 1e-4f) return false;
            for (var k = 0; k < _panWords.Count; k++)
                if (OutOfSafe(_panWords[k]) > wordsBefore[k] + 1e-4f) return false;
            // After the push in (PushInOnBook), the pan keeps the book's middle within TurnFrame.CentreMostAcross of the
            // frame's, or no further off than it was.
            if (_panBookOff >= 0f && BookRect(out var book) &&
                Mathf.Abs(Worldsmith.Core.Design.TurnFrame.OffCentre(book.xMin, book.xMax)) >
                Mathf.Max(Worldsmith.Core.Design.TurnFrame.CentreMostAcross, _panBookOff) + 1e-4f) return false;
            return true;
        }

        private const int DeskSeenAcross = 32, DeskSeenUp = 18;

        /// <summary>
        /// The share of the frame, along its edges (DeskFloorBand deep, as NoteDeskVoid measures it), whose ray goes past the
        /// desk and down onto the room's floor: the dark floor the frame would show, from where the camera is now.
        /// </summary>
        private float DeskFloorSeen()
        {
            int all = 0, floor = 0;
            for (var iy = 0; iy < DeskSeenUp; iy++)
                for (var ix = 0; ix < DeskSeenAcross; ix++)
                {
                    all++;
                    var vx = (ix + 0.5f) / DeskSeenAcross;
                    var vy = (iy + 0.5f) / DeskSeenUp;
                    var edge = Mathf.Min(Mathf.Min(vx, 1f - vx), Mathf.Min(vy, 1f - vy));
                    if (edge >= DeskFloorBand) continue;
                    if (SeesFloor(new Vector2(vx, vy))) floor++;
                }
            return all == 0 ? 0f : floor / (float)all;
        }

        /// <summary>Whether the ray through a viewport point goes past the desk and meets the room's floor inside its walls.</summary>
        private bool SeesFloor(Vector2 viewport)
        {
            if (!PastDesk(viewport)) return false;
            var ray = _cam.ViewportPointToRay(new Vector3(viewport.x, viewport.y, 0f));
            if (ray.direction.y > -1e-5f) return false;
            var s = (_roomFloorY - ray.origin.y) / ray.direction.y;
            if (s <= 0f) return false;
            var local = Quaternion.Inverse(_roomTurn) * (ray.origin + ray.direction * s - _roomCentre);
            return Mathf.Abs(local.x) < Worldsmith.Core.Room.PaperRoom.HalfWidth && Mathf.Abs(local.z) < Worldsmith.Core.Room.PaperRoom.HalfDepth;
        }

        /// <summary>The point the camera looks at on the desk's top (where its line of sight meets it), or 0.6 m ahead if it doesn't.</summary>
        private Vector3 DeskPivot() => DeskPivot(_cam.transform.position, _cam.transform.rotation);

        private Vector3 DeskPivot(Vector3 pos, Quaternion rot)
        {
            var fwd = rot * Vector3.forward;
            var o = _table.InverseTransformPoint(pos);
            var v = _table.InverseTransformVector(fwd);
            if (v.y < -1e-6f)
            {
                var s = (0.5f - o.y) / v.y;
                if (s > 0f) return _table.TransformPoint(o + v * s);
            }
            return pos + fwd * 0.6f;
        }

        /// <summary>Puts the camera at its pose (pos, rot) turned about the pivot by `degrees` over its own right axis: up and looking down more.</summary>
        private void TiltOver(Vector3 pivot, Vector3 pos, Quaternion rot, float degrees)
        {
            var q = Quaternion.AngleAxis(degrees, rot * Vector3.right);
            _cam.transform.SetPositionAndRotation(pivot + q * (pos - pivot), q * rot);
        }

        /// <summary>
        /// Measures the frame just written in the more worlds' shots: the share of the frame that is near black (under
        /// CutDarkLuma), in a corner (DeskVoidReach), and seen past the desk's edge. Over DeskVoidMost fails the film, once a shot.
        /// </summary>
        private void NoteDeskVoid()
        {
            if (!_roomOpen || _table == null || _moreNow == null || _fadeLevel < 0.999f) return;
            var data = _frameTex.GetRawTextureData<byte>();
            int w = _frameTex.width, h = _frameTex.height;
            if (data.Length < w * h * 3) return; // RGB24, rows packed, the bottom row first
            int all = 0, past = 0, floor = 0;
            for (var y = DeskVoidStep / 2; y < h; y += DeskVoidStep)
                for (var x = DeskVoidStep / 2; x < w; x += DeskVoidStep)
                {
                    all++;
                    var vx = (x + 0.5f) / w;
                    var vy = (y + 0.5f) / h;
                    var near = Mathf.Min(vx, 1f - vx) + Mathf.Min(vy, 1f - vy);
                    var edge = Mathf.Min(Mathf.Min(vx, 1f - vx), Mathf.Min(vy, 1f - vy));
                    if (near >= DeskVoidReach && edge >= DeskFloorBand) continue;
                    var i = (y * w + x) * 3;
                    var l = (0.2126f * data[i] + 0.7152f * data[i + 1] + 0.0722f * data[i + 2]) / 255f;
                    if (l >= DeskFloorLuma || !PastDesk(new Vector2(vx, vy))) continue;
                    if (edge < DeskFloorBand) floor++;
                    if (near < DeskVoidReach && l < CutDarkLuma) past++;
                }
            if (all == 0) return;
            NoteDeskFloor(floor / (float)all);
            _deskVoidFrames++;
            var share = past / (float)all;
            if (share > _deskVoidWorst)
            {
                _deskVoidWorst = share;
                _deskVoidWorstShot = $"{_shotName}, frame {_frame - 1}";
            }
            if (share <= DeskVoidMost || !_deskVoidFailed.Add(_shotName)) return;
            var what = $"desk: {_shotName} showed the floor past the desk's edge in a corner, {share:P1} of the frame at frame {_frame - 1} (over {DeskVoidMost:P1})";
            Debug.LogWarning($"[DemoCapture] {what}.");
            _subjectFailures.Add(what);
        }

        // ---- the void gate: no shot looks into empty black ------------------------------------------------------------
        // Round 21's bridge shot opened on 21% of the frame black and its outpost kept 7.6% in its top corners, the floor past
        // the desk under the dawn light, which the desk gate (the more worlds only) and the cut gate (a cut's first frames,
        // against the frames after them) both let through. Every frame of every shot but the closing fade is now sampled
        // every VoidStep pixels (FrameVoid): the share of the frame that is essentially black in its top band or a corner
        // over FrameVoid.MostShare fails the film, once a shot.
        private const int VoidStep = 12;
        private int _voidFrames;
        private float _voidWorst;
        private string _voidWorstShot;
        private readonly HashSet<string> _voidFailed = new HashSet<string>();

        /// <summary>Measures the frame just written for void (FrameVoid) and fails the film, once a shot, when there is too much.</summary>
        private void NoteVoid()
        {
            if (_fadeLevel < 0.999f) return; // the closing fade goes to black on purpose
            var data = _frameTex.GetRawTextureData<byte>();
            int w = _frameTex.width, h = _frameTex.height;
            if (data.Length < w * h * 3) return; // RGB24, rows packed, the bottom row first
            int all = 0, black = 0;
            for (var y = VoidStep / 2; y < h; y += VoidStep)
                for (var x = VoidStep / 2; x < w; x += VoidStep)
                {
                    all++;
                    if (!FrameVoid.Watched((x + 0.5f) / w, (y + 0.5f) / h)) continue;
                    var i = (y * w + x) * 3;
                    if (FrameVoid.IsVoid(data[i], data[i + 1], data[i + 2])) black++;
                }
            if (all == 0) return;
            _voidFrames++;
            var share = FrameVoid.Share(black, all);
            if (share > _voidWorst)
            {
                _voidWorst = share;
                _voidWorstShot = $"{_shotLabel}, frame {_frame - 1}";
            }
            if (!FrameVoid.Fails(share) || !_voidFailed.Add(_shotLabel ?? _shotName ?? "")) return;
            var what = $"void: {_shotLabel} looked into empty black in its top band or a corner, {share:P1} of the frame at frame {_frame - 1} " +
                       $"(over {FrameVoid.MostShare:P1}; pixels no brighter than {FrameVoid.VoidLevel} of 255)";
            Debug.LogWarning($"[DemoCapture] {what}.");
            _subjectFailures.Add(what);
        }

        // ---- the cut gate: no cut opens on an empty frame -------------------------------------------------------
        // Round 9's bridge cut opened on two frames of black void (the room not built yet), which the text check, looking
        // at words only, let through. Each cut's first CutFrames frames are measured (their mean luma and the share of the
        // frame darker than CutDarkLuma, sampled every CutSampleStep pixels) against the CutReferenceFrames after them. A
        // first frame with CutDarkMore more of it dark than those and its mean luma under CutLumaShare of theirs is nearly
        // empty next to its neighbours, and fails the film. A cut to a darker scene darkens the frames after it too, so it
        // doesn't count; a dawn that brightens a little over the reference frames is far inside the margins.
        private const int CutFrames = 6, CutReferenceFrames = 6, CutSampleStep = 8;
        private const float CutDarkLuma = 20f / 255f, CutDarkMore = 0.25f, CutLumaShare = 0.6f;
        private int _cutAt = -1;
        private string _cutName;
        private readonly List<(float luma, float dark)> _cutOpening = new List<(float, float)>();
        private readonly List<(float luma, float dark)> _cutLater = new List<(float, float)>();
        private int _cutsJudged, _cutVoids;

        /// <summary>Measures the frame just written (_frameTex) if it is among the first frames of its cut.</summary>
        private void NoteCutLight()
        {
            if (_shotStart != _cutAt)
            {
                JudgeCut();
                _cutAt = _shotStart;
                _cutName = _shotName;
                _cutOpening.Clear();
                _cutLater.Clear();
            }
            var into = _frame - 1 - _shotStart; // Write has counted this frame already
            if (into < 0 || into >= CutFrames + CutReferenceFrames) return;
            FrameLight(_frameTex, out var luma, out var dark);
            (into < CutFrames ? _cutOpening : _cutLater).Add((luma, dark));
        }

        /// <summary>The mean luma (0 to 1) of a frame and the share of it darker than CutDarkLuma, from a sparse grid.</summary>
        private static void FrameLight(Texture2D tex, out float luma, out float dark)
        {
            luma = dark = 0f;
            var data = tex.GetRawTextureData<byte>();
            int w = tex.width, h = tex.height, n = 0, darkCount = 0;
            if (data.Length < w * h * 3) return; // RGB24: three bytes a pixel, rows packed
            var sum = 0.0;
            for (var y = CutSampleStep / 2; y < h; y += CutSampleStep)
                for (var x = CutSampleStep / 2; x < w; x += CutSampleStep)
                {
                    var i = (y * w + x) * 3;
                    var l = (0.2126f * data[i] + 0.7152f * data[i + 1] + 0.0722f * data[i + 2]) / 255f;
                    sum += l;
                    if (l < CutDarkLuma) darkCount++;
                    n++;
                }
            if (n == 0) return;
            luma = (float)(sum / n);
            dark = darkCount / (float)n;
        }

        /// <summary>Judges the cut last measured (NoteCutLight): a first frame nearly empty next to the frames after it fails the film.</summary>
        private void JudgeCut()
        {
            if (_cutAt < 0 || _cutOpening.Count == 0 || _cutLater.Count == 0) return;
            float refLuma = 0f, refDark = 0f;
            foreach (var (luma, dark) in _cutLater) { refLuma += luma; refDark += dark; }
            refLuma /= _cutLater.Count;
            refDark /= _cutLater.Count;
            _cutsJudged++;
            for (var k = 0; k < _cutOpening.Count; k++)
            {
                var (luma, dark) = _cutOpening[k];
                if (dark <= refDark + CutDarkMore || luma >= CutLumaShare * refLuma) continue;
                _cutVoids++;
                var what = $"cut: {_cutName} opened nearly empty at frame {_cutAt + k} ({k} after the cut): {dark:P0} of it dark " +
                           $"and mean luma {luma:F3}, against {refDark:P0} and {refLuma:F3} over the next {_cutLater.Count} frames";
                Debug.LogWarning($"[DemoCapture] {what}.");
                _subjectFailures.Add(what);
                break; // one line a cut
            }
            _cutOpening.Clear();
            _cutLater.Clear();
            _cutAt = -1;
        }

        private void Write(RenderTexture rt, Texture2D tex, string path, bool jpg)
        {
            _cam.targetTexture = rt;
            _cam.Render();
            var previous = RenderTexture.active;
            RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0, false);
            if (jpg) FadeFrame(tex);
            tex.Apply(false);
            RenderTexture.active = previous;
            _cam.targetTexture = null;
            File.WriteAllBytes(path, jpg ? tex.EncodeToJPG(95) : tex.EncodeToPNG());
        }

        /// <summary>
        /// Places the camera on a circle around the island: yaw in degrees from straight in front of the
        /// player, horizontal distance and height in metres, and how far above the page to look.
        /// </summary>
        /// <summary>A point on the atlas in its own frame: across (right page positive), up, and away from the reader.</summary>
        private Vector3 OnBook(float across, float up, float away) =>
            _anchor.position + _anchor.right * across + _anchor.up * up + _anchor.forward * away;

        private Vector3? _fanAim;

        /// <summary>
        /// The whisper shot once the cards are up: from <paramref name="reader"/> (where the fan was placed for),
        /// stepped back <paramref name="back"/> metres along the line of sight, aimed between the fan's middle and the
        /// villager's head (eased, so the aim doesn't jump when the cards appear).
        /// </summary>
        private void FrameFan(Vector3 reader, Vector3 head, float back)
        {
            var goal = head;
            if (_app.book != null && _app.book.TryGetCards(out var cards)) goal = Vector3.Lerp(head, cards, 0.5f);
            _fanAim = _fanAim.HasValue ? Vector3.Lerp(_fanAim.Value, goal, 0.2f) : goal;
            var aim = _fanAim.Value;
            var line = reader - aim;
            if (line.sqrMagnitude < 1e-6f) line = -_anchor.forward;
            _cam.transform.position = reader + line.normalized * back;
            _cam.transform.LookAt(aim, _anchor.up);
        }

        private void Orbit(float yaw, float distance, float height, float lookUp) =>
            OrbitAt(_anchor.position + _anchor.up * lookUp, yaw, distance, height);

        /// <summary>The same circle around any point, such as a villager's head.</summary>
        private void OrbitAt(Vector3 target, float yaw, float distance, float height)
        {
            // Yaw 0 is where the player sits: on the anchor's -z side, looking along +z.
            var dir = Quaternion.AngleAxis(yaw, _anchor.up) * -_anchor.forward;
            _cam.transform.position = target + dir * distance + _anchor.up * height;
            _cam.transform.LookAt(target, _anchor.up);
        }

        private const float GazeDistance = 0.13f, GazeHeight = 0.05f;

        private Vector3 _framed, _framedVel;
        private VillagerView _gazeHero; // the gaze shot's hero while the gaze is filmed, whose held line Framed aims for
        // How long Framed's aim takes to ease to a new goal (SmoothDamp's smooth time). Round 15's film jolted the gaze
        // as its line came out (0:26.0): a per-frame lerp of 8% moves fastest on the very frame its goal jumps.
        private const float FramedSeconds = 0.6f;

        /// <summary>
        /// Where to aim at a villager so their words stay in frame: the head, eased toward the middle of
        /// head and speech slip while they speak (the slip hangs above and beside the head). A spring (SmoothDamp) that
        /// starts from rest, never a per-frame lerp, so a goal that moves sets the camera off gently. While the gaze hero's
        /// line is held (HoldGazeLine), the goal is already the held slip's middle, so it doesn't move when the line comes out.
        /// </summary>
        private Vector3 Framed(VillagerView v, Vector3 head)
        {
            var goal = head;
            if (v != null && v == _gazeHero && _gazeWords != null && !_gazeLineOut)
            {
                var slip = Vector3.zero;
                for (var i = 0; i < 4; i++) slip += _gazeSlipFrom[i];
                goal = Vector3.Lerp(head, v.transform.position + slip * 0.25f, 0.5f);
            }
            else if (v != null && v.Speaking) goal = Vector3.Lerp(head, v.SpeechCentre, 0.5f);
            if ((_framed - head).sqrMagnitude > 0.01f) { _framed = head; _framedVel = Vector3.zero; } // a new subject: start on them
            _framed = Vector3.SmoothDamp(_framed, goal, ref _framedVel, FramedSeconds, Mathf.Infinity, 1f / Fps);
            return _framed;
        }

        /// <summary>
        /// A yaw, as near the player's side as it can be, from which nothing but bare ground stands between
        /// the camera and the villager's head. False when every side is blocked.
        /// </summary>
        private bool ClearYaw(Transform villager, float distance, float height, out float yaw)
        {
            Physics.SyncTransforms();
            var head = Head(villager);
            for (var step = 0; step <= 9; step++)
                foreach (var sign in step == 0 ? new[] { 1f } : new[] { 1f, -1f })
                {
                    yaw = sign * step * 20f;
                    var dir = Quaternion.AngleAxis(yaw, _anchor.up) * -_anchor.forward;
                    var from = head + dir * distance + _anchor.up * height;
                    if (Clear(from, head, villager)) return true;
                }
            yaw = 0f;
            return false;
        }

        /// <summary>
        /// Whether the camera sees the target from here, judged against the island's real geometry: every
        /// mesh on the island gets a collider for the capture (houses are drawn in shared batches, so no
        /// box per house tells the truth), and both the head and the body must be in plain sight.
        /// </summary>
        private bool Clear(Vector3 from, Vector3 to, Transform target)
        {
            EnsureSightColliders();
            return Seen(from, to, target) && Seen(from, to - _anchor.up * 0.015f, target);
        }

        private bool Seen(Vector3 from, Vector3 to, Transform target)
        {
            var d = to - from;
            foreach (var hit in Physics.RaycastAll(from, d.normalized, d.magnitude - 0.004f, ~0, QueryTriggerInteraction.Collide))
                if (!hit.transform.IsChildOf(target)) return false;
            return true;
        }

        private bool _sightColliders;
        private readonly List<MeshCollider> _addedColliders = new List<MeshCollider>();

        /// <summary>Takes the capture's sight colliders away again, so the app's own taps see the island as before.</summary>
        private void DropSightColliders()
        {
            foreach (var c in _addedColliders) if (c != null) UnityEngine.Object.Destroy(c.gameObject);
            _addedColliders.Clear();
            _sightColliders = false; // a later sight test (the shrine's) gives them back, with whatever has been built since
            Physics.SyncTransforms();
        }

        private const int SightLayer = 31;

        private void EnsureSightColliders()
        {
            if (_sightColliders) return;
            _sightColliders = true;
            if (_app.gaze != null) _app.gaze.layers &= ~(1 << SightLayer);
            if (_app.gestures != null) _app.gestures.layers &= ~(1 << SightLayer);
            var added = 0;
            foreach (var root in new Component[] { _app.director.island, _app.director.expansion })
            {
                if (root == null) continue;
                foreach (var mf in root.GetComponentsInChildren<MeshFilter>())
                {
                    if (mf.sharedMesh == null || mf.GetComponent<Collider>() != null) continue;
                    if (mf.GetComponentInParent<VillagerView>() != null) continue; // villagers keep their own
                    var r = mf.GetComponent<Renderer>();
                    if (r == null || !r.enabled) continue;
                    // On a child in a layer of its own, which the app's gaze and pinch rays are told to skip,
                    // so the sight test never stops the villager from noticing the viewer.
                    var sight = new GameObject("CaptureSight") { layer = SightLayer };
                    sight.transform.SetParent(mf.transform, false);
                    var mc = sight.AddComponent<MeshCollider>();
                    mc.sharedMesh = mf.sharedMesh;
                    _addedColliders.Add(mc);
                    added++;
                }
            }
            Physics.SyncTransforms();
            Debug.Log($"[DemoCapture] {added} island meshes given colliders for the gaze sight test.");
        }

        private float NearestBuilding(Vector3 p)
        {
            var near = float.MaxValue;
            foreach (var b in BuildingBoxes()) near = Mathf.Min(near, Mathf.Sqrt(b.SqrDistance(p)));
            return near;
        }

        private List<Bounds> _buildingBoxes;

        private List<Bounds> BuildingBoxes()
        {
            if (_buildingBoxes != null) return _buildingBoxes;
            _buildingBoxes = new List<Bounds>();
            var director = _app.director;
            var world = director.CurrentWorld;
            if (world?.structures == null || director.island == null) return _buildingBoxes;
            foreach (var st in world.structures)
            {
                var t = director.island.FindStructure(st.id);
                if (t == null) continue;
                var col = t.GetComponentInChildren<Collider>();
                var b = col != null && col.enabled ? col.bounds : new Bounds(t.position + _anchor.up * 0.04f, new Vector3(0.06f, 0.08f, 0.06f));
                foreach (var r in t.GetComponentsInChildren<Renderer>())
                    if (r.enabled && r.bounds.size.x < 0.2f && r.bounds.size.z < 0.2f) b.Encapsulate(r.bounds);
                _buildingBoxes.Add(b);
            }
            Debug.Log($"[DemoCapture] {_buildingBoxes.Count} buildings to keep out of the gaze shot.");
            return _buildingBoxes;
        }

        // The expansion shots: seconds the paper table takes to rise and the bridge to be laid, and whether the
        // shot's own camera move is kept as it is (no turning to keep speech slips in frame).
        private const float TableRiseSeconds = 1.2f, BridgeSeconds = 4.6f;
        // The most frames run unfilmed before the bridge's cut while the room is built (OpenTheRoom, the crossing begun).
        // Round 14 (V10) waits for the far table to stand too: its whole rise (TableRiseSeconds) and a slip's unroll, with room.
        private const int RoomWarmFrames = 60;
        // The share of its height the far table has risen to before the bridge shot cuts in (the rise eases out, so the
        // last of it is a few hundredths of a millimetre).
        private const float TableStands = 0.995f;

        /// <summary>True while a speaking villager's slip is still unrolling (its words not yet whole on the paper).</summary>
        private static bool SlipUnrolling(WorldDirector director)
        {
            if (director == null || director.Villagers == null) return false;
            foreach (var v in director.Villagers)
                if (v != null && v.Speaking && v.SlipOpen < 0.999f) return true;
            return false;
        }
        private bool _steady;
        private Vector3? _buildAim;
        private Vector3 _bridgeFrom, _bridgeTo;
        private bool _haveBridge;

        /// <summary>
        /// For the expansion shots the endless capture table becomes a desk with an edge a little way past the
        /// right page, over a floor at the room's floor height, so the village's paper table stands on the floor
        /// across a real drop and the bridge spans it, the way it would beside a desk in a room. The desk is a lighter
        /// oak with a clean inked edge, the floor far below it dark boards, and nothing else stands under it: its legs
        /// are out of every shot, so none is drawn to stand in the gap as an odd dark panel. Walls and a ceiling close the
        /// room round it (BuildWalls), so nothing past the desk is empty dark.
        /// </summary>
        private void OpenTheRoom()
        {
            if (_table == null) return;
            _roomOpen = true;
            var book = _app.book.transform;
            // Book-space: the desk runs from well behind the left page to DeskEdge past the spine, and far back.
            const float deskEdge = 0.46f, deskLeft = -1.6f, deskNear = -0.9f, deskFar = 1.4f, deskThick = 0.04f;
            const float deskTopY = -0.0145f;
            _table.localScale = new Vector3(deskEdge - deskLeft, deskThick, deskFar - deskNear);
            _table.localPosition = new Vector3((deskEdge + deskLeft) * 0.5f, deskTopY - deskThick * 0.5f, (deskFar + deskNear) * 0.5f);
            PaintDesk(_table.GetComponent<Renderer>(), book.position); // its light still pools round the book

            // The desk's open edge: its side a shade darker than its top, and an ink line along the top of that side,
            // so the edge the bridge leaves over reads as one clean drawn line.
            var depth = deskFar - deskNear;
            var midZ = (deskFar + deskNear) * 0.5f;
            var side = SetPiece("Capture desk side", new Vector3(0.002f, deskThick, depth), book.TransformPoint(new Vector3(deskEdge + 0.0008f, deskTopY - deskThick * 0.5f, midZ)), new Color(DeskColour.r * 0.62f, DeskColour.g * 0.62f, DeskColour.b * 0.62f));
            side.transform.rotation = book.rotation;
            RoomPaper(side.GetComponent<Renderer>());
            var ink = SetPiece("Capture desk edge", new Vector3(0.0034f, 0.0045f, depth), book.TransformPoint(new Vector3(deskEdge + 0.0006f, deskTopY - 0.0021f, midZ)), new Color(0.12f, 0.105f, 0.12f));
            ink.transform.rotation = book.rotation;

            var room = _app.director.expansion != null ? _app.director.expansion.room : null;
            var floorY = room != null ? room.ToWorld(new Worldsmith.Core.Room.Vec3(0f, 0f, 0f)).y : 0f;
            _roomFloorY = floorY;
            _roomCentre = new Vector3(book.position.x, floorY, book.position.z);
            _roomTurn = Quaternion.Euler(0f, book.eulerAngles.y, 0f);
            var floor = SetPiece("Capture floor", new Vector3(TableSize, 0.02f, TableSize), new Vector3(book.position.x, floorY - 0.01f, book.position.z), FloorColour);
            floor.transform.rotation = Quaternion.Euler(0f, book.eulerAngles.y, 0f);
            RoomPaper(floor.GetComponent<Renderer>());
            BuildWalls(book, floorY);
        }

        /// <summary>
        /// The room's walls and ceiling round the desk (PaperRoom's layout, centred under the book and turned with it), so a
        /// shot that looks up past the desk sees a room and not the dark beyond the floor (round 21: the outpost kept 7.6% of
        /// its frame near black in its top corners). Drawn as paper like the rest of the set: card panels with ink seams, a
        /// skirting board and a band under the ceiling, each with an ink line. Nothing of it casts a shadow (the ceiling
        /// would put the whole room in one), and it has no colliders, so no sight test meets it.
        /// </summary>
        private void BuildWalls(Transform book, float floorY)
        {
            var room = new GameObject("Capture room").transform;
            room.SetPositionAndRotation(new Vector3(book.position.x, floorY, book.position.z), Quaternion.Euler(0f, book.eulerAngles.y, 0f));
            var ceiling = Worldsmith.Core.Room.PaperRoom.CeilingOver(book.position.y - floorY);
            var panelHigh = ceiling - Worldsmith.Core.Room.PaperRoom.Skirting - Worldsmith.Core.Room.PaperRoom.CeilingBand;
            foreach (var w in Worldsmith.Core.Room.PaperRoom.Walls())
            {
                // The wall's own frame: x along it, z into the room, y up from the floor, its origin at the middle of its foot.
                var wall = new GameObject("Capture wall").transform;
                wall.SetParent(room, false);
                wall.localPosition = new Vector3(w.X, 0f, w.Z);
                wall.localRotation = Quaternion.LookRotation(new Vector3(w.InX, 0f, w.InZ), Vector3.up);
                var middles = Worldsmith.Core.Room.PaperRoom.PanelMiddles(w.Length, out var width);
                var midY = Worldsmith.Core.Room.PaperRoom.Skirting + panelHigh * 0.5f;
                for (var i = 0; i < middles.Length; i++)
                {
                    var tone = (i & 1) == 0 ? WallPaper : new Color(WallPaper.r * WallFoldShade, WallPaper.g * WallFoldShade, WallPaper.b * WallFoldShade);
                    RoomPiece(wall, new Vector3(width, panelHigh, WallCard), new Vector3(middles[i], midY, -WallCard * 0.5f), tone);
                    if (i > 0)
                        RoomPiece(wall, new Vector3(WallSeam, panelHigh, 0.002f), new Vector3(middles[i] - width * 0.5f, midY, 0.001f), RoomInk);
                }
                // The trims stop short of the corners by their depth, so two walls' trims never share a face there.
                var trim = w.Length - 2f * WallTrim;
                var skirting = Worldsmith.Core.Room.PaperRoom.Skirting;
                var band = Worldsmith.Core.Room.PaperRoom.CeilingBand;
                RoomPiece(wall, new Vector3(trim, skirting, WallTrim), new Vector3(0f, skirting * 0.5f, WallTrim * 0.5f), WallSkirting);
                RoomPiece(wall, new Vector3(trim, RoomInkLine, WallTrim + 0.002f), new Vector3(0f, skirting, WallTrim * 0.5f), RoomInk);
                RoomPiece(wall, new Vector3(trim, band, WallTrim), new Vector3(0f, ceiling - band * 0.5f, WallTrim * 0.5f), WallBand);
                RoomPiece(wall, new Vector3(trim, RoomInkLine, WallTrim + 0.002f), new Vector3(0f, ceiling - band, WallTrim * 0.5f), RoomInk);
            }
            RoomPiece(room, new Vector3(2f * Worldsmith.Core.Room.PaperRoom.HalfWidth, 0.02f, 2f * Worldsmith.Core.Room.PaperRoom.HalfDepth),
                      new Vector3(0f, ceiling + 0.01f, 0f), CeilingPaper);
        }

        /// <summary>One piece of the room: a paper box under <paramref name="parent"/>, casting no shadow, with no collider.</summary>
        private static void RoomPiece(Transform parent, Vector3 size, Vector3 localPos, Color colour)
        {
            var go = new GameObject("Room paper");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = size;
            go.AddComponent<MeshFilter>().sharedMesh = PaperMeshes.Box;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = FolioMaterials.Paper;
            r.shadowCastingMode = ShadowCastingMode.Off;
            var block = new MaterialPropertyBlock();
            block.SetColor("_BaseColor", colour);
            r.SetPropertyBlock(block);
            RoomPaper(r);
        }

        /// <summary>
        /// The desk's paint, the same for the endless table of act one and the room's desk after it, so it reads as one table
        /// all film: DeskColour, as paper that belongs to the room (RoomPaper). The paper shader darkens toward grazing
        /// angles, which across a 40 m table read as a black band behind low shots (the outpost); RoomPaper takes that off.
        /// It is wood, not one flat brown (round 14, V7: act one sat in two flat browns): the paper shader's _Wood gives it a
        /// pool of light round the book (<paramref name="centre"/>) that falls off gently away from it, and long streaks of
        /// grain, never more than about 16% off DeskColour, so the desk and void checks see the same desk.
        /// </summary>
        private static void PaintDesk(Renderer r, Vector3 centre)
        {
            if (r == null) return;
            var block = new MaterialPropertyBlock();
            r.GetPropertyBlock(block);
            block.SetColor("_BaseColor", DeskColour);
            block.SetFloat("_Wood", DeskWood);
            block.SetVector("_WoodCentre", new Vector4(centre.x, centre.y, centre.z, 0f));
            r.SetPropertyBlock(block);
            RoomPaper(r);
        }

        /// <summary>How much of the paper shader's desk grain and falloff the desk takes (_Wood, 0 to 1).</summary>
        private const float DeskWood = 1f;

        /// <summary>
        /// Paper that belongs to the room: lit as the room (no night blue, never dimmed below most of its daylight), with a
        /// little light of its own (RoomGlow) and no darkening toward grazing angles (a wall seen along its length would
        /// otherwise fade to an ink band), so it never sinks to black at any hour.
        /// </summary>
        private static void RoomPaper(Renderer r)
        {
            if (r == null) return;
            var block = new MaterialPropertyBlock();
            r.GetPropertyBlock(block);
            block.SetFloat("_Emission", RoomGlow);
            if (r.sharedMaterial != null && r.sharedMaterial.HasProperty("_EdgeDarken")) block.SetFloat("_EdgeDarken", 0f);
            r.SetPropertyBlock(block);
            FolioMaterials.LitAsRoom(r);
        }

        private static GameObject SetPiece(string name, Vector3 size, Vector3 position, Color colour)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            UnityEngine.Object.Destroy(go.GetComponent<Collider>());
            go.transform.position = position;
            go.transform.localScale = size;
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = FolioMaterials.Paper;
            var block = new MaterialPropertyBlock();
            block.SetColor("_BaseColor", colour);
            r.SetPropertyBlock(block);
            return go;
        }

        /// <summary>
        /// The bridge shot: from the reader's side and a little from the island's end, high enough to look down into
        /// the drop past the desk's edge, far enough back that the island's edge, the drop and the far paper table
        /// share the frame the whole time (the bridge leaving the book is the point). It dollies in a little and along
        /// with the build, aimed at the span's middle drawn a quarter of the way toward the plank going in, so the
        /// porter and the newest planks stay near the middle of the frame.
        /// </summary>
        private void FollowBuild(float t)
        {
            var up = _anchor.up;
            Vector3 aim;
            var built = _app.director.expansion;
            if (built != null && built.TryLatest(out var from, out var to, out var front, out _))
            {
                _bridgeFrom = from;
                _bridgeTo = to;
                _haveBridge = true;
                aim = Vector3.Lerp(Vector3.Lerp(from, to, 0.5f), front, 0.25f) - up * 0.01f;
            }
            else aim = OnBook(0.45f, 0.01f, 0f); // where the expedition will go: past the right page
            _buildAim = _buildAim.HasValue ? Vector3.Lerp(_buildAim.Value, aim, 0.1f) : aim;
            var e = Ease(t);
            OrbitAt(_buildAim.Value, Mathf.Lerp(30f, 18f, e), Mathf.Lerp(0.68f, 0.6f, e), Mathf.Lerp(0.36f, 0.28f, e));
        }

        /// <summary>
        /// The outpost shot: it opens where the bridge shot left off, on the whole crossing (the island's edge, the
        /// bridge and the far table), so the outpost is seen to be at the end of that bridge; then it pushes in from
        /// beside the bridge head, low, turning a little toward the reader's side so the tent, the hut, the flag and the
        /// sign stand clear against the room.
        /// </summary>
        private void PushInOnOutpost(float t)
        {
            var up = _anchor.up;
            var wideAim = _haveBridge ? Vector3.Lerp(_bridgeFrom, _bridgeTo, 0.6f) - up * 0.01f : OnBook(0.48f, 0.01f, 0f);
            var wideDir = Quaternion.AngleAxis(18f, up) * -_anchor.forward;
            var widePos = wideAim + wideDir * 0.6f + up * 0.28f;
            PushInPose(t, out var pos, out var aim);
            var w = Ease(Mathf.Clamp01(t / 0.7f));
            aim = Vector3.Lerp(wideAim, aim, w);
            _cam.transform.position = Vector3.Lerp(widePos, pos, w);
            _cam.transform.LookAt(aim, up);
            // Pitched down OutpostPitch degrees as it pushes in, so the dark room past the far table's edge doesn't lie in a
            // band across the top of the frame (rounds 6 to 12).
            _cam.transform.rotation = Quaternion.AngleAxis(OutpostPitch * w, _cam.transform.right) * _cam.transform.rotation;
            // But never so far that the sign rides up out of the safe area (round 13: "Far Table" in the top 6% of the frame
            // for 9 frames): lifted back just enough (SafeTop) to keep the board OutpostSignSafe below the top, at most the
            // whole pitch.
            var lift = Mathf.Min(OutpostSignLift(), OutpostPitch * w);
            if (lift > 0f) _cam.transform.rotation = Quaternion.AngleAxis(-lift, _cam.transform.right) * _cam.transform.rotation;
        }

        /// <summary>The share of the frame's height the outpost's sign keeps clear below the top (the text check's is 3%).</summary>
        private const float OutpostSignSafe = 0.05f;
        private readonly List<Vector3> _signCorners = new List<Vector3>();

        /// <summary>Degrees the camera must tilt up for the outpost's sign to sit OutpostSignSafe below the frame's top; 0 with no sign.</summary>
        private float OutpostSignLift()
        {
            var sign = _app != null && _app.director != null && _app.director.expansion != null ? _app.director.expansion.OutpostSign : null;
            if (sign == null) return 0f;
            _signCorners.Clear();
            foreach (var r in sign.GetComponentsInChildren<Renderer>())
                if (r != null && r.enabled && r.bounds.size.sqrMagnitude > 1e-10f) AddCorners(r.bounds, _signCorners);
            var lift = 0f;
            foreach (var c in _signCorners)
            {
                var p = _cam.transform.InverseTransformPoint(c);
                lift = Mathf.Max(lift, SafeTop.LiftDegrees(p.y, p.z, _cam.fieldOfView, OutpostSignSafe));
            }
            return lift;
        }

        // ---- a line at the outpost ----------------------------------------------------------------------------------
        // Round 22's judges: "Far Table needs a well, I think." was in the brain, but no line was said in the outpost shot.
        // A villager now stands at the outpost on day 3 (VillagerView.StandAt, at the first of OutpostSpots, in the
        // outpost's own frame, from which their line would hang whole in the frame, clear of the sign's name) and says the
        // brain's outpost line (OfflineVillageBrain.OutpostCall) once the push in has nearly arrived: from OutpostSayFrom of
        // the shot, as soon as the line would hang inside the frame (OutpostSlipMargin in from each edge) at this frame and
        // at the push in's last poses, at the latest at OutpostSayLatest. The village's turns are held meanwhile (one voice
        // at a time: nobody else's line takes it down). The shot then runs on, still, at its last pose until the line has
        // been read (ReadingTime), at most OutpostRunOnMost, and the line comes down before the cut to the chronicle.
        private const float OutpostSeconds = 4f;
        // Round 20's judges (2343 to 2344): the push in carried the bridge shot on from its last pose, so the villager stood
        // at the outpost for their line (StandAtOutpost) appeared out of nowhere on the far table between two frames of one
        // camera move. The outpost is its own shot now, cut to OutpostCutIn of the way into the push in (half way in to the
        // outpost), so the cut covers their arrival; the push in runs on from there at its own pace.
        private const float OutpostCutIn = 0.35f;
        private static float OutpostAfterCut(float t) => OutpostCutIn + (1f - OutpostCutIn) * t;
        private const float OutpostStillAt = 3.2f - OutpostSeconds * OutpostCutIn;
        private const float OutpostSayFrom = 0.55f, OutpostSayLatest = 0.72f, OutpostRunOnMost = 2.5f;
        private const float OutpostSlipMargin = 0.04f;
        private static readonly Vector2[] OutpostSpots =
        {
            new Vector2(0.058f, 0.014f), new Vector2(0.064f, 0.036f), new Vector2(0.05f, -0.004f),
            new Vector2(0.016f, 0.004f), new Vector2(-0.06f, 0.034f),
        };

        /// <summary>The outpost shot (PushInOnOutpost) with a villager's line said at the outpost: see the section's note.</summary>
        private IEnumerator FilmOutpost(WorldDirector director)
        {
            // The ground's name is the one on the sign the shot looks at (round 13: the sim's NewGround had been cleared by a
            // later crossing begun, so "Far Table" stood silent under its own sign); the sim's only when there is no sign.
            var ground = director.expansion != null ? director.expansion.OutpostName : null;
            if (string.IsNullOrWhiteSpace(ground)) ground = director.Simulation?.NewGround;
            var line = Worldsmith.Core.OfflineVillageBrain.OutpostCall(director.Simulation, ground);
            var spot = default(Vector2);
            var speaker = line != null ? StandAtOutpost(director, line, out spot) : null;
            if (speaker == null)
            {
                var why = $"no villager line at the outpost ({(line == null ? "neither its sign nor the village names the new ground" : "no villager or no outpost")})";
                Debug.LogWarning($"[DemoCapture] Outpost: {why}.");
                _subjectFailures.Add($"outpost: {why}");
                yield return Shot(OutpostSeconds * (1f - OutpostCutIn), t => PushInOnOutpost(OutpostAfterCut(t)), at: OutpostStillAt, still: "12-outpost", mark: "outpost");
                yield break;
            }
            var wasRunning = director.Running;
            director.Running = false;
            var saidAt = -1;
            var frame = 0;
            var ready = false;
            Action<float> move = cutT =>
            {
                var t = OutpostAfterCut(cutT);
                PushInOnOutpost(t);
                if (saidAt < 0 && t >= OutpostSayFrom)
                {
                    // A line still being read on screen (the bridge shot's) is not taken down for it before OutpostSayLatest.
                    ready = OutpostLineFits(speaker, line, t) && !_holdForReading;
                    if (ready || t >= OutpostSayLatest)
                    {
                        HushAllBut(speaker, null);
                        speaker.Speak(line);
                        saidAt = frame;
                    }
                }
            };
            var whole = 0;
            Action<int> watch = i =>
            {
                frame++;
                if (saidAt >= 0 && SlipWhole(speaker)) whole++;
            };
            // Planned on the camera alone: the shot's own move says the line, which a plan must not.
            yield return Shot(OutpostSeconds * (1f - OutpostCutIn), move, at: OutpostStillAt, still: "12-outpost", mark: "outpost", afterFrame: watch,
                              plan: new ShotPath().Then(OutpostSeconds * (1f - OutpostCutIn), t => PushInOnOutpost(OutpostAfterCut(t))));
            // Still, at the push in's last pose, until the line has been read; then it comes down within the shot, so the cut
            // to the chronicle takes down no line unread.
            var runOn = 0;
            var runOnMost = Mathf.RoundToInt(OutpostRunOnMost * Fps);
            while (runOn < runOnMost && speaker.Speaking && LinesToRead(null))
            {
                yield return Shot(1f / Fps, _ => PushInOnOutpost(1f), continues: true, afterFrame: watch);
                runOn++;
            }
            var unread = speaker.Speaking && LinesToRead(null);
            if (speaker.Speaking)
            {
                WorldsmithApp.HushVillager(speaker);
                yield return Shot(1f / Fps, _ => PushInOnOutpost(1f), continues: true, afterFrame: watch);
                runOn++;
            }
            speaker.StandAt(null);
            director.Running = wasRunning;
            var need = ReadingTime.Frames(line, Fps);
            Debug.Log($"[DemoCapture] Outpost: {speaker.name} stood at the outpost ({spot.x:F3}, {spot.y:F3} in its frame) and said \"{line}\" " +
                      $"{(saidAt >= 0 ? $"{saidAt / (float)Fps:F1} s into the push in ({(ready ? "its slip clear in the frame" : "at the latest: its slip not shown clear, or a line still being read")})" : "NEVER")}; " +
                      $"whole on screen {whole / (float)Fps:F1} s of the {need / (float)Fps:F1} s its {ReadingTime.Words(line)} words need; " +
                      $"the shot ran on {runOn / (float)Fps:F1} s at its last pose.");
            // Round 13 passed a silent outpost on a warning: a line not said, or not read whole, now fails the film.
            if (saidAt < 0 || whole < need || unread)
            {
                var why = $"the outpost line \"{line}\" was {(saidAt < 0 ? "never said" : "not read whole")} ({whole} of {need} frames whole on screen)";
                Debug.LogWarning($"[DemoCapture] Outpost: {why}.");
                _subjectFailures.Add($"outpost: {why}");
            }
        }

        /// <summary>
        /// Stands the villager nearest the outpost at the first of OutpostSpots from which <paramref name="line"/> would hang
        /// whole in the push in's last frame, clear of the outpost's words (its sign), with their head and feet in it too;
        /// at the first spot when none is clear. Null with no villager or no outpost.
        /// </summary>
        private VillagerView StandAtOutpost(WorldDirector director, string line, out Vector2 spot)
        {
            spot = default;
            var built = director.expansion;
            if (built == null || !built.TryOutpost(out var at, out var facing)) return null;
            var up = _anchor.up;
            facing = Vector3.ProjectOnPlane(facing, up);
            if (facing.sqrMagnitude < 1e-6f) return null;
            facing.Normalize();
            var right = Vector3.Cross(up, facing);
            VillagerView who = null;
            var best = float.MaxValue;
            foreach (var v in director.Villagers)
            {
                if (v == null || v.State == null || !v.isActiveAndEnabled) continue;
                var d = (v.transform.position - at).sqrMagnitude;
                if (d < best) { best = d; who = v; }
            }
            if (who == null) return null;
            if (who.Speaking) WorldsmithApp.HushVillager(who);
            var pos = _cam.transform.position;
            var rot = _cam.transform.rotation;
            try
            {
                // The push in's end drawn back by each of OutpostBacks in turn, nearest first, until a spot's line fits
                // (round 24: at 0.25 m no spot did, and the line said at the latest was cut by the frame's edge at once).
                foreach (var back in OutpostBacks)
                {
                    _outpostBack = back;
                    foreach (var s in OutpostSpots)
                    {
                        who.StandAt(at + right * s.x + facing * s.y);
                        if (!OutpostLineFits(who, line, 1f)) continue;
                        spot = s;
                        Debug.Log($"[DemoCapture] Outpost: the line fits from spot ({s.x:F3}, {s.y:F3}) with the push in's end drawn back {back:F2}x.");
                        return who;
                    }
                }
                _outpostBack = OutpostBacks[OutpostBacks.Length - 1];
                Debug.LogWarning("[DemoCapture] Outpost: no spot lets the line hang whole in the frame, even drawn back the most.");
            }
            finally
            {
                _cam.transform.SetPositionAndRotation(pos, rot);
            }
            spot = OutpostSpots[0];
            who.StandAt(at + right * spot.x + facing * spot.y);
            return who;
        }

        private readonly Vector3[] _outpostSlip = new Vector3[4];
        private readonly Vector3[] _outpostBody = new Vector3[2];

        /// <summary>
        /// Whether <paramref name="line"/>, said by <paramref name="who"/>, would hang whole in the frame (OutpostSlipMargin in)
        /// clear of the outpost's words, with the speaker in the frame, at the push in's pose <paramref name="t"/> and at its
        /// later poses. Leaves the camera at pose <paramref name="t"/>.
        /// </summary>
        private bool OutpostLineFits(VillagerView who, string line, float t)
        {
            var words = _app.director.expansion != null ? _app.director.expansion.GetComponentsInChildren<TMP_Text>() : new TMP_Text[0];
            var fits = true;
            foreach (var at in new[] { 1f, OutpostSayLatest, t })
            {
                if (at < t) continue;
                PushInOnOutpost(at);
                if (!who.TryPreviewSlip(line, _outpostSlip) || !CornersInFrame(_outpostSlip, OutpostSlipMargin)) { fits = false; continue; }
                _outpostBody[0] = who.transform.position;
                _outpostBody[1] = who.HeadTop;
                if (!CornersInFrame(_outpostBody, OutpostSlipMargin)) { fits = false; continue; }
                _heldSlip.Clear();
                _heldSlip.AddRange(_outpostSlip);
                if (!ViewRect(_heldSlip, out var slip)) { fits = false; continue; }
                foreach (var w in words)
                    if (Showing(w) && ScreenRect(w, out var rect) && Overlap(slip, rect)) fits = false;
                // And clear of the world in front of it: round 20's film stood Villager Tobin where the slip hung whole in
                // the frame but a roof stood over one of its lines for the whole push in (2 of 27 points hidden), so the line
                // was never read whole. The slip is sampled across its paper, from the film camera, as the text check sees it.
                if (fits && SlipBehindWorld(who)) fits = false;
            }
            PushInOnOutpost(t);
            return fits;
        }

        private static readonly float[] SlipSampleAcross = { 0.12f, 0.3f, 0.5f, 0.7f, 0.88f };
        private static readonly float[] SlipSampleUp = { 0.3f, 0.5f, 0.7f };

        /// <summary>
        /// Whether anything solid in the world stands between the film camera and the previewed outpost slip
        /// (_outpostSlip, its corners in order round the paper), sampled over the paper where its words lie. The speaker
        /// counts only when they stand in front of their own slip, as in HiddenShare.
        /// </summary>
        private bool SlipBehindWorld(VillagerView who)
        {
            if (_cam == null) return false;
            _occludersAt = _frame - OccludersEvery; // the speaker has just been stood somewhere new: look the pieces up again
            RefreshOccluders();
            if (FlagOverSlip()) return true;
            var eye = _cam.transform.position;
            var centre = (_outpostSlip[0] + _outpostSlip[1] + _outpostSlip[2] + _outpostSlip[3]) * 0.25f;
            var skip = (who.HeadTop - eye).sqrMagnitude > (centre - eye).sqrMagnitude ? who : null;
            foreach (var v in SlipSampleUp)
                foreach (var u in SlipSampleAcross)
                {
                    var point = Vector3.Lerp(Vector3.Lerp(_outpostSlip[0], _outpostSlip[1], u), Vector3.Lerp(_outpostSlip[3], _outpostSlip[2], u), v);
                    if (Blocked(eye, point, skip) == true) return true;
                }
            return false;
        }

        private readonly List<Vector3> _flagBox = new List<Vector3>(8);

        /// <summary>
        /// Whether the settlers' flag, where it stands once planted (ExpansionView.TryOutpostFlag), would stand between the
        /// film camera and the previewed outpost slip (_heldSlip, as OutpostLineFits laid it). Round 21's film chose Villager
        /// Tobin's spot before the flag was planted; the bearer planted it during the push in, its pennant over "well".
        /// The pole and the pennant are each taken as a box round them, the pennant reaching either way from the pole.
        /// </summary>
        private bool FlagOverSlip()
        {
            var built = _app.director.expansion;
            if (built == null || _heldSlip.Count == 0 || !built.TryOutpostFlag(out var foot, out var pole, out var down, out var reach)) return false;
            if (!ViewRect(_heldSlip, out var slip)) return false;
            var eye = _cam.transform.position;
            var centre = Vector3.zero;
            foreach (var c in _heldSlip) centre += c;
            centre /= _heldSlip.Count;
            if ((foot + Vector3.up * pole - eye).sqrMagnitude >= (centre - eye).sqrMagnitude) return false;
            const float margin = 0.002f;
            return FlagBoxOver(slip, foot, 0f, pole + margin, 0.0015f + margin)
                || FlagBoxOver(slip, foot, pole - down - margin, pole + margin, reach + margin);
        }

        private bool FlagBoxOver(Rect slip, Vector3 foot, float from, float to, float reach)
        {
            _flagBox.Clear();
            foreach (var h in new[] { from, to })
                for (var dx = -1; dx <= 1; dx += 2)
                    for (var dz = -1; dz <= 1; dz += 2)
                        _flagBox.Add(foot + new Vector3(dx * reach, h, dz * reach));
            return ViewRect(_flagBox, out var box) && Overlap(slip, box);
        }

        /// <summary>
        /// Degrees the outpost push-in looks down past its aim. Round 11's 4 still left the dark room in a band across the
        /// top 8 to 10% of the frame: 3 more.
        /// </summary>
        private const float OutpostPitch = 7f;

        /// <summary>How far the outpost push in ends from its aim, as a multiple of its nearest (StandAtOutpost picks it).</summary>
        private float _outpostBack = 1f;
        private static readonly float[] OutpostBacks = { 1f, 1.2f, 1.4f, 1.65f };

        /// <summary>The close push-in on the outpost at t: where the camera stands and what it looks at.</summary>
        private void PushInPose(float t, out Vector3 position, out Vector3 aim)
        {
            var up = _anchor.up;
            Vector3 at, facing;
            var built = _app.director.expansion;
            if (built == null || !built.TryOutpost(out at, out facing))
            {
                at = _haveBridge ? _bridgeTo : OnBook(0.5f, 0.02f, 0f);
                facing = _haveBridge ? _bridgeTo - _bridgeFrom : _anchor.right;
            }
            facing = Vector3.ProjectOnPlane(facing, up);
            if (facing.sqrMagnitude < 1e-6f) facing = _anchor.right;
            facing.Normalize();
            aim = at + facing * 0.045f + up * 0.03f;
            var reader = Vector3.ProjectOnPlane(-_anchor.forward, up).normalized;
            var angle = Mathf.Lerp(62f, 38f, Ease(t)) * Mathf.Deg2Rad;
            var dir = (-facing * Mathf.Cos(angle) + reader * Mathf.Sin(angle)).normalized;
            var distance = Mathf.Lerp(0.42f, 0.25f * _outpostBack, Ease(t));
            position = aim + dir * distance + up * Mathf.Lerp(0.13f, 0.075f * _outpostBack, Ease(t));
        }

        /// <summary>What the film is listening to: the island's top while there is one, else the atlas.</summary>
        private Vector3 Subject()
        {
            var island = _app != null && _app.director != null ? _app.director.island : null;
            return island != null ? island.transform.position + island.transform.up * island.TopY : _anchor.position;
        }

        /// <summary>Keeps the viewer at the film camera, looking at _lookAt, or up into empty air when there is none.</summary>
        private void Follow()
        {
            if (_viewer == null) return;
            var from = _cam.transform.position;
            _viewer.transform.position = from;
            var to = _lookAt != null ? Centre(_lookAt) - from : _anchor.up;
            if (to.sqrMagnitude > 1e-6f) _viewer.transform.rotation = Quaternion.LookRotation(to.normalized, _lookAt != null ? _anchor.up : _anchor.forward);
        }

        /// <summary>
        /// Where the close shot aims: the villager nearest the middle of the village (so the shot holds a
        /// person, not a gap between groups), pulled a third of the way toward that middle. Fixed for the shot.
        /// </summary>
        private Vector3 Crowd(WorldDirector director)
        {
            var sum = Vector3.zero;
            var n = 0;
            foreach (var v in director.Villagers) if (v != null) { sum += Head(v.transform); n++; }
            if (n == 0) return director.island != null ? director.island.transform.position : _anchor.position;
            var mean = sum / n;
            var best = mean;
            var bestD = float.MaxValue;
            foreach (var v in director.Villagers)
            {
                if (v == null) continue;
                var d = (Head(v.transform) - mean).sqrMagnitude;
                if (d < bestD) { bestD = d; best = Head(v.transform); }
            }
            return Vector3.Lerp(best, mean, 0.33f);
        }

        /// <summary>Just above a villager's feet, where the camera looks when it frames them.</summary>
        private Vector3 Head(Transform t) => t.position + _anchor.up * 0.02f;

        /// <summary>The middle of what a pinch would land on: the collider's centre, or the transform.</summary>
        private static Vector3 Centre(Transform t)
        {
            var c = t.GetComponentInChildren<Collider>();
            return c != null && c.enabled ? c.bounds.center : t.position;
        }

        /// <summary>
        /// A pinch on something, sent the way a tracked hand sends one. The ray runs from the film camera;
        /// if something else is in the way it comes straight down from above instead, or, when fromAbove is
        /// false, is not sent at all (a stray tap on the page could land on a villager).
        /// </summary>
        private void Tap(Transform target, bool fromAbove = true)
        {
            var aim = Centre(target);
            var ray = new Ray(_cam.transform.position, (aim - _cam.transform.position).normalized);
            if (!Reaches(ray, target))
            {
                // Something in the way: a hand reaches in past the roofs, so look for an angle from which the
                // target is the first thing a pinch meets, steep angles first, starting from the camera's side.
                var found = false;
                var up = _anchor.up;
                var side = Vector3.ProjectOnPlane(_cam.transform.position - aim, up);
                if (side.sqrMagnitude < 1e-6f) side = _anchor.forward;
                side.Normalize();
                for (var tilt = 75f; tilt >= 25f && !found; tilt -= 25f)
                    for (var yaw = 0f; yaw < 360f && !found; yaw += 30f)
                    {
                        var dir = Quaternion.AngleAxis(yaw, up) * side * Mathf.Cos(tilt * Mathf.Deg2Rad) + up * Mathf.Sin(tilt * Mathf.Deg2Rad);
                        var reach = new Ray(aim + dir * 0.35f, -dir);
                        if (Reaches(reach, target)) { ray = reach; found = true; }
                    }
                if (!found)
                {
                    if (!fromAbove) return;
                    ray = new Ray(aim + _anchor.up * 0.3f, -_anchor.up);
                    Debug.LogWarning($"[DemoCapture] No clear pinch on {target.name}.");
                }
            }
            _app.gestures.Inject(new RawGesture { Gesture = Gesture.PinchTap, Ray = ray });
        }

        /// <summary>A palm held over a point long enough to count: face down for rain, face up for sun.</summary>
        private void Palm(Vector3 over, bool palmUp)
        {
            var ray = new Ray(over + _anchor.up * 0.4f, -_anchor.up);
            _app.gestures.Inject(new RawGesture { Gesture = Gesture.PalmOver, Ray = ray, Magnitude = GestureRouter.PalmSeconds + 0.1f, PalmUp = palmUp });
        }

        /// <summary>Whether the first thing a ray meets belongs to the target.</summary>
        private static bool Hits(Ray ray, Transform target)
        {
            Physics.SyncTransforms(); // colliders that moved this frame, as the app's own casts see them
            // Pinches pass through the landmark's and the smoke's sight colliders, as the app's gesture layers do.
            var hits = Physics.RaycastAll(ray, 3f, ~((1 << IslandBuilder.LandmarkLayer) | (1 << BiomeDressing.SmokeLayer)), QueryTriggerInteraction.Collide);
            Array.Sort(hits, (x, y) => x.distance.CompareTo(y.distance));
            foreach (var hit in hits)
            {
                if (hit.collider.transform == target || hit.collider.transform.IsChildOf(target)) return true;
                // The app looks through bare ground for a villager under the pinch, so ground doesn't block.
                var t = hit.collider.GetComponentInParent<HandTargetable>();
                if (t != null && t.kind == TargetKind.Ground) continue;
                return false;
            }
            return false;
        }

        /// <summary>
        /// Whether a pinch along the ray reaches the target: the first thing it meets is the target (Hits) and, for a villager,
        /// the app's own pick lands on that villager too (AppPick: its ray, and the help it gives a near miss), so a pinch
        /// meant for one villager can't open a neighbour's cards.
        /// </summary>
        private bool Reaches(Ray ray, Transform target)
        {
            if (!Hits(ray, target)) return false;
            var aimed = target.GetComponentInParent<HandTargetable>();
            if (aimed == null || aimed.kind != TargetKind.Villager) return true;
            if (!AppPick(ray, out var picked)) return true; // the app's pick can't be read here: Hits alone
            return picked == aimed;
        }

        private static MethodInfo _needsAssist, _assist;

        /// <summary>
        /// What the app's GestureInput would pick for a pinch along the ray, as its OnGesture does: the first thing its ray
        /// meets, or, when that is nothing, the ground or the atlas, its near-miss help (Assist). False when the app's private
        /// helpers can't be found (renamed), so the caller falls back to its own check.
        /// </summary>
        private bool AppPick(Ray ray, out HandTargetable picked)
        {
            picked = null;
            var input = _app != null ? _app.gestures : null;
            if (input == null) return false;
            const BindingFlags any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance;
            if (_needsAssist == null) _needsAssist = typeof(GestureInput).GetMethod("NeedsAssist", any);
            if (_assist == null) _assist = typeof(GestureInput).GetMethod("Assist", any, null, new[] { typeof(Ray), typeof(Vector3).MakeByRefType() }, null);
            if (_needsAssist == null || _assist == null) return false;
            Physics.SyncTransforms();
            if (Physics.Raycast(ray, out var hit, input.maxDistance, input.layers, QueryTriggerInteraction.Collide))
                picked = hit.collider.GetComponentInParent<HandTargetable>();
            if ((bool)_needsAssist.Invoke(null, new object[] { picked }))
            {
                var args = new object[] { ray, Vector3.zero };
                picked = _assist.Invoke(input, args) as HandTargetable;
            }
            return true;
        }

        /// <summary>The villager the app's whisper cards are open for (WorldsmithApp._listening), or null.</summary>
        private VillagerView WhisperListener()
        {
            var field = typeof(WorldsmithApp).GetField("_listening", BindingFlags.NonPublic | BindingFlags.Instance);
            return field != null ? field.GetValue(_app) as VillagerView : null;
        }

        /// <summary>Logs the three cards the hero's whisper will offer today (as the app deals them), and whether one names Ilsa.</summary>
        private static void LogWhisperDeck(WorldDirector director, VillagerView hero)
        {
            var sim = director != null ? director.Simulation : null;
            var plan = hero != null && hero.State != null ? hero.State.Plan : null;
            if (sim == null || sim.World == null || plan == null) return;
            var cards = WhisperCards.For(plan, sim.World.villagers, sim.Day, sim.World);
            var ilsa = cards.Find(c => c != null && c.IndexOf(WhisperNeighbour, StringComparison.Ordinal) >= 0);
            Debug.Log($"[DemoCapture] Whisper: {hero.name}'s cards on day {sim.Day}: \"{string.Join("\" / \"", cards)}\"; " +
                      $"{(ilsa != null ? $"the film takes \"{ilsa}\"" : $"none names {WhisperNeighbour}, so the film takes another neighbour's or the bottom card")}.");
        }

        // ---- the whisper choice ---------------------------------------------------------------------------------
        private const float WhisperShotSeconds = 2.4f;    // the fan up, the hand reaching in, and the pinch closing on a card
        private const float WhisperHandAt = 1.3f;         // when the ghost hand starts to reach for the card, seconds in
        private const float WhisperFoldMinSeconds = 0.3f; // the least the camera holds on the fan as it folds
        private const float WhisperFoldMaxSeconds = 0.6f; // ... and the most, waiting for the last card to go

        /// <summary>The neighbour whose whisper card the film takes when the hero's cards name her.</summary>
        private const string WhisperNeighbour = "Ilsa";

        /// <summary>
        /// The whisper card the film takes: the gossip card about Ilsa ("Ilsa talks about you when you leave.", whose reply,
        /// "What does Ilsa say about me? Typical.", is the film's best joke), else another mischief card that names her, else
        /// any card that names her, else one that names another villager of this world (a rumour about a neighbour makes the
        /// reply that sounds most like a person), else the bottom card of the stack. Round 10's judges asked for the Ilsa card
        /// to be pinned: the deck's draw had decided the joke.
        /// </summary>
        private static CardView WhisperCardToTake(Transform island, List<Worldsmith.Core.VillagerPlan> villagers, string heroName)
        {
            CardView named = null, ilsa = null;
            var ilsaRank = 0;
            foreach (var c in UnityEngine.Object.FindObjectsByType<CardView>())
            {
                if (c == null || string.IsNullOrEmpty(c.Text) || c.transform.parent != island || c.Leaving) continue;
                if (c.Text.IndexOf(WhisperNeighbour, StringComparison.Ordinal) >= 0)
                {
                    var rank = c.Text.IndexOf("talks about you", StringComparison.OrdinalIgnoreCase) >= 0 ? 3
                             : c.Intent == (int)WhisperIntent.Mischief ? 2 : 1;
                    if (rank > ilsaRank) { ilsa = c; ilsaRank = rank; }
                    continue;
                }
                if (named != null || villagers == null) continue;
                foreach (var v in villagers)
                {
                    if (v == null || string.IsNullOrEmpty(v.name) || (heroName != null && heroName.IndexOf(v.name, StringComparison.Ordinal) >= 0)) continue;
                    if (c.Text.IndexOf(v.name, StringComparison.Ordinal) >= 0) { named = c; break; }
                }
            }
            return ilsa ?? named ?? LowestWhisperCard(island);
        }

        /// <summary>Whether any whisper card still hangs on the island (folding or flying included).</summary>
        private static bool WhisperCardsShowing(Transform island)
        {
            foreach (var c in UnityEngine.Object.FindObjectsByType<CardView>())
                if (c != null && c.transform.parent == island && c.isActiveAndEnabled) return true;
            return false;
        }

        /// <summary>The bottom card of the whisper stack hung on the island (the first of the three).</summary>
        private static CardView LowestWhisperCard(Transform island)
        {
            CardView best = null;
            foreach (var c in UnityEngine.Object.FindObjectsByType<CardView>())
            {
                if (c == null || string.IsNullOrEmpty(c.Text) || c.transform.parent != island) continue;
                if (best == null || c.transform.localPosition.y < best.transform.localPosition.y) best = c;
            }
            return best;
        }

        /// <summary>A ribbon of the book by its id, such as BookView.ChronicleId.</summary>
        private static HandTargetable Ribbon(string id)
        {
            foreach (var t in UnityEngine.Object.FindObjectsByType<HandTargetable>())
                if (t != null && t.kind == TargetKind.Book && t.id == id) return t;
            return null;
        }

        private const float FilmHoursPerSecond = 0.25f; // 8:00 to about 18:00 across the day shots
        private const float HeldHour = 11f, NightHour = 20f;
        // Dawn at the start of the bridge shot: from this hour (still full night, Daylight's Night 1) to SunUpHour (full
        // daylight, no night grade left) over DawnSeconds, then on to HeldHour over MorningSeconds.
        private const float DawnFromHour = 4.8f, SunUpHour = 7f, DawnSeconds = 1.6f, MorningSeconds = 1.4f;

        /// <summary>
        /// The island's hour <paramref name="seconds"/> into the bridge shot. Round 11's dawn eased the hour from
        /// DawnFromHour to HeldHour over 1.4 s, but all the light changes between about 5.5 and 7 o'clock, so the grade went
        /// from night to day in 0.2 s and read as a flicker at the cut. Now the light itself is eased: over DawnSeconds the
        /// hour is the one whose grade (night gone plus light up, DawnGrade) lies that far along an ease from night to
        /// full day; then the sun climbs from SunUpHour to HeldHour (warmth and shadows only) over MorningSeconds.
        /// </summary>
        private static float DawnHour(float seconds)
        {
            if (seconds >= DawnSeconds) return Mathf.Lerp(SunUpHour, HeldHour, Ease(Mathf.Clamp01((seconds - DawnSeconds) / MorningSeconds)));
            var goal = Mathf.Lerp(DawnGrade(DawnFromHour), DawnGrade(SunUpHour), Ease(Mathf.Clamp01(seconds / DawnSeconds)));
            float lo = DawnFromHour, hi = SunUpHour;
            // The grade only rises through the morning, so the hour is found by halving.
            for (var i = 0; i < 24; i++)
            {
                var mid = 0.5f * (lo + hi);
                if (DawnGrade(mid) < goal) lo = mid;
                else hi = mid;
            }
            return 0.5f * (lo + hi);
        }

        /// <summary>How far an hour's light is from night toward day: the night grade gone plus the light's strength.</summary>
        private static float DawnGrade(float hour)
        {
            var d = Worldsmith.Core.Design.Daylight.At(hour);
            return (1f - d.Night) + d.Intensity;
        }

        /// <summary>Holds the island's light at late morning, whatever the village clock says.</summary>
        private void HoldDaylight()
        {
            if (_day != null) _day.HourOverride = HeldHour;
        }

        private static float Ease(float t) => t * t * (3f - 2f * t);
    }
}
