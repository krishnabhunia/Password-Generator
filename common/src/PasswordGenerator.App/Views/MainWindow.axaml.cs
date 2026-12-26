using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Input;
using PasswordGenerator.App.Services;
using PasswordGenerator.App.ViewModels;

namespace PasswordGenerator.App.Views;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm;
    private readonly UpdateService _updates = new();
    private bool _closingForUpdate;
    private ChangePasswordWindow? _changeWindow;
    private readonly WindowSizer _sizer;

    // The XAML loader needs a constructor without arguments.
    public MainWindow() : this(new MainViewModel(AppState.Settings.Options, BuildInfo.DisplayVersion)) { }

    public MainWindow(MainViewModel vm)
    {
        InitializeComponent();
        _sizer = new WindowSizer(this, Root);
        _vm = vm;
        DataContext = vm;
        vm.CopyHandler = text => Clipboard is { } clipboard ? clipboard.SetTextAsync(text) : Task.CompletedTask;
        AppState.CopyGuard ??= new Core.ClipboardGuard(PasswordClipboard.Create(
            () => TryGetPlatformHandle()?.Handle ?? IntPtr.Zero, () => Clipboard));
        vm.InfoRequested += ShowInfo;
        vm.SettingsRequested += ShowSettings;
        vm.ChangePasswordRequested += () => ShowChangePassword();
        vm.UpdateRequested += () => ShowUpdate();
        vm.OptionsChanged += () => AppState.Settings = AppState.Settings with { Options = vm.CurrentOptions() };
        ApplyDesign(AppState.Settings.Design);
        RefreshPause();
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.F1) ShowInfo();
            else if (e.Key == Key.K && e.KeyModifiers == PlatformText.Command) ShowChangePassword();
            else return;
            e.Handled = true;
        };
        Opened += async (_, _) =>
        {
            if (AppState.SmokeTestDir is not null) return;
            UpdateService.CleanUp();
            await SettleDowngradeAsync();
            await CheckForUpdateAsync(quiet: true);
        };
        Closing += (_, _) =>
        {
            _sizer.Save();
            AppState.Save();
            // A password copied in the Change a password window must not outlive the app. On Windows and macOS
            // this finishes before the call returns; elsewhere it is a best effort.
            _ = AppState.CopyGuard?.ClearNowIfPendingAsync();
            // "Install updates automatically": a downloaded update goes in as the app closes.
            if (_closingForUpdate || AppState.Settings.UpdatesPaused || !AppState.Settings.AutoUpdate || _updates.Staged is not { } staged) return;
            if (!Core.UpdateFeed.Allowed(staged, AppState.Settings.IncludeBeta)) return; // betas were switched off since
            // On a Mac the app is copied out of its disk image, which takes a few seconds: the window goes first.
            if (OperatingSystem.IsMacOS()) Hide();
            try { _updates.Apply(relaunch: false); }
            catch (Exception e) { AppState.Log("Update on close failed: " + e.Message); }
        };
    }

    public UpdateService Updates => _updates;

    /// <summary>Resizing, the smallest size and the remembered placement of this window.</summary>
    public WindowSizer Sizer => _sizer;

    public void ApplyDesign(string id)
    {
        var design = DesignInfo.Find(id);
        (Avalonia.Application.Current as App)?.ApplyPalette(design);
        (DesignHost.Content as TwoPaneView)?.Divider.Detach();
        DesignHost.Content = design.CreateView();
        // Every design has its own smallest size and its own remembered size (and, in the Two-pane designs, divider place).
        _sizer.Use(Core.WindowPlacements.MainKey(design.Id), design.Width);
        (DesignHost.Content as TwoPaneView)?.Divider.Attach(_sizer);
        AppState.Settings = AppState.Settings with { Design = design.Id };
    }

    /// <summary>"Also offer beta versions" was changed: a beta that was found or downloaded is dropped.</summary>
    public void ChannelChanged()
    {
        _updates.ApplyChannel(AppState.Settings.IncludeBeta);
        if (_updates.Found is null) _vm.UpdateText = null;
    }

    /// <summary>The version line and the Update button follow the pause that a downgrade sets.</summary>
    public void RefreshPause()
    {
        var paused = AppState.Settings.UpdatesPaused;
        _vm.VersionText = BuildInfo.DisplayVersion + (paused ? " · Updates paused" : "");
        if (paused) _vm.UpdateText = null;
    }

    /// <summary>"Resume updates": the pause ends and the app looks for a newer version again.</summary>
    public void ResumeUpdates()
    {
        AppState.Settings = Core.UpdatePause.Resume(AppState.Settings);
        AppState.Save();
        RefreshPause();
        if (AppState.SmokeTestDir is null) _ = CheckForUpdateAsync(quiet: true);
    }

    /// <summary>The first start after a downgrade: say once that updates are paused, and offer to resume them.</summary>
    private async Task SettleDowngradeAsync()
    {
        var settings = AppState.Settings;
        if (settings.DowngradedFrom is not { } from) return;
        if (!Core.UpdatePause.Happened(settings, BuildInfo.Version))
        {
            // The older version never got installed, so there is nothing to pause.
            AppState.Settings = Core.UpdatePause.Resume(settings);
            AppState.Save();
            RefreshPause();
            return;
        }
        AppState.Settings = Core.UpdatePause.Seen(settings);
        AppState.Save();
        if (await VersionDialogs.AfterDowngrade(BuildInfo.DisplayVersion, from).ShowDialog<bool>(this)) ResumeUpdates();
    }

    /// <summary>
    /// Opens the Update or downgrade window. It lists every newer and every older version and selects the one the
    /// Update button named.
    /// </summary>
    public VersionsWindow ShowUpdate(Window? owner = null)
    {
        var window = new VersionsWindow(this);
        if (_updates.Found is { } found) window.ViewModel.Prefer(found.Version);
        window.ShowDialog(owner ?? this);
        return window;
    }

    /// <summary>
    /// The Update or the Downgrade pipeline has put another version in place and started it: this one closes,
    /// together with the windows that are still open on top of it.
    /// </summary>
    public void CloseForInstall()
    {
        _closingForUpdate = true;
        foreach (var owned in OwnedWindows.ToArray()) owned.Close();
        Close();
    }

    /// <summary>Looks for a newer version. Returns a line for the Settings window.</summary>
    public async Task<string> CheckForUpdateAsync(bool quiet)
    {
        if (AppState.Settings.UpdatesPaused)
        {
            _vm.UpdateText = null;
            return "Updates are paused after a downgrade. Press Resume updates in Settings to look for them again.";
        }
        var check = await _updates.CheckAsync(AppState.Settings.IncludeBeta);
        if (check.Error is not null) return check.Error;
        if (check.Update is null)
        {
            _vm.UpdateText = null;
            return $"You have the latest version ({BuildInfo.VersionText}).";
        }

        _vm.UpdateText = "Update to v" + check.Update.Version;
        if (AppState.Settings.AutoUpdate)
        {
            try { await _updates.DownloadAsync(check.Update); }
            catch (Exception e) { AppState.Log("Background download failed: " + e.Message); }
        }
        return $"Version {check.Update.Version} is available. Use the \"{_vm.UpdateText}\" button at the top right of the main window.";
    }

    /// <summary>Opens the Change a password window, or brings it forward when it is already open.</summary>
    public ChangePasswordWindow ShowChangePassword(IKeyboardTyper? typer = null, Core.ClipboardGuard? clipboard = null)
    {
        if (_changeWindow is { } open)
        {
            open.Activate();
            return open;
        }
        var window = new ChangePasswordWindow(_vm, typer, clipboard);
        window.Closed += (_, _) => _changeWindow = null;
        _changeWindow = window;
        window.Show(this);
        return window;
    }

    private void ShowInfo() => new InfoWindow().ShowDialog(this);

    private void ShowSettings() => new SettingsWindow(this).ShowDialog(this);
}
