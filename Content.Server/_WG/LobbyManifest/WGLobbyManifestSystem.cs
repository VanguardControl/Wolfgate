using Content.Server.GameTicking;
using Content.Shared._Mono.Company;
using Content.Shared._WG.Companies;
using Content.Shared._WG.FactionLock;
using Content.Shared._WG.LobbyManifest;
using Content.Shared._WG.NpcCrew;
using Content.Shared.Access.Systems;
using Content.Shared.GameTicking;
using Content.Shared.Ghost;
using Content.Shared.Mind;
using Content.Shared.Mobs.Components;
using Content.Shared.Roles.Jobs;
using Content.Shared.StatusIcon;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.LobbyManifest;

/// <summary>
/// Answers the lobby's crew manifest (#1432): every character a player has in the round, by name, role and faction.
/// NPCs, ghosts and admin observers are left out, and so is where anyone is or what they are doing.
/// </summary>
public sealed class WGLobbyManifestSystem : EntitySystem
{
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototype = default!;
    [Dependency] private SharedIdCardSystem _idCard = default!;
    [Dependency] private SharedJobSystem _jobs = default!;

    /// <summary>How often one player may ask, so an open window can't be used to load the server.</summary>
    private static readonly TimeSpan RequestCooldown = TimeSpan.FromSeconds(2);

    private readonly Dictionary<NetUserId, TimeSpan> _nextRequest = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<WGLobbyManifestRequestEvent>(OnRequest);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _nextRequest.Clear());
    }

    private void OnRequest(WGLobbyManifestRequestEvent ev, EntitySessionEventArgs args)
    {
        if (!Answers(args.SenderSession))
            return;

        var user = args.SenderSession.UserId;
        if (_nextRequest.TryGetValue(user, out var next) && _timing.RealTime < next)
            return;

        _nextRequest[user] = _timing.RealTime + RequestCooldown;
        var started = _ticker.RunLevel != GameRunLevel.PreRoundLobby;
        RaiseNetworkEvent(new WGLobbyManifestEvent(started ? Entries() : new List<WGLobbyManifestEntry>(), started),
            args.SenderSession.Channel);
    }

    /// <summary>
    /// Whether a player may see the manifest: only from the lobby, so nobody in the round, alive or a ghost, can ask for it
    /// with a modified client. A player in the round is always attached to a body or a ghost.
    /// </summary>
    public bool Answers(ICommonSession session) => session.AttachedEntity == null;

    /// <summary>The manifest: one entry per player-owned character body, disconnected players included.</summary>
    public List<WGLobbyManifestEntry> Entries()
    {
        var entries = new List<WGLobbyManifestEntry>();
        var query = EntityQueryEnumerator<MindComponent>();
        while (query.MoveNext(out var mindId, out var mind))
        {
            if (mind.UserId == null
                || mind.OwnedEntity is not { } body
                || !HasComp<MobStateComponent>(body)
                || HasComp<GhostComponent>(body))
                continue;

            var role = Loc.GetString("wg-lobby-manifest-unknown-role");
            var rank = int.MinValue;
            ProtoId<JobIconPrototype>? icon = null;
            if (_jobs.MindTryGetJob(mindId, out var job))
            {
                role = job.LocalizedName;
                rank = job.RealDisplayWeight;
                icon = job.Icon;
            }

            var companyRank = 0;
            if (_idCard.TryFindIdCard(body, out var card))
            {
                if (!string.IsNullOrWhiteSpace(card.Comp.LocalizedJobTitle))
                    role = card.Comp.LocalizedJobTitle;
                if (TryComp<WGCompanyRankIconComponent>(card, out var rankIcon))
                    companyRank = rankIcon.RankId;
            }

            var (faction, color) = Faction(body);
            entries.Add(new WGLobbyManifestEntry(Name(body), role, faction, rank, icon, companyRank, color));
        }

        return entries;
    }

    /// <summary>
    /// The body's faction name and colour, or the Vagrant label and no colour. The colour is the family's root company's
    /// when it is one (TSF, PDV), else the body's own company's, as in the ghost warp menu.
    /// </summary>
    private (string Name, Color? Color) Faction(EntityUid body)
    {
        if (!TryComp<CompanyComponent>(body, out var company))
            return (Loc.GetString("wg-lobby-manifest-vagrant"), null);

        var faction = WGCompanyFamily.Of(company.CompanyName.Id);
        if (faction.Length == 0)
            return (Loc.GetString("wg-lobby-manifest-vagrant"), null);

        var source = _prototype.TryIndex<CompanyPrototype>(faction, out var root) ? root
            : _prototype.TryIndex(company.CompanyName, out var own) ? own
            : null;
        return (WGFactionLockPolicy.DisplayName(faction, _prototype), source?.Color);
    }
}
