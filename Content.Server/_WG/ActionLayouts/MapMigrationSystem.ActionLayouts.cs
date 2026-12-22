using Robust.Shared.Serialization.Markdown.Value;

namespace Content.Server.Maps;

public sealed partial class MapMigrationSystem
{
    /// <summary>
    /// Old entity prototype ID to new one, from the migration files alone. BeforeEntityReadEvent would add the swaps of
    /// the holiday being celebrated.
    /// </summary>
    public Dictionary<string, string> WGGetRenames()
    {
        var renames = new Dictionary<string, string>();
        if (!WGTryGetMigrations(out var mappings))
            return renames;

        foreach (var mapping in mappings)
        {
            foreach (var (old, node) in mapping)
            {
                if (node is ValueDataNode value && !string.IsNullOrWhiteSpace(value.Value) && value.Value != "null")
                    renames.TryAdd(old, value.Value);
            }
        }

        return renames;
    }
}
