using System;
using UnityEngine.InputSystem;

namespace Aether.Client.VR
{
    /// <summary>Desktop keyboard access for keybinds. Key names are Unity Input System key names ("F3", "RightShift").</summary>
    public static class Keys
    {
        public static bool Available => Keyboard.current != null;

        public static bool WasPressed(string? keyName)
        {
            var keyboard = Keyboard.current;
            if (keyboard == null || string.IsNullOrEmpty(keyName)) return false;
            if (!Enum.TryParse<Key>(keyName, true, out var key) || key == Key.None) return false;
            return keyboard[key].wasPressedThisFrame;
        }

        /// <summary>The first key that went down this frame, if any.</summary>
        public static bool TryAnyPressed(out string keyName)
        {
            keyName = "";
            var keyboard = Keyboard.current;
            if (keyboard == null) return false;
            foreach (var control in keyboard.allKeys)
            {
                if (control == null || !control.wasPressedThisFrame) continue;
                keyName = control.keyCode.ToString();
                return true;
            }
            return false;
        }
    }
}
