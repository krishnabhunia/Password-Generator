using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using PasswordGenerator.Core;

namespace PasswordGenerator.App.Services;

/// <summary>
/// The Mac counterpart of Windows data protection: a random 256-bit key is kept in the user's login keychain
/// (which macOS locks with the Mac sign-in), and the file is encrypted with that key (AES-GCM). So the file can
/// only be read by the same account on the same Mac, and never without the keychain.
/// The key is written and read with macOS's own <c>security</c> tool. The app is not signed with an Apple
/// developer certificate, so a keychain entry made by the app itself would ask for the login password again
/// after every update; an entry made by Apple's tool does not. Only the random key goes through the tool, never
/// a password, and the key is passed on its input, not on the command line where other programs could see it.
/// </summary>
[SupportedOSPlatform("macos")]
public sealed class KeychainProtector : ISecretProtector
{
    public const string Service = "PasswordGenerator";
    /// <summary>The entry the app uses.</summary>
    public const string Account = "current-password-key";
    /// <summary>The self-test's own entry, so it never touches the user's key; it is removed when the self-test ends.</summary>
    public const string SelfTestAccount = "self-test-key";

    private const string Tool = "/usr/bin/security";
    private const int NotFound = 44;
    private static readonly Dictionary<string, byte[]> Keys = new();
    private static readonly HashSet<string> GivenUp = new();

    private readonly string _account;
    private readonly int _timeoutMs;
    private readonly bool _giveUpAfterFailure;

    /// <param name="timeoutMs">How long the keychain may take; it can wait for the user to unlock it.</param>
    /// <param name="giveUpAfterFailure">
    /// After a keychain that did not answer, do not ask again while the app runs (the self-test, which nobody
    /// watches). In normal use every save asks again, because the user may have unlocked the keychain meanwhile.
    /// </param>
    public KeychainProtector(string account = Account, int timeoutMs = 60_000, bool giveUpAfterFailure = false)
    {
        _account = account;
        _timeoutMs = timeoutMs;
        _giveUpAfterFailure = giveUpAfterFailure;
    }

    public byte[] Protect(byte[] plain) => KeySeal.Seal(Key(create: true), plain);

    public byte[] Unprotect(byte[] sealedBytes) => KeySeal.Open(Key(create: false), sealedBytes);

    /// <summary>Removes an entry from the keychain (the self-test's). Returns false when the keychain did not answer.</summary>
    public static bool Forget(string account, int timeoutMs = 20_000)
    {
        lock (Keys) { Keys.Remove(account); GivenUp.Remove(account); }
        try
        {
            var code = Run(null, timeoutMs, "delete-generic-password", "-s", Service, "-a", account).Code;
            return code is 0 or NotFound;
        }
        catch (CryptographicException)
        {
            return false;
        }
    }

    private byte[] Key(bool create)
    {
        lock (Keys)
        {
            if (Keys.TryGetValue(_account, out var cached)) return cached;
            if (GivenUp.Contains(_account)) throw new CryptographicException("The keychain did not answer earlier.");
            try
            {
                var key = Find();
                if (key is null)
                {
                    if (!create) throw new KeyMissingException();
                    var fresh = KeySeal.NewKey();
                    // The key travels on the tool's input, so it never shows in the list of running programs.
                    Run($"add-generic-password -U -s {Service} -a {_account} -w {Convert.ToHexString(fresh)}\n", _timeoutMs, "-i");
                    key = Find();
                    if (key is null || !key.AsSpan().SequenceEqual(fresh)) throw new CryptographicException("The keychain did not keep the key.");
                }
                return Keys[_account] = key;
            }
            catch (CryptographicException e) when (_giveUpAfterFailure && e is not KeyMissingException)
            {
                GivenUp.Add(_account);
                throw;
            }
        }
    }

    private byte[]? Find()
    {
        var (code, output, error) = Run(null, _timeoutMs, "find-generic-password", "-s", Service, "-a", _account, "-w");
        if (code == NotFound) return null;
        if (code != 0) throw new CryptographicException("The keychain could not be read: " + FirstLine(error));
        try
        {
            var key = Convert.FromHexString(output.Trim());
            return key.Length == KeySeal.KeyBytes ? key : throw new CryptographicException("The key in the keychain has the wrong length.");
        }
        catch (FormatException)
        {
            throw new CryptographicException("The key in the keychain cannot be read.");
        }
    }

    private static (int Code, string Output, string Error) Run(string? input, int timeoutMs, params string[] arguments)
    {
        var info = new ProcessStartInfo(Tool)
        {
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            UseShellExecute = false, CreateNoWindow = true,
        };
        foreach (var argument in arguments) info.ArgumentList.Add(argument);
        try
        {
            using var process = Process.Start(info) ?? throw new CryptographicException("The keychain tool did not start.");
            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();
            if (input is not null) process.StandardInput.Write(input);
            process.StandardInput.Close();
            if (!process.WaitForExit(timeoutMs))
            {
                try { process.Kill(entireProcessTree: true); }
                catch (Exception e) when (e is InvalidOperationException or Win32Exception) { /* it ended by itself */ }
                throw new CryptographicException("The keychain did not answer in time.");
            }
            return (process.ExitCode, output.GetAwaiter().GetResult(), error.GetAwaiter().GetResult());
        }
        catch (Exception e) when (e is Win32Exception or IOException or InvalidOperationException)
        {
            throw new CryptographicException("The keychain tool could not be used: " + e.Message);
        }
    }

    /// <summary>Nothing is stored yet: the usual state before the first password is entered, not a failure.</summary>
    private sealed class KeyMissingException() : CryptographicException("The key for the stored password is not in the keychain.");

    private static string FirstLine(string text) => text.Split('\n', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim() ?? "no reason given";
}
