using Microsoft.Extensions.Logging;
using NSubstitute;
using Sanet.Localization;
using Sanet.MakaMek.Assets.Models.Terrains;
using Sanet.MakaMek.Assets.Services;
using Sanet.MakaMek.Core.Services;
using Sanet.MakaMek.Map.Factories;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.Terrains;
using Sanet.MakaMek.Map.Services;
using Sanet.MakaMek.MapEditor.Services;
using Sanet.MakaMek.MapEditor.ViewModels;
using Sanet.MakaMek.Presentation.ViewModels;
using Sanet.MakaMek.Presentation.ViewModels.Maps;
using Sanet.MakaMek.Services;
using Sanet.MVVM.Core.Models;
using Sanet.MVVM.Core.Services;
using Shouldly;
using Xunit;

namespace MakaMek.MapEditor.Test.ViewModels;

public class NewMapViewModelTests
{
    private readonly INavigationService _navigationService = Substitute.For<INavigationService>();
    private readonly NewMapViewModel _sut;
    private readonly IBattleMapFactory _mapFactory = Substitute.For<IBattleMapFactory>();
    private readonly ITerrainAssetService _assetService = Substitute.For<ITerrainAssetService>();
    private readonly ILocalizationService _localizationService = Substitute.For<ILocalizationService>();
    private readonly ILogger<MapConfigViewModel> _mapConfigLogger = Substitute.For<ILogger<MapConfigViewModel>>();
    private readonly ILogger<NewMapViewModel> _logger = Substitute.For<ILogger<NewMapViewModel>>();
    private readonly IMapPreviewRenderer _previewRenderer = Substitute.For<IMapPreviewRenderer>();
    private readonly IMapResourceProvider _mapResourceProvider = Substitute.For<IMapResourceProvider>();
    private readonly IFileService _fileService = Substitute.For<IFileService>();
    private readonly IDispatcherService _dispatcherService = Substitute.For<IDispatcherService>();
    private readonly MapConfigViewModel _mapConfig;

    public NewMapViewModelTests()
    {
        _localizationService.GetString(Arg.Any<string>()).Returns(callInfo => callInfo.Arg<string>());
        _dispatcherService.When(dispatcher => dispatcher.RunOnUIThread(Arg.Any<Action>()))
            .Do(callInfo => callInfo.Arg<Action>().Invoke());
        _dispatcherService.When(dispatcher => dispatcher.RunOnUIThread(Arg.Any<Func<Task>>()))
            .Do(callInfo => { _ = callInfo.Arg<Func<Task>>().Invoke(); });
        _dispatcherService.InvokeOnUIThread(Arg.Any<Action>())
            .Returns(callInfo =>
            {
                callInfo.Arg<Action>().Invoke();
                return Task.CompletedTask;
            });

        _mapConfig = new MapConfigViewModel(
            new MapGenerationService(_mapFactory, _previewRenderer, _assetService),
            new AvailableMapsService(
                _mapResourceProvider,
                _mapFactory,
                _previewRenderer,
                _fileService,
                _dispatcherService,
                Substitute.For<ILogger<AvailableMapsService>>(),
                _assetService),
            new MapSourceFilter(_localizationService),
            _dispatcherService,
            _mapConfigLogger,
            _localizationService,
            _assetService);

        _sut = new NewMapViewModel(
            _mapConfig,
            new MapBiomeService(_assetService, _mapFactory),
            _localizationService,
            _logger);
        _sut.SetNavigationService(_navigationService);
    }


    private const string GrasslandsId = "makamek.biomes.grasslands";
    private const string DesertId = "makamek.biomes.desert";
    private const string SnowId = "makamek.biomes.snow";

    private static readonly IReadOnlySet<MakaMekTerrains> DesertTerrains =
        new HashSet<MakaMekTerrains> { MakaMekTerrains.Clear, MakaMekTerrains.Rough };

    private void SetupBiome(string biomeId, string name, IReadOnlySet<MakaMekTerrains>? supportedTerrains)
    {
        _assetService.GetBiomeManifest(biomeId).Returns(new BiomeManifest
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

    private void SetupBiomeFactoryPassThrough()
    {
        _mapFactory.CreateWithBiome(Arg.Any<IBattleMap>(), Arg.Any<string>())
            .Returns(callInfo =>
            {
                var source = callInfo.ArgAt<IBattleMap>(0);
                var biome = callInfo.ArgAt<string>(1);
                return new BattleMapFactory().CreateWithBiome(source, biome);
            });
    }

    private void SelectMap(BattleMap map)
    {
        _sut.MapConfig.SelectMap(new MapPreviewItem { Name = "Test", Map = map });
    }

    private static BattleMap CreateMap(string biome, params (int Q, int R, int Level, Terrain[] Terrains)[] hexes)
    {
        var map = (BattleMap)new BattleMapFactory().CreateEmpty(5, 4, biome);
        foreach (var (q, r, level, terrains) in hexes)
        {
            var hex = new Hex(new HexCoordinates(q, r), level);
            foreach (var terrain in terrains)
                hex.AddTerrain(terrain);
            map.AddHex(hex);
        }

        return map;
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
    public void Constructor_ShouldCreateMapConfig()
    {
        _sut.MapConfig.ShouldNotBeNull();
    }

    [Fact]
    public void EditMapCommand_ShouldNotBeNull()
    {
        _sut.EditMapCommand.ShouldNotBeNull();
    }

    [Fact]
    public async Task EditMapCommand_WhenMapIsNull_ShouldNotNavigate()
    {
        await _sut.EditMapCommand.ExecuteAsync();

        await _navigationService.DidNotReceiveWithAnyArgs().NavigateToViewModelAsync<EditMapViewModel>();
    }

    [Fact]
    public async Task EditMapCommand_WhenMapIsNull_ShouldNotGetEditViewModel()
    {
        await _sut.EditMapCommand.ExecuteAsync();

        _navigationService.DidNotReceive().GetViewModel<EditMapViewModel>();
    }

    [Fact]
    public async Task EditMapCommand_WhenMapIsNotNull_ShouldInitializeEditViewModelAndNavigate()
    {
        var map = (BattleMap)new BattleMapFactory().CreateEmpty(3, 3);
        var mapItem = new MapPreviewItem { Name = "Test", Map = map };
        _sut.MapConfig.SelectMap(mapItem);

        var editViewModel = new EditMapViewModel(
            Substitute.For<IFileService>(),
            Substitute.For<IPdfExportService>(),
            _assetService,
            _localizationService,
            Substitute.For<ILogger<EditMapViewModel>>(),
            Substitute.For<ITerrainBitmaskService>(),
            null,
            new MapBiomeService(_assetService, new BattleMapFactory()));
        _navigationService.GetViewModel<EditMapViewModel>().Returns(editViewModel);

        await _sut.EditMapCommand.ExecuteAsync();

        editViewModel.Map.ShouldBe(map);
        await _navigationService.Received(1).NavigateToViewModelAsync(editViewModel);
    }

    [Fact]
    public void DetachHandlers_ShouldNotThrow()
    {
        Should.NotThrow(() => _sut.DetachHandlers());
    }

    [Fact]
    public async Task OpenAboutCommand_ShouldNavigateToAboutViewModel()
    {
        await _sut.OpenAboutCommand.ExecuteAsync();

        await _navigationService.Received(1).NavigateToViewModelAsync<Sanet.MakaMek.MapEditor.ViewModels.AboutViewModel>();
    }

    [Fact]
    public async Task LoadBiomesAsync_PopulatesOptionsAndSelectsCurrentMapBiome()
    {
        SetupBiome(GrasslandsId, "Grasslands", null);
        SetupBiome(DesertId, "Desert", DesertTerrains);
        SetupBiome(SnowId, "Snow", null);
        _assetService.GetLoadedBiomes().Returns(
            Task.FromResult<IEnumerable<string>>([GrasslandsId, DesertId, SnowId]));
        SelectMap(CreateMap(GrasslandsId, (1, 1, 0, [new ClearTerrain()])));

        await _sut.LoadBiomesAsync();

        _sut.BiomeOptions.Select(option => option.Name).ShouldBe(["Grasslands", "Desert", "Snow"]);
        _sut.SelectedBiome.ShouldNotBeNull();
        _sut.SelectedBiome.Id.ShouldBe(GrasslandsId);
        _sut.SelectedBiome.Name.ShouldBe("Grasslands");
    }

    [Fact]
    public async Task SelectBiomeAsync_WhenCompatible_AppliesWithoutConfirmation()
    {
        SetupBiome(GrasslandsId, "Grasslands", null);
        SetupBiome(DesertId, "Desert", DesertTerrains);
        _assetService.GetLoadedBiomes().Returns(
            Task.FromResult<IEnumerable<string>>([GrasslandsId, DesertId]));
        SetupBiomeFactoryPassThrough();
        var map = CreateMap(GrasslandsId, (1, 1, 2, [new ClearTerrain(), new RoughTerrain()]));
        SelectMap(map);
        await _sut.LoadBiomesAsync();

        var result = await _sut.SelectBiomeAsync(new BiomeOption(DesertId, "Desert", true, DesertTerrains));

        result.ShouldBeTrue();
        await _navigationService.DidNotReceiveWithAnyArgs()
            .AskForActionAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<UiAction>(), Arg.Any<UiAction>());
        _sut.MapConfig.Map.ShouldNotBeNull();
        _sut.MapConfig.Map.Biome.ShouldBe(DesertId);
        var hex = _sut.MapConfig.Map.GetHex(new HexCoordinates(1, 1)).ShouldNotBeNull();
        hex.Biome.ShouldBe(DesertId);
        hex.Level.ShouldBe(2);
        hex.HasTerrain(MakaMekTerrains.Clear).ShouldBeTrue();
        hex.HasTerrain(MakaMekTerrains.Rough).ShouldBeTrue();
        _sut.SelectedBiome.ShouldNotBeNull();
        _sut.SelectedBiome.Id.ShouldBe(DesertId);
    }

    [Fact]
    public async Task SelectBiomeAsync_WhenUnsupportedTerrainsConfirmed_ReplacesTerrainsAndShowsDetails()
    {
        SetupBiome(GrasslandsId, "Grasslands", null);
        SetupBiome(DesertId, "Desert", DesertTerrains);
        _assetService.GetLoadedBiomes().Returns(
            Task.FromResult<IEnumerable<string>>([GrasslandsId, DesertId]));
        SetupBiomeFactoryPassThrough();
        _localizationService.GetString("EditMap_ChangeBiomeConfirmMessage").Returns(
            "Changing biome to {0} will replace unsupported terrain types ({1}) on {2} hex(es) with Clear. Continue?");
        var map = CreateMap(
            GrasslandsId,
            (1, 1, 2, [new LightWoodsTerrain(), new RoadTerrain()]),
            (2, 2, 1, [new WaterTerrain(-1), new BridgeTerrain(1, 60)]),
            (3, 3, 3, [new ClearTerrain(), new RoughTerrain()]));
        SelectMap(map);
        await _sut.LoadBiomesAsync();

        string? capturedMessage = null;
        _navigationService.When(nav => nav.AskForActionAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<UiAction>(),
                Arg.Any<UiAction>()))
            .Do(callInfo => capturedMessage = callInfo.ArgAt<string>(1));
        SetupConfirmation(confirm: true);

        var result = await _sut.SelectBiomeAsync(new BiomeOption(DesertId, "Desert", true, DesertTerrains));

        result.ShouldBeTrue();
        capturedMessage.ShouldNotBeNull();
        capturedMessage.ShouldContain("Desert");
        capturedMessage.ShouldContain("Terrain_LightWoods");
        capturedMessage.ShouldContain("Terrain_Water");
        capturedMessage.ShouldContain(" on 2 hex(es) ");
        _sut.MapConfig.Map.ShouldNotBeNull();
        _sut.MapConfig.Map.Biome.ShouldBe(DesertId);
        _sut.MapConfig.Map.GetHexes().All(hex => hex.Biome == DesertId).ShouldBeTrue();
        var clearedPair = _sut.MapConfig.Map.GetHex(new HexCoordinates(1, 1)).ShouldNotBeNull();
        clearedPair.Level.ShouldBe(2);
        clearedPair.HasTerrain(MakaMekTerrains.Clear).ShouldBeTrue();
        clearedPair.HasTerrain(MakaMekTerrains.LightWoods).ShouldBeFalse();
        clearedPair.HasTerrain(MakaMekTerrains.Road).ShouldBeFalse();
        var clearedWater = _sut.MapConfig.Map.GetHex(new HexCoordinates(2, 2)).ShouldNotBeNull();
        clearedWater.Level.ShouldBe(1);
        clearedWater.HasTerrain(MakaMekTerrains.Clear).ShouldBeTrue();
        clearedWater.HasTerrain(MakaMekTerrains.Water).ShouldBeFalse();
        clearedWater.HasTerrain(MakaMekTerrains.Bridge).ShouldBeFalse();
        var preserved = _sut.MapConfig.Map.GetHex(new HexCoordinates(3, 3)).ShouldNotBeNull();
        preserved.Level.ShouldBe(3);
        preserved.HasTerrain(MakaMekTerrains.Clear).ShouldBeTrue();
        preserved.HasTerrain(MakaMekTerrains.Rough).ShouldBeTrue();
        _sut.SelectedBiome.ShouldNotBeNull();
        _sut.SelectedBiome.Id.ShouldBe(DesertId);
    }

    [Fact]
    public async Task SelectBiomeAsync_WhenUnsupportedTerrainsDeclined_KeepsMapAndSelection()
    {
        SetupBiome(GrasslandsId, "Grasslands", null);
        SetupBiome(DesertId, "Desert", DesertTerrains);
        _assetService.GetLoadedBiomes().Returns(
            Task.FromResult<IEnumerable<string>>([GrasslandsId, DesertId]));
        var map = CreateMap(GrasslandsId, (1, 1, 2, [new LightWoodsTerrain()]));
        SelectMap(map);
        await _sut.LoadBiomesAsync();
        var previousMap = _sut.MapConfig.Map;
        var previousSelection = _sut.SelectedBiome;
        SetupConfirmation(confirm: false);

        var result = await _sut.SelectBiomeAsync(new BiomeOption(DesertId, "Desert", true, DesertTerrains));

        result.ShouldBeFalse();
        _sut.MapConfig.Map.ShouldBeSameAs(previousMap);
        _sut.MapConfig.Map.ShouldNotBeNull();
        _sut.MapConfig.Map.Biome.ShouldBe(GrasslandsId);
        var hex = _sut.MapConfig.Map.GetHex(new HexCoordinates(1, 1)).ShouldNotBeNull();
        hex.HasTerrain(MakaMekTerrains.LightWoods).ShouldBeTrue();
        hex.HasTerrain(MakaMekTerrains.Clear).ShouldBeFalse();
        _sut.SelectedBiome.ShouldBeSameAs(previousSelection);
        _sut.SelectedBiome.ShouldNotBeNull();
        _sut.SelectedBiome.Id.ShouldBe(GrasslandsId);
    }

    [Fact]
    public async Task SelectBiomeAsync_WhenRestrictedToUniversal_UpdatesMapWithoutConfirmation()
    {
        SetupBiome(DesertId, "Desert", DesertTerrains);
        SetupBiome(SnowId, "Snow", null);
        _assetService.GetLoadedBiomes().Returns(
            Task.FromResult<IEnumerable<string>>([DesertId, SnowId]));
        SetupBiomeFactoryPassThrough();
        var map = CreateMap(DesertId, (1, 1, 2, [new ClearTerrain(), new RoughTerrain()]));
        SelectMap(map);
        await _sut.LoadBiomesAsync();

        var result = await _sut.SelectBiomeAsync(new BiomeOption(SnowId, "Snow", true, null));

        result.ShouldBeTrue();
        await _navigationService.DidNotReceiveWithAnyArgs()
            .AskForActionAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<UiAction>(), Arg.Any<UiAction>());
        _sut.MapConfig.Map.ShouldNotBeNull();
        _sut.MapConfig.Map.Biome.ShouldBe(SnowId);
        _sut.MapConfig.Map.GetHex(new HexCoordinates(1, 1)).ShouldNotBeNull()
            .Biome.ShouldBe(SnowId);
        _sut.SelectedBiome.ShouldNotBeNull();
        _sut.SelectedBiome.Id.ShouldBe(SnowId);
    }

    [Fact]
    public async Task EditMapCommand_AfterBiomeSelection_InitializesEditorWithSelectedBiome()
    {
        SetupBiome(GrasslandsId, "Grasslands", null);
        SetupBiome(DesertId, "Desert", DesertTerrains);
        _assetService.GetLoadedBiomes().Returns(
            Task.FromResult<IEnumerable<string>>([GrasslandsId, DesertId]));
        SetupBiomeFactoryPassThrough();
        var map = CreateMap(GrasslandsId, (1, 1, 2, [new ClearTerrain(), new RoughTerrain()]));
        SelectMap(map);
        await _sut.LoadBiomesAsync();
        await _sut.SelectBiomeAsync(new BiomeOption(DesertId, "Desert", true, DesertTerrains));

        var editViewModel = new EditMapViewModel(
            Substitute.For<IFileService>(),
            Substitute.For<IPdfExportService>(),
            _assetService,
            _localizationService,
            Substitute.For<ILogger<EditMapViewModel>>(),
            Substitute.For<ITerrainBitmaskService>(),
            null,
            new MapBiomeService(_assetService, new BattleMapFactory(
                compatibilityPolicy: new Sanet.MakaMek.Map.Models.Terrains.BiomeTerrainCompatibilityPolicy(_assetService))));
        _navigationService.GetViewModel<EditMapViewModel>().Returns(editViewModel);

        await _sut.EditMapCommand.ExecuteAsync();

        editViewModel.Map.ShouldNotBeNull();
        editViewModel.Map.Biome.ShouldBe(DesertId);
        editViewModel.Map.GetHexes().All(hex => hex.Biome == DesertId).ShouldBeTrue();
        editViewModel.AvailableTerrains.Select(terrain => terrain.Id).ShouldBe(
            [MakaMekTerrains.Clear, MakaMekTerrains.Rough]);
        await _navigationService.Received(1).NavigateToViewModelAsync(editViewModel);
    }

    [Fact]
    public async Task AttachHandlers_ShouldLoadBiomes()
    {
        SetupBiome(GrasslandsId, "Grasslands", null);
        var biomes = new TaskCompletionSource<IEnumerable<string>>();
        _assetService.GetLoadedBiomes().Returns(biomes.Task);
        SelectMap(CreateMap(GrasslandsId, (1, 1, 0, [new ClearTerrain()])));
        _assetService.ClearReceivedCalls();

        _sut.AttachHandlers();
        _ = _assetService.Received(1).GetLoadedBiomes();

        var load = _sut.LoadBiomesAsync();
        biomes.SetResult([GrasslandsId]);
        await load;
        await _assetService.Received(1).GetLoadedBiomes();

        _sut.BiomeOptions.Select(o => o.Id).ShouldContain(GrasslandsId);
        _sut.SelectedBiome.ShouldNotBeNull();
        _sut.SelectedBiome.Id.ShouldBe(GrasslandsId);
    }

    [Fact]
    public void DetachHandlers_WhenSubscribed_ShouldNotThrow()
    {
        _sut.AttachHandlers();

        Should.NotThrow(() => _sut.DetachHandlers());
    }

    [Fact]
    public async Task LoadBiomesAsync_WhenCalledConcurrently_ShouldCompleteWithoutError()
    {
        SetupBiome(GrasslandsId, "Grasslands", null);
        var tcs = new TaskCompletionSource<IEnumerable<string>>();
        _assetService.GetLoadedBiomes().Returns(tcs.Task);

        var first = _sut.LoadBiomesAsync();
        var second = _sut.LoadBiomesAsync();

        tcs.SetResult([GrasslandsId]);
        await Task.WhenAll(first, second);

        _sut.BiomeOptions.Select(o => o.Id).ShouldContain(GrasslandsId);
    }

    [Fact]
    public async Task LoadBiomesAsync_WhenCurrentBiomeMissingFromLoadedOptions_ShouldAddUnavailableOption()
    {
        SetupBiome(DesertId, "Desert", DesertTerrains);
        _assetService.GetLoadedBiomes().Returns(Task.FromResult<IEnumerable<string>>([DesertId]));
        SelectMap(CreateMap(GrasslandsId, (1, 1, 0, [new ClearTerrain()])));

        await _sut.LoadBiomesAsync();

        var current = _sut.BiomeOptions.FirstOrDefault(o => o.Id == GrasslandsId);
        current.ShouldNotBeNull();
        current.IsAvailable.ShouldBeFalse();
        _sut.SelectedBiome.ShouldNotBeNull();
        _sut.SelectedBiome.Id.ShouldBe(GrasslandsId);
    }

    [Fact]
    public async Task SelectBiomeAsync_WhenOptionIsNull_ShouldReturnFalse()
    {
        var result = await _sut.SelectBiomeAsync(null);

        result.ShouldBeFalse();
    }

    [Fact]
    public async Task SelectBiomeAsync_WhenOptionUnavailable_ShouldReturnFalse()
    {
        var option = new BiomeOption(DesertId, "Desert", isAvailable: false, supportedTerrains: DesertTerrains);

        var result = await _sut.SelectBiomeAsync(option);

        result.ShouldBeFalse();
    }

    [Fact]
    public async Task SelectBiomeAsync_WhenNoSourceMap_ShouldApplyChosenBiomeToSharedConfig()
    {
        SetupBiome(GrasslandsId, "Grasslands", null);
        SetupBiome(DesertId, "Desert", DesertTerrains);
        _assetService.GetLoadedBiomes().Returns(Task.FromResult<IEnumerable<string>>([GrasslandsId, DesertId]));
        await _sut.LoadBiomesAsync();
        // no map selected => MapConfig.Map is null
        // simulate previous override enabled
        _sut.MapConfig.SelectedBiome = new BiomeOption(GrasslandsId, "Grasslands");
        _sut.MapConfig.IsBiomeOverrideEnabled = true;

        var desert = new BiomeOption(DesertId, "Desert", true, DesertTerrains);
        var result = await _sut.SelectBiomeAsync(desert);

        result.ShouldBeTrue();
        _sut.SelectedBiome.ShouldNotBeNull();
        _sut.SelectedBiome.Id.ShouldBe(DesertId);
        _sut.MapConfig.IsBiomeOverrideEnabled.ShouldBeTrue();
        _sut.MapConfig.SelectedBiome.ShouldNotBeNull();
        _sut.MapConfig.SelectedBiome.Id.ShouldBe(DesertId);
    }

    [Fact]
    public async Task SelectBiomeAsync_WhenSameBiome_ShouldReturnTrueAndKeepSelection()
    {
        SetupBiome(GrasslandsId, "Grasslands", null);
        _assetService.GetLoadedBiomes().Returns(Task.FromResult<IEnumerable<string>>([GrasslandsId]));
        SelectMap(CreateMap(GrasslandsId, (1, 1, 0, [new ClearTerrain()])));
        await _sut.LoadBiomesAsync();
        var current = _sut.SelectedBiome;

        var result = await _sut.SelectBiomeAsync(current);

        result.ShouldBeTrue();
        _sut.SelectedBiome.ShouldNotBeNull();
        _sut.SelectedBiome.Id.ShouldBe(GrasslandsId);
        _sut.MapConfig.IsBiomeOverrideEnabled.ShouldBeFalse();
    }

    [Fact]
    public async Task SelectBiomeAsync_WhenSameBiomeAndRestricted_ShouldReturnTrueAndKeepSelection()
    {
        SetupBiome(DesertId, "Desert", DesertTerrains);
        _assetService.GetLoadedBiomes().Returns(Task.FromResult<IEnumerable<string>>([DesertId]));
        var map = CreateMap(DesertId, (1, 1, 0, [new ClearTerrain()]));
        SelectMap(map);
        await _sut.LoadBiomesAsync();

        var result = await _sut.SelectBiomeAsync(new BiomeOption(DesertId, "Desert", true, DesertTerrains));

        result.ShouldBeTrue();
        _sut.SelectedBiome.ShouldNotBeNull();
        _sut.SelectedBiome.Id.ShouldBe(DesertId);
        _sut.MapConfig.IsBiomeOverrideEnabled.ShouldBeFalse();
    }

    [Fact]
    public async Task SelectedBiome_WhenSetThroughProperty_AppliesBiomeOverrideAndUpdatesMap()
    {
        SetupBiome(GrasslandsId, "Grasslands", null);
        SetupBiome(DesertId, "Desert", DesertTerrains);
        _assetService.GetLoadedBiomes().Returns(Task.FromResult<IEnumerable<string>>([GrasslandsId, DesertId]));
        SetupBiomeFactoryPassThrough();
        SelectMap(CreateMap(GrasslandsId, (1, 1, 0, [new ClearTerrain(), new RoughTerrain()])));
        await _sut.LoadBiomesAsync();

        _sut.SelectedBiome = new BiomeOption(DesertId, "Desert", true, DesertTerrains);

        _sut.MapConfig.IsBiomeOverrideEnabled.ShouldBeTrue();
        _sut.MapConfig.SelectedBiome.ShouldNotBeNull();
        _sut.MapConfig.SelectedBiome.Id.ShouldBe(DesertId);
        _sut.MapConfig.Map.ShouldNotBeNull();
        _sut.MapConfig.Map.Biome.ShouldBe(DesertId);
        _sut.SelectedBiome.ShouldNotBeNull();
        _sut.SelectedBiome.Id.ShouldBe(DesertId);
    }

    [Fact]
    public async Task LoadBiomesAsync_WhenUserSelectedBiomeIsStillLoaded_PreservesUserSelectionInstance()
    {
        SetupBiome(GrasslandsId, "Grasslands", null);
        SetupBiome(DesertId, "Desert", null);
        _assetService.GetLoadedBiomes().Returns(Task.FromResult<IEnumerable<string>>([GrasslandsId, DesertId]));
        await _sut.LoadBiomesAsync();
        (await _sut.SelectBiomeAsync(new BiomeOption(DesertId, "Desert"))).ShouldBeTrue();

        SetupBiome(DesertId, "Desert Updated", null);
        await _sut.LoadBiomesAsync();

        _sut.BiomeOptions.Select(option => option.Id).ShouldBe([GrasslandsId, DesertId]);
        var expected = _sut.BiomeOptions.Single(option => option.Id == DesertId);
        expected.Name.ShouldBe("Desert Updated");
        _sut.SelectedBiome.ShouldBeSameAs(expected);
    }

    [Fact]
    public async Task LoadBiomesAsync_WhenUserSelectedBiomeIsNoLongerLoaded_ClearsUserSelection()
    {
        SetupBiome(GrasslandsId, "Grasslands", null);
        SetupBiome(DesertId, "Desert", null);
        _assetService.GetLoadedBiomes().Returns(Task.FromResult<IEnumerable<string>>([GrasslandsId, DesertId]));
        await _sut.LoadBiomesAsync();
        (await _sut.SelectBiomeAsync(new BiomeOption(DesertId, "Desert"))).ShouldBeTrue();

        _assetService.GetLoadedBiomes().Returns(Task.FromResult<IEnumerable<string>>([GrasslandsId]));
        await _sut.LoadBiomesAsync();

        _sut.BiomeOptions.Select(option => option.Id).ShouldBe([GrasslandsId]);
        _sut.SelectedBiome.ShouldBeNull();
    }

    [Fact]
    public async Task LoadBiomesAsync_WhenAssetLoadingFails_LogsErrorAndKeepsExistingOptions()
    {
        SetupBiome(GrasslandsId, "Grasslands", null);
        _assetService.GetLoadedBiomes().Returns(Task.FromResult<IEnumerable<string>>([GrasslandsId]));
        await _sut.LoadBiomesAsync();
        var loadFailure = new InvalidOperationException("biome load failed");
        _assetService.GetLoadedBiomes().Returns(Task.FromException<IEnumerable<string>>(loadFailure));

        await Should.NotThrowAsync(() => _sut.LoadBiomesAsync());

        _logger.Received(1).Log(
            LogLevel.Error,
            default,
            "Failed to load biomes",
            loadFailure,
            Arg.Any<Func<object, Exception?, string>>());
        _sut.BiomeOptions.Select(option => option.Id).ShouldBe([GrasslandsId]);
    }

    [Fact]
    public async Task MapConfig_WhenSameBiomeSelectedExternally_KeepsUserSelectedBiomeInstance()
    {
        SetupBiome(GrasslandsId, "Grasslands", null);
        SetupBiome(DesertId, "Desert", DesertTerrains);
        _assetService.GetLoadedBiomes().Returns(Task.FromResult<IEnumerable<string>>([GrasslandsId, DesertId]));
        SetupBiomeFactoryPassThrough();
        SelectMap(CreateMap(GrasslandsId, (1, 1, 0, [new ClearTerrain(), new RoughTerrain()])));
        await _sut.LoadBiomesAsync();
        var optionA = new BiomeOption(DesertId, "Desert", true, DesertTerrains);
        (await _sut.SelectBiomeAsync(optionA)).ShouldBeTrue();
        var optionB = new BiomeOption(DesertId, "Desert", true, DesertTerrains);

        _sut.MapConfig.SelectedBiome = optionB;

        _sut.SelectedBiome.ShouldBeSameAs(optionA);
        _sut.MapConfig.SelectedBiome.ShouldBeSameAs(optionB);
        _sut.MapConfig.IsBiomeOverrideEnabled.ShouldBeTrue();
        _sut.MapConfig.Map.ShouldNotBeNull();
        _sut.MapConfig.Map.Biome.ShouldBe(DesertId);
        await _navigationService.DidNotReceiveWithAnyArgs()
            .AskForActionAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<UiAction>(), Arg.Any<UiAction>());
    }

    [Fact]
    public async Task MapConfig_WhenBiomeOverrideDisabledExternally_RestoresUserSelectedBiome()
    {
        SetupBiome(GrasslandsId, "Grasslands", null);
        SetupBiome(DesertId, "Desert", DesertTerrains);
        _assetService.GetLoadedBiomes().Returns(Task.FromResult<IEnumerable<string>>([GrasslandsId, DesertId]));
        SetupBiomeFactoryPassThrough();
        SelectMap(CreateMap(GrasslandsId, (1, 1, 0, [new ClearTerrain(), new RoughTerrain()])));
        await _sut.LoadBiomesAsync();
        (await _sut.SelectBiomeAsync(new BiomeOption(DesertId, "Desert", true, DesertTerrains))).ShouldBeTrue();

        _sut.MapConfig.IsBiomeOverrideEnabled = false;

        _sut.MapConfig.IsBiomeOverrideEnabled.ShouldBeTrue();
        _sut.MapConfig.SelectedBiome.ShouldNotBeNull();
        _sut.MapConfig.SelectedBiome.Id.ShouldBe(DesertId);
        _sut.SelectedBiome.ShouldNotBeNull();
        _sut.SelectedBiome.Id.ShouldBe(DesertId);
        _sut.MapConfig.Map.ShouldNotBeNull();
        _sut.MapConfig.Map.Biome.ShouldBe(DesertId);
    }

    [Fact]
    public async Task MapConfig_WhenExternalMapHasUnsupportedTerrains_RequiresConfirmationAndPreservesTerrainOnCancel()
    {
        SetupBiome(GrasslandsId, "Grasslands", null);
        SetupBiome(DesertId, "Desert", DesertTerrains);
        _assetService.GetLoadedBiomes().Returns(
            Task.FromResult<IEnumerable<string>>([GrasslandsId, DesertId]));
        SetupBiomeFactoryPassThrough();
        var map = CreateMap(GrasslandsId, (1, 1, 0, [new ClearTerrain(), new RoughTerrain()]));
        SelectMap(map);
        await _sut.LoadBiomesAsync();
        (await _sut.SelectBiomeAsync(new BiomeOption(DesertId, "Desert", true, DesertTerrains))).ShouldBeTrue();
        var hex = map.GetHex(new HexCoordinates(1, 1)).ShouldNotBeNull();
        hex.ReplaceTerrains([new LightWoodsTerrain()]);
        SetupConfirmation(confirm: false);

        _sut.MapConfig.IsBiomeOverrideEnabled = false;

        await _navigationService.Received(1).AskForActionAsync(
            Arg.Any<string>(), Arg.Any<string>(), Arg.Any<UiAction>(), Arg.Any<UiAction>());
        hex.HasTerrain(MakaMekTerrains.LightWoods).ShouldBeTrue();
        hex.HasTerrain(MakaMekTerrains.Clear).ShouldBeFalse();
        _sut.MapConfig.Map.ShouldBeSameAs(map);
        _sut.MapConfig.IsBiomeOverrideEnabled.ShouldBeFalse();
        _sut.SelectedBiome.ShouldNotBeNull();
        _sut.SelectedBiome.Id.ShouldBe(GrasslandsId);
    }

    [Fact]
    public async Task SelectBiomeAsync_WhenHandoffFails_RestoresSourceTerrainsAndSharedState()
    {
        SetupBiome(GrasslandsId, "Grasslands", null);
        SetupBiome(DesertId, "Desert", DesertTerrains);
        _assetService.GetLoadedBiomes().Returns(
            Task.FromResult<IEnumerable<string>>([GrasslandsId, DesertId]));
        SetupBiomeFactoryPassThrough();
        _mapFactory.CreateWithBiome(Arg.Any<IBattleMap>(), DesertId)
            .Returns(_ => throw new InvalidOperationException("handoff failed"));
        var map = CreateMap(GrasslandsId, (1, 1, 2, [new LightWoodsTerrain()]));
        SelectMap(map);
        await _sut.LoadBiomesAsync();
        var previousSelection = _sut.MapConfig.SelectedBiome;
        SetupConfirmation(confirm: true);

        var result = await _sut.SelectBiomeAsync(new BiomeOption(DesertId, "Desert", true, DesertTerrains));

        result.ShouldBeFalse();
        var hex = map.GetHex(new HexCoordinates(1, 1)).ShouldNotBeNull();
        hex.HasTerrain(MakaMekTerrains.LightWoods).ShouldBeTrue();
        hex.HasTerrain(MakaMekTerrains.Clear).ShouldBeFalse();
        _sut.MapConfig.SelectedBiome.ShouldBeSameAs(previousSelection);
        _sut.MapConfig.IsBiomeOverrideEnabled.ShouldBeFalse();
    }

    [Fact]
    public async Task SelectBiomeAsync_WhenSourceMapChangesDuringConfirmation_DoesNotRestoreObsoleteOverride()
    {
        SetupBiome(GrasslandsId, "Grasslands", null);
        SetupBiome(DesertId, "Desert", DesertTerrains);
        _assetService.GetLoadedBiomes().Returns(
            Task.FromResult<IEnumerable<string>>([GrasslandsId, DesertId]));
        SetupBiomeFactoryPassThrough();
        SelectMap(CreateMap(GrasslandsId, (1, 1, 0, [new ClearTerrain(), new LightWoodsTerrain()])));
        await _sut.LoadBiomesAsync();
        var previousSelection = new BiomeOption(GrasslandsId, "Grasslands", true);
        _sut.MapConfig.SelectedBiome = previousSelection;
        _sut.MapConfig.IsBiomeOverrideEnabled = true;
        var confirmation = new TaskCompletionSource<UiAction?>();
        _navigationService.AskForActionAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<UiAction>(),
                Arg.Any<UiAction>())
            .Returns(confirmation.Task);

        var selection = _sut.SelectBiomeAsync(new BiomeOption(DesertId, "Desert", true, DesertTerrains));
        var replacementMap = CreateMap(GrasslandsId, (2, 2, 0, [new ClearTerrain()]));
        SelectMap(replacementMap);
        confirmation.SetResult(new UiAction { Title = "Dialog_Yes" });

        (await selection).ShouldBeFalse();
        _sut.MapConfig.Map.ShouldBeSameAs(replacementMap);
        _sut.MapConfig.IsBiomeOverrideEnabled.ShouldBeFalse();
    }

    [Fact]
    public async Task SelectBiomeAsync_WhenUnrelatedMapConfigPropertyChangesDuringConfirmation_StillApplies()
    {
        SetupBiome(GrasslandsId, "Grasslands", null);
        SetupBiome(DesertId, "Desert", DesertTerrains);
        _assetService.GetLoadedBiomes().Returns(
            Task.FromResult<IEnumerable<string>>([GrasslandsId, DesertId]));
        SetupBiomeFactoryPassThrough();
        var map = CreateMap(GrasslandsId, (1, 1, 0, [new ClearTerrain(), new LightWoodsTerrain()]));
        SelectMap(map);
        await _sut.LoadBiomesAsync();
        var confirmation = new TaskCompletionSource<UiAction?>();
        _navigationService.AskForActionAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<UiAction>(),
                Arg.Any<UiAction>())
            .Returns(confirmation.Task);

        var selection = _sut.SelectBiomeAsync(new BiomeOption(DesertId, "Desert", true, DesertTerrains));
        _sut.MapConfig.IsBiomeOverrideEnabled = true;
        confirmation.SetResult(new UiAction { Title = "Dialog_Yes" });

        (await selection).ShouldBeTrue();
        _sut.MapConfig.SelectedBiome.ShouldNotBeNull();
        _sut.MapConfig.SelectedBiome.Id.ShouldBe(DesertId);
        _sut.MapConfig.Map.ShouldNotBeNull();
        _sut.MapConfig.Map.Biome.ShouldBe(DesertId);
        var hex = _sut.MapConfig.Map.GetHex(new HexCoordinates(1, 1)).ShouldNotBeNull();
        hex.HasTerrain(MakaMekTerrains.LightWoods).ShouldBeFalse();
        hex.HasTerrain(MakaMekTerrains.Clear).ShouldBeTrue();
    }

    [Fact]
    public async Task SelectBiomeAsync_WhenNewerSelectionQueued_IgnoresStaleConfirmation()
    {
        SetupBiome(GrasslandsId, "Grasslands", null);
        SetupBiome(DesertId, "Desert", DesertTerrains);
        SetupBiome(SnowId, "Snow", null);
        _assetService.GetLoadedBiomes().Returns(
            Task.FromResult<IEnumerable<string>>([GrasslandsId, DesertId, SnowId]));
        SetupBiomeFactoryPassThrough();
        SelectMap(CreateMap(GrasslandsId, (1, 1, 0, [new ClearTerrain(), new LightWoodsTerrain()])));
        await _sut.LoadBiomesAsync();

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
        _sut.MapConfig.Map.ShouldNotBeNull();
        _sut.MapConfig.Map.Biome.ShouldBe(SnowId);
        _sut.SelectedBiome.ShouldNotBeNull();
        _sut.SelectedBiome.Id.ShouldBe(SnowId);
        _sut.MapConfig.SelectedBiome.ShouldNotBeNull();
        _sut.MapConfig.SelectedBiome.Id.ShouldBe(SnowId);
    }

    [Fact]
    public async Task SelectBiomeAsync_WhenPreviousSelectionFails_QueueRecoversForNextSelection()
    {
        SetupBiome(GrasslandsId, "Grasslands", null);
        SetupBiome(DesertId, "Desert", DesertTerrains);
        SetupBiome(SnowId, "Snow", null);
        _assetService.GetLoadedBiomes().Returns(
            Task.FromResult<IEnumerable<string>>([GrasslandsId, DesertId, SnowId]));
        SetupBiomeFactoryPassThrough();
        SelectMap(CreateMap(GrasslandsId, (1, 1, 0, [new ClearTerrain(), new LightWoodsTerrain()])));
        await _sut.LoadBiomesAsync();
        var previousSelection = new BiomeOption(GrasslandsId, "Grasslands", true);
        _sut.MapConfig.SelectedBiome = previousSelection;
        _sut.MapConfig.IsBiomeOverrideEnabled = true;
        _navigationService.When(nav => nav.AskForActionAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<UiAction>(),
                Arg.Any<UiAction>()))
            .Do(_ => throw new InvalidOperationException("dialog failed"));

        var failed = _sut.SelectBiomeAsync(new BiomeOption(DesertId, "Desert", true, DesertTerrains));
        await Should.ThrowAsync<InvalidOperationException>(() => failed);

        _sut.MapConfig.IsBiomeOverrideEnabled.ShouldBeTrue();
        _sut.MapConfig.SelectedBiome.ShouldBeSameAs(previousSelection);

        var result = await _sut.SelectBiomeAsync(new BiomeOption(SnowId, "Snow", true, null));

        result.ShouldBeTrue();
        _sut.MapConfig.Map.ShouldNotBeNull();
        _sut.MapConfig.Map.Biome.ShouldBe(SnowId);
        _sut.SelectedBiome.ShouldNotBeNull();
        _sut.SelectedBiome.Id.ShouldBe(SnowId);
        _sut.MapConfig.SelectedBiome.ShouldNotBeNull();
        _sut.MapConfig.SelectedBiome.Id.ShouldBe(SnowId);
    }

    [Fact]
    public async Task MapConfig_WhenUserSelectedBiomeBecomesUnavailableAndOverrideDisabled_SyncsSelectionToMapBiome()
    {
        SetupBiome(GrasslandsId, "Grasslands", null);
        SetupBiome(DesertId, "Desert", DesertTerrains);
        _assetService.GetLoadedBiomes().Returns(Task.FromResult<IEnumerable<string>>([GrasslandsId, DesertId]));
        SetupBiomeFactoryPassThrough();
        SelectMap(CreateMap(GrasslandsId, (1, 1, 0, [new ClearTerrain()])));
        await _sut.LoadBiomesAsync();
        (await _sut.SelectBiomeAsync(new BiomeOption(DesertId, "Desert", true, DesertTerrains))).ShouldBeTrue();

        _assetService.GetLoadedBiomes().Returns(Task.FromResult<IEnumerable<string>>([GrasslandsId]));
        await _sut.LoadBiomesAsync();
        _sut.SelectedBiome.ShouldNotBeNull();
        _sut.SelectedBiome.Id.ShouldBe(DesertId);
        _sut.SelectedBiome.IsAvailable.ShouldBeFalse();

        _sut.MapConfig.IsBiomeOverrideEnabled = false;

        _sut.SelectedBiome.ShouldNotBeNull();
        _sut.SelectedBiome.Id.ShouldBe(GrasslandsId);
        _sut.SelectedBiome.IsAvailable.ShouldBeTrue();
        _sut.MapConfig.Map.ShouldNotBeNull();
        _sut.MapConfig.Map.Biome.ShouldBe(GrasslandsId);
        _sut.MapConfig.IsBiomeOverrideEnabled.ShouldBeFalse();
    }
}
