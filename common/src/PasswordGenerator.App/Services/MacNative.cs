using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace PasswordGenerator.App.Services;

/// <summary>The macOS system calls the Mac services use: Core Foundation, Core Graphics, Accessibility and the Objective-C runtime.</summary>
[SupportedOSPlatform("macos")]
internal static class MacNative
{
    private const string CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    private const string CoreGraphics = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";
    private const string ApplicationServices = "/System/Library/Frameworks/ApplicationServices.framework/ApplicationServices";
    private const string AppKit = "/System/Library/Frameworks/AppKit.framework/AppKit";
    private const string ObjC = "/usr/lib/libobjc.A.dylib";

    // ---- Core Foundation ----
    [StructLayout(LayoutKind.Sequential)]
    public struct CFRange
    {
        public nint Location, Length;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct CGRect
    {
        public double X, Y, Width, Height;
    }

    public const nint NumberSInt64 = 4;
    public const nint NumberFloat64 = 6;

    [DllImport(CoreFoundation)] public static extern void CFRelease(IntPtr cf);
    [DllImport(CoreFoundation)] public static extern nint CFArrayGetCount(IntPtr array);
    [DllImport(CoreFoundation)] public static extern IntPtr CFArrayGetValueAtIndex(IntPtr array, nint index);
    [DllImport(CoreFoundation)] public static extern IntPtr CFDictionaryGetValue(IntPtr dictionary, IntPtr key);
    [DllImport(CoreFoundation)] public static extern IntPtr CFDictionaryCreate(IntPtr allocator, IntPtr[] keys, IntPtr[] values, nint count, IntPtr keyCallBacks, IntPtr valueCallBacks);
    [DllImport(CoreFoundation, CharSet = CharSet.Unicode)] public static extern IntPtr CFStringCreateWithCharacters(IntPtr allocator, string characters, nint length);
    [DllImport(CoreFoundation)] public static extern nint CFStringGetLength(IntPtr text);
    [DllImport(CoreFoundation, CharSet = CharSet.Unicode)] public static extern void CFStringGetCharacters(IntPtr text, CFRange range, [Out] char[] buffer);
    [DllImport(CoreFoundation)] public static extern nuint CFGetTypeID(IntPtr cf);
    [DllImport(CoreFoundation)] public static extern nuint CFStringGetTypeID();
    [DllImport(CoreFoundation)] public static extern nuint CFNumberGetTypeID();
    [DllImport(CoreFoundation)] [return: MarshalAs(UnmanagedType.I1)] public static extern bool CFNumberGetValue(IntPtr number, nint type, out long value);
    [DllImport(CoreFoundation, EntryPoint = "CFNumberGetValue")] [return: MarshalAs(UnmanagedType.I1)] public static extern bool CFNumberGetDouble(IntPtr number, nint type, out double value);

    /// <summary>A Core Foundation string that lives as long as the app (for attribute and key names).</summary>
    public static IntPtr Constant(string text) => CFStringCreateWithCharacters(IntPtr.Zero, text, text.Length);

    public static string Text(IntPtr cfString)
    {
        if (cfString == IntPtr.Zero || CFGetTypeID(cfString) != CFStringGetTypeID()) return "";
        var length = CFStringGetLength(cfString);
        if (length <= 0) return "";
        var buffer = new char[length];
        CFStringGetCharacters(cfString, new CFRange { Location = 0, Length = length }, buffer);
        return new string(buffer);
    }

    public static long? Number(IntPtr cfNumber) =>
        cfNumber != IntPtr.Zero && CFGetTypeID(cfNumber) == CFNumberGetTypeID() && CFNumberGetValue(cfNumber, NumberSInt64, out var value) ? value : null;

    public static double? Fraction(IntPtr cfNumber) =>
        cfNumber != IntPtr.Zero && CFGetTypeID(cfNumber) == CFNumberGetTypeID() && CFNumberGetDouble(cfNumber, NumberFloat64, out var value) ? value : null;

    /// <summary>The value of an exported pointer (kCFBooleanTrue and the like), or zero.</summary>
    public static IntPtr Exported(string library, string symbol, bool dereference)
    {
        if (!NativeLibrary.TryLoad(library, out var handle) || !NativeLibrary.TryGetExport(handle, symbol, out var address)) return IntPtr.Zero;
        return dereference ? Marshal.ReadIntPtr(address) : address;
    }

    public static IntPtr BooleanTrue => Exported(CoreFoundation, "kCFBooleanTrue", dereference: true);
    public static IntPtr DictionaryKeyCallBacks => Exported(CoreFoundation, "kCFTypeDictionaryKeyCallBacks", dereference: false);
    public static IntPtr DictionaryValueCallBacks => Exported(CoreFoundation, "kCFTypeDictionaryValueCallBacks", dereference: false);

    // ---- Core Graphics: the list of windows and keyboard events ----
    public const uint WindowListOnScreenOnly = 1;
    public const uint WindowListExcludeDesktopElements = 16;
    /// <summary>The state of the real keyboard, without the keys this app sends.</summary>
    public const int HidSystemState = 1;
    public const uint HidEventTap = 0;

    [DllImport(CoreGraphics)] public static extern IntPtr CGWindowListCopyWindowInfo(uint option, uint relativeToWindow);
    [DllImport(CoreGraphics)] [return: MarshalAs(UnmanagedType.I1)] public static extern bool CGRectMakeWithDictionaryRepresentation(IntPtr dictionary, out CGRect rect);
    [DllImport(CoreGraphics)] public static extern IntPtr CGEventSourceCreate(int state);
    [DllImport(CoreGraphics)] public static extern IntPtr CGEventCreateKeyboardEvent(IntPtr source, ushort virtualKey, [MarshalAs(UnmanagedType.I1)] bool keyDown);
    [DllImport(CoreGraphics, CharSet = CharSet.Unicode)] public static extern void CGEventKeyboardSetUnicodeString(IntPtr keyEvent, nuint length, [In] char[] characters);
    [DllImport(CoreGraphics)] public static extern void CGEventSetFlags(IntPtr keyEvent, ulong flags);
    [DllImport(CoreGraphics)] public static extern void CGEventPost(uint tap, IntPtr keyEvent);
    [DllImport(CoreGraphics)] [return: MarshalAs(UnmanagedType.I1)] public static extern bool CGEventSourceKeyState(int state, ushort virtualKey);

    // ---- Accessibility: the permission to type, window titles and bringing an app to the front ----
    [DllImport(ApplicationServices)] [return: MarshalAs(UnmanagedType.I1)] public static extern bool AXIsProcessTrusted();
    [DllImport(ApplicationServices)] [return: MarshalAs(UnmanagedType.I1)] public static extern bool AXIsProcessTrustedWithOptions(IntPtr options);
    [DllImport(ApplicationServices)] public static extern IntPtr AXUIElementCreateApplication(int pid);
    [DllImport(ApplicationServices)] public static extern IntPtr AXUIElementCreateSystemWide();
    [DllImport(ApplicationServices)] public static extern int AXUIElementCopyAttributeValue(IntPtr element, IntPtr attribute, out IntPtr value);
    [DllImport(ApplicationServices)] public static extern int AXUIElementSetAttributeValue(IntPtr element, IntPtr attribute, IntPtr value);
    [DllImport(ApplicationServices)] public static extern int AXUIElementSetMessagingTimeout(IntPtr element, float seconds);
    [DllImport(ApplicationServices)] public static extern int AXUIElementGetPid(IntPtr element, out int pid);

    /// <summary>The name of the option that makes macOS show its "allow this app" message.</summary>
    public static IntPtr TrustedCheckOptionPrompt
    {
        get
        {
            var exported = Exported(ApplicationServices, "kAXTrustedCheckOptionPrompt", dereference: true);
            return exported != IntPtr.Zero ? exported : Constant("AXTrustedCheckOptionPrompt");
        }
    }

    // ---- Objective-C: the pasteboard and bringing an app to the front ----
    [DllImport(ObjC)] public static extern IntPtr objc_getClass(string name);
    [DllImport(ObjC)] public static extern IntPtr sel_registerName(string name);
    [DllImport(ObjC)] public static extern IntPtr objc_autoreleasePoolPush();
    [DllImport(ObjC)] public static extern void objc_autoreleasePoolPop(IntPtr pool);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] public static extern IntPtr Send(IntPtr receiver, IntPtr selector);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] public static extern IntPtr Send(IntPtr receiver, IntPtr selector, IntPtr argument);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] public static extern IntPtr Send(IntPtr receiver, IntPtr selector, IntPtr first, IntPtr second);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] public static extern IntPtr SendText(IntPtr receiver, IntPtr selector, [MarshalAs(UnmanagedType.LPUTF8Str)] string text);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] public static extern IntPtr SendInt(IntPtr receiver, IntPtr selector, int argument);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] public static extern nint SendOptions(IntPtr receiver, IntPtr selector, nuint options);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] public static extern byte SendFlag(IntPtr receiver, IntPtr selector, IntPtr argument);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] public static extern byte SendFlag(IntPtr receiver, IntPtr selector, IntPtr first, IntPtr second);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] public static extern byte SendFlagOptions(IntPtr receiver, IntPtr selector, nuint options);

    public static IntPtr Class(string name)
    {
        // AppKit is loaded by the window toolkit long before this; loading it again costs nothing.
        NativeLibrary.TryLoad(AppKit, out _);
        return objc_getClass(name);
    }

    public static IntPtr Selector(string name) => sel_registerName(name);

    /// <summary>An NSString that the current autorelease pool frees.</summary>
    public static IntPtr NsString(string text) => SendText(Class("NSString"), Selector("stringWithUTF8String:"), text);

    public static string? FromNsString(IntPtr nsString) =>
        nsString == IntPtr.Zero ? null : Marshal.PtrToStringUTF8(Send(nsString, Selector("UTF8String")));

    /// <summary>Runs Objective-C calls inside an autorelease pool, so nothing they return is left behind.</summary>
    public static T InPool<T>(Func<T> work)
    {
        var pool = objc_autoreleasePoolPush();
        try { return work(); }
        finally { objc_autoreleasePoolPop(pool); }
    }
}
