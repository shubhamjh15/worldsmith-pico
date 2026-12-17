using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Worldsmith.Core;
using Worldsmith.Core.Flow;
using Worldsmith.Core.Room;
using Worldsmith.Net;
using ModelText = Worldsmith.Core.Text.ModelText;

namespace Worldsmith.World
{
    /// <summary>
    /// Runs one world: asks the relay for a world from a seed (or takes a Showcase world), builds the island,
    /// spawns villagers, advances time and asks for a village turn on a fixed rhythm.
    /// Any relay failure falls back to the offline brain, so the village never freezes on camera.
    /// </summary>
    public sealed class WorldDirector : MonoBehaviour
    {
        public RelaySettings relaySettings;
        public IslandBuilder island;
        [Tooltip("Optional: the real room the village grows into. Without it the village stays on the island.")]
        public RoomSense room;
        [Tooltip("Optional: draws crossings and outposts in the room.")]
        public ExpansionView expansion;
        [Tooltip("Simulated hours per real second.")]
        public float hoursPerSecond = 0.5f;
        [Tooltip("Real seconds between village turns.")]
        public float tickIntervalSeconds = 6f;
        [Tooltip("Log every village turn that falls back offline. Always on in the editor; off on device so a dead network does not spam the log.")]
        public bool verboseLog = false;

        public event Action<WorldSpec> WorldReady;
        public event Action<string> Status;
        public event Action<VillagerState> VillagerSpoke;
        public event Action<string> ChronicleLine;
        /// <summary>Raised every frame of the ink-to-island moment with the timeline and its time.</summary>
        public event Action<CreationSequence, float> CreationProgress;
        public event Action CreationFinished;
        /// <summary>The director failed and there was no fallback.</summary>
        public event Action<string> WorldFailed;
        /// <summary>
        /// Something the player should be told in the book's voice, e.g. that the relay was unreachable and
        /// a Showcase world opened instead of the one they wrote. Plain text; the view makes it safe to show.
        /// </summary>
        public event Action<string> Notice;

        public VillageSimulation Simulation { get; private set; }
        /// <summary>What the village believes about the player. Reset with each new world.</summary>
        public Faith Faith { get; private set; } = new Faith();

        /// <summary>A fresh faith for a new world, whose tenets the island raises shrines for.</summary>
        private Faith NewFaith()
        {
            var faith = new Faith();
            faith.TenetRaised += tenet => { if (island != null) island.RaiseShrine(tenet); };
            return faith;
        }

        /// <summary>The village's spread into the room, once the room is known.</summary>
        public ExpansionPlanner Expansion { get; private set; }
        /// <summary>The world being created or lived in, available from the first creation frame.</summary>
        public WorldSpec CurrentWorld { get; private set; }
        public bool UsingRelay { get; private set; }
        public IReadOnlyList<VillagerView> Villagers => _villagers;
        public VillagerView FindVillager(string id) => _villagers.Find(v => v != null && v.State.Plan.id == id);
        /// <summary>Set false to freeze the clock, e.g. while the player reads the chronicle.</summary>
        public bool Running { get; set; } = true;
        /// <summary>
        /// Set to hold the village's turns while the clock runs on: no villager speaks up until it is cleared, and the turn
        /// due meanwhile starts then. The filmed demo sets it while a line on screen is still being read.
        /// </summary>
        public bool HoldTurns { get; set; }
        /// <summary>
        /// Set while the app is paused or loses focus (headset off, system menu): no clock, no village turns,
        /// and a village turn still waiting on the relay is dropped. A world being written is left to finish.
        /// </summary>
        public bool Paused
        {
            get => _paused;
            set
            {
                if (_paused == value) return;
                _paused = value;
                if (value) _relay?.CancelTicks();
            }
        }

        /// <summary>The relay is configured and not resting: the quill can ask for a new world.</summary>
        public bool RelayAvailable => Relay.IsAvailable;

        private bool _paused;
        private readonly List<VillagerView> _villagers = new List<VillagerView>();
        private readonly OfflineVillageBrain _offline = new OfflineVillageBrain();
        private RelayClient _relay;
        private WorldEvent _activeEvent;
        private float _activeEventUntil;
        private float _nextTick;
        private bool _tickInFlight;
        // Numbers each village turn. Only the newest may apply or clear _tickInFlight, so a turn the
        // watchdog gave up on can never land late on top of a newer one.
        private int _turn;
        private float _tickStartedAt;
        // What happened in a turn that was dropped while the app was paused, told on the next turn instead.
        private List<string> _carriedEvents;
        /// <summary>
        /// Seconds (game time, which stands still while the app is paused) a village turn may take before
        /// it is treated as lost. Relay turns time out after at most RelayClient.TickTimeoutSeconds; this
        /// only catches a turn whose coroutine died without finishing, which would otherwise stop the
        /// villagers thinking for the rest of the session.
        /// </summary>
        public const float TurnWatchdogSeconds = 20f;
        private WorldEvent _chronicledEvent;
        // The day the expansion planner last looked at. Its frontier search is costly and nothing in it
        // changes within a day, so it runs once per new day instead of every frame.
        private int _expansionDay = -1;

        // Created on first use so settings assigned from code (see WorldsmithBootstrap) are picked up.
        private RelayClient Relay => _relay ?? (_relay = new RelayClient(relaySettings));

        public void StartFromSeed(string seed, WorldSpec fallback)
        {
            StopWork();
            StartCoroutine(FromSeed(seed, fallback));
        }

        public void StartFromShowcase(WorldSpec world)
        {
            StopWork();
            UsingRelay = false;
            StartCoroutine(Begin(world, world != null ? world.seed : null));
        }

        /// <summary>Moves the village forward in time. Rewinding isn't supported, so negative values are ignored.</summary>
        public void FastForward(float hours)
        {
            if (Simulation == null || hours <= 0f) return;
            Simulation.Advance(Mathf.Min(hours, 24f));
            // The day's crossings are founded and begun now, not on the next frame: a caller that looks at the outpost
            // straight after (the film's outpost shot) finds it on the page and its sign named.
            StepExpansion();
            _nextTick = Time.time;
        }

        /// <summary>
        /// Lifts the standing world off the page whole, villagers and all, and hands it over held still (LiftedWorld), so a
        /// new page's leaf can carry it over (BookView.TurnToNewPage) instead of the world blinking off before the leaf
        /// lifts (round 12, V5). Null when no world stands. Call Clear next, which leaves what was lifted alone.
        /// </summary>
        public Transform LiftOffPage()
        {
            var lifted = island != null ? island.LiftOff() : null;
            if (lifted == null) return null;
            foreach (var v in _villagers)
            {
                if (v == null) continue;
                v.HideSpeech(); // no line goes over on the leaf
                v.transform.SetParent(lifted.transform, true);
            }
            _villagers.Clear();
            // Its coastlines go with it: the cleared page no longer keeps them, and the lifted world destroys them when it goes.
            lifted.Still(PaperMeshes.TakeContours());
            return lifted.transform;
        }

        public void Clear()
        {
            StopWork();
            foreach (var v in _villagers) if (v != null) Destroy(v.gameObject);
            _villagers.Clear();
            island.Clear();
            expansion?.Clear();
            Expansion = null;
            _expansionDay = -1;
            Faith = NewFaith();
            Simulation = null;
            CurrentWorld = null;
        }

        /// <summary>Stops the creation moment and any village turn, and drops relay requests still waiting.</summary>
        private void StopWork()
        {
            StopAllCoroutines();
            _tickInFlight = false;
            _turn++;
            _carriedEvents = null;
            _relay?.Cancel();
        }

        // A disabled director must not leave the creation moment or a relay request running.
        private void OnDisable() => StopWork();

        private void OnDestroy()
        {
            _relay?.Cancel();
            if (room != null) room.Ready -= OnRoomReady;
        }

        /// <summary>
        /// Something the village itself did: written in the chronicle and told to the village mind,
        /// so villagers talk about their new outpost or their new belief on the next turn.
        /// </summary>
        public void VillageDid(string chronicleLine)
        {
            if (string.IsNullOrWhiteSpace(chronicleLine)) return;
            Simulation?.RecordVillageEvent(chronicleLine);
            ChronicleLine?.Invoke(chronicleLine);
            _nextTick = Mathf.Min(_nextTick, Time.time + 0.5f);
        }

        private void StartRoom()
        {
            if (room == null) return;
            room.Ready -= OnRoomReady;
            room.Ready += OnRoomReady;
            room.Sense(island.transform.position);
        }

        private void OnRoomReady(RoomMap map)
        {
            if (Simulation == null || map == null) return;
            Expansion = new ExpansionPlanner(map);
            _expansionDay = -1;
            expansion?.ShowRoom(map);
        }

        private void StepExpansion()
        {
            if (Expansion == null) return;
            var day = Simulation.Day;
            if (day == _expansionDay) return;
            _expansionDay = day;
            for (var guard = 0; guard < 8; guard++)
            {
                var u = Expansion.Update(day);
                if (!u.Any) break;
                if (u.Completed != null)
                {
                    expansion?.Found(u.Completed);
                    VillageDid(ExpansionPlanner.FoundedLine(u.Completed, u.Completed.DoneDay));
                }
                if (u.Started != null)
                {
                    expansion?.Begin(u.Started);
                    VillageDid(ExpansionPlanner.StartedLine(u.Started, u.Started.StartDay));
                }
            }
        }

        /// <summary>A god-action from the player's hands, told to the villagers on the next turn.</summary>
        public void PlayerAction(string description)
        {
            Simulation?.RecordPlayerAction(description);
            _nextTick = Mathf.Min(_nextTick, Time.time + 0.5f);
        }

        /// <summary>A deed that happened at a place on the island, so the villagers can name where it landed.</summary>
        public void PlayerAction(string description, Cell at)
        {
            Simulation?.RecordPlayerAction(description, at);
            _nextTick = Mathf.Min(_nextTick, Time.time + 0.5f);
        }

        private IEnumerator FromSeed(string seed, WorldSpec fallback)
        {
            if (!Relay.IsAvailable)
            {
                Status?.Invoke("Offline: opening a Showcase world.");
                UsingRelay = false;
                if (fallback != null) Notice?.Invoke(InsteadNotice("Offline", fallback));
                yield return Begin(fallback, seed);
                yield break;
            }

            Status?.Invoke("Inking your world…");
            WorldSpec world = null;
            string error = null;
            yield return Relay.CreateWorld(seed, w => world = w, e => error = e);
            if (world == null)
            {
                Status?.Invoke(error ?? "The ink ran dry.");
                if (fallback == null) { WorldFailed?.Invoke(error ?? "The ink ran dry."); yield break; }
                world = fallback;
                UsingRelay = false;
                Notice?.Invoke(InsteadNotice(Relay.IsConfigured ? "The ink ran dry" : "Offline", fallback));
            }
            else
            {
                UsingRelay = true;
            }
            yield return Begin(world, seed);
        }

        /// <summary>"Offline, so the quill opened Ember Cove instead."</summary>
        private static string InsteadNotice(string why, WorldSpec opened)
        {
            var title = opened != null && !string.IsNullOrWhiteSpace(opened.title) ? opened.title.Trim() : "a Showcase world";
            return $"{why}, so the quill opened {title} instead.";
        }

        private IEnumerator Begin(WorldSpec world, string seed)
        {
            if (world == null) { Status?.Invoke("No world to open."); WorldFailed?.Invoke("No world to open."); yield break; }
            foreach (var v in _villagers) if (v != null) Destroy(v.gameObject);
            _villagers.Clear();
            _activeEvent = null;
            Simulation = null; // the clock stays still until the world has risen

            CurrentWorld = world;
            var sim = new VillageSimulation(world);
            sim.ScheduledEventStarted += OnEvent;
            sim.VillagerSpoke += v =>
            {
                FindVillager(v.Plan.id)?.Speak(ModelText.Safe(v.Say)); // the model's words, never its tags
                VillagerSpoke?.Invoke(v);
            };

            var sequence = new CreationSequence(string.IsNullOrEmpty(seed) ? world.title : seed, world);
            yield return island.Build(world, sequence);

            // Ink to island: sample the timeline every frame so the moment plays the same in every take.
            // Villagers are made one a frame while the island folds up (each costs meshes and a collider),
            // long before the timeline stands the first one up, so the moment's timing is unchanged.
            float t = 0f;
            bool waved = false;
            var spawned = 0;
            while (t <= sequence.Duration)
            {
                if (spawned < sim.Villagers.Count) { Spawn(sim, world, spawned); spawned++; }
                island.ApplyCreation(sequence, t);
                for (int i = 0; i < _villagers.Count; i++) _villagers[i].SetStandUp(sequence.Villager(i, t));
                if (!waved && t >= sequence.VillagersEnd && _villagers.Count > 0) { _villagers[0].Wave(); waved = true; }
                CreationProgress?.Invoke(sequence, t);
                yield return null;
                // With the comfort setting on, the whole moment plays in about a second: a short crossfade, not a show.
                t += Mathf.Min(Time.deltaTime, Worldsmith.Core.Design.Motion.MaxDeltaTime) * Comfort.Rate(sequence.Duration);
            }
            while (spawned < sim.Villagers.Count) { Spawn(sim, world, spawned); spawned++; } // a very short timeline
            island.ApplyCreation(sequence, sequence.Duration);
            foreach (var v in _villagers) v.SetStandUp(1f);
            CreationProgress?.Invoke(sequence, sequence.Duration);

            Simulation = sim;
            Faith = NewFaith();
            sim.Faith = Faith;
            expansion?.Clear();
            StartRoom();
            ChronicleLine?.Invoke(world.openingLine);
            WorldReady?.Invoke(world);
            CreationFinished?.Invoke();
            _nextTick = Time.time;
        }

        private void Spawn(VillageSimulation sim, WorldSpec world, int i)
        {
            // A wash from the world's palette, never the ink entry: dark villagers vanish on the island.
            var colour = FolioPalette.VillagerTint(world.palette, i);
            var view = VillagerView.Create(sim.Villagers[i], island, colour, world.structures);
            view.SetStandUp(0f);
            // The speech slip and its thread hang over the island but are the reader's paper: no night blue, no dusk gold.
            foreach (var r in view.GetComponentsInChildren<MeshRenderer>(true))
                if (r.name == "Slip" || r.name == "Thread") FolioMaterials.LitAsRoom(r);
            _villagers.Add(view);
        }

        private void OnEvent(WorldEvent e)
        {
            _activeEvent = e;
            _activeEventUntil = Time.time + tickIntervalSeconds * 2f;
            _nextTick = Time.time;
        }

        private void Update()
        {
            if (Simulation == null || !Running || Paused) return;
            Simulation.Advance(Mathf.Min(Time.deltaTime, 0.1f) * hoursPerSecond);

            if (_activeEvent != null && Time.time > _activeEventUntil) _activeEvent = null;
            StepExpansion();

            if (_tickInFlight && Time.time - _tickStartedAt > TurnWatchdogSeconds)
            {
                Debug.LogWarning($"[Worldsmith] A village turn did not finish in {TurnWatchdogSeconds:0} s; starting a new one.");
                _tickInFlight = false;
                _turn++; // the lost turn may still wake up: it must not apply
            }

            if (!_tickInFlight && !HoldTurns && Time.time >= _nextTick)
            {
                _nextTick = Time.time + tickIntervalSeconds;
                StartCoroutine(TakeTurn());
            }
        }

        private IEnumerator TakeTurn()
        {
            var turn = ++_turn;
            _tickInFlight = true;
            _tickStartedAt = Time.time;
            // try/finally (an iterator may yield inside try only when it has no catch): whatever happens in
            // this turn, the flag that lets the next one start is cleared. Errors are caught in ApplyTurn.
            try
            {
                var sim = Simulation;
                if (sim == null) yield break;
                var recent = TakeRecentEvents(sim);
                TickResponse response = null;

                if (UsingRelay && Relay.IsAvailable)
                {
                    string error = null;
                    yield return Relay.Tick(sim, recent, r => response = r, e => error = e);
                    if (turn != _turn || sim != Simulation) yield break; // given up on, or the world changed while we waited
                    if (response == null && (verboseLog || Application.isEditor)) Debug.Log($"[Worldsmith] Village turn fell back offline: {error}");
                    if (Paused)
                    {
                        // Paused while the relay was thinking (the pause dropped the request): the village holds
                        // still. Nothing is decided now; what happened is told on the next turn instead.
                        _carriedEvents = recent;
                        yield break;
                    }
                }

                ApplyTurn(sim, response, recent);
            }
            finally
            {
                if (turn == _turn) _tickInFlight = false;
            }
        }

        /// <summary>The village's recent events, with any carried over from a turn dropped by a pause.</summary>
        private List<string> TakeRecentEvents(VillageSimulation sim)
        {
            var recent = sim.DrainRecentEvents();
            if (_carriedEvents == null || _carriedEvents.Count == 0) return recent;
            var merged = new List<string>(_carriedEvents);
            merged.AddRange(recent);
            _carriedEvents = null;
            var extra = merged.Count - VillageSimulation.MaxRecentEvents;
            if (extra > 0) merged.RemoveRange(0, extra); // keep the newest, as the simulation does
            return merged;
        }

        /// <summary>
        /// Applies the relay's turn, or the offline brain's when there is none or the relay's would not apply.
        /// Nothing here may throw: a bad turn is logged and the village carries on with the next.
        /// </summary>
        private void ApplyTurn(VillageSimulation sim, TickResponse response, List<string> recent)
        {
            if (response != null && TryApply(sim, response, "relay")) return;

            TickResponse offline;
            try { offline = _offline.Decide(sim, _activeEvent, recent); }
            catch (Exception e)
            {
                Debug.LogError($"[Worldsmith] The offline village brain failed this turn: {e}");
                return;
            }
            TryApply(sim, offline, "offline");
        }

        private bool TryApply(VillageSimulation sim, TickResponse response, string source)
        {
            if (response == null) return false;
            string added = null;
            try
            {
                if (_activeEvent != null && response.chronicle == _activeEvent.description)
                {
                    // Write each event into the chronicle once, not on every turn while it lasts.
                    if (_chronicledEvent == _activeEvent) response.chronicle = null;
                    _chronicledEvent = _activeEvent;
                }
                // A turn adds at most one chronicle line. Comparing the newest line before and after (by
                // reference) finds it even if the simulation keeps only its latest lines.
                var lines = sim.Chronicle;
                var newestBefore = lines.Count > 0 ? lines[lines.Count - 1] : null;
                sim.ApplyTick(response);
                if (lines.Count > 0 && !ReferenceEquals(lines[lines.Count - 1], newestBefore))
                    added = lines[lines.Count - 1];
            }
            catch (Exception e)
            {
                Debug.LogError($"[Worldsmith] Could not apply the {source} village turn: {e}");
                return false;
            }

            if (added != null)
            {
                // A listener's mistake is not the turn's: the turn already applied.
                try { ChronicleLine?.Invoke(added); }
                catch (Exception e) { Debug.LogError($"[Worldsmith] A chronicle listener failed: {e}"); }
            }
            return true;
        }
    }
}
