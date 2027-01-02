using System.Linq;
using Content.Server._WG.Cathedral.World;
using Content.Server.Administration.Logs;
using Content.Server.DoAfter;
using Content.Server.Kitchen.Components;
using Content.Server.Popups;
using Content.Shared._WG.Cathedral.Sight;
using Content.Shared._WG.Cathedral.World;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Verbs;
using Robust.Server.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Cathedral.Dissenters;

/// <summary>A sign on the ground that nobody sees who sees the world as it is sung.</summary>
[RegisterComponent, Access(typeof(WGCathedralMarkSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class WGCathedralMarkComponent : Component
{
    /// <summary>The visitor who scratched it. The Shard's own chalk theirs.</summary>
    [ViewVariables]
    public EntityUid? By;
}

/// <summary>Marks that visitors scratch for each other. They go when the world has been under once.</summary>
public sealed partial class WGCathedralMarkSystem : EntitySystem
{
    /// <summary>What can be scratched, as the texts are named after them.</summary>
    public static readonly string[] Signs = { "Arrow", "Hand", "Barred", "Danger", "Skull", "Question", "Paw", "Box" };

    /// <summary>Signs that one visitor has at a time, and tiles between two of them.</summary>
    public const int Most = 16;
    private const float Apart = 0.6f;

    private static readonly TimeSpan Scratches = TimeSpan.FromSeconds(5), Scrapes = TimeSpan.FromSeconds(3);
    private static readonly VerbCategory Category = new("wg-cathedral-mark-verb", null);

    [Dependency] private DoAfterSystem _doAfter = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IAdminLogManager _log = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private WGCathedralWorldSystem _world = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SharpComponent, GetVerbsEvent<InteractionVerb>>(OnSharpVerbs);
        SubscribeLocalEvent<SharpComponent, WGScratchMarkDoAfterEvent>(OnScratched);
        SubscribeLocalEvent<WGCathedralMarkComponent, GetVerbsEvent<InteractionVerb>>(OnMarkVerbs);
        SubscribeLocalEvent<WGCathedralMarkComponent, WGScrapeMarkDoAfterEvent>(OnScraped);
        SubscribeLocalEvent<WGCathedralPhaseEvent>(OnPhase);
    }

    private void OnSharpVerbs(Entity<SharpComponent> ent, ref GetVerbsEvent<InteractionVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || !_hands.IsHolding(args.User, ent) || !_world.OnWorld(Transform(args.User).MapUid))
            return;

        var user = args.User;
        for (var i = 0; i < Signs.Length; i++)
        {
            var sign = i;
            args.Verbs.Add(new InteractionVerb
            {
                Category = Category,
                Text = Loc.GetString($"wg-cathedral-mark-{Signs[i].ToLowerInvariant()}"),
                Priority = -i,
                Act = () => _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, Scratches, new WGScratchMarkDoAfterEvent(sign), ent, used: ent)
                {
                    BreakOnMove = true,
                    BreakOnDamage = true,
                    NeedHand = true,
                }),
            });
        }
    }

    private void OnScratched(Entity<SharpComponent> ent, ref WGScratchMarkDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        args.Handled = Scratch(args.User, args.Sign) != null;
    }

    /// <summary>Has somebody leave a sign where they stand, pointing the way they face. Null if there is no room for it.</summary>
    public EntityUid? Scratch(EntityUid user, int sign)
    {
        if (sign < 0 || sign >= Signs.Length || !_world.OnWorld(Transform(user).MapUid))
            return null;

        var at = _transform.GetMoverCoordinates(user);
        if (_lookup.GetEntitiesInRange<WGCathedralMarkComponent>(at, Apart).Count > 0)
        {
            _popup.PopupEntity(Loc.GetString("wg-cathedral-mark-full"), user, user);
            return null;
        }

        var theirs = new List<EntityUid>();
        var marks = EntityQueryEnumerator<WGCathedralMarkComponent>();
        while (marks.MoveNext(out var uid, out var mark))
        {
            if (mark.By == user)
                theirs.Add(uid);
        }

        // The oldest is trodden away first.
        foreach (var old in theirs.OrderBy(mark => mark.Id).Take(theirs.Count - Most + 1))
        {
            QueueDel(old);
        }

        var made = SpawnAttachedTo($"WGCathedralScratched{Signs[sign]}", at);
        Comp<WGCathedralMarkComponent>(made).By = user;
        // Every sign has its head up, away from whoever made it.
        _transform.SetWorldRotation(made, _transform.GetWorldRotation(user) + Math.PI);
        _log.Add(LogType.CrayonDraw, LogImpact.Low, $"{ToPrettyString(user):user} scratched {ToPrettyString(made):sign} on the Monolithian Shard");
        return made;
    }

    private void OnMarkVerbs(Entity<WGCathedralMarkComponent> ent, ref GetVerbsEvent<InteractionVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || args.Hands == null)
            return;

        var user = args.User;
        args.Verbs.Add(new InteractionVerb
        {
            Text = Loc.GetString("wg-cathedral-mark-scrape"),
            Act = () => _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, Scrapes, new WGScrapeMarkDoAfterEvent(), ent, ent)
            {
                BreakOnMove = true,
                BreakOnDamage = true,
                NeedHand = true,
            }),
        });
    }

    private void OnScraped(Entity<WGCathedralMarkComponent> ent, ref WGScrapeMarkDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        args.Handled = true;
        _popup.PopupEntity(Loc.GetString(_world.IsChoir(args.User) ? "wg-cathedral-mark-scraped-choir" : "wg-cathedral-mark-scraped"), args.User, args.User);
        _log.Add(LogType.CrayonDraw, LogImpact.Low, $"{ToPrettyString(args.User):user} scraped away {ToPrettyString(ent):sign} on the Monolithian Shard");
        QueueDel(ent);
    }

    /// <summary>It comes up with none of them on it.</summary>
    private void OnPhase(ref WGCathedralPhaseEvent args)
    {
        if (args.World.Comp.Phase != WGCathedralPhase.Up)
            return;

        var marks = EntityQueryEnumerator<WGCathedralMarkComponent>();
        while (marks.MoveNext(out var uid, out var mark))
        {
            if (mark.By != null)
                QueueDel(uid);
        }
    }
}
