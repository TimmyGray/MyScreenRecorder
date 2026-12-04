using Avalonia.Controls;
using Avalonia.Interactivity;

namespace MyScreenRecorder.Linux;

internal partial class ConfirmCancelWindow : Window
{
    public ConfirmCancelWindow()
    {
        InitializeComponent();
        Opened += (_, _) => NoButton.Focus();
    }

    private void Yes_Click(object? sender, RoutedEventArgs e)
    {
        Close(true);
    }

    private void No_Click(object? sender, RoutedEventArgs e)
    {
        Close(false);
    }
}
