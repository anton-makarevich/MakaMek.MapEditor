using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using AsyncAwaitBestPractices;
using AsyncAwaitBestPractices.MVVM;
using Microsoft.Extensions.Logging;
using Sanet.Localization;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.Terrains;
using Sanet.MakaMek.MapEditor.Services;
using Sanet.MakaMek.Presentation.ViewModels;
using Sanet.MakaMek.Presentation.ViewModels.Maps;
using Sanet.MVVM.Core.Models;
using Sanet.MVVM.Core.ViewModels;

namespace Sanet.MakaMek.MapEditor.ViewModels;

public class NewMapViewModel : BaseViewModel
{
    private readonly ILocalizationService _localizationService;
    private readonly ILogger<NewMapViewModel> _logger;
    private readonly MapBiomeService _biomeService;
    private BiomeOption? _userSelectedBiome;
    private string? _confirmedRestrictedBiomeId;
    private bool _isApplyingBiome;
    private bool _isSyncingBiomeSelection;
    private bool _isSubscribed;
    private Task? _biomeLoadTask;
    private readonly object _biomeSelectionQueueLock = new();
    private Task _biomeSelectionQueue = Task.CompletedTask;
    private int _biomeSelectionVersion;

    public NewMapViewModel(
        MapConfigViewModel mapConfig,
        MapBiomeService biomeService,
        ILocalizationService localizationService,
        ILogger<NewMapViewModel> logger)
    {
        MapConfig = mapConfig;
        _biomeService = biomeService;
        _localizationService = localizationService;
        _logger = logger;
        SubscribeToMapConfig();
    }

    public MapConfigViewModel MapConfig { get; }

    public ObservableCollection<BiomeOption> BiomeOptions { get; } = [];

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
            SelectBiomeAsync(value).SafeFireAndForget(ex => LogError(_logger, ex, "Failed to change biome"));
        }
    }

    public IAsyncCommand EditMapCommand => field ??= new AsyncCommand(async () =>
    {
        var map = MapConfig.Map;
        if (map == null) return;

        var editViewModel = NavigationService.GetViewModel<EditMapViewModel>();
        if (editViewModel != null)
        {
            editViewModel.Initialize(map);
            await NavigationService.NavigateToViewModelAsync(editViewModel);
        }
    });

    public IAsyncCommand OpenAboutCommand => field ??= new AsyncCommand(async () =>
    {
        await NavigationService.NavigateToViewModelAsync<AboutViewModel>();
    });

    public override void AttachHandlers()
    {
        base.AttachHandlers();
        SubscribeToMapConfig();
        LoadBiomesAsync().SafeFireAndForget(ex => LogError(_logger, ex, "Failed to load biomes"));
    }

    public override void DetachHandlers()
    {
        base.DetachHandlers();
        if (!_isSubscribed) return;
        MapConfig.PropertyChanged -= OnMapConfigPropertyChanged;
        _isSubscribed = false;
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
            var currentBiomeId = MapConfig.Map?.Biome;
            if (!string.IsNullOrWhiteSpace(currentBiomeId) &&
                options.All(option => option.Id != currentBiomeId))
            {
                options.Add(new BiomeOption(currentBiomeId, currentBiomeId, isAvailable: false));
            }

            BiomeOptions.Clear();
            foreach (var option in options)
                BiomeOptions.Add(option);

            if (_userSelectedBiome != null)
            {
                var matching = options.FirstOrDefault(option => option.Id == _userSelectedBiome.Id);
                if (matching != null)
                {
                    _userSelectedBiome = matching;
                    SyncSelectedBiome(matching);
                    return;
                }

                _userSelectedBiome = null;
            }

            SyncSelectionForBiome(currentBiomeId);
        }
        catch (Exception ex)
        {
            LogError(_logger, ex, "Failed to load biomes");
        }
    }

    /// <summary>
    /// Selects a biome for the map that will be edited. Compatible selections are applied to the
    /// shared map config directly; restricted selections that would drop terrains ask for
    /// confirmation and replace unsupported terrains with Clear when confirmed.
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
            LogError(_logger, ex, "Failed to apply previous biome selection");
        }

        return await SelectBiomeCoreAsync(option, version);
    }

    private async Task<bool> SelectBiomeCoreAsync(BiomeOption? option, int version)
    {
        if (version != _biomeSelectionVersion || option is not { IsAvailable: true } || string.IsNullOrWhiteSpace(option.Id))
        {
            NotifyPropertyChanged(nameof(SelectedBiome));
            return false;
        }

        var previousOverrideEnabled = MapConfig.IsBiomeOverrideEnabled;
        var previousSharedSelection = MapConfig.SelectedBiome;
        if (previousOverrideEnabled)
            SetBiomeOverrideEnabled(false);

        var sourceMap = MapConfig.Map;
        if (sourceMap == null)
        {
            _userSelectedBiome = option;
            _confirmedRestrictedBiomeId = null;
            ApplySharedBiomeSelection(option, enabled: true);
            SyncSelectedBiome(option);
            return true;
        }

        if (string.Equals(option.Id, sourceMap.Biome, StringComparison.Ordinal))
        {
            _userSelectedBiome = option;
            _confirmedRestrictedBiomeId = _biomeService.GetSupportedTerrains(option.Id) != null ? option.Id : null;
            ApplySharedBiomeSelection(option, enabled: false);
            SyncSelectedBiome(option);
            return true;
        }

        var supportedTerrains = _biomeService.GetSupportedTerrains(option.Id);
        var unsupportedTerrains = MapBiomeService.GetUnsupportedTerrains(sourceMap, supportedTerrains);
        if (unsupportedTerrains.Count > 0 &&
            !await ConfirmBiomeChangeAsync(option, sourceMap, supportedTerrains, unsupportedTerrains))
        {
            RestoreSharedOverride(previousOverrideEnabled, previousSharedSelection);
            NotifyPropertyChanged(nameof(SelectedBiome));
            return false;
        }

        if (IsBiomeSelectionStale(version, sourceMap))
        {
            RestoreSharedOverride(previousOverrideEnabled, previousSharedSelection);
            NotifyPropertyChanged(nameof(SelectedBiome));
            return false;
        }

        _userSelectedBiome = option;
        _confirmedRestrictedBiomeId = supportedTerrains != null ? option.Id : null;
        if (unsupportedTerrains.Count > 0)
            MapBiomeService.ReplaceUnsupportedTerrains(sourceMap, supportedTerrains);

        ApplySharedBiomeSelection(option, enabled: true);
        SyncSelectedBiome(option);
        return true;
    }

    private async Task<bool> ConfirmBiomeChangeAsync(
        BiomeOption option,
        IBattleMap sourceMap,
        IReadOnlySet<MakaMekTerrains>? supportedTerrains,
        IReadOnlyList<MakaMekTerrains> unsupportedTerrains)
    {
        var unsupportedNames = string.Join(", ",
            unsupportedTerrains.Select(id => _localizationService.GetString($"Terrain_{id}")));
        var affectedHexCount = MapBiomeService.CountUnsupportedHexes(sourceMap, supportedTerrains);
        var message = string.Format(
            CultureInfo.CurrentCulture,
            _localizationService.GetString("EditMap_ChangeBiomeConfirmMessage"),
            option.Name,
            unsupportedNames,
            affectedHexCount);
        var yesAction = new UiAction { Title = _localizationService.GetString("Dialog_Yes") };
        var noAction = new UiAction { Title = _localizationService.GetString("Dialog_No") };

        var selectedAction = await NavigationService.AskForActionAsync(
            _localizationService.GetString("EditMap_ChangeBiomeConfirmTitle"),
            message,
            yesAction,
            noAction);

        return selectedAction == yesAction;
    }

    private bool IsBiomeSelectionStale(int version, IBattleMap sourceMap) =>
        version != _biomeSelectionVersion || !ReferenceEquals(MapConfig.Map, sourceMap);

    private void SetBiomeOverrideEnabled(bool enabled)
    {
        _isApplyingBiome = true;
        try
        {
            MapConfig.IsBiomeOverrideEnabled = enabled;
        }
        finally
        {
            _isApplyingBiome = false;
        }
    }

    private void ApplySharedBiomeSelection(BiomeOption option, bool enabled)
    {
        _isApplyingBiome = true;
        try
        {
            MapConfig.SelectedBiome = option;
            MapConfig.IsBiomeOverrideEnabled = enabled;
        }
        finally
        {
            _isApplyingBiome = false;
        }
    }

    private void RestoreSharedOverride(bool previousOverrideEnabled, BiomeOption? previousSharedSelection)
    {
        if (!previousOverrideEnabled) return;
        _isApplyingBiome = true;
        try
        {
            MapConfig.SelectedBiome = previousSharedSelection;
            MapConfig.IsBiomeOverrideEnabled = true;
        }
        finally
        {
            _isApplyingBiome = false;
        }
    }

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

    private void SyncSelectionForBiome(string? biomeId)
    {
        if (string.IsNullOrWhiteSpace(biomeId))
        {
            SyncSelectedBiome(null);
            return;
        }

        var option = BiomeOptions.FirstOrDefault(candidate => candidate.Id == biomeId);
        if (option == null)
        {
            option = new BiomeOption(biomeId, biomeId, isAvailable: false);
            BiomeOptions.Add(option);
        }

        SyncSelectedBiome(option);
    }

    private void SubscribeToMapConfig()
    {
        if (_isSubscribed) return;
        MapConfig.PropertyChanged += OnMapConfigPropertyChanged;
        _isSubscribed = true;
    }

    private void OnMapConfigPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_isApplyingBiome) return;
        _biomeSelectionVersion++;

        if (e.PropertyName is nameof(MapConfigViewModel.SelectedTabIndex)
            or nameof(MapConfigViewModel.SelectedMap))
        {
            _userSelectedBiome = null;
            _confirmedRestrictedBiomeId = null;
            SyncSelectionForBiome(MapConfig.Map?.Biome);
            return;
        }

        if (e.PropertyName != nameof(MapConfigViewModel.Map)) return;
        HandleMapChanged();
    }

    private void HandleMapChanged()
    {
        var map = MapConfig.Map;
        if (map == null || _userSelectedBiome == null)
        {
            SyncSelectionForBiome(map?.Biome);
            return;
        }

        var targetBiome = _userSelectedBiome;
        if (string.Equals(map.Biome, targetBiome.Id, StringComparison.Ordinal))
        {
            SyncSelectedBiome(targetBiome);
            return;
        }

        if (!targetBiome.IsAvailable)
        {
            _userSelectedBiome = null;
            _confirmedRestrictedBiomeId = null;
            SyncSelectionForBiome(map.Biome);
            return;
        }

        var supportedTerrains = _biomeService.GetSupportedTerrains(targetBiome.Id);
        var unsupportedTerrains = MapBiomeService.GetUnsupportedTerrains(map, supportedTerrains);
        if (unsupportedTerrains.Count > 0)
        {
            if (!string.Equals(_confirmedRestrictedBiomeId, targetBiome.Id, StringComparison.Ordinal))
            {
                SelectBiomeAsync(targetBiome).SafeFireAndForget(ex => LogError(_logger, ex, "Failed to apply biome"));
                return;
            }

            MapBiomeService.ReplaceUnsupportedTerrains(map, supportedTerrains);
        }

        ApplySharedBiomeSelection(targetBiome, enabled: true);
        SyncSelectedBiome(targetBiome);
    }

    private static void LogError(ILogger logger, Exception exception, string message) =>
        logger.Log<object>(
            LogLevel.Error,
            default,
            message,
            exception,
            static (state, _) => state.ToString() ?? string.Empty);
}
