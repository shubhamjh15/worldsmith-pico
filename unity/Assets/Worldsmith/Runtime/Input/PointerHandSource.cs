using System;
using UnityEngine;
using Worldsmith.Core.Interaction;
#if WS_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Worldsmith.Input
{
    /// <summary>
    /// Mouse and keyboard stand-in for hands, so the whole experience runs in the Unity Editor.
    /// It is not added in an Android build: there, hands or the PICO controllers drive the app.
    /// Click = pinch, hold click = pinch hold, hold R over the island = rain (Shift+R = sun),
    /// scroll wheel = time scrub, N = turn the page.
    /// </summary>
    public sealed class PointerHandSource : MonoBehaviour, IHandSource
    {
        public Camera viewCamera;
        [Tooltip("Metres of stretch per scroll notch.")]
        public float stretchPerNotch = 0.05f;

        public event Action<RawGesture> Performed;
        public Ray? Pointer => _cam != null ? _cam.ScreenPointToRay(MousePosition()) : (Ray?)null;
        public bool IsTracking => _cam != null;
        public bool Pressing => _cam != null && MouseHeld();

        private Camera _cam;
        private float _downAt = -1f;
        private Ray _downRay;
        private bool _holdSent;
        private float _palmFor;
        private bool _palmSent;

        private void Awake() => _cam = viewCamera != null ? viewCamera : Camera.main;

        private void Update()
        {
            if (_cam == null) { _cam = Camera.main; return; }
            var ray = _cam.ScreenPointToRay(MousePosition());

            if (MouseDown()) { _downAt = Time.time; _downRay = ray; _holdSent = false; }
            if (_downAt >= 0f && MouseHeld() && !_holdSent && Time.time - _downAt >= GestureRouter.HoldSeconds)
            {
                _holdSent = true;
                // Drift of the pointed spot half a metre out, comparable to a fingertip's drift.
                var moved = Vector3.Distance(_downRay.GetPoint(0.5f), ray.GetPoint(0.5f));
                Performed?.Invoke(new RawGesture { Gesture = Gesture.PinchHold, Ray = _downRay, Magnitude = Time.time - _downAt, Moved = moved });
            }
            if (_downAt >= 0f && MouseUp())
            {
                if (!_holdSent) Raise(Gesture.PinchTap, _downRay, 0f);
                _downAt = -1f;
            }

            if (KeyHeld('r'))
            {
                _palmFor += Time.deltaTime;
                if (!_palmSent && _palmFor >= GestureRouter.PalmSeconds)
                {
                    _palmSent = true;
                    Performed?.Invoke(new RawGesture { Gesture = Gesture.PalmOver, Ray = ray, Magnitude = _palmFor, PalmUp = ShiftHeld() });
                }
            }
            else { _palmFor = 0f; _palmSent = false; }

            var scroll = ScrollNotches();
            if (Mathf.Abs(scroll) > 0.01f) Raise(Gesture.TwoHandStretch, ray, scroll * stretchPerNotch);

            if (KeyDown('n')) Raise(Gesture.PageSwipe, ray, 0f);
        }

        private void Raise(Gesture g, Ray ray, float magnitude) =>
            Performed?.Invoke(new RawGesture { Gesture = g, Ray = ray, Magnitude = magnitude });

#if WS_INPUT_SYSTEM
        private static Vector2 MousePosition() => Mouse.current != null ? Mouse.current.position.ReadValue() : Vector2.zero;
        private static bool MouseDown() => Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
        private static bool MouseHeld() => Mouse.current != null && Mouse.current.leftButton.isPressed;
        private static bool MouseUp() => Mouse.current != null && Mouse.current.leftButton.wasReleasedThisFrame;
        private static float ScrollNotches() => Mouse.current != null ? Mouse.current.scroll.ReadValue().y / 120f : 0f;
        private static bool ShiftHeld() => Keyboard.current != null && Keyboard.current.shiftKey.isPressed;
        private static bool KeyHeld(char c) => Keyboard.current != null && Key(c).isPressed;
        private static bool KeyDown(char c) => Keyboard.current != null && Key(c).wasPressedThisFrame;
        private static UnityEngine.InputSystem.Controls.KeyControl Key(char c) =>
            c == 'r' ? Keyboard.current.rKey : Keyboard.current.nKey;
#else
        private static Vector2 MousePosition() => UnityEngine.Input.mousePosition;
        private static bool MouseDown() => UnityEngine.Input.GetMouseButtonDown(0);
        private static bool MouseHeld() => UnityEngine.Input.GetMouseButton(0);
        private static bool MouseUp() => UnityEngine.Input.GetMouseButtonUp(0);
        private static float ScrollNotches() => UnityEngine.Input.mouseScrollDelta.y;
        private static bool ShiftHeld() => UnityEngine.Input.GetKey(KeyCode.LeftShift) || UnityEngine.Input.GetKey(KeyCode.RightShift);
        private static bool KeyHeld(char c) => UnityEngine.Input.GetKey(c == 'r' ? KeyCode.R : KeyCode.N);
        private static bool KeyDown(char c) => UnityEngine.Input.GetKeyDown(c == 'r' ? KeyCode.R : KeyCode.N);
#endif
    }
}
