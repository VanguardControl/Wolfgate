using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Roles;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.Cathedral.People;

/// <summary>One of the people of a place who are all somebody: their looks, and what they wear when.</summary>
[Prototype("wgFolk")]
public sealed partial class WGFolkPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>Their looks as they are sung, hair and all.</summary>
    [DataField(required: true)]
    public ProtoId<HumanoidProfilePrototype> Profile;

    /// <summary>The robe and hood they wear as it is.</summary>
    [DataField(required: true)]
    public ProtoId<StartingGearPrototype> Robe;

    /// <summary>What they have with them besides when they walk the roads. It goes where the robe and hood would be, if it is for the same place.</summary>
    [DataField]
    public ProtoId<StartingGearPrototype>? Road;

    /// <summary>Their best, as it is sung.</summary>
    [DataField(required: true)]
    public ProtoId<StartingGearPrototype> Best;

    /// <summary>What they worked in, as they stand in the close.</summary>
    [DataField(required: true)]
    public ProtoId<StartingGearPrototype> Work;

    /// <summary>Pixels they sit higher than the least of them.</summary>
    [DataField]
    public int Lift;

    /// <summary>Pixels their head hangs while they are asleep in a pew.</summary>
    [DataField]
    public int Bow;

    /// <summary>They sit with the hood back, since it would leave nothing of their face to be seen.</summary>
    [DataField]
    public bool Bare;
}

/// <summary>All the people of a place, each of them known by their number in the list.</summary>
[Prototype("wgFolkSet")]
public sealed partial class WGFolkSetPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>In an order in which those who end up beside each other don't look alike.</summary>
    [DataField(required: true)]
    public List<ProtoId<WGFolkPrototype>> Folk = new();
}
