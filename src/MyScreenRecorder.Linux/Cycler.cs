using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;

namespace MyScreenRecorder.Linux;

internal sealed class Cycler : Grid
{
    private readonly Button _previous = new() { Content = "<", Width = 28 };
    private readonly Button _next = new() { Content = ">", Width = 28 };
    private readonly TextBlock _text = new()
    {
        Margin = new Thickness(8, 0, 8, 0),
        VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
        TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis,
    };
    private IReadOnlyList<string> _items = Array.Empty<string>();
    private int _index;

    public Cycler()
    {
        ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        ColumnDefinitions.Add(new ColumnDefinition(new GridLength(1, GridUnitType.Star)));
        ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        SetColumn(_previous, 0);
        SetColumn(_text, 1);
        SetColumn(_next, 2);
        Children.Add(_previous);
        Children.Add(_text);
        Children.Add(_next);
        _previous.Click += (_, _) => Step(-1);
        _next.Click += (_, _) => Step(1);
    }

    internal event Action? Changed;

    internal int Index => _index;

    internal void SetItems(IReadOnlyList<string> items, int index)
    {
        _items = items;
        _index = items.Count == 0 ? 0 : Math.Clamp(index, 0, items.Count - 1);
        var text = items.Count == 0 ? string.Empty : items[_index];
        _text.Text = text;
        ToolTip.SetTip(_text, text);
    }

    private void Step(int delta)
    {
        if (_items.Count < 2) return;
        _index = (_index + delta + _items.Count) % _items.Count;
        SetItems(_items, _index);
        Changed?.Invoke();
    }
}
