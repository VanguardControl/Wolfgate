using System.Linq;
using Content.Server._WG.Cathedral.Dissenters;
using Content.Server._WG.Cathedral.Feasts;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.People;
using Content.Server._WG.RoundSetup;
using Content.Server.Administration.Logs;
using Content.Server.Chat.Systems;
using Content.Server._NF.Radio;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.People;
using Content.Shared._WG.Lattice;
using Content.Shared.Database;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.Cathedral.Laws;

/// <summary>On a visitor to the Shard: when there can next be something that is meant for them alone.</summary>
[RegisterComponent, Access(typeof(WGCathedralUncannySystem))]
public sealed partial class WGCathedralUncannyComponent : Component
{
    [ViewVariables]
    public TimeSpan Next;
}

/// <summary>Limits the oddities aimed at one visitor to one a breath, and none in their first two. Also runs two of them.</summary>
public sealed partial class WGCathedralUncannySystem : EntitySystem
{
    /// <summary>The Drift from which a line goes out under the name that was kept for them, and from which their words are said with them.</summary>
    private const float Fits = 60f, Expected = 70f;

    /// <summary>Tiles from which they are said along, and by how many.</summary>
    private const float Earshot = 9f;
    private const int Voices = 12;

    private static readonly TimeSpan Every = TimeSpan.FromSeconds(WGCathedralBreath.Length), Quiet = TimeSpan.FromSeconds(WGCathedralBreath.Length * 2);

    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private IAdminLogManager _log = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGCallSystem _calls = default!;
    [Dependency] private WGCathedralFeastSystem _feasts = default!;
    [Dependency] private WGCathedralStrokeSystem _stroke = default!;
    [Dependency] private WGDissenterSystem _dissenters = default!;
    [Dependency] private WGPlainWordsSystem _words = default!;
    [Dependency] private WGTimetableSystem _table = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<EntitySpokeEvent>(OnSpoke);
        SubscribeLocalEvent<RadioTransformMessageEvent>(OnRadio);
        InitializeManners();
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        UpdateManners();
    }

    /// <summary>Whether a visitor has had nothing yet in this breath: not in their first two, not at a run, and not while they are hunted.</summary>
    public bool CanSpend(EntityUid mob)
    {
        var now = _timing.CurTime;
        return TryComp<WGCathedralVisitorComponent>(mob, out var visitor) && !visitor.Quiet && now >= visitor.Came + Quiet && visitor.Worst < WGSuspicion.Hunted
            && (visitor.Conduct & WGConduct.Runs) == 0 && _mobs.IsAlive(mob) && (!TryComp<WGCathedralUncannyComponent>(mob, out var had) || now >= had.Next);
    }

    /// <summary>Counts something as the one thing that a visitor meets with in this breath.</summary>
    public void Spend(EntityUid mob)
    {
        EnsureComp<WGCathedralUncannyComponent>(mob).Next = _timing.CurTime + Every;
    }

    /// <summary>Whether there may be something for a visitor now. If so, there is nothing more for them until the breath has turned.</summary>
    public bool TrySpend(EntityUid mob)
    {
        if (!CanSpend(mob))
            return false;

        Spend(mob);
        return true;
    }

    /// <summary>Now and then somebody who is far gone says something to their crew under the name that was kept for them. Nobody tells them.</summary>
    private void OnRadio(ref RadioTransformMessageEvent args)
    {
        if (args.Channel.ID == WGRoundSetupSystem.CrewChannel && TryComp<WGCathedralVisitorComponent>(args.MessageSource, out var visitor)
            && !visitor.Own && !visitor.Nameless && Mind(args.MessageSource) >= Fits && TrySpend(args.MessageSource))
            args.Name = visitor.Kept;
    }

    /// <summary>Everybody near somebody who is further gone says it with them, in the same moment. They knew what it was going to be.</summary>
    private void OnSpoke(EntitySpokeEvent args)
    {
        // To a call they have something else to say.
        if (args.IsWhisper || args.Channel != null || !args.InCommon() || Mind(args.Source) < Expected || _stroke.Held || _feasts.On?.Mute == true || !CanSpend(args.Source)
            || _calls.Number(_words.Meant(args)) != null)
            return;

        var near = Near(args.Source, Earshot, Voices);
        if (near.Count == 0)
            return;

        Spend(args.Source);
        var words = WGCathedralCanonSystem.Cut(args.Message);
        foreach (var who in near)
        {
            _table.Say(who, words);
        }

        _log.Add(LogType.Chat, LogImpact.Low, $"{near.Count} of the Shard's people said it along with {ToPrettyString(args.Source):player}: {words}");
    }

    private float Mind(EntityUid mob) => CompOrNull<WGDriftComponent>(mob)?.Mind ?? 0f;

    /// <summary>The nearest of the Shard's own people to a visitor, no more than so many.</summary>
    private List<EntityUid> Near(EntityUid mob, float within, int most)
    {
        var map = Transform(mob).MapUid;
        var at = _transform.GetWorldPosition(mob);
        var near = new List<(float Distance, EntityUid Who)>();
        var pilgrims = EntityQueryEnumerator<WGPilgrimComponent, TransformComponent>();
        while (pilgrims.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.MapUid != map)
                continue;

            var distance = (_transform.GetWorldPosition(xform) - at).Length();
            if (distance <= within && _mobs.IsAlive(uid) && !HasComp<ActorComponent>(uid) && !_dissenters.IsAwake(uid))
                near.Add((distance, uid));
        }

        return near.OrderBy(one => one.Distance).Take(most).Select(one => one.Who).ToList();
    }
}
