using Avalonia.Input;

namespace PasswordGenerator.App.Services;

/// <summary>The words and keys that differ between Windows and macOS.</summary>
public static class PlatformText
{
    public static bool Mac => OperatingSystem.IsMacOS();

    public const string TypingUnavailable = "Typing into other windows works on Windows and macOS only";

    /// <summary>macOS, before the user has allowed the typing: what the Change a password window says, and its button.</summary>
    public const string TypingPermission =
        "macOS asks before an app may type into another one. Allow Password Generator under Privacy & Security, Accessibility, then come back here.";
    public const string TypingPermissionAction = "Allow typing in System Settings";

    /// <summary>What locks the stored current password.</summary>
    public static string SignIn => Mac ? "Mac sign-in" : "Windows sign-in";

    /// <summary>The key that goes with K and Shift + C: Command on a Mac, Ctrl elsewhere.</summary>
    public static KeyModifiers Command => Mac ? KeyModifiers.Meta : KeyModifiers.Control;

    public static string ChangeShortcut => Mac ? "⌘K" : "Ctrl+K";
    public static string CopyNewShortcut => Mac ? "⇧⌘C" : "Ctrl+Shift+C";
    public static string ChangeTip => "Change a password (" + ChangeShortcut + ")";
    public static string CopyNewTip => "Copy the new password (" + CopyNewShortcut + ")";
}
