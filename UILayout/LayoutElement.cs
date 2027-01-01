using System;
using System.Collections.Generic;
using System.Numerics;

namespace UILayout
{
    public class LayoutElement : UIElement
    {
    }

    public class UIElementWrapper : LayoutElement
    {
        public virtual UIElement Child { get; set; }

        protected override void GetContentSize(out float width, out float height)
        {
            if (Child != null)
                Child.GetSize(out width, out height);
            else
            {
                width = 0;
                height = 0;
            }
        }

        public override void UpdateContentLayout()
        {
            base.UpdateContentLayout();

            if (Child != null)
                Child.SetBounds(ContentBounds, this);
        }

        protected override void DrawContents()
        {
            base.DrawContents();

            if (Child != null)
                Child.Draw();
        }

        public override bool HandleTextInput(char c)
        {
            if (Child != null)
                return Child.HandleTextInput(c);

            return false;
        }

        public override bool HandleTouch(in Touch touch)
        {
            if (Child != null)
                return Child.HandleTouch(touch);

            return false;
        }

        public override void HandleInput(InputManager inputManager)
        {
            if (Child != null)
                Child.HandleInput(inputManager);
        }

        public override UIElement AcceptsDrop(UIElement dragElement, object dropObject, in Touch touch)
        {
            if (Child != null)
            {
                UIElement dropElement = Child.AcceptsDrop(dragElement, dropObject, touch);

                if (dropElement != null)
                    return dropElement;
            }

            return base.AcceptsDrop(dragElement, dropObject, touch);
        }
    }

    /// <summary>Where a stack's children go when there is more room than they need
    /// (<see cref="ListUIElement.ChildDistribution"/>).</summary>
    public enum EChildDistribution
    {
        /// <summary>Together at the start.</summary>
        Packed,
        /// <summary>The first at the start and the last at the end, with equal space between them.</summary>
        SpaceBetween,
        /// <summary>Equal space before, between and after them.</summary>
        SpaceEvenly
    }

    public class ListUIElement : LayoutElement
    {
        protected List<UIElement> children = new List<UIElement>();

        public bool DrawInReverse { get; set; }
        public float ChildSpacing { get; set; }
        public bool ChildrenEqualSize { get; set; }

        /// <summary>
        /// In a stack, makes the boxes in it (framed buttons, drop-downs and text boxes: <see cref="UIElement.CanMatchAutoSize"/>)
        /// line up: in a <see cref="HorizontalStack"/> each is as high as the tallest of them, in a <see cref="VerticalStack"/> as wide
        /// as the widest. Only those whose alignment in that direction is Auto; one with a DesiredHeight (or DesiredWidth) counts, but
        /// keeps it. Off by default.
        /// </summary>
        public bool MatchAutoSize { get; set; }

        /// <summary>
        /// What a stack does with the room its children leave (Packed by default). Stretched children take that room
        /// themselves, as equal-sized ones do, so it only matters without any; and the stack needs the room: stretch it.
        /// <see cref="ChildSpacing"/> is still the least space between two children.
        /// </summary>
        public EChildDistribution ChildDistribution { get; set; } = EChildDistribution.Packed;

        public virtual List<UIElement> Children
        {
            get { return children; }
            set { children = value; }
        }

        /// <summary>Whether a visible child follows the one at <paramref name="index"/>: spacing goes only between
        /// visible children, so hidden ones at the end leave no gap.</summary>
        protected bool HasVisibleChildAfter(int index)
        {
            for (int i = index + 1; i < children.Count; i++)
            {
                if (children[i].Visible)
                    return true;
            }

            return false;
        }

        // Where a stack's children start and the space between them, when they (count of them) leave spareRoom, after
        // their own sizes and the spacing between them, and none of them takes it
        internal void GetDistribution(float spareRoom, int count, out float start, out float spacing)
        {
            start = 0;
            spacing = ChildSpacing;

            if (spareRoom <= 0)
                return;

            if ((ChildDistribution == EChildDistribution.SpaceBetween) && (count > 1))
            {
                spacing += spareRoom / (count - 1);
            }
            else if (ChildDistribution == EChildDistribution.SpaceEvenly)
            {
                spacing = Math.Max(ChildSpacing, (spareRoom + (ChildSpacing * (count - 1))) / (count + 1));

                // What's left at the two ends
                start = (spareRoom - ((spacing - ChildSpacing) * (count - 1))) / 2;
            }
        }

        protected override void DrawContents()
        {
            if (!Visible)
                return;

            base.DrawContents();

            if (DrawInReverse)
            {
                for (int i = children.Count - 1; i >= 0; i--)
                {
                    (children[i] as UIElement).Draw();
                }
            }
            else
            {
                foreach (UIElement child in children)
                {
                    child.Draw();
                }
            }
        }

        public UIElement FindChildContainingPoint(float x, float y)
        {
            for (int i = Children.Count - 1; i >= 0; i--)
            {
                UIElement child = Children[i] as UIElement;

                if (child.Visible && child.HitTestVisible && child.ContentBounds.Contains(x, y))
                {
                    return child;
                }
            }

            return null;
        }

        public UIElement FindClosestChild(in Vector2 point)
        {
            float minDist = float.MaxValue;
            UIElement minChild = null;

            for (int i = Children.Count - 1; i >= 0; i--)
            {
                UIElement child = Children[i] as UIElement;

                if (child.Visible)
                {
                    float dist = Vector2.Distance(point, child.ContentBounds.Center);

                    if (dist < minDist)
                    {
                        minDist = dist;

                        minChild = child;
                    }
                }
            }

            return minChild;
        }

        public override bool HandleTouch(in Touch touch)
        {
            for (int i = Children.Count - 1; i >= 0; i--)
            {
                UIElement child = Children[i] as UIElement;

                if (child.Visible && child.HitTestVisible && child.LayoutBounds.Contains(touch.Position))
                {
                    if (child.HandleTouch(touch))
                        return true;
                }
            }

            return base.HandleTouch(touch);
        }

        public override bool HandleTextInput(char c)
        {
            for (int i = Children.Count - 1; i >= 0; i--)
            {
                UIElement child = Children[i] as UIElement;

                if (child.Visible)
                {
                    if (child.HandleTextInput(c))
                        return true;
                }
            }

            return base.HandleTextInput(c);
        }

        public override void HandleInput(InputManager inputManager)
        {
            base.HandleInput(inputManager);

            for (int i = Children.Count - 1; i >= 0; i--)
            {
                UIElement child = Children[i] as UIElement;

                if (child.Visible)
                    child.HandleInput(inputManager);
            }
        }

        public override UIElement AcceptsDrop(UIElement dragElement, object dropObject, in Touch touch)
        {
            for (int i = Children.Count - 1; i >= 0; i--)
            {
                UIElement child = Children[i] as UIElement;

                if (child.Visible && child.HitTestVisible && child.LayoutBounds.Contains(touch.Position))
                {
                    UIElement dropElement = child.AcceptsDrop(dragElement, dropObject, touch);

                    if (dropElement != null)
                        return dropElement;
                }
            }

            return base.AcceptsDrop(dragElement, dropObject, touch);
        }
    }

    public class VerticalStack : ListUIElement
    {
        bool MatchesWidth(UIElement child)
        {
            return MatchAutoSize && child.CanMatchAutoSize && (child.HorizontalAlignment == EHorizontalAlignment.Auto);
        }

        public override EHorizontalAlignment GetAutoHorizontalAlignment(UIElement child)
        {
            // It's given the matched width
            if (MatchesWidth(child) && (child.DesiredWidth == 0))
                return EHorizontalAlignment.Stretch;

            return base.GetAutoHorizontalAlignment(child);
        }

        protected override void GetContentSize(out float width, out float height)
        {
            width = 0;
            height = 0;

            for (int i = 0; i < children.Count; i++)
            {
                UIElement child = children[i] as UIElement;

                if (!child.Visible)
                    continue;

                float childWidth;
                float childHeight;

                child.GetSize(out childWidth, out childHeight);

                if (childWidth > width)
                    width = childWidth;

                height += childHeight;

                if (HasVisibleChildAfter(i))
                {
                    height += ChildSpacing;
                }
            }
        }

        public override void UpdateContentLayout()
        {
            base.UpdateContentLayout();

            float neededHeight = 0;
            float matchWidth = 0;

            int visibleChildCount = 0;
            int greedyChildCount = 0;

            for (int i = 0; i < children.Count; i++)
            {
                UIElement child = children[i] as UIElement;

                if (!child.Visible)
                    continue;

                float childWidth;
                float childHeight;

                child.GetSize(out childWidth, out childHeight);

                visibleChildCount++;
                neededHeight += childHeight;

                if (MatchesWidth(child))
                    matchWidth = Math.Max(matchWidth, childWidth - child.Margin.Left - child.Margin.Right);

                if (HasVisibleChildAfter(i))
                {
                    neededHeight += ChildSpacing;
                }

                if (ChildrenEqualSize || (child.VerticalAlignment == EVerticalAlignment.Stretch))
                    greedyChildCount++;
            }

            float spareHeight = ContentBounds.Height - neededHeight;

            // Shared by the stretched children; without any, it goes around the children
            float extraHeight = 0;
            float yOffset = 0;
            float spacing = ChildSpacing;

            if (greedyChildCount > 0)
                extraHeight = spareHeight / greedyChildCount;
            else
                GetDistribution(spareHeight, visibleChildCount, out yOffset, out spacing);

            for (int i = 0; i < children.Count; i++)
            {
                UIElement child = children[i] as UIElement;

                if (!child.Visible)
                    continue;

                float width = ContentBounds.Width;

                if (MatchesWidth(child) && (child.DesiredWidth == 0))
                    width = matchWidth + child.Margin.Left + child.Margin.Right;

                if (ChildrenEqualSize)
                {
                    float height = Math.Max((ContentBounds.Height - (spacing * (visibleChildCount - 1))) / visibleChildCount, 0);

                    child.SetBounds(new RectF(ContentBounds.Left, ContentBounds.Top + yOffset, width, height), this);

                    yOffset += height;
                }
                else
                {
                    float childWidth;
                    float childHeight;

                    child.GetSize(out childWidth, out childHeight);

                    if (child.VerticalAlignment == EVerticalAlignment.Stretch)
                    {
                        child.SetBounds(new RectF(ContentBounds.Left, ContentBounds.Top + yOffset, width, childHeight + extraHeight), this);

                        yOffset += childHeight + extraHeight;
                    }
                    else
                    {
                        child.SetBounds(new RectF(ContentBounds.Left, ContentBounds.Top + yOffset, width, childHeight), this);

                        yOffset += childHeight;
                    }
                }

                if (HasVisibleChildAfter(i))
                {
                    yOffset += spacing;
                }
            }
        }
    }

    /// <summary>A row of elements. Those whose VerticalAlignment is Auto (the default) are centered in its height.</summary>
    public class HorizontalStack : ListUIElement
    {
        bool MatchesHeight(UIElement child)
        {
            return MatchAutoSize && child.CanMatchAutoSize && (child.VerticalAlignment == EVerticalAlignment.Auto);
        }

        public override EVerticalAlignment GetAutoVerticalAlignment(UIElement child)
        {
            // It's given the matched height
            if (MatchesHeight(child) && (child.DesiredHeight == 0))
                return EVerticalAlignment.Stretch;

            return EVerticalAlignment.Center;
        }

        protected override void GetContentSize(out float width, out float height)
        {
            width = 0;
            height = 0;

            for (int i = 0; i < children.Count; i++)
            {
                UIElement child = children[i] as UIElement;

                if (!child.Visible)
                    continue;

                float childWidth;
                float childHeight;

                child.GetSize(out childWidth, out childHeight);

                if (childHeight > height)
                    height = childHeight;

                width += childWidth;

                if (HasVisibleChildAfter(i))
                {
                    width += ChildSpacing;
                }
            }
        }

        public override void UpdateContentLayout()
        {
            base.UpdateContentLayout();
           
            float neededWidth = 0;
            float matchHeight = 0;

            int visibleChildCount = 0;
            int greedyChildCount = 0;

            for (int i = 0; i < children.Count; i++)
            {
                UIElement child = children[i] as UIElement;

                if (!child.Visible)
                    continue;

                float childWidth;
                float childHeight;

                child.GetSize(out childWidth, out childHeight);

                visibleChildCount++;
                neededWidth += childWidth;

                if (MatchesHeight(child))
                    matchHeight = Math.Max(matchHeight, childHeight - child.Margin.Top - child.Margin.Bottom);

                if (HasVisibleChildAfter(i))
                {
                    neededWidth += ChildSpacing;
                }

                if (ChildrenEqualSize || (child.HorizontalAlignment == EHorizontalAlignment.Stretch))
                    greedyChildCount++;
            }

            float spareWidth = ContentBounds.Width - neededWidth;

            // Shared by the stretched children; without any, it goes around the children
            float extraWidth = 0;
            float xOffset = 0;
            float spacing = ChildSpacing;

            if (greedyChildCount > 0)
                extraWidth = spareWidth / greedyChildCount;
            else
                GetDistribution(spareWidth, visibleChildCount, out xOffset, out spacing);

            for (int i = 0; i < children.Count; i++)
            {
                UIElement child = children[i] as UIElement;

                if (!child.Visible)
                    continue;

                float top = ContentBounds.Top;
                float height = ContentBounds.Height;

                if (MatchesHeight(child) && (child.DesiredHeight == 0))
                {
                    height = matchHeight + child.Margin.Top + child.Margin.Bottom;
                    top += (ContentBounds.Height - height) / 2;
                }

                if (ChildrenEqualSize)
                {
                    float width = Math.Max((ContentBounds.Width - (spacing * (visibleChildCount - 1))) / visibleChildCount, 0);

                    child.SetBounds(new RectF(ContentBounds.Left + xOffset, top, width, height), this);

                    xOffset += width;
                }
                else
                {
                    float childWidth;
                    float childHeight;

                    child.GetSize(out childWidth, out childHeight);

                    if (child.HorizontalAlignment == EHorizontalAlignment.Stretch)
                    {
                        child.SetBounds(new RectF(ContentBounds.Left + xOffset, top, childWidth + extraWidth, height), this);

                        xOffset += childWidth + extraWidth;
                    }
                    else
                    {
                        child.SetBounds(new RectF(ContentBounds.Left + xOffset, top, childWidth, height), this);

                        xOffset += childWidth;
                    }
                }

                if (HasVisibleChildAfter(i))
                {
                    xOffset += spacing;
                }
            }
        }
    }

    public class Dock : ListUIElement
    {
        public Dock()
        {
            HorizontalAlignment = EHorizontalAlignment.Stretch;
            VerticalAlignment = EVerticalAlignment.Stretch;
        }

        protected override void GetContentSize(out float width, out float height)
        {
            width = 0;
            height = 0;

            foreach (UIElement child in children)
            {
                float childWidth;
                float childHeight;

                child.GetSize(out childWidth, out childHeight);

                if (childHeight > height)
                    height = childHeight;

                if (childWidth > width)
                    width = childWidth;
            }
        }

        public override void UpdateContentLayout()
        {
            base.UpdateContentLayout();

            foreach (UIElement child in children)
            {
                if (child.Visible)
                {
                    child.SetBounds(ContentBounds, this);
                }
            }
        }
    }

    public class DragDropHandler
    {
        public bool InternalOnly { get; set; }
        public Type DragType { get; set; }
        public Action<object> DragCompleteAction { get; set; }

        public virtual bool HandleTouch(in Touch touch)
        {
            return false;
        }

        public virtual UIElement AcceptsDrop(UIElement dragElement, object dropObject, in Touch touch)
        {
            return null;
        }

        public virtual bool HandleDrop(UIElement dragElement, object dropObject, in Touch touch)
        {
            return false;
        }

        public virtual void HandleDragCancelled(object dropObject)
        {
        }

        public virtual void HandleDragCompleted(object dropObject)
        {
            if (DragCompleteAction != null)
                DragCompleteAction(dropObject);
        }

        /// <summary>
        /// The element (the handler's, or one it returned from <see cref="AcceptsDrop"/>) became the drop target of a
        /// drag, or stopped being it: a handler can show where the drop would go. Nothing by default (the target shows
        /// its hover look).
        /// </summary>
        public virtual void HandleDropTargetChanged(UIElement target, bool isTarget, object dropObject)
        {
        }

        /// <summary>
        /// The drag moved (or held) over the target (the handler's element, or one it returned from AcceptsDrop): a
        /// handler can show where the drop would go there.
        /// </summary>
        public virtual void HandleDragOver(UIElement target, object dropObject, in Touch touch)
        {
        }
    }

    /// <summary>
    /// Drops into a list (reordering it, or taking children of other lists): a dropped child goes beside the nearest one,
    /// on the side of its center the drop is. While a drag is over the list, the layout's drop cue shows the list
    /// outlined (<see cref="GetDropCueOutline"/>) and a marker in the gap it would land in.
    /// </summary>
    public class ListUIDragDropHandler : DragDropHandler
    {
        /// <summary>How thick the drop marker is, in layout units.</summary>
        public static float DropMarkerThickness = 3;

        public ListUIElement ListElement { get; set; }

        public ListUIDragDropHandler()
        {
            InternalOnly = true;
        }

        Vector2 startPosition;
        UIElement dragElement;

        public override bool HandleTouch(in Touch touch)
        {
            switch (touch.TouchState)
            {
                case ETouchState.Pressed:
                    ListElement.CaptureTouch(touch);
                    dragElement = ListElement.FindClosestChild(touch.Position);
                    startPosition = touch.Position;
                    break;
                case ETouchState.Moved:
                    if (ListElement.HaveTouchCapture && (dragElement != null))
                    {
                        float delta = Vector2.Distance(startPosition, touch.Position);

                        if (delta > 5)
                        {
                            ListElement.BeginDrag(touch.TouchID, dragElement);
                        }
                    }
                    break;
                case ETouchState.Released:
                case ETouchState.Invalid:
                    ListElement.ReleaseTouch();
                    break;
            }

            return false;
        }

        public override UIElement AcceptsDrop(UIElement dragElement, object dropObject, in Touch touch)
        {
            if (InternalOnly)
            {
                if (dragElement != ListElement)
                    return null;

                if (ListElement.Children.Contains(dropObject as UIElement))
                {
                    return ListElement;
                }
            }
            else
            {
                if ((DragType != null) && (DragType.IsAssignableFrom(dropObject.GetType())))
                    return ListElement;
            }

            return null;
        }

        /// <summary>
        /// Where a drop at the position would go: the index among the list's children now (before a child dragged within
        /// the list is taken out) that it would be inserted at, beside the nearest child on the side of its center the
        /// position is; -1 when dropped on the dragged child itself (nothing moves).
        /// </summary>
        public int GetDropIndex(in Vector2 position, object dropObject)
        {
            UIElement dropOnChild = ListElement.FindClosestChild(position);

            // An empty list
            if (dropOnChild == null)
                return 0;

            if (dropObject == dropOnChild)
                return -1;

            int dropIndex = ListElement.Children.IndexOf(dropOnChild);

            if (ListElement is VerticalStack)
            {
                if (position.Y > dropOnChild.ContentBounds.CenterY)
                {
                    dropIndex++;
                }
            }
            else
            {
                if (position.X > dropOnChild.ContentBounds.CenterX)
                {
                    dropIndex++;
                }
            }

            return dropIndex;
        }

        /// <summary>What the drop cue outlines: the list (a handler can outline more, what the list is part of).</summary>
        public virtual RectF GetDropCueOutline()
        {
            return ListElement.LayoutBounds;
        }

        /// <summary>
        /// The drop marker for a drop at an index (<see cref="GetDropIndex"/>): a bar across the list in the gap before
        /// that child (after the last for the count), kept inside the outline.
        /// </summary>
        public RectF GetDropMarkerBounds(int index, in RectF outline)
        {
            List<UIElement> children = ListElement.Children;
            RectF list = ListElement.LayoutBounds;
            bool vertical = (ListElement is VerticalStack);
            float thickness = DropMarkerThickness;

            float gap;

            if (children.Count == 0)
            {
                gap = vertical ? list.Top : list.Left;
            }
            else if (index <= 0)
            {
                gap = vertical ? children[0].LayoutBounds.Top : children[0].LayoutBounds.Left;
            }
            else if (index >= children.Count)
            {
                gap = vertical ? children[children.Count - 1].LayoutBounds.Bottom : children[children.Count - 1].LayoutBounds.Right;
            }
            else
            {
                // Halfway between the children (they may have spacing between them)
                RectF before = children[index - 1].LayoutBounds;
                RectF after = children[index].LayoutBounds;

                gap = vertical ? ((before.Bottom + after.Top) / 2) : ((before.Right + after.Left) / 2);
            }

            // Centered on the gap, inside the outline (not Math.Clamp: it throws for an outline thinner than the bar)
            if (vertical)
            {
                float top = Math.Max(outline.Top, Math.Min(gap - (thickness / 2), outline.Bottom - thickness));

                return new RectF(list.Left, top, list.Width, thickness);
            }

            float left = Math.Max(outline.Left, Math.Min(gap - (thickness / 2), outline.Right - thickness));

            return new RectF(left, list.Top, thickness, list.Height);
        }

        /// <summary>Shows the drop cue: the outline, and the marker where the drop would land (none on itself).</summary>
        public override void HandleDragOver(UIElement target, object dropObject, in Touch touch)
        {
            int index = GetDropIndex(touch.Position, dropObject);
            RectF outline = GetDropCueOutline();

            RectF? marker = (index < 0) ? null : GetDropMarkerBounds(index, outline);

            Layout.Current.SetDropCue(outline, marker);
        }

        public override bool HandleDrop(UIElement dragElement, object dropObject, in Touch touch)
        {
            int dropIndex = GetDropIndex(touch.Position, dropObject);

            if (dropIndex < 0)
                return false;

            if (dragElement == ListElement)
            {
                int currentIndex = ListElement.Children.IndexOf(dropObject as UIElement);

                // In a gap beside itself: it stays where it is
                if ((dropIndex == currentIndex) || (dropIndex == (currentIndex + 1)))
                    return false;

                // Taken out first, which moves the ones after it back
                if (dropIndex > currentIndex)
                    dropIndex--;

                ListElement.Children.Remove(dropObject as UIElement);
                ListElement.Children.Insert(dropIndex, dropObject as UIElement);
            }
            else
            {
                (dragElement as ListUIElement).Children.Remove(dropObject as UIElement);
                ListElement.Children.Insert(dropIndex, dropObject as UIElement);

                if (DragCompleteAction != null)
                    DragCompleteAction(dropObject);
            }

            Layout.Current.UpdateLayout();

            return true;
        }

        public override void HandleDragCancelled(object dropObject)
        {
            ListElement.ReleaseTouch();
        }

        public override void HandleDragCompleted(object dropObject)
        {
            ListElement.ReleaseTouch();
        }
    }
}
