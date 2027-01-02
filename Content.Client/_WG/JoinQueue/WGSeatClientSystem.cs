using Content.Shared._WG.JoinQueue;
using Robust.Client.Audio;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Audio;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Client._WG.JoinQueue;

/// <summary>Where this player stands with a seat in the round, as the server last said, and what they ask of it.</summary>
public sealed partial class WGSeatClientSystem : EntitySystem
{
    private static readonly SoundPathSpecifier OfferSound = new("/Audio/Machines/double_ring.ogg");

    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private IClyde _clyde = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _player = default!;

    private TimeSpan? _end;
    private int? _shown;

    /// <summary>Raised when the server said something new, and every second while a seat or an offer runs out.</summary>
    public event Action? Changed;

    public WGSeatStateEvent State { get; private set; } = new();

    /// <summary>Seconds until the offer or the empty seat goes to someone else, or null while neither does.</summary>
    public int? SecondsLeft => _end is { } end ? Math.Max(0, (int) Math.Ceiling((end - _timing.RealTime).TotalSeconds)) : null;

    /// <summary>Whether there is anything to tell the player.</summary>
    public bool Matters => State.Status is not (WGSeatStatus.None or WGSeatStatus.Seated) || State.Status == WGSeatStatus.Seated && _end != null;

    /// <summary>Whether the player is in the round, which without a body is as a ghost.</summary>
    public bool Watching => _player.LocalEntity != null;

    public override void Initialize()
    {
        base.Initialize();
        UpdatesOutsidePrediction = true;
        SubscribeNetworkEvent<WGSeatStateEvent>(OnState);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        if (_end == null || SecondsLeft == _shown)
            return;

        _shown = SecondsLeft;
        Changed?.Invoke();
    }

    /// <summary>Asks the server for a seat or a place in line, or lets others go first.</summary>
    public void Ask(WGSeatRequest request) => RaiseNetworkEvent(new WGSeatRequestEvent(request));

    private void OnState(WGSeatStateEvent ev)
    {
        var offered = ev.Status == WGSeatStatus.Offered && State.Status != WGSeatStatus.Offered;
        State = ev;
        _end = ev.SecondsLeft == WGSeatStateEvent.NoEnd ? null : _timing.RealTime + TimeSpan.FromSeconds(ev.SecondsLeft);
        _shown = SecondsLeft;
        Changed?.Invoke();

        if (!offered)
            return;

        _audio.PlayGlobal(OfferSound, Filter.Local(), false);
        _clyde.RequestWindowAttention();
    }
}
