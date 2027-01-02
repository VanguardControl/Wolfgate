using Content.Shared._WG.Cathedral.Feasts;
using Content.Shared.Examine;
using Content.Shared.IdentityManagement;

namespace Content.Shared._WG.Cathedral.People;

/// <summary>Looking at one of the Shard's people tells whether they are looking back.</summary>
public sealed partial class WGPilgrimSystem : EntitySystem
{
    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPilgrimComponent, ExaminedEvent>(OnExamined);
    }

    private void OnExamined(Entity<WGPilgrimComponent> ent, ref ExaminedEvent args)
    {
        var look = new WGFeastLookEvent(args.Examiner);
        RaiseLocalEvent(ent, ref look);
        if (look.Text != null)
            args.PushText(look.Text);

        args.PushMarkup(Loc.GetString(ent.Comp.EyesOpen ? "wg-cathedral-pilgrim-open" : "wg-cathedral-pilgrim-shut", ("entity", Identity.Entity(ent, EntityManager))));
    }
}
