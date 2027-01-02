using System;
using System.Collections.Generic;
using System.Numerics;

namespace UILayout
{
    /// <summary>
    /// A drop-down (as an HTML select): an <see cref="Frame"/> with the chosen item's text on
    /// the left and the theme's arrow image on the right. The border takes the accent color when the mouse is over it
    /// or its list is open. Clicking it opens the list of items below it (above, if it doesn't fit), at least as wide as
    /// the drop-down. Text that doesn't fit is cut short with "...".
    /// </summary>
    public class DropDown<T> : UIElementWrapper
    {
        const float TextMarginX = 5;
        const float ArrowGap = 10;

        List<(string Text, T Value)> items = new List<(string Text, T Value)>();
        Frame frame;
        FittedTextBlock text;
        ImageElement arrow;
        int selected = -1;

        // The open list, kept for the next opening (built again when the items or the font change), with the wrapper
        // placing it (whose close action the list is given), so opening allocates nothing once it has been opened
        DropDownList list;
        ContextUIElementWrapper listWrapper;

        public DropDown()
        {
            UITheme theme = Layout.Current.Theme;

            HorizontalAlignment = EHorizontalAlignment.Stretch;

            arrow = new ImageElement(theme.DropDownArrow)
            {
                HorizontalAlignment = EHorizontalAlignment.Right,
                VerticalAlignment = EVerticalAlignment.Center,
                Margin = new LayoutPadding(0, 0, TextMarginX, 0),
                Color = theme.MutedText
            };

            // Stretched, so it's given the room there is and cuts itself short to fit (clear of the arrow: its margin
            // is set as it's laid out). The drop-down shows its tooltip, over the arrow too.
            text = new FittedTextBlock
            {
                HorizontalAlignment = EHorizontalAlignment.Stretch,
                VerticalAlignment = EVerticalAlignment.Center,
                ShowCutTextToolTip = false
            };

            Dock content = new Dock();
            content.Children.Add(text);
            content.Children.Add(arrow);

            // Fills the drop-down (its width is usually set)
            frame = new Frame(content)
            {
                HorizontalAlignment = EHorizontalAlignment.Stretch,
                VerticalAlignment = EVerticalAlignment.Stretch
            };
            Child = frame;

            ShowSelected();
        }

        public override EVerticalAlignment DefaultVerticalAlignment
        {
            get { return EVerticalAlignment.Center; }
        }

        public override bool CanMatchAutoSize
        {
            get { return true; }
        }

        /// <summary>Called when the user chooses an item (not when the selection is set from code).</summary>
        public Action SelectAction { get; set; }

        /// <summary>The most items the open list shows at once; it scrolls (mouse wheel) when there are more.</summary>
        public int MaxVisibleItems { get; set; } = 8;

        /// <summary>The room above and below each item's text in the open list. More makes the items easier to hit with a finger.</summary>
        public float ItemPadding
        {
            get { return itemPadding; }

            set
            {
                itemPadding = value;
                list = null;
            }
        }

        float itemPadding = 4;

        public int Count
        {
            get { return items.Count; }
        }

        public int SelectedIndex
        {
            get { return selected; }
        }

        /// <summary>The chosen item's value, or the default when there are no items.</summary>
        public T Value
        {
            get { return (selected >= 0) ? items[selected].Value : default; }
        }

        /// <summary>The chosen item's text, or empty when there are no items.</summary>
        public string Text
        {
            get { return (selected >= 0) ? items[selected].Text : ""; }
        }

        /// <summary>The font of the shown item and of the open list (default: the theme's font).</summary>
        public UIFont Font
        {
            get { return text.TextFont; }

            set
            {
                text.TextFont = value;
                list = null;

                UpdateContentLayout();
            }
        }

        /// <summary>The text shown while no item is chosen (no items, or a selection of -1).</summary>
        public string NoSelectionText
        {
            get { return noSelectionText; }

            set
            {
                noSelectionText = value;

                ShowSelected();
            }
        }

        string noSelectionText = "(none)";

        string ShownText
        {
            get { return (selected >= 0) ? Text : noSelectionText; }
        }

        /// <summary>
        /// The items, as the text shown for each and its value. Selects the item at <paramref name="select"/> (clamped
        /// to the items), or none if it is negative.
        /// </summary>
        public void SetItems(IEnumerable<(string Text, T Value)> newItems, int select = 0)
        {
            items.Clear();
            items.AddRange(newItems);

            list = null;

            selected = ClampSelection(select);

            ShowSelected();
        }

        /// <summary>
        /// Selects the item at the index (clamped to the items), or none if it is negative, without calling
        /// SelectAction.
        /// </summary>
        public void SelectIndex(int index)
        {
            int select = ClampSelection(index);

            if (select == selected)
                return;

            selected = select;

            ShowSelected();
        }

        // An item's index, clamped to the items; -1 (none) for a negative index or no items
        int ClampSelection(int index)
        {
            if ((index < 0) || (items.Count == 0))
                return -1;

            return Math.Min(index, items.Count - 1);
        }

        /// <summary>Selects the first item whose value matches, or the first item.</summary>
        public void SelectValue(Func<T, bool> match)
        {
            int index = items.FindIndex(i => match(i.Value));

            selected = (index >= 0) ? index : ((items.Count > 0) ? 0 : -1);

            ShowSelected();
        }

        // The chosen item's text, redrawn (it's fitted to the room the drop-down has, which doesn't change: no layout)
        void ShowSelected()
        {
            text.Text = ShownText;
            text.TextColor = (selected >= 0) ? Layout.Current.Theme.Text : Layout.Current.Theme.MutedText;

            Layout.Current.AddDirtyRect(ContentBounds);
        }

        // Whether its list is shown: set as the list opens and closes (however it closes: chosen, Escape, a click
        // outside it)
        bool isOpen;

        void SetOpen(bool open)
        {
            isOpen = open;

            UpdateColors();
        }

        // The text stops short of the arrow, whose width follows a change of scale
        void ApplyTextMargin()
        {
            text.Margin = new LayoutPadding(TextMarginX, 0, TextMarginX + ArrowGap + arrow.Image.LogicalWidth, 0);
        }

        protected override void GetContentSize(out float width, out float height)
        {
            ApplyTextMargin();

            base.GetContentSize(out width, out height);
        }

        public override void UpdateContentLayout()
        {
            ApplyTextMargin();

            base.UpdateContentLayout();
        }

        /// <summary>The whole text of the chosen item while it's cut short, anywhere over the drop-down (a
        /// <see cref="UIElement.ToolTip"/> set on it shows instead).</summary>
        public override string GetToolTip()
        {
            if (ToolTip != null)
                return ToolTip;

            return text.IsCut ? text.Text : null;
        }

        // The border for the mouse over it or not (a changed color makes the frame dirty)
        public override void HandleMouseOverChanged(bool isOver, in Vector2 lastPosition, in Vector2 position)
        {
            UpdateColors();
        }

        // Called as the mouse comes or goes and as the list opens or closes
        void UpdateColors()
        {
            UITheme theme = Layout.Current.Theme;

            frame.BorderColor = (IsMouseOver || isOpen) ? theme.Accent : theme.Border;
        }

        public override bool HandleTouch(in Touch touch)
        {
            if (IsTap(touch, this))
                Open();

            return true;
        }

        void Open()
        {
            if (items.Count == 0)
                return;

            if ((list == null) || (list.RowCount != list.Shown))
            {
                list = new DropDownList(this);

                // At least as wide as the drop-down
                if (listWrapper == null)
                    listWrapper = new ContextUIElementWrapper(RectF.Empty) { MinWidthFromAnchor = true };

                listWrapper.Child = list;
            }

            list.Prepare();

            listWrapper.AnchorBounds = ContentBounds;

            Layout.Current.ShowPopup(listWrapper);
        }

        void Choose(int index)
        {
            if (index == selected)
                return;

            selected = index;

            ShowSelected();

            if (SelectAction != null)
                SelectAction();
        }

        /// <summary>
        /// The open list: an <see cref="Frame"/> with the accent border, holding a row per visible item. The
        /// highlighted item's row has the active background; the chosen item's text is in the accent color. Scrolls
        /// with the mouse wheel, its scroll bar at the right, or dragged up and down (a touch screen), when there are more
        /// items than it shows.
        /// </summary>
        /// <remarks>
        /// The highlight starts on the chosen item and follows the mouse when it moves over a row. Keys: Up and Down
        /// (repeating), Page Up and Page Down, Home and End move the highlight, scrolling it into view; Enter chooses
        /// the highlighted item; Escape closes the list. Escape and the Page, Home and End keys are read directly,
        /// without key mappings, so a plugin editor doesn't claim them from its host while no list is open.
        /// </remarks>
        class DropDownList : Frame, IPopup, IScrollable
        {
            // The scroll bar's thumb, and the room around it, where it can be pressed too
            const float ThumbWidth = 8;
            const float ThumbPadLeft = 4;
            const float ThumbPadRight = 2;
            const float ScrollBarWidth = ThumbPadLeft + ThumbWidth + ThumbPadRight;

            DropDown<T> owner;
            List<Row> rows = new List<Row>();
            VerticalStack rowStack;
            VerticalScrollBar scrollBar;
            Dock content;
            float rowHeight;
            int top;
            int highlighted;

            public DropDownList(DropDown<T> owner)
            {
                this.owner = owner;

                UITheme theme = Layout.Current.Theme;

                // Placed by the popup at its top left. Not Absolute: an Absolute element reports no size to its parent, so
                // the popup couldn't move it above the drop-down when it doesn't fit below, or find what's under the mouse.
                // Stretched across: it takes the drop-down's width when its items are narrower (MinWidthFromAnchor).
                HorizontalAlignment = EHorizontalAlignment.Stretch;
                VerticalAlignment = EVerticalAlignment.Top;
                SetPopupStyle();

                rowHeight = owner.Font.LineHeight + (2 * owner.ItemPadding);

                rowStack = new VerticalStack { HorizontalAlignment = EHorizontalAlignment.Stretch };

                for (int i = 0; i < Shown; i++)
                {
                    Row row = new Row(this, i, owner.Font) { DesiredHeight = rowHeight };

                    rows.Add(row);
                    rowStack.Children.Add(row);
                }

                scrollBar = new VerticalScrollBar
                {
                    HorizontalAlignment = EHorizontalAlignment.Right,
                    VerticalAlignment = EVerticalAlignment.Stretch,
                    DesiredWidth = ThumbWidth,
                    Padding = new LayoutPadding(ThumbPadLeft, 0, ThumbPadRight, 0),
                    Scrollable = this
                };

                content = new Dock();
                content.Children.Add(rowStack);
                content.Children.Add(scrollBar);

                Content = content;
            }

            public Action CloseAction { get; set; }

            public void Opened()
            {
                owner.SetOpen(true);
            }

            public void Closed()
            {
                owner.SetOpen(false);
            }

            /// <summary>The rows it was built with (the items it shows at once).</summary>
            public int RowCount
            {
                get { return rows.Count; }
            }

            /// <summary>Brings it up to date for an opening: its width, the chosen item in view.</summary>
            public void Prepare()
            {
                // The rows end where the scroll bar starts
                bool scrolls = owner.items.Count > Shown;
                float scrollBarWidth = scrolls ? ScrollBarWidth : 0;

                scrollBar.Visible = scrolls;
                rowStack.Margin = new LayoutPadding(0, 0, scrollBarWidth, 0);

                // As wide as the widest item, but no wider than the room from the drop-down's left edge to the layout's
                // right edge, so it's always below the drop-down, lined up with it (items that don't fit are cut short
                // with "..."). The popup makes it at least as wide as the drop-down.
                float width = 0;

                foreach (var item in owner.items)
                {
                    owner.Font.MeasureString(item.Text, out float textWidth, out _);

                    width = Math.Max(width, textWidth + (2 * Row.TextMarginX) + ContentPadding.Left + ContentPadding.Right + scrollBarWidth);
                }

                DesiredWidth = Math.Min(width, Layout.Current.Bounds.Right - owner.ContentBounds.X);

                // Opens with the chosen item in view and highlighted. The mouse only moves the highlight once it moves.
                top = Math.Clamp(owner.selected - (Shown / 2), 0, owner.items.Count - Shown);
                highlighted = owner.selected;

                ShowRows();
            }

            public int Shown
            {
                get { return Math.Max(1, Math.Min(owner.MaxVisibleItems, owner.items.Count)); }
            }

            void ShowRows()
            {
                UITheme theme = Layout.Current.Theme;

                for (int i = 0; i < rows.Count; i++)
                {
                    int index = top + i;

                    rows[i].Text.Text = owner.items[index].Text;
                    rows[i].Text.TextColor = (index == owner.selected) ? theme.Accent : theme.Text;
                }

                scrollBar.SetVisiblePercent((float)Shown / owner.items.Count);
                scrollBar.SetScrollPercent((float)top / owner.items.Count);

                content.UpdateContentLayout();

                ShowHighlight();
            }

            // The highlighted item's row gets the active background (a changed background redraws its row)
            void ShowHighlight()
            {
                UITheme theme = Layout.Current.Theme;

                for (int i = 0; i < rows.Count; i++)
                    rows[i].BackgroundColor = ((top + i) == highlighted) ? theme.Active : UIColor.Transparent;
            }

            void Highlight(int index, bool scrollIntoView)
            {
                if (scrollIntoView)
                {
                    int newTop = top;

                    if (index < top)
                        newTop = index;
                    else if (index >= (top + Shown))
                        newTop = index - Shown + 1;

                    if (newTop != top)
                    {
                        top = newTop;
                        highlighted = index;

                        ShowRows();

                        return;
                    }
                }

                if (index == highlighted)
                    return;

                highlighted = index;

                ShowHighlight();
            }

            // A row's item highlighted, from the mouse (the row is in view)
            void HighlightRow(int row)
            {
                Highlight(top + row, scrollIntoView: false);
            }

            public override void HandleInput(InputManager inputManager)
            {
                base.HandleInput(inputManager);

                if (inputManager.WasPressed("Cancel"))
                {
                    if (CloseAction != null)
                        CloseAction();

                    return;
                }

                if (inputManager.WasPressed("Confirm"))
                {
                    // Nothing is highlighted when the list opened without a selection and the mouse hasn't moved
                    if (highlighted >= 0)
                        ChooseItem(highlighted);

                    return;
                }

                // The wheel scrolls another item under the mouse, which is highlighted (the mouse moving over a row
                // highlights it too: the rows' hover)
                int wheel = inputManager.MouseWheelDelta;

                if ((wheel != 0) && ScrollTo(top + ((wheel > 0) ? -1 : 1)))
                {
                    for (int i = 0; i < rows.Count; i++)
                    {
                        if (rows[i].IsMouseOver)
                            HighlightRow(i);
                    }
                }

                int? target = KeyTarget(inputManager);

                if (target != null)
                    Highlight(Math.Clamp(target.Value, 0, owner.items.Count - 1), scrollIntoView: true);
            }

            // Where a key moves the highlight to (unclamped), or null for no key
            int? KeyTarget(InputManager inputManager)
            {
                if (inputManager.WasPressed("NavUp"))
                    return highlighted - 1;

                if (inputManager.WasPressed("NavDown"))
                    return highlighted + 1;

                if (inputManager.WasPressed("NavPageUp"))
                    return highlighted - PageSize;

                if (inputManager.WasPressed("NavPageDown"))
                    return highlighted + PageSize;

                if (inputManager.WasPressed("NavFirst"))
                    return 0;

                if (inputManager.WasPressed("NavLast"))
                    return owner.items.Count - 1;

                return null;
            }

            // The first item shown moves (kept in range); false if it didn't
            bool ScrollTo(int newTop)
            {
                newTop = Math.Clamp(newTop, 0, owner.items.Count - Shown);

                if (newTop == top)
                    return false;

                top = newTop;

                ShowRows();

                return true;
            }

            // The scroll bar's (IScrollable)
            public void ScrollBackward()
            {
                ScrollTo(top - 1);
            }

            public void ScrollForward()
            {
                ScrollTo(top + 1);
            }

            public void ScrollPageBackward()
            {
                ScrollTo(top - PageSize);
            }

            public void ScrollPageForward()
            {
                ScrollTo(top + PageSize);
            }

            public void SetScrollPercent(float scrollPercent)
            {
                ScrollTo((int)MathF.Round(scrollPercent * owner.items.Count));
            }

            // One item less than it shows, so one stays in view
            int PageSize => Math.Max(1, Shown - 1);

            // A press on a row: dragging up or down from it scrolls the list with the finger (a touch screen has no
            // wheel; the mouse can do it too); a release on the row without that chooses its item
            int pressedRow = -1;
            float pressY;
            int pressTop;
            bool scrolling;

            bool HandleRowTouch(int row, in Touch touch)
            {
                if (touch.TouchState == ETouchState.Pressed)
                {
                    pressedRow = row;
                    pressY = touch.Position.Y;
                    pressTop = top;
                    scrolling = false;

                    // Its moves and its release come here (HandleTouch), on the list or off it
                    CaptureTouch(touch);
                }

                return true;
            }

            public override bool HandleTouch(in Touch touch)
            {
                if (!HaveTouchCapture || (touch.TouchID != CapturedTouchID))
                    return base.HandleTouch(touch);

                switch (touch.TouchState)
                {
                    case ETouchState.Moved:
                    case ETouchState.Held:
                        float delta = touch.Position.Y - pressY;

                        // Not a tap once it has moved half a row
                        if (!scrolling && (Math.Abs(delta) > (rowHeight / 2)))
                            scrolling = true;

                        // A row for each row's height moved, the items following the finger
                        if (scrolling)
                            ScrollTo(pressTop - (int)MathF.Round(delta / rowHeight));

                        break;

                    case ETouchState.Released:
                        ReleaseTouch();

                        if (!scrolling && (pressedRow >= 0) && rows[pressedRow].LayoutBounds.Contains(touch.Position))
                            Choose(pressedRow);

                        pressedRow = -1;

                        break;

                    case ETouchState.Invalid:
                        ReleaseTouch();

                        pressedRow = -1;

                        break;
                }

                return true;
            }

            void Choose(int row)
            {
                ChooseItem(top + row);
            }

            void ChooseItem(int index)
            {
                if (CloseAction != null)
                    CloseAction();

                owner.Choose(index);
            }

            /// <summary>One item's row: its text, with the active background when its item is highlighted.</summary>
            class Row : UIElementWrapper
            {
                public const float TextMarginX = 5;

                DropDownList list;
                int index;

                public Row(DropDownList list, int index, UIFont font)
                {
                    this.list = list;
                    this.index = index;

                    HorizontalAlignment = EHorizontalAlignment.Stretch;

                    // The row shows its tooltip, over its margins too
                    Text = new FittedTextBlock
                    {
                        TextFont = font,
                        HorizontalAlignment = EHorizontalAlignment.Stretch,
                        VerticalAlignment = EVerticalAlignment.Center,
                        Margin = new LayoutPadding(TextMarginX, 0),
                        ShowCutTextToolTip = false
                    };

                    Child = Text;
                }

                public FittedTextBlock Text { get; private set; }

                // The item's whole text while it's cut short (the list is no wider than the room to the layout's edge)
                public override string GetToolTip()
                {
                    return Text.IsCut ? Text.Text : null;
                }

                // The mouse moving onto the row highlights its item. Not a row that comes under a still mouse (the list
                // opening there): the highlight stays on the chosen item until the mouse moves.
                public override void HandleMouseOverChanged(bool isOver, in Vector2 lastPosition, in Vector2 position)
                {
                    if (isOver && (position != lastPosition))
                        list.HighlightRow(index);
                }

                // Moving within the row highlights it again (keys may have moved the highlight away)
                public override void HandleMouseMoveOver(in Vector2 lastPosition, in Vector2 position)
                {
                    list.HighlightRow(index);
                }

                public override bool HandleTouch(in Touch touch)
                {
                    return list.HandleRowTouch(index, touch);
                }
            }
        }
    }
}
