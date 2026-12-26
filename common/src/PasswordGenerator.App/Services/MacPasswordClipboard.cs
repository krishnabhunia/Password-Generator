using System.Runtime.Versioning;
using PasswordGenerator.Core;
using static PasswordGenerator.App.Services.MacNative;

namespace PasswordGenerator.App.Services;

/// <summary>
/// The macOS pasteboard, written directly so the copied password stays on this Mac (it is not handed to
/// Universal Clipboard, so it does not reach the user's other Apple devices) and carries the mark that
/// clipboard managers and clipboard history leave out (the nspasteboard.org "concealed" type, as password
/// managers use). Every call finishes before it returns, so it also works while the app is closing.
/// </summary>
[SupportedOSPlatform("macos")]
public sealed class MacPasswordClipboard : IPasswordClipboard
{
    public const string TextType = "public.utf8-plain-text";
    /// <summary>Tells clipboard managers that this is a password: do not keep or show it.</summary>
    public const string ConcealedType = "org.nspasteboard.ConcealedType";
    // NSPasteboardContentsCurrentHostOnly: the content stays on this Mac.
    private const nuint CurrentHostOnly = 1;

    public bool KeepsOutOfHistory => true;

    public string? PrivacyNote => ClipboardClear.MacPrivacyNote;

    public Task SetAsync(string text)
    {
        var ok = Guarded(() => InPool(() =>
        {
            var board = Board();
            SendOptions(board, Selector("prepareForNewContentsWithOptions:"), CurrentHostOnly);
            var types = Send(Class("NSMutableArray"), Selector("array"));
            Send(types, Selector("addObject:"), NsString(TextType));
            Send(types, Selector("addObject:"), NsString(ConcealedType));
            Send(board, Selector("addTypes:owner:"), types, IntPtr.Zero);
            if (SendFlag(board, Selector("setString:forType:"), NsString(text), NsString(TextType)) == 0) return false;
            SendFlag(board, Selector("setString:forType:"), NsString(""), NsString(ConcealedType));
            return true;
        }));
        if (!ok) throw new IOException("The clipboard is busy.");
        return Task.CompletedTask;
    }

    public Task<string?> GetAsync() =>
        Task.FromResult(Guarded(() => InPool(() => FromNsString(Send(Board(), Selector("stringForType:"), NsString(TextType))))));

    public Task ClearAsync()
    {
        Guarded(() => InPool(() => Send(Board(), Selector("clearContents"))));
        return Task.CompletedTask;
    }

    /// <summary>True when the pasteboard holds content of this type now (for the self-test).</summary>
    public static bool HasType(string type) => Guarded(() => InPool(() =>
    {
        var types = Send(Board(), Selector("types"));
        return types != IntPtr.Zero && SendFlag(types, Selector("containsObject:"), NsString(type)) != 0;
    }));

    private static IntPtr Board()
    {
        var board = Send(Class("NSPasteboard"), Selector("generalPasteboard"));
        return board != IntPtr.Zero ? board : throw new IOException("No clipboard is available.");
    }

    private static T Guarded<T>(Func<T> work)
    {
        try { return work(); }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            throw new IOException("The clipboard could not be reached.", e);
        }
    }
}
