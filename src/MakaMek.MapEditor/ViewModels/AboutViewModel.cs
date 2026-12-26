using System.Reflection;
using AsyncAwaitBestPractices.MVVM;
using Microsoft.Extensions.Logging;
using Sanet.MVVM.Core.Services;
using Sanet.Localization;
using Sanet.MVVM.Core.ViewModels;

namespace Sanet.MakaMek.MapEditor.ViewModels;

public class AboutViewModel : BaseViewModel
{
    private readonly IExternalNavigationService _externalNavigationService;
    private readonly ILocalizationService _localizationService;
    private readonly ILogger<AboutViewModel> _logger;
    private readonly string _version;

    public AboutViewModel(
        IExternalNavigationService externalNavigationService,
        ILocalizationService localizationService,
        ILogger<AboutViewModel> logger)
    {
        _externalNavigationService = externalNavigationService;
        _localizationService = localizationService;
        _logger = logger;
        _version = ResolveVersion();
    }

    public string Version => _version;

    public string Title => _localizationService.GetString("About_Title");
    public string Description => _localizationService.GetString("About_Description");
    public string Attribution => _localizationService.GetString("About_Attribution");
    public string FossStatement => _localizationService.GetString("About_FossStatement");
    public string TrademarkDisclaimer => _localizationService.GetString("About_TrademarkDisclaimer");

    public IAsyncCommand OpenGitHubCommand => field ??= new AsyncCommand(async () =>
    {
        try
        {
            await _externalNavigationService.OpenUrlAsync("https://github.com/anton-makarevich/MakaMek.MapEditor");
        }
        catch (Exception ex)
        {
            LogOpenGitHubFailed(_logger, ex);
        }
    }, onException: ex => LogOpenGitHubFailed(_logger, ex));

    public IAsyncCommand OpenContactCommand => field ??= new AsyncCommand(async () =>
    {
        try
        {
            await _externalNavigationService.OpenEmailAsync("anton.makarevich@gmail.com", "MakaMek Map Editor");
        }
        catch (Exception ex)
        {
            LogOpenContactFailed(_logger, ex);
        }
    }, onException: ex => LogOpenContactFailed(_logger, ex));

    public IAsyncCommand OpenPrivacyPolicyCommand => field ??= new AsyncCommand(async () =>
    {
        try
        {
            await _externalNavigationService.OpenUrlAsync(
                "https://raw.githubusercontent.com/anton-makarevich/MakaMek.MapEditor/main/PRIVACY.md");
        }
        catch (Exception ex)
        {
            LogOpenPrivacyPolicyFailed(_logger, ex);
        }
    }, onException: ex => LogOpenPrivacyPolicyFailed(_logger, ex));

    public IAsyncCommand CloseCommand => field ??= new AsyncCommand(async () =>
    {
        try
        {
            await NavigationService.NavigateBackAsync();
        }
        catch (Exception ex)
        {
            LogNavigateBackFailed(_logger, ex);
        }
    }, onException: ex => LogNavigateBackFailed(_logger, ex));

    private static string ResolveVersion()
    {
        var assembly = Assembly.GetExecutingAssembly();
        var infoVersion = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (!string.IsNullOrEmpty(infoVersion))
            return $"v{infoVersion}";
        return assembly.GetName().Version?.ToString() ?? "NA";
    }

    private static void LogOpenGitHubFailed(ILogger logger, Exception exception) =>
        logger.Log<object>(
            LogLevel.Error,
            default,
            "Failed to open GitHub repository",
            exception,
            static (state, _) => state.ToString() ?? string.Empty);

    private static void LogOpenContactFailed(ILogger logger, Exception exception) =>
        logger.Log<object>(
            LogLevel.Error,
            default,
            "Failed to open contact email",
            exception,
            static (state, _) => state.ToString() ?? string.Empty);

    private static void LogOpenPrivacyPolicyFailed(ILogger logger, Exception exception) =>
        logger.Log<object>(
            LogLevel.Error,
            default,
            "Failed to open privacy policy",
            exception,
            static (state, _) => state.ToString() ?? string.Empty);

    private static void LogNavigateBackFailed(ILogger logger, Exception exception) =>
        logger.Log<object>(
            LogLevel.Error,
            default,
            "Failed to navigate back",
            exception,
            static (state, _) => state.ToString() ?? string.Empty);
}
