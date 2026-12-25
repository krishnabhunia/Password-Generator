using System.Diagnostics;
using System.Runtime.Versioning;
using PasswordGenerator.Core;
using static PasswordGenerator.App.Services.MacNative;

namespace PasswordGenerator.App.Services;

/// <summary>
/// Types into another window on macOS, the way KeePassXC auto-type does: the app brings the window used last
/// to the front and sends the characters as keyboard events. macOS allows that only to apps the user has
/// switched on under Privacy &amp; Security, Accessibility; until then <see cref="Blocker"/> says so.
/// The safety stops are the same as on Windows: before every character the chosen window must still be the
/// one in front, and Esc stops the typing.
/// </summary>
[SupportedOSPlatform("macos")]
public sealed class MacTyper : IKeyboardTyper
{
    private const string Partly = " Part of the sequence may already have been typed.";
    private const string NotAllowed = "macOS has not allowed Password Generator to type into other apps yet.";

    private const string SettingsPane = "x-apple.systempreferences:com.apple.preference.security?Privacy_Accessibility";

    private bool _asked;

    public bool Available => true;

    /// <summary>True when macOS lets this app send keys to other apps.</summary>
    public static bool Allowed => AXIsProcessTrusted();

    public string? Blocker => Allowed ? null : PlatformText.TypingPermission;

    public string? BlockerAction => Allowed ? null : PlatformText.TypingPermissionAction;

    /// <summary>
    /// The first press makes macOS show its own message, which also puts the app on the Accessibility list;
    /// every later press opens that list in System Settings.
    /// </summary>
    public void ResolveBlocker()
    {
        if (Allowed) return;
        try
        {
            if (!_asked)
            {
                _asked = true;
                var options = CFDictionaryCreate(IntPtr.Zero, new[] { TrustedCheckOptionPrompt }, new[] { BooleanTrue }, 1,
                    DictionaryKeyCallBacks, DictionaryValueCallBacks);
                if (options != IntPtr.Zero)
                {
                    AXIsProcessTrustedWithOptions(options);
                    CFRelease(options);
                    return;
                }
            }
            Process.Start(new ProcessStartInfo("/usr/bin/open") { ArgumentList = { SettingsPane }, UseShellExecute = false })?.Dispose();
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or EntryPointNotFoundException or DllNotFoundException)
        {
            AppState.Log("Opening the Accessibility settings failed: " + e.Message);
        }
    }

    public TargetWindow? FindTarget()
    {
        var own = Environment.ProcessId;
        // Windows come back front to back, so the first one of another app is the one used last.
        var found = OnScreen().FirstOrDefault(w => w.Pid != own);
        return found is null ? null : new TargetWindow(Handle(found.Pid, found.Id), Describe(found));
    }

    /// <summary>One of this app's own windows by its title; the self-test types into its own probe window.</summary>
    public static TargetWindow? FindOwnWindow(string title)
    {
        var own = Environment.ProcessId;
        var found = OnScreen().FirstOrDefault(w => w.Pid == own && w.Name == title);
        return found is null ? null : new TargetWindow(Handle(found.Pid, found.Id), title);
    }

    public Task<TypeResult> TypeAsync(IntPtr target, IReadOnlyList<TypingAction> plan, TypingDelays delays, CancellationToken ct = default) =>
        Task.Run(() => Run(target, plan, delays.Normalized(), ct), CancellationToken.None);

    private static TypeResult Run(IntPtr target, IReadOnlyList<TypingAction> plan, TypingDelays delays, CancellationToken ct)
    {
        if (!Allowed) return new TypeResult(false, NotAllowed + " Nothing was typed.");
        var pid = (int)(target.ToInt64() >> 32);
        var id = (uint)(target.ToInt64() & 0xFFFFFFFF);
        if (!OnScreen().Any(w => w.Pid == pid && w.Id == id)) return new TypeResult(false, "That window is no longer open. Nothing was typed.");

        // A key still held from pressing the button (Return, Space, Command) would mix into the typing.
        WaitUntil(() => !HeldKeys.Any(Down), 1500);
        Activate(pid);
        if (!WaitUntil(() => InFront(pid, id), 900))
        {
            // macOS sometimes refuses a switch it did not see the user ask for; the Accessibility way is the second try.
            ActivateWithAccessibility(pid);
            if (!WaitUntil(() => InFront(pid, id), 1500))
                return new TypeResult(false, "macOS did not switch to the other window. Nothing was typed.");
        }
        Thread.Sleep(250);

        var source = CGEventSourceCreate(HidSystemState);
        try
        {
            var first = true;
            foreach (var action in plan)
            {
                switch (action)
                {
                    case TypingAction.Text text:
                        for (var i = 0; i < text.Value.Length; i++)
                        {
                            if (StopReason(pid, id, ct) is { } why) return new TypeResult(false, why + (first ? " Nothing was typed." : Partly));
                            // A character outside the basic plane is two UTF-16 units; they travel in one key event.
                            var pair = char.IsHighSurrogate(text.Value[i]) && i + 1 < text.Value.Length && char.IsLowSurrogate(text.Value[i + 1]);
                            var units = pair ? new[] { text.Value[i], text.Value[i + 1] } : new[] { text.Value[i] };
                            if (pair) i++;
                            var sent = SendCharacters(source, units);
                            Array.Clear(units);
                            if (!sent) return new TypeResult(false, Refused + (first ? " Nothing was typed." : Partly));
                            first = false;
                            Wait(delays.CharMs, ct);
                        }
                        break;
                    case TypingAction.Key key:
                        if (StopReason(pid, id, ct) is { } stop) return new TypeResult(false, stop + (first ? " Nothing was typed." : Partly));
                        if (!SendKey(source, key.Which == TypingKey.Tab ? KeyTab : KeyReturn)) return new TypeResult(false, Refused + (first ? " Nothing was typed." : Partly));
                        first = false;
                        Wait(delays.KeyMs, ct);
                        break;
                    case TypingAction.Pause pause:
                        Wait(pause.Milliseconds, ct);
                        break;
                }
            }
            return new TypeResult(true, "");
        }
        finally
        {
            if (source != IntPtr.Zero) CFRelease(source);
        }
    }

    private const string Refused = "macOS did not accept the typing.";

    /// <summary>Pauses in short slices, so Esc and cancelling are noticed during a long delay too.</summary>
    private static void Wait(int milliseconds, CancellationToken ct)
    {
        for (var left = milliseconds; left > 0; left -= 50)
        {
            if (ct.IsCancellationRequested || Down(KeyEscape)) return; // the next step reports why it stopped
            Thread.Sleep(Math.Min(left, 50));
        }
    }

    /// <summary>Why typing must stop now, or null to carry on.</summary>
    private static string? StopReason(int pid, uint id, CancellationToken ct)
    {
        if (ct.IsCancellationRequested) return "Cancelled.";
        if (Down(KeyEscape)) return "Stopped with Esc.";
        // Never type a password into a window other than the one that was shown to the user.
        if (!InFront(pid, id)) return "Stopped: another window came to the front.";
        return null;
    }

    /// <summary>True when the chosen window is the front-most window and its app is the one that gets the keys.</summary>
    private static bool InFront(int pid, uint id)
    {
        if (OnScreen().FirstOrDefault() is not { } top || top.Pid != pid || top.Id != id) return false;
        return FocusedApp() is not { } focused || focused == pid;
    }

    private static bool SendCharacters(IntPtr source, char[] units)
    {
        foreach (var down in new[] { true, false })
        {
            // Key code 0 with the character attached: apps read the character, whatever the keyboard layout is.
            var keyEvent = CGEventCreateKeyboardEvent(source, 0, down);
            if (keyEvent == IntPtr.Zero) return false;
            CGEventKeyboardSetUnicodeString(keyEvent, (nuint)units.Length, units);
            CGEventSetFlags(keyEvent, 0);
            CGEventPost(HidEventTap, keyEvent);
            CFRelease(keyEvent);
        }
        return true;
    }

    private static bool SendKey(IntPtr source, ushort key)
    {
        foreach (var down in new[] { true, false })
        {
            var keyEvent = CGEventCreateKeyboardEvent(source, key, down);
            if (keyEvent == IntPtr.Zero) return false;
            CGEventSetFlags(keyEvent, 0);
            CGEventPost(HidEventTap, keyEvent);
            CFRelease(keyEvent);
        }
        return true;
    }

    private static bool Down(ushort key) => CGEventSourceKeyState(HidSystemState, key);

    private static bool WaitUntil(Func<bool> done, int milliseconds)
    {
        for (var waited = 0; waited < milliseconds; waited += 25)
        {
            if (done()) return true;
            Thread.Sleep(25);
        }
        return done();
    }

    // ---- bringing the other app to the front ----

    private static void Activate(int pid) => InPool(() =>
    {
        var app = SendInt(Class("NSRunningApplication"), Selector("runningApplicationWithProcessIdentifier:"), pid);
        return app != IntPtr.Zero && SendFlagOptions(app, Selector("activateWithOptions:"), ActivateIgnoringOtherApps) != 0;
    });

    private static void ActivateWithAccessibility(int pid)
    {
        var app = AXUIElementCreateApplication(pid);
        if (app == IntPtr.Zero) return;
        try
        {
            AXUIElementSetMessagingTimeout(app, 1f);
            if (BooleanTrue is var yes && yes != IntPtr.Zero) AXUIElementSetAttributeValue(app, AxFrontmost, yes);
        }
        finally
        {
            CFRelease(app);
        }
    }

    /// <summary>The app that has the keyboard now, or null when macOS does not say.</summary>
    private static int? FocusedApp()
    {
        var system = AXUIElementCreateSystemWide();
        if (system == IntPtr.Zero) return null;
        try
        {
            if (AXUIElementCopyAttributeValue(system, AxFocusedApplication, out var app) != 0 || app == IntPtr.Zero) return null;
            try { return AXUIElementGetPid(app, out var pid) == 0 ? pid : null; }
            finally { CFRelease(app); }
        }
        finally
        {
            CFRelease(system);
        }
    }

    // ---- the windows on screen ----

    private sealed record ScreenWindow(int Pid, uint Id, string Owner, string Name);

    /// <summary>The normal windows on screen, front to back. Menus, the Dock, the desktop and tiny helper windows are left out.</summary>
    private static List<ScreenWindow> OnScreen()
    {
        var list = new List<ScreenWindow>();
        var windows = CGWindowListCopyWindowInfo(WindowListOnScreenOnly | WindowListExcludeDesktopElements, 0);
        if (windows == IntPtr.Zero) return list;
        try
        {
            var count = CFArrayGetCount(windows);
            for (nint i = 0; i < count; i++)
            {
                var window = CFArrayGetValueAtIndex(windows, i);
                if (window == IntPtr.Zero) continue;
                if (Number(CFDictionaryGetValue(window, WindowLayer)) != 0) continue;
                if (Fraction(CFDictionaryGetValue(window, WindowAlpha)) is <= 0.01) continue;
                var bounds = CFDictionaryGetValue(window, WindowBounds);
                if (bounds != IntPtr.Zero && CGRectMakeWithDictionaryRepresentation(bounds, out var rect) && (rect.Width < 40 || rect.Height < 40)) continue;
                if (Number(CFDictionaryGetValue(window, WindowOwnerPid)) is not { } pid || Number(CFDictionaryGetValue(window, WindowNumber)) is not { } number) continue;
                list.Add(new ScreenWindow((int)pid, (uint)number, MacNative.Text(CFDictionaryGetValue(window, WindowOwnerName)),
                    MacNative.Text(CFDictionaryGetValue(window, WindowName))));
            }
        }
        finally
        {
            CFRelease(windows);
        }
        return list;
    }

    /// <summary>"Title — App": the window's title when macOS tells it, and always the app it belongs to.</summary>
    private static string Describe(ScreenWindow window)
    {
        var title = window.Name.Length > 0 ? window.Name : Allowed ? FrontWindowTitle(window.Pid) : "";
        var owner = window.Owner.Length > 0 ? window.Owner : "another app";
        if (title.Length == 0) return owner;
        return title.Contains(owner, StringComparison.OrdinalIgnoreCase) ? title : title + " — " + owner;
    }

    /// <summary>The title of an app's front window, read through Accessibility (the window list hides titles of other apps).</summary>
    private static string FrontWindowTitle(int pid)
    {
        var app = AXUIElementCreateApplication(pid);
        if (app == IntPtr.Zero) return "";
        try
        {
            // An app that hangs must not hold up this window.
            AXUIElementSetMessagingTimeout(app, 0.3f);
            if ((AXUIElementCopyAttributeValue(app, AxFocusedWindow, out var window) != 0 || window == IntPtr.Zero)
                && (AXUIElementCopyAttributeValue(app, AxMainWindow, out window) != 0 || window == IntPtr.Zero)) return "";
            try
            {
                if (AXUIElementCopyAttributeValue(window, AxTitle, out var title) != 0 || title == IntPtr.Zero) return "";
                try { return MacNative.Text(title).Trim(); }
                finally { CFRelease(title); }
            }
            finally
            {
                CFRelease(window);
            }
        }
        finally
        {
            CFRelease(app);
        }
    }

    private static IntPtr Handle(int pid, uint id) => new(((long)pid << 32) | id);

    // ---- names and key codes ----
    private static readonly IntPtr WindowLayer = Constant("kCGWindowLayer");
    private static readonly IntPtr WindowAlpha = Constant("kCGWindowAlpha");
    private static readonly IntPtr WindowBounds = Constant("kCGWindowBounds");
    private static readonly IntPtr WindowOwnerPid = Constant("kCGWindowOwnerPID");
    private static readonly IntPtr WindowNumber = Constant("kCGWindowNumber");
    private static readonly IntPtr WindowOwnerName = Constant("kCGWindowOwnerName");
    private static readonly IntPtr WindowName = Constant("kCGWindowName");
    private static readonly IntPtr AxFocusedWindow = Constant("AXFocusedWindow");
    private static readonly IntPtr AxMainWindow = Constant("AXMainWindow");
    private static readonly IntPtr AxTitle = Constant("AXTitle");
    private static readonly IntPtr AxFrontmost = Constant("AXFrontmost");
    private static readonly IntPtr AxFocusedApplication = Constant("AXFocusedApplication");

    private const nuint ActivateIgnoringOtherApps = 2;
    private const ushort KeyReturn = 0x24, KeyTab = 0x30, KeyEscape = 0x35;
    // Return, keypad Enter, Space, Command, Shift, Option and Control on both sides.
    private static readonly ushort[] HeldKeys = { 0x24, 0x4C, 0x31, 0x37, 0x36, 0x38, 0x3C, 0x3A, 0x3D, 0x3B, 0x3E };
}
