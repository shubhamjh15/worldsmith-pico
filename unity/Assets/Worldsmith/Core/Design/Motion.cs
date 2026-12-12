// Motion system from docs/UI-CONCEPT.md: easing curves, frame-rate independent damping and
// springs. Pure math, no UnityEngine, so it is unit-tested and identical in editor and headset.
using System;

namespace Worldsmith.Core.Design
{
    /// <summary>A CSS-style cubic-bezier(x1, y1, x2, y2) easing curve.</summary>
    public readonly struct CubicBezier
    {
        public static readonly CubicBezier EaseOut = new CubicBezier(0.16f, 1f, 0.3f, 1f);
        public static readonly CubicBezier EaseInOut = new CubicBezier(0.76f, 0f, 0.24f, 1f);

        private readonly float _x1, _y1, _x2, _y2;

        public CubicBezier(float x1, float y1, float x2, float y2)
        {
            _x1 = Clamp01(x1); _y1 = y1; _x2 = Clamp01(x2); _y2 = y2;
        }

        public float Evaluate(float t)
        {
            t = Clamp01(t);
            if (t <= 0f) return 0f;
            if (t >= 1f) return 1f;
            float u = SolveCurveX(t);
            return Sample(u, _y1, _y2);
        }

        private static float Sample(float u, float p1, float p2)
        {
            float inv = 1f - u;
            return 3f * inv * inv * u * p1 + 3f * inv * u * u * p2 + u * u * u;
        }

        private static float SampleDerivative(float u, float p1, float p2)
        {
            float inv = 1f - u;
            return 3f * inv * inv * p1 + 6f * inv * u * (p2 - p1) + 3f * u * u * (1f - p2);
        }

        private float SolveCurveX(float x)
        {
            // Newton-Raphson, then bisection if the slope is too flat.
            float u = x;
            for (int i = 0; i < 8; i++)
            {
                float err = Sample(u, _x1, _x2) - x;
                if (Math.Abs(err) < 1e-5f) return u;
                float d = SampleDerivative(u, _x1, _x2);
                if (Math.Abs(d) < 1e-6f) break;
                u -= err / d;
            }
            float lo = 0f, hi = 1f;
            u = x;
            for (int i = 0; i < 30; i++)
            {
                float v = Sample(u, _x1, _x2);
                if (Math.Abs(v - x) < 1e-5f) break;
                if (v < x) lo = u; else hi = u;
                u = (lo + hi) * 0.5f;
            }
            return u;
        }

        private static float Clamp01(float v) => v < 0f ? 0f : (v > 1f ? 1f : v);
    }

    public static class Motion
    {
        public const float MaxDeltaTime = 0.1f;

        // Durations in seconds (docs/UI-CONCEPT.md section 7).
        public const float Micro = 0.2f;
        public const float Hover = 0.35f;
        public const float PageTurn = 0.55f;
        public const float ExitFactor = 0.6f;
        public const float BuildingStagger = 0.09f;
        public const float LetterStagger = 0.04f;
        public const float MinLoadingVisible = 0.4f;

        /// <summary>Frame-rate independent exponential damping toward a target.</summary>
        public static float Damp(float current, float target, float lambda, float dt)
        {
            dt = Math.Min(Math.Max(dt, 0f), MaxDeltaTime);
            return target + (current - target) * (float)Math.Exp(-lambda * dt);
        }

        /// <summary>Start time for the n-th follower in a staggered group.</summary>
        public static float StaggerDelay(int index, float stagger, float leaderDelay = 0f)
            => leaderDelay + Math.Max(0, index) * stagger;

        /// <summary>Exit duration derived from an entrance duration.</summary>
        public static float ExitDuration(float entrance) => entrance * ExitFactor;
    }

    /// <summary>
    /// Damped spring integrated with semi-implicit Euler in fixed sub-steps, so it behaves the
    /// same at 72, 90 or 120 Hz. Used for "unfold" (paper pop-ups) and UI settling.
    /// </summary>
    public struct Spring
    {
        public static readonly (float stiffness, float damping) Ui = (300f, 30f);
        public static readonly (float stiffness, float damping) Paper = (180f, 14f);

        public float Value;
        public float Velocity;
        public float Target;
        public float Stiffness;
        public float Damping;

        public Spring(float value, float target, (float stiffness, float damping) preset)
        {
            Value = value; Velocity = 0f; Target = target;
            Stiffness = preset.stiffness; Damping = preset.damping;
        }

        public bool IsSettled => Math.Abs(Value - Target) < 1e-3f && Math.Abs(Velocity) < 1e-3f;

        public void Step(float dt)
        {
            dt = Math.Min(Math.Max(dt, 0f), Motion.MaxDeltaTime);
            const float sub = 1f / 240f;
            while (dt > 0f)
            {
                float h = Math.Min(sub, dt);
                float accel = -Stiffness * (Value - Target) - Damping * Velocity;
                Velocity += accel * h;
                Value += Velocity * h;
                dt -= h;
            }
        }
    }
}
