using System;

namespace UILayout
{
    // Dragging files out to other programs (UILayout.Windowing's FileDrag). Not on Android.
    public partial class Layout
    {
        /// <summary>
        /// Whether <see cref="DragFiles"/> works on this system. Only on Windows so far.
        /// </summary>
        public virtual bool CanDragFiles
        {
            get
            {
#if ANDROID
                return false;
#else
                return Windowing.FileDrag.IsSupported;
#endif
            }
        }

        /// <summary>
        /// Drags files out to other programs, from the left mouse button being held down until it's released. Returns
        /// whether they were dropped on something that took them.
        ///
        /// It returns once the drag is over, and other code on the thread can run meanwhile (in a plugin's editor, the
        /// host's and other plugins'). So call it between frames if you can, rather than while handling a touch. Not from
        /// an editor's own render thread: the mouse belongs to the window's thread, and it returns false.
        /// </summary>
        public virtual bool DragFiles(params string[] paths)
        {
#if ANDROID
            return false;
#else
            return Windowing.FileDrag.DragFiles(paths);
#endif
        }
    }
}
