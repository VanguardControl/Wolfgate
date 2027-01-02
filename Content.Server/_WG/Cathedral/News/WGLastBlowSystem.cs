using Content.Server._WG.Cathedral.Hounds;
using Content.Server._WG.Numob;
using Content.Shared._WG.Cathedral.People;
using Content.Shared.Damage;
using Content.Shared.GameTicking;
using Content.Shared.Mobs;

namespace Content.Server._WG.Cathedral.News;

/// <summary>Who hurt one of the Shard's people last.</summary>
[RegisterComponent, Access(typeof(WGLastBlowSystem))]
public sealed partial class WGLastBlowComponent : Component
{
    [ViewVariables]
    public EntityUid By;

    /// <summary>Who answered for that then. A gun may be gone before they die of it, and a vehicle have another driver.</summary>
    [ViewVariables]
    public List<EntityUid> Answer = new();
}

/// <summary>Keeps who hurt each of the Shard's people last. What they die of in the end, some time after they went down, names nobody.</summary>
public sealed partial class WGLastBlowSystem : EntitySystem
{
    [Dependency] private NumobSystem _numob = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPilgrimComponent, DamageChangedEvent>(OnPilgrimHurt);
        SubscribeLocalEvent<WGHoundComponent, DamageChangedEvent>(OnHoundHurt);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _blasts.Clear());
        InitializeBlasts();
    }

    private void OnPilgrimHurt(Entity<WGPilgrimComponent> ent, ref DamageChangedEvent args) => Note(ent, args);

    private void OnHoundHurt(Entity<WGHoundComponent> ent, ref DamageChangedEvent args) => Note(ent, args);

    private void Note(EntityUid uid, DamageChangedEvent args)
    {
        if (!args.DamageIncreased || !TryWho(uid, args.Origin, out var by))
            return;

        var blow = EnsureComp<WGLastBlowComponent>(uid);
        (blow.By, blow.Answer) = (by, Answers(by));
    }

    /// <summary>Who has hurt or damaged something. A laser names the gun, and this whoever holds it. A blast names nobody, and this whoever's it was.</summary>
    public bool TryWho(EntityUid hurt, EntityUid? origin, out EntityUid by)
    {
        return _numob.TryAttacker(hurt, origin ?? WhoseBlast(From(hurt)), out by);
    }

    /// <summary>Who answers for it that somebody is down or dead.</summary>
    public List<EntityUid> Answers(MobStateChangedEvent args)
    {
        return TryWho(args.Target, args.Origin, out var by) ? Answers(by) : CompOrNull<WGLastBlowComponent>(args.Target)?.Answer ?? new List<EntityUid>();
    }
}
