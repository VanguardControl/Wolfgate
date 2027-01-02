using Content.Server._WG.Cathedral.Laws;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.RoundSetup;
using Content.Server.Chat.Systems;
using Content.Server.Radio.EntitySystems;
using Content.Shared._WG.Cathedral.Rooms;
using Content.Shared._WG.Cathedral.Strange;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Server._WG.Cathedral.Strange;

/// <summary>The extra member of a crew, from a visitor's third breath. They leave prints and sometimes answer with the others.</summary>
public sealed partial class WGCathedralCompanySystem : EntitySystem
{
    /// <summary>How often it looks, and how long it is from the last of a crew who speaks to the one more who answers.</summary>
    private static readonly TimeSpan Every = TimeSpan.FromSeconds(1), Pause = TimeSpan.FromSeconds(2.5);

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private RadioSystem _radio = default!;
    [Dependency] private WGCathedralUncannySystem _uncanny = default!;
    [Dependency] private WGRoundSetupSystem _crews = default!;

    private readonly WGCrewVoices _voices = new();
    private readonly List<(EntityUid Radio, string Name, TimeSpan At)> _answers = new();
    private TimeSpan _next;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        // A radio takes the channel off what was said once it has sent it.
        SubscribeLocalEvent<EntitySpokeEvent>(OnSpoke, before: new[] { typeof(HeadsetSystem), typeof(RadioSystem) });
        InitializeSigns();
        SubscribeLocalEvent<WGCathedralVisitorComponent, ComponentShutdown>((uid, _, _) => RemComp<WGCathedralCompanyComponent>(uid));
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        for (var i = _answers.Count - 1; i >= 0; i--)
        {
            var (radio, name, at) = _answers[i];
            if (now < at)
                continue;

            _answers.RemoveAt(i);
            Answer(radio, name);
        }

        if (now < _next)
            return;

        _next = WGCathedralTurns.Next(now, Every);
        var visitors = EntityQueryEnumerator<WGCathedralVisitorComponent>();
        while (visitors.MoveNext(out var uid, out var visitor))
        {
            if (visitor.Mute)
                continue;

            if (TryComp<WGCathedralCompanyComponent>(uid, out var with) && !visitor.Quiet)
                HoldDoor(uid, now);

            // Whoever has washed is nobody to be walked with.
            if (HasComp<WGNamelessComponent>(uid))
            {
                if (with != null)
                    RemCompDeferred<WGCathedralCompanyComponent>(uid);
                continue;
            }

            if (with != null && with.Own == visitor.Own || with == null && !_uncanny.TrySpend(uid))
                continue;

            with ??= AddComp<WGCathedralCompanyComponent>(uid);
            with.Own = visitor.Own;
            Dirty(uid, with);
        }

        UpdateReadings(now);
    }

    private void OnSpoke(EntitySpokeEvent args)
    {
        if (args.Channel?.ID != WGRoundSetupSystem.CrewChannel || !HasComp<WGCathedralCompanyComponent>(args.Source))
            return;

        var now = _timing.CurTime;
        var crew = _crews.CrewRadioName(args.Source);
        if (!_voices.Speak(crew, args.Source, now) || !TryComp<WGCathedralVisitorComponent>(args.Source, out var visitor) || !_uncanny.CanSpend(args.Source))
            return;

        foreach (var one in _voices.Answer(crew, now))
        {
            if (!TerminatingOrDeleted(one))
                _uncanny.Spend(one);
        }

        _answers.Add((args.Source, visitor.Kept, now + Pause));
    }

    /// <summary>One more of them says they are here.</summary>
    private void Answer(EntityUid radio, string name)
    {
        if (TerminatingOrDeleted(radio))
            return;

        var nobody = Spawn(null, MapCoordinates.Nullspace);
        _meta.SetEntityName(nobody, name);
        _radio.SendRadioMessage(nobody, Loc.GetString("wg-cathedral-here"), WGRoundSetupSystem.CrewChannel, radio);
        QueueDel(nobody);
    }
}
