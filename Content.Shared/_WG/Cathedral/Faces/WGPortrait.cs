using Content.Shared._WG.RoundSetup;
using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Cathedral.Faces;

/// <summary>The window a portrait is looked at in.</summary>
[Serializable, NetSerializable]
public enum WGPortraitUiKey : byte
{
    Key,
}

/// <summary>Which of the painted heads is in the frame on the wall.</summary>
[Serializable, NetSerializable]
public enum WGPortraitVisuals : byte
{
    Face,
}

/// <summary>What a portrait shows: a look, a name and whether they were masked. The look is null and the name empty if unknown.</summary>
[Serializable, NetSerializable]
public sealed class WGPortraitState(WGCrewPortrait? look, string name, bool masked) : BoundUserInterfaceState
{
    public readonly WGCrewPortrait? Look = look;
    public readonly string Name = name;
    public readonly bool Masked = masked;
}

/// <summary>A portrait has been taken off its wall.</summary>
[Serializable, NetSerializable]
public sealed partial class WGTakePortraitDoAfterEvent : SimpleDoAfterEvent;
