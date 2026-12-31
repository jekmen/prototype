using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace SpaceAI2
{
    internal sealed class FlightInputSystem : FlightInput.IBackend
    {
        private static readonly Key[] Keys = CreateKeyMap();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Register() => FlightInput.Backend = new FlightInputSystem();

        // One legacy mouse unit corresponds to ten pixels at the default axis sensitivity.
        public Vector2 MouseDelta => Mouse.current == null ? Vector2.zero : Mouse.current.delta.ReadValue() * 0.1f;

        public float Scroll
        {
            get
            {
                float value = Mouse.current?.scroll.ReadValue().y ?? 0f;
                // The backend can return either normalized steps or Windows wheel units.
                return Mathf.Abs(value) >= 120f ? value / 120f : value;
            }
        }

        public bool Read(KeyCode key, bool pressedThisFrame)
        {
            ButtonControl button = Control(key);
            return button != null && (pressedThisFrame ? button.wasPressedThisFrame : button.isPressed);
        }

        private static ButtonControl Control(KeyCode key)
        {
            Mouse mouse = Mouse.current;
            switch (key)
            {
                case KeyCode.Mouse0: return mouse?.leftButton;
                case KeyCode.Mouse1: return mouse?.rightButton;
                case KeyCode.Mouse2: return mouse?.middleButton;
                case KeyCode.Mouse3: return mouse?.backButton;
                case KeyCode.Mouse4: return mouse?.forwardButton;
            }

            Keyboard keyboard = Keyboard.current;
            if (keyboard == null || (uint)key >= Keys.Length) return null;
            Key mapped = Keys[(int)key];
            return mapped == Key.None ? null : keyboard[mapped];
        }

        private static Key[] CreateKeyMap()
        {
            var keys = new Key[(int)KeyCode.Mouse0];
            foreach (Key key in Enum.GetValues(typeof(Key)))
            {
                string name = key.ToString().Replace("Digit", "Alpha").Replace("Numpad", "Keypad");
                if (Enum.TryParse(name, true, out KeyCode code) && (uint)code < keys.Length)
                    keys[(int)code] = key;
            }
            keys[(int)KeyCode.Return] = Key.Enter;
            keys[(int)KeyCode.LeftControl] = Key.LeftCtrl;
            keys[(int)KeyCode.RightControl] = Key.RightCtrl;
            keys[(int)KeyCode.LeftCommand] = Key.LeftMeta;
            keys[(int)KeyCode.RightCommand] = Key.RightMeta;
            keys[(int)KeyCode.LeftWindows] = Key.LeftMeta;
            keys[(int)KeyCode.RightWindows] = Key.RightMeta;
            keys[(int)KeyCode.Menu] = Key.ContextMenu;
            keys[(int)KeyCode.Print] = Key.PrintScreen;
            return keys;
        }
    }
}
