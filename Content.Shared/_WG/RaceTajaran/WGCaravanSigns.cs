using Content.Shared.DoAfter;
using Robust.Shared.GameStates;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceTajaran;

/// <summary>One of the fixed signs a caravan scratches for the next. There is no free text.</summary>
[Prototype("wgCaravanSign")]
public sealed partial class WGCaravanSignPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>What the sign means, on the menu and to whoever can read it.</summary>
    [DataField(required: true)]
    public LocId Name;

    /// <summary>The scratches: a state of <see cref="WGScratchedSurfaceComponent.Sprite"/>.</summary>
    [DataField(required: true)]
    public string State = string.Empty;

    /// <summary>Its place on the menu.</summary>
    [DataField]
    public int Order;
}

/// <summary>A wall, rock or door with a sign scratched in it. The sign goes with the surface and is never saved.</summary>
[RegisterComponent, NetworkedComponent, UnsavedComponent, AutoGenerateComponentState(true)]
public sealed partial class WGScratchedSurfaceComponent : Component
{
    public const string Sprite = "Effects/crayondecals.rsi";

    [ViewVariables, AutoNetworkedField]
    public ProtoId<WGCaravanSignPrototype> Sign;

    /// <summary>Server: the maker's clan name, or null if they left the sign unsigned.</summary>
    [ViewVariables]
    public string? Clan;

    /// <summary>Server: the player who made it, for admins only.</summary>
    [ViewVariables]
    public NetUserId? Maker;

    [ViewVariables]
    public TimeSpan MadeAt;

    /// <summary>Server: the maker's list of signs, oldest first, that this one is on.</summary>
    public List<EntityUid>? MakersSigns;
}

/// <summary>Raised on the scratcher when the sign is done.</summary>
[Serializable, NetSerializable]
public sealed partial class WGScratchSignDoAfterEvent : SimpleDoAfterEvent
{
    [DataField]
    public ProtoId<WGCaravanSignPrototype> Sign;

    private WGScratchSignDoAfterEvent()
    {
    }

    public WGScratchSignDoAfterEvent(ProtoId<WGCaravanSignPrototype> sign)
    {
        Sign = sign;
    }
}

/// <summary>Raised on the surface when its sign has been rubbed out or welded over.</summary>
[Serializable, NetSerializable]
public sealed partial class WGRemoveSignDoAfterEvent : SimpleDoAfterEvent;