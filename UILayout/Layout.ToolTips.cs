using System;
using System.Numerics;

namespace UILayout
{
    public partial class Layout
    {
        /// <summary>How long the mouse rests over an element before its tooltip shows (seconds).</summary>
        public float ToolTipDelay { get; set; } = 0.5f;

        // How far below the mouse a tooltip shows, clear of the pointer (layout units)
        const float ToolTipPointerHeight = 20;

        // The element the mouse is over whose tooltip shows, or will after the delay; null for none
        UIElement toolTipElement;
        float toolTipSeconds;

        // A press hides the tooltip until the mouse leaves the element
        bool toolTipSuppressed;

        // The tooltip: a popup-style frame with the text, drawn over everything but a drag (it takes no input). Made on
        // first use, and kept.
        Frame toolTipFrame;
        TextBlock toolTipText;
        bool toolTipShown;

        // Finds the tooltip under the mouse and shows it after the delay, or hides it: once per update, after the
        // elements under the mouse are found
        void UpdateToolTip()
        {
            string text = null;
            UIElement element = null;

            // The deepest element under the mouse that has one (none while dragging)
            if (!InDrag)
            {
                for (int i = mouseOverPath.Count - 1; i >= 0; i--)
                {
                    text = mouseOverPath[i].GetToolTip();

                    if (text != null)
                    {
                        element = mouseOverPath[i];

                        break;
                    }
                }
            }

            if (element != toolTipElement)
            {
                HideToolTip();

                toolTipElement = element;
                toolTipSeconds = 0;
                toolTipSuppressed = false;
            }

            if ((element == null) || toolTipSuppressed)
                return;

            if (toolTipShown)
            {
                // The text changed while it shows: shown again where it is now
                if (text != toolTipText.Text)
                    ShowToolTip(text);

                return;
            }

            toolTipSeconds += SecondsElapsed;

            if (toolTipSeconds >= ToolTipDelay)
                ShowToolTip(text);
        }

        // Shows the text below the mouse (above it, where it doesn't fit), kept inside the layout
        void ShowToolTip(string text)
        {
            HideToolTip();

            if (toolTipFrame == null)
            {
                toolTipText = new TextBlock("")
                {
                    TextFont = Theme.SmallFont
                };

                toolTipFrame = new Frame(toolTipText);
                toolTipFrame.SetPopupStyle();
            }

            // The theme's, as it is now
            toolTipText.TextFont = Theme.SmallFont;
            toolTipText.TextColor = Theme.Text;
            toolTipFrame.BorderColor = Theme.Border;

            toolTipText.Text = text;

            toolTipFrame.GetSize(out float width, out float height);

            Vector2 mouse = InputManager.MousePosition;

            float x = Math.Clamp(mouse.X, Bounds.Left, Math.Max(Bounds.Left, Bounds.Right - width));
            float y = mouse.Y + ToolTipPointerHeight;

            if ((y + height) > Bounds.Bottom)
                y = mouse.Y - height;

            y = Math.Max(Bounds.Top, y);

            toolTipFrame.SetBounds(new RectF(x, y, width, height), null);
            toolTipShown = true;

            AddDirtyRect(toolTipFrame.LayoutBounds);
        }

        void HideToolTip()
        {
            if (!toolTipShown)
                return;

            AddDirtyRect(toolTipFrame.LayoutBounds);

            toolTipShown = false;
        }

        // A press hides the tooltip, and it stays hidden until the mouse leaves the element
        void SuppressToolTip()
        {
            HideToolTip();

            toolTipSuppressed = true;
        }
    }
}
