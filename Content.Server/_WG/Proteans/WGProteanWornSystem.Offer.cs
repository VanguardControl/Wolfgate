using System.Linq;
using Content.Shared._WG.Modsuits.Components;
using Content.Shared._WG.Proteans;
using Content.Shared.IdentityManagement;
using Content.Shared.Item;
using Content.Shared.Popups;
using Content.Shared.Storage;
using Content.Shared.Verbs;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Server._WG.Proteans;

/// <summary>
/// The offer to be worn, every other yes or no a Protean and its host put to each other, and the bag a harness takes the
/// place of: its contents ride in the harness and go back on the host with it.
/// </summary>
public sealed partial class WGProteanWornSystem
{
    /// <summary>A question waiting for an answer.</summary>
    private sealed record Ask(WGProteanAskEui Eui, EntityUid Asker, TimeSpan Until);

    /// <summary>The question each Protean has open, whichever of the two put it.</summary>
    private readonly Dictionary<EntityUid, Ask> _asks = new();

    /// <summary>When someone who was told no may put the same question, by its title, to the same one again.</summary>
    private readonly Dictionary<(EntityUid Asker, EntityUid Asked, string Title), TimeSpan> _refused = new();

    /// <summary>The offer, on anyone with a player to answer it; greyed out with the reason when it would be refused.</summary>
    private void OnOfferVerb(Entity<WGProteanWearableComponent> ent, ref GetVerbsEvent<InnateVerb> args)
    {
        var host = args.Target;
        if (!args.CanInteract || !args.CanAccess || host == ent.Owner || HasComp<WGProteanWornComponent>(ent)
            || !_players.TryGetSessionByEntity(host, out var session))
            return;

        var protean = ent.Owner;
        var refusal = OfferRefusal(protean, host);
        args.Verbs.Add(new InnateVerb
        {
            Text = Loc.GetString("wg-protean-offer-verb"),
            Icon = new SpriteSpecifier.Texture(new ResPath("/Textures/Interface/VerbIcons/plus.svg.192dpi.png")),
            Disabled = refusal != null,
            Message = refusal is { } reason ? Loc.GetString(reason) : null,
            Act = () => Offer(protean, host, session),
        });
    }

    /// <summary>
    /// Why this Protean can't be put on this host. A bag on their back is no reason, since the harness takes it in;
    /// anything else there is, as a harness has nowhere to keep it.
    /// </summary>
    private LocId? OfferRefusal(EntityUid protean, EntityUid host)
    {
        if (HasComp<WGProteanWornComponent>(protean))
            return "wg-protean-shift-worn";

        if (protean == host || HasComp<WGProteanHostComponent>(host))
            return "wg-protean-offer-taken";

        // One level only: a Protean carrying a rider can't be worn, and a worn one can't carry.
        if (HasComp<WGProteanHostComponent>(protean))
            return "wg-protean-stack-carrying";

        if (_harness.GetHarness(protean) is not { } harness
            || harness.Comp2.State != ModSuitState.Inactive
            || harness.Comp2.DeployQueue.Count > 0
            || _modSuit.GetDeployedParts((harness.Owner, harness.Comp2)).Any())
            return "wg-protean-shift-busy";

        if (IsProteanHost(host))
        {
            if (HasComp<WGProteanWornComponent>(host))
                return "wg-protean-stack-worn";

            return HasComp<WGProteanDormantComponent>(host) || _harness.GetHarness(host) == null
                ? "wg-protean-offer-no-back"
                : null;
        }

        if (!_inventory.HasSlot(host, WGProteanHarnessSystem.BackSlot))
            return "wg-protean-offer-no-back";

        if (!_inventory.TryGetSlotEntity(host, WGProteanHarnessSystem.BackSlot, out var back))
            return null;

        if (HasComp<ModSuitComponent>(back))
            return "wg-protean-offer-harness";

        if (!HasComp<StorageComponent>(back))
            return "wg-protean-offer-no-room";

        return _inventory.CanUnequip(host, WGProteanHarnessSystem.BackSlot, out _) ? null : "wg-protean-offer-bag-stuck";
    }

    /// <summary>
    /// Offers itself to the host, who can tick a box to let it hold on as well. The window says what becomes of their bag,
    /// and what holding on means under their own consent settings.
    /// </summary>
    private void Offer(EntityUid protean, EntityUid host, ICommonSession session)
    {
        // The menu may have been open for a while.
        if (OfferRefusal(protean, host) is { } refusal)
        {
            _popup.PopupEntity(Loc.GetString(refusal), protean, protean);
            return;
        }

        var body = Loc.GetString("wg-protean-offer-body", ("name", Identity.Name(protean, EntityManager, host)));
        if (!IsProteanHost(host) && _inventory.TryGetSlotEntity(host, WGProteanHarnessSystem.BackSlot, out var bag))
            body += "\n\n" + Loc.GetString("wg-protean-offer-body-bag", ("bag", Name(bag.Value)));

        TryAsk(protean, session,
            Loc.GetString("wg-protean-offer-title"),
            body,
            Loc.GetString("wg-protean-offer-accept"),
            Loc.GetString("wg-protean-offer-decline"),
            (accepted, bind) =>
            {
                if (accepted)
                    TryWear(protean, host, bind);
            },
            () => _interaction.InRangeUnobstructed(protean, host) ? OfferRefusal(protean, host) : "wg-protean-offer-too-far",
            Loc.GetString("wg-protean-offer-bind"),
            Loc.GetString(_protean.HoldsFast(host, protean) ? "wg-protean-offer-bind-fast" : "wg-protean-offer-bind-loose"));
    }

    /// <summary>
    /// Puts a yes or no to someone for the Protean; it can have only one waiting at a time, for
    /// <see cref="WGProteanWearableComponent.AskTime"/>. Whoever asked is told the answer: the Protean, or its host when the
    /// question is put to the Protean. A no can't be asked again for <see cref="WGProteanWearableComponent.AskAgainDelay"/>.
    /// <paramref name="tooLate"/> gives a line to tell them instead when a yes no longer holds, and then nothing else
    /// happens. <paramref name="option"/> puts a tick box under the question, whose state comes with the answer.
    /// </summary>
    private bool TryAsk(EntityUid protean, ICommonSession session, string title, string body, string accept, string decline,
        Action<bool, bool> answered, Func<LocId?>? tooLate = null, string? option = null, string? optionHint = null)
    {
        var asked = session.AttachedEntity ?? EntityUid.Invalid;
        var asker = asked == protean && TryComp(protean, out WGProteanWornComponent? worn) ? worn.Host : protean;
        if (OpenAsk(protean) != null)
        {
            _popup.PopupEntity(Loc.GetString("wg-protean-ask-pending"), asker, asker);
            return false;
        }

        var now = _timing.CurTime;
        var question = (asker, asked, title);
        if (_refused.TryGetValue(question, out var again) && again > now)
        {
            _popup.PopupEntity(Loc.GetString("wg-protean-ask-wait", ("seconds", (int) Math.Ceiling((again - now).TotalSeconds))), asker, asker);
            return false;
        }

        var wearable = CompOrNull<WGProteanWearableComponent>(protean);
        WGProteanAskEui? eui = null;
        eui = new WGProteanAskEui(new WGProteanAskEuiState(title, body, accept, decline, option, optionHint), (accepted, ticked) =>
        {
            if (_asks.TryGetValue(protean, out var open) && open.Eui == eui)
                _asks.Remove(protean);
            if (TerminatingOrDeleted(protean) || TerminatingOrDeleted(asker) || TerminatingOrDeleted(asked))
                return;

            var late = accepted ? tooLate?.Invoke() : null;
            var line = late is { } told
                ? Loc.GetString(told)
                : Loc.GetString(accepted ? "wg-protean-ask-yes" : "wg-protean-ask-no", ("name", Identity.Entity(asked, EntityManager)));
            _popup.PopupEntity(line, asker, asker, PopupType.Medium);
            if (!accepted)
                Refused(question, wearable?.AskAgainDelay ?? TimeSpan.Zero);
            if (late == null)
                answered(accepted, ticked);
        });
        _asks[protean] = new Ask(eui, asker, now + (wearable?.AskTime ?? TimeSpan.FromSeconds(30)));
        _eui.OpenEui(eui, session);
        return true;
    }

    private void Refused((EntityUid Asker, EntityUid Asked, string Title) question, TimeSpan delay)
    {
        var now = _timing.CurTime;
        foreach (var (old, until) in _refused.ToArray())
        {
            if (until <= now)
                _refused.Remove(old);
        }

        _refused[question] = now + delay;
    }

    /// <summary>Takes back questions nobody answered in time. Silence isn't a no, so the same one can be asked again.</summary>
    private void LapseAsks(TimeSpan now)
    {
        if (_asks.Count == 0)
            return;

        foreach (var (protean, ask) in _asks.ToArray())
        {
            if (now < ask.Until)
                continue;

            _asks.Remove(protean);
            if (ask.Eui.IsShutDown)
                continue;

            ask.Eui.Lapse();
            if (!TerminatingOrDeleted(ask.Asker))
                _popup.PopupEntity(Loc.GetString("wg-protean-ask-lapsed"), ask.Asker, ask.Asker, PopupType.Medium);
        }
    }

    /// <summary>The Protean's window still waiting for an answer, if any.</summary>
    internal WGProteanAskEui? OpenAsk(EntityUid protean)
    {
        return _asks.TryGetValue(protean, out var open) && !open.Eui.IsShutDown ? open.Eui : null;
    }

    /// <summary>
    /// Empties the bag the harness took the place of into it, largest things first. If all of it fits the bag goes in as
    /// well, in a place of its own that takes no room; otherwise it lands at the host's feet with the rest still in it.
    /// </summary>
    private void StowBag(Entity<WGProteanWornComponent> ent, EntityUid harness, EntityUid host, EntityUid bag)
    {
        ent.Comp.HostBag = bag;
        var all = true;
        if (TryComp(bag, out StorageComponent? storage))
        {
            foreach (var item in storage.Container.ContainedEntities.OrderByDescending(ItemArea).ToArray())
            {
                var place = storage.StoredItems.GetValueOrDefault(item);
                // Never onto the Protean's own stacks, or there would be no telling whose was whose.
                if (_storage.Insert(harness, item, out _, playSound: false, stackAutomatically: false))
                    ent.Comp.HostBagItems[item] = place;
                else
                    all = false;
            }
        }

        if (all && _container.Insert(bag, _container.EnsureContainer<ContainerSlot>(harness, WGProteanWornComponent.BagContainer), force: true))
            return;

        _transform.DropNextTo(bag, host);
        _popup.PopupEntity(Loc.GetString("wg-protean-bag-overflow", ("bag", Name(bag))), host, host, PopupType.MediumCaution);
    }

    private int ItemArea(EntityUid item)
    {
        return TryComp(item, out ItemComponent? comp) ? _item.GetItemShape((item, comp)).GetArea() : 0;
    }

    /// <summary>
    /// Puts a host's bag back on them with what is left of its contents. A bag that didn't fit goes back only if they hold
    /// it or it lies close by; without it the contents land at their feet.
    /// </summary>
    private void ReturnBag(Entity<WGProteanWornComponent> ent, EntityCoordinates coords)
    {
        if (ent.Comp.HostBag is not { } bag)
            return;

        var host = ent.Comp.Host;
        var harness = ent.Comp.Harness;
        var items = ent.Comp.HostBagItems.ToArray();
        ent.Comp.HostBag = null;
        ent.Comp.HostBagItems.Clear();

        var hosted = !TerminatingOrDeleted(host);
        var found = false;
        if (!TerminatingOrDeleted(bag))
        {
            if (_container.TryGetContainer(harness, WGProteanWornComponent.BagContainer, out var kept) && kept.Contains(bag))
                found = _container.Remove(bag, kept, force: true, destination: coords);
            else if (hosted && TryComp(ent, out WGProteanWearableComponent? wearable))
                found = _container.TryGetContainingContainer(bag, out var holder)
                    ? holder.Owner == host
                    : _transform.InRange(Transform(bag).Coordinates, Transform(host).Coordinates, wearable.BagRange);
        }

        if (TryComp(harness, out StorageComponent? storage))
        {
            foreach (var (item, place) in items)
            {
                // Used up, handed out or put somewhere else since.
                if (TerminatingOrDeleted(item) || !storage.Container.Contains(item))
                    continue;

                // Back where it was, or anywhere if something has taken that place.
                if (!found
                    || !_storage.InsertAt(bag, item, place, out _, playSound: false, stackAutomatically: false)
                    && !_storage.Insert(bag, item, out _, playSound: false, stackAutomatically: false))
                    _container.Remove(item, storage.Container, force: true, destination: coords);
            }
        }

        if (found && hosted)
            _inventory.TryEquip(host, bag, WGProteanHarnessSystem.BackSlot, silent: true, force: true);
    }
}
