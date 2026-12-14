using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Worldsmith.Core;
using Worldsmith.Core.Flow;
using Worldsmith.Core.Room;
using Worldsmith.Net;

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

        public event Action<WorldSpec> WorldReady;
        public event Action<string> Status;
        public event Action<VillagerState> VillagerSpoke;
        public event Action<string> ChronicleLine;
        /// <summary>Raised every frame of the ink-to-island moment with the timeline and its time.</summary>
        public event Action<CreationSequence, float> CreationProgress;
        public event Action CreationFinished;
        /// <summary>The director failed and there was no fallback.</summary>
        public event Action<string> WorldFailed;

        public VillageSimulation Simulation { get; private set; }
        /// <summary>What the village believes about the player. Reset with each new world.</summary>
        public Faith Faith { get; private set; } = new Faith();
        /// <summary>The village's spread into the room, once the room is known.</summary>
        public ExpansionPlanner Expansion { get; private set; }
        /// <summary>The world being created or lived in, available from the first creation frame.</summary>
        public WorldSpec CurrentWorld { get; private set; }
        public bool UsingRelay { get; private set; }
        public IReadOnlyList<VillagerView> Villagers => _villagers;
        public VillagerView FindVillager(string id) => _villagers.Find(v => v != null && v.State.Plan.id == id);
        /// <summary>Set false to freeze the clock, e.g. while the player reads the chronicle.</summary>
        public bool Running { get; set; } = true;

        private readonly List<VillagerView> _villagers = new List<VillagerView>();
        private readonly OfflineVillageBrain _offline = new OfflineVillageBrain();
        private RelayClient _relay;
        private WorldEvent _activeEvent;
        private float _activeEventUntil;
        private float _nextTick;
        private bool _tickInFlight;
        private int _chronicleSeen;
        private WorldEvent _chronicledEvent;

        // Created on first use so settings assigned from code (see WorldsmithBootstrap) are picked up.
        private RelayClient Relay => _relay ?? (_relay = new RelayClient(relaySettings));

        public void StartFromSeed(string seed, WorldSpec fallback)
        {
            StopAllCoroutines();
            _tickInFlight = false;
            StartCoroutine(FromSeed(seed, fallback));
        }

        public void StartFromShowcase(WorldSpec world)
        {
            StopAllCoroutines();
            _tickInFlight = false;
            UsingRelay = false;
            StartCoroutine(Begin(world, world != null ? world.seed : null));
        }

        /// <summary>Moves the village forward in time. Rewinding isn't supported, so negative values are ignored.</summary>
        public void FastForward(float hours)
        {
            if (Simulation == null || hours <= 0f) return;
            Simulation.Advance(Mathf.Min(hours, 24f));
            _nextTick = Time.time;
        }

        public void Clear()
        {
            StopAllCoroutines();
            _tickInFlight = false;
            foreach (var v in _villagers) if (v != null) Destroy(v.gameObject);
            _villagers.Clear();
            island.Clear();
            expansion?.Clear();
            Expansion = null;
            Faith = new Faith();
            Simulation = null;
            CurrentWorld = null;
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
            expansion?.ShowRoom(map);
        }

        private void StepExpansion()
        {
            if (Expansion == null) return;
            var day = Simulation.Day;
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

        private IEnumerator FromSeed(string seed, WorldSpec fallback)
        {
            if (!Relay.IsAvailable)
            {
                Status?.Invoke("Offline: opening a Showcase world.");
                UsingRelay = false;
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
            }
            else
            {
                UsingRelay = true;
            }
            yield return Begin(world, seed);
        }

        private IEnumerator Begin(WorldSpec world, string seed)
        {
            if (world == null) { Status?.Invoke("No world to open."); WorldFailed?.Invoke("No world to open."); yield break; }
            foreach (var v in _villagers) if (v != null) Destroy(v.gameObject);
            _villagers.Clear();
            _activeEvent = null;
            _chronicleSeen = 0;
            Simulation = null; // the clock stays still until the world has risen

            CurrentWorld = world;
            var sim = new VillageSimulation(world);
            sim.ScheduledEventStarted += OnEvent;
            sim.VillagerSpoke += v =>
            {
                FindVillager(v.Plan.id)?.Speak(v.Say);
                VillagerSpoke?.Invoke(v);
            };

            var sequence = new CreationSequence(string.IsNullOrEmpty(seed) ? world.title : seed, world);
            yield return island.Build(world, sequence);

            for (int i = 0; i < sim.Villagers.Count; i++)
            {
                var colour = FolioPalette.FromWorld(world.palette, 1 + i);
                var view = VillagerView.Create(sim.Villagers[i], island, colour);
                view.SetStandUp(0f);
                _villagers.Add(view);
            }

            // Ink to island: sample the timeline every frame so the moment plays the same in every take.
            float t = 0f;
            bool waved = false;
            while (t <= sequence.Duration)
            {
                island.ApplyCreation(sequence, t);
                for (int i = 0; i < _villagers.Count; i++) _villagers[i].SetStandUp(sequence.Villager(i, t));
                if (!waved && t >= sequence.VillagersEnd && _villagers.Count > 0) { _villagers[0].Wave(); waved = true; }
                CreationProgress?.Invoke(sequence, t);
                yield return null;
                t += Mathf.Min(Time.deltaTime, Worldsmith.Core.Design.Motion.MaxDeltaTime);
            }
            island.ApplyCreation(sequence, sequence.Duration);
            foreach (var v in _villagers) v.SetStandUp(1f);
            CreationProgress?.Invoke(sequence, sequence.Duration);

            Simulation = sim;
            Faith = new Faith();
            sim.Faith = Faith;
            expansion?.Clear();
            StartRoom();
            ChronicleLine?.Invoke(world.openingLine);
            WorldReady?.Invoke(world);
            CreationFinished?.Invoke();
            _nextTick = Time.time;
        }

        private void OnEvent(WorldEvent e)
        {
            _activeEvent = e;
            _activeEventUntil = Time.time + tickIntervalSeconds * 2f;
            _nextTick = Time.time;
        }

        private void Update()
        {
            if (Simulation == null || !Running) return;
            Simulation.Advance(Mathf.Min(Time.deltaTime, 0.1f) * hoursPerSecond);

            if (_activeEvent != null && Time.time > _activeEventUntil) _activeEvent = null;
            StepExpansion();

            if (!_tickInFlight && Time.time >= _nextTick)
            {
                _nextTick = Time.time + tickIntervalSeconds;
                StartCoroutine(TakeTurn());
            }

            var lines = Simulation.Chronicle;
            while (_chronicleSeen < lines.Count) ChronicleLine?.Invoke(lines[_chronicleSeen++]);
        }

        private IEnumerator TakeTurn()
        {
            _tickInFlight = true;
            var recent = Simulation.DrainRecentEvents();
            TickResponse response = null;

            if (UsingRelay)
            {
                string error = null;
                yield return Relay.Tick(Simulation, recent, r => response = r, e => error = e);
                if (response == null) Debug.Log($"[Worldsmith] Village turn fell back offline: {error}");
            }

            if (response == null) response = _offline.Decide(Simulation, _activeEvent, recent);
            if (_activeEvent != null && response.chronicle == _activeEvent.description)
            {
                // Write each event into the chronicle once, not on every turn while it lasts.
                if (_chronicledEvent == _activeEvent) response.chronicle = null;
                _chronicledEvent = _activeEvent;
            }
            Simulation.ApplyTick(response);
            _tickInFlight = false;
        }
    }
}
