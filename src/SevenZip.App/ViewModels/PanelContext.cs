using SevenZip.Plugins;

namespace SevenZip.App.ViewModels;

/// <summary>Shows side panels of plugins what is open and selected.</summary>
internal sealed class PanelContext : IPanelContext
{
    private readonly MainWindowViewModel _viewModel;

    public PanelContext(MainWindowViewModel viewModel)
    {
        _viewModel = viewModel;
        viewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(MainWindowViewModel.CurrentFolder) or nameof(MainWindowViewModel.SelectedItems))
            {
                RaiseChanged();
            }
        };
    }

    public event EventHandler? Changed;

    public IArchiveItem? CurrentFolder => _viewModel.CurrentFolder;

    public IReadOnlyList<IArchiveItem> Selection => _viewModel.SelectedItems;

    private void RaiseChanged()
    {
        foreach (EventHandler handler in Changed?.GetInvocationList().Cast<EventHandler>() ?? [])
        {
            try
            {
                handler(this, EventArgs.Empty);
            }
            catch (Exception)
            {
                // The code of one plugin must not stop the app or the others.
            }
        }
    }
}