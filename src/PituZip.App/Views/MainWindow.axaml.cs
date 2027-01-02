using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Data.Converters;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;

using PituZip.App.Models;
using PituZip.App.ViewModels;
using PituZip.Plugins;

namespace PituZip.App.Views;

/// <summary>The main window: the start page, or the explorer for folders and archives.</summary>
public sealed partial class MainWindow : Window
{
    private readonly List<(ListColumn Column, DataGridColumn Control)> _columns = [];
    private MainMenu? _menu;
    private bool _wasArchiveShown;

    /// <summary>Creates the window. Set the data context to a <see cref="MainWindowViewModel"/>.</summary>
    public MainWindow()
    {
        InitializeComponent();
        if (OperatingSystem.IsMacOS())
        {
            UseOwnTitleBar();
        }

        Opened += async (_, _) => await RefreshFilesAsync();
        Activated += async (_, _) => await RefreshFilesAsync();
        DragDrop.AddDragOverHandler(this, OnDragOver);
        DragDrop.AddDragLeaveHandler(this, (_, _) => DropHint.IsVisible = false);
        DragDrop.AddDropHandler(this, OnDrop);
        ItemsGrid.SelectionChanged += (_, _) => UpdateSelection();
        ItemsGrid.DoubleTapped += OnGridDoubleTapped;
        ListMenu.Attach(ItemsGrid);
        DragOut.Attach(ItemsGrid, () => ViewModel);
        RevealItem.Header = MainMenu.FileManagerLabel;
        ConnectSplitters();
        ConnectAddress();

        // Tunnel, because the grid itself uses Enter to move to the next row.
        AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);
    }

    /// <summary>Selects everything in the visible list.</summary>
    internal void SelectAll()
    {
        if (ViewModel is not { IsExplorer: true } viewModel)
        {
            return;
        }

        DataGrid grid = viewModel.IsArchiveShown ? ItemsGrid : DiskView.Grid;
        grid.Focus();
        grid.SelectAll();
    }

    /// <summary>Moves the cursor to the search box.</summary>
    internal void FocusSearch()
    {
        if (ViewModel?.IsArchiveShown == true)
        {
            SearchBox.Focus();
            SearchBox.SelectAll();
        }
    }

    /// <inheritdoc />
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (ViewModel is { } viewModel && _menu is null)
        {
            _menu = MainMenu.Attach(this, viewModel, RibbonView.Menu);
            AddColumns(viewModel);
            AddPanels(viewModel);
            viewModel.ShownOrder = () => (viewModel.IsArchiveShown ? ItemsGrid : DiskView.Grid).CollectionView;
            viewModel.PropertyChanged += (_, change) => OnViewModelChanged(change.PropertyName);
            viewModel.Settings.PropertyChanged += (_, change) => OnSettingsChanged(change.PropertyName);
            UpdateSidebars();
        }
    }

    private void OnViewModelChanged(string? property)
    {
        if (property == nameof(MainWindowViewModel.Address))
        {
            // The end of a long path says where the user is.
            Dispatcher.UIThread.Post(AddressScroll.ScrollToEnd, DispatcherPriority.Background);
        }
        else if (property == nameof(MainWindowViewModel.IsEditingAddress))
        {
            OnAddressEdited();
        }
        else if (property == nameof(MainWindowViewModel.IsArchiveShown) && _wasArchiveShown != ViewModel!.IsArchiveShown)
        {
            // The list that had the focus is hidden now, so the keyboard continues in the other one.
            _wasArchiveShown = !_wasArchiveShown;
            Dispatcher.UIThread.Post(() =>
            {
                // It may not be visible yet when the change is announced.
                if (ViewModel is { IsExplorer: true } viewModel && !SearchBox.IsKeyboardFocusWithin)
                {
                    (viewModel.IsArchiveShown ? ItemsGrid : DiskView.Grid).Focus();
                }
            }, DispatcherPriority.Loaded);
        }
    }

    /// <summary>Adds the columns of the modules and plugins. They cannot be bound, as they are not part of the window's tree.</summary>
    private void AddColumns(MainWindowViewModel viewModel)
    {
        foreach (ListColumn column in viewModel.Extensions.Columns)
        {
            string Text(ArchiveNode? node) => node is null ? string.Empty : Try(() => column.Text(node), string.Empty);
            IComparable? Key(ArchiveNode node) => column.SortKey is null ? Text(node) : Try(() => column.SortKey(node), null);
            var control = new DataGridTextColumn
            {
                Header = column.Header,
                Width = new DataGridLength(column.Width),
                // Without this, the grid squeezes its columns when many are shown. It scrolls instead.
                MinWidth = column.Width,
                Binding = new CompiledBinding { Converter = new FuncValueConverter<ArchiveNode, string>(Text), Mode = BindingMode.OneWay },
                CanUserSort = true,
                CustomSortComparer = Comparer<object>.Create((a, b) =>
                    Comparer<IComparable?>.Default.Compare(Key((ArchiveNode)a), Key((ArchiveNode)b))),
            };
            if (column.IsNumber)
            {
                control.HeaderTemplate = this.FindResource("NumberHeader") as IDataTemplate;
                control.CellStyleClasses.Add("number");
            }

            _columns.Add((column, control));
            ItemsGrid.Columns.Add(control);
        }

        void Update() => _columns.ForEach(c => c.Control.IsVisible =
            viewModel.IsColumnShown(c.Column) || (c.Column.ShowForSeveralFolders && viewModel.ShowsSeveralFolders));
        viewModel.Settings.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(viewModel.Settings.Columns)) { Update(); } };
        viewModel.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(MainWindowViewModel.ShowsSeveralFolders)) { Update(); } };
        Update();
    }

    private void AddPanels(MainWindowViewModel viewModel)
    {
        var context = new PanelContext(viewModel);
        foreach (SidePanel panel in viewModel.Extensions.Panels)
        {
            var title = new TextBlock { Text = panel.Title };
            title.Classes.Add("section");
            Control content = Try(() => panel.CreateContent(context), null) ?? new TextBlock { Text = Tr.Get("details.panelError") };
            var card = new Border
            {
                Margin = new Thickness(0, 12, 0, 0),
                Child = new StackPanel
                {
                    Margin = new Thickness(16, 12),
                    Spacing = 8,
                    Children = { title, new ScrollViewer { MaxHeight = 220, Content = content } },
                },
            };
            card.Classes.Add("card");
            PanelList.Children.Add(card);
        }
    }

    /// <summary>Runs code of a plugin, which can fail in any way.</summary>
    private static T Try<T>(Func<T> work, T fallback)
    {
        try
        {
            return work();
        }
        catch (Exception)
        {
            return fallback;
        }
    }

    private MainWindowViewModel? ViewModel => DataContext as MainWindowViewModel;

    /// <summary>
    /// Puts the tabs of the ribbon in the title bar, which saves a row. macOS still
    /// provides the window buttons and moves the window when the bar is dragged.
    /// </summary>
    private void UseOwnTitleBar()
    {
        ExtendClientAreaToDecorationsHint = true;
        ExtendClientAreaTitleBarHeightHint = Ribbon.TitleBarHeight;
        RibbonView.UseAsTitleBar(hasWindowButtons: true);
        PropertyChanged += (_, e) =>
        {
            if (e.Property == WindowStateProperty)
            {
                RibbonView.UseAsTitleBar(hasWindowButtons: WindowState != WindowState.FullScreen);
            }
        };
    }

    /// <summary>Picks up files that changed while another app was in use.</summary>
    private async Task RefreshFilesAsync()
    {
        if (ViewModel is { } viewModel)
        {
            await Task.WhenAll(viewModel.Start.RefreshPlacesAsync(), viewModel.HasArchive ? Task.CompletedTask : viewModel.Start.RefreshAsync());
        }
    }

    private void UpdateSelection()
    {
        if (ViewModel is { } viewModel)
        {
            viewModel.SelectedItems = [.. ItemsGrid.SelectedItems.OfType<ArchiveNode>()];
        }
    }

    private void OnGridDoubleTapped(object? sender, TappedEventArgs e)
    {
        // Ignore double clicks on headers and scroll bars.
        if ((e.Source as Visual)?.FindAncestorOfType<DataGridRow>(includeSelf: true)?.DataContext is ArchiveNode node)
        {
            Open(node);
        }
    }

    private void OnPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        if (ViewModel is not { } viewModel)
        {
            return;
        }

        KeyModifiers command = OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;
        if (_menu?.HandleKey(e) == true)
        {
            e.Handled = true;
        }
        else if (e.Key is Key.Enter or Key.Escape && AddressBox.IsKeyboardFocusWithin)
        {
            Execute(e.Key == Key.Enter ? viewModel.GoToAddressCommand : viewModel.CancelAddressCommand, null, e);
        }
        else if (e.Key == Key.Escape && viewModel.IsBusy)
        {
            Execute(viewModel.CancelCommand, null, e);
        }
        else if (e.Key == Key.Escape && SearchBox.IsKeyboardFocusWithin)
        {
            viewModel.SearchText = string.Empty;
            ItemsGrid.Focus();
            e.Handled = true;
        }
        else if ((ItemsGrid.IsKeyboardFocusWithin || DiskView.Grid.IsKeyboardFocusWithin) && FindListCommand(viewModel, e, command) is { } listCommand)
        {
            Execute(listCommand, null, e);
        }
        else if (ItemsGrid.IsKeyboardFocusWithin)
        {
            if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None && ItemsGrid.SelectedItem is ArchiveNode node)
            {
                Open(node);
                e.Handled = true;
            }
            else if (e.Key == Key.Delete || (e.Key == Key.Back && e.KeyModifiers == command))
            {
                Execute(viewModel.DeleteCommand, null, e);
            }
            else if (e.Key == Key.F2)
            {
                Execute(viewModel.RenameCommand, null, e);
            }
            else if (e.Key == Key.Back || (e.Key == Key.Up && e.KeyModifiers == command))
            {
                Execute(viewModel.GoUpCommand, null, e);
            }
        }
    }

    /// <summary>Keys that do the same in both lists.</summary>
    private static System.Windows.Input.ICommand? FindListCommand(MainWindowViewModel viewModel, KeyEventArgs e, KeyModifiers command) =>
        (e.Key, e.KeyModifiers) switch
        {
            (Key.Space, KeyModifiers.None) => viewModel.PreviewCommand,
            (Key.Enter, KeyModifiers.Alt) => viewModel.ShowPropertiesCommand,
            (Key.C, var keys) when keys == command => viewModel.CopyCommand,
            (Key.V, var keys) when keys == command => viewModel.PasteCommand,
            _ => null,
        };

    private void Open(ArchiveNode node)
    {
        if (ViewModel is { } viewModel && viewModel.OpenItemCommand.CanExecute(node))
        {
            viewModel.OpenItemCommand.Execute(node);
            ItemsGrid.Focus();
        }
    }

    private void OnOpenSelected(object? sender, RoutedEventArgs e)
    {
        if (ItemsGrid.SelectedItem is ArchiveNode node)
        {
            Open(node);
        }
    }

    private static void Execute(System.Windows.Input.ICommand command, object? parameter, KeyEventArgs e)
    {
        if (command.CanExecute(parameter))
        {
            command.Execute(parameter);
        }

        e.Handled = true;
    }

    private void OnDragOver(object? sender, DragEventArgs e)
    {
        bool accept = !DragOut.IsActive && ViewModel is { IsBusy: false } && e.DataTransfer.Contains(DataFormat.File);
        bool open = IsOverOpen(e);
        // What cannot be opened has one place to go, so there is no second one to miss.
        DropOpen.IsVisible = CanOpen(e);
        DropOpenText.Text = LocalPaths(e).Length > 1 ? Tr.Get("ribbon.buttons.extractAll") : Tr.Get("pages.explorer.menu.openAsArchive");
        Grid.SetColumn(DropAdd, DropOpen.IsVisible ? 1 : 0);
        Grid.SetColumnSpan(DropAdd, DropOpen.IsVisible ? 1 : 2);
        DropOpen.Classes.Set("target", open);
        DropAdd.Classes.Set("target", !open);
        DropHint.IsVisible = accept;
        e.DragEffects = accept ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private async void OnDrop(object? sender, DragEventArgs e)
    {
        DropHint.IsVisible = false;
        e.Handled = true;
        string[] paths = LocalPaths(e);
        if (DragOut.IsActive || paths.Length == 0 || ViewModel is not { } viewModel)
        {
            return;
        }

        if (IsOverOpen(e))
        {
            await viewModel.OpenPathsAsync(paths);
        }
        else
        {
            await viewModel.AddOrCompressAsync(paths);
        }
    }

    /// <summary>Any single file can be an archive to open. Folders and mixed files are always added.</summary>
    private bool CanOpen(DragEventArgs e) => ViewModel?.CanOpen(LocalPaths(e)) == true;

    private bool IsOverOpen(DragEventArgs e) => CanOpen(e) && e.GetPosition(this).X < Bounds.Width / 2;

    private static string[] LocalPaths(DragEventArgs e) =>
        [.. (e.DataTransfer.TryGetFiles() ?? []).Select(f => f.TryGetLocalPath()).OfType<string>()];
}