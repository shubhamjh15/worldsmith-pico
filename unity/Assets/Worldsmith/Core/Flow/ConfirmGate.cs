// A step that throws work away (turning to a new page wipes the living world) takes two presses:
// the first only arms it, a second within the window carries it out. Anything else disarms it.
namespace Worldsmith.Core.Flow
{
    public sealed class ConfirmGate
    {
        /// <summary>Default seconds the gate stays armed after the first press.</summary>
        public const float DefaultWindow = 3f;

        public float Window { get; }

        private float _armedAt = float.NegativeInfinity;
        private bool _armed;

        public ConfirmGate(float window = DefaultWindow)
        {
            Window = window > 0f ? window : DefaultWindow;
        }

        /// <summary>Whether a press at <paramref name="now"/> would confirm.</summary>
        public bool IsArmed(float now) => _armed && now - _armedAt <= Window && now >= _armedAt;

        /// <summary>
        /// A press at <paramref name="now"/> (seconds). Returns true when it confirms an earlier press still
        /// inside the window (the gate then disarms); otherwise it arms the gate and returns false.
        /// </summary>
        public bool Press(float now)
        {
            if (float.IsNaN(now) || float.IsInfinity(now)) return false;
            if (IsArmed(now))
            {
                Disarm();
                return true;
            }
            _armed = true;
            _armedAt = now;
            return false;
        }

        /// <summary>Something else happened: the next press starts over.</summary>
        public void Disarm()
        {
            _armed = false;
            _armedAt = float.NegativeInfinity;
        }
    }
}
