using System.Linq;
using Content.Client.Administration.Managers;
using Content.Shared._WG.VerbMenu;
using Content.Shared.Verbs;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client._WG.VerbMenu;

/// <summary>What a quick button shows: a Font Awesome icon by its name, or a verb's own picture.</summary>
public readonly record struct WGVerbLook(string? Glyph, SpriteSpecifier? Picture);

// The quick rows: which actions stand on them, how each looks, and the window that changes them.
public sealed partial class WGVerbMenuSystem
{
    /// <summary>The most buttons a quick row can have.</summary>
    public const int MaxQuick = 8;

    private const int MaxSeen = 500;

    /// <summary>Icons for actions that have none, or whose icon another button of the row already has.</summary>
    public static readonly string[] SpareIcons =
    {
        "star", "bolt", "flag", "bell", "feather", "anchor", "key", "puzzle-piece",
        "flask", "magnet", "crown", "cloud", "fish", "cat",
    };

    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private IClientAdminManager _admin = default!;

    /// <summary>The actions seen in a menu since the game started that have no entry, with their pictures.</summary>
    private readonly Dictionary<string, SpriteSpecifier?> _seen = new();

    private WGVerbQuickWindow? _window;

    /// <summary>Every kind of target, in the order they are tried.</summary>
    public IEnumerable<WGVerbTargetPrototype> Targets
    {
        get
        {
            Index();
            return _targets.Select(target => target.Target);
        }
    }

    /// <summary>Whether the player is offered staff actions.</summary>
    public bool IsStaff => _admin.IsActive();

    /// <summary>Turns the former compact menu into the two settings that took its place, once.</summary>
    public void CarryOverCompact()
    {
        if (!_config.GetCVar(WGVerbMenuCVars.Compact))
            return;

        _config.SetCVar(WGVerbMenuCVars.Compact, false);
        _config.SetCVar(WGVerbMenuCVars.Header, false);
        _config.SetCVar(WGVerbMenuCVars.QuickButtons, false);
        _config.SaveToFile();
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _window?.Close();
        _window = null;
    }

    /// <summary>Opens the window that changes the quick rows, for a kind of target or else the first.</summary>
    public WGVerbQuickWindow OpenQuickWindow(WGVerbTargetPrototype? target = null)
    {
        if (_window is not { Disposed: false })
            _window = new WGVerbQuickWindow(this, _config);

        if (_window.IsOpen)
            _window.MoveToFront();
        else
            _window.OpenCentered();

        _window.ShowTarget(target ?? _window.Target ?? Targets.First());
        return _window;
    }

    /// <summary>The keys of a quick row, left to right: the player's own, or else the ones it comes with.</summary>
    public List<string> QuickRow(WGVerbTargetPrototype target)
    {
        return WGVerbQuickRows.Read(_config.GetCVar(WGVerbMenuCVars.QuickRows)).TryGetValue(target.ID, out var own)
            ? own.Distinct().Take(MaxQuick).ToList()
            : DefaultRow(target);
    }

    private List<string> DefaultRow(WGVerbTargetPrototype target)
    {
        var entries = IsStaff && target.StaffQuick.Count > 0 ? target.StaffQuick : target.Quick;
        return entries.Take(MaxQuick).Select(id => $"e:{id.Id}").ToList();
    }

    /// <summary>Saves the quick row of a kind of target. With null, or as it came, the player's own is forgotten.</summary>
    public void SetQuickRow(WGVerbTargetPrototype target, List<string>? keys)
    {
        if (keys is { Count: 0 })
            return;

        var rows = WGVerbQuickRows.Read(_config.GetCVar(WGVerbMenuCVars.QuickRows));
        if (keys == null || keys.SequenceEqual(DefaultRow(target)))
            rows.Remove(target.ID);
        else
            rows[target.ID] = keys.Distinct().Take(MaxQuick).ToList();

        SaveQuickRows(rows);
    }

    /// <summary>Puts the quick rows of every kind back as they came.</summary>
    public void ResetQuickRows()
    {
        SaveQuickRows(new Dictionary<string, List<string>>());
    }

    private void SaveQuickRows(Dictionary<string, List<string>> rows)
    {
        _config.SetCVar(WGVerbMenuCVars.QuickRows, WGVerbQuickRows.Write(rows));
        _config.SaveToFile();
    }

    /// <summary>Remembers verbs that have no entry, so the window can offer them and knows their pictures.</summary>
    public void Remember(IEnumerable<Verb> verbs)
    {
        foreach (var verb in verbs)
        {
            if (EntryOf(verb) != null || Plain(verb.Text).Length == 0 && verb.Icon == null)
                continue;

            var key = KeyOf(verb);
            if (_seen.Count < MaxSeen || _seen.ContainsKey(key))
                _seen[key] = verb.Icon;
        }
    }

    /// <summary>The actions a quick button can have, by name: those with an entry and those seen so far.</summary>
    public List<(string Key, string Name)> KnownActions()
    {
        var actions = new List<(string Key, string Name)>();
        foreach (var entry in _prototypes.EnumeratePrototypes<WGVerbEntryPrototype>())
        {
            Add($"e:{entry.ID}");
        }

        foreach (var key in _seen.Keys)
        {
            Add(key);
        }

        actions.Sort((a, b) =>
        {
            var order = string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase);
            return order != 0 ? order : string.CompareOrdinal(a.Key, b.Key);
        });
        return actions;

        void Add(string key)
        {
            var name = Describe(key).Name;
            if (name.Length > 0 && (IsStaff || !GroupOfKey(key).Staff))
                actions.Add((key, name));
        }
    }

    /// <summary>The heading an action stands under, going by its key alone.</summary>
    public WGVerbGroupPrototype GroupOfKey(string key)
    {
        Index();
        string category;
        string? type;
        if (TryEntry(key, out var entry))
        {
            if (entry.Group is { } id && _prototypes.TryIndex(id, out var own))
                return own;

            category = entry.Category is { } name ? Loc.GetString(name) : string.Empty;
            type = entry.VerbType;
        }
        else
        {
            var parts = key.Split(':');
            category = parts.Length > 2 ? WGVerbQuickRows.Unescape(parts[2]) : string.Empty;
            type = parts.Length > 1 ? parts[1] : null;
        }

        if (category.Length > 0)
            return _byCategory.TryGetValue(category, out var byCategory) ? byCategory : Fallback();

        return type != null && _byType.TryGetValue(type, out var byType) ? byType : Fallback();
    }

    /// <summary>How an action looks by itself: its entry's icon, the verb's picture, or the icon of its heading.</summary>
    public WGVerbLook LookOf(string key)
    {
        return OwnLook(key) ?? new WGVerbLook(GroupOfKey(key).Icon, null);
    }

    private WGVerbLook? OwnLook(string key)
    {
        if (TryEntry(key, out var entry))
            return entry.Icon != null ? new WGVerbLook(entry.Icon, null) : null;

        var picture = PictureOf(key) ?? _seen.GetValueOrDefault(key);
        return picture != null ? new WGVerbLook(null, picture) : null;
    }

    /// <summary>
    /// The keys whose looks the buttons of a row take: those of their verbs. A button like Use stands for whichever verb of a class is on
    /// offer, so it looks like that one, such as Open Storage.
    /// </summary>
    public List<string> ShownKeys(IReadOnlyList<(string Key, Verb? Verb)> buttons)
    {
        var shown = new List<string>();
        foreach (var (key, verb) in buttons)
        {
            // Beside the button of that very action it keeps its own look.
            var own = verb == null ? key : KeyOf(verb);
            shown.Add(own != key && buttons.Any(button => button.Key == own) ? key : own);
        }

        return shown;
    }

    /// <summary>How the buttons of one row look. No two look the same.</summary>
    public List<WGVerbLook> LooksOf(IReadOnlyList<string> keys)
    {
        var looks = new WGVerbLook?[keys.Count];
        var used = new HashSet<string>();

        // Those with an icon of their own first, so nobody else takes it.
        for (var i = 0; i < keys.Count; i++)
        {
            if (OwnLook(keys[i]) is { } own && used.Add(own.Glyph ?? IconKey(own.Picture) ?? string.Empty))
                looks[i] = own;
        }

        var result = new List<WGVerbLook>();
        for (var i = 0; i < keys.Count; i++)
        {
            result.Add(looks[i] ?? new WGVerbLook(SpareIcon(keys[i], used), null));
        }

        return result;
    }

    /// <summary>An icon nobody in the row has: the one of the action's heading, or else a spare one that goes by its key.</summary>
    private string SpareIcon(string key, HashSet<string> used)
    {
        var heading = GroupOfKey(key).Icon;
        if (used.Add(heading))
            return heading;

        var start = 0;
        foreach (var letter in key)
        {
            start = (start * 31 + letter) % 65521;
        }

        for (var i = 0; i < SpareIcons.Length; i++)
        {
            var icon = SpareIcons[(start + i) % SpareIcons.Length];
            if (used.Add(icon))
                return icon;
        }

        return heading;
    }
}
