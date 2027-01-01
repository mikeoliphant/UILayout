using System;
using System.Collections.Generic;
using System.Numerics;
using UILayout.Windowing;

namespace UILayout
{
    // The window's input (or what a plugin editor's owner passes on), kept until the layout's next update, which takes it in order.
    //
    // An update shows one state of the keys and buttons, so it stops at an event that would hide an earlier one, and leaves the rest
    // for the next update: a quick click is seen down before it's seen up, and a button's press or release is seen where it happened,
    // with the keys that were down then.
    public partial class InputManager : IInputTarget
    {
        // Key codes (InputKey's values) are below this
        const int KeyCount = 256;

        // Where the mouse is when it isn't over the window, in window pixels
        const int OutsideWindow = -100000;

        readonly Layout layout;

        // What no update has taken yet: keys, and the mouse's moves, buttons and wheel
        readonly List<WindowInputEvent> events = new List<WindowInputEvent>(64);

        // As of the last event, ahead of the updates
        readonly bool[] latestKeys = new bool[KeyCount];
        readonly bool[] latestButtons = new bool[MouseButtonCount];
        int latestX = OutsideWindow, latestY = OutsideWindow;

        // As of the last update, and the one before
        readonly bool[] keys = new bool[KeyCount];
        readonly bool[] lastKeys = new bool[KeyCount];
        readonly bool[] mouseButtons = new bool[MouseButtonCount];
        readonly bool[] lastMouseButtons = new bool[MouseButtonCount];

        // As of the last update, in window pixels: the layout's scale can change without the mouse moving
        int mouseX = OutsideWindow, mouseY = OutsideWindow;

        // The left button is down as a touch the layout knows of
        bool isMouseTouching;

        // This update's touches. Sized up front, so the first ones don't grow it during a frame.
        readonly List<Touch> touches = new List<Touch>(16);

        // Whether this update has taken a key's press, or a mouse button's press or release
        bool tookKeyPress;
        bool tookMouseButton;

        public InputManager(Layout layout)
        {
            this.layout = layout;
        }

        // ---- from the window ------------------------------------------------------------

        /// <summary>
        /// Input of the window the layout is drawn in (its <see cref="WindowSurface.InputTarget"/>), or of a plugin editor, from its
        /// owner. The layout gets it in its next update, except typed text, which it gets at once. Call it on the layout's thread.
        /// </summary>
        /// <returns>Whether the layout takes it: for text, whether an element used it; for a key, <see cref="TakesKey"/>.</returns>
        public bool HandleInput(in WindowInputEvent e)
        {
            switch (e.Type)
            {
                case WindowInputEventType.MouseMove:
                    AddMove(e.X, e.Y);

                    return true;

                case WindowInputEventType.MouseDown:
                case WindowInputEventType.MouseUp:
                    AddButton(e);

                    return true;

                case WindowInputEventType.MouseWheel:
                    latestX = e.X;
                    latestY = e.Y;

                    events.Add(e);

                    return true;

                case WindowInputEventType.MouseLeave:
                    // Nothing in the layout is under it until it moves back in. A drag goes on outside the window.
                    if (Array.IndexOf(latestButtons, true) < 0)
                        AddMove(OutsideWindow, OutsideWindow);

                    return false;

                case WindowInputEventType.TouchDown:
                    AddTouch(e, ETouchState.Pressed);

                    return true;

                case WindowInputEventType.TouchMove:
                    AddTouch(e, ETouchState.Moved);

                    return true;

                case WindowInputEventType.TouchUp:
                    AddTouch(e, ETouchState.Released);

                    return true;

                case WindowInputEventType.TouchCancel:
                    AddTouch(e, ETouchState.Invalid);

                    return true;

                case WindowInputEventType.KeyDown:
                case WindowInputEventType.KeyUp:
                    // Virtual-key codes are InputKey's values
                    if (!TakesKey((InputKey)e.Key))
                        return false;

                    AddKey(e);

                    return true;

                case WindowInputEventType.Text:
                    return HandleText(e.Character);

                case WindowInputEventType.FocusLost:
                    // Mouse buttons aren't tied to the keyboard focus: a drag goes on until its button is released
                    ReleaseAllKeys();

                    return true;
            }

            return false;
        }

        void AddMove(int x, int y)
        {
            latestX = x;
            latestY = y;

            WindowInputEvent move = new WindowInputEvent { Type = WindowInputEventType.MouseMove, X = x, Y = y };

            // Several moves in a row are one
            if ((events.Count > 0) && (events[events.Count - 1].Type == WindowInputEventType.MouseMove))
            {
                events[events.Count - 1] = move;
            }
            else
            {
                events.Add(move);
            }
        }

        void AddButton(in WindowInputEvent e)
        {
            int b = (int)e.Button;
            bool isDown = e.Type == WindowInputEventType.MouseDown;

            if ((b < 0) || (b >= MouseButtonCount) || (!isDown && !latestButtons[b]))
            {
                AddMove(e.X, e.Y);

                return;
            }

            // Its release got lost (to a system dialog, for example): it was let go where the mouse was last
            if (isDown && latestButtons[b])
                events.Add(new WindowInputEvent { Type = WindowInputEventType.MouseUp, Button = e.Button, X = latestX, Y = latestY });

            latestButtons[b] = isDown;
            latestX = e.X;
            latestY = e.Y;

            events.Add(e);
        }

        void AddKey(in WindowInputEvent e)
        {
            bool isDown = e.Type == WindowInputEventType.KeyDown;

            // Not its repeats while it's held: key mappings repeat on their own
            if ((e.Key <= 0) || (e.Key >= KeyCount) || (latestKeys[e.Key] == isDown))
                return;

            latestKeys[e.Key] = isDown;

            events.Add(e);
        }

        // A Unicode code point (UTF-32). Returns whether an element (for example a focused text box) used it.
        bool HandleText(int codePoint)
        {
            // No control characters: Backspace and Enter are keys
            if ((codePoint < 0x20) || (codePoint == 0x7F) || (codePoint > 0x10FFFF))
                return false;

            if (codePoint <= 0xFFFF)
                return layout.HandleTextInput((char)codePoint);

            // Outside the BMP: elements take UTF-16 code units
            int v = codePoint - 0x10000;

            bool used = layout.HandleTextInput((char)(0xD800 + (v >> 10)));

            return layout.HandleTextInput((char)(0xDC00 + (v & 0x3FF))) || used;
        }

        // Their real releases go elsewhere now. They don't click.
        void ReleaseAllKeys()
        {
            // Presses no update has seen are dropped
            events.RemoveAll(e => (e.Type == WindowInputEventType.KeyDown) || (e.Type == WindowInputEventType.KeyUp));

            Array.Clear(latestKeys);

            for (int k = 0; k < KeyCount; k++)
            {
                if (keys[k])
                    events.Add(new WindowInputEvent { Type = WindowInputEventType.KeyUp, Key = k });
            }

            CancelClicks();
        }

        /// <summary>
        /// Releases all keys and mouse buttons and ends all touches, for when the layout's owner loses track of the input altogether.
        /// </summary>
        public void ReleaseAllInput()
        {
            ReleaseAllKeys();

            if (latestButtons[(int)MouseButton.Left])
                AddButton(new WindowInputEvent { Type = WindowInputEventType.MouseUp, Button = MouseButton.Left, X = latestX, Y = latestY });

            // The others are lost, not released: the layout tells the elements that have them
            events.RemoveAll(e => (e.Button != MouseButton.Left) &&
                ((e.Type == WindowInputEventType.MouseDown) || (e.Type == WindowInputEventType.MouseUp)));

            for (int b = (int)MouseButton.Left + 1; b < MouseButtonCount; b++)
            {
                latestButtons[b] = false;
                mouseButtons[b] = false;
                lastMouseButtons[b] = false;
            }

            AddMove(latestX, latestY);

            ReleaseAllTouches();
        }

        // ---- for the layout ---------------------------------------------------------------

        /// <summary>Whether the key is down (for example a modifier held during a drag).</summary>
        public bool IsKeyDown(InputKey key)
        {
            return IsSet(keys, key);
        }

        /// <summary>Whether the key went down since the last update.</summary>
        public bool WasPressed(InputKey key)
        {
            return IsSet(keys, key) && !IsSet(lastKeys, key);
        }

        /// <summary>Whether the key went up since the last update.</summary>
        public bool WasReleased(InputKey key)
        {
            return !IsSet(keys, key) && IsSet(lastKeys, key);
        }

        static bool IsSet(bool[] keys, InputKey key)
        {
            int k = (int)key;

            return (k > 0) && (k < KeyCount) && keys[k];
        }

        /// <summary>
        /// Whether a mouse button is down, wherever the mouse is. Elements get the left one as touches, and the others in
        /// <see cref="UIElement.HandleSecondaryButton"/>.
        /// </summary>
        public bool IsMouseButtonDown(MouseButton button)
        {
            return mouseButtons[(int)button];
        }

        /// <summary>Whether the mouse button went down since the last update.</summary>
        public bool WasMousePressed(MouseButton button)
        {
            return mouseButtons[(int)button] && !lastMouseButtons[(int)button];
        }

        /// <summary>Whether the mouse button went up since the last update.</summary>
        public bool WasMouseReleased(MouseButton button)
        {
            return !mouseButtons[(int)button] && lastMouseButtons[(int)button];
        }

        /// <summary>
        /// This update's touches, in order: the mouse's left button as a touch (its TouchID is 0), and a touch screen's. The list is
        /// reused by the next update.
        /// </summary>
        public List<Touch> GetTouches()
        {
            return touches;
        }

        // Takes the events of one update. Doesn't allocate.
        void TakeEvents()
        {
            touches.Clear();

            keys.CopyTo(lastKeys, 0);
            mouseButtons.CopyTo(lastMouseButtons, 0);

            MouseWheelDelta = 0;

            tookKeyPress = false;
            tookMouseButton = false;

            // Released while the layout took no input (DropEvents)
            if (isMouseTouching && !mouseButtons[(int)MouseButton.Left])
                AddMouseTouch(ETouchState.Invalid);

            // The scale may have changed, or a finger was where the mouse is
            MousePosition = ToLayout(mouseX, mouseY);

            int taken = 0;

            while ((taken < events.Count) && TakeEvent(events[taken]))
                taken++;

            events.RemoveRange(0, taken);

            if (isMouseTouching && (touches.Count == 0))
                AddMouseTouch(ETouchState.Held);

            AddScreenTouches(touches);
        }

        // False: it has to wait for the next update
        bool TakeEvent(in WindowInputEvent e)
        {
            if ((e.Type == WindowInputEventType.KeyDown) || (e.Type == WindowInputEventType.KeyUp))
            {
                bool isPress = e.Type == WindowInputEventType.KeyDown;

                // Pressed and released again, a key released after another one's press (Ctrl after C), or a modifier that changed after
                // a click
                if ((keys[e.Key] != lastKeys[e.Key]) || (tookKeyPress && !isPress) || tookMouseButton)
                    return false;

                keys[e.Key] = isPress;
                tookKeyPress |= isPress;

                return true;
            }

            bool isMoved = (e.X != mouseX) || (e.Y != mouseY);
            bool isButton = (e.Type == WindowInputEventType.MouseDown) || (e.Type == WindowInputEventType.MouseUp);
            int b = (int)e.Button;

            // Moved on from where a button was pressed or released
            if (tookMouseButton && isMoved)
                return false;

            if (isButton && (mouseButtons[b] != lastMouseButtons[b]))
                return false;

            if (isMoved)
            {
                mouseX = e.X;
                mouseY = e.Y;
                MousePosition = ToLayout(mouseX, mouseY);

                if (isMouseTouching)
                    AddMouseTouch(ETouchState.Moved);
            }

            if (e.Type == WindowInputEventType.MouseWheel)
                MouseWheelDelta += e.WheelDelta;

            if (isButton)
            {
                bool isDown = e.Type == WindowInputEventType.MouseDown;

                mouseButtons[b] = isDown;
                tookMouseButton = true;

                if ((e.Button == MouseButton.Left) && (isDown != isMouseTouching))
                    AddMouseTouch(isDown ? ETouchState.Pressed : ETouchState.Released);
            }

            return true;
        }

        void AddMouseTouch(ETouchState state)
        {
            isMouseTouching = (state != ETouchState.Released) && (state != ETouchState.Invalid);

            touches.Add(new Touch { Position = MousePosition, TouchState = state });
        }

        Vector2 ToLayout(int x, int y)
        {
            return new Vector2(x, y) / layout.TotalScale;
        }

        /// <summary>
        /// An update in which the layout takes no input (<see cref="Layout.InputIsActive"/>): what happened since the last one is never
        /// seen, and nothing counts as pressed or released now. Which keys and buttons are down is still right afterwards.
        /// </summary>
        internal void DropEvents()
        {
            events.Clear();
            touches.Clear();
            repeating.Clear();

            latestKeys.CopyTo(keys, 0);
            latestKeys.CopyTo(lastKeys, 0);
            latestButtons.CopyTo(mouseButtons, 0);
            latestButtons.CopyTo(lastMouseButtons, 0);

            mouseX = latestX;
            mouseY = latestY;

            MouseWheelDelta = 0;
        }
    }
}
