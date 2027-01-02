using Content.Shared.Actions;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Psionics.Perception;

/// <summary>Only public, visible features belong in the cursor classification.</summary>
public enum WGCursorKind : byte { Empty, Person, Loose, Machine, Structure }

/// <summary>Prototype hint for the wheel. The server still decides whether a cast is legal.</summary>
public enum WGPowerContext : byte { Any, Person, Movable, Equipment, Fixture, Point, Instrument }

/// <summary>Action to toggle one of the owner's two Esper interfaces, independent of casting.</summary>
public sealed partial class WGOpenEsperActionEvent : InstantActionEvent
{
    /// <summary>Shuts the Esper's eyes, instead of opening the window.</summary>
    [DataField]
    public bool Eyes;
}

/// <summary>Tells an Esper's client which of the two to toggle.</summary>
[Serializable, NetSerializable]
public sealed class WGOpenEsperEvent(bool eyes) : EntityEventArgs
{
    public readonly bool Eyes = eyes;
}

/// <summary>Each bit has one visual cue. Local exposure and pain are never contacts.</summary>
[Flags, Serializable, NetSerializable]
public enum WGFieldBand : byte
{
    None = 0,
    Heat = 1,
    Power = 2,
    Magnetic = 4,
    Damage = 8,
    Critical = 16,
    Vibration = 32,
    All = Heat | Power | Magnetic | Damage | Critical | Vibration,
}

/// <summary>
/// Only visible public fixtures. Their client transforms follow moving ships. <paramref name="Strength"/> is its
/// <see cref="WGFieldSignature"/> step, 0 when nothing passes through it.
/// </summary>
[Serializable, NetSerializable]
public readonly record struct WGFieldContact(NetEntity Target, WGFieldBand Bands, byte Strength);

/// <summary>A short-lived observation sent only to the active observer.</summary>
[Serializable, NetSerializable]
public sealed class WGFieldSample : EntityEventArgs
{
    public NetEntity Owner;
    public NetEntity Map;
    public List<WGFieldContact> Contacts = new();
    public int? AirCelsius;
    public int? Pressure;
    public int? Radiation;
    public int? Pain;
    public int Airborne;
    public bool Radio;
    public bool Sheltered;

    /// <summary>Ambient interference for the panel. No private pain or raw sensor data leaves the player.</summary>
    public int Background;
    public int Interference;
}

/// <summary>Shared, deterministic rules for field readings and cursor hints.</summary>
public static class WGPerception
{
    public const float Radius = 6f;
    public const int ContactLimit = 16;

    /// <summary>Context never inspects another character's private state or consent.</summary>
    public static bool Matches(WGPowerContext hint, WGCursorKind kind)
    {
        if (kind == WGCursorKind.Empty || hint == WGPowerContext.Any)
            return true;

        return hint switch
        {
            WGPowerContext.Instrument => kind == WGCursorKind.Loose,
            WGPowerContext.Person => kind == WGCursorKind.Person,
            WGPowerContext.Movable => kind is WGCursorKind.Person or WGCursorKind.Loose,
            WGPowerContext.Equipment => kind is WGCursorKind.Machine or WGCursorKind.Loose,
            WGPowerContext.Fixture => kind is WGCursorKind.Machine or WGCursorKind.Structure,
            // A spot can be aimed at whatever stands on it, and casts aim after the wheel anyway.
            WGPowerContext.Point => true,
            _ => false,
        };
    }

    /// <summary>
    /// Each source family contributes once. More machines on the same circuit cannot flood the meter; only the
    /// strongest of them counts.
    /// </summary>
    public static int Background(int airborne, int? radiation, bool radio, WGFieldBand bands, byte strength = 3)
    {
        var value = Math.Clamp(airborne, 0, 100) + Math.Clamp(radiation ?? 0, 0, 4) * 10;
        if (radio)
            value += 12;
        var circuit = (bands & WGFieldBand.Power) != 0 ? 2 + 2 * Math.Min(strength, WGFieldSignature.Steps) : 0;
        value += (bands & WGFieldBand.Magnetic) != 0 ? Math.Max(circuit, 8) : circuit;
        if ((bands & WGFieldBand.Heat) != 0)
            value += 10;
        if ((bands & WGFieldBand.Vibration) != 0)
            value += 20;
        return Math.Min(100, value);
    }

    /// <summary>Only the owner sees the additional burden of pain.</summary>
    public static int Personal(int background, int? pain)
        => Math.Min(100, background + Math.Clamp(pain ?? 0, 0, 100) / 2);

    /// <summary>Equal capacity, insulated test cells. Cap at 20 kJ and stop at balance.</summary>
    public static int Transfer(int hot, int cold)
    {
        if (hot <= cold || cold < 0 || hot > 100_000)
            return 0;
        return Math.Min(20_000, (hot - cold) / 2);
    }

    /// <summary>Unknown break points have no condition reading.</summary>
    public static WGFieldBand Condition(float damage, float limit)
    {
        if (!float.IsFinite(damage) || !float.IsFinite(limit) || limit <= 0 || damage < limit * 0.25f)
            return WGFieldBand.None;

        return damage >= limit * 0.75f ? WGFieldBand.Critical : WGFieldBand.Damage;
    }

    /// <summary>Only direct item targeting can skip the confirmation click.</summary>
    public static bool QuickItem(WGPsionicPowerPrototype power, WGCursorKind kind, bool armed, int holds)
    {
        return power.QuickItem && kind == WGCursorKind.Loose && !armed && holds >= power.Cost
            && !power.Hostile && !power.NeedsMind && power.Consent == null
            && !power.SpendsAll && !power.SpendsAllOnSpot && power.Page == WGPsionicPage.Power;
    }
}
