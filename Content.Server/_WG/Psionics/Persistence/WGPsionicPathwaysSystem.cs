using Content.Server._WG.Psionics.Hooks;
using Content.Server._WG.Psionics.Progression;
using Content.Server.Body.Systems;
using Content.Shared._Shitmed.Body.Organ;
using Content.Shared._WG.Biotype;
using Content.Shared._WG.Psionics;
using Content.Shared.Body.Events;
using Content.Shared.Cloning;
using Content.Shared.Mind;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Psionics.Persistence;

/// <summary>
/// A gift goes with the person, and its pathways with their brain. Brought back to life, or moved to another body brain
/// and all, an Esper is what they were. In a clone, or with another brain, they still know every power and have to burn
/// each of them in again. In a machine it sleeps: nothing is lost, and nothing answers until they are flesh again.
/// </summary>
public sealed partial class WGPsionicPathwaysSystem : EntitySystem
{
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private WGPsionicBodyHooks _bodies = default!;
    [Dependency] private WGPsionicChatHooks _chat = default!;
    [Dependency] private WGPsionicPersistenceSystem _persistence = default!;
    [Dependency] private WGPsionicPracticeSystem _practice = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPsionComponent, CloningEvent>(OnCloned);
        // Before their mind follows the brain in, so the body knows it is their own.
        SubscribeLocalEvent<WGPsionicPathwaysComponent, OrganAddedToBodyEvent>(OnBrainIn, before: new[] { typeof(BrainSystem) });
        SubscribeLocalEvent<WGPsionicPathwaysComponent, OrganRemovedFromBodyEvent>(OnBrainOut);
        SubscribeLocalEvent<WGPsionicAwaitedComponent, PlayerAttachedEvent>(OnPlayerAttached);
        SubscribeLocalEvent<WGBiotypeSettledEvent>(OnBiotypeSettled);
    }

    /// <summary>Marks the brain an Esper has now as the one their pathways run through.</summary>
    public void Settle(EntityUid body)
    {
        if (_bodies.Brain(body) is { } brain)
            EnsureComp<WGPsionicPathwaysComponent>(brain);
    }

    /// <summary>What a body's person was, for whatever has to make them again. Null if there is nothing to remember.</summary>
    public WGPsionicMemory? Remember(EntityUid body)
    {
        return HasComp<WGPsionComponent>(body) || !TryComp<WGPsionicAwaitedComponent>(body, out var awaited)
            ? _persistence.Remember(body, Player(body))
            : awaited.Memory;
    }

    /// <summary>Has a body wait for its player, and makes it the Esper they were when they come.</summary>
    public void Await(EntityUid body, WGPsionicMemory? memory, bool fresh)
    {
        if (memory == null)
            return;

        var ent = Mark(body, memory, fresh);
        // Somebody nobody plays has nobody to wait for.
        if (memory.User == null && memory.ProfileId == 0 || TryComp<ActorComponent>(body, out var actor) && Theirs(memory, actor.PlayerSession))
            Restore(ent);
    }

    /// <summary>Puts the gift of somebody whose body is a machine's to sleep.</summary>
    public void Sleep(EntityUid body)
    {
        var memory = Remember(body);
        RemComp<WGPsionComponent>(body);
        Await(body, memory, false);
    }

    private void OnBiotypeSettled(ref WGBiotypeSettledEvent args)
    {
        if (HasComp<WGPsionComponent>(args.Mob) && _bodies.IsMachine(args.Mob))
            Sleep(args.Mob);
        else if (TryComp<WGPsionicAwaitedComponent>(args.Mob, out var awaited))
            Await(args.Mob, awaited.Memory, awaited.Fresh);
    }

    private Entity<WGPsionicAwaitedComponent> Mark(EntityUid body, WGPsionicMemory memory, bool fresh)
    {
        var awaited = EnsureComp<WGPsionicAwaitedComponent>(body);
        awaited.Memory = memory;
        awaited.Fresh = fresh;
        return (body, awaited);
    }

    private void OnCloned(Entity<WGPsionComponent> ent, ref CloningEvent args)
    {
        Await(args.Target, Remember(ent), true);
    }

    private void OnBrainOut(Entity<WGPsionicPathwaysComponent> ent, ref OrganRemovedFromBodyEvent args)
    {
        var body = args.OldBody;
        if (TerminatingOrDeleted(body) || !HasComp<WGPsionComponent>(body))
            return;

        // By now the brain may have their mind already.
        ent.Comp.Kept = _persistence.Remember(body, Player(ent) ?? Player(body));
        RemComp<WGPsionComponent>(body);
        _persistence.Leave(body);
        if (ent.Comp.Kept is { User: not null } kept)
            Mark(body, kept, true);
    }

    private void OnBrainIn(Entity<WGPsionicPathwaysComponent> ent, ref OrganAddedToBodyEvent args)
    {
        // In a machine it stays with the brain, for the next body.
        if (TerminatingOrDeleted(args.Body) || ent.Comp.Kept is not { } kept || _bodies.IsMachine(args.Body))
            return;

        ent.Comp.Kept = null;
        Await(args.Body, kept, false);
    }

    private void OnPlayerAttached(Entity<WGPsionicAwaitedComponent> ent, ref PlayerAttachedEvent args)
    {
        if (!HasComp<DebrainedComponent>(ent) && Theirs(ent.Comp.Memory, args.Player))
            Restore(ent);
    }

    private void Restore(Entity<WGPsionicAwaitedComponent> ent)
    {
        if (_bodies.IsMachine(ent))
        {
            if (!ent.Comp.Told)
                ent.Comp.Told = _chat.Private(ent, Loc.GetString("wg-psionics-asleep"));
            return;
        }

        var (memory, fresh) = (ent.Comp.Memory, ent.Comp.Fresh);
        RemComp<WGPsionicAwaitedComponent>(ent);
        var record = _persistence.Latest(memory);
        if (memory.ProfileId != 0)
            _persistence.Move(ent, memory.ProfileId);
        if (record == null)
            return;

        if (_persistence.Apply(ent, record) is not { } psion || !fresh)
            return;

        psion.Comp.Practice.Clear();
        _practice.Learn(psion, Array.Empty<ProtoId<WGPsionicPowerPrototype>>(), false);
        if (psion.Comp.Practice.Count > 0)
            _chat.Private(ent, Loc.GetString("wg-psionics-practice-fresh"));
    }

    private static bool Theirs(WGPsionicMemory memory, ICommonSession session)
    {
        return memory.User is not { } user || user == session.UserId;
    }

    private NetUserId? Player(EntityUid uid)
    {
        return _mind.TryGetMind(uid, out _, out var mind) ? mind.UserId : null;
    }
}
