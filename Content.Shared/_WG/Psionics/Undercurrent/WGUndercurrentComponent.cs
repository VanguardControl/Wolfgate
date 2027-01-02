using System.Numerics;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.Psionics.Undercurrent;

/// <summary>
/// What the Undercurrent is doing to someone right now, for their own screen: who is reaching them, a tint, a
/// feeling, a thread, an urge they may go along with. Sent to its owner only, so no other client learns any of it.
/// </summary>
[RegisterComponent, NetworkedComponent, UnsavedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class WGUndercurrentComponent : Component
{
    public override bool SendOnlyToOwner => true;

    /// <summary>The names of the psions reaching them now, so it is never anonymous.</summary>
    [DataField, AutoNetworkedField]
    public List<string> Reaching = new();

    [DataField, AutoNetworkedField]
    public Color TintColour;

    [DataField, AutoNetworkedField]
    public WGUndercurrentPattern TintPattern;

    /// <summary>The tint's alpha at the very edge of the view.</summary>
    [DataField, AutoNetworkedField]
    public float TintStrength;

    [DataField, AutoNetworkedField, AutoPausedField]
    public TimeSpan TintUntil;

    [DataField, AutoNetworkedField]
    public Color FeelingColour;

    [DataField, AutoNetworkedField, AutoPausedField]
    public TimeSpan FeelingUntil;

    [DataField, AutoNetworkedField]
    public Color ThreadColour;

    /// <summary>Whose way the thread points.</summary>
    [DataField, AutoNetworkedField]
    public string ThreadName = string.Empty;

    /// <summary>Where that psion is, in the world, refreshed about once a second.</summary>
    [DataField, AutoNetworkedField]
    public Vector2 ThreadAt;

    [DataField, AutoNetworkedField]
    public int ThreadMap;

    [DataField, AutoNetworkedField, AutoPausedField]
    public TimeSpan ThreadUntil;

    /// <summary>An urge they may go along with, or ignore.</summary>
    [DataField, AutoNetworkedField]
    public ProtoId<WGUndercurrentOptionPrototype>? Urge;

    [DataField, AutoNetworkedField]
    public string UrgeFrom = string.Empty;

    [DataField, AutoNetworkedField, AutoPausedField]
    public TimeSpan UrgeUntil;

    /// <summary>Whether anything is showing at this moment.</summary>
    public bool Active(TimeSpan now)
    {
        return Reaching.Count > 0 || now < TintUntil || now < FeelingUntil || now < ThreadUntil || Urge != null && now < UrgeUntil;
    }
}
