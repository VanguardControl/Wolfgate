using Content.Shared._WG.RoundSetup;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Cathedral.Faces;

/// <summary>Somebody as the Shard has them.</summary>
public sealed class WGFace
{
    /// <summary>The player, if the Shard has met them this round, and the name they went by.</summary>
    public NetUserId? User;
    public required string Name;

    /// <summary>How they look without their gear; null if it was never seen.</summary>
    public WGCrewPortrait? Look;

    /// <summary>They had something over their face when it last had to do with them, and it knows nobody by that.</summary>
    public bool Masked;

    /// <summary>It has their name from somewhere else than their own mouth: off a page, or from an earlier round.</summary>
    public bool Named;

    /// <summary>What it holds against them.</summary>
    public float Points;
}

/// <summary>A picture of somebody the Shard knows by sight: on a wall, or off it.</summary>
[RegisterComponent, Access(typeof(WGCathedralFacesSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class WGPortraitComponent : Component
{
    [ViewVariables]
    public WGFace? Face;

    /// <summary>What it is once it has been taken down or, if it has been, hung up again.</summary>
    [DataField(required: true)]
    public EntProtoId Becomes;

    /// <summary>It hangs on a wall.</summary>
    [DataField]
    public bool Hangs;

    /// <summary>How many heads there are to choose from.</summary>
    [DataField]
    public int Heads = 6;
}
