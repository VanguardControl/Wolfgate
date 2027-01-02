using Content.Shared.Popups;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Network;
using Robust.Shared.Timing;

namespace Content.Shared._WG.Psionics.Machines;

/// <summary>Guns that refuse to fire for a while: ballistics jam, energy weapons flicker dead.</summary>
public sealed partial class WGPsionicJamSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    private static readonly TimeSpan ClickGap = TimeSpan.FromSeconds(0.6);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPsionicJammedComponent, ShotAttemptedEvent>(OnShotAttempted);
    }

    /// <summary>Jams a gun for this long, or longer if it is already jammed.</summary>
    public void Jam(EntityUid gun, TimeSpan time, bool energy)
    {
        if (!HasComp<GunComponent>(gun) || time <= TimeSpan.Zero)
            return;

        var jam = EnsureComp<WGPsionicJammedComponent>(gun);
        var until = _timing.CurTime + time;
        if (until > jam.Until)
            jam.Until = until;

        jam.Energy |= energy;
        Dirty(gun, jam);
    }

    /// <summary>Whether a gun refuses to fire now.</summary>
    public bool IsJammed(EntityUid gun)
    {
        return TryComp<WGPsionicJammedComponent>(gun, out var jam) && _timing.CurTime < jam.Until;
    }

    private void OnShotAttempted(Entity<WGPsionicJammedComponent> ent, ref ShotAttemptedEvent args)
    {
        var now = _timing.CurTime;
        if (now >= ent.Comp.Until)
            return;

        args.Cancel();
        if (now < ent.Comp.NextClick)
            return;

        ent.Comp.NextClick = now + ClickGap;
        _audio.PlayPredicted(args.Used.Comp.SoundEmpty, ent, args.User);
        _popup.PopupClient(Loc.GetString(ent.Comp.Energy ? "wg-psionics-jam-dead" : "wg-psionics-jam-stuck"), ent, args.User);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (!_net.IsServer)
            return;

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<WGPsionicJammedComponent>();
        while (query.MoveNext(out var uid, out var jam))
        {
            if (now >= jam.Until)
                RemCompDeferred<WGPsionicJammedComponent>(uid);
        }
    }
}
