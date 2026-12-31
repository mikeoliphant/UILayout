using Android.Views;

namespace UILayout.Windowing;

/// <summary>Android's key codes as the virtual-key codes that <see cref="WindowInputEvent.Key"/> has on every platform.</summary>
public static class AndroidKeys
{
    const int VK_BACK = 0x08, VK_TAB = 0x09, VK_RETURN = 0x0D, VK_ESCAPE = 0x1B, VK_SPACE = 0x20;
    const int VK_PRIOR = 0x21, VK_NEXT = 0x22, VK_END = 0x23, VK_HOME = 0x24;
    const int VK_LEFT = 0x25, VK_UP = 0x26, VK_RIGHT = 0x27, VK_DOWN = 0x28, VK_DELETE = 0x2E, VK_F1 = 0x70;
    const int VK_LSHIFT = 0xA0, VK_RSHIFT = 0xA1, VK_LCONTROL = 0xA2, VK_RCONTROL = 0xA3, VK_LMENU = 0xA4, VK_RMENU = 0xA5;

    /// <summary>VK_SELECT: a remote's select key (Android's DpadCenter).</summary>
    public const int Select = 0x29;

    /// <summary>VK_BROWSER_BACK: a remote's back key, or the system's.</summary>
    public const int Back = 0xA6;

    /// <summary>
    /// The virtual-key code for a keyboard's key, or a remote's or a pedal's: a remote's arrows are the keyboard's. 0 for keys that
    /// are left to the system, such as the volume.
    /// </summary>
    public static int ToVirtualKey(Keycode keyCode)
    {
        if ((keyCode >= Keycode.Num0) && (keyCode <= Keycode.Num9)) return '0' + (keyCode - Keycode.Num0);
        if ((keyCode >= Keycode.A) && (keyCode <= Keycode.Z)) return 'A' + (keyCode - Keycode.A);
        if ((keyCode >= Keycode.F1) && (keyCode <= Keycode.F12)) return VK_F1 + (keyCode - Keycode.F1);

        return keyCode switch
        {
            Keycode.DpadLeft => VK_LEFT,
            Keycode.DpadUp => VK_UP,
            Keycode.DpadRight => VK_RIGHT,
            Keycode.DpadDown => VK_DOWN,
            Keycode.DpadCenter => Select,
            Keycode.Back => Back,
            Keycode.PageUp => VK_PRIOR,
            Keycode.PageDown => VK_NEXT,
            Keycode.MoveHome => VK_HOME,
            Keycode.MoveEnd => VK_END,
            Keycode.Enter => VK_RETURN,
            Keycode.Escape => VK_ESCAPE,
            Keycode.Space => VK_SPACE,
            Keycode.Tab => VK_TAB,
            Keycode.Del => VK_BACK,
            Keycode.ForwardDel => VK_DELETE,
            Keycode.ShiftLeft => VK_LSHIFT,
            Keycode.ShiftRight => VK_RSHIFT,
            Keycode.CtrlLeft => VK_LCONTROL,
            Keycode.CtrlRight => VK_RCONTROL,
            Keycode.AltLeft => VK_LMENU,
            Keycode.AltRight => VK_RMENU,
            _ => 0
        };
    }
}
