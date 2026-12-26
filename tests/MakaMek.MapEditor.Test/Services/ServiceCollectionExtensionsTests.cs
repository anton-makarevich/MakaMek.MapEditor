using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Sanet.MakaMek.Assets.Services;
using Sanet.MakaMek.Map.Data;
using Sanet.MakaMek.Map.Factories;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.Terrains;
using Sanet.MakaMek.Map.Services;
using Sanet.MakaMek.MapEditor.Services;
using Sanet.MakaMek.Presentation.ViewModels.Maps;
using Shouldly;
using Xunit;
using EditorServices = Sanet.MakaMek.MapEditor.DI.ServiceCollectionExtensions;

namespace MakaMek.MapEditor.Test.Services;

public class ServiceCollectionExtensionsTests
{
    [Fact]
    public void RegisterServices_RegistersBiomePolicyAndWiresItIntoBattleMapFactory()
    {
        var services = new ServiceCollection();
        EditorServices.RegisterServices(services);
        var terrainAssetService = Substitute.For<ITerrainAssetService>();
        IReadOnlySet<MakaMekTerrains> desertTerrains =
            new HashSet<MakaMekTerrains> { MakaMekTerrains.Clear, MakaMekTerrains.Rough };
        terrainAssetService.TryGetSupportedTerrains("test.desert", out Arg.Any<IReadOnlySet<MakaMekTerrains>?>())
            .Returns(callInfo =>
            {
                callInfo[1] = desertTerrains;
                return true;
            });
        services.AddSingleton(terrainAssetService);
        using var provider = services.BuildServiceProvider();

        var policy = provider.GetRequiredService<IBiomeTerrainCompatibilityPolicy>();
        var factory = provider.GetRequiredService<IBattleMapFactory>();
        var resourcesLocator = provider.GetRequiredService<Sanet.MakaMek.Avalonia.Controls.Services.IAvaloniaResourcesLocator>();
        var biomeService = provider.GetRequiredService<MapBiomeService>();

        policy.ShouldBeOfType<BiomeTerrainCompatibilityPolicy>();
        policy.GetSupportedTerrains("test.desert").ShouldBe(desertTerrains);
        factory.ShouldBeOfType<BattleMapFactory>();
        resourcesLocator.ShouldBeOfType<AvaloniaResourcesLocator>();
        biomeService.ShouldNotBeNull();

        var map = (BattleMap)factory.CreateEmpty(3, 3, "test.desert");
        var incompatibleHex = new Hex(new HexCoordinates(1, 1));
        incompatibleHex.AddTerrain(new LightWoodsTerrain());
        map.AddHex(incompatibleHex);

        Should.Throw<InvalidOperationException>(() => factory.CreateWithBiome(map, "test.desert"));
    }

    [Fact]
    public async Task RegisterViewModels_AvailableMapsService_PreservesDeclaredBiomeInsteadOfNormalizing()
    {
        const string desertId = "makamek.biomes.desert";
        var services = new ServiceCollection();
        EditorServices.RegisterServices(services);
        EditorServices.RegisterViewModels(services);
        services.AddLogging();

        var terrainAssetService = Substitute.For<ITerrainAssetService>();
        IReadOnlySet<MakaMekTerrains> desertTerrains =
            new HashSet<MakaMekTerrains> { MakaMekTerrains.Clear, MakaMekTerrains.Rough };
        terrainAssetService.TryGetSupportedTerrains(desertId, out Arg.Any<IReadOnlySet<MakaMekTerrains>?>())
            .Returns(callInfo =>
            {
                callInfo[1] = desertTerrains;
                return true;
            });
        terrainAssetService.TryGetSupportedTerrains(BattleMapFactory.DefaultBiome, out Arg.Any<IReadOnlySet<MakaMekTerrains>?>())
            .Returns(callInfo =>
            {
                callInfo[1] = null;
                return true;
            });
        terrainAssetService.GetLoadedBiomes().Returns(Task.FromResult<IEnumerable<string>>([]));
        services.AddSingleton(terrainAssetService);

        var mapData = new BattleMapData
        {
            Biome = desertId,
            HexData =
            [
                new HexData
                {
                    Coordinates = new HexCoordinateData(1, 1),
                    Terrains = [new TerrainData { Type = MakaMekTerrains.Water, Height = -1 }]
                }
            ]
        };
        var resourceProvider = Substitute.For<IMapResourceProvider>();
        resourceProvider.GetAvailableMapsAsync().Returns(
            Task.FromResult<IReadOnlyList<(string Name, BattleMapData MapData)>>([("Incompatible Desert", mapData)]));
        services.AddSingleton(resourceProvider);
        using var provider = services.BuildServiceProvider();

        var policyFactory = provider.GetRequiredService<IBattleMapFactory>();
        policyFactory.CreateFromData(mapData).Biome.ShouldBe(BattleMapFactory.DefaultBiome);

        var availableMapsService = provider.GetRequiredService<AvailableMapsService>();
        var maps = await availableMapsService.GetAvailableMapsAsync();

        maps.Count.ShouldBe(1);
        maps[0].Map.Biome.ShouldBe(desertId);
        maps[0].Map.GetHex(new HexCoordinates(1, 1)).ShouldNotBeNull()
            .HasTerrain(MakaMekTerrains.Water).ShouldBeTrue();
    }
}
