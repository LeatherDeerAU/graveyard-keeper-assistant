using System;
using UnityEngine;

namespace KeeperAssistantMod.Game
{
    internal static class KeeperHotkeys
    {
        public const KeyCode DefaultNotebook = KeyCode.F8;
        public const KeyCode DefaultWorldLabels = KeyCode.F7;

        public static KeyCode GetOrDefault(int value, KeyCode fallback)
        {
            return Enum.IsDefined(typeof(KeyCode), value) ? (KeyCode)value : fallback;
        }

        public static bool IsFunctionKey(KeyCode key)
        {
            return key >= KeyCode.F1 && key <= KeyCode.F15;
        }

        public static bool AllowsToggle(KeyCode key, bool nativeInputFocused, bool imGuiInputFocused)
        {
            return key != KeyCode.None && !nativeInputFocused && (IsFunctionKey(key) || !imGuiInputFocused);
        }

        public static string NavigationLabel(int button)
        {
            if (button < 0 || button > 19) return "";
            return button == 8 ? "L3" : "#" + button;
        }

        public static string Format(KeyCode key, bool macOS)
        {
            if (key == KeyCode.None) return "";
            if (key >= KeyCode.Alpha0 && key <= KeyCode.Alpha9)
                return ((int)key - (int)KeyCode.Alpha0).ToString();
            if (key >= KeyCode.Keypad0 && key <= KeyCode.Keypad9)
                return "Num" + ((int)key - (int)KeyCode.Keypad0);
            // Unity groups generic and device-specific joystick keys in blocks of 20.
            if (key >= KeyCode.JoystickButton0 && key <= KeyCode.Joystick8Button19)
            {
                int offset = (int)key - (int)KeyCode.JoystickButton0;
                return (offset < 20 ? "" : "J" + (offset / 20) + " ") + "#" + (offset % 20);
            }
            if (key == KeyCode.BackQuote) return "`";
            return (macOS && IsFunctionKey(key) ? "Fn+" : "") + key;
        }
    }
}
