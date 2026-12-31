namespace UILayout
{
    /// <summary>
    /// The names of the icons UILayout comes with, for buttons that do common things:
    /// <c>new ImageButton(Icons.FileOpen) { ToolTip = "Open" }</c>. White, so they take the theme's text color (or an
    /// element's own color), and 24 units in size, or 18 with <see cref="Small"/>. An image of the same name in the app's
    /// own image sheets replaces one.
    /// </summary>
    public static class Icons
    {
        // Files
        public const string FileNew = "IconFileNew";
        public const string FileOpen = "IconFileOpen";
        public const string FileSave = "IconFileSave";
        public const string Folder = "IconFolder";
        public const string Delete = "IconDelete";

        // Transport
        public const string Play = "IconPlay";
        public const string Pause = "IconPause";
        public const string Stop = "IconStop";
        public const string Record = "IconRecord";
        /// <summary>Back to the start.</summary>
        public const string Restart = "IconRestart";
        public const string Loop = "IconLoop";

        // General
        public const string Settings = "IconSettings";
        /// <summary>Three dots, for a menu.</summary>
        public const string More = "IconMore";
        public const string Close = "IconClose";
        /// <summary>The power symbol, for exiting an app, shutting down, or switching something on and off.</summary>
        public const string Power = "IconPower";
        public const string Add = "IconAdd";
        public const string Edit = "IconEdit";
        public const string Copy = "IconCopy";
        public const string Refresh = "IconRefresh";
        public const string Info = "IconInfo";
        public const string Help = "IconHelp";
        /// <summary>An eye.</summary>
        public const string Visibility = "IconVisibility";
        public const string ChevronLeft = "IconChevronLeft";
        public const string ChevronRight = "IconChevronRight";

        /// <summary>The name of an icon's small version (18 units): <c>Icons.Small(Icons.Close)</c>.</summary>
        public static string Small(string icon)
        {
            return icon + "Small";
        }
    }
}
