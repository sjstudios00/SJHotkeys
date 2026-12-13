using System.Windows;
using System.Windows.Input;

namespace SJHotkeys.Dialogs;

public partial class ComingSoonDialog : Window
{
    public ComingSoonDialog()
    {
        InitializeComponent();
    }

    private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed) DragMove();
    }
}
