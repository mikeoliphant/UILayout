namespace UILayout
{
    public partial struct UIColor
    {
        /// <summary>The color as it's drawn: premultiplied by its alpha.</summary>
        public UIColor NativeColor => (A == 255) ? this : new UIColor((byte)((R * A) / 255), (byte)((G * A) / 255), (byte)((B * A) / 255), A);
    }
}
