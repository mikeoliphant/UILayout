using System;
using System.Numerics;

namespace UILayout
{
    // Lines and curves: what's the same in every backend. Each has its own DrawPolyline, DrawEllipse, DrawEllipseOutline, DrawArc and
    // DrawText with a ZoomFont.
    public partial class GraphicsContext2D
    {
        /// <summary>Draws a line, with round ends.</summary>
        /// <param name="crisp">A line straight across or down goes on whole pixels, and its width is made a whole number of them, so
        /// it's sharp.</param>
        public void DrawLine(in Vector2 from, in Vector2 to, float width, in UIColor color, bool crisp = true)
        {
            DrawPolyline([from, to], width, color, crisp: crisp);
        }

        /// <summary>Draws a line of dashes (all with round ends, so dashes of no length are dots).</summary>
        public void DrawDashedLine(in Vector2 from, in Vector2 to, float width, in UIColor color, float dash, float gap)
        {
            float length = Vector2.Distance(from, to);

            if ((length == 0) || ((dash + gap) <= 0))
                return;

            Vector2 direction = (to - from) / length;

            for (float at = 0; at < length; at += dash + gap)
                DrawLine(from + (direction * at), from + (direction * Math.Min(at + dash, length)), width, color);
        }

        /// <summary>Draws a rectangle's outline, its edges in the middle of the line.</summary>
        public void DrawRectangleOutline(in RectF rectangle, float width, in UIColor color)
        {
            DrawPolyline([new Vector2(rectangle.X, rectangle.Y), new Vector2(rectangle.Right, rectangle.Y),
                new Vector2(rectangle.Right, rectangle.Bottom), new Vector2(rectangle.X, rectangle.Bottom)], width, color, closed: true);
        }

        // Whether connected lines all go straight across or down
        static bool IsStraight(ReadOnlySpan<Vector2> points, bool closed)
        {
            for (int i = closed ? 0 : 1; i < points.Length; i++)
            {
                Vector2 step = points[i] - points[(i + points.Length - 1) % points.Length];

                if ((MathF.Abs(step.X) > 0.01f) && (MathF.Abs(step.Y) > 0.01f))
                    return false;
            }

            return true;
        }

        // Moves straight lines to whole pixels (all in device pixels). The middle of one of odd width is in the middle of a pixel.
        static void SnapLines(Span<Vector2> points, ref float width)
        {
            width = Math.Max(1, MathF.Round(width));

            Vector2 middle = new Vector2(((width % 2) == 1) ? 0.5f : 0);

            for (int i = 0; i < points.Length; i++)
            {
                Vector2 pixel = points[i] - middle + new Vector2(0.5f);

                points[i] = new Vector2(MathF.Floor(pixel.X), MathF.Floor(pixel.Y)) + middle;
            }
        }
    }
}
