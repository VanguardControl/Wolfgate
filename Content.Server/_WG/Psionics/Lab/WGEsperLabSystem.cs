using Content.Server._WG.Noise;
using Content.Server._WG.Psionics.Perception;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Kinesis;
using Content.Shared._WG.Psionics.Lab;
using Content.Shared.Examine;
using Content.Shared.Interaction.Events;
using Content.Shared.Popups;
using Robust.Shared.Configuration;
using Robust.Shared.Timing;

namespace Content.Server._WG.Psionics.Lab;

/// <summary>
/// The Esper lab's small machines: the survey fork, the reservoir gauges, the relay pads' spin and the kinetic
/// balance. Everything visual is polled once a second; nothing here makes noise.
/// </summary>
public sealed partial class WGEsperLabSystem : EntitySystem
{
    [Dependency] private WGNoiseSystem _noise = default!;
    [Dependency] private WGEsperInterferenceSystem _interference = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;

    private static readonly string[] Bands =
        { "wg-esper-fork-silent", "wg-esper-fork-quiet", "wg-esper-fork-murmur", "wg-esper-fork-loud" };

    private float _accumulator;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGSurveyForkComponent, UseInHandEvent>(OnStrike);
        SubscribeLocalEvent<WGSurveyForkComponent, ExaminedEvent>(OnForkExamined);
    }

    private void OnStrike(Entity<WGSurveyForkComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        var now = _timing.CurTime;
        if (now < ent.Comp.Next)
            return;

        ent.Comp.Next = now + ent.Comp.Delay;
        ent.Comp.Reading = Band(_noise.LoudnessAt(_transform.GetMapCoordinates(args.User)));
        ent.Comp.Interference = _interference.Around(args.User, out _);
        // Interference pins the needle, whatever the room sounds like.
        var jammed = ent.Comp.Interference != WGEsperInterferenceLevel.Off;
        _appearance.SetData(ent, WGEsperLabVisuals.Level, jammed ? Bands.Length - 1 : ent.Comp.Reading);
        _popup.PopupEntity(ForkText(ent.Comp, "wg-esper-fork-reading"), args.User, args.User,
            jammed ? PopupType.MediumCaution : PopupType.Small);
    }

    /// <summary>What the fork last read: how loud the room was, and any interference that jams the field there.</summary>
    private string ForkText(WGSurveyForkComponent fork, string key)
    {
        var band = Loc.GetString(Bands[fork.Reading]);
        if (fork.Interference == WGEsperInterferenceLevel.Off)
            return Loc.GetString(key, ("band", band));

        return Loc.GetString($"{key}-interference", ("band", band),
            ("level", Loc.GetString($"wg-esper-interference-name-{WGEsperInterference.Key(fork.Interference)}")));
    }

    /// <summary>The room's band, 0-3, on the same thresholds an Esper feels, with the field taken as whole.</summary>
    public int Band(float loudness)
    {
        var quiet = WGPsionicHolds.Quiet(loudness, _cfg.GetCVar(WGPsionicsCVars.DrawCeiling),
            _cfg.GetCVar(WGPsionicsCVars.SlipFloor));
        return quiet switch
        {
            WGPsionicQuiet.Silent => 0,
            WGPsionicQuiet.Quiet => 1,
            WGPsionicQuiet.Murmur => 2,
            _ => 3,
        };
    }

    private void OnForkExamined(Entity<WGSurveyForkComponent> ent, ref ExaminedEvent args)
    {
        if (ent.Comp.Reading < 0)
            args.PushMarkup(Loc.GetString("wg-esper-fork-unstruck"));
        else
            args.PushMarkup(ForkText(ent.Comp, "wg-esper-fork-last"));
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        _accumulator += frameTime;
        if (_accumulator < 0.5f)
            return;
        _accumulator = 0f;

        var reservoirs = EntityQueryEnumerator<WGTestReservoirComponent, AppearanceComponent>();
        while (reservoirs.MoveNext(out var uid, out var reservoir, out var appearance))
        {
            var level = Math.Clamp((int) MathF.Round(reservoir.Joules / 25000f), 0, 4);
            _appearance.SetData(uid, WGEsperLabVisuals.Level, level, appearance);
        }

        var now = _timing.CurTime;
        var pads = EntityQueryEnumerator<WGRelayPadComponent, AppearanceComponent>();
        while (pads.MoveNext(out var uid, out var pad, out var appearance))
        {
            var spin = WGRelaySpin.Idle;
            if (pad.Partner is { } partner && pad.Until > now && !TerminatingOrDeleted(partner))
                spin = uid.Id < partner.Id ? WGRelaySpin.Up : WGRelaySpin.Down;
            _appearance.SetData(uid, WGEsperLabVisuals.Spin, spin, appearance);
        }

        var balances = EntityQueryEnumerator<WGKineticBalanceComponent, AppearanceComponent>();
        while (balances.MoveNext(out var uid, out var balance, out var appearance))
        {
            if (TryComp<WGPsionicGrippedComponent>(uid, out var gripped))
                _appearance.SetData(uid, WGEsperLabVisuals.Gripped, gripped.Colour, appearance);
            else
                _appearance.RemoveData(uid, WGEsperLabVisuals.Gripped, appearance);
        }
    }
}
