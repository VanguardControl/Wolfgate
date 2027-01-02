using Content.Client.Items;
using Content.Shared._WG.Asf;

namespace Content.Client._WG.Asf;

/// <summary>Puts the arrow of a <see cref="WGBearingComponent"/> beside the held item's name.</summary>
public sealed partial class WGBearingSystem : EntitySystem
{
    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        Subs.ItemStatus<WGBearingComponent>(ent => new WGBearingControl(ent));
    }
}
