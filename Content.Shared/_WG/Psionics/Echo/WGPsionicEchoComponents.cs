using System.Numerics;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Psionics.Echo;

/// <summary>Visual, auditory and hand effects of Dread, sent only to the target.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGPsionicDreadComponent : Component
{
    public override bool SendOnlyToOwner => true;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField]
    public TimeSpan Start;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField]
    public TimeSpan Until;

    /// <summary>Multiplies the spread of every gun they shoot.</summary>
    [DataField, AutoNetworkedField]
    public float Spread = 3f;

    /// <summary>The widest a shaking hand throws a shot, in degrees.</summary>
    [DataField]
    public float MaxAngle = 35f;

    /// <summary>The heartbeat only they hear.</summary>
    [ViewVariables]
    public EntityUid? Heartbeat;

    /// <summary>How many of the things that come to them have come.</summary>
    [ViewVariables]
    public int Moment;
}

/// <summary>An Angler: called up out of the Undertow and bound to one psion. Its eye is drawn in their colour.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class WGPsionicAnglerComponent : Component
{
    [DataField, AutoNetworkedField]
    public Color Colour = WGPsionics.FieldBlue;

    /// <summary>The psion it is bound to.</summary>
    [ViewVariables]
    public EntityUid? Psion;

    [ViewVariables]
    public TimeSpan Until;

    /// <summary>When the offer to ghosts is withdrawn and the NPC keeps it.</summary>
    [ViewVariables]
    public TimeSpan OfferUntil;

    [ViewVariables]
    public bool Offered = true;

    /// <summary>Until when a strike has shown it to everyone.</summary>
    [ViewVariables]
    public TimeSpan? RevealedUntil;

    /// <summary>How far it may stray from its psion before it is brought back.</summary>
    [DataField]
    public float Leash = 15f;

    [DataField]
    public float RevealSeconds = 5f;

    [DataField]
    public float HushSeconds = 5f;
}

/// <summary>Sprite layers of the Angler.</summary>
public enum WGPsionicAnglerLayers : byte
{
    Eye,
}

/// <summary>How a mind looks to Read.</summary>
[Serializable, NetSerializable]
public enum WGPsionicMindState : byte
{
    Calm,
    Afraid,
    Hurt,
    Dying,
}

/// <summary>
/// One mind as a reading psion sees it. <see cref="Marked"/> is the one they are reading, wherever it is: <see cref="Harm"/>
/// while it means harm, and <see cref="Meant"/> where the one it struck at is, or its own place if it has struck at nobody.
/// </summary>
[Serializable, NetSerializable]
public readonly record struct WGPsionicMindLight(NetEntity Map, Vector2 Position, WGPsionicMindState State, bool Marked, bool Harm, Vector2 Meant);

/// <summary>The minds a psion sees, sent to them alone a few times a second: all of them while they Look, or else the one they read.</summary>
[Serializable, NetSerializable]
public sealed class WGPsionicReadSightEvent(List<WGPsionicMindLight> minds) : EntityEventArgs
{
    public readonly List<WGPsionicMindLight> Minds = minds;
}
