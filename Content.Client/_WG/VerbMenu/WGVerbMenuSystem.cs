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
    private static readonly HashSet<string> SmallWords = new() 
    {
        "a", "an", "and", "as", "at", "but", "by", "for", "from", "in", "into", "nor", "of", "on", "onto", "or", "per", "the", "to",
        "via", "with",
    };

    private readonly Dictionary<string, List<WGVerbEntryPrototype>> _byText = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<WGVerbEntryPrototype>> _byPicture = new();
    private readonly Dictionary<string, string> _names = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<(string Before, string After, WGVerbFilledName Name)> _filled = new();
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
        CarryOverCompact();
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (args.WasModified<WGVerbEntryPrototype>() || args.WasModified<WGVerbGroupPrototype>() || args.WasModified<WGVerbTargetPrototype>() ||
            args.WasModified<WGVerbNamesPrototype>())
            _indexed = false;
    }

    /// <summary>The entry of a verb, or null for one the menu has no entry for.</summary>
    public WGVerbEntryPrototype? EntryOf(Verb verb)
    {
        Index();
        var text = verb.Text.Trim();
        List<WGVerbEntryPrototype>? entries;
        if (text.Length == 0)
        {
            if (IconKey(verb.Icon) is not { } icon || !_byPicture.TryGetValue(icon, out entries))
                return null;
        }
        else if (!_byText.TryGetValue(text, out entries))
        {
            return null;
        }

        WGVerbEntryPrototype? any = null;
        foreach (var entry in entries)
        {
            if (entry.VerbType != null && verb.GetType().Name != entry.VerbType)
                continue;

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
        var anyOfType = entry.VerbType != null && entry.Texts.Count == 0 && entry.Literals.Count == 0 && entry.Picture == null;
        return anyOfType ? verb.GetType().Name == entry.VerbType : EntryOf(verb) == entry;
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
    /// class, category and text. One without text has its icon as an extra part, as nothing else tells it apart.
    /// </summary>
    public string KeyOf(Verb verb)
    {
        if (EntryOf(verb) is { } entry)
            return $"e:{entry.ID}";

        var category = WGVerbQuickRows.Escape(verb.Category?.Text ?? string.Empty);
        var text = verb.Text.Trim();
        return text.Length > 0
            ? $"v:{verb.GetType().Name}:{category}:{WGVerbQuickRows.Escape(text)}"
            : $"v:{verb.GetType().Name}:{category}::{WGVerbQuickRows.Escape(IconKey(verb.Icon) ?? string.Empty)}";
    }

    /// <summary>The verb a saved key stands for among the ones on offer, or null if it fits none or several.</summary>
    /// <param name="several">Whether it fits more than one, so that taking one would be a guess.</param>
    public Verb? Find(string key, IEnumerable<Verb> verbs, out bool several)
    {
        several = false;
        TryEntry(key, out var entry);
        Verb? found = null;
        foreach (var verb in verbs)
        {
            if (entry != null ? !Matches(entry, verb) : KeyOf(verb) != key)
                continue;

            if (found != null)
            {
                several = true;
                return null;
            }

            found = verb;
        }

        return found;
    }

    /// <summary>The verb's own picture, as far as a key without an entry has it.</summary>
    public static SpriteSpecifier? PictureOf(string key)
    {
        var parts = key.Split(':');
        if (parts.Length != 5 || parts[4].Length == 0)
            return null;

        var icon = WGVerbQuickRows.Unescape(parts[4]);
        var state = icon.IndexOf('#');
        if (icon[0] != '/')
            return null;

        return state < 0
            ? new SpriteSpecifier.Texture(new ResPath(icon))
            : new SpriteSpecifier.Rsi(new ResPath(icon.Substring(0, state)), icon.Substring(state + 1));
    }

    /// <summary>An icon as text: the path of a texture, or of an RSI with its state.</summary>
    private static string? IconKey(SpriteSpecifier? icon)
    {
        return icon switch
        {
            SpriteSpecifier.Texture texture => texture.TexturePath.ToString(),
            SpriteSpecifier.Rsi rsi => $"{rsi.RsiPath}#{rsi.RsiState}",
            SpriteSpecifier.EntityPrototype entity => $"@{entity.EntityPrototypeId}",
            _ => null,
        };
    }

    /// <summary>The name and icon of a key whose verb isn't on offer.</summary>
    public (string Name, string? Icon) Describe(string key)
    {
        if (TryEntry(key, out var entry))
        {
            if (entry.Name is { } name)
                return (Loc.GetString(name), entry.Icon);
            if (entry.Texts.Count > 0)
                return (NameOf(Loc.GetString(entry.Texts[0])), entry.Icon);
            return (entry.Literals.Count > 0 ? Title(entry.Literals[0]) : entry.ID, entry.Icon);
        }

        var parts = key.Split(':');
        if (parts.Length < 4)
            return (string.Empty, null);

        // Without a text the category has to do.
        var text = parts[3].Length > 0 ? parts[3] : parts[2];
        return (NameOf(WGVerbQuickRows.Unescape(text)), null);
    }

    /// <summary>The name the menu shows for a verb, without markup. One without text goes by its category.</summary>
    public string NameOf(Verb verb, WGVerbEntryPrototype? entry)
    {
        if (entry?.Name is { } name)
            return Loc.GetString(name);

        return NameOf(Plain(verb.Text).Length > 0 ? verb.Text : verb.Category?.Text ?? string.Empty);
    }

    /// <summary>The name the menu shows for the text of a verb or category, without markup.</summary>
    public string NameOf(string text)
    {
        Index();
        text = Plain(text);
        if (_names.TryGetValue(text, out var name))
            return name;

        foreach (var (before, after, filled) in _filled)
        {
            if (text.Length <= before.Length + after.Length || !text.StartsWith(before, StringComparison.Ordinal) ||
                !text.EndsWith(after, StringComparison.Ordinal))
                continue;

            var part = text.Substring(before.Length, text.Length - before.Length - after.Length);
            return Loc.GetString(filled.Name ?? filled.Text, (filled.Part, _names.GetValueOrDefault(part) ?? Title(part)));
        }

        return Title(text);
    }

    /// <summary>
    /// Splits a text around the part that is filled in, to know it again: a verb only comes with the finished text. One that
    /// doesn't show the part exactly once, or has little else, is left out.
    /// </summary>
    private void AddFilled(WGVerbFilledName filled)
    {
        const char mark = '\uFFFC';
        var pieces = Loc.GetString(filled.Text, (filled.Part, mark.ToString())).Split(mark);
        if (pieces.Length == 2 && pieces[0].Length + pieces[1].Length > 3)
            _filled.Add((pieces[0], pieces[1], filled));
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
            if (word.Length > 0 && (i == 0 || i == words.Length - 1 || !SmallWords.Contains(word)))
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
        _byPicture.Clear();
        _names.Clear();
        _filled.Clear();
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

            if (entry.Picture is { } picture)
                _byPicture.GetOrNew(picture).Add(entry);
        }

        foreach (var names in _prototypes.EnumeratePrototypes<WGVerbNamesPrototype>())
        {
            foreach (var (text, name) in names.Names)
            {
                _names[Loc.GetString(text).Trim()] = Loc.GetString(name);
            }

            foreach (var filled in names.Filled)
            {
                AddFilled(filled);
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
