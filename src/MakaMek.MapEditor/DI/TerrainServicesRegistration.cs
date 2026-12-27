using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Sanet.MakaMek.Assets.Configuration;
using Sanet.MakaMek.Assets.ResourceProviders;
using Sanet.MakaMek.Assets.Services;
using Sanet.MakaMek.Assets.Services.PackageReaders;
using Sanet.MakaMek.Map.Factories;
using Sanet.MakaMek.Map.Models.Terrains;
using Sanet.MakaMek.MapEditor.Services;
using Sanet.MakaMek.Services;

namespace Sanet.MakaMek.MapEditor.DI;

internal static class TerrainServicesRegistration
{
    public static void Register(IServiceCollection services)
    {
        // Terrain cache collaborators: stateless helpers plus the reader/loader singletons.
        services.AddSingleton<ITerrainImageResolver, TerrainImageResolver>();
        services.AddSingleton<MmtxTerrainPackageReader>();
        services.AddSingleton<TerrainPackageLoader>();

        // Register terrain caching service with stream providers
        services.AddSingleton<ITerrainAssetService>(sp =>
        {
            var cachingService = sp.GetRequiredService<IFileCachingService>();
            var loggerFactory = sp.GetRequiredService<ILoggerFactory>();
            var streamProviders = new List<IResourceStreamProvider>
            {
                new BucketResourceStreamProvider(
                    "hexes/manifest.json",
                    "mmtx",
                    BucketDefaults.BaseUrl,
                    cachingService,
                    loggerFactory.CreateLogger<BucketResourceStreamProvider>()
                )
            };
            return new TerrainCachingService(
                streamProviders,
                loggerFactory,
                lazyProviders: null,
                sp.GetRequiredService<ITerrainImageResolver>(),
                sp.GetRequiredService<TerrainPackageLoader>());
        });

        // Biome compatibility policy reads the already loaded biome manifests; the factory gets
        // it injected so CreateWithBiome validates targets against the same declarations the
        // editor filters tools with.
        services.AddSingleton<IBiomeTerrainCompatibilityPolicy>(sp =>
            new BiomeTerrainCompatibilityPolicy(sp.GetService<ITerrainAssetService>()));
        services.AddSingleton<IBattleMapFactory>(sp =>
            new BattleMapFactory(compatibilityPolicy: sp.GetRequiredService<IBiomeTerrainCompatibilityPolicy>()));
        services.AddSingleton<MapBiomeService>();
    }
}
