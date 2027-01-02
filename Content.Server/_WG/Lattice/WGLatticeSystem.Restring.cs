using System.Numerics;
using Content.Shared._WG.Lattice;
using Robust.Shared.Audio;
using Robust.Shared.Map;

namespace Content.Server._WG.Lattice;

/// <summary>Raising a lost primary anchor again, and undoing the Unstringing, for the Cathedral's Keystone.</summary>
public sealed partial class WGLatticeSystem
{
    private static readonly SoundSpecifier RestringSound = new SoundPathSpecifier("/Audio/_WG/Lattice/drift_pulse.ogg");

    /// <summary>Raises a primary anchor on a dead one's station, with its name and IFF colour. The caller ramps its strength up.</summary>
    public EntityUid RaiseAnchor(EntityUid grid, string coreProto, string coreName, Vector2 local, float strength,
        string stationName, Color? iff)
    {
        var core = SpawnAttachedTo(coreProto, new EntityCoordinates(grid, local));
        _meta.SetEntityName(core, coreName);
        var anchor = EnsureComp<WGLatticeAnchorComponent>(core);
        anchor.Primary = true;
        anchor.Active = true;
        anchor.Strength = strength;
        if (TryComp<WGLatticeAnchorStationComponent>(grid, out var station))
            station.Core = core;

        _meta.SetEntityName(grid, stationName);
        if (iff is { } colour)
            _shuttle.SetIFFColor(grid, colour);

        if (Transform(grid).MapUid is { } map && TryComp<WGLatticeFieldComponent>(map, out var field))
        {
            GatherAnchors(map);
            SyncAnchors((map, field));
            SyncHex((map, field));
        }

        return core;
    }

    /// <summary>Takes up anchors added or changed outside the Lattice, such as a Lantern set down after Tacet.</summary>
    public void RefreshAnchors(EntityUid map)
    {
        if (!TryComp<WGLatticeFieldComponent>(map, out var field))
            return;

        GatherAnchors(map);
        SyncAnchors((map, field));
        SyncHex((map, field));
    }

    /// <summary>Undoes the Unstringing: the holds stop fading and Tacet is called off. False once Tacet has begun.</summary>
    public bool TryRestring(EntityUid map)
    {
        if (!TryComp<WGLatticeFieldComponent>(map, out var field) || !field.Unstrung || field.Tacet)
            return false;

        _fading.Remove(map);
        _unstrungAt.Remove(map);
        _tacetAt.Remove(map);
        _codaAtCentre.Remove(map);
        field.Unstrung = false;
        Dirty(map, field);
        GatherAnchors(map);
        SyncAnchors((map, field));
        SyncHex((map, field));
        Announce("wg-cathedral-restring", "wg-cathedral-restring-title", "wg-cathedral-restring-chip", RestringSound);
        Log.Info($"The Lattice of {ToPrettyString(map)} is restrung.");
        return true;
    }
}
