using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using PasswordGenerator.App.Services;
using PasswordGenerator.Core;

namespace PasswordGenerator.App.Views;

public partial class SettingsWindow : Window
{
    private readonly MainWindow? _main;

    public SettingsWindow() : this(null) { }

    public SettingsWindow(MainWindow? main)
    {
        InitializeComponent();
        _main = main;
        VersionLine.Text = $"Password Generator {BuildInfo.DisplayVersion} · {BuildInfo.Channel} · {BuildInfo.InstallKind}";

        foreach (var design in DesignInfo.All)
        {
            var radio = new RadioButton
            {
                GroupName = "design",
                Content = new TextBlock { Text = design.Name + " — " + design.Description, TextWrapping = Avalonia.Media.TextWrapping.Wrap },
                IsChecked = design.Id == AppState.Settings.Design,
            };
            radio.IsCheckedChanged += (_, _) =>
            {
                if (radio.IsChecked == true && AppState.Settings.Design != design.Id) _main?.ApplyDesign(design.Id);
            };
            DesignList.Children.Add(radio);
        }

        foreach (var seconds in ClipboardClear.Choices)
        {
            var radio = new RadioButton
            {
                GroupName = "clipboard",
                Content = new TextBlock { Text = ClipboardClear.Label(seconds) },
                IsChecked = seconds == AppState.Settings.ClipboardClearSeconds,
            };
            AutomationProperties.SetName(radio, "Clear the clipboard: " + ClipboardClear.Label(seconds));
            radio.IsCheckedChanged += (_, _) =>
            {
                if (radio.IsChecked == true) AppState.Settings = AppState.Settings with { ClipboardClearSeconds = seconds };
            };
            ClearList.Children.Add(radio);
        }

        AutoUpdate.IsChecked = AppState.Settings.AutoUpdate;
        IncludeBeta.IsChecked = AppState.Settings.IncludeBeta;
        AutoUpdate.IsCheckedChanged += (_, _) =>
        {
            // While updates are paused the box is only a picture of the pause; it changes nothing.
            if (!AppState.Settings.UpdatesPaused) AppState.Settings = AppState.Settings with { AutoUpdate = AutoUpdate.IsChecked == true };
        };
        IncludeBeta.IsCheckedChanged += (_, _) =>
        {
            AppState.Settings = AppState.Settings with { IncludeBeta = IncludeBeta.IsChecked == true };
            _main?.ChannelChanged();
        };
        Closing += (_, _) => AppState.Save();
        RefreshPause();
    }

    /// <summary>After a downgrade: the "updates are paused" line with Resume updates, and automatic install switched off.</summary>
    public void RefreshPause()
    {
        var paused = AppState.Settings.UpdatesPaused;
        PausedRow.IsVisible = paused;
        AutoUpdate.IsEnabled = !paused;
        AutoUpdate.IsChecked = AppState.Settings.AutoUpdate;
    }

    private void OnUpdate(object? sender, RoutedEventArgs e) => _main?.ShowUpdate(this);

    private void OnResume(object? sender, RoutedEventArgs e)
    {
        _main?.ResumeUpdates();
        RefreshPause();
    }

    private void OnInfo(object? sender, RoutedEventArgs e) => new InfoWindow().ShowDialog(this);

    private void OnClose(object? sender, RoutedEventArgs e) => Close();
}
