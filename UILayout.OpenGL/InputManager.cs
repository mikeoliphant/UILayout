using System;
using System.Collections.Generic;
using System.Numerics;

namespace UILayout
{
    public partial class InputManager
    {
        // Which keys are down, by their code: now, and at the update before
        bool[] keys = new bool[GpuHost.KeyCount];
        bool[] lastKeys = new bool[GpuHost.KeyCount];

        MouseInput lastMouse;
        Vector2 lastMousePosition;

        static GpuHost Host => GpuLayout.Current?.Host;

        /// <summary>Whether the key is down (for example a modifier held during a drag).</summary>
        public bool IsKeyDown(InputKey key)
        {
            return keys[(int)key];
        }

        /// <summary>Whether the key went down since the last update.</summary>
        public bool WasPressed(InputKey key)
        {
            return keys[(int)key] && !lastKeys[(int)key];
        }

        /// <summary>Whether the key went up since the last update.</summary>
        public bool WasReleased(InputKey key)
        {
            return !keys[(int)key] && lastKeys[(int)key];
        }

        protected void PlatformUpdate(float secondsElapsed)
        {
            (keys, lastKeys) = (lastKeys, keys);

            Host?.GetKeys(keys);
        }

        // This frame's touches, refilled by GetTouches: a list, so that going through them doesn't allocate (sized up
        // front, so the first touches don't grow it during a frame).
        List<Touch> touches = new List<Touch>(16);

        /// <summary>
        /// This frame's touches: the mouse as a touch, and a touch screen's. Call once per update: it moves the mouse state on. The list is reused
        /// (refilled by the next call).
        /// </summary>
        public List<Touch> GetTouches()
        {
            touches.Clear();

            bool wasLeftDown = IsMouseButtonDown(EMouseButton.Left);

            // Without a host, nothing is down
            Array.Clear(mouseButtonsDown);

            MouseInput mouse = Host?.GetMouse(mouseButtonsDown) ?? default;
            Vector2 position = new Vector2(mouse.X, mouse.Y) / GpuLayout.Current.TotalScale;

            MousePosition = position;

            if (IsMouseButtonDown(EMouseButton.Left))
            {
                ETouchState state = !wasLeftDown ? ETouchState.Pressed :
                    (position == lastMousePosition) ? ETouchState.Held : ETouchState.Moved;

                touches.Add(new Touch() { Position = position, TouchState = state });
            }
            else if (wasLeftDown)
            {
                touches.Add(new Touch() { Position = position, TouchState = ETouchState.Released });
            }

            // A touch screen's. While a finger is down, the first one is where the mouse is
            int numMouseTouches = touches.Count;

            Host?.GetTouches(touches);

            for (int i = numMouseTouches; i < touches.Count; i++)
            {
                Touch touch = touches[i];

                touch.Position /= GpuLayout.Current.TotalScale;

                touches[i] = touch;
            }

            if ((numMouseTouches == 0) && (touches.Count > 0) && (touches[0].TouchState != ETouchState.Released) &&
                (touches[0].TouchState != ETouchState.Invalid))
            {
                MousePosition = touches[0].Position;
            }

            MouseWheelDelta = mouse.Wheel - lastMouse.Wheel;

            lastMouse = mouse;
            lastMousePosition = position;

            return touches;
        }
    }
}
