using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Sanet.Localization;
using Sanet.Localization.Providers;
using Sanet.MakaMek.Assets.ResourceProviders;
using Sanet.MakaMek.Assets.Services;
using Sanet.MakaMek.Avalonia.Controls.Services;
using Sanet.MakaMek.Core.Services;
using Sanet.MakaMek.Localization;
using Sanet.MakaMek.Map.Factories;
using Sanet.MakaMek.Map.Services;
using Sanet.MakaMek.MapEditor.Services;
using Sanet.MakaMek.MapEditor.ViewModels;
using Sanet.MakaMek.Presentation.ViewModels.Maps;
using Sanet.MakaMek.Services;
using Sanet.MakaMek.Services.Avalonia;

namespace Sanet.MakaMek.MapEditor.DI;

public static class ServiceCollectionExtensions
{
    public static void RegisterServices(this IServiceCollection services)
    {
        services.AddSingleton<ITerrainBitmaskService, TerrainBitmaskService>();
        services.AddSingleton<IAvaloniaResourcesLocator, AvaloniaResourcesLocator>();
        services.AddSingleton<IImageService>(_ => new AvaloniaAssetImageService("avares://Sanet.MakaMek.MapEditor/Assets"));
        services.AddSingleton<IFileService, AvaloniaFileService>();
        services.AddSingleton<IPdfExportService, SkiaPdfExportService>();
        services.AddLocalization(CreateLocalizationResourcesProvider());
        services.AddSingleton<IMapPreviewRenderer, SkiaMapPreviewRenderer>();
        services.AddSingleton<IDispatcherService, AvaloniaDispatcherService>();
        services.AddSingleton<IMapResourceProvider>(sp =>
            new EmbeddedMapResourceProvider(
                sp.GetRequiredService<ILogger<EmbeddedMapResourceProvider>>(),
                new AssemblyResourceStreamProvider("json", typeof(App).Assembly)));

        TerrainServicesRegistration.Register(services);
    }

    public static ILocalizationResourcesProvider CreateLocalizationResourcesProvider()
    {
        // Later providers take precedence over shared MakaMek resources.
        return new CompositeResourcesProvider(
            new EmbeddedResourcesProvider(
                typeof(LocalizationResourcesAnchor).Assembly,
                LocalizationResourcesAnchor.ResourceBaseName),
            new EmbeddedResourcesProvider(
                typeof(EditorLocalizationResources).Assembly,
                EditorLocalizationResources.ResourceBaseName));
    }

    public static void RegisterViewModels(this IServiceCollection services)
    {
        // Map config collaborators, wired here so neither screen builds them itself.
        services.AddTransient<MapGenerationService>();
        // The catalogue loader uses a factory without a biome compatibility lookup so a map
        // file keeps its declared biome; the editor applies biome compatibility explicitly.
        services.AddTransient<AvailableMapsService>(sp => new AvailableMapsService(
            sp.GetRequiredService<IMapResourceProvider>(),
            new BattleMapFactory(),
            sp.GetRequiredService<IMapPreviewRenderer>(),
            sp.GetRequiredService<IFileService>(),
            sp.GetRequiredService<IDispatcherService>(),
            sp.GetRequiredService<ILogger<AvailableMapsService>>(),
            sp.GetRequiredService<ITerrainAssetService>()));
        services.AddTransient<MapSourceFilter>();
        services.AddTransient<Sanet.MakaMek.Presentation.ViewModels.MapConfigViewModel>();

        services.AddTransient<MainMenuViewModel>();
        services.AddTransient<NewMapViewModel>();
        services.AddTransient<EditMapViewModel>();
        services.AddTransient<AboutViewModel>();
    }
}
