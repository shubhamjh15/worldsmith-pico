// The headless heart of Worldsmith. Unity views read from this; the AI only ever proposes
// intents, and this class decides what is physically possible (paths, targets, time) and what
// actually happened because of them: a whisper acted on, a goal reached, a drought broken by the
// giant's rain, a gift found. Those consequences are decided here, not in a mind, so they happen the
// same way whether the offline brain or the live village mind proposed the turn.
using System;
using System.Collections.Generic;
using Worldsmith.Core.Interaction;
using Worldsmith.Core.Room;

namespace Worldsmith.Core
{
    public enum AgendaStage { Going, Acting, Aftermath }

    /// <summary>What a villager means to do about a whisper the giant gave them.</summary>
    public sealed class Agenda
    {
        /// <summary>Turns an agenda lasts before it is quietly forgotten.</summary>
        public const int Lifetime = 6;
        /// <summary>Turns of doubled work a Help whisper gives at the goal's place.</summary>
        public const int HelpTurns = 3;

        public WhisperIntent Intent;
        /// <summary>The giant's words.</summary>
        public string Words;
        /// <summary>A villager id (a visit) or a structure id (work or wonder).</summary>
        public string Target;
        public bool TargetIsVillager;
        /// <summary>For visits: "ask", "prank", "boast", "suspect" (mischief) or "share" (help).</summary>
        public string Flavour;
        public int Day;
        /// <summary>Turns since the whisper.</summary>
        public int Turns;
        public int TicksLeft = Lifetime;
        public AgendaStage Stage = AgendaStage.Going;
        /// <summary>Turns spent working on a Help whisper.</summary>
        public int WorkTurns;
        /// <summary>For Wonder: what was seen at the landmark.</summary>
        public Sight Sight;
        /// <summary>For visits: what was said when they got there.</summary>
        public string Said;
    }

    /// <summary>A villager's goal reached: the runtime can set an object down at the structure.</summary>
    public struct GoalCompletion
    {
        public string VillagerId;
        public string StructureId;
        public string Goal;
        public int Day;
    }

    /// <summary>Something the giant left on the island, and who finds it.</summary>
    public sealed class Gift
    {
        public string Target;      // "cell:x,y" or a structure id: where the finder walks
        public string PlaceId;     // the nearest structure, for the telling
        public string FinderId;
        public string Thing;       // set when found
        public int Day;
        public int Turn;           // when it was left
        public int FoundTurn = -1; // the turn on which the finder holds it up
    }

    public sealed class VillagerState
    {
        public VillagerPlan Plan;
        public Cell Cell;
        public string Action = "rest";
        public string Mood = "calm";
        public string Thought = "";
        public string Say;
        public readonly Queue<Cell> Path = new Queue<Cell>();
        public readonly List<string> Memory = new List<string>();
        public bool IsMoving => Path.Count > 0;

        /// <summary>The goal being worked on now: the plan's goal first, then smaller ones once it is reached.</summary>
        public string Goal;
        /// <summary>Where the goal is worked on (a structure id), or null.</summary>
        public string GoalPlace;
        /// <summary>0..1 toward the current goal.</summary>
        public float Progress;
        public int GoalsDone;
        public int GoalStartDay = 1;
        /// <summary>The goal just reached, celebrated on the turn numbered CompletedTurn.</summary>
        public string CompletedGoal;
        public int CompletedTurn = -1;

        /// <summary>What a whisper has set them to do, or null.</summary>
        public Agenda Agenda;
        /// <summary>A villager who came to them because of a whisper, waiting for an answer, or null.</summary>
        public string AnswerTo;
        public string AnswerFlavour;
        public string AnswerHeard;
        /// <summary>The turn on which the answer is due (the one after the visit).</summary>
        public int AnswerTurn = -1;
        /// <summary>
        /// A villager who asked this one "What do you think it means?" (OfflineVillageBrain.AskWhatItMeans), waiting for
        /// the answer, or null; kept here so the question is answered even when this one was busy, or it grew dark.
        /// </summary>
        public string MeaningAskedBy;
        /// <summary>The turn the question was asked on.</summary>
        public int MeaningAskedTurn = -1;

        /// <summary>The offline brain's recently used lines (template keys), newest last.</summary>
        public readonly List<string> RecentLines = new List<string>();
        /// <summary>How often they have dealt with each other villager (talk, visits).</summary>
        public readonly Dictionary<string, int> Bonds = new Dictionary<string, int>();

        internal readonly List<MemoryNote> Notes = new List<MemoryNote>();
    }

    internal sealed class MemoryNote
    {
        public bool Salient;
        public string Key;
        public int Count = 1;
    }

    public sealed class VillageSimulation
    {
        public const int MaxMemories = 8;
        /// <summary>Routine memories ("worked at the smithy (x4)") kept beside the ones that matter.</summary>
        public const int MaxRoutineMemories = 3;
        public const int MaxRecentEvents = 10;
        public const float HoursPerStep = 0.25f;
        /// <summary>How many recent story lines (RecentHistory) travel with each village turn.</summary>
        public const int MaxHistory = 6;
        /// <summary>Marks a whisper in a villager's memory: "Day 2: the giant whispered: \"Forgive Pell.\"".</summary>
        public const string WhisperMarker = "the giant whispered: ";
        /// <summary>Goal progress for one working turn at the goal's place (doubled by a Help whisper).</summary>
        public const float ProgressPerWork = 0.125f;
        /// <summary>Sun this many hours after rain makes a rainbow.</summary>
        public const float RainbowHours = 9f;
        public const int MaxRecentLines = 24;

        public WorldSpec World { get; }
        /// <summary>How this world lives (night town or day town, silent events), read once from its text.</summary>
        public WorldBehaviour Behaviour { get; }
        public int Day { get; private set; } = 1;
        public float Hour { get; private set; } = 8f;
        /// <summary>Village turns applied so far. Things that happen between turns are stamped with the turn that will react to them.</summary>
        public int Turn { get; private set; }
        public IReadOnlyList<VillagerState> Villagers => _villagers;
        public IReadOnlyList<string> Chronicle => _chronicle;
        /// <summary>Every goal reached so far, oldest first.</summary>
        public IReadOnlyList<GoalCompletion> GoalsCompleted => _goalsCompleted;

        /// <summary>
        /// The village's beliefs about the giant. When set, TickRequestJson sends Faith.Summary() as the
        /// optional "faith" field, and the giant's deeds are noted with their places so tenets name them.
        /// </summary>
        public Faith Faith
        {
            get => _faith;
            set
            {
                _faith = value;
                if (_faith != null) _faith.Turn = Turn;
            }
        }
        private Faith _faith;

        /// <summary>A running drought that the giant's rain has not yet broken, or null.</summary>
        public WorldEvent Drought => _drought != null && !_resolved.Contains(_drought) ? _drought : null;
        /// <summary>Where the giant's last rain fell (null for the whole village), and the turn that reacts to it.</summary>
        public StructurePlan RainPlace { get; private set; }
        public int RainTurn { get; private set; } = -1;
        public StructurePlan SunPlace { get; private set; }
        public int SunTurn { get; private set; } = -1;
        public StructurePlan RainbowPlace { get; private set; }
        public int RainbowTurn { get; private set; } = -1;

        /// <summary>
        /// Draws the rainbow that sun after rain makes, over the place given, and says whether it is on screen. When
        /// set, a rainbow only happens (and so only goes into the chronicle and the villagers' mouths) if this returns
        /// true, so nobody calls out a rainbow the player can't see. Unset (headless tests, tools) it always happens.
        /// </summary>
        public Func<StructurePlan, bool> ShowRainbow { get; set; }
        public int DroughtBrokenTurn { get; private set; } = -1;
        /// <summary>The giant's latest gift until it has been found and shown, or null.</summary>
        public Gift Gift { get; private set; }

        public event Action<WorldEvent> ScheduledEventStarted;
        public event Action<VillagerState> VillagerSpoke;
        /// <summary>The last line any villager said aloud, so the next one can open differently.</summary>
        public string LastSaid;
        /// <summary>
        /// The last turn on which a villager asked another "What do you think it means?" (OfflineVillageBrain.AskWhatItMeans),
        /// or -1: the offline brain asks once about each of the giant's rainbows.
        /// </summary>
        public int LastMeaningQuestionTurn { get; private set; } = -1;
        /// <summary>A villager reached a goal. The same value is added to GoalsCompleted.</summary>
        public event Action<GoalCompletion> GoalCompleted;

        private readonly List<VillagerState> _villagers = new List<VillagerState>();
        private readonly List<string> _recent = new List<string>();
        private readonly List<string> _chronicle = new List<string>();
        private readonly List<string> _pendingChronicle = new List<string>();
        private readonly GridPathfinder _paths = new GridPathfinder();
        private readonly HashSet<WorldEvent> _firedEvents = new HashSet<WorldEvent>();
        private readonly HashSet<WorldEvent> _resolved = new HashSet<WorldEvent>();
        private readonly List<string> _history = new List<string>();
        private readonly List<GoalCompletion> _goalsCompleted = new List<GoalCompletion>();
        private WorldEvent _drought;
        private float _lastRainAt = float.NegativeInfinity;
        private float _stepAccumulator;

        public VillageSimulation(WorldSpec world)
        {
            World = world ?? throw new ArgumentNullException(nameof(world));
            Behaviour = WorldBehaviour.For(world);
            Hour = Behaviour.StartHour; // a night town opens its eyes at sundown, not at breakfast
            foreach (var s in world.structures) _paths.SetBlocked(s.cell, true);
            foreach (var plan in world.villagers)
            {
                var home = world.FindStructure(plan.home);
                var start = home != null ? FreeNeighbour(home.cell) : new Cell(WorldLimits.Grid / 2, WorldLimits.Grid / 2);
                _villagers.Add(new VillagerState
                {
                    Plan = plan, Cell = start, Goal = plan.goal,
                    GoalPlace = VillagePlaces.GoalPlace(world, plan) ?? plan.home,
                });
            }
        }

        public VillagerState Find(string id) => _villagers.Find(v => v.Plan.id == id);

        /// <summary>Hours since the world began, for comparing moments across days.</summary>
        public float Clock => Day * 24f + Hour;

        /// <summary>True once the giant's rain has ended this drought-type event.</summary>
        public bool IsResolved(WorldEvent e) => e != null && _resolved.Contains(e);

        /// <summary>Advance simulated time. One step moves each walking villager one cell.</summary>
        public void Advance(float hours)
        {
            if (hours <= 0f) return;
            _stepAccumulator += hours;
            while (_stepAccumulator >= HoursPerStep)
            {
                _stepAccumulator -= HoursPerStep;
                Step();
            }
        }

        private void Step()
        {
            Hour += HoursPerStep;
            if (Hour >= 24f)
            {
                Hour -= 24f;
                Day += 1;
            }
            foreach (var e in World.events)
            {
                if (e.day <= Day && !_firedEvents.Contains(e))
                {
                    _firedEvents.Add(e);
                    Remember($"Day {Day}: {e.description}");
                    AddHistory(e.description);
                    if (e.kind == "drought") _drought = e;
                    foreach (var v in _villagers) AddMemory(v, $"Day {Day}: {VillageText.Clean(e.description)}.", true);
                    ScheduledEventStarted?.Invoke(e);
                }
            }
            foreach (var v in _villagers)
            {
                if (v.Path.Count > 0) v.Cell = v.Path.Dequeue();
            }
        }

        // ---------- The giant ----------

        /// <summary>Something the player did with their hands, e.g. "A giant hand darkened the sky and rain poured over Salt Cottage".</summary>
        public void RecordPlayerAction(string description) => RecordPlayerAction(description, null);

        /// <summary>
        /// Something the player did, with the cell it happened at (HandTarget.Cell), so rain, sun and gifts land
        /// on the nearest structure when the words only say "the village".
        /// </summary>
        public void RecordPlayerAction(string description, Cell at) => RecordPlayerAction(description, (Cell?)at);

        private void RecordPlayerAction(string description, Cell? at)
        {
            if (string.IsNullOrWhiteSpace(description)) return;
            Remember($"Player: {description.Trim()}");
            AddHistory(description);
            // A whisper as GestureRouter.DescribeWhisper words it ("... whispered to Mira: \"...\"") is also
            // kept by the villager who heard it, and becomes what they set out to do.
            if (TryReadWhisper(description, out var id, out var words)) { RecordWhisper(id, words); return; }

            var lower = description.ToLowerInvariant();
            var place = PlaceIn(description, at);
            if (lower.Contains("looked at ")) Watched(description);
            else if (lower.Contains("gift")) LeaveGift(place, at);
            else if (lower.Contains("rain")) Rained(place);
            else if (lower.Contains("sun") || lower.Contains("clouds parted") || lower.Contains("warm light")) Shone(place);
        }

        /// <summary>
        /// Keeps a whisper in the whispered villager's memory as "Day N: the giant whispered: \"...\"" and sets
        /// what they will do about it. The intent is read from the whisper card it matches (WhisperCards.IntentOf),
        /// or guessed from the words. RecordPlayerAction already does this for GestureRouter.DescribeWhisper lines;
        /// calling both for the same whisper on the same day records it once.
        /// </summary>
        public bool RecordWhisper(string villagerId, string text)
        {
            var v = Find(villagerId);
            if (v == null) return false;
            var words = CleanWhisper(text);
            if (words.Length == 0) return false;
            return RecordWhisper(villagerId, words, WhisperCards.IntentOf(v.Plan, World.villagers, Day, World, words));
        }

        /// <summary>A whisper with the intent of the card it came from (WhisperCards.IntentAt(index)).</summary>
        public bool RecordWhisper(string villagerId, string text, WhisperIntent intent)
        {
            var v = Find(villagerId);
            var words = CleanWhisper(text);
            if (v == null || words.Length == 0) return false;
            var line = $"Day {Day}: {WhisperMarker}\"{words}\"";
            if (!v.Memory.Contains(line)) AddMemory(v, line, true);
            if (v.Agenda != null && v.Agenda.Words == words && v.Agenda.Day == Day) return true; // heard twice, acted on once
            v.Agenda = MakeAgenda(v, words, intent);
            return true;
        }

        private static string CleanWhisper(string text)
        {
            var words = (text ?? "").Trim().Trim('"').Trim();
            return words.Length > 120 ? words.Substring(0, 120) : words;
        }

        private Agenda MakeAgenda(VillagerState v, string words, WhisperIntent intent)
        {
            var a = new Agenda { Intent = intent, Words = words, Day = Day };
            var named = NamedVillager(v, words);
            var lower = words.ToLowerInvariant();
            if (intent == WhisperIntent.Mischief)
            {
                var other = named ?? MostRelated(v);
                if (other == null) intent = a.Intent = WhisperIntent.Wonder;
                else
                {
                    a.Target = other.Plan.id;
                    a.TargetIsVillager = true;
                    a.Flavour = ContainsAny(lower, "hiding", "secret") ? "ask"
                        : ContainsAny(lower, "move", "hide", "swap", "steal", "tools", "door") ? "prank"
                        : ContainsAny(lower, "beat", "chose you", "tell everyone", "best", "challenge", "prefers") ? "boast"
                        : ContainsAny(lower, "talks about", "behind", "laugh", "mistakes") ? "suspect"
                        : "ask";
                    return a;
                }
            }
            if (intent == WhisperIntent.Help)
            {
                if (named != null)
                {
                    a.Target = named.Plan.id;
                    a.TargetIsVillager = true;
                    a.Flavour = "share";
                    return a;
                }
                a.Target = v.GoalPlace ?? v.Plan.home;
                return a;
            }
            a.Target = VillagePlaces.Named(World, words)?.id ?? VillagePlaces.Landmark(World) ?? v.Plan.home;
            return a;
        }

        /// <summary>Another villager named in the words, or null.</summary>
        private VillagerState NamedVillager(VillagerState self, string words)
        {
            foreach (var o in _villagers)
            {
                if (o == self || string.IsNullOrWhiteSpace(o.Plan.name)) continue;
                var at = words.IndexOf(o.Plan.name, StringComparison.Ordinal);
                if (at < 0) continue;
                var end = at + o.Plan.name.Length;
                if (end < words.Length && char.IsLetter(words[end])) continue;
                return o;
            }
            return null;
        }

        /// <summary>The villager they have most to do with, or the nearest one.</summary>
        public VillagerState MostRelated(VillagerState v)
        {
            VillagerState best = null;
            var bestScore = int.MinValue;
            foreach (var o in _villagers)
            {
                if (o == v) continue;
                v.Bonds.TryGetValue(o.Plan.id, out var bond);
                var score = bond * 100 - o.Cell.Manhattan(v.Cell);
                if (score > bestScore) { best = o; bestScore = score; }
            }
            return best;
        }

        private void Watched(string description)
        {
            var who = NamedVillager(null, description.Substring(description.IndexOf("looked at ", StringComparison.OrdinalIgnoreCase) + 10));
            if (who == null) return;
            var near = VillagePlaces.Nearest(World, who.Cell);
            AddMemory(who, $"Day {Day}: the giant watched me by {VillageText.Place(near)} for a long time.", true);
            Faith?.Note(IntentKind.Watch, $"{who.Plan.name} by {VillageText.Place(near)}");
        }

        private void Rained(StructurePlan place)
        {
            RainPlace = place;
            RainTurn = Turn;
            _lastRainAt = Clock;
            var where = place != null ? VillageText.Place(place) : "the whole village";
            var witness = place != null ? NearestVillager(place.cell) : null;
            if (witness != null) AddMemory(witness, $"Day {Day}: the giant's rain fell on {where}.", true);
            Faith?.Note(IntentKind.Rain, where);
            var drought = Drought;
            if (drought == null) return;
            _resolved.Add(drought);
            DroughtBrokenTurn = Turn;
            QueueChronicle(VillageStory.DroughtBroken);
            Remember("Village: " + VillageStory.DroughtBroken);
            foreach (var v in _villagers) AddMemory(v, $"Day {Day}: the giant's rain broke the drought.", true);
            if (_faith != null) _faith.Turn = Turn;
            Faith?.Wonder(IntentKind.Rain, $"{where}, and broke the drought"); // the whole village saw it: written at once
        }

        private void Shone(StructurePlan place)
        {
            SunPlace = place;
            SunTurn = Turn;
            Faith?.Note(IntentKind.Sun, place != null ? VillageText.Place(place) : "the whole village");
            if (Clock - _lastRainAt > RainbowHours) return;
            var over = RainPlace ?? place;
            if (ShowRainbow != null && !ShowRainbow(over)) return;
            _lastRainAt = float.NegativeInfinity; // one rainbow per rain
            RainbowPlace = over;
            RainbowTurn = Turn;
            QueueChronicle(VillageStory.RainbowLine(RainbowPlace));
            // Sun that stands a rainbow over the giant's own rain is a wonder the whole village saw: written at once.
            if (_faith != null) _faith.Turn = Turn;
            Faith?.Wonder(IntentKind.Sun, $"{(over != null ? VillageText.Place(over) : "the whole village")} and raised a rainbow");
        }

        private void LeaveGift(StructurePlan place, Cell? at)
        {
            place = place ?? World.FindStructure(VillagePlaces.Gathering(World));
            if (place == null && at == null) return;
            var cell = at ?? place.cell;
            var target = at.HasValue && !_paths.IsBlocked(at.Value) && at.Value.InBounds ? $"cell:{cell.x},{cell.y}" : place?.id;
            var finder = NearestVillager(cell);
            if (finder == null || target == null) return;
            Gift = new Gift { Target = target, PlaceId = (place ?? VillagePlaces.Nearest(World, cell))?.id, FinderId = finder.Plan.id, Day = Day, Turn = Turn };
            Faith?.Note(IntentKind.PlaceGift, VillageText.Place(World.FindStructure(Gift.PlaceId), "the village"));
        }

        /// <summary>The structure the words name after "over", "in", "by" or "at", or the one nearest the cell.</summary>
        private StructurePlan PlaceIn(string description, Cell? at)
        {
            foreach (var word in new[] { " over ", " in ", " by ", " at " })
            {
                var i = description.IndexOf(word, StringComparison.OrdinalIgnoreCase);
                if (i < 0) continue;
                description = description.Substring(i + word.Length);
                break;
            }
            var named = VillagePlaces.Named(World, description);
            if (named != null) return named;
            var person = NamedVillager(null, description);
            if (person != null) return VillagePlaces.Nearest(World, person.Cell);
            return at.HasValue ? VillagePlaces.Nearest(World, at.Value) : null;
        }

        private VillagerState NearestVillager(Cell cell)
        {
            VillagerState best = null;
            var bestDistance = int.MaxValue;
            foreach (var v in _villagers)
            {
                var d = v.Cell.Manhattan(cell);
                if (d < bestDistance) { best = v; bestDistance = d; }
            }
            return best;
        }

        /// <summary>Something the village itself did, e.g. founding an outpost; told to the village mind.</summary>
        public void RecordVillageEvent(string description)
        {
            if (string.IsNullOrWhiteSpace(description)) return;
            Remember($"Village: {description.Trim()}");
            AddHistory(description);
            // A crossing begun or a new ground named (ExpansionPlanner's chronicle lines), so the village can talk about it.
            if (ExpansionPlanner.TryReadFounded(description, out var noun, out var ground))
            {
                Crossing = noun;
                NewGround = ground;
                NewGroundDay = Day;
            }
            else if (ExpansionPlanner.TryReadStarted(description, out noun))
            {
                Crossing = noun;
                CrossingDay = Day;
                NewGround = null;
                NewGroundDay = -1;
            }
        }

        /// <summary>The village's latest crossing off the book ("bridge", "rope", "ladder") and the day it began, or null and -1.</summary>
        public string Crossing { get; private set; }
        public int CrossingDay { get; private set; } = -1;
        /// <summary>The ground that crossing reached ("Far Table") and the day it was named, or null and -1 while it is still being laid.</summary>
        public string NewGround { get; private set; }
        public int NewGroundDay { get; private set; } = -1;

        // ---------- A village turn ----------

        public void ApplyTick(TickResponse response)
        {
            if (response == null) return;
            foreach (var intent in response.intents)
            {
                var v = Find(intent.villagerId);
                if (v == null) continue;
                v.Action = string.IsNullOrEmpty(intent.action) ? "rest" : intent.action;
                v.Mood = string.IsNullOrEmpty(intent.mood) ? "calm" : intent.mood;
                v.Thought = intent.thought ?? "";
                v.Say = string.IsNullOrWhiteSpace(intent.say) ? null : intent.say;
                NoteMeaningQuestion(v, intent);

                v.Path.Clear();
                if (TryResolveTarget(intent.target, out var goal))
                {
                    foreach (var c in _paths.FindPath(v.Cell, goal)) v.Path.Enqueue(c);
                }

                var key = intent.template ?? (string.IsNullOrEmpty(v.Thought) ? null : "said:" + v.Thought);
                if (key != null)
                {
                    v.RecentLines.Add(key);
                    if (v.RecentLines.Count > MaxRecentLines) v.RecentLines.RemoveAt(0);
                }

                var helped = v.Agenda != null && v.Agenda.Intent == WhisperIntent.Help && !v.Agenda.TargetIsVillager;
                var working = IsWork(v.Action) && intent.target != null && intent.target == v.GoalPlace;
                var routine = true;
                if (working) routine = !Work(v, helped);
                if (v.Agenda != null && FollowAgenda(v, intent)) routine = false;
                if (v.AnswerTo != null && Turn >= v.AnswerTurn && Answer(v, intent)) routine = false;
                if (Gift != null && FindGift(v, intent)) routine = false;
                if (v.Action == VillageVocabulary.Talk && Find(intent.target) is VillagerState other && other != v) Bond(v, other);

                if (routine) AddMemory(v, MemoryLine(v, intent.target, Day), false, Deed(v, intent.target));
                if (v.Say != null) { LastSaid = v.Say; VillagerSpoke?.Invoke(v); }
            }
            if (Gift != null && (Gift.FoundTurn >= 0 && Gift.FoundTurn < Turn + 1 || Turn - Gift.Turn > Agenda.Lifetime)) Gift = null;

            var chronicle = string.IsNullOrWhiteSpace(response.chronicle) ? null : $"Day {Day}. {response.chronicle.Trim()}";
            if (chronicle == null && _pendingChronicle.Count > 0)
            {
                chronicle = _pendingChronicle[0];
                _pendingChronicle.RemoveAt(0);
            }
            if (chronicle != null)
            {
                _chronicle.Add(chronicle);
                if (_chronicle.Count > 60) _chronicle.RemoveRange(0, _chronicle.Count - 60);
                AddHistory(chronicle);
            }
            Turn++;
            if (_faith != null) _faith.Turn = Turn; // a wonder seen last turn no longer waits for its deed
        }

        /// <summary>
        /// A villager who asks another "What do you think it means?" leaves the question with them (MeaningAskedBy), so
        /// it is answered on a later turn whatever the hour; turning to the asker to talk on a later turn answers it.
        /// </summary>
        private void NoteMeaningQuestion(VillagerState v, VillagerIntent intent)
        {
            if (v.MeaningAskedBy != null && Turn > v.MeaningAskedTurn && v.Action == VillageVocabulary.Talk && intent.target == v.MeaningAskedBy)
                v.MeaningAskedBy = null;
            if (v.Say == null) return;
            foreach (var other in Villagers)
            {
                if (other == v || other.Plan == null || string.IsNullOrEmpty(other.Plan.name)) continue;
                if (v.Say != OfflineVillageBrain.AskWhatItMeans(other.Plan.name)) continue;
                other.MeaningAskedBy = v.Plan.id;
                other.MeaningAskedTurn = Turn;
                LastMeaningQuestionTurn = Turn;
                return;
            }
        }

        private static bool IsWork(string action) =>
            action == VillageVocabulary.Build || action == VillageVocabulary.Gather || action == VillageVocabulary.Trade || action == VillageVocabulary.Pray;

        /// <summary>A working turn at the goal's place. Returns true when it finished the goal.</summary>
        private bool Work(VillagerState v, bool helped)
        {
            v.Progress = Math.Min(1f, v.Progress + ProgressPerWork * (helped ? 2f : 1f));
            if (v.Progress < 0.999f) return false;

            var place = World.FindStructure(v.GoalPlace);
            var done = new GoalCompletion { VillagerId = v.Plan.id, StructureId = v.GoalPlace, Goal = v.Goal, Day = Day };
            QueueChronicle(VillageStory.GoalDoneLine(v.Plan.name, v.Goal, place, Day - v.GoalStartDay + 1, Day + v.GoalsDone + v.Plan.id.Length));
            AddMemory(v, $"Day {Day}: managed to {VillageText.GoalFragment(v.Goal)}.", true);
            Remember($"Village: {v.Plan.name} managed to {VillageText.GoalFragment(v.Goal)}.");
            v.CompletedGoal = v.Goal;
            v.CompletedTurn = Turn + 1;
            v.GoalsDone++;
            v.Goal = VillageStory.NextGoal(v.Plan, place, MostRelated(v)?.Plan.name, VillageText.TemperOf(v.Plan.personality), v.GoalsDone);
            v.Progress = 0f;
            v.GoalStartDay = Day;
            _goalsCompleted.Add(done);
            GoalCompleted?.Invoke(done);
            return true;
        }

        /// <summary>Moves a whisper's agenda along. Returns true when this turn made a memory of its own.</summary>
        private bool FollowAgenda(VillagerState v, VillagerIntent intent)
        {
            var a = v.Agenda;
            a.Turns++;
            a.TicksLeft--;
            var remembered = false;
            if (a.Stage == AgendaStage.Aftermath) { v.Agenda = null; return false; }

            if (a.TargetIsVillager)
            {
                var other = Find(a.Target);
                if (other == null) { v.Agenda = null; return false; }
                if (intent.target == a.Target && intent.action == VillageVocabulary.Talk)
                {
                    Visit(v, other, a, intent.say);
                    a.Stage = AgendaStage.Aftermath;
                    remembered = true;
                }
                else if (intent.target == a.Target) a.Stage = AgendaStage.Acting;
            }
            else if (a.Intent == WhisperIntent.Help)
            {
                if (intent.target == a.Target && IsWork(intent.action))
                {
                    if (a.Stage == AgendaStage.Going)
                    {
                        Faith?.Note(IntentKind.Whisper, $"{v.Plan.name} went straight back to {VillageText.Place(World.FindStructure(a.Target))}");
                        if (v.Say != null) { AddMemory(v, $"Day {Day}: did as the giant said and went back to work. Said \"{v.Say.Trim()}\"", true); remembered = true; }
                    }
                    a.Stage = AgendaStage.Acting;
                    if (++a.WorkTurns >= Agenda.HelpTurns) v.Agenda = null;
                }
            }
            else if (intent.target == a.Target)
            {
                var landmark = World.FindStructure(a.Target);
                a.Sight = VillageStory.SightFor(World.biome, Day + v.Plan.id.Length + a.Words.Length);
                var line = VillageStory.DiscoveryLine(v.Plan.name, landmark, a.Sight);
                QueueChronicle(line);
                Remember("Village: " + line);
                AddMemory(v, $"Day {Day}: {VillageStory.Visit(landmark)}. {a.Sight.Seen}", true);
                Faith?.Note(IntentKind.Whisper, $"{v.Plan.name} {VillageStory.Visit(landmark)}");
                a.Stage = AgendaStage.Aftermath;
                remembered = true;
            }
            if (a.TicksLeft <= 0 && v.Agenda == a) v.Agenda = null;
            return remembered;
        }

        /// <summary>A whispered visit: both remember it, and the other owes an answer.</summary>
        private void Visit(VillagerState v, VillagerState other, Agenda a, string said)
        {
            a.Said = said;
            var words = string.IsNullOrWhiteSpace(said) ? null : said.Trim();
            AddMemory(v, words != null ? $"Day {Day}: went to {other.Plan.name}, as the giant said, and said \"{words}\"" : $"Day {Day}: went to {other.Plan.name}, as the giant said.", true);
            AddMemory(other, words != null ? $"Day {Day}: {v.Plan.name} came to me and said \"{words}\"" : $"Day {Day}: {v.Plan.name} came and stood by me, saying nothing.", true);
            other.AnswerTo = v.Plan.id;
            other.AnswerFlavour = a.Flavour;
            other.AnswerHeard = words;
            other.AnswerTurn = Turn + 1;
            Bond(v, other);
            Faith?.Note(IntentKind.Whisper, $"{v.Plan.name} went straight to {other.Plan.name}");
        }

        /// <summary>The answer to a visit, given on the turn after it.</summary>
        private bool Answer(VillagerState v, VillagerIntent intent)
        {
            var visitor = Find(v.AnswerTo);
            v.AnswerTo = null;
            v.AnswerHeard = null;
            if (visitor == null || intent.target != visitor.Plan.id || v.Say == null) return false;
            var said = v.Say.Trim();
            AddMemory(v, $"Day {Day}: answered {visitor.Plan.name}: \"{said}\"", true);
            AddMemory(visitor, $"Day {Day}: {v.Plan.name} answered me: \"{said}\"", true);
            return true;
        }

        private bool FindGift(VillagerState v, VillagerIntent intent)
        {
            var g = Gift;
            if (g.FinderId != v.Plan.id || g.FoundTurn >= 0 || intent.target != g.Target) return false;
            var near = World.FindStructure(g.PlaceId);
            g.Thing = VillageStory.GiftThing(v.Plan, World.biome, Day + g.Turn);
            g.FoundTurn = Turn + 1;
            var line = VillageStory.GiftFoundLine(v.Plan.name, near, g.Thing);
            QueueChronicle(line);
            Remember("Village: " + line);
            AddMemory(v, $"Day {Day}: found the giant's gift by {VillageText.Place(near)}: {g.Thing}.", true);
            return true;
        }

        private static void Bond(VillagerState a, VillagerState b)
        {
            a.Bonds[b.Plan.id] = (a.Bonds.TryGetValue(b.Plan.id, out var x) ? x : 0) + 1;
            b.Bonds[a.Plan.id] = (b.Bonds.TryGetValue(a.Plan.id, out var y) ? y : 0) + 1;
        }

        /// <summary>
        /// What a villager is set on doing because of a whisper (or an answer they owe), as one line for the live
        /// village mind; null when nothing is pending.
        /// </summary>
        public string AgendaText(VillagerState v)
        {
            if (v == null) return null;
            if (v.AnswerTo != null && Find(v.AnswerTo) is VillagerState asker)
            {
                var heard = v.AnswerHeard != null ? $" and said \"{v.AnswerHeard}\"" : "";
                return VillageText.Clip($"{asker.Plan.name} ({asker.Plan.id}) came to you because of the giant's whisper{heard}. Answer them aloud.", 200);
            }
            var a = v.Agenda;
            if (a == null || a.Stage == AgendaStage.Aftermath) return null;
            string task;
            if (a.TargetIsVillager)
            {
                var other = Find(a.Target);
                task = a.Flavour == "share"
                    ? $"go to {other?.Plan.name} ({a.Target}) and ask them to share the work, aloud"
                    : $"go to {other?.Plan.name} ({a.Target}) and have it out with them, aloud";
            }
            else if (a.Intent == WhisperIntent.Help)
                task = $"go to {VillageText.Place(World.FindStructure(a.Target))} ({a.Target}) and work on your goal, grateful";
            else
                task = $"go to {VillageText.Place(World.FindStructure(a.Target))} ({a.Target}) and see what is there";
            return VillageText.Clip($"The giant whispered \"{a.Words}\": {task}.", 200);
        }

        // ---------- Data for the next turn ----------

        /// <summary>Data the relay needs for the next village turn.</summary>
        public Dictionary<string, List<string>> Memories()
        {
            var d = new Dictionary<string, List<string>>();
            foreach (var v in _villagers) d[v.Plan.id] = new List<string>(v.Memory);
            return d;
        }

        /// <summary>
        /// The newest story lines, oldest first, at most <paramref name="max"/> (and MaxHistory): chronicle sentences,
        /// scheduled events, the village's own deeds and the giant's. Sent to the relay as the optional "recent" field.
        /// </summary>
        public List<string> RecentHistory(int max = MaxHistory)
        {
            max = Math.Max(0, Math.Min(max, _history.Count));
            return _history.GetRange(_history.Count - max, max);
        }

        /// <summary>
        /// One natural memory line for what a villager just did, e.g. "Day 3: walked to the Obsidian Smithy, proud of the work.".
        /// </summary>
        public string MemoryLine(VillagerState v, string target, int day)
        {
            var deed = Deed(v, target);
            string feeling;
            switch (v.Mood)
            {
                case VillageVocabulary.Calm: feeling = null; break;
                case VillageVocabulary.Joyful: feeling = "happy"; break;
                case VillageVocabulary.Proud: feeling = "proud of the work"; break;
                case VillageVocabulary.Afraid: feeling = "frightened"; break;
                default: feeling = v.Mood; break;
            }
            var line = $"Day {day}: {deed}{(string.IsNullOrEmpty(feeling) ? "" : ", " + feeling)}.";
            if (v.Say != null) line += $" Said \"{v.Say.Trim()}\"";
            return VillageText.Clip(line, 140);
        }

        /// <summary>What they did, without the day or the feeling: "worked at the Obsidian Smithy".</summary>
        public string Deed(VillagerState v, string target)
        {
            string place = null, person = null;
            var home = false;
            if (!string.IsNullOrEmpty(target))
            {
                if (target == v.Plan.home) home = true;
                else if (Cell.TryParseTarget(target, out _)) place = "a quiet spot";
                else if (World.FindStructure(target) is StructurePlan s) place = VillageText.Place(s);
                else if (Find(target) is VillagerState other) person = other.Plan.name;
            }
            // A smith who lives over the smithy works "at the Obsidian Smithy", but still runs "home".
            var homePlan = home ? World.FindStructure(v.Plan.home) : null;
            var where = home ? (homePlan != null && homePlan.kind != "house" ? VillageText.Place(homePlan) : "home") : place;
            switch (v.Action)
            {
                case VillageVocabulary.Walk: return home ? "walked home" : where != null ? $"walked to {where}" : person != null ? $"walked over to {person}" : "went for a walk";
                case VillageVocabulary.Build: return where != null ? $"worked at {where}" : "worked on something new";
                case VillageVocabulary.Gather: return where != null ? $"gathered what I could at {where}" : "gathered what I could";
                case VillageVocabulary.Talk: return person != null ? $"talked with {person}" : where != null ? $"talked with the others at {where}" : "talked with the others";
                case VillageVocabulary.Rest: return home ? "rested at home" : where != null ? $"rested by {where}" : "stood still a while";
                case VillageVocabulary.Celebrate: return where != null ? $"celebrated at {where}" : "celebrated with everyone";
                case VillageVocabulary.Flee: return home ? "ran home" : where != null ? $"ran for {where}" : "ran for cover";
                case VillageVocabulary.Pray: return where != null ? $"prayed at {where}" : "prayed";
                case VillageVocabulary.Trade: return where != null ? $"traded at {where}" : person != null ? $"traded with {person}" : "traded";
                default: return where != null ? $"{v.Action} at {where}" : v.Action;
            }
        }

        public List<string> DrainRecentEvents()
        {
            var copy = new List<string>(_recent);
            _recent.Clear();
            return copy;
        }

        /// <summary>
        /// Where a walk to <paramref name="target"/> ends: a free cell. A structure's own cell is inside its walls,
        /// so a walk to a building ends at its door (the cell in front, toward the player, or the first free side);
        /// a named cell that a building stands on does the same. Another villager means the cell beside them.
        /// </summary>
        public bool TryResolveTarget(string target, out Cell cell)
        {
            cell = default;
            if (string.IsNullOrEmpty(target)) return false;
            if (Cell.TryParseTarget(target, out cell))
            {
                if (_paths.IsBlocked(cell) && cell.InBounds) cell = DoorCell(cell);
                return true;
            }
            var s = World.FindStructure(target);
            if (s != null) { cell = DoorCell(s.cell); return true; }
            var other = Find(target);
            if (other != null) { cell = FreeNeighbour(other.Cell); return true; }
            return false;
        }

        private void Remember(string line)
        {
            _recent.Add(line);
            if (_recent.Count > MaxRecentEvents) _recent.RemoveAt(0);
        }

        private void QueueChronicle(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            var line = $"Day {Day}. {text.Trim()}";
            if (!_pendingChronicle.Contains(line) && !_chronicle.Contains(line)) _pendingChronicle.Add(line);
        }

        // ---------- Memory ----------

        /// <summary>
        /// Adds a memory. What matters (the giant's deeds, whispers, events, visits, discoveries, goals) is kept;
        /// routine days fold into one line each ("Day 3: worked at the Obsidian Smithy (x4).") and are the first
        /// thing forgotten. At most MaxMemories lines; the newest whisper is the last thing forgotten.
        /// </summary>
        private void AddMemory(VillagerState v, string line, bool salient, string key = null)
        {
            if (string.IsNullOrWhiteSpace(line)) return;
            if (salient && v.Memory.Contains(line)) return;
            var note = new MemoryNote { Salient = salient, Key = salient ? null : key };
            if (!salient && key != null)
            {
                var at = v.Notes.FindIndex(n => !n.Salient && n.Key == key);
                if (at >= 0)
                {
                    note.Count = v.Notes[at].Count + 1;
                    v.Memory.RemoveAt(at);
                    v.Notes.RemoveAt(at);
                    line = $"Day {Day}: {key} (x{note.Count}).";
                }
            }
            v.Memory.Add(line);
            v.Notes.Add(note);

            while (v.Memory.Count > MaxMemories || RoutineCount(v) > MaxRoutineMemories)
            {
                var newest = v.Memory.Count - 1;
                var victim = -1;
                if (RoutineCount(v) > MaxRoutineMemories || RoutineCount(v) > 1)
                    victim = v.Notes.FindIndex(n => !n.Salient);
                if (victim < 0 || victim == newest)
                {
                    var whisper = v.Memory.FindLastIndex(m => m.IndexOf(WhisperMarker, StringComparison.Ordinal) >= 0);
                    victim = 0;
                    while (victim < newest && (victim == whisper)) victim++;
                }
                v.Memory.RemoveAt(victim);
                v.Notes.RemoveAt(victim);
            }
        }

        private static int RoutineCount(VillagerState v)
        {
            var n = 0;
            foreach (var note in v.Notes) if (!note.Salient) n++;
            return n;
        }

        /// <summary>Keeps a bounded, de-duplicated list of story lines, each starting "Day N. ".</summary>
        private void AddHistory(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            var t = text.Trim();
            var line = t.StartsWith("Day ", StringComparison.Ordinal) ? t : $"Day {Day}. {t}";
            foreach (var h in _history) if (h == line || h.EndsWith(" " + t, StringComparison.Ordinal)) return;
            _history.Add(line);
            if (_history.Count > MaxHistory) _history.RemoveAt(0);
        }

        /// <summary>Reads "... whispered to Mira: \"Forgive Pell.\"" into a villager id and the words.</summary>
        private bool TryReadWhisper(string description, out string villagerId, out string words)
        {
            villagerId = null;
            words = null;
            const string marker = "whispered to ";
            var at = description.IndexOf(marker, StringComparison.Ordinal);
            if (at < 0) return false;
            var rest = description.Substring(at + marker.Length);
            foreach (var v in _villagers)
            {
                var name = v.Plan.name;
                if (string.IsNullOrEmpty(name) || !rest.StartsWith(name + ":", StringComparison.Ordinal)) continue;
                villagerId = v.Plan.id;
                words = rest.Substring(name.Length + 1).Trim();
                return words.Trim('"').Trim().Length > 0;
            }
            return false;
        }

        private static bool ContainsAny(string text, params string[] words)
        {
            foreach (var w in words) if (text.IndexOf(w, StringComparison.Ordinal) >= 0) return true;
            return false;
        }

        /// <summary>
        /// The cell a villager stands in to visit the building at <paramref name="c"/>: the door side first (the
        /// side facing the player, -y, where IslandBuilder cuts the door), then the other three sides, then the
        /// diagonals. Falls back to the cell itself only if the building is walled in on every side.
        /// </summary>
        public Cell DoorCell(Cell c)
        {
            var door = FreeNeighbour(c);
            if (!door.Equals(c)) return door;
            var diagonals = new[] { new Cell(c.x - 1, c.y - 1), new Cell(c.x + 1, c.y - 1), new Cell(c.x + 1, c.y + 1), new Cell(c.x - 1, c.y + 1) };
            foreach (var o in diagonals)
                if (!_paths.IsBlocked(o)) return o;
            return c;
        }

        /// <summary>True if a structure stands on the cell (or it is off the grid): no villager should end up there.</summary>
        public bool IsBuilt(Cell c) => _paths.IsBlocked(c);

        private Cell FreeNeighbour(Cell c)
        {
            var options = new[] { new Cell(c.x, c.y - 1), new Cell(c.x + 1, c.y), new Cell(c.x, c.y + 1), new Cell(c.x - 1, c.y) };
            foreach (var o in options)
            {
                if (!_paths.IsBlocked(o)) return o;
            }
            return c;
        }
    }
}
