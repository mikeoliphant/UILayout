using System;

namespace UILayout
{
    // The system clipboard's text (UILayout.Windowing's Clipboard). Not on Android yet: null, and false.
    public partial class Layout
    {
        /// <summary>
        /// The clipboard's text, or null if it holds none or can't be read. Lines end with "\n".
        /// </summary>
        public virtual string GetClipboardText()
        {
            return Windowing.Clipboard.GetText();
        }

        /// <summary>
        /// Puts text on the clipboard. Returns false if it couldn't, for example while another program keeps the
        /// clipboard open. On Linux the text is gone when the app closes, unless the desktop has a clipboard manager.
        /// </summary>
        public virtual bool SetClipboardText(string text)
        {
            return Windowing.Clipboard.SetText(text);
        }
    }
}
