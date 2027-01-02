using System.Globalization;

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;

using PituZip.App.Models;
using PituZip.App.Services;

namespace PituZip.App.Views;

/// <summary>
/// Shows a text, a picture, the files of an archive, or the bytes of any other file, and goes through the files beside it. Its
/// result is a <see cref="PreviewAnswer"/> if the user wants to open the file with an app, or null.
/// </summary>
public sealed partial class PreviewDialog : Window
{
    private const double ZoomStep = 1.25;
    private const double MinZoom = 0.05;
    private const double MaxZoom = 16;

    private readonly PreviewSession _session;
    private FilePreview _preview;
    private int _index;
    private int _wanted;
    private bool _isLoading;
    private bool _isClosed;

    // Screen pixels per pixel of the picture. Null shows all of it, but never larger than it is.
    private double? _zoom;
    private (Point Pointer, Vector Offset)? _drag;

    /// <summary>Creates an empty dialog for the previewer.</summary>
    public PreviewDialog() : this(new FilePreview(string.Empty, PreviewKind.Message, string.Empty)) { }

    /// <summary>Creates the dialog for one file.</summary>
    public PreviewDialog(FilePreview preview)
        : this(new PreviewSession([preview.Name], 0, preview, _ => Task.FromResult<FilePreview?>(null), () => { })) { }

    /// <summary>Creates the dialog. It disposes the pictures.</summary>
    public PreviewDialog(PreviewSession session)
    {
        InitializeComponent();
        _session = session;
        _preview = session.First;
        _index = _wanted = session.Index;
        NavigationPanel.IsVisible = session.Names.Count > 1;
        PictureArea.SizeChanged += (_, _) => ApplyZoom();
        PictureArea.AddHandler(PointerWheelChangedEvent, OnWheel, RoutingStrategies.Tunnel);
        PictureArea.PointerPressed += OnPicturePressed;
        PictureArea.PointerMoved += OnPictureMoved;
        PictureArea.PointerReleased += (_, _) => StopDragging();
        PictureArea.DoubleTapped += (_, _) => SetZoom(_zoom is null ? 1 : null);
        PictureArea.AddHandler(PointerTouchPadGestureMagnifyEvent, (_, e) => ZoomAround(Zoom * (1 + e.Delta.X), e.GetPosition(PictureArea)));

        // Tunnel, because the lists use the arrow keys too.
        AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);
        ShowPreview();
    }

    /// <summary>The selected lines, or all of them, in the order of the file.</summary>
    internal string SelectedText => string.Join(Environment.NewLine, LineList.Selection.SelectedIndexes is { Count: > 0 } selected
        ? selected.Order().Select(i => _preview.Lines[i]) : _preview.Lines);

    /// <summary>The zoom in use, also if it is the one that shows the whole picture.</summary>
    internal double Zoom => _zoom ?? FittingZoom();

    /// <inheritdoc />
    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        _isClosed = true;
        if (_isLoading)
        {
            _session.Cancel();
        }

        Picture.Source = null;
        _preview.Image?.Dispose();
    }

    private void ShowPreview()
    {
        FilePreview preview = _preview;
        bool hasLines = preview.Kind is PreviewKind.Text or PreviewKind.Bytes;
        Title = preview.Name;
        InfoText.Text = preview.Kind == PreviewKind.Message ? null : preview.Info;
        ToolTip.SetTip(InfoText, InfoText.Text);
        MessageText.Text = preview.Kind == PreviewKind.Message ? preview.Info : null;
        LineList.ItemsSource = preview.Lines;
        LineList.IsVisible = hasLines;
        LineList.ScrollIntoView(0);
        CopyButton.IsVisible = hasLines;
        Picture.Source = preview.Image;
        PictureArea.IsVisible = ZoomPanel.IsVisible = preview.Image is not null;
        FileGrid.ItemsSource = preview.Files;
        FileGrid.IsVisible = preview.Kind == PreviewKind.Archive;
        SetZoom(null);
        ShowApps();
        UpdateNavigation();
    }

    private void ShowApps()
    {
        IReadOnlyList<SystemApp> apps = SystemApps.For(_preview.Name);
        OpenButton.Content = apps is [var usual, ..] ? Tr.Get("dialogs.preview.buttons.openIn", usual.Name) : Tr.Get("common.actions.openInDefaultApp");
        var menu = new MenuFlyout { Placement = PlacementMode.TopEdgeAlignedRight };
        foreach (SystemApp app in apps.Skip(1))
        {
            // An underscore would mark the next letter as a shortcut key.
            var item = new MenuItem { Header = app.Name.Replace("_", "__") };
            item.Click += (_, _) => Close(new PreviewAnswer(_index, UseDefaultApp: false, app));
            menu.Items.Add(item);
        }

        if (apps.Count > 1)
        {
            menu.Items.Add(new Separator());
        }

        var other = new MenuItem { Header = Tr.Get("dialogs.preview.buttons.chooseApp") };
        other.Click += (_, _) => Close(new PreviewAnswer(_index, UseDefaultApp: false));
        menu.Items.Add(other);
        OpenButton.Flyout = menu;
    }

    private void UpdateNavigation()
    {
        PositionText.Text = Tr.Get("common.phrases.partOf", _wanted + 1, _session.Names.Count);
        PreviousButton.IsEnabled = _wanted > 0;
        NextButton.IsEnabled = _wanted < _session.Names.Count - 1;
        LoadingBar.IsVisible = _isLoading;
        // It would open the file that is still shown, not the one that the numbers say.
        OpenButton.IsEnabled = !_isLoading;
    }

    /// <summary>Goes to another file. While one is read, only the last wish counts.</summary>
    internal async Task MoveAsync(int step)
    {
        int wanted = _wanted + step;
        if (wanted < 0 || wanted >= _session.Names.Count)
        {
            return;
        }

        _wanted = wanted;
        if (_isLoading)
        {
            _session.Cancel();
            UpdateNavigation();
            return;
        }

        _isLoading = true;
        while (_wanted != _index && !_isClosed)
        {
            int number = _wanted;
            UpdateNavigation();
            FilePreview? loaded = await _session.LoadAsync(number);
            if (_isClosed || number != _wanted)
            {
                loaded?.Image?.Dispose();
                continue;
            }

            Picture.Source = null;
            _preview.Image?.Dispose();
            _preview = loaded ?? new FilePreview(_session.Names[number], PreviewKind.Message, Tr.Get("dialogs.preview.messages.failed"));
            _index = number;
            ShowPreview();
        }

        _isLoading = false;
        if (!_isClosed)
        {
            UpdateNavigation();
        }
    }

    private double FittingZoom()
    {
        double scale = RenderScaling;
        Size area = PictureArea.Bounds.Size;
        return _preview.Image is null || area.Width <= 0 || area.Height <= 0 ? 1
            : Math.Min(1, Math.Min(area.Width * scale / _preview.PixelSize.Width, area.Height * scale / _preview.PixelSize.Height));
    }

    private void SetZoom(double? zoom)
    {
        _zoom = zoom is { } value ? Math.Clamp(value, MinZoom, MaxZoom) : null;
        ApplyZoom();
    }

    private void ApplyZoom()
    {
        if (_preview.Image is null)
        {
            return;
        }

        double zoom = Zoom;
        Picture.Width = _preview.PixelSize.Width * zoom / RenderScaling;
        Picture.Height = _preview.PixelSize.Height * zoom / RenderScaling;
        ZoomText.Content = zoom.ToString("P0", CultureInfo.CurrentCulture);
        FitButton.IsChecked = _zoom is null;
        ZoomOutButton.IsEnabled = zoom > MinZoom;
        ZoomInButton.IsEnabled = zoom < MaxZoom;
        PictureArea.Cursor = _zoom is null ? null : new Cursor(StandardCursorType.SizeAll);
    }

    /// <summary>Changes the zoom so that what is at a point stays there.</summary>
    private void ZoomAround(double zoom, Point point)
    {
        double before = Zoom;
        Vector offset = PictureArea.Offset;
        SetZoom(zoom);
        PictureArea.UpdateLayout();
        double change = Zoom / before;
        PictureArea.Offset = new Vector((offset.X + point.X) * change - point.X, (offset.Y + point.Y) * change - point.Y);
    }

    private void ZoomBy(double factor) => ZoomAround(Zoom * factor, new Point(PictureArea.Bounds.Width / 2, PictureArea.Bounds.Height / 2));

    private void OnWheel(object? sender, PointerWheelEventArgs e)
    {
        if (e.KeyModifiers == (OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control) && e.Delta.Y != 0)
        {
            ZoomAround(Zoom * Math.Pow(ZoomStep, Math.Clamp(e.Delta.Y, -1, 1)), e.GetPosition(PictureArea));
            e.Handled = true;
        }
    }

    private void OnPicturePressed(object? sender, PointerPressedEventArgs e)
    {
        if (_zoom is not null && e.GetCurrentPoint(PictureArea).Properties.IsLeftButtonPressed)
        {
            _drag = (e.GetPosition(PictureArea), PictureArea.Offset);
        }
    }

    private void OnPictureMoved(object? sender, PointerEventArgs e)
    {
        if (_drag is { } drag)
        {
            PictureArea.Offset = drag.Offset + (drag.Pointer - e.GetPosition(PictureArea));
        }
    }

    private void StopDragging() => _drag = null;

    private void OnPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.C && e.KeyModifiers == (OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control) && CopyButton.IsVisible)
        {
            OnCopy(this, e);
            e.Handled = true;
        }
        else if (e.KeyModifiers is KeyModifiers.None or KeyModifiers.Shift)
        {
            e.Handled = true;
            switch (e.Key)
            {
                case Key.Left:
                    _ = MoveAsync(-1);
                    break;
                case Key.Right:
                    _ = MoveAsync(1);
                    break;
                case Key.OemPlus or Key.Add when ZoomPanel.IsVisible:
                    ZoomBy(ZoomStep);
                    break;
                case Key.OemMinus or Key.Subtract when ZoomPanel.IsVisible:
                    ZoomBy(1 / ZoomStep);
                    break;
                case Key.D0 or Key.NumPad0 when ZoomPanel.IsVisible:
                    SetZoom(null);
                    break;
                case Key.D1 or Key.NumPad1 when ZoomPanel.IsVisible:
                    SetZoom(1);
                    break;
                default:
                    e.Handled = false;
                    break;
            }
        }
    }

    private void OnPrevious(object? sender, RoutedEventArgs e) => _ = MoveAsync(-1);

    private void OnNext(object? sender, RoutedEventArgs e) => _ = MoveAsync(1);

    private void OnZoomIn(object? sender, RoutedEventArgs e) => ZoomBy(ZoomStep);

    private void OnZoomOut(object? sender, RoutedEventArgs e) => ZoomBy(1 / ZoomStep);

    private void OnActualSize(object? sender, RoutedEventArgs e) => SetZoom(1);

    // Clicking it again keeps the whole picture.
    private void OnFit(object? sender, RoutedEventArgs e) => SetZoom(null);

    private async void OnCopy(object? sender, RoutedEventArgs e) => await (Clipboard?.SetTextAsync(SelectedText) ?? Task.CompletedTask);

    private void OnOpen(object? sender, RoutedEventArgs e) => Close(new PreviewAnswer(_index, UseDefaultApp: true));

    private void OnClose(object? sender, RoutedEventArgs e) => Close(null);
}