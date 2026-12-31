using System.Diagnostics.CodeAnalysis;

using Avalonia;
using Avalonia.Media;

using PituZip.App.Models;
using PituZip.App.Services;
using PituZip.App.Views;
using PituZip.CommandLine;

namespace PituZip.App;

internal static class Program
{
    // The lists find what to sort by through the name of a property. Without this, the compiler leaves out those names.
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicProperties, typeof(ArchiveNode))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicProperties, typeof(DiskItem))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicProperties, typeof(PresetRow))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicProperties, typeof(TypeRow))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicProperties, typeof(FileRow))]
    [STAThread]
    public static int Main(string[] args)
    {
        // Before anything else, as some texts are only read once.
        LocalizationService.Current.Register(typeof(Program).Assembly);
        if (CommandLineApp.IsCommand(args))
        {
            return CommandLineApp.RunInTerminal(args);
        }

        LocalizationService.Current.Use(new AppSettings(AppSettings.DefaultPath).Language);
        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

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