using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.Versioning;
using PasswordGenerator.Core;

namespace PasswordGenerator.App.Services;

/// <summary>
/// Puts another version of the Mac app in place from its checked disk image (.dmg): the image is opened
/// without showing it, the app inside is copied next to the current one, and the two are swapped by renaming.
/// The replaced app stays hidden next to the new one until the next start removes it, so the running program
/// keeps working until it closes.
/// </summary>
[SupportedOSPlatform("macos")]
public static class MacInstaller
{
    private const string DiskImages = "/usr/bin/hdiutil";
    private const string Copier = "/usr/bin/ditto";
    private const string Opener = "/usr/bin/open";

    /// <summary>Why this copy cannot replace itself (opened from the disk image, a folder it may not change…), or null.</summary>
    public static string? WhyBlocked(string? bundle) => MacAppBundle.WhyNotReplaceable(bundle, CanWrite);

    /// <param name="image">The checked .dmg.</param>
    /// <param name="bundle">The app folder to replace ("…/Password Generator.app").</param>
    /// <param name="showImageWhenRefused">Opens the disk image in Finder when macOS refuses the swap; the self-test passes false.</param>
    public static void Apply(string image, string bundle, bool relaunch, bool showImageWhenRefused = true)
    {
        if (WhyBlocked(bundle) is { } why) throw new InvalidOperationException(why);
        var staged = MacAppBundle.StagedPath(bundle);
        var mount = Path.Combine(Path.GetTempPath(), "pwg-update-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(mount);
        var attached = false;
        try
        {
            Run(DiskImages, 180_000, "attach", image, "-nobrowse", "-readonly", "-noautoopen", "-mountpoint", mount);
            attached = true;
            var source = Path.Combine(mount, MacAppBundle.BundleName);
            if (!File.Exists(MacAppBundle.ExecutableIn(source)))
                throw new InvalidOperationException("The disk image does not hold the Password Generator app.");
            FolderSwap.RemoveLeftovers(staged);
            // ditto copies an app the way Finder does: every file with its permissions and its signature.
            Run(Copier, 300_000, source, staged);
            if (!File.Exists(MacAppBundle.ExecutableIn(staged)))
                throw new InvalidOperationException("The new version could not be copied next to the app.");
            try
            {
                FolderSwap.Replace(bundle, staged, MacAppBundle.PreviousPath(bundle));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // macOS guards apps against being changed by other programs (Privacy & Security, App Management).
                // The checked disk image is shown instead, so the user can put the new version in by hand.
                AppState.Log("Replacing the app failed: " + e.Message);
                if (showImageWhenRefused) Start(Opener, image);
                throw new InvalidOperationException(showImageWhenRefused ? RefusedShown : Refused, e);
            }
        }
        finally
        {
            if (attached)
            {
                try { Run(DiskImages, 60_000, "detach", mount, "-force"); }
                catch (InvalidOperationException e) { AppState.Log("Closing the disk image failed: " + e.Message); }
            }
            // Only the empty folder the image was opened in: never a folder that still shows the image.
            try { if (Directory.Exists(mount)) Directory.Delete(mount); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* macOS clears its temporary folder */ }
            FolderSwap.RemoveLeftovers(staged);
        }
        // The new version starts once this one has closed (at the latest after half a minute), so two never run at once.
        if (relaunch)
            Start("/bin/sh", "-c", "i=0; while kill -0 \"$0\" 2>/dev/null && [ $i -lt 150 ]; do sleep 0.2; i=$((i+1)); done; exec /usr/bin/open -n \"$1\"",
                Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture), bundle);
    }

    private const string Refused = "macOS did not let Password Generator replace the app. Nothing was changed.";
    private const string RefusedShown = Refused
        + " The checked disk image is open now: quit Password Generator and drag the new one into Applications."
        + " To let the app do it itself, allow it under System Settings, Privacy & Security, App Management.";

    private static void Start(string tool, params string[] arguments)
    {
        var info = new ProcessStartInfo(tool) { UseShellExecute = false };
        foreach (var argument in arguments) info.ArgumentList.Add(argument);
        try { Process.Start(info)?.Dispose(); }
        catch (Win32Exception e) { AppState.Log(Path.GetFileName(tool) + " could not be started: " + e.Message); }
    }

    /// <summary>Removes the replaced app and anything an interrupted update left next to the app.</summary>
    public static void CleanUp(string bundle) =>
        FolderSwap.RemoveLeftovers(MacAppBundle.PreviousPath(bundle), MacAppBundle.StagedPath(bundle));

    private static bool CanWrite(string folder)
    {
        var probe = Path.Combine(folder, ".pwg-write-check-" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            Directory.CreateDirectory(probe);
            Directory.Delete(probe);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static void Run(string tool, int timeoutMs, params string[] arguments)
    {
        var info = new ProcessStartInfo(tool)
        {
            RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true,
        };
        foreach (var argument in arguments) info.ArgumentList.Add(argument);
        try
        {
            using var process = Process.Start(info) ?? throw new InvalidOperationException(Path.GetFileName(tool) + " did not start.");
            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(timeoutMs))
            {
                try { process.Kill(entireProcessTree: true); }
                catch (Exception e) when (e is InvalidOperationException or Win32Exception) { /* it ended by itself */ }
                throw new InvalidOperationException(Path.GetFileName(tool) + " did not finish in time.");
            }
            output.GetAwaiter().GetResult();
            if (process.ExitCode != 0)
                throw new InvalidOperationException($"{Path.GetFileName(tool)} {arguments[0]} failed (code {process.ExitCode}): {error.GetAwaiter().GetResult().Trim()}");
        }
        catch (Win32Exception e)
        {
            throw new InvalidOperationException(Path.GetFileName(tool) + " could not be started: " + e.Message, e);
        }
    }
}
