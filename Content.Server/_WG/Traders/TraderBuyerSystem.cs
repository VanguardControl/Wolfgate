using System.Linq;
using Content.Server.Administration.Logs;
using Content.Server.Cargo.Systems;
using Content.Shared._NF.Bank;
using Content.Shared._WG.Traders;
using Content.Shared.Database;
using Content.Shared.Stacks;
using Content.Shared.Whitelist;
using Robust.Shared.Timing;

namespace Content.Server._WG.Traders;

/// <summary>Traders who buy: they make an offer for what lies on the counter and pay it in cash.</summary>
public sealed partial class TraderBuyerSystem : EntitySystem
{
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private PricingSystem _pricing = default!;
    [Dependency] private SharedStackSystem _stack = default!;
    [Dependency] private TraderSystem _trader = default!;

    /// <summary>So many of one thing on the counter that somebody would take, and for what in all.</summary>
    public readonly record struct Offer(EntityUid Item, TraderWant Want, int Count, int Money);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<TraderBuyerComponent, TraderActionEvent>(OnAction);
        SubscribeLocalEvent<TraderBuyerComponent, TraderConfirmedEvent>(OnConfirmed);
        SubscribeLocalEvent<TraderBuyerComponent, TraderConversationEndedEvent>(OnEnded);
    }

    private void OnEnded(Entity<TraderBuyerComponent> ent, ref TraderConversationEndedEvent args)
    {
        ent.Comp.Offered = null;
    }

    private void OnAction(Entity<TraderBuyerComponent> ent, ref TraderActionEvent args)
    {
        // Any other service taking over means an older offer is dead.
        ent.Comp.Offered = null;
        if (args.Action != TraderAction.SellGoods || args.Handled || !TryComp<TraderComponent>(ent, out var trader))
            return;

        args.Handled = true;
        var offers = Offers(ent, (ent, trader));
        if (offers.Count == 0)
        {
            var wants = ent.Comp.Wants.Where(want => want.Has + 1 <= want.Most).Select(want => Loc.GetString(want.Name)).ToList();
            _trader.SayAndShow((ent, trader), wants.Count == 0
                ? Loc.GetString("trader-buyer-enough")
                : Loc.GetString("trader-buyer-nothing", ("wants", string.Join(", ", wants))));
            return;
        }

        var money = offers.Sum(offer => offer.Money);
        ent.Comp.Offered = money;
        _trader.AskConfirmation((ent, trader), Loc.GetString("trader-buyer-offer", ("count", offers.Sum(offer => offer.Count)), ("money", BankSystemExtensions.ToSpesoString(money))));
    }

    private void OnConfirmed(Entity<TraderBuyerComponent> ent, ref TraderConfirmedEvent args)
    {
        if (ent.Comp.Offered is not { } offered)
            return;

        ent.Comp.Offered = null;
        if (!args.Accepted || !TryComp<TraderComponent>(ent, out var trader))
            return;

        // Something may have been taken off the counter, or put there, while they were thinking.
        var offers = Offers(ent, (ent, trader));
        if (offers.Sum(offer => offer.Money) != offered)
        {
            _trader.SayAndShow((ent, trader), Loc.GetString("trader-buyer-changed"));
            return;
        }

        foreach (var (item, want, count, _) in offers)
        {
            want.Has += count;
            _adminLog.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(args.Customer):actor} sold {count} of {ToPrettyString(item)} to {ToPrettyString(ent)}");
            if (TryComp<StackComponent>(item, out var stack) && stack.Count > count)
                _stack.SetCount(item, stack.Count - count, stack);
            else
                QueueDel(item);
        }

        _trader.GiveChange((ent, trader), offered);
        _trader.SayAndShow((ent, trader), Loc.GetString("trader-buyer-thanks"));
    }

    /// <summary>What a trader would give for the goods on his counter, each one a little less than the one before.</summary>
    public List<Offer> Offers(Entity<TraderBuyerComponent> ent, Entity<TraderComponent> trader)
    {
        UseUp(ent);
        var has = ent.Comp.Wants.ToDictionary(want => want, want => want.Has);
        var offers = new List<Offer>();
        foreach (var item in _trader.GetZoneItems(trader))
        {
            if (EntityManager.IsQueuedForDeletion(item) || ent.Comp.Wants.Find(want => _whitelist.IsWhitelistPass(want.Whitelist, item)) is not { } want)
                continue;

            // What is inside of it would be gone with it.
            var value = _pricing.GetPrice(item, includeContents: false);
            if (_pricing.GetPrice(item) > value)
                continue;

            var there = CompOrNull<StackComponent>(item)?.Count ?? 1;
            var count = Math.Min(there, (int) (want.Most - has[want]));
            var money = 0d;
            for (var i = 0; i < count; i++)
            {
                money += value / there * Rate(want, has[want] + i, ent.Comp.Eager);
            }

            if ((int) money <= 0)
                continue;

            has[want] += count;
            offers.Add(new Offer(item, want, count, (int) money));
        }

        return offers;
    }

    /// <summary>What a trader buys, and how many more of each he would take now.</summary>
    public List<(TraderWant Want, int More)> Needs(Entity<TraderBuyerComponent> ent)
    {
        UseUp(ent);
        return ent.Comp.Wants.ConvertAll(want => (want, Math.Max(0, (int) (want.Most - want.Has))));
    }

    /// <summary>Has a trader use up all he has bought at once.</summary>
    public void UseAll(Entity<TraderBuyerComponent> ent)
    {
        foreach (var want in ent.Comp.Wants)
        {
            want.Has = 0;
        }
    }

    /// <summary>What share of its value somebody pays for one more, with so many there already.</summary>
    public static float Rate(TraderWant want, float has, float eager)
    {
        var need = want.Most <= 0 ? 0f : 1f - Math.Clamp(has / want.Most, 0f, 1f);
        return want.Rate * (1f + eager * need);
    }

    /// <summary>People use what they have bought, so after a while they want more.</summary>
    private void UseUp(Entity<TraderBuyerComponent> ent)
    {
        var now = _timing.CurTime;
        var share = ent.Comp.UseHours <= 0 ? 0f : (float) ((now - ent.Comp.UsedAt).TotalHours / ent.Comp.UseHours);
        ent.Comp.UsedAt = now;
        foreach (var want in ent.Comp.Wants)
        {
            want.Has = MathF.Max(0f, want.Has - want.Most * share);
        }
    }
}
