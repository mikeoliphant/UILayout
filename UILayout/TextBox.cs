using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace UILayout
{
    /// <summary>
    /// A box for typing a line of text: a <see cref="Frame"/> around the text and its cursor. The border takes the
    /// accent color while it has focus (it gets it when clicked, or from <see cref="Focus"/>) and when the mouse is over
    /// it. Enter calls <see cref="EnterAction"/> and gives up the focus. Ctrl+V pastes the clipboard's text, as one line.
    /// </summary>
    public class TextBox : Frame
    {
        const float TextMarginX = 4;
        const float TextMarginY = 2;

        Editor editor;

        public TextBox(int maxSize)
        {
            HorizontalAlignment = EHorizontalAlignment.Stretch;
            VerticalAlignment = EVerticalAlignment.Center;

            editor = new Editor(this, maxSize)
            {
                HorizontalAlignment = EHorizontalAlignment.Stretch,
                VerticalAlignment = EVerticalAlignment.Center,
                Margin = new LayoutPadding(TextMarginX, TextMarginY)
            };

            Content = editor;
        }

        public UIColor TextColor
        {
            get { return editor.TextColor; }
            set { editor.TextColor = value; }
        }

        public UIFont TextFont
        {
            get { return editor.TextFont; }
            set { editor.TextFont = value; }
        }

        public int InsertPosition
        {
            get { return editor.InsertPosition; }
        }

        public Action EnterAction
        {
            get { return editor.EnterAction; }
            set { editor.EnterAction = value; }
        }

        /// <summary>
        /// What the text is for ("Server"): the title of the system's text input dialog, where typing goes through one
        /// (Android: a tap on the box opens it).
        /// </summary>
        public string Prompt { get; set; } = "";

        public bool HasFocus
        {
            get { return editor.HasFocus; }
        }

        public string GetText()
        {
            return editor.GetText();
        }

        public void SetText(string text)
        {
            editor.SetText(text);
        }

        public ReadOnlySpan<char> GetTextSpan()
        {
            return editor.GetTextSpan();
        }

        public void Focus()
        {
            editor.Focus();
        }

        // The border for the mouse over it or not (a changed color makes the frame dirty)
        public override void HandleMouseOverChanged(bool isOver, in Vector2 lastPosition, in Vector2 position)
        {
            UpdateColors();
        }

        // Called as the mouse or focus comes or goes (the editor tells it of focus)
        void UpdateColors()
        {
            UITheme theme = Layout.Current.Theme;

            BorderColor = (editor.HasFocus || IsMouseOver) ? theme.Accent : theme.Border;
        }

        public override bool HandleTouch(in Touch touch)
        {
            // Anywhere in the frame, also its edge around the text.
            return editor.HandleTouch(touch);
        }

        // The text and its cursor (drawn here, a plain leaf).
        class Editor : UIElement
        {
            UIColor textColor;

            // A changed color is redrawn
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

            public int InsertPosition { get; private set; } = 0;
            public Action EnterAction { get; set; } = null;

            List<char> text = new();

            // The part of the text that shows (the end is exclusive)
            int startDrawChar = 0;
            int endDrawChar = 0;

            RectF cursorRect;
            float blinkSecs = 0;
            int maxSize;
            TextBox owner;

            public Editor(TextBox owner, int maxSize)
            {
                this.owner = owner;
                this.maxSize = maxSize;

                TextFont = Layout.Current.Theme.Font;
                TextColor = Layout.Current.Theme.Text;
            }

            // The layout's keyboard focus: one element has it at a time
            public bool HasFocus
            {
                get { return Layout.Current.FocusedElement == this; }
            }

            public string GetText()
            {
                return new string(CollectionsMarshal.AsSpan<char>(text));
            }

            public void SetText(string text)
            {
                this.text.Clear();

                if (!string.IsNullOrEmpty(text))
                    this.text.AddRange(text);

                startDrawChar = 0;
                endDrawChar = 0;
                InsertPosition = this.text.Count;

                if (LayoutBounds.Width > 0)
                    UpdateCursor();
            }

            public ReadOnlySpan<char> GetTextSpan()
            {
                return CollectionsMarshal.AsSpan<char>(text);
            }

            public void Focus()
            {
                Layout.Current.SetFocus(this);
            }

            // The cursor shows (from the start of a blink) or goes, and the box's border changes
            public override void HandleFocusChanged(bool hasFocus)
            {
                if (hasFocus)
                    blinkSecs = 0;

                Layout.Current.AddDirtyRect(cursorRect);

                owner.UpdateColors();
            }

            protected override void GetContentSize(out float width, out float height)
            {
                // No width of its own (it takes the room it's given), and a line of text's height (as a TextBlock, so
                // they line up side by side), also when empty.
                TextFont.MeasureString("Ag", out _, out height);

                width = 0;
            }

            public override void UpdateContentLayout()
            {
                base.UpdateContentLayout();

                UpdateCursor();
            }

            // Whether that part of the text (the end is exclusive) fits in the box
            bool Fits(int start, int end)
            {
                TextFont.MeasureString(CollectionsMarshal.AsSpan<char>(text).Slice(start, end - start), out float width, out _);

                return width < ContentBounds.Width;
            }

            void AddChar(char c)
            {
                text.Insert(InsertPosition, c);
                InsertPosition++;

                UpdateCursor();
            }

            void RemoveCharAt(int position)
            {
                if ((position < 0) || (position >= text.Count))
                    return;

                text.RemoveAt(position);

                if (InsertPosition > position)
                    InsertPosition--;

                UpdateCursor();
            }

            void MoveTo(int position)
            {
                if ((position < 0) || (position > text.Count) || (position == InsertPosition))
                    return;

                InsertPosition = position;

                UpdateCursor();
            }

            // The clipboard's text at the cursor, as much as there is room for. Line breaks, other control characters
            // and what the font doesn't have are left out, as when typing.
            void Paste()
            {
                string pasted = Layout.Current.GetClipboardText();

                if (string.IsNullOrEmpty(pasted))
                    return;

                List<char> chars = new();

                foreach (char c in pasted)
                {
                    if ((text.Count + chars.Count) >= maxSize)
                        break;

                    if (!char.IsControl(c) && TextFont.HasGlyph(c))
                        chars.Add(c);
                }

                text.InsertRange(InsertPosition, chars);
                InsertPosition += chars.Count;

                blinkSecs = 0;

                UpdateCursor();
            }

            // After the text, the cursor or the size changed: the part of the text that shows always has the cursor in
            // it, moves only as far as it has to, and fills the box where there's text for it.
            void UpdateCursor()
            {
                // The cursor is off the start: a few characters before it show too
                if (InsertPosition < startDrawChar)
                    startDrawChar = Math.Max(InsertPosition - 5, 0);

                // The furthest back it can start with the cursor still in the box
                int firstStart = InsertPosition;

                while ((firstStart > startDrawChar) && Fits(firstStart - 1, InsertPosition))
                    firstStart--;

                startDrawChar = firstStart;

                // As much after the cursor as there is room for
                endDrawChar = InsertPosition;

                while ((endDrawChar < text.Count) && Fits(startDrawChar, endDrawChar + 1))
                    endDrawChar++;

                // Room left after the end of the text: more of what's before
                if (endDrawChar == text.Count)
                {
                    while ((startDrawChar > 0) && Fits(startDrawChar - 1, endDrawChar))
                        startDrawChar--;
                }

                float width;
                float height;

                TextFont.MeasureString(CollectionsMarshal.AsSpan<char>(text).Slice(startDrawChar, InsertPosition - startDrawChar), out width, out height);

                cursorRect.X = ContentBounds.X + width + 1;
                cursorRect.Y = ContentBounds.Y + 2;
                cursorRect.Width = Math.Max(1, TextFont.TextHeight / 12.0f);
                cursorRect.Height = ContentBounds.Height - 4;

                // The text or where the cursor is changed: redrawn
                InvalidateVisual();
            }

            // The cursor blinks while it has focus (twice a second); redrawn when it turns on or off
            void Blink()
            {
                bool wasOn = CursorOn;

                blinkSecs += Layout.Current.SecondsElapsed;

                if (CursorOn != wasOn)
                    Layout.Current.AddDirtyRect(cursorRect);
            }

            bool CursorOn => (((int)(blinkSecs * 2)) % 2) == 0;

            int FindInsertPosition(float relativeX)
            {
                if (text.Count == 0)
                    return 0;

                float width;
                float height;

                InsertPosition = startDrawChar;

                while (InsertPosition < endDrawChar)
                {
                    TextFont.MeasureString(CollectionsMarshal.AsSpan<char>(text).Slice(startDrawChar, InsertPosition - startDrawChar), out width, out height);

                    if (width > relativeX)
                    {
                        break;
                    }

                    InsertPosition++;
                }

                UpdateCursor();

                return InsertPosition;
            }

            public override bool HandleTextInput(char c)
            {
                if (!HasFocus)
                    return false;

                blinkSecs = 0;

                if (text.Count < maxSize)
                {
                    if (TextFont.HasGlyph(c))
                    {
                        AddChar(c);
                    }
                }

                return true;
            }

#if ANDROID
            // Text from the system's input dialog: set on its thread, taken on the layout's (HandleInput)
            string keyboardText;

            // No keys reach the layout: the system's dialog takes the text (null if cancelled)
            void ShowKeyboardInput()
            {
                Layout.Current.GetKeyboardInputAsync(owner.Prompt ?? "", GetText()).ContinueWith(task =>
                {
                    if (task.Result != null)
                        System.Threading.Volatile.Write(ref keyboardText, task.Result);
                });
            }
#endif

            public override void HandleInput(InputManager inputManager)
            {
#if ANDROID
                string newText = System.Threading.Interlocked.Exchange(ref keyboardText, null);

                if (newText != null)
                    SetText((newText.Length > maxSize) ? newText.Substring(0, maxSize) : newText);
#endif

                if (!HasFocus)
                {
                    base.HandleInput(inputManager);

                    return;
                }

                Blink();

                if (inputManager.WasPressed("TextLeft"))
                {
                    MoveTo(InsertPosition - 1);
                }
                else if (inputManager.WasPressed("TextRight"))
                {
                    MoveTo(InsertPosition + 1);
                }
                else if (inputManager.WasPressed("TextHome"))
                {
                    MoveTo(0);
                }
                else if (inputManager.WasPressed("TextEnd"))
                {
                    MoveTo(text.Count);
                }
                else if (inputManager.WasPressed("TextDelete"))
                {
                    RemoveCharAt(InsertPosition - 1);
                }
                else if (inputManager.WasPressed("TextDeleteForward"))
                {
                    RemoveCharAt(InsertPosition);
                }
                else if (inputManager.WasPressed("TextPaste") && !inputManager.IsKeyDown(InputKey.RightAlt))
                {
                    // Not with the right Alt: Windows reports AltGr, which types characters, as Ctrl+Alt
                    Paste();
                }
                else if (inputManager.WasPressed("TextEnter"))
                {
                    // Done editing: focus goes first, so the action can give it to something else (a next field)
                    Layout.Current.SetFocus(null);

                    if (EnterAction != null)
                        EnterAction();
                }
            }

            public override bool HandleTouch(in Touch touch)
            {
                if (touch.TouchState == ETouchState.Pressed)
                {
                    Focus();

                    InsertPosition = FindInsertPosition(touch.Position.X - ContentBounds.X);

#if ANDROID
                    ShowKeyboardInput();
#endif

                    return true;
                }

                return base.HandleTouch(touch);
            }

            protected override void DrawContents()
            {
                base.DrawContents();

                Layout.Current.GraphicsContext.DrawText(CollectionsMarshal.AsSpan<char>(text).Slice(startDrawChar, endDrawChar - startDrawChar), TextFont, ContentBounds.X, ContentBounds.Y, TextColor);

                // The blink moves on in input (Blink), not here: drawn or not, it keeps time
                if (HasFocus && CursorOn)
                    Layout.Current.GraphicsContext.DrawRectangle(cursorRect, TextColor);
            }
        }
    }
}
