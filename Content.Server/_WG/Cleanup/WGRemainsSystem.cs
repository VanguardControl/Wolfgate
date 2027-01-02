using Content.Server.Administration.Logs;
using Content.Shared.Database;
using Content.Shared.Interaction;
using Content.Shared.Verbs;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;

namespace Content.Server._WG.Cleanup;

/// <summary>Lets players search remains for the gear in them.</summary>
public sealed partial class WGRemainsSystem : EntitySystem
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedContainerSystem _container = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGRemainsComponent, ActivateInWorldEvent>(OnActivate);
        SubscribeLocalEvent<WGRemainsComponent, GetVerbsEvent<ActivationVerb>>(OnVerbs);
    }

    private void OnActivate(Entity<WGRemainsComponent> ent, ref ActivateInWorldEvent args)
    {
        if (args.Handled || !args.Complex)
            return;

        args.Handled = true;
        Search(ent, args.User);
    }

    private void OnVerbs(Entity<WGRemainsComponent> ent, ref GetVerbsEvent<ActivationVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || !args.CanComplexInteract)
            return;

        var user = args.User;
        args.Verbs.Add(new ActivationVerb
        {
            Text = Loc.GetString("wg-remains-search"),
            Act = () => Search(ent, user),
        });
    }

    /// <summary>Drops everything inside where the remains lie, and leaves them as an item.</summary>
    public void Search(Entity<WGRemainsComponent> ent, EntityUid user)
    {
        // Two people may search the same remains in one tick.
        if (TerminatingOrDeleted(ent) || EntityManager.IsQueuedForDeletion(ent))
            return;

        var where = Transform(ent).Coordinates;
        var found = 0;
        if (_container.TryGetContainer(ent, WGRemainsComponent.GearContainer, out var gear))
            found = _container.EmptyContainer(gear, force: true, destination: where).Count;

        var left = SpawnAttachedTo(ent.Comp.Becomes, where);
        _audio.PlayPvs(ent.Comp.SearchSound, left);
        _adminLog.Add(LogType.Action, LogImpact.Low,
            $"{ToPrettyString(user):player} searched {ToPrettyString(ent):remains} and found {found} things");
        QueueDel(ent);
    }
}
