using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Styling;
using PasswordGenerator.App.Services;
using PasswordGenerator.App.ViewModels;
using PasswordGenerator.App.Views;

namespace PasswordGenerator.App;

public partial class App : Application
{
    private static readonly Uri BaseUri = new("avares://PasswordGenerator/");

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
        if (OperatingSystem.IsMacOS()) SetUpMacMenu();
    }

    /// <summary>
    /// macOS shows the app's own menu next to the Apple menu. Without this it would offer "About Avalonia";
    /// with it, it opens the Info and Settings windows (macOS adds Hide and Quit itself).
    /// </summary>
    private void SetUpMacMenu()
    {
        Name = "Password Generator";
        var about = new NativeMenuItem("About Password Generator");
        about.Click += (_, _) => MainViewModel()?.InfoCommand.Execute(null);
        var settings = new NativeMenuItem("Settings…") { Gesture = new KeyGesture(Key.OemComma, KeyModifiers.Meta) };
        settings.Click += (_, _) => MainViewModel()?.SettingsCommand.Execute(null);
        NativeMenu.SetMenu(this, new NativeMenu { Items = { about, new NativeMenuItemSeparator(), settings } });
    }

    private MainViewModel? MainViewModel() =>
        (ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow?.DataContext as MainViewModel;

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            AppState.Load();
            // The self-test saves pictures of the window, so it shows fixed sample passwords, never real ones.
            var vm = new MainViewModel(AppState.Settings.Options, BuildInfo.DisplayVersion,
                AppState.SmokeTestDir is null ? null : new SampleRandomSource());
            var window = new MainWindow(vm);
            desktop.MainWindow = window;
            if (AppState.SmokeTestDir is { } dir)
                window.Opened += async (_, _) => desktop.Shutdown(await SmokeTest.RunAsync(window, vm, dir));
        }
        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>Switches the colours (and light or dark controls) to those of a design.</summary>
    public void ApplyPalette(DesignInfo design)
    {
        var palette = new ResourceInclude(BaseUri) { Source = new Uri($"/Palettes/{design.Palette}.axaml", UriKind.Relative) };
        if (Resources.MergedDictionaries.Count > 0) Resources.MergedDictionaries[0] = palette;
        else Resources.MergedDictionaries.Add(palette);
        RequestedThemeVariant = design.Dark ? ThemeVariant.Dark : ThemeVariant.Light;
    }
}
