using Content.Shared.Instruments;
using Robust.Shared.Audio.Midi;
using Robust.Shared.Player;

namespace Content.Server.Instruments;

/// <summary>What the Shard has of an instrument: the notes as they are played, and a way to have one play by itself.</summary>
public sealed partial class InstrumentSystem
{
    /// <summary>Tells of notes that have been passed on to those who hear them.</summary>
    private void WgPlayed(EntityUid uid, EntityUid player, RobustMidiEvent[] notes)
    {
        var played = new WGNotesPlayedEvent(uid, player, notes);
        RaiseLocalEvent(ref played);
    }

    /// <summary>Has one instrument sound as another does.</summary>
    public void WgTune(Entity<InstrumentComponent?> ent, InstrumentComponent like)
    {
        if (!Resolve(ent, ref ent.Comp))
            return;

        ent.Comp.InstrumentProgram = like.InstrumentProgram;
        ent.Comp.InstrumentBank = like.InstrumentBank;
        ent.Comp.AllowPercussion = like.AllowPercussion;
        ent.Comp.AllowProgramChange = like.AllowProgramChange;
        ent.Comp.MinVolume = like.MinVolume;
        ent.Comp.FilteredChannels.SetAll(false);
        ent.Comp.FilteredChannels.Or(like.FilteredChannels);
        Dirty(ent, ent.Comp);
    }

    /// <summary>Has an instrument that nobody holds play, or stop.</summary>
    public void WgPlay(Entity<InstrumentComponent?> ent, bool playing)
    {
        if (!Resolve(ent, ref ent.Comp) || ent.Comp.Playing == playing)
            return;

        ent.Comp.Playing = playing;
        Dirty(ent, ent.Comp);
        if (!playing)
            RaiseNetworkEvent(new InstrumentStopMidiEvent(GetNetEntity(ent)), Filter.Pvs(ent, entityManager: EntityManager));
    }

    /// <summary>Has whoever is near an instrument that nobody holds hear these notes from it.</summary>
    public void WgSend(EntityUid uid, RobustMidiEvent[] notes)
    {
        RaiseNetworkEvent(new InstrumentMidiEventEvent(GetNetEntity(uid), notes), Filter.Pvs(uid, entityManager: EntityManager));
    }
}

/// <summary>Raised broadcast when somebody has played notes on an instrument.</summary>
[ByRefEvent]
public readonly record struct WGNotesPlayedEvent(EntityUid Instrument, EntityUid Player, RobustMidiEvent[] Notes);
