using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Controls.Shapes;

namespace MyScreenRecorder.Linux;

internal sealed class Meter : Border
{
    private const int Steps = 16;
    private readonly ScaleTransform _scale = new(0, 1);

    public Meter()
    {
        BorderBrush = (IBrush)Application.Current!.Resources["FgBrush"]!;
        BorderThickness = new Thickness(2);
        Height = 14;
        Child = new Rectangle
        {
            Fill = (IBrush)Application.Current.Resources["GreenBrush"]!,
            RenderTransform = _scale,
            RenderTransformOrigin = new RelativePoint(0, 0.5, RelativeUnit.Relative),
        };
    }

    internal void SetLevel(double level)
    {
        var clamped = Math.Clamp(level, 0, 1);
        _scale.ScaleX = Math.Ceiling(clamped * Steps) / Steps;
    }
}
