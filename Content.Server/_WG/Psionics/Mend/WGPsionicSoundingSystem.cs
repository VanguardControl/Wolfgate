using Content.Server._WG.Psionics.Hooks;
using Content.Server._WG.Psionics.Travel;
using Content.Server.Medical;
using Content.Shared._WG.Psionics;
using Content.Shared.MedicalScanner;
using Content.Shared.Mobs;
using Content.Shared.Popups;

namespace Content.Server._WG.Psionics.Mend;

/// <summary>
/// Sounding: a body read with nothing in hand, in the health analyzer's own window and with its own live report, until the
/// psion closes it, goes down or is carried off.
/// </summary>
public sealed partial class WGPsionicSoundingSystem : EntitySystem
{
    [Dependency] private HealthAnalyzerSystem _analyzer = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private WGPsionicBodyHooks _bodies = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPsionicSoundingComponent, WGPsionRemovedEvent>(OnRemoved);
        SubscribeLocalEvent<WGPsionicSoundingComponent, WGPsionicLetGoEvent>(OnLetGo);
        SubscribeLocalEvent<WGPsionicSoundingComponent, MobStateChangedEvent>(OnMobState);
        SubscribeLocalEvent<WGPsionicSoundingComponent, EntParentChangedMessage>(OnParentChanged);
        Subs.BuiEvents<WGPsionicSoundingComponent>(HealthAnalyzerUiKey.Key, subs =>
        {
            subs.Event<BoundUIClosedEvent>(OnClosed);
        });
    }

    /// <summary>Starts reading somebody, in place of whoever the psion was reading. The report goes still past the range.</summary>
    public void Sound(EntityUid psion, EntityUid patient, float range)
    {
        EnsureComp<WGPsionicSoundingComponent>(psion).Patient = patient;
        _analyzer.ScanFrom(psion, patient, range);
        if (patient != psion)
            _popup.PopupEntity(Loc.GetString("wg-psionics-sounding-felt"), patient, patient);
    }

    /// <summary>Ends a reading and closes its window.</summary>
    public void End(EntityUid psion)
    {
        if (RemComp<WGPsionicSoundingComponent>(psion))
            _analyzer.EndScanFrom(psion);
    }

    private void OnClosed(Entity<WGPsionicSoundingComponent> ent, ref BoundUIClosedEvent args)
    {
        End(ent);
    }

    private void OnRemoved(Entity<WGPsionicSoundingComponent> ent, ref WGPsionRemovedEvent args)
    {
        End(ent);
    }

    private void OnLetGo(Entity<WGPsionicSoundingComponent> ent, ref WGPsionicLetGoEvent args)
    {
        End(ent);
    }

    private void OnMobState(Entity<WGPsionicSoundingComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Alive)
            End(ent);
    }

    private void OnParentChanged(Entity<WGPsionicSoundingComponent> ent, ref EntParentChangedMessage args)
    {
        if (!TerminatingOrDeleted(ent) && _bodies.IsCarried(ent))
            End(ent);
    }
}
