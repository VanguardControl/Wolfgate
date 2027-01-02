using System.Linq;
using Content.Server._WG.Cathedral.Chapels;
using Content.Server._WG.Cathedral.Dissenters;
using Content.Server._WG.Cathedral.Laws;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.Slipway;
using Content.Server._WG.Cathedral.World;
using Content.Server._WG.Numob;
using Content.Server.Chat.Systems;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.People;
using Content.Shared.Mobs.Systems;
using Robust.Server.GameObjects;
using Robust.Shared.Player;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.Cathedral.People;

/// <summary>
/// A call that a player gives. The pilgrim they stand by has the other half of it, and one who belongs to the Shard can put it to a visitor. A
/// question about what nobody there speaks of gets an answer as well, if a short one.
/// </summary>
public sealed partial class WGCallSystem : EntitySystem
{
    /// <summary>Tiles from which somebody is called, aloud and in a whisper.</summary>
    private const float Aloud = 4.5f, Whispered = 2f;

    /// <summary>One in how many says nothing, and how long before the same one is asked again.</summary>
    private const float Silent = 0.1f;
    private static readonly TimeSpan Again = TimeSpan.FromSeconds(30);

    /// <summary>What nobody there speaks of, by how a visitor would ask about it, and what a pilgrim says then and a beadle.</summary>
    private static readonly (string[] Words, string Pilgrim, string Beadle)[] Unspoken =
    {
        (new[] { " steeple", " spire" }, "wg-cathedral-asked-steeple", "wg-cathedral-asked-steeple"),
        (new[] { " crypt", " cellar", " under the church" }, "wg-cathedral-asked-crypts", "wg-cathedral-asked-crypts-beadle"),
    };

    /// <summary>How they would ask the shipwright about a ship.</summary>
    private static readonly string[] Ships = { " ship", " boat", " she ", " shes ", " her " };

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MobSensesSystem _senses = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private WGCathedralNewsSystem _news = default!;
    [Dependency] private WGCathedralQuietSystem _quiet = default!;
    [Dependency] private WGCathedralStrokeSystem _stroke = default!;
    [Dependency] private WGCathedralWorldSystem _world = default!;
    [Dependency] private WGDissenterSystem _dissenters = default!;
    [Dependency] private WGPlainWordsSystem _words = default!;
    [Dependency] private WGTimetableSystem _table = default!;

    /// <summary>Those who were asked lately, and until when nobody gets an answer from them.</summary>
    private readonly Dictionary<EntityUid, TimeSpan> _asked = new();

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<EntitySpokeEvent>(OnSpoke);
    }

    /// <summary>The number of the call that somebody has said, if that is all they said.</summary>
    public int? Number(string message)
    {
        var said = WGCathedralNewsSystem.Said(message);
        for (var call = 1; call <= WGTimetableSystem.Missing; call++)
        {
            if (WGCathedralNewsSystem.Said(Loc.GetString($"wg-cathedral-call-{call}")) == said)
                return call;
        }

        return null;
    }

    private void OnSpoke(EntitySpokeEvent args)
    {
        if (args.Channel != null || !HasComp<ActorComponent>(args.Source) || !args.InCommon() || !_world.OnWorld(Transform(args.Source).MapUid) || _stroke.Held
            || _quiet.IsQuiet(args.Source))
            return;

        var words = _words.Meant(args);
        var range = args.IsWhisper ? Whispered : Aloud;
        if (Number(words) is not { } call)
        {
            About(args.Source, words, range);
            return;
        }

        if (_world.Belongs(args.Source) && Nearest<WGCathedralVisitorComponent>(args.Source, range, one => !one.Comp.Unasked) is { } visitor)
            _news.Put(visitor, call, args.Source);

        if (Nearest<WGWatcherComponent>(args.Source, range, IsPilgrim) is { } pilgrim)
            Ask(pilgrim, args.Source, call);
    }

    /// <summary>Has whoever is nearest answer a question that isn't a call, if it is about one of the things that nobody there speaks of.</summary>
    private void About(EntityUid by, string words, float range)
    {
        if (!words.Contains('?') || Nearest<WGWatcherComponent>(by, range, one => HasComp<WGPilgrimComponent>(one) && !HasComp<ActorComponent>(one)) is not { } who || IsDeaf(who, by))
            return;

        var said = WGCathedralNewsSystem.Said(words);
        string? line = null;
        foreach (var (about, pilgrim, beadle) in Unspoken)
        {
            if (about.Any(said.Contains))
                line = Comp<WGWatcherComponent>(who).Beadle ? beadle : pilgrim;
        }

        // The shipwright knows where she is who is done.
        if (line == null && CompOrNull<WGCathedralKeeperComponent>(who)?.Kind == WGCathedralChapelKind.Slipway && Ships.Any(said.Contains)
            && _world.TryGetGround(out var ground) && CompOrNull<WGSlipwayComponent>(ground)?.Moored.Count > 0)
            line = "wg-cathedral-keeper-slipway-2";

        var now = _timing.CurTime;
        if (line == null || !IsAsked(who, now))
            return;

        _table.StopFor(who, by, now);
        _table.SaySoon(who, Loc.GetString(line), now);
    }

    /// <summary>Whether one of them has no ear for somebody: they are awake, have something else to see to, or have seen through whoever it is.</summary>
    private bool IsDeaf(EntityUid who, EntityUid to)
    {
        // One whose own mind never woke has nobody they could be after.
        return _dissenters.IsAwake(who) || HasComp<WGRunnerComponent>(who) || HasComp<WGShakenComponent>(who) || _news.Suspicion(who, to) >= WGSuspicion.Stranger
               || (!TryComp<WGTimetableWalkerComponent>(who, out var walker) || walker.Lost) && _senses.InContact(who);
    }

    /// <summary>Notes that one of them is asked something. False if they were only just now.</summary>
    private bool IsAsked(EntityUid who, TimeSpan now)
    {
        foreach (var old in _asked.Where(one => now >= one.Value).Select(one => one.Key).ToArray())
        {
            _asked.Remove(old);
        }

        return _asked.TryAdd(who, now + Again);
    }

    /// <summary>Has a pilgrim stop for a call, and give the answer if it has one.</summary>
    private void Ask(EntityUid pilgrim, EntityUid by, int call)
    {
        if (IsDeaf(pilgrim, by))
            return;

        var now = _timing.CurTime;
        _table.StopFor(pilgrim, by, now);
        if (call == WGTimetableSystem.Missing)
        {
            _table.WaitFor(by, now);
            return;
        }

        if (IsAsked(pilgrim, now) && !_random.Prob(Silent))
            _table.SaySoon(pilgrim, Loc.GetString($"wg-cathedral-answer-{call}"), now);
    }

    /// <summary>Whether somebody is one of the pilgrims and nobody else's to play. Beadles give calls and don't answer them.</summary>
    private bool IsPilgrim(Entity<WGWatcherComponent> ent)
    {
        return !ent.Comp.Beadle && HasComp<WGPilgrimComponent>(ent) && !HasComp<ActorComponent>(ent);
    }

    /// <summary>Whoever of a kind is nearest to somebody, awake or not, and has them in sight.</summary>
    private EntityUid? Nearest<T>(EntityUid to, float range, Func<Entity<T>, bool> which) where T : IComponent
    {
        var map = Transform(to).MapUid;
        var at = _transform.GetWorldPosition(to);
        EntityUid? nearest = null;
        var all = EntityQueryEnumerator<T, TransformComponent>();
        while (all.MoveNext(out var uid, out var comp, out var xform))
        {
            if (uid == to || xform.MapUid != map || !which((uid, comp)))
                continue;

            var distance = (_transform.GetWorldPosition(xform) - at).Length();
            if (distance > range || !_mobs.IsAlive(uid) || !_senses.CanSeeEntity(uid, to, range))
                continue;

            (range, nearest) = (distance, uid);
        }

        return nearest;
    }
}
