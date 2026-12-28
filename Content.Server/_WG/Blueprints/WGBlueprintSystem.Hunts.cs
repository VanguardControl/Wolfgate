using System.Linq;
using Content.Server._WG.DockLock;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.Blueprints;
using Content.Shared.Chat;
using Content.Shared.Database;
using Content.Shared.Popups;
using Content.Shared.Research.Components;
using Robust.Server.Player;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Blueprints;

/// <summary>Requests, and a hunt's life from the fee to its end. One hunt runs for a research server, and one aboard a grid.</summary>
public sealed partial class WGBlueprintSystem
{
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private WGDockLockSystem _dockLock = default!;

    /// <summary>How long before a hunt's time is up its crew is told.</summary>
    private static readonly TimeSpan WarnBefore = TimeSpan.FromMinutes(5);

    private int _lastHuntId;

    #region Requests

    private void OnLocate(Entity<WGBlueprintLocatorComponent> ent, ref WGBlueprintLocateMessage args)
    {
        var user = args.Actor;
        if (HasAccessSet(ent, out _) && !_access.IsAllowed(user, ent))
        {
            Refuse(ent, user, "research-console-no-access-popup");
            return;
        }

        // A faction's one hunt, and what a small one saves on it, are its own.
        if (TryGetDatabase(ent, out var owner, out _) && !HoldsFactionAccess(user, owner))
        {
            Refuse(ent, user, "wg-codex-buy-no-faction");
            return;
        }

        if (!TryLocate(ent, user, args.Patterns, args.InSpace, out var error))
            Refuse(ent, user, error, args.Patterns);
    }

    /// <summary>Tells the user why, in their window and over the console.</summary>
    private void Refuse(Entity<WGBlueprintLocatorComponent> ent, EntityUid user, string error, List<string>? ids = null)
    {
        var tier = 1;
        if (ids?.FirstOrDefault() is { } first && _proto.TryIndex<WGBlueprintPatternPrototype>(first, out var pattern))
            tier = pattern.Tier;

        var wait = TryGetDatabase(ent, out var server, out _) ? NextHunt(server) - _timing.CurTime : TimeSpan.Zero;
        var text = Loc.GetString(error, ("tier", tier), ("max", ent.Comp.MaxPatterns),
            ("minutes", Math.Max(1, (int) Math.Ceiling(wait.TotalMinutes))), ("recovery", (int) SalvageRecovery.TotalMinutes),
            ("sites", _cfg.GetCVar(WGBlueprintCVars.SpaceSites)));
        _ui.ServerSendUiMessage(ent.Owner, WGBlueprintLocatorUiKey.Key, new WGBlueprintRefusedMessage(text), user);
        _popup.PopupEntity(text, ent, user, PopupType.MediumCaution);
    }

    /// <summary>When the server may hunt next; a rebuilt server, or a second one, waits as long as its ship has to.</summary>
    private TimeSpan NextHunt(EntityUid server)
    {
        var since = CompOrNull<WGBlueprintServerComponent>(server)?.WaitFrom;
        if (Transform(server).GridUid is { } grid && CompOrNull<WGBlueprintGridComponent>(grid)?.WaitFrom is { } aboard && !(since > aboard))
            since = aboard;

        return since is { } start ? start + TimeSpan.FromMinutes(_cfg.GetCVar(WGBlueprintCVars.WaitMinutes)) : TimeSpan.Zero;
    }

    /// <summary>The server on the same grid that has a hunt running, this one included.</summary>
    private EntityUid? HuntingServer(EntityUid server)
    {
        var grid = Transform(server).GridUid;
        var query = AllEntityQuery<WGBlueprintServerComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var state, out var xform))
        {
            if (state.Hunt != null && (uid == server || grid != null && xform.GridUid == grid))
                return uid;
        }

        return null;
    }

    /// <summary>
    /// Validates a request, finds a site of the kind the crew chose, takes the fee and hides the shards; error is a loc id.
    /// </summary>
    public bool TryLocate(Entity<WGBlueprintLocatorComponent> ent, EntityUid user, List<string> ids, bool inSpace, out string error)
    {
        error = string.Empty;
        if (!_research.WGHunting)
        {
            error = "wg-blueprint-locator-off";
            return false;
        }

        if (!_power.IsPowered(ent))
        {
            error = "wg-blueprint-locator-unpowered";
            return false;
        }

        if (!TryGetDatabase(ent, out var server, out _))
        {
            error = "wg-blueprint-locator-unlinked";
            return false;
        }

        if (HuntingServer(server) is { } busy)
        {
            error = busy == server ? "wg-blueprint-locator-busy" : "wg-blueprint-locator-busy-aboard";
            return false;
        }

        if (_timing.CurTime < NextHunt(server))
        {
            error = "wg-blueprint-locator-cooldown";
            return false;
        }

        var patterns = new List<WGBlueprintPatternPrototype>();
        foreach (var id in ids.Distinct())
        {
            if (!_proto.TryIndex<WGBlueprintPatternPrototype>(id, out var pattern) || IsOwned(ent, pattern) || !Fits(ent, pattern))
            {
                error = "wg-blueprint-locator-invalid";
                return false;
            }

            patterns.Add(pattern);
        }

        if (patterns.Count == 0 || patterns.Count > ent.Comp.MaxPatterns || patterns.Any(p => p.Tier != patterns[0].Tier))
        {
            error = "wg-blueprint-locator-invalid";
            return false;
        }

        if (patterns.Any(p => !PrerequisitesKnown(ent, p, patterns)))
        {
            error = "wg-blueprint-locator-prerequisites";
            return false;
        }

        var tier = patterns[0].Tier;
        if (!TryPickSite(server, tier, inSpace, out var place, out error))
            return false;

        var hunt = new WGBlueprintHunt
        {
            Id = ++_lastHuntId,
            Tier = tier,
            Patterns = patterns.Select(p => new ProtoId<WGBlueprintPatternPrototype>(p.ID)).ToList(),
            Ship = Transform(ent).GridUid,
            CrewShare = CrewShare(server),
            ArriveBy = _timing.CurTime + TimeSpan.FromMinutes(_cfg.GetCVar(WGBlueprintCVars.ArriveMinutes)),
        };

        if (!TryPay(ent, server, user, hunt))
        {
            error = "wg-blueprint-locator-no-funds";
            return false;
        }

        var state = EnsureComp<WGBlueprintServerComponent>(server);
        state.Hunt = hunt;
        if (!Claim(server, hunt, place, patterns))
        {
            // Another system took the place, or the derelict could not be put there.
            state.Hunt = null;
            Refund(server, hunt, 1f);
            error = "wg-blueprint-locator-no-site";
            return false;
        }

        state.Outcome = null;
        state.LastHunt = null;
        _tally.CountHunt(tier, inSpace);
        if (tier >= 3 && _cfg.GetCVar(WGBlueprintCVars.PublicSignal))
            hunt.SignalAt = _timing.CurTime + TimeSpan.FromMinutes(_cfg.GetCVar(WGBlueprintCVars.SignalMinutes));

        MarkWaypoint(hunt);
        // A console others use doesn't show the place, so whoever paid is told it alone.
        if (!ShowsPlace(user, ent, hunt))
            TellPayer(hunt, Loc.GetString("wg-blueprint-hunt-private", ("site", hunt.Site), ("world", hunt.World),
                ("x", (int) hunt.Position.Position.X), ("y", (int) hunt.Position.Position.Y), ("waypoint", hunt.Waypoint != null)));

        _popup.PopupEntity(Loc.GetString("wg-blueprint-locator-started", ("site", hunt.Site), ("world", hunt.World)), ent, user);
        _adminLog.Add(LogType.WGBlueprints, LogImpact.Medium,
            $"{ToPrettyString(user):player} started a tier {tier} pattern hunt at {ToPrettyString(ent)} for server {ToPrettyString(server)}: {string.Join(", ", hunt.Patterns)}. Site: {hunt.Site} ({hunt.World}) at {hunt.Position}. Fee: {hunt.FromPoints} points and {hunt.FromBank} from their bank");
        UpdateConsoles(server);
        return true;
    }

    private void OnAbandon(Entity<WGBlueprintLocatorComponent> ent, ref WGBlueprintAbandonMessage args)
    {
        var user = args.Actor;
        if (!TryGetHunt(ent, out var server, out var hunt))
            return;

        if (!MayAbandon(user, ent, hunt))
        {
            Refuse(ent, user, "wg-blueprint-locator-not-yours");
            return;
        }

        Abandon(server, user);
        _popup.PopupEntity(Loc.GetString("wg-blueprint-locator-abandoned"), ent, user);
    }

    /// <summary>
    /// Whether the user may end a hunt: whoever paid, their ship's crew, or somebody who passes the access set on the console
    /// and is of the server's faction if it has one.
    /// </summary>
    public bool MayAbandon(EntityUid user, EntityUid console, WGBlueprintHunt hunt)
    {
        return IsHunter(user, hunt) || IsTrusted(user, console);
    }

    /// <summary>
    /// Whether a hunt is somebody's: they paid for it, or they are on the access list or crew of the ship it was paid for
    /// aboard. Being of its faction is not enough. A station has no crew of its own, so a hunt from there is the payer's.
    /// </summary>
    public bool IsHunter(EntityUid user, WGBlueprintHunt hunt)
    {
        if (user == hunt.PayerBody || hunt.PayerUser is { } payer && CompOrNull<ActorComponent>(user)?.PlayerSession.UserId == payer)
            return true;

        return ShipOf(hunt) is { } ship && _dockLock.IsOwnCrew(user, ship);
    }

    /// <summary>
    /// Whether a console may show somebody where a hunt is. One with access set shows it to those it is for; one without only
    /// does aboard the hunters' ship.
    /// </summary>
    public bool ShowsPlace(EntityUid viewer, EntityUid console, WGBlueprintHunt hunt)
    {
        if (HasAccessSet(console, out _))
            return IsTrusted(viewer, console);

        return ShipOf(hunt) is { } ship && Transform(console).GridUid == ship;
    }

    /// <summary>The hunters' ship, if the hunt was paid for aboard one that somebody owns.</summary>
    private EntityUid? ShipOf(WGBlueprintHunt hunt)
    {
        return hunt.Ship is { } grid && !TerminatingOrDeleted(grid) && HasComp<ShuttleDeedComponent>(grid) ? grid : null;
    }

    /// <summary>The ship the hunters fly: the one the hunt was paid for aboard, else one the payer owns.</summary>
    private EntityUid? FlownShip(WGBlueprintHunt hunt)
    {
        if (ShipOf(hunt) is { } ship)
            return ship;

        if (hunt.PayerUser is not { } payer)
            return null;

        var owned = AllEntityQuery<ShipOwnershipComponent, ShuttleDeedComponent>();
        while (owned.MoveNext(out var uid, out var ownership, out _))
        {
            if (ownership.OwnerUserId == payer && !TerminatingOrDeleted(uid))
                return uid;
        }

        return null;
    }

    #endregion

    #region Running hunts

    /// <summary>The hunt running on a console's server.</summary>
    public bool TryGetHunt(EntityUid console, out Entity<WGBlueprintServerComponent> server, out WGBlueprintHunt hunt)
    {
        server = default;
        hunt = default!;
        if (!TryGetDatabase(console, out var uid, out _) || !TryComp<WGBlueprintServerComponent>(uid, out var state)
            || state.Hunt is not { } running)
            return false;

        server = (uid, state);
        hunt = running;
        return true;
    }

    /// <summary>Goes over the running hunts: time limits, sites that are empty or gone, waypoints and public signals.</summary>
    public void TendHunts()
    {
        var now = _timing.CurTime;
        var running = new List<Entity<WGBlueprintServerComponent>>();
        var query = AllEntityQuery<WGBlueprintServerComponent>();
        while (query.MoveNext(out var uid, out var state))
        {
            if (state.Hunt != null)
                running.Add((uid, state));
        }

        foreach (var server in running)
        {
            if (server.Comp.Hunt is not { } hunt)
                continue;

            if (!hunt.SiteReleased && SiteGone(hunt))
            {
                if (LostShards(hunt) > 0)
                {
                    EndHunt(server, TakenByTheGame(hunt) ? WGBlueprintHuntEnd.SiteLost : WGBlueprintHuntEnd.Destroyed);
                    continue;
                }

                // They were all carried off before it went.
                ReleaseSite(server, hunt);
            }

            if (hunt.Shards.Count == 0 && hunt.Pending.Count == 0)
            {
                EndHunt(server, WGBlueprintHuntEnd.Recovered);
                continue;
            }

            FollowDerelict(hunt);
            if (!hunt.SiteReleased && hunt.Pending.Count == 0)
            {
                hunt.There = hunt.Shards.Where(shard => AtSite(hunt, shard)).ToHashSet();
                hunt.Searched |= hunt.There.Count < hunt.Patterns.Count;
                if (hunt.There.Count == 0)
                {
                    ReleaseSite(server, hunt);
                    UpdateConsoles(server);
                }
            }

            // The crew has its shards; whether they are ever decoded, the server has to be free for others again.
            if (hunt.SiteReleased && now >= ReturnBy(hunt))
            {
                EndHunt(server, WGBlueprintHuntEnd.TimeUp);
                continue;
            }

            if (hunt.EndsAt == null && !hunt.SiteReleased && CrewArrived(hunt))
            {
                hunt.EndsAt = now + TimeSpan.FromMinutes(_cfg.GetCVar(WGBlueprintCVars.SearchMinutes));
                hunt.Warned = false;
                Tell(hunt, Loc.GetString("wg-blueprint-hunt-arrived", ("site", hunt.Site), ("minutes", (int) _cfg.GetCVar(WGBlueprintCVars.SearchMinutes))));
                UpdateConsoles(server);
            }

            if (!hunt.SiteReleased)
            {
                var until = hunt.EndsAt ?? hunt.ArriveBy;
                if (now >= until)
                {
                    EndHunt(server, hunt.EndsAt == null ? WGBlueprintHuntEnd.NeverArrived : WGBlueprintHuntEnd.OutOfTime);
                    continue;
                }

                if (!hunt.Warned && until - now <= WarnBefore)
                {
                    hunt.Warned = true;
                    Tell(hunt, Loc.GetString(hunt.EndsAt == null ? "wg-blueprint-hunt-warn-arrive" : "wg-blueprint-hunt-warn-end",
                        ("site", hunt.Site), ("minutes", (int) WarnBefore.TotalMinutes)));
                }
            }

            SendSignal(server, hunt);
            MarkWaypoint(hunt);
        }
    }

    /// <summary>When a hunt with no shard left at its site ends, decoded or not.</summary>
    private TimeSpan ReturnBy(WGBlueprintHunt hunt)
    {
        return hunt.ReleasedAt + TimeSpan.FromMinutes(_cfg.GetCVar(WGBlueprintCVars.ReturnMinutes));
    }

    /// <summary>How many of a hunt's shards went with its site: never one that had left it.</summary>
    private int LostShards(WGBlueprintHunt hunt)
    {
        return hunt.SiteReleased ? 0 : hunt.Lost + hunt.Pending.Count + hunt.Shards.Count(shard => GoesWithSite(hunt, shard));
    }

    /// <summary>
    /// Whether a shard goes with a site that is gone. It was there at the last look and is there now, as somebody may have
    /// left with it since. One that isn't being deleted yet doesn't count while somebody holds it.
    /// </summary>
    private bool GoesWithSite(WGBlueprintHunt hunt, EntityUid shard)
    {
        if (!hunt.There.Contains(shard) || !TryComp(shard, out TransformComponent? xform)
            || !TerminatingOrDeleted(shard) && IsCarried(shard))
            return false;

        if (hunt.SiteIndex < 0)
            return hunt.Derelict is { } derelict && xform.GridUid == derelict;

        return xform.MapID == hunt.Position.MapId && (xform.GridUid is not { } grid || OnSiteGrid(hunt.Ground, grid));
    }

    /// <summary>A line to whoever paid alone.</summary>
    private void TellPayer(WGBlueprintHunt hunt, string text)
    {
        if (hunt.PayerUser is { } payer && _players.TryGetSessionById(payer, out var session) && !TerminatingOrDeleted(hunt.PayerBody))
            _chat.ChatMessageToManyFiltered(Filter.SinglePlayer(session), ChatChannel.Radio, text, text, hunt.PayerBody, false, true, null);
    }

    /// <summary>A line on the radio of the hunters' ship and to whoever paid.</summary>
    private void Tell(WGBlueprintHunt hunt, string text)
    {
        var filter = Filter.Empty();
        var source = hunt.PayerBody;
        if (ShipOf(hunt) is { } ship)
        {
            filter.AddInGrid(ship, EntityManager);
            source = ship;
        }

        if (hunt.PayerUser is { } payer && _players.TryGetSessionById(payer, out var session))
            filter.AddPlayer(session);

        if (!TerminatingOrDeleted(source))
            _chat.ChatMessageToManyFiltered(filter, ChatChannel.Radio, text, text, source, false, true, null);
    }

    /// <summary>A shard is being deleted. It still lies where it was; by its shutdown it would be nowhere.</summary>
    private void OnShardTerminating(Entity<WGBlueprintShardComponent> ent, ref EntityTerminatingEvent args)
    {
        if (ent.Comp.Server is not { } uid || !TryComp<WGBlueprintServerComponent>(uid, out var state) || state.Hunt is not { } hunt)
            return;

        // It goes with its world or derelict; the next look at the hunt settles what that means. One that had left the site
        // was decoded, sold or destroyed by somebody, which never pays anything back.
        var lost = !hunt.SiteReleased && SiteGone(hunt) && GoesWithSite(hunt, ent);
        hunt.Shards.Remove(ent);
        hunt.There.Remove(ent);
        if (lost)
        {
            hunt.Lost++;
            return;
        }

        hunt.Searched = true;
        if (hunt.Shards.Count == 0 && hunt.Pending.Count == 0 && hunt.Lost == 0)
            EndHunt((uid, state), WGBlueprintHuntEnd.Recovered);
        else
            UpdateConsoles(uid);
    }

    /// <summary>
    /// Ends the hunt early: shards lying at the site go. Shards someone carries, and shards taken off the site, stay.
    /// </summary>
    public void Abandon(EntityUid server, EntityUid? user = null)
    {
        if (TryComp<WGBlueprintServerComponent>(server, out var state))
            EndHunt((server, state), WGBlueprintHuntEnd.Abandoned, user);
    }

    /// <summary>Lets go of a hunt's shards: those lying at the site are removed, the rest stay where they are unless all go.</summary>
    private void DropShards(WGBlueprintHunt hunt, bool all)
    {
        foreach (var uid in hunt.Shards.ToList())
        {
            if (!TryComp<WGBlueprintShardComponent>(uid, out var shard))
                continue;

            shard.Server = null;
            // Of a site that is gone, exactly the shards that are paid back go.
            var going = all || (SiteGone(hunt) ? GoesWithSite(hunt, uid) : AtSite(hunt, uid) && !IsCarried(uid));
            if (going && !TerminatingOrDeleted(uid))
                QueueDel(uid);
        }

        hunt.Shards.Clear();
        hunt.Pending.Clear();
    }

    /// <summary>Ends a server's hunt: its site is given back, the fee too if the site was lost, and the wait starts.</summary>
    private void EndHunt(Entity<WGBlueprintServerComponent> server, WGBlueprintHuntEnd reason, EntityUid? user = null)
    {
        if (server.Comp.Hunt is not { } hunt)
            return;

        server.Comp.Hunt = null;
        _tally.CountEnd(reason);
        var share = 0f;
        if (reason == WGBlueprintHuntEnd.SiteLost)
            share = LostShards(hunt) / (float) Math.Max(1, hunt.Patterns.Count);
        else if (reason == WGBlueprintHuntEnd.SwitchedOff)
            share = (hunt.Shards.Count + hunt.Pending.Count) / (float) Math.Max(1, hunt.Patterns.Count);

        DropShards(hunt, all: reason == WGBlueprintHuntEnd.SwitchedOff);
        ReleaseSite(server, hunt);
        DropWaypoint(hunt);
        if (share > 0f)
            Refund(server, hunt, share);

        // Nobody waits for a hunt they couldn't finish.
        TimeSpan? waitFrom = share > 0f ? null : _timing.CurTime;
        server.Comp.WaitFrom = waitFrom;
        // A server that is being deleted is on no grid any more.
        var aboard = Transform(server).GridUid ?? hunt.Ship;
        if (aboard is { } grid && !TerminatingOrDeleted(grid))
            EnsureComp<WGBlueprintGridComponent>(grid).WaitFrom = waitFrom;

        server.Comp.LastHunt = hunt;
        server.Comp.Outcome = Loc.GetString("wg-blueprint-hunt-ended", ("reason", reason.ToString()), ("site", hunt.Site), ("refund", share > 0f ? 1 : 0));
        if (reason is not (WGBlueprintHuntEnd.Recovered or WGBlueprintHuntEnd.Abandoned or WGBlueprintHuntEnd.ServerLost))
            Tell(hunt, server.Comp.Outcome);

        var by = user is { } uid ? $"{ToPrettyString(uid)}" : "nobody";
        _adminLog.Add(LogType.WGBlueprints, reason == WGBlueprintHuntEnd.Abandoned ? LogImpact.Medium : LogImpact.Low,
            $"The tier {hunt.Tier} pattern hunt of {hunt.PayerName} for server {ToPrettyString(server)} at {hunt.Site} ({hunt.World}) ended: {reason}, by {by}. Share of the fee given back: {share}");
        UpdateConsoles(server);
        if (aboard is { } shared && !TerminatingOrDeleted(shared))
            UpdateOtherConsoles(shared, server);
    }

    /// <summary>A research server taken apart loses its hunt; its ship still has to wait for the next.</summary>
    private void OnServerShutdown(Entity<WGBlueprintServerComponent> ent, ref ComponentShutdown args)
    {
        EndHunt(ent, WGBlueprintHuntEnd.ServerLost);
    }

    #endregion
}
