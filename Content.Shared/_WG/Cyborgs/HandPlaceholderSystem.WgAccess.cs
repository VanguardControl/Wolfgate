using Content.Shared._NF.Interaction.Components;
using Robust.Shared.Prototypes;

namespace Content.Shared._NF.Interaction.Systems;

public sealed partial class HandPlaceholderSystem
{
    /// <summary>The placeholder linked to an item, if any.</summary>
    public EntityUid? WgGetPlaceholder(EntityUid item)
    {
        if (!TryComp<HandPlaceholderRemoveableComponent>(item, out var removeable))
            return null;

        return removeable.Placeholder;
    }

    /// <summary>The prototype an item's placeholder or a placeholder itself stands for.</summary>
    public string? WgGetPlaceholderPrototype(EntityUid item)
    {
        if (TryComp<HandPlaceholderRemoveableComponent>(item, out var removeable) &&
            TryComp<HandPlaceholderComponent>(removeable.Placeholder, out var placeholder))
            return placeholder.Prototype?.ToString();

        if (TryComp<HandPlaceholderComponent>(item, out var ownPlaceholder))
            return ownPlaceholder.Prototype?.ToString();

        return null;
    }

    /// <summary>The prototype a placeholder stands for.</summary>
    public string? WgGetPlaceholderPrototypeRaw(EntityUid placeholder)
    {
        if (!TryComp<HandPlaceholderComponent>(placeholder, out var placeholderComp))
            return null;

        return placeholderComp.Prototype?.ToString();
    }

    /// <summary>The module that owns a placeholder or the placeholder linked to an item, if any.</summary>
    public EntityUid? WgGetPlaceholderSource(EntityUid entity)
    {
        if (TryComp<HandPlaceholderComponent>(entity, out var placeholder) &&
            placeholder.Source is { } source &&
            !TerminatingOrDeleted(source))
            return source;

        if (TryComp<HandPlaceholderRemoveableComponent>(entity, out var removeable) &&
            removeable.Placeholder.IsValid() &&
            TryComp<HandPlaceholderComponent>(removeable.Placeholder, out var linked) &&
            linked.Source is { } linkedSource &&
            !TerminatingOrDeleted(linkedSource))
            return linkedSource;

        return null;
    }
}
