using Content.Shared._NF.Vehicle.Components;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.Nave;
using Content.Shared._WG.Lattice;
using Content.Shared._WG.Modsuits.Modules;
using Content.Shared._WG.Vehicles.Core;
using Content.Shared.Chat.Prototypes;
using Content.Shared.Interaction.Events;
using Content.Shared.Sound.Components;
using Content.Shared.Speech.Muting;
using Content.Shared.Vehicle;
using Content.Shared.Vehicle.Components;
using Content.Shared.Whistle;
using Content.Server._WG.FarCall;
using Content.Server._WG.ShipPa;
using Content.Server._WG.Speech;
using Content.Server._WG.Warcry;
using Content.Server.Chat.Systems;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Cathedral.News;

/// <summary>There is a part where you join in: whoever hums while the tune is theirs has said the right thing.</summary>
public sealed partial class WGCathedralNewsSystem
{
    private static readonly ProtoId<EmotePrototype> Hum = "WGHum";

    /// <summary>What is as loud as a scream.</summary>
    private static readonly HashSet<ProtoId<EmotePrototype>> Screams = new() { "Scream", "Howl", "Awoo" };

    private void OnEmote(Entity<WGCathedralVisitorComponent> ent, ref EmoteEvent args)
    {
        if (Screams.Contains(args.Emote.ID))
            Shrill(ent);

        _uncanny.GiveBack(ent, args.Emote.ID);
        // From somebody without a voice any sign they make on their turn is a hum.
        if (args.Emote.ID == Hum || args.Emote.Category == EmoteCategory.Hands && HasComp<MutedComponent>(ent))
            ComesIn(ent);
    }

    /// <summary>A scream, a whistle blown or what carries further than either: once in as long as a word counts.</summary>
    private void Shrill(Entity<WGCathedralVisitorComponent> ent, float reach = WGSuspicion.ScreamReach, bool walls = true)
    {
        var now = _timing.CurTime;
        if (now < ent.Comp.Spoke + WordEvery)
            return;

        ent.Comp.Spoke = now;
        Heard(ent, WGSuspicion.Scream, reach, walls);
    }

    /// <summary>A howl is heard as far as a gun, an alarm as a scream is, and a knock on a shell is a word.</summary>
    private void OnFarCalled(ref WGFarCalledEvent args)
    {
        float? carries = args.Range switch
        {
            > WGSuspicion.EngineReach => WGSuspicion.ShotReach,
            >= WGSuspicion.ScreamReach => WGSuspicion.ScreamReach,
            _ => null,
        };
        Sounds(args.Caller, args.Sound, carries);
    }

    private void OnSaidAloud(ref WGSaidAloudEvent args)
    {
        Sounds(args.Source, null);
    }

    private void OnCried(ref WGWarcryRaisedEvent args)
    {
        Sounds(args.Crier, args.Sound, WGSuspicion.ScreamReach);
    }

    private void OnShipHorn(ref WGShipHornEvent args)
    {
        Sounds(args.User, args.Sound, WGSuspicion.ShotReach, walls: false);
    }

    private void OnVehicleHorn(ref WGVehicleHornEvent args)
    {
        Sounds(args.Vehicle, args.Sound, WGSuspicion.EngineReach, walls: false);
    }

    private void OnHonked(HonkActionEvent args)
    {
        if (args.Handled && args.Action.Comp.Container is { } on)
            Sounds(args.Performer, CompOrNull<VehicleComponent>(on)?.HornSound ?? CompOrNull<VehicleHornComponent>(on)?.HornSound);
    }

    private void OnUsed(UseInHandEvent args)
    {
        if (!_hands.TryGetActiveItem(args.User, out var item) || CompOrNull<EmitSoundOnUseComponent>(item)?.Sound is not { } sound)
            return;

        // Pens, paper and matches make a sound in the hand, and none lying there.
        var whistle = HasComp<WhistleComponent>(item);
        if (whistle || HasComp<EmitSoundOnActivateComponent>(item))
            Sounds(args.User, sound, whistle ? WGSuspicion.ScreamReach : null);
    }

    /// <summary>
    /// A visitor sounds something: a horn or a squeaky toy is a word said aloud, and what carries further, or is sounded on the stroke, a scream.
    /// It is heard again across the world.
    /// </summary>
    private void Sounds(EntityUid from, SoundSpecifier? sound, float? carries = null, bool walls = true)
    {
        if (!TryComp<WGCathedralVisitorComponent>(from, out var visitor))
            return;

        if (carries != null || _stroke.Held && !visitor.Quiet)
            Shrill((from, visitor), carries ?? WGSuspicion.ScreamReach, walls);
        else
            Aloud((from, visitor));

        if (sound != null)
            _canon.Repeat(_transform.GetMapCoordinates(from), sound, 0f);
    }

    /// <summary>A visitor makes themselves heard in a voice that isn't their own: it counts as a word said aloud, once in a while.</summary>
    public void Aloud(Entity<WGCathedralVisitorComponent> ent, float? reach = null)
    {
        var now = _timing.CurTime;
        if (now < ent.Comp.Spoke + WordEvery)
            return;

        ent.Comp.Spoke = now;
        Heard(ent, _feasts.On?.Word ?? WGSuspicion.Word, reach ?? WordCarries(ent));
    }

    /// <summary>Tiles from which a word of somebody's is heard tonight. The megaphone in a suit carries it further.</summary>
    private float WordCarries(EntityUid who)
    {
        return Math.Max(_feasts.On?.WordReach ?? WGSuspicion.WordReach, CompOrNull<ModLoudspeakerActiveComponent>(who)?.Range ?? 0f);
    }

    /// <summary>Has a visitor come in with their part, by voice or on an instrument. False if it isn't theirs now; once in a breath it counts.</summary>
    public bool ComesIn(Entity<WGCathedralVisitorComponent> ent)
    {
        var now = _timing.CurTime;
        var breath = WGCathedralBreath.Count(now);
        if (CompOrNull<WGCathedralPlaceComponent>(ent)?.Part is not { } part || WGCathedralBreath.Turn(now) != part)
            return false;

        if (ent.Comp.Hummed == breath)
            return true;

        ent.Comp.Hummed = breath;
        if (TryComp<WGNaveVisitorComponent>(ent, out var here))
        {
            here.Hummed = breath;
            Dirty(ent, here);
        }

        Heard(ent, RightAnswer, WGSuspicion.WordReach);
        _drift.Add(ent, AnswerDrift, WGDriftFlavour.Unmooring);
        var ev = new WGHummedEvent(ent);
        RaiseLocalEvent(ref ev);
        return true;
    }
}

/// <summary>Raised broadcast when a visitor to the Shard comes in with their own part, on their turn.</summary>
[ByRefEvent]
public readonly record struct WGHummedEvent(EntityUid Mob);
