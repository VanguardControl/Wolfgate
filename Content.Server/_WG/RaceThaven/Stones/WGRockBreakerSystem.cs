using Content.Server.Gatherable.Components;
using Content.Shared._WG.RaceThaven.Stones;
using Content.Shared.DoAfter;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Verbs;
using Robust.Shared.Utility;

namespace Content.Server._WG.RaceThaven.Stones;

/// <summary>Lets a Thaven break a loose rock off any rock that can be mined, which stays as it was.</summary>
public sealed partial class WGRockBreakerSystem : EntitySystem
{
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private WGThavenBodySystem _body = default!;

    private static readonly SpriteSpecifier Icon = new SpriteSpecifier.Rsi(new ResPath("/Textures/_Mono/Objects/Misc/desert_stone.rsi"), "icon");

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGRockBreakerComponent, GetVerbsEvent<InnateVerb>>(OnGetVerbs);
        SubscribeLocalEvent<WGRockBreakerComponent, WGBreakRockDoAfterEvent>(OnBroken);
    }

    private void OnGetVerbs(Entity<WGRockBreakerComponent> ent, ref GetVerbsEvent<InnateVerb> args)
    {
        // Rock makes a sound when it is mined; mushrooms and vines, which are gathered too, don't.
        if (!args.CanInteract || !args.CanAccess || !HasComp<GatherableComponent>(args.Target) || !HasComp<SoundOnGatherComponent>(args.Target))
            return;

        var target = args.Target;
        args.Verbs.Add(new InnateVerb
        {
            Text = Loc.GetString("wg-thaven-rock-verb"),
            Icon = Icon,
            Act = () => TryBreak(ent, target),
        });
    }

    /// <summary>Begins to work a rock loose.</summary>
    public bool TryBreak(Entity<WGRockBreakerComponent> ent, EntityUid target)
    {
        return _body.CanAct(ent) && _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, ent, ent.Comp.Time, new WGBreakRockDoAfterEvent(), ent, target)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
        });
    }

    private void OnBroken(Entity<WGRockBreakerComponent> ent, ref WGBreakRockDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled)
            return;

        args.Handled = true;
        _hands.PickupOrDrop(ent, SpawnNextToOrDrop(ent.Comp.Rock, ent));
    }
}
