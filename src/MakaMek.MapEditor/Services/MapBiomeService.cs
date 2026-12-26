using Sanet.MakaMek.Assets.Services;
using Sanet.MakaMek.Map.Data;
using Sanet.MakaMek.Map.Factories;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.Terrains;
using Sanet.MakaMek.Presentation.ViewModels.Maps;

namespace Sanet.MakaMek.MapEditor.Services;

/// <summary>
/// Editor-facing biome operations: catalogue loading, terrain support lookup and map copies that
/// explicitly replace terrains a target biome cannot represent with Clear.
/// </summary>
public sealed class MapBiomeService(
    ITerrainAssetService terrainAssetService,
    IBattleMapFactory mapFactory)
{
    private static readonly IReadOnlySet<MakaMekTerrains> GroundTerrains = new HashSet<MakaMekTerrains>
    {
        MakaMekTerrains.Clear,
        MakaMekTerrains.LightWoods,
        MakaMekTerrains.HeavyWoods,
        MakaMekTerrains.Rough,
        MakaMekTerrains.Pavement,
        MakaMekTerrains.Rubble
    };

    /// <summary>
    /// Loads the available biomes and display names through the terrain asset service.
    /// </summary>
    public async Task<IReadOnlyList<BiomeOption>> LoadBiomesAsync()
    {
        var ids = await terrainAssetService.GetLoadedBiomes();
        if (ids == null) return [];

        var options = new List<BiomeOption>();
        foreach (var id in ids.Distinct(StringComparer.Ordinal))
        {
            if (string.IsNullOrWhiteSpace(id)) continue;

            var manifest = await terrainAssetService.GetBiomeManifest(id);
            var name = string.IsNullOrWhiteSpace(manifest?.Name) ? id : manifest.Name;
            options.Add(new BiomeOption(id, name, supportedTerrains: manifest?.SupportedTerrains));
        }

        return options;
    }

    /// <summary>
    /// Returns the terrain set a biome declares, or <c>null</c> for universal or unknown/unloaded biomes.
    /// </summary>
    public IReadOnlySet<MakaMekTerrains>? GetSupportedTerrains(string biomeId)
    {
        if (string.IsNullOrWhiteSpace(biomeId)) return null;
        return terrainAssetService.TryGetSupportedTerrains(biomeId, out var supportedTerrains)
            ? supportedTerrains
            : null;
    }

    public IReadOnlyList<MakaMekTerrains> GetUnsupportedTerrains(
        IBattleMap map,
        IReadOnlySet<MakaMekTerrains>? supportedTerrains)
    {
        if (supportedTerrains == null) return [];

        var unsupported = new SortedSet<MakaMekTerrains>();
        foreach (var hex in map.GetHexes())
        {
            foreach (var terrain in hex.GetTerrains())
            {
                if (!supportedTerrains.Contains(terrain.Id))
                    unsupported.Add(terrain.Id);
            }
        }

        return [.. unsupported];
    }

    public int CountUnsupportedHexes(IBattleMap map, IReadOnlySet<MakaMekTerrains>? supportedTerrains)
    {
        if (supportedTerrains == null) return 0;
        return map.GetHexes().Count(hex => hex.GetTerrains().Any(t => !supportedTerrains.Contains(t.Id)));
    }

    /// <summary>
    /// Creates a map copy with <paramref name="biome"/>. When <paramref name="supportedTerrains"/> is
    /// present, unsupported terrain entries are replaced with Clear on affected hexes before the copy
    /// is created, preserving dimensions, sparse coordinates, levels and supported terrain.
    /// </summary>
    public IBattleMap CreateWithBiome(
        IBattleMap source,
        string biome,
        IReadOnlySet<MakaMekTerrains>? supportedTerrains)
    {
        if (supportedTerrains == null || source.SupportsTerrains(supportedTerrains))
            return mapFactory.CreateWithBiome(source, biome);

        var compatibleSource = CreateCompatibleCopy(source, supportedTerrains);
        return mapFactory.CreateWithBiome(compatibleSource, biome);
    }

    /// <summary>
    /// Mutates a map in place so every terrain is supported by <paramref name="supportedTerrains"/>.
    /// Used when the shared map config screen must preview a restricted biome.
    /// </summary>
    public void ReplaceUnsupportedTerrains(IBattleMap map, IReadOnlySet<MakaMekTerrains>? supportedTerrains)
    {
        if (supportedTerrains == null) return;

        foreach (var hex in map.GetHexes())
        {
            var terrains = hex.GetTerrains().ToList();
            if (terrains.All(t => supportedTerrains.Contains(t.Id))) continue;

            var replacement = terrains
                .Where(t => supportedTerrains.Contains(t.Id))
                .Select(CloneTerrain)
                .ToList();
            if (!replacement.Any(t => GroundTerrains.Contains(t.Id)))
                replacement.Add(new ClearTerrain());

            hex.ReplaceTerrains(replacement);
        }
    }

    private IBattleMap CreateCompatibleCopy(IBattleMap source, IReadOnlySet<MakaMekTerrains> supportedTerrains)
    {
        var copy = mapFactory.CreateEmpty(source.Width, source.Height, source.Biome);
        if (copy is BattleMap battleMap)
        {
            foreach (var hex in source.GetHexes())
                battleMap.AddHex(CreateCompatibleHex(hex, supportedTerrains));
            return copy;
        }

        // Fallback for non-BattleMap factories: rebuild the data through the factory.
        var data = source.ToData();
        var hexData = data.HexData
            .Select(hexData => ReplaceUnsupportedTerrainData(hexData, supportedTerrains))
            .ToList();
        return mapFactory.CreateFromData(new BattleMapData
        {
            Biome = source.Biome,
            HexData = hexData
        });
    }

    private static Hex CreateCompatibleHex(Hex hex, IReadOnlySet<MakaMekTerrains> supportedTerrains)
    {
        var copyHex = new Hex(hex.Coordinates, hex.Level);
        var terrains = hex.GetTerrains().ToList();
        var affected = terrains.Any(t => !supportedTerrains.Contains(t.Id));
        var replacement = affected
            ? terrains.Where(t => supportedTerrains.Contains(t.Id)).Select(CloneTerrain).ToList()
            : terrains.Select(CloneTerrain).ToList();
        if (affected && !replacement.Any(t => GroundTerrains.Contains(t.Id)))
            replacement.Add(new ClearTerrain());

        foreach (var terrain in replacement)
            copyHex.AddTerrain(terrain);

        return copyHex;
    }

    private static HexData ReplaceUnsupportedTerrainData(
        HexData hexData,
        IReadOnlySet<MakaMekTerrains> supportedTerrains)
    {
        var terrains = hexData.Terrains.ToList();
        var affected = terrains.Any(t => !supportedTerrains.Contains(t.Type));
        var replacement = affected
            ? terrains.Where(t => supportedTerrains.Contains(t.Type)).ToList()
            : terrains;
        if (affected && !replacement.Any(t => GroundTerrains.Contains(t.Type)))
        {
            replacement.Add(new TerrainData
            {
                Type = MakaMekTerrains.Clear
            });
        }

        return hexData with { Terrains = [.. replacement] };
    }

    private static Terrain CloneTerrain(Terrain terrain) => Terrain.FromData(terrain.ToData());
}
