using Avalonia;
using Avalonia.Media;

namespace SevenZip.App;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args) => BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);

    // Also used by the Avalonia previewer.
    public static AppBuilder BuildAvaloniaApp()
    {
        AppBuilder builder = AppBuilder.Configure<App>().UsePlatformDetect().LogToTrace();

        // The fallback on macOS is Helvetica, whose letters sit above the middle of the line and so of every button.
        // The system font is no option: its variable sizes come out too narrow, which cuts off the end of labels.
        return OperatingSystem.IsMacOS()
            ? builder.With(new FontManagerOptions { DefaultFamilyName = "Helvetica Neue" })
            : builder;
    }
}