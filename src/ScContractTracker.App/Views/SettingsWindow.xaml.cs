using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using ScContractTracker.App.Services;
using ScContractTracker.App.ViewModels;
using ScContractTracker.Core.Settings;
using ScContractTracker.Core.Telemetry;
using ScContractTracker.Telemetry;

namespace ScContractTracker.App.Views;

public partial class SettingsWindow : Window
{
    private readonly AppSettings _settings;

    public SettingsWindow(AppSettings settings,
        IReadOnlyList<(string Code, string Name)> appLanguages,
        IReadOnlyList<LanguageOption> gameLanguages,
        string telemetryStateKey = "Disabled")
    {
        InitializeComponent();
        SourceInitialized += (_, _) => ScContractTracker.App.Services.Native.UseDarkTitleBar(this);
        _settings = settings;

        GamePathBox.Text = settings.GamePath;
        AppLanguageBox.ItemsSource = appLanguages.Select(l => new LanguageOption(l.Code, l.Name)).ToList();
        AppLanguageBox.SelectedValue = settings.AppLanguage;
        GameLanguageBox.ItemsSource = gameLanguages;
        GameLanguageBox.SelectedValue = settings.GameLanguage;
        OcrBox.IsChecked = settings.OcrEnabled;
        OcrSecondsBox.Text = settings.OcrWatchSeconds.ToString(CultureInfo.InvariantCulture);
        ClipboardBox.IsChecked = settings.WatchClipboard;
        ScreenshotsBox.IsChecked = settings.WatchGameScreenshots;
        CaptureBox.SelectedItem = CaptureBox.Items.OfType<ComboBoxItem>()
            .FirstOrDefault(i => string.Equals(i.Tag as string, settings.CaptureMethod, StringComparison.OrdinalIgnoreCase))
            ?? CaptureBox.Items[0];
        UpdatesBox.IsChecked = settings.CheckUpdatesOnStartup;
        PrereleaseBox.IsChecked = settings.IncludePrereleases;

        TelemetryBox.IsChecked = settings.TelemetryEnabled;
        TelemetryPassphraseBox.Password = SecretProtector.Unprotect(settings.TelemetryPassphraseProtected);
        TelemetryAddressBox.Text = $"{settings.TelemetryHost}:{settings.TelemetryPort.ToString(CultureInfo.InvariantCulture)}";
        ShowTelemetryState(telemetryStateKey);
    }

    /// <summary>Stavový indikátor: klíč stavu určuje barvu (styl TelemetryDot) i text.</summary>
    private void ShowTelemetryState(string key)
    {
        TelemetryDot.Tag = key;
        TelemetryStateText.Tag = key;
        TelemetryStateText.Text = Loc.Instance["Telemetry.State." + key];
    }

    /// <summary>„127.0.0.1:2942“ → (host, port); chybějící nebo neplatná část = výchozí hodnota.</summary>
    private (string Host, int Port) ParseTelemetryAddress()
    {
        var text = TelemetryAddressBox.Text.Trim();
        var host = text;
        var port = TelemetryOptions.DefaultPort;
        var colon = text.LastIndexOf(':');
        if (colon >= 0)
        {
            host = text[..colon].Trim();
            if (int.TryParse(text[(colon + 1)..].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var p) && p is > 0 and <= 65535)
                port = p;
        }
        if (host.Length == 0 || Uri.CheckHostName(host) == UriHostNameType.Unknown) host = TelemetryOptions.DefaultHost;
        return (host, port);
    }

    private async void TelemetryTest_Click(object sender, RoutedEventArgs e)
    {
        var (host, port) = ParseTelemetryAddress();
        var passphrase = TelemetryPassphraseBox.Password.Trim();
        if (passphrase.Length == 0)
        {
            ShowTelemetryState("NoPassphrase");
            return;
        }
        TelemetryTestButton.IsEnabled = false;
        ShowTelemetryState("Connecting");
        TelemetryStateText.Text = Loc.Instance["Settings.TelemetryTesting"];
        try
        {
            var result = await GrpcTelemetrySource.TestAsync(new TelemetryOptions(host, port, passphrase), TimeSpan.FromSeconds(6));
            ShowTelemetryState(result switch
            {
                TelemetryConnectionState.Connected => "Connected",
                TelemetryConnectionState.BadPassphrase => "BadPassphrase",
                _ => "Disconnected"
            });
        }
        finally
        {
            TelemetryTestButton.IsEnabled = true;
        }
    }

    private void Browse_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog
        {
            InitialDirectory = Directory.Exists(GamePathBox.Text) ? GamePathBox.Text : null,
            Title = Loc.Instance["Settings.GamePath"]
        };
        if (dlg.ShowDialog(this) == true) GamePathBox.Text = dlg.FolderName;
    }

    private void Default_Click(object sender, RoutedEventArgs e) => GamePathBox.Text = AppSettings.DefaultGamePath;

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var path = GamePathBox.Text.Trim().TrimEnd('\\', '/');
        if (!File.Exists(Path.Combine(path, "Game.log")) &&
            MessageBox.Show(this, Loc.Instance["Settings.PathInvalid"], Title,
                MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            return;

        _settings.GamePath = path;
        if (AppLanguageBox.SelectedValue is string app) _settings.AppLanguage = app;
        if (GameLanguageBox.SelectedValue is string game) _settings.GameLanguage = game;
        _settings.OcrEnabled = OcrBox.IsChecked == true;
        if (int.TryParse(OcrSecondsBox.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var secs))
            _settings.OcrWatchSeconds = Math.Clamp(secs, 5, 300);
        _settings.WatchClipboard = ClipboardBox.IsChecked == true;
        _settings.WatchGameScreenshots = ScreenshotsBox.IsChecked == true;
        if (CaptureBox.SelectedItem is ComboBoxItem { Tag: string method }) _settings.CaptureMethod = method;
        _settings.CheckUpdatesOnStartup = UpdatesBox.IsChecked == true;
        _settings.IncludePrereleases = PrereleaseBox.IsChecked == true;

        _settings.TelemetryEnabled = TelemetryBox.IsChecked == true;
        (_settings.TelemetryHost, _settings.TelemetryPort) = ParseTelemetryAddress();
        _settings.TelemetryPassphraseProtected = SecretProtector.Protect(TelemetryPassphraseBox.Password.Trim());

        DialogResult = true;
    }
}
