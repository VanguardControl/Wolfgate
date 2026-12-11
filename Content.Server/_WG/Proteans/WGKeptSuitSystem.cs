using System.Linq;
using System.Threading.Tasks;
using Content.Server._NF.CryoSleep;
using Content.Server._WG.Augments;
using Content.Server.Chat.Managers;
using Content.Server.Database;
using Content.Server.Mind;
using Content.Server.Preferences.Managers;
using Content.Shared._WG.Modsuits;
using Content.Shared._WG.Modsuits.Components;
using Content.Shared._WG.Modsuits.Systems;
using Content.Shared._WG.Proteans;
using Content.Shared.Administration.Logs;
using Content.Shared.Clothing;
using Content.Shared.Cuffs;
using Content.Shared.Cuffs.Components;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Content.Shared.Ghost;
using Content.Shared.Humanoid;
using Content.Shared.Inventory;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Preferences;
using Robust.Server.Player;
using Robust.Shared.Containers;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Proteans;

/// <summary>
/// The kept suit bought in the creator, through a round. A loadout brings the harness in; on spawn it takes the plate
/// the loadout or the creator picked, the modules it was saved with and its neglect count, and is marked as its
/// buyer's. At round end, a harness held by a character who is alive, not cuffed and in their own body (or ghosted
/// out of it, or asleep in cryo), as augments are kept, is saved: its buyer keeps its modules; anyone else holding it
/// takes it, as stolen augments are, and the buyer loses it. Repeated starvation lapses the purchase, and a freed one
/// is lost. Buying and selling is <c>ServerPreferencesManager.SettleKeptSuit</c>.
/// </summary>
public sealed partial class WGKeptSuitSystem : EntitySystem
{
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private IServerPreferencesManager _preferences = default!;
    [Dependency] private ISharedAdminLogManager _adminLog = default!;
    [Dependency] private CryoSleepSystem _cryoSleep = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private MindSystem _mind = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private ModSuitSystem _modSuit = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedCuffableSystem _cuffs = default!;
    [Dependency] private WGAugmentSystem _augments = default!;
    [Dependency] private WGProteanKeptSystem _kept = default!;

    /// <summary>A character a player spawned as this round: whose it is, its mind and its body.</summary>
    internal sealed record KeptCharacter(WGKeptSuitOwner Owner, EntityUid Mind, EntityUid Body);

    private readonly Dictionary<NetUserId, KeptCharacter> _played = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<PlayerSpawnCompleteEvent>(OnPlayerSpawnComplete);
        SubscribeLocalEvent<RoundEndedEvent>(_ => SaveAllAtRoundEnd());
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _played.Clear());
        SubscribeLocalEvent<WGKeptSuitOwnerComponent, WGProteanKeptNeglectedEvent>(OnNeglected);
        SubscribeLocalEvent<WGKeptSuitOwnerComponent, WGProteanKeptFreedEvent>(OnFreed);
    }

    private void OnPlayerSpawnComplete(PlayerSpawnCompleteEvent args)
    {
        // Selection is locked once a player joins, so the selected slot is the one that spawned.
        if (!HasComp<HumanoidAppearanceComponent>(args.Mob)
            || _preferences.GetPreferencesOrNull(args.Player.UserId) is not { SelectedCharacter: HumanoidCharacterProfile selected } prefs
            || selected.Name != args.Profile.Name
            || !_mind.TryGetMind(args.Mob, out var mind, out _))
            return;

        OnSpawned(args.Mob, new WGKeptSuitOwner(args.Player.UserId, prefs.SelectedCharacterIndex), mind, args.Profile, args.JobId);
    }

    /// <summary>Notes the character, and fits out the kept harness a loadout put on its back.</summary>
    internal void OnSpawned(EntityUid mob, WGKeptSuitOwner owner, EntityUid mind, HumanoidCharacterProfile profile, string? jobId)
    {
        Track(new KeptCharacter(owner, mind, mob));
        if (_inventory.TryGetSlotEntity(mob, "back", out var back)
            && HasComp<WGProteanKeptHarnessComponent>(back)
            && !HasComp<WGKeptSuitOwnerComponent>(back))
            Outfit(back.Value, owner, profile, jobId);
    }

    internal void Track(KeptCharacter character)
    {
        _played[character.Owner.User] = character;
    }

    /// <summary>
    /// Puts the bought plate, the saved modules and the neglect count on a harness a loadout brought in, and marks it
    /// as the buyer's in place of any harness of an earlier life. A character that owns none loses the harness.
    /// </summary>
    internal void Outfit(EntityUid harness, WGKeptSuitOwner owner, HumanoidCharacterProfile profile, string? jobId)
    {
        if (!_proto.TryIndex(WGKeptSuitRules.Shop, out var shop)
            || !TryComp(harness, out ModSuitComponent? suitComp)
            || !TryComp(harness, out WGProteanKeptHarnessComponent? keptHarness))
            return;

        var suit = profile.KeptSuit;
        if (!suit.Owned)
        {
            Log.Warning($"User {owner.User}'s {profile.Name} spawned with a kept harness they don't own; it was removed.");
            QueueDel(harness);
            return;
        }

        var earlier = EntityQueryEnumerator<WGKeptSuitOwnerComponent>();
        while (earlier.MoveNext(out _, out var mark))
        {
            if (mark.Buyer == owner)
                mark.Buyer = null;
        }

        var plate = LoadoutPlate(profile, jobId) ?? suit.Plate ?? shop.Standard;
        if (!WGKeptSuitRules.Owns(suit, plate, shop))
            plate = shop.Standard;
        if ((suitComp.Pattern ?? shop.Standard) != plate && !_kept.TrySetPattern(harness, plate))
            Log.Warning($"Couldn't put plate {plate} on the kept harness of user {owner.User}'s {profile.Name}.");

        var coords = Transform(harness).Coordinates;
        foreach (var id in suit.Modules)
        {
            if (!_proto.HasIndex(id))
                continue;

            var module = SpawnAtPosition(id, coords);
            if (_modSuit.TryFitModule((harness, suitComp), module))
                continue;

            Log.Warning($"Saved module {id} didn't fit the kept harness of user {owner.User}'s {profile.Name}.");
            Del(module);
        }

        keptHarness.NeglectCollapses = suit.Neglect;
        Dirty(harness, keptHarness);
        EnsureComp<WGKeptSuitOwnerComponent>(harness).Buyer = owner;
    }

    /// <summary>The faction plate the role's picked loadout brings the suit in, if it brings one.</summary>
    private ProtoId<ModPatternPrototype>? LoadoutPlate(HumanoidCharacterProfile profile, string? jobId)
    {
        if (jobId == null || !profile.Loadouts.TryGetValue(LoadoutSystem.GetJobPrototype(jobId), out var role))
            return null;

        foreach (var loadouts in role.SelectedLoadouts.Values)
        {
            foreach (var loadout in loadouts)
            {
                if (!_proto.TryIndex(loadout.Prototype, out var proto))
                    continue;

                foreach (var effect in proto.Effects.OfType<WGOwnsKeptSuitLoadoutEffect>())
                {
                    if (effect.Plate is { } plate)
                        return plate;
                }
            }
        }

        return null;
    }

    /// <summary>Saves or hands over every bought harness in play.</summary>
    internal Task SaveAllAtRoundEnd()
    {
        var harnesses = new List<Entity<WGKeptSuitOwnerComponent>>();
        var query = EntityQueryEnumerator<WGKeptSuitOwnerComponent>();
        while (query.MoveNext(out var uid, out var mark))
        {
            harnesses.Add((uid, mark));
        }

        return Task.WhenAll(harnesses.Select(SaveAtRoundEnd).OfType<Task>().ToList());
    }

    /// <summary>
    /// A harness its buyer holds safely keeps its modules and neglect; one another character holds safely becomes
    /// theirs and the buyer loses it. One nobody holds safely changes nothing.
    /// </summary>
    internal Task? SaveAtRoundEnd(Entity<WGKeptSuitOwnerComponent> harness)
    {
        if (harness.Comp.Buyer is not { } owner
            || Possessor(harness) is not { } holder
            || !TryComp(harness, out ModSuitComponent? suit)
            || !_proto.TryIndex(WGKeptSuitRules.Shop, out var shop))
            return null;

        var modules = _kept.GetModules(harness)
            .Select(m => MetaData(m).EntityPrototype?.ID)
            .OfType<string>()
            .Select(m => new EntProtoId(m))
            .ToList();
        var neglect = CompOrNull<WGProteanKeptHarnessComponent>(harness)?.NeglectCollapses ?? 0;

        if (holder.Owner == owner)
            return Write(owner, profile => Kept(profile, modules, neglect), null);

        var pattern = suit.Pattern ?? shop.Standard;
        harness.Comp.Buyer = holder.Owner;
        _adminLog.Add(LogType.WGProtean, LogImpact.Medium,
            $"kept harness {ToPrettyString(harness):harness} ended the round with {ToPrettyString(holder.Body):player}, so it passes from user {owner.User} slot {owner.Slot} to them");

        return Task.WhenAll(
            Write(owner, profile => profile.KeptSuit.Owned ? profile.WithKeptSuit(WGKeptSuitRules.Lost()) : null, "wg-kept-suit-stolen"),
            Write(holder.Owner, profile => Claimed(profile, shop, pattern, modules, neglect), "wg-kept-suit-claimed"));
    }

    /// <summary>The buyer's profile with the modules and neglect the harness ended the round with.</summary>
    private static HumanoidCharacterProfile? Kept(HumanoidCharacterProfile profile, List<EntProtoId> modules, int neglect)
    {
        if (!profile.KeptSuit.Owned)
            return null;

        var suit = profile.KeptSuit.Clone();
        suit.Modules = modules;
        suit.Neglect = Math.Max(suit.Neglect, neglect);
        return suit.Equals(profile.KeptSuit) ? null : profile.WithKeptSuit(suit);
    }

    /// <summary>
    /// The holder's profile with the harness theirs: as bought with the plate it wears, or that plate added to the one
    /// they own. Null if they can't own one or gain nothing.
    /// </summary>
    private static HumanoidCharacterProfile? Claimed(HumanoidCharacterProfile profile,
        WGKeptSuitShopPrototype shop,
        ProtoId<ModPatternPrototype> pattern,
        List<EntProtoId> modules,
        int neglect)
    {
        if (!WGKeptSuitRules.CanOwn(profile.Species))
            return null;

        var sold = shop.Offer(pattern) != null;
        var suit = profile.KeptSuit.Clone();
        if (!suit.Owned)
        {
            suit = new WGKeptSuit
            {
                Owned = true,
                OwnedPlates = sold ? new List<ProtoId<ModPatternPrototype>> { pattern } : new(),
                Modules = modules,
                Neglect = neglect,
            };
            suit.Plate = WGKeptSuitRules.StartingPlate(pattern, suit.OwnedPlates, shop);
        }
        else if (sold && !suit.OwnedPlates.Contains(pattern))
        {
            suit.OwnedPlates.Add(pattern);
        }
        else
        {
            return null;
        }

        return profile.WithKeptSuit(suit.AsOwned());
    }

    /// <summary>The character holding an item, if it is a played one, alive, uncuffed and in their own body.</summary>
    private KeptCharacter? Possessor(EntityUid item)
    {
        if (Holder(item) is not { } holder)
            return null;

        foreach (var played in _played.Values)
        {
            if (played.Body == holder && IsSafe(played))
                return played;
        }

        return null;
    }

    /// <summary>The first mob up the containers an item is in: who wears or carries it.</summary>
    private EntityUid? Holder(EntityUid item)
    {
        var uid = item;
        while (_container.TryGetContainingContainer(uid, out var container))
        {
            uid = container.Owner;
            if (HasComp<MobStateComponent>(uid))
                return uid;
        }

        return null;
    }

    /// <summary>
    /// As augments are kept: alive in the body it spawned in, or alive with its player ghosted out, or asleep in cryo;
    /// and, for custody, not cuffed.
    /// </summary>
    internal bool IsSafe(KeptCharacter played)
    {
        var body = played.Body;
        if (TerminatingOrDeleted(body)
            || _mobState.IsDead(body)
            || TryComp(body, out CuffableComponent? cuffable) && _cuffs.IsCuffed((body, cuffable)))
            return false;

        if (_cryoSleep.HasCryosleepingBody(played.Owner.User))
            return true;

        return _mind.TryGetMind(played.Owner.User, out var mind)
               && mind.Value.Owner == played.Mind
               && (mind.Value.Comp.OwnedEntity == body
                   || HasComp<GhostComponent>(mind.Value.Comp.OwnedEntity) && !_mind.TryGetMind(body, out _, out _));
    }

    /// <summary>Counts a starvation on the buyer's profile, and lapses the purchase once there are enough.</summary>
    private void OnNeglected(Entity<WGKeptSuitOwnerComponent> ent, ref WGProteanKeptNeglectedEvent args)
    {
        if (ent.Comp.Buyer is not { } owner || !_proto.TryIndex(WGKeptSuitRules.Shop, out var shop))
            return;

        var collapses = args.Collapses;
        var lapse = collapses >= shop.NeglectLapse;
        if (lapse)
        {
            ent.Comp.Buyer = null;
            _adminLog.Add(LogType.WGProtean, LogImpact.Medium,
                $"kept harness {ToPrettyString(ent.Owner):harness} starved {collapses} times; user {owner.User} slot {owner.Slot} loses the purchase");
        }

        Write(owner,
            profile =>
            {
                if (!profile.KeptSuit.Owned)
                    return null;
                if (lapse)
                    return profile.WithKeptSuit(WGKeptSuitRules.Lost());
                if (profile.KeptSuit.Neglect >= collapses)
                    return null;

                var suit = profile.KeptSuit.Clone();
                suit.Neglect = collapses;
                return profile.WithKeptSuit(suit);
            },
            lapse ? "wg-kept-suit-lapsed" : "wg-kept-suit-neglected",
            ("count", collapses),
            ("limit", shop.NeglectLapse));
    }

    /// <summary>A freed kept Protean is gone, and so is the purchase.</summary>
    private void OnFreed(Entity<WGKeptSuitOwnerComponent> ent, ref WGProteanKeptFreedEvent args)
    {
        if (ent.Comp.Buyer is not { } owner)
            return;

        ent.Comp.Buyer = null;
        _adminLog.Add(LogType.WGProtean, LogImpact.Medium,
            $"kept harness {ToPrettyString(ent.Owner):harness} was freed; user {owner.User} slot {owner.Slot} loses the purchase");
        Write(owner, profile => profile.KeptSuit.Owned ? profile.WithKeptSuit(WGKeptSuitRules.Lost()) : null, "wg-kept-suit-freed");
    }

    /// <summary>
    /// Changes a character's profile, online or not, after the augments' writes queued before it, telling the player
    /// with <paramref name="message"/> if it changed.
    /// </summary>
    private Task Write(WGKeptSuitOwner owner,
        Func<HumanoidCharacterProfile, HumanoidCharacterProfile?> change,
        string? message,
        params (string, object)[] args)
    {
        return _augments.Queued(owner.User, () => WriteProfile(owner, change, message, args));
    }

    private async Task WriteProfile(WGKeptSuitOwner owner,
        Func<HumanoidCharacterProfile, HumanoidCharacterProfile?> change,
        string? message,
        (string, object)[] args)
    {
        try
        {
            if (_players.TryGetSessionById(owner.User, out var session)
                && _preferences.TryGetCachedPreferences(owner.User, out var cached))
            {
                if (cached.Characters.GetValueOrDefault(owner.Slot) is not HumanoidCharacterProfile profile
                    || change(profile) is not { } updated)
                    return;

                if (message != null)
                    _chat.DispatchServerMessage(session, Loc.GetString(message, args.Append(("name", profile.Name)).ToArray()));

                var selected = cached.SelectedCharacterIndex;
                await _preferences.SetProfile(owner.User, owner.Slot, updated);

                // An authoritative save selects its slot, and the bank writes to the selected one.
                if (selected != owner.Slot
                    && _preferences.GetPreferencesOrNull(owner.User)?.Characters.GetValueOrDefault(selected) is { } current)
                    await _preferences.SetProfile(owner.User, selected, current);
                _preferences.ResendPreferences(owner.User);
                return;
            }

            var stored = await _db.GetPlayerPreferencesAsync(owner.User, default);
            if (stored?.Characters.GetValueOrDefault(owner.Slot) is HumanoidCharacterProfile offline
                && change(offline) is { } rest)
                await _db.SaveCharacterSlotAsync(owner.User, rest, owner.Slot);
        }
        catch (Exception e)
        {
            Log.Error($"Failed to write the kept suit of user {owner.User}'s character {owner.Slot}: {e}");
        }
    }
}
