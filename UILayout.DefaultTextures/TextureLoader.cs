using System;
using System.IO;
using UILayout;

namespace UILayout.DefaultTextures
{
    /// <summary>
    /// Loads UILayout's default textures and fonts into the current layout and its theme: sheets and their manifest
    /// (Textures/), rendered in the build from the images in SrcTextures/ and the Inter font (DefaultImageSet, in
    /// UILayout.DefaultImages). Images and fonts are also registered by name (Layout.GetImage, GetFont).
    /// </summary>
    public class TextureLoader
    {
        public static void LoadDefaultTextures(ContentLoader loader)
        {
            Layout layout = Layout.Current;

            using (Stream manifest = loader.OpenContentStream("Textures/ImageManifest.xml"))
            {
                if (manifest == null)
                    throw ImagesMissing(layout, "has no image sheets");

                ImageManifest.Load(loader, manifest, layout);
            }

            // Sheets of the app's own images only
            if (!layout.TryGetImage("FrameFill", out _))
                throw ImagesMissing(layout, "has image sheets, but without UILayout's own images");

            UITheme theme = layout.Theme;

            theme.FrameFill = layout.GetImage("FrameFill");
            theme.FrameBorder = layout.GetImage("FrameBorder");
            theme.PopupFill = layout.GetImage("PopupFill");
            theme.PopupBorder = layout.GetImage("PopupBorder");
            theme.TabFill = layout.GetImage("TabFill");
            theme.TabBorder = layout.GetImage("TabBorder");
            theme.DropDownArrow = layout.GetImage("DropDownArrow");
            theme.CheckBoxFill = layout.GetImage("CheckBoxFill");
            theme.CheckBoxBorder = layout.GetImage("CheckBoxBorder");
            theme.CheckMark = layout.GetImage("CheckMark");
            theme.ScrollThumb = layout.GetImage("ScrollThumb");
            theme.ScrollUpArrow = layout.GetImage("ScrollUpArrow");
            theme.ScrollDownArrow = layout.GetImage("ScrollDownArrow");
            theme.SliderTrack = layout.GetImage("SliderTrack");
            theme.SliderTrackVertical = layout.GetImage("SliderTrackVertical");
            theme.SliderThumbShadow = layout.GetImage("SliderThumbShadow");
            theme.SliderThumbBody = layout.GetImage("SliderThumbBody");
            theme.SliderThumbHighlight = layout.GetImage("SliderThumbHighlight");
            theme.SliderThumbRing = layout.GetImage("SliderThumbRing");
            theme.KnobShadow = layout.GetImage("KnobShadow");
            theme.KnobBody = layout.GetImage("KnobBody");
            theme.KnobHighlight = layout.GetImage("KnobHighlight");
            theme.KnobRing = layout.GetImage("KnobRing");
            theme.KnobPointer = layout.GetImage("KnobPointer");
            theme.ToggleSwitchOn = layout.GetImage("ToggleSwitchOn");
            theme.ToggleSwitchOff = layout.GetImage("ToggleSwitchOff");
            theme.LevelBarBackground = layout.GetImage("LevelBarBackground");
            theme.LevelBarFill = layout.GetImage("LevelBarFill");

            // Bitmap fonts (backends that draw text their own way, as Skia, have none here and set their own)
            if (layout.TryGetFont("Font", out UIFont font))
                theme.Font = font;

            if (layout.TryGetFont("SmallFont", out UIFont smallFont))
                theme.SmallFont = smallFont;

            layout.IsThemeLoaded = true;
        }

        static InvalidOperationException ImagesMissing(Layout layout, string problem)
        {
            if (layout.ImageAssembly == null)
                return new InvalidOperationException("The assembly UILayout's default images are loaded from " + problem);

            return new InvalidOperationException("Layout.ImageAssembly: " + layout.ImageAssembly.GetName().Name + " " + problem +
                ". Its sheets replace UILayout's, so its project needs the UILayout.ImageSheetProcessor package, with " +
                "ImageSheetIncludeReferences set to true (see \"Images\" in UILayout's README). Without images of its own, " +
                "leave ImageAssembly unset.");
        }
    }
}
