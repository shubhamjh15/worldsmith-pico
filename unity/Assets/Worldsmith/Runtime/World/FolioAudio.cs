using System.Collections.Generic;
using UnityEngine;
using Worldsmith.Core.Audio;
using Worldsmith.Core.Flow;

namespace Worldsmith.World
{
    /// <summary>
    /// Spatial paper sounds, all made by PaperSynth at start-up (no audio files). The creation timeline
    /// says when each sound happens, so the scratch, the folds, a pop at every building, the villagers
    /// standing and the closing chime land on the same frames in every take. Each pop comes from the
    /// building it belongs to, so in the headset you hear the village unfold around the book.
    /// </summary>
    public sealed class FolioAudio : MonoBehaviour
    {
        public WorldDirector director;
        [Range(0f, 1f)] public float volume = 0.7f;
        [Tooltip("Metres at which a sound is at full volume; the island is small, so keep this close.")]
        public float minDistance = 0.15f;
        public int voices = 12;

        private readonly Dictionary<PaperSound, AudioClip[]> _clips = new Dictionary<PaperSound, AudioClip[]>();
        private readonly List<AudioSource> _pool = new List<AudioSource>();
        private AudioSource _rain;
        private float _rainUntil;
        private CreationSequence _seq;
        private float _lastT = -1f;
        private int _next;

        private void Awake()
        {
            // Two or three takes of each one-shot so repeats don't sound mechanical.
            Make(PaperSound.Scratch, 3);
            Make(PaperSound.Fold, 3);
            Make(PaperSound.Pop, 3);
            Make(PaperSound.Chime, 1);
            Make(PaperSound.Rain, 1);

            for (int i = 0; i < voices; i++) _pool.Add(NewSource($"Voice {i}"));
            _rain = NewSource("Rain");
            _rain.clip = _clips[PaperSound.Rain][0];
            _rain.loop = true;
            _rain.volume = 0f;
        }

        private void OnEnable()
        {
            if (director != null) director.CreationProgress += OnCreation;
        }

        private void OnDisable()
        {
            if (director != null) director.CreationProgress -= OnCreation;
        }

        private void OnCreation(CreationSequence seq, float t)
        {
            if (!ReferenceEquals(seq, _seq)) { _seq = seq; _lastT = -1f; }
            foreach (var cue in seq.CuesBetween(_lastT, t)) Play(cue);
            _lastT = t;
        }

        private void Play(CreationCue cue)
        {
            var island = director != null ? director.island : null;
            var centre = island != null ? island.transform.position : transform.position;
            switch (cue.Kind)
            {
                case CueKind.Write: PlayAt(PaperSound.Scratch, centre, 0.5f, 1.1f); break;
                case CueKind.Bleed: PlayAt(PaperSound.Scratch, centre, 0.35f, 0.7f); break;
                case CueKind.Fold: PlayAt(PaperSound.Fold, centre, 0.8f, 0.9f + 0.1f * cue.Index); break;
                case CueKind.Pop:
                {
                    var at = island != null ? island.FindStructure(cue.StructureId) : null;
                    PlayAt(PaperSound.Pop, at != null ? at.position : centre, 0.9f, 0.9f + 0.04f * (cue.Index % 6));
                    break;
                }
                case CueKind.Stand:
                {
                    var views = director != null ? director.Villagers : null;
                    var view = views != null && cue.Index < views.Count ? views[cue.Index] : null;
                    PlayAt(PaperSound.Pop, view != null ? view.transform.position : centre, 0.45f, 1.6f + 0.05f * (cue.Index % 4));
                    break;
                }
                case CueKind.Wave: PlayAt(PaperSound.Chime, centre, 0.6f, 1f); break;
            }
        }

        /// <summary>A soft quill scratch, e.g. when a card is picked.</summary>
        public void Scratch(Vector3 at) => PlayAt(PaperSound.Scratch, at, 0.45f, Random.Range(0.95f, 1.15f));

        /// <summary>Rain on paper for as long as the weather lasts, fading in and out.</summary>
        public void Rain(Vector3 at, float seconds)
        {
            _rain.transform.position = at;
            _rainUntil = Time.time + seconds;
            if (!_rain.isPlaying) _rain.Play();
        }

        /// <summary>The chime, quieter and higher, for sunlight.</summary>
        public void Sun(Vector3 at) => PlayAt(PaperSound.Chime, at, 0.35f, 1.5f);

        private void Update()
        {
            if (_rain == null) return;
            var target = Time.time < _rainUntil ? volume * 0.6f : 0f;
            _rain.volume = Mathf.MoveTowards(_rain.volume, target, Time.deltaTime * 0.6f);
            if (_rain.volume <= 0f && _rain.isPlaying && target <= 0f) _rain.Stop();
        }

        private void PlayAt(PaperSound sound, Vector3 at, float gain, float pitch)
        {
            if (!_clips.TryGetValue(sound, out var takes) || _pool.Count == 0) return;
            var source = _pool[_next];
            _next = (_next + 1) % _pool.Count;
            source.transform.position = at;
            source.pitch = pitch;
            source.PlayOneShot(takes[Random.Range(0, takes.Length)], gain * volume);
        }

        private void Make(PaperSound sound, int takes)
        {
            var clips = new AudioClip[takes];
            for (int i = 0; i < takes; i++)
            {
                var samples = PaperSynth.Make(sound, i + 1);
                var clip = AudioClip.Create($"{sound} {i + 1}", samples.Length, 1, PaperSynth.SampleRate, false);
                clip.SetData(samples, 0);
                clips[i] = clip;
            }
            _clips[sound] = clips;
        }

        private AudioSource NewSource(string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var s = go.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.spatialBlend = 1f;
            s.rolloffMode = AudioRolloffMode.Logarithmic;
            s.minDistance = minDistance;
            s.maxDistance = 6f;
            s.dopplerLevel = 0f;
            return s;
        }
    }
}
