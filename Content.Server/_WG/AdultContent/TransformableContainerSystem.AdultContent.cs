using Content.Server.Chemistry.Components;
using Content.Shared._WG.AdultContent;

namespace Content.Server.Chemistry.EntitySystems;

public sealed partial class TransformableContainerSystem
{
    /// <summary>
    /// The server names a glass after its drink, which for an adult drink is the plain name. This adds the real one, for the
    /// players who may read it, and removes it once the glass holds anything else.
    /// </summary>
    private void WgUpdateAdultLook(Entity<TransformableContainerComponent> ent)
    {
        if (ent.Comp.CurrentReagent?.WgAdult is { } text)
        {
            var content = EnsureComp<WGAdultContentComponent>(ent);
            content.Look = new WGAdultLook { Text = text, Glass = true };
            Dirty(ent, content);
        }
        else if (TryComp<WGAdultContentComponent>(ent, out var old) && old.Look is { Glass: true })
        {
            RemComp<WGAdultContentComponent>(ent);
        }
    }
}
