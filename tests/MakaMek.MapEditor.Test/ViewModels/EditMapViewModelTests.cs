using System.Collections.ObjectModel;
using System.Reactive.Concurrency;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Sanet.MakaMek.Assets.Services;
using Sanet.Localization;
using Sanet.MakaMek.Map.Data;
using Sanet.MakaMek.Map.Factories;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.Terrains;
using Sanet.MakaMek.Map.Services;
using Sanet.MakaMek.MapEditor.Models;
using Sanet.MakaMek.MapEditor.Services;
using Sanet.MakaMek.MapEditor.ViewModels;
using Sanet.MakaMek.Services;
using Sanet.MVVM.Core.Models;
using Sanet.MVVM.Core.Services;
using Shouldly;
using Xunit;

namespace MakaMek.MapEditor.Test.ViewModels;

public class EditMapViewModelTests
{
    private readonly IFileService _fileService = Substitute.For<IFileService>();
    private readonly IPdfExportService _pdfExportService = Substitute.For<IPdfExportService>();
    private readonly ITerrainAssetService _assetService = Substitute.For<ITerrainAssetService>();
    private readonly ILocalizationService _localizationService = Substitute.For<ILocalizationService>();
    private readonly EditMapViewModel _sut;
    private readonly ILogger<EditMapViewModel> _logger = Substitute.For<ILogger<EditMapViewModel>>();
    private readonly ITerrainBitmaskService _bitmaskService = Substitute.For<ITerrainBitmaskService>();
    private readonly IScheduler  _scheduler = ImmediateScheduler.Instance;
    private readonly INavigationService _navigationService = Substitute.For<INavigationService>();
    private readonly IBattleMapFactory _mapFactory = new BattleMapFactory();
    private readonly MapBiomeService _biomeService;

    public EditMapViewModelTests()
    {
        _localizationService.GetString(Arg.Any<string>()).Returns(callInfo => callInfo.Arg<string>());
        _biomeService = new MapBiomeService(_assetService, _mapFactory);
        _sut = new EditMapViewModel(_fileService,
            _pdfExportService,
            _assetService,
            _localizationService,
            _logger,
            _bitmaskService,
            _scheduler,
            _biomeService);
        _sut.SetNavigationService(_navigationService);
    }

    private static BattleMap CreateMap(int width, int height, string biome = BattleMapFactory.DefaultBiome) =>
        (BattleMap)new BattleMapFactory().CreateEmpty(width, height, biome);

    private static IBattleMap CreateExportMap()
    {
        var map = (BattleMap)new BattleMapFactory().CreateEmpty(4, 5, "test");
        var hex = new Hex(new HexCoordinates(2, 3));
        hex.AddTerrain(new ClearTerrain());
        map.AddHex(hex);
        return map;
    }

    private static void SelectHexViaCursor(EditMapViewModel sut, Hex hex)
    {
        sut.SelectedTool = new ToolItem("Cursor", ToolType.Cursor);
        sut.HandleHexSelection(hex);
    }

    [Fact]
    public void Map_DefaultValue_ShouldBeNull()
    {
        _sut.Map.ShouldBeNull();
    }

    [Fact]
    public void SelectedTerrain_DefaultValue_ShouldBeNull()
    {
        _sut.SelectedTerrain.ShouldBeNull();
    }

    [Fact]
    public void AvailableTerrains_ShouldBeEmpty_WhenNotInitialized()
    {
        _sut.AvailableTerrains.ShouldBeEmpty();
    }

    [Fact]
    public void Logger_ShouldBeAccessible()
    {
        _sut.Logger.ShouldBe(_logger);
    }

    [Fact]
    public void AssetService_ShouldBeAccessible()
    {
        _sut.AssetService.ShouldBe(_assetService);
    }

    [Fact]
    public void BitmaskService_ShouldBeSet()
    {
        _sut.TerrainBitmaskService.ShouldBe(_bitmaskService);
    }

    [Fact]
    public void LocalizationService_ShouldBeInitializedViaConstructor()
    {
        _sut.LocalizationService.ShouldNotBeNull();
        _sut.LocalizationService.ShouldBe(_localizationService);
    }

    [Fact]
    public void Scheduler_ShouldBeSet()
    {
        _sut.Scheduler.ShouldBe(_scheduler);
    }

    [Fact]
    public void Initialize_ShouldSetMap()
    {
        var map = CreateMap(1, 1);

        _sut.Initialize(map);

        _sut.Map.ShouldBe(map);
    }

    [Fact]
    public void Initialize_ShouldLoadTerrains()
    {
        var map = CreateMap(1, 1);

        _sut.Initialize(map);

        _sut.AvailableTerrains.ShouldNotBeEmpty();
    }

    [Fact]
    public void Initialize_ShouldSetFirstTerrainAsSelected()
    {
        var map = CreateMap(1, 1);

        _sut.Initialize(map);

        _sut.SelectedTerrain.ShouldNotBeNull();
        _sut.SelectedTerrain.ShouldBe(_sut.AvailableTerrains.First());
    }

    [Fact]
    public async Task Initialize_WhenPreviousHexWasSelected_ClearsSelectionAndDoesNotMutateOldHex()
    {
        var firstMap = CreateMap(3, 3);
        var selectedHex = new Hex(new HexCoordinates(1, 1));
        selectedHex.AddTerrain(new ClearTerrain());
        firstMap.AddHex(selectedHex);
        _sut.Initialize(firstMap);
        _sut.SelectedTool = _sut.AvailableTools.First(tool => tool.Type == ToolType.Cursor);
        _sut.HandleHexSelection(selectedHex);

        _sut.Initialize(CreateMap(3, 3));
        await _sut.RaiseLevelCommand.ExecuteAsync();

        _sut.HexViewModel.ShouldBeNull();
        _sut.IsHexInfoVisible.ShouldBeFalse();
        selectedHex.Level.ShouldBe(0);
    }

    [Fact]
    public void Initialize_ShouldLoadAllConcreteTerrainTypes()
    {
        var map = CreateMap(1, 1);

        _sut.Initialize(map);

        _sut.AvailableTerrains.Count.ShouldBeGreaterThan(0);
        _sut.AvailableTerrains.All(t => t.GetType().IsAbstract == false).ShouldBeTrue();
    }

    [Fact]
    public void SelectedTerrain_WhenSet_ShouldUpdateValue()
    {
        var map = CreateMap(1, 1);
        _sut.Initialize(map);
        var newTerrain = new ClearTerrain();

        _sut.SelectedTerrain = newTerrain;

        _sut.SelectedTerrain.ShouldBe(newTerrain);
    }

    [Fact]
    public void HandleHexSelection_WhenSelectedTerrainIsNull_ShouldNotModifyHex()
    {
        var hex = new Hex(new HexCoordinates(0, 0));
        var initialTerrain = new ClearTerrain();
        hex.AddTerrain(initialTerrain);
        _sut.SelectedTerrain = null;

        _sut.HandleHexSelection(hex);

        hex.GetTerrains().First().ShouldBe(initialTerrain);
    }

    [Fact]
    public void HandleHexSelection_ClearTerrain_ShouldReplaceAllWithClear()
    {
        var hex = new Hex(new HexCoordinates(0, 0));
        var terrain = new ClearTerrain();
        hex.AddTerrain(new LightWoodsTerrain());
        hex.AddTerrain(new WaterTerrain(-1));
        _sut.SelectedTerrain = terrain;

        _sut.HandleHexSelection(hex);

        hex.GetTerrains().Count().ShouldBe(1);
        hex.GetTerrains().First().ShouldBeOfType<ClearTerrain>();
    }

    [Fact]
    public async Task ExportMapCommand_WhenMapIsNull_ShouldNotSaveFile()
    {
        await _sut.ExportMapCommand.ExecuteAsync();

        await _fileService.DidNotReceive().SaveJsonFile(
            Arg.Any<string>(),
            Arg.Any<string>(),
            Arg.Any<string>());
    }

    [Fact]
    public async Task ExportMapCommand_WhenMapIsSet_ShouldConvertMapToData()
    {
        var map = CreateExportMap();
        _sut.Initialize(map);

        await _sut.ExportMapCommand.ExecuteAsync();

        await _fileService.Received(1).SaveJsonFile(
            Arg.Any<string>(),
            Arg.Any<string>(),
            Arg.Is<string>(content => content.Contains("\"HexData\"")));
    }

    [Fact]
    public async Task ExportMapCommand_WhenMapIsSet_ShouldSerializeToJson()
    {
        var map = CreateExportMap();
        _sut.Initialize(map);

        string? savedContent = null;
        await _fileService.SaveJsonFile(
            Arg.Any<string>(),
            Arg.Any<string>(),
            Arg.Do<string>(content => savedContent = content));

        await _sut.ExportMapCommand.ExecuteAsync();

        savedContent.ShouldNotBeNull();
        var deserializedData = JsonSerializer.Deserialize<BattleMapData>(savedContent);
        deserializedData.ShouldNotBeNull();
        deserializedData.Biome.ShouldBe("test");
        deserializedData.HexData.Count.ShouldBe(1);
        deserializedData.HexData[0].Coordinates.Q.ShouldBe(2);
        deserializedData.HexData[0].Coordinates.R.ShouldBe(3);
    }

    [Fact]
    public async Task ExportMapCommand_ShouldSaveWithCorrectParameters()
    {
        var map = CreateExportMap();
        _sut.Initialize(map);

        await _sut.ExportMapCommand.ExecuteAsync();

        await _fileService.Received(1).SaveJsonFile(
            _localizationService.GetString("EditMap_ExportMapDialogTitle"),
            "map.json",
            Arg.Any<string>());
    }

    [Fact]
    public async Task ExportMapCommand_ShouldSerializeWithIndentation()
    {
        var map = CreateExportMap();
        _sut.Initialize(map);

        string? savedContent = null;
        await _fileService.SaveJsonFile(
            Arg.Any<string>(),
            Arg.Any<string>(),
            Arg.Do<string>(content => savedContent = content));

        await _sut.ExportMapCommand.ExecuteAsync();

        savedContent.ShouldNotBeNull();
        savedContent.ShouldContain("\n");
    }

    [Fact]
    public async Task ExportMapAsPdf_ShouldCallGeneratePdfFromPngAsync()
    {
        var pngBytes = new byte[] { 1, 2, 3 };
        var width = 800;
        var height = 600;
        var pdfBytes = new byte[] { 4, 5, 6 };
        _pdfExportService.GeneratePdfFromPngAsync(pngBytes, width, height).Returns(pdfBytes);

        await _sut.ExportMapAsPdf(pngBytes, width, height);

        await _pdfExportService.Received(1).GeneratePdfFromPngAsync(pngBytes, width, height);
    }

    [Fact]
    public async Task ExportMapAsPdf_ShouldSaveWithCorrectParameters()
    {
        var pngBytes = new byte[] { 1, 2, 3 };
        const int width = 800;
        const int height = 600;
        var pdfBytes = new byte[] { 4, 5, 6 };
        _pdfExportService.GeneratePdfFromPngAsync(pngBytes, width, height).Returns(pdfBytes);

        await _sut.ExportMapAsPdf(pngBytes, width, height);

        await _fileService.Received(1).SaveBinaryFile(
            _localizationService.GetString("EditMap_ExportPdfDialogTitle"),
            "map.pdf",
            pdfBytes,
            "pdf",
            _localizationService.GetString("EditMap_PdfFilesFilter"));
    }

    [Fact]
    public async Task ExportMapAsPdf_WhenPdfGenerationFails_ShouldLogError()
    {
        var pngBytes = new byte[] { 1, 2, 3 };
        const int width = 800;
        const int height = 600;
        var exception = new InvalidOperationException("PDF generation failed");
        _pdfExportService.GeneratePdfFromPngAsync(pngBytes, width, height).Returns<Task<byte[]>>(_ => throw exception);

        await _sut.ExportMapAsPdf(pngBytes, width, height);

        _logger.Received(1).Log(
            LogLevel.Error,
            Arg.Any<EventId>(),
            Arg.Is<object>(o => o.ToString()!.Contains("Failed to export PDF")),
            exception,
            Arg.Any<Func<object, Exception?, string>>());
    }

    // --- ExportMapAsPdf() parameterless overload tests ---
    [Fact]
    public async Task ExportMapAsPdf_WhenCaptureMapIsNull_ShouldNotCallPdfExportService()
    {
        _sut.CaptureMap = null;

        await _sut.ExportMapAsPdf();

        await _pdfExportService.DidNotReceive().GeneratePdfFromPngAsync(
            Arg.Any<byte[]>(), Arg.Any<int>(), Arg.Any<int>());
    }

    [Fact]
    public async Task ExportMapAsPdf_WhenCaptureMapIsNull_ShouldNotCallFileService()
    {
        _sut.CaptureMap = null;

        await _sut.ExportMapAsPdf();

        await _fileService.DidNotReceive().SaveBinaryFile(
            Arg.Any<string>(), Arg.Any<string>(), Arg.Any<byte[]>(),
            Arg.Any<string>(), Arg.Any<string>());
    }

    [Fact]
    public async Task ExportMapAsPdf_WithCaptureMap_ShouldCallCaptureMap()
    {
        var pngBytes = new byte[] { 1, 2, 3 };
        var pdfBytes = new byte[] { 4, 5, 6 };
        _pdfExportService.GeneratePdfFromPngAsync(pngBytes, 800, 600).Returns(pdfBytes);
        var captureMapCalled = false;
        _sut.CaptureMap = () =>
        {
            captureMapCalled = true;
            return Task.FromResult((pngBytes, 800, 600));
        };

        await _sut.ExportMapAsPdf();

        captureMapCalled.ShouldBeTrue();
    }

    [Fact]
    public async Task ExportMapAsPdf_WithCaptureMap_ShouldPassCorrectParametersToPdfExport()
    {
        var pngBytes = new byte[] { 1, 2, 3 };
        var pdfBytes = new byte[] { 4, 5, 6 };
        _pdfExportService.GeneratePdfFromPngAsync(pngBytes, 1024, 768).Returns(pdfBytes);
        _sut.CaptureMap = () => Task.FromResult((pngBytes, 1024, 768));

        await _sut.ExportMapAsPdf();

        await _pdfExportService.Received(1).GeneratePdfFromPngAsync(pngBytes, 1024, 768);
    }

    [Fact]
    public async Task ExportMapAsPdf_WithCaptureMap_ShouldSaveGeneratedPdf()
    {
        var pngBytes = new byte[] { 1, 2, 3 };
        var pdfBytes = new byte[] { 4, 5, 6 };
        _pdfExportService.GeneratePdfFromPngAsync(pngBytes, 800, 600).Returns(pdfBytes);
        _sut.CaptureMap = () => Task.FromResult((pngBytes, 800, 600));

        await _sut.ExportMapAsPdf();

        await _fileService.Received(1).SaveBinaryFile(
            _localizationService.GetString("EditMap_ExportPdfDialogTitle"),
            "map.pdf",
            pdfBytes,
            "pdf",
            _localizationService.GetString("EditMap_PdfFilesFilter"));
    }

    [Fact]
    public async Task ExportMapAsPdf_WhenCaptureMapThrows_ShouldLogError()
    {
        var exception = new InvalidOperationException("Capture failed");
        _sut.CaptureMap = () => throw exception;

        await _sut.ExportMapAsPdf();

        _logger.Received(1).Log(
            LogLevel.Error,
            Arg.Any<EventId>(),
            Arg.Is<object>(o => o.ToString()!.Contains("Failed to capture and export map as PDF")),
            exception,
            Arg.Any<Func<object, Exception?, string>>());
    }

    [Fact]
    public void AvailableTerrains_ShouldBeObservableCollection()
    {
        _sut.AvailableTerrains.ShouldBeOfType<ObservableCollection<Terrain>>();
    }

    [Fact]
    public void HandleHexSelection_WithMultipleCalls_ShouldUpdateHexEachTime()
    {
        var hex1 = new Hex(new HexCoordinates(0, 0));
        var hex2 = new Hex(new HexCoordinates(1, 1));
        var initialTerrain = new LightWoodsTerrain();
        hex1.AddTerrain(initialTerrain);
        hex2.AddTerrain(initialTerrain);
        var terrain = new ClearTerrain();
        _sut.SelectedTerrain = terrain;

        _sut.HandleHexSelection(hex1);
        _sut.HandleHexSelection(hex2);

        hex1.GetTerrains().First().ShouldBeOfType<ClearTerrain>();
        hex2.GetTerrains().First().ShouldBeOfType<ClearTerrain>();
    }

    [Fact]
    public void ActiveEditMode_DefaultValue_ShouldBeTerrain()
    {
        _sut.ActiveEditMode.ShouldBe(ToolType.Terrain);
    }

    [Fact]
    public void HandleHexSelection_InTerrainMode_ShouldReturnHex()
    {
        var hex = new Hex(new HexCoordinates(0, 0));
        _sut.SelectedTerrain = new ClearTerrain();

        var result = _sut.HandleHexSelection(hex);

        result.ShouldNotBeNull();
        result.ShouldBe(hex);
    }

    [Fact]
    public void HandleHexSelection_WithInvalidEditMode_ShouldReturnNull()
    {
        var hex = new Hex(new HexCoordinates(0, 0));
        var propertyInfo = typeof(EditMapViewModel).GetProperty(nameof(EditMapViewModel.ActiveEditMode));
        propertyInfo?.SetValue(_sut, (ToolType)999);

        var result = _sut.HandleHexSelection(hex);

        result.ShouldBeNull();
    }

    // --- AvailableTools / SelectedTool tests ---
    [Fact]
    public void AvailableTools_DefaultValue_ShouldBeEmpty()
    {
        _sut.AvailableTools.ShouldBeEmpty();
    }

    [Fact]
    public void Initialize_ShouldPopulateAvailableToolsWithCursorAndTerrains()
    {
        var map = CreateMap(1, 1);

        _sut.Initialize(map);

        _sut.AvailableTools.ShouldNotBeEmpty();
        _sut.AvailableTools.Count.ShouldBe(_sut.AvailableTerrains.Count + 1 + 5);
        _sut.AvailableTools.Count(t => t.Type == ToolType.Cursor).ShouldBe(1);
        _sut.AvailableTools.Count(t => t.Type == ToolType.RaiseLevel).ShouldBe(1);
        _sut.AvailableTools.Count(t => t.Type == ToolType.LowerLevel).ShouldBe(1);
        _sut.AvailableTools.Count(t => t.Type == ToolType.IncreaseWaterDepth).ShouldBe(1);
        _sut.AvailableTools.Count(t => t.Type == ToolType.DecreaseWaterDepth).ShouldBe(1);
    }

    [Fact]
    public void SelectedTool_DefaultValue_ShouldBeNull()
    {
        _sut.SelectedTool.ShouldBeNull();
    }

    [Fact]
    public void Initialize_ShouldSetSelectedToolToFirstTerrainTool()
    {
        var map = CreateMap(1, 1);

        _sut.Initialize(map);

        _sut.SelectedTool.ShouldNotBeNull();
        _sut.SelectedTool.Type.ShouldBe(ToolType.Terrain);
        _sut.SelectedTool.Terrain.ShouldBe(_sut.SelectedTerrain);
    }

    [Fact]
    public void SelectedTool_WhenSetToTerrain_ShouldSetSelectedTerrainAndTerrainMode()
    {
        var map = CreateMap(1, 1);
        _sut.Initialize(map);
        var terrainTool = _sut.AvailableTools.First(t => t.Type == ToolType.Terrain);

        _sut.SelectedTool = terrainTool;

        _sut.ActiveEditMode.ShouldBe(ToolType.Terrain);
        _sut.SelectedTerrain.ShouldBe(terrainTool.Terrain);
    }

    // --- Level Popup Command Tests ---
    [Fact]
    public async Task RaiseLevelCommand_WhenHexSelected_ShouldIncreaseLevel()
    {
        var map = CreateMap(3, 3);
        var hex = new Hex(new HexCoordinates(1, 1), level: 2);
        hex.AddTerrain(new ClearTerrain());
        map.AddHex(hex);
        _sut.Initialize(map);
        SelectHexViaCursor(_sut, hex);

        await _sut.RaiseLevelCommand.ExecuteAsync();

        var mapHex = map.GetHex(new HexCoordinates(1, 1));
        mapHex.ShouldNotBeNull();
        mapHex.Level.ShouldBe(3);
        _sut.HexViewModel.ShouldNotBeNull();
        _sut.HexViewModel.Level.ShouldBe(3);
    }

    [Fact]
    public async Task RaiseLevelCommand_ShouldPreserveTerrains()
    {
        var map = CreateMap(3, 3);
        var hex = new Hex(new HexCoordinates(1, 1), level: 0);
        hex.AddTerrain(new LightWoodsTerrain());
        map.AddHex(hex);
        _sut.Initialize(map);
        SelectHexViaCursor(_sut, hex);

        await _sut.RaiseLevelCommand.ExecuteAsync();

        var mapHex = map.GetHex(new HexCoordinates(1, 1));
        mapHex.ShouldNotBeNull();
        mapHex.GetTerrains().ShouldContain(t => t is LightWoodsTerrain);
    }

    [Fact]
    public async Task LowerLevelCommand_WhenHexSelected_ShouldDecreaseLevel()
    {
        var map = CreateMap(3, 3);
        var hex = new Hex(new HexCoordinates(1, 1), level: 2);
        hex.AddTerrain(new ClearTerrain());
        map.AddHex(hex);
        _sut.Initialize(map);
        SelectHexViaCursor(_sut, hex);

        await _sut.LowerLevelCommand.ExecuteAsync();

        var mapHex = map.GetHex(new HexCoordinates(1, 1));
        mapHex.ShouldNotBeNull();
        mapHex.Level.ShouldBe(1);
    }

    [Fact]
    public async Task LowerLevelCommand_WhenLevelIsZero_ShouldCreateNegativeLevel()
    {
        var map = CreateMap(3, 3);
        var hex = new Hex(new HexCoordinates(1, 1), level: 0);
        map.AddHex(hex);
        _sut.Initialize(map);
        SelectHexViaCursor(_sut, hex);

        await _sut.LowerLevelCommand.ExecuteAsync();

        var mapHex = map.GetHex(new HexCoordinates(1, 1));
        mapHex.ShouldNotBeNull();
        mapHex.Level.ShouldBe(-1);
    }

    [Fact]
    public async Task RaiseLevelCommand_WhenNoHexSelected_ShouldNotModifyMap()
    {
        var map = CreateMap(3, 3);
        var hex = new Hex(new HexCoordinates(1, 1), level: 2);
        map.AddHex(hex);
        _sut.Initialize(map);

        await _sut.RaiseLevelCommand.ExecuteAsync();

        var mapHex = map.GetHex(new HexCoordinates(1, 1));
        mapHex.ShouldNotBeNull();
        mapHex.Level.ShouldBe(2);
    }

    [Fact]
    public async Task LowerLevelCommand_WhenNoHexSelected_ShouldNotModifyMap()
    {
        var map = CreateMap(3, 3);
        var hex = new Hex(new HexCoordinates(1, 1), level: 2);
        map.AddHex(hex);
        _sut.Initialize(map);

        await _sut.LowerLevelCommand.ExecuteAsync();

        var mapHex = map.GetHex(new HexCoordinates(1, 1));
        mapHex.ShouldNotBeNull();
        mapHex.Level.ShouldBe(2);
    }

    // --- Water Depth Popup Command Tests ---
    [Fact]
    public async Task IncreaseWaterDepthCommand_WhenHexSelected_ShouldIncreaseDepth()
    {
        var map = CreateMap(3, 3);
        var hex = new Hex(new HexCoordinates(1, 1));
        hex.AddTerrain(new WaterTerrain(0));
        map.AddHex(hex);
        _sut.Initialize(map);
        SelectHexViaCursor(_sut, hex);

        await _sut.IncreaseWaterDepthCommand.ExecuteAsync();

        var mapHex = map.GetHex(new HexCoordinates(1, 1));
        mapHex.ShouldNotBeNull();
        var waterTerrain = mapHex.GetTerrain(MakaMekTerrains.Water) as WaterTerrain;
        waterTerrain.ShouldNotBeNull();
        waterTerrain.Height.ShouldBe(-1);
    }

    [Fact]
    public async Task DecreaseWaterDepthCommand_WhenHexSelected_ShouldDecreaseDepth()
    {
        var map = CreateMap(3, 3);
        var hex = new Hex(new HexCoordinates(1, 1));
        hex.AddTerrain(new WaterTerrain(-1));
        map.AddHex(hex);
        _sut.Initialize(map);
        SelectHexViaCursor(_sut, hex);

        await _sut.DecreaseWaterDepthCommand.ExecuteAsync();

        var mapHex = map.GetHex(new HexCoordinates(1, 1));
        mapHex.ShouldNotBeNull();
        var waterTerrain = mapHex.GetTerrain(MakaMekTerrains.Water) as WaterTerrain;
        waterTerrain.ShouldNotBeNull();
        waterTerrain.Height.ShouldBe(0);
    }

    [Fact]
    public async Task IncreaseWaterDepthCommand_WhenHexSelected_ShouldPreserveNonWaterTerrains()
    {
        var map = CreateMap(3, 3);
        var hex = new Hex(new HexCoordinates(1, 1));
        hex.AddTerrain(new WaterTerrain(0));
        hex.AddTerrain(new LightWoodsTerrain());
        map.AddHex(hex);
        _sut.Initialize(map);
        SelectHexViaCursor(_sut, hex);

        await _sut.IncreaseWaterDepthCommand.ExecuteAsync();

        var mapHex = map.GetHex(new HexCoordinates(1, 1));
        mapHex.ShouldNotBeNull();
        mapHex.GetTerrains().ShouldContain(t => t is LightWoodsTerrain);
        mapHex.GetTerrains().ShouldContain(t => t is WaterTerrain);
    }

    [Fact]
    public async Task IncreaseWaterDepthCommand_WhenHexHasNoWater_ShouldNotModifyHex()
    {
        var map = CreateMap(3, 3);
        var hex = new Hex(new HexCoordinates(1, 1));
        hex.AddTerrain(new ClearTerrain());
        map.AddHex(hex);
        _sut.Initialize(map);
        SelectHexViaCursor(_sut, hex);

        await _sut.IncreaseWaterDepthCommand.ExecuteAsync();

        var mapHex = map.GetHex(new HexCoordinates(1, 1));
        mapHex.ShouldNotBeNull();
        mapHex.HasTerrain(MakaMekTerrains.Water).ShouldBeFalse();
    }

    [Fact]
    public async Task DecreaseWaterDepthCommand_WhenHexHasNoWater_ShouldNotModifyHex()
    {
        var map = CreateMap(3, 3);
        var hex = new Hex(new HexCoordinates(1, 1));
        hex.AddTerrain(new ClearTerrain());
        map.AddHex(hex);
        _sut.Initialize(map);
        SelectHexViaCursor(_sut, hex);

        await _sut.DecreaseWaterDepthCommand.ExecuteAsync();

        var mapHex = map.GetHex(new HexCoordinates(1, 1));
        mapHex.ShouldNotBeNull();
        mapHex.HasTerrain(MakaMekTerrains.Water).ShouldBeFalse();
    }

    [Fact]
    public async Task IncreaseWaterDepthCommand_WhenDepthAlreadyNegative_ShouldDecreaseFurther()
    {
        var map = CreateMap(3, 3);
        var hex = new Hex(new HexCoordinates(1, 1));
        hex.AddTerrain(new WaterTerrain(-2));
        map.AddHex(hex);
        _sut.Initialize(map);
        SelectHexViaCursor(_sut, hex);

        await _sut.IncreaseWaterDepthCommand.ExecuteAsync();

        var mapHex = map.GetHex(new HexCoordinates(1, 1));
        mapHex.ShouldNotBeNull();
        var waterTerrain = mapHex.GetTerrain(MakaMekTerrains.Water) as WaterTerrain;
        waterTerrain.ShouldNotBeNull();
        waterTerrain.Height.ShouldBe(-3);
    }

    [Fact]
    public async Task DecreaseWaterDepthCommand_WhenDepthIsZero_ShouldNotBecomePositive()
    {
        var map = CreateMap(3, 3);
        var hex = new Hex(new HexCoordinates(1, 1));
        hex.AddTerrain(new WaterTerrain(0));
        map.AddHex(hex);
        _sut.Initialize(map);
        SelectHexViaCursor(_sut, hex);

        await _sut.DecreaseWaterDepthCommand.ExecuteAsync();

        var mapHex = map.GetHex(new HexCoordinates(1, 1));
        mapHex.ShouldNotBeNull();
        var waterTerrain = mapHex.GetTerrain(MakaMekTerrains.Water) as WaterTerrain;
        waterTerrain.ShouldNotBeNull();
        waterTerrain.Height.ShouldBe(0);
    }

    [Fact]
    public async Task IncreaseWaterDepthCommand_WhenNoHexSelected_ShouldNotAddWater()
    {
        var map = CreateMap(3, 3);
        var hex = new Hex(new HexCoordinates(1, 1));
        hex.AddTerrain(new ClearTerrain());
        map.AddHex(hex);
        _sut.Initialize(map);

        await _sut.IncreaseWaterDepthCommand.ExecuteAsync();

        var mapHex = map.GetHex(new HexCoordinates(1, 1));
        mapHex.ShouldNotBeNull();
        mapHex.HasTerrain(MakaMekTerrains.Water).ShouldBeFalse();
    }

    [Fact]
    public async Task DecreaseWaterDepthCommand_WhenNoHexSelected_ShouldNotModifyHex()
    {
        var map = CreateMap(3, 3);
        var hex = new Hex(new HexCoordinates(1, 1));
        hex.AddTerrain(new WaterTerrain(-1));
        map.AddHex(hex);
        _sut.Initialize(map);

        await _sut.DecreaseWaterDepthCommand.ExecuteAsync();

        var mapHex = map.GetHex(new HexCoordinates(1, 1));
        mapHex.ShouldNotBeNull();
        var waterTerrain = mapHex.GetTerrain(MakaMekTerrains.Water) as WaterTerrain;
        waterTerrain.ShouldNotBeNull();
        waterTerrain.Height.ShouldBe(-1);
    }

    // --- HexUpdated Event Tests ---
    [Fact]
    public async Task RaiseLevelCommand_ShouldFireHexUpdated()
    {
        var map = CreateMap(3, 3);
        var hex = new Hex(new HexCoordinates(1, 1), level: 2);
        map.AddHex(hex);
        _sut.Initialize(map);
        SelectHexViaCursor(_sut, hex);

        Hex? updatedHex = null;
        _sut.HexUpdated += h => updatedHex = h;

        await _sut.RaiseLevelCommand.ExecuteAsync();

        updatedHex.ShouldNotBeNull();
        updatedHex.Level.ShouldBe(3);
    }

    [Fact]
    public async Task LowerLevelCommand_ShouldFireHexUpdated()
    {
        var map = CreateMap(3, 3);
        var hex = new Hex(new HexCoordinates(1, 1), level: 2);
        map.AddHex(hex);
        _sut.Initialize(map);
        SelectHexViaCursor(_sut, hex);

        Hex? updatedHex = null;
        _sut.HexUpdated += h => updatedHex = h;

        await _sut.LowerLevelCommand.ExecuteAsync();

        updatedHex.ShouldNotBeNull();
        updatedHex.Level.ShouldBe(1);
    }

    [Fact]
    public async Task IncreaseWaterDepthCommand_ShouldFireHexUpdated()
    {
        var map = CreateMap(3, 3);
        var hex = new Hex(new HexCoordinates(1, 1));
        hex.AddTerrain(new WaterTerrain(0));
        map.AddHex(hex);
        _sut.Initialize(map);
        SelectHexViaCursor(_sut, hex);

        Hex? updatedHex = null;
        _sut.HexUpdated += h => updatedHex = h;

        await _sut.IncreaseWaterDepthCommand.ExecuteAsync();

        updatedHex.ShouldNotBeNull();
        var waterTerrain = updatedHex.GetTerrain(MakaMekTerrains.Water) as WaterTerrain;
        waterTerrain.ShouldNotBeNull();
        waterTerrain.Height.ShouldBe(-1);
    }

    [Fact]
    public async Task DecreaseWaterDepthCommand_ShouldFireHexUpdated()
    {
        var map = CreateMap(3, 3);
        var hex = new Hex(new HexCoordinates(1, 1));
        hex.AddTerrain(new WaterTerrain(-1));
        map.AddHex(hex);
        _sut.Initialize(map);
        SelectHexViaCursor(_sut, hex);

        Hex? updatedHex = null;
        _sut.HexUpdated += h => updatedHex = h;

        await _sut.DecreaseWaterDepthCommand.ExecuteAsync();

        updatedHex.ShouldNotBeNull();
        var waterTerrain = updatedHex.GetTerrain(MakaMekTerrains.Water) as WaterTerrain;
        waterTerrain.ShouldNotBeNull();
        waterTerrain.Height.ShouldBe(0);
    }

    // --- HexConfiguration tests ---
    [Fact]
    public void HexConfiguration_ShouldBeInitializedViaConstructor()
    {
        _sut.HexConfiguration.ShouldNotBeNull();
    }

    [Fact]
    public void HexConfiguration_WhenPropertyChanged_ShouldRaiseViewModelPropertyChanged()
    {
        var propertyChangedRaised = false;
        _sut.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(EditMapViewModel.HexConfiguration))
                propertyChangedRaised = true;
        };

        _sut.HexConfiguration.ShowLabels = !_sut.HexConfiguration.ShowLabels;

        propertyChangedRaised.ShouldBeTrue();
    }

    [Fact]
    public void DetachHandlers_ShouldUnsubscribeFromHexConfigurationPropertyChanged()
    {
        var propertyChangedRaised = false;
        _sut.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(EditMapViewModel.HexConfiguration))
                propertyChangedRaised = true;
        };
        _sut.DetachHandlers();

        _sut.HexConfiguration.ShowLabels = !_sut.HexConfiguration.ShowLabels;

        propertyChangedRaised.ShouldBeFalse();
    }

    // --- Menu Visibility Tests ---
    [Fact]
    public void IsMenuVisible_DefaultValue_ShouldBeFalse()
    {
        _sut.IsMenuVisible.ShouldBeFalse();
    }

    [Fact]
    public async Task ToggleMenuCommand_ShouldToggleIsMenuVisible()
    {
        await _sut.ToggleMenuCommand.ExecuteAsync();

        _sut.IsMenuVisible.ShouldBeTrue();

        await _sut.ToggleMenuCommand.ExecuteAsync();

        _sut.IsMenuVisible.ShouldBeFalse();
    }

    [Fact]
    public void IsMenuVisible_WhenSet_ShouldNotifyPropertyChanged()
    {
        var propertyChangedRaised = false;
        _sut.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(EditMapViewModel.IsMenuVisible))
                propertyChangedRaised = true;
        };

        _sut.IsMenuVisible = true;

        propertyChangedRaised.ShouldBeTrue();
    }

    [Fact]
    public async Task CloseMenuCommand_ShouldSetIsMenuVisibleToFalse()
    {
        _sut.IsMenuVisible = true;

        await _sut.CloseMenuCommand.ExecuteAsync();

        _sut.IsMenuVisible.ShouldBeFalse();
    }

    // --- Cursor Mode Tests ---
    [Fact]
    public void AvailableTools_ShouldContainCursorTool()
    {
        var map = CreateMap(1, 1);
        _sut.Initialize(map);

        _sut.AvailableTools.Any(t => t.Type == ToolType.Cursor).ShouldBeTrue();
    }

    [Fact]
    public void SelectedCursorTool_ShouldSetActiveEditModeToCursor()
    {
        var map = CreateMap(1, 1);
        _sut.Initialize(map);
        var cursorTool = _sut.AvailableTools.First(t => t.Type == ToolType.Cursor);

        _sut.SelectedTool = cursorTool;

        _sut.ActiveEditMode.ShouldBe(ToolType.Cursor);
        _sut.IsCursorActive.ShouldBeTrue();
    }

    [Fact]
    public void HandleHexSelection_InCursorMode_ShouldNotMutateHex()
    {
        var hex = new Hex(new HexCoordinates(0, 0));
        hex.AddTerrain(new ClearTerrain());
        _sut.SelectedTool = new ToolItem("Cursor", ToolType.Cursor);

        var result = _sut.HandleHexSelection(hex);

        result.ShouldBeNull();
        hex.GetTerrains().ShouldContain(t => t is ClearTerrain);
    }

    [Fact]
    public void HandleHexSelection_InCursorMode_ShouldPopulateHexViewModel()
    {
        var hex = new Hex(new HexCoordinates(0, 0), level: 3);
        hex.AddTerrain(new LightWoodsTerrain());
        _sut.SelectedTool = new ToolItem("Cursor", ToolType.Cursor);

        _sut.HandleHexSelection(hex);

        _sut.HexViewModel.ShouldNotBeNull();
        _sut.HexViewModel.Level.ShouldBe(3);
        _sut.HexViewModel.TerrainTypes.ShouldContain("Terrain_LightWoods");
    }

    [Fact]
    public void HandleHexSelection_InCursorMode_ShouldPopulateHexViewModelWithWaterDepth()
    {
        var hex = new Hex(new HexCoordinates(0, 0));
        hex.AddTerrain(new WaterTerrain(-2));
        _sut.SelectedTool = new ToolItem("Cursor", ToolType.Cursor);

        _sut.HandleHexSelection(hex);

        _sut.HexViewModel.ShouldNotBeNull();
        _sut.HexViewModel.WaterDepth.ShouldBe(2);
        _sut.HexViewModel.IsWater.ShouldBeTrue();
    }

    [Fact]
    public void HandleHexSelection_InCursorMode_ShouldSetIsHexInfoVisible()
    {
        var hex = new Hex(new HexCoordinates(0, 0));
        hex.AddTerrain(new ClearTerrain());
        _sut.SelectedTool = new ToolItem("Cursor", ToolType.Cursor);

        _sut.HandleHexSelection(hex);

        _sut.IsHexInfoVisible.ShouldBeTrue();
    }

    [Fact]
    public void SelectingNonCursorTool_ShouldClearHexViewModelAndVisibility()
    {
        var map = CreateMap(1, 1);
        _sut.Initialize(map);
        var cursorTool = _sut.AvailableTools.First(t => t.Type == ToolType.Cursor);
        _sut.SelectedTool = cursorTool;
        var hex = new Hex(new HexCoordinates(0, 0));
        hex.AddTerrain(new ClearTerrain());
        _sut.HandleHexSelection(hex);
        _sut.HexViewModel.ShouldNotBeNull();
        _sut.IsHexInfoVisible.ShouldBeTrue();

        var terrainTool = _sut.AvailableTools.First(t => t.Type == ToolType.Terrain);
        _sut.SelectedTool = terrainTool;

        _sut.HexViewModel.ShouldBeNull();
        _sut.IsHexInfoVisible.ShouldBeFalse();
    }

    // --- Level/Depth Tool Mode Tests ---
    [Fact]
    public void SelectingRaiseLevelTool_ShouldSetActiveEditModeToRaiseLevel()
    {
        var map = CreateMap(1, 1);
        _sut.Initialize(map);
        var tool = _sut.AvailableTools.First(t => t.Type == ToolType.RaiseLevel);

        _sut.SelectedTool = tool;

        _sut.ActiveEditMode.ShouldBe(ToolType.RaiseLevel);
    }

    [Fact]
    public void SelectingLowerLevelTool_ShouldSetActiveEditModeToLowerLevel()
    {
        var map = CreateMap(1, 1);
        _sut.Initialize(map);
        var tool = _sut.AvailableTools.First(t => t.Type == ToolType.LowerLevel);

        _sut.SelectedTool = tool;

        _sut.ActiveEditMode.ShouldBe(ToolType.LowerLevel);
    }

    [Fact]
    public void SelectingIncreaseWaterDepthTool_ShouldSetActiveEditModeToIncreaseWaterDepth()
    {
        var map = CreateMap(1, 1);
        _sut.Initialize(map);
        var tool = _sut.AvailableTools.First(t => t.Type == ToolType.IncreaseWaterDepth);

        _sut.SelectedTool = tool;

        _sut.ActiveEditMode.ShouldBe(ToolType.IncreaseWaterDepth);
    }

    [Fact]
    public void SelectingDecreaseWaterDepthTool_ShouldSetActiveEditModeToDecreaseWaterDepth()
    {
        var map = CreateMap(1, 1);
        _sut.Initialize(map);
        var tool = _sut.AvailableTools.First(t => t.Type == ToolType.DecreaseWaterDepth);

        _sut.SelectedTool = tool;

        _sut.ActiveEditMode.ShouldBe(ToolType.DecreaseWaterDepth);
    }

    [Fact]
    public void HandleHexSelection_RaiseLevelTool_ShouldIncreaseLevel()
    {
        var map = CreateMap(3, 3);
        var hex = new Hex(new HexCoordinates(1, 1), level: 2);
        hex.AddTerrain(new ClearTerrain());
        map.AddHex(hex);
        _sut.Initialize(map);
        _sut.SelectedTool = _sut.AvailableTools.First(t => t.Type == ToolType.RaiseLevel);

        var result = _sut.HandleHexSelection(hex);

        result.ShouldNotBeNull();
        result.Level.ShouldBe(3);
        result.Coordinates.ShouldBe(new HexCoordinates(1, 1));
        var mapHex = map.GetHex(new HexCoordinates(1, 1));
        mapHex.ShouldNotBeNull();
        mapHex.Level.ShouldBe(3);
    }

    [Fact]
    public void HandleHexSelection_RaiseLevelTool_ShouldPreserveTerrains()
    {
        var map = CreateMap(3, 3);
        var hex = new Hex(new HexCoordinates(1, 1), level: 0);
        hex.AddTerrain(new LightWoodsTerrain());
        map.AddHex(hex);
        _sut.Initialize(map);
        _sut.SelectedTool = _sut.AvailableTools.First(t => t.Type == ToolType.RaiseLevel);

        var result = _sut.HandleHexSelection(hex);

        result.ShouldNotBeNull();
        result.GetTerrains().ShouldContain(t => t is LightWoodsTerrain);
    }

    [Fact]
    public void HandleHexSelection_LowerLevelTool_ShouldDecreaseLevel()
    {
        var map = CreateMap(3, 3);
        var hex = new Hex(new HexCoordinates(1, 1), level: 2);
        hex.AddTerrain(new ClearTerrain());
        map.AddHex(hex);
        _sut.Initialize(map);
        _sut.SelectedTool = _sut.AvailableTools.First(t => t.Type == ToolType.LowerLevel);

        var result = _sut.HandleHexSelection(hex);

        result.ShouldNotBeNull();
        result.Level.ShouldBe(1);
        var mapHex = map.GetHex(new HexCoordinates(1, 1));
        mapHex.ShouldNotBeNull();
        mapHex.Level.ShouldBe(1);
    }

    [Fact]
    public void HandleHexSelection_LowerLevelTool_WhenLevelIsZero_ShouldCreateNegativeLevel()
    {
        var map = CreateMap(3, 3);
        var hex = new Hex(new HexCoordinates(1, 1), level: 0);
        map.AddHex(hex);
        _sut.Initialize(map);
        _sut.SelectedTool = _sut.AvailableTools.First(t => t.Type == ToolType.LowerLevel);

        var result = _sut.HandleHexSelection(hex);

        result.ShouldNotBeNull();
        result.Level.ShouldBe(-1);
    }

    [Fact]
    public void HandleHexSelection_IncreaseWaterDepthTool_ShouldIncreaseDepth()
    {
        var map = CreateMap(3, 3);
        var hex = new Hex(new HexCoordinates(1, 1));
        hex.AddTerrain(new WaterTerrain(0));
        map.AddHex(hex);
        _sut.Initialize(map);
        _sut.SelectedTool = _sut.AvailableTools.First(t => t.Type == ToolType.IncreaseWaterDepth);

        var result = _sut.HandleHexSelection(hex);

        result.ShouldNotBeNull();
        var waterTerrain = result.GetTerrain(MakaMekTerrains.Water) as WaterTerrain;
        waterTerrain.ShouldNotBeNull();
        waterTerrain.Height.ShouldBe(-1);
    }

    [Fact]
    public void HandleHexSelection_DecreaseWaterDepthTool_ShouldDecreaseDepth()
    {
        var map = CreateMap(3, 3);
        var hex = new Hex(new HexCoordinates(1, 1));
        hex.AddTerrain(new WaterTerrain(-1));
        map.AddHex(hex);
        _sut.Initialize(map);
        _sut.SelectedTool = _sut.AvailableTools.First(t => t.Type == ToolType.DecreaseWaterDepth);

        var result = _sut.HandleHexSelection(hex);

        result.ShouldNotBeNull();
        var waterTerrain = result.GetTerrain(MakaMekTerrains.Water) as WaterTerrain;
        waterTerrain.ShouldNotBeNull();
        waterTerrain.Height.ShouldBe(0);
    }

    [Fact]
    public void HandleHexSelection_IncreaseWaterDepthTool_ShouldPreserveNonWaterTerrains()
    {
        var map = CreateMap(3, 3);
        var hex = new Hex(new HexCoordinates(1, 1));
        hex.AddTerrain(new WaterTerrain(0));
        hex.AddTerrain(new LightWoodsTerrain());
        map.AddHex(hex);
        _sut.Initialize(map);
        _sut.SelectedTool = _sut.AvailableTools.First(t => t.Type == ToolType.IncreaseWaterDepth);

        var result = _sut.HandleHexSelection(hex);

        result.ShouldNotBeNull();
        result.GetTerrains().ShouldContain(t => t is LightWoodsTerrain);
        result.GetTerrains().ShouldContain(t => t is WaterTerrain);
    }

    [Fact]
    public void HandleHexSelection_IncreaseWaterDepthTool_WhenHexHasNoWater_ShouldNotModifyHex()
    {
        var map = CreateMap(3, 3);
        var hex = new Hex(new HexCoordinates(1, 1));
        hex.AddTerrain(new ClearTerrain());
        map.AddHex(hex);
        _sut.Initialize(map);
        _sut.SelectedTool = _sut.AvailableTools.First(t => t.Type == ToolType.IncreaseWaterDepth);

        var result = _sut.HandleHexSelection(hex);

        result.ShouldNotBeNull();
        result.HasTerrain(MakaMekTerrains.Water).ShouldBeFalse();
    }

    [Fact]
    public void HandleHexSelection_DecreaseWaterDepthTool_WhenHexHasNoWater_ShouldNotModifyHex()
    {
        var map = CreateMap(3, 3);
        var hex = new Hex(new HexCoordinates(1, 1));
        hex.AddTerrain(new ClearTerrain());
        map.AddHex(hex);
        _sut.Initialize(map);
        _sut.SelectedTool = _sut.AvailableTools.First(t => t.Type == ToolType.DecreaseWaterDepth);

        var result = _sut.HandleHexSelection(hex);

        result.ShouldNotBeNull();
        result.HasTerrain(MakaMekTerrains.Water).ShouldBeFalse();
    }

    [Fact]
    public void HandleHexSelection_IncreaseWaterDepthTool_WhenDepthAlreadyNegative_ShouldDecreaseFurther()
    {
        var map = CreateMap(3, 3);
        var hex = new Hex(new HexCoordinates(1, 1));
        hex.AddTerrain(new WaterTerrain(-2));
        map.AddHex(hex);
        _sut.Initialize(map);
        _sut.SelectedTool = _sut.AvailableTools.First(t => t.Type == ToolType.IncreaseWaterDepth);

        var result = _sut.HandleHexSelection(hex);

        result.ShouldNotBeNull();
        var waterTerrain = result.GetTerrain(MakaMekTerrains.Water) as WaterTerrain;
        waterTerrain.ShouldNotBeNull();
        waterTerrain.Height.ShouldBe(-3);
    }

    [Fact]
    public void HandleHexSelection_DecreaseWaterDepthTool_WhenDepthIsZero_ShouldNotBecomePositive()
    {
        var map = CreateMap(3, 3);
        var hex = new Hex(new HexCoordinates(1, 1));
        hex.AddTerrain(new WaterTerrain(0));
        map.AddHex(hex);
        _sut.Initialize(map);
        _sut.SelectedTool = _sut.AvailableTools.First(t => t.Type == ToolType.DecreaseWaterDepth);

        var result = _sut.HandleHexSelection(hex);

        result.ShouldNotBeNull();
        var waterTerrain = result.GetTerrain(MakaMekTerrains.Water) as WaterTerrain;
        waterTerrain.ShouldNotBeNull();
        waterTerrain.Height.ShouldBe(0);
    }

    [Fact]
    public void HandleHexSelection_LevelTool_ShouldNotOpenHexInfo()
    {
        var map = CreateMap(3, 3);
        var hex = new Hex(new HexCoordinates(1, 1), level: 2);
        map.AddHex(hex);
        _sut.Initialize(map);
        _sut.SelectedTool = _sut.AvailableTools.First(t => t.Type == ToolType.RaiseLevel);

        _sut.HandleHexSelection(hex);

        _sut.IsHexInfoVisible.ShouldBeFalse();
        _sut.HexViewModel.ShouldBeNull();
    }

    [Fact]
    public void HandleHexSelection_WaterDepthTool_ShouldNotOpenHexInfo()
    {
        var map = CreateMap(3, 3);
        var hex = new Hex(new HexCoordinates(1, 1));
        hex.AddTerrain(new WaterTerrain(0));
        map.AddHex(hex);
        _sut.Initialize(map);
        _sut.SelectedTool = _sut.AvailableTools.First(t => t.Type == ToolType.IncreaseWaterDepth);

        _sut.HandleHexSelection(hex);

        _sut.IsHexInfoVisible.ShouldBeFalse();
        _sut.HexViewModel.ShouldBeNull();
    }

    [Fact]
    public void HandleHexSelection_RaiseLevelTool_WhenMapIsNull_ShouldReturnNull()
    {
        var hex = new Hex(new HexCoordinates(0, 0));
        _sut.SelectedTool = new ToolItem("Raise", ToolType.RaiseLevel);

        var result = _sut.HandleHexSelection(hex);

        result.ShouldBeNull();
    }

    [Fact]
    public void HandleHexSelection_LowerLevelTool_WhenMapIsNull_ShouldReturnNull()
    {
        var hex = new Hex(new HexCoordinates(0, 0));
        _sut.SelectedTool = new ToolItem("Lower", ToolType.LowerLevel);

        var result = _sut.HandleHexSelection(hex);

        result.ShouldBeNull();
    }

    [Fact]
    public void HandleHexSelection_IncreaseWaterDepthTool_WhenMapIsNull_ShouldReturnNull()
    {
        var hex = new Hex(new HexCoordinates(0, 0));
        _sut.SelectedTool = new ToolItem("IncreaseDepth", ToolType.IncreaseWaterDepth);

        var result = _sut.HandleHexSelection(hex);

        result.ShouldBeNull();
    }

    [Fact]
    public void HandleHexSelection_DecreaseWaterDepthTool_WhenMapIsNull_ShouldReturnNull()
    {
        var hex = new Hex(new HexCoordinates(0, 0));
        _sut.SelectedTool = new ToolItem("DecreaseDepth", ToolType.DecreaseWaterDepth);

        var result = _sut.HandleHexSelection(hex);

        result.ShouldBeNull();
    }

    [Fact]
    public void HandleHexSelection_InCursorMode_ShouldPopulateMultipleTerrainTypes()
    {
        var hex = new Hex(new HexCoordinates(0, 0));
        hex.AddTerrain(new LightWoodsTerrain());
        hex.AddTerrain(new WaterTerrain(-1));
        _sut.SelectedTool = new ToolItem("Cursor", ToolType.Cursor);

        _sut.HandleHexSelection(hex);

        _sut.HexViewModel.ShouldNotBeNull();
        _sut.HexViewModel.TerrainTypes.Count.ShouldBe(2);
        _sut.HexViewModel.TerrainTypes.ShouldContain("Terrain_LightWoods");
        _sut.HexViewModel.TerrainTypes.ShouldContain("Terrain_Water");
        _sut.HexViewModel.WaterDepth.ShouldBe(1);
    }

    [Fact]
    public void ActiveEditMode_WhenSetToCursor_ShouldNotifyIsCursorActive()
    {
        var propertyChangedRaised = false;
        _sut.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(EditMapViewModel.IsCursorActive))
                propertyChangedRaised = true;
        };

        _sut.SelectedTool = new ToolItem("Cursor", ToolType.Cursor);

        propertyChangedRaised.ShouldBeTrue();
        _sut.IsCursorActive.ShouldBeTrue();
    }

    [Fact]
    public void IsCursorActive_ShouldBeFalseByDefault()
    {
        _sut.IsCursorActive.ShouldBeFalse();
    }

    [Fact]
    public void HandleHexSelection_InCursorMode_WhenHexViewModelExists_ShouldUpdateExistingViewModel()
    {
        var hex1 = new Hex(new HexCoordinates(0, 0), level: 2);
        hex1.AddTerrain(new LightWoodsTerrain());
        var hex2 = new Hex(new HexCoordinates(1, 1), level: 5);
        hex2.AddTerrain(new WaterTerrain(-3));
        hex2.AddTerrain(new HeavyWoodsTerrain());
        _sut.SelectedTool = new ToolItem("Cursor", ToolType.Cursor);

        _sut.HandleHexSelection(hex1);
        var initialViewModel = _sut.HexViewModel;
        initialViewModel.ShouldNotBeNull();
        initialViewModel.Level.ShouldBe(2);

        _sut.HandleHexSelection(hex2);

        _sut.HexViewModel.ShouldBe(initialViewModel);
        initialViewModel.Level.ShouldBe(5);
        initialViewModel.TerrainTypes.ShouldContain("Terrain_Water");
        initialViewModel.TerrainTypes.ShouldContain("Terrain_HeavyWoods");
        initialViewModel.WaterDepth.ShouldBe(3);
        _sut.IsHexInfoVisible.ShouldBeTrue();
    }

    // --- CloseHexInfoCommand tests ---
    [Fact]
    public async Task CloseHexInfoCommand_ShouldHideHexInfoAndClearViewModel()
    {
        var hex = new Hex(new HexCoordinates(0, 0));
        hex.AddTerrain(new ClearTerrain());
        _sut.SelectedTool = new ToolItem("Cursor", ToolType.Cursor);
        _sut.HandleHexSelection(hex);
        _sut.HexViewModel.ShouldNotBeNull();
        _sut.IsHexInfoVisible.ShouldBeTrue();

        await _sut.CloseHexInfoCommand.ExecuteAsync();

        _sut.IsHexInfoVisible.ShouldBeFalse();
        _sut.HexViewModel.ShouldBeNull();

        _sut.HandleHexSelection(hex);
        _sut.HexViewModel.ShouldNotBeNull();
        _sut.IsHexInfoVisible.ShouldBeTrue();
    }

    [Fact]
    public async Task CloseEditMapCommand_WhenConfirmed_ShouldNavigateToNewMap()
    {
        var yesAction = new UiAction { Title = "Dialog_Yes" };
        _navigationService.AskForActionAsync(
            Arg.Any<string>(),
            Arg.Any<string>(),
            Arg.Any<UiAction>(),
            Arg.Any<UiAction>()).Returns(yesAction);

        await _sut.CloseEditMapCommand.ExecuteAsync();

        await _navigationService.Received(1).NavigateBackAsync();
        _sut.IsMenuVisible.ShouldBeFalse();
    }

    [Fact]
    public async Task CloseEditMapCommand_WhenDeclined_ShouldNotNavigateBack()
    {
        var noAction = new UiAction { Title = "Dialog_No" };
        _navigationService.AskForActionAsync(
            Arg.Any<string>(),
            Arg.Any<string>(),
            Arg.Any<UiAction>(),
            Arg.Any<UiAction>()).Returns(noAction);

        await _sut.CloseEditMapCommand.ExecuteAsync();

        await _navigationService.DidNotReceive().NavigateBackAsync();
    }

    [Fact]
    public async Task OpenAboutCommand_ShouldNavigateToAboutViewModel()
    {
        await _sut.OpenAboutCommand.ExecuteAsync();

        await _navigationService.Received(1).NavigateToViewModelAsync<AboutViewModel>();
    }

    // --- RoadBridge Tool Tests ---
    [Fact]
    public void HandleHexSelection_RoadBridgeTool_OnNonWaterHex_ShouldAddRoad()
    {
        var map = CreateMap(3, 3);
        var hex = new Hex(new HexCoordinates(1, 1));
        hex.AddTerrain(new ClearTerrain());
        map.AddHex(hex);
        _sut.Initialize(map);
        _sut.SelectedTool = _sut.AvailableTools.First(t => t.Type == ToolType.RoadBridge);

        var result = _sut.HandleHexSelection(hex);

        result.ShouldNotBeNull();
        result.HasTerrain(MakaMekTerrains.Road).ShouldBeTrue();
        result.HasTerrain(MakaMekTerrains.Clear).ShouldBeTrue();
    }

    [Fact]
    public void HandleHexSelection_RoadBridgeTool_OnWaterHex_ShouldAddBridge()
    {
        var map = CreateMap(3, 3);
        var hex = new Hex(new HexCoordinates(1, 1));
        hex.AddTerrain(new WaterTerrain(0));
        map.AddHex(hex);
        _sut.Initialize(map);
        _sut.SelectedTool = _sut.AvailableTools.First(t => t.Type == ToolType.RoadBridge);

        var result = _sut.HandleHexSelection(hex);

        result.ShouldNotBeNull();
        result.HasTerrain(MakaMekTerrains.Bridge).ShouldBeTrue();
        result.HasTerrain(MakaMekTerrains.Water).ShouldBeTrue();
        var bridge = result.GetTerrain(MakaMekTerrains.Bridge) as BridgeTerrain;
        bridge.ShouldNotBeNull();
        bridge.Height.ShouldBe(EditMapViewModel.DefaultBridgeHeight);
        bridge.ConstructionFactor.ShouldBe(EditMapViewModel.DefaultConstructionFactor);
    }

    [Fact]
    public void HandleHexSelection_RoadBridgeTool_WhenAlreadyRoad_ShouldReturnSameHex()
    {
        var map = CreateMap(3, 3);
        var hex = new Hex(new HexCoordinates(1, 1));
        hex.AddTerrain(new RoadTerrain());
        map.AddHex(hex);
        _sut.Initialize(map);
        _sut.SelectedTool = _sut.AvailableTools.First(t => t.Type == ToolType.RoadBridge);

        var result = _sut.HandleHexSelection(hex);

        result.ShouldBe(hex);
    }

    [Fact]
    public void HandleHexSelection_RoadBridgeTool_WhenAlreadyBridge_ShouldReturnSameHex()
    {
        var map = CreateMap(3, 3);
        var hex = new Hex(new HexCoordinates(1, 1));
        hex.AddTerrain(new WaterTerrain(0));
        hex.AddTerrain(new BridgeTerrain(1, 60));
        map.AddHex(hex);
        _sut.Initialize(map);
        _sut.SelectedTool = _sut.AvailableTools.First(t => t.Type == ToolType.RoadBridge);

        var result = _sut.HandleHexSelection(hex);

        result.ShouldBe(hex);
    }

    [Fact]
    public void HandleHexSelection_RoadBridgeTool_OnNonWaterHex_ShouldPreserveUnderlyingTerrain()
    {
        var map = CreateMap(3, 3);
        var hex = new Hex(new HexCoordinates(1, 1));
        hex.AddTerrain(new LightWoodsTerrain());
        map.AddHex(hex);
        _sut.Initialize(map);
        _sut.SelectedTool = _sut.AvailableTools.First(t => t.Type == ToolType.RoadBridge);

        var result = _sut.HandleHexSelection(hex);

        result.ShouldNotBeNull();
        result.HasTerrain(MakaMekTerrains.Road).ShouldBeTrue();
        result.HasTerrain(MakaMekTerrains.LightWoods).ShouldBeTrue();
    }

    [Fact]
    public void HandleHexSelection_RoadBridgeTool_WhenMapIsNull_ShouldReturnNull()
    {
        var hex = new Hex(new HexCoordinates(0, 0));
        _sut.SelectedTool = new ToolItem("RoadBridge", ToolType.RoadBridge);

        var result = _sut.HandleHexSelection(hex);

        result.ShouldBeNull();
    }

    // --- Terrain Layering Tests ---
    [Fact]
    public void HandleHexSelection_TerrainMode_RoadOnWater_ShouldAddBridgePreserveWater()
    {
        var hex = new Hex(new HexCoordinates(0, 0));
        hex.AddTerrain(new WaterTerrain(-1));
        _sut.SelectedTerrain = new RoadTerrain();

        var result = _sut.HandleHexSelection(hex);

        result.ShouldNotBeNull();
        result.HasTerrain(MakaMekTerrains.Water).ShouldBeTrue();
        result.HasTerrain(MakaMekTerrains.Bridge).ShouldBeTrue();
        result.HasTerrain(MakaMekTerrains.Road).ShouldBeFalse();
    }

    [Fact]
    public void HandleHexSelection_TerrainMode_RoadOnLightWoods_ShouldPreserveBoth()
    {
        var hex = new Hex(new HexCoordinates(0, 0));
        hex.AddTerrain(new LightWoodsTerrain());
        _sut.SelectedTerrain = new RoadTerrain();

        var result = _sut.HandleHexSelection(hex);

        result.ShouldNotBeNull();
        result.HasTerrain(MakaMekTerrains.Road).ShouldBeTrue();
        result.HasTerrain(MakaMekTerrains.LightWoods).ShouldBeTrue();
    }

    [Fact]
    public void HandleHexSelection_TerrainMode_WaterOnRoad_ShouldConvertRoadToBridge()
    {
        var hex = new Hex(new HexCoordinates(0, 0));
        hex.AddTerrain(new RoadTerrain());
        _sut.SelectedTerrain = new WaterTerrain(-1);

        var result = _sut.HandleHexSelection(hex);

        result.ShouldNotBeNull();
        result.HasTerrain(MakaMekTerrains.Water).ShouldBeTrue();
        result.HasTerrain(MakaMekTerrains.Bridge).ShouldBeTrue();
        result.HasTerrain(MakaMekTerrains.Road).ShouldBeFalse();
    }

    [Fact]
    public void HandleHexSelection_TerrainMode_LightWoodsOnRoad_ShouldPreserveRoad()
    {
        var hex = new Hex(new HexCoordinates(0, 0));
        hex.AddTerrain(new RoadTerrain());
        _sut.SelectedTerrain = new LightWoodsTerrain();

        var result = _sut.HandleHexSelection(hex);

        result.ShouldNotBeNull();
        result.HasTerrain(MakaMekTerrains.Road).ShouldBeTrue();
        result.HasTerrain(MakaMekTerrains.LightWoods).ShouldBeTrue();
    }

    [Fact]
    public void HandleHexSelection_TerrainMode_LightWoodsOnHeavyWoods_ShouldReplaceGround()
    {
        var hex = new Hex(new HexCoordinates(0, 0));
        hex.AddTerrain(new HeavyWoodsTerrain());
        _sut.SelectedTerrain = new LightWoodsTerrain();

        var result = _sut.HandleHexSelection(hex);

        result.ShouldNotBeNull();
        result.HasTerrain(MakaMekTerrains.LightWoods).ShouldBeTrue();
        result.HasTerrain(MakaMekTerrains.HeavyWoods).ShouldBeFalse();
    }

    [Fact]
    public void HandleHexSelection_TerrainMode_RoadOnBridge_ShouldDoNothing()
    {
        var hex = new Hex(new HexCoordinates(0, 0));
        hex.AddTerrain(new WaterTerrain(-1));
        hex.AddTerrain(new BridgeTerrain(1, 60));
        _sut.SelectedTerrain = new RoadTerrain();

        var result = _sut.HandleHexSelection(hex);

        result.ShouldNotBeNull();
        result.HasTerrain(MakaMekTerrains.Bridge).ShouldBeTrue();
        result.HasTerrain(MakaMekTerrains.Water).ShouldBeTrue();
        result.HasTerrain(MakaMekTerrains.Road).ShouldBeFalse();
    }

    [Fact]
    public void HandleHexSelection_TerrainMode_WaterOnBridge_ShouldPreserveBridge()
    {
        var hex = new Hex(new HexCoordinates(0, 0));
        hex.AddTerrain(new WaterTerrain(-1));
        hex.AddTerrain(new BridgeTerrain(1, 60));
        _sut.SelectedTerrain = new WaterTerrain(-2);

        var result = _sut.HandleHexSelection(hex);

        result.ShouldNotBeNull();
        result.HasTerrain(MakaMekTerrains.Water).ShouldBeTrue();
        result.HasTerrain(MakaMekTerrains.Bridge).ShouldBeTrue();
    }

    [Fact]
    public void HandleHexSelection_TerrainMode_WaterOnClear_ShouldRemoveClear()
    {
        var hex = new Hex(new HexCoordinates(0, 0));
        hex.AddTerrain(new ClearTerrain());
        _sut.SelectedTerrain = new WaterTerrain(-1);

        var result = _sut.HandleHexSelection(hex);

        result.ShouldNotBeNull();
        result.HasTerrain(MakaMekTerrains.Water).ShouldBeTrue();
        result.HasTerrain(MakaMekTerrains.Clear).ShouldBeFalse();
    }

    [Fact]
    public void HandleHexSelection_TerrainMode_WaterOnLightWoods_ShouldRemoveLightWoods()
    {
        var hex = new Hex(new HexCoordinates(0, 0));
        hex.AddTerrain(new LightWoodsTerrain());
        _sut.SelectedTerrain = new WaterTerrain(-1);

        var result = _sut.HandleHexSelection(hex);

        result.ShouldNotBeNull();
        result.HasTerrain(MakaMekTerrains.Water).ShouldBeTrue();
        result.HasTerrain(MakaMekTerrains.LightWoods).ShouldBeFalse();
    }

    [Fact]
    public void HandleHexSelection_TerrainMode_WaterOnHeavyWoods_ShouldRemoveHeavyWoods()
    {
        var hex = new Hex(new HexCoordinates(0, 0));
        hex.AddTerrain(new HeavyWoodsTerrain());
        _sut.SelectedTerrain = new WaterTerrain(-1);

        var result = _sut.HandleHexSelection(hex);

        result.ShouldNotBeNull();
        result.HasTerrain(MakaMekTerrains.Water).ShouldBeTrue();
        result.HasTerrain(MakaMekTerrains.HeavyWoods).ShouldBeFalse();
    }

    [Fact]
    public void HandleHexSelection_TerrainMode_WaterOnRough_ShouldRemoveRough()
    {
        var hex = new Hex(new HexCoordinates(0, 0));
        hex.AddTerrain(new RoughTerrain());
        _sut.SelectedTerrain = new WaterTerrain(-1);

        var result = _sut.HandleHexSelection(hex);

        result.ShouldNotBeNull();
        result.HasTerrain(MakaMekTerrains.Water).ShouldBeTrue();
        result.HasTerrain(MakaMekTerrains.Rough).ShouldBeFalse();
    }

    [Fact]
    public void HandleHexSelection_TerrainMode_WaterOnGroundWithRoad_ShouldRemoveGroundAndConvertRoadToBridge()
    {
        var hex = new Hex(new HexCoordinates(0, 0));
        hex.AddTerrain(new LightWoodsTerrain());
        hex.AddTerrain(new RoadTerrain());
        _sut.SelectedTerrain = new WaterTerrain(-1);

        var result = _sut.HandleHexSelection(hex);

        result.ShouldNotBeNull();
        result.HasTerrain(MakaMekTerrains.Water).ShouldBeTrue();
        result.HasTerrain(MakaMekTerrains.LightWoods).ShouldBeFalse();
        result.HasTerrain(MakaMekTerrains.Bridge).ShouldBeTrue();
        result.HasTerrain(MakaMekTerrains.Road).ShouldBeFalse();
    }

    [Fact]
    public void HandleHexSelection_TerrainMode_LightWoodsOnClear_ShouldRemoveClear()
    {
        var hex = new Hex(new HexCoordinates(0, 0));
        hex.AddTerrain(new ClearTerrain());
        _sut.SelectedTerrain = new LightWoodsTerrain();

        var result = _sut.HandleHexSelection(hex);

        result.ShouldNotBeNull();
        result.HasTerrain(MakaMekTerrains.LightWoods).ShouldBeTrue();
        result.HasTerrain(MakaMekTerrains.Clear).ShouldBeFalse();
    }

    [Fact]
    public void HandleHexSelection_TerrainMode_RoughOnClear_ShouldRemoveClear()
    {
        var hex = new Hex(new HexCoordinates(0, 0));
        hex.AddTerrain(new ClearTerrain());
        _sut.SelectedTerrain = new RoughTerrain();

        var result = _sut.HandleHexSelection(hex);

        result.ShouldNotBeNull();
        result.HasTerrain(MakaMekTerrains.Rough).ShouldBeTrue();
        result.HasTerrain(MakaMekTerrains.Clear).ShouldBeFalse();
    }

    // --- Bridge Command Tests ---
    [Fact]
    public async Task RaiseBridgeLevelCommand_ConvertsRoadToBridge()
    {
        var map = CreateMap(3, 3);
        var hex = new Hex(new HexCoordinates(1, 1));
        hex.AddTerrain(new ClearTerrain());
        hex.AddTerrain(new RoadTerrain());
        map.AddHex(hex);
        _sut.Initialize(map);
        SelectHexViaCursor(_sut, hex);

        await _sut.RaiseBridgeLevelCommand.ExecuteAsync();

        var mapHex = map.GetHex(new HexCoordinates(1, 1));
        mapHex.ShouldNotBeNull();
        mapHex.HasTerrain(MakaMekTerrains.Bridge).ShouldBeTrue();
        mapHex.HasTerrain(MakaMekTerrains.Road).ShouldBeFalse();
        var bridge = mapHex.GetTerrain(MakaMekTerrains.Bridge) as BridgeTerrain;
        bridge.ShouldNotBeNull();
        bridge.Height.ShouldBe(1);
        bridge.ConstructionFactor.ShouldBe(EditMapViewModel.DefaultConstructionFactor);
    }

    [Fact]
    public async Task RaiseBridgeLevelCommand_IncreasesExistingBridgeHeight()
    {
        var map = CreateMap(3, 3);
        var hex = new Hex(new HexCoordinates(1, 1));
        hex.AddTerrain(new WaterTerrain(0));
        hex.AddTerrain(new BridgeTerrain(1, 60));
        map.AddHex(hex);
        _sut.Initialize(map);
        SelectHexViaCursor(_sut, hex);

        await _sut.RaiseBridgeLevelCommand.ExecuteAsync();

        var mapHex = map.GetHex(new HexCoordinates(1, 1));
        mapHex.ShouldNotBeNull();
        var bridge = mapHex.GetTerrain(MakaMekTerrains.Bridge) as BridgeTerrain;
        bridge.ShouldNotBeNull();
        bridge.Height.ShouldBe(2);
        bridge.ConstructionFactor.ShouldBe(60);
    }

    [Fact]
    public async Task LowerBridgeLevelCommand_ConvertsBridgeToRoadOverNonWater()
    {
        var map = CreateMap(3, 3);
        var hex = new Hex(new HexCoordinates(1, 1));
        hex.AddTerrain(new ClearTerrain());
        hex.AddTerrain(new BridgeTerrain(1, 60));
        map.AddHex(hex);
        _sut.Initialize(map);
        SelectHexViaCursor(_sut, hex);

        var changedProperties = new List<string?>();
        _sut.PropertyChanged += (_, args) => changedProperties.Add(args.PropertyName);

        await _sut.LowerBridgeLevelCommand.ExecuteAsync();

        var mapHex = map.GetHex(new HexCoordinates(1, 1));
        mapHex.ShouldNotBeNull();
        mapHex.HasTerrain(MakaMekTerrains.Road).ShouldBeTrue();
        mapHex.HasTerrain(MakaMekTerrains.Bridge).ShouldBeFalse();
        changedProperties.ShouldContain(nameof(EditMapViewModel.IsBridgeSectionVisible));
    }

    [Fact]
    public async Task LowerBridgeLevelCommand_KeepsBridgeOverWater()
    {
        var map = CreateMap(3, 3);
        var hex = new Hex(new HexCoordinates(1, 1));
        hex.AddTerrain(new WaterTerrain(0));
        hex.AddTerrain(new BridgeTerrain(1, 60));
        map.AddHex(hex);
        _sut.Initialize(map);
        SelectHexViaCursor(_sut, hex);

        await _sut.LowerBridgeLevelCommand.ExecuteAsync();

        var mapHex = map.GetHex(new HexCoordinates(1, 1));
        mapHex.ShouldNotBeNull();
        mapHex.HasTerrain(MakaMekTerrains.Bridge).ShouldBeTrue();
        var bridge = mapHex.GetTerrain(MakaMekTerrains.Bridge) as BridgeTerrain;
        bridge.ShouldNotBeNull();
        bridge.Height.ShouldBe(0);
    }

    [Fact]
    public async Task LowerBridgeLevelCommand_WhenNoBridge_ShouldNotModifyHex()
    {
        var map = CreateMap(3, 3);
        var hex = new Hex(new HexCoordinates(1, 1));
        hex.AddTerrain(new ClearTerrain());
        map.AddHex(hex);
        _sut.Initialize(map);
        SelectHexViaCursor(_sut, hex);

        await _sut.LowerBridgeLevelCommand.ExecuteAsync();

        var mapHex = map.GetHex(new HexCoordinates(1, 1));
        mapHex.ShouldNotBeNull();
        mapHex.HasTerrain(MakaMekTerrains.Bridge).ShouldBeFalse();
        mapHex.HasTerrain(MakaMekTerrains.Road).ShouldBeFalse();
    }

    [Fact]
    public async Task IncreaseConstructionFactorCommand_ShouldIncreaseByStep()
    {
        var map = CreateMap(3, 3);
        var hex = new Hex(new HexCoordinates(1, 1));
        hex.AddTerrain(new WaterTerrain(0));
        hex.AddTerrain(new BridgeTerrain(1, 60));
        map.AddHex(hex);
        _sut.Initialize(map);
        SelectHexViaCursor(_sut, hex);
        var changedProperties = new List<string?>();
        _sut.PropertyChanged += (_, args) => changedProperties.Add(args.PropertyName);

        await _sut.IncreaseConstructionFactorCommand.ExecuteAsync();

        var mapHex = map.GetHex(new HexCoordinates(1, 1));
        mapHex.ShouldNotBeNull();
        var bridge = mapHex.GetTerrain(MakaMekTerrains.Bridge) as BridgeTerrain;
        bridge.ShouldNotBeNull();
        bridge.ConstructionFactor.ShouldBe(65);
        changedProperties.ShouldContain(nameof(EditMapViewModel.IsBridgeSectionVisible));
    }

    [Fact]
    public async Task DecreaseConstructionFactorCommand_ShouldDecreaseByStep()
    {
        var map = CreateMap(3, 3);
        var hex = new Hex(new HexCoordinates(1, 1));
        hex.AddTerrain(new WaterTerrain(0));
        hex.AddTerrain(new BridgeTerrain(1, 60));
        map.AddHex(hex);
        _sut.Initialize(map);
        SelectHexViaCursor(_sut, hex);

        await _sut.DecreaseConstructionFactorCommand.ExecuteAsync();

        var mapHex = map.GetHex(new HexCoordinates(1, 1));
        mapHex.ShouldNotBeNull();
        var bridge = mapHex.GetTerrain(MakaMekTerrains.Bridge) as BridgeTerrain;
        bridge.ShouldNotBeNull();
        bridge.ConstructionFactor.ShouldBe(55);
    }

    [Fact]
    public async Task IncreaseConstructionFactorCommand_ShouldNotExceedMax()
    {
        var map = CreateMap(3, 3);
        var hex = new Hex(new HexCoordinates(1, 1));
        hex.AddTerrain(new WaterTerrain(0));
        hex.AddTerrain(new BridgeTerrain(1, 500));
        map.AddHex(hex);
        _sut.Initialize(map);
        SelectHexViaCursor(_sut, hex);

        await _sut.IncreaseConstructionFactorCommand.ExecuteAsync();

        var mapHex = map.GetHex(new HexCoordinates(1, 1));
        mapHex.ShouldNotBeNull();
        var bridge = mapHex.GetTerrain(MakaMekTerrains.Bridge) as BridgeTerrain;
        bridge.ShouldNotBeNull();
        bridge.ConstructionFactor.ShouldBe(500);
    }

    [Fact]
    public async Task DecreaseConstructionFactorCommand_ShouldNotGoBelowMin()
    {
        var map = CreateMap(3, 3);
        var hex = new Hex(new HexCoordinates(1, 1));
        hex.AddTerrain(new WaterTerrain(0));
        hex.AddTerrain(new BridgeTerrain(1, 0));
        map.AddHex(hex);
        _sut.Initialize(map);
        SelectHexViaCursor(_sut, hex);

        await _sut.DecreaseConstructionFactorCommand.ExecuteAsync();

        var mapHex = map.GetHex(new HexCoordinates(1, 1));
        mapHex.ShouldNotBeNull();
        var bridge = mapHex.GetTerrain(MakaMekTerrains.Bridge) as BridgeTerrain;
        bridge.ShouldNotBeNull();
        bridge.ConstructionFactor.ShouldBe(0);
    }

    [Fact]
    public async Task RaiseBridgeLevelCommand_ShouldFireHexUpdated()
    {
        var map = CreateMap(3, 3);
        var hex = new Hex(new HexCoordinates(1, 1));
        hex.AddTerrain(new ClearTerrain());
        hex.AddTerrain(new RoadTerrain());
        map.AddHex(hex);
        _sut.Initialize(map);
        SelectHexViaCursor(_sut, hex);

        Hex? updatedHex = null;
        _sut.HexUpdated += h => updatedHex = h;

        await _sut.RaiseBridgeLevelCommand.ExecuteAsync();

        updatedHex.ShouldNotBeNull();
        updatedHex.HasTerrain(MakaMekTerrains.Bridge).ShouldBeTrue();
    }

    [Fact]
    public async Task LowerBridgeLevelCommand_ShouldFireHexUpdated()
    {
        var map = CreateMap(3, 3);
        var hex = new Hex(new HexCoordinates(1, 1));
        hex.AddTerrain(new ClearTerrain());
        hex.AddTerrain(new BridgeTerrain(1, 60));
        map.AddHex(hex);
        _sut.Initialize(map);
        SelectHexViaCursor(_sut, hex);

        Hex? updatedHex = null;
        _sut.HexUpdated += h => updatedHex = h;

        await _sut.LowerBridgeLevelCommand.ExecuteAsync();

        updatedHex.ShouldNotBeNull();
        updatedHex.HasTerrain(MakaMekTerrains.Road).ShouldBeTrue();
    }

    [Fact]
    public async Task IncreaseConstructionFactorCommand_ShouldFireHexUpdated()
    {
        var map = CreateMap(3, 3);
        var hex = new Hex(new HexCoordinates(1, 1));
        hex.AddTerrain(new WaterTerrain(0));
        hex.AddTerrain(new BridgeTerrain(1, 60));
        map.AddHex(hex);
        _sut.Initialize(map);
        SelectHexViaCursor(_sut, hex);

        Hex? updatedHex = null;
        _sut.HexUpdated += h => updatedHex = h;

        await _sut.IncreaseConstructionFactorCommand.ExecuteAsync();

        updatedHex.ShouldNotBeNull();
        var bridge = updatedHex.GetTerrain(MakaMekTerrains.Bridge) as BridgeTerrain;
        bridge.ShouldNotBeNull();
        bridge.ConstructionFactor.ShouldBe(65);
    }

    [Fact]
    public async Task DecreaseConstructionFactorCommand_ShouldFireHexUpdated()
    {
        var map = CreateMap(3, 3);
        var hex = new Hex(new HexCoordinates(1, 1));
        hex.AddTerrain(new WaterTerrain(0));
        hex.AddTerrain(new BridgeTerrain(1, 60));
        map.AddHex(hex);
        _sut.Initialize(map);
        SelectHexViaCursor(_sut, hex);

        Hex? updatedHex = null;
        _sut.HexUpdated += h => updatedHex = h;

        await _sut.DecreaseConstructionFactorCommand.ExecuteAsync();

        updatedHex.ShouldNotBeNull();
        var bridge = updatedHex.GetTerrain(MakaMekTerrains.Bridge) as BridgeTerrain;
        bridge.ShouldNotBeNull();
        bridge.ConstructionFactor.ShouldBe(55);
    }

    [Fact]
    public async Task RaiseBridgeLevelCommand_WhenNoHexSelected_ShouldNotModifyMap()
    {
        var map = CreateMap(3, 3);
        var hex = new Hex(new HexCoordinates(1, 1));
        hex.AddTerrain(new ClearTerrain());
        hex.AddTerrain(new RoadTerrain());
        map.AddHex(hex);
        _sut.Initialize(map);

        await _sut.RaiseBridgeLevelCommand.ExecuteAsync();

        var mapHex = map.GetHex(new HexCoordinates(1, 1));
        mapHex.ShouldNotBeNull();
        mapHex.HasTerrain(MakaMekTerrains.Road).ShouldBeTrue();
    }

    [Fact]
    public void HandleHexSelection_RoadBridgeTool_ShouldNotOpenHexInfo()
    {
        var map = CreateMap(3, 3);
        var hex = new Hex(new HexCoordinates(1, 1));
        hex.AddTerrain(new ClearTerrain());
        map.AddHex(hex);
        _sut.Initialize(map);
        _sut.SelectedTool = _sut.AvailableTools.First(t => t.Type == ToolType.RoadBridge);

        _sut.HandleHexSelection(hex);

        _sut.IsHexInfoVisible.ShouldBeFalse();
        _sut.HexViewModel.ShouldBeNull();
    }

    [Fact]
    public void Initialize_ShouldContainRoadBridgeTool()
    {
        var map = CreateMap(1, 1);
        _sut.Initialize(map);

        _sut.AvailableTools.Any(t => t.Type == ToolType.RoadBridge).ShouldBeTrue();
    }

    [Fact]
    public void SelectingRoadBridgeTool_ShouldSetActiveEditModeToRoadBridge()
    {
        var map = CreateMap(1, 1);
        _sut.Initialize(map);
        var tool = _sut.AvailableTools.First(t => t.Type == ToolType.RoadBridge);

        _sut.SelectedTool = tool;

        _sut.ActiveEditMode.ShouldBe(ToolType.RoadBridge);
    }

    // --- Biome tests ---

    private void SetupBiome(string biomeId, string name, IReadOnlySet<MakaMekTerrains>? supportedTerrains)
    {
        _assetService.GetBiomeManifest(biomeId).Returns(new Sanet.MakaMek.Assets.Models.Terrains.BiomeManifest
        {
            Id = biomeId,
            Name = name,
            SupportedTerrains = supportedTerrains
        });
        _assetService.TryGetSupportedTerrains(biomeId, out Arg.Any<IReadOnlySet<MakaMekTerrains>?>())
            .Returns(callInfo =>
            {
                callInfo[1] = supportedTerrains;
                return true;
            });
    }

    private void SetupConfirmation(bool confirm)
    {
        var selectedAction = new UiAction
        {
            Title = confirm ? "Dialog_Yes" : "Dialog_No"
        };
        _navigationService.AskForActionAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<UiAction>(),
                Arg.Any<UiAction>())
            .Returns(selectedAction);
    }

    [Fact]
    public async Task AttachHandlers_ShouldLoadBiomesAndSelectCurrentBiome()
    {
        const string biomeId = "makamek.biomes.grasslands";
        SetupBiome(biomeId, "Grasslands", null);
        var biomes = new TaskCompletionSource<IEnumerable<string>>();
        _assetService.GetLoadedBiomes().Returns(biomes.Task);
        var map = CreateMap(3, 3, biomeId);
        _sut.Initialize(map);
        _assetService.ClearReceivedCalls();

        _sut.AttachHandlers();
        _ = _assetService.Received(1).GetLoadedBiomes();

        var load = _sut.LoadBiomesAsync();
        biomes.SetResult([biomeId]);
        await load;
        await _assetService.Received(1).GetLoadedBiomes();

        _sut.BiomeOptions.Select(option => option.Id).ShouldContain(biomeId);
        _sut.SelectedBiome.ShouldNotBeNull();
        _sut.SelectedBiome.Id.ShouldBe(biomeId);
        _sut.CurrentBiomeName.ShouldBe("Grasslands");
    }

    [Fact]
    public async Task LoadBiomesAsync_WhenCalledConcurrently_ShouldAwaitSameLoad()
    {
        var tcs = new TaskCompletionSource<IEnumerable<string>>();
        _assetService.GetLoadedBiomes().Returns(tcs.Task);

        var first = _sut.LoadBiomesAsync();
        var second = _sut.LoadBiomesAsync();

        tcs.SetResult(Array.Empty<string>());
        await Task.WhenAll(first, second);

        await _assetService.Received(1).GetLoadedBiomes();
    }

    [Fact]
    public async Task LoadBiomesAsync_WhenMapIsNull_ShouldSetCurrentBiomeNameEmpty()
    {
        _assetService.GetLoadedBiomes().Returns(Task.FromResult<IEnumerable<string>>(Array.Empty<string>()));

        await _sut.LoadBiomesAsync();

        _sut.CurrentBiomeName.ShouldBe(string.Empty);
    }

    [Fact]
    public async Task SelectBiomeAsync_WhenOptionIsNull_ShouldReturnFalse()
    {
        var map = CreateMap(3, 3);
        _sut.Initialize(map);

        var result = await _sut.SelectBiomeAsync(null);

        result.ShouldBeFalse();
    }

    [Fact]
    public async Task SelectBiomeAsync_WhenMapIsNull_ShouldReturnFalse()
    {
        var option = new Sanet.MakaMek.Presentation.ViewModels.Maps.BiomeOption("id", "Name");

        var result = await _sut.SelectBiomeAsync(option);

        result.ShouldBeFalse();
    }

    [Fact]
    public async Task SelectBiomeAsync_WhenOptionUnavailable_ShouldReturnFalse()
    {
        var map = CreateMap(3, 3);
        _sut.Initialize(map);
        var option = new Sanet.MakaMek.Presentation.ViewModels.Maps.BiomeOption("id", "Name", isAvailable: false);

        var result = await _sut.SelectBiomeAsync(option);

        result.ShouldBeFalse();
    }

    [Fact]
    public async Task SelectBiomeAsync_WhenSameBiome_ShouldReturnTrueAndKeepSelection()
    {
        const string biomeId = "makamek.biomes.grasslands";
        SetupBiome(biomeId, "Grasslands", null);
        _assetService.GetLoadedBiomes().Returns(Task.FromResult<IEnumerable<string>>([biomeId]));
        var map = CreateMap(3, 3, biomeId);
        _sut.Initialize(map);
        await _sut.LoadBiomesAsync();
        var option = _sut.BiomeOptions.First(o => o.Id == biomeId);

        var result = await _sut.SelectBiomeAsync(option);

        result.ShouldBeTrue();
        _sut.SelectedBiome.ShouldBeSameAs(option);
        _sut.CurrentBiomeName.ShouldBe("Grasslands");
    }

    [Fact]
    public async Task SelectBiomeAsync_WhenCreateWithBiomeThrows_ShouldReturnFalseAndKeepMap()
    {
        const string sourceBiome = "makamek.biomes.grasslands";
        const string targetBiome = "makamek.biomes.desert";
        SetupBiome(sourceBiome, "Grasslands", null);
        SetupBiome(targetBiome, "Desert", new HashSet<MakaMekTerrains> { MakaMekTerrains.Clear });
        _assetService.GetLoadedBiomes().Returns(Task.FromResult<IEnumerable<string>>([sourceBiome, targetBiome]));

        var factory = Substitute.For<IBattleMapFactory>();
        factory.CreateWithBiome(Arg.Any<IBattleMap>(), Arg.Any<string>())
            .Returns(_ => throw new InvalidOperationException("boom"));
        var biomeService = new MapBiomeService(_assetService, factory);
        var sut = new EditMapViewModel(_fileService, _pdfExportService, _assetService, _localizationService,
            _logger, _bitmaskService, _scheduler, biomeService);
        sut.SetNavigationService(_navigationService);

        var map = CreateMap(3, 3, sourceBiome);
        sut.Initialize(map);
        await sut.LoadBiomesAsync();

        var result = await sut.SelectBiomeAsync(new Sanet.MakaMek.Presentation.ViewModels.Maps.BiomeOption(
            targetBiome, "Desert", true, new HashSet<MakaMekTerrains> { MakaMekTerrains.Clear }));

        result.ShouldBeFalse();
        sut.Map.ShouldBeSameAs(map);
    }

    [Fact]
    public async Task SelectBiomeAsync_WhenSelectedHexMissingInNewMap_ShouldClearHexInfo()
    {
        const string sourceBiome = "makamek.biomes.grasslands";
        const string targetBiome = "makamek.biomes.snow";
        SetupBiome(sourceBiome, "Grasslands", null);
        SetupBiome(targetBiome, "Snow", null);
        _assetService.GetLoadedBiomes().Returns(Task.FromResult<IEnumerable<string>>([sourceBiome, targetBiome]));

        var sourceMap = CreateMap(3, 3, sourceBiome);
        var selectedHex = new Hex(new HexCoordinates(1, 1));
        selectedHex.AddTerrain(new ClearTerrain());
        sourceMap.AddHex(selectedHex);
        _sut.Initialize(sourceMap);
        await _sut.LoadBiomesAsync();
        SelectHexViaCursor(_sut, selectedHex);
        _sut.IsHexInfoVisible.ShouldBeTrue();

        var newMap = CreateMap(3, 3, targetBiome); // no hex at 1,1
        var factory = Substitute.For<IBattleMapFactory>();
        factory.CreateWithBiome(Arg.Any<IBattleMap>(), Arg.Any<string>()).Returns(newMap);
        var biomeService = new MapBiomeService(_assetService, factory);
        var sut = new EditMapViewModel(_fileService, _pdfExportService, _assetService, _localizationService,
            _logger, _bitmaskService, _scheduler, biomeService);
        sut.SetNavigationService(_navigationService);
        sut.Initialize(sourceMap);
        await sut.LoadBiomesAsync();
        SelectHexViaCursor(sut, selectedHex);

        var result = await sut.SelectBiomeAsync(new Sanet.MakaMek.Presentation.ViewModels.Maps.BiomeOption(
            targetBiome, "Snow", true, null));

        result.ShouldBeTrue();
        sut.HexViewModel.ShouldBeNull();
        sut.IsHexInfoVisible.ShouldBeFalse();
        sut.Map.ShouldBeSameAs(newMap);
    }

    [Fact]
    public void HandleHexSelection_BridgeTerrain_OnNonWaterHex_ShouldFallbackToRoad()
    {
        var map = CreateMap(3, 3);
        var hex = new Hex(new HexCoordinates(1, 1));
        hex.AddTerrain(new ClearTerrain());
        map.AddHex(hex);
        _sut.Initialize(map);
        _sut.SelectedTerrain = new BridgeTerrain(2, 60);

        var result = _sut.HandleHexSelection(hex);

        result.ShouldNotBeNull();
        result.HasTerrain(MakaMekTerrains.Road).ShouldBeTrue();
        result.HasTerrain(MakaMekTerrains.Bridge).ShouldBeFalse();
    }
}
