using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;

using SevenZip.App.Tests;

[assembly: AvaloniaTestApplication(typeof(TestApp))]

namespace SevenZip.App.Tests;

/// <summary>Runs the real application without a screen.</summary>
public static class TestApp
{
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>().UseHeadless(new AvaloniaHeadlessPlatformOptions());
}