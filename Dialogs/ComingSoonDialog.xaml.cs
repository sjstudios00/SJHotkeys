using System.Windows;
using System.Windows.Input;

namespace SJHotkeys.Dialogs;

public partial class ComingSoonDialog : Window
{
    public ComingSoonDialog(string? title = null, string? message = null, string? subtitle = null)
    {
        InitializeComponent();
        if (!string.IsNullOrWhiteSpace(title)) TitleText.Text = title;
        if (!string.IsNullOrWhiteSpace(subtitle)) SubtitleText.Text = subtitle;
        if (!string.IsNullOrWhiteSpace(message)) MessageText.Text = message;
    }

    private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed) DragMove();
    }
}
