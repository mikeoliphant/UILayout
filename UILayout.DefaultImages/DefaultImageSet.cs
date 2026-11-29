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

        // SVGs in UILayout.DefaultTextures/SrcTextures
        static readonly string[] Images =
        {
            "FrameFill",
            "FrameBorder",
            "PopupBorder",
            "TabFill",
            "TabBorder",
            "DropDownArrow",
            "CheckBoxFill",
            "CheckBoxBorder",
            "CheckMark",
            "ScrollThumb",
            "ScrollUpArrow",
            "ScrollDownArrow",
            "SliderTrack",
            "SliderTrackVertical",
            "SliderThumbShadow",
            "SliderThumbBody",
            "SliderThumbHighlight",
            "SliderThumbRing",
        };

        public override void AddImages(ImageSetBuilder images)
        {
            images.AddFont("Font", FontResource, FontSize);
            images.AddFont("SmallFont", FontResource, SmallFontSize);

            // Nine-patches (frames, tabs, the scroll thumb, the slider track): corners are (size / 2) - 1 pixels, with
            // a straight pixel between each corner's curve and the 2-pixel middle (see NinePatchWrapper). One-pixel
            // outlines are on half pixels, so they're sharp. The slider thumb's parts are the same size, layered and
            // centered.
            images.ForceWhite = true;

            foreach (string name in Images)
                images.AddSvg(name);

            images.ForceWhite = false;

            // As drawn: its fill is white (it tints), its shadow black (a tint multiplies it, so it stays dark)
            images.AddSvg("PopupFill");
        }
    }
}
