using System;
using UnityEngine;
using Worldsmith.Core.Interaction;

namespace Worldsmith.Input
{
    /// <summary>A raw gesture with where it happened. GestureRouter decides what it means.</summary>
    public struct RawGesture
    {
        public Gesture Gesture;
        /// <summary>Ray from the fingertip (or pointer) used to find the target.</summary>
        public Ray Ray;
        /// <summary>Seconds held, metres stretched, as GestureRouter expects.</summary>
        public float Magnitude;
        public bool PalmUp;
    }

    /// <summary>Anything that can produce gestures: PICO hand tracking, controllers, or mouse in the editor.</summary>
    public interface IHandSource
    {
        event Action<RawGesture> Performed;
        /// <summary>Where the dominant hand points, for hover highlights. Null when no hand is seen.</summary>
        Ray? Pointer { get; }
        bool IsTracking { get; }
    }
}
