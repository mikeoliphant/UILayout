using UILayout.Windowing;

namespace UILayout
{
    /// <summary>
    /// A mouse button as a named input, wherever the mouse is. For buttons that are commands, as the one that goes back: an app adds it to
    /// the same name as its keys.
    /// </summary>
    public class MouseButtonMapping : InputMappingBase
    {
        readonly MouseButton button;

        public MouseButtonMapping(MouseButton button)
        {
            this.button = button;
        }

        public override bool IsDown(InputManager inputManager)
        {
            return inputManager.IsMouseButtonDown(button);
        }

        public override bool WasPressed(InputManager inputManager)
        {
            return inputManager.WasMousePressed(button);
        }

        public override bool WasReleased(InputManager inputManager)
        {
            return inputManager.WasMouseReleased(button);
        }

        public override string ToString()
        {
            return "Mouse Button: " + button;
        }
    }
}
