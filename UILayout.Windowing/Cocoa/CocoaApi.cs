using System.Runtime.InteropServices;

namespace UILayout.Windowing;

/// <summary>
/// The Objective-C runtime, and the Cocoa constants and Core Foundation / Core Graphics functions the macOS
/// implementation uses. Cocoa is called by sending messages (objc_msgSend, one overload per signature); classes of our own
/// are made at run time (<see cref="MakeClass"/>). 64-bit only.
/// </summary>
internal static unsafe class CocoaApi
{
    const string ObjC = "/usr/lib/libobjc.A.dylib";
    const string CF = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    const string CG = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";
    const string AppKit = "/System/Library/Frameworks/AppKit.framework/AppKit";

    // NSWindowStyleMask
    public const nuint StyleBorderless = 0, StyleTitled = 1, StyleClosable = 2, StyleMiniaturizable = 4, StyleResizable = 8;

    // NSWindowCollectionBehavior
    public const nuint BehaviorFullScreenNone = 1 << 9;

    public const nuint BackingStoreBuffered = 2;
    public const nint WindowAbove = 1;

    // NSApplicationActivationPolicy, NSApplicationPresentationOptions
    public const nint ActivationPolicyRegular = 0;
    public const nuint PresentationDefault = 0, PresentationAutoHideDock = 1, PresentationAutoHideMenuBar = 4;

    // NSApplicationTerminateReply
    public const nuint TerminateCancel = 0;

    // NSEventType
    public const nuint EventKeyUp = 11, EventApplicationDefined = 15;
    public static nuint EventMaskAny => nuint.MaxValue;

    // NSEventModifierFlags, and the bits telling left from right (IOLLEvent.h's NX_DEVICE...KEYMASK)
    public const nuint ModifierShift = 1 << 17, ModifierControl = 1 << 18, ModifierOption = 1 << 19, ModifierCommand = 1 << 20;
    public const nuint LeftControl = 0x1, LeftShift = 0x2, RightShift = 0x4, LeftCommand = 0x8, RightCommand = 0x10,
        LeftOption = 0x20, RightOption = 0x40, RightControl = 0x2000;

    // NSTrackingAreaOptions
    public const nuint TrackEnterExit = 0x01, TrackMove = 0x02, TrackActiveInActiveApp = 0x40, TrackInVisibleRect = 0x200;

    // CGImageAlphaInfo and CGBitmapInfo: 0xAARRGGBB in a little-endian uint (BGRA bytes)
    public const uint ImageAlphaFirst = 4, ImageAlphaNoneSkipFirst = 6, ImageByteOrder32Little = 2 << 12;

    [StructLayout(LayoutKind.Sequential)]
    public struct CGPoint
    {
        public double X, Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct CGSize
    {
        public double Width, Height;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct CGRect
    {
        public double X, Y, Width, Height;

        public readonly double Right => X + Width;

        public readonly double Top => Y + Height;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct NSRange
    {
        public nuint Location, Length;
    }

    /// <summary>NSNotFound.</summary>
    public static nuint NotFound => (nuint)nint.MaxValue;

    // ---- the runtime -------------------------------------------------------------------------------------------

    [DllImport(ObjC)] static extern nint objc_getClass([MarshalAs(UnmanagedType.LPUTF8Str)] string name);
    [DllImport(ObjC)] static extern nint objc_getProtocol([MarshalAs(UnmanagedType.LPUTF8Str)] string name);
    [DllImport(ObjC)] static extern nint sel_registerName([MarshalAs(UnmanagedType.LPUTF8Str)] string name);
    [DllImport(ObjC)] static extern nint objc_allocateClassPair(nint superclass, [MarshalAs(UnmanagedType.LPUTF8Str)] string name, nuint extraBytes);
    [DllImport(ObjC)] static extern void objc_registerClassPair(nint cls);
    [DllImport(ObjC)] static extern byte class_addProtocol(nint cls, nint protocol);
    [DllImport(ObjC)] static extern byte class_addMethod(nint cls, nint selector, nint implementation, [MarshalAs(UnmanagedType.LPUTF8Str)] string types);
    [DllImport(ObjC)] public static extern nint objc_autoreleasePoolPush();
    [DllImport(ObjC)] public static extern void objc_autoreleasePoolPop(nint pool);

    static readonly Dictionary<string, nint> classes = new();
    static readonly Dictionary<string, nint> selectors = new();
    static bool loaded;

    /// <summary>Loads AppKit (and with it Foundation and QuartzCore), whose classes are then found by name.</summary>
    static void Load()
    {
        if (loaded) return;

        NativeLibrary.Load(AppKit);

        loaded = true;
    }

    public static nint Class(string name)
    {
        lock (classes)
        {
            if (classes.TryGetValue(name, out nint cls)) return cls;

            Load();

            cls = objc_getClass(name);

            if (cls == 0) throw new InvalidOperationException($"The Objective-C class {name} was not found");

            classes[name] = cls;

            return cls;
        }
    }

    public static nint Sel(string name)
    {
        lock (selectors)
        {
            if (!selectors.TryGetValue(name, out nint selector))
            {
                selector = sel_registerName(name);
                selectors[name] = selector;
            }

            return selector;
        }
    }

    /// <summary>Makes a subclass with the given methods (selector, implementation, and type encoding).</summary>
    public static nint MakeClass(string superclass, string name, string? protocol, params (string Selector, nint Implementation, string Types)[] methods)
    {
        // Class names are the process's: another copy of this library (another plugin's) may have taken this one
        nint super = Class(superclass);
        nint cls = objc_allocateClassPair(super, name, 0);

        if (cls == 0)
            cls = objc_allocateClassPair(super, name + "_" + Guid.NewGuid().ToString("N"), 0);

        if (cls == 0) throw new InvalidOperationException($"The Objective-C class {name} could not be made");

        if (protocol != null)
        {
            nint found = objc_getProtocol(protocol);

            if (found != 0) class_addProtocol(cls, found);
        }

        foreach (var method in methods)
            class_addMethod(cls, Sel(method.Selector), method.Implementation, method.Types);

        objc_registerClassPair(cls);

        return cls;
    }

    // ---- messages ----------------------------------------------------------------------------------------------

    [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern nint msgSend(nint self, nint sel);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern nint msgSend(nint self, nint sel, nint a);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern nint msgSend(nint self, nint sel, double a);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern nint msgSend(nint self, nint sel, nint a, nint b);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern nint msgSend(nint self, nint sel, nint a, nint b, nint c);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern nint msgSend(nint self, nint sel, nuint a, nint b, nint c, byte d);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern byte msgSendBool(nint self, nint sel);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern byte msgSendBool(nint self, nint sel, nint a);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern byte msgSendBool(nint self, nint sel, nint a, nint b);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern void msgSendVoid(nint self, nint sel, byte a);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern void msgSendVoid(nint self, nint sel, CGSize a);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern void msgSendVoid(nint self, nint sel, CGPoint a);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern void msgSendVoid(nint self, nint sel, CGRect a);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern void msgSendVoid(nint self, nint sel, CGRect a, byte b);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern double msgSendDouble(nint self, nint sel);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern ushort msgSendUShort(nint self, nint sel);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern CGPoint msgSendPoint(nint self, nint sel);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern CGPoint msgSendPoint(nint self, nint sel, CGPoint a, nint b);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern nint msgSendInit(nint self, nint sel, CGRect a);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern nint msgSendInit(nint self, nint sel, nint a, CGSize b);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern nint msgSendInit(nint self, nint sel, CGRect a, nuint b, nint c, nint d);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern nint msgSendInit(nint self, nint sel, CGRect a, nuint b, nuint c, byte d);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    static extern nint msgSendEvent(nint self, nint sel, nuint type, CGPoint location, nuint flags, double timestamp,
        nint windowNumber, nint context, short subtype, nint data1, nint data2);

    // A rectangle comes back in registers on arm64; on x64 through a pointer, with an entry point of its own
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern CGRect msgSendRect(nint self, nint sel);
    [DllImport(ObjC, EntryPoint = "objc_msgSend_stret")] static extern CGRect msgSendRectStret(nint self, nint sel);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern CGRect msgSendRect(nint self, nint sel, CGRect a, nuint b);
    [DllImport(ObjC, EntryPoint = "objc_msgSend_stret")] static extern CGRect msgSendRectStret(nint self, nint sel, CGRect a, nuint b);

    static readonly bool stret = RuntimeInformation.ProcessArchitecture == Architecture.X64;

    public static nint Send(nint self, string sel) => msgSend(self, Sel(sel));
    public static nint Send(nint self, string sel, nint a) => msgSend(self, Sel(sel), a);
    public static nint Send(nint self, string sel, nint a, nint b) => msgSend(self, Sel(sel), a, b);
    public static nint Send(nint self, string sel, nint a, nint b, nint c) => msgSend(self, Sel(sel), a, b, c);
    public static nint SendNextEvent(nint app, nuint mask, nint until, nint mode, bool dequeue) =>
        msgSend(app, Sel("nextEventMatchingMask:untilDate:inMode:dequeue:"), mask, until, mode, dequeue ? (byte)1 : (byte)0);

    /// <summary>An NSDate so many seconds from now (autoreleased).</summary>
    public static nint DateIn(double seconds) => msgSend(Class("NSDate"), Sel("dateWithTimeIntervalSinceNow:"), seconds);

    public static bool SendBool(nint self, string sel) => msgSendBool(self, Sel(sel)) != 0;
    public static bool SendBool(nint self, string sel, nint a) => msgSendBool(self, Sel(sel), a) != 0;
    public static bool SendBool(nint self, string sel, nint a, nint b) => msgSendBool(self, Sel(sel), a, b) != 0;
    public static void SendVoid(nint self, string sel, bool a) => msgSendVoid(self, Sel(sel), a ? (byte)1 : (byte)0);
    public static void SendVoid(nint self, string sel, CGSize a) => msgSendVoid(self, Sel(sel), a);
    public static void SendVoid(nint self, string sel, CGPoint a) => msgSendVoid(self, Sel(sel), a);
    public static void SendVoid(nint self, string sel, CGRect a) => msgSendVoid(self, Sel(sel), a);
    public static void SendVoid(nint self, string sel, CGRect a, bool b) => msgSendVoid(self, Sel(sel), a, b ? (byte)1 : (byte)0);
    public static double SendDouble(nint self, string sel) => msgSendDouble(self, Sel(sel));
    public static ushort SendUShort(nint self, string sel) => msgSendUShort(self, Sel(sel));

    // Messages to nil are defined to return zeros only for the smaller types: not for rectangles
    public static CGPoint SendPoint(nint self, string sel) => (self != 0) ? msgSendPoint(self, Sel(sel)) : default;
    public static CGPoint SendPoint(nint self, string sel, CGPoint a, nint b) => (self != 0) ? msgSendPoint(self, Sel(sel), a, b) : default;
    public static CGRect SendRect(nint self, string sel) =>
        (self == 0) ? default : stret ? msgSendRectStret(self, Sel(sel)) : msgSendRect(self, Sel(sel));
    public static CGRect SendRect(nint self, string sel, CGRect a, nuint b) =>
        (self == 0) ? default : stret ? msgSendRectStret(self, Sel(sel), a, b) : msgSendRect(self, Sel(sel), a, b);

    public static nint Alloc(string cls) => Alloc(Class(cls));
    public static nint Alloc(nint cls) => Send(cls, "alloc");
    public static nint New(nint cls) => Send(Alloc(cls), "init");

    public static nint InitWithFrame(nint view, CGRect frame) => msgSendInit(view, Sel("initWithFrame:"), frame);

    public static nint InitWindow(nint window, CGRect content, nuint style) =>
        msgSendInit(window, Sel("initWithContentRect:styleMask:backing:defer:"), content, style, BackingStoreBuffered, 0);

    public static nint InitTrackingArea(nint area, nuint options, nint owner) =>
        msgSendInit(area, Sel("initWithRect:options:owner:userInfo:"), default, options, owner, 0);

    public static nint InitImage(nint image, nint cgImage, CGSize size) => msgSendInit(image, Sel("initWithCGImage:size:"), cgImage, size);

    /// <summary>An event of our own, which only wakes the loop.</summary>
    public static nint ApplicationEvent() =>
        msgSendEvent(Class("NSEvent"), Sel("otherEventWithType:location:modifierFlags:timestamp:windowNumber:context:subtype:data1:data2:"),
            EventApplicationDefined, default, 0, 0, 0, 0, 0, 0, 0);

    /// <summary>An NSString (autoreleased).</summary>
    public static nint String(string text)
    {
        fixed (char* characters = text)
        {
            // Never null for an empty string's characters: it points at the terminator
            return Send(Class("NSString"), "stringWithCharacters:length:", (nint)characters, text.Length);
        }
    }

    /// <summary>An NSString's or NSAttributedString's text, or null for nil.</summary>
    public static string? Text(nint text)
    {
        if (text == 0) return null;

        if (SendBool(text, "isKindOfClass:", Class("NSAttributedString")))
            text = Send(text, "string");

        return Marshal.PtrToStringUTF8(Send(text, "UTF8String"));
    }

    // ---- Core Foundation, Core Graphics ------------------------------------------------------------------------

    [DllImport(CF)] public static extern double CFAbsoluteTimeGetCurrent();
    [DllImport(CF)] public static extern nint CFRunLoopGetCurrent();
    [DllImport(CF)]
    public static extern nint CFRunLoopTimerCreate(nint allocator, double fireDate, double interval, ulong flags, nint order,
        delegate* unmanaged<nint, nint, void> callback, nint context);
    [DllImport(CF)] public static extern void CFRunLoopAddTimer(nint runLoop, nint timer, nint mode);
    [DllImport(CF)] public static extern void CFRunLoopTimerSetNextFireDate(nint timer, double fireDate);
    [DllImport(CF)] public static extern void CFRunLoopTimerInvalidate(nint timer);
    [DllImport(CF)] public static extern void CFRelease(nint obj);
    [DllImport(CF)] static extern nint CFDataCreate(nint allocator, byte* bytes, nint length);

    [DllImport(CG)] static extern nint CGColorSpaceCreateDeviceRGB();
    [DllImport(CG)] static extern nint CGDataProviderCreateWithCFData(nint data);
    [DllImport(CG)]
    static extern nint CGImageCreate(nuint width, nuint height, nuint bitsPerComponent, nuint bitsPerPixel, nuint bytesPerRow,
        nint colorSpace, uint bitmapInfo, nint provider, double* decode, byte shouldInterpolate, int intent);

    static nint deviceRgb;

    /// <summary>The run loop's common modes: a timer in them also runs while a window is resized or a menu is open. The
    /// constant itself, not a string of the same text: the run loop compares the address.</summary>
    public static nint CommonModes => *(nint*)NativeLibrary.GetExport(NativeLibrary.Load(CF), "kCFRunLoopCommonModes");

    /// <summary>A CGImage of a copy of 32-bit BGRA pixels, top row first (to be released), or 0.</summary>
    public static nint CreateImage(ReadOnlySpan<byte> pixels, int width, int height, int stride, uint alpha)
    {
        if (deviceRgb == 0) deviceRgb = CGColorSpaceCreateDeviceRGB();

        nint data;

        fixed (byte* bytes = pixels) data = CFDataCreate(0, bytes, (nint)stride * height);

        if (data == 0) return 0;

        nint provider = CGDataProviderCreateWithCFData(data);

        CFRelease(data);

        if (provider == 0) return 0;

        nint image = CGImageCreate((nuint)width, (nuint)height, 8, 32, (nuint)stride, deviceRgb, alpha | ImageByteOrder32Little,
            provider, null, 0, 0);

        CFRelease(provider);

        return image;
    }
}

/// <summary>Collects the objects Cocoa hands out in between (an NSAutoreleasePool), released on Dispose.</summary>
internal readonly ref struct AutoreleasePool
{
    readonly nint pool;

    public AutoreleasePool()
    {
        pool = CocoaApi.objc_autoreleasePoolPush();
    }

    public void Dispose() => CocoaApi.objc_autoreleasePoolPop(pool);
}
