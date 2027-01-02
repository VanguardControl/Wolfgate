using Content.Server._WG.Cathedral.Feasts;
using Content.Server._WG.Cathedral.Laws;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.World;
using Content.Server._WG.Lattice;
using Content.Server.Chat.Systems;
using Content.Server.IdentityManagement;
using Content.Server.Popups;
using Content.Shared._WG.Cathedral.Feasts;
using Content.Shared._WG.Cathedral.Rooms;
using Content.Shared._WG.Cathedral.Strange;
using Content.Shared.Chat;
using Content.Shared.DoAfter;
using Content.Shared.IdentityManagement;
using Content.Shared.IdentityManagement.Components;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Robust.Server.Audio;
using Robust.Shared.Audio;
using Robust.Shared.Timing;

namespace Content.Server._WG.Cathedral.Rooms;

/// <summary>The font by the church's Reliquary.</summary>
[RegisterComponent]
public sealed partial class WGCathedralFontComponent : Component
{
    [DataField]
    public TimeSpan Takes = TimeSpan.FromSeconds(4);

    /// <summary>How long whoever washed there has no name.</summary>
    [DataField]
    public TimeSpan Lasts = TimeSpan.FromMinutes(10);

    [DataField]
    public SoundSpecifier Sound = new SoundPathSpecifier("/Audio/Effects/Fluids/slosh.ogg");
}

/// <summary>The font takes a visitor's Drift and, for a while, their name. Speaking it, violence, a theft or leaving gives it back.</summary>
public sealed partial class WGCathedralFontSystem : EntitySystem
{
    private static readonly TimeSpan Every = TimeSpan.FromSeconds(1);

    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private IdentitySystem _identity = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private WGCathedralFeastSystem _feasts = default!;
    [Dependency] private WGCathedralNewsSystem _news = default!;
    [Dependency] private WGCathedralWorldSystem _world = default!;
    [Dependency] private WGDriftMindSystem _drift = default!;
    [Dependency] private WGLastBlowSystem _blows = default!;
    [Dependency] private WGPlainWordsSystem _words = default!;

    private TimeSpan _next;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGCathedralFontComponent, InteractHandEvent>(OnHand);
        SubscribeLocalEvent<WGCathedralFontComponent, WGFontDoAfterEvent>(OnWashed);
        SubscribeLocalEvent<WGNamelessComponent, TransformSpeakerNameEvent>(OnSpeakerName);
        SubscribeLocalEvent<WGNamelessComponent, SeeIdentityAttemptEvent>(OnSeeIdentity);
        SubscribeLocalEvent<WGNamelessComponent, ComponentShutdown>(OnNamed);
        SubscribeLocalEvent<EntitySpokeEvent>(OnSpoke);
        SubscribeLocalEvent<WGCathedralHeardEvent>(OnHeard);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        if (now < _next)
            return;

        _next = WGCathedralTurns.Next(now, Every);
        var nameless = EntityQueryEnumerator<WGNamelessComponent, TransformComponent>();
        while (nameless.MoveNext(out var uid, out var comp, out var xform))
        {
            if (now >= comp.Until || !_world.OnWorld(xform.MapUid))
                RemCompDeferred<WGNamelessComponent>(uid);
        }
    }

    private void OnHand(Entity<WGCathedralFontComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, args.User, ent.Comp.Takes, new WGFontDoAfterEvent(), ent, ent)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
        });
    }

    private void OnWashed(Entity<WGCathedralFontComponent> ent, ref WGFontDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        args.Handled = true;
        _audio.PlayPvs(ent.Comp.Sound, ent);
        Wash(args.User, ent.Comp.Lasts);
    }

    /// <summary>Takes somebody's Drift, and their name for so long. One of the Shard's own only gets wet hands.</summary>
    public void Wash(EntityUid mob, TimeSpan lasts)
    {
        _drift.Calm(mob, 100f);
        if (_world.Belongs(mob))
        {
            _popup.PopupEntity(Loc.GetString("wg-cathedral-font-own"), mob, mob);
            return;
        }

        // On one evening everybody goes by their own name, and nobody can be without.
        if (_feasts.On?.Challenge == WGFeastChallenge.Own)
        {
            _popup.PopupEntity(Loc.GetString("wg-cathedral-font-tonight"), mob, mob, PopupType.Medium);
            return;
        }

        EnsureComp<WGNamelessComponent>(mob).Until = _timing.CurTime + lasts;
        RemComp<WGCathedralCompanyComponent>(mob);
        _identity.QueueIdentityUpdate(mob);
        _news.Forgive(mob);
        _popup.PopupEntity(Loc.GetString("wg-cathedral-font-washed"), mob, mob, PopupType.Large);
    }

    private void OnNamed(Entity<WGNamelessComponent> ent, ref ComponentShutdown args)
    {
        if (TerminatingOrDeleted(ent))
            return;

        _identity.QueueIdentityUpdate(ent);
        _popup.PopupEntity(Loc.GetString("wg-cathedral-font-named"), ent, ent, PopupType.Medium);
    }

    private void OnSpeakerName(Entity<WGNamelessComponent> ent, ref TransformSpeakerNameEvent args)
    {
        args.VoiceName = Loc.GetString("wg-cathedral-font-someone");
        args.WgDisguised = true;
    }

    private void OnSeeIdentity(Entity<WGNamelessComponent> ent, ref SeeIdentityAttemptEvent args)
    {
        args.TotalCoverage |= IdentityBlockerCoverage.FULL;
        args.Cancel();
    }

    /// <summary>Whatever takes a penitent's marks gives a name back.</summary>
    private void OnHeard(ref WGCathedralHeardEvent args)
    {
        if (args.Amount < WGSuspicion.Broke)
            return;

        foreach (var one in _blows.Blamed(args.Mob))
        {
            RemComp<WGNamelessComponent>(one);
        }
    }

    /// <summary>Whoever says their own name has it back.</summary>
    private void OnSpoke(EntitySpokeEvent args)
    {
        if (!HasComp<WGNamelessComponent>(args.Source))
            return;

        foreach (var word in Name(args.Source).Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (word.Length < 3 || !WGCathedralNewsSystem.Says(_words.Meant(args), word))
                continue;

            RemCompDeferred<WGNamelessComponent>(args.Source);
            return;
        }
    }
}
