using NSubstitute;
using Sanet.MakaMek.Assets.Models.Terrains;
using Sanet.MakaMek.Assets.Services;
using Sanet.MakaMek.Map.Factories;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.Terrains;
using Sanet.MakaMek.MapEditor.Services;
using Shouldly;
using Xunit;

namespace MakaMek.MapEditor.Test.Services;

public class MapBiomeServiceTests
{
    private readonly ITerrainAssetService _assetService = Substitute.For<ITerrainAssetService>();
    private readonly MapBiomeService _sut;
    private static readonly IReadOnlySet<MakaMekTerrains> DesertTerrains =
        new HashSet<MakaMekTerrains> { MakaMekTerrains.Clear, MakaMekTerrains.Rough };

    public MapBiomeServiceTests()
    {
        var factory = new BattleMapFactory(
            compatibilityPolicy: new BiomeTerrainCompatibilityPolicy(_assetService));
        _sut = new MapBiomeService(_assetService, factory);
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

    private static BattleMap CreateMap(int width = 5, int height = 4, string biome = BattleMapFactory.DefaultBiome) =>
        (BattleMap)new BattleMapFactory().CreateEmpty(width, height, biome);

    private static Hex AddHex(BattleMap map, int q, int r, int level, params Terrain[] terrains)
    {
        var hex = new Hex(new HexCoordinates(q, r), level);
        foreach (var terrain in terrains)
            hex.AddTerrain(terrain);
        map.AddHex(hex);
        return hex;
    }

    [Fact]
    public async Task LoadBiomesAsync_LoadsNamesAndSupportedTerrainsFromManifests()
    {
        _assetService.GetLoadedBiomes().Returns(
            Task.FromResult<IEnumerable<string>>([
                "makamek.biomes.desert",
                "makamek.biomes.grasslands",
                "makamek.biomes.desert",
                ""
            ]));
        _assetService.GetBiomeManifest("makamek.biomes.desert").Returns(
            new BiomeManifest { Id = "makamek.biomes.desert", Name = "Desert", SupportedTerrains = DesertTerrains });
        _assetService.GetBiomeManifest("makamek.biomes.grasslands").Returns(
            new BiomeManifest { Id = "makamek.biomes.grasslands", Name = "Grasslands" });

        var result = await _sut.LoadBiomesAsync();

        result.Count.ShouldBe(2);
        result[0].Id.ShouldBe("makamek.biomes.desert");
        result[0].Name.ShouldBe("Desert");
        result[0].SupportedTerrains.ShouldBe(DesertTerrains);
        result[1].Id.ShouldBe("makamek.biomes.grasslands");
        result[1].Name.ShouldBe("Grasslands");
        result[1].SupportedTerrains.ShouldBeNull();
    }

    [Fact]
    public async Task LoadBiomesAsync_WhenManifestMissing_FallsBackToBiomeId()
    {
        _assetService.GetLoadedBiomes().Returns(
            Task.FromResult<IEnumerable<string>>(["custom.biome"]));
        _assetService.GetBiomeManifest("custom.biome").Returns((BiomeManifest?)null);

        var result = await _sut.LoadBiomesAsync();

        result.Count.ShouldBe(1);
        result[0].Id.ShouldBe("custom.biome");
        result[0].Name.ShouldBe("custom.biome");
        result[0].SupportedTerrains.ShouldBeNull();
    }

    [Fact]
    public async Task LoadBiomesAsync_WhenServiceReturnsNull_ReturnsEmpty()
    {
        _assetService.GetLoadedBiomes().Returns(Task.FromResult<IEnumerable<string>>(null!));

        var result = await _sut.LoadBiomesAsync();

        result.ShouldBeEmpty();
    }

    [Fact]
    public void GetSupportedTerrains_WhenKnownRestricted_ReturnsSet()
    {
        SetupSupported("makamek.biomes.desert", DesertTerrains);

        _sut.GetSupportedTerrains("makamek.biomes.desert").ShouldBe(DesertTerrains);
    }

    [Fact]
    public void GetSupportedTerrains_WhenKnownUniversal_ReturnsNull()
    {
        SetupSupported("makamek.biomes.grasslands", null);

        _sut.GetSupportedTerrains("makamek.biomes.grasslands").ShouldBeNull();
    }

    [Fact]
    public void GetSupportedTerrains_WhenUnknownOrUnloaded_ReturnsNull()
    {
        _assetService.TryGetSupportedTerrains("unknown", out _).Returns(false);

        _sut.GetSupportedTerrains("unknown").ShouldBeNull();
    }

    [Fact]
    public void GetUnsupportedTerrains_ReturnsDistinctUnsupportedIds()
    {
        var map = CreateMap();
        AddHex(map, 1, 1, 0, new LightWoodsTerrain(), new RoughTerrain());
        AddHex(map, 2, 2, 1, new WaterTerrain(-1), new BridgeTerrain(1, 60));
        AddHex(map, 3, 3, 0, new ClearTerrain());

        var result = MapBiomeService.GetUnsupportedTerrains(map, DesertTerrains);

        result.ShouldBe([MakaMekTerrains.LightWoods, MakaMekTerrains.Water, MakaMekTerrains.Bridge]);
        MapBiomeService.CountUnsupportedHexes(map, DesertTerrains).ShouldBe(2);
    }

    [Fact]
    public void GetUnsupportedTerrains_WhenUniversal_ReturnsEmpty()
    {
        var map = CreateMap();
        AddHex(map, 1, 1, 0, new LightWoodsTerrain(), new WaterTerrain(-1));

        MapBiomeService.GetUnsupportedTerrains(map, null).ShouldBeEmpty();
        MapBiomeService.CountUnsupportedHexes(map, null).ShouldBe(0);
    }

    [Fact]
    public void CreateWithBiome_WhenCompatible_PreservesAllTerrainsAndDimensions()
    {
        SetupSupported("makamek.biomes.desert", DesertTerrains);
        var source = CreateMap(5, 4);
        AddHex(source, 1, 1, 2, new ClearTerrain(), new RoughTerrain());
        AddHex(source, 4, 3, 1, new RoughTerrain());

        var result = _sut.CreateWithBiome(source, "makamek.biomes.desert", DesertTerrains);

        result.Biome.ShouldBe("makamek.biomes.desert");
        result.Width.ShouldBe(5);
        result.Height.ShouldBe(4);
        result.GetHexes().Count().ShouldBe(2);
        var hex = result.GetHex(new HexCoordinates(1, 1)).ShouldNotBeNull();
        hex.Level.ShouldBe(2);
        hex.Biome.ShouldBe("makamek.biomes.desert");
        hex.HasTerrain(MakaMekTerrains.Clear).ShouldBeTrue();
        hex.HasTerrain(MakaMekTerrains.Rough).ShouldBeTrue();
    }

    [Fact]
    public void CreateWithBiome_WhenUnsupportedTerrains_ReplacesThemWithClearAndPreservesRest()
    {
        SetupSupported("makamek.biomes.desert", DesertTerrains);
        var source = CreateMap(5, 4);
        AddHex(source, 1, 1, 2, new LightWoodsTerrain(), new RoadTerrain());
        AddHex(source, 2, 2, 1, new RoughTerrain(), new RoadTerrain());
        AddHex(source, 4, 3, 3, new WaterTerrain(-2), new BridgeTerrain(2, 80));
        AddHex(source, 5, 4, 0, new ClearTerrain());

        var result = _sut.CreateWithBiome(source, "makamek.biomes.desert", DesertTerrains);

        result.Biome.ShouldBe("makamek.biomes.desert");
        result.Width.ShouldBe(5);
        result.Height.ShouldBe(4);

        var clearedHex = result.GetHex(new HexCoordinates(1, 1)).ShouldNotBeNull();
        clearedHex.Level.ShouldBe(2);
        clearedHex.Biome.ShouldBe("makamek.biomes.desert");
        clearedHex.HasTerrain(MakaMekTerrains.Clear).ShouldBeTrue();
        clearedHex.HasTerrain(MakaMekTerrains.LightWoods).ShouldBeFalse();
        clearedHex.HasTerrain(MakaMekTerrains.Road).ShouldBeFalse();

        var roughHex = result.GetHex(new HexCoordinates(2, 2)).ShouldNotBeNull();
        roughHex.Level.ShouldBe(1);
        roughHex.HasTerrain(MakaMekTerrains.Rough).ShouldBeTrue();
        roughHex.HasTerrain(MakaMekTerrains.Road).ShouldBeFalse();
        roughHex.HasTerrain(MakaMekTerrains.Clear).ShouldBeFalse();

        var waterHex = result.GetHex(new HexCoordinates(4, 3)).ShouldNotBeNull();
        waterHex.Level.ShouldBe(3);
        waterHex.HasTerrain(MakaMekTerrains.Water).ShouldBeFalse();
        waterHex.HasTerrain(MakaMekTerrains.Bridge).ShouldBeFalse();
        waterHex.HasTerrain(MakaMekTerrains.Clear).ShouldBeTrue();

        var clearHex = result.GetHex(new HexCoordinates(5, 4)).ShouldNotBeNull();
        clearHex.HasTerrain(MakaMekTerrains.Clear).ShouldBeTrue();
        clearHex.Biome.ShouldBe("makamek.biomes.desert");
    }

    [Fact]
    public void CreateWithBiome_WhenUnsupportedTerrains_DoesNotMutateSource()
    {
        SetupSupported("makamek.biomes.desert", DesertTerrains);
        var source = CreateMap(5, 4);
        AddHex(source, 1, 1, 2, new LightWoodsTerrain(), new RoadTerrain());

        _sut.CreateWithBiome(source, "makamek.biomes.desert", DesertTerrains);

        var sourceHex = source.GetHex(new HexCoordinates(1, 1)).ShouldNotBeNull();
        sourceHex.HasTerrain(MakaMekTerrains.LightWoods).ShouldBeTrue();
        sourceHex.HasTerrain(MakaMekTerrains.Road).ShouldBeTrue();
        sourceHex.HasTerrain(MakaMekTerrains.Clear).ShouldBeFalse();
    }

    [Fact]
    public void CreateWithBiome_WhenUniversalTarget_PreservesAllTerrains()
    {
        SetupSupported("makamek.biomes.snow", null);
        var source = CreateMap(5, 4);
        AddHex(source, 1, 1, 2, new LightWoodsTerrain(), new WaterTerrain(-1), new BridgeTerrain(1, 60));

        var result = _sut.CreateWithBiome(source, "makamek.biomes.snow", null);

        result.Biome.ShouldBe("makamek.biomes.snow");
        var hex = result.GetHex(new HexCoordinates(1, 1)).ShouldNotBeNull();
        hex.Biome.ShouldBe("makamek.biomes.snow");
        hex.HasTerrain(MakaMekTerrains.LightWoods).ShouldBeTrue();
        hex.HasTerrain(MakaMekTerrains.Water).ShouldBeTrue();
        hex.HasTerrain(MakaMekTerrains.Bridge).ShouldBeTrue();
    }

    [Fact]
    public void ReplaceUnsupportedTerrains_ReplacesOnlyUnsupportedEntries()
    {
        var map = CreateMap(5, 4);
        var mixedHex = AddHex(map, 1, 1, 2, new LightWoodsTerrain(), new RoughTerrain());
        var waterHex = AddHex(map, 2, 2, 1, new WaterTerrain(-1), new BridgeTerrain(1, 60));
        var clearHex = AddHex(map, 3, 3, 0, new ClearTerrain(), new RoadTerrain());
        var untouchedHex = AddHex(map, 4, 4, 3, new RoughTerrain());

        MapBiomeService.ReplaceUnsupportedTerrains(map, DesertTerrains);

        mixedHex.HasTerrain(MakaMekTerrains.Rough).ShouldBeTrue();
        mixedHex.HasTerrain(MakaMekTerrains.LightWoods).ShouldBeFalse();
        mixedHex.HasTerrain(MakaMekTerrains.Clear).ShouldBeFalse();
        mixedHex.Level.ShouldBe(2);

        waterHex.HasTerrain(MakaMekTerrains.Clear).ShouldBeTrue();
        waterHex.HasTerrain(MakaMekTerrains.Water).ShouldBeFalse();
        waterHex.HasTerrain(MakaMekTerrains.Bridge).ShouldBeFalse();

        clearHex.HasTerrain(MakaMekTerrains.Clear).ShouldBeTrue();
        clearHex.HasTerrain(MakaMekTerrains.Road).ShouldBeFalse();

        untouchedHex.HasTerrain(MakaMekTerrains.Rough).ShouldBeTrue();
    }
}
