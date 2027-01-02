using Content.Shared._WG.Cathedral.Land;
using Content.Shared.Examine;

namespace Content.Server._WG.Cathedral.Dissenters;

/// <summary>Whoever looks at a loose shelf from close by sees that it has been moved.</summary>
public sealed partial class WGLooseShelfSystem : EntitySystem
{
    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGLooseShelfComponent, ExaminedEvent>((Entity<WGLooseShelfComponent> _, ref ExaminedEvent args) =>
        {
            if (args.IsInDetailsRange)
                args.PushMarkup(Loc.GetString("wg-cathedral-loose-shelf"));
        });
    }
}
