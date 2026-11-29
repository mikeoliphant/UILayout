using System;
using System.Collections.Generic;
using System.Reflection;

namespace UILayout
{
    /// <summary>
    /// The scale a layout is drawn at, and images at several densities. The scale is the display's (its DPI, set by
    /// the backend) times the app's own zoom, snapped to the nearest image density. A manifest's sheets come at one or more densities (pixels per layout unit); each
    /// image and font name gets one handle (the UIImage or UIFont that GetImage and GetFont return), pointed at the
    /// sheet of the density that matches <see cref="ImageDensity"/>. Changing the density points the same handles at
    /// other sheets, so controls keep the images they were given. A density's sheets load the first time it's used.
    /// </summary>
    public partial class Layout
    {
        /// <summary>
        /// The app's own zoom (1: none), for example a user's interface size setting, on top of the display's scale.
        /// Offer it in steps (1, 1.25, 1.5, 2): the result snaps to them anyway (<see cref="TotalScale"/>).
        /// </summary>
        public float Scale
        {
            get => scale;

            set
            {
                float newScale = (value > 0) ? value : 1.0f;

                if (newScale == scale)
                    return;

                scale = newScale;

                OnScaleChanged();
            }
        }

        /// <summary>
        /// The display's scale (its DPI; 1 = 96 DPI), set by the backend: from the window's monitor for apps, from the
        /// plugin host for plugin editors. Apps leave it alone and use <see cref="Scale"/> for their own zoom.
        /// </summary>
        public float DisplayScale
        {
            get => displayScale;

            set
            {
                float newScale = (value > 0) ? value : 1.0f;

                if (newScale == displayScale)
                    return;

                displayScale = newScale;

                OnScaleChanged();
            }
        }

        /// <summary>
        /// The scale drawing and input use (window pixels per layout unit): <see cref="Scale"/> x
        /// <see cref="DisplayScale"/>, snapped to the nearest image density (<see cref="SnapScale"/>), so images are
        /// drawn at their own size.
        /// </summary>
        public float TotalScale => SnapScale(scale * displayScale);

        float scale = 1.0f;
        float displayScale = 1.0f;

        /// <summary>
        /// The scale changed: images switch to the density of the new <see cref="TotalScale"/> (and the layout is laid
        /// out again). Backends that draw at the scale apply it first, then call this.
        /// </summary>
        protected virtual void OnScaleChanged()
        {
            SetImageDensity(TotalScale);
        }

        /// <summary>
        /// The densities UILayout's images are made in (the default sheets'). The display scale snaps to the nearest
        /// one (<see cref="SnapScale"/>), so images are drawn at their own pixel size and stay crisp.
        /// </summary>
        public static float[] ScaleSteps { get; set; } = { 1, 1.25f, 1.5f, 2 };

        /// <summary>
        /// The scale to draw at for a requested one: the nearest of <see cref="ScaleSteps"/> (the smaller on a tie,
        /// so the UI is a little smaller rather than larger than asked). Scales outside the steps are kept: a zoom
        /// below the smallest, or a scale above the largest (where the largest images are stretched).
        /// </summary>
        public static float SnapScale(float scale)
        {
            float[] steps = ScaleSteps;

            if ((steps == null) || (steps.Length == 0))
                return scale;

            if ((scale < steps[0]) || (scale > steps[steps.Length - 1]))
                return scale;

            float snapped = steps[0];

            // Steps are in order, so on a tie the smaller one stays
            foreach (float step in steps)
            {
                if (MathF.Abs(step - scale) < (MathF.Abs(snapped - scale) - 0.0001f))
                    snapped = step;
            }

            return snapped;
        }

        /// <summary>
        /// An app's own image sheets, combined with its libraries' (UILayout's defaults, AudioPlugSharpUILayout's,
        /// ...) by ImageSheets.targets with ImageSheetIncludeReferences: the assembly they're embedded in (as
        /// "&lt;AssemblyName&gt;.Textures."). Set it before the layout loads its images (before the host or window is
        /// attached; a plugin editor's in CreateEditorLayout): the layout loads them instead of the libraries' prebuilt
        /// sheets, which aren't loaded at all. Null (the default): the prebuilt sheets.
        /// </summary>
        public Assembly ImageAssembly { get; set; }

        /// <summary>
        /// The density of the images in use: each image uses the sheet whose density is nearest (the larger on a
        /// tie: shrinking looks better than stretching). It follows <see cref="TotalScale"/>.
        /// </summary>
        public float ImageDensity { get; private set; } = 1;

        class SheetSource
        {
            public ContentLoader Loader;
            public ImageManifestSheet Sheet;
            public UIImage Image;
        }

        class ImageVariant
        {
            public SheetSource Source;
            public ImageManifestSheetImage Entry;
        }

        class FontVariant
        {
            public float Density;
            public SpriteFontDefinition Definition;
        }

        Dictionary<UIImage, List<ImageVariant>> imageVariants = new Dictionary<UIImage, List<ImageVariant>>();
        Dictionary<UIFont, List<FontVariant>> fontVariants = new Dictionary<UIFont, List<FontVariant>>();

        // Points every image and font from a manifest at its sheet of the nearest density, and lays out again (image
        // sizes in units differ a little between densities)
        void SetImageDensity(float density)
        {
            if (density == ImageDensity)
                return;

            ImageDensity = density;

            foreach (KeyValuePair<UIImage, List<ImageVariant>> image in imageVariants)
                ApplyDensity(image.Key, image.Value);

            foreach (KeyValuePair<UIFont, List<FontVariant>> font in fontVariants)
                ApplyDensity(font.Key, font.Value);

            if (RootUIElement != null)
            {
                UpdateLayout();

                AddDirtyRect(Bounds);
            }
        }

        /// <summary>
        /// Adds a manifest's images and fonts, by name. A name already added is replaced: an image or font from an
        /// earlier manifest keeps its handle (what GetImage and GetFont returned, and the theme holds), which now draws
        /// from this manifest's sheets; one added otherwise (AddImage) gets a new handle.
        /// </summary>
        public void AddImageManifest(ContentLoader loader, ImageManifest manifest)
        {
            Dictionary<string, UIImage> handles = new Dictionary<string, UIImage>();

            foreach (ImageManifestSheet sheet in manifest.SpriteSheets)
            {
                SheetSource source = new SheetSource { Loader = loader, Sheet = sheet };

                foreach (ImageManifestSheetImage entry in sheet.Images)
                {
                    if (!handles.TryGetValue(entry.ImageName, out UIImage handle))
                    {
                        if (images.TryGetValue(entry.ImageName, out UIImage existing) && imageVariants.ContainsKey(existing))
                        {
                            handle = existing;
                        }
                        else
                        {
                            handle = new UIImage();

                            AddImage(entry.ImageName, handle);
                        }

                        handles[entry.ImageName] = handle;
                        imageVariants[handle] = new List<ImageVariant>();
                    }

                    imageVariants[handle].Add(new ImageVariant { Source = source, Entry = entry });
                }
            }

            foreach (UIImage handle in handles.Values)
                ApplyDensity(handle, imageVariants[handle]);

            // Fonts after the images: a font draws from the image of its name
            Dictionary<string, List<FontVariant>> fontDefinitions = new Dictionary<string, List<FontVariant>>();

            foreach (ImageManifestSheet sheet in manifest.SpriteSheets)
            {
                foreach (SpriteFontDefinition definition in sheet.Fonts)
                {
                    if (!fontDefinitions.TryGetValue(definition.Name, out List<FontVariant> variants))
                    {
                        variants = new List<FontVariant>();

                        fontDefinitions[definition.Name] = variants;
                    }

                    variants.Add(new FontVariant { Density = sheet.Density, Definition = definition });
                }
            }

            foreach (KeyValuePair<string, List<FontVariant>> definitions in fontDefinitions)
            {
                // A font from an earlier manifest keeps its handle
                if (fonts.TryGetValue(definitions.Key, out UIFont existing) && fontVariants.ContainsKey(existing))
                {
                    fontVariants[existing] = definitions.Value;

                    ApplyDensity(existing, definitions.Value);

                    continue;
                }

                FontVariant variant = Nearest(definitions.Value, font => font.Density);

                // (Backends that draw text their own way, as Skia, have no bitmap fonts)
                UIFont font = UIFont.FromSpriteFont(variant.Definition);

                if (font == null)
                    continue;

                fontVariants[font] = definitions.Value;

                AddFont(definitions.Key, font);
            }
        }

        void ApplyDensity(UIImage image, List<ImageVariant> variants)
        {
            ImageVariant variant = Nearest(variants, image => image.Source.Sheet.Density);

            UIImage sheetImage = LoadSheet(variant.Source);

            image.UseSheet(sheetImage);

            image.XOffset = variant.Entry.XOffset;
            image.YOffset = variant.Entry.YOffset;
            image.Width = variant.Entry.Width;
            image.Height = variant.Entry.Height;
            image.Density = variant.Source.Sheet.Density;
        }

        void ApplyDensity(UIFont font, List<FontVariant> variants)
        {
            FontVariant variant = Nearest(variants, font => font.Density);

            font.UseSpriteFont(variant.Definition);
        }

        UIImage LoadSheet(SheetSource source)
        {
            if (source.Image != null)
                return source.Image;

            ImageManifestSheet sheet = source.Sheet;

            UIImage sheetImage = source.Loader.LoadImage(sheet.SheetName);

            sheetImage.Density = sheet.Density;

            source.Image = sheetImage;

            // The sheet's white pixel, for backends that draw rectangles from the texture last drawn from
            foreach (ImageManifestSheetImage entry in sheet.Images)
            {
                if (entry.ImageName != ImageManifest.WhitePixelName)
                    continue;

                UIImage whitePixel = new UIImage(sheetImage)
                {
                    XOffset = entry.XOffset,
                    YOffset = entry.YOffset,
                    Width = entry.Width,
                    Height = entry.Height,
                    Density = sheet.Density
                };

                AddSheetWhitePixel(whitePixel);
            }

            return sheetImage;
        }

        // The variant whose density is nearest the image density (the larger on a tie)
        T Nearest<T>(List<T> variants, Func<T, float> density)
        {
            T nearest = variants[0];
            float nearestDistance = float.MaxValue;

            foreach (T variant in variants)
            {
                float variantDensity = density(variant);
                float distance = MathF.Abs(variantDensity - ImageDensity);

                if ((distance < nearestDistance) || ((distance == nearestDistance) && (variantDensity > density(nearest))))
                {
                    nearest = variant;
                    nearestDistance = distance;
                }
            }

            return nearest;
        }
    }
}
