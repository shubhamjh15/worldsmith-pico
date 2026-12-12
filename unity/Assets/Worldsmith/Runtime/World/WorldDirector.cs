using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Worldsmith.Core;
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
        [Tooltip("Simulated hours per real second.")]
        public float hoursPerSecond = 0.5f;
        [Tooltip("Real seconds between village turns.")]
        public float tickIntervalSeconds = 6f;

        public event Action<WorldSpec> WorldReady;
        public event Action<string> Status;
        public event Action<VillagerState> VillagerSpoke;
        public event Action<string> ChronicleLine;

        public VillageSimulation Simulation { get; private set; }
        public bool UsingRelay { get; private set; }

        private readonly List<VillagerView> _villagers = new List<VillagerView>();
        private readonly OfflineVillageBrain _offline = new OfflineVillageBrain();
        private RelayClient _relay;
        private WorldEvent _activeEvent;
        private float _activeEventUntil;
        private float _nextTick;
        private bool _tickInFlight;
        private int _chronicleSeen;
        private WorldEvent _chronicledEvent;

        private void Awake()
        {
            _relay = new RelayClient(relaySettings);
        }

        public void StartFromSeed(string seed, WorldSpec fallback)
        {
            StopAllCoroutines();
            StartCoroutine(FromSeed(seed, fallback));
        }

        public void StartFromShowcase(WorldSpec world)
        {
            StopAllCoroutines();
            UsingRelay = false;
            StartCoroutine(Begin(world));
        }

        /// <summary>A god-action from the player's hands, told to the villagers on the next turn.</summary>
        public void PlayerAction(string description)
        {
            Simulation?.RecordPlayerAction(description);
            _nextTick = Mathf.Min(_nextTick, Time.time + 0.5f);
        }

        private IEnumerator FromSeed(string seed, WorldSpec fallback)
        {
            if (!_relay.IsAvailable)
            {
                Status?.Invoke("Offline: opening a Showcase world.");
                yield return Begin(fallback);
                yield break;
            }

            Status?.Invoke("Inking your world…");
            WorldSpec world = null;
            string error = null;
            yield return _relay.CreateWorld(seed, w => world = w, e => error = e);
            if (world == null)
            {
                Status?.Invoke(error ?? "The ink ran dry.");
                world = fallback;
                UsingRelay = false;
            }
            else
            {
                UsingRelay = true;
            }
            yield return Begin(world);
        }

        private IEnumerator Begin(WorldSpec world)
        {
            if (world == null) { Status?.Invoke("No world to open."); yield break; }
            foreach (var v in _villagers) if (v != null) Destroy(v.gameObject);
            _villagers.Clear();
            _activeEvent = null;
            _chronicleSeen = 0;

            Simulation = new VillageSimulation(world);
            Simulation.ScheduledEventStarted += OnEvent;
            Simulation.VillagerSpoke += v => VillagerSpoke?.Invoke(v);

            yield return island.Build(world);

            for (int i = 0; i < Simulation.Villagers.Count; i++)
            {
                var colour = FolioPalette.FromWorld(world.palette, 1 + i);
                _villagers.Add(VillagerView.Create(Simulation.Villagers[i], island, colour));
            }

            ChronicleLine?.Invoke(world.openingLine);
            WorldReady?.Invoke(world);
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
            if (Simulation == null) return;
            Simulation.Advance(Mathf.Min(Time.deltaTime, 0.1f) * hoursPerSecond);

            if (_activeEvent != null && Time.time > _activeEventUntil) _activeEvent = null;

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
                yield return _relay.Tick(Simulation, recent, r => response = r, e => error = e);
                if (response == null) Debug.Log($"[Worldsmith] Village turn fell back offline: {error}");
            }

            if (response == null) response = _offline.Decide(Simulation, _activeEvent);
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
