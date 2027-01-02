using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;

using PituZip.App.Services;

namespace PituZip.App.Views;

// The sidebars, whose width the user can change, and the path above the list, which the user can edit.
public sealed partial class MainWindow
{
    private const double SplitterWidth = 12;
    private const double MinList = 260;
    private static readonly (double Min, double Usual, double Max) PlacesRange = (160, 220, 420);
    private static readonly (double Min, double Usual, double Max) DetailsRange = (200, 280, 480);

    private ColumnDefinition PlacesColumn => Shell.ColumnDefinitions[0];

    private ColumnDefinition DetailsColumn => Shell.ColumnDefinitions[4];

    private void ConnectSplitters()
    {
        Shell.SizeChanged += (_, _) => UpdateSidebars();
        Connect(PlacesSplitter, () => StorePlacesWidth(PlacesColumn.Width.Value), () => StorePlacesWidth(PlacesRange.Usual));
        Connect(DetailsSplitter, () => StoreDetailsWidth(DetailsColumn.Width.Value), () => StoreDetailsWidth(DetailsRange.Usual));

        void StorePlacesWidth(double width) => ViewModel?.Settings.PlacesWidth = width;
        void StoreDetailsWidth(double width) => ViewModel?.Settings.DetailsWidth = width;

        void Connect(GridSplitter splitter, Action store, Action reset)
        {
            splitter.DragCompleted += (_, _) => store();
            splitter.KeyUp += (_, e) =>
            {
                if (e.Key is Key.Left or Key.Right)
                {
                    store();
                }
            };
            splitter.DoubleTapped += (_, _) =>
            {
                reset();
                UpdateSidebars();
            };
        }
    }

    private void OnSettingsChanged(string? property)
    {
        if (property is nameof(AppSettings.ShowPlaces) or nameof(AppSettings.ShowDetails) or nameof(AppSettings.PlacesWidth) or nameof(AppSettings.DetailsWidth))
        {
            UpdateSidebars();
        }
    }

    /// <summary>Gives the sidebars their widths. In a small window they get less, so that the list stays usable. The settings keep what the user chose.</summary>
    private void UpdateSidebars()
    {
        if (ViewModel?.Settings is not { } settings)
        {
            return;
        }

        double total = Shell.Bounds.Width > 0 ? Shell.Bounds.Width : Width - 24;
        double room = total - MinList - (settings.ShowPlaces ? SplitterWidth : 0) - (settings.ShowDetails ? SplitterWidth : 0);
        double places = settings.ShowPlaces ? Fit(settings.PlacesWidth, PlacesRange) : 0;
        double details = settings.ShowDetails ? Fit(settings.DetailsWidth, DetailsRange) : 0;
        if (details > 0)
        {
            details = Math.Max(DetailsRange.Min, Math.Min(details, room - places));
        }

        if (places > 0)
        {
            places = Math.Max(PlacesRange.Min, Math.Min(places, room - details));
        }

        Set(PlacesColumn, places, PlacesRange, room - details);
        Set(DetailsColumn, details, DetailsRange, room - places);

        static double Fit(double width, (double Min, double Usual, double Max) range) =>
            double.IsFinite(width) ? Math.Clamp(width, range.Min, range.Max) : range.Usual;

        static void Set(ColumnDefinition column, double width, (double Min, double Usual, double Max) range, double room)
        {
            // The limits are for the splitter, which knows nothing of the other sidebar.
            column.MinWidth = width == 0 ? 0 : range.Min;
            column.MaxWidth = Math.Max(width, Math.Min(range.Max, room));
            column.Width = new GridLength(width);
        }
    }

    private void ConnectAddress()
    {
        AddressBar.PointerPressed += (_, e) =>
        {
            // A part of the path handles its own clicks, so this one was beside them.
            if (e.Properties.IsLeftButtonPressed && ViewModel is { IsEditingAddress: false } viewModel && viewModel.EditAddressCommand.CanExecute(null))
            {
                e.Handled = true;
                viewModel.EditAddressCommand.Execute(null);
            }
        };
        AddressBox.LostFocus += (_, _) => Dispatcher.UIThread.Post(() =>
        {
            // The menu of the box, and a switch to another app, take the focus only for a while.
            if (IsActive && !AddressBox.IsKeyboardFocusWithin && AddressBox.ContextFlyout?.IsOpen != true && ViewModel is { IsEditingAddress: true, IsIdle: true } viewModel)
            {
                viewModel.CancelAddressCommand.Execute(null);
            }
        }, DispatcherPriority.Background);
    }

    private void OnAddressEdited()
    {
        bool isEditing = ViewModel!.IsEditingAddress;
        Dispatcher.UIThread.Post(() =>
        {
            if (isEditing)
            {
                AddressBox.Focus();
                AddressBox.SelectAll();
            }
            else if (FocusManager?.GetFocusedElement() is null or Window or TextBox { Name: nameof(AddressBox) })
            {
                (ViewModel!.IsArchiveShown ? ItemsGrid : DiskView.Grid).Focus();
            }
        }, DispatcherPriority.Loaded);
    }
}