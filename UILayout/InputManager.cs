using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;

namespace UILayout
{
    public interface IInputMapping
    {
        bool DoRepeat { get; set; }
        float RepeatDelay { get; set; }

        /// <summary>
        /// Moves the repeat on by the seconds, and returns whether the input repeats now. The <see cref="InputManager"/> calls it
        /// once in each update.
        /// </summary>
        bool CheckRepeat(InputManager inputManager, float secondsElapsed);

        bool IsDown(InputManager inputManager);
        bool WasPressed(InputManager inputManager);
        bool WasReleased(InputManager inputManager);
    }

    public class InputMappingBase : IInputMapping
    {
        public bool DoRepeat { get; set; }
        public float InitialDelay { get; set; }
        public float RepeatDelay { get; set; }

        bool inInitialRepeat = true;
        float secondsSinceRepeat { get; set; }

        // Repeats as the OS repeats typed text with its default keyboard settings (Windows: half a second, then about 30
        // a second), so keys (Backspace, the arrows) keep pace with typing
        public InputMappingBase()
        {
            DoRepeat = false;
            InitialDelay = 0.5f;
            RepeatDelay = 1.0f / 30;
        }

        public virtual bool IsDown(InputManager inputManager)
        {
            return false;
        }

        public virtual bool WasPressed(InputManager inputManager)
        {
            return false;
        }

        public virtual bool WasReleased(InputManager inputManager)
        {
            return false;
        }

        public bool CheckRepeat(InputManager inputManager, float secondsElapsed)
        {
            if (!DoRepeat)
                return false;

            if (!IsDown(inputManager))
            {
                secondsSinceRepeat = 0;
                inInitialRepeat = true;

                return false;
            }

            secondsSinceRepeat += secondsElapsed;

            if (inInitialRepeat)
            {
                if (secondsSinceRepeat > InitialDelay)
                {
                    secondsSinceRepeat -= InitialDelay;

                    inInitialRepeat = false;

                    return true;
                }
            }
            else
            {
                if (secondsSinceRepeat > RepeatDelay)
                {
                    secondsSinceRepeat -= RepeatDelay;

                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>The mouse's buttons, with the same numbers as UILayout.Windowing's MouseButton.</summary>
    public enum EMouseButton
    {
        Left,
        Right,
        Middle
    }

    public partial class InputManager
    {
        Dictionary<string, List<IInputMapping>> inputMappings = new Dictionary<string, List<IInputMapping>>();

        // Every mapping once, whatever names it has, and the ones that repeat in this update
        List<IInputMapping> allMappings = new List<IInputMapping>();
        HashSet<IInputMapping> repeating = new HashSet<IInputMapping>();

        public int MouseWheelDelta { get; private set; }
        public Vector2 MousePosition { get; private set; }

        /// <summary>How many buttons <see cref="EMouseButton"/> has.</summary>
        public const int MouseButtonCount = 3;

        // By EMouseButton, as of the last update
        readonly bool[] mouseButtonsDown = new bool[MouseButtonCount];

        /// <summary>
        /// Whether a mouse button is down, for example to scroll by dragging with the middle one: only the left one makes touches.
        /// </summary>
        public bool IsMouseButtonDown(EMouseButton button)
        {
            return mouseButtonsDown[(int)button];
        }

        public void AddMapping(string name, IInputMapping mapping)
        {
            if (!inputMappings.ContainsKey(name))
            {
                inputMappings[name] = new List<IInputMapping>();
            }

            inputMappings[name].Add(mapping);

            if (!allMappings.Contains(mapping))
                allMappings.Add(mapping);
        }

        public void AddMappingAlias(string alias, string existingName)
        {
            if (inputMappings.ContainsKey(existingName))
            {
                inputMappings[alias] = inputMappings[existingName];
            }
        }

        public bool MappingExists(string name)
        {
            return inputMappings.ContainsKey(name);
        }

        static readonly IReadOnlyList<IInputMapping> noMappings = new IInputMapping[0];

        /// <summary>
        /// The named input's mappings, in the order they were added (empty for an unknown name). For example a game shows
        /// the image of the gamepad button an input is on.
        /// </summary>
        public IReadOnlyList<IInputMapping> GetMappings(string name)
        {
            return inputMappings.TryGetValue(name, out List<IInputMapping> mappings) ? mappings : noMappings;
        }

        /// <summary>
        /// Whether any key mapping that claims its keys (<see cref="KeyMapping.ClaimsKeys"/>) reads the key. For
        /// example a plugin editor tells its host which keys it uses (the others can stay host shortcuts). Does not
        /// allocate.
        /// </summary>
        public bool IsKeyMapped(InputKey key)
        {
            foreach (List<IInputMapping> mappings in inputMappings.Values)
            {
                foreach (IInputMapping mapping in mappings)
                {
                    if ((mapping is KeyMapping keyMapping) && keyMapping.ClaimsKeys && keyMapping.UsesKey(key))
                        return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Whether the layout takes the key, or leaves it to the system. A remote's select key and Android's Back are only taken if
        /// they're mapped (<see cref="IsKeyMapped"/>): Back leaves the app, and an app can have a use of its own for the other.
        /// </summary>
        public bool TakesKey(InputKey key)
        {
            return ((key != InputKey.Select) && (key != InputKey.BrowserBack)) || IsKeyMapped(key);
        }

        public void SwapMappings(string name1, string name2)
        {
            List<IInputMapping> tmp = inputMappings[name1];
            inputMappings[name1] = inputMappings[name2];
            inputMappings[name2] = tmp;
        }

        public bool IsDown(string name)
        {
            if (inputMappings.ContainsKey(name))
            {
                foreach (IInputMapping mapping in inputMappings[name])
                {
                    if (mapping.IsDown(this))
                        return true;
                }
            }

            return false;
        }

        public bool WasPressed(string name)
        {
            if (inputMappings.ContainsKey(name))
            {
                foreach (IInputMapping mapping in inputMappings[name])
                {
                    if (mapping.WasPressed(this) || repeating.Contains(mapping))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        public bool WasReleased(string name)
        {
            if (inputMappings.ContainsKey(name))
            {
                foreach (IInputMapping mapping in inputMappings[name])
                {
                    if (mapping.WasReleased(this))
                        return true;
                }
            }

            return false;
        }

        Dictionary<object, string> clickRequests = new Dictionary<object, string>();

        public bool WasClicked(string name, object sender)
        {
            if (sender != null)
            {
                if (WasPressed(name))
                {
                    clickRequests[sender] = name;
                }
                else if (!clickRequests.ContainsKey(sender))
                {
                    return false;
                }
            }

            if (inputMappings.ContainsKey(name))
            {
                foreach (IInputMapping mapping in inputMappings[name])
                {
                    if (mapping.WasReleased(this) || repeating.Contains(mapping))
                    {
                        if (sender != null)
                        {
                            clickRequests.Remove(sender);
                        }

                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>
        /// What is pressed now won't click when it's released. The hosts call it when they release all keys: losing the keyboard
        /// focus isn't a click.
        /// </summary>
        public void CancelClicks()
        {
            clickRequests.Clear();
        }

        // A touch screen's events since the last update, and the fingers that were down then
        readonly List<Touch> touchEvents = new List<Touch>();
        readonly List<Touch> touchesDown = new List<Touch>();

        /// <summary>
        /// A finger on a touch screen went down, moved or came up (Invalid: the system took the touch away). The host calls this from
        /// its events, and the layout gets them in its next update. The mouse's touches don't come through here.
        /// </summary>
        /// <param name="id">Which finger, the same from down to up. Not 0, the mouse's.</param>
        /// <param name="state">Pressed, Moved, Released or Invalid. Held is worked out here.</param>
        /// <param name="position">Where it is, in layout units.</param>
        public void TouchInput(int id, ETouchState state, in Vector2 position)
        {
            Touch touch = new Touch { TouchID = id, TouchState = state, Position = position };

            // Several moves between two updates are one
            if (state == ETouchState.Moved)
            {
                int last = touchEvents.FindLastIndex(e => e.TouchID == id);

                if ((last >= 0) && (touchEvents[last].TouchState == ETouchState.Moved))
                {
                    touchEvents[last] = touch;

                    return;
                }
            }

            touchEvents.Add(touch);
        }

        /// <summary>
        /// Ends all touches, for when the host loses track of them (its window goes away). They end as Invalid, so they aren't taps.
        /// </summary>
        public void ReleaseAllTouches()
        {
            // Of their events only the end is left
            touchEvents.Clear();

            foreach (Touch down in touchesDown)
                touchEvents.Add(down with { TouchState = ETouchState.Invalid });
        }

        /// <summary>
        /// Adds this update's touches of a touch screen, one for each finger, to the mouse's. A finger's further events wait for the
        /// next updates, so a quick tap's press is seen before its release. One that is down and did nothing is Held. While a finger is
        /// down and the mouse isn't, the first one is where the mouse is.
        /// </summary>
        void AddScreenTouches(List<Touch> touches)
        {
            int first = touches.Count;

            for (int i = 0; i < touchEvents.Count;)
            {
                Touch touch = touchEvents[i];

                if (IndexOfTouch(touches, first, touch.TouchID) >= 0)
                {
                    i++;

                    continue;
                }

                touches.Add(touch);
                touchEvents.RemoveAt(i);
            }

            foreach (Touch down in touchesDown)
            {
                if (IndexOfTouch(touches, first, down.TouchID) < 0)
                    touches.Add(down with { TouchState = ETouchState.Held });
            }

            touchesDown.Clear();

            for (int i = first; i < touches.Count; i++)
            {
                if (IsTouchDown(touches[i]))
                    touchesDown.Add(touches[i]);
            }

            if ((first == 0) && (touches.Count > 0) && IsTouchDown(touches[0]))
                MousePosition = touches[0].Position;
        }

        static bool IsTouchDown(in Touch touch)
        {
            return (touch.TouchState != ETouchState.Released) && (touch.TouchState != ETouchState.Invalid);
        }

        static int IndexOfTouch(List<Touch> touches, int start, int id)
        {
            for (int i = start; i < touches.Count; i++)
            {
                if (touches[i].TouchID == id)
                    return i;
            }

            return -1;
        }

        public void UpdateUserInterface(Layout userInterface)
        {
            foreach (Touch touch in GetTouches())
            {
                userInterface.HandleTouch(touch);
            }
        }

        public void Update(float secondsElapsed)
        {
            PlatformUpdate(secondsElapsed);

            // Here, not as inputs are read: they repeat at the same rate however many elements read them, or none
            repeating.Clear();

            foreach (IInputMapping mapping in allMappings)
            {
                if (mapping.CheckRepeat(this, secondsElapsed))
                    repeating.Add(mapping);
            }
        }
    }
}
