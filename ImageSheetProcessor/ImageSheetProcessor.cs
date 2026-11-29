using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Xml.Serialization;
using UILayout;

namespace ImageSheetProcessor
{
    public class ProcImage : UIColorCanvas
    {
        public override int ImageWidth { get { return imageWidth; } }
        public override int ImageHeight { get { return imageHeight; } }

        int imageWidth = 0;
        int imageHeight = 0;

        public ProcImage(string imageFileName)
        {
            using (Stream pngStream = File.OpenRead(imageFileName))
            {
                Load(pngStream);
            }
        }

        public ProcImage(Stream imageStream)
        {
            Load(imageStream);
        }

        void Load(Stream imageStream)
        {
            var image = StbImageSharp.ImageResult.FromStream(imageStream, StbImageSharp.ColorComponents.RedGreenBlueAlpha);

            this.imageWidth = image.Width;
            this.imageHeight = image.Height;

            canvasData = MemoryMarshal.Cast<byte, UIColor>(image.Data).ToArray();
        }

        public ProcImage(int imageWidth, int imageHeight)
        {
            this.imageWidth = imageWidth;
            this.imageHeight = imageHeight;

            canvasData = new UIColor[imageWidth * imageHeight];
        }

        public Span<byte> GetByteData()
        {
            return MemoryMarshal.Cast<UIColor, byte>(canvasData.AsSpan());
        }
    }

    public class ImageSheetEntry
    {
        public ProcImage Image { get; set; }
        public string NamePrefix { get; set; }
        public string FileName { get; set; }

        /// <summary>The image's name in the manifest: the file name without extension, after the prefix.</summary>
        public string Name
        {
            get { return (NamePrefix ?? "") + Path.GetFileNameWithoutExtension(FileName); }
        }
    }

    public class ImageSheetProcessor
    {
        public string SrcPath { get; set; }
        public string DestPath { get; set; }
        public int VerticalPadding { get; set; }
        public bool ForceRegen { get; set; }
        public bool PadToPowerOfTwo { get; set; }
        public int MaxImageSheetSize { get; set; }
        public int ImageGutterSize { get; set; }
        public bool WriteToDDS { get; set; }
        public UIColor ImageMaskColor { get; set; }
        public string ImageNamePrefix { get; set; }

        /// <summary>
        /// Make images added with Add or AddSvg white, keeping their alpha, so they can be tinted (icons drawn in
        /// black, for example).
        /// </summary>
        public bool ForceWhite { get; set; }

        public bool InSpriteSheet
        {
            get { return imageSheetGroupName != null; }
        }

        protected ImageManifest imageManifest;
        protected Dictionary<string, ImageManifestSheetImage> imageDictionary = new Dictionary<string, ImageManifestSheetImage>();
        protected XmlSerializer serializer;
        protected string imageSheetGroupName;
        protected ImageManifestSheet imageSheet;
        protected Dictionary<string, ImageSheetEntry> imageSheetGroupImages = new Dictionary<string, ImageSheetEntry>();
        protected string tmpDir;
        protected List<string> directoryStack = new List<string>();

        public ImageSheetProcessor()
        {
            PadToPowerOfTwo = true;
            MaxImageSheetSize = 1024;
            ImageGutterSize = 1;
            ImageMaskColor = UIColor.Transparent;
            serializer = new XmlSerializer(typeof(ImageManifest));
        }

        public void BeginRenderImages(string destPath)
        {
            DestPath = destPath;

            // The output isn't tracked, so its folder isn't there in a fresh clone
            Directory.CreateDirectory(DestPath);

            tmpDir = Path.Combine(SrcPath, "tmp");

            if (!Directory.Exists(tmpDir))
            {
                Directory.CreateDirectory(tmpDir);
            }

            imageManifest = null;

            if (!ForceRegen)
            {
                try
                {
                    using (Stream reader = File.Open(Path.Combine(DestPath, "ImageManifest.xml"), FileMode.Open))
                    {
                        imageManifest = serializer.Deserialize(reader) as ImageManifest;
                    }
                }
                catch
                {
                }
            }

            if (imageManifest == null)
                imageManifest = new ImageManifest();

            imageDictionary.Clear();

            imageManifest.SpriteSheets.Clear();
        }

        public void EndRenderImages()
        {
            using (Stream writer = File.Open(Path.Combine(DestPath, "ImageManifest.xml"), FileMode.Create))
            {
                serializer.Serialize(writer, imageManifest);
            }
        }

        public void PushDirectory(string directory)
        {
            directoryStack.Insert(directoryStack.Count, directory);
        }

        public void PopDirectory()
        {
            directoryStack.RemoveAt(directoryStack.Count - 1);
        }

        public string GetSourcePath(string imageName)
        {
            return GetSourcePath(imageName, ".png");
        }

        public string GetSourcePath(string imageName, string extension)
        {

            return Path.Combine(GetSourcePath(), imageName) + extension;
        }

        public string GetSourcePath()
        {
            string path = SrcPath;

            foreach (string directory in directoryStack)
            {
                path = Path.Combine(path, directory);
            }

            return path;
        }

        public void BeginSpriteSheetGroup(string groupName)
        {
            BeginSpriteSheetGroup(groupName, false, false);
        }

        public void BeginSpriteSheetGroup(string groupName, bool requireReadbleImages, bool generateImageMasks)
        {
            this.imageSheetGroupName = groupName;

            imageSheetGroupImages.Clear();

            imageSheet = new ImageManifestSheet();
        }

        public void EndSpriteSheetGroup()
        {
            List<SheetImage> images = new List<SheetImage>();

            foreach (ImageSheetEntry entry in imageSheetGroupImages.Values)
                images.Add(new SheetImage { Name = entry.Name, Image = entry.Image });

            SheetPacker packer = new SheetPacker { MaxSheetSize = MaxImageSheetSize, GutterSize = ImageGutterSize };

            imageManifest.SpriteSheets.AddRange(packer.Pack(imageSheetGroupName, images, imageSheet.Fonts, imageSheet.Density, DestPath));

            this.imageSheetGroupName = null;
            this.imageSheet = null;
        }

        public void ToBlack(ProcImage srcBitmap)
        {
            for (int x = 0; x < srcBitmap.ImageWidth; x++)
            {
                for (int y = 0; y < srcBitmap.ImageHeight; y++)
                {
                    UIColor color = srcBitmap.GetPixel(x, y);

                    if (color.A == 255)
                    {
                        srcBitmap.SetPixel(x, y, UIColor.Black);
                    }
                }
            }
        }

        public void ToWhite(ProcImage srcBitmap)
        {
            ImageRendering.ToWhite(srcBitmap);
        }

        public void Add(string textureName, ProcImage bitmap)
        {
            string destFile = Path.Combine(DestPath, textureName) + ".png";

            if (ForceWhite)
                ToWhite(bitmap);

            SaveAndManifest(bitmap, destFile);
        }

        public void Add(string textureName)
        {
            string srcFile = GetSourcePath(textureName);
            string destFile = Path.Combine(DestPath, textureName) + ".png";

            ProcImage original = new(srcFile);

            if (ForceWhite)
                ToWhite(original);

            SaveAndManifest(original, destFile);
        }

        public void AddWithShadow(string textureName)
        {
            string srcFile = GetSourcePath(textureName);
            string destFile = Path.Combine(DestPath, textureName) + ".png";

            if (imageSheetGroupName != null)
            {
                if (!ForceRegen)
                {
                    string tmpFile = Path.Combine(tmpDir, textureName) + ".png";

                    if (File.Exists(tmpFile) && (new FileInfo(srcFile).LastWriteTime < new FileInfo(tmpFile).LastWriteTime))
                    {
                        imageSheetGroupImages[destFile] = new ImageSheetEntry { Image = new (tmpFile), NamePrefix = ImageNamePrefix, FileName = destFile };

                        return;
                    }
                }
            }
            else
            {
                if (!ForceRegen && !IsNewer(srcFile, destFile))
                    return;
            }

            ProcImage original = new(srcFile);

            int imageWidth = original.ImageWidth;
            int imageHeight = original.ImageHeight;

            ProcImage newBitmap = new (original.ImageWidth, (original.ImageHeight + (VerticalPadding * 2)));

            AddShadow(original, newBitmap, new Rectangle(0, 0, imageWidth, imageHeight), new Point(0, VerticalPadding));

            SaveAndManifest(newBitmap, destFile);
        }

        public ProcImage AddShadow(ProcImage srcBitmap)
        {
            ProcImage newBitmap = new (srcBitmap.ImageWidth, srcBitmap.ImageHeight);

            AddShadow(srcBitmap, newBitmap);

            return newBitmap;
        }

        public void AddShadow(ProcImage srcBitmap, ProcImage destBitmap)
        {
            AddShadow(srcBitmap, destBitmap, new Rectangle(0, 0, srcBitmap.ImageWidth, srcBitmap.ImageHeight), new Point(0, 0));
        }

        public void AddShadow(ProcImage srcBitmap, ProcImage destBitmap, Rectangle srcRect, Point destOffset)
        {
            ProcImage blurredImage = new (srcRect.Width, srcRect.Height);
            GaussianBlur blur = new GaussianBlur(3, 1.0f / 1.5f);

            destBitmap.Draw(srcBitmap, srcRect, srcRect);

            ToBlack(destBitmap);

            blur.Apply(destBitmap, blurredImage);

            destBitmap.Draw(blurredImage, new Rectangle(destOffset.X, destOffset.Y, srcRect.Width, srcRect.Height), new Rectangle(0, 0, srcRect.Width, srcRect.Height));
            destBitmap.DrawBlend(srcBitmap, new Rectangle(destOffset.X, destOffset.Y, srcRect.Width, srcRect.Height), new Rectangle(0, 0, srcRect.Width, srcRect.Height));
        }

        public void FillVertical(ProcImage bitmap, int padding)
        {
            for (int offset = 0; offset < padding; offset++)
            {
                for (int x = 0; x < bitmap.ImageWidth; x++)
                {
                    bitmap.SetPixel(x, offset, bitmap.GetPixel(x, padding));

                    bitmap.SetPixel(x, bitmap.ImageHeight - (offset + 1), bitmap.GetPixel(x, bitmap.ImageHeight - (padding + 1)));
                }
            }
        }

        public void AddSvg(string svgName)
        {
            AddSvg(svgName, null);
        }

        public void AddSvg(string svgName, float size)
        {
            AddSvg(svgName, new SizeF(size, size));
        }

        public void AddSvg(string svgName, SizeF? size)
        {
            string srcFile = Path.Combine(GetSourcePath(), svgName) + ".svg";
            string destFile = Path.Combine(DestPath, svgName) + ".png";

            ProcImage image;

            using (Stream svgStream = File.OpenRead(srcFile))
            {
                image = ImageRendering.RenderSvg(svgStream, size, 1, srcFile);
            }

            if (ForceWhite)
                ToWhite(image);

            SaveAndManifest(image, destFile);
        }

        public void AddFont(string name, string fontPath, float emSize)
        {
            AddFont(name, fontPath, emSize, 0x20, 0xff, 16);
        }

        public void AddFont(string name, string fontPath, float emSize, UInt16 minChar, UInt16 maxChar, int glphsPerLine)
        {
            AddFont(name, File.ReadAllBytes(fontPath), emSize, minChar, maxChar, glphsPerLine);
        }

        public void AddFont(string name, byte[] fontData, float emSize, UInt16 minChar, UInt16 maxChar, int glphsPerLine)
        {
            string destFile = Path.Combine(DestPath, name) + ".png";

            var font = ImageRendering.RenderFont(name, fontData, (int)Math.Round((emSize * 96.0f) / 72.0f), minChar, maxChar, glphsPerLine);

            imageSheet.Fonts.Add(font.Definition);

            SaveAndManifest(font.Image, destFile);
        }

        public void SaveAndManifest(ProcImage bitmap, string destFile)
        {
            if (imageSheetGroupName != null)
            {
                imageSheetGroupImages[destFile] = new ImageSheetEntry { Image = bitmap, NamePrefix = ImageNamePrefix, FileName = destFile };

                string tmpFile = Path.Combine(tmpDir, Path.GetFileName(destFile));

                SaveImage(bitmap, tmpFile);

                return;
            }

            int usedWidth = bitmap.ImageWidth;
            int usedHeight = bitmap.ImageHeight;

            if (PadToPowerOfTwo)
            {
                int newWidth = UpperPowerOfTwo(bitmap.ImageWidth);
                int newHeight = UpperPowerOfTwo(bitmap.ImageHeight);

                if ((newWidth != bitmap.ImageWidth) || (newHeight != bitmap.ImageHeight))
                {
                    ProcImage padded = new (newWidth, newHeight);

                    Rectangle rect = new Rectangle(0, 0, usedWidth, usedHeight);

                    padded.Draw(bitmap, rect, rect);

                    bitmap = padded;
                }
            }

            SaveImage(bitmap, destFile);
        }

        public void SaveImage(ProcImage image, string destFile)
        {
            SheetPacker.SaveImage(image, destFile);
        }

        public void DeleteFile(string textureName)
        {
            string destFile = Path.Combine(DestPath, textureName) + ".png";

            File.Delete(destFile);
        }

        public int UpperPowerOfTwo(int v)
        {
            v--;
            v |= v >> 1;
            v |= v >> 2;
            v |= v >> 4;
            v |= v >> 8;
            v |= v >> 16;
            v++;

            return v;
        }

        public bool IsNewer(string file1, string file2)
        {
            if (!File.Exists(file2))
                return true;

            return !(new FileInfo(file1).LastWriteTime < new FileInfo(file2).LastWriteTime);
        }

    }
}
