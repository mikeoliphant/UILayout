using System;
using System.Collections.Generic;
using System.Numerics;

namespace UILayout.Test
{
    /// <summary>
    /// GraphicsContext2D's lines and curves, and text of any size, to zoom (the mouse wheel, two fingers) and pan (drag).
    /// </summary>
    public class LinesTest : ZoomElement
    {
        const int TextSize = 16;

        readonly ZoomFont font;

        public LinesTest()
            : base(0.25f, 0.5f, 0.75f, 1, 1.5f, 2, 3, 4, 8)
        {
            font = new ZoomFont(FindFonts());

            // A ZoomElement asks for no room of its own
            DesiredHeight = 144;

            Center = new Vector2(218, 30);
        }

        // Bitmap fonts: the sizes that OpenGLTest's project has, one for each zoom but the largest, so the text is sharp at all of them. Skia
        // has none, and needs only a typeface.
        static IEnumerable<(float Size, UIFont Font)> FindFonts()
        {
            bool found = false;

            foreach (int size in new[] { 4, 8, 12, 16, 24, 32, 48, 64 })
            {
                if (Layout.Current.TryGetFont("Zoom" + size, out UIFont font))
                {
                    found = true;

                    yield return (size, font);
                }
            }

            if (!found)
                yield return (14 * 96 / 72f, Layout.Current.Theme.Font);
        }

        protected override void DrawContents()
        {
            base.DrawContents();

            GraphicsContext2D graphics = Layout.Current.GraphicsContext;
            UIColor color = Layout.Current.Theme.Text;

            // Lines of every slope, in two widths
            for (int i = 0; i < 12; i++)
            {
                (float sin, float cos) = MathF.SinCos(MathF.PI * i / 6);

                Vector2 direction = new Vector2(cos, sin);

                graphics.DrawLine(ToScreen(new Vector2(30, 30) + (direction * 8)), ToScreen(new Vector2(30, 30) + (direction * 28)),
                    ((i % 2) + 1) * Zoom, color);
            }

            // Corners, blunt and sharp, and a closed line
            graphics.DrawPolyline([ToScreen(new Vector2(66, 50)), ToScreen(new Vector2(76, 10)), ToScreen(new Vector2(84, 50)),
                ToScreen(new Vector2(106, 50)), ToScreen(new Vector2(106, 10))], 3 * Zoom, color);
            graphics.DrawPolyline([ToScreen(new Vector2(116, 50)), ToScreen(new Vector2(136, 10)), ToScreen(new Vector2(156, 50))], 3 * Zoom,
                color, closed: true);

            // Curves, the filled one see-through
            graphics.DrawEllipse(ToScreen(new Vector2(193, 30)), new Vector2(25, 15) * Zoom, UIColor.Orange.MultiplyAlpha(0.5f));
            graphics.DrawEllipseOutline(ToScreen(new Vector2(193, 30)), new Vector2(25, 15) * Zoom, Zoom, color);
            graphics.DrawArc(ToScreen(new Vector2(245, 30)), 15 * Zoom, 0, MathF.PI * 1.5f, 2 * Zoom, color);
            graphics.DrawArc(ToScreen(new Vector2(245, 30)), 10 * Zoom, 0, -MathF.PI / 2, 2 * Zoom, UIColor.Orange);

            Vector2 box = ToScreen(new Vector2(272, 15));

            graphics.DrawRectangleOutline(new RectF(box.X, box.Y, 50 * Zoom, 30 * Zoom), 1, color);
            graphics.DrawDashedLine(box, ToScreen(new Vector2(322, 45)), 1, color, 4, 3);

            // Text, with the box it's measured to have
            const string text = "Zoomed text";
            float size = TextSize * Zoom;
            Vector2 at = ToScreen(new Vector2(334, 20));

            font.MeasureString(text, size, out float width, out float height);

            graphics.DrawRectangleOutline(new RectF(at.X, at.Y, width, height), 1, UIColor.Orange);
            graphics.DrawText(text, font, size, at.X, at.Y, color);
        }
    }
}
