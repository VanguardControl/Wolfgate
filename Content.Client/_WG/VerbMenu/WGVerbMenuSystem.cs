using System.Linq;
using Content.Shared._WG.VerbMenu;
using Content.Shared.Verbs;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client._WG.VerbMenu;

/// <summary>
/// Knows which entry, heading and name of the right-click menu belong to a verb. It only reads verbs: the server finds a
/// pressed verb by its text, category, priority and icon.
/// </summary>
public sealed partial class WGVerbMenuSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IComponentFactory _factory = default!;

    /// <summary>Words that stay small inside a name.</summary>
    private static readonly HashSet<string> SmallWords = new() { "a", "an", "and", "as", "at", "by", "for", "in", "of", "on", "or", "the", "to", "with" };

    private readonly Dictionary<string, List<WGVerbEntryPrototype>> _byText = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, WGVerbGroupPrototype> _byType = new();
    private readonly Dictionary<string, WGVerbGroupPrototype> _byCategory = new();
    private readonly List<WGVerbGroupPrototype> _groups = new();
    private readonly List<(WGVerbTargetPrototype Target, List<Type> Components)> _targets = new();
    private bool _indexed;

    /// <summary>Every heading, top to bottom.</summary>
    public IReadOnlyList<WGVerbGroupPrototype> Groups
    {
        get
        {
            Index();
            return _groups;
        }
    }

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (args.WasModified<WGVerbEntryPrototype>() || args.WasModified<WGVerbGroupPrototype>() || args.WasModified<WGVerbTargetPrototype>())
            _indexed = false;
    }

    /// <summary>The entry of a verb, or null for one the menu has no entry for.</summary>
    public WGVerbEntryPrototype? EntryOf(Verb verb)
    {
        Index();
        if (!_byText.TryGetValue(verb.Text.Trim(), out var entries))
            return null;

        WGVerbEntryPrototype? any = null;
        foreach (var entry in entries)
        {
            if (entry.Category is not { } category)
                any ??= entry;
            else if (verb.Category?.Text == Loc.GetString(category))
                return entry;
        }

        return any;
    }

    /// <summary>Whether a verb is the one an entry stands for, also for an entry that takes a class of verbs.</summary>
    public bool Matches(WGVerbEntryPrototype entry, Verb verb)
    {
        return entry.Type != null ? verb.GetType().Name == entry.Type : EntryOf(verb) == entry;
    }

    /// <summary>The heading a verb without a category stands under.</summary>
    public WGVerbGroupPrototype GroupOf(Verb verb, WGVerbEntryPrototype? entry)
    {
        Index();
        if (entry?.Group is { } group && _prototypes.TryIndex(group, out var own))
            return own;

        return _byType.TryGetValue(verb.GetType().Name, out var byType) ? byType : Fallback();
    }

    /// <summary>The heading the submenu of a category stands under.</summary>
    public WGVerbGroupPrototype GroupOf(VerbCategory category)
    {
        Index();
        return _byCategory.TryGetValue(category.Text, out var group) ? group : Fallback();
    }

    /// <summary>The kind of thing an entity is for the menu.</summary>
    public WGVerbTargetPrototype TargetOf(EntityUid? uid)
    {
        Index();
        foreach (var (target, components) in _targets)
        {
            if (components.Count == 0)
                return target;

            if (uid is not { } entity || !Exists(entity))
                continue;

            foreach (var component in components)
            {
                if (HasComp(entity, component))
                    return target;
            }
        }

        return _targets[^1].Target;
    }

    /// <summary>
    /// What a quick button is saved as: <c>e:</c> and the entry's ID, or for a verb without an entry <c>v:</c> with its
    /// class, category and text.
    /// </summary>
    public string KeyOf(Verb verb)
    {
        if (EntryOf(verb) is { } entry)
            return $"e:{entry.ID}";

        var category = WGVerbQuickRows.Escape(verb.Category?.Text ?? string.Empty);
        return $"v:{verb.GetType().Name}:{category}:{WGVerbQuickRows.Escape(verb.Text.Trim())}";
    }

    /// <summary>The verb a saved key stands for among the ones on offer.</summary>
    public Verb? Find(string key, IEnumerable<Verb> verbs)
    {
        if (TryEntry(key, out var entry))
            return verbs.FirstOrDefault(verb => Matches(entry, verb));

        return verbs.FirstOrDefault(verb => KeyOf(verb) == key);
    }

    /// <summary>The name and icon of a key whose verb isn't on offer.</summary>
    public (string Name, string? Icon) Describe(string key)
    {
        if (TryEntry(key, out var entry))
        {
            if (entry.Name is { } name)
                return (Loc.GetString(name), entry.Icon);
            if (entry.Texts.Count > 0)
                return (Title(Loc.GetString(entry.Texts[0])), entry.Icon);
            return (entry.Literals.Count > 0 ? Title(entry.Literals[0]) : entry.ID, entry.Icon);
        }

        var parts = key.Split(':');
        return (parts.Length == 4 ? Title(Plain(WGVerbQuickRows.Unescape(parts[3]))) : string.Empty, null);
    }

    /// <summary>The name the menu shows for a verb, without markup.</summary>
    public string NameOf(Verb verb, WGVerbEntryPrototype? entry)
    {
        return entry?.Name is { } name ? Loc.GetString(name) : Title(Plain(verb.Text));
    }

    /// <summary>Whether the menu asks before it runs a verb.</summary>
    public bool Asks(Verb verb)
    {
        return verb.ConfirmationPopup || (EntryOf(verb)?.Confirm ?? verb.Category?.Text == VerbCategory.Smite.Text);
    }

    /// <summary>A verb's text without its markup.</summary>
    public static string Plain(string text)
    {
        return (text.Contains('[') ? FormattedMessage.RemoveMarkupPermissive(text) : text).Trim();
    }

    /// <summary>Capitalizes a name that is written in small letters throughout, as the smites are.</summary>
    public static string Title(string text)
    {
        if (text.Length == 0 || text.Any(char.IsUpper))
            return text;

        var words = text.Split(' ');
        for (var i = 0; i < words.Length; i++)
        {
            var word = words[i];
            if (word.Length > 0 && (i == 0 || !SmallWords.Contains(word)))
                words[i] = word.Substring(0, 1).ToUpperInvariant() + word.Substring(1);
        }

        return string.Join(" ", words);
    }

    private bool TryEntry(string key, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out WGVerbEntryPrototype? entry)
    {
        entry = null;
        return key.StartsWith("e:") && _prototypes.TryIndex(key.Substring(2), out entry);
    }

    private WGVerbGroupPrototype Fallback()
    {
        return _byType[nameof(Verb)];
    }

    private void Index()
    {
        if (_indexed)
            return;

        _indexed = true;
        _byText.Clear();
        _byType.Clear();
        _byCategory.Clear();
        _groups.Clear();
        _targets.Clear();

        foreach (var entry in _prototypes.EnumeratePrototypes<WGVerbEntryPrototype>())
        {
            foreach (var text in entry.Texts)
            {
                AddText(Loc.GetString(text), entry);
            }

            foreach (var text in entry.Literals)
            {
                AddText(text, entry);
            }
        }

        _groups.AddRange(_prototypes.EnumeratePrototypes<WGVerbGroupPrototype>()
            .OrderBy(group => group.Staff)
            .ThenBy(group => group.Order)
            .ThenBy(group => group.ID, StringComparer.Ordinal));
        foreach (var group in _groups)
        {
            foreach (var type in group.Types)
            {
                _byType.TryAdd(type, group);
            }

            foreach (var category in group.Categories)
            {
                _byCategory.TryAdd(Loc.GetString(category), group);
            }
        }

        // The kind without components takes what is left, so it goes last whatever its order says.
        foreach (var target in _prototypes.EnumeratePrototypes<WGVerbTargetPrototype>()
                     .OrderBy(target => target.Components.Count == 0)
                     .ThenBy(target => target.Order)
                     .ThenBy(target => target.ID, StringComparer.Ordinal))
        {
            var components = new List<Type>();
            foreach (var name in target.Components)
            {
                if (_factory.TryGetRegistration(name, out var registration))
                    components.Add(registration.Type);
            }

            // A kind whose components the client knows none of would otherwise take everything.
            if (components.Count > 0 || target.Components.Count == 0)
                _targets.Add((target, components));
        }
    }

    private void AddText(string text, WGVerbEntryPrototype entry)
    {
        var key = text.Trim();
        if (!_byText.TryGetValue(key, out var entries))
            _byText[key] = entries = new List<WGVerbEntryPrototype>();
        entries.Add(entry);
    }
}
