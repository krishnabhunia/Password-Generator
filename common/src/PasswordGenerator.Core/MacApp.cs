using System.Security.Cryptography;

namespace PasswordGenerator.Core;

/// <summary>
/// Where a Mac app is on disk. A Mac app is a folder ("Password Generator.app") with the program file in
/// Contents/MacOS; an update replaces the whole folder. Paths are taken apart by hand with "/", so these
/// answers are the same on the machine that runs the unit tests.
/// </summary>
public static class MacAppBundle
{
    /// <summary>The app's folder name inside the .dmg and in Applications.</summary>
    public const string BundleName = "Password Generator.app";
    /// <summary>The program file inside Contents/MacOS.</summary>
    public const string Executable = "PasswordGenerator";

    /// <summary>The app folder that holds this program file (…/Name.app/Contents/MacOS/file), or null when it is not inside one.</summary>
    public static string? FromExecutable(string? executablePath)
    {
        if (string.IsNullOrEmpty(executablePath)) return null;
        var macOs = Parent(executablePath);
        var contents = Parent(macOs);
        var bundle = Parent(contents);
        if (Name(macOs) != "MacOS" || Name(contents) != "Contents" || string.IsNullOrEmpty(bundle)) return null;
        return bundle.EndsWith(".app", StringComparison.OrdinalIgnoreCase) && Name(bundle).Length > ".app".Length ? bundle : null;
    }

    /// <summary>The program file inside an app folder.</summary>
    public static string ExecutableIn(string bundle) => bundle.TrimEnd('/') + "/Contents/MacOS/" + Executable;

    /// <summary>The folder the app is in (Applications, usually).</summary>
    public static string FolderOf(string bundle) => Parent(bundle.TrimEnd('/')) is { Length: > 0 } parent ? parent : "/";

    /// <summary>Where the new version is copied to before the swap: hidden, next to the app, so the swap is a rename.</summary>
    public static string StagedPath(string bundle) => Sibling(bundle, ".new");

    /// <summary>Where the replaced version waits until the next start removes it.</summary>
    public static string PreviousPath(string bundle) => Sibling(bundle, ".old");

    /// <summary>True when macOS runs the app from a temporary, read-only copy (an app opened straight from Downloads).</summary>
    public static bool IsTranslocated(string bundle) => bundle.Contains("/AppTranslocation/", StringComparison.Ordinal);

    /// <summary>Why this copy cannot replace itself with another version, or null when it can.</summary>
    /// <param name="canWriteFolder">Tells whether the app may create and rename things in a folder.</param>
    public static string? WhyNotReplaceable(string? bundle, Func<string, bool> canWriteFolder)
    {
        if (bundle is null)
            return "This copy does not run from the Password Generator app, so it cannot change its version. Open the .dmg from the release page instead.";
        if (IsTranslocated(bundle))
            return "macOS is running the app from a temporary place. Move Password Generator into the Applications folder with Finder, open it from there and try again.";
        var folder = FolderOf(bundle);
        if (canWriteFolder(folder)) return null;
        return bundle.StartsWith("/Volumes/", StringComparison.Ordinal)
            ? "The app is running from the disk image. Drag Password Generator into the Applications folder, open it from there and try again."
            : $"Password Generator may not change the folder it is in ({folder}). Download the .dmg from the release page and replace the app by hand.";
    }

    private static string Sibling(string bundle, string suffix)
    {
        var trimmed = bundle.TrimEnd('/');
        var folder = Parent(trimmed);
        return (folder == "/" ? "" : folder) + "/." + Name(trimmed) + suffix;
    }

    private static string Parent(string? path)
    {
        if (string.IsNullOrEmpty(path)) return "";
        var slash = path.LastIndexOf('/');
        return slash < 0 ? "" : slash == 0 ? "/" : path[..slash];
    }

    private static string Name(string? path)
    {
        if (string.IsNullOrEmpty(path)) return "";
        return path[(path.LastIndexOf('/') + 1)..];
    }
}

/// <summary>Swaps one folder for another by renaming, and puts everything back when the second rename fails.</summary>
public static class FolderSwap
{
    /// <summary>
    /// Puts <paramref name="fresh"/> where <paramref name="current"/> is. The replaced folder stays as
    /// <paramref name="previous"/> (a running program keeps working from it) until <see cref="RemoveLeftovers"/>.
    /// All three must be on the same disk, so each step is one rename.
    /// </summary>
    public static void Replace(string current, string fresh, string previous)
    {
        if (!Directory.Exists(fresh)) throw new DirectoryNotFoundException("The new version is not there: " + fresh);
        if (!Directory.Exists(current)) throw new DirectoryNotFoundException("The app to replace is not there: " + current);
        if (Directory.Exists(previous)) Directory.Delete(previous, recursive: true);
        Directory.Move(current, previous);
        try
        {
            Directory.Move(fresh, current);
        }
        catch (Exception)
        {
            Directory.Move(previous, current);
            throw;
        }
    }

    /// <summary>Removes what a swap left behind. Returns false when something is still in use; the next start tries again.</summary>
    public static bool RemoveLeftovers(params string[] folders)
    {
        var all = true;
        foreach (var folder in folders)
        {
            try
            {
                if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                all = false;
            }
        }
        return all;
    }
}

/// <summary>
/// Encrypts bytes with a 256-bit key (AES-GCM), for systems where the key itself is kept by the system's
/// password store (the macOS login keychain). The result holds a version byte, the nonce, the tag and the data;
/// a wrong key or a changed byte makes <see cref="Open"/> throw.
/// </summary>
public static class KeySeal
{
    public const int KeyBytes = 32;
    private const byte Version = 1;
    private const int NonceBytes = 12;
    private const int TagBytes = 16;

    public static byte[] NewKey() => RandomNumberGenerator.GetBytes(KeyBytes);

    public static byte[] Seal(ReadOnlySpan<byte> key, ReadOnlySpan<byte> plain)
    {
        CheckKey(key);
        var sealedBytes = new byte[1 + NonceBytes + TagBytes + plain.Length];
        sealedBytes[0] = Version;
        var nonce = sealedBytes.AsSpan(1, NonceBytes);
        RandomNumberGenerator.Fill(nonce);
        using var aes = new AesGcm(key, TagBytes);
        aes.Encrypt(nonce, plain, sealedBytes.AsSpan(1 + NonceBytes + TagBytes), sealedBytes.AsSpan(1 + NonceBytes, TagBytes));
        return sealedBytes;
    }

    public static byte[] Open(ReadOnlySpan<byte> key, ReadOnlySpan<byte> sealedBytes)
    {
        CheckKey(key);
        if (sealedBytes.Length < 1 + NonceBytes + TagBytes || sealedBytes[0] != Version)
            throw new CryptographicException("The stored data is not in a form this version understands.");
        var plain = new byte[sealedBytes.Length - 1 - NonceBytes - TagBytes];
        using var aes = new AesGcm(key, TagBytes);
        aes.Decrypt(sealedBytes.Slice(1, NonceBytes), sealedBytes[(1 + NonceBytes + TagBytes)..], sealedBytes.Slice(1 + NonceBytes, TagBytes), plain);
        return plain;
    }

    private static void CheckKey(ReadOnlySpan<byte> key)
    {
        if (!AesGcm.IsSupported) throw new PlatformNotSupportedException("AES-GCM is not available on this system.");
        if (key.Length != KeyBytes) throw new CryptographicException("The key has the wrong length.");
    }
}
