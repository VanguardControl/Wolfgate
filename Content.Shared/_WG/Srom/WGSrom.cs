using Content.Shared.Actions;
using Robust.Shared.Configuration;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Srom;

/// <summary>Local playtest switches. The feature is opt-in on servers.</summary>
[CVarDefs]
public sealed class WGSromCVars
{
    public static readonly CVarDef<bool> Enabled = CVarDef.Create("wg.srom.enabled", false, CVar.SERVERONLY);
#if DEBUG
    public static readonly CVarDef<bool> Rehearsal = CVarDef.Create("wg.srom.rehearsal", false, CVar.SERVERONLY);
    public static readonly CVarDef<bool> Capture = CVarDef.Create("wg.srom.capture", false, CVar.CLIENTONLY);
#endif
}

/// <summary>Only the temporary avatar gets the dream controls.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGSromAvatarComponent : Component;

[Serializable, NetSerializable]
public enum WGSromVisual : byte { Form, Petals, Heart, Still }

/// <summary>The server supplies a pearl's ripples or a visitor's two frozen colours.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGSromKeepsakeComponent : Component;

/// <summary>Forms are cosmetic and have the same movement and collision.</summary>
[Serializable, NetSerializable]
public enum WGSromForm : byte { Ray, Bell, Moth }

public sealed partial class WGSromWakeEvent : InstantActionEvent;
public sealed partial class WGSromChangeEvent : InstantActionEvent;
public sealed partial class WGSromTideEvent : InstantActionEvent;

/// <summary>Only the host can alter the pool. The action supplies the brush.</summary>
public sealed partial class WGSromShapeEvent : WorldTargetActionEvent
{
    [DataField]
    public WGSromBrush Brush;
}

public enum WGSromBrush : byte { Lotus, Willow, Lantern, Erase, Pearl, Bloom, Place }
