using System.Reactive.Concurrency;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Sanet.Localization;
using Sanet.MakaMek.Assets.Services;
using Sanet.MakaMek.Map.Data;
using Sanet.MakaMek.Map.Factories;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.Terrains;
using Sanet.MakaMek.Map.Services;
using Sanet.MakaMek.MapEditor.Models;
using Sanet.MakaMek.MapEditor.Services;
using Sanet.MakaMek.MapEditor.ViewModels;
using Sanet.MakaMek.Presentation.ViewModels.Maps;
using Sanet.MakaMek.Services;
using Sanet.MVVM.Core.Models;
using Sanet.MVVM.Core.Services;
using Shouldly;
using Xunit;

namespace MakaMek.MapEditor.Test.ViewModels;

public class EditMapViewModelBiomeTests
{
    private const string GrasslandsId = "makamek.biomes.grasslands";
    private const string DesertId = "makamek.biomes.desert";
    private const string SnowId = "makamek.biomes.snow";

    private static readonly IReadOnlySet<MakaMekTerrains> DesertTerrains =
        new HashSet<MakaMekTerrains> { MakaMekTerrains.Clear, MakaMekTerrains.Rough };

    private readonly IFileService _fileService = Substitute.For<IFileService>();
    private readonly IPdfExportService _pdfExportService = Substitute.For<IPdfExportService>();
    private readonly ITerrainAssetService _assetService = Substitute.For<ITerrainAssetService>();
    private readonly ILocalizationService _localizationService = Substitute.For<ILocalizationService>();
    private readonly ILogger<EditMapViewModel> _logger = Substitute.For<ILogger<EditMapViewModel>>();
    private readonly ITerrainBitmaskService _bitmaskService = Substitute.For<ITerrainBitmaskService>();
    private readonly INavigationService _navigationService = Substitute.For<INavigationService>();
    private readonly EditMapViewModel _sut;

    public EditMapViewModelBiomeTests()
    {
        _localizationService.GetString(Arg.Any<string>()).Returns(callInfo => callInfo.Arg<string>());
        _localizationService.GetString("EditMap_ChangeBiomeConfirmMessage").Returns(
            "Changing biome to {0} will replace unsupported terrain types ({1}) on {2} hex(es) with Clear. Continue?");

        var factory = new BattleMapFactory(
            compatibilityPolicy: new BiomeTerrainCompatibilityPolicy(_assetService));
        _sut = new EditMapViewModel(
            _fileService,
            _pdfExportService,
            _assetService,
            _localizationService,
            _logger,
            _bitmaskService,
            ImmediateScheduler.Instance,
            new MapBiomeService(_assetService, factory));
        _sut.SetNavigationService(_navigationService);
    }

    private void SetupSupported(string biomeId, IReadOnlySet<MakaMekTerrains>? supportedTerrains, bool known = true)
    {
        _assetService.TryGetSupportedTerrains(biomeId, out Arg.Any<IReadOnlySet<MakaMekTerrains>?>())
            .Returns(callInfo =>
            {
                callInfo[1] = supportedTerrains;
                return known;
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

    private static BattleMap CreateMap(int width = 4, int height = 4, string biome = GrasslandsId) =>
        (BattleMap)new BattleMapFactory().CreateEmpty(width, height, biome);

    private static Hex AddHex(BattleMap map, int q, int r, int level, params Terrain[] terrains)
    {
        var hex = new Hex(new HexCoordinates(q, r), level);
        foreach (var terrain in terrains)
            hex.AddTerrain(terrain);
        map.AddHex(hex);
        return hex;
    }

    private static void SelectCursor(EditMapViewModel sut, Hex hex)
    {
        sut.SelectedTool = new ToolItem("Cursor", ToolType.Cursor);
        sut.HandleHexSelection(hex);
    }

    [Fact]
    public void Initialize_WhenBiomeUniversal_ShowsAllTerrainToolsExcludingPavement()
    {
        SetupSupported(GrasslandsId, null);
        var map = CreateMap();
        AddHex(map, 1, 1, 0, new ClearTerrain());

        _sut.Initialize(map);

        _sut.AvailableTerrains.Select(t => t.Id).ShouldBe(
        [
            MakaMekTerrains.Clear,
            MakaMekTerrains.LightWoods,
            MakaMekTerrains.HeavyWoods,
            MakaMekTerrains.Rough,
            MakaMekTerrains.Water,
            MakaMekTerrains.Rubble
        ]);
        _sut.AvailableTools.Count(t => t.Type == ToolType.Terrain).ShouldBe(6);
        _sut.AvailableTools.Any(t => t.Type == ToolType.RoadBridge).ShouldBeTrue();
        _sut.AvailableTools.Any(t => t.Type == ToolType.IncreaseWaterDepth).ShouldBeTrue();
        _sut.AvailableTools.Any(t => t.Type == ToolType.DecreaseWaterDepth).ShouldBeTrue();
        _sut.AvailableTools.Any(t => t.Type == ToolType.Cursor).ShouldBeTrue();
        _sut.AvailableTools.Any(t => t.Type == ToolType.RaiseLevel).ShouldBeTrue();
        _sut.AvailableTools.Any(t => t.Type == ToolType.LowerLevel).ShouldBeTrue();
        _sut.AvailableTools.Any(t => t.Type == ToolType.Terrain && t.Terrain?.Id == MakaMekTerrains.Pavement)
            .ShouldBeFalse();
        _sut.AvailableTools
            .Single(t => t.Type == ToolType.Terrain && t.Terrain?.Id == MakaMekTerrains.Rubble)
            .ImagePath.ShouldNotBeNull()
            .ShouldEndWith("/terrain/rubble.png");
    }

    [Fact]
    public void Initialize_WhenBiomeListsPavement_DoesNotShowPavementTool()
    {
        var supportedTerrains = new HashSet<MakaMekTerrains>
        {
            MakaMekTerrains.Clear,
            MakaMekTerrains.Pavement,
            MakaMekTerrains.Rubble
        };
        SetupSupported(GrasslandsId, supportedTerrains);
        var map = CreateMap();
        var hex = AddHex(map, 1, 1, 0, new ClearTerrain());

        _sut.Initialize(map);

        _sut.AvailableTerrains.Select(t => t.Id).ShouldBe(
            [MakaMekTerrains.Clear, MakaMekTerrains.Rubble]);
        _sut.AvailableTools.Any(t => t.Type == ToolType.Terrain && t.Terrain?.Id == MakaMekTerrains.Pavement)
            .ShouldBeFalse();
        _sut.IsTerrainSupported(MakaMekTerrains.Pavement).ShouldBeFalse();

        _sut.SelectedTerrain = new PavementTerrain();
        _sut.HandleHexSelection(hex);
        hex.HasTerrain(MakaMekTerrains.Pavement).ShouldBeFalse();
    }

    [Fact]
    public void Initialize_WhenBiomeUnknown_ShowsAllTerrainTools()
    {
        var map = CreateMap(4, 4, "custom.unknown");
        _assetService.TryGetSupportedTerrains("custom.unknown", out _).Returns(false);

        _sut.Initialize(map);

        _sut.AvailableTerrains.Count.ShouldBe(6);
        _sut.AvailableTools.Any(t => t.Type == ToolType.Terrain && t.Terrain?.Id == MakaMekTerrains.Pavement)
            .ShouldBeFalse();
        _sut.AvailableTools.Any(t => t.Type == ToolType.RoadBridge).ShouldBeTrue();
        _sut.AvailableTools.Any(t => t.Type == ToolType.IncreaseWaterDepth).ShouldBeTrue();
        _sut.AvailableTools.Any(t => t.Type == ToolType.DecreaseWaterDepth).ShouldBeTrue();
    }

    [Fact]
    public void Initialize_WhenBiomeRestricted_ShowsOnlySupportedTerrainTools()
    {
        SetupSupported(DesertId, DesertTerrains);
        var map = CreateMap(4, 4, DesertId);
        AddHex(map, 1, 1, 0, new ClearTerrain(), new RoughTerrain());

        _sut.Initialize(map);

        _sut.AvailableTerrains.Select(t => t.Id).ShouldBe(
            [MakaMekTerrains.Clear, MakaMekTerrains.Rough]);
        _sut.AvailableTools.Select(t => t.Type).ShouldBe(
        [
            ToolType.Cursor,
            ToolType.Terrain,
            ToolType.Terrain,
            ToolType.RaiseLevel,
            ToolType.LowerLevel
        ]);
        _sut.AvailableTools.Any(t => t.Type == ToolType.RoadBridge).ShouldBeFalse();
        _sut.AvailableTools.Any(t => t.Type == ToolType.IncreaseWaterDepth).ShouldBeFalse();
        _sut.AvailableTools.Any(t => t.Type == ToolType.DecreaseWaterDepth).ShouldBeFalse();
        _sut.SupportsWater.ShouldBeFalse();
        _sut.SupportsBridge.ShouldBeFalse();
    }

    [Fact]
    public async Task SelectedBiome_WhenSetThroughProperty_AppliesCompatibleBiomeAndRefreshesTools()
    {
        SetupSupported(GrasslandsId, null);
        SetupSupported(DesertId, DesertTerrains);
        var map = CreateMap(4, 4, GrasslandsId);
        AddHex(map, 1, 1, 2, new ClearTerrain(), new RoughTerrain());
        _sut.Initialize(map);

        _sut.SelectedBiome = new BiomeOption(DesertId, "Desert", true, DesertTerrains);

        _sut.Map.ShouldNotBeNull();
        _sut.Map.Biome.ShouldBe(DesertId);
        _sut.Map.GetHex(new HexCoordinates(1, 1)).ShouldNotBeNull().Level.ShouldBe(2);
        _sut.SelectedBiome.ShouldNotBeNull();
        _sut.SelectedBiome.Id.ShouldBe(DesertId);
        _sut.CurrentBiomeName.ShouldBe("Desert");
        _sut.AvailableTerrains.Select(t => t.Id).ShouldBe(
            [MakaMekTerrains.Clear, MakaMekTerrains.Rough]);
        await _navigationService.DidNotReceiveWithAnyArgs()
            .AskForActionAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<UiAction>(), Arg.Any<UiAction>());
    }

    [Fact]
    public async Task LoadBiomesAsync_LoadsOptionsAndCurrentBiomeName()
    {
        SetupSupported(DesertId, DesertTerrains);
        SetupSupported(GrasslandsId, null);
        _assetService.GetLoadedBiomes().Returns(Task.FromResult<IEnumerable<string>>([DesertId, GrasslandsId]));
        _assetService.GetBiomeManifest(DesertId).Returns(new Sanet.MakaMek.Assets.Models.Terrains.BiomeManifest
        {
            Id = DesertId,
            Name = "Desert",
            SupportedTerrains = DesertTerrains
        });
        _assetService.GetBiomeManifest(GrasslandsId).Returns(new Sanet.MakaMek.Assets.Models.Terrains.BiomeManifest
        {
            Id = GrasslandsId,
            Name = "Grasslands"
        });
        var map = CreateMap(4, 4, DesertId);
        AddHex(map, 1, 1, 0, new ClearTerrain());
        _sut.Initialize(map);
        _sut.CurrentBiomeName.ShouldBe(DesertId);

        await _sut.LoadBiomesAsync();

        _sut.BiomeOptions.Count.ShouldBe(2);
        _sut.BiomeOptions.Select(b => b.Name).ShouldBe(["Desert", "Grasslands"]);
        _sut.SelectedBiome.ShouldNotBeNull();
        _sut.SelectedBiome.Id.ShouldBe(DesertId);
        _sut.SelectedBiome.Name.ShouldBe("Desert");
        _sut.CurrentBiomeName.ShouldBe("Desert");
        _sut.AvailableTerrains.Select(t => t.Id).ShouldBe(
            [MakaMekTerrains.Clear, MakaMekTerrains.Rough]);
    }

    [Fact]
    public async Task LoadBiomesAsync_WhenCurrentBiomeMissing_ShowsFallbackId()
    {
        _assetService.GetLoadedBiomes().Returns(Task.FromResult<IEnumerable<string>>([DesertId]));
        _assetService.GetBiomeManifest(DesertId).Returns(new Sanet.MakaMek.Assets.Models.Terrains.BiomeManifest
        {
            Id = DesertId,
            Name = "Desert"
        });
        var map = CreateMap(4, 4, "custom.unknown");
        AddHex(map, 1, 1, 0, new ClearTerrain());
        _sut.Initialize(map);

        await _sut.LoadBiomesAsync();

        _sut.BiomeOptions.Select(b => b.Id).ShouldBe([DesertId, "custom.unknown"]);
        _sut.SelectedBiome.ShouldNotBeNull();
        _sut.SelectedBiome.Id.ShouldBe("custom.unknown");
        _sut.SelectedBiome.Name.ShouldBe("custom.unknown");
        _sut.CurrentBiomeName.ShouldBe("custom.unknown");
        _sut.AvailableTerrains.Count.ShouldBe(6);
    }

    [Fact]
    public async Task SelectBiomeAsync_WhenTargetCompatible_AppliesDirectlyWithoutConfirmation()
    {
        SetupSupported(GrasslandsId, null);
        SetupSupported(DesertId, DesertTerrains);
        var map = CreateMap(5, 4);
        var hex = AddHex(map, 1, 1, 2, new ClearTerrain(), new RoughTerrain());
        _sut.Initialize(map);
        var originalMap = _sut.Map;

        var result = await _sut.SelectBiomeAsync(new BiomeOption(DesertId, "Desert", true, DesertTerrains));

        result.ShouldBeTrue();
        await _navigationService.DidNotReceiveWithAnyArgs()
            .AskForActionAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<UiAction>(), Arg.Any<UiAction>());
        _sut.Map.ShouldNotBeNull();
        _sut.Map.ShouldNotBeSameAs(originalMap);
        _sut.Map.Biome.ShouldBe(DesertId);
        _sut.Map.Width.ShouldBe(5);
        _sut.Map.Height.ShouldBe(4);
        var resultHex = _sut.Map.GetHex(hex.Coordinates).ShouldNotBeNull();
        resultHex.Level.ShouldBe(2);
        resultHex.Biome.ShouldBe(DesertId);
        resultHex.HasTerrain(MakaMekTerrains.Clear).ShouldBeTrue();
        resultHex.HasTerrain(MakaMekTerrains.Rough).ShouldBeTrue();
        _sut.SelectedBiome.ShouldNotBeNull();
        _sut.SelectedBiome.Id.ShouldBe(DesertId);
        _sut.CurrentBiomeName.ShouldBe("Desert");
        _sut.AvailableTerrains.Select(t => t.Id).ShouldBe(
            [MakaMekTerrains.Clear, MakaMekTerrains.Rough]);
        _sut.AvailableTools.Any(t => t.Type == ToolType.RoadBridge).ShouldBeFalse();
        _sut.AvailableTools.Any(t => t.Type == ToolType.IncreaseWaterDepth).ShouldBeFalse();
    }

    [Fact]
    public async Task SelectBiomeAsync_WhenTargetHasUnsupportedTerrains_AsksConfirmationWithDetails()
    {
        SetupSupported(GrasslandsId, null);
        SetupSupported(DesertId, DesertTerrains);
        var map = CreateMap(5, 4);
        AddHex(map, 1, 1, 2, new LightWoodsTerrain(), new RoadTerrain());
        AddHex(map, 2, 2, 1, new WaterTerrain(-1), new BridgeTerrain(1, 60));
        AddHex(map, 3, 3, 3, new ClearTerrain(), new RoughTerrain());
        _sut.Initialize(map);

        string? capturedTitle = null;
        string? capturedMessage = null;
        _navigationService.When(nav => nav.AskForActionAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<UiAction>(),
                Arg.Any<UiAction>()))
            .Do(callInfo =>
            {
                capturedTitle = callInfo.ArgAt<string>(0);
                capturedMessage = callInfo.ArgAt<string>(1);
            });
        SetupConfirmation(confirm: true);

        var result = await _sut.SelectBiomeAsync(new BiomeOption(DesertId, "Desert", true, DesertTerrains));

        result.ShouldBeTrue();
        capturedTitle.ShouldBe("EditMap_ChangeBiomeConfirmTitle");
        capturedMessage.ShouldNotBeNull();
        capturedMessage.ShouldContain("Desert");
        capturedMessage.ShouldContain("Terrain_LightWoods");
        capturedMessage.ShouldContain("Terrain_Water");
        capturedMessage.ShouldContain("Terrain_Bridge");
        capturedMessage.ShouldContain("Terrain_Road");
        capturedMessage.ShouldContain(" on 2 hex(es) ");
    }

    [Fact]
    public async Task SelectBiomeAsync_WhenConfirmed_ReplacesUnsupportedTerrainsAndPersistsBiome()
    {
        SetupSupported(GrasslandsId, null);
        SetupSupported(DesertId, DesertTerrains);
        var map = CreateMap(5, 4);
        AddHex(map, 1, 1, 2, new LightWoodsTerrain(), new RoadTerrain());
        AddHex(map, 2, 2, 1, new WaterTerrain(-1), new BridgeTerrain(1, 60));
        AddHex(map, 3, 3, 3, new ClearTerrain(), new RoughTerrain());
        _sut.Initialize(map);
        SelectCursor(_sut, map.GetHex(new HexCoordinates(1, 1))!);
        SetupConfirmation(confirm: true);

        var result = await _sut.SelectBiomeAsync(new BiomeOption(DesertId, "Desert", true, DesertTerrains));

        result.ShouldBeTrue();
        var newMap = _sut.Map.ShouldNotBeNull();
        newMap.Biome.ShouldBe(DesertId);
        newMap.Width.ShouldBe(5);
        newMap.Height.ShouldBe(4);
        newMap.GetHexes().Count().ShouldBe(3);
        newMap.GetHexes().All(hex => hex.Biome == DesertId).ShouldBeTrue();

        var replacedPairHex = newMap.GetHex(new HexCoordinates(1, 1)).ShouldNotBeNull();
        replacedPairHex.Level.ShouldBe(2);
        replacedPairHex.HasTerrain(MakaMekTerrains.Clear).ShouldBeTrue();
        replacedPairHex.HasTerrain(MakaMekTerrains.LightWoods).ShouldBeFalse();
        replacedPairHex.HasTerrain(MakaMekTerrains.Road).ShouldBeFalse();

        var replacedWaterHex = newMap.GetHex(new HexCoordinates(2, 2)).ShouldNotBeNull();
        replacedWaterHex.Level.ShouldBe(1);
        replacedWaterHex.HasTerrain(MakaMekTerrains.Clear).ShouldBeTrue();
        replacedWaterHex.HasTerrain(MakaMekTerrains.Water).ShouldBeFalse();
        replacedWaterHex.HasTerrain(MakaMekTerrains.Bridge).ShouldBeFalse();

        var preservedHex = newMap.GetHex(new HexCoordinates(3, 3)).ShouldNotBeNull();
        preservedHex.Level.ShouldBe(3);
        preservedHex.HasTerrain(MakaMekTerrains.Clear).ShouldBeTrue();
        preservedHex.HasTerrain(MakaMekTerrains.Rough).ShouldBeTrue();

        _sut.HexViewModel.ShouldNotBeNull();
        _sut.HexViewModel.Level.ShouldBe(2);
        _sut.HexViewModel.TerrainTypes.ShouldBe(["Terrain_Clear"]);
        _sut.AvailableTerrains.Select(t => t.Id).ShouldBe(
            [MakaMekTerrains.Clear, MakaMekTerrains.Rough]);
        _sut.AvailableTools.Any(t => t.Type == ToolType.RoadBridge).ShouldBeFalse();
        _sut.AvailableTools.Any(t => t.Type == ToolType.IncreaseWaterDepth).ShouldBeFalse();

        string? savedContent = null;
        await _fileService.SaveJsonFile(
            Arg.Any<string>(),
            Arg.Any<string>(),
            Arg.Do<string>(content => savedContent = content));
        await _sut.ExportMapCommand.ExecuteAsync();

        savedContent.ShouldNotBeNull();
        var savedData = JsonSerializer.Deserialize<BattleMapData>(savedContent).ShouldNotBeNull();
        savedData.Biome.ShouldBe(DesertId);
        savedData.HexData.Count.ShouldBe(3);
    }

    [Fact]
    public async Task SelectBiomeAsync_WhenConfirmationDeclined_KeepsMapToolsAndSelection()
    {
        SetupSupported(GrasslandsId, null);
        SetupSupported(DesertId, DesertTerrains);
        var map = CreateMap(5, 4);
        var hex = AddHex(map, 1, 1, 2, new LightWoodsTerrain());
        _sut.Initialize(map);
        var originalMap = _sut.Map;
        var originalTerrainIds = _sut.AvailableTerrains.Select(t => t.Id).ToList();
        var originalSelectedBiome = _sut.SelectedBiome;
        SetupConfirmation(confirm: false);

        var result = await _sut.SelectBiomeAsync(new BiomeOption(DesertId, "Desert", true, DesertTerrains));

        result.ShouldBeFalse();
        _sut.Map.ShouldBeSameAs(originalMap);
        _sut.Map.ShouldNotBeNull();
        _sut.Map.Biome.ShouldBe(GrasslandsId);
        hex.HasTerrain(MakaMekTerrains.LightWoods).ShouldBeTrue();
        hex.HasTerrain(MakaMekTerrains.Clear).ShouldBeFalse();
        _sut.AvailableTerrains.Select(t => t.Id).ShouldBe(originalTerrainIds);
        _sut.SelectedBiome.ShouldBeSameAs(originalSelectedBiome);
        _sut.CurrentBiomeName.ShouldBe(GrasslandsId);
    }

    [Fact]
    public async Task SelectBiomeAsync_WhenRestrictedToUniversal_RestoresAllToolsWithoutConfirmation()
    {
        SetupSupported(DesertId, DesertTerrains);
        SetupSupported(SnowId, null);
        var map = CreateMap(4, 4, DesertId);
        AddHex(map, 1, 1, 2, new ClearTerrain(), new RoughTerrain());
        _sut.Initialize(map);
        _sut.AvailableTerrains.Count.ShouldBe(2);

        var result = await _sut.SelectBiomeAsync(new BiomeOption(SnowId, "Snow", true, null));

        result.ShouldBeTrue();
        await _navigationService.DidNotReceiveWithAnyArgs()
            .AskForActionAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<UiAction>(), Arg.Any<UiAction>());
        _sut.Map.ShouldNotBeNull();
        _sut.Map.Biome.ShouldBe(SnowId);
        _sut.Map.GetHexes().All(hex => hex.Biome == SnowId).ShouldBeTrue();
        _sut.AvailableTerrains.Count.ShouldBe(6);
        _sut.AvailableTools.Any(t => t.Type == ToolType.RoadBridge).ShouldBeTrue();
        _sut.AvailableTools.Any(t => t.Type == ToolType.IncreaseWaterDepth).ShouldBeTrue();
        _sut.AvailableTools.Any(t => t.Type == ToolType.DecreaseWaterDepth).ShouldBeTrue();
        _sut.SelectedBiome.ShouldNotBeNull();
        _sut.SelectedBiome.Id.ShouldBe(SnowId);
    }

    [Fact]
    public async Task SelectBiomeAsync_WhenSelectedTerrainBecomesUnsupported_FallsBackToClearTerrain()
    {
        SetupSupported(GrasslandsId, null);
        SetupSupported(DesertId, DesertTerrains);
        var map = CreateMap(4, 4);
        AddHex(map, 1, 1, 0, new ClearTerrain());
        _sut.Initialize(map);
        _sut.SelectedTool = _sut.AvailableTools.Single(t =>
            t.Type == ToolType.Terrain && t.Terrain?.Id == MakaMekTerrains.LightWoods);
        _sut.SelectedTerrain?.Id.ShouldBe(MakaMekTerrains.LightWoods);

        var result = await _sut.SelectBiomeAsync(new BiomeOption(DesertId, "Desert", true, DesertTerrains));

        result.ShouldBeTrue();
        _sut.SelectedTerrain.ShouldNotBeNull();
        _sut.SelectedTerrain.Id.ShouldBe(MakaMekTerrains.Clear);
        _sut.SelectedTool.ShouldNotBeNull();
        _sut.SelectedTool.Type.ShouldBe(ToolType.Terrain);
        _sut.SelectedTool.Terrain?.Id.ShouldBe(MakaMekTerrains.Clear);
        _sut.ActiveEditMode.ShouldBe(ToolType.Terrain);
    }

    [Fact]
    public async Task SelectBiomeAsync_WhenSelectedToolBecomesUnsupported_FallsBackToCursor()
    {
        SetupSupported(GrasslandsId, null);
        SetupSupported(DesertId, DesertTerrains);
        var map = CreateMap(4, 4);
        AddHex(map, 1, 1, 0, new ClearTerrain());
        _sut.Initialize(map);
        _sut.SelectedTool = _sut.AvailableTools.Single(t => t.Type == ToolType.IncreaseWaterDepth);

        var result = await _sut.SelectBiomeAsync(new BiomeOption(DesertId, "Desert", true, DesertTerrains));

        result.ShouldBeTrue();
        _sut.SelectedTool.ShouldNotBeNull();
        _sut.SelectedTool.Type.ShouldBe(ToolType.Cursor);
        _sut.ActiveEditMode.ShouldBe(ToolType.Cursor);
        _sut.IsCursorActive.ShouldBeTrue();
    }

    [Fact]
    public void HexInfo_WhenBiomeRestricted_FlagsWaterAndBridgeSectionsHidden()
    {
        SetupSupported(DesertId, DesertTerrains);
        var map = CreateMap(4, 4, DesertId);
        var hex = AddHex(map, 1, 1, 0, new WaterTerrain(-1), new BridgeTerrain(1, 60));
        _sut.Initialize(map);

        SelectCursor(_sut, hex);

        _sut.HexViewModel.ShouldNotBeNull();
        _sut.HexViewModel.IsWater.ShouldBeTrue();
        _sut.HexViewModel.IsBridge.ShouldBeTrue();
        _sut.SupportsWater.ShouldBeFalse();
        _sut.SupportsBridge.ShouldBeFalse();
        _sut.IsWaterSectionVisible.ShouldBeFalse();
        _sut.IsBridgeSectionVisible.ShouldBeFalse();
    }

    [Fact]
    public void HexInfo_WhenBiomeUniversal_FlagsWaterAndBridgeSectionsVisible()
    {
        SetupSupported(GrasslandsId, null);
        var map = CreateMap(4, 4);
        var hex = AddHex(map, 1, 1, 0, new WaterTerrain(-1), new BridgeTerrain(1, 60));
        _sut.Initialize(map);

        SelectCursor(_sut, hex);

        _sut.HexViewModel.ShouldNotBeNull();
        _sut.SupportsWater.ShouldBeTrue();
        _sut.SupportsBridge.ShouldBeTrue();
        _sut.IsWaterSectionVisible.ShouldBeTrue();
        _sut.IsBridgeSectionVisible.ShouldBeTrue();
    }

    [Fact]
    public async Task CommandsAndTools_WhenTerrainUnsupported_DoNotApplyUnsupportedChanges()
    {
        SetupSupported(DesertId, DesertTerrains);
        var map = CreateMap(4, 4, DesertId);
        var hex = AddHex(map, 1, 1, 0, new WaterTerrain(-1), new BridgeTerrain(1, 60), new ClearTerrain());
        _sut.Initialize(map);
        SelectCursor(_sut, hex);
        var originalWaterDepth = (hex.GetTerrain(MakaMekTerrains.Water) as WaterTerrain)!.Height;
        var originalBridgeHeight = (hex.GetTerrain(MakaMekTerrains.Bridge) as BridgeTerrain)!.Height;
        var originalCf = (hex.GetTerrain(MakaMekTerrains.Bridge) as BridgeTerrain)!.ConstructionFactor;

        await _sut.IncreaseWaterDepthCommand.ExecuteAsync();
        await _sut.DecreaseWaterDepthCommand.ExecuteAsync();
        await _sut.RaiseBridgeLevelCommand.ExecuteAsync();
        await _sut.LowerBridgeLevelCommand.ExecuteAsync();
        await _sut.IncreaseConstructionFactorCommand.ExecuteAsync();
        await _sut.DecreaseConstructionFactorCommand.ExecuteAsync();

        (hex.GetTerrain(MakaMekTerrains.Water) as WaterTerrain).ShouldNotBeNull().Height.ShouldBe(originalWaterDepth);
        (hex.GetTerrain(MakaMekTerrains.Bridge) as BridgeTerrain).ShouldNotBeNull().Height.ShouldBe(originalBridgeHeight);
        (hex.GetTerrain(MakaMekTerrains.Bridge) as BridgeTerrain).ShouldNotBeNull().ConstructionFactor.ShouldBe(originalCf);

        _sut.SelectedTerrain = new PavementTerrain();
        var terrainResult = _sut.HandleHexSelection(hex);
        terrainResult.ShouldBe(hex);
        hex.HasTerrain(MakaMekTerrains.Pavement).ShouldBeFalse();

        var waterHex = AddHex(map, 2, 2, 0, new ClearTerrain());
        _sut.SelectedTool = new ToolItem("Water", ToolType.Terrain, new WaterTerrain(-1));
        _sut.HandleHexSelection(waterHex);
        waterHex.HasTerrain(MakaMekTerrains.Water).ShouldBeFalse();

        var roadHex = AddHex(map, 3, 3, 0, new ClearTerrain());
        _sut.SelectedTool = new ToolItem("RoadBridge", ToolType.RoadBridge);
        _sut.HandleHexSelection(roadHex);
        roadHex.HasTerrain(MakaMekTerrains.Road).ShouldBeFalse();

        var levelHex = AddHex(map, 4, 4, 2, new ClearTerrain());
        _sut.SelectedTool = new ToolItem("Raise", ToolType.RaiseLevel);
        var levelResult = _sut.HandleHexSelection(levelHex);
        levelResult.ShouldNotBeNull();
        levelResult.Level.ShouldBe(3);
    }

    [Fact]
    public async Task LowerBridgeLevelCommand_WhenRoadUnsupported_KeepsSupportedBridge()
    {
        SetupSupported(DesertId, new HashSet<MakaMekTerrains> { MakaMekTerrains.Clear, MakaMekTerrains.Bridge });
        var map = CreateMap(4, 4, DesertId);
        var hex = AddHex(map, 1, 1, 0, new ClearTerrain(), new BridgeTerrain(2, 60));
        _sut.Initialize(map);
        SelectCursor(_sut, hex);

        await _sut.LowerBridgeLevelCommand.ExecuteAsync();
        (hex.GetTerrain(MakaMekTerrains.Bridge) as BridgeTerrain).ShouldNotBeNull().Height.ShouldBe(1);

        await _sut.LowerBridgeLevelCommand.ExecuteAsync();
        var bridge = hex.GetTerrain(MakaMekTerrains.Bridge).ShouldBeOfType<BridgeTerrain>();
        bridge.Height.ShouldBe(0);
        bridge.ConstructionFactor.ShouldBe(60);
        hex.HasTerrain(MakaMekTerrains.Road).ShouldBeFalse();
    }

    [Fact]
    public async Task LoadBiomesAsync_WhenServiceThrows_LogsAndKeepsFallbackTools()
    {
        SetupSupported(GrasslandsId, null);
        _assetService.GetLoadedBiomes().Returns(
            Task.FromException<IEnumerable<string>>(new InvalidOperationException("offline")));
        var map = CreateMap(4, 4);
        AddHex(map, 1, 1, 0, new ClearTerrain());
        _sut.Initialize(map);

        await _sut.LoadBiomesAsync();

        _sut.AvailableTerrains.Count.ShouldBe(6);
        _sut.SelectedBiome.ShouldNotBeNull();
        _sut.SelectedBiome.Id.ShouldBe(GrasslandsId);
        _sut.CurrentBiomeName.ShouldBe(GrasslandsId);
    }

    [Fact]
    public async Task SelectBiomeAsync_WhenNewerSelectionQueued_IgnoresStaleConfirmation()
    {
        SetupSupported(GrasslandsId, null);
        SetupSupported(DesertId, DesertTerrains);
        SetupSupported(SnowId, null);
        var map = CreateMap(5, 4);
        AddHex(map, 1, 1, 2, new LightWoodsTerrain());
        _sut.Initialize(map);

        TaskCompletionSource<UiAction?> confirmation = new();
        _navigationService.AskForActionAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<UiAction>(),
                Arg.Any<UiAction>())
            .Returns(confirmation.Task);

        var first = _sut.SelectBiomeAsync(new BiomeOption(DesertId, "Desert", true, DesertTerrains));
        var second = _sut.SelectBiomeAsync(new BiomeOption(SnowId, "Snow", true, null));
        confirmation.SetResult(new UiAction { Title = "Dialog_Yes" });

        (await first).ShouldBeFalse();
        (await second).ShouldBeTrue();
        _sut.Map.ShouldNotBeNull();
        _sut.Map.Biome.ShouldBe(SnowId);
        _sut.SelectedBiome.ShouldNotBeNull();
        _sut.SelectedBiome.Id.ShouldBe(SnowId);
        _sut.CurrentBiomeName.ShouldBe("Snow");
        _sut.AvailableTerrains.Count.ShouldBe(6);
    }

    [Fact]
    public async Task SelectBiomeAsync_WhenPreviousSelectionFails_QueueRecoversForNextSelection()
    {
        SetupSupported(GrasslandsId, null);
        SetupSupported(DesertId, DesertTerrains);
        SetupSupported(SnowId, null);
        var map = CreateMap(5, 4);
        AddHex(map, 1, 1, 0, new LightWoodsTerrain());
        _sut.Initialize(map);
        _navigationService.When(nav => nav.AskForActionAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<UiAction>(),
                Arg.Any<UiAction>()))
            .Do(_ => throw new InvalidOperationException("dialog failed"));
        var changedProperties = new List<string?>();
        _sut.PropertyChanged += (_, args) => changedProperties.Add(args.PropertyName);

        var failed = _sut.SelectBiomeAsync(new BiomeOption(DesertId, "Desert", true, DesertTerrains));
        await Should.ThrowAsync<InvalidOperationException>(() => failed);

        changedProperties.ShouldContain(nameof(EditMapViewModel.SelectedBiome));

        var result = await _sut.SelectBiomeAsync(new BiomeOption(SnowId, "Snow", true, null));

        result.ShouldBeTrue();
        _sut.Map.ShouldNotBeNull();
        _sut.Map.Biome.ShouldBe(SnowId);
        _sut.SelectedBiome.ShouldNotBeNull();
        _sut.SelectedBiome.Id.ShouldBe(SnowId);
    }
}
