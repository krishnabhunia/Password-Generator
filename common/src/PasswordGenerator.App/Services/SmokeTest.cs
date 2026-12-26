using Avalonia.Controls.Primitives;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using PasswordGenerator.Core;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using PasswordGenerator.App.ViewModels;
using PasswordGenerator.App.Views;

namespace PasswordGenerator.App.Services;

/// <summary>
/// Self-test used by the pipeline: opens every design and window, checks that nothing is cut off,
/// and saves a picture of each. Start the app with --smoke-test &lt;folder&gt;.
/// </summary>
/// <summary>
/// A fixed, repeatable sequence for the self-test. It is NOT random and must never be used for a real password:
/// the pictures the self-test saves and publishes show only these sample passwords.
/// </summary>
public sealed class SampleRandomSource : PasswordGenerator.Core.IRandomSource
{
    private uint _state = 20261110;

    public int Next(int exclusiveMax)
    {
        _state = _state * 1664525 + 1013904223;
        return (int)((_state >> 8) % (uint)exclusiveMax);
    }
}

/// <summary>Self-test stand-in for the typer: names a sample window and never types anything.</summary>
public sealed class SampleTyper : IKeyboardTyper
{
    public bool Available => true;
    public TargetWindow? Target { get; set; } = new(new IntPtr(1), "Change your password – Sample window");
    public int TimesTyped { get; private set; }
    public IntPtr LastHandle { get; private set; }
    public IReadOnlyList<TypingAction> LastPlan { get; private set; } = Array.Empty<TypingAction>();
    public TypingDelays? LastDelays { get; private set; }

    /// <summary>Set to stand in for a system that has not allowed the typing yet (macOS before the Accessibility permission).</summary>
    public string? Blocker { get; set; }
    public string? BlockerAction => Blocker is null ? null : PlatformText.TypingPermissionAction;
    public int TimesAsked { get; private set; }
    public void ResolveBlocker() => TimesAsked++;

    public TargetWindow? FindTarget() => Target;

    public Task<TypeResult> TypeAsync(IntPtr target, IReadOnlyList<TypingAction> plan, TypingDelays delays, CancellationToken ct = default)
    {
        TimesTyped++;
        LastHandle = target;
        LastPlan = plan;
        LastDelays = delays;
        return Task.FromResult(new TypeResult(true, ""));
    }
}

/// <summary>Self-test stand-in for the clipboard: holds text in memory and never touches the real clipboard.</summary>
public sealed class SampleClipboard : IPasswordClipboard
{
    public string? Text { get; set; }
    public int Clears { get; private set; }
    public bool KeepsOutOfHistory => true;
    public Task SetAsync(string text) { Text = text; return Task.CompletedTask; }
    public Task<string?> GetAsync() => Task.FromResult(Text);
    public Task ClearAsync() { Text = null; Clears++; return Task.CompletedTask; }
}

/// <summary>A window with three boxes that the self-test types into, to prove the typing really arrives.</summary>
public sealed class TypingProbeWindow : Window
{
    public TextBox First { get; } = new();
    public TextBox Second { get; } = new();
    public TextBox Third { get; } = new();
    public bool EnterPressed { get; private set; }

    public TypingProbeWindow()
    {
        Title = "Password Generator typing probe";
        Width = 420;
        SizeToContent = SizeToContent.Height;
        Content = new StackPanel { Margin = new Thickness(16), Spacing = 8, Children = { First, Second, Third } };
        AddHandler(KeyDownEvent, (_, e) => { if (e.Key == Key.Enter) EnterPressed = true; }, RoutingStrategies.Tunnel);
    }
}

public static class SmokeTest
{
    // Every window must fit a 768-pixel-high screen with the taskbar and title bar (about 749 usable).
    // A taller window is silently cut off there, which is how the build machine caught one.
    private const double MaxHeight = 740;

    /// <summary>True when this system keeps the current password after a restart (Windows data protection, the Mac login keychain).</summary>
    private static bool _storeKeeps;

    public static async Task<int> RunAsync(MainWindow window, MainViewModel vm, string dir)
    {
        var log = new StringBuilder();
        var failures = new List<string>();
        try
        {
            Directory.CreateDirectory(dir);
            if (string.Equals(Path.GetFullPath(AppState.DataDir), Path.GetFullPath(AppState.DefaultDataDir), StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("The self-test must not run on the user's real data folder.");
            // Which system and which kind of processor really ran this: the pipeline checks it for the Mac app's two halves.
            log.AppendLine($"System: {System.Runtime.InteropServices.RuntimeInformation.OSDescription} · {System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture}");
            log.AppendLine("Screen: " + ScreenText(window));
            // A slow start (the Mac app's Intel half, which Rosetta translates) is still laying out its first window
            // when the usual pause is over; the first check then saw the window as it was a moment before.
            await Rest(window);
            _storeKeeps = StoreKeeps(failures);
            foreach (var design in DesignInfo.All)
            {
                window.ApplyDesign(design.Id);
                Reset(vm);
                await Settle();
                // macOS lets no window be taller than the screen. On a screen that small the checks below would
                // only list everything that is cut off, so the reason is said first.
                if (window.WindowState == WindowState.Normal && window.ClientSize.Height < window.Sizer.SmallestHeight - 1)
                    failures.Add($"{design.Id}: this screen lets the window be {window.ClientSize.Height:0} high, the design needs {window.Sizer.SmallestHeight:0}. The self-test needs a bigger screen (it is {ScreenText(window)})");
                var normal = Check(window, design.Id, failures);
                log.AppendLine($"{design.Id}: {window.ClientSize.Width:0}x{normal:0}");
                Save(window, Path.Combine(dir, design.Id + ".png"));

                // Longest password with the highest minimums: the window must not change height.
                vm.Length = 64;
                foreach (var e in vm.AllElements) e.Min = 9;
                await Settle();
                var longest = Check(window, design.Id + " (64 characters)", failures);
                if (Math.Abs(longest - normal) > 0.5) failures.Add($"{design.Id}: height changes from {normal:0} to {longest:0} with a 64-character password");
                if (vm.Password.Length != 64) failures.Add($"{design.Id}: expected 64 characters, got {vm.Password.Length}");
                Save(window, Path.Combine(dir, design.Id + "-64.png"));

                // Nothing switched on: the hint is shown instead of a password.
                foreach (var e in vm.AllElements) e.IsOn = false;
                await Settle();
                Check(window, design.Id + " (nothing on)", failures);
                if (!vm.IsEmpty) failures.Add($"{design.Id}: a password was made with every element off");
                Save(window, Path.Combine(dir, design.Id + "-empty.png"));

                // A few special characters only, to show chips in both states.
                Reset(vm);
                vm.ClearSymbolsCommand.Execute(null);
                foreach (var s in vm.Symbols.Take(5)) s.ToggleCommand.Execute(null);
                vm.Digits.IsOn = false;
                await Settle();
                Check(window, design.Id + " (some chips)", failures);
                if (vm.Password.Any(char.IsDigit)) failures.Add($"{design.Id}: digits appear although they are off");
                Save(window, Path.Combine(dir, design.Id + "-chips.png"));
            }

            // The update button at the top right.
            window.ApplyDesign(DesignInfo.All[0].Id);
            Reset(vm);
            vm.UpdateText = "Update to v9.9.9";
            await Settle();
            Check(window, "update button", failures);
            Save(window, Path.Combine(dir, "update-button.png"));
            vm.UpdateText = null;

            foreach (var design in new[] { DesignInfo.All[0], DesignInfo.All[1] })
            {
                window.ApplyDesign(design.Id);
                await Settle();
                var settings = new SettingsWindow(window);
                settings.Show();
                await Settle();
                Check(settings, "Settings " + design.Id, failures);
                Save(settings, Path.Combine(dir, $"settings-{design.Id}.png"));
                settings.Close();

                var info = new InfoWindow();
                info.Show();
                for (var tab = 0; tab < info.TabCount; tab++)
                {
                    info.SelectTab(tab);
                    await Settle();
                    Save(info, Path.Combine(dir, $"info-{design.Id}-{tab + 1}.png"));
                }
                if (info.TabCount != 4) failures.Add("The Info window should have 4 tabs, it has " + info.TabCount);
                info.Close();
            }
            await VersionWindows(window, vm, dir, failures, log);

            // The Change a password window, in a light and a dark design.
            const string sampleCurrent = "Old-Sample-1!";
            foreach (var design in new[] { DesignInfo.All[0], DesignInfo.All[1] })
            {
                window.ApplyDesign(design.Id);
                Reset(vm);
                await Settle();
                var sampleClipboard = new SampleClipboard();
                var change = window.ShowChangePassword(new SampleTyper(), new ClipboardGuard(sampleClipboard));
                var cvm = change.ViewModel;
                cvm.Current = "";
                await Settle();
                Check(change, "Change a password (nothing pasted) " + design.Id, failures);
                if (cvm.CanType) failures.Add("Typing is offered although no current password was pasted");
                Save(change, Path.Combine(dir, $"change-{design.Id}-empty.png"));

                cvm.Current = sampleCurrent;
                await Settle();
                var height = Check(change, "Change a password " + design.Id, failures);
                if (!cvm.CanType) failures.Add("Typing is not offered although everything is filled in: " + cvm.Problem);
                Save(change, Path.Combine(dir, $"change-{design.Id}.png"));

                // Copy: the button reads "Copied" and a note says when the clipboard is cleared.
                cvm.CopyNewCommand.Execute(null);
                if (cvm.LastCopy is { } copying) await copying;
                await Settle();
                var copiedHeight = Check(change, "Change a password (copied) " + design.Id, failures);
                if (Math.Abs(copiedHeight - height) > 0.5) failures.Add($"Change a password {design.Id}: height changes from {height:0} to {copiedHeight:0} after Copy");
                if (sampleClipboard.Text != vm.Password || !cvm.NewCopied) failures.Add("Copy did not put the new password on the clipboard");
                Save(change, Path.Combine(dir, $"change-{design.Id}-copied.png"));

                // Everything shown and the longest order, to see the chips wrap.
                cvm.ShowCurrent = true;
                cvm.ShowNew = true;
                while (cvm.Steps.Count < TypingOrder.MaxSteps) cvm.Adders[cvm.Steps.Count % cvm.Adders.Count].Command.Execute(null);
                await Settle();
                // The window grows with a long order; Check makes sure it still fits the screen and nothing is cut off.
                var tallest = Check(change, "Change a password (12 steps) " + design.Id, failures);
                Save(change, Path.Combine(dir, $"change-{design.Id}-shown.png"));
                cvm.ResetCommand.Execute(null);

                // After typing: one line of feedback, and nothing else changes.
                cvm.TypeCommand.Execute(null);
                await Settle();
                Check(change, "Change a password (after typing) " + design.Id, failures);
                if (!cvm.IsIdle || !cvm.ShowLastTyped) failures.Add("After typing the window should be ready again and say what was typed");
                Save(change, Path.Combine(dir, $"change-{design.Id}-typed.png"));
                log.AppendLine($"Change a password {design.Id}: {change.ClientSize.Width:0}x{height:0} ({tallest:0} high with 12 steps)");

                // Closing and opening again stands in for a restart: the current password must come back (where it can be encrypted).
                cvm.Current = sampleCurrent;
                change.Close();
                await Settle();
                var again = window.ShowChangePassword(new SampleTyper());
                var expected = _storeKeeps ? sampleCurrent : "";
                if (again.ViewModel.Current != expected) failures.Add("The current password did not come back after reopening the window");
                again.ViewModel.Current = "";
                again.Close();
                await Settle();
            }
            await ChangeRules(window, vm, failures, log);
            await PermissionRules(window, dir, failures, log);
            if (File.Exists(AppState.CurrentPasswordPath)) failures.Add("Forgetting the current password left its file behind");
            log.AppendLine(_storeKeeps ? $"Encrypted store: saved, read back and removed ({StoreName})"
                : AppState.CurrentPasswordStore().CanStore ? "Encrypted store: NOT WORKING on this machine, nothing was kept"
                : "Encrypted store: not available on this system, nothing written");

            await TypingCheck(failures, log);
            await ClipboardCheck(window, failures, log);
            await ResizeRules(window, vm, dir, failures, log);
            window.ApplyDesign(DesignInfo.All[0].Id);
            await MacUpdateCheck(dir, failures, log);
        }
        catch (Exception e)
        {
            failures.Add("Exception: " + e);
        }
        // The self-test's own key must not stay in the keychain of the machine it ran on.
        if (OperatingSystem.IsMacOS() && !KeychainProtector.Forget(KeychainProtector.SelfTestAccount))
            failures.Add("Encrypted store: the self-test's key could not be removed from the keychain");

        var result = (failures.Count == 0 ? "PASSED" : "FAILED") + Environment.NewLine + log + string.Join(Environment.NewLine, failures);
        File.WriteAllText(Path.Combine(dir, "smoke-result.txt"), result);
        return failures.Count == 0 ? 0 : 1;
    }

    /// <summary>The size of the screen the window is on and the room it leaves for windows, in the app's units.</summary>
    private static string ScreenText(Window window)
    {
        var screen = window.Screens.ScreenFromWindow(window) ?? window.Screens.Primary;
        if (screen is null) return "unknown";
        var scale = screen.Scaling > 0 ? screen.Scaling : 1;
        return $"{screen.Bounds.Width / scale:0}x{screen.Bounds.Height / scale:0}, room for windows {screen.WorkingArea.Width / scale:0}x{screen.WorkingArea.Height / scale:0}";
    }

    private static string StoreName => OperatingSystem.IsMacOS() ? "a key in the login keychain" : "Windows data protection";

    /// <summary>
    /// Saves a sample through the encrypted store and reads it back. Where the system has a store (Windows, macOS)
    /// it must work; elsewhere nothing is kept and the rules below expect exactly that.
    /// </summary>
    private static bool StoreKeeps(List<string> failures)
    {
        var store = AppState.CurrentPasswordStore();
        if (!store.CanStore) return false;
        const string sample = "Store-Sample-4$";
        var saved = store.Save(sample);
        var back = saved ? store.Load() : "";
        store.Delete();
        if (saved && back == sample) return true;
        failures.Add($"Encrypted store: a sample could not be {(saved ? "read back" : "saved")} with {StoreName}");
        return false;
    }

    /// <summary>
    /// macOS, and only when the pipeline hands over the finished disk image (<c>--update-file</c>): installs it the
    /// way an update does, over a stand-in app in the self-test's own folder, and checks what is there afterwards.
    /// The app this self-test runs from is never touched.
    /// </summary>
    private static Task MacUpdateCheck(string dir, List<string> failures, StringBuilder log) =>
        OperatingSystem.IsMacOS() && AppState.UpdateFileForSelfTest is { } image ? MacUpdateCheck(image, dir, failures, log) : Task.CompletedTask;

    [System.Runtime.Versioning.SupportedOSPlatform("macos")]
    private static async Task MacUpdateCheck(string image, string dir, List<string> failures, StringBuilder log)
    {
        const string name = "Update check";
        var folder = Path.Combine(dir, "update-check");
        var bundle = Path.Combine(folder, MacAppBundle.BundleName);
        try
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
            // The "old version": an app folder with a marker, which must be gone after the update.
            Directory.CreateDirectory(Path.GetDirectoryName(MacAppBundle.ExecutableIn(bundle))!);
            File.WriteAllText(MacAppBundle.ExecutableIn(bundle), "old");
            var marker = Path.Combine(bundle, "Contents", "old-version.txt");
            File.WriteAllText(marker, "old");

            await Task.Run(() => MacInstaller.Apply(image, bundle, relaunch: false, showImageWhenRefused: false));

            if (File.Exists(marker)) failures.Add($"{name}: the old app is still in place");
            var previous = MacAppBundle.PreviousPath(bundle);
            if (!File.Exists(Path.Combine(previous, "Contents", "old-version.txt"))) failures.Add($"{name}: the replaced app was not kept next to the new one until the next start");
            if (Directory.Exists(MacAppBundle.StagedPath(bundle))) failures.Add($"{name}: the copy the update worked on was left behind");
            var version = await Task.Run(() => Tool(MacAppBundle.ExecutableIn(bundle), "--version"));
            if (version.Code != 0 || version.Output.Trim() != BuildInfo.VersionText)
                failures.Add($"{name}: the installed app answered \"{version.Output.Trim()}\" (code {version.Code}), expected version {BuildInfo.VersionText}");
            var signature = await Task.Run(() => Tool("/usr/bin/codesign", "--verify", "--deep", "--strict", bundle));
            if (signature.Code != 0) failures.Add($"{name}: the installed app's signature does not check out: {signature.Error.Trim()}");
            MacInstaller.CleanUp(bundle);
            if (Directory.Exists(previous)) failures.Add($"{name}: the replaced app was not removed afterwards");
            if (Directory.GetDirectories("/Volumes", "pwg-update-*").Length > 0 || Directory.GetDirectories(Path.GetTempPath(), "pwg-update-*").Length > 0)
                failures.Add($"{name}: the disk image was left open");
            log.AppendLine($"{name}: {Path.GetFileName(image)} replaced a stand-in app; the new one answers {version.Output.Trim()}, its signature checks out, nothing is left behind");
        }
        catch (Exception e) when (e is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            failures.Add($"{name}: {e.Message}");
        }
        finally
        {
            try { if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* the pictures folder is thrown away anyway */ }
        }
    }

    private static (int Code, string Output, string Error) Tool(string file, params string[] arguments)
    {
        var info = new System.Diagnostics.ProcessStartInfo(file) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (var argument in arguments) info.ArgumentList.Add(argument);
        try
        {
            using var process = System.Diagnostics.Process.Start(info);
            if (process is null) return (-1, "", "did not start");
            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(60_000)) { process.Kill(entireProcessTree: true); return (-1, "", "did not finish in a minute"); }
            return (process.ExitCode, output.GetAwaiter().GetResult(), error.GetAwaiter().GetResult());
        }
        catch (System.ComponentModel.Win32Exception e)
        {
            return (-1, "", e.Message);
        }
    }

    /// <summary>Sample releases for the Update or downgrade window, so the self-test never uses the network.</summary>
    private static IReadOnlyList<ReleaseInfo> SampleReleases()
    {
        static string Release(string version, string published, bool portable = true)
        {
            static string Asset(string version, string name) =>
                $$"""{"name":"{{name}}","browser_download_url":"https://github.com/krishnabhunia/password_generator/releases/download/v{{version}}/{{name}}"}""";
            var assets = new List<string> { Asset(version, $"PasswordGenerator_{version}_setup.exe"), Asset(version, UpdateFeed.ChecksumsAssetName) };
            if (portable) assets.Add(Asset(version, $"PasswordGenerator_{version}_portable.exe"));
            var beta = version.Contains("-beta") ? "true" : "false";
            return $$"""{"tag_name":"v{{version}}","prerelease":{{beta}},"draft":false,"body":"- Sample notes for {{version}}.","published_at":"{{published}}","assets":[{{string.Join(",", assets)}}]}""";
        }
        return UpdateFeed.Parse("[" + string.Join(",",
            Release("1.4.0", "2026-12-02T14:13:48Z"), Release("1.4.0-beta002", "2026-11-26T06:10:41Z"), Release("1.4.0-beta001", "2026-11-26T05:59:13Z"),
            Release("1.3.0", "2026-11-25T16:48:15Z"), Release("1.3.0-beta002", "2026-11-24T17:15:25Z"), Release("1.3.0-beta001", "2026-11-24T17:06:43Z"),
            Release("1.2.0", "2026-11-10T16:14:55Z"), Release("1.2.0-beta001", "2026-11-10T15:28:50Z"), Release("1.1.0", "2026-11-10T13:40:51Z"),
            Release("1.1.0-beta003", "2026-11-10T13:31:24Z"), Release("1.0.0", "2026-11-10T10:35:55Z"),
            // No portable file: listed, but it cannot be chosen by the portable app.
            Release("1.0.0-beta001", "2026-11-10T10:06:36Z", portable: false)) + "]");
    }

    /// <summary>
    /// The Update or downgrade window: one window, one list, two pipelines. Newest first: the newer versions on top,
    /// the current version in its place (light yellow), the older ones below, and three filters (All, Release, Beta).
    /// </summary>
    private static async Task VersionWindows(MainWindow window, MainViewModel vm, string dir, List<string> failures, StringBuilder log)
    {
        var releases = SampleReleases();
        AppVersion.TryParse("1.3.0", out var installed);
        // One design of each palette: light, dark and Compact.
        foreach (var design in new[] { DesignInfo.All[0], DesignInfo.All[1], DesignInfo.All[3] })
        {
            var first = design == DesignInfo.All[0];
            window.ApplyDesign(design.Id);
            await Settle();

            var versions = new VersionsWindow(window, releases, installed, PackageKind.Portable);
            var opened = new List<string>();
            versions.PageOpener = opened.Add;
            versions.Show();
            await Settle();
            var name = "Update or downgrade " + design.Id;
            Check(versions, name, failures);
            var v = versions.ViewModel;
            bool Newer(VersionRowVm r) => r.Choice is { } c && c.Release.Version.CompareTo(installed) > 0;
            double Top(Control c) => c.TranslatePoint(new Point(0, 0), versions)?.Y ?? -1;
            double Left(Control c) => c.TranslatePoint(new Point(0, 0), versions)?.X ?? -1;
            List<Border> Lines() => versions.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("vrow")).ToList();
            if (!v.Filters.Select(f => f.Label).SequenceEqual(new[] { "All", "Release", "Beta" }))
                failures.Add($"{name}: the filters are {string.Join(", ", v.Filters.Select(f => f.Label))}");
            if (!v.Filters.Select(f => f.Count).SequenceEqual(new[] { 11, 4, 7 }))
                failures.Add($"{name}: the filter counts are {string.Join(", ", v.Filters.Select(f => f.Count))}, expected 11, 4, 7");
            if (v.NewerRows.Count != 3 || !v.NewerRows.All(Newer) || v.NewerRows.Any(r => r.Tag != "New" || !r.IsNew))
                failures.Add($"{name}: above the current version there must be only the 3 newer versions, tagged New: {string.Join(", ", v.NewerRows.Select(r => r.Tag + " " + r.Version))}");
            if (v.OlderRows.Count != 8 || v.OlderRows.Any(Newer) || v.OlderRows.Any(r => r.Tag != "Old" || !r.IsOlder))
                failures.Add($"{name}: below the current version there must be only the 8 older versions, tagged Old: {string.Join(", ", v.OlderRows.Select(r => r.Tag + " " + r.Version))}");
            if (v.Selected?.Version != "v1.4.0" || v.ActionText != "Update to v1.4.0" || !v.CanAct || v.IsDowngrade)
                failures.Add($"{name}: the latest release should be selected, the button reads \"{v.ActionText}\"");
            if (v.NewerRows.Count(r => r.Latest) != 1 || !v.NewerRows[0].Latest || v.OlderRows.Any(r => r.Latest) || v.CurrentRow.Latest)
                failures.Add($"{name}: only the newest release is the latest one");

            // ONE list, newest first: new versions on top, the current version in its place, old versions below.
            var lines = Lines();
            var expected = new[] { "v1.4.0", "v1.4.0-beta002", "v1.4.0-beta001", "v1.3.0", "v1.3.0-beta002", "v1.3.0-beta001", "v1.2.0", "v1.2.0-beta001", "v1.1.0", "v1.1.0-beta003", "v1.0.0", "v1.0.0-beta001" };
            var onScreen = lines.OrderBy(Top).Select(b => (b.DataContext as VersionRowVm)?.Version ?? "?").ToArray();
            if (!onScreen.SequenceEqual(expected) || !v.Rows.Select(r => r.Version).SequenceEqual(expected))
                failures.Add($"{name}: the list must be one list, newest first; it shows {string.Join(", ", onScreen)}");
            if (v.CurrentRow is not { IsCurrent: true, Tag: "Current", Version: "v1.3.0", Channel: "Release", Choice: null })
                failures.Add($"{name}: the current version's line should read Current, v1.3.0, Release; it reads {v.CurrentRow.Tag}, {v.CurrentRow.Version}, {v.CurrentRow.Channel}");
            // Nothing folds, and there are no headings and no separate card for the current version.
            if (versions.FindControl<Control>("NewerHead") is not null || versions.FindControl<Control>("OlderHead") is not null || versions.FindControl<Control>("CurrentCard") is not null)
                failures.Add($"{name}: a heading or the separate current-version card is still there");

            // Two tags on every line: New / Current / Old, then Release / Beta.
            foreach (var line in lines)
            {
                if (line.DataContext is not VersionRowVm row) continue;
                var tags = line.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("tag") && b.IsEffectivelyVisible)
                    .SelectMany(b => b.GetVisualDescendants().OfType<TextBlock>()).Select(t => t.Text ?? "").ToList();
                if (tags.Count < 2 || tags[0] != row.Tag || tags[1] != row.Channel || (row.Latest && !tags.Contains("Latest")))
                    failures.Add($"{name}: the tags of {row.Version} read \"{string.Join(", ", tags)}\", expected {row.Tag}, {row.Channel}");
            }

            // The current version is light yellow; no other line is.
            static bool Yellow(Border b) => b.Background is ISolidColorBrush { Color: var c } && c.R > c.B + 30 && c.G > c.B + 20;
            if (lines.SingleOrDefault(b => b.DataContext is VersionRowVm { IsCurrent: true }) is not { } currentLine || !Yellow(currentLine)
                || !Equals(currentLine.Background, versions.FindResource("Pg.CurrentBg")))
                failures.Add($"{name}: the current version's line is not light yellow");
            if (lines.Any(b => b.DataContext is VersionRowVm { IsCurrent: false } && Equals(b.Background, versions.FindResource("Pg.CurrentBg"))))
                failures.Add($"{name}: a line other than the current version is yellow");

            // Small lines, the same text size: a line is 36 high.
            var plain = lines.Where(b => b.DataContext is VersionRowVm { HasNote: false }).ToList();
            if (plain.Count == 0 || plain.Any(b => b.Bounds.Height < 35.5 || b.Bounds.Height > 40))
                failures.Add($"{name}: a line should be 36 high, the lines are {string.Join(", ", plain.Select(b => b.Bounds.Height.ToString("0")).Distinct())}");
            if (lines.SelectMany(b => b.GetVisualDescendants().OfType<TextBlock>()).FirstOrDefault(t => t.Text == "v1.4.0") is not { FontSize: 15 })
                failures.Add($"{name}: the version text is no longer 15");
            Save(versions, Path.Combine(dir, $"versions-{design.Id}.png"));

            // "What's changed" is one common button at the bottom left; it opens the notes of the selected line.
            var changes = versions.FindControl<Button>("ChangesButton");
            var action = versions.FindControl<Button>("ActionButton");
            if (changes is not { IsEffectivelyVisible: true } || action is null || Left(changes) > 40 || Left(changes) >= Left(action)
                || Top(changes) < versions.ClientSize.Height - 80)
                failures.Add($"{name}: \"What's changed\" should be one button at the bottom left");
            if (lines.Any(b => b.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == "What's changed")))
                failures.Add($"{name}: a line still has its own \"What's changed\"");
            if (versions.GetVisualDescendants().OfType<TextBlock>().Count(t => t.Text == "What's changed" && t.IsEffectivelyVisible) != 1)
                failures.Add($"{name}: \"What's changed\" should be shown exactly once");
            foreach (var row in v.Rows.ToList())
            {
                opened.Clear();
                row.SelectCommand.Execute(null);
                v.PageCommand.Execute(null);
                if (v.Selected != row || v.SelectedVersion != row.Version || opened.Count != 1 || !opened[0].StartsWith("https://github.com/")
                    || !opened[0].EndsWith("/releases/tag/" + row.Version))
                    failures.Add($"{name}: with {row.Version} selected, \"What's changed\" opens \"{string.Join(", ", opened)}\"");
            }
            if (v.Rows.Count(r => r.IsSelected) != 1) failures.Add($"{name}: more than one line is selected");

            // The current version's line can be selected for its notes; the main button is then off and says so.
            v.CurrentRow.SelectCommand.Execute(null);
            await Settle();
            Check(versions, name + " (the current version chosen)", failures);
            if (v.Selected != v.CurrentRow || v.CanAct || v.ActionText != "Current version" || !v.CanOpenPage || !v.StatusText.StartsWith("This is the version you have now"))
                failures.Add($"{name}: with the current version chosen the button should read \"Current version\" and be off; it reads \"{v.ActionText}\"");
            if (action is not { IsEffectivelyEnabled: false }) failures.Add($"{name}: the main button is not off for the current version");
            if (Lines().SingleOrDefault(b => b.DataContext is VersionRowVm { IsCurrent: true }) is not { } chosenLine || !Yellow(chosenLine))
                failures.Add($"{name}: the current version's line lost its yellow when chosen");
            if (first) Save(versions, Path.Combine(dir, "versions-current.png"));

            // A version this copy cannot install: its notes can be read, it cannot be installed.
            var blocked = v.OlderRows.Single(r => r.IsOff);
            blocked.SelectCommand.Execute(null);
            if (v.Selected != blocked || v.CanAct || v.ActionText != "Not available" || !v.CanOpenPage || !v.StatusText.Contains("no portable file"))
                failures.Add($"{name}: a version that cannot be installed should read \"Not available\"; it reads \"{v.ActionText}\"");

            // An older version: the same button becomes "Downgrade to", in the second colour.
            v.OlderRows.First(r => r.Version == "v1.2.0").SelectCommand.Execute(null);
            await Settle();
            Check(versions, name + " (an older version chosen)", failures);
            if (v.Selected?.Version != "v1.2.0" || v.ActionText != "Downgrade to v1.2.0" || !v.IsDowngrade || !v.CanAct || !v.StatusText.Contains("always asks"))
                failures.Add($"{name}: an older version should read \"Downgrade to v1.2.0\", the button reads \"{v.ActionText}\"");
            if (v.Rows.Count(r => r.IsSelected) != 1) failures.Add($"{name}: more than one line is selected");
            if (first) Save(versions, Path.Combine(dir, "versions-downgrade.png"));

            // The three filters work on the whole list; the current version stays in its place.
            v.SelectFilter(2);
            await Settle();
            Check(versions, name + " (Beta)", failures);
            if (v.NewerRows.Count != 2 || v.OlderRows.Count != 5 || v.NewerRows.Concat(v.OlderRows).Any(r => !r.IsBeta) || v.ActionText != "Update to v1.4.0-beta002")
                failures.Add($"{name}: Beta shows {string.Join(", ", v.NewerRows.Concat(v.OlderRows).Select(r => r.Version))} and the button reads \"{v.ActionText}\"");
            var betaLines = Lines().OrderBy(Top).Select(b => (b.DataContext as VersionRowVm)?.Version ?? "?").ToArray();
            if (betaLines.Length != 8 || betaLines[2] != "v1.3.0") failures.Add($"{name}: under Beta the current version should stay in its place: {string.Join(", ", betaLines)}");
            if (first) Save(versions, Path.Combine(dir, "versions-beta.png"));
            v.SelectFilter(1);
            await Settle();
            if (v.NewerRows.Count != 1 || v.OlderRows.Count != 3 || v.NewerRows.Concat(v.OlderRows).Any(r => r.IsBeta) || v.ActionText != "Update to v1.4.0")
                failures.Add($"{name}: Release shows {string.Join(", ", v.NewerRows.Concat(v.OlderRows).Select(r => r.Version))}");
            // A filter does not move the selection off the current version.
            v.CurrentRow.SelectCommand.Execute(null);
            v.SelectFilter(0);
            await Settle();
            if (v.Selected != v.CurrentRow || v.Rows.Count() != 12) failures.Add($"{name}: changing the filter moved the selection off the current version");
            v.NewerRows[0].SelectCommand.Execute(null);

            // While it runs, the steps take the place of the list: four for an update, five (backup first) for a downgrade.
            v.Start(v.Selected!.Choice!);
            v.Advance(InstallStep.Verify);
            await Settle();
            Check(versions, name + " (update steps)", failures);
            if (v.ShowList || v.CanAct || v.CanOpenPage || v.IsDowngrade || v.Steps.Count != 4 || !v.Steps[0].IsDone || !v.Steps[1].IsNow || v.Steps[2].IsDone)
                failures.Add($"{name}: the steps are not shown as download done, check running");
            if (first) Save(versions, Path.Combine(dir, "versions-update-steps.png"));
            v.Advance(InstallStep.Install);
            if (v.CanCancel) failures.Add($"{name}: Cancel is still offered while the files are being replaced");
            v.Stop();
            v.Start(v.OlderRows.First(r => r.Version == "v1.2.0").Choice!);
            v.Advance(InstallStep.Download);
            await Settle();
            Check(versions, name + " (downgrade steps)", failures);
            if (!v.IsDowngrade || v.Steps.Count != 5 || v.Steps[0].Step != InstallStep.Backup || !v.Steps[0].IsDone || !v.Steps[1].IsNow)
                failures.Add($"{name}: the downgrade steps should start with the backup, then the download");
            if (first) Save(versions, Path.Combine(dir, "versions-downgrade-steps.png"));
            v.Stop();

            // Nothing newer: the list says so above the current version, which is the selected line; the older versions stay.
            v.Load(releases.Where(r => r.Version.CompareTo(installed) <= 0));
            await Settle();
            Check(versions, name + " (up to date)", failures);
            if (!v.ShowNewerEmpty || !v.NewerEmptyText.Contains("up to date") || v.CanAct || v.Selected != v.CurrentRow || v.ActionText != "Current version" || v.OlderRows.Count != 8)
                failures.Add($"{name}: with nothing newer the window should say it is up to date and select the current version: \"{v.NewerEmptyText}\", \"{v.ActionText}\"");
            if (first) Save(versions, Path.Combine(dir, "versions-up-to-date.png"));

            // Nothing at all (a build GitHub does not list): only the current version's line, and no notes to open.
            v.Load(Array.Empty<ReleaseInfo>());
            await Settle();
            Check(versions, name + " (no versions)", failures);
            if (!v.ShowNewerEmpty || !v.ShowOlderEmpty || v.CanAct || v.CanOpenPage || v.Rows.Count() != 1 || changes is not { IsEffectivelyEnabled: false })
                failures.Add($"{name}: with no versions the window should offer nothing");
            versions.Close();
            await Settle();

            // The questions: a beta asks once, a downgrade always asks, and the older version says once that updates are paused.
            AppVersion.TryParse("1.4.0-beta002", out var beta);
            AppVersion.TryParse("1.2.0", out var older);
            foreach (var (question, file) in new[]
                     {
                         (VersionDialogs.BetaQuestion(beta), "update-beta-question"),
                         (VersionDialogs.DowngradeQuestion(installed, older), "downgrade-question"),
                         (VersionDialogs.AfterDowngrade("v1.2.0", "1.3.0"), "downgrade-done"),
                     })
            {
                question.Show();
                await Settle();
                Check(question, file + " " + design.Id, failures);
                if (first) Save(question, Path.Combine(dir, file + ".png"));
                question.Close();
            }
        }

        // The pause after a downgrade: nothing is offered, the version line says so, and Resume updates ends it.
        var autoBefore = AppState.Settings.AutoUpdate;
        AppVersion.TryParse("9.9.9", out var from);
        AppState.Settings = UpdatePause.ForDowngrade(AppState.Settings with { AutoUpdate = true }, from);
        vm.UpdateText = "Update to v9.9.9";
        window.RefreshPause();
        foreach (var design in DesignInfo.All)
        {
            window.ApplyDesign(design.Id);
            await Settle();
            Check(window, "Updates paused " + design.Id, failures);
        }
        if (!vm.VersionText.EndsWith("Updates paused") || vm.UpdateVisible) failures.Add("Pause: the main window should show \"Updates paused\" and no Update button");
        if (!(await window.CheckForUpdateAsync(quiet: true)).Contains("paused") || vm.UpdateVisible) failures.Add("Pause: an update was looked for although updates are paused");
        if (AppState.Settings.AutoUpdate) failures.Add("Pause: automatic install is still on");
        window.ApplyDesign(DesignInfo.All[0].Id);
        await Settle();
        Save(window, Path.Combine(dir, "updates-paused.png"));
        var paused = new SettingsWindow(window);
        paused.Show();
        await Settle();
        Check(paused, "Settings (updates paused)", failures);
        if (paused.FindControl<Grid>("PausedRow") is not { IsVisible: true } || paused.FindControl<CheckBox>("AutoUpdate") is not { IsEnabled: false })
            failures.Add("Pause: Settings should show the paused line with Resume updates and switch automatic install off");
        Save(paused, Path.Combine(dir, "settings-paused.png"));
        window.ResumeUpdates();
        paused.RefreshPause();
        await Settle();
        if (AppState.Settings.UpdatesPaused || !AppState.Settings.AutoUpdate || vm.VersionText.Contains("paused"))
            failures.Add("Pause: Resume updates did not end the pause and put automatic install back");
        if (paused.FindControl<Grid>("PausedRow") is not { IsVisible: false }) failures.Add("Pause: the paused line is still shown after Resume updates");
        paused.Close();
        AppState.Settings = AppState.Settings with { AutoUpdate = autoBefore };
        await Settle();
        log.AppendLine("Update or downgrade: one list newest first, tags New / Current / Old and Release / Beta, current version light yellow, three filters, one What's changed button, questions, steps and the pause after a downgrade");
    }

    /// <summary>The rules of the Change a password window.</summary>
    /// <summary>
    /// macOS lets an app type into other apps only after the user has allowed it. Until then the Change a password
    /// window shows a button that opens the setting instead of the typing button, types nothing, and keeps its size;
    /// once it is allowed the typing button is back. Checked on every system with a stand-in typer.
    /// </summary>
    private static async Task PermissionRules(MainWindow window, string dir, List<string> failures, StringBuilder log)
    {
        const string name = "Permission rules";
        var typer = new SampleTyper();
        var change = window.ShowChangePassword(typer);
        var cvm = change.ViewModel;
        cvm.Current = "Old-Sample-1!";
        await Settle();
        var allowedHeight = change.ClientSize.Height;
        if (cvm.HasBlocker || !cvm.CanType) failures.Add($"{name}: with nothing in the way the typing button should be on");

        typer.Blocker = PlatformText.TypingPermission;
        cvm.RefreshTarget();
        await Settle();
        if (!cvm.HasBlocker || cvm.CanType || cvm.Problem != PlatformText.TypingPermission || cvm.BlockerAction != PlatformText.TypingPermissionAction)
            failures.Add($"{name}: while typing is not allowed the window should say so and offer the setting: " + cvm.Problem);
        cvm.TypeCommand.Execute(null);
        await Settle();
        if (typer.TimesTyped != 0) failures.Add($"{name}: typed although the system had not allowed it");
        cvm.AllowCommand.Execute(null);
        if (typer.TimesAsked != 1) failures.Add($"{name}: the button did not open the place to allow the typing");
        Check(change, "Change a password (typing not allowed yet)", failures);
        if (Math.Abs(change.ClientSize.Height - allowedHeight) > 1)
            failures.Add($"{name}: the window is {change.ClientSize.Height:0} high while typing is not allowed, {allowedHeight:0} otherwise");
        Save(change, Path.Combine(dir, "change-permission.png"));

        // The user allows it in the system's settings and comes back: the typing button is there again.
        typer.Blocker = null;
        cvm.RefreshTarget();
        await Settle();
        if (cvm.HasBlocker || !cvm.CanType || cvm.Problem.Length > 0) failures.Add($"{name}: after allowing, the typing button did not come back: " + cvm.Problem);
        cvm.TypeCommand.Execute(null);
        await Settle();
        if (typer.TimesTyped != 1) failures.Add($"{name}: after allowing, the button did not type");
        cvm.Current = "";
        change.Close();
        await Settle();
        log.AppendLine($"{name}: not allowed yet shows the button for the setting and types nothing, same height; allowed shows the typing button again");
    }

    private static async Task ChangeRules(MainWindow window, MainViewModel vm, List<string> failures, StringBuilder log)
    {
        const string sampleCurrent = "Old-Sample-1!";
        var typer = new SampleTyper();
        var clipboard = new SampleClipboard();
        var guard = new ClipboardGuard(clipboard);
        var change = window.ShowChangePassword(typer, guard);
        var cvm = change.ViewModel;
        cvm.Current = sampleCurrent;
        await Settle();

        // 1. A different window is in front than the one named on screen: nothing may be typed.
        typer.Target = new TargetWindow(new IntPtr(2), "Some other window");
        cvm.TypeCommand.Execute(null);
        await Settle();
        if (typer.TimesTyped != 0) failures.Add("Change rules: typed into a window other than the one that was shown");
        if (!cvm.Problem.Contains("changed") || !cvm.TargetTitle.Contains("Some other window"))
            failures.Add("Change rules: a changed target window was not reported: " + cvm.Problem);

        // 2. The delays chosen in the window are the ones the typer gets, and they are remembered.
        cvm.CharDelayMs = 35;
        cvm.TabDelayMs = 250;
        cvm.CharDelayUpCommand.Execute(null);   // 40
        cvm.TabDelayDownCommand.Execute(null);  // 200
        var typed = vm.Password;
        cvm.TypeCommand.Execute(null);
        await Settle();
        if (typer.TimesTyped != 1 || typer.LastHandle != new IntPtr(2)) failures.Add("Change rules: typing did not run once into the shown window");
        if (typer.LastPlan.OfType<TypingAction.Text>().Count(t => t.Value == typed) != 2) failures.Add("Change rules: the typed plan does not carry the new password twice");
        if (typer.LastDelays != new TypingDelays(40, 200)) failures.Add($"Change rules: the typer got delays {typer.LastDelays}, expected 40 ms and 200 ms");
        if (AppState.Settings.Delays() != new TypingDelays(40, 200)) failures.Add("Change rules: the delays were not saved in the settings");
        cvm.CharDelayMs = 99999;
        cvm.TabDelayMs = -5;
        if (cvm.CharDelayMs != TypingDelays.MaxCharMs || cvm.TabDelayMs != 0) failures.Add("Change rules: the delays are not kept inside their limits");

        // 3. Typing changes nothing: the current password and the new password are both as they were.
        if (cvm.Current != sampleCurrent) failures.Add("Change rules: the current password changed without the user changing it");
        if (vm.Password != typed || cvm.NewPassword != typed) failures.Add("Change rules: the new password was replaced after typing");
        if (!cvm.IsIdle || !cvm.LastTyped.Contains("was not changed")) failures.Add("Change rules: after typing the window is not ready again: " + cvm.LastTyped);

        // 4. Only the user changes the current password; New changes only the new one.
        cvm.NewCommand.Execute(null);
        if (vm.Password == typed) failures.Add("Change rules: New did not make another new password");
        if (cvm.Current != sampleCurrent) failures.Add("Change rules: New changed the current password");

        // 5. Copy: the whole new password, also while hidden; the shortcut does the same; the Settings time is used.
        await CopyRules(change, cvm, vm, clipboard, guard, sampleCurrent, failures);

        // 6. The window closes whenever the user wants, and the current password is still there afterwards.
        change.Close();
        await Settle();
        if (change.IsVisible) failures.Add("Change rules: the window did not close");
        var again = window.ShowChangePassword(new SampleTyper());
        var kept = _storeKeeps ? sampleCurrent : "";
        if (again.ViewModel.Current != kept) failures.Add("Change rules: the current password was not kept after closing the window");
        if (again.ViewModel.Delays != new TypingDelays(TypingDelays.MaxCharMs, 0)) failures.Add("Change rules: the delays did not come back after reopening the window");
        again.ViewModel.CharDelayMs = TypingDelays.DefaultCharMs;
        again.ViewModel.TabDelayMs = TypingDelays.DefaultKeyMs;
        again.ViewModel.Current = "";
        again.Close();
        await Settle();
        log.AppendLine("Change rules: shown window only, delays passed on and saved, nothing changes after typing");
    }

    /// <summary>
    /// Resizable windows (design A): never smaller than today's size, the right side takes the extra width,
    /// the password's text grows, and the size is remembered.
    /// </summary>
    private static async Task ResizeRules(MainWindow window, MainViewModel vm, string dir, List<string> failures, StringBuilder log)
    {
        var sizes = new List<string>();
        foreach (var design in DesignInfo.All)
        {
            var name = "Resize " + design.Id;
            window.ApplyDesign(design.Id);
            window.Sizer.Reset();
            Reset(vm);
            await Settle();
            var smallest = window.ClientSize;
            if (!window.CanResize) failures.Add($"{name}: the window cannot be resized");
            if (Math.Abs(window.MinWidth - design.Width) > 0.5 || Math.Abs(window.MinHeight - smallest.Height) > 1)
                failures.Add($"{name}: the smallest size is {window.MinWidth:0}x{window.MinHeight:0}, expected today's size {design.Width:0}x{smallest.Height:0}");
            if (window.GetVisualDescendants().OfType<ItemsControl>().FirstOrDefault(c => c.Name == "PwdList") is not { } list)
            {
                failures.Add($"{name}: the password's characters were not found");
                continue;
            }
            var baseFont = list.FontSize;
            var listWidth = list.Bounds.Width;

            // Smaller than today's size is refused.
            window.Sizer.Resize(design.Width - 200, smallest.Height - 200);
            await Settle();
            if (Math.Abs(window.ClientSize.Width - smallest.Width) > 1 || Math.Abs(window.ClientSize.Height - smallest.Height) > 1)
                failures.Add($"{name}: the window became {window.ClientSize.Width:0}x{window.ClientSize.Height:0}, smaller than today's {smallest.Width:0}x{smallest.Height:0}");

            // Larger: the screen may limit how much, so the rules are checked against the size the window really got.
            var wanted = OnScreen(window, design.Width + 320, smallest.Height + 90);
            window.Sizer.Resize(wanted.Width, wanted.Height);
            await Settle();
            var big = window.ClientSize;
            var wider = big.Width - smallest.Width;
            if (wider < -0.5 || big.Height < smallest.Height - 0.5) failures.Add($"{name}: resizing made the window smaller ({big.Width:0}x{big.Height:0})");
            if (wider < 20 && design.Width < 900) failures.Add($"{name}: the window did not get wider ({big.Width:0})");
            Check(window, name, failures, limitHeight: false);
            // Design A: the password takes the extra width, and its text grows with the window up to 1.5 times.
            // In the Two-pane designs (divider B) both panes share the extra width, and the text follows the password pane.
            var twoPane = window.DesignHost.Content as TwoPaneView;
            var passwordShare = twoPane is null ? 1 : 1 - twoPane.Divider.DefaultSplit;
            if (Math.Abs(list.Bounds.Width - listWidth - wider * passwordShare) > 2)
                failures.Add($"{name}: the window is {wider:0} wider but the password got {list.Bounds.Width - listWidth:0} more, expected {wider * passwordShare:0}");
            var font = twoPane is null
                ? WindowPlacements.TextSize(baseFont, big.Width, design.Width)
                : WindowPlacements.TextSize(baseFont, twoPane.PwdPane.Bounds.Width, twoPane.SmallestPasswordPaneWidth);
            if (Math.Abs(list.FontSize - font) > 0.01) failures.Add($"{name}: the password's text is {list.FontSize} at width {big.Width:0}, expected {font}");
            if (list.FontSize > baseFont * WindowPlacements.MaxTextScale + 0.01) failures.Add($"{name}: the password's text grew past 1.5 times");
            Save(window, Path.Combine(dir, $"resized-{design.Id}.png"));

            vm.Length = 64;
            foreach (var e in vm.AllElements) e.Min = 9;
            await Settle();
            Check(window, name + " (64 characters)", failures, limitHeight: false);
            Reset(vm);
            await Settle();

            // Another design and back: every design remembers its own size.
            var other = DesignInfo.All.First(d => d.Width != design.Width);
            window.ApplyDesign(other.Id);
            await Settle();
            if (Math.Abs(window.MinWidth - other.Width) > 0.5) failures.Add($"{name}: after switching to {other.Id} the smallest width is {window.MinWidth:0}");
            window.ApplyDesign(design.Id);
            await Settle();
            if (Math.Abs(window.ClientSize.Width - big.Width) > 1 || Math.Abs(window.ClientSize.Height - big.Height) > 1)
                failures.Add($"{name}: the size {big.Width:0}x{big.Height:0} was not remembered, the window is {window.ClientSize.Width:0}x{window.ClientSize.Height:0}");
            sizes.Add($"{design.Id} {smallest.Width:0}x{smallest.Height:0} to {big.Width:0}x{big.Height:0} (text {baseFont} to {list.FontSize})");

            // Back to today's size, with the height following the content again.
            window.Sizer.Reset();
            await Settle();
            if (Math.Abs(window.ClientSize.Width - smallest.Width) > 1 || Math.Abs(window.ClientSize.Height - smallest.Height) > 1)
                failures.Add($"{name}: after a reset the window is {window.ClientSize.Width:0}x{window.ClientSize.Height:0}, expected {smallest.Width:0}x{smallest.Height:0}");
            if (!window.Sizer.FollowsContent) failures.Add($"{name}: after a reset the height does not follow the content");
        }
        log.AppendLine("Resize: " + string.Join("; ", sizes));

        // Maximize and restore.
        window.ApplyDesign(DesignInfo.All[0].Id);
        Reset(vm);
        await Settle();
        var before = window.ClientSize;
        window.WindowState = WindowState.Maximized;
        await Settle();
        await Settle();
        var maximized = window.ClientSize;
        if (window.WindowState == WindowState.Maximized && (maximized.Width > before.Width + 1 || maximized.Height > before.Height + 1))
        {
            Check(window, "Maximized", failures, limitHeight: false);
            Save(window, Path.Combine(dir, "maximized.png"));
            window.Sizer.Save();
            var saved = AppState.Settings.Windows?.GetValueOrDefault(WindowPlacements.MainKey(DesignInfo.All[0].Id));
            if (saved is not { Maximized: true }) failures.Add("Maximized: the maximized state was not remembered");
            else if (Math.Abs(saved.Width - before.Width) > 1 || saved.Height != 0)
                failures.Add($"Maximized: the size to restore to was saved as {saved.Width:0}x{saved.Height:0}, expected {before.Width:0} wide with the height following the content");
            window.WindowState = WindowState.Normal;
            await Settle();
            await Settle();
            if (Math.Abs(window.ClientSize.Width - before.Width) > 1 || Math.Abs(window.ClientSize.Height - before.Height) > 1)
                failures.Add($"Maximized: restoring gave {window.ClientSize.Width:0}x{window.ClientSize.Height:0}, expected {before.Width:0}x{before.Height:0}");
            // The height still follows the content after maximize and restore.
            vm.UpdateText = "Update to v9.9.9";
            await Settle();
            if (window.ClientSize.Height < before.Height + 10) failures.Add("Maximized: after restoring, the window no longer grows with its content");
            vm.UpdateText = null;
            await Settle();
            if (Math.Abs(window.ClientSize.Height - before.Height) > 1) failures.Add("Maximized: after restoring, the window no longer shrinks with its content");

            // A design chosen while the window is maximized keeps its own size: nothing of the design before it is saved under its name.
            var compact = DesignInfo.All.First(d => d.Id == "Compact");
            window.WindowState = WindowState.Maximized;
            await Settle();
            await Settle();
            window.ApplyDesign(compact.Id);
            await Settle();
            if (window.WindowState != WindowState.Maximized) failures.Add("Maximized: choosing another design ended the maximized state");
            Check(window, "Maximized Compact", failures, limitHeight: false);
            window.Sizer.Save();
            var savedCompact = AppState.Settings.Windows?.GetValueOrDefault(WindowPlacements.MainKey(compact.Id));
            if (savedCompact is not { Maximized: true } || Math.Abs(savedCompact.Width - compact.Width) > 1 || savedCompact.Height != 0)
                failures.Add($"Maximized: Compact, chosen while maximized, was saved as {savedCompact?.Width:0}x{savedCompact?.Height:0}, expected {compact.Width:0} wide with the height following the content");
            window.WindowState = WindowState.Normal;
            await Settle();
            await Settle();
            if (Math.Abs(window.ClientSize.Width - compact.Width) > 1 || Math.Abs(window.ClientSize.Height - window.Sizer.SmallestHeight) > 1 || !window.Sizer.FollowsContent)
                failures.Add($"Maximized: restoring in Compact gave {window.ClientSize.Width:0}x{window.ClientSize.Height:0}, expected {compact.Width:0}x{window.Sizer.SmallestHeight:0} following the content");
            var compactSize = window.ClientSize;
            window.Sizer.Reset();
            window.ApplyDesign(DesignInfo.All[0].Id);
            await Settle();
            log.AppendLine($"Maximize: {before.Width:0}x{before.Height:0} to {maximized.Width:0}x{maximized.Height:0} and back; Compact chosen while maximized restores to {compactSize.Width:0}x{compactSize.Height:0}");
        }
        else if (OperatingSystem.IsWindows() || OperatingSystem.IsMacOS())
        {
            failures.Add($"Maximized: the window did not maximize (state {window.WindowState}, {maximized.Width:0}x{maximized.Height:0})");
        }
        else
        {
            window.WindowState = WindowState.Normal;
            await Settle();
            log.AppendLine("Maximize: skipped (no window manager on this system)");
        }
        window.Sizer.Reset();
        await Settle();

        await MainDividerRules(window, vm, dir, failures, log);

        // The Change a password window (design B, 3 Dec 2026): both panes share the extra width, the divider
        // between them can be dragged within the smallest widths, and size and divider come back after closing.
        var change = window.ShowChangePassword(new SampleTyper(), new ClipboardGuard(new SampleClipboard()));
        change.Sizer.Reset();
        change.ResetSplit();
        change.ViewModel.Current = "Old-Sample-1!";
        await Settle();
        var small = change.ClientSize;
        var target = change.FindControl<TextBlock>("TargetText");
        var current = change.FindControl<TextBox>("CurrentBox");
        var divider = change.FindControl<GridSplitter>("DividerSplitter");
        var targetWidth = target?.Bounds.Width ?? 0;
        var currentWidth = current?.Bounds.Width ?? 0;
        if (!change.CanResize) failures.Add("Resize Change a password: the window cannot be resized");
        if (Math.Abs(change.MinWidth - ChangePasswordWindow.SmallestWidth) > 0.5 || Math.Abs(change.MinHeight - small.Height) > 1)
            failures.Add($"Resize Change a password: the smallest size is {change.MinWidth:0}x{change.MinHeight:0}, expected {small.Width:0}x{small.Height:0}");
        if (target is null || current is null || divider is null)
        {
            failures.Add("Resize Change a password: the panes or the divider were not found");
            change.Close();
            await Settle();
            return;
        }

        // At the smallest size the divider cannot move.
        DragDivider(divider, 150);
        await Settle();
        if (Math.Abs(current.Bounds.Width - currentWidth) > 0.5 || Math.Abs(change.CurrentSplit - ChangePasswordWindow.DefaultSplit) > 0.002)
            failures.Add($"Divider: at the smallest size a drag moved it (passwords box {currentWidth:0} to {current.Bounds.Width:0})");
        if (change.Sizer.Split != 0) failures.Add("Divider: a drag at the smallest size changed the remembered place");

        var wantedChange = OnScreen(change, small.Width + 240, small.Height + 80);
        change.Sizer.Resize(wantedChange.Width, wantedChange.Height);
        await Settle();
        var large = change.ClientSize;
        Check(change, "Resize Change a password", failures, limitHeight: false);
        var extra = large.Width - small.Width;
        var share = ChangePasswordWindow.DefaultSplit;
        var gotLeft = current.Bounds.Width - currentWidth;
        var gotRight = target.Bounds.Width - targetWidth;
        if (Math.Abs(gotLeft - extra * share) > 2 || Math.Abs(gotRight - extra * (1 - share)) > 2)
            failures.Add($"Resize Change a password: the window is {extra:0} wider; the passwords pane got {gotLeft:0} and the typing pane {gotRight:0}, expected about {extra * share:0} and {extra * (1 - share):0}");

        // Dragging: the divider follows, stops at each pane's smallest width, and a double-click puts it back.
        // The typing pane can give up only what it has above its smallest width.
        var leftBefore = current.Bounds.Width;
        var keyStep = Math.Max(1, divider.KeyboardIncrement);
        var move = Math.Floor(Math.Min(gotRight * 0.75, 200) / keyStep) * keyStep;
        var how = DragDivider(divider, move);
        if (how != "mouse") failures.Add($"Divider: a mouse drag did not move it (moved by {how})");
        await Settle();
        if (Math.Abs(current.Bounds.Width - leftBefore - move) > 2)
            failures.Add($"Divider: dragged {move:0} to the right, the passwords box grew {current.Bounds.Width - leftBefore:0}");
        var dragged = change.Sizer.Split;
        if (!(dragged > share)) failures.Add($"Divider: after a drag the remembered share is {dragged:0.000}, expected more than {share:0.000}");
        DragDivider(divider, 5000);
        await Settle();
        if (target.Bounds.Width < targetWidth - 0.5) failures.Add($"Divider: dragged far right, the typing pane went below its smallest width ({target.Bounds.Width:0} < {targetWidth:0})");
        Check(change, "Divider far right", failures, limitHeight: false);
        DragDivider(divider, -5000);
        await Settle();
        if (current.Bounds.Width < currentWidth - 0.5) failures.Add($"Divider: dragged far left, the passwords pane went below its smallest width ({current.Bounds.Width:0} < {currentWidth:0})");
        Check(change, "Divider far left", failures, limitHeight: false);
        divider.RaiseEvent(new TappedEventArgs(InputElement.DoubleTappedEvent, null!));
        await Settle();
        if (change.Sizer.Split != 0 || Math.Abs(change.CurrentSplit - share) > 0.002)
            failures.Add($"Divider: a double-click did not put it back (share {change.CurrentSplit:0.000})");
        DragDivider(divider, move);
        await Settle();
        dragged = change.Sizer.Split;

        // A long new password wraps onto more lines instead of ending in "…".
        var newText = change.FindControl<TextBlock>("NewText");
        vm.Length = 64;
        change.ViewModel.ShowNew = true;
        await Settle();
        if (newText is null || newText.TextLayout.TextLines.Count < 2 || newText.TextLayout.TextLines.Sum(l => l.Length) < 64
            || newText.TextLayout.TextLines.Take(newText.TextLayout.TextLines.Count - 1).Any(l => l.WidthIncludingTrailingWhitespace < newText.Bounds.Width - 2 * newText.FontSize))
            failures.Add($"New password: 64 characters did not wrap ({newText?.TextLayout.TextLines.Count} lines)");
        Check(change, "New password (64 characters)", failures, limitHeight: false);
        Save(change, Path.Combine(dir, "divider-long-password.png"));
        change.ViewModel.ShowNew = false;
        Reset(vm);
        await Settle();

        // With the longest typing order the window must still hold everything.
        while (change.ViewModel.Steps.Count < TypingOrder.MaxSteps) change.ViewModel.Adders[change.ViewModel.Steps.Count % change.ViewModel.Adders.Count].Command.Execute(null);
        await Settle();
        Check(change, "Resize Change a password (12 steps)", failures, limitHeight: false);
        change.ViewModel.ResetCommand.Execute(null);
        await Settle();
        Save(change, Path.Combine(dir, "resized-change.png"));
        var splitBefore = change.CurrentSplit;
        change.Close();
        await Settle();
        var onDisk = SettingsStore.Load(AppState.SettingsPath).Windows?.GetValueOrDefault(WindowPlacements.ChangeKey);
        if (onDisk is null || Math.Abs(onDisk.Width - large.Width) > 1 || Math.Abs(onDisk.Height - large.Height) > 1)
            failures.Add($"Resize Change a password: the settings file holds {onDisk?.Width:0}x{onDisk?.Height:0}, expected {large.Width:0}x{large.Height:0}");
        if (onDisk is null || Math.Abs(onDisk.Split - dragged) > 0.0005)
            failures.Add($"Divider: the settings file holds share {onDisk?.Split:0.000}, expected {dragged:0.000}");
        var reopened = window.ShowChangePassword(new SampleTyper(), new ClipboardGuard(new SampleClipboard()));
        await Settle();
        if (Math.Abs(reopened.ClientSize.Width - large.Width) > 1 || Math.Abs(reopened.ClientSize.Height - large.Height) > 1)
            failures.Add($"Resize Change a password: reopened at {reopened.ClientSize.Width:0}x{reopened.ClientSize.Height:0}, expected {large.Width:0}x{large.Height:0}");
        if (Math.Abs(reopened.CurrentSplit - splitBefore) > 0.002)
            failures.Add($"Divider: reopened with share {reopened.CurrentSplit:0.000}, expected {splitBefore:0.000}");
        reopened.Sizer.Reset();
        reopened.ViewModel.Current = "";
        await Settle();
        if (Math.Abs(reopened.ClientSize.Height - (small.Height)) > 40) failures.Add($"Resize Change a password: after a reset the window is {reopened.ClientSize.Height:0} high");
        if (Math.Abs(reopened.CurrentSplit - share) > 0.002) failures.Add("Divider: a reset of the window did not put the divider back");
        reopened.Close();
        await Settle();
        log.AppendLine($"Resize Change a password: {small.Width:0}x{small.Height:0} to {large.Width:0}x{large.Height:0}; panes grew {gotLeft:0} + {gotRight:0}; divider moved {move:0} px by {how} (share {dragged:0.000}), kept within the smallest widths, reset by double-click, remembered after closing; 64 characters wrap");

        // The Info window is resizable too; Settings stays fixed.
        var info = new InfoWindow();
        info.Show();
        info.Sizer.Reset();
        await Settle();
        if (!info.CanResize || Math.Abs(info.MinWidth - InfoWindow.SmallestWidth) > 0.5 || Math.Abs(info.MinHeight - InfoWindow.SmallestHeight) > 0.5)
            failures.Add($"Resize Info: resizable {info.CanResize}, smallest size {info.MinWidth:0}x{info.MinHeight:0}");
        if (Math.Abs(info.ClientSize.Width - InfoWindow.SmallestWidth) > 1 || Math.Abs(info.ClientSize.Height - InfoWindow.SmallestHeight) > 1)
            failures.Add($"Resize Info: opens at {info.ClientSize.Width:0}x{info.ClientSize.Height:0}");
        info.Sizer.Resize(InfoWindow.SmallestWidth + 180, InfoWindow.SmallestHeight + 100);
        info.SelectTab(1);
        await Settle();
        var infoSize = info.ClientSize;
        Save(info, Path.Combine(dir, "resized-info.png"));
        info.Close();
        await Settle();
        var infoAgain = new InfoWindow();
        infoAgain.Show();
        await Settle();
        if (Math.Abs(infoAgain.ClientSize.Width - infoSize.Width) > 1 || Math.Abs(infoAgain.ClientSize.Height - infoSize.Height) > 1)
            failures.Add($"Resize Info: reopened at {infoAgain.ClientSize.Width:0}x{infoAgain.ClientSize.Height:0}, expected {infoSize.Width:0}x{infoSize.Height:0}");
        infoAgain.Sizer.Reset();
        infoAgain.Close();
        var settings = new SettingsWindow(window);
        settings.Show();
        await Settle();
        if (settings.CanResize) failures.Add("Resize: the Settings window should keep its fixed size");
        settings.Close();
        await Settle();
        log.AppendLine($"Resize Info: {InfoWindow.SmallestWidth:0}x{InfoWindow.SmallestHeight:0} to {infoSize.Width:0}x{infoSize.Height:0}, remembered after closing");
    }

    /// <summary>
    /// The main window's Two-pane designs (divider B, 3 Dec 2026): both panes share the extra width, the divider
    /// moves within the smallest widths, a double-click puts it back, and each design remembers its own place.
    /// </summary>
    private static async Task MainDividerRules(MainWindow window, MainViewModel vm, string dir, List<string> failures, StringBuilder log)
    {
        var done = new List<string>();
        foreach (var design in DesignInfo.All)
        {
            window.ApplyDesign(design.Id);
            window.Sizer.Reset();
            Reset(vm);
            await Settle();
            if (window.DesignHost.Content is not TwoPaneView view)
            {
                if (window.GetVisualDescendants().OfType<GridSplitter>().Any()) failures.Add($"Divider {design.Id}: a one-column design has a divider");
                continue;
            }
            var name = "Divider " + design.Id;
            var pane = view.Divider;
            var choices = (Control)view.Panes.Children[0];
            var password = view.PwdPane;
            var splitter = view.DividerSplitter;
            var share = pane.DefaultSplit;
            var choicesMin = choices.Bounds.Width;
            var passwordMin = password.Bounds.Width;
            if (Math.Abs(choicesMin - TwoPaneView.MinChoicesWidth) > 1)
                failures.Add($"{name}: at the smallest size the choices pane is {choicesMin:0} wide, expected {TwoPaneView.MinChoicesWidth:0}");

            // At the smallest size the divider cannot move.
            DragDivider(splitter, 150);
            await Settle();
            if (Math.Abs(choices.Bounds.Width - choicesMin) > 0.5 || window.Sizer.Split != 0)
                failures.Add($"{name}: at the smallest size a drag moved it (choices {choicesMin:0} to {choices.Bounds.Width:0})");

            var small = window.ClientSize;
            var wanted = OnScreen(window, small.Width + 260, small.Height + 60);
            window.Sizer.Resize(wanted.Width, wanted.Height);
            await Settle();
            var extra = window.ClientSize.Width - small.Width;
            var gotLeft = choices.Bounds.Width - choicesMin;
            var gotRight = password.Bounds.Width - passwordMin;
            if (Math.Abs(gotLeft - extra * share) > 2 || Math.Abs(gotRight - extra * (1 - share)) > 2)
                failures.Add($"{name}: the window is {extra:0} wider; the choices got {gotLeft:0} and the password {gotRight:0}, expected about {extra * share:0} and {extra * (1 - share):0}");

            // A mouse drag moves it; it stops at each pane's smallest width.
            var keyStep = Math.Max(1, splitter.KeyboardIncrement);
            var move = Math.Floor(Math.Min(gotRight * 0.75, 200) / keyStep) * keyStep;
            var leftBefore = choices.Bounds.Width;
            var how = DragDivider(splitter, move);
            if (how != "mouse") failures.Add($"{name}: a mouse drag did not move it (moved by {how})");
            await Settle();
            if (Math.Abs(choices.Bounds.Width - leftBefore - move) > 2)
                failures.Add($"{name}: dragged {move:0} to the right, the choices grew {choices.Bounds.Width - leftBefore:0}");
            if (!(window.Sizer.Split > share)) failures.Add($"{name}: after a drag the remembered share is {window.Sizer.Split:0.000}");
            DragDivider(splitter, 5000);
            await Settle();
            if (password.Bounds.Width < passwordMin - 0.5) failures.Add($"{name}: dragged far right, the password pane went below its smallest width ({password.Bounds.Width:0} < {passwordMin:0})");
            Check(window, name + " far right", failures, limitHeight: false);
            DragDivider(splitter, -5000);
            await Settle();
            if (choices.Bounds.Width < choicesMin - 0.5) failures.Add($"{name}: dragged far left, the choices went below their smallest width ({choices.Bounds.Width:0} < {choicesMin:0})");
            Check(window, name + " far left", failures, limitHeight: false);
            splitter.RaiseEvent(new TappedEventArgs(InputElement.DoubleTappedEvent, null!));
            await Settle();
            if (window.Sizer.Split != 0 || Math.Abs(pane.CurrentSplit - share) > 0.002)
                failures.Add($"{name}: a double-click did not put it back (share {pane.CurrentSplit:0.000})");

            // The place is remembered per design: another design and back, and in the settings file.
            DragDivider(splitter, move);
            await Settle();
            var dragged = window.Sizer.Split;
            var splitBefore = pane.CurrentSplit;
            vm.Length = 64;
            await Settle();
            Check(window, name + " (64 characters)", failures, limitHeight: false);
            Save(window, Path.Combine(dir, $"divider-{design.Id}.png"));
            Reset(vm);
            window.ApplyDesign(DesignInfo.All.First(d => d.Width != design.Width).Id);
            await Settle();
            if (window.GetVisualDescendants().OfType<GridSplitter>().Any()) failures.Add($"{name}: the one-column design shows a divider");
            window.ApplyDesign(design.Id);
            await Settle();
            if (window.DesignHost.Content is not TwoPaneView back || Math.Abs(back.Divider.CurrentSplit - splitBefore) > 0.002)
                failures.Add($"{name}: back in the design the share is {(window.DesignHost.Content as TwoPaneView)?.Divider.CurrentSplit:0.000}, expected {splitBefore:0.000}");
            window.Sizer.Save();
            var saved = AppState.Settings.Windows?.GetValueOrDefault(WindowPlacements.MainKey(design.Id));
            if (saved is null || Math.Abs(saved.Split - dragged) > 0.0005)
                failures.Add($"{name}: the settings hold share {saved?.Split:0.000}, expected {dragged:0.000}");

            // A reset of the window puts the divider back too.
            window.Sizer.Reset();
            await Settle();
            if (window.DesignHost.Content is TwoPaneView reset && Math.Abs(reset.Divider.CurrentSplit - share) > 0.002)
                failures.Add($"{name}: a reset of the window did not put the divider back");
            done.Add($"{design.Id}: panes grew {gotLeft:0} + {gotRight:0}, moved {move:0} px by {how} (share {dragged:0.000})");
        }
        window.ApplyDesign(DesignInfo.All[0].Id);
        window.Sizer.Reset();
        await Settle();
        log.AppendLine("Divider main window: " + string.Join("; ", done) + "; kept within the smallest widths, reset by double-click, remembered per design");
    }

    /// <summary>
    /// Moves the divider by about <paramref name="dx"/> pixels. A drag is tried first (start, move, release, as
    /// the mouse does); where the system does not move the splitter for raised drag events, the arrow keys are
    /// used, which go through the same splitter code. Returns which of the two moved it.
    /// </summary>
    private static string DragDivider(GridSplitter divider, double dx)
    {
        var grid = (Grid)divider.Parent!;
        var before = grid.ColumnDefinitions[0].ActualWidth;
        // A mouse drag: press on the divider, move in small steps, release.
        if (TopLevel.GetTopLevel(divider) is Visual root && divider.TranslatePoint(new Point(divider.Bounds.Width / 2, divider.Bounds.Height / 2), root) is { } start)
        {
            var pointer = new Pointer(Pointer.GetNextFreeId(), PointerType.Mouse, true);
            ulong time = 1;
            divider.RaiseEvent(new PointerPressedEventArgs(divider, pointer, root, start, time++,
                new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed), KeyModifiers.None));
            var steps = Math.Max(1, (int)Math.Ceiling(Math.Abs(dx) / 20));
            for (var i = 1; i <= steps; i++)
            {
                var at = start + new Vector(dx * i / steps, 0);
                divider.RaiseEvent(new PointerEventArgs(InputElement.PointerMovedEvent, divider, pointer, root, at, time++,
                    new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.Other), KeyModifiers.None));
            }
            divider.RaiseEvent(new PointerReleasedEventArgs(divider, pointer, root, start + new Vector(dx, 0), time,
                new PointerPointProperties(RawInputModifiers.None, PointerUpdateKind.LeftButtonReleased), KeyModifiers.None, MouseButton.Left));
            grid.UpdateLayout();
            if (Math.Abs(grid.ColumnDefinitions[0].ActualWidth - before) > 0.5 || Math.Abs(dx) < 0.5) return "mouse";
        }
        divider.RaiseEvent(new VectorEventArgs { RoutedEvent = Thumb.DragStartedEvent, Vector = default });
        divider.RaiseEvent(new VectorEventArgs { RoutedEvent = Thumb.DragDeltaEvent, Vector = new Vector(dx, 0) });
        divider.RaiseEvent(new VectorEventArgs { RoutedEvent = Thumb.DragCompletedEvent, Vector = new Vector(dx, 0) });
        grid.UpdateLayout();
        if (Math.Abs(grid.ColumnDefinitions[0].ActualWidth - before) > 0.5 || Math.Abs(dx) < 0.5) return "drag";
        divider.Focus();
        var key = dx > 0 ? Key.Right : Key.Left;
        var presses = (int)Math.Ceiling(Math.Abs(dx) / Math.Max(1, divider.KeyboardIncrement));
        for (var i = 0; i < presses; i++)
        {
            divider.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key, Source = divider });
            grid.UpdateLayout();
        }
        divider.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyUpEvent, Key = key, Source = divider });
        return "keys";
    }

    /// <summary>The wanted size, made to fit the screen the window is on: a remembered size never opens larger than its screen.</summary>
    private static Size OnScreen(Window window, double width, double height)
    {
        if (window.Screens.ScreenFromWindow(window) is not { } screen) return new Size(width, height);
        var scale = screen.Scaling > 0 ? screen.Scaling : 1;
        return new Size(Math.Min(width, screen.WorkingArea.Width / scale), Math.Min(height, screen.WorkingArea.Height / scale - 40));
    }

    /// <summary>The Copy button of the Change a password window.</summary>
    private static async Task CopyRules(ChangePasswordWindow window, ChangePasswordViewModel cvm, MainViewModel vm,
        SampleClipboard clipboard, ClipboardGuard guard, string sampleCurrent, List<string> failures)
    {
        var saved = AppState.Settings;
        cvm.ShowNew = false;
        cvm.CopyNewCommand.Execute(null);
        if (cvm.LastCopy is { } first) await first;
        if (clipboard.Text != vm.Password) failures.Add("Copy rules: the hidden new password was not copied in full");
        if (cvm.CopyNewLabel != "Copied" || !cvm.CopyNote.Contains("30 s") || !cvm.CopyNote.Contains("Win + V"))
            failures.Add($"Copy rules: after Copy the button reads \"{cvm.CopyNewLabel}\" and the note \"{cvm.CopyNote}\"");
        if (guard.PendingClear is null) failures.Add("Copy rules: no clearing was planned after Copy");

        // The shortcut (Ctrl+Shift+C; on a Mac Shift+Command+C), with the focus in the current password box.
        clipboard.Text = "something else";
        window.FindControl<TextBox>("CurrentBox")?.Focus();
        window.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.C, KeyModifiers = PlatformText.Command | KeyModifiers.Shift });
        if (cvm.LastCopy is { } second) await second;
        if (clipboard.Text != vm.Password) failures.Add($"Copy rules: {PlatformText.CopyNewShortcut} did not copy the new password");

        // "Off" in Settings: copied, and nothing is planned.
        AppState.Settings = saved with { ClipboardClearSeconds = 0 };
        cvm.CopyNewCommand.Execute(null);
        if (cvm.LastCopy is { } third) await third;
        if (guard.PendingClear is not null || cvm.CopyNote.Contains(" s ")) failures.Add("Copy rules: Off still plans a clearing: " + cvm.CopyNote);
        AppState.Settings = saved;

        // Copying changes neither password.
        if (cvm.Current != sampleCurrent) failures.Add("Copy rules: Copy changed the current password");
        if (cvm.NewPassword != vm.Password || clipboard.Text != vm.Password) failures.Add("Copy rules: Copy changed the new password");

        // Clearing: the guard clears only what it copied.
        await guard.ClearNowIfPendingAsync();
        await guard.CopyAsync(vm.Password, TimeSpan.FromMinutes(1));
        await guard.ClearNowIfPendingAsync();
        await Settle();
        if (clipboard.Text is not null || cvm.CopyNote != ClipboardClear.ClearedNote) failures.Add("Copy rules: the copied password was not cleared, or the note did not say so: " + cvm.CopyNote);
        guard.Cancel();
    }

    /// <summary>
    /// Windows and macOS: the real clipboard holds the copied text with the marks that keep it private
    /// (Windows: out of Win + V history and cloud clipboard; macOS: marked as a password, this Mac only).
    /// </summary>
    private static async Task ClipboardCheck(Window owner, List<string> failures, StringBuilder log)
    {
        if (!OperatingSystem.IsWindows() && !OperatingSystem.IsMacOS())
        {
            log.AppendLine("Clipboard check: skipped (the privacy marks are for Windows and macOS)");
            return;
        }
        const string sample = "Copy-Sample-3#";
        var handle = owner.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
        IPasswordClipboard clipboard = OperatingSystem.IsWindows() ? new WindowsPasswordClipboard(() => handle) : MacClipboard();
        var marks = OperatingSystem.IsWindows() ? WindowsPasswordClipboard.PrivacyFormats : MacMarks();
        try
        {
            var guard = new ClipboardGuard(clipboard);
            await guard.CopyAsync(sample, TimeSpan.FromMilliseconds(400));
            if (await clipboard.GetAsync() != sample) failures.Add("Clipboard check: the copied text did not read back");
            var missing = new List<string>();
            foreach (var format in marks)
                if (!HasMark(format)) missing.Add(format);
            if (missing.Count > 0) failures.Add("Clipboard check: missing formats " + string.Join(", ", missing));
            await Task.Delay(1200);
            if (await clipboard.GetAsync() is not null) failures.Add("Clipboard check: the copied text was not cleared after 400 ms");
            else log.AppendLine("Clipboard check: copied with " + string.Join(", ", marks) + ", cleared after 400 ms");

            // Something copied afterwards is never cleared.
            await guard.CopyAsync(sample, TimeSpan.FromMilliseconds(400));
            await clipboard.SetAsync("Something-else");
            await Task.Delay(1200);
            if (await clipboard.GetAsync() != "Something-else") failures.Add("Clipboard check: text copied afterwards was cleared");
            await clipboard.ClearAsync();
        }
        catch (IOException e)
        {
            failures.Add("Clipboard check: " + e.Message);
        }
    }

    // The checks below are split by system so each only names the services of its own system.
    private static IPasswordClipboard MacClipboard() =>
        OperatingSystem.IsMacOS() ? new MacPasswordClipboard() : throw new PlatformNotSupportedException();

    private static IReadOnlyList<string> MacMarks() =>
        OperatingSystem.IsMacOS() ? new[] { MacPasswordClipboard.TextType, MacPasswordClipboard.ConcealedType } : Array.Empty<string>();

    private static bool HasMark(string format) =>
        OperatingSystem.IsWindows() ? WindowsPasswordClipboard.HasFormat(format)
        : OperatingSystem.IsMacOS() && MacPasswordClipboard.HasType(format);

    /// <summary>The self-test's own probe window as the typer's target, or null when the system does not show it.</summary>
    private static (IKeyboardTyper Typer, IntPtr Handle)? ProbeTarget(TypingProbeWindow probe)
    {
        if (OperatingSystem.IsWindows()) return (new WindowsTyper(), probe.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero);
        if (OperatingSystem.IsMacOS() && MacTyper.FindOwnWindow(probe.Title ?? "") is { } own) return (new MacTyper(), own.Handle);
        return null;
    }

    /// <summary>Windows and macOS: really types a sample sequence into a window of our own and checks what arrived.</summary>
    private static async Task TypingCheck(List<string> failures, StringBuilder log)
    {
        if (!OperatingSystem.IsWindows() && !OperatingSystem.IsMacOS())
        {
            log.AppendLine("Typing check: skipped (typing into windows works on Windows and macOS only)");
            return;
        }
        if (OperatingSystem.IsMacOS() && !MacTyper.Allowed)
        {
            // Nothing can be typed without the user's permission, and nobody is there to give it. The pipeline
            // shows this line as a warning, so a skipped check is never mistaken for a passed one.
            log.AppendLine("Typing check: SKIPPED, macOS has not allowed this program to type (Privacy & Security, Accessibility)");
            return;
        }
        const string current = "Old-Sample-1!{}";
        const string fresh = "New-Sample-2?~é";
        var probe = new TypingProbeWindow();
        probe.Show();
        probe.Activate();
        await Settle();
        probe.First.Focus();
        await Settle();
        if (ProbeTarget(probe) is not { } target)
        {
            failures.Add("Typing check: the test window was not found among the windows on screen");
            probe.Close();
            return;
        }
        var (typer, handle) = target;
        var plan = TypingOrder.Plan(TypingOrder.Default, current, fresh);
        var delays = new TypingDelays(20, 200);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var result = await typer.TypeAsync(handle, plan, delays);
        clock.Stop();
        await Settle();
        // 45 characters × 20 ms + 3 keys × 200 ms: the typing cannot be faster than the delays allow.
        var least = delays.MinimumDuration(plan);
        if (result.Ok && clock.ElapsedMilliseconds < least)
            failures.Add($"Typing check: took {clock.ElapsedMilliseconds} ms, but the delays alone need {least} ms");
        log.AppendLine($"Typing delays: 20 ms per character and 200 ms per tab took {clock.ElapsedMilliseconds} ms (at least {least} ms expected)");
        if (!result.Ok) failures.Add("Typing check: " + result.Message);
        else if (probe.First.Text != current || probe.Second.Text != fresh || probe.Third.Text != fresh || !probe.EnterPressed)
            failures.Add($"Typing check: boxes hold \"{probe.First.Text}\", \"{probe.Second.Text}\", \"{probe.Third.Text}\", Enter pressed: {probe.EnterPressed}");
        else log.AppendLine("Typing check: Current, Tab, New, Tab, New, Enter arrived exactly in a test window");
        log.AppendLine("Window used last: " + (typer.FindTarget() is null ? "none found on this machine" : "found"));
        probe.Close();
    }

    private static void Reset(MainViewModel vm)
    {
        foreach (var e in vm.AllElements) { e.IsOn = true; e.Min = 1; }
        vm.SelectAllSymbolsCommand.Execute(null);
        vm.Length = 16;
    }

    private static Task Settle() => Task.Delay(350);

    /// <summary>Waits until a window has stopped changing its size and nothing is left to lay out, for at most 5 seconds.</summary>
    private static async Task Rest(Window window)
    {
        var last = new Size(-1, -1);
        var same = 0;
        for (var i = 0; i < 50 && same < 3; i++)
        {
            await Task.Delay(100);
            await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => { }, Avalonia.Threading.DispatcherPriority.ApplicationIdle);
            same = window.ClientSize == last ? same + 1 : 0;
            last = window.ClientSize;
        }
    }

    /// <summary>Fails when a control sticks out of the window or got less room than it needs. Returns the window height.</summary>
    private static double Check(Window window, string name, List<string> failures, bool limitHeight = true)
    {
        var size = window.ClientSize;
        // The limit is for the size a window opens with; a window the user made larger may be higher.
        if (limitHeight && size.Height > MaxHeight) failures.Add($"{name}: the window is {size.Height:0} high, more than {MaxHeight:0}");
        foreach (var control in window.GetVisualDescendants().OfType<Control>())
        {
            if (control is not (TextBlock or Button or ToggleSwitch or Slider or ProgressBar or CheckBox or RadioButton)) continue;
            if (!control.IsEffectivelyVisible || control.Bounds.Width <= 0) continue;
            if (control.FindAncestorOfType<ScrollViewer>() is not null) continue; // scrolls, so it may be off screen
            var origin = control.TranslatePoint(new Point(0, 0), window);
            if (origin is not { } p) continue;
            var what = $"{name}: {control.GetType().Name} \"{Describe(control)}\"";
            if (p.X < -0.5 || p.Y < -0.5 || p.X + control.Bounds.Width > size.Width + 0.5 || p.Y + control.Bounds.Height > size.Height + 0.5)
                failures.Add($"{what} is outside the window (it reaches {p.X + control.Bounds.Width:0}x{p.Y + control.Bounds.Height:0}, the window is {size.Width:0}x{size.Height:0})");
            if (control is TextBlock && Overflows(control) is { } holder)
                failures.Add($"{what} runs past the edge of its {holder}");
            var needed = control.DesiredSize.Width - control.Margin.Left - control.Margin.Right;
            if (control is TextBlock { TextWrapping: Avalonia.Media.TextWrapping.NoWrap } tb && tb.TextTrimming == Avalonia.Media.TextTrimming.None && needed > control.Bounds.Width + 1)
                failures.Add($"{what} is cut off (needs {needed:0}, has {control.Bounds.Width:0})");
        }
        return size.Height;
    }

    /// <summary>The first container whose edge the control crosses by more than a few pixels, or null.</summary>
    private static string? Overflows(Control control)
    {
        const double tolerance = 4; // chip rows use a small negative margin on purpose
        foreach (var ancestor in control.GetVisualAncestors().OfType<Control>())
        {
            if (ancestor is Window) break;
            if (control.TranslatePoint(new Point(0, 0), ancestor) is not { } p) continue;
            if (p.X < -tolerance || p.Y < -tolerance
                || p.X + control.Bounds.Width > ancestor.Bounds.Width + tolerance
                || p.Y + control.Bounds.Height > ancestor.Bounds.Height + tolerance)
                return ancestor.GetType().Name;
        }
        return null;
    }

    private static string Describe(Control control) => control switch
    {
        TextBlock t => t.Text ?? "",
        ContentControl { Content: string s } => s,
        _ => control.Name ?? "",
    };

    private static void Save(Window window, string path)
    {
        var size = window.ClientSize;
        using var bitmap = new RenderTargetBitmap(new PixelSize((int)(size.Width * 2), (int)(size.Height * 2)), new Vector(192, 192));
        bitmap.Render(window);
        bitmap.Save(path, PngBitmapEncoderOptions.Default);
    }
}
