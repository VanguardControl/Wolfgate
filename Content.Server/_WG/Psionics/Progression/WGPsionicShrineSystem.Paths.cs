using System.Linq;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Progression;
using Content.Shared.Database;
using Content.Shared.Verbs;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Psionics.Progression;

/// <summary>
/// Where a psion is while they look at their paths: at a shrine, or sealed in an isolation chamber with a Handler at its
/// monitor. Neither, for one a storyteller has opened the choice to.
/// </summary>
public readonly record struct WGPsionicPathPlace(EntityUid? Shrine = null, EntityUid? Handler = null);

/// <summary>Finding a path, choosing it, and letting one go again.</summary>
public sealed partial class WGPsionicShrineSystem
{
    /// <summary>How far from the chamber the Handler may go before the psion is alone with it.</summary>
    public const float HandlerReach = 8f;

    private static bool HasPath(WGPsionComponent psion) => psion.Primary != null || psion.Secondary != null;

    /// <summary>A path can be let go at a shrine whatever else it has for the psion.</summary>
    private void OnVerbs(Entity<WGPsionicShrineComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!CanTouch(args.User, ent) || _side.IsSide || !_undertow.IsLooking(args.User)
            || !TryComp<WGPsionComponent>(args.User, out var psion) || !HasPath(psion))
            return;

        var user = args.User;
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("wg-psionics-shrine-verb-path"),
            Act = () =>
            {
                if (TryComp<WGPsionComponent>(user, out var now))
                    OfferOwn((user, now), ent);
            },
        });
    }

    /// <summary>Opens the choice of a path for a psion whose rank has room for one.</summary>
    public bool OfferChoice(Entity<WGPsionComponent> ent, EntityUid? shrine = null)
    {
        return CallingOf(ent.Comp) is Calling.Primary or Calling.Secondary && Offer(ent, new WGPsionicPathPlace(shrine), false);
    }

    /// <summary>Shows a psion the paths they have, any of which they can let go.</summary>
    public bool OfferOwn(Entity<WGPsionComponent> ent, EntityUid shrine)
    {
        return HasPath(ent.Comp) && Offer(ent, new WGPsionicPathPlace(shrine), true);
    }

    /// <summary>A Handler talks somebody sealed in a chamber through it. Whoever has no path or no choice to make hears nothing.</summary>
    public bool OfferGuided(EntityUid uid, EntityUid handler)
    {
        if (!TryComp<WGPsionComponent>(uid, out var psion) || _open.ContainsKey(uid))
            return false;

        var place = new WGPsionicPathPlace(Handler: handler);
        var choosing = CallingOf(psion) is Calling.Primary or Calling.Secondary;
        return (choosing || HasPath(psion)) && StillThere(uid, place) && Offer((uid, psion), place, !choosing);
    }

    /// <summary>Starts somebody over as a psion with no path, never asked, and opens their awakening where they are.</summary>
    public bool Awaken(EntityUid uid)
    {
        if (_psionics.MakePsion(uid, Math.Max(WGPsionicRanks.PrimaryRank, CompOrNull<WGPsionComponent>(uid)?.Rank ?? 0)) is not { } ent)
            return false;

        ent.Comp.Affinity = null;
        _psionics.SetDisciplines(ent, null, null);
        return OfferChoice(ent);
    }

    private bool Offer(Entity<WGPsionComponent> ent, WGPsionicPathPlace place, bool own)
    {
        if (!TryComp<ActorComponent>(ent, out var actor))
            return false;

        CloseOpen(ent);
        var eui = new WGPsionicChoiceEui(this, ent, place, own);
        _open[ent] = eui;
        _eui.OpenEui(eui, actor.PlayerSession);
        return true;
    }

    /// <summary>Whether a psion is still where their paths were opened to them.</summary>
    public bool StillThere(EntityUid uid, WGPsionicPathPlace place)
    {
        if (place.Handler is { } handler)
        {
            return _chambers.SealedIn(uid) != null && _blocker.CanConsciouslyPerformAction(handler)
                && _transform.InRange(Transform(uid).Coordinates, Transform(handler).Coordinates, HandlerReach);
        }

        return place.Shrine is not { } shrine || InReach(uid, shrine);
    }

    /// <summary>What letting go of a path costs a psion there. The first rank is never lost.</summary>
    public static WGPsionicPathPrice PriceOf(WGPsionComponent psion, WGPsionicPathPlace place)
    {
        if (place.Handler != null)
            return WGPsionicPathPrice.Guided;

        return psion.Rank > WGPsionicRanks.PrimaryRank ? WGPsionicPathPrice.Rank : WGPsionicPathPrice.Growth;
    }

    /// <summary>What a psion's paths show them now.</summary>
    public WGPsionicChoiceState Paths(EntityUid uid, WGPsionicPathPlace place, bool own)
    {
        var state = new WGPsionicChoiceState { ShipScale = _cfg.GetCVar(WGPsionicsCVars.ShipScale) };
        if (!TryComp<WGPsionComponent>(uid, out var psion))
            return state;

        var calling = CallingOf(psion);
        state.Price = PriceOf(psion, place);
        state.Step = own || calling is not (Calling.Primary or Calling.Secondary) ? WGPsionicPathStep.Own
            : calling == Calling.Primary ? WGPsionicPathStep.First
            : WGPsionicPathStep.Second;
        state.Disciplines = _proto.EnumeratePrototypes<WGPsionicDisciplinePrototype>()
            .OrderBy(discipline => discipline.Order)
            .Select(discipline => discipline.ID)
            .Where(id => (id == psion.Primary?.Id || id == psion.Secondary?.Id) == (state.Step == WGPsionicPathStep.Own))
            .ToList();
        state.Ask = state.Step == WGPsionicPathStep.First && psion.Affinity == null && WGPsionicAwakening.Questions(_proto).Count > 0;
        if (state.Step != WGPsionicPathStep.Own && psion.Affinity is { } leaning && state.Disciplines.Contains(leaning))
            state.Leaning = leaning;

        return state;
    }

    /// <summary>A character has answered every question. They are asked once: what comes of it stays with them.</summary>
    public bool Answered(EntityUid uid, List<int> answers)
    {
        var questions = WGPsionicAwakening.Questions(_proto);
        if (!TryComp<WGPsionComponent>(uid, out var psion) || psion.Affinity != null || CallingOf(psion) != Calling.Primary
            || !WGPsionicAwakening.Complete(questions, answers)
            || WGPsionicAwakening.Leaning(questions, answers) is not { } leaning || !_proto.HasIndex<WGPsionicDisciplinePrototype>(leaning))
            return false;

        psion.Affinity = leaning;
        psion.Unsaved = true;
        _adminLog.Add(LogType.WGPsionics, LogImpact.Low, $"{ToPrettyString(uid):player} answered their awakening and leans towards {leaning}");
        return true;
    }

    /// <summary>A psion has chosen. Refused if that choice is no longer theirs to make.</summary>
    public bool Chosen(EntityUid uid, string discipline, bool secondary)
    {
        if (!TryComp<WGPsionComponent>(uid, out var psion)
            || !_proto.TryIndex<WGPsionicDisciplinePrototype>(discipline, out var chosen)
            || CallingOf(psion) != (secondary ? Calling.Secondary : Calling.Primary)
            || psion.Primary?.Id == discipline || psion.Secondary?.Id == discipline)
        {
            return false;
        }

        var id = new ProtoId<WGPsionicDisciplinePrototype>(discipline);
        var known = psion.Powers.ToArray();
        if (secondary)
            _psionics.SetDisciplines((uid, psion), psion.Primary, id);
        else
            _psionics.SetDisciplines((uid, psion), id, psion.Secondary);

        _psionics.Shimmer(Transform(uid).Coordinates, psion.Colour, 1.4f, 1f);
        _chat.Private(uid, Loc.GetString(secondary ? "wg-awakening-chat-second" : "wg-awakening-chat-first",
            ("path", Loc.GetString(chosen.Name))));
        _practice.Learn((uid, psion), known);
        _adminLog.Add(LogType.WGPsionics, LogImpact.Medium, $"{ToPrettyString(uid):player} chose the discipline {discipline}");
        return true;
    }

    /// <summary>
    /// A psion lets go of one of their paths, and pays for it. Their colour, Keystones and other path stay, and so does
    /// what their awakening leaned towards.
    /// </summary>
    public bool Release(EntityUid uid, string discipline, WGPsionicPathPlace place)
    {
        if (!TryComp<WGPsionComponent>(uid, out var psion) || !StillThere(uid, place) || !_blocker.CanConsciouslyPerformAction(uid)
            || !_proto.TryIndex<WGPsionicDisciplinePrototype>(discipline, out var path))
            return false;

        var secondary = psion.Secondary?.Id == discipline;
        if (!secondary && psion.Primary?.Id != discipline)
            return false;

        var ent = new Entity<WGPsionComponent>(uid, psion);
        var price = PriceOf(psion, place);
        _psionics.SetDisciplines(ent, secondary ? psion.Primary : null, secondary ? null : psion.Secondary);
        _psionics.MakePsion(uid, price == WGPsionicPathPrice.Rank ? psion.Rank - 1 : psion.Rank);
        psion.Experience = 0f;
        _practice.Forget(ent);
        Dirty(ent);

        _psionics.Shimmer(Transform(uid).Coordinates, psion.Colour, 1.4f, 1f);
        _chat.Private(uid, Loc.GetString("wg-awakening-chat-released", ("path", Loc.GetString(path.Name))));
        _adminLog.Add(LogType.WGPsionics, LogImpact.Medium,
            $"{ToPrettyString(uid):player} let go of the discipline {discipline} ({price}) and is at rank {psion.Rank}");
        return true;
    }
}
