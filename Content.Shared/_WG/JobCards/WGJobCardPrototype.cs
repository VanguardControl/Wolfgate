using Content.Shared.Access;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.Roles;
using Content.Shared.StatusIcon;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.JobCards;

/// <summary>A job inside a role, picked in the loadout as an ID card. It lays its own title, picture and doors over the role's.</summary>
[Prototype("wgJobCard")]
public sealed partial class WGJobCardPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = string.Empty;

    /// <summary>The role (job prototype) that takes the slot, and that this card is locked to.</summary>
    [DataField(required: true)]
    public ProtoId<JobPrototype> Role;

    /// <summary>The loadout that picks this card.</summary>
    [DataField(required: true)]
    public ProtoId<LoadoutPrototype> Loadout;

    /// <summary>Job title on the card, the records, the crew lists and the arrival message.</summary>
    [DataField(required: true)]
    public LocId Title;

    /// <summary>Job icon on the card, the records and the crew lists.</summary>
    [DataField(required: true)]
    public ProtoId<JobIconPrototype> Icon;

    /// <summary>Doors this card opens on top of the role's.</summary>
    [DataField]
    public List<ProtoId<AccessLevelPrototype>> Access = new();

    /// <summary>Tools of the job, handed out after the role's starting gear.</summary>
    [DataField]
    public ProtoId<StartingGearPrototype>? Gear;

    /// <summary>Whether it draws the role's salary. False for an off-duty card.</summary>
    [DataField]
    public bool Paid = true;
}
