using Content.Shared._WG.RaceTajaran;
using Content.Shared.Flash;
using Content.Shared.Overlays;
using Content.Shared.Popups;
using Content.Shared.StatusEffect;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceTajaran;

/// <summary>What a flash costs eyes whose night vision is on, and the color a character picked for them.</summary>
public sealed partial class WGEyeShineSystem : SharedWGEyeShineSystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private StatusEffectsSystem _status = default!;

    private const string Flashed = "Flashed";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGEyeShineComponent, AfterFlashedEvent>(OnFlashed);
        SubscribeLocalEvent<WGEyeShineTintComponent, ComponentStartup>(OnTint);
    }

    private void OnFlashed(Entity<WGEyeShineComponent> ent, ref AfterFlashedEvent args)
    {
        // The event also reaches the one who used the flash.
        if (args.Target != ent.Owner || ent.Comp.FlashMultiplier <= 1f
            || !TryComp<NightVisionComponent>(ent, out var vision) || !vision.Enabled
            || !_status.TryGetTime(ent, Flashed, out var flashed))
            return;

        // A flash that ends inside the last stretch set no new end, and has nothing left to stretch.
        var end = flashed.Value.Item2;
        var left = end - _timing.CurTime;
        if (end <= ent.Comp.ExtendedUntil || left <= TimeSpan.Zero)
            return;

        var extra = left * (ent.Comp.FlashMultiplier - 1f);
        ent.Comp.ExtendedUntil = end + extra;
        _status.TryAddTime(ent, Flashed, extra);
        _popup.PopupEntity(Loc.GetString("wg-eye-shine-flashed"), ent, ent, PopupType.MediumCaution);
    }

    private void OnTint(Entity<WGEyeShineTintComponent> ent, ref ComponentStartup args)
    {
        if (!TryComp<WGEyeShineComponent>(ent, out var eyes))
            return;

        eyes.Color = ent.Comp.Shine;
        Dirty(ent, eyes);

        if (!TryComp<NightVisionComponent>(ent, out var vision))
            return;

        vision.PhosphorColor = ent.Comp.Picture;
        Dirty(ent, vision);
    }
}