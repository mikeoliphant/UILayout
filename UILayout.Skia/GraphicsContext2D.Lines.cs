using System;
using System.Numerics;
using SkiaSharp;

namespace UILayout
{
    // Lines, curves and text of any size: Skia's own, set up to look as the OpenGL backend draws them
    public partial class GraphicsContext2D
    {
        SKPaint fillPaint = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Fill,
        };

        // Sharper corners than the miter allows are cut off
        SKPaint linePaint = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeCap = SKStrokeCap.Round,
            StrokeJoin = SKStrokeJoin.Miter,
            StrokeMiter = 2.6f,
        };

        Vector2[] points = new Vector2[64];

        SKPaint LinePaint(float width, in UIColor color)
        {
            linePaint.StrokeWidth = width;
            linePaint.Color = color.NativeColor;

            return linePaint;
        }

        /// <summary>Draws connected lines, with round ends.</summary>
        /// <param name="closed">The last point is connected to the first.</param>
        /// <param name="crisp">If all lines are straight across or down, they go on whole pixels, and their width is made a whole
        /// number of them.</param>
        public void DrawPolyline(ReadOnlySpan<Vector2> line, float width, in UIColor color, bool closed = false, bool crisp = true)
        {
            // Skia draws a line of no width one pixel wide
            if (line.IsEmpty || (width <= 0))
                return;

            if (points.Length < line.Length)
                Array.Resize(ref points, Math.Max(line.Length, points.Length * 2));

            Span<Vector2> places = points.AsSpan(0, line.Length);

            line.CopyTo(places);

            SKMatrix matrix = Canvas.TotalMatrix;

            if (crisp && (matrix.ScaleX > 0) && (matrix.ScaleY > 0) && IsStraight(line, closed))
            {
                Vector2 scale = new Vector2(matrix.ScaleX, matrix.ScaleY);
                Vector2 translation = new Vector2(matrix.TransX, matrix.TransY);

                for (int i = 0; i < places.Length; i++)
                    places[i] = (places[i] * scale) + translation;

                width *= scale.X;

                SnapLines(places, ref width);

                width /= scale.X;

                for (int i = 0; i < places.Length; i++)
                    places[i] = (places[i] - translation) / scale;
            }

            using SKPathBuilder builder = new SKPathBuilder();

            builder.MoveTo(places[0].X, places[0].Y);

            // (A single point is a dot: a line to itself)
            for (int i = Math.Min(1, places.Length - 1); i < places.Length; i++)
                builder.LineTo(places[i].X, places[i].Y);

            if (closed)
                builder.Close();

            using SKPath path = builder.Detach();

            Canvas.DrawPath(path, LinePaint(width, color));
        }

        /// <summary>Draws a filled ellipse.</summary>
        public void DrawEllipse(in Vector2 center, in Vector2 radii, in UIColor color)
        {
            fillPaint.Color = color.NativeColor;

            Canvas.DrawOval(center.X, center.Y, radii.X, radii.Y, fillPaint);
        }

        /// <summary>Draws an ellipse's outline, its edge in the middle of the line.</summary>
        public void DrawEllipseOutline(in Vector2 center, in Vector2 radii, float width, in UIColor color)
        {
            if (width <= 0)
                return;

            Canvas.DrawOval(center.X, center.Y, radii.X, radii.Y, LinePaint(width, color));
        }

        /// <summary>Draws a line along part of a circle, with round ends.</summary>
        /// <param name="start">In radians, from the right and clockwise.</param>
        /// <param name="sweep">How far it goes, in radians. Negative: counterclockwise.</param>
        public void DrawArc(in Vector2 center, float radius, float start, float sweep, float width, in UIColor color)
        {
            if (width <= 0)
                return;

            SKRect circle = new SKRect(center.X - radius, center.Y - radius, center.X + radius, center.Y + radius);

            Canvas.DrawArc(circle, float.RadiansToDegrees(start), float.RadiansToDegrees(sweep), false, LinePaint(width, color));
        }

        /// <summary>Draws one line of text at any size, from its top left.</summary>
        /// <param name="size">The em, in layout units.</param>
        public void DrawText(ReadOnlySpan<char> text, ZoomFont font, float size, float x, float y, in UIColor color)
        {
            if (text.IsEmpty)
                return;

            SKFont nativeFont = font.NativeFont(size);

            nativeFont.GetFontMetrics(out SKFontMetrics metrics);

            using SKTextBlob blob = SKTextBlob.Create(text, nativeFont);

            if (blob == null)
                return;

            SKMatrix matrix = Canvas.TotalMatrix;

            textPaint.Color = color.NativeColor;

            // The baseline on a whole pixel
            Canvas.DrawText(blob, x, Snap(y - metrics.Ascent, matrix.ScaleY, matrix.TransY), textPaint);
        }
    }
}
