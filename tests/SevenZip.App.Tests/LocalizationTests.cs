using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;

using Avalonia.Controls;
using Avalonia.Headless.XUnit;

using Rasyidf.Localization;

using SevenZip.App.Plugins;
using SevenZip.App.Services;
using SevenZip.App.Views;

namespace SevenZip.App.Tests;

/// <summary>The languages, and that every text of the app is in all of them.</summary>
public sealed partial class LocalizationTests : AppTestBase
{
    private static readonly LocalizationService Service = CreateService();

    /// <summary>The languages that need translations.</summary>
    public static TheoryData<string> Codes => [.. Service.RegisteredPacks.Skip(1).Select(p => p.Culture.Name)];

    [Fact]
    public void English_has_exactly_the_texts_that_the_app_uses()
    {
        HashSet<string> used = [.. FindKeys()];
        Assert.True(used.Count > 600, "The keys in the code were not found.");
        Assert.Empty(used.Except(Service.RegisteredPacks[0].Texts.Keys));
        Assert.Empty(Service.RegisteredPacks[0].Texts.Keys.Except(used));
    }

    [Theory]
    [MemberData(nameof(Codes))]
    public void Every_language_has_all_texts_with_the_same_places_for_values(string code)
    {
        IReadOnlyDictionary<string, string> english = Service.RegisteredPacks[0].Texts;
        IReadOnlyDictionary<string, string> texts = Service.RegisteredPacks.Single(p => p.Culture.Name == code).Texts;

        // Many languages have no form of their own for one.
        Assert.DoesNotContain(english.Keys.Except(texts.Keys), k => !k.EndsWith("_one"));
        Assert.Empty(texts.Keys.Except(english.Keys));
        Assert.All(texts, t => Assert.False(string.IsNullOrWhiteSpace(t.Value), t.Key));
        Assert.All(texts, t => Assert.Equal((t.Key, Places(english[t.Key])), (t.Key, Places(t.Value))));
    }

    [Theory]
    [InlineData("de-AT", "de-DE")]
    [InlineData("de", "de-DE")]
    [InlineData("id-ID", "id-ID")]
    [InlineData("zh-SG", "zh-CN")]
    [InlineData("zh-TW", "en-US")]
    [InlineData("en-GB", "en-US")]
    [InlineData("fr-FR", "en-US")]
    public void Finds_the_best_language_for_the_system(string system, string expected) =>
        Assert.Equal(expected, Service.Find(CultureInfo.GetCultureInfo(system)).Culture.Name);

    [Fact]
    public void Texts_follow_the_language()
    {
        LocalizationDictionary english = Service.RegisteredPacks[0];
        LocalizationDictionary german = Service.Find(CultureInfo.GetCultureInfo("de"));
        LocalizationDictionary japanese = Service.Find(CultureInfo.GetCultureInfo("ja"));
        Assert.Equal(["1 file", "2 files"], new[] { 1, 2 }.Select(n => english.Count("common.count.files", n)));
        Assert.Equal(["1 Datei", "2 Dateien"], new[] { 1, 2 }.Select(n => german.Count("common.count.files", n)));
        Assert.Equal(["1個のファイル", "2個のファイル"], new[] { 1, 2 }.Select(n => japanese.Count("common.count.files", n)));
        Assert.Equal("a.zip nach b entpackt", german.Get("status.done.extractedTo", "a.zip", "b"));
        Assert.Equal("not.there", german.Get("not.there"));
        Assert.Equal(["English", "Deutsch", "Bahasa Indonesia", "日本語"], Service.RegisteredPacks.Take(4).Select(p => p.NativeName));
    }

    [AvaloniaFact]
    public void The_language_is_a_setting()
    {
        var dialog = new SettingsDialog(Settings, PluginHost.Load(Path.Combine(Root, "data")), Dialogs, SettingsPage.Appearance);
        ComboBox box = dialog.FindControl<ComboBox>("LanguageBox")!;
        Assert.Equal(0, box.SelectedIndex);
        box.SelectedIndex = 1;
        Assert.Equal("en-US", new AppSettings(SettingsPath).Language);
        Settings.Reset();
        Assert.Equal(string.Empty, Settings.Language);
    }

    private static LocalizationService CreateService()
    {
        var service = new LocalizationService();
        service.Register(typeof(App).Assembly);
        return service;
    }

    /// <summary>All keys in the source, from {l:Tr …}, Tr.Get("…") and Tr.Count("…", …).</summary>
    private static IEnumerable<string> FindKeys()
    {
        string source = typeof(LocalizationTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single(a => a.Key == "SourceFolder").Value!;
        foreach (string file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !f.Contains("Rasyidf.")))
        {
            if (file.EndsWith(".axaml"))
            {
                foreach (Match match in InXaml().Matches(File.ReadAllText(file)))
                {
                    yield return match.Groups[1].Value;
                }
            }
            else if (file.EndsWith(".cs"))
            {
                string code = File.ReadAllText(file);

                // A key that is not written out here could be missing without anyone noticing.
                Assert.Equal(AnyCall().Count(code), InCode().Count(code));
                foreach (Match match in InCode().Matches(code))
                {
                    string key = match.Groups[2].Value;
                    foreach (string ending in match.Groups[1].Value == "Count" ? new[] { "_one", "_other" } : [""])
                    {
                        yield return key + ending;
                    }
                }
            }
        }
    }

    private static string Places(string text) => string.Join(" ", Place().Matches(text).Select(m => m.Value).Order(StringComparer.Ordinal));

    [GeneratedRegex(@"\{l:Tr ([\w.]+)\}")]
    private static partial Regex InXaml();

    [GeneratedRegex(@"\bTr\.(Get|Count)\(")]
    private static partial Regex AnyCall();

    [GeneratedRegex(@"\bTr\.(Get|Count)\(\s*""([\w.]+)""\s*[,)]")]
    private static partial Regex InCode();

    [GeneratedRegex(@"\{\d[^}]*\}")]
    private static partial Regex Place();
}