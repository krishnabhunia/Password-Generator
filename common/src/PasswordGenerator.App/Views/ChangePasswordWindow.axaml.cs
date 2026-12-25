using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Input;
using Avalonia.Input.Platform;
using PasswordGenerator.App.Services;
using PasswordGenerator.App.ViewModels;
using PasswordGenerator.Core;

namespace PasswordGenerator.App.Views;

public partial class ChangePasswordWindow : Window
{
    /// <summary>The window's smallest (and first) width.</summary>
    public const double SmallestWidth = 980;

    /// <summary>The smallest widths of the two panes; with the 6-pixel divider they make the smallest window.</summary>
    public const double MinPasswordsWidth = 480;
    public const double MinTypingWidth = 494;
    public const double DividerWidth = 6;

    /// <summary>The passwords pane's share when the divider is where it starts.</summary>
    public static double DefaultSplit => MinPasswordsWidth / (MinPasswordsWidth + MinTypingWidth);

    private readonly ChangePasswordViewModel _vm;
    private readonly WindowSizer _sizer;

    // The XAML loader needs a constructor without arguments.
    public ChangePasswordWindow() : this(new MainViewModel(AppState.Settings.Options, BuildInfo.DisplayVersion)) { }

    public ChangePasswordWindow(MainViewModel main, IKeyboardTyper? typer = null, ClipboardGuard? clipboard = null)
    {
        InitializeComponent();
        _sizer = new WindowSizer(this, Root);
        _sizer.Use(WindowPlacements.ChangeKey, SmallestWidth);
        Divider = new PaneDivider(Panes, DividerSplitter, MinPasswordsWidth, MinTypingWidth);
        Divider.Attach(_sizer);
        Closing += (_, _) =>
        {
            _sizer.Save();
            AppState.Save();
        };
        clipboard ??= AppState.CopyGuard ?? new ClipboardGuard(PasswordClipboard.Create(
            () => TryGetPlatformHandle()?.Handle ?? IntPtr.Zero, () => Clipboard));
        _vm = new ChangePasswordViewModel(main, AppState.CurrentPasswordStore(), typer ?? KeyboardTyper.Create(),
            AppState.Settings.TypingOrder, AppState.Settings.Delays(), clipboard);
        DataContext = _vm;
        _vm.ClipboardReader = async () => Clipboard is { } reader ? await reader.TryGetTextAsync() : null;
        _vm.ClearSeconds = () => AppState.Settings.ClipboardClearSeconds;
        // Ctrl+Shift+C (Shift+Command+C on a Mac) copies the new password, also while the current password box has the focus.
        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key != Key.C || e.KeyModifiers != (PlatformText.Command | KeyModifiers.Shift)) return;
            _vm.CopyNewCommand.Execute(null);
            e.Handled = true;
        }, RoutingStrategies.Tunnel);
        _vm.OrderChanged += order =>
        {
            AppState.Settings = AppState.Settings with { TypingOrder = order };
            AppState.Save();
        };
        // Coming back from the website or app: that is now "the window used last".
        Activated += (_, _) => _vm.RefreshTarget();
        _vm.DelaysChanged += delays =>
        {
            AppState.Settings = AppState.Settings with { CharDelayMs = delays.CharMs, TabDelayMs = delays.KeyMs };
            AppState.Save();
        };
        Closed += (_, _) => _vm.Detach();
        KeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            Close();
            e.Handled = true;
        };
    }

    public ChangePasswordViewModel ViewModel => _vm;

    /// <summary>Resizing, the smallest size and the remembered placement of this window.</summary>
    public WindowSizer Sizer => _sizer;

    /// <summary>The draggable divider between the panes.</summary>
    public PaneDivider Divider { get; }

    /// <summary>The passwords pane's share of the two panes now.</summary>
    public double CurrentSplit => Divider.CurrentSplit;

    /// <summary>Puts the divider back where it starts (double-click on it).</summary>
    public void ResetSplit() => Divider.Reset();
}
