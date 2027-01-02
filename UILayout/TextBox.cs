using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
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
    /// it. Enter calls <see cref="EnterAction"/> and gives up the focus. Dragging the mouse selects text, a
    /// double-click a word; Ctrl+C and Ctrl+X copy and cut it, and Ctrl+V pastes the clipboard's text, as one line.
    /// </summary>
    public class TextBox : Frame
    {
        const float TextMarginX = 4;
        const float TextMarginY = 2;

        Editor editor;

        public TextBox(int maxSize)
        {
            HorizontalAlignment = EHorizontalAlignment.Stretch;
            VerticalAlignment = EVerticalAlignment.Auto;

            editor = new Editor(this, maxSize)
            {
                HorizontalAlignment = EHorizontalAlignment.Stretch,
                VerticalAlignment = EVerticalAlignment.Center,
                // Not a margin: the cursor before the first letter is in it
                Padding = new LayoutPadding(TextMarginX, TextMarginY)
            };

            Content = editor;
        }

        public override EVerticalAlignment DefaultVerticalAlignment
        {
            get { return EVerticalAlignment.Center; }
        }

        public override bool CanMatchAutoSize
        {
            get { return true; }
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

            // The selected text is what's between here and the cursor (none when they are the same)
            int selectionAnchor = 0;
            UIColor selectionColor;

            // While dragging a selection: where the mouse is, from the start of the text's room, and the time to the
            // next character when it's off an end
            float dragX;
            float dragScrollSecs = 0;

            // The last press, for a double-click (none if it became a drag)
            const float MaxDoubleClickSecs = 0.5f;
            const float MaxDoubleClickDistance = 5;
            long lastPressTime = 0;
            Vector2 lastPressPosition;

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
                selectionColor = Layout.Current.Theme.Active;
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
                selectionAnchor = InsertPosition;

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
                else
                    selectionAnchor = InsertPosition;

                InvalidateVisual();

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

            bool HasSelection => (selectionAnchor != InsertPosition);
            int SelectionStart => Math.Min(selectionAnchor, InsertPosition);
            int SelectionEnd => Math.Max(selectionAnchor, InsertPosition);

            // Moves the cursor, to an end of the text at most: dropping the selection, or changing how far it goes
            void MoveTo(int position, bool select = false)
            {
                position = Math.Clamp(position, 0, text.Count);

                if ((position == InsertPosition) && (select || !HasSelection))
                    return;

                InsertPosition = position;

                if (!select)
                    selectionAnchor = position;

                UpdateCursor();
            }

            void SelectAll()
            {
                MoveTo(0);
                MoveTo(text.Count, select: true);
            }

            // Every edit is one of these two: the cursor ends up after it, with nothing selected
            void RemoveText(int start, int end)
            {
                start = Math.Max(start, 0);
                end = Math.Min(end, text.Count);

                if (start >= end)
                    return;

                text.RemoveRange(start, end - start);

                InsertPosition = start;
                selectionAnchor = start;

                UpdateCursor();
            }

            // In place of the selected text; as much as there is room for, without control characters (line breaks) and
            // what the font doesn't have. Nothing changes if that leaves nothing.
            void InsertText(ReadOnlySpan<char> newText)
            {
                int room = maxSize - (text.Count - (SelectionEnd - SelectionStart));
                int position = SelectionStart;
                bool inserted = false;

                foreach (char c in newText)
                {
                    if (room <= 0)
                        break;

                    if (char.IsControl(c) || !TextFont.HasGlyph(c))
                        continue;

                    if (!inserted)
                    {
                        RemoveText(SelectionStart, SelectionEnd);

                        inserted = true;
                    }

                    text.Insert(position, c);

                    position++;
                    room--;
                }

                if (!inserted)
                    return;

                InsertPosition = position;
                selectionAnchor = position;
                blinkSecs = 0;

                UpdateCursor();
            }

            // Returns whether the selected text is on the clipboard now. With nothing selected, the clipboard keeps what
            // it has.
            bool Copy()
            {
                if (!HasSelection)
                    return false;

                return Layout.Current.SetClipboardText(
                    new string(CollectionsMarshal.AsSpan<char>(text).Slice(SelectionStart, SelectionEnd - SelectionStart)));
            }

            void Cut()
            {
                // Not lost if it couldn't be copied
                if (Copy())
                    RemoveText(SelectionStart, SelectionEnd);
            }

            void Paste()
            {
                InsertText(Layout.Current.GetClipboardText());
            }

            // After the text, the cursor or the size changed: the part of the text that shows always has the cursor in
            // it, moves only as far as it has to, and fills the box where there's text for it.
            void UpdateCursor()
            {
                // The cursor is off the start: a few characters before it show too (dragging, they come one at a time)
                if (InsertPosition < startDrawChar)
                    startDrawChar = Math.Max(InsertPosition - (HaveTouchCapture ? 0 : 5), 0);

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

                PlaceCursor();

                // The text or where the cursor is changed: redrawn
                InvalidateVisual();
            }

            // The space between two letters is at the end of the first one's image: the cursor goes there, right before the
            // next letter. After the last letter, it's in the middle of where the next would start, to stay clear of it.
            void PlaceCursor()
            {
                float scale = Layout.Current.TotalScale;
                float width = Math.Max(1, MathF.Round(TextFont.TextHeight / 12.0f * scale));

                // Letters are drawn at whole units
                float next = MathF.Round((int)(ContentBounds.X + GetNextTextX(InsertPosition)) * scale);

                bool isAtEnd = (InsertPosition == text.Count);
                float left = isAtEnd ? (next - MathF.Floor(width / 2)) : (next - width - MathF.Floor(scale / 2));

                cursorRect.X = left / scale;
                cursorRect.Y = ContentBounds.Y + 2;
                cursorRect.Width = width / scale;
                cursorRect.Height = ContentBounds.Height - 4;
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

            // Where a character that shows starts, from the start of the text's room
            float GetTextX(int position)
            {
                TextFont.MeasureString(CollectionsMarshal.AsSpan<char>(text).Slice(startDrawChar, position - startDrawChar), out float width, out _);

                return width;
            }

            // As GetTextX, with the spacing and kerning between the character and the one before it
            float GetNextTextX(int position)
            {
                if ((position == startDrawChar) || (position == text.Count))
                    return GetTextX(position);

                TextFont.MeasureString(CollectionsMarshal.AsSpan<char>(text).Slice(position, 1), out float width, out _);

                return GetTextX(position + 1) - width;
            }

            // The place between characters that show nearest to x (as GetTextX)
            int FindPosition(float x)
            {
                float left = 0;

                for (int i = startDrawChar; i < endDrawChar; i++)
                {
                    float right = GetTextX(i + 1);

                    if (x < ((left + right) / 2))
                        return i;

                    left = right;
                }

                return endDrawChar;
            }

            // Whether a press is the second of a double-click (a third is a first again)
            bool IsDoubleClick(in Vector2 position)
            {
                bool isDouble = (lastPressTime != 0) &&
                    (Stopwatch.GetElapsedTime(lastPressTime).TotalSeconds < MaxDoubleClickSecs) &&
                    (Vector2.Distance(position, lastPressPosition) < MaxDoubleClickDistance);

                lastPressTime = isDouble ? 0 : Stopwatch.GetTimestamp();
                lastPressPosition = position;

                return isDouble;
            }

            // Selects the word at x (as GetTextX): the letters, digits and underscores together there, or the spaces,
            // or the other characters (a path's separator). Past the text, its last word.
            void SelectWord(float x)
            {
                if (startDrawChar == endDrawChar)
                    return;

                int start = startDrawChar;

                while ((start < (endDrawChar - 1)) && (x >= GetTextX(start + 1)))
                    start++;

                int end = start + 1;
                int kind = CharKind(text[start]);

                while ((start > 0) && (CharKind(text[start - 1]) == kind))
                    start--;

                while ((end < text.Count) && (CharKind(text[end]) == kind))
                    end++;

                MoveTo(start);
                MoveTo(end, select: true);
            }

            static int CharKind(char c)
            {
                if (char.IsWhiteSpace(c))
                    return 0;

                return (char.IsLetterOrDigit(c) || (c == '_')) ? 1 : 2;
            }

            // The mouse is held off an end of the box while selecting: the text scrolls by, 30 characters a second
            void DragScroll()
            {
                int direction = (dragX < 0) ? -1 : ((dragX > ContentBounds.Width) ? 1 : 0);

                if (direction == 0)
                {
                    dragScrollSecs = 0;

                    return;
                }

                const float SecsPerChar = 1 / 30.0f;

                dragScrollSecs += Layout.Current.SecondsElapsed;

                int chars = (int)(dragScrollSecs / SecsPerChar);

                if (chars == 0)
                    return;

                dragScrollSecs -= chars * SecsPerChar;

                MoveTo(InsertPosition + (direction * chars), select: true);
            }

            public override bool HandleTextInput(char c)
            {
                if (!HasFocus)
                    return false;

                blinkSecs = 0;

                InsertText(new ReadOnlySpan<char>(in c));

                return true;
            }

            // Text from the system's input dialog, where there is one (Windowing.TextDialog): set on its thread, taken on the layout's (HandleInput)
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

            public override void HandleInput(InputManager inputManager)
            {
                string newText = System.Threading.Interlocked.Exchange(ref keyboardText, null);

                if (newText != null)
                    SetText((newText.Length > maxSize) ? newText.Substring(0, maxSize) : newText);

                if (!HasFocus)
                {
                    base.HandleInput(inputManager);

                    return;
                }

                Blink();

                if (HaveTouchCapture)
                    DragScroll();

                // Not the Ctrl keys with the right Alt: Windows reports AltGr, which types characters, as Ctrl+Alt
                bool altGr = inputManager.IsKeyDown(InputKey.RightAlt);

                // With Shift, moving the cursor selects (or changes how far the selection goes)
                bool select = inputManager.IsDown("TextSelect");

                // The line's ends first: on macOS they are the arrows with Cmd
                if (inputManager.WasPressed("TextHome"))
                {
                    MoveTo(0, select);
                }
                else if (inputManager.WasPressed("TextEnd"))
                {
                    MoveTo(text.Count, select);
                }
                else if (inputManager.WasPressed("TextLeft"))
                {
                    MoveTo((HasSelection && !select) ? SelectionStart : (InsertPosition - 1), select);
                }
                else if (inputManager.WasPressed("TextRight"))
                {
                    MoveTo((HasSelection && !select) ? SelectionEnd : (InsertPosition + 1), select);
                }
                else if (inputManager.WasPressed("TextDelete"))
                {
                    if (HasSelection)
                        RemoveText(SelectionStart, SelectionEnd);
                    else
                        RemoveText(InsertPosition - 1, InsertPosition);
                }
                else if (inputManager.WasPressed("TextDeleteForward"))
                {
                    if (HasSelection)
                        RemoveText(SelectionStart, SelectionEnd);
                    else
                        RemoveText(InsertPosition, InsertPosition + 1);
                }
                else if (!altGr && inputManager.WasPressed("TextSelectAll"))
                {
                    SelectAll();
                }
                else if (!altGr && inputManager.WasPressed("TextCopy"))
                {
                    Copy();
                }
                else if (!altGr && inputManager.WasPressed("TextCut"))
                {
                    Cut();
                }
                else if (!altGr && inputManager.WasPressed("TextPaste"))
                {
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
                switch (touch.TouchState)
                {
                    case ETouchState.Pressed:
                        // Shift+click selects from the cursor to there, if the cursor was showing
                        bool extend = HasFocus && Layout.Current.InputManager.IsDown("TextSelect");

                        Focus();

                        blinkSecs = 0;

                        if (Windowing.TextDialog.IsNeeded)
                        {
                            MoveTo(FindPosition(touch.Position.X - ContentBounds.X));

                            ShowKeyboardInput();

                            return true;
                        }

                        if (!extend && IsDoubleClick(touch.Position))
                        {
                            // Not captured: moving before the release leaves the word selected
                            SelectWord(touch.Position.X - ContentBounds.X);

                            return true;
                        }

                        MoveTo(FindPosition(touch.Position.X - ContentBounds.X), extend);

                        // Not the first of a double-click
                        if (extend)
                            lastPressTime = 0;

                        // Dragging from here selects
                        dragX = touch.Position.X - ContentBounds.X;
                        dragScrollSecs = 0;

                        CaptureTouch(touch);

                        return true;

                    case ETouchState.Moved:
                    case ETouchState.Held:
                        if (!HaveTouchCapture)
                            break;

                        if (Vector2.Distance(touch.Position, lastPressPosition) >= MaxDoubleClickDistance)
                            lastPressTime = 0;

                        dragX = touch.Position.X - ContentBounds.X;

                        MoveTo(FindPosition(dragX), select: true);

                        return true;

                    case ETouchState.Released:
                    case ETouchState.Invalid:
                        if (!HaveTouchCapture)
                            break;

                        ReleaseTouch();

                        return true;
                }

                return base.HandleTouch(touch);
            }

            protected override void DrawContents()
            {
                base.DrawContents();

                if (HasSelection)
                {
                    float left = GetTextX(Math.Clamp(SelectionStart, startDrawChar, endDrawChar));
                    float right = GetTextX(Math.Clamp(SelectionEnd, startDrawChar, endDrawChar));

                    Layout.Current.GraphicsContext.DrawRectangle(
                        new RectF(ContentBounds.X + left, ContentBounds.Y, right - left, ContentBounds.Height), selectionColor);
                }

                Layout.Current.GraphicsContext.DrawText(CollectionsMarshal.AsSpan<char>(text).Slice(startDrawChar, endDrawChar - startDrawChar), TextFont, ContentBounds.X, ContentBounds.Y, TextColor);

                // The blink moves on in input (Blink), not here: drawn or not, it keeps time
                if (HasFocus && CursorOn)
                    Layout.Current.GraphicsContext.DrawRectangle(cursorRect, TextColor);
            }
        }
    }
}
