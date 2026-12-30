using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Markup.Xaml.MarkupExtensions;

using FluentAvalonia.UI.Controls;

using SevenZip.App.Models;

namespace SevenZip.App.Views;

/// <summary>The icon of a file or folder, with a color for each kind.</summary>
public sealed class ItemIcon : Decorator
{
    /// <summary>Defines the <see cref="Kind"/> property.</summary>
    public static readonly StyledProperty<FileKind> KindProperty = AvaloniaProperty.Register<ItemIcon, FileKind>(nameof(Kind));

    /// <summary>Defines the <see cref="Size"/> property.</summary>
    public static readonly StyledProperty<double> SizeProperty = AvaloniaProperty.Register<ItemIcon, double>(nameof(Size), 16);

    private readonly FASymbolIcon _icon = new();

    static ItemIcon()
    {
        KindProperty.Changed.AddClassHandler<ItemIcon>((icon, _) => icon.Update());
        SizeProperty.Changed.AddClassHandler<ItemIcon>((icon, _) => icon.Update());
    }

    /// <summary>Creates the icon of a file of unknown kind.</summary>
    public ItemIcon()
    {
        Child = _icon;
        Update();
    }

    /// <summary>What the icon is for.</summary>
    public FileKind Kind
    {
        get => GetValue(KindProperty);
        set => SetValue(KindProperty, value);
    }

    /// <summary>Width and height.</summary>
    public double Size
    {
        get => GetValue(SizeProperty);
        set => SetValue(SizeProperty, value);
    }

    private void Update()
    {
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
}