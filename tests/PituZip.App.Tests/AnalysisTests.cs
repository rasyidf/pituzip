using System.ComponentModel;
using System.Text;

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;

using PituZip.App.Models;
using PituZip.App.Views;

namespace PituZip.App.Tests;

/// <summary>What takes the space, and how well it compresses.</summary>
public sealed class AnalysisTests : AppTestBase
{
    private string AddHome(string name, byte[] content)
    {
        string path = Path.Combine(Home, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, content);
        return path;
    }

    private static byte[] Noise(int size)
    {
        var bytes = new byte[size];
        new Random(1).NextBytes(bytes);
        return bytes;
    }

    [Fact]
    public async Task A_folder_is_estimated_by_type()
    {
        AddHome("sub/deep/a.log", Encoding.ASCII.GetBytes(string.Concat(Enumerable.Repeat("the same line\n", 20_000))));
        AddHome("b.JPG", Noise(300_000));
        AddHome("sub/c.jpg", Noise(100_000));
        AddHome(".hidden", new byte[10]);
        AddHome("empty.txt", []);
        await Start.NavigateAsync(Home);
        Assert.False(ViewModel.AnalyzeCommand.CanExecute(null));
        ViewModel.ShowExplorerCommand.Execute(null);
        await ViewModel.AnalyzeCommand.ExecuteAsync(null);

        SizeAnalysis analysis = Dialogs.Analysis!;
        Assert.True(analysis.IsEstimate);
        Assert.Equal((5, 2, 680_010L), (analysis.Files, analysis.Folders, analysis.Size));
        Assert.Equal(["JPG", "LOG"], analysis.Types.Take(2).Select(t => t.Name));
        Assert.Equal((2, 1.0), (analysis.Types[0].Files, analysis.Types[0].Rate));
        Assert.InRange(analysis.Types[1].Rate!.Value, 0.0001, 0.05);
        Assert.InRange(analysis.Rate!.Value, 0.58, 0.62);
        Assert.Equal("b.JPG", analysis.Largest[0].Path);
        Assert.Equal(string.Empty, ViewModel.Status);

        // The same files again give the same estimate, also if only some are selected.
        Start.SelectedItems = [Start.Items.First(i => i.Name == "b.JPG")];
        await ViewModel.AnalyzeCommand.ExecuteAsync(null);
        Assert.Equal(("b.JPG", 1, 0), (Dialogs.Analysis!.Name, Dialogs.Analysis.Files, Dialogs.Analysis.Folders));
    }

    [Fact]
    public void Many_types_are_put_together_without_losing_any()
    {
        for (int i = 0; i < 40; i++)
        {
            AddHome($"f.x{i}", new byte[1000 + i]);
        }

        for (int i = 0; i < 100; i++)
        {
            AddHome($"many{i}.dat", new byte[100_000]);
        }

        SizeAnalysis analysis = SizeAnalysis.OfDisk("x", [Home], null, CancellationToken.None);
        Assert.Equal((SizeAnalysis.MaxTypes, 140), (analysis.Types.Count, analysis.Files));
        Assert.Equal(Enumerable.Range(1000, 40).Sum() + 10_000_000L, analysis.Size);
        Assert.Equal(SizeAnalysis.OtherName, analysis.Types[^1].Name);
        Assert.All(analysis.Types, t => Assert.InRange(t.Rate!.Value, 0, 0.1));

        // First the files that were found, without a total, and then the samples.
        var reports = new Reports();
        SizeAnalysis.OfDisk("x", [Home], reports, CancellationToken.None);
        Assert.Equal(140ul, reports.Values.Last(r => r.Total == 0).Completed);
        Assert.Equal(1ul, reports.Values.First(r => r.Total == 0).Completed);
        Assert.Contains(reports.Values, r => r.Total > 0 && r.Completed == r.Total);
        Assert.Throws<OperationCanceledException>(() => SizeAnalysis.OfDisk("x", [Home], null, new CancellationToken(canceled: true)));
    }

    private sealed class Reports : IProgress<PituZip.Engine.OperationProgress>
    {
        public List<PituZip.Engine.OperationProgress> Values { get; } = [];

        public void Report(PituZip.Engine.OperationProgress value)
        {
            lock (Values)
            {
                Values.Add(value);
            }
        }
    }

    [Fact]
    public async Task An_archive_shows_its_real_sizes()
    {
        string path = CreateZip("a.zip", ("dir/a.txt", new byte[1000]), ("dir/b.txt", new byte[500]), ("c.bin", new byte[100]));
        await ViewModel.OpenPathAsync(path);
        await ViewModel.AnalyzeCommand.ExecuteAsync(null);
        SizeAnalysis analysis = Dialogs.Analysis!;
        Assert.False(analysis.IsEstimate);
        Assert.Equal(("a.zip", 3, 1, 1600L, new FileInfo(path).Length),
            (analysis.Name, analysis.Files, analysis.Folders, analysis.Size, analysis.Packed));
        Assert.Equal(("TXT", 2, 1500L, 1500L), (analysis.Types[0].Name, analysis.Types[0].Files, analysis.Types[0].Size, analysis.Types[0].Packed));

        ViewModel.SelectedItems = [ViewModel.Items[0]];
        await ViewModel.AnalyzeCommand.ExecuteAsync(null);
        Assert.Equal(("dir", 2, 0, 1500L), (Dialogs.Analysis!.Name, Dialogs.Analysis.Files, Dialogs.Analysis.Folders, Dialogs.Analysis.Packed));
    }

    [AvaloniaFact]
    public void Charts_show_every_part_once()
    {
        TypeShare[] types = [.. Enumerable.Range(0, 9).Select(i => new TypeShare($"T{i}", 1, 100 - i, 50))];
        var view = new AnalysisView(new SizeAnalysis("x", false, 1, 450, types, []));
        Assert.Equal(6, view.TypeSlices.Count);
        Assert.Equal(types.Sum(t => t.Size), view.TypeSlices.Sum(s => s.Value));
        Assert.Equal(6, view.TypeSlices.Select(s => s.BrushKey).Distinct().Count());
        Assert.Equal(("Other", "ChartOtherBrush"), (view.TypeSlices[^1].Name, view.TypeSlices[^1].BrushKey));
        Assert.Equal("52%", view.Rate);

        // Larger than the original, and nothing at all.
        view = new AnalysisView(new SizeAnalysis("x", false, 0, 300, [new TypeShare("A", 1, 100, 100)], []));
        Assert.Equal(0, view.RateSlices[1].Value);
        var empty = new AnalysisDialog(new SizeAnalysis("x", true, 0, null, [], []));
        empty.Show();
        Dispatcher.UIThread.RunJobs();
        empty.Close();
    }

    [AvaloniaFact]
    public void Tables_sort_by_value_and_not_by_text()
    {
        TypeShare[] types = [new("BIG", 9, 5_000_000, 100), new("MID", 100, 20_000, 19_000), new("SMALL", 20, 900, null)];
        var dialog = new AnalysisDialog(new SizeAnalysis("x", false, 1, 450, types, [new("b", 5_000_000), new("a", 900)]));
        dialog.Show();
        Dispatcher.UIThread.RunJobs();
        DataGrid table = dialog.FindControl<DataGrid>("TypeTable")!;
        string[] Sorted(string column)
        {
            table.Columns.Single(c => (string)c.Header == column).Sort();
            Dispatcher.UIThread.RunJobs();
            return [.. table.CollectionView.Cast<TypeRow>().Select(r => r.Name)];
        }

        Assert.Equal(ListSortDirection.Descending, Assert.Single(table.CollectionView.SortDescriptions).Direction);
        Assert.Equal(["SMALL", "MID", "BIG"], Sorted("Size"));
        Assert.Equal(["BIG", "MID", "SMALL"], Sorted("Size"));
        Assert.Equal(["BIG", "SMALL", "MID"], Sorted("Files"));
        Assert.Equal(["SMALL", "BIG", "MID"], Sorted("Compressed"));
        Assert.Equal(["SMALL", "BIG", "MID"], Sorted("Compressed size as % of original"));
        Assert.Equal(["BIG", "MID", "SMALL"], Sorted("Type"));
        dialog.Close();
    }

    [AvaloniaFact]
    public void The_part_below_the_pointer_is_found()
    {
        var chart = new PieChart { Width = 100, Height = 100, Slices = [new("A", 3, "3", "ChartBrush1"), new("None", 0, "0", "ChartBrush3"), new("B", 1, "1", "ChartBrush2")] };
        var window = new Window { Content = chart, Width = 200, Height = 200 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("A", chart.SliceAt(new Point(60, 12))?.Name);
        Assert.Equal("A", chart.SliceAt(new Point(12, 60))?.Name);
        Assert.Equal("B", chart.SliceAt(new Point(40, 12))?.Name);
        Assert.Null(chart.SliceAt(new Point(50, 50)));
        window.Close();
    }
}