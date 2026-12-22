namespace Content.Shared._WG.ActionLayouts;

/// <summary>
/// How a saved order and the actions on a body fit together. Actions are named by prototype; the first copy of a
/// prototype on the body takes its first place in the order, the second copy its second place, and so on.
/// </summary>
public static class WGActionLayoutRules
{
    /// <summary>The most actions one saved order holds.</summary>
    public const int MaxActions = 128;

    /// <summary>The longest layout key, as wide as its database column.</summary>
    public const int MaxKeyLength = 64;

    /// <summary>The rank of an action the saved order has no place for. It sorts after every place.</summary>
    public const int Unknown = int.MaxValue;

    /// <summary>Each action's place in the saved order, or <see cref="Unknown"/>.</summary>
    /// <param name="body">Prototypes of the body's actions in the default order, null for one without a prototype.</param>
    /// <param name="saved">The saved order.</param>
    public static int[] Ranks(IReadOnlyList<string?> body, IReadOnlyList<string> saved)
    {
        var places = Places(saved);
        var ranks = new int[body.Count];
        for (var i = 0; i < body.Count; i++)
        {
            ranks[i] = body[i] is { } id && places.TryGetValue(id, out var left) && left.TryDequeue(out var place)
                ? place
                : Unknown;
        }

        return ranks;
    }

    /// <summary>
    /// The order to save after the player rearranged the bar. It is the bar's order, plus the saved actions the body
    /// lacks right now, each kept behind the action it followed. Actions the player took off the bar are left out.
    /// </summary>
    /// <param name="saved">The order saved until now.</param>
    /// <param name="bar">Prototypes of the actions on the bar, in order.</param>
    /// <param name="body">Prototypes of all the body's actions, on the bar or not.</param>
    public static List<string> Merge(IReadOnlyList<string> saved, IReadOnlyList<string> bar, IReadOnlyList<string> body)
    {
        var onBody = new Dictionary<string, int>();
        foreach (var id in body)
        {
            onBody[id] = onBody.GetValueOrDefault(id) + 1;
        }

        var first = new List<string>();
        var behind = new List<string>?[bar.Count];
        var places = Places(bar);
        var copies = new Dictionary<string, int>();
        var room = MaxActions - bar.Count;
        var last = -1;
        foreach (var id in saved)
        {
            var copy = copies.GetValueOrDefault(id);
            copies[id] = copy + 1;

            if (places.TryGetValue(id, out var left) && left.TryDequeue(out var place))
            {
                last = place;
                continue;
            }

            // On the body but not on the bar: the player took it off. Otherwise the body lacks this copy.
            if (copy < onBody.GetValueOrDefault(id) || room <= 0)
                continue;

            room--;
            var list = last < 0 ? first : (behind[last] ??= new List<string>());
            list.Add(id);
        }

        var merged = first;
        for (var i = 0; i < bar.Count && merged.Count < MaxActions; i++)
        {
            merged.Add(bar[i]);
            if (behind[i] is { } kept)
                merged.AddRange(kept);
        }

        return merged;
    }

    /// <summary>The indices each ID stands at, in order.</summary>
    private static Dictionary<string, Queue<int>> Places(IReadOnlyList<string> ids)
    {
        var places = new Dictionary<string, Queue<int>>();
        for (var i = 0; i < ids.Count; i++)
        {
            if (!places.TryGetValue(ids[i], out var list))
                places[ids[i]] = list = new Queue<int>();

            list.Enqueue(i);
        }

        return places;
    }
}
