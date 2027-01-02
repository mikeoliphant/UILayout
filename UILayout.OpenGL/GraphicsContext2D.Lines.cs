using System;
using System.Drawing;
using System.Numerics;

namespace UILayout
{
    // Lines, curves and text of any size, in the same batch and clip as the rest. Edges are soft because the shapes fade out over one
    // pixel, half of it inside and half outside, in the colors of their corners: it takes no multisampling and no shader of its own.
    public partial class GraphicsContext2D
    {
        // A sharper corner than this ends the line, with a cap, and starts another: its point would reach too far
        const float MinMiter = 0.3f;

        // How far a curve may be from its chords, in pixels
        const float CurveError = 0.15f;

        // The points of the line or curve being drawn, in pixels, and across the line at each, as long as its corner needs
        Vector2[] points = new Vector2[64];
        Vector2[] miters = new Vector2[64];

        // ---- lines and curves ---------------------------------------------------------------------------------------

        /// <summary>Draws connected lines, with round ends.</summary>
        /// <param name="closed">The last point is connected to the first.</param>
        /// <param name="crisp">If all lines are straight across or down, they go on whole pixels, and their width is made a whole
        /// number of them.</param>
        public void DrawPolyline(ReadOnlySpan<Vector2> line, float width, in UIColor color, bool closed = false, bool crisp = true)
        {
            EnsurePoints(line.Length);

            int count = 0;

            foreach (Vector2 point in line)
                AddPoint(point * Scale, ref count);

            if (closed && (count > 1) && (Vector2.DistanceSquared(points[count - 1], points[0]) < 0.0001f))
                count--;

            float pixelWidth = width * Scale;

            if (crisp && IsStraight(points.AsSpan(0, count), closed))
                SnapLines(points.AsSpan(0, count), ref pixelWidth);

            Stroke(count, pixelWidth, color, closed);
        }

        /// <summary>Draws a filled ellipse.</summary>
        public void DrawEllipse(in Vector2 center, in Vector2 radii, in UIColor color)
        {
            if ((radii.X <= 0) || (radii.Y <= 0))
                return;

            int count = CurvePoints(center, radii, 0, MathF.Tau, closed: true);

            Vector2 middle = center * Scale;
            Vector2 pixelRadii = radii * Scale;
            Vector2 inner = Vector2.Max(pixelRadii - new Vector2(0.5f), Vector2.Zero) / pixelRadii;
            Vector2 outer = (pixelRadii + new Vector2(0.5f)) / pixelRadii;

            UIColor native = color.NativeColor;

            for (int i = 0; i < count; i++)
            {
                Vector2 from = points[i] - middle;
                Vector2 to = points[(i + 1) % count] - middle;

                AddShape(middle, middle + (from * inner), middle + (to * inner), middle, native, native);
                AddShape(middle + (from * inner), middle + (to * inner), middle + (to * outer), middle + (from * outer), native,
                    UIColor.Transparent);
            }
        }

        /// <summary>Draws an ellipse's outline, its edge in the middle of the line.</summary>
        public void DrawEllipseOutline(in Vector2 center, in Vector2 radii, float width, in UIColor color)
        {
            int count = CurvePoints(center, radii, 0, MathF.Tau, closed: true);

            Stroke(count, width * Scale, color, closed: true);
        }

        /// <summary>Draws a line along part of a circle, with round ends.</summary>
        /// <param name="start">In radians, from the right and clockwise.</param>
        /// <param name="sweep">How far it goes, in radians. Negative: counterclockwise.</param>
        public void DrawArc(in Vector2 center, float radius, float start, float sweep, float width, in UIColor color)
        {
            int count = CurvePoints(center, new Vector2(radius), start, sweep, closed: false);

            Stroke(count, width * Scale, color, closed: false);
        }

        // ---- text ---------------------------------------------------------------------------------------------------

        /// <summary>Draws one line of text at any size, from its top left.</summary>
        /// <param name="size">The em, in layout units.</param>
        public void DrawText(ReadOnlySpan<char> text, ZoomFont font, float size, float x, float y, in UIColor color)
        {
            SpriteFont spriteFont = font.FontFor(size, out float fontScale).SpriteFont;
            UIImage image = spriteFont.FontImage;
            Texture texture = image.Texture;

            float pixelScale = fontScale * Scale / image.Density;

            // Glyphs drawn at their own size are only sharp on whole pixels
            Vector2 at = new Vector2(Snap(x), Snap(y));

            UIColor native = color.NativeColor;
            char before = '\0';

            foreach (char c in text)
            {
                SpriteFontGlyph glyph = spriteFont.GetGlyph(c);

                at.X += spriteFont.SpacingBetween(before, c) * pixelScale;

                Vector2 end = at + (new Vector2(glyph.Width, glyph.Height) * pixelScale);

                Vector2 textureAt = new Vector2((float)(image.XOffset + glyph.X) / texture.Width, (float)(image.YOffset + glyph.Y) / texture.Height);
                Vector2 textureEnd = new Vector2((float)(image.XOffset + glyph.X + glyph.Width) / texture.Width,
                    (float)(image.YOffset + glyph.Y + glyph.Height) / texture.Height);

                AddClipped(texture, [Corner(at, textureAt, native), Corner(new Vector2(end.X, at.Y), new Vector2(textureEnd.X, textureAt.Y), native),
                    Corner(end, textureEnd, native), Corner(new Vector2(at.X, end.Y), new Vector2(textureAt.X, textureEnd.Y), native)]);

                at.X = end.X;
                before = c;
            }
        }

        // ---- in pixels ----------------------------------------------------------------------------------------------

        void EnsurePoints(int count)
        {
            if (points.Length >= count)
                return;

            Array.Resize(ref points, Math.Max(count, points.Length * 2));
            Array.Resize(ref miters, points.Length);
        }

        // Adds a point, unless it's where the last one is: a line to it would have no direction
        void AddPoint(Vector2 point, ref int count)
        {
            if ((count == 0) || (Vector2.DistanceSquared(points[count - 1], point) > 0.0001f))
                points[count++] = point;
        }

        int CurvePoints(Vector2 center, Vector2 radii, float start, float sweep, bool closed)
        {
            float radius = Math.Max(Math.Max(radii.X, radii.Y) * Scale, 0.5f);

            // The angle at which a chord is that far from the curve
            float step = 2 * MathF.Acos(1 - (CurveError / radius));
            int count = Math.Clamp((int)MathF.Ceiling(MathF.Abs(sweep) / step), closed ? 8 : 2, 256);

            EnsurePoints(count + 1);

            int added = 0;

            for (int i = 0; i < (closed ? count : (count + 1)); i++)
            {
                (float sin, float cos) = MathF.SinCos(start + (sweep * i / count));

                AddPoint((center + (new Vector2(cos, sin) * radii)) * Scale, ref added);
            }

            return added;
        }

        // Draws a line through the first points
        void Stroke(int count, float width, UIColor color, bool closed)
        {
            if ((count == 0) || (width <= 0))
                return;

            // Thinner than a pixel, it's one pixel wide, and fainter
            if (width < 1)
            {
                color = color.MultiplyAlpha(width);
                width = 1;
            }

            UIColor native = color.NativeColor;

            float inner = (width - 1) / 2;
            float outer = (width + 1) / 2;

            if (count == 1)
            {
                AddCap(points[0], Vector2.UnitX, inner, outer, native);
                AddCap(points[0], -Vector2.UnitX, inner, outer, native);

                return;
            }

            closed &= count > 2;

            // Zero: an end, or too sharp a corner, so each line there ends by itself
            for (int i = 0; i < count; i++)
            {
                bool end = !closed && ((i == 0) || (i == count - 1));

                miters[i] = end ? Vector2.Zero : Miter(points[(i + count - 1) % count], points[i], points[(i + 1) % count]);
            }

            for (int i = 0; i < (closed ? count : (count - 1)); i++)
            {
                int next = (i + 1) % count;

                Vector2 from = points[i];
                Vector2 to = points[next];
                Vector2 direction = Vector2.Normalize(to - from);
                Vector2 across = new Vector2(-direction.Y, direction.X);

                Vector2 fromAcross = miters[i];
                Vector2 toAcross = miters[next];

                if (fromAcross == Vector2.Zero)
                {
                    fromAcross = across;

                    AddCap(from, -direction, inner, outer, native);
                }

                if (toAcross == Vector2.Zero)
                {
                    toAcross = across;

                    AddCap(to, direction, inner, outer, native);
                }

                AddShape(from - (fromAcross * outer), to - (toAcross * outer), to - (toAcross * inner), from - (fromAcross * inner),
                    UIColor.Transparent, native);

                if (inner > 0)
                {
                    AddShape(from - (fromAcross * inner), to - (toAcross * inner), to + (toAcross * inner), from + (fromAcross * inner),
                        native, native);
                }

                AddShape(from + (fromAcross * inner), to + (toAcross * inner), to + (toAcross * outer), from + (fromAcross * outer),
                    native, UIColor.Transparent);
            }
        }

        static Vector2 Miter(Vector2 before, Vector2 at, Vector2 after)
        {
            Vector2 first = Vector2.Normalize(at - before);
            Vector2 second = Vector2.Normalize(after - at);

            float length = 1 + Vector2.Dot(first, second);

            if (length < MinMiter)
                return Vector2.Zero;

            Vector2 sum = (first + second) / length;

            return new Vector2(-sum.Y, sum.X);
        }

        // Half a circle, at the end of a line
        void AddCap(Vector2 at, Vector2 direction, float inner, float outer, UIColor color)
        {
            int count = Math.Clamp((int)(outer * 2), 2, 16);

            float start = MathF.Atan2(direction.Y, direction.X) - (MathF.PI / 2);

            Vector2 from = Vector2.Zero;

            for (int i = 0; i <= count; i++)
            {
                (float sin, float cos) = MathF.SinCos(start + (MathF.PI * i / count));

                Vector2 to = new Vector2(cos, sin);

                if (i > 0)
                {
                    if (inner > 0)
                        AddShape(at, at + (from * inner), at + (to * inner), at, color, color);

                    AddShape(at + (from * inner), at + (to * inner), at + (to * outer), at + (from * outer), color, UIColor.Transparent);
                }

                from = to;
            }
        }

        // ---- the batch ----------------------------------------------------------------------------------------------

        // Four corners, around the shape: the first two in one color (premultiplied), the others in another
        void AddShape(Vector2 first, Vector2 second, Vector2 third, Vector2 fourth, UIColor color, UIColor otherColor)
        {
            UIImage whitePixel = WhitePixel;
            Texture texture = whitePixel.Texture;

            Vector2 texturePosition = new Vector2((whitePixel.XOffset + (whitePixel.Width * 0.5f)) / texture.Width,
                (whitePixel.YOffset + (whitePixel.Height * 0.5f)) / texture.Height);

            AddClipped(texture, [Corner(first, texturePosition, color), Corner(second, texturePosition, color),
                Corner(third, texturePosition, otherColor), Corner(fourth, texturePosition, otherColor)]);
        }

        static QuadVertex Corner(Vector2 position, Vector2 texturePosition, UIColor color)
        {
            return new QuadVertex { Position = new Vector3(position, 0), TexturePosition = texturePosition, Color = color };
        }

        // Adds a quad of any shape, cut to the clip: what's left looks just as it would have
        void AddClipped(Texture texture, ReadOnlySpan<QuadVertex> corners)
        {
            if (clips.Count > 0)
            {
                RectF clip = clips[clips.Count - 1];

                Vector3 clipMin = new Vector3(Snap(clip.X), Snap(clip.Y), 0);
                Vector3 clipMax = new Vector3(Snap(clip.Right), Snap(clip.Bottom), 0);

                Vector3 min = Vector3.Min(Vector3.Min(corners[0].Position, corners[1].Position), Vector3.Min(corners[2].Position, corners[3].Position));
                Vector3 max = Vector3.Max(Vector3.Max(corners[0].Position, corners[1].Position), Vector3.Max(corners[2].Position, corners[3].Position));

                if ((max.X <= clipMin.X) || (max.Y <= clipMin.Y) || (min.X >= clipMax.X) || (min.Y >= clipMax.Y))
                    return;

                if ((min.X < clipMin.X) || (min.Y < clipMin.Y) || (max.X > clipMax.X) || (max.Y > clipMax.Y))
                {
                    // As the two triangles it's drawn as: colors blend across each by itself
                    AddClippedTriangle(texture, corners[0], corners[1], corners[2], clipMin, clipMax);
                    AddClippedTriangle(texture, corners[0], corners[2], corners[3], clipMin, clipMax);

                    return;
                }
            }

            lastTexture = texture;

            corners.CopyTo(quads.AddQuad(texture));
        }

        void AddClippedTriangle(Texture texture, in QuadVertex first, in QuadVertex second, in QuadVertex third, Vector3 clipMin, Vector3 clipMax)
        {
            // Each of the four edges adds a corner at most
            Span<QuadVertex> shape = stackalloc QuadVertex[8];
            Span<QuadVertex> cut = stackalloc QuadVertex[8];

            shape[0] = first;
            shape[1] = second;
            shape[2] = third;

            int count = CutEdge(shape.Slice(0, 3), cut, Vector3.UnitX, clipMin.X);
            count = CutEdge(cut.Slice(0, count), shape, -Vector3.UnitX, -clipMax.X);
            count = CutEdge(shape.Slice(0, count), cut, Vector3.UnitY, clipMin.Y);
            count = CutEdge(cut.Slice(0, count), shape, -Vector3.UnitY, -clipMax.Y);

            if (count < 3)
                return;

            lastTexture = texture;

            // Quads from the first corner. The last can be a triangle, with a corner twice
            for (int i = 1; i < count - 1; i += 2)
            {
                Span<QuadVertex> vertices = quads.AddQuad(texture);

                vertices[0] = shape[0];
                vertices[1] = shape[i];
                vertices[2] = shape[i + 1];
                vertices[3] = shape[Math.Min(i + 2, count - 1)];
            }
        }

        // Keeps what's at least that far in a direction
        static int CutEdge(ReadOnlySpan<QuadVertex> shape, Span<QuadVertex> cut, Vector3 direction, float least)
        {
            int count = 0;

            for (int i = 0; i < shape.Length; i++)
            {
                QuadVertex from = shape[i];
                QuadVertex to = shape[(i + 1) % shape.Length];

                float fromInside = Vector3.Dot(from.Position, direction) - least;
                float toInside = Vector3.Dot(to.Position, direction) - least;

                if (fromInside >= 0)
                    cut[count++] = from;

                if ((fromInside >= 0) != (toInside >= 0))
                {
                    float share = fromInside / (fromInside - toInside);

                    cut[count++] = new QuadVertex
                    {
                        Position = Vector3.Lerp(from.Position, to.Position, share),
                        TexturePosition = Vector2.Lerp(from.TexturePosition, to.TexturePosition, share),
                        Color = UIColor.Lerp(from.Color, to.Color, share)
                    };
                }
            }

            return count;
        }
    }
}
