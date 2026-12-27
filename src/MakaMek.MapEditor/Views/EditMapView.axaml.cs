using System.ComponentModel;
using AsyncAwaitBestPractices;
using Avalonia;
using Avalonia.Interactivity;
using Microsoft.Extensions.Logging;
using Sanet.Localization;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.MapEditor.Models;
using Sanet.MakaMek.MapEditor.ViewModels;
using Sanet.MakaMek.Presentation.Models.Highlights;
using Sanet.MVVM.Views.Avalonia;

namespace Sanet.MakaMek.MapEditor.Views;

public partial class EditMapView : BaseView<EditMapViewModel>
{
    private HexCoordinates? _selectedHexCoords;

    public EditMapView()
    {
        InitializeComponent();
    }

    private EditMapViewModel? _subscribedViewModel;

    protected override void OnViewModelSet()
    {
        base.OnViewModelSet();
        UnsubscribeFromViewModel();
        if (ViewModel == null) return;
        ViewModel.CaptureMap = CaptureViewMap;
        SubscribeToViewModel();
        RenderMap();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        SubscribeToViewModel();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        UnsubscribeFromViewModel();
        base.OnDetachedFromVisualTree(e);
    }

    private void SubscribeToViewModel()
    {
        if (ViewModel == null || ReferenceEquals(_subscribedViewModel, ViewModel)) return;
        UnsubscribeFromViewModel();
        _subscribedViewModel = ViewModel;
        ViewModel.PropertyChanged += ViewModel_PropertyChanged;
        ViewModel.HexUpdated += OnHexUpdated;
        SettingsPanelControl.ExportPdfClicked += OnExportPdfClicked;
    }

    private void UnsubscribeFromViewModel()
    {
        if (_subscribedViewModel != null)
        {
            _subscribedViewModel.PropertyChanged -= ViewModel_PropertyChanged;
            _subscribedViewModel.HexUpdated -= OnHexUpdated;
        }
        _subscribedViewModel = null;
        SettingsPanelControl.ExportPdfClicked -= OnExportPdfClicked;
    }

    private void OnHexUpdated(Hex hex)
    {
        RefreshHex(hex);
    }

    private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(EditMapViewModel.Map))
        {
            RenderMap();
        }
        else if (e.PropertyName == nameof(EditMapViewModel.HexConfiguration))
        {
            if (ViewModel?.HexConfiguration != null)
            {
                var config = ViewModel.HexConfiguration.ToConfiguration();
                MapCanvas.UpdateHexConfiguration(config);
            }
        }
        else if (e.PropertyName == nameof(EditMapViewModel.ActiveEditMode))
        {
            ClearSelectionOutline();
        }
        else if (e.PropertyName == nameof(EditMapViewModel.IsHexInfoVisible))
        {
            if (ViewModel?.IsHexInfoVisible == false)
                ClearSelectionOutline();
        }
    }

    private HexRenderData BuildHexRenderData(Hex hex)
    {
        if (ViewModel?.TerrainBitmaskService == null || ViewModel.Map == null)
        {
            var edges = ViewModel?.Map?.GetHexEdges(hex.Coordinates) ?? [];
            return new HexRenderData(hex, edges, null, null);
        }
        return ViewModel.TerrainBitmaskService.CreateHexRenderData(ViewModel.Map, hex.Coordinates);
    }

    private void RenderMap()
    {
        if (ViewModel?.Map == null || ViewModel.Scheduler == null) return;
        var map = ViewModel.Map;

        var hexData = new List<HexRenderData>();
        var maxH = 0d;
        var maxV = 0d;

        foreach (var hex in map.GetHexes())
        {
            hexData.Add(BuildHexRenderData(hex));
            if (hex.Coordinates.H > maxH) maxH = hex.Coordinates.H;
            if (hex.Coordinates.V > maxV) maxV = hex.Coordinates.V;
        }

        UpdateCanvasExtent(maxH, maxV);

        var config = ViewModel.HexConfiguration.ToConfiguration();
        MapCanvas.SetHexData(
            hexData,
            config,
            ViewModel.Logger,
            ViewModel.AssetService,
            ViewModel.LocalizationService,
            ViewModel.Scheduler,
            resourcesLocator: MapCanvas.ResourcesLocator,
            renderDataFactory: coordinates => map.GetHex(coordinates) is { } hex
                ? BuildHexRenderData(hex)
                : null);

        if (_selectedHexCoords is { } selectedCoordinates)
        {
            if (map.GetHex(selectedCoordinates) != null)
                ShowSelectionOutline(selectedCoordinates);
            else
                ClearSelectionOutline();
        }

        MapCanvas.PrefetchAllBitmapsAsync()
            .SafeFireAndForget(LogPrefetchFailed);
    }

    private void LogPrefetchFailed(Exception exception) =>
        ViewModel?.Logger.Log<object>(
            LogLevel.Error,
            default,
            "Failed to prefetch map bitmaps",
            exception,
            static (state, _) => state.ToString() ?? string.Empty);

    private void UpdateCanvasExtent(double maxH, double maxV)
    {
        var width = maxH + 2 * HexCoordinatesPixelExtensions.HexWidth;
        var height = maxV + 3 * HexCoordinatesPixelExtensions.HexHeight;
        if (!MapCanvas.Width.Equals(width)) MapCanvas.Width = width;
        if (!MapCanvas.Height.Equals(height)) MapCanvas.Height = height;
        MapCanvas.SetLayerExtent(width, height);
    }

    private async Task<(byte[] PngBytes, int WidthPixels, int HeightPixels)> CaptureViewMap()
    {
        await MapCanvas.PrefetchAllBitmapsAsync();
        var pngBytes = await MapCanvas.ToPng();
        return (pngBytes, (int)MapCanvas.Width, (int)MapCanvas.Height);
    }

    private void OnExportPdfClicked(object? sender, RoutedEventArgs e)
    {
        if (double.IsNaN(MapCanvas.Width) || double.IsNaN(MapCanvas.Height))
            return;
        ViewModel?.ExportMapAsPdf().SafeFireAndForget();
    }

    private void RefreshHex(Hex hex)
    {
        if (ViewModel?.Map == null) return;
        var map = ViewModel.Map;
        var coords = hex.Coordinates;
        var changed = new List<HexRenderData>();

        if (map.GetHex(coords) is { } currentHex)
            changed.Add(BuildHexRenderData(currentHex));

        foreach (var neighborCoords in coords.GetAllNeighbours())
        {
            if (!map.IsOnMap(neighborCoords)) continue;
            if (map.GetHex(neighborCoords) is { } neighborHex)
                changed.Add(BuildHexRenderData(neighborHex));
        }

        if (changed.Count > 0)
            MapCanvas.UpdateHexEntries(changed);
    }

    private void MapCanvas_OnContentClicked(object? sender, Point clickedPosition)
    {
        if (ViewModel?.Map == null) return;

        var coords = HexCoordinatesPixelExtensions.FromPixel(clickedPosition.X, clickedPosition.Y);
        var hex = ViewModel.Map.GetHex(coords);

        if (hex == null)
        {
            if (ViewModel.ActiveEditMode == ToolType.Cursor)
                ViewModel.IsHexInfoVisible = false;
            ClearSelectionOutline();
            return;
        }

        if (ViewModel.ActiveEditMode == ToolType.Cursor)
        {
            ViewModel.HandleHexSelection(hex);
            ShowSelectionOutline(coords);
            PositionHexInfoOverlay(clickedPosition);
            return;
        }

        var result = ViewModel.HandleHexSelection(hex);
        if (result != null)
            RefreshHex(result);
    }

    // Custom highlights use the renderer's white fallback, preserving the selection outline.
    private sealed record SelectionHighlight : IHexHighlightType
    {
        public int RenderOrder => 0;
        public string Name => nameof(SelectionHighlight);
        public string RegionKey => Name;
        public string Render(ILocalizationService localizationService) => string.Empty;
    }

    private void ShowSelectionOutline(HexCoordinates coords)
    {
        _selectedHexCoords = coords;
        MapCanvas.SetBoundaryOutlines(new Dictionary<HexCoordinates, HighlightBoundaryOutline>
        {
            [coords] = new HighlightBoundaryOutline(0b00111111, new SelectionHighlight(), 3.0)
        });
    }

    private void ClearSelectionOutline()
    {
        if (_selectedHexCoords == null) return;
        _selectedHexCoords = null;
        MapCanvas.SetBoundaryOutlines(null);
    }

    private void PositionHexInfoOverlay(Point clickedPosition)
    {
        var pointInView = MapCanvas.TranslatePoint(clickedPosition, this);
        if (!pointInView.HasValue) return;

        var cellWidth = RootGrid.ColumnDefinitions[0].ActualWidth;
        var cellHeight = RootGrid.RowDefinitions[0].ActualHeight;
        if (cellWidth == 0 || cellHeight == 0) return;

        var overlay = HexInfoOverlay;
        var overlaySize = overlay.Bounds;
        const double defaultWidth = 200;
        const double defaultHeight = 250;
        var ow = overlaySize.Width > 0 ? overlaySize.Width : defaultWidth;
        var oh = overlaySize.Height > 0 ? overlaySize.Height : defaultHeight;

        const double gap = 10;
        var px = pointInView.Value.X;
        var py = pointInView.Value.Y;

        double left;
        if (px + gap + ow <= cellWidth)
            left = px + gap;
        else
            left = Math.Max(0, px - gap - ow);

        double top;
        if (py + gap + oh <= cellHeight)
            top = py + gap;
        else
            top = Math.Max(0, py - gap - oh);

        overlay.Margin = new Thickness(left, top, 0, 0);
    }
}
