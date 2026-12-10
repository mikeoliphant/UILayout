namespace UILayout
{
    /// <summary>
    /// How controls look: colors, fonts and images, as <see cref="Layout.Theme"/>. Controls read it when they are
    /// created, so set it up before building the UI; their own properties (TextColor, TextFont, ...) override it
    /// after. The images are white (with alpha), so the controls tint them with the colors. The default colors are a
    /// dark theme; UILayout.DefaultTextures' TextureLoader fills in the fonts and images.
    /// </summary>
    public class UITheme
    {
        // Colors

        /// <summary>Behind a panel of controls.</summary>
        public UIColor Background { get; set; } = new UIColor(28, 30, 35);

        /// <summary>Inside a frame: buttons, input boxes, popups.</summary>
        public UIColor Surface { get; set; } = new UIColor(42, 46, 54);

        /// <summary>Frame borders and section outlines.</summary>
        public UIColor Border { get; set; } = new UIColor(74, 80, 90);

        /// <summary>The border of what the mouse is over or what's open, a chosen item, a default button.</summary>
        public UIColor Accent { get; set; } = new UIColor(78, 161, 255);

        /// <summary>
        /// Filled areas that show a state or an amount: a slider's filled track, a checked box. <see cref="Accent"/> is
        /// for lines (borders, rings); this is for fills. The same blue by default; separate so a theme can highlight
        /// with one color and fill with another.
        /// </summary>
        public UIColor AccentFill { get; set; } = new UIColor(78, 161, 255);

        /// <summary>Behind a pressed button, a toggle that's on, the item under the mouse in a list.</summary>
        public UIColor Active { get; set; } = new UIColor(43, 69, 102);

        public UIColor Text { get; set; } = new UIColor(230, 232, 235);

        /// <summary>Labels and secondary text.</summary>
        public UIColor MutedText { get; set; } = new UIColor(154, 161, 171);

        public UIColor Warning { get; set; } = new UIColor(255, 180, 60);

        /// <summary>
        /// Laid over everything behind a popup shown with dimBehind (<see cref="Layout.ShowPopup(UIElement, bool, bool)"/>),
        /// so the popup stands out and what's behind reads as out of reach. Transparent: no dimming.
        /// </summary>
        public UIColor PopupDim { get; set; } = new UIColor(0, 0, 0, 110);

        // Fonts

        public UIFont Font { get; set; }

        /// <summary>A smaller font, for labels, captions and values that pop in over controls.</summary>
        public UIFont SmallFont { get; set; }

        // Images (white)

        /// <summary>A <see cref="Frame"/>: a nine-patch filled with a rounded rectangle, and its outline.</summary>
        public UIImage FrameFill { get; set; }
        public UIImage FrameBorder { get; set; }

        /// <summary>
        /// A popup's frame (<see cref="Frame.SetPopupStyle"/>): as the frame's fill and border, inside a ring of soft
        /// shadow (<see cref="PopupShadowWidth"/> wide) that sets it apart from what's behind. The fill's shadow is black,
        /// not white: tinted, the fill takes the color and the shadow stays dark.
        /// </summary>
        public UIImage PopupFill { get; set; }
        public UIImage PopupBorder { get; set; }

        /// <summary>How far the popup images' shadow reaches outside the frame, in layout pixels.</summary>
        public float PopupShadowWidth { get; set; } = 7;

        /// <summary>
        /// A <see cref="TabPanel"/>'s tab: as the frame's fill and border, with only the top corners rounded and no
        /// bottom edge, so the chosen tab joins the panel below it.
        /// </summary>
        public UIImage TabFill { get; set; }
        public UIImage TabBorder { get; set; }

        /// <summary>A drop-down's arrow.</summary>
        public UIImage DropDownArrow { get; set; }

        /// <summary>A check box: a rounded square, filled, its outline, and the check mark.</summary>
        public UIImage CheckBoxFill { get; set; }
        public UIImage CheckBoxBorder { get; set; }
        public UIImage CheckMark { get; set; }

        /// <summary>A scroll bar's thumb (a small rounded nine-patch), and its arrows.</summary>
        public UIImage ScrollThumb { get; set; }
        public UIImage ScrollUpArrow { get; set; }
        public UIImage ScrollDownArrow { get; set; }

        /// <summary>
        /// A <see cref="Slider"/>'s track (also its fill; nine-patches stretched only lengthwise), horizontal and
        /// vertical, and its thumb's shadow, body, highlight and ring (same-size images, layered).
        /// </summary>
        public UIImage SliderTrack { get; set; }
        public UIImage SliderTrackVertical { get; set; }
        public UIImage SliderThumbShadow { get; set; }
        public UIImage SliderThumbBody { get; set; }
        public UIImage SliderThumbHighlight { get; set; }
        public UIImage SliderThumbRing { get; set; }

        /// <summary>
        /// A <see cref="Knob"/>'s shadow, body, highlight (translucent), ring (outline) and pointer: same-size images,
        /// layered and centered, the pointer turned about its center.
        /// </summary>
        public UIImage KnobShadow { get; set; }
        public UIImage KnobBody { get; set; }
        public UIImage KnobHighlight { get; set; }
        public UIImage KnobRing { get; set; }
        public UIImage KnobPointer { get; set; }

        /// <summary>
        /// A <see cref="ToggleSwitch"/>, on and off: same-size images, both tinted with its <see cref="ToggleSwitch.OnColor"/>
        /// (the default ones are a lamp, lit and unlit, shaded in gray), and an optional ring over them, the same size,
        /// shown on hover in its <see cref="ToggleSwitch.HoverRingColor"/> (none by default: no ring).
        /// </summary>
        public UIImage ToggleSwitchOn { get; set; }
        public UIImage ToggleSwitchOff { get; set; }
        public UIImage ToggleSwitchRing { get; set; }

        /// <summary>A <see cref="LevelBar"/>'s background and fill: small rounded nine-patches.</summary>
        public UIImage LevelBarBackground { get; set; }
        public UIImage LevelBarFill { get; set; }
    }
}
