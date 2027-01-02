using Content.Server._WG.Cathedral.Nave;
using Content.Server._WG.Cathedral.World;
using Content.Server.Popups;
using Content.Shared._WG.Cathedral.Choir;
using Content.Shared._WG.Cathedral.World;
using Content.Shared.DoAfter;
using Content.Shared.Verbs;
using Robust.Shared.Timing;

namespace Content.Server._WG.Cathedral.Choir;

/// <summary>On a body that sat in the pews at a prayer. It is worth nothing more.</summary>
[RegisterComponent, Access(typeof(WGCathedralAltarPrayerSystem))]
public sealed partial class WGPrayedOverComponent : Component;

/// <summary>Prayer at the high altar while the world is under. New people in the pews shorten the wait for the next rising.</summary>
public sealed partial class WGCathedralAltarPrayerSystem : EntitySystem
{
    /// <summary>What each who was brought in takes off, and the most that one prayer does.</summary>
    public static readonly TimeSpan Each = TimeSpan.FromMinutes(5), Most = TimeSpan.FromMinutes(20);

    /// <summary>The most that all the prayers of one wait do.</summary>
    public static readonly TimeSpan MostInAll = TimeSpan.FromMinutes(30);

    private static readonly TimeSpan Lasts = TimeSpan.FromSeconds(20);

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private WGCathedralPewSystem _pews = default!;
    [Dependency] private WGCathedralWorldSystem _world = default!;

    /// <summary>Those who were brought in after this have not been counted yet.</summary>
    [ViewVariables]
    private TimeSpan _prayed;

    /// <summary>What has been taken off this wait.</summary>
    [ViewVariables]
    private TimeSpan _gained;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGCathedralAltarComponent, GetVerbsEvent<AlternativeVerb>>(OnVerbs);
        SubscribeLocalEvent<WGCathedralAltarComponent, WGCathedralPrayDoAfterEvent>(OnPrayed);
        SubscribeLocalEvent<WGNaveReadyEvent>(OnNave);
        SubscribeLocalEvent<WGCathedralPhaseEvent>(OnPhase);
    }

    private void OnPhase(ref WGCathedralPhaseEvent args)
    {
        if (args.World.Comp.Phase == WGCathedralPhase.Under)
            _gained = TimeSpan.Zero;
    }

    private void OnNave(ref WGNaveReadyEvent args)
    {
        _prayed = _timing.CurTime;
        _gained = TimeSpan.Zero;
    }

    private void OnVerbs(Entity<WGCathedralAltarComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || !_world.IsChoir(args.User) || !_world.OnWorld(Transform(ent).MapUid))
            return;

        var user = args.User;
        args.Verbs.Add(new AlternativeVerb { Text = Loc.GetString("wg-cathedral-pray"), Act = () => Begin(ent, user) });
    }

    private void Begin(EntityUid altar, EntityUid user)
    {
        if (!_world.TryGetWorld(out var world) || world.Value.Comp.Phase != WGCathedralPhase.Under)
        {
            _popup.PopupEntity(Loc.GetString("wg-cathedral-pray-up"), altar, user);
            return;
        }

        if (_gained >= MostInAll)
        {
            _popup.PopupEntity(Loc.GetString("wg-cathedral-pray-enough"), altar, user);
            return;
        }

        if (Brought() == 0)
        {
            _popup.PopupEntity(Loc.GetString("wg-cathedral-pray-nobody"), altar, user);
            return;
        }

        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, Lasts, new WGCathedralPrayDoAfterEvent(), altar, altar)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
        });
    }

    /// <summary>How many players sit in the pews who were brought in since the last prayer.</summary>
    public int Brought()
    {
        if (!_pews.TryGet(out var nave))
            return 0;

        var brought = 0;
        foreach (var seat in nave.Value.Comp.Seats)
        {
            // A body that is lifted out and set down again is still the same one.
            if (TryComp<WGCathedralPewComponent>(seat, out var pew) && pew.Sitter is { Kind: WGPewKind.Taken or WGPewKind.Body, Played: true } sitter
                && sitter.Since > _prayed && !HasComp<WGPrayedOverComponent>(Body(pew)))
                brought++;
        }

        return brought;
    }

    private static EntityUid? Body(WGCathedralPewComponent pew)
    {
        return pew.Sitter?.Kind == WGPewKind.Body ? pew.Body.ContainedEntity : null;
    }

    private void OnPrayed(Entity<WGCathedralAltarComponent> ent, ref WGCathedralPrayDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        args.Handled = true;
        Pray(ent, args.User);
    }

    /// <summary>One prayer: takes off the wait what those who were brought in are worth. What it came to.</summary>
    public TimeSpan Pray(EntityUid altar, EntityUid user)
    {
        var brought = Brought();
        if (brought == 0 || _gained >= MostInAll || !_world.TryGetWorld(out var world) || world.Value.Comp.Phase != WGCathedralPhase.Under)
            return TimeSpan.Zero;

        _prayed = _timing.CurTime;
        if (_pews.TryGet(out var nave))
        {
            foreach (var seat in nave.Value.Comp.Seats)
            {
                if (TryComp<WGCathedralPewComponent>(seat, out var pew) && Body(pew) is { } body)
                    EnsureComp<WGPrayedOverComponent>(body);
            }
        }

        var most = MostInAll - _gained < Most ? MostInAll - _gained : Most;
        var by = Each * brought;
        var gained = _world.Sooner(world.Value, by > most ? most : by);
        _gained += gained;
        _popup.PopupEntity(Loc.GetString("wg-cathedral-prayed", ("count", brought), ("minutes", (int) Math.Round(gained.TotalMinutes))), altar, user);
        return gained;
    }
}
