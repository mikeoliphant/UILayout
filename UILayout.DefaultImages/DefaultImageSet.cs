using ImageSheetProcessor;

namespace UILayout.DefaultImages
{
    /// <summary>
    /// UILayout's default images and fonts: white images (so they tint), named as the source files (TextureLoader puts
    /// them in the layout's theme), and the fonts "Font" (UITheme.Font) and "SmallFont" (UITheme.SmallFont).
    /// </summary>
    public class DefaultImageSet : ImageSet
    {
        // Font sizes in points (at 96 DPI)
        const float FontSize = 16;
        const float SmallFontSize = 12;

        const string FontResource = "Inter_18pt-Bold.ttf";

        // SVGs in UILayout.DefaultTextures/SrcTextures, and whether each is a nine-patch
        static readonly (string Name, bool NinePatch)[] Images =
        {
            ("FrameFill", true),
            ("FrameBorder", true),
            ("PopupBorder", true),
            ("TabFill", true),
            ("TabBorder", true),
            ("DropDownArrow", false),
            ("CheckBoxFill", false),
            ("CheckBoxBorder", false),
            ("CheckMark", false),
            ("ScrollThumb", true),
            ("ScrollUpArrow", false),
            ("ScrollDownArrow", false),
            ("SliderTrack", true),
            ("SliderTrackVertical", true),
            ("SliderThumbShadow", false),
            ("SliderThumbBody", false),
            ("SliderThumbHighlight", false),
            ("SliderThumbRing", false),
        };

        public override void AddImages(ImageSetBuilder images)
        {
            images.AddFont("Font", FontResource, FontSize);
            images.AddFont("SmallFont", FontResource, SmallFontSize);

            // Nine-patches (frames, tabs, the scroll thumb, the slider track): corners are (size / 2) - 1 pixels, with
            // a straight pixel between each corner's curve and the 2-pixel middle (see NinePatchWrapper). One-pixel
            // outlines are on half pixels, so they're sharp. The slider thumb's parts are the same size, layered and
            // centered. Nine-patches are an even number of pixels at every density.
            images.ForceWhite = true;

            foreach ((string name, bool ninePatch) in Images)
            {
                if (ninePatch)
                    images.AddNinePatch(name);
                else
                    images.AddSvg(name);
            }

            images.ForceWhite = false;

            // As drawn: its fill is white (it tints), its shadow black (a tint multiplies it, so it stays dark)
            images.AddNinePatch("PopupFill");
        }
    }
}
