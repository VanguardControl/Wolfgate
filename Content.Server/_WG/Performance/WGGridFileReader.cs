using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Robust.Shared.ContentPack;
using Robust.Shared.EntitySerialization;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Serialization.Markdown;
using Robust.Shared.Serialization.Markdown.Mapping;
using Robust.Shared.Serialization.Markdown.Sequence;
using Robust.Shared.Serialization.Markdown.Value;
using Robust.Shared.Utility;

namespace Content.Server._WG.Performance;

/// <summary>
/// Reads and parses a grid file on the thread pool, then loads it on the main thread, so a tick pays for the entities
/// and not the YAML. <c>MapLoaderSystem.TryLoadGrid</c> does both on the main thread at once.
/// </summary>
public static class WGGridFileReader
{
    /// <summary>Reads and parses a map file off the main thread; null if it is missing or isn't one document.</summary>
    public static Task<MappingDataNode?> ReadAsync(IResourceManager resources, ResPath path)
    {
        var rooted = path.ToRootedPath();
        return Task.Run(() => Read(resources, rooted));
    }

    /// <summary>
    /// Reads and parses a map file of one grid off the main thread, as two files: the map with nothing on it, and the
    /// grid. Null if it is missing or holds anything else; see <see cref="SplitMap"/>.
    /// </summary>
    public static Task<(MappingDataNode Map, MappingDataNode Grid)?> ReadMapAsync(IResourceManager resources, ResPath path)
    {
        var rooted = path.ToRootedPath();
        return Task.Run(() => Read(resources, rooted) is { } data ? SplitMap(data) : null);
    }

    /// <summary>The grid of a map file being read by <see cref="ReadMapAsync"/>.</summary>
    public static async Task<MappingDataNode?> GridOf(Task<(MappingDataNode Map, MappingDataNode Grid)?> reading)
    {
        return (await reading.ConfigureAwait(false))?.Grid;
    }

    private static MappingDataNode? Read(IResourceManager resources, ResPath rooted)
    {
        TextReader reader;
        if (resources.UserData.Exists(rooted))
            reader = resources.UserData.OpenText(rooted);
        else if (resources.TryContentFileRead(rooted, out var stream))
            reader = new StreamReader(stream);
        else
            return null;

        using (reader)
        {
            var documents = DataNodeParser.ParseYamlStream(reader).ToArray();
            return documents.Length == 1 ? (MappingDataNode?) documents[0].Root : null;
        }
    }

    /// <summary>
    /// Splits a map file into the map with nothing on it and its one grid as a grid file, which can be loaded a little a
    /// tick. Null, with the data unchanged, unless the grid is all there is on the map. The data is used up otherwise.
    /// </summary>
    public static (MappingDataNode Map, MappingDataNode Grid)? SplitMap(MappingDataNode data)
    {
        if (!data.TryGet<MappingDataNode>("meta", out var meta)
            || !meta.TryGet<ValueDataNode>("category", out var category) || category.Value != nameof(FileCategory.Map)
            || SingleId(data, "maps") is not { } mapId || SingleId(data, "grids") is not { } gridId || mapId == gridId
            || !IsEmptyList(data, "orphans") || !IsEmptyList(data, "nullspace")
            || !data.TryGet<SequenceDataNode>("entities", out var groups))
        {
            return null;
        }

        (MappingDataNode Group, SequenceDataNode Entities, MappingDataNode Entity)? map = null;
        MappingDataNode? gridTransform = null;
        foreach (var groupNode in groups)
        {
            if (groupNode is not MappingDataNode group || !group.TryGet<SequenceDataNode>("entities", out var entities))
                return null;

            foreach (var node in entities)
            {
                if (node is not MappingDataNode entity || !entity.TryGet<ValueDataNode>("uid", out var uid))
                    return null;

                if (uid.Value == mapId)
                    map = (group, entities, entity);

                if (TransformOf(entity) is not { } transform || !transform.TryGet<ValueDataNode>("parent", out var parent)
                    || parent.Value != mapId)
                    continue;

                // Something else loose on the map would be lost with it.
                if (uid.Value != gridId)
                    return null;

                gridTransform = transform;
            }
        }

        if (map is not { } found || gridTransform == null)
            return null;

        found.Entities.Remove(found.Entity);
        gridTransform["parent"] = new ValueDataNode("invalid");

        var mapGroup = new MappingDataNode();
        foreach (var (key, value) in found.Group)
        {
            mapGroup.Add(key, key == "entities" ? new SequenceDataNode(new List<DataNode> { found.Entity }) : value.Copy());
        }

        var mapData = new MappingDataNode();
        foreach (var (key, value) in data)
        {
            mapData.Add(key, key switch
            {
                "grids" => new SequenceDataNode(),
                "entities" => new SequenceDataNode(new List<DataNode> { mapGroup }),
                _ => value.Copy(),
            });
        }

        meta["category"] = new ValueDataNode(nameof(FileCategory.Grid));
        data["maps"] = new SequenceDataNode();
        data["orphans"] = new SequenceDataNode(new List<DataNode> { new ValueDataNode(gridId) });
        return (mapData, data);
    }

    private static string? SingleId(MappingDataNode data, string key)
    {
        return data.TryGet<SequenceDataNode>(key, out var list) && list.Count == 1 && list[0] is ValueDataNode id ? id.Value : null;
    }

    private static bool IsEmptyList(MappingDataNode data, string key)
    {
        return data.TryGet<SequenceDataNode>(key, out var list) && list.Count == 0;
    }

    private static MappingDataNode? TransformOf(MappingDataNode entity)
    {
        if (!entity.TryGet<SequenceDataNode>("components", out var components))
            return null;

        foreach (var node in components)
        {
            if (node is MappingDataNode component && component.TryGet<ValueDataNode>("type", out var type) && type.Value == "Transform")
                return component;
        }

        return null;
    }

    /// <summary>Reads and parses saved YAML text off the main thread; null if it isn't one document.</summary>
    public static Task<MappingDataNode?> ParseAsync(Func<TextReader> open)
    {
        return Task.Run(() =>
        {
            using var reader = open();
            var documents = DataNodeParser.ParseYamlStream(reader).ToArray();
            return documents.Length == 1 ? (MappingDataNode?) documents[0].Root : null;
        });
    }

    /// <summary>Loads a parsed single-grid file onto a map, as <c>TryLoadGrid</c> loads the file itself.</summary>
    public static bool TryLoad(MapLoaderSystem loader, MappingDataNode data, ResPath path, MapId map,
        [NotNullWhen(true)] out Entity<MapGridComponent>? grid, System.Numerics.Vector2 offset = default)
    {
        return TryLoad(loader, data, path.ToString(), map, out grid, offset);
    }

    /// <summary>Loads parsed single-grid data onto a map; <paramref name="source"/> names it in errors.</summary>
    public static bool TryLoad(MapLoaderSystem loader, MappingDataNode data, string source, MapId map,
        [NotNullWhen(true)] out Entity<MapGridComponent>? grid, System.Numerics.Vector2 offset = default)
    {
        return TryLoad(loader, data, source, map, out grid, out _, offset);
    }

    /// <summary>Loads parsed single-grid data onto a map and says how many entities it made.</summary>
    public static bool TryLoad(MapLoaderSystem loader, MappingDataNode data, string source, MapId map,
        [NotNullWhen(true)] out Entity<MapGridComponent>? grid, out int entities, System.Numerics.Vector2 offset = default,
        Angle rotation = default)
    {
        grid = null;
        entities = 0;
        var options = new MapLoadOptions { MergeMap = map, Offset = offset, Rotation = rotation, ExpectedCategory = FileCategory.Grid };
        if (!loader.TryLoadGeneric(data, source, out var result, options))
            return false;

        if (result.Grids.Count != 1)
        {
            loader.Delete(result);
            return false;
        }

        grid = result.Grids.Single();
        entities = result.Entities.Count;
        return true;
    }
}
