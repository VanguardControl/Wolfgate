using Robust.Shared.Prototypes;

namespace Content.Shared._WG.VerbMenu;

/// <summary>A heading of the right-click menu, and what stands under it when nothing else says so.</summary>
[Prototype("wgVerbGroup")]
public sealed partial class WGVerbGroupPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public LocId Name;

    /// <summary>A Font Awesome icon name.</summary>
    [DataField(required: true)]
    public string Icon = default!;

    /// <summary>Lower stands higher in the menu.</summary>
    [DataField]
    public int Order;

    /// <summary>The staff block: it stands last, and only an active admin gets it.</summary>
    [DataField]
    public bool Staff;

    /// <summary>Verb classes, such as AlternativeVerb, whose verbs without an entry stand here.</summary>
    [DataField]
    public List<string> Types = new();

    /// <summary>Verb categories whose submenus stand here.</summary>
    [DataField]
    public List<LocId> Categories = new();
}

/// <summary>
/// One action of the right-click menu: how to recognize its verb, and what the menu shows for it. The ID is what a
/// player's own quick row is saved with, so it stays the same when the wording or the language changes.
/// </summary>
[Prototype("wgVerbEntry")]
public sealed partial class WGVerbEntryPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>The strings the verb's text comes from. Capitals don't matter. The first is the name of a greyed button.</summary>
    [DataField]
    public List<LocId> Texts = new();

    /// <summary>Verb texts that are written in the code and have no string.</summary>
    [DataField]
    public List<string> Literals = new();

    /// <summary>Only verbs of this category match, for a text that several actions share.</summary>
    [DataField]
    public LocId? Category;

    /// <summary>The path of the verb's icon, for verbs that have no text, such as those that rotate.</summary>
    [DataField]
    public string? Picture;

    /// <summary>
    /// With texts, only verbs of this class match. Alone, such as ActivationVerb, it stands for the one verb of that class
    /// on offer, which is only for buttons.
    /// </summary>
    [DataField]
    public string? VerbType;

    [DataField]
    public ProtoId<WGVerbGroupPrototype>? Group;

    /// <summary>A Font Awesome icon name, shown in place of the verb's own icon.</summary>
    [DataField]
    public string? Icon;

    /// <summary>A name shown in place of the verb's text.</summary>
    [DataField]
    public LocId? Name;

    /// <summary>Lower stands higher in its group. Actions without an entry count as 0.</summary>
    [DataField]
    public int Order;

    /// <summary>Whether the menu asks first. Left out, it asks for every smite and for verbs that ask by themselves.</summary>
    [DataField]
    public bool? Confirm;
}

/// <summary>Names the menu shows in place of verb and category texts that aren't in Title Case.</summary>
[Prototype("wgVerbNames")]
public sealed partial class WGVerbNamesPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>The string a text comes from, and the string of its name.</summary>
    [DataField(required: true)]
    public Dictionary<LocId, LocId> Names = new();

    /// <summary>Texts with a part filled in. The part gets its own name, or Title Case if it is in small letters.</summary>
    [DataField]
    public List<WGVerbFilledName> Filled = new();
}

/// <summary>How to name a text that has one part filled in, such as a fire mode.</summary>
[DataDefinition]
public sealed partial class WGVerbFilledName
{
    [DataField(required: true)]
    public LocId Text;

    /// <summary>The variable in the string that is filled in.</summary>
    [DataField(required: true)]
    public string Part = default!;

    /// <summary>The string of the name, with the same variable. Left out if the text around the part is in Title Case.</summary>
    [DataField]
    public LocId? Name;
}

/// <summary>A kind of thing that can be right-clicked, with the buttons it starts with.</summary>
[Prototype("wgVerbTarget")]
public sealed partial class WGVerbTargetPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public LocId Name;

    /// <summary>Having one of these components is enough. The kind without any takes everything else.</summary>
    [DataField]
    public List<string> Components = new();

    /// <summary>Lower is tried first.</summary>
    [DataField]
    public int Order;

    /// <summary>The quick row, from left to right.</summary>
    [DataField]
    public List<ProtoId<WGVerbEntryPrototype>> Quick = new();

    /// <summary>The quick row staff start with, if it is another one.</summary>
    [DataField]
    public List<ProtoId<WGVerbEntryPrototype>> StaffQuick = new();

    /// <summary>The short actions at the top of the staff block, greyed when they don't apply.</summary>
    [DataField]
    public List<ProtoId<WGVerbEntryPrototype>> StaffActions = new();
}
