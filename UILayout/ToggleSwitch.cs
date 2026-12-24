using System;

namespace UILayout
{
    /// <summary>
    /// An on/off switch (<see cref="IValueControl"/>, 0 or 1), on at a value of at least 0.5. A click toggles it, as one
    /// edit. Images: the theme's toggle switch images (by default a lamp, lit when on), tinted with
    /// <see cref="OnColor"/> (green by default), and, if the theme has one, a ring over them shown in
    /// <see cref="HoverRingColor"/> while the mouse is over the switch (the default images have none).
    /// </summary>
    public class ToggleSwitch : Button, IValueControl
    {
        ImageElement onImage;
        ImageElement offImage;

        // A ring for each state's element (an element has one parent); null without a ring image
        ImageElement onRing;
        ImageElement offRing;
        UIColor hoverRingColor;
        UIColor onColor;

        public ToggleSwitch()
        {
            HorizontalAlignment = EHorizontalAlignment.Center;
            VerticalAlignment = EVerticalAlignment.Center;

            IsToggleButton = true;

            UITheme theme = Layout.Current.Theme;

            onImage = new ImageElement(theme.ToggleSwitchOn);
            offImage = new ImageElement(theme.ToggleSwitchOff);

            if (theme.ToggleSwitchRing == null)
            {
                PressedElement = onImage;
                UnpressedElement = offImage;
            }
            else
            {
                PressedElement = WithRing(onImage, theme.ToggleSwitchRing, out onRing);
                UnpressedElement = WithRing(offImage, theme.ToggleSwitchRing, out offRing);
            }

            OnColor = new UIColor(76, 214, 68);
            HoverRingColor = theme.Accent;

            // A toggle button changes state on press: report it as one edit
            ClickAction = delegate
            {
                if (EditStarted != null)
                    EditStarted();

                if (ValueChanged != null)
                    ValueChanged();

                if (EditEnded != null)
                    EditEnded();
            };
        }

        public double Value
        {
            get { return IsPressed ? 1 : 0; }

            set
            {
                bool on = value >= 0.5;

                if (on == IsPressed)
                    return;

                SetPressed(on);

                Layout.Current.AddDirtyRect(ContentBounds);
            }
        }

        public double DefaultValue { get; set; }

        /// <summary>Ignored: a switch is off or on.</summary>
        public int StepCount { get; set; } = 1;

        /// <summary>Always false: a click is over at once.</summary>
        public bool IsEditing => false;

        public Action EditStarted { get; set; }
        public Action ValueChanged { get; set; }
        public Action EditEnded { get; set; }

        /// <summary>
        /// The switch's color when on: both images are tinted with it (the default off image is a dark shade of it).
        /// </summary>
        public UIColor OnColor
        {
            get { return onColor; }

            set
            {
                onColor = value;

                UpdateImageColors();
            }
        }

        void UpdateImageColors()
        {
            onImage.Color = ForEnabled(onColor);
            offImage.Color = ForEnabled(onColor);
        }

        protected override void EnabledChanged()
        {
            base.EnabledChanged();

            UpdateImageColors();
            UpdateRing();
        }

        /// <summary>
        /// The ring's color while the mouse is over the switch (the theme's accent by default). Only with a ring image
        /// (<see cref="UITheme.ToggleSwitchRing"/>).
        /// </summary>
        public UIColor HoverRingColor
        {
            get { return hoverRingColor; }

            set
            {
                hoverRingColor = value;

                UpdateRing();
            }
        }

        public override void HandleMouseOverChanged(bool isOver, in System.Numerics.Vector2 lastPosition, in System.Numerics.Vector2 position)
        {
            base.HandleMouseOverChanged(isOver, lastPosition, position);

            UpdateRing();
        }

        // A state's image with the ring over it
        static UIElement WithRing(ImageElement image, UIImage ringImage, out ImageElement ring)
        {
            Dock dock = new Dock();

            dock.Children.Add(image);
            dock.Children.Add(ring = new ImageElement(ringImage));

            return dock;
        }

        // Shown while the mouse is over the switch, transparent otherwise (a hidden element isn't laid out). A changed
        // color is redrawn.
        void UpdateRing()
        {
            if (onRing == null)
                return;

            UIColor color = (Enabled && IsMouseOver) ? hoverRingColor : UIColor.Transparent;

            onRing.Color = color;
            offRing.Color = color;
        }
    }
}
