using Avalonia;
using Avalonia.Controls;

namespace Mercury.Editor.Controls;

public class IconButton : Button {

    public static readonly StyledProperty<string?> IconProperty =
        AvaloniaProperty.Register<IconButton, string?>(nameof(Icon));

    public string? Icon {
        get => GetValue(IconProperty);
        set => SetValue(IconProperty, value);
    }
    
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change) {
        base.OnPropertyChanged(change);
        if (change.Property == IconProperty) {
            Content = Icon;
        }
    }
}