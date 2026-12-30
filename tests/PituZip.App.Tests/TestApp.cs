using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;

using PituZip.App.Tests;

[assembly: AvaloniaTestApplication(typeof(TestApp))]

namespace PituZip.App.Tests;

/// <summary>Runs the real application without a screen.</summary>
public static class TestApp
{
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>().UseHeadless(new AvaloniaHeadlessPlatformOptions());
}