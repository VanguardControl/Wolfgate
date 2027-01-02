using Robust.Shared.Random;
using System.Linq;
using Content.Server._WG.Cathedral.Chapels;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.Nave;
using Content.Server._WG.Cathedral.World;
using Content.Shared._WG.Cathedral.Nave;
using Content.Shared._WG.Cathedral.World;
using Content.Shared._WG.Lattice;
using Content.Shared.Interaction;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Robust.Shared.Audio;
using Robust.Shared.Player;

namespace Content.Server._WG.Cathedral;

/// <summary>The hymn, which keeps the congregation asleep until its pipes are broken, and the great bell.</summary>
public sealed partial class WGCathedralSystem
{
    private static readonly SoundSpecifier BellSound = new SoundCollectionSpecifier("ChurchBell");
    private TimeSpan _nextRites;

    private void InitializeRites()
    {
        SubscribeLocalEvent<WGCathedralBellComponent, InteractHandEvent>(OnBellRung);
        SubscribeLocalEvent<WGPrecentorFellEvent>(OnPrecentorFell);
        SubscribeLocalEvent<WGCathedralPhaseEvent>(OnHymnPhase);
    }

    private void UpdateRites(TimeSpan now)
    {
        if (now < _nextRites)
            return;

        _nextRites = now + TimeSpan.FromSeconds(2);
        var cathedrals = EntityQueryEnumerator<WGCathedralGridComponent>();
        while (cathedrals.MoveNext(out var grid, out var cathedral))
        {
            // Its organ is not in yet.
            if (TryComp<WGCathedralLandComponent>(grid, out var land) && !land.Built)
                continue;

            if (!cathedral.Silenced && !HymnSounds(grid))
                Silence((grid, cathedral));
        }
    }

    /// <summary>Whether anything still sings on the grid: the Throat, or any pipe.</summary>
    private bool HymnSounds(EntityUid grid)
    {
        var pipes = EntityQueryEnumerator<WGCathedralPipeComponent, TransformComponent>();
        while (pipes.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.GridUid == grid && !TerminatingOrDeleted(uid))
                return true;
        }

        return false;
    }

    /// <summary>With nobody to lead it there is no hymn, whatever pipes still stand.</summary>
    private void OnPrecentorFell(ref WGPrecentorFellEvent args)
    {
        if (TryComp<WGCathedralGridComponent>(args.Ground, out var grid))
            grid.Silenced = true;
    }

    /// <summary>Under, they begin again, if there is anything left to play it on.</summary>
    private void OnHymnPhase(ref WGCathedralPhaseEvent args)
    {
        if (args.World.Comp.Phase != WGCathedralPhase.Under || args.From == WGCathedralPhase.Tolling || !_world.TryGetGround(out var ground))
            return;

        if (TryComp<WGCathedralGridComponent>(ground, out var grid))
            grid.Silenced = !HymnSounds(ground.Value);
    }

    /// <summary>The hymn stops. The Precentor sees to it; where there is none, every congregant on the grid stands up as Remade.</summary>
    private void Silence(Entity<WGCathedralGridComponent> grid)
    {
        grid.Comp.Silenced = true;
        if (_precentor.HymnStops(grid))
            return;

        var congregants = EntityQueryEnumerator<WGCathedralCongregantComponent, TransformComponent>();
        var risen = 0;
        while (congregants.MoveNext(out var uid, out var congregant, out var xform))
        {
            if (xform.GridUid != grid.Owner || congregant.Rises.Count == 0)
                continue;

            SpawnAtPosition(_random.Pick(congregant.Rises), xform.Coordinates);
            QueueDel(uid);
            risen++;
        }

        foreach (var (session, mob) in PlayersOn(grid))
            _popup.PopupEntity(Loc.GetString("wg-cathedral-hymn-stops"), mob, session, Shared.Popups.PopupType.LargeCaution);
        Log.Info($"The hymn stopped in {ToPrettyString(grid)}; {risen} congregants stood.");
    }

    private void OnBellRung(Entity<WGCathedralBellComponent> ent, ref InteractHandEvent args)
    {
        var rung = new WGBellRungEvent(ent, args.User);
        RaiseLocalEvent(ref rung);
        if (rung.Handled)
            return;

        var now = _timing.CurTime;
        if (now < ent.Comp.Next)
        {
            _popup.PopupEntity(Loc.GetString("wg-cathedral-bell-still"), ent, args.User);
            return;
        }

        ent.Comp.Next = now + ent.Comp.Cooldown;
        foreach (var (session, mob) in Transform(ent).GridUid is { } grid ? InEarshot(grid) : PlayersInBand(4))
        {
            _audio.PlayGlobal(BellSound, Filter.SinglePlayer(session), false);
            _popup.PopupEntity(Loc.GetString("wg-cathedral-bell-tolls"), mob, session, Shared.Popups.PopupType.Medium);
            _driftMind.Add(mob, ent.Comp.Drift, WGDriftFlavour.Unmooring);
        }
    }
}
