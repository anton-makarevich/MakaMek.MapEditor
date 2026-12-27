using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Reactive.Concurrency;
using System.Text.Json;
using AsyncAwaitBestPractices;
using AsyncAwaitBestPractices.MVVM;
using Microsoft.Extensions.Logging;
using Sanet.Localization;
using Sanet.MakaMek.Assets.Services;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.Terrains;
using Sanet.MakaMek.Map.Services;
using Sanet.MakaMek.MapEditor.Models;
using Sanet.MakaMek.MapEditor.Services;
using Sanet.MakaMek.MapEditor.ViewModels.Wrappers;
using Sanet.MakaMek.Presentation.ViewModels.Maps;
using Sanet.MakaMek.Services;
using Sanet.MVVM.Core.Models;
using Sanet.MVVM.Core.ViewModels;

namespace Sanet.MakaMek.MapEditor.ViewModels;

public class EditMapViewModel : BaseViewModel
{
    public IBattleMap? Map
    {
        get;
        private set => SetProperty(ref field, value);
    }

    private readonly IFileService _fileService;
    private readonly IPdfExportService _pdfExportService;
    private readonly MapBiomeService _biomeService;
    public ITerrainAssetService AssetService { get; }

    public ITerrainBitmaskService TerrainBitmaskService { get; }

    public IScheduler? Scheduler { get; }

    private readonly PropertyChangedEventHandler? _hexConfigurationChangedHandler;

    public HexRenderConfigurationViewModel HexConfiguration { get; }

    public ObservableCollection<BiomeOption> BiomeOptions { get; } = [];

    private Task? _biomeLoadTask;
    private readonly object _biomeSelectionQueueLock = new();
    private Task _biomeSelectionQueue = Task.CompletedTask;
    private int _biomeSelectionVersion;
    private bool _isSyncingBiomeSelection;

    public BiomeOption? SelectedBiome
    {
        get;
        set
        {
            if (_isSyncingBiomeSelection)
            {
                SetProperty(ref field, value);
                return;
            }

            if (ReferenceEquals(field, value)) return;
            SelectBiomeAsync(value).SafeFireAndForget(ex => LogError(Logger, ex, "Failed to change biome"));
        }
    }

    public string CurrentBiomeName
    {
        get;
        private set => SetProperty(ref field, value);
    } = string.Empty;

    public EditMapViewModel(IFileService fileService,
        IPdfExportService pdfExportService,
        ITerrainAssetService assetService,
        ILocalizationService localizationService,
        ILogger<EditMapViewModel> logger,
        ITerrainBitmaskService terrainBitmaskService,
        IScheduler? scheduler,
        MapBiomeService biomeService)
    {
        _fileService = fileService;
        _pdfExportService = pdfExportService;
        _biomeService = biomeService;
        AssetService = assetService;
        LocalizationService = localizationService;
        Logger = logger;
        TerrainBitmaskService = terrainBitmaskService;
        Scheduler = scheduler;
        HexConfiguration = new HexRenderConfigurationViewModel();
        _hexConfigurationChangedHandler = (_, _) => NotifyPropertyChanged(nameof(HexConfiguration));
        HexConfiguration.PropertyChanged += _hexConfigurationChangedHandler;
    }

    public override void AttachHandlers()
    {
        base.AttachHandlers();
        LoadBiomesAsync().SafeFireAndForget(ex => LogError(Logger, ex, "Failed to load biomes"));
    }

    public override void DetachHandlers()
    {
        base.DetachHandlers();
        HexConfiguration.PropertyChanged -= _hexConfigurationChangedHandler;
    }

    public ILogger<EditMapViewModel> Logger { get; }

    public ObservableCollection<Terrain> AvailableTerrains { get; } = [];

    public ObservableCollection<ToolItem> AvailableTools { get; } = [];

    public Terrain? SelectedTerrain
    {
        get;
        set
        {
            SetProperty(ref field, value);
            ActiveEditMode = ToolType.Terrain;
        }
    }

    public ToolType ActiveEditMode
    {
        get;
        private set
        {
            if (field == value) return;
            SetProperty(ref field, value);
            NotifyPropertyChanged(nameof(IsCursorActive));
            if (value != ToolType.Cursor)
            {
                IsHexInfoVisible = false;
                HexViewModel = null;
                _currentHex = null;
            }
        }
    } = ToolType.Terrain;

    public bool IsCursorActive => ActiveEditMode == ToolType.Cursor;

    public HexViewModel? HexViewModel
    {
        get;
        private set
        {
            var previous = field;
            SetProperty(ref field, value);
            if (!ReferenceEquals(previous, value))
                NotifyHexInfoPropertiesChanged();
        }
    }

    public bool IsHexInfoVisible
    {
        get;
        set => SetProperty(ref field, value);
    }

    public bool SupportsWater => IsTerrainSupported(MakaMekTerrains.Water);

    public bool SupportsBridge => IsTerrainSupported(MakaMekTerrains.Bridge);

    public bool IsWaterSectionVisible => SupportsWater && HexViewModel?.IsWater == true;

    public bool IsBridgeSectionVisible => SupportsBridge && HexViewModel?.IsBridge == true;

    private ToolItem? _selectedTool;
    public ToolItem? SelectedTool
    {
        get => _selectedTool;
        set
        {
            SetProperty(ref _selectedTool, value);
            if (value == null) return;

            ActiveEditMode = value.Type;
            if (value.Type == ToolType.Terrain)
                SelectedTerrain = value.Terrain;
        }
    }

    private Hex? _currentHex;
    public event Action<Hex>? HexUpdated;

    public IAsyncCommand RaiseLevelCommand => field ??= new AsyncCommand(() =>
    {
        if (_currentHex == null) return Task.CompletedTask;
        if (Map == null) return Task.CompletedTask;

        var updatedHex = ReplaceHexWithNewLevel(_currentHex, _currentHex.Level + 1);
        if (updatedHex == null) return Task.CompletedTask;

        _currentHex = updatedHex;
        HexViewModel?.UpdateFromHex(updatedHex);
        HexUpdated?.Invoke(updatedHex);
        return Task.CompletedTask;
    });

    public IAsyncCommand LowerLevelCommand => field ??= new AsyncCommand(() =>
    {
        if (_currentHex == null) return Task.CompletedTask;
        if (Map == null) return Task.CompletedTask;

        var updatedHex = ReplaceHexWithNewLevel(_currentHex, _currentHex.Level - 1);
        if (updatedHex == null) return Task.CompletedTask;

        _currentHex = updatedHex;
        HexViewModel?.UpdateFromHex(updatedHex);
        HexUpdated?.Invoke(updatedHex);
        return Task.CompletedTask;
    });

    public IAsyncCommand IncreaseWaterDepthCommand => field ??= new AsyncCommand(() =>
    {
        if (_currentHex == null) return Task.CompletedTask;
        if (Map == null) return Task.CompletedTask;
        if (!SupportsWater) return Task.CompletedTask;
        if (!_currentHex.HasTerrain(MakaMekTerrains.Water)) return Task.CompletedTask;

        var updatedHex = UpdateHexWithNewWaterDepth(_currentHex, -1);
        if (updatedHex == null) return Task.CompletedTask;

        _currentHex = updatedHex;
        HexViewModel?.UpdateFromHex(updatedHex);
        HexUpdated?.Invoke(updatedHex);
        return Task.CompletedTask;
    });

    public IAsyncCommand DecreaseWaterDepthCommand => field ??= new AsyncCommand(() =>
    {
        if (_currentHex == null) return Task.CompletedTask;
        if (Map == null) return Task.CompletedTask;
        if (!SupportsWater) return Task.CompletedTask;
        if (!_currentHex.HasTerrain(MakaMekTerrains.Water)) return Task.CompletedTask;

        var updatedHex = UpdateHexWithNewWaterDepth(_currentHex, 1);
        if (updatedHex == null) return Task.CompletedTask;

        _currentHex = updatedHex;
        HexViewModel?.UpdateFromHex(updatedHex);
        HexUpdated?.Invoke(updatedHex);
        return Task.CompletedTask;
    });

    public IAsyncCommand RaiseBridgeLevelCommand => field ??= new AsyncCommand(RaiseBridgeLevelAsync);

    private Task RaiseBridgeLevelAsync()
    {
        if (_currentHex == null) return Task.CompletedTask;
        if (Map == null) return Task.CompletedTask;
        if (!SupportsBridge) return Task.CompletedTask;

        var bridge = _currentHex.GetTerrain(MakaMekTerrains.Bridge) as BridgeTerrain;
        var road = _currentHex.GetTerrain(MakaMekTerrains.Road);
        if (bridge == null && road == null) return Task.CompletedTask;

        var terrains = BuildRaisedBridgeTerrains(_currentHex, bridge, road != null);
        ApplyUpdatedTerrains(terrains);
        return Task.CompletedTask;
    }

    private static List<Terrain> BuildRaisedBridgeTerrains(Hex currentHex, BridgeTerrain? bridge, bool hasRoad)
    {
        var terrains = currentHex.GetTerrains()
            .Where(terrain => terrain is not BridgeTerrain && !(hasRoad && terrain is RoadTerrain))
            .ToList();
        terrains.Add(hasRoad
            ? new BridgeTerrain(1, DefaultConstructionFactor)
            : new BridgeTerrain(bridge!.Height + 1, bridge.ConstructionFactor));
        return terrains;
    }

    public IAsyncCommand LowerBridgeLevelCommand => field ??= new AsyncCommand(LowerBridgeLevelAsync);

    private Task LowerBridgeLevelAsync()
    {
        if (_currentHex == null) return Task.CompletedTask;
        if (Map == null) return Task.CompletedTask;
        if (!SupportsBridge) return Task.CompletedTask;

        var bridge = _currentHex.GetTerrain(MakaMekTerrains.Bridge) as BridgeTerrain;
        if (bridge == null) return Task.CompletedTask;

        var newHeight = bridge.Height - 1;
        var roadSupported = IsTerrainSupported(MakaMekTerrains.Road);
        var terrains = BuildLoweredBridgeTerrains(_currentHex, bridge, newHeight, roadSupported);
        ApplyUpdatedTerrains(terrains);
        return Task.CompletedTask;
    }

    private static List<Terrain> BuildLoweredBridgeTerrains(
        Hex currentHex,
        BridgeTerrain bridge,
        int newHeight,
        bool roadSupported)
    {
        var replaceWithRoad = roadSupported && newHeight <= 0 && !currentHex.HasTerrain(MakaMekTerrains.Water);
        var terrains = currentHex.GetTerrains()
            .Where(terrain => terrain is not BridgeTerrain)
            .ToList();
        terrains.Add(replaceWithRoad
            ? new RoadTerrain()
            : new BridgeTerrain(Math.Max(DefaultBridgeHeight, newHeight), bridge.ConstructionFactor));
        return terrains;
    }

    private void ApplyUpdatedTerrains(List<Terrain> terrains)
    {
        _currentHex!.ReplaceTerrains(terrains);
        HexViewModel?.UpdateFromHex(_currentHex);
        NotifyHexInfoPropertiesChanged();
        HexUpdated?.Invoke(_currentHex);
    }

    public IAsyncCommand IncreaseConstructionFactorCommand => field ??= new AsyncCommand(() =>
    {
        if (_currentHex == null) return Task.CompletedTask;
        if (Map == null) return Task.CompletedTask;
        if (!SupportsBridge) return Task.CompletedTask;

        var bridge = _currentHex.GetTerrain(MakaMekTerrains.Bridge) as BridgeTerrain;
        if (bridge == null) return Task.CompletedTask;

        var newCf = Math.Min(MaxConstructionFactor, bridge.ConstructionFactor + ConstructionFactorStep);
        var terrains = _currentHex.GetTerrains()
            .Where(t => t is not BridgeTerrain)
            .ToList();
        terrains.Add(new BridgeTerrain(bridge.Height, newCf));
        _currentHex.ReplaceTerrains(terrains);
        HexViewModel?.UpdateFromHex(_currentHex);
        NotifyHexInfoPropertiesChanged();
        HexUpdated?.Invoke(_currentHex);
        return Task.CompletedTask;
    });

    public IAsyncCommand DecreaseConstructionFactorCommand => field ??= new AsyncCommand(() =>
    {
        if (_currentHex == null) return Task.CompletedTask;
        if (Map == null) return Task.CompletedTask;
        if (!SupportsBridge) return Task.CompletedTask;

        var bridge = _currentHex.GetTerrain(MakaMekTerrains.Bridge) as BridgeTerrain;
        if (bridge == null) return Task.CompletedTask;

        var newCf = Math.Max(MinConstructionFactor, bridge.ConstructionFactor - ConstructionFactorStep);
        var terrains = _currentHex.GetTerrains()
            .Where(t => t is not BridgeTerrain)
            .ToList();
        terrains.Add(new BridgeTerrain(bridge.Height, newCf));
        _currentHex.ReplaceTerrains(terrains);
        HexViewModel?.UpdateFromHex(_currentHex);
        NotifyHexInfoPropertiesChanged();
        HexUpdated?.Invoke(_currentHex);
        return Task.CompletedTask;
    });

    public virtual void Initialize(IBattleMap map)
    {
        _biomeSelectionVersion++;
        IsHexInfoVisible = false;
        HexViewModel = null;
        _currentHex = null;
        Map = map;
        EnsureCurrentBiomeOption();
        UpdateCurrentBiomeName();
        RefreshToolsForBiome();
        NotifyHexInfoPropertiesChanged();
    }

    public async Task LoadBiomesAsync()
    {
        if (_biomeLoadTask is { IsCompleted: false })
        {
            await _biomeLoadTask;
            return;
        }

        _biomeLoadTask = LoadBiomesCoreAsync();
        try
        {
            await _biomeLoadTask;
        }
        finally
        {
            _biomeLoadTask = null;
        }
    }

    private async Task LoadBiomesCoreAsync()
    {
        try
        {
            var loaded = await _biomeService.LoadBiomesAsync();
            var options = loaded.ToList();
            var currentBiomeId = Map?.Biome;
            if (!string.IsNullOrWhiteSpace(currentBiomeId) &&
                options.All(option => option.Id != currentBiomeId))
            {
                options.Add(new BiomeOption(currentBiomeId, currentBiomeId, isAvailable: false));
            }

            BiomeOptions.Clear();
            foreach (var option in options)
                BiomeOptions.Add(option);

            var currentOption = options.FirstOrDefault(option => option.Id == currentBiomeId);
            if (currentOption != null)
                SyncSelectedBiome(currentOption);

            UpdateCurrentBiomeName();
            RefreshToolsForBiome();
            NotifyHexInfoPropertiesChanged();
        }
        catch (Exception ex)
        {
            LogError(Logger, ex, "Failed to load biomes");
        }
    }

    /// <summary>
    /// Selects a new biome for the edited map. Compatible targets are applied directly; targets
    /// that cannot represent every terrain on the map ask for confirmation and replace unsupported
    /// terrains with Clear when confirmed.
    /// </summary>
    public Task<bool> SelectBiomeAsync(BiomeOption? option)
    {
        var version = ++_biomeSelectionVersion;
        lock (_biomeSelectionQueueLock)
        {
            var previous = _biomeSelectionQueue;
            var selection = RunQueuedBiomeSelectionAsync(previous, option, version);
            _biomeSelectionQueue = selection;
            return selection;
        }
    }

    private async Task<bool> RunQueuedBiomeSelectionAsync(Task previous, BiomeOption? option, int version)
    {
        try
        {
            await previous;
        }
        catch (Exception ex)
        {
            LogError(Logger, ex, "Failed to apply previous biome selection");
        }

        return await SelectBiomeCoreAsync(option, version);
    }

    private async Task<bool> SelectBiomeCoreAsync(BiomeOption? option, int version)
    {
        var sourceMap = Map;
        if (!IsValidBiomeSelection(option, sourceMap, version))
        {
            NotifyPropertyChanged(nameof(SelectedBiome));
            return false;
        }

        var targetOption = option!;
        var currentMap = sourceMap!;
        if (string.Equals(targetOption.Id, currentMap.Biome, StringComparison.Ordinal))
        {
            SyncSelectedBiome(targetOption);
            UpdateCurrentBiomeName();
            return true;
        }

        IReadOnlySet<MakaMekTerrains>? supportedTerrains;
        try
        {
            supportedTerrains = _biomeService.GetSupportedTerrains(targetOption.Id);
            var unsupportedTerrains = MapBiomeService.GetUnsupportedTerrains(currentMap, supportedTerrains);
            if (unsupportedTerrains.Count > 0)
            {
                var confirmed = await ConfirmBiomeChangeAsync(targetOption, currentMap, supportedTerrains, unsupportedTerrains);
                if (!confirmed || IsBiomeSelectionStale(version, currentMap))
                {
                    NotifyPropertyChanged(nameof(SelectedBiome));
                    return false;
                }
            }
        }
        catch
        {
            NotifyPropertyChanged(nameof(SelectedBiome));
            throw;
        }

        IBattleMap newMap;
        try
        {
            newMap = _biomeService.CreateWithBiome(currentMap, targetOption.Id, supportedTerrains);
        }
        catch (Exception ex)
        {
            LogError(Logger, ex, $"Failed to change biome to {targetOption.Id}");
            NotifyPropertyChanged(nameof(SelectedBiome));
            return false;
        }

        Map = newMap;

        if (_currentHex != null)
        {
            var updatedHex = newMap.GetHex(_currentHex.Coordinates);
            _currentHex = updatedHex;
            if (updatedHex != null && HexViewModel != null)
                HexViewModel.UpdateFromHex(updatedHex);
            else if (updatedHex == null && HexViewModel != null)
            {
                HexViewModel = null;
                IsHexInfoVisible = false;
            }
        }

        SyncSelectedBiome(targetOption);
        UpdateCurrentBiomeName();
        RefreshToolsForBiome();
        NotifyHexInfoPropertiesChanged();
        return true;
    }

    private async Task<bool> ConfirmBiomeChangeAsync(
        BiomeOption option,
        IBattleMap sourceMap,
        IReadOnlySet<MakaMekTerrains>? supportedTerrains,
        IReadOnlyList<MakaMekTerrains> unsupportedTerrains)
    {
        var unsupportedNames = string.Join(", ",
            unsupportedTerrains.Select(id => LocalizationService.GetString($"Terrain_{id}")));
        var affectedHexCount = MapBiomeService.CountUnsupportedHexes(sourceMap, supportedTerrains);
        var message = string.Format(
            CultureInfo.CurrentCulture,
            LocalizationService.GetString("EditMap_ChangeBiomeConfirmMessage"),
            option.Name,
            unsupportedNames,
            affectedHexCount);
        var yesAction = new UiAction { Title = LocalizationService.GetString("Dialog_Yes") };
        var noAction = new UiAction { Title = LocalizationService.GetString("Dialog_No") };

        var selectedAction = await NavigationService.AskForActionAsync(
            LocalizationService.GetString("EditMap_ChangeBiomeConfirmTitle"),
            message,
            yesAction,
            noAction);

        return selectedAction == yesAction;
    }

    private bool IsBiomeSelectionStale(int version, IBattleMap sourceMap) =>
        version != _biomeSelectionVersion || !ReferenceEquals(Map, sourceMap);

    private bool IsValidBiomeSelection(BiomeOption? option, IBattleMap? sourceMap, int version) =>
        version == _biomeSelectionVersion &&
        option is { IsAvailable: true } &&
        !string.IsNullOrWhiteSpace(option.Id) &&
        sourceMap != null;

    private void SyncSelectedBiome(BiomeOption? option)
    {
        _isSyncingBiomeSelection = true;
        try
        {
            SelectedBiome = option;
        }
        finally
        {
            _isSyncingBiomeSelection = false;
        }
    }

    private void EnsureCurrentBiomeOption()
    {
        if (Map == null || string.IsNullOrWhiteSpace(Map.Biome)) return;

        var currentOption = BiomeOptions.FirstOrDefault(option => option.Id == Map.Biome);
        if (currentOption == null)
        {
            currentOption = new BiomeOption(Map.Biome, Map.Biome, isAvailable: false);
            BiomeOptions.Add(currentOption);
        }

        SyncSelectedBiome(currentOption);
    }

    private void UpdateCurrentBiomeName()
    {
        if (Map == null)
        {
            CurrentBiomeName = string.Empty;
            return;
        }

        var option = BiomeOptions.FirstOrDefault(candidate => candidate.Id == Map.Biome);
        if (option == null && SelectedBiome?.Id == Map.Biome)
            option = SelectedBiome;
        CurrentBiomeName = option?.Name ?? Map.Biome;
    }

    public bool IsTerrainSupported(MakaMekTerrains terrainId)
    {
        if (UnsupportedTerrains.Contains(terrainId)) return false;

        var supportedTerrains = Map == null ? null : _biomeService.GetSupportedTerrains(Map.Biome);
        return supportedTerrains == null || supportedTerrains.Contains(terrainId);
    }

    private void NotifyHexInfoPropertiesChanged()
    {
        NotifyPropertyChanged(nameof(IsWaterSectionVisible));
        NotifyPropertyChanged(nameof(IsBridgeSectionVisible));
    }

    // IMPORTANT: When adding new Terrain subclasses, manually add them here.
    // This list replaces reflection-based discovery for WASM compatibility.
    public const int DefaultBridgeHeight = 0;
    public const int DefaultConstructionFactor = 60;
    public const int MinConstructionFactor = 0;
    public const int MaxConstructionFactor = 500;
    public const int ConstructionFactorStep = 5;

    // Biome manifests can list terrains the editor does not support yet.
    private static readonly HashSet<MakaMekTerrains> UnsupportedTerrains =
    [
        MakaMekTerrains.Pavement
    ];

    private static readonly IReadOnlyList<Terrain> KnownTerrains =
    [
        new ClearTerrain(),
        new LightWoodsTerrain(),
        new HeavyWoodsTerrain(),
        new RoughTerrain(),
        new WaterTerrain(),
        new PavementTerrain(),
        new RubbleTerrain()
    ];

    private static readonly JsonSerializerOptions ExportSerializerOptions = new() { WriteIndented = true };

    private const string AssetBaseUri = "avares://Sanet.MakaMek.MapEditor/Assets";

    private void RefreshToolsForBiome()
    {
        var previousTool = SelectedTool;
        var previousTerrain = SelectedTerrain;

        PopulateAvailableTools();

        var toolToSelect = FindPreferredTool(previousTool, previousTerrain);
        if (toolToSelect.Type == ToolType.Terrain)
            SelectedTerrain = toolToSelect.Terrain;
        SelectedTool = toolToSelect;
        NotifyHexInfoPropertiesChanged();
    }

    private void PopulateAvailableTools()
    {
        AvailableTerrains.Clear();
        AvailableTools.Clear();

        AvailableTools.Add(new ToolItem(LocalizationService.GetString("EditMap_Cursor"), ToolType.Cursor,
            imagePath: $"{AssetBaseUri}/tools/cursor.png"));

        foreach (var terrain in KnownTerrains.Where(terrain => IsTerrainSupported(terrain.Id)))
        {
            AvailableTerrains.Add(terrain);
            AvailableTools.Add(new ToolItem(LocalizationService.GetString($"Terrain_{terrain.Id}"), ToolType.Terrain, terrain,
                imagePath: $"{AssetBaseUri}/terrain/{terrain.Id.ToString().ToLowerInvariant()}.png"));
        }

        if (IsTerrainSupported(MakaMekTerrains.Road) || IsTerrainSupported(MakaMekTerrains.Bridge))
        {
            AvailableTools.Add(new ToolItem(LocalizationService.GetString("EditMap_RoadBridge"), ToolType.RoadBridge,
                imagePath: $"{AssetBaseUri}/terrain/road.png"));
        }

        AvailableTools.Add(new ToolItem(LocalizationService.GetString("EditMap_RaiseLevel"), ToolType.RaiseLevel));
        AvailableTools.Add(new ToolItem(LocalizationService.GetString("EditMap_LowerLevel"), ToolType.LowerLevel));

        if (IsTerrainSupported(MakaMekTerrains.Water))
        {
            AvailableTools.Add(new ToolItem(LocalizationService.GetString("EditMap_IncreaseWaterDepth"), ToolType.IncreaseWaterDepth));
            AvailableTools.Add(new ToolItem(LocalizationService.GetString("EditMap_DecreaseWaterDepth"), ToolType.DecreaseWaterDepth));
        }
    }

    private ToolItem FindPreferredTool(ToolItem? previousTool, Terrain? previousTerrain)
    {
        var toolToSelect = previousTool == null ? null : FindMatchingTool(previousTool, previousTerrain);
        if (toolToSelect != null) return toolToSelect;

        if (previousTool != null && previousTool.Type != ToolType.Terrain)
            return AvailableTools.First(tool => tool.Type == ToolType.Cursor);

        return AvailableTools.FirstOrDefault(tool => tool.Type == ToolType.Terrain)
            ?? AvailableTools.First(tool => tool.Type == ToolType.Cursor);
    }

    private ToolItem? FindMatchingTool(ToolItem previousTool, Terrain? previousTerrain)
    {
        if (previousTool.Type == ToolType.Terrain)
        {
            var previousTerrainId = previousTerrain?.Id ?? previousTool.Terrain?.Id;
            return AvailableTools.FirstOrDefault(tool =>
                tool.Type == ToolType.Terrain && tool.Terrain?.Id == previousTerrainId);
        }

        return AvailableTools.FirstOrDefault(tool => tool.Type == previousTool.Type);
    }

    /// <summary>
    /// Handles hex selection based on the current edit mode.
    /// In Terrain mode, applies the selected terrain with correct layering rules.
    /// In Cursor mode, populates the hex info popup and tracks the current hex.
    /// </summary>
    public Hex? HandleHexSelection(Hex hex)
    {
        return ActiveEditMode switch
        {
            ToolType.Terrain => ApplySelectedTerrain(hex),
            ToolType.Cursor => SelectHexWithCursor(hex),
            ToolType.RaiseLevel => ReplaceHexWithNewLevel(hex, hex.Level + 1),
            ToolType.LowerLevel => ReplaceHexWithNewLevel(hex, hex.Level - 1),
            ToolType.IncreaseWaterDepth => AdjustWaterDepth(hex, -1),
            ToolType.DecreaseWaterDepth => AdjustWaterDepth(hex, 1),
            ToolType.RoadBridge => ApplyRoadBridge(hex),
            _ => null
        };
    }

    private Hex? ApplySelectedTerrain(Hex hex)
    {
        if (SelectedTerrain == null) return null;
        if (!IsTerrainSupported(SelectedTerrain.Id)) return hex;
        return ApplyTerrainToHex(hex, SelectedTerrain);
    }

    private Hex? SelectHexWithCursor(Hex hex)
    {
        if (HexViewModel == null)
            HexViewModel = new HexViewModel(hex, LocalizationService);
        else
        {
            HexViewModel.UpdateFromHex(hex);
            NotifyHexInfoPropertiesChanged();
        }
        _currentHex = hex;
        IsHexInfoVisible = true;
        NotifyHexInfoPropertiesChanged();
        return null;
    }

    private Hex? AdjustWaterDepth(Hex hex, int depthDelta)
    {
        if (!SupportsWater) return hex;
        return UpdateHexWithNewWaterDepth(hex, depthDelta);
    }

    private Hex? ApplyRoadBridge(Hex hex)
    {
        if (Map == null) return null;
        if (hex.HasTerrain(MakaMekTerrains.Bridge)) return hex;
        if (hex.HasTerrain(MakaMekTerrains.Road)) return hex;
        var roadTerrain = hex.HasTerrain(MakaMekTerrains.Water)
            ? (Terrain)new BridgeTerrain(DefaultBridgeHeight, DefaultConstructionFactor)
            : new RoadTerrain();
        if (!IsTerrainSupported(roadTerrain.Id)) return hex;
        return ApplyTerrainToHex(hex, roadTerrain);
    }

    private static bool IsGroundTerrain(MakaMekTerrains id) =>
        id is MakaMekTerrains.Clear
            or MakaMekTerrains.LightWoods or MakaMekTerrains.HeavyWoods
            or MakaMekTerrains.Rough or MakaMekTerrains.Pavement
            or MakaMekTerrains.Rubble;

    /// <summary>
    /// Applies a terrain to a hex with correct layering:
    /// - Ground terrains (Clear/Woods/Rough/Pavement/Rubble) are mutually exclusive with each other
    /// - Water replaces any ground terrain and coexists with road layers; adding Water over Road converts Road to Bridge
    /// - Road/Bridge sits on top and coexists with ground + water layers
    /// </summary>
    private Hex ApplyTerrainToHex(Hex hex, Terrain terrain)
    {
        var newId = terrain.Id;
        if (!IsTerrainSupported(newId)) return hex;

        return newId switch
        {
            MakaMekTerrains.Clear => ReplaceWithClearTerrain(hex, terrain),
            MakaMekTerrains.Water => ApplyWaterTerrain(hex, terrain),
            MakaMekTerrains.Road => ApplyRoadTerrain(hex, terrain),
            MakaMekTerrains.Bridge => ApplyBridgeTerrain(hex, terrain),
            _ => ReplaceGroundTerrain(hex, terrain)
        };
    }

    private static Hex ReplaceWithClearTerrain(Hex hex, Terrain terrain)
    {
        foreach (var existing in hex.GetTerrains().ToList())
            hex.RemoveTerrain(existing.Id);
        hex.AddTerrain(terrain);
        return hex;
    }

    private static Hex ReplaceGroundTerrain(Hex hex, Terrain terrain)
    {
        var existing = hex.GetTerrains().FirstOrDefault(t => IsGroundTerrain(t.Id));
        if (existing != null)
            hex.RemoveTerrain(existing.Id);
        hex.AddTerrain(terrain);
        return hex;
    }

    private Hex ApplyWaterTerrain(Hex hex, Terrain terrain)
    {
        hex.RemoveTerrain(MakaMekTerrains.Water);
        foreach (var ground in hex.GetTerrains().Where(t => IsGroundTerrain(t.Id)).ToList())
            hex.RemoveTerrain(ground.Id);
        if (hex.HasTerrain(MakaMekTerrains.Road))
        {
            hex.RemoveTerrain(MakaMekTerrains.Road);
            if (IsTerrainSupported(MakaMekTerrains.Bridge))
                hex.AddTerrain(new BridgeTerrain(DefaultBridgeHeight, DefaultConstructionFactor));
        }
        hex.AddTerrain(terrain);
        return hex;
    }

    private Hex ApplyRoadTerrain(Hex hex, Terrain terrain)
    {
        if (hex.HasTerrain(MakaMekTerrains.Bridge))
            return hex;
        hex.RemoveTerrain(MakaMekTerrains.Road);
        if (hex.HasTerrain(MakaMekTerrains.Water) && IsTerrainSupported(MakaMekTerrains.Bridge))
            hex.AddTerrain(new BridgeTerrain(DefaultBridgeHeight, DefaultConstructionFactor));
        else
            hex.AddTerrain(terrain);
        return hex;
    }

    private Hex ApplyBridgeTerrain(Hex hex, Terrain terrain)
    {
        hex.RemoveTerrain(MakaMekTerrains.Road);
        hex.RemoveTerrain(MakaMekTerrains.Bridge);
        if (hex.HasTerrain(MakaMekTerrains.Water) && terrain is BridgeTerrain bridge && IsTerrainSupported(MakaMekTerrains.Bridge))
            hex.AddTerrain(new BridgeTerrain(bridge.Height, bridge.ConstructionFactor));
        else if (IsTerrainSupported(MakaMekTerrains.Road))
            hex.AddTerrain(new RoadTerrain());
        return hex;
    }

    private Hex? ReplaceHexWithNewLevel(Hex hex, int newLevel)
    {
        if (Map == null) return null;

        hex.WithLevel(newLevel);
        return hex;
    }

    private Hex? UpdateHexWithNewWaterDepth(Hex hex, int depthDelta)
    {
        if (Map == null) return null;

        var waterTerrain = hex.GetTerrain(MakaMekTerrains.Water) as WaterTerrain;
        if (waterTerrain == null)
            return hex;
        var newDepth = waterTerrain.Height + depthDelta;
        if (newDepth > 0)
            return hex;
        hex.RemoveTerrain(MakaMekTerrains.Water);
        hex.AddTerrain(new WaterTerrain(newDepth));

        return hex;
    }

    public async Task ExportMapAsPdf(byte[] pngBytes, int width, int height)
    {
        try
        {
            var pdfBytes = await _pdfExportService.GeneratePdfFromPngAsync(pngBytes, width, height);
            await _fileService.SaveBinaryFile(
                LocalizationService.GetString("EditMap_ExportPdfDialogTitle"),
                "map.pdf",
                pdfBytes,
                "pdf",
                LocalizationService.GetString("EditMap_PdfFilesFilter"));
        }
        catch (Exception e)
        {
            LogPdfExportFailed(Logger, e);
        }
    }

    public Func<Task<(byte[] PngBytes, int WidthPixels, int HeightPixels)>>? CaptureMap { get; set; }

    public async Task ExportMapAsPdf()
    {
        if (CaptureMap == null) return;
        try
        {
            var (pngBytes, width, height) = await CaptureMap();
            await ExportMapAsPdf(pngBytes, width, height);
        }
        catch (Exception e)
        {
            LogPdfCaptureExportFailed(Logger, e);
        }
    }

    public IAsyncCommand ExportMapCommand => field ??= new AsyncCommand(async () =>
    {
        if (Map == null) return;
        var data = Map.ToData();
        var json = JsonSerializer.Serialize(data, ExportSerializerOptions);
        await _fileService.SaveJsonFile(LocalizationService.GetString("EditMap_ExportMapDialogTitle"), "map.json", json);
    }, onException: ex => LogMapExportFailed(Logger, ex));

    public ILocalizationService LocalizationService { get; }

    private bool _isMenuVisible;
    public bool IsMenuVisible
    {
        get => _isMenuVisible;
        set => SetProperty(ref _isMenuVisible, value);
    }

    public IAsyncCommand ToggleMenuCommand => field ??= new AsyncCommand(() =>
    {
        IsMenuVisible = !IsMenuVisible;
        return Task.CompletedTask;
    });

    public IAsyncCommand CloseMenuCommand => field ??= new AsyncCommand(() =>
    {
        IsMenuVisible = false;
        return Task.CompletedTask;
    });

    public IAsyncCommand CloseEditMapCommand => field ??= new AsyncCommand(async () =>
    {
        var yesAction = new UiAction { Title = LocalizationService.GetString("Dialog_Yes") };
        var noAction = new UiAction { Title = LocalizationService.GetString("Dialog_No") };

        var selectedAction = await NavigationService.AskForActionAsync(
            LocalizationService.GetString("EditMap_CloseConfirmTitle"),
            LocalizationService.GetString("EditMap_CloseConfirmMessage"),
            yesAction,
            noAction);

        if (selectedAction != yesAction)
            return;

        IsMenuVisible = false;
        await NavigationService.NavigateBackAsync();
    }, onException: ex => LogCloseMapFailed(Logger, ex));

    public IAsyncCommand CloseHexInfoCommand => field ??= new AsyncCommand(() =>
    {
        IsHexInfoVisible = false;
        HexViewModel = null;
        _currentHex = null;
        return Task.CompletedTask;
    });

    public IAsyncCommand OpenAboutCommand => field ??= new AsyncCommand(async () =>
    {
        await NavigationService.NavigateToViewModelAsync<AboutViewModel>();
    });

    private static void LogPdfExportFailed(ILogger logger, Exception exception) =>
        logger.Log<object>(
            LogLevel.Error,
            default,
            "Failed to export PDF",
            exception,
            static (state, _) => state.ToString() ?? string.Empty);

    private static void LogPdfCaptureExportFailed(ILogger logger, Exception exception) =>
        logger.Log<object>(
            LogLevel.Error,
            default,
            "Failed to capture and export map as PDF",
            exception,
            static (state, _) => state.ToString() ?? string.Empty);

    private static void LogMapExportFailed(ILogger logger, Exception exception) =>
        logger.Log<object>(
            LogLevel.Error,
            default,
            "Failed to export map",
            exception,
            static (state, _) => state.ToString() ?? string.Empty);

    private static void LogCloseMapFailed(ILogger logger, Exception exception) =>
        logger.Log<object>(
            LogLevel.Error,
            default,
            "Failed to close map",
            exception,
            static (state, _) => state.ToString() ?? string.Empty);

    private static void LogError(ILogger logger, Exception exception, string message) =>
        logger.Log<object>(
            LogLevel.Error,
            default,
            message,
            exception,
            static (state, _) => state.ToString() ?? string.Empty);
}
