using Avalonia.Controls;
using Avalonia.Headless.XUnit;

using SevenZip.App.Plugins;
using SevenZip.App.Services;
using SevenZip.App.ViewModels;
using SevenZip.App.Views;
using SevenZip.Engine;
using SevenZip.Plugins;

namespace SevenZip.App.Tests;

/// <summary>Loading plugins, with the sample plugin of this repository.</summary>
public sealed class PluginTests : AppTestBase
{
    private const string Id = "pituzip.sample";

    private string Data => Path.Combine(Root, "data");

    public override void Dispose()
    {
        try
        {
            base.Dispose();
        }
        catch (UnauthorizedAccessException) when (OperatingSystem.IsWindows())
        {
            // Windows keeps the files of loaded plugins locked until the process ends.
        }

        GC.SuppressFinalize(this);
    }

    private string Install(string folderName = "sample")
    {
        string folder = Directory.CreateDirectory(Path.Combine(Data, "plugins", folderName)).FullName;
        foreach (string file in Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "SamplePlugin")))
        {
            File.Copy(file, Path.Combine(folder, Path.GetFileName(file)));
        }

        return folder;
    }

    private PluginHost LoadTrusted()
    {
        PluginHost host = PluginHost.Load(Data);
        host.Policy.Trust(Id, host.Plugins[0].Hash!);
        return PluginHost.Load(Data);
    }

    [Fact]
    public void Plugins_run_only_after_they_are_trusted()
    {
        Assert.Empty(PluginHost.Load(Data).Plugins);
        Install();
        PluginHost host = PluginHost.Load(Data);
        Assert.Equal(PluginStatus.NeedsTrust, Assert.Single(host.Plugins).Status);
        Assert.DoesNotContain(host.Extensions.Formats, f => f.Id.StartsWith(Id, StringComparison.Ordinal));

        host = LoadTrusted();
        PluginInfo plugin = Assert.Single(host.Plugins);
        Assert.True(plugin.Status == PluginStatus.Loaded, plugin.Message);
        ExtensionRegistry all = host.Extensions;
        Assert.Equal(["listing", "path-length", "large", "count", "sha384"],
            new[] { all.Formats[^1].Id, all.Columns[^1].Id, all.Views[^1].Id, all.Panels[^1].Id, all.Checksums[^1].Id }.Select(i => i[(Id.Length + 1)..]));

        host.Policy.SetEnabled(Id, false);
        Assert.Equal(PluginStatus.Disabled, PluginHost.Load(Data).Plugins[0].Status);
        host.Policy.SetEnabled(Id, true);
        Assert.Equal(PluginStatus.Loaded, PluginHost.Load(Data).Plugins[0].Status);
    }

    [Fact]
    public void Changed_files_need_trust_again()
    {
        string folder = Install();
        LoadTrusted();
        File.WriteAllText(Path.Combine(folder, "extra.dll"), "x");
        PluginInfo plugin = PluginHost.Load(Data).Plugins[0];
        Assert.Equal(PluginStatus.NeedsTrust, plugin.Status);
        Assert.Contains("changed", plugin.Message);
    }

    [Fact]
    public void Broken_plugins_do_not_stop_others()
    {
        string noCapability = Install("a");
        string manifest = Path.Combine(noCapability, PluginManifest.FileName);
        File.WriteAllText(manifest, File.ReadAllText(manifest).Replace(Id, "other.id").Replace("\"formats\", ", string.Empty));
        string notJson = Install("b");
        File.WriteAllText(Path.Combine(notJson, PluginManifest.FileName), "{");
        string notCode = Install("c");
        File.WriteAllText(Path.Combine(notCode, PluginManifest.FileName), File.ReadAllText(manifest).Replace("other.id", "third.id"));
        File.WriteAllText(Path.Combine(notCode, "PituZip.Sample.Plugin.dll"), "not an assembly");
        Install("d");
        Install("e");

        PluginHost host = PluginHost.Load(Data);
        foreach (PluginInfo plugin in host.Plugins.Where(p => p.Hash is not null))
        {
            host.Policy.Trust(plugin.Manifest!.Id, plugin.Hash!);
        }

        host = PluginHost.Load(Data);
        Assert.Equal([PluginStatus.Failed, PluginStatus.Failed, PluginStatus.Failed, PluginStatus.Loaded, PluginStatus.Failed], host.Plugins.Select(p => p.Status));
        Assert.Contains("capability 'formats'", host.Plugins[0].Message);
        Assert.Contains("not valid JSON", host.Plugins[1].Message);
        Assert.Contains("same id", host.Plugins[4].Message);
        Assert.Single(host.Extensions.Formats, f => f.Id.StartsWith(Id, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("id", "Not Valid", "id must be")]
    [InlineData("apiVersion", "2.0", "plugin API 2.0")]
    [InlineData("entryAssembly", "../evil.dll", "entryAssembly")]
    [InlineData("name", "", "Name and version")]
    public void Manifest_problems_are_named(string key, string value, string expected)
    {
        var values = new Dictionary<string, object>
        {
            ["id"] = "a.b",
            ["name"] = "A",
            ["version"] = "1",
            ["apiVersion"] = "1.0",
            ["entryAssembly"] = "a.dll",
            ["capabilities"] = new[] { "views" },
        };
        Assert.Equal("a.b", PluginManifest.Parse(System.Text.Json.JsonSerializer.Serialize(values)).Id);
        values[key] = value;
        Assert.Contains(expected, Assert.Throws<PluginException>(() => PluginManifest.Parse(System.Text.Json.JsonSerializer.Serialize(values))).Message);
    }

    [Fact]
    public void Plugin_ids_need_the_prefix_and_failed_plugins_leave_nothing_behind()
    {
        var registry = ExtensionRegistry.CreateBuiltIn();
        int columns = registry.Columns.Count;
        Assert.Throws<PluginException>(() => registry.Add(new Inline(c =>
        {
            c.AddColumn(new ListColumn("me.fine", "Fine", _ => ""));
            c.AddColumn(new ListColumn("size", "Mine", _ => ""));
        }), "me", Root, PluginCapabilities.All));
        Assert.Equal(columns, registry.Columns.Count);
    }

    [Fact]
    public void Encryption_needs_its_capability_and_the_trust_question_names_the_passwords()
    {
        var registry = ExtensionRegistry.CreateBuiltIn();
        int count = registry.Encryptions.Count;
        PluginException error = Assert.Throws<PluginException>(() => registry.Add(
            new Inline(c => c.AddEncryption(new Unused())), "me", Root, [PluginCapabilities.Formats]));
        Assert.Contains("capability 'encryption'", error.Message);
        Assert.Equal(count, registry.Encryptions.Count);

        var manifest = new PluginManifest { Name = "Acme", Capabilities = [PluginCapabilities.Encryption] };
        Assert.Contains("passwords you enter for its encryption", PluginsPage.TrustQuestion(manifest));
        Assert.EndsWith(PluginsPage.Notice, PluginsPage.TrustQuestion(manifest));
        Assert.DoesNotContain("password", PluginsPage.TrustQuestion(manifest with { Capabilities = [PluginCapabilities.Views] }));
    }

    [AvaloniaFact]
    public async Task The_app_uses_what_plugins_add_and_survives_their_errors()
    {
        Install();
        ExtensionRegistry extensions = LoadTrusted().Extensions;
        extensions.Add(new Inline(c =>
        {
            c.AddColumn(new ListColumn("bad.column", "Bad", _ => throw new InvalidOperationException()) { IsDefault = true });
            c.AddView(new ItemsView("bad.view", "Bad", _ => throw new InvalidOperationException()));
            c.AddPanel(new SidePanel("bad.panel", "Bad", _ => throw new InvalidOperationException()));
            c.AddChecksum(new ChecksumAlgorithm("bad.sum", "Bad", () => throw new InvalidOperationException("broken")));
        }), "bad", Root, PluginCapabilities.All);
        using var viewModel = new MainWindowViewModel(Dialogs, new Lazy<SevenZipLibrary>(() => SevenZipLibrary.Load()), CreateStartPage(), Settings, extensions);
        var window = new MainWindow { DataContext = viewModel };
        window.Show();
        await viewModel.OpenPathAsync(CreateZip("a.zip", ("big.bin", new byte[2 << 20]), ("small.txt", [1])));

        viewModel.SetViewCommand.Execute(extensions.Views.Single(v => v.Id == Id + ".large"));
        Assert.Equal("big.bin", Assert.Single(viewModel.Items).Name);
        viewModel.SetViewCommand.Execute(extensions.Views.Single(v => v.Id == "bad.view"));
        Assert.Equal(2, viewModel.Items.Count);
        await viewModel.ChecksumCommand.ExecuteAsync(extensions.Checksums.Single(c => c.Id == "bad.sum"));
        Assert.Contains("broken", Assert.Single(Dialogs.Messages));

        string listing = Path.Combine(Root, "list.txt");
        Dialogs.PathsToPick = [Path.Combine(Root, "a.zip")];
        Dialogs.Compress = new CompressRequest(listing, Id + ".listing", CompressionStrength.Normal, null, false);
        await viewModel.NewFromFilesCommand.ExecuteAsync(null);
        Assert.StartsWith("a.zip\t", File.ReadAllText(listing));
        window.Close();
    }

    [AvaloniaFact]
    public void Plugins_page_lists_them()
    {
        Install();
        var dialog = new SettingsDialog(Settings, PluginHost.Load(Data), Dialogs, SettingsPage.Plugins);
        dialog.Show();
        PluginRow row = Assert.Single(dialog.FindControl<PluginsPage>("PluginView")!.FindControl<ItemsControl>("PluginList")!.ItemsSource!.Cast<PluginRow>());
        Assert.Equal(("Sample plugin 1.0.0", "Trust…"), (row.Name, row.Action));
        dialog.Close();
    }

    private sealed class Unused : IArchiveEncryption
    {
        public string Id => "me.unused";

        public string Name => "Unused";

        public string Extension => "unused";

        public int SignatureLength => 0;

        public bool Recognizes(ReadOnlySpan<byte> start) => false;

        public void Encrypt(Stream input, Stream output, string password) => throw new NotSupportedException();

        public void Decrypt(Stream input, Stream output, string password) => throw new NotSupportedException();
    }

    private sealed class Inline(Action<IPluginContext> initialize) : IPituZipPlugin
    {
        public void Initialize(IPluginContext context) => initialize(context);
    }
}