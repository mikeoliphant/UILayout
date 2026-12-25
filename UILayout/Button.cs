using System;
using System.Numerics;

namespace UILayout
{
    public class Button : UIElementWrapper
    {
        public Action PressAction { get; set; }
        public Action ClickAction { get; set; }
        public Action DoubleClickAction { get; set; }
        public bool IsToggleButton { get; set; }
        public bool IsPressed { get; private set; }

        /// <summary>
        /// Whether a (non-toggle) button clicks when released outside itself. Off by default, as in most toolkits: a
        /// press shows as pressed only while it's over the button, and clicks only when released over it.
        /// </summary>
        public bool ClickWhenReleasedOutside { get; set; } = false;

        UIElement pressedElement;
        UIElement unpressedElement;
        bool trackingPress = false;
        bool enabled = true;

        // How much of the content's color is left while disabled
        const float DisabledOpacity = 0.4f;

        /// <summary>
        /// Whether the user can click it (true by default). Disabled, it takes presses but does nothing with them, and
        /// UILayout's buttons look it: text and images faded, no accent border. Its tooltip still shows, to say what's missing.
        /// Code can still change its state (<see cref="SetPressed"/>).
        /// </summary>
        public bool Enabled
        {
            get => enabled;

            set
            {
                if (value == enabled)
                    return;

                enabled = value;

                // A press under way is lost: no click
                if (!enabled && trackingPress)
                {
                    ReleaseTouch();

                    trackingPress = false;

                    SetPressed(false);
                }

                EnabledChanged();

                InvalidateVisual();
            }
        }

        /// <summary>
        /// Called when <see cref="Enabled"/> changes. A button with content of its own changes how it looks here (see
        /// <see cref="ForEnabled"/>).
        /// </summary>
        protected virtual void EnabledChanged()
        {
        }

        /// <summary>The color to draw content in: the one given, faded while the button is disabled.</summary>
        protected UIColor ForEnabled(in UIColor color)
        {
            return enabled ? color : color.MultiplyAlpha(DisabledOpacity);
        }

        public UIElement PressedElement
        {
            get => pressedElement;
            
            set
            {
                pressedElement = value;

                if ((pressedElement != null) && !ContentBounds.IsEmpty)
                    pressedElement.SetBounds(ContentBounds, this);

                if (IsPressed)
                    Child = pressedElement;
            }
        }

        public UIElement UnpressedElement
        {
            get => unpressedElement;

            set
            {
                unpressedElement = value;

                if ((unpressedElement != null) && !ContentBounds.IsEmpty)
                    unpressedElement.SetBounds(ContentBounds, this);

                if (!IsPressed)
                    Child = unpressedElement;
            }
        }

        public void SetPressed(bool pressed)
        {
            if (this.IsPressed != pressed)
                Toggle();
        }

        public void Toggle()
        {
            IsPressed = !IsPressed;

            UIElement shown = IsPressed ? pressedElement : unpressedElement;

            // A different element is laid out; the same one (restyled in StateChanged, as a FrameButton's) only redrawn
            if (shown != Child)
            {
                Child = shown;

                UpdateContentLayout();
            }
            else
            {
                InvalidateVisual();
            }

            StateChanged();
        }

        /// <summary>
        /// Called when <see cref="IsPressed"/> changes. A button whose pressed and unpressed elements are the same one
        /// can restyle it here instead.
        /// </summary>
        protected virtual void StateChanged()
        {
        }

        protected override void GetContentSize(out float width, out float height)
        {
            float pressedWidth;
            float pressedHight;

            pressedElement.GetSize(out pressedWidth, out pressedHight);

            float unpressedWidth;
            float unpressedHight;

            unpressedElement.GetSize(out unpressedWidth, out unpressedHight);

            width = Math.Max(pressedWidth, unpressedWidth);
            height = Math.Max(pressedHight, unpressedHight);
        }

        public override bool HandleTouch(in Touch touch)
        {
            // Taken, so it doesn't go on to what's behind the button
            if (!enabled)
                return true;

            switch (touch.TouchState)
            {
                case ETouchState.Pressed:
                    if (IsToggleButton)
                    {
                        Toggle();

                        if (ClickAction != null)
                            ClickAction();

                        if (PressAction != null)
                            PressAction();
                    }
                    else
                    {
                        if (!IsPressed)
                        {
                            CaptureTouch(touch);

                            trackingPress = true;

                            Toggle();

                            if (PressAction != null)
                                PressAction();
                        }
                    }
                    break;
                case ETouchState.Moved:
                case ETouchState.Held:
                    // Pressed only while over the button.
                    if (trackingPress && !ClickWhenReleasedOutside)
                        SetPressed(LayoutBounds.Contains(touch.Position));
                    break;
                case ETouchState.Released:
                    if (!IsToggleButton)
                    {
                        ReleaseTouch();

                        bool click = trackingPress && (ClickWhenReleasedOutside || LayoutBounds.Contains(touch.Position));

                        trackingPress = false;

                        if (IsPressed)
                            Toggle();

                        if (click && (ClickAction != null))
                            ClickAction();
                    }
                    break;
                case ETouchState.Invalid:
                    // The press was lost: no click.
                    if (trackingPress)
                    {
                        ReleaseTouch();

                        trackingPress = false;

                        SetPressed(false);
                    }
                    break;
            }

            if ((DoubleClickAction != null) && (IsDoubleTap(touch, this)))
            {
                DoubleClickAction();
            }

            return true;
        }
    }

    /// <summary>
    /// A button drawn in a <see cref="Frame"/> around its content, which is both its pressed and unpressed element.
    /// Its states only change the frame's colors: the fill takes the theme's active color while pressed (or toggled
    /// on), the border the accent color when the mouse is over it. A primary button (a dialog's default, such as OK)
    /// always has the accent border. The base of <see cref="TextButton"/> and <see cref="ImageButton"/>; use it
    /// directly for other content.
    /// </summary>
    public class FrameButton : Button
    {
        Frame frame;
        bool primary;

        public FrameButton()
            : this(null)
        {
        }

        public FrameButton(UIElement content)
        {
            // Fills the button, also when the button is stretched
            frame = new Frame(content)
            {
                HorizontalAlignment = EHorizontalAlignment.Stretch,
                VerticalAlignment = EVerticalAlignment.Stretch
            };

            PressedElement = frame;
            UnpressedElement = frame;

            UpdateColors();
        }

        public override EVerticalAlignment DefaultVerticalAlignment
        {
            get { return EVerticalAlignment.Center; }
        }

        public override bool CanMatchAutoSize
        {
            get { return true; }
        }

        /// <summary>The frame the content is in, for example to change its padding.</summary>
        public Frame Frame
        {
            get { return frame; }
        }

        /// <summary>What's in the button's frame.</summary>
        public UIElement Content
        {
            get { return frame.Content; }

            set
            {
                frame.Content = value;

                UpdateContentLayout();
            }
        }

        /// <summary>A dialog's default button: always the accent border.</summary>
        public bool Primary
        {
            get { return primary; }

            set
            {
                primary = value;

                UpdateColors();
            }
        }

        protected override void StateChanged()
        {
            base.StateChanged();

            UpdateColors();
        }

        protected override void EnabledChanged()
        {
            base.EnabledChanged();

            UpdateColors();
        }

        // The colors for the mouse over it or not: a changed color makes the frame dirty (a primary button, always in
        // the accent color, doesn't change)
        public override void HandleMouseOverChanged(bool isOver, in Vector2 lastPosition, in Vector2 position)
        {
            UpdateColors();
        }

        /// <summary>
        /// Sets the frame's colors for the button's state (pressed, mouse over, primary, enabled). Called when it's built and
        /// when one of them changes (a changed color makes the frame dirty). An override only sets colors; layout
        /// changes for a state go in <see cref="StateChanged"/>.
        /// </summary>
        protected virtual void UpdateColors()
        {
            UITheme theme = Layout.Current.Theme;

            if (!Enabled)
            {
                // A toggle that's on still shows it, less strongly
                frame.FillColor = IsPressed ? UIColor.Lerp(theme.Surface, theme.Active, 0.5f) : theme.Surface;
                frame.BorderColor = theme.Border;

                return;
            }

            frame.FillColor = IsPressed ? theme.Active : theme.Surface;
            frame.BorderColor = (IsMouseOver || primary) ? theme.Accent : theme.Border;
        }
    }

    /// <summary>A <see cref="FrameButton"/> with text, centered.</summary>
    public class TextButton : FrameButton
    {
        const float TextMarginX = 9;

        TextBlock textBlock;
        UIColor textColor;

        public TextButton()
            : this("", null)
        {
        }

        public TextButton(string text)
            : this(text, null)
        {
        }

        public TextButton(string text, Action clickAction)
        {
            textBlock = new TextBlock
            {
                HorizontalAlignment = EHorizontalAlignment.Center,
                VerticalAlignment = EVerticalAlignment.Center,
                Margin = new LayoutPadding(TextMarginX, 0)
            };

            textColor = textBlock.TextColor;

            Content = textBlock;

            Text = text;
            ClickAction = clickAction;
        }

        public string Text
        {
            get { return textBlock.Text; }

            set
            {
                if (value == textBlock.Text)
                    return;

                textBlock.Text = value;

                UpdateContentLayout();
            }
        }

        public UIColor TextColor
        {
            get { return textColor; }

            set
            {
                textColor = value;

                textBlock.TextColor = ForEnabled(textColor);
            }
        }

        protected override void EnabledChanged()
        {
            base.EnabledChanged();

            textBlock.TextColor = ForEnabled(textColor);
        }

        public UIFont TextFont
        {
            get { return textBlock.TextFont; }

            set
            {
                textBlock.TextFont = value;

                UpdateContentLayout();
            }
        }
    }

    /// <summary>
    /// A toggle <see cref="TextButton"/> showing one text while it's on (pressed) and another while off. On, it's
    /// filled in the active color, unless <see cref="HighlightOn"/> is false.
    /// </summary>
    public class TextToggleButton : TextButton
    {
        string pressedText;
        string unpressedText;
        bool highlightOn = true;

        public TextToggleButton()
            : this("", "")
        {
        }

        public TextToggleButton(string pressedText, string unpressedText)
            : this(pressedText, unpressedText, highlightOn: true)
        {
        }

        public TextToggleButton(string pressedText, string unpressedText, bool highlightOn)
        {
            IsToggleButton = true;

            this.pressedText = pressedText;
            this.unpressedText = unpressedText;
            this.highlightOn = highlightOn;

            ShowText();

            UpdateColors();
        }

        /// <summary>
        /// Whether the button is filled in the active color while on (the default). False for a choice between two
        /// values where neither is "on" (left or right handed): both look alike, and only the text changes.
        /// </summary>
        public bool HighlightOn
        {
            get { return highlightOn; }

            set
            {
                highlightOn = value;

                UpdateColors();
            }
        }

        public string PressedText
        {
            get { return pressedText; }

            set
            {
                pressedText = value;

                ShowText();
            }
        }

        public string UnpressedText
        {
            get { return unpressedText; }

            set
            {
                unpressedText = value;

                ShowText();
            }
        }

        protected override void StateChanged()
        {
            base.StateChanged();

            ShowText();
        }

        void ShowText()
        {
            Text = IsPressed ? pressedText : unpressedText;
        }

        // Each color is set once (a color set back and forth would make the button dirty each time)
        protected override void UpdateColors()
        {
            if (highlightOn)
            {
                base.UpdateColors();

                return;
            }

            UITheme theme = Layout.Current.Theme;

            Frame.FillColor = theme.Surface;
            Frame.BorderColor = (Enabled && (IsMouseOver || Primary)) ? theme.Accent : theme.Border;
        }
    }

    /// <summary>A <see cref="FrameButton"/> with an image, centered, in the theme's text color.</summary>
    public class ImageButton : FrameButton
    {
        ImageElement imageElement;
        UIColor imageColor;

        public ImageButton(string imageName)
            : this(Layout.Current.GetImage(imageName))
        {
        }

        public ImageButton(UIImage image)
        {
            imageColor = Layout.Current.Theme.Text;

            imageElement = new ImageElement(image)
            {
                HorizontalAlignment = EHorizontalAlignment.Center,
                VerticalAlignment = EVerticalAlignment.Center,
                Color = imageColor
            };

            Content = imageElement;
        }

        public UIImage Image
        {
            get { return imageElement.Image; }

            set
            {
                if (value == imageElement.Image)
                    return;

                imageElement.Image = value;

                UpdateContentLayout();
            }
        }

        public UIColor ImageColor
        {
            get { return imageColor; }

            set
            {
                imageColor = value;

                imageElement.Color = ForEnabled(imageColor);
            }
        }

        protected override void EnabledChanged()
        {
            base.EnabledChanged();

            imageElement.Color = ForEnabled(imageColor);
        }
    }

    /// <summary>A toggle <see cref="ImageButton"/> showing one image while it's on (pressed) and another while off.</summary>
    public class ImageToggleButton : ImageButton
    {
        UIImage pressedImage;
        UIImage unpressedImage;

        public ImageToggleButton(string pressedImageName, string unpressedImageName)
            : this(Layout.Current.GetImage(pressedImageName), Layout.Current.GetImage(unpressedImageName))
        {
        }

        public ImageToggleButton(UIImage pressedImage, UIImage unpressedImage)
            : base(unpressedImage)
        {
            IsToggleButton = true;

            this.pressedImage = pressedImage;
            this.unpressedImage = unpressedImage;
        }

        protected override void StateChanged()
        {
            base.StateChanged();

            Image = IsPressed ? pressedImage : unpressedImage;
        }
    }
}
