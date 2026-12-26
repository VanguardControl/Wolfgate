using Content.Shared.Damage.Prototypes;
using Content.Shared.Materials;
using Content.Shared.Whitelist;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.Proteans;

/// <summary>
/// What a Protean may eat of a room, what it tells itself when it is hungry and what each material tastes of. Named by
/// <see cref="WGProteanWorkComponent.Appetite"/>. Loose material is not here; that is <see cref="WGProteanDietPrototype"/>.
/// </summary>
[Prototype("wgProteanAppetite")]
public sealed partial class WGProteanAppetitePrototype : IPrototype
{
    /// <inheritdoc/>
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>The furniture on the menu; the first dish that matches is what a thing is.</summary>
    [DataField(required: true)]
    public List<WGProteanDish> Dishes = new();

    /// <summary>Never eaten, nor anything that inherits from one of these.</summary>
    [DataField]
    public List<EntProtoId> Never = new();

    /// <summary>Never eaten while it has any of these.</summary>
    [DataField]
    public EntityWhitelist? NeverWith;

    /// <summary>What it thinks of on seeing something near.</summary>
    [DataField]
    public List<WGProteanCraving> Cravings = new();

    /// <summary>What it thinks of with nothing worth a thought near.</summary>
    [DataField]
    public List<LocId> Idle = new();

    /// <summary>What each material tastes of the first time.</summary>
    [DataField]
    public Dictionary<ProtoId<MaterialPrototype>, LocId> Tastes = new();
}

/// <summary>A kind of furniture a Protean may eat, and what it is made of.</summary>
[DataDefinition]
public sealed partial class WGProteanDish
{
    /// <summary>These prototypes and everything that inherits from them; abstract ones count.</summary>
    [DataField(required: true)]
    public List<EntProtoId> Families = new();

    /// <summary>Only while it takes damage as one of these does, which tells a wooden table from a steel one.</summary>
    [DataField]
    public List<ProtoId<DamageModifierSetPrototype>> DamageSets = new();

    /// <summary>Only while it has any of these.</summary>
    [DataField]
    public EntityWhitelist? With;

    /// <summary>Material units in the whole thing, eaten at the diet's rates. A sheet is 100.</summary>
    [DataField(required: true)]
    public Dictionary<ProtoId<MaterialPrototype>, int> Materials = new();
}

/// <summary>Something a hungry Protean eyes, and what it thinks about it.</summary>
[DataDefinition]
public sealed partial class WGProteanCraving
{
    /// <summary>These prototypes and everything that inherits from them.</summary>
    [DataField]
    public List<EntProtoId> Families = new();

    /// <summary>Or anything with any of these.</summary>
    [DataField]
    public EntityWhitelist? With;

    /// <summary>Told to the Protean alone; <c>$thing</c> is what it is looking at.</summary>
    [DataField(required: true)]
    public LocId Line;
}
