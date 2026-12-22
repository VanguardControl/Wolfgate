using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Content.Shared._WG.ActionLayouts;

namespace Content.Server._WG.ActionLayouts;

/// <summary>One saved action bar order as the database holds it.</summary>
public sealed record WGStoredActionLayout(string Key, string Data);

/// <summary>Turns saved action bar orders into database rows and back.</summary>
public static class WGActionLayoutStore
{
    /// <summary>The most renames followed for one ID, so that renames in a circle end.</summary>
    private const int MaxRenames = 8;

    public static string Serialize(IReadOnlyList<string> actions)
    {
        return JsonSerializer.Serialize(new Document { Order = actions.ToList<string?>() });
    }

    /// <summary>The action IDs in a row's data, or null when it can't be read. Fields it doesn't know are skipped.</summary>
    public static List<string>? Deserialize(string data)
    {
        try
        {
            return JsonSerializer.Deserialize<Document>(data)?.Order?.OfType<string>().ToList();
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// The orders to use from a player's rows. Renamed keys and actions become their current names, actions that no
    /// longer exist are left out, and rows with an unknown key or unreadable data are skipped. The rows stay as they are.
    /// </summary>
    /// <param name="renamedKeys">Old layout key to newer one. The row with the newest name wins.</param>
    /// <param name="renamedActions">Old action prototype ID to newer one.</param>
    /// <param name="unreadable">The keys of rows whose data can't be read.</param>
    public static Dictionary<string, List<string>> Read(
        IReadOnlyCollection<WGStoredActionLayout> rows,
        IReadOnlyDictionary<string, string> renamedKeys,
        IReadOnlyDictionary<string, string> renamedActions,
        Func<string, bool> isKey,
        Func<string, bool> isAction,
        out List<string> unreadable)
    {
        unreadable = new List<string>();
        var layouts = new Dictionary<string, List<string>>();
        foreach (var (row, current) in rows
                     .Select(r => (Row: r, Current: Current(r.Key, renamedKeys, isKey)))
                     .OrderBy(r => r.Current.Renames))
        {
            var key = current.Id;
            if (!isKey(key) || layouts.ContainsKey(key))
                continue;

            if (Deserialize(row.Data) is not { } stored)
            {
                unreadable.Add(row.Key);
                continue;
            }

            var actions = stored
                .Select(id => Current(id, renamedActions, isAction).Id)
                .Where(isAction)
                .Take(WGActionLayoutRules.MaxActions)
                .ToList();

            if (actions.Count > 0)
                layouts[key] = actions;
        }

        return layouts;
    }

    /// <summary>
    /// Follows renames from a stored ID until one that exists, and counts them. An ID that still exists is never renamed.
    /// </summary>
    public static (string Id, int Renames) Current(string id, IReadOnlyDictionary<string, string> renamed, Func<string, bool> exists)
    {
        var renames = 0;
        while (renames < MaxRenames && !exists(id) && renamed.TryGetValue(id, out var next))
        {
            id = next;
            renames++;
        }

        return (id, renames);
    }

    /// <summary>A row's data. An object, so that a later version can add a field without changing the rows there are.</summary>
    private sealed class Document
    {
        [JsonPropertyName("order")]
        public List<string?>? Order { get; set; }
    }
}
