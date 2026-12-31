using System.Runtime.CompilerServices;
using UnityEngine;

[assembly: InternalsVisibleTo("SpaceAI2.InputSystem")]

namespace SpaceAI2
{
    // Keep saved KeyCode bindings and the legacy mouse sensitivity for both backends.
    internal static class FlightInput
    {
#if ENABLE_LEGACY_INPUT_MANAGER
        internal static bool GetKey(KeyCode key) => Input.GetKey(key);
        internal static bool GetKeyDown(KeyCode key) => Input.GetKeyDown(key);
        internal static Vector2 MouseDelta => new Vector2(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y"));
        internal static float Scroll => Input.mouseScrollDelta.y;
#else
        internal interface IBackend
        {
            bool Read(KeyCode key, bool pressedThisFrame);
            Vector2 MouseDelta { get; }
            float Scroll { get; }
        }

        internal static IBackend Backend { private get; set; }
        internal static bool GetKey(KeyCode key) => Backend?.Read(key, false) ?? false;
        internal static bool GetKeyDown(KeyCode key) => Backend?.Read(key, true) ?? false;
        internal static Vector2 MouseDelta => Backend?.MouseDelta ?? Vector2.zero;
        internal static float Scroll => Backend?.Scroll ?? 0f;
#endif
    }
}
