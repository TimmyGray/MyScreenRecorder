using Avalonia.Controls;
using Avalonia.Interactivity;

namespace MyScreenRecorder.Linux;

internal partial class CrashWindow : Window
{
    public CrashWindow(string text)
    {
        InitializeComponent();
        ErrorText.Text = text;
    }

    private void Ok_Click(object? sender, RoutedEventArgs e)
    {
        Close();
    }
}
