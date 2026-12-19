using System.Linq;
using System.Numerics;
using Content.Client._WG.Guidebook.UI;
using Content.Client.Guidebook.Components;
using Content.Client.UserInterface.Systems.Guidebook;
using Content.Client.UserInterface.Systems.Info;
using Content.Shared._WG.Guidebook;
using Content.Shared.Guidebook;
using Robust.Client.GameObjects;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client._WG.Guidebook.Layout;

/// <summary>
/// Applies <see cref="WGGuideLayoutPrototype"/>s to the guidebook's contents tree, shows the single rules under the
/// core ruleset, and finds each row's icon. Icons that need a page read are found a few rows per frame and kept.
/// </summary>
public sealed class WGGuideLayoutSystem : EntitySystem
{
    [Dependency] private IComponentFactory _factory = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private WGGuidebookPages _pages = default!;

    /// <summary>How many icons are looked up per frame.</summary>
    private const int IconsPerFrame = 12;

    private readonly Dictionary<string, SpriteSpecifier?> _icons = new();
    private readonly Queue<(WGGuidebookTree Tree, GuideEntry Entry)> _pending = new();
    private readonly HashSet<string> _queued = new();
    private Dictionary<string, string>? _helpers;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);
        _pages.Invalidated += OnPagesInvalidated;
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _pages.Invalidated -= OnPagesInvalidated;
    }

    /// <summary>The layouts in the order they are applied.</summary>
    public IEnumerable<WGGuideLayoutPrototype> Layouts()
    {
        return _proto.EnumeratePrototypes<WGGuideLayoutPrototype>().OrderBy(l => l.ID, StringComparer.Ordinal);
    }

    /// <summary>
    /// Applies every layout to a shape. With <paramref name="reshape"/> false only <c>hide</c> applies, for a view a
    /// caller built with its own roots. IDs missing from the shape are skipped.
    /// </summary>
    public void Apply(WGGuideTreeShape shape, bool reshape)
    {
        foreach (var layout in Layouts())
        {
            Apply(shape, layout, reshape);
        }
    }

    /// <summary>Applies one layout to a shape; see <see cref="Apply(WGGuideTreeShape, bool)"/>.</summary>
    public static void Apply(WGGuideTreeShape shape, WGGuideLayoutPrototype layout, bool reshape)
    {
        if (reshape)
        {
            var index = 0;
            foreach (var root in layout.Roots)
            {
                if (shape.Move(new ProtoId<GuideEntryPrototype>(root), null, index))
                    index++;
            }

            foreach (var (parent, children) in layout.Place)
            {
                var parentId = new ProtoId<GuideEntryPrototype>(parent);
                var at = 0;
                foreach (var child in children)
                {
                    if (shape.Move(new ProtoId<GuideEntryPrototype>(child), parentId, at))
                        at++;
                }
            }
        }

        foreach (var hidden in layout.Hide)
        {
            var id = new ProtoId<GuideEntryPrototype>(hidden);
            if (shape.Roots.Count == 1 && shape.Roots[0] == id)
                continue;

            shape.Roots.Remove(id);
            foreach (var children in shape.Children.Values)
            {
                children.Remove(id);
            }
        }
    }

    /// <summary>
    /// Wraps a visibility rule so the single rules listed under the core ruleset get rows too. Anything the inner rule
    /// shows stays shown.
    /// </summary>
    public Func<GuideEntry, bool> WithRules(Func<GuideEntry, bool> inner)
    {
        return entry => inner(entry) || IsCoreRule(entry);
    }

    /// <summary>Whether an entry is a single rule the core ruleset lists as its child.</summary>
    public bool IsCoreRule(GuideEntry entry)
    {
        if (!entry.RuleEntry)
            return false;

        var core = _ui.GetUIController<InfoUIController>().GetCoreRuleEntry();
        return core.Children.Contains(new ProtoId<GuideEntryPrototype>(entry.Id));
    }

    /// <summary>
    /// The icon for a row in a tree: the entry's own, a layout's, or one found before. Otherwise the row is queued, its
    /// icon looked up over the next frames and added to the row, and null returned for now.
    /// </summary>
    public SpriteSpecifier? IconFor(WGGuidebookTree tree, GuideEntry entry)
    {
        if (_icons.TryGetValue(entry.Id, out var known))
            return known;

        if (ExplicitIcon(entry.Id, entry) is { } icon)
        {
            _icons[entry.Id] = icon;
            return icon;
        }

        if (_queued.Add(entry.Id))
            _pending.Enqueue((tree, entry));

        return null;
    }

    /// <summary>
    /// Works out an entry's icon now: its own or a layout's, then the first entity its page shows, then an entity whose
    /// guidebook help opens it, then the nearest ancestor in the tree with an icon of its own. Kept once found.
    /// </summary>
    public SpriteSpecifier? Resolve(WGGuidebookTree? tree, GuideEntry entry)
    {
        if (_icons.TryGetValue(entry.Id, out var known))
            return known;

        var icon = ExplicitIcon(entry.Id, entry) ?? EmbedIcon(entry) ?? HelperIcon(entry.Id) ?? AncestorIcon(tree, entry.Id);
        _icons[entry.Id] = icon;
        return icon;
    }

    /// <summary>Forgets every icon found, so the next build looks them up again.</summary>
    public void ClearIcons()
    {
        _icons.Clear();
        _pending.Clear();
        _queued.Clear();
        _helpers = null;
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        for (var i = 0; i < IconsPerFrame && _pending.TryDequeue(out var next); i++)
        {
            _queued.Remove(next.Entry.Id);
            if (Resolve(next.Tree, next.Entry) is not { } icon)
                continue;

            if (next.Tree.TryGetItem(next.Entry.Id, out var item) && !item.Disposed && ReferenceEquals(item.Metadata, next.Entry))
                AddIcon(item.Label, icon);
        }
    }

    private SpriteSpecifier? ExplicitIcon(string id, GuideEntry? entry)
    {
        if (entry?.Icon is { } own)
            return own;

        foreach (var layout in Layouts())
        {
            if (layout.Icons.TryGetValue(id, out var icon))
                return icon;
        }

        return null;
    }

    private SpriteSpecifier? EmbedIcon(GuideEntry entry)
    {
        foreach (var embed in _pages.Get(entry).EmbeddedEntities)
        {
            if (_proto.HasIndex<EntityPrototype>(embed))
                return new SpriteSpecifier.EntityPrototype(embed);
        }

        return null;
    }

    private SpriteSpecifier? HelperIcon(string id)
    {
        _helpers ??= BuildHelpers();
        return _helpers.TryGetValue(id, out var entity) ? new SpriteSpecifier.EntityPrototype(entity) : null;
    }

    private SpriteSpecifier? AncestorIcon(WGGuidebookTree? tree, string id)
    {
        if (tree == null)
            return null;

        var seen = new HashSet<string> { id };
        var current = new ProtoId<GuideEntryPrototype>(id);
        while (tree.TryGetParent(current, out var parent) && seen.Add(parent.Id))
        {
            _proto.TryIndex(parent, out var parentEntry);
            if (ExplicitIcon(parent.Id, parentEntry) is { } icon)
                return icon;

            current = parent;
        }

        return null;
    }

    /// <summary>Entry ID to the entity prototype whose guidebook help opens it: first-listed help wins, then lowest ID.</summary>
    private Dictionary<string, string> BuildHelpers()
    {
        var best = new Dictionary<string, (bool First, string Entity)>();
        foreach (var proto in _proto.EnumeratePrototypes<EntityPrototype>())
        {
            if (proto.Abstract || !proto.TryComp<GuideHelpComponent>(out var help, _factory))
                continue;

            for (var i = 0; i < help.Guides.Count; i++)
            {
                var guide = help.Guides[i].Id;
                var first = i == 0;
                if (best.TryGetValue(guide, out var held) &&
                    (held.First && !first || held.First == first && string.CompareOrdinal(held.Entity, proto.ID) <= 0))
                {
                    continue;
                }

                best[guide] = (first, proto.ID);
            }
        }

        return best.ToDictionary(p => p.Key, p => p.Value.Entity);
    }

    private void AddIcon(Label label, SpriteSpecifier icon)
    {
        if (label.Parent is not { } row)
            return;

        var rect = new TextureRect
        {
            Texture = _sprite.Frame0(icon),
            Stretch = TextureRect.StretchMode.KeepAspectCentered,
            SetSize = new Vector2(16, 16),
            VerticalAlignment = Control.VAlignment.Center,
            Margin = new Thickness(0, 0, 3, 0),
        };
        row.AddChild(rect);
        rect.SetPositionInParent(label.GetPositionInParent());
    }

    private void OnPagesInvalidated(ProtoId<GuideEntryPrototype>? id)
    {
        if (id is { } one)
            _icons.Remove(one.Id);
        else
            ClearIcons();
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        var layout = args.WasModified<WGGuideLayoutPrototype>();
        if (layout || args.WasModified<GuideEntryPrototype>() || args.WasModified<EntityPrototype>())
            ClearIcons();

        if (layout && _ui.GetUIController<GuidebookUIController>().WGWindow is { } window && window.Entries.Count > 0)
            window.RebuildTree();
    }
}
