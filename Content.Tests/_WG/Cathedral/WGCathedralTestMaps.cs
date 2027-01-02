#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Content.Server._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Land;
using NUnit.Framework;
using Robust.Shared.Maths;
using YamlDotNet.RepresentationModel;

namespace Content.Tests._WG.Cathedral;

/// <summary>The Shard's real buildings as the plan sees them, read from the prototypes without a server.</summary>
internal static class WGCathedralTestMaps
{
    private const string World = "Prototypes/_WG/Cathedral/World";

    public static readonly WGCathedralMaps Maps = Read();

    private static WGCathedralMaps Read()
    {
        var dir = TestContext.CurrentContext.TestDirectory;
        while (dir != null && !Directory.Exists(Path.Combine(dir, "Resources")))
        {
            dir = Path.GetDirectoryName(dir);
        }

        Assert.That(dir, Is.Not.Null, "No Resources folder above the tests.");
        var all = Nodes(Path.Combine(dir!, "Resources", World, "buildings.yml")).ToDictionary(node => Text(node, "id")!, Building);
        var surface = Nodes(Path.Combine(dir!, "Resources", World, "world.yml")).First(node => Text(node, "id") == "WGSurfaceCathedral");
        var land = ((YamlSequenceNode) surface["groundComponents"]).Cast<YamlMappingNode>().First(node => Text(node, "type") == "WGCathedralLand");
        return new WGCathedralMaps
        {
            Church = all[Text(land, "church")!],
            Chapels = Map(land, "chapels").ToDictionary(pair => Enum.Parse<WGCathedralChapelKind>(pair.Key), pair => all[((YamlScalarNode) pair.Value).Value!]),
            Places = Map(land, "places").ToDictionary(pair => Enum.Parse<WGCathedralSiteKind>(pair.Key),
                pair => ((YamlSequenceNode) pair.Value).Select(id => all[((YamlScalarNode) id).Value!]).ToArray()),
            Under = all,
        };
    }

    private static List<YamlMappingNode> Nodes(string path)
    {
        using var reader = new StreamReader(path);
        var yaml = new YamlStream();
        yaml.Load(reader);
        return ((YamlSequenceNode) yaml.Documents[0].RootNode).Cast<YamlMappingNode>().ToList();
    }

    private static WGCathedralBuildingPrototype Building(YamlMappingNode node)
    {
        var building = new WGCathedralBuildingPrototype
        {
            Size = Tile(Text(node, "size")!),
            Turns = Text(node, "turns") != "false",
            Walks = List(node, "walks").Select(Numbers).Select(n => new Box2i(n[0], n[1], n[2], n[3])).ToList(),
            Homes = List(node, "homes").Select(Tile).ToList(),
        };

        if (Text(node, "stair") is { } stair)
            building.Stair = Tile(stair);
        if (Text(node, "stairOut") is { } way)
            building.StairOut = Tile(way);
        if (Text(node, "under") is { } under)
            building.Under = under;
        return building;
    }

    private static string? Text(YamlMappingNode node, string key)
    {
        return node.Children.TryGetValue(new YamlScalarNode(key), out var value) ? ((YamlScalarNode) value).Value : null;
    }

    private static IEnumerable<string> List(YamlMappingNode node, string key)
    {
        return node.Children.TryGetValue(new YamlScalarNode(key), out var value)
            ? ((YamlSequenceNode) value).Select(item => ((YamlScalarNode) item).Value!)
            : Enumerable.Empty<string>();
    }

    private static IEnumerable<KeyValuePair<string, YamlNode>> Map(YamlMappingNode node, string key)
    {
        return ((YamlMappingNode) node[key]).Children.Select(pair => new KeyValuePair<string, YamlNode>(((YamlScalarNode) pair.Key).Value!, pair.Value));
    }

    private static int[] Numbers(string text) => text.Split(',').Select(int.Parse).ToArray();

    private static Vector2i Tile(string text)
    {
        var numbers = Numbers(text);
        return new Vector2i(numbers[0], numbers[1]);
    }
}
