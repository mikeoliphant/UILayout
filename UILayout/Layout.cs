using Microsoft.VisualBasic;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Numerics;
using UILayout.Windowing;
using System.Reflection;
using System.Threading.Tasks;

namespace UILayout
{
    /// <summary>
    /// A popup that wants to know it's shown and closed. However it's shown (<see cref="Layout.ShowPopup(UIElement)"/>,
    /// light dismiss or at an anchor), it's given its <see cref="CloseAction"/> and told <see cref="Opened"/> once laid
    /// out; however it closes (its close action, a click outside it, <see cref="Layout.ClosePopup"/>), it's told
    /// <see cref="Closed"/>, after it has left the popups.
    /// </summary>
    public interface IPopup
    {
        Action CloseAction { get; set; }
        void Opened();

        void Closed()
        {
        }
    }

    /// <summary>
    /// Shows any element as a popup, in a <see cref="Frame"/> (with a little more room inside than the border needs),
    /// in the popup style as all popups (<see cref="Frame.SetPopupStyle"/>). Placed at its top left: show it at an
    /// anchor point to put it there, or align it (centered, for example) to show it without one.
    /// </summary>
    public class PopupWrapper : Frame, IPopup
    {
        public Action CloseAction { get; set; }

        public PopupWrapper(UIElement child)
            : base(child)
        {
            HorizontalAlignment = EHorizontalAlignment.Left;
            VerticalAlignment = EVerticalAlignment.Top;
            SetPopupStyle();

            ContentPadding = new LayoutPadding(8);
        }

        public UIElement Child
        {
            get { return Content; }
            set { Content = value; }
        }

        public void Opened()
        {
            if (Content is IPopup)
            {
                (Content as IPopup).Opened();
            }
        }

        public void Closed()
        {
            if (Content is IPopup)
            {
                (Content as IPopup).Closed();
            }
        }
    }

    public partial class Layout
    {
        public static Layout Current { get; private set; }

        public bool UseEmbeddedResources { get; set; } = true;

        /// <summary>How controls look: colors, fonts and images. Set it up before creating controls.</summary>
        public UITheme Theme { get; set; } = new UITheme();

        /// <summary>
        /// Whether the theme's images and fonts are loaded. They load as the layout is attached to its window or editor
        /// (they need its display scale, and on OpenGL its graphics device); elements are made after that.
        /// </summary>
        public bool IsThemeLoaded { get; internal set; }

        Dictionary<string, UIImage> images = new Dictionary<string, UIImage>();
        Dictionary<string, UIFont> fonts = new Dictionary<string, UIFont>();

        public GraphicsContext2D GraphicsContext { get; protected set; }
        public InputManager InputManager { get; protected set; }

        public float SecondsElapsed { get; private set; }

        protected bool haveDirty = false;
        protected RectF dirtyRect = RectF.Empty;

        public RectF Bounds { get; private set; }
        /// <summary>
        /// The element the layout shows. A new one is laid out at the start of the next <see cref="Update"/> (or by an
        /// <see cref="UpdateLayout"/> before then).
        /// </summary>
        public UIElement RootUIElement
        {
            get => rootUIElement;
            set
            {
                rootUIElement = value;
                layoutNeeded = true;
            }
        }

        UIElement rootUIElement;
        bool layoutNeeded;
        public bool HaveDirty { get => haveDirty; }
        public RectF DirtyRect { get { return dirtyRect; } set { dirtyRect = value; } }
        public virtual bool InputIsActive { get { return true;  } }

        object dragObject = null;
        int dragTouchID;
        UIElement dragInitiator = null;

        // What follows the touch while dragging: an element drawn over everything, its top left at the touch plus the
        // offset, at the size it had when the drag began
        UIElement dragVisual = null;
        Vector2 dragVisualOffset;
        float dragVisualWidth;
        float dragVisualHeight;

        // The default drag visual (UIElement.BeginDrag), reused
        Frame dragGhost;

        // The drop cue (SetDropCue): an outline and a marker, drawn over everything but the drag visual, while shown
        NinePatchWrapper dropCueOutline;
        UIElement dropCueMarker;
        RectF dropCueOutlineBounds;
        RectF? dropCueMarkerBounds;
        bool haveDropCue;
        bool haveDropMarker;

        /// <summary>
        /// The position of the touch being handled (layout units): where a drag begun while handling it starts.
        /// </summary>
        public Vector2 TouchPosition { get; private set; }

        /// <summary>
        /// Where the last touch was pressed (layout units): a drag begun after the touch moved a little keeps what was
        /// grabbed under it from there.
        /// </summary>
        public Vector2 TouchPressPosition { get; private set; }

        // Sized up front, so the first capture doesn't allocate during a frame
        Dictionary<int, UIElement> touchCapture = new Dictionary<int, UIElement>(4);

        // By MouseButton, the element that took its press (never the left one's: that is a touch); and where the mouse was then, or at
        // the last update
        readonly UIElement[] secondaryCapture = new UIElement[InputManager.MouseButtonCount];
        Vector2 secondaryPosition;

        public UIElement ActiveUIElement
        {
            get
            {
                if (popupStack.Count > 0)
                {
                    return (popupStack[popupStack.Count - 1] as UIElement);
                }

                return RootUIElement;
            }
        }

        public bool InDrag
        {
            get
            {
                return (dragObject != null);
            }
        }

        /// <summary>
        /// While dragging, the element that would take the drop where the touch is (what <see cref="UIElement.AcceptsDrop"/>
        /// returns), or null; null when not dragging. It's told when it becomes the target and when it stops being it
        /// (<see cref="UIElement.HandleDropTargetChanged"/>), and it's the deepest element the mouse is over: it shows its
        /// hover look, and nothing else under the drag does.
        /// </summary>
        public UIElement DropTarget
        {
            get { return dropTarget; }
        }

        UIElement dropTarget;

        List<UIElement> popupStack = new List<UIElement>();

        // The popups (as in the stack: a wrapper, for a wrapped one) shown with dimBehind
        HashSet<UIElement> dimmedPopups = new HashSet<UIElement>();

        // The elements under the mouse, from the active element (the top popup, or the root) down to the deepest.
        // Sized up front for deep element trees, so hovering doesn't grow it during a frame
        List<UIElement> mouseOverPath = new List<UIElement>(32);

        // The path before the last update (the two lists swap each update), and where the mouse was then
        List<UIElement> lastMouseOverPath = new List<UIElement>(32);
        Vector2 lastMousePosition;

        public Layout()
        {
            Layout.Current = this;

            InputManager = new InputManager(this);

            AddDefaultMappings();
        }

        /// <summary>
        /// The named inputs UILayout's elements read, named for what they do, with their keyboard defaults. An app
        /// adds its own mappings to them (a gamepad's buttons to "Confirm", "Cancel" and the "Nav" ones, for example).
        /// The "Text" ones are a focused text box's editing keys, kept apart so that something mapped to "Confirm"
        /// doesn't also end editing. Keys a plugin editor would only read now and then don't claim them from its host
        /// (<see cref="KeyMapping.ClaimsKeys"/>).
        /// </summary>
        void AddDefaultMappings()
        {
            // Dialogs and lists
            // (not repeating: Enter held would also confirm the next dialog)
            InputManager.AddMapping("Confirm", new KeyMapping(InputKey.Enter));
            InputManager.AddMapping("Cancel", new KeyMapping(InputKey.Escape) { ClaimsKeys = false });

            // Moving a highlight or a value
            InputManager.AddMapping("NavLeft", new KeyMapping(InputKey.Left) { DoRepeat = true });
            InputManager.AddMapping("NavRight", new KeyMapping(InputKey.Right) { DoRepeat = true });
            InputManager.AddMapping("NavUp", new KeyMapping(InputKey.Up) { DoRepeat = true });
            InputManager.AddMapping("NavDown", new KeyMapping(InputKey.Down) { DoRepeat = true });
            InputManager.AddMapping("NavPageUp", new KeyMapping(InputKey.PageUp) { DoRepeat = true, ClaimsKeys = false });
            InputManager.AddMapping("NavPageDown", new KeyMapping(InputKey.PageDown) { DoRepeat = true, ClaimsKeys = false });
            InputManager.AddMapping("NavFirst", new KeyMapping(InputKey.Home) { ClaimsKeys = false });
            InputManager.AddMapping("NavLast", new KeyMapping(InputKey.End) { ClaimsKeys = false });

            // The key that makes a letter a command: Ctrl, or Cmd on macOS
            bool isMac = OperatingSystem.IsMacOS();

            InputKey leftCommand = isMac ? InputKey.LeftWindows : InputKey.LeftControl;
            InputKey rightCommand = isMac ? InputKey.RightWindows : InputKey.RightControl;

            // Fine adjustment, while held (hosts and plugins use either key)
            InputManager.AddMapping("Fine", new KeyMapping(InputKey.LeftShift, InputKey.RightShift, leftCommand, rightCommand) { ClaimsKeys = false });

            // Selecting, while held: moving a text box's cursor or clicking in it, or in a SwipeList's lines
            InputManager.AddMapping("TextSelect", new KeyMapping(InputKey.LeftShift, InputKey.RightShift) { ClaimsKeys = false });

            // A focused text box's editing (copying and selecting all also for a SwipeList's lines and a dialog's message)
            InputManager.AddMapping("TextLeft", new KeyMapping(InputKey.Left) { DoRepeat = true });
            InputManager.AddMapping("TextRight", new KeyMapping(InputKey.Right) { DoRepeat = true });
            InputManager.AddMapping("TextHome", new KeyMapping(InputKey.Home) { ClaimsKeys = false });
            InputManager.AddMapping("TextEnd", new KeyMapping(InputKey.End) { ClaimsKeys = false });

            // Mac keyboards often have no Home and End keys
            if (isMac)
            {
                InputManager.AddMapping("TextHome", new KeyMapping(InputKey.Left) { Modifier = leftCommand, ClaimsKeys = false });
                InputManager.AddMapping("TextHome", new KeyMapping(InputKey.Left) { Modifier = rightCommand, ClaimsKeys = false });
                InputManager.AddMapping("TextEnd", new KeyMapping(InputKey.Right) { Modifier = leftCommand, ClaimsKeys = false });
                InputManager.AddMapping("TextEnd", new KeyMapping(InputKey.Right) { Modifier = rightCommand, ClaimsKeys = false });
            }

            InputManager.AddMapping("TextDelete", new KeyMapping(InputKey.Back) { DoRepeat = true });
            InputManager.AddMapping("TextDeleteForward", new KeyMapping(InputKey.Delete) { DoRepeat = true, ClaimsKeys = false });
            InputManager.AddMapping("TextEnter", new KeyMapping(InputKey.Enter) { DoRepeat = true });
            InputManager.AddMapping("TextCopy", new KeyMapping(InputKey.C) { Modifier = leftCommand, ClaimsKeys = false });
            InputManager.AddMapping("TextCopy", new KeyMapping(InputKey.C) { Modifier = rightCommand, ClaimsKeys = false });
            InputManager.AddMapping("TextSelectAll", new KeyMapping(InputKey.A) { Modifier = leftCommand, ClaimsKeys = false });
            InputManager.AddMapping("TextSelectAll", new KeyMapping(InputKey.A) { Modifier = rightCommand, ClaimsKeys = false });
            InputManager.AddMapping("TextCut", new KeyMapping(InputKey.X) { Modifier = leftCommand, ClaimsKeys = false });
            InputManager.AddMapping("TextCut", new KeyMapping(InputKey.X) { Modifier = rightCommand, ClaimsKeys = false });
            InputManager.AddMapping("TextPaste", new KeyMapping(InputKey.V) { Modifier = leftCommand, ClaimsKeys = false });
            InputManager.AddMapping("TextPaste", new KeyMapping(InputKey.V) { Modifier = rightCommand, ClaimsKeys = false });
        }

        public virtual void Exiting()
        {
        }

        public UIImage AddImage(ContentLoader loader, string name)
        {
            images[name] = loader.LoadImage(name);

            return images[name];
        }

        public UIImage AddImage(string name, UIImage image)
        {
            images[name] = image;

            return images[name];
        }

        /// <summary>
        /// A sheet's white pixel (<see cref="ImageManifest.WhitePixelName"/>), as its manifest loads. Backends that draw
        /// rectangles from textures use it.
        /// </summary>
        protected internal virtual void AddSheetWhitePixel(UIImage image)
        {
        }

        public UIImage GetImage(string name)
        {
            return images[name];
        }

        public bool TryGetImage(string name, out UIImage image)
        {
            return images.TryGetValue(name, out image);
        }

        public UIFont AddFont(string name, UIFont font)
        {
            fonts[name] = font;

            return fonts[name];
        }

        public UIFont GetFont(string name)
        {
            return fonts[name];
        }

        public bool TryGetFont(string name, out UIFont font)
        {
            return fonts.TryGetValue(name, out font);
        }

        public virtual void SetBounds(in RectF bounds)
        {
            this.Bounds = bounds;
        }

        public void ClearDirtyRect()
        {
            haveDirty = false;
        }

        public virtual void AddDirtyRect(in RectF dirty)
        {
            if (float.IsNaN(dirty.Width) || float.IsNaN(dirty.Height))
                return;

            // Nothing to redraw (as an element not laid out yet): it would only stretch the dirty area to where it is
            if ((dirty.Width <= 0) || (dirty.Height <= 0))
                return;

            if (!haveDirty)
            {
                dirtyRect.Copy(dirty);

                haveDirty = true;
            }
            else
            {
                dirtyRect.UnionWith(dirty);
            }
        }

        public virtual void UpdateLayout()
        {
            layoutNeeded = false;

            if (RootUIElement != null)
                RootUIElement.SetBounds(Bounds, null);

            foreach (UIElement popup in popupStack)
            {
                popup.SetBounds(Bounds, null);
            }
        }

        public virtual void Draw()
        {
            Draw(RootUIElement);
        }

        public virtual void Update(float secondsElapsed)
        {
            SecondsElapsed = secondsElapsed;

            UpdateLoadingSheets();

            // A root set since the last layout, before input reaches it and before it draws
            if (layoutNeeded)
                UpdateLayout();

            if (InputIsActive)
            {
                InputManager.Update(secondsElapsed);

                foreach (Touch touch in InputManager.GetTouches())
                {
                    HandleTouch(touch);
                }
            }
            else
            {
                InputManager.DropEvents();
            }

            UIElement activeElement = ActiveUIElement;

            UpdateMouseOver(activeElement);

            UpdateToolTip();

            UpdateSecondaryButtons();

            // The mouse wheel goes to the element under the mouse, then up through the elements containing it until
            // one uses it
            int wheel = InputIsActive ? InputManager.MouseWheelDelta : 0;

            if (wheel != 0)
            {
                for (int i = mouseOverPath.Count - 1; i >= 0; i--)
                {
                    if (mouseOverPath[i].HandleMouseWheel(wheel))
                        break;
                }
            }

            // Keys the same way, while no element has keyboard focus (a text box being edited keeps them)
            if (InputIsActive && (FocusedElement == null))
            {
                for (int i = mouseOverPath.Count - 1; i >= 0; i--)
                {
                    if (mouseOverPath[i].HandleMouseOverInput(InputManager))
                        break;
                }
            }

            if (activeElement != null)
                activeElement.HandleInput(InputManager);
        }

        // The mouse's buttons other than the left one: a press goes to the element under the mouse, then up through the elements
        // containing it until one takes it. That one gets the button's moves and release, wherever the mouse is by then.
        void UpdateSecondaryButtons()
        {
            Vector2 position = InputManager.MousePosition;

            for (int b = (int)MouseButton.Left + 1; b < secondaryCapture.Length; b++)
            {
                MouseButton button = (MouseButton)b;
                UIElement element = secondaryCapture[b];

                if (element != null)
                {
                    bool isDown = InputManager.IsMouseButtonDown(button);
                    bool isReleased = InputManager.WasMouseReleased(button);

                    if ((isDown || isReleased) && (position != secondaryPosition))
                        element.HandleSecondaryButton(button, ETouchState.Moved, position);

                    if (isDown)
                        continue;

                    secondaryCapture[b] = null;

                    element.HandleSecondaryButton(button, isReleased ? ETouchState.Released : ETouchState.Invalid, position);
                }
                else if (InputManager.WasMousePressed(button) && !InDrag)
                {
                    SuppressToolTip();

                    for (int i = mouseOverPath.Count - 1; i >= 0; i--)
                    {
                        element = mouseOverPath[i];

                        if (element.HandleSecondaryButton(button, ETouchState.Pressed, position))
                        {
                            secondaryCapture[b] = element;

                            break;
                        }
                    }
                }
            }

            secondaryPosition = position;
        }

        /// <summary>The deepest visible element under the mouse, or null (the mouse is outside the layout, or over
        /// nothing). Only elements of the active element count: while a popup is open, what's under it isn't under the
        /// mouse.</summary>
        public UIElement MouseOverElement => (mouseOverPath.Count > 0) ? mouseOverPath[mouseOverPath.Count - 1] : null;

        /// <summary>Whether the mouse is over the element: the element is under the mouse, or contains the element that
        /// is (as CSS :hover). Updated once per <see cref="Update"/>.</summary>
        public bool IsMouseOver(UIElement element)
        {
            for (int i = 0; i < mouseOverPath.Count; i++)
            {
                if (mouseOverPath[i] == element)
                    return true;
            }

            return false;
        }

        // Finds the elements under the mouse, and tells the ones it entered or left, and the ones it moved within: an
        // element that looks different with the mouse over it changes its look then (the containers the mouse crossed
        // look the same, and do nothing).
        void UpdateMouseOver(UIElement activeElement)
        {
            (lastMouseOverPath, mouseOverPath) = (mouseOverPath, lastMouseOverPath);

            FindMouseOverPath(activeElement);

            // The paths share the elements down to where they part; the rest of each changed
            int same = 0;

            while ((same < mouseOverPath.Count) && (same < lastMouseOverPath.Count) &&
                (mouseOverPath[same] == lastMouseOverPath[same]))
            {
                same++;
            }

            Vector2 position = InputManager.MousePosition;

            for (int i = same; i < lastMouseOverPath.Count; i++)
                lastMouseOverPath[i].HandleMouseOverChanged(false, lastMousePosition, position);

            for (int i = same; i < mouseOverPath.Count; i++)
                mouseOverPath[i].HandleMouseOverChanged(true, lastMousePosition, position);

            if (position != lastMousePosition)
            {
                for (int i = 0; i < same; i++)
                    mouseOverPath[i].HandleMouseMoveOver(lastMousePosition, position);
            }

            lastMousePosition = position;
        }

        // The elements under the mouse, as touches find the element they go to: the last visible child (drawn on top)
        // whose bounds contain the point, down through lists and wrappers. While dragging, only down to the drop target
        // (none without one): what's under a drag doesn't look hovered, but what would take the drop does.
        void FindMouseOverPath(UIElement activeElement)
        {
            FindPathUnderMouse(activeElement);

            if (!InDrag)
                return;

            int targetIndex = (dropTarget != null) ? mouseOverPath.IndexOf(dropTarget) : -1;

            if (targetIndex < 0)
            {
                mouseOverPath.Clear();
            }
            else
            {
                mouseOverPath.RemoveRange(targetIndex + 1, mouseOverPath.Count - (targetIndex + 1));
            }
        }

        // Every element under the mouse, from the active element down
        void FindPathUnderMouse(UIElement activeElement)
        {
            mouseOverPath.Clear();

            Vector2 position = InputManager.MousePosition;

            if ((activeElement == null) || !Bounds.Contains(position))
                return;

            UIElement element = activeElement;

            while ((element != null) && element.Visible && element.HitTestVisible && element.LayoutBounds.Contains(position))
            {
                mouseOverPath.Add(element);

                UIElement next = null;

                if (element is UIElementWrapper wrapper)
                {
                    next = wrapper.Child;
                }
                else if (element is ListUIElement list)
                {
                    for (int i = list.Children.Count - 1; i >= 0; i--)
                    {
                        UIElement child = list.Children[i];

                        if (child.Visible && child.HitTestVisible && child.LayoutBounds.Contains(position))
                        {
                            next = child;

                            break;
                        }
                    }
                }

                element = next;
            }
        }

        public virtual void Draw(UIElement startElement)
        {
            if (!haveDirty)
                return;

            if (startElement != null)
                startElement.Draw();

            // The dim goes under the top popup asking for it (over everything behind it, once)
            int dimIndex = -1;

            if (Theme.PopupDim.A > 0)
            {
                for (int i = popupStack.Count - 1; i >= 0; i--)
                {
                    if (dimmedPopups.Contains(popupStack[i]))
                    {
                        dimIndex = i;

                        break;
                    }
                }
            }

            for (int i = 0; i < popupStack.Count; i++)
            {
                // Over the whole layout: the hosts redraw it all, or clip drawing to the dirty area (Skia)
                if (i == dimIndex)
                    GraphicsContext.DrawRectangle(Bounds, Theme.PopupDim);

                popupStack[i].Draw();
            }

            if (toolTipShown)
                toolTipFrame.Draw();

            if (haveDropCue)
            {
                dropCueOutline.Draw();

                if (haveDropMarker)
                    dropCueMarker.Draw();
            }

            if (dragVisual != null)
                dragVisual.Draw();

            ClearDirtyRect();
        }

        /// <summary>
        /// The element keys and typed text go to (a text box being edited), or null. An element takes it with
        /// <see cref="SetFocus"/>, for example when pressed; a press anywhere else in the layout takes it away, as does a
        /// popup showing or closing (the element may be under the popup, or in it).
        /// </summary>
        public UIElement FocusedElement { get; private set; }

        // Whether the press being handled focused an element (one that didn't loses focus)
        bool pressFocused;

        /// <summary>Gives the element keyboard focus (null: none). The element losing it and the one getting it are
        /// told (<see cref="UIElement.HandleFocusChanged"/>).</summary>
        public void SetFocus(UIElement element)
        {
            pressFocused = true;

            if (element == FocusedElement)
                return;

            UIElement lost = FocusedElement;

            FocusedElement = element;

            if (lost != null)
                lost.HandleFocusChanged(false);

            if (element != null)
                element.HandleFocusChanged(true);
        }

        // Typed text goes to the focused element; with none, to the active element (and in it, whoever takes it)
        public bool HandleTextInput(char c)
        {
            if (FocusedElement != null)
                return FocusedElement.HandleTextInput(c);

            UIElement activeElement = ActiveUIElement;

            if (activeElement != null)
                return activeElement.HandleTextInput(c);

            return false;
        }

        public bool HandleTouch(in Touch touch)
        {
            // Outside the layout only touches that something has captured (or is dragging) still count, so that
            // a drag released outside the window still ends.
            if (!Bounds.Contains(touch.Position) && !touchCapture.ContainsKey(touch.TouchID) &&
                !((dragObject != null) && (dragTouchID == touch.TouchID)))
                return false;

            UIElement activeElement = ActiveUIElement;

            TouchPosition = touch.Position;

            if (touch.TouchState == ETouchState.Pressed)
            {
                TouchPressPosition = touch.Position;

                SuppressToolTip();
            }

            if ((dragObject != null) && (dragTouchID == touch.TouchID))
            {
                switch (touch.TouchState)
                {
                    case ETouchState.Moved:
                        MoveDragVisual(touch.Position);

                        DragOver(activeElement, touch);
                        break;
                    case ETouchState.Released:
                        UIElement dropElement = activeElement.AcceptsDrop(dragInitiator, dragObject, touch);

                        if ((dropElement != null) && dropElement.HandleDrop(dragInitiator, dragObject, touch))
                        {
                            dragInitiator.HandleDragCompleted(dragObject);
                        }
                        else
                        {
                            dragInitiator.HandleDragCancelled(dragObject);
                        }

                        EndDrag();

                        break;
                    case ETouchState.Held:
                        DragOver(activeElement, touch);
                        break;
                    case ETouchState.Invalid:
                        dragInitiator.HandleDragCancelled(dragObject);

                        EndDrag();

                        break;
                }

                return true;
            }

            if (touchCapture.ContainsKey(touch.TouchID))
            {
                bool result = touchCapture[touch.TouchID].HandleTouch(touch);

                if ((touch.TouchState == ETouchState.Invalid) || (touch.TouchState == ETouchState.Released))
                {
                    touchCapture.Remove(touch.TouchID);
                }

                return result;
            }
            else
            {
                if (activeElement != null)
                {
                    bool press = (touch.TouchState == ETouchState.Pressed);

                    if (press)
                        pressFocused = false;

                    bool handled = activeElement.HandleTouch(touch);

                    // Pressed anywhere but on an element that takes focus (as the focused text box itself): the focused
                    // element loses it
                    if (press && !pressFocused)
                        SetFocus(null);

                    return handled;
                }
            }

            return false;
        }

        public void BeginDrag(UIElement initiator, int touchID, object obj, UIImage image, float offsetX, float offsetY)
        {
            BeginDrag(initiator, touchID, obj, image, offsetX, offsetY, UIColor.White);
        }

        /// <summary>Starts dragging the object, with the image (tinted with the color) following the touch.</summary>
        public void BeginDrag(UIElement initiator, int touchID, object obj, UIImage image, float offsetX, float offsetY,
            UIColor color)
        {
            BeginDrag(initiator, touchID, obj, new ImageElement(image) { Color = color }, offsetX, offsetY);
        }

        /// <summary>
        /// Starts dragging the object, with the element following the touch: drawn over everything (it takes no input),
        /// its top left at the touch plus the offset (layout units), at the size it has now. Begin it while handling the
        /// touch (it shows at <see cref="TouchPosition"/> right away).
        /// </summary>
        public void BeginDrag(UIElement initiator, int touchID, object obj, UIElement visual, float offsetX, float offsetY)
        {
            if (dragVisual != null)
                dragVisual.InvalidateVisual();

            dragInitiator = initiator;
            dragTouchID = touchID;
            dragObject = obj;
            dragVisual = visual;
            dragVisualOffset = new Vector2(offsetX, offsetY);

            visual.GetSize(out dragVisualWidth, out dragVisualHeight);

            PlaceDragVisual(TouchPosition);
        }

        /// <summary>
        /// The default drag visual: the theme's frame, the size of the bounds, with a faint accent fill and the accent
        /// border (it shows the size of what's dragged, not its content).
        /// </summary>
        internal UIElement DragGhost(in RectF bounds)
        {
            UITheme theme = Theme;

            if (dragGhost == null)
                dragGhost = new Frame();

            dragGhost.DesiredWidth = bounds.Width;
            dragGhost.DesiredHeight = bounds.Height;
            dragGhost.FillColor = new UIColor(theme.Accent.R, theme.Accent.G, theme.Accent.B, (byte)64);
            dragGhost.BorderColor = theme.Accent;

            return dragGhost;
        }

        // The drag visual's old place and its new one are redrawn
        void MoveDragVisual(in Vector2 position)
        {
            dragVisual.InvalidateVisual();

            PlaceDragVisual(position);
        }

        void PlaceDragVisual(in Vector2 position)
        {
            dragVisual.SetBounds(new RectF(position.X + dragVisualOffset.X, position.Y + dragVisualOffset.Y,
                dragVisualWidth, dragVisualHeight), null);

            dragVisual.InvalidateVisual();
        }

        // The drag is at the touch: the element that would take the drop there is the target, and it's told where
        void DragOver(UIElement activeElement, in Touch touch)
        {
            SetDropTarget(activeElement.AcceptsDrop(dragInitiator, dragObject, touch));

            if (dropTarget != null)
                dropTarget.HandleDragOver(dragObject, touch);
        }

        // The element that would take the drop changed: the one it was is told, then the new one
        void SetDropTarget(UIElement target)
        {
            if (target == dropTarget)
                return;

            UIElement last = dropTarget;

            dropTarget = target;

            // The old target's cue goes; the new one shows its own as the drag moves over it
            ClearDropCue();

            if (last != null)
                last.HandleDropTargetChanged(false, dragObject);

            if (target != null)
                target.HandleDropTargetChanged(true, dragObject);
        }

        /// <summary>
        /// While dragging, shows where a drop would go: an outline (the theme's frame border, in the accent color)
        /// around what takes it, and a marker (an accent bar) where it would land, or none. Drawn over everything but the
        /// drag visual; it takes no input. The drop target sets it (<see cref="DragDropHandler.HandleDragOver"/>; a list
        /// does by default); it's cleared when the target changes and when the drag ends.
        /// </summary>
        public void SetDropCue(in RectF outline, in RectF? marker)
        {
            // As it is: a drag over a list sets it again in every update
            if (haveDropCue && outline.Equals(dropCueOutlineBounds) && EqualityComparer<RectF?>.Default.Equals(marker, dropCueMarkerBounds))
                return;

            ClearDropCue();

            dropCueOutlineBounds = outline;
            dropCueMarkerBounds = marker;

            if (dropCueOutline == null)
            {
                // Stretched: placed in the bounds given, they fill them (by default an element takes its own size, at the
                // top left)
                dropCueOutline = new NinePatchWrapper(Theme.FrameBorder)
                {
                    DrawCenter = false,
                    HorizontalAlignment = EHorizontalAlignment.Stretch,
                    VerticalAlignment = EVerticalAlignment.Stretch
                };

                dropCueMarker = new UIElement
                {
                    HorizontalAlignment = EHorizontalAlignment.Stretch,
                    VerticalAlignment = EVerticalAlignment.Stretch
                };
            }

            // The theme's, as it is now
            dropCueOutline.Image = Theme.FrameBorder;
            dropCueOutline.Color = Theme.Accent;
            dropCueMarker.BackgroundColor = Theme.Accent;

            dropCueOutline.SetBounds(outline, null);
            haveDropCue = true;

            dropCueOutline.InvalidateVisual();

            if (marker.HasValue)
            {
                dropCueMarker.SetBounds(marker.Value, null);
                haveDropMarker = true;

                dropCueMarker.InvalidateVisual();
            }
        }

        /// <summary>Hides the drop cue (<see cref="SetDropCue"/>), if shown.</summary>
        public void ClearDropCue()
        {
            if (!haveDropCue)
                return;

            dropCueOutline.InvalidateVisual();

            if (haveDropMarker)
                dropCueMarker.InvalidateVisual();

            haveDropCue = false;
            haveDropMarker = false;
        }

        void EndDrag()
        {
            // Told while the drag's object is still known
            SetDropTarget(null);

            ClearDropCue();

            dragVisual.InvalidateVisual();

            dragObject = null;
            dragVisual = null;
        }

        internal bool CaptureTouch(int touchID, UIElement captureElement)
        {
            if (touchCapture.ContainsKey(touchID))
                return false;

            touchCapture[touchID] = captureElement;

            return true;
        }

        internal void ReleaseTouch(int touchID, UIElement captureElement)
        {
            if (touchCapture.ContainsKey(touchID) && touchCapture[touchID] == captureElement)
            {
                touchCapture.Remove(touchID);
            }
        }

        /// <summary>
        /// Shows the popup, where its alignment puts it. It stays until it's closed; behind an <see cref="InputDialog"/> everything
        /// is dimmed (<see cref="InputDialog.DimBehind"/>).
        /// </summary>
        public void ShowPopup(UIElement popup)
        {
            // Keys don't go on to an element under the popup (the popup can focus one of its own once shown)
            SetFocus(null);

            popupStack.Add(popup);

            popup.SetBounds(Bounds, null);

            if (popup is LightDismissWrapper wrapper)
            {
                // A wrapper made by its owner (kept to show again): the popup in it is told, as when ShowPopup wraps it
                PopupShown(wrapper);
            }
            else if (popup is IPopup)
            {
                (popup as IPopup).CloseAction = CloseActionFor(popup);

                (popup as IPopup).Opened();
            }

            AddDirtyRect(PopupArea(popup));

            if (DimsBehind(popup))
                DimBehindTopPopup();
        }

        // Whether the popup dims what's behind it without being asked to (a wrapped one, its owner's wrapper too)
        static bool DimsBehind(UIElement popup)
        {
            if (popup is LightDismissWrapper wrapper)
                popup = wrapper.Child;

            return (popup is InputDialog dialog) && dialog.DimBehind;
        }

        // The popup in the wrapper, shown: it closes with the wrapper, and is told it's open
        static void PopupShown(LightDismissWrapper wrapper)
        {
            if (wrapper.Child is IPopup popup)
            {
                popup.CloseAction = wrapper.CloseAction;

                popup.Opened();
            }
        }

        /// <summary>
        /// Shows the popup (where its alignment puts it); with closeOnOutsideClick, a click outside it closes it, as a
        /// context menu's does (for lists and pickers, not for dialogs that wait for an answer). With dimBehind,
        /// everything behind it is dimmed (<see cref="UITheme.PopupDim"/>) while it shows: for pickers and other popups
        /// that hold the user's attention, not for lists and menus. An <see cref="InputDialog"/> dims without it
        /// (<see cref="InputDialog.DimBehind"/>).
        /// </summary>
        public void ShowPopup(UIElement popup, bool closeOnOutsideClick, bool dimBehind = false)
        {
            if (closeOnOutsideClick)
            {
                ShowWrappedPopup(popup, new LightDismissWrapper());
            }
            else
            {
                ShowPopup(popup);
            }

            if (dimBehind)
                DimBehindTopPopup();
        }

        // The popup just shown dims everything behind it: its entry in the stack (the wrapper, for a wrapped one)
        void DimBehindTopPopup()
        {
            dimmedPopups.Add(popupStack[popupStack.Count - 1]);

            AddDirtyRect(Bounds);
        }

        // What a popup shows: a wrapper closing it on outside clicks covers the layout (or reaches from its corner, for
        // a placed one), but only its child is drawn
        static RectF PopupArea(UIElement popup)
        {
            if ((popup is LightDismissWrapper wrapper) && (wrapper.Child != null))
                return wrapper.Child.layoutBounds;

            return popup.layoutBounds;
        }

        // An action closing the popup. Its own method: a lambda capturing ShowPopup's parameter would make every
        // ShowPopup call allocate the captured state, also for popups that need no close action.
        Action CloseActionFor(UIElement popup)
        {
            return delegate { ClosePopup(popup); };
        }

        /// <summary>
        /// Shows the popup at the anchor point, closing on a click outside it; with dimBehind, everything behind it is
        /// dimmed while it shows.
        /// </summary>
        public void ShowPopup(UIElement popup, in Vector2 anchorPoint, bool dimBehind = false)
        {
            ShowWrappedPopup(popup, new ContextUIElementWrapper(anchorPoint));

            if (dimBehind)
                DimBehindTopPopup();
        }

        /// <summary>
        /// Shows the popup just below the anchor bounds (an element's), left-aligned with them; above them when it
        /// doesn't fit below. The popup should be Left- and Top-aligned (not Absolute or Stretch). With dimBehind,
        /// everything behind it is dimmed while it shows.
        /// </summary>
        public void ShowPopup(UIElement popup, in RectF anchorBounds, bool dimBehind = false)
        {
            ShowWrappedPopup(popup, new ContextUIElementWrapper(anchorBounds));

            if (dimBehind)
                DimBehindTopPopup();
        }

        // The popup in a wrapper that closes it on outside clicks (and places it, for a context popup)
        void ShowWrappedPopup(UIElement popup, LightDismissWrapper wrapper)
        {
            // Keys don't go on to an element under the popup
            SetFocus(null);

            wrapper.Child = popup;

            popupStack.Add(wrapper);

            wrapper.SetBounds(Bounds, null);

            PopupShown(wrapper);

            AddDirtyRect(popup.layoutBounds);

            if (DimsBehind(popup))
                DimBehindTopPopup();
        }

        public void ShowContinuePopup(string text)
        {
            ShowContinuePopup(text, null);
        }

        public void ShowContinuePopup(UIElement contents)
        {
            ShowContinuePopup(contents, null);
        }

        public void ShowContinuePopup(string text, Action continueAction)
        {
            ShowContinuePopup(new TextBlock(text), continueAction);
        }

        /// <summary>A message with one button, Continue: Enter and Escape both do it.</summary>
        public void ShowContinuePopup(UIElement contents, Action continueAction)
        {
            ShowPopup(new InputDialog(contents,
                new DialogInput
                {
                    Text = "Continue",
                    Action = continueAction,
                    CloseOnInput = true,
                    IsPrimary = true,
                    IsCancel = true
                }), closeOnOutsideClick: false, dimBehind: true);
        }

        public void ShowConfirmationPopup(string text, Action confirmAction, bool defaultToNo = false)
        {
            ShowConfirmationPopup(new TextBlock(text), confirmAction, defaultToNo);
        }

        /// <summary>
        /// A question with Yes (Enter) and No (Escape). With defaultToNo (for something that can't be undone, like a
        /// delete), No is the default instead: Enter and Escape both do it.
        /// </summary>
        public void ShowConfirmationPopup(UIElement contents, Action confirmAction, bool defaultToNo = false)
        {
            ShowPopup(new InputDialog(contents,
                new DialogInput { Text = "Yes", Action = confirmAction, CloseOnInput = true, IsPrimary = !defaultToNo },
                new DialogInput { Text = "No", CloseOnInput = true, IsPrimary = defaultToNo, IsCancel = true }), closeOnOutsideClick: false, dimBehind: true);
        }

        public void ShowBackPopup(string text)
        {
            ShowBackPopup(new TextBlock(text));
        }

        /// <summary>A message with one button, Back (Escape).</summary>
        public void ShowBackPopup(UIElement contents)
        {
            ShowPopup(new InputDialog(contents, new DialogInput { Text = "Back", CloseOnInput = true, IsCancel = true }),
                closeOnOutsideClick: false, dimBehind: true);
        }

        public void ShowTextInputPopup(string prompt, Action<string> confirmAction)
        {
            ShowTextInputPopup(prompt, null, confirmAction);
        }

        /// <summary>A dialog asking for a line of text: the prompt over a <see cref="TextBox"/>, with Ok and Cancel.
        /// Enter is Ok, Escape is Cancel.</summary>
        public void ShowTextInputPopup(string prompt, string defaultText, Action<string> confirmAction)
        {
            if (Windowing.TextDialog.IsNeeded)
            {
                // Null if it was cancelled
                Layout.Current.GetKeyboardInput(prompt, defaultText, delegate (string str, object obj)
                {
                    if (str != null)
                        confirmAction(str);
                }, null);

                return;
            }

            VerticalStack stack = new VerticalStack
            {
                HorizontalAlignment = EHorizontalAlignment.Stretch,
                VerticalAlignment = EVerticalAlignment.Stretch,
                ChildSpacing = 6
            };

            stack.Children.Add(new TextBlock(prompt));

            TextBox textBox = new TextBox(256)
            {
                HorizontalAlignment = EHorizontalAlignment.Stretch,
                DesiredWidth = 300
            };
            stack.Children.Add(textBox);

            textBox.SetText(defaultText);

            var dialog = new InputDialog(stack,
                new DialogInput
                {
                    Text = "Ok",
                    Action = delegate
                    {
                        confirmAction(textBox.GetText());
                    },
                    CloseOnInput = true,
                    IsPrimary = true
                },
                new DialogInput { Text = "Cancel", CloseOnInput = true, IsCancel = true });

            // Enter in the text box (which has the focus, so the dialog leaves Enter to it)
            textBox.EnterAction = delegate
            {
                dialog.Exit();
                confirmAction(textBox.GetText());
            };

            ShowPopup(dialog, closeOnOutsideClick: false, dimBehind: true);

            // Typing goes to the text box (focused once the dialog shows: showing a popup takes focus away)
            textBox.Focus();
        }

        /// <summary>
        /// Closes the popup: the element given to ShowPopup (also when it was shown in a wrapper). An
        /// <see cref="IPopup"/> is told (<see cref="IPopup.Closed"/>). Nothing happens if it isn't shown.
        /// </summary>
        public void ClosePopup(UIElement popup)
        {
            // Keys don't go on to an element in the closed popup
            SetFocus(null);

            UIElement shown = popup;

            if (!popupStack.Contains(popup))
            {
                // Shown in a wrapper: the wrapper is the one in the stack
                foreach (UIElement element in popupStack)
                {
                    if ((element is LightDismissWrapper wrapper) && (wrapper.Child == popup))
                    {
                        shown = wrapper;

                        break;
                    }
                }
            }

            if (!popupStack.Remove(shown))
                return;

            AddDirtyRect(PopupArea(shown));

            // Its dim goes: everything behind it is drawn again
            if (dimmedPopups.Remove(shown))
                AddDirtyRect(Bounds);

            // The popup itself, not the wrapper showing it
            UIElement closed = (shown is LightDismissWrapper shownWrapper) ? shownWrapper.Child : shown;

            if (closed is IPopup closedPopup)
                closedPopup.Closed();
        }

        /// <summary>Asks for a line of text in a dialog of the system's. The callback gets it, or null if it was cancelled: on the
        /// calling thread if that has a SynchronizationContext (as Android's UI thread), otherwise on another.</summary>
        public void GetKeyboardInput(string title, string defaultText, Action<string, object> callback, object userData)
        {
            TaskScheduler scheduler = (System.Threading.SynchronizationContext.Current != null) ?
                TaskScheduler.FromCurrentSynchronizationContext() : TaskScheduler.Default;

            GetKeyboardInputAsync(title, defaultText).ContinueWith(t => callback(t.Result, userData), scheduler);
        }

        public virtual Task<string> GetKeyboardInputAsync(string title, string defaultText)
        {
            if (Windowing.TextDialog.IsNeeded)
                return Windowing.TextDialog.Show(title, defaultText);

            throw new NotImplementedException();
        }
    }

    /// <summary>
    /// Holds a popup (its child) that closes when clicked outside of it ("light dismiss", as a context menu or a list
    /// to pick from): a click released outside the child closes it, one inside goes to the child. As the top popup it
    /// gets every click, wherever it is; it covers the layout, and the child keeps its own alignment in it. Touches the
    /// child has captured (a drag released outside it) still go to the child, not here.
    /// </summary>
    public class LightDismissWrapper : UIElementWrapper
    {
        public LightDismissWrapper()
        {
            HorizontalAlignment = EHorizontalAlignment.Stretch;
            VerticalAlignment = EVerticalAlignment.Stretch;
        }

        Action closeAction;

        /// <summary>
        /// Closes this wrapper (and so the popup in it): the popup's <see cref="IPopup.CloseAction"/>. Made once, so a
        /// wrapper shown again allocates nothing.
        /// </summary>
        public Action CloseAction
        {
            get
            {
                if (closeAction == null)
                    closeAction = delegate { Layout.Current.ClosePopup(this); };

                return closeAction;
            }
        }

        public override bool HandleTouch(in Touch touch)
        {
            if ((touch.TouchState == ETouchState.Invalid) || ((touch.TouchState == ETouchState.Released) && !Child.ContentBounds.Contains(touch.Position)))
            {
                Layout.Current.ClosePopup(this);

                return true;
            }

            if (Child.ContentBounds.Contains(touch.Position))
                return base.HandleTouch(touch);

            return false;
        }
    }

    /// <summary>
    /// Places a popup at an anchor, inside the bounds it's given, and closes it on a click outside it (as
    /// <see cref="LightDismissWrapper"/>). Anchored at a point (a context menu), the popup's top left goes there, flipped
    /// to the point's left or above it when it doesn't fit. Anchored to an element's bounds (a drop-down's list), it goes
    /// just below them, left-aligned with them; above them when it doesn't fit below, and moved left as far as it needs
    /// to fit across.
    /// </summary>
    public class ContextUIElementWrapper : LightDismissWrapper
    {
        bool anchoredToBounds;
        RectF anchorBounds;

        public ContextUIElementWrapper(Vector2 point)
        {
            HorizontalAlignment = EHorizontalAlignment.Absolute;
            VerticalAlignment = EVerticalAlignment.Absolute;

            AnchorPoint = point;
        }

        public ContextUIElementWrapper(in RectF anchor)
        {
            HorizontalAlignment = EHorizontalAlignment.Absolute;
            VerticalAlignment = EVerticalAlignment.Absolute;

            AnchorBounds = anchor;
        }

        /// <summary>Where the child is placed (moved to fit the bounds it's given), so the wrapper can be shown again
        /// elsewhere.</summary>
        public Vector2 AnchorPoint
        {
            get { return new Vector2(anchorBounds.X, anchorBounds.Y); }

            set
            {
                anchorBounds = new RectF(value.X, value.Y, 0, 0);
                anchoredToBounds = false;
            }
        }

        /// <summary>The bounds the child is placed below (or above), so the wrapper can be shown again
        /// elsewhere.</summary>
        public RectF AnchorBounds
        {
            get { return anchorBounds; }

            set
            {
                anchorBounds = value;
                anchoredToBounds = true;
            }
        }

        /// <summary>
        /// Anchored to bounds: the child gets at least the anchor's width (a drop-down's list, as wide as the
        /// drop-down). The child takes it if it stretches across (HorizontalAlignment Stretch); its own size (its
        /// content, or DesiredWidth) still counts when it's wider.
        /// </summary>
        public bool MinWidthFromAnchor { get; set; }

        public override void SetBounds(in RectF bounds, UIElement parent)
        {
            float horizontalOffset = anchorBounds.X - bounds.X;
            float verticalOffset = anchorBounds.Bottom - bounds.Y;

            float width, height;

            // The child's size (DesiredWidth here is the room this wrapper gave it last time: not counted)
            DesiredWidth = 0;

            base.GetContentSize(out width, out height);

            if (anchoredToBounds && MinWidthFromAnchor)
                width = Math.Min(Math.Max(width, anchorBounds.Width), bounds.Width);

            // The room the child is given (Absolute: this wrapper's size is its content's, or this)
            DesiredWidth = width;

            if ((horizontalOffset + width) > bounds.Width)
            {
                if (anchoredToBounds)
                    horizontalOffset = bounds.Width - width;
                else
                    horizontalOffset = anchorBounds.X - bounds.X - width;

                if (horizontalOffset < 0)
                    horizontalOffset = 0;
            }

            if ((verticalOffset + height) > bounds.Height)
            {
                verticalOffset = anchorBounds.Y - bounds.Y - height;

                if (verticalOffset < 0)
                    verticalOffset = 0;
            }

            Margin = new LayoutPadding(horizontalOffset, verticalOffset);

            base.SetBounds(bounds, parent);
        }
    }
}
