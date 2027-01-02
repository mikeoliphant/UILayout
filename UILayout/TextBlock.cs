using System;
using System.Text;

namespace UILayout
{
    public static class StringBuilderExtensions
    {
        static char[] numberBuffer = new char[16];  // Not thread safe - should find a better way

        public static StringBuilder AppendNumber(this StringBuilder stringBuilder, int number)
        {
            return stringBuilder.AppendNumber(number, 0);
        }

        public static StringBuilder AppendNumber(this StringBuilder stringBuilder, int number, int minDigits)
        {
            if (number < 0)
            {
                stringBuilder.Append('-');
                number = -number;
            }

            int index = 0;

            do
            {
                int digit = number % 10;
                numberBuffer[index] = (char)('0' + digit);
                number /= 10;
                ++index;
            }
            while (number > 0 || index < minDigits);

            for (--index; index >= 0; --index)
            {
                stringBuilder.Append(numberBuffer[index]);
            }

            return stringBuilder;
        }
    }

    /// <summary>A line (or lines) of text, in the theme's font and text color.</summary>
    public class TextBlock : UIElement
    {
        string text;

        /// <summary>
        /// The text. A change is redrawn; its size follows the text, so the caller lays it out again when that can
        /// change.
        /// </summary>
        public string Text
        {
            get { return text; }

            set
            {
                if (value == text)
                    return;

                text = value;

                InvalidateVisual();
            }
        }

        UIColor textColor;

        /// <summary>The text's color. A changed color is redrawn.</summary>
        public UIColor TextColor
        {
            get { return textColor; }

            set
            {
                if (textColor == value)
                    return;

                textColor = value;

                InvalidateVisual();
            }
        }

        public UIFont TextFont { get; set; }

        public TextBlock()
        {
            TextFont = Layout.Current.Theme.Font;
            TextColor = Layout.Current.Theme.Text;
        }

        public TextBlock(string text)
            : this()
        {
            Text = text;
        }

        protected override void GetContentSize(out float width, out float height)
        {
            if (string.IsNullOrEmpty(Text))
            {
                width = 0;
                height = 0;
            }
            else
            {
                float textWidth = 0;
                float textHeight = 0;

                TextFont.MeasureString(Text, out textWidth, out textHeight);

                width = textWidth;
                height = textHeight;
            }
        }

        protected override void DrawContents()
        {
            base.DrawContents();

            Layout.Current.GraphicsContext.DrawText(Text, TextFont, ContentBounds.X, ContentBounds.Y, TextColor);
        }
    }

    public class StringBuilderTextBlock : UIElement
    {
        public StringBuilder StringBuilder { get; set; }

        UIColor textColor;

        /// <summary>The text's color. A changed color is redrawn.</summary>
        public UIColor TextColor
        {
            get { return textColor; }

            set
            {
                if (textColor == value)
                    return;

                textColor = value;

                InvalidateVisual();
            }
        }

        public UIFont TextFont { get; set; }

        public StringBuilderTextBlock()
        {
            TextFont = Layout.Current.Theme.Font;
            TextColor = Layout.Current.Theme.Text;

            StringBuilder = new StringBuilder();
        }

        public StringBuilderTextBlock(string text)
            : this()
        {
            StringBuilder = new StringBuilder(text);
        }

        protected override void GetContentSize(out float width, out float height)
        {
            if (StringBuilder.Length == 0)
            {
                width = 0;
                height = 0;
            }
            else
            {
                float textWidth = 0;
                float textHeight = 0;

                TextFont.MeasureString(StringBuilder, out textWidth, out textHeight);

                width = textWidth;
                height = textHeight;
            }
        }

        protected override void DrawContents()
        {
            base.DrawContents();

            Layout.Current.GraphicsContext.DrawText(StringBuilder, TextFont, ContentBounds.X, ContentBounds.Y, TextColor);
        }
    }

    /// <summary>Which end of a text goes when it's cut short (<see cref="FittedTextBlock.CutPosition"/>).</summary>
    public enum ETextCutPosition
    {
        /// <summary>The end: "A long line of..."</summary>
        End,
        /// <summary>The start, for text whose end says most, as a file's path: "...\Recordings\Guitar.wav"</summary>
        Start
    }

    /// <summary>
    /// Text that's cut short with "..." when it doesn't fit its width. Its size is the whole text's, so layout gives it
    /// the room it wants when there is some; it draws the shortened text when there isn't. Give it a stretched alignment
    /// to be cut to the room available. To take only the room others leave (so the whole text doesn't widen what it's
    /// in, a window sized to its content for one), turn off <see cref="RequestTextWidth"/>.
    /// </summary>
    public class FittedTextBlock : UIElement
    {
        string text = "";
        string fitted = "";
        float fittedWidth = -1;
        float fittedTextWidth;

        public FittedTextBlock()
        {
            TextColor = Layout.Current.Theme.Text;
            TextFont = Layout.Current.Theme.Font;
        }

        /// <summary>
        /// The text. A change is redrawn (fitted again as it's drawn). Stretched, its size doesn't depend on the text, so
        /// there is nothing to lay out; otherwise the caller lays it out again, as it takes the text's width.
        /// </summary>
        public string Text
        {
            get { return text; }

            set
            {
                if (value == text)
                    return;

                text = value ?? "";
                fittedWidth = -1;

                InvalidateVisual();
            }
        }

        UIColor textColor;

        /// <summary>The text's color. A changed color is redrawn.</summary>
        public UIColor TextColor
        {
            get { return textColor; }

            set
            {
                if (textColor == value)
                    return;

                textColor = value;

                InvalidateVisual();
            }
        }

        public UIFont TextFont { get; set; }

        /// <summary>
        /// Where the (fitted) text sits across the element's width: Left (the default), Center or Right. Stretch and
        /// Absolute have no meaning for text and act as Left.
        /// </summary>
        public EHorizontalAlignment TextAlignment { get; set; } = EHorizontalAlignment.Left;

        /// <summary>
        /// Whether it asks layout for the whole text's width (the default). Off, it asks for none and is cut to the room
        /// it's given: stretch it, or it has no width.
        /// </summary>
        public bool RequestTextWidth { get; set; } = true;

        ETextCutPosition cutPosition = ETextCutPosition.End;

        /// <summary>Which end of the text is cut when it doesn't fit: the end (the default), or the start. A change is
        /// redrawn.</summary>
        public ETextCutPosition CutPosition
        {
            get { return cutPosition; }

            set
            {
                if (cutPosition == value)
                    return;

                cutPosition = value;
                fittedWidth = -1;

                InvalidateVisual();
            }
        }

        /// <summary>Whether the text is cut short to fit the room it has (as laid out).</summary>
        public bool IsCut
        {
            get
            {
                UpdateFitted();

                return fitted != text;
            }
        }

        /// <summary>
        /// Whether the whole text shows as its tooltip while it's cut short (the default; a <see cref="UIElement.ToolTip"/> set
        /// on it shows instead).
        /// </summary>
        public bool ShowCutTextToolTip { get; set; } = true;

        public override string GetToolTip()
        {
            if (ToolTip != null)
                return ToolTip;

            return (ShowCutTextToolTip && IsCut) ? text : null;
        }

        protected override void GetContentSize(out float width, out float height)
        {
            if (RequestTextWidth)
                TextFont.MeasureString(text, out width, out _);
            else
                width = 0;

            // As high as a TextBlock with the text (so they line up side by side); when empty, as a line of text.
            if (text.Length > 0)
                TextFont.MeasureString(text, out _, out height);
            else
                height = TextFont.GlyphHeight;
        }

        // The text cut to the width it has, fitted again when the width or the text changed
        void UpdateFitted()
        {
            if (ContentBounds.Width == fittedWidth)
                return;

            fittedWidth = ContentBounds.Width;
            fitted = Fit(text, fittedWidth);

            TextFont.MeasureString(fitted, out fittedTextWidth, out _);
        }

        protected override void DrawContents()
        {
            base.DrawContents();

            UpdateFitted();

            float x = ContentBounds.X;

            if (TextAlignment == EHorizontalAlignment.Center)
                x += (ContentBounds.Width - fittedTextWidth) / 2;
            else if (TextAlignment == EHorizontalAlignment.Right)
                x += ContentBounds.Width - fittedTextWidth;

            Layout.Current.GraphicsContext.DrawText(fitted, TextFont, x, ContentBounds.Y, TextColor);
        }

        // The text, cut with "..." to fit the width.
        string Fit(string full, float width)
        {
            TextFont.MeasureString(full, out float fullWidth, out _);

            if (fullWidth <= width)
                return full;

            for (int length = full.Length - 1; length > 0; length--)
            {
                string cut = (cutPosition == ETextCutPosition.Start) ?
                    ("..." + full.Substring(full.Length - length)) : (full.Substring(0, length) + "...");

                TextFont.MeasureString(cut, out float cutWidth, out _);

                if (cutWidth <= width)
                    return cut;
            }

            return "";
        }
    }
}
