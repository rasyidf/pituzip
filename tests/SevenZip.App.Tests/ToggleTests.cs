using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;

using SevenZip.App.Views;
using SevenZip.Plugins;

namespace SevenZip.App.Tests;

/// <summary>What is ticked has to be what is in use, whatever the user clicks and in whatever order.</summary>
public sealed class ToggleTests : AppTestBase
{
    private (MainWindow Window, Ribbon Ribbon) ShowViewTab()
    {
        var window = new MainWindow { DataContext = ViewModel };
        window.Show();
        Ribbon ribbon = window.FindControl<Ribbon>("RibbonView")!;
        ribbon.FindControl<RadioButton>("ViewTab")!.IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        return (window, ribbon);
    }

    private static void Click(Control control)
    {
        TopLevel root = TopLevel.GetTopLevel(control)!;
        root.UpdateLayout();
        Point point = control.TranslatePoint(new Point(10, control.Bounds.Height / 2), root)!.Value;
        root.MouseMove(point);
        root.MouseDown(point, MouseButton.Left);
        root.MouseUp(point, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public async Task The_view_switch_always_shows_the_view_in_use()
    {
        await ViewModel.OpenPathAsync(Fixture("plain.7z"));
        (MainWindow window, Ribbon ribbon) = ShowViewTab();
        List<RadioButton> buttons = [.. ribbon.FindControl<StackPanel>("ViewSwitch")!.Children.OfType<RadioButton>()];
        string Checked() => string.Join(", ", buttons.Where(b => b.IsChecked == true).Select(b => b.Content));
        foreach (string name in new[] { "All Files", "All Files", "Folders", "Folders", "All Files" })
        {
            Click(buttons.Single(b => (string)b.Content! == name));
            Assert.Equal((name, name), (ViewModel.CurrentView.Title, Checked()));
        }

        // The menu and the settings change it too.
        ViewModel.ToggleFlatCommand.Execute(null);
        Assert.Equal("Folders", Checked());
        Settings.View = "flat";
        Assert.Equal("All Files", Checked());
        window.Close();
    }

    [AvaloniaFact]
    public void The_columns_menu_stays_open_and_shows_the_columns_in_use()
    {
        (MainWindow window, Ribbon ribbon) = ShowViewTab();
        var button = ribbon.FindControl<DropDownButton>("ColumnsButton")!;
        var flyout = (MenuFlyout)button.Flyout!;
        for (int opened = 0; opened < 2; opened++)
        {
            flyout.ShowAt(button);
            Dispatcher.UIThread.RunJobs();
            MenuItem[] shown = [.. window.GetVisualDescendants().OfType<MenuItem>().Where(i => i.CommandParameter is ListColumn)];
            Assert.Equal(ViewModel.Extensions.Columns.Count, shown.Length);
            foreach (MenuItem item in new[] { shown[0], shown[1], shown[0], shown[^1] })
            {
                bool before = item.IsChecked;
                Click(item);
                Assert.Equal((true, !before), (flyout.IsOpen, item.IsChecked));
                Assert.All(shown, i => Assert.Equal(ViewModel.IsColumnShown((ListColumn)i.CommandParameter!), i.IsChecked));
            }

            flyout.Hide();
            Dispatcher.UIThread.RunJobs();
        }

        Click(ShowAgain().Single(i => (string)i.Header! == "Usual columns"));
        Assert.Null(Settings.Columns);
        Assert.All(ShowAgain().Where(i => i.CommandParameter is ListColumn), i => Assert.Equal(((ListColumn)i.CommandParameter!).IsDefault, i.IsChecked));
        window.Close();

        MenuItem[] ShowAgain()
        {
            flyout.ShowAt(button);
            Dispatcher.UIThread.RunJobs();
            return [.. window.GetVisualDescendants().OfType<MenuItem>()];
        }
    }
}