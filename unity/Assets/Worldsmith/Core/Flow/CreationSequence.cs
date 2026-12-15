// The "ink to island" moment as a pure timeline: given the seed sentence and the world, when does each
// letter appear, when does the ink bleed, when does each layer fold up, when does each building unfold
// and when does each villager stand. Runtime views only sample it, so the whole sequence is testable
// and plays identically in every take of the demo video.
using System;
using System.Collections.Generic;
using Worldsmith.Core.Design;

namespace Worldsmith.Core.Flow
{
    public enum CreationPhase { Writing, InkBleed, FoldUp, Buildings, Villagers, Done }

    public enum CueKind { Write, Bleed, Fold, Pop, Stand, Wave }

    /// <summary>A moment in the creation that should be heard: what it is, when, and which layer, building or villager.</summary>
    public struct CreationCue
    {
        public CueKind Kind;
        public float Time;
        /// <summary>Layer index for Fold, structure id for Pop, villager index for Stand.</summary>
        public int Index;
        public string StructureId;
    }

    public sealed class CreationSequence
    {
        /// <summary>Total letters are squeezed into this window so long seeds don't drag.</summary>
        public const float MaxWritingSeconds = 2.4f;
        public const float InkBleedSeconds = 2.2f;
        /// <summary>
        /// The ink starts to bleed while the sentence is still being written, this far through the writing, so the
        /// eye follows the words straight into the ink.
        /// </summary>
        public const float InkBleedLead = 0.4f;
        /// <summary>Rock, grass, paths: each layer starts this long after the previous one, so each fold reads on its own.</summary>
        public const float LayerStagger = 0.3f;
        public const float LayerDuration = 0.7f;
        public const int LayerCount = 3;
        public const float BuildingDuration = 0.5f;
        public const float VillagerStagger = 0.15f;
        public const float VillagerDuration = 0.45f;
        /// <summary>The first villager waves at the player once everyone is standing.</summary>
        public const float WaveDelay = 0.3f;

        public float LetterStagger { get; }
        public float WritingEnd { get; }
        /// <summary>When the ink starts to spread: InkBleedLead of the way through the writing.</summary>
        public float InkBleedStart { get; }
        public float InkBleedEnd { get; }
        public float FoldUpEnd { get; }
        public float BuildingsEnd { get; }
        public float VillagersEnd { get; }
        public float WaveAt { get; }
        public float Duration => WaveAt;

        /// <summary>Structure ids in the order they unfold: closest to the island centre first.</summary>
        public IReadOnlyList<string> BuildingOrder => _buildingOrder;

        private readonly int _letters;
        private readonly List<string> _buildingOrder = new List<string>();
        private readonly Dictionary<string, int> _buildingIndex = new Dictionary<string, int>();
        private readonly int _villagers;

        public CreationSequence(string seed, WorldSpec world)
        {
            if (world == null) throw new ArgumentNullException(nameof(world));
            _letters = string.IsNullOrEmpty(seed) ? 0 : seed.Trim().Length;
            LetterStagger = _letters == 0 ? 0f : Math.Min(Motion.LetterStagger, MaxWritingSeconds / _letters);
            WritingEnd = LetterStagger * _letters;
            InkBleedStart = WritingEnd * InkBleedLead;
            InkBleedEnd = InkBleedStart + InkBleedSeconds;
            FoldUpEnd = InkBleedEnd + LayerStagger * (LayerCount - 1) + LayerDuration;

            var centre = (WorldLimits.Grid - 1) / 2f;
            var sorted = new List<StructurePlan>(world.structures);
            // Stable sort by distance to centre, ties by id, so the order never flickers between runs.
            sorted.Sort((a, b) =>
            {
                var da = Dist2(a.cell, centre);
                var db = Dist2(b.cell, centre);
                var c = da.CompareTo(db);
                return c != 0 ? c : string.CompareOrdinal(a.id, b.id);
            });
            foreach (var s in sorted)
            {
                _buildingIndex[s.id] = _buildingOrder.Count;
                _buildingOrder.Add(s.id);
            }
            // The first house pops while the last sheet is still settling after its fold, never through a sheet in mid-air.
            var buildingsStart = FoldUpEnd - LayerDuration * 0.25f;
            BuildingsEnd = _buildingOrder.Count == 0
                ? FoldUpEnd
                : Math.Max(FoldUpEnd, buildingsStart + Motion.StaggerDelay(_buildingOrder.Count - 1, Motion.BuildingStagger) + BuildingDuration);
            _buildingsStart = buildingsStart;

            _villagers = world.villagers.Count;
            VillagersEnd = _villagers == 0 ? BuildingsEnd : BuildingsEnd + VillagerStagger * (_villagers - 1) + VillagerDuration;
            WaveAt = VillagersEnd + (_villagers == 0 ? 0f : WaveDelay);
        }

        private readonly float _buildingsStart;

        public CreationPhase PhaseAt(float t)
        {
            if (t < WritingEnd) return CreationPhase.Writing;
            if (t < InkBleedEnd) return CreationPhase.InkBleed;
            if (t < FoldUpEnd) return CreationPhase.FoldUp;
            if (t < BuildingsEnd) return CreationPhase.Buildings;
            if (t < WaveAt) return CreationPhase.Villagers;
            return CreationPhase.Done;
        }

        /// <summary>How many letters of the seed are written at time t.</summary>
        public int LettersVisible(float t)
        {
            if (_letters == 0 || t <= 0f) return 0;
            if (t >= WritingEnd) return _letters;
            return Math.Min(_letters, (int)(t / LetterStagger) + 1);
        }

        /// <summary>0..1 spread of the ink across the right page, eased.</summary>
        public float InkBleed(float t) => CubicBezier.EaseOut.Evaluate(Clamp01((t - InkBleedStart) / InkBleedSeconds));

        /// <summary>When layer 0 (rock), 1 (grass) or 2 (paths) starts to fold up.</summary>
        public float LayerStart(int layer)
        {
            if (layer < 0 || layer >= LayerCount) throw new ArgumentOutOfRangeException(nameof(layer));
            return InkBleedEnd + LayerStagger * layer;
        }

        /// <summary>0..1 linear fold progress of a layer, for views that shape the motion themselves (a hinge that flops down).</summary>
        public float LayerLinear(int layer, float t) => Clamp01((t - LayerStart(layer)) / LayerDuration);

        /// <summary>0..1 fold progress of layer 0 (rock), 1 (grass) or 2 (paths), eased.</summary>
        public float Layer(int layer, float t) => CubicBezier.EaseOut.Evaluate(LayerLinear(layer, t));

        /// <summary>When the given structure starts to unfold, or null if it isn't in the world.</summary>
        public float? BuildingStart(string structureId)
        {
            if (structureId == null || !_buildingIndex.TryGetValue(structureId, out var i)) return null;
            return _buildingsStart + Motion.StaggerDelay(i, Motion.BuildingStagger);
        }

        /// <summary>0..1 unfold of a building, eased. Unknown ids read as fully built.</summary>
        public float Building(string structureId, float t)
        {
            var start = BuildingStart(structureId);
            if (start == null) return 1f;
            return CubicBezier.EaseOut.Evaluate(Clamp01((t - start.Value) / BuildingDuration));
        }

        /// <summary>0..1 stand-up of villager by index, eased.</summary>
        public float Villager(int index, float t)
        {
            if (index < 0 || index >= _villagers) return 1f;
            var start = BuildingsEnd + VillagerStagger * index;
            return CubicBezier.EaseOut.Evaluate(Clamp01((t - start) / VillagerDuration));
        }

        /// <summary>Every cue in time order. The wave sounds at WaveAt, when the villagers wave.</summary>
        public IReadOnlyList<CreationCue> Cues => _cues ?? (_cues = BuildCues());
        private List<CreationCue> _cues;

        /// <summary>Cues with from &lt; time &lt;= to, in order. Start with from below 0 to include the cues at 0.</summary>
        public IEnumerable<CreationCue> CuesBetween(float from, float to)
        {
            if (to <= from) yield break;
            foreach (var c in Cues)
            {
                if (c.Time <= from) continue;
                if (c.Time > to) yield break;
                yield return c;
            }
        }

        private List<CreationCue> BuildCues()
        {
            var list = new List<CreationCue>();
            if (_letters > 0) list.Add(new CreationCue { Kind = CueKind.Write, Time = 0f });
            list.Add(new CreationCue { Kind = CueKind.Bleed, Time = InkBleedStart });
            for (int i = 0; i < LayerCount; i++)
                list.Add(new CreationCue { Kind = CueKind.Fold, Time = InkBleedEnd + LayerStagger * i, Index = i });
            for (int i = 0; i < _buildingOrder.Count; i++)
                list.Add(new CreationCue { Kind = CueKind.Pop, Time = BuildingStart(_buildingOrder[i]).Value, Index = i, StructureId = _buildingOrder[i] });
            for (int i = 0; i < _villagers; i++)
                list.Add(new CreationCue { Kind = CueKind.Stand, Time = BuildingsEnd + VillagerStagger * i, Index = i });
            if (_villagers > 0) list.Add(new CreationCue { Kind = CueKind.Wave, Time = WaveAt });
            // Stable: equal times keep insertion order (write, bleed, folds, pops, stands, wave).
            var ordered = new List<CreationCue>(list.Count);
            foreach (var c in System.Linq.Enumerable.OrderBy(list, c => c.Time)) ordered.Add(c);
            return ordered;
        }

        private static float Dist2(Cell c, float centre)
        {
            var dx = c.x - centre;
            var dy = c.y - centre;
            return dx * dx + dy * dy;
        }

        private static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;
    }
}
