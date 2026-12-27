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
using Content.Shared.DoAfter;
using Content.Shared.GameTicking;
using Content.Shared.Ghost;
using Content.Shared.Humanoid;
using Content.Shared.Inventory;
using Content.Shared.Inventory.Events;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Preferences;
using Robust.Server.Player;
using Robust.Shared.Containers;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.Proteans;

/// <summary>
/// The bonded suit bought in the creator, through a round. A loadout brings the harness in; on spawn it takes the plate
/// the loadout or the creator picked, the modules it was saved with and its neglect count, and is marked as its
/// buyer's. While one marked as theirs is still about they don't get another (the OneOut partial). At round end, a
/// harness held by a character who is alive, not cuffed and in their own body (or ghosted out of it, or asleep in cryo),
/// as augments are kept, is saved: its buyer keeps its modules; anyone else who has worn it for a while this round takes
/// it, marked as found, and the buyer loses it, unless that would gain them nothing or they are a judge. The saved modules
/// follow the harness meanwhile (the Modules partial). Repeated neglect lapses the purchase, a round its buyer ends with it
/// fed takes one starvation off, and a freed one is lost. Buying and selling is
/// <c>ServerPreferencesManager.SettleBondedSuit</c>; what staff can do to it is in the Staff partial.
/// </summary>
public sealed partial class WGBondedSuitSystem : EntitySystem
{
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private IServerPreferencesManager _preferences = default!;
    [Dependency] private IDependencyCollection _dependencies = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private ISharedAdminLogManager _adminLog = default!;
    [Dependency] private CryoSleepSystem _cryoSleep = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private MindSystem _mind = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private ModSuitSystem _modSuit = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedCuffableSystem _cuffs = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private WGAugmentSystem _augments = default!;
    [Dependency] private WGProteanBondedSystem _bonded = default!;

    /// <summary>A character a player spawned as this round: whose it is, its mind, its body and its job.</summary>
    internal sealed record BondedCharacter(WGBondedSuitOwner Owner, EntityUid Mind, EntityUid Body, string? Job);

    private readonly Dictionary<NetUserId, BondedCharacter> _played = new();

    /// <summary>Buyers whose neglect doesn't go down this round: their suit starved in it, or it has gone down already.</summary>
    private readonly HashSet<WGBondedSuitOwner> _noRelief = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<PlayerSpawnCompleteEvent>(OnPlayerSpawnComplete);
        SubscribeLocalEvent<RoundEndedEvent>(_ => SaveAllAtRoundEnd());
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => OnRoundRestart());
        SubscribeLocalEvent<WGBondedSuitOwnerComponent, GotEquippedEvent>(OnEquipped);
        SubscribeLocalEvent<WGBondedSuitOwnerComponent, GotUnequippedEvent>(OnUnequipped);
        SubscribeLocalEvent<WGBondedSuitOwnerComponent, WGProteanBondedNeglectAttemptEvent>(OnNeglectAttempt);
        SubscribeLocalEvent<WGBondedSuitOwnerComponent, WGProteanBondedNeglectedEvent>(OnNeglected);
        SubscribeLocalEvent<WGBondedSuitOwnerComponent, WGProteanBondedFreedEvent>(OnFreed);
        InitializeInRound();
        InitializeSwap();
        InitializeModules();
    }

    private void OnRoundRestart()
    {
        ForgetHarnesses();
        _played.Clear();
        _noRelief.Clear();
        ClearInRound();
    }

    private void OnPlayerSpawnComplete(PlayerSpawnCompleteEvent args)
    {
        // Selection is locked once a player joins, so the selected slot is the one that spawned.
        if (!HasComp<HumanoidAppearanceComponent>(args.Mob)
            || _preferences.GetPreferencesOrNull(args.Player.UserId) is not { SelectedCharacter: HumanoidCharacterProfile selected } prefs
            || selected.Name != args.Profile.Name
            || !_mind.TryGetMind(args.Mob, out var mind, out _))
            return;

        OnSpawned(args.Mob, new WGBondedSuitOwner(args.Player.UserId, prefs.SelectedCharacterIndex), mind, args.Profile, args.JobId);
    }

    /// <summary>
    /// Notes the character, and fits out the bonded harness a loadout put on its back, or takes it away again if their last
    /// one is still about.
    /// </summary>
    internal void OnSpawned(EntityUid mob, WGBondedSuitOwner owner, EntityUid mind, HumanoidCharacterProfile profile, string? jobId)
    {
        Track(new BondedCharacter(owner, mind, mob, jobId));
        if (!_inventory.TryGetSlotEntity(mob, BackSlot, out var back)
            || !HasComp<WGProteanBondedHarnessComponent>(back)
            || HasComp<WGBondedSuitOwnerComponent>(back))
            return;

        if (profile.BondedSuit.Owned && Outstanding(owner) != null)
            Withhold(mob, back.Value, owner, profile, jobId);
        else
            Outfit(back.Value, owner, profile, jobId);
    }

    internal void Track(BondedCharacter character)
    {
        _played[character.Owner.User] = character;
        MarkInRound(character.Owner);
    }

    /// <summary>
    /// Puts the bought plate, the saved modules, the neglect count and the serial on a harness a loadout brought in, and
    /// marks it as the buyer's. A character that owns none loses the harness.
    /// </summary>
    internal void Outfit(EntityUid harness, WGBondedSuitOwner owner, HumanoidCharacterProfile profile, string? jobId)
    {
        if (!_proto.TryIndex(WGBondedSuitRules.Shop, out var shop)
            || !TryComp(harness, out ModSuitComponent? suitComp)
            || !TryComp(harness, out WGProteanBondedHarnessComponent? bondedHarness))
            return;

        var suit = profile.BondedSuit;
        if (!suit.Owned)
        {
            Log.Warning($"User {owner.User}'s {profile.Name} spawned with a bonded harness they don't own; it was removed.");
            QueueDel(harness);
            return;
        }

        var plate = LoadoutPlate(profile, jobId) ?? suit.Plate ?? shop.Standard;
        if (!WGBondedSuitRules.Owns(suit, plate, shop))
            plate = shop.Standard;
        if ((suitComp.Pattern ?? shop.Standard) != plate && !_bonded.TrySetPattern(harness, plate))
            Log.Warning($"Couldn't put plate {plate} on the bonded harness of user {owner.User}'s {profile.Name}.");

        var coords = Transform(harness).Coordinates;
        foreach (var id in suit.Modules)
        {
            if (!_proto.HasIndex(id))
                continue;

            var module = SpawnAtPosition(id, coords);
            if (_modSuit.TryFitModule((harness, suitComp), module))
                continue;

            Log.Warning($"Saved module {id} didn't fit the bonded harness of user {owner.User}'s {profile.Name}.");
            Del(module);
        }

        bondedHarness.NeglectCollapses = suit.Neglect;
        Dirty(harness, bondedHarness);
        _bonded.SetSerial(harness, owner.Serial);
        var mark = EnsureComp<WGBondedSuitOwnerComponent>(harness);
        mark.Buyer = owner;
        mark.Wearer = suitComp.Wearer;
        mark.WornSince = _timing.CurTime;
    }

    private void OnEquipped(Entity<WGBondedSuitOwnerComponent> ent, ref GotEquippedEvent args)
    {
        ent.Comp.Wearer = args.Equipee;
        ent.Comp.WornSince = _timing.CurTime;

        var strayed = ent.Comp.Buyer is { } owner && !IsBuyer(owner, args.Equipee);
        if (ent.Comp.Strayed && !strayed)
            ent.Comp.TakenBack = _timing.CurTime;
        ent.Comp.Strayed = strayed;
    }

    private void OnUnequipped(Entity<WGBondedSuitOwnerComponent> ent, ref GotUnequippedEvent args)
    {
        ent.Comp.Worn[args.Equipee] = WornFor(ent, args.Equipee);
        ent.Comp.Wearer = null;
    }

    /// <summary>How long a body has worn a bonded harness, all told.</summary>
    internal TimeSpan WornFor(Entity<WGBondedSuitOwnerComponent> harness, EntityUid body)
    {
        var worn = harness.Comp.Worn.GetValueOrDefault(body);
        return harness.Comp.Wearer == body ? worn + (_timing.CurTime - harness.Comp.WornSince) : worn;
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

                foreach (var effect in proto.Effects.OfType<WGOwnsBondedSuitLoadoutEffect>())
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
        // Whoever sleeps in cryo is on a paused map.
        var harnesses = new List<Entity<WGBondedSuitOwnerComponent>>();
        var query = AllEntityQuery<WGBondedSuitOwnerComponent>();
        while (query.MoveNext(out var uid, out var mark))
        {
            harnesses.Add((uid, mark));
        }

        return Task.WhenAll(harnesses.Select(SaveAtRoundEnd).OfType<Task>().ToList());
    }

    /// <summary>
    /// A harness its buyer holds safely keeps its modules and neglect, less one if it ends the round fed and was never
    /// neglected in it; one another character holds safely, and has worn for <see cref="WGBondedSuitShopPrototype.ClaimTime"/>,
    /// becomes theirs and the buyer loses it. One nobody holds safely changes nothing, so the list it left behind is what is
    /// still in it, nor does one held by someone who hasn't worn it long enough, or whom it would gain nothing, such as a
    /// Protean, who can't own it, or a judge, who can't keep it.
    /// </summary>
    internal Task? SaveAtRoundEnd(Entity<WGBondedSuitOwnerComponent> harness)
    {
        if (harness.Comp.Buyer is not { } owner
            || Possessor(harness) is not { } holder
            || !TryComp(harness, out ModSuitComponent? suit)
            || !_proto.TryIndex(WGBondedSuitRules.Shop, out var shop))
            return null;

        var modules = ModulesIn(harness);
        var bondedHarness = CompOrNull<WGProteanBondedHarnessComponent>(harness);
        var neglect = bondedHarness?.NeglectCollapses ?? 0;

        if (holder.Owner == owner)
        {
            var relief = _bonded.IsFed(harness) && _noRelief.Add(owner);
            if (relief && bondedHarness != null)
            {
                bondedHarness.NeglectCollapses = Math.Max(neglect - 1, 0);
                Dirty(harness, bondedHarness);
            }

            return Write(owner, profile => Saved(profile, modules, neglect, relief), null);
        }

        if (HasComp<WGProteanComponent>(holder.Body)
            || holder.Job is { } job && shop.ClaimBarred.Contains(job)
            || WornFor(harness, holder.Body) < shop.ClaimTime)
            return null;

        return Claim(harness, owner, holder, shop, suit.Pattern ?? shop.Standard, modules, neglect);
    }

    /// <summary>Passes a harness to whoever ended the round with it, if their profile gains by it; only then does its buyer lose it.</summary>
    private async Task Claim(Entity<WGBondedSuitOwnerComponent> harness,
        WGBondedSuitOwner owner,
        BondedCharacter holder,
        WGBondedSuitShopPrototype shop,
        ProtoId<ModPatternPrototype> pattern,
        List<EntProtoId> modules,
        int neglect)
    {
        var name = ToPrettyString(harness);
        var taker = ToPrettyString(holder.Body);
        if (!await Write(holder.Owner, profile => Claimed(profile, shop, pattern, modules, neglect), "wg-bonded-suit-claimed"))
            return;

        harness.Comp.Buyer = holder.Owner;
        harness.Comp.Strayed = false;
        _adminLog.Add(LogType.WGProtean, LogImpact.Medium,
            $"bonded harness {name:harness} ended the round with {taker:player}, so it passes from user {owner.User} slot {owner.Slot} to them");
        await Write(owner, profile => profile.BondedSuit.Owned ? profile.WithBondedSuit(WGBondedSuitRules.Lost(profile.BondedSuit)) : null, "wg-bonded-suit-stolen");
    }

    /// <summary>The buyer's profile with the modules and neglect the harness ended the round with, one less with relief.</summary>
    private static HumanoidCharacterProfile? Saved(HumanoidCharacterProfile profile, List<EntProtoId> modules, int neglect, bool relief)
    {
        if (!profile.BondedSuit.Owned)
            return null;

        var suit = profile.BondedSuit.Clone();
        suit.Modules = modules;
        suit.Neglect = Math.Max(Math.Max(suit.Neglect, neglect) - (relief ? 1 : 0), 0);
        return suit.Equals(profile.BondedSuit) ? null : profile.WithBondedSuit(suit);
    }

    /// <summary>
    /// The holder's profile with the harness theirs: one with the plate it wears, or that plate added to the one they own.
    /// What they gain is marked as found, so it sells back for nothing. Null if they can't own one or gain nothing.
    /// </summary>
    private static HumanoidCharacterProfile? Claimed(HumanoidCharacterProfile profile,
        WGBondedSuitShopPrototype shop,
        ProtoId<ModPatternPrototype> pattern,
        List<EntProtoId> modules,
        int neglect)
    {
        if (!WGBondedSuitRules.CanOwn(profile.Species))
            return null;

        var sold = shop.Offer(pattern) != null;
        var suit = profile.BondedSuit.Clone();
        if (!suit.Owned)
        {
            suit = new WGBondedSuit
            {
                Owned = true,
                OwnedPlates = sold ? new List<ProtoId<ModPatternPrototype>> { pattern } : new(),
                Modules = modules,
                Neglect = neglect,
                Found = true,
                Lost = suit.Lost,
            };
            suit.FoundPlates.AddRange(suit.OwnedPlates);
            suit.Plate = WGBondedSuitRules.StartingPlate(pattern, suit.OwnedPlates, shop);
        }
        else if (sold && !suit.OwnedPlates.Contains(pattern))
        {
            suit.OwnedPlates.Add(pattern);
            suit.FoundPlates.Add(pattern);
        }
        else
        {
            return null;
        }

        return profile.WithBondedSuit(suit.AsOwned());
    }

    /// <summary>The character holding an item, if it is a played one, alive, uncuffed and in their own body.</summary>
    private BondedCharacter? Possessor(EntityUid item)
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
    internal bool IsSafe(BondedCharacter played)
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

    /// <summary>
    /// A starvation isn't the buyer's neglect on someone else's back, after someone else took it off, or before the buyer
    /// has had it back for as long as neglect takes.
    /// </summary>
    private void OnNeglectAttempt(Entity<WGBondedSuitOwnerComponent> ent, ref WGProteanBondedNeglectAttemptEvent args)
    {
        if (ent.Comp.Buyer is not { } owner || !TryComp(ent, out WGProteanBondedHarnessComponent? harness))
            return;

        if (args.Wearer is { } wearer ? !IsBuyer(owner, wearer) : ent.Comp.Strayed)
            args.Cancelled = true;
        else if (_timing.CurTime < ent.Comp.TakenBack + harness.NeglectTime)
            args.Cancelled = true;
    }

    /// <summary>Whether a body is the buyer's: the one they spawned in, or one their mind is in.</summary>
    private bool IsBuyer(WGBondedSuitOwner owner, EntityUid body)
    {
        return _played.TryGetValue(owner.User, out var played) && played.Owner == owner && played.Body == body
               || _mind.TryGetMind(body, out _, out var mind) && mind.UserId == owner.User;
    }

    /// <summary>Counts a starvation on the buyer's profile, and lapses the purchase once there are enough.</summary>
    private void OnNeglected(Entity<WGBondedSuitOwnerComponent> ent, ref WGProteanBondedNeglectedEvent args)
    {
        if (ent.Comp.Buyer is not { } owner || !_proto.TryIndex(WGBondedSuitRules.Shop, out var shop))
            return;

        _noRelief.Add(owner);
        var collapses = args.Collapses;
        var lapse = collapses >= shop.NeglectLapse;
        if (lapse)
        {
            ent.Comp.Buyer = null;
            _adminLog.Add(LogType.WGProtean, LogImpact.Medium,
                $"bonded harness {ToPrettyString(ent.Owner):harness} starved {collapses} times; user {owner.User} slot {owner.Slot} loses the purchase");
        }

        _ = Write(owner,
            profile =>
            {
                if (!profile.BondedSuit.Owned)
                    return null;
                if (lapse)
                    return profile.WithBondedSuit(WGBondedSuitRules.Lost(profile.BondedSuit));
                if (profile.BondedSuit.Neglect >= collapses)
                    return null;

                var suit = profile.BondedSuit.Clone();
                suit.Neglect = collapses;
                return profile.WithBondedSuit(suit);
            },
            lapse ? "wg-bonded-suit-lapsed" : "wg-bonded-suit-neglected",
            ("count", collapses),
            ("limit", shop.NeglectLapse));
    }

    /// <summary>A freed bonded Protean is gone, and so is the purchase.</summary>
    private void OnFreed(Entity<WGBondedSuitOwnerComponent> ent, ref WGProteanBondedFreedEvent args)
    {
        if (ent.Comp.Buyer is not { } owner)
            return;

        ent.Comp.Buyer = null;
        ent.Comp.FreedFrom = owner;
        _adminLog.Add(LogType.WGProtean, LogImpact.Medium,
            $"bonded harness {ToPrettyString(ent.Owner):harness} was freed; user {owner.User} slot {owner.Slot} loses the purchase");
        _ = Write(owner, profile => profile.BondedSuit.Owned ? profile.WithBondedSuit(WGBondedSuitRules.Lost(profile.BondedSuit)) : null, "wg-bonded-suit-freed");
    }

    /// <summary>
    /// Changes a character's profile, online or not, after the augments' writes queued before it, telling the player
    /// with <paramref name="message"/> if it changed. Gives whether it did.
    /// </summary>
    private async Task<bool> Write(WGBondedSuitOwner owner,
        Func<HumanoidCharacterProfile, HumanoidCharacterProfile?> change,
        string? message,
        params (string, object)[] args)
    {
        var changed = false;
        await _augments.Queued(owner.User, async () => changed = await WriteProfile(owner, change, message, args));
        return changed;
    }

    private async Task<bool> WriteProfile(WGBondedSuitOwner owner,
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
                    return false;

                if (message != null)
                    _chat.DispatchServerMessage(session, Loc.GetString(message, args.Append(("name", profile.Name)).ToArray()));

                var selected = cached.SelectedCharacterIndex;
                await _preferences.SetProfile(owner.User, owner.Slot, updated);

                // An authoritative save selects its slot, and the bank writes to the selected one.
                if (selected != owner.Slot
                    && _preferences.GetPreferencesOrNull(owner.User)?.Characters.GetValueOrDefault(selected) is { } current)
                    await _preferences.SetProfile(owner.User, selected, current);
                _preferences.ResendPreferences(owner.User);
                return true;
            }

            var stored = await _db.GetPlayerPreferencesAsync(owner.User, default);
            if (stored?.Characters.GetValueOrDefault(owner.Slot) is not HumanoidCharacterProfile offline
                || change(offline) is not { } rest)
                return false;

            await _db.SaveCharacterSlotAsync(owner.User, rest, owner.Slot);
            return true;
        }
        catch (Exception e)
        {
            Log.Error($"Failed to write the bonded suit of user {owner.User}'s character {owner.Slot}: {e}");
            return false;
        }
    }
}
