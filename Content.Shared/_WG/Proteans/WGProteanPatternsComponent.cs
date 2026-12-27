using Content.Shared._WG.Modsuits;
using Content.Shared.Actions;
using Content.Shared.DoAfter;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Proteans;

/// <summary>The plates a Protean knows, and how it learns and shifts between them. Civilian ones last past the round.</summary>
[RegisterComponent]
public sealed partial class WGProteanPatternsComponent : Component
{
    /// <summary>Patterns it can shift into.</summary>
    [DataField]
    public List<ProtoId<ModPatternPrototype>> Known = new() { "WGPatternStandard" };

    /// <summary>How long absorbing a plating takes.</summary>
    [DataField]
    public TimeSpan LearnTime = TimeSpan.FromSeconds(4);

    /// <summary>How long shifting plates takes.</summary>
    [DataField]
    public TimeSpan ShiftTime = TimeSpan.FromSeconds(3);

    /// <summary>Opens the plate menu.</summary>
    [DataField]
    public EntProtoId ShiftAction = "ActionWGProteanShiftPlate";

    [DataField]
    public EntityUid? ShiftActionEntity;

    /// <summary>The harness to grow.</summary>
    [DataField]
    public EntProtoId Harness = "WGProteanHarness";

    /// <summary>The weave to grow.</summary>
    [DataField]
    public EntProtoId Weave = "WGProteanWeave";

    /// <summary>What the first harness grows with in its storage: ten sheets fill an empty body.</summary>
    [DataField]
    public EntProtoId? Stock = "SheetSteel10";

    /// <summary>It has had its <see cref="Stock"/>, or never will; a harness that grows back comes empty.</summary>
    [DataField]
    public bool Stocked;

    /// <summary>How long someone else takes to search the harness while the Protean is cuffed.</summary>
    [DataField]
    public TimeSpan SearchTime = TimeSpan.FromSeconds(6);
}

/// <summary>Opens the menu of known plates.</summary>
public sealed partial class WGProteanShiftPlateActionEvent : InstantActionEvent;

/// <summary>A Protean finished taking a plating apart.</summary>
[Serializable, NetSerializable]
public sealed partial class WGProteanLearnDoAfterEvent : SimpleDoAfterEvent;

/// <summary>A Protean finished regrowing its plates.</summary>
[Serializable, NetSerializable]
public sealed partial class WGProteanShiftDoAfterEvent : DoAfterEvent
{
    [DataField(required: true)]
    public ProtoId<ModPatternPrototype> Pattern;

    private WGProteanShiftDoAfterEvent()
    {
    }

    public WGProteanShiftDoAfterEvent(ProtoId<ModPatternPrototype> pattern)
    {
        Pattern = pattern;
    }

    public override DoAfterEvent Clone() => new WGProteanShiftDoAfterEvent(Pattern);
}
