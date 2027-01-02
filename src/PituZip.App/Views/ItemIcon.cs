using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;

using FluentAvalonia.UI.Controls;

using PituZip.App.Models;

namespace PituZip.App.Views;

/// <summary>The icon of a file or folder, with a color for each kind. Common archive formats show their name.</summary>
public sealed class ItemIcon : Decorator
{
    /// <summary>Defines the <see cref="Kind"/> property.</summary>
    public static readonly StyledProperty<FileKind> KindProperty = AvaloniaProperty.Register<ItemIcon, FileKind>(nameof(Kind));

    /// <summary>Defines the <see cref="FileName"/> property.</summary>
    public static readonly StyledProperty<string?> FileNameProperty = AvaloniaProperty.Register<ItemIcon, string?>(nameof(FileName));

    /// <summary>Defines the <see cref="Size"/> property.</summary>
    public static readonly StyledProperty<double> SizeProperty = AvaloniaProperty.Register<ItemIcon, double>(nameof(Size), 16);

    // From this size on, the whole name of a format can be read.
    private const double LargeSize = 28;

    private readonly FASymbolIcon _icon = new();
    private Border? _tile;

    static ItemIcon()
    {
        KindProperty.Changed.AddClassHandler<ItemIcon>((icon, _) => icon.Update());
        FileNameProperty.Changed.AddClassHandler<ItemIcon>((icon, _) => icon.Update());
        SizeProperty.Changed.AddClassHandler<ItemIcon>((icon, _) => icon.Update());
    }

    /// <summary>Creates the icon of a file of unknown kind.</summary>
    public ItemIcon()
    {
        Update();
    }

    /// <summary>What the icon is for.</summary>
    public FileKind Kind
    {
        get => GetValue(KindProperty);
        set => SetValue(KindProperty, value);
    }

    /// <summary>Name of the file, which tells the format of an archive. Not needed for other kinds.</summary>
    public string? FileName
    {
        get => GetValue(FileNameProperty);
        set => SetValue(FileNameProperty, value);
    }

    /// <summary>Width and height.</summary>
    public double Size
    {
        get => GetValue(SizeProperty);
        set => SetValue(SizeProperty, value);
    }

    private void Update()
    {
        if (Kind == FileKind.Archive && ArchiveLabel.Of(FileName) is { } label)
        {
            ShowLabel(label);
            return;
        }

        Child = _icon;
        (_icon.Symbol, string brush) = Kind switch
        {
            FileKind.Folder => (FASymbol.FolderFilled, "AccentTextFillColorPrimaryBrush"),
            FileKind.Archive => (FASymbol.ZipFolderFilled, "ArchiveIconBrush"),
            FileKind.Image => (FASymbol.ImageFilled, "ImageIconBrush"),
            FileKind.Audio => (FASymbol.Audio, "AudioIconBrush"),
            FileKind.Video => (FASymbol.Video, "VideoIconBrush"),
            FileKind.Document => (FASymbol.DocumentFilled, "DocumentIconBrush"),
            FileKind.Code => (FASymbol.Code, "CodeIconBrush"),
            FileKind.Font => (FASymbol.Font, "TextFillColorSecondaryBrush"),
            FileKind.Program => (FASymbol.SettingsFilled, "ProgramIconBrush"),
            FileKind.Several => (FASymbol.Copy, "TextFillColorSecondaryBrush"),
            _ => (FASymbol.Document, "TextFillColorSecondaryBrush"),
        };
        _icon.FontSize = Size;
        _icon[!TextElement.ForegroundProperty] = new DynamicResourceExtension(brush);
    }

    private void ShowLabel(ArchiveLabel label)
    {
        _tile ??= CreateTile();
        bool isLarge = Size >= LargeSize;
        var text = (TextBlock)_tile.Child!;
        text.Text = isLarge ? label.Text : label.ShortText;
        text.FontSize = Size * (isLarge ? 0.36 : 0.62);
        _tile.Width = _tile.Height = Size;
        _tile.CornerRadius = new CornerRadius(Size * 0.2);
        _tile[!Border.BackgroundProperty] = new DynamicResourceExtension(label.Brush);
        Child = _tile;
    }

    private static Border CreateTile()
    {
        var text = new TextBlock
        {
            FontWeight = FontWeight.Bold,
            Foreground = Brushes.White,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };

        // The name of the file says the same.
        AutomationProperties.SetAccessibilityView(text, AccessibilityView.Raw);
        return new Border { Child = text };
    }
}