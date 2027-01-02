using System.Linq;
using Content.Server._WG.Psionics.Hooks;
using Content.Shared._WG.Psionics.Echo;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Popups;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.Psionics.Echo;

/// <summary>
/// Dread on the server: what they hold falls, their aim shakes, and they hear their own heart, and then something that isn't
/// theirs. The rest is drawn on their own client. Bodies and senses, never minds: nothing here moves them or speaks for them.
/// </summary>
public sealed partial class WGPsionicDreadSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedGunSystem _guns = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private WGPsionicChatHooks _chat = default!;

    private static readonly SoundSpecifier Heartbeat = new SoundPathSpecifier("/Audio/_WG/Remade/dread/menace_heart_beat.ogg");

    /// <summary>What comes to them while it lasts, and how many seconds in. Nobody else hears or reads any of it.</summary>
    private static readonly Moment[] Moments =
    {
        new(0f, "wg-psionics-dread-begin", "menace_wail.ogg", 6f, PopupType.LargeCaution),
        new(4.5f, "wg-psionics-dread-behind", "voice_turn_around_1.ogg", 10f, PopupType.MediumCaution, Behind: true),
        new(9.5f, "wg-psionics-dread-name", "whisper_back_1.ogg", 12f, PopupType.MediumCaution),
        new(14.5f, "wg-psionics-dread-close", "menace_growl_1.ogg", 8f, PopupType.LargeCaution),
    };

    private static readonly SoundSpecifier Leaving = new SoundPathSpecifier("/Audio/_WG/Remade/betrayal/breath_1.ogg");
    private static readonly Color Cold = Color.FromHex("#9fb0c8");

    /// <summary>How far behind them a voice behind them is.</summary>
    private const float BehindBy = 1.5f;

    private readonly List<EntityUid> _ending = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPsionicDreadComponent, ComponentShutdown>(OnShutdown);
    }

    /// <summary>Puts someone under Dread for this long, or lengthens it.</summary>
    public void Dread(EntityUid uid, TimeSpan time)
    {
        var now = _timing.CurTime;
        var fresh = !HasComp<WGPsionicDreadComponent>(uid);
        var dread = EnsureComp<WGPsionicDreadComponent>(uid);
        if (fresh)
            dread.Start = now;

        dread.Until = now + time;
        Dirty(uid, dread);

        foreach (var held in _hands.EnumerateHeld(uid).ToList())
        {
            _hands.TryDrop(uid, held, checkActionBlocker: false);
        }

        if (!fresh)
            return;

        dread.Heartbeat = _audio.PlayGlobal(Heartbeat, uid, AudioParams.Default.WithLoop(true).WithVolume(4f))?.Entity;
        Come((uid, dread), now);
    }

    /// <summary>Whatever is due comes to them: a sound, and words.</summary>
    private void Come(Entity<WGPsionicDreadComponent> ent, TimeSpan now)
    {
        while (ent.Comp.Moment < Moments.Length && now - ent.Comp.Start >= TimeSpan.FromSeconds(Moments[ent.Comp.Moment].Seconds))
        {
            var moment = Moments[ent.Comp.Moment++];
            var sound = new SoundPathSpecifier($"/Audio/_WG/Remade/dread/{moment.Sound}");
            var level = AudioParams.Default.WithVolume(moment.Volume);
            if (moment.Behind)
            {
                var behind = Transform(ent).Coordinates.Offset(-Transform(ent).LocalRotation.ToWorldVec() * BehindBy);
                _audio.PlayStatic(sound, Filter.Entities(ent), behind, false, level);
            }
            else
                _audio.PlayGlobal(sound, ent, level);

            _chat.PrivateOver(ent, ent, Loc.GetString(moment.Words, ("name", Name(ent))), Cold, moment.Size);
        }
    }

    public bool IsDreading(EntityUid uid)
    {
        return HasComp<WGPsionicDreadComponent>(uid);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        _ending.Clear();
        var query = EntityQueryEnumerator<WGPsionicDreadComponent>();
        while (query.MoveNext(out var uid, out var dread))
        {
            if (now >= dread.Until)
                _ending.Add(uid);
            else
                Come((uid, dread), now);
        }

        foreach (var uid in _ending)
        {
            RemComp<WGPsionicDreadComponent>(uid);
            _audio.PlayGlobal(Leaving, uid);
            _chat.PrivateOver(uid, uid, Loc.GetString("wg-psionics-dread-end"), Cold);
        }
    }

    /// <summary>One thing that happens to somebody under Dread.</summary>
    private readonly record struct Moment(float Seconds, string Words, string Sound, float Volume, PopupType Size, bool Behind = false);

    private void OnShutdown(Entity<WGPsionicDreadComponent> ent, ref ComponentShutdown args)
    {
        _audio.Stop(ent.Comp.Heartbeat);
        if (TerminatingOrDeleted(ent))
            return;

        // Whatever they picked up since steadies again.
        foreach (var held in _hands.EnumerateHeld(ent))
        {
            if (HasComp<GunComponent>(held))
                _guns.RefreshModifiers(held, ent);
        }
    }
}
