using System.ComponentModel;
using System.Globalization;

using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml.MarkupExtensions;

using SevenZip.App.Models;

namespace SevenZip.App.Views;

/// <summary>Shows a <see cref="SizeAnalysis"/> as charts and tables.</summary>
public sealed partial class AnalysisDialog : Window
{
    /// <summary>Creates an empty dialog for the previewer.</summary>
    public AnalysisDialog() : this(new SizeAnalysis(string.Empty, false, 0, null, [], [])) { }

    /// <summary>Creates the dialog.</summary>
    public AnalysisDialog(SizeAnalysis analysis)
    {
        InitializeComponent();
        DataContext = new AnalysisView(analysis);

        // The order they come in. This also shows the arrow, and the first click turns it around. The grids need their headers for it.
        Opened += (_, _) =>
        {
            TypeTable.Columns.Single(c => c.SortMemberPath == nameof(TypeRow.Size)).Sort(ListSortDirection.Descending);
            LargestTable.Columns.Single(c => c.SortMemberPath == nameof(FileRow.Size)).Sort(ListSortDirection.Descending);
        };
    }

    private void OnClose(object? sender, RoutedEventArgs e) => Close();
}

/// <summary>A line below a chart.</summary>
public sealed record LegendRow(string Name, string Value, string Share, string BrushKey);

/// <summary>A line of the table of types. The numbers are for sorting, the texts for showing.</summary>
public sealed record TypeRow(string Name, int Files, long Size, long? Packed, double? Rate)
{
    /// <summary>Number of files.</summary>
    public string FilesText => Files.ToString("N0", CultureInfo.CurrentCulture);

    /// <summary>Total size.</summary>
    public string SizeText => ArchiveNode.FormatSize(Size);

    /// <summary>Compressed size, or a dash if it is not known.</summary>
    public string PackedText => HasRate ? ArchiveNode.FormatSize(Packed) : "–";

    /// <summary>Compressed size as a part of the original.</summary>
    public string RateText => Rate is { } rate ? AnalysisView.Percent(rate) : string.Empty;

    /// <summary>Length of the bar, up to 100.</summary>
    public double Percent => Math.Min(100, 100 * (Rate ?? 0));

    /// <summary>True if the rate is known.</summary>
    public bool HasRate => Rate is not null;
}

/// <summary>A line of the table of files.</summary>
public sealed record FileRow(string Path, long Size)
{
    /// <summary>Size of the file.</summary>
    public string SizeText => ArchiveNode.FormatSize(Size);
}

/// <summary>The texts and charts of an <see cref="AnalysisDialog"/>.</summary>
public sealed class AnalysisView
{
    // With more parts, a ring is hard to read and the colors are hard to tell apart.
    private const int MaxSlices = 6;

    /// <summary>Creates the content from an analysis.</summary>
    public AnalysisView(SizeAnalysis analysis)
    {
        long size = analysis.Size;
        string About(long bytes) => analysis.IsEstimate ? Tr.Get("dialogs.analysis.about", Bytes(bytes)) : Bytes(bytes);
        Name = analysis.Name;
        Size = Bytes(size);
        Summary = Tr.Get("common.phrases.countIn", Tr.Count("common.count.files", analysis.Files),
            Tr.Count("common.count.folders", analysis.Folders));
        RateTitle = analysis.IsEstimate ? Tr.Get("dialogs.analysis.rate.estimatedTitle") : Tr.Get("dialogs.analysis.rate.title");
        Rate = analysis.Rate is { } rate ? Percent(rate) : "–";
        RateCaption = analysis.Rate is null ? Tr.Get("dialogs.analysis.rate.unknown") : Tr.Get("dialogs.analysis.rate.ofOriginal");
        if (analysis is { Packed: { } packed, Size: > 0 })
        {
            // An archive of tiny files, or of files that are compressed already, can be larger than what is in it.
            long saved = Math.Max(0, size - packed);
            RateSlices = [new(Tr.Get("dialogs.analysis.rate.compressed"), packed, About(packed), "ChartBrush1"), new(Tr.Get("dialogs.analysis.rate.saved"), saved, About(saved), "ChartTrackBrush")];
            RateLegend = [.. RateSlices.Select(s => new LegendRow(s.Name, s.ValueText, Percent(s.Value / size), s.BrushKey))];
        }

        RateSummary = Tr.Get("dialogs.analysis.rate.summary", Rate, RateCaption);
        IReadOnlyList<TypeShare> shares = [.. SizeAnalysis.Shorten(analysis.Types, MaxSlices).Where(t => t.Size > 0)];
        TypeSlices = [.. shares.Select((t, i) => new PieSlice(t.Name, t.Size, $"{Bytes(t.Size)}, {Percent((double)t.Size / size)}",
            t.Name == SizeAnalysis.OtherName ? "ChartOtherBrush" : $"ChartBrush{Math.Min(i + 1, MaxSlices)}"))];
        TypeLegend = [.. shares.Zip(TypeSlices, (t, s) => new LegendRow(t.Name, Bytes(t.Size), Percent((double)t.Size / size), s.BrushKey))];
        Types = [.. analysis.Types.Select(t => new TypeRow(t.Name, t.Files, t.Size, t.Packed, t.Rate))];
        HasTypeRates = Types.Any(t => t.HasRate);
        Largest = [.. analysis.Largest.Select(f => new FileRow(f.Path, f.Size))];
        Note = analysis.IsEstimate ? Tr.Get("dialogs.analysis.rate.estimatedNote")
            : !HasTypeRates && size > 0 ? Tr.Get("dialogs.analysis.rate.solidNote")
            : string.Empty;
    }

    /// <summary>What was analyzed.</summary>
    public string Name { get; }

    /// <summary>Number of files and folders.</summary>
    public string Summary { get; }

    /// <summary>Total size that is not compressed.</summary>
    public string Size { get; }

    /// <summary>Title of the first chart.</summary>
    public string RateTitle { get; }

    /// <summary>Compressed size as a part of the original.</summary>
    public string Rate { get; }

    /// <summary>Explains <see cref="Rate"/>.</summary>
    public string RateCaption { get; }

    /// <summary>The first chart in words.</summary>
    public string RateSummary { get; }

    /// <summary>What is left, and what is saved.</summary>
    public IReadOnlyList<PieSlice> RateSlices { get; } = [];

    /// <summary>Lines below the first chart.</summary>
    public IReadOnlyList<LegendRow> RateLegend { get; } = [];

    /// <summary>The largest types.</summary>
    public IReadOnlyList<PieSlice> TypeSlices { get; }

    /// <summary>Lines below the second chart.</summary>
    public IReadOnlyList<LegendRow> TypeLegend { get; }

    /// <summary>All types.</summary>
    public IReadOnlyList<TypeRow> Types { get; }

    /// <summary>True if the rate is known for any type.</summary>
    public bool HasTypeRates { get; }

    /// <summary>The largest files.</summary>
    public IReadOnlyList<FileRow> Largest { get; }

    /// <summary>True if there are files with content.</summary>
    public bool HasLargest => Largest.Count > 0;

    /// <summary>Says how exact this is.</summary>
    public string Note { get; }

    private static string Bytes(long size) => ArchiveNode.FormatSize(size);

    // Rounding must not turn a small part into nothing.
    internal static string Percent(double part) => part is > 0 and < 0.01 ? "<1%" : $"{Math.Round(100 * part).ToString("N0", CultureInfo.CurrentCulture)}%";

}

/// <summary>Gives a border the brush with a name that is only known from its data. It follows the theme.</summary>
internal sealed class ChartBrush
{
    /// <summary>Name of the brush resource for the background.</summary>
    public static readonly AttachedProperty<string?> KeyProperty = AvaloniaProperty.RegisterAttached<ChartBrush, Border, string?>("Key");

    static ChartBrush() => KeyProperty.Changed.AddClassHandler<Border>((border, e) =>
    {
        if (e.NewValue is string key)
        {
            border[!Border.BackgroundProperty] = new DynamicResourceExtension(key);
        }
    });

    private ChartBrush() { }

    /// <summary>Gets the name of the brush.</summary>
    public static string? GetKey(Border border) => border.GetValue(KeyProperty);

    /// <summary>Sets the name of the brush.</summary>
    public static void SetKey(Border border, string? value) => border.SetValue(KeyProperty, value);
}