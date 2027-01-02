using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Cathedral.Nave;

/// <summary>How far the fight in the nave has got.</summary>
[Serializable, NetSerializable]
public enum WGVerse : byte
{
    /// <summary>It conducts, and minds nobody.</summary>
    Conducting,

    /// <summary>Some of those in the pews have stood up, from both sides.</summary>
    First,

    /// <summary>One hand has given. That side sits, and the other does the work of two.</summary>
    Second,

    /// <summary>Both have. Everyone sits again as they did, and it has turned round.</summary>
    Last,
}

/// <summary>The Precentor, who leads the choir. It has no health of its own; each hand takes so much damage.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGPrecentorComponent : Component
{
    [DataField, AutoNetworkedField]
    public WGVerse Verse;

    /// <summary>Which of its sleeves hang empty.</summary>
    [DataField, AutoNetworkedField]
    public bool LeftGone;

    [DataField, AutoNetworkedField]
    public bool RightGone;

    /// <summary>Which hands somebody has hummed to. They stay held out, and give at the next stroke whether anybody looks or not.</summary>
    [DataField, AutoNetworkedField]
    public bool LeftSoothed;

    [DataField, AutoNetworkedField]
    public bool RightSoothed;

    /// <summary>Whose robe it was, before it was this.</summary>
    [DataField]
    public string Name = string.Empty;

    /// <summary>Somebody has had the key of the Reliquary off its belt.</summary>
    [ViewVariables]
    public bool KeyTaken;

    /// <summary>What a hand takes, or the robe once both are gone.</summary>
    [DataField]
    public float Strength = 800f;

    /// <summary>What each hand has had so far, and the robe. Only the server knows.</summary>
    [ViewVariables]
    public float Left, Right, Robe;

    /// <summary>Seconds of this stroke that somebody has looked at it.</summary>
    [ViewVariables]
    public float Seen;

    /// <summary>Something has given in this stroke already.</summary>
    [ViewVariables]
    public bool Gave;

    /// <summary>What gave in this stroke had been hummed to: nobody is called for it.</summary>
    [ViewVariables]
    public bool Calm;

    /// <summary>Somebody has come in on their turn in the last verse: it falls by itself at the next stroke.</summary>
    [ViewVariables]
    public bool Ending;

    /// <summary>When anybody was last in the nave with it.</summary>
    [ViewVariables]
    public TimeSpan Company;

    /// <summary>What a hand has had, as the fight is seen from the pews.</summary>
    public bool Gone(bool left) => left ? LeftGone : RightGone;

    /// <summary>Whether there is nothing left to do about a hand: it has given, or will at the next stroke.</summary>
    public bool Done(bool left) => Gone(left) || (left ? LeftSoothed : RightSoothed);
}
