using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using SJHotkeys.Models;
using SJHotkeys.Services;

namespace SJHotkeys.Dialogs;

public partial class LicenseDialog : Window
{
    private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed) DragMove();
    }

    // Replace with the real checkout URL.
    private const string CheckoutUrl = "https://sjstudios00.gumroad.com/l/sjhotkeys";

    private readonly AppSettings _settings;
    private readonly Action _save;
    private readonly Action? _onActivated;
    private readonly LicenseService _licenseService = new();
    private bool _busy;

    public LicenseDialog(AppSettings settings, Action save, Action? onActivated = null)
    {
        InitializeComponent();
        _settings = settings;
        _save = save;
        _onActivated = onActivated;
        UpdateUi();
    }

    private void UpdateUi()
    {
        if (_settings.IsAdFree && !string.IsNullOrWhiteSpace(_settings.LicenseKey))
        {
            LicenseKeyBox.Text = MaskKey(_settings.LicenseKey);
            LicenseKeyBox.IsEnabled = false;
            ActivateButton.Visibility = Visibility.Collapsed;
            BuyButton.IsEnabled = false;
            DeactivateButton.Visibility = Visibility.Visible;
            StatusText.Text = "License active. Ads are hidden.";
        }
        else
        {
            LicenseKeyBox.IsEnabled = true;
            LicenseKeyBox.Text = _settings.LicenseKey ?? string.Empty;
            ActivateButton.Visibility = Visibility.Visible;
            ActivateButton.IsEnabled = true;
            BuyButton.IsEnabled = true;
            DeactivateButton.Visibility = Visibility.Collapsed;
            StatusText.Text = string.Empty;
        }
    }

    private static string MaskKey(string key)
    {
        var trimmed = (key ?? "").Trim();
        if (trimmed.Length <= 8) return "****";
        return trimmed[..4] + new string('*', Math.Max(4, trimmed.Length - 8)) + trimmed[^4..];
    }

    private void Buy_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo(CheckoutUrl) { UseShellExecute = true });
            StatusText.Text = "Checkout opened in your browser.";
            ErrorText.Visibility = Visibility.Collapsed;
        }
        catch (Exception ex)
        {
            ErrorText.Text = $"Could not open the browser: {ex.Message}";
            ErrorText.Visibility = Visibility.Visible;
        }
    }

    private async void Activate_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        ErrorText.Visibility = Visibility.Collapsed;
        var code = LicenseKeyBox.Text?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(code))
        {
            ErrorText.Text = "Please enter a license key.";
            ErrorText.Visibility = Visibility.Visible;
            return;
        }

        _busy = true;
        ActivateButton.IsEnabled = false;
        StatusText.Text = "Checking license...";
        try
        {
            var result = await _licenseService.ActivateAsync(code, _settings, _save);
            if (!result.Success)
            {
                ErrorText.Text = result.Message;
                ErrorText.Visibility = Visibility.Visible;
                StatusText.Text = string.Empty;
                ActivateButton.IsEnabled = true;
                return;
            }

            StatusText.Text = result.Message;
            ErrorText.Visibility = Visibility.Collapsed;
            UpdateUi();
            _onActivated?.Invoke();
        }
        catch (Exception ex)
        {
            ErrorText.Text = $"Activation failed: {ex.Message}";
            ErrorText.Visibility = Visibility.Visible;
            ActivateButton.IsEnabled = true;
        }
        finally
        {
            _busy = false;
        }
    }

    private async void Deactivate_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        var confirm = System.Windows.MessageBox.Show(this,
            "Deactivate the license on this PC? The server slot will be freed and ads will be shown again.",
            "Deactivate license",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);
        if (confirm != MessageBoxResult.Yes) return;

        _busy = true;
        DeactivateButton.IsEnabled = false;
        ErrorText.Visibility = Visibility.Collapsed;
        StatusText.Text = "Deactivating license...";
        try
        {
            var result = await _licenseService.DeactivateAsync(_settings, _save);
            StatusText.Text = result.Message;
            UpdateUi();
            _onActivated?.Invoke();
        }
        catch (Exception ex)
        {
            ErrorText.Text = $"Could not deactivate license: {ex.Message}";
            ErrorText.Visibility = Visibility.Visible;
        }
        finally
        {
            _busy = false;
            DeactivateButton.IsEnabled = true;
        }
    }
}
