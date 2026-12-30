using Avalonia;
using Avalonia.Controls;

namespace SevenZip.App.Views;

/// <summary>A line of the settings: a name, an explanation and a control.</summary>
public sealed class SettingRow : ContentControl
{
    /// <summary>Defines <see cref="Header"/>.</summary>
    public static readonly StyledProperty<string?> HeaderProperty = AvaloniaProperty.Register<SettingRow, string?>(nameof(Header));

    /// <summary>Defines <see cref="Description"/>.</summary>
    public static readonly StyledProperty<string?> DescriptionProperty = AvaloniaProperty.Register<SettingRow, string?>(nameof(Description));

    /// <summary>Name of the setting.</summary>
    public string? Header
    {
        get => GetValue(HeaderProperty);
        set => SetValue(HeaderProperty, value);
    }

    /// <summary>Explanation below the name, or null for none.</summary>
    public string? Description
    {
        get => GetValue(DescriptionProperty);
        set => SetValue(DescriptionProperty, value);
    }

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if ((change.Property == HeaderProperty || change.Property == ContentProperty) && Content is Control control && Header is not null)
        {
            // Screen readers would otherwise only say what kind of control it is.
            Avalonia.Automation.AutomationProperties.SetName(control, Header);
        }
    }
}