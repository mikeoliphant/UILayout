using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using UILayout;

namespace ImageSheetProcessor
{
    /// <summary>An image to pack: its name in the manifest and its pixels.</summary>
    public class SheetImage
    {
        public string Name { get; set; }
        public ProcImage Image { get; set; }
    }

    /// <summary>
    /// Packs images into sheets (as few as fit in <see cref="MaxSheetSize"/>, each shrunk to fit), writes them as PNGs
    /// and returns their manifest entries. Every sheet starts with a white pixel; font definitions go on the first.
    /// </summary>
    public class SheetPacker
    {
        public int MaxSheetSize { get; set; } = 1024;
        public int GutterSize { get; set; } = 1;

        const string WhitePixelName = ImageManifest.WhitePixelName;

        // At least one pixel of white around the white pixel, so a stretched draw of it with linear sampling stays white.
        int WhitePixelGutter => Math.Max(GutterSize, 1);

        /// <summary>
        /// Packs the images (in the order given, then sorted largest first) into sheets named sheetName0, sheetName1,
        /// ... in destPath.
        /// </summary>
        public List<ImageManifestSheet> Pack(string sheetName, IList<SheetImage> sheetImages,
            IEnumerable<SpriteFontDefinition> fonts, float density, string destPath)
        {
            List<ImageManifestSheet> sheets = new List<ImageManifestSheet>();

            // Each sheet has its own white pixel, so one an app added itself isn't needed
            List<SheetImage> images = new List<SheetImage>(sheetImages);

            if (images.RemoveAll(image => image.Name == WhitePixelName) > 0)
            {
                Console.WriteLine("Warning: " + sheetName + ": \"" + WhitePixelName + "\" is added to every sheet; " +
                    "don't add it yourself");
            }

            images.Sort(delegate (SheetImage s1, SheetImage s2)
            {
                return Math.Max(s2.Image.ImageHeight, s2.Image.ImageWidth).
                    CompareTo(Math.Max(s1.Image.ImageHeight, s1.Image.ImageWidth));
            });

            int sheetNum = 0;

            MaxRectsBinPack binPack = new MaxRectsBinPack(MaxSheetSize, MaxSheetSize, false);
            ProcImage outBitmap = new (MaxSheetSize, MaxSheetSize);
            ImageManifestSheet imageSheet = NewSheet(density);

            imageSheet.Fonts.AddRange(fonts);

            AddWhitePixel(binPack, outBitmap, imageSheet);

            do
            {
                SheetImage sheetImage = null;
                Rectangle outRect = Rectangle.Empty;

                int pos = 0;

                // (No images left only in a group of just the white pixel: the sheet holds it alone.)
                while (pos < images.Count)
                {
                    sheetImage = images[pos];

                    outRect = binPack.Insert(sheetImage.Image.ImageWidth + (GutterSize * 2),
                        sheetImage.Image.ImageHeight + (GutterSize * 2), MaxRectsBinPack.FreeRectChoiceHeuristic.RectContactPointRule);

                    if (outRect.Height > 0)
                        break;

                    pos++;
                }

                if (outRect.Height > 0)
                {
                    DrawImageWithGutter(sheetImage.Image, outBitmap, outRect);

                    outRect.X += GutterSize;
                    outRect.Y += GutterSize;
                    outRect.Width -= (GutterSize * 2);
                    outRect.Height -= (GutterSize * 2);

                    imageSheet.Images.Add(new ImageManifestSheetImage
                    {
                        ImageName = sheetImage.Name,
                        XOffset = outRect.X,
                        YOffset = outRect.Y,
                        Width = outRect.Width,
                        Height = outRect.Height
                    });

                    images.RemoveAt(pos);
                }
                else if (images.Count > 0 && imageSheet.Images.Count <= 1)
                {
                    throw new InvalidDataException(sheetName + ": \"" + images[0].Name + "\" (" +
                        images[0].Image.ImageWidth + "x" + images[0].Image.ImageHeight + ") doesn't fit in a " +
                        MaxSheetSize + " pixel sheet");
                }

                if ((outRect.Height == 0) || (images.Count == 0))
                {
                    imageSheet.SheetName = sheetName + sheetNum;
                    imageSheet.SheetWidth = MaxSheetSize;
                    imageSheet.SheetHeight = MaxSheetSize;

                    sheets.Add(imageSheet);

                    if (images.Count == 0)
                    {
                        ProcImage shrunk = AttemptShrink(imageSheet, outBitmap);

                        if (shrunk != null)
                        {
                            outBitmap = shrunk;
                        }
                    }

                    SaveImage(outBitmap, Path.Combine(destPath, imageSheet.SheetName + ".png"));

                    sheetNum++;

                    binPack.Init(MaxSheetSize, MaxSheetSize, false);

                    outBitmap = new (MaxSheetSize, MaxSheetSize);
                    imageSheet = NewSheet(density);

                    if (images.Count > 0)
                        AddWhitePixel(binPack, outBitmap, imageSheet);
                }
            }
            while (images.Count > 0);

            return sheets;
        }

        static ImageManifestSheet NewSheet(float density)
        {
            return new ImageManifestSheet { Density = density };
        }

        // Every sheet starts with a white pixel: the MonoGame backend draws plain rectangles with the one on the sheet
        // it last drew from, so they don't break the sprite batch.
        void AddWhitePixel(MaxRectsBinPack binPack, ProcImage outBitmap, ImageManifestSheet sheet)
        {
            int gutter = WhitePixelGutter;
            int size = 1 + (gutter * 2);

            Rectangle outRect = binPack.Insert(size, size, MaxRectsBinPack.FreeRectChoiceHeuristic.RectContactPointRule);

            for (int y = outRect.Y; y < outRect.Bottom; y++)
            {
                for (int x = outRect.X; x < outRect.Right; x++)
                {
                    outBitmap.SetPixel(x, y, UIColor.White);
                }
            }

            sheet.Images.Add(new ImageManifestSheetImage
            {
                ImageName = WhitePixelName,
                XOffset = outRect.X + gutter,
                YOffset = outRect.Y + gutter,
                Width = 1,
                Height = 1
            });
        }

        void DrawImageWithGutter(ProcImage imageBitmap, ProcImage outBitmap, Rectangle outRect)
        {
            Rectangle srcRect;
            Rectangle destRect;

            // Top
            srcRect = new Rectangle(0, 0, imageBitmap.ImageWidth, 1);
            destRect = new Rectangle(outRect.X + GutterSize, outRect.Y, outRect.Width - (GutterSize * 2), GutterSize);
            outBitmap.Draw(imageBitmap, destRect, srcRect);

            // Bottom
            srcRect = new Rectangle(0, imageBitmap.ImageHeight - 1, imageBitmap.ImageWidth, 1);
            destRect = new Rectangle(outRect.X + GutterSize, outRect.Bottom - GutterSize, outRect.Width - (GutterSize * 2), GutterSize);
            outBitmap.Draw(imageBitmap, destRect, srcRect);

            // Left
            srcRect = new Rectangle(0, 0, 1, imageBitmap.ImageHeight);
            destRect = new Rectangle(outRect.X, outRect.Y + GutterSize, GutterSize, outRect.Height - (GutterSize * 2));
            outBitmap.Draw(imageBitmap, destRect, srcRect);

            // Right
            srcRect = new Rectangle(imageBitmap.ImageWidth - 1, 0, 1, imageBitmap.ImageHeight);
            destRect = new Rectangle(outRect.Right - GutterSize, outRect.Y + GutterSize, GutterSize, outRect.Height - (GutterSize * 2));
            outBitmap.Draw(imageBitmap, destRect, srcRect);

            // TopLeft
            srcRect = new Rectangle(0, 0, 1, 1);
            destRect = new Rectangle(outRect.X, outRect.Y, GutterSize, GutterSize);
            outBitmap.Draw(imageBitmap, destRect, srcRect);

            // TopRight
            srcRect = new Rectangle(imageBitmap.ImageWidth - 1, 0, 1, 1);
            destRect = new Rectangle(outRect.Right - GutterSize, outRect.Y, GutterSize, GutterSize);
            outBitmap.Draw(imageBitmap, destRect, srcRect);

            // BottomLeft
            srcRect = new Rectangle(0, imageBitmap.ImageHeight - 1, 1, 1);
            destRect = new Rectangle(outRect.X, outRect.Bottom - GutterSize, GutterSize, GutterSize);
            outBitmap.Draw(imageBitmap, destRect, srcRect);

            // BottomRight
            srcRect = new Rectangle(imageBitmap.ImageWidth - 1, imageBitmap.ImageHeight - 1, 1, 1);
            destRect = new Rectangle(outRect.Right - GutterSize, outRect.Bottom - GutterSize, GutterSize, GutterSize);
            outBitmap.Draw(imageBitmap, destRect, srcRect);

            outRect.X += GutterSize;
            outRect.Y += GutterSize;
            outRect.Width -= (GutterSize * 2);
            outRect.Height -= (GutterSize * 2);

            outBitmap.Draw(imageBitmap, outRect, new Rectangle(0, 0, imageBitmap.ImageWidth, imageBitmap.ImageHeight));
        }

        ProcImage AttemptShrink(ImageManifestSheet imageSheet, ProcImage sourceBitmap)
        {
            int width = imageSheet.SheetWidth;
            int height = imageSheet.SheetHeight;

            List<ImageManifestSheetImage> newImages = new List<ImageManifestSheetImage>();

            if (width > height)
            {
                width /= 2;
            }
            else
            {
                height /= 2;
            }

            MaxRectsBinPack binPack = new MaxRectsBinPack(width, height, false);
            ProcImage outBitmap = new (width, height);

            foreach (ImageManifestSheetImage sprite in imageSheet.Images)
            {
                int gutterWidth = GutterSize;
                int gutterHeight = GutterSize;

                if (sprite.ImageName == WhitePixelName)
                {
                    gutterWidth = WhitePixelGutter;
                    gutterHeight = WhitePixelGutter;
                }
                else if (sprite.Width == width)
                {
                    gutterWidth = 0;
                }

                Rectangle outRect = binPack.Insert(sprite.Width + (gutterWidth * 2), sprite.Height + (gutterHeight * 2), MaxRectsBinPack.FreeRectChoiceHeuristic.RectContactPointRule);

                if (outRect.Height == 0)
                {
                    return null;
                }

                outBitmap.Draw(sourceBitmap, outRect, new Rectangle(sprite.XOffset - gutterWidth, sprite.YOffset - gutterHeight, sprite.Width + (gutterWidth * 2), sprite.Height + (gutterHeight * 2)));

                outRect.X += gutterWidth;
                outRect.Y += gutterHeight;
                outRect.Width -= (gutterWidth * 2);
                outRect.Height -= (gutterHeight * 2);

                newImages.Add(new ImageManifestSheetImage
                {
                    ImageName = sprite.ImageName,
                    XOffset = outRect.X,
                    YOffset = outRect.Y,
                    Width = outRect.Width,
                    Height = outRect.Height
                });
            }

            imageSheet.SheetWidth = width;
            imageSheet.SheetHeight = height;
            imageSheet.Images = newImages;

            ProcImage shrunk = AttemptShrink(imageSheet, outBitmap);

            if (shrunk != null)
            {
                return shrunk;
            }

            return outBitmap;
        }

        public static void SaveImage(ProcImage image, string destFile)
        {
            // File.Create, not File.OpenWrite: a smaller image must not leave the end of the old file behind
            using (Stream stream = File.Create(destFile))
            {
                StbImageWriteSharp.ImageWriter writer = new ();

                writer.WritePng(image.GetByteData().ToArray(), image.ImageWidth, image.ImageHeight, StbImageWriteSharp.ColorComponents.RedGreenBlueAlpha, stream);
            }
        }
    }
}
