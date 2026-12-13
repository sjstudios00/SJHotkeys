using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Reflection;
using Microsoft.Win32;
using MessageBox = System.Windows.MessageBox;
using SJHotkeys.Models;
using SJHotkeys.Services;

namespace SJHotkeys.Dialogs;

public partial class SettingsDialog : Window
{
    private readonly AppSettings _settings;
    private readonly Action _save;
    private readonly Func<IReadOnlyList<HotkeyEntry>> _getHotkeys;
    private readonly Func<List<HotkeyEntry>, string?> _importHotkeys;
    private readonly Func<bool, Task> _syncManagedNow;
    private readonly Action _managedSettingsChanged;
    private readonly Action? _onLicenseActivated;
    private readonly StartupService _startup = new();
    private readonly UpdateService _updates = new();
    private readonly LicenseService _licenseService = new();
    private bool _licenseBusy;
    private bool _initializing = true;

    public SettingsDialog(AppSettings settings, Action save, Func<IReadOnlyList<HotkeyEntry>> getHotkeys, Func<List<HotkeyEntry>, string?> importHotkeys, Func<bool, Task> syncManagedNow, Action managedSettingsChanged, Action? onLicenseActivated = null)
    {
        InitializeComponent();
        _settings = settings;
        _save = save;
        _getHotkeys = getHotkeys;
        _importHotkeys = importHotkeys;
        _syncManagedNow = syncManagedNow;
        _managedSettingsChanged = managedSettingsChanged;
        _onLicenseActivated = onLicenseActivated;
        var version = typeof(SettingsDialog).Assembly.GetName().Version;
        VersionText.Text = $"Version {version?.Major ?? 1}.{version?.Minor ?? 0}.{version?.Build ?? 0}";
        try { settings.StartWithWindows = _startup.IsEnabled(); } catch { }
        StartWithWindowsBox.IsChecked = settings.StartWithWindows;
        MinimizeToTrayBox.IsChecked = settings.MinimizeToTray;
        LaunchMinimizedBox.IsChecked = settings.LaunchMinimized;

        ManagedSyncEnabledBox.IsChecked = settings.ManagedSyncEnabled;
        ManagedSourceBox.Text = settings.ManagedProfileSource ?? "";
        SelectManagedInterval(settings.ManagedSyncIntervalMinutes);
        UpdateManagedStatusText();
        UpdateManagedUiState();
        UpdateLicenseUi();
        _initializing = false;
    }

    private void SelectManagedInterval(int minutes)
    {
        foreach (var item in ManagedIntervalBox.Items.OfType<System.Windows.Controls.ComboBoxItem>())
        {
            if (int.TryParse(item.Tag?.ToString(), out var value) && value == minutes)
            {
                ManagedIntervalBox.SelectedItem = item;
                return;
            }
        }
        ManagedIntervalBox.SelectedIndex = 1; // 5 min default
    }

    private int GetSelectedManagedInterval()
    {
        if (ManagedIntervalBox.SelectedItem is System.Windows.Controls.ComboBoxItem item && int.TryParse(item.Tag?.ToString(), out var value))
            return Math.Clamp(value, 1, 1440);
        return 5;
    }

    private void UpdateManagedStatusText()
    {
        if (!_settings.ManagedSyncEnabled || string.IsNullOrWhiteSpace(_settings.ManagedProfileSource))
        {
            ManagedStatusText.Text = "Managed sync is off. This PC uses local hotkeys.";
            return;
        }

        var last = _settings.LastManagedSyncUtc is { } ts ? ts.ToLocalTime().ToString("g") : "never";
        var status = string.IsNullOrWhiteSpace(_settings.LastManagedSyncStatus) ? "No sync yet." : _settings.LastManagedSyncStatus;
        ManagedStatusText.Text = $"Last sync: {last}\n{status}";
    }

    private void UpdateManagedUiState()
    {
        var managed = ManagedSyncEnabledBox.IsChecked == true;
        ManagedSourceBox.IsEnabled = managed;
        ManagedIntervalBox.IsEnabled = managed;
        SyncNowButton.IsEnabled = managed;
        ImportProfileButton.IsEnabled = !managed;
        ImportProfileButton.ToolTip = managed ? "Disable managed sync to import a local profile." : null;
    }

    private void ExportProfile_Click(object sender, RoutedEventArgs e)
    {
        var picker = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Export hotkey profile",
            Filter = "SJ Hotkeys profile (*.sjhotkeys)|*.sjhotkeys|JSON file (*.json)|*.json",
            DefaultExt = ".sjhotkeys",
            AddExtension = true,
            FileName = "SJ-Hotkeys-Profile"
        };
        if (picker.ShowDialog(this) != true) return;
        try
        {
            HotkeyProfileService.Export(picker.FileName, _getHotkeys());
            MessageBox.Show(this, $"Exported {_getHotkeys().Count} hotkeys to the profile file.", "Profile exported", MessageBoxButton.OK, MessageBoxImage.Information);
            ErrorText.Visibility = Visibility.Collapsed;
        }
        catch (Exception ex)
        {
            ErrorText.Text = $"Could not export the profile: {ex.Message}";
            ErrorText.Visibility = Visibility.Visible;
        }
    }

    private void ImportProfile_Click(object sender, RoutedEventArgs e)
    {
        if (_settings.ManagedSyncEnabled)
        {
            MessageBox.Show(this, "This PC is using a managed profile. Disable managed sync before importing a local profile.", "Managed hotkeys", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var picker = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Import hotkey profile",
            Filter = "SJ Hotkeys profile (*.sjhotkeys;*.json)|*.sjhotkeys;*.json|All files (*.*)|*.*",
            CheckFileExists = true
        };
        if (picker.ShowDialog(this) != true) return;

        if (MessageBox.Show(this, "Importing a profile replaces all hotkeys currently in SJ Hotkeys. Continue?", "Replace current hotkeys?", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            return;

        try
        {
            var imported = HotkeyProfileService.Import(picker.FileName);
            var error = _importHotkeys(imported);
            if (error is not null)
            {
                ErrorText.Text = error;
                ErrorText.Visibility = Visibility.Visible;
                return;
            }

            var missingPrograms = imported.Count(entry => !File.Exists(entry.ProgramPath));
            var message = $"Imported {imported.Count} hotkeys successfully.";
            if (missingPrograms > 0)
                message += $"\n\n{missingPrograms} program path(s) are not available on this PC. Their shortcuts are saved but cannot start until the files are available.";
            MessageBox.Show(this, message, "Profile imported", MessageBoxButton.OK, MessageBoxImage.Information);
            ErrorText.Visibility = Visibility.Collapsed;
        }
        catch (Exception ex)
        {
            ErrorText.Text = $"Could not import the profile: {ex.Message}";
            ErrorText.Visibility = Visibility.Visible;
        }
    }

    private void Setting_Changed(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;
        try
        {
            var start = StartWithWindowsBox.IsChecked == true;
            _startup.SetEnabled(start);
            _settings.StartWithWindows = start;
            _settings.MinimizeToTray = MinimizeToTrayBox.IsChecked == true;
            _settings.LaunchMinimized = LaunchMinimizedBox.IsChecked == true;
            ErrorText.Visibility = Visibility.Collapsed;
            _save();
        }
        catch (Exception ex)
        {
            _settings.StartWithWindows = !StartWithWindowsBox.IsChecked.GetValueOrDefault();
            StartWithWindowsBox.IsChecked = _settings.StartWithWindows;
            ErrorText.Text = $"Could not update startup setting: {ex.Message}";
            ErrorText.Visibility = Visibility.Visible;
        }
    }

    private void ManagedInterval_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (_initializing) return;
        ManagedSetting_Changed(sender, e);
    }

    private void ManagedSetting_Changed(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;

        var enabled = ManagedSyncEnabledBox.IsChecked == true;
        var source = ManagedSourceBox.Text?.Trim();
        if (enabled && !ManagedProfileSyncService.IsSupportedSource(source))
        {
            ErrorText.Text = "Enter a valid HTTPS URL or file/UNC path for the managed profile source.";
            ErrorText.Visibility = Visibility.Visible;
            UpdateManagedUiState();
            return;
        }

        _settings.ManagedSyncEnabled = enabled;
        _settings.ManagedProfileSource = string.IsNullOrWhiteSpace(source) ? null : source;
        _settings.ManagedSyncIntervalMinutes = GetSelectedManagedInterval();
        if (!enabled)
            _settings.LastManagedSyncStatus = "Managed sync is off.";

        ErrorText.Visibility = Visibility.Collapsed;
        _save();
        UpdateManagedUiState();
        UpdateManagedStatusText();
        _managedSettingsChanged();
    }

    private async void SyncNow_Click(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;
        ManagedSetting_Changed(sender, e);
        if (ErrorText.Visibility == Visibility.Visible) return;
        if (!_settings.ManagedSyncEnabled)
        {
            MessageBox.Show(this, "Enable managed sync and set a source first.", "Managed sync", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        SyncNowButton.IsEnabled = false;
        try
        {
            await _syncManagedNow(true);
            UpdateManagedStatusText();
        }
        finally
        {
            UpdateManagedUiState();
        }
    }

    private void RemoveAds_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new LicenseDialog(_settings, _save, () =>
        {
            UpdateLicenseUi();
            _onLicenseActivated?.Invoke();
        }) { Owner = this };
        dialog.ShowDialog();
        UpdateLicenseUi();
    }

    private async void DeactivateLicense_Click(object sender, RoutedEventArgs e)
    {
        if (_licenseBusy || !_settings.IsAdFree) return;
        var confirm = MessageBox.Show(this,
            "Deactivate the license on this PC? The server slot will be freed and ads will be shown again.",
            "Deactivate license",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);
        if (confirm != MessageBoxResult.Yes) return;

        _licenseBusy = true;
        DeactivateLicenseButton.IsEnabled = false;
        ErrorText.Visibility = Visibility.Collapsed;
        try
        {
            var result = await _licenseService.DeactivateAsync(_settings, _save);
            UpdateLicenseUi();
            _onLicenseActivated?.Invoke();
            // Keep a clear status after the UI refresh.
            LicenseStatusText.Text = result.Success
                ? "License deactivated on this PC. Ads are enabled again."
                : result.Message;
            LicenseStatusText.Visibility = Visibility.Visible;
        }
        catch (Exception ex)
        {
            ErrorText.Text = $"Could not deactivate license: {ex.Message}";
            ErrorText.Visibility = Visibility.Visible;
            UpdateLicenseUi();
        }
        finally
        {
            _licenseBusy = false;
            if (DeactivateLicenseButton.IsVisible) DeactivateLicenseButton.IsEnabled = true;
        }
    }

    private void UpdateLicenseUi()
    {
        if (_settings.IsAdFree && !string.IsNullOrWhiteSpace(_settings.LicenseKey))
        {
            LicenseTitleText.Text = "Pro Active (Ad-Free)";
            LicenseStatusText.Text = $"License key: {MaskKey(_settings.LicenseKey)}";
            LicenseStatusText.Visibility = Visibility.Visible;
            RemoveAdsButton.Visibility = Visibility.Collapsed;
            DeactivateLicenseButton.Visibility = Visibility.Visible;
            DeactivateLicenseButton.IsEnabled = !_licenseBusy;
            return;
        }

        LicenseTitleText.Text = "Free Version (Ads enabled)";
        LicenseStatusText.Text = "Ads are shown in the app. Activate a license to remove them permanently.";
        LicenseStatusText.Visibility = Visibility.Visible;
        RemoveAdsButton.Content = "Remove Ads (€4.49)";
        RemoveAdsButton.Visibility = Visibility.Visible;
        RemoveAdsButton.IsEnabled = true;
        DeactivateLicenseButton.Visibility = Visibility.Collapsed;
    }

    private static string MaskKey(string key)
    {
        var trimmed = (key ?? "").Trim();
        if (trimmed.Length <= 8) return "****";
        return trimmed[..4] + new string('*', Math.Max(4, trimmed.Length - 8)) + trimmed[^4..];
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed) DragMove();
    }

    private void Support_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new ComingSoonDialog { Owner = this };
        dialog.ShowDialog();
    }


    private async void CheckForUpdates_Click(object sender, RoutedEventArgs e)
    {
        var button = (System.Windows.Controls.Button)sender;
        button.IsEnabled = false;
        ErrorText.Visibility = Visibility.Collapsed;
        UpdateStatusText.Text = "Checking for updates.";
        UpdateStatusText.Visibility = Visibility.Visible;
        try
        {
            var update = await _updates.CheckAsync();
            if (update is null)
            {
                var current = Assembly.GetEntryAssembly()?.GetName().Version;
                UpdateStatusText.Text = _updates.LatestReleaseExists
                    ? $"You're up to date ({current?.Major}.{current?.Minor}.{current?.Build})."
                    : "No public release is available yet.";
                return;
            }
            var result = MessageBox.Show(this, $"SJ Hotkeys {update.Value.Tag} is available. Download and install it now?\n\nThe update will be verified before installation.", "Update available", MessageBoxButton.YesNo, MessageBoxImage.Information);
            if (result != MessageBoxResult.Yes)
            {
                UpdateStatusText.Text = $"Version {update.Value.Tag} is available.";
                return;
            }
            UpdateStatusText.Text = "Downloading and verifying update.";
            var downloaded = await _updates.DownloadAndVerifyAsync(update.Value.AssetUrl, update.Value.AssetName);
            UpdateService.StartInstaller(downloaded);
        }
        catch (System.Net.Http.HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            UpdateStatusText.Text = "No public release is available yet.";
            UpdateStatusText.Visibility = Visibility.Visible;
        }
        catch (Exception ex)
        {
            ErrorText.Text = $"Update check failed: {ex.Message}";
            ErrorText.Visibility = Visibility.Visible;
            UpdateStatusText.Visibility = Visibility.Collapsed;
        }
        finally { button.IsEnabled = true; }
    }
}
