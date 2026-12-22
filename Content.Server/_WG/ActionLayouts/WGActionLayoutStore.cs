using System.Linq;
using System.Text.Json;
using Content.Shared._WG.ActionLayouts;

namespace Content.Server._WG.ActionLayouts;

/// <summary>One saved action bar order as the database holds it.</summary>
public sealed record WGStoredActionLayout(string Key, string Data);

/// <summary>Turns saved action bar orders into database rows and back.</summary>
public static class WGActionLayoutStore
{
    public static string Serialize(IReadOnlyList<string> actions)
    {
        return JsonSerializer.Serialize(actions);
    }

    /// <summary>The action IDs in a row's data, or null when it can't be read.</summary>
    public static List<string>? Deserialize(string data)
    {
        try
        {
            var actions = JsonSerializer.Deserialize<List<string?>>(data);
            return actions?.OfType<string>().ToList();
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
    /// <param name="renamedKeys">Old layout key to current one. A row under the current key wins over an old one.</param>
    /// <param name="renamedActions">Old action prototype ID to current one.</param>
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
        foreach (var row in rows.OrderBy(r => renamedKeys.ContainsKey(r.Key)))
        {
            var key = renamedKeys.GetValueOrDefault(row.Key, row.Key);
            if (!isKey(key) || layouts.ContainsKey(key))
                continue;

            if (Deserialize(row.Data) is not { } stored)
            {
                unreadable.Add(row.Key);
                continue;
            }

            var actions = stored
                .Select(id => renamedActions.GetValueOrDefault(id, id))
                .Where(isAction)
                .Take(WGActionLayoutRules.MaxActions)
                .ToList();

            if (actions.Count > 0)
                layouts[key] = actions;
        }

        return layouts;
    }
}
