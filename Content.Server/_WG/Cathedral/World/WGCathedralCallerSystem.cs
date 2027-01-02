using System.Linq;
using Content.Server._WG.Cathedral.Laws;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.People;
using Content.Server._WG.Cathedral.Strange;
using Content.Server.Chat.Systems;
using Content.Server.Radio.EntitySystems;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.World;
using Content.Shared.Chat;
using Content.Shared.GameTicking;
using Content.Shared.Radio.Components;
using Content.Shared.Speech;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.Cathedral.World;

/// <summary>Between the bells before a rising somebody asks a question on the common channel. Whoever gives the right answer is expected.</summary>
public sealed partial class WGCathedralCallerSystem : EntitySystem
{
    /// <summary>How long after a bell the question comes.</summary>
    private static readonly TimeSpan After = TimeSpan.FromSeconds(WGCathedralBreath.Length / 2);

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private RadioSystem _radio = default!;
    [Dependency] private WGCandleFieldSystem _candles = default!;
    [Dependency] private WGCathedralWorldSystem _world = default!;
    [Dependency] private WGPlainWordsSystem _words = default!;

    /// <summary>The questions that were asked this round already, the one that is out now, and when the next one comes.</summary>
    private readonly HashSet<int> _used = new();
    private int? _asked;
    private TimeSpan? _next;

    /// <summary>Those who gave an answer, and haven't been thanked for it.</summary>
    private readonly HashSet<NetUserId> _owed = new();

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGCathedralBellEvent>(OnBell);
        SubscribeLocalEvent<WGCathedralPhaseEvent>(OnPhase);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => Forget());
        // A headset takes the channel off what was said once it has sent it.
        SubscribeLocalEvent<EntitySpokeEvent>(OnSpoke, before: new[] { typeof(HeadsetSystem), typeof(RadioSystem) });
    }

    private void Forget()
    {
        _used.Clear();
        _owed.Clear();
        (_asked, _next) = (null, null);
    }

    private void OnPhase(ref WGCathedralPhaseEvent args)
    {
        if (args.World.Comp.Phase != WGCathedralPhase.Tolling)
            (_asked, _next) = (null, null);
    }

    private void OnBell(ref WGCathedralBellEvent args)
    {
        _asked = null;
        // Before the evening when nobody says anything nobody asks anything either.
        _next = _proto.TryIndex(args.World.Comp.Feast, out var feast) && feast.Mute ? null : _timing.CurTime + After;
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_next is not { } next || _timing.CurTime < next)
            return;

        _next = null;
        if (_world.TryGetWorld(out var world) && world.Value.Comp is { Phase: WGCathedralPhase.Tolling, Spot: { } spot } comp && !TerminatingOrDeleted(comp.Sector))
            Ask(new EntityCoordinates(comp.Sector, spot));
    }

    /// <summary>Asks one of the twelve that hasn't been asked yet, from where the world will be.</summary>
    private void Ask(EntityCoordinates from)
    {
        if (_used.Count >= WGTimetableSystem.Calls)
            _used.Clear();

        var call = _random.Pick(Enumerable.Range(1, WGTimetableSystem.Calls).Except(_used).ToList());
        _used.Add(call);
        var caller = SpawnAttachedTo(null, from);
        // Nothing that flies over it takes it along.
        Transform(caller).GridTraversal = false;
        _meta.SetEntityName(caller, Loc.GetString("wg-cathedral-caller"));
        EnsureComp<TelecomExemptComponent>(caller);
        EnsureComp<SpeechComponent>(caller);
        _radio.SendRadioMessage(caller, Loc.GetString($"wg-cathedral-call-{call}"), SharedChatSystem.CommonChannel, caller);
        QueueDel(caller);
        _asked = call;
    }

    /// <summary>Somebody who has the other half of it has a candle that burns for them before they come.</summary>
    private void OnSpoke(EntitySpokeEvent args)
    {
        if (_asked is not { } call || args.Channel?.ID != SharedChatSystem.CommonChannel || !TryComp<ActorComponent>(args.Source, out var actor)
            || !WGCathedralNewsSystem.Says(_words.Meant(args), Loc.GetString($"wg-cathedral-answer-{call}")))
            return;

        var user = actor.PlayerSession.UserId;
        _candles.Come(user, args.Source);
        if (!_world.HasSetFoot(user))
            _owed.Add(user);
    }

    /// <summary>Whether somebody answered and hasn't been thanked. They are now.</summary>
    public bool Thanks(EntityUid mob)
    {
        return TryComp<ActorComponent>(mob, out var actor) && _owed.Remove(actor.PlayerSession.UserId);
    }
}
