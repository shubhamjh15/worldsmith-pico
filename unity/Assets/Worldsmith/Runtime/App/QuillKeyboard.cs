using UnityEngine;
using Worldsmith.Core.Flow;

namespace Worldsmith.App
{
    /// <summary>
    /// The system keyboard the quill opens for a typed seed. Poll it once a frame: it hands back the sentence
    /// when the player is done, and forgets itself when they cancel or it loses focus.
    /// </summary>
    public sealed class QuillKeyboard
    {
        public const string Placeholder = "One sentence: what world should rise?";

        private TouchScreenKeyboard _keyboard;

        /// <summary>Whether this headset or platform offers a system keyboard at all.</summary>
        public static bool Supported => TouchScreenKeyboard.isSupported;

        public bool IsOpen => _keyboard != null;

        /// <summary>Opens the keyboard. False when the platform has none.</summary>
        public bool Open()
        {
            if (!Supported) return false;
            _keyboard = TouchScreenKeyboard.Open("", TouchScreenKeyboardType.Default, false, false, false, false, Placeholder, SeedText.MaxLength);
            return _keyboard != null;
        }

        /// <summary>True, once, with what the player wrote when they press Done.</summary>
        public bool TryTake(out string text)
        {
            text = null;
            if (_keyboard == null) return false;
            var status = _keyboard.status;
            if (status == TouchScreenKeyboard.Status.Done)
            {
                text = _keyboard.text;
                _keyboard = null;
                return true;
            }
            if (status == TouchScreenKeyboard.Status.Canceled || status == TouchScreenKeyboard.Status.LostFocus)
                _keyboard = null;
            return false;
        }
    }
}
