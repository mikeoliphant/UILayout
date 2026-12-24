using System;
using System.Collections;
using System.Collections.Generic;
using System.Numerics;
using System.Text;

namespace UILayout
{
    /// <summary>How the user selects a <see cref="SwipeList"/>'s lines, to copy them (<see cref="SwipeList.LineSelection"/>).</summary>
    public enum ELineSelection
    {
        /// <summary>Not at all: a drag scrolls, a click chooses an item.</summary>
        None,
        /// <summary>
        /// By dragging or pressing, for text to read, such as a log. A drag doesn't scroll (the wheel and a scroll bar do), and a click
        /// doesn't choose an item (<see cref="SwipeList.SelectAction"/> isn't called). Shift+press extends the selection.
        /// </summary>
        Drag,
        /// <summary>
        /// By dragging with Shift, for a list to choose from: without Shift it's as with None. Shift+click extends the selection.
        /// </summary>
        ShiftDrag
    }

    /// <summary>
    /// A list of text items that scrolls (mouse wheel, drag, or a <see cref="VerticalScrollBar"/>), drawn in the
    /// theme's font and text color. The item under the mouse and the selected one are highlighted. Put it in a
    /// <see cref="Frame"/> for a box around it. For text to read and copy, such as a log, set <see cref="LineSelection"/>.
    /// </summary>
    public class SwipeList : UIElement, IScrollable
    {
        // While selecting past the list's edge, a line this often
        const float DragScrollSecs = 1 / 20.0f;

        public UIFont Font
        {
            get => font;

            set
            {
                font = value;

                UpdateItemHeight();
            }
        }

        public float FontScale
        {
            get => fontScale;
            set
            {
                fontScale = value;

                UpdateItemHeight();
            }
        }

        public UIColor TextColor { get; set; }

        /// <summary>Behind the selected item and the one being pressed (default: the theme's active color).</summary>
        public UIColor HighlightColor { get; set; }

        /// <summary>Behind the item under the mouse (default: the theme's active color, half transparent).</summary>
        public UIColor HoverColor { get; set; }
        public Action<int> SelectAction { get; set; }
        public Action<int> HoldAction { get; set; }
        public float ItemHeight { get; set; }
        public float ItemXOffset { get; set; }
        public float ItemYOffset { get; set; }
        int lastSelectedItem = -1;

        /// <summary>The selected item (highlighted), or -1. A change redraws the item it left and the one it's on.</summary>
        public int LastSelectedItem
        {
            get { return lastSelectedItem; }

            set
            {
                if (value == lastSelectedItem)
                    return;

                AddItemDirty(lastSelectedItem);

                lastSelectedItem = value;

                AddItemDirty(lastSelectedItem);
            }
        }

        public int CurrentTopItemIndex
        {
            get
            {
                return (int)(offset / ItemHeight);
            }
        }

        public int NumDisplayedItems
        {
            get
            {
                return (int)(ContentBounds.Height / ItemHeight);
            }
        }

        IList items;

        UIFont font = Layout.Current.Theme.Font;
        float fontScale = 1.0f;
        float offset = 0;
        float shownOffset = 0;

        // Last scrolled to the end: a change of height keeps the end in view, instead of the line at the top
        bool scrolledToEnd = false;

        // The selected lines go from where the selection began to where it was moved, either way; -1: none
        ELineSelection lineSelection = ELineSelection.None;
        int selectionAnchor = -1;
        int selectionEnd = -1;
        float dragScrollElapsed = 0;

        // The press being handled selects lines, from this one on; a drag has left it
        bool isSelecting = false;
        int selectionPressItem;
        bool selectionDragged;


        protected StringBuilder sb = new StringBuilder();
        int touchItem;
        int firstVisibleItem;
        int lastVisibleItem;
        VerticalScrollBar scrollBar;

        public int ItemCount
        {
            get
            {
                if (items != null)
                {
                    return items.Count;
                }

                return 0;
            }
        }

        public IList Items
        {
            get { return items; }
            set
            {
                // The lines selected were the other items'
                if (value != items)
                    ClearSelectedLines();

                items = value;
                SetOffset(0);

                if (scrollBar != null)
                {
                    scrollBar.SetVisiblePercent((ContentBounds.Height / ItemHeight) / (float)ItemCount);
                }

                // Other items: redrawn (also when the offset was already at the top)
                Layout.Current.AddDirtyRect(ContentBounds);
            }
        }

        public SwipeList()
        {
            // Items scrolled partly out of view are cut at the edges.
            ClipToBounds = true;

            UITheme theme = Layout.Current.Theme;

            TextColor = theme.Text;
            HighlightColor = theme.Active;
            HoverColor = theme.Active * 0.5f;

            ItemXOffset = 10;

            UpdateItemHeight();
        }

        /// <summary>
        /// Whether and how the list's lines can be selected and copied (not by default). Once some are, Ctrl+C copies them and
        /// Ctrl+A selects all of the lines (Cmd on macOS); Page Up, Page Down, Home and End scroll. A press that doesn't select, here or anywhere else, drops the selection.
        /// </summary>
        public ELineSelection LineSelection
        {
            get { return lineSelection; }

            set
            {
                lineSelection = value;

                ClearSelectedLines();
            }
        }

        public bool HasSelectedLines { get { return (selectionEnd >= 0) && (selectionAnchor < ItemCount) && (selectionEnd < ItemCount); } }

        public void SelectAllLines()
        {
            if (ItemCount > 0)
                SelectLines(0, ItemCount - 1);
        }

        public void ClearSelectedLines()
        {
            SelectLines(-1, -1);
        }

        /// <summary>
        /// Copies the selected lines (<see cref="GetItemText"/>) to the clipboard. Returns false if there are none, or the clipboard
        /// couldn't be written.
        /// </summary>
        public bool CopySelectedLines()
        {
            if (!HasSelectedLines)
                return false;

            int first = Math.Min(selectionAnchor, selectionEnd);
            int last = Math.Max(selectionAnchor, selectionEnd);

            StringBuilder lines = new StringBuilder();

            for (int item = first; item <= last; item++)
            {
                if (item > first)
                    lines.Append('\n');

                // Read as for drawing
                sb.Clear();

                GetItemText(item, sb);

                lines.Append(sb);
            }

            return Layout.Current.SetClipboardText(lines.ToString());
        }

        void SelectLines(int anchor, int end)
        {
            if ((anchor == selectionAnchor) && (end == selectionEnd))
                return;

            selectionAnchor = anchor;
            selectionEnd = end;

            InvalidateVisual();
        }

        bool IsLineSelected(int item)
        {
            return HasSelectedLines && (item >= Math.Min(selectionAnchor, selectionEnd)) && (item <= Math.Max(selectionAnchor, selectionEnd));
        }

        /// <summary>
        /// Call when items were added to or removed from the <see cref="Items"/> the list already has. It stays where it's scrolled
        /// to, or follows the end if it was scrolled there (<see cref="SetTopItem"/>), as a log does; setting Items goes to the top.
        /// </summary>
        public void ItemsChanged()
        {
            UpdateScrolling();

            Layout.Current.AddDirtyRect(ContentBounds);
        }

        // The number of items or the height may have changed
        void UpdateScrolling()
        {
            if (scrollBar != null)
            {
                scrollBar.SetVisiblePercent((ContentBounds.Height / ItemHeight) / (float)ItemCount);
            }

            // The end stays in view if the list was scrolled there (not under a drag that is selecting), otherwise the line at the top does,
            // unless that would leave room under the last one
            ShowOffset((scrolledToEnd && !isSelecting) ? MaxOffset : offset);
        }

        public void SetScrollBar(VerticalScrollBar scrollBar)
        {
            this.scrollBar = scrollBar;

            if (items != null)
            {
                scrollBar.SetVisiblePercent((ContentBounds.Height / ItemHeight) / (float)ItemCount);
            }
            else
            {
                scrollBar.SetVisiblePercent(1.0f);
            }

            scrollBar.Scrollable = this;
        }

        public void ScrollPageBackward()
        {
            PreviousPage();
        }

        public void ScrollPageForward()
        {
            NextPage();
        }

        public void SetScrollPercent(float scrollPercent)
        {
            if (Items != null)
            {
                SetOffset((float)ItemCount * scrollPercent * ItemHeight);
            }
        }

        // Where the list's end is at the bottom (0 when all of it is in view)
        float MaxOffset { get { return Math.Max((ItemCount * ItemHeight) - ContentBounds.Height, 0); } }

        void SetOffset(float newOffset)
        {
            // Within a unit: a scroll bar's position is rounded. A list that is all in view is at its end only if told to go there.
            scrolledToEnd = (newOffset > 0) && (newOffset >= (MaxOffset - 1));

            ShowOffset(newOffset);
        }

        void ShowOffset(float newOffset)
        {
            offset = Math.Clamp(newOffset, 0, MaxOffset);

            // The scrolling functions move the offset and then settle it here: compared with where it was last shown
            if (offset == shownOffset)
                return;

            shownOffset = offset;

            if (scrollBar != null)
            {
                scrollBar.SetScrollPercent((offset / ItemHeight) / (float)ItemCount);
            }

            // Only the items move (drawn here: nothing to lay out)
            Layout.Current.AddDirtyRect(ContentBounds);
        }

        /// <summary>
        /// Scrolls the item to the top, or as near to it as the list's end allows. <see cref="ItemCount"/> or more goes to the end, which
        /// then stays in view as the list's height changes.
        /// </summary>
        public void SetTopItem(int topItem)
        {
            SetOffset(topItem * ItemHeight);
        }

        void UpdateItemHeight()
        {
            ItemHeight = (Font.TextHeight * FontScale) * 1.1f;
            ItemYOffset = (ItemHeight - (Font.TextHeight * FontScale)) / 2;
        }

        public override void UpdateContentLayout()
        {
            base.UpdateContentLayout();

            UpdateScrolling();
        }

        protected override void DrawContents()
        {
            base.DrawContents();

            firstVisibleItem = -1;
            lastVisibleItem = -1;

            if (items == null)
                return;

            int item = (int)Math.Floor(offset / ItemHeight);
            float itemOffset = (item * ItemHeight) - offset;

            float y = ContentBounds.Y;

            while ((y + itemOffset) < ContentBounds.Bottom)
            {
                if (item > (ItemCount - 1))
                    break;

                if (item >= 0)
                {
                    if (firstVisibleItem == -1)
                        firstVisibleItem = item;

                    lastVisibleItem = item;

                    DrawItem(item, y + itemOffset);
                }

                y += ItemHeight;
                item++;
            }
        }

        // The item at a height (as drawn: scrolled by the offset)
        int ItemAt(float y)
        {
            return (int)Math.Floor(((y - ContentBounds.Y) + offset) / ItemHeight);
        }

        // The hover highlight follows the mouse from item to item: the item it left and the one it is over are redrawn
        public override void HandleMouseMoveOver(in Vector2 lastPosition, in Vector2 position)
        {
            if (HoverColor.A == 0)
                return;

            int lastItem = ItemAt(lastPosition.Y);
            int item = ItemAt(position.Y);

            if (item == lastItem)
                return;

            AddItemDirty(lastItem);
            AddItemDirty(item);
        }

        // Only the item under the mouse is highlighted: the one it came over, or the one it left, is redrawn
        public override void HandleMouseOverChanged(bool isOver, in Vector2 lastPosition, in Vector2 position)
        {
            if (HoverColor.A == 0)
                return;

            AddItemDirty(ItemAt(isOver ? position.Y : lastPosition.Y));
        }

        /// <summary>Redraws the item (the part of it showing; nothing when it's scrolled out).</summary>
        protected void AddItemDirty(int item)
        {
            float y = (ContentBounds.Y + (item * ItemHeight)) - offset;

            RectF itemRect = new RectF(ContentBounds.X, y, ContentBounds.Width, ItemHeight);

            // Only what shows (none of it, when it's scrolled out: an empty rectangle, which adds nothing)
            itemRect.IntersectWith(ContentBounds);

            Layout.Current.AddDirtyRect(itemRect);
        }

        protected virtual void DrawItem(int item, float y)
        {
            // Nothing to choose where a drag selects, or while selecting: no hover or press look
            bool isChoosing = (lineSelection != ELineSelection.Drag) && !isSelecting;

            if (isChoosing && IsMouseOver && (HoverColor.A > 0))
            {
                float mouseY = Layout.Current.InputManager.MousePosition.Y;

                if ((mouseY >= y) && (mouseY < (y + ItemHeight)))
                    Layout.Current.GraphicsContext.DrawRectangle(new RectF(ContentBounds.X, y, ContentBounds.Width, ItemHeight), HoverColor);
            }

            if (isChoosing && HaveTouchCapture && (item == touchItem))
            {
                Layout.Current.GraphicsContext.DrawRectangle(new RectF(ContentBounds.X, y, ContentBounds.Width, ItemHeight), HighlightColor);
            }

            if ((item == LastSelectedItem) || IsLineSelected(item))
            {
                Layout.Current.GraphicsContext.DrawRectangle(new RectF(ContentBounds.X, y, ContentBounds.Width, ItemHeight), HighlightColor);
            }

            DrawItemContents(item, ContentBounds.X + ItemXOffset, y + ItemYOffset);
        }

        public virtual void GetItemText(int item, StringBuilder stringBuilder)
        {
            stringBuilder.Append(items[item].ToString());
        }

        public virtual void DrawItemContents(int item, float x, float y)
        {
            sb.Remove(0, sb.Length);

            GetItemText(item, sb);

            Layout.Current.GraphicsContext.DrawText(sb, Font, (int)x, (int)y, TextColor, FontScale);
        }
        float lastDragY = 0;
        float dragStartOffset = 0;

        // Selecting lines instead of scrolling and choosing (LineSelection)
        void HandleSelectionTouch(in Touch touch)
        {
            switch (touch.TouchState)
            {
                case ETouchState.Pressed:
                    // For its keys
                    Layout.Current.SetFocus(this);

                    CaptureTouch(touch);

                    isSelecting = true;
                    selectionDragged = false;
                    dragScrollElapsed = 0;

                    int item = ItemAt(touch.Position.Y);

                    selectionPressItem = Math.Min(item, ItemCount - 1);

                    // The hover look goes
                    InvalidateVisual();

                    if (HasSelectedLines && IsShiftDown())
                        SelectTo(touch.Position.Y);
                    else if (item < ItemCount)
                        SelectLines(item, item);
                    else
                        ClearSelectedLines();
                    break;

                case ETouchState.Moved:
                    if (HaveTouchCapture)
                        SelectTo(touch.Position.Y);
                    break;

                case ETouchState.Released:
                case ETouchState.Invalid:
                    if (HaveTouchCapture)
                        ReleaseTouch();

                    isSelecting = false;

                    InvalidateVisual();
                    break;
            }
        }

        static bool IsShiftDown()
        {
            InputManager inputManager = Layout.Current.InputManager;

            return inputManager.IsKeyDown(InputKey.LeftShift) || inputManager.IsKeyDown(InputKey.RightShift);
        }

        // To the line at the height, or the nearest one in view
        void SelectTo(float y)
        {
            if (ItemCount == 0)
                return;

            y = Math.Clamp(y, ContentBounds.Top, Math.Max(ContentBounds.Bottom - 1, ContentBounds.Top));

            int item = Math.Clamp(ItemAt(y), 0, ItemCount - 1);

            // With Shift+drag, a drag begins a new selection: only a click extends the one there was
            if ((lineSelection == ELineSelection.ShiftDrag) && !selectionDragged && (item != selectionPressItem))
            {
                selectionDragged = true;

                SelectLines(selectionPressItem, item);

                return;
            }

            // Dragged from under the last line: from there
            SelectLines(HasSelectedLines ? selectionAnchor : (ItemCount - 1), item);
        }

        // Held past the top or bottom while selecting: the lines there scroll into view, and are selected
        void ScrollSelection(float y)
        {
            int direction = (y < ContentBounds.Top) ? -1 : ((y > ContentBounds.Bottom) ? 1 : 0);

            if (direction == 0)
            {
                dragScrollElapsed = 0;

                return;
            }

            dragScrollElapsed += Layout.Current.SecondsElapsed;

            int lines = (int)(dragScrollElapsed / DragScrollSecs);

            if (lines == 0)
                return;

            dragScrollElapsed -= lines * DragScrollSecs;

            SetOffset(offset + (direction * lines * ItemHeight));

            SelectTo(y);
        }

        public override void HandleInput(InputManager inputManager)
        {
            base.HandleInput(inputManager);

            if (lineSelection == ELineSelection.None)
                return;

            if (isSelecting)
                ScrollSelection(inputManager.MousePosition.Y);

            // Not with the right Alt: Windows reports AltGr as Ctrl+Alt
            if ((Layout.Current.FocusedElement != this) || inputManager.IsKeyDown(InputKey.RightAlt))
                return;

            if (inputManager.WasPressed("TextCopy"))
                CopySelectedLines();
            else if (inputManager.WasPressed("TextSelectAll"))
                SelectAllLines();
            else if (inputManager.WasPressed("NavPageUp"))
                PreviousPage();
            else if (inputManager.WasPressed("NavPageDown"))
                NextPage();
            else if (inputManager.WasPressed("NavFirst"))
                GoToFirstItem();
            else if (inputManager.WasPressed("NavLast"))
                GoToLastItem();
        }

        public override void HandleFocusChanged(bool hasFocus)
        {
            if (!hasFocus)
                ClearSelectedLines();
        }

        public override bool HandleTouch(in Touch touch)
        {
            bool selects = isSelecting;

            if (touch.TouchState == ETouchState.Pressed)
                selects = (lineSelection == ELineSelection.Drag) || ((lineSelection == ELineSelection.ShiftDrag) && IsShiftDown());

            if (selects)
            {
                HandleSelectionTouch(touch);

                return true;
            }

            int itemPos = (int)Math.Floor(((touch.Position.Y - ContentBounds.Y) + offset) / ItemHeight);

            if ((touch.TouchState == ETouchState.Pressed) || (touch.TouchState == ETouchState.Moved) || (touch.TouchState == ETouchState.Held))
            {
                // The pressed item's highlight follows the touch (shown from the press)
                if ((itemPos != touchItem) || (touch.TouchState == ETouchState.Pressed))
                {
                    AddItemDirty(touchItem);
                    AddItemDirty(itemPos);
                }

                touchItem = itemPos;
            }

            if (touch.TouchState == ETouchState.Pressed)
            {
                CaptureTouch(touch);

                lastDragY = touch.Position.Y;
                dragStartOffset = offset;
            }

            if (touch.TouchState == ETouchState.Moved)
            {
                float diff = touch.Position.Y - TouchCaptureStartPosition.Y;

                // Redrawn if it scrolled
                SetOffset(dragStartOffset - diff);

                lastDragY = touch.Position.Y;
            }

            if ((touch.TouchState == ETouchState.Released) || (touch.TouchState == ETouchState.Invalid))
            {
                ReleaseTouch();

                // The pressed item's highlight goes
                AddItemDirty(touchItem);
            }

            if (IsTap(touch, this))
            {
                if (itemPos < ItemCount)
                {
                    SelectItem(itemPos);
                }
            }

            return true;
        }

        // Only while the mouse is over the list (the layout passes the wheel to the elements under the mouse)
        public override bool HandleMouseWheel(int delta)
        {
            if (delta > 0)
            {
                ScrollBackward();
            }
            else
            {
                ScrollForward();
            }

            return true;
        }

        public void SelectItem(int itemPos)
        {
            LastSelectedItem = itemPos;

            if (SelectAction != null)
                SelectAction(itemPos);

            EnsureSelectedItemIsVisible();
        }

        public void NextItem()
        {
            if (Items != null)
            {
                if (LastSelectedItem == -1)
                {
                    ScrollForward();
                }
                else
                {
                    if (LastSelectedItem < (ItemCount - 1))
                    {
                        SelectItem(LastSelectedItem + 1);
                    }
                }
            }
        }

        public void PreviousItem()
        {
            if (Items != null)
            {
                if (LastSelectedItem == -1)
                {
                    ScrollBackward();
                }
                else
                {
                    if (LastSelectedItem > 0)
                    {
                        SelectItem(LastSelectedItem - 1);
                    }
                }
            }
        }

        public void ScrollBackward()
        {
            offset -= (ItemHeight * 0.9f);

            EnforceEvenItemBounds();
        }

        public void ScrollForward()
        {
            offset += (ItemHeight * 1.1f);

            EnforceEvenItemBounds();
        }

        public void NextPage()
        {
            if (Items != null)
            {
                offset += ContentBounds.Height;

                EnforceEvenItemBounds();
            }
        }

        public void PreviousPage()
        {
            if (items != null)
            {
                offset -= ContentBounds.Height;

                EnforceEvenItemBounds();
            }
        }

        public void GoToFirstItem()
        {
            SetOffset(0);
        }

        public void GoToLastItem()
        {
            if (Items != null)
            {
                // The last line whole at the bottom, whatever is cut at the top
                SetTopItem(ItemCount);
            }
        }

        void EnsureSelectedItemIsVisible()
        {
            if (LastSelectedItem != -1)
            {
                float itemOffset = LastSelectedItem * ItemHeight;

                if (offset > itemOffset)
                    SetTopItem(LastSelectedItem);
                else
                {
                    float diff = itemOffset + ItemHeight - (offset + ContentBounds.Height);

                    if (diff > 0)
                    {
                        SetOffset(offset + diff);
                    }
                }
            }
        }

        void EnforceEvenItemBounds()
        {
            if (offset < 0)
            {
                SetOffset(0);
            }
            else
            {
                SetOffset((int)(offset / ItemHeight) * ItemHeight);

                int itemsDisplayed = (int)(ContentBounds.Height / ItemHeight);

                if ((int)(offset / ItemHeight) > (ItemCount - itemsDisplayed))
                {
                    SetOffset((ItemCount - itemsDisplayed) * ItemHeight);
                }
            }
        }
    }
}
