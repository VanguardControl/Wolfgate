using Content.Server._WG.Cathedral.Laws;
using Content.Server._WG.Cathedral.World;
using Content.Server.Chat.Systems;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.World;
using Content.Shared.Chat;
using Content.Shared.Ghost;
using Content.Shared.Item.ItemToggle;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.Cathedral.Strange;

/// <summary>The radio in the hut in the marsh.</summary>
[RegisterComponent, Access(typeof(WGHutRadioSystem))]
public sealed partial class WGHutRadioComponent : Component
{
    /// <summary>How many of its lines it has said, and when the next is due while there is somebody to hear it.</summary>
    [DataField]
    public int Said;

    [DataField]
    public TimeSpan? Next;
}

/// <summary>Somebody talks on the radio in the hut, a line at a time, for as long as anybody is there to hear it. They are in the hut as well.</summary>
public sealed partial class WGHutRadioSystem : EntitySystem
{
    /// <summary>How many lines there are.</summary>
    public const int Lines = 7;

    /// <summary>Tiles from it at which somebody hears it, and at which it answers whoever speaks.</summary>
    private const float Reach = 6f, Answers = 4f;

    /// <summary>Until the first line, from one to the next, and to the next once somebody has said something.</summary>
    private static readonly TimeSpan First = TimeSpan.FromSeconds(6), Between = TimeSpan.FromSeconds(40), Soon = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan Every = TimeSpan.FromSeconds(1);

    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private ItemToggleSystem _toggle = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGCathedralPlaceSystem _places = default!;
    [Dependency] private WGCathedralWorldSystem _world = default!;

    private TimeSpan _next;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<EntitySpokeEvent>(OnSpoke);
        SubscribeLocalEvent<WGCathedralPhaseEvent>(OnPhase);
    }

    /// <summary>Once the world is under again they begin from the beginning.</summary>
    private void OnPhase(ref WGCathedralPhaseEvent args)
    {
        if (args.World.Comp.Phase != WGCathedralPhase.Under)
            return;

        var radios = EntityQueryEnumerator<WGHutRadioComponent>();
        while (radios.MoveNext(out var uid, out var radio))
        {
            radio.Said = 0;
            _toggle.TryActivate(uid, predicted: false);
        }
    }

    private void OnSpoke(EntitySpokeEvent args)
    {
        if (!HasComp<ActorComponent>(args.Source) || !args.IsVoiced())
            return;

        var soon = _timing.CurTime + Soon;
        var radios = EntityQueryEnumerator<WGHutRadioComponent, TransformComponent>();
        while (radios.MoveNext(out _, out var radio, out var xform))
        {
            if (radio.Next > soon && Off(args.Source, xform) <= Answers)
                radio.Next = soon;
        }
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        if (now < _next)
            return;

        _next = WGCathedralTurns.Next(now, Every);
        var radios = EntityQueryEnumerator<WGHutRadioComponent, TransformComponent>();
        while (radios.MoveNext(out var uid, out var radio, out var xform))
        {
            // Carried off it gets static, as any would.
            if (radio.Said >= Lines || !_toggle.IsActivated(uid) || _places.Where(uid).Place != WGCathedralPlace.Marsh || !IsHeard(xform))
            {
                radio.Next = null;
                continue;
            }

            radio.Next ??= now + First;
            if (now < radio.Next)
                continue;

            radio.Next = now + Between;
            _chat.TrySendInGameICMessage(uid, Loc.GetString($"wg-cathedral-hut-radio-{++radio.Said}"), InGameICChatType.Speak, ChatTransmitRange.GhostRangeLimit,
                nameOverride: Loc.GetString("wg-cathedral-hut-radio-voice"), checkRadioPrefix: false, ignoreActionBlocker: true);
        }
    }

    private bool IsHeard(TransformComponent xform)
    {
        foreach (var (_, mob, outside) in _world.Present())
        {
            if (!HasComp<GhostComponent>(mob) && Off(outside, xform) <= Reach)
                return true;
        }

        return false;
    }

    private float Off(EntityUid mob, TransformComponent xform)
    {
        var from = Transform(mob);
        return from.MapUid == xform.MapUid ? (_transform.GetWorldPosition(from) - _transform.GetWorldPosition(xform)).Length() : float.MaxValue;
    }
}
