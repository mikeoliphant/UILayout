using System.Drawing;
using System.Numerics;

namespace UILayout
{
    public partial class ImageElement : UIElement
    {
        public UIImage Image { get; set; }

        UIColor color = UIColor.White;

        /// <summary>The color the image is tinted with (white: as it is). A changed color is redrawn.</summary>
        public UIColor Color
        {
            get { return color; }

            set
            {
                if (color == value)
                    return;

                color = value;

                InvalidateVisual();
            }
        }

        public Rectangle? SourceRectangle { get; set; } = null;

        public ImageElement(string imageName)
            : this(Layout.Current.GetImage(imageName))
        {
        }

        public ImageElement(UIImage image)
        {
            Image = image;
        }

        protected override void GetContentSize(out float width, out float height)
        {
            width = 0;
            height = 0;

            if (Image != null)
            {
                if (SourceRectangle.HasValue)
                {
                    width = SourceRectangle.Value.Width / Image.Density;
                    height = SourceRectangle.Value.Height / Image.Density;
                }
                else
                {
                    width = Image.LogicalWidth;
                    height = Image.LogicalHeight;
                }
            }
        }

        protected override void DrawContents()
        {
            base.DrawContents();

            if (SourceRectangle.HasValue)
            {
                Layout.Current.GraphicsContext.DrawImage(Image, SourceRectangle.Value, new RectF(ContentBounds.X, ContentBounds.Y, ContentBounds.Width, ContentBounds.Height), Color);
            }
            else
            {
                Layout.Current.GraphicsContext.DrawImage(Image, new Rectangle(0, 0, Image.Width, Image.Height), new RectF(ContentBounds.X, ContentBounds.Y, ContentBounds.Width, ContentBounds.Height), Color);
            }
        }
    }

    public partial class RotatingImageElement : UIElement
    {
        public UIImage Image { get; set; }

        UIColor color = UIColor.White;

        /// <summary>The color the image is tinted with (white: as it is). A changed color is redrawn.</summary>
        public UIColor Color
        {
            get { return color; }

            set
            {
                if (color == value)
                    return;

                color = value;

                InvalidateVisual();
            }
        }

        public float Rotation { get; set; } = 0;

        public RotatingImageElement(string imageName)
            : this(Layout.Current.GetImage(imageName))
        {
        }

        public RotatingImageElement(UIImage image)
        {
            Image = image;
        }

        protected override void GetContentSize(out float width, out float height)
        {
            width = 0;
            height = 0;

            if (Image != null)
            {
                width = Image.LogicalWidth;
                height = Image.LogicalHeight;
            }
        }

        protected override void DrawContents()
        {
            base.DrawContents();

            Layout.Current.GraphicsContext.DrawImage(Image, ContentBounds.CenterX, ContentBounds.CenterY, Color, Rotation, new Vector2(Image.Width / 2.0f, Image.Height / 2.0f), 1.0f);
        }
    }

    public partial class NinePatchWrapper : UIElementWrapper
    {
        UIImage image;
        bool paddingSet;

        /// <summary>
        /// The nine-patch image. Setting it makes <see cref="Padding"/> its corners again (set padding after it).
        /// </summary>
        public UIImage Image
        {
            get => image;

            set
            {
                image = value;
                paddingSet = false;

                UpdateNintePatch();
            }
        }

        /// <summary>
        /// The room inside: the image's corners (<see cref="CornerPadding"/>, at the density in use, so it follows a
        /// change of scale) until set.
        /// </summary>
        public override LayoutPadding Padding
        {
            get => paddingSet ? base.Padding : CornerPadding(image);

            set
            {
                base.Padding = value;
                paddingSet = true;
            }
        }

        /// <summary>A nine-patch image's corners in layout units: (size / 2) - 1 pixels at its density.</summary>
        public static LayoutPadding CornerPadding(UIImage image)
        {
            if (image == null)
                return new LayoutPadding(0);

            return new LayoutPadding(((image.Width / 2) - 1) / image.Density, ((image.Height / 2) - 1) / image.Density);
        }

        public bool DrawCenter { get; set; } = true;

        UIColor color = UIColor.White;

        /// <summary>The color the image is tinted with (white: as it is). A changed color is redrawn.</summary>
        public UIColor Color
        {
            get { return color; }

            set
            {
                if (color == value)
                    return;

                color = value;

                InvalidateVisual();
            }
        }

        int[] imageWidths = new int[3];
        int[] imageHeights = new int[3];

        // The pieces' edges across and down, in layout units: the start, the end of the first corner, the start of the
        // last corner, the end
        float[] destXs = new float[4];
        float[] destYs = new float[4];

        public NinePatchWrapper()
        {

        }

        public NinePatchWrapper(UIImage ninePatchImage)
            : this()
        {
            this.Image = ninePatchImage;
        }

        public override void UpdateContentLayout()
        {
            base.UpdateContentLayout();

            UpdateNintePatch();
        }

        void UpdateNintePatch()
        {
            if (Image != null)
            {
                imageWidths[0] = imageWidths[2] = (image.Width / 2) - 1;
                imageWidths[1] = 2;

                imageHeights[0] = imageHeights[2] = (image.Height / 2) - 1;
                imageHeights[1] = 2;

                // Corners at the image's density; the middle takes the rest. Not rounded here: the graphics context
                // rounds each edge to device pixels, so pieces sharing an edge meet, and the far edge stays where the
                // bounds put it (a nine-patch aligned to its bottom or right doesn't move as its size changes).
                float cornerWidth = imageWidths[0] / image.Density;
                float cornerHeight = imageHeights[0] / image.Density;

                destXs[0] = layoutBounds.X;
                destXs[1] = layoutBounds.X + cornerWidth;
                destXs[2] = layoutBounds.Right - cornerWidth;
                destXs[3] = layoutBounds.Right;

                destYs[0] = layoutBounds.Y;
                destYs[1] = layoutBounds.Y + cornerHeight;
                destYs[2] = layoutBounds.Bottom - cornerHeight;
                destYs[3] = layoutBounds.Bottom;
            }
        }

        protected override void DrawContents()
        {
            if (Image != null)
            {
                int srcOffsetY = 0;

                for (int y = 0; y < 3; y++)
                {
                    int srcOffsetX = 0;

                    for (int x = 0; x < 3; x++)
                    {
                        // The graphics context puts each edge on a whole device pixel (at a fractional position, as a
                        // centered popup's, a filtering backend would otherwise spread the edges over two pixels)
                        if (DrawCenter || (x != 1) || (y != 1))
                        {
                            RectF destination = new RectF(destXs[x], destYs[y], destXs[x + 1] - destXs[x], destYs[y + 1] - destYs[y]);

                            Layout.Current.GraphicsContext.DrawImage(Image, new System.Drawing.Rectangle(srcOffsetX, srcOffsetY, imageWidths[x], imageHeights[y]), destination, Color);
                        }

                        srcOffsetX += imageWidths[x];
                    }

                    srcOffsetY += imageHeights[y];
                }
            }

            base.DrawContents();
        }
    }
}