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
        /// <summary>For PinchHold: metres the hand (or pointed spot) drifted since the pinch began.</summary>
        public float Moved;
    }

    /// <summary>Anything that can produce gestures: PICO hand tracking, controllers, or mouse in the editor.</summary>
    public interface IHandSource
    {
        event Action<RawGesture> Performed;
        /// <summary>Where the dominant hand points, for hover highlights. Null when no hand is seen.</summary>
        Ray? Pointer { get; }
        bool IsTracking { get; }
        /// <summary>True while the pointing hand pinches (trigger held, mouse button down), for the pointer reticle.</summary>
        bool Pressing { get; }
    }
}
