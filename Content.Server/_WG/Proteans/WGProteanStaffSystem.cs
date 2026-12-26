using System.Linq;
using Content.Server.Administration;
using Content.Server.Chat.Managers;
using Content.Server.Mind;
using Content.Shared._WG.Modsuits;
using Content.Shared._WG.Modsuits.Components;
using Content.Shared._WG.Modsuits.Systems;
using Content.Shared._WG.Proteans;
using Content.Shared.Administration.Logs;
using Content.Shared.Database;
using Content.Shared.Inventory;
using Content.Shared.Polymorph.Components;
using Content.Shared.Polymorph.Systems;
using Content.Shared.Popups;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Verbs;
using Robust.Server.Console;
using Robust.Shared.Containers;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Proteans;

/// <summary>What staff can do to a Protean in the round; each is also a word of the <c>protean</c> command.</summary>
public enum WGProteanStaffAction : byte
{
    Mass,
    Collapse,
    Rebuild,
    Release,
    Eject,
    Ride,
    Shape,
    Unstaple,
    Staple,
}

/// <summary>
/// Staff's control over Proteans: the Protean category under the admin verbs, and what the <c>protean</c> and
/// <c>bondedsuit</c> commands run. A target may be the Protean, its shape, seed or harness, or whoever wears it.
/// Everything done is logged as High.
/// </summary>
public sealed partial class WGProteanStaffSystem : EntitySystem
{
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private IConGroupController _groups = default!;
    [Dependency] private ISharedAdminLogManager _adminLog = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private MindSystem _mind = default!;
    [Dependency] private ModSuitSystem _modSuit = default!;
    [Dependency] private QuickDialogSystem _dialog = default!;
    [Dependency] private SharedChameleonProjectorSystem _projector = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedStorageSystem _storage = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGBondedSuitSystem _suits = default!;
    [Dependency] private WGNanomassSystem _nanomass = default!;
    [Dependency] private WGProteanBondedSystem _bonded = default!;
    [Dependency] private WGProteanCollapseSystem _collapse = default!;
    [Dependency] private WGProteanFormsSystem _forms = default!;
    [Dependency] private WGProteanHarnessSystem _harness = default!;
    [Dependency] private WGProteanWornSystem _worn = default!;

    /// <summary>The commands, whose permissions the verbs share.</summary>
    public const string BodyCommand = "protean";

    public const string SuitCommand = "bondedsuit";

    private static readonly EntProtoId BondedHarness = "WGBondedHarness";

    private static readonly VerbCategory Category = new("wg-protean-staff-category", "/Textures/Interface/character.svg.192dpi.png")
    {
        Parent = VerbCategory.Admin,
    };

    /// <summary>The Protean each member of staff last picked to put on someone.</summary>
    private readonly Dictionary<NetUserId, EntityUid> _picked = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<GetVerbsEvent<Verb>>(OnGetVerbs);
    }

    private void OnGetVerbs(GetVerbsEvent<Verb> args)
    {
        if (!TryComp(args.User, out ActorComponent? actor))
            return;

        var admin = actor.PlayerSession;
        if (_groups.CanCommand(admin, BodyCommand))
            AddBodyVerbs(args, admin);
        if (_groups.CanCommand(admin, SuitCommand) && _suits.OwnerOf(args.Target) is { } owner)
            AddSuitVerbs(args, admin, owner);
    }

    private void AddBodyVerbs(GetVerbsEvent<Verb> args, ICommonSession admin)
    {
        var target = args.Target;
        if (_picked.TryGetValue(admin.UserId, out var picked) && !TerminatingOrDeleted(picked) && picked != target && _inventory.HasSlot(target, WGProteanHarnessSystem.BackSlot))
            Add(args, "ride", () => Report(admin, WGProteanStaffAction.Ride, target, Do(admin, WGProteanStaffAction.Ride, picked, host: target)), ("name", picked));

        if (ProteanOf(target) is not { } protean)
            return;

        Add(args, "mass", () => _dialog.OpenDialog(admin,
            Loc.GetString("wg-protean-staff-verb-mass"),
            Loc.GetString("wg-protean-staff-mass-prompt"),
            (int mass) => Report(admin, WGProteanStaffAction.Mass, target, Do(admin, WGProteanStaffAction.Mass, target, mass: mass))));

        foreach (var action in Possible(target, protean))
        {
            Add(args, Word(action), () => Report(admin, action, target, Do(admin, action, target)));
        }

        if (HasComp<WGProteanWearableComponent>(protean) && !HasComp<WGProteanDormantComponent>(protean))
            Add(args, "pick", () => _picked[admin.UserId] = protean);
    }

    /// <summary>What applies to a target as it is now, but setting its mass and putting it on someone.</summary>
    private IEnumerable<WGProteanStaffAction> Possible(EntityUid target, EntityUid protean)
    {
        yield return HasComp<WGProteanDormantComponent>(protean) ? WGProteanStaffAction.Rebuild : WGProteanStaffAction.Collapse;
        if (DrivenBody(target) != null)
            yield return WGProteanStaffAction.Release;
        if (Rider(target) != null)
            yield return WGProteanStaffAction.Eject;
        if (Shape(protean) != null || HasComp<ChameleonDisguisedComponent>(protean))
            yield return WGProteanStaffAction.Shape;
        if (HasComp<WGProteanBondedComponent>(protean))
            yield return WGProteanStaffAction.Unstaple;
        if (HasComp<WGProteanFreedComponent>(protean))
            yield return WGProteanStaffAction.Staple;
    }

    private void AddSuitVerbs(GetVerbsEvent<Verb> args, ICommonSession admin, WGBondedSuitOwner owner)
    {
        Add(args, "suit-show", () => ShowSuit(admin, owner));
        Add(args, "suit-give", () => AskPlates(admin, owner, WGBondedSuitStaffAction.Give));
        Add(args, "suit-take", () => AskPlates(admin, owner, WGBondedSuitStaffAction.Take));
        Add(args, "suit-restore", () => RunSuit(admin, owner, WGBondedSuitStaffAction.Restore, ""));
        Add(args, "suit-clear", () => RunSuit(admin, owner, WGBondedSuitStaffAction.Clear, ""));
        Add(args, "suit-bring", () => RunSuit(admin, owner, WGBondedSuitStaffAction.Bring, ""));
    }

    private void AskPlates(ICommonSession admin, WGBondedSuitOwner owner, WGBondedSuitStaffAction action)
    {
        _dialog.OpenDialog(admin,
            Loc.GetString($"wg-protean-staff-verb-suit-{action.ToString().ToLowerInvariant()}"),
            Loc.GetString($"wg-protean-staff-plates-{action.ToString().ToLowerInvariant()}"),
            (string plates) => RunSuit(admin, owner, action, plates));
    }

    private async void RunSuit(ICommonSession admin, WGBondedSuitOwner owner, WGBondedSuitStaffAction action, string names)
    {
        var plates = _suits.ParsePlates(names, out var unknown);
        if (unknown.Count > 0)
        {
            Tell(admin, Loc.GetString("wg-protean-staff-plates-unknown", ("plates", string.Join(", ", unknown))));
            return;
        }

        var done = await _suits.Staff(owner, action, plates, admin.Name);
        Tell(admin, Loc.GetString(done ? "wg-protean-staff-suit-done" : "wg-protean-staff-suit-nothing"));
        ShowSuit(admin, owner);
    }

    private async void ShowSuit(ICommonSession admin, WGBondedSuitOwner owner)
    {
        if (await _suits.Describe(owner) is { } line)
            Tell(admin, line);
    }

    private void Add(GetVerbsEvent<Verb> args, string key, Action act, params (string, object)[] locArgs)
    {
        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString($"wg-protean-staff-verb-{key}", locArgs),
            Category = Category,
            Impact = LogImpact.High,
            Act = act,
        });
    }

    private void Report(ICommonSession admin, WGProteanStaffAction action, EntityUid target, bool done)
    {
        _popup.PopupCursor(ResultLine(action, done), admin, done ? PopupType.Medium : PopupType.MediumCaution);
    }

    private void Tell(ICommonSession admin, string line)
    {
        _chat.DispatchServerMessage(admin, line, suppressLog: true);
    }

    /// <summary>An action as the command and the strings spell it.</summary>
    public static string Word(WGProteanStaffAction action) => action.ToString().ToLowerInvariant();

    /// <summary>What to tell whoever asked for an action.</summary>
    public string ResultLine(WGProteanStaffAction action, bool done)
    {
        return Loc.GetString(done ? "wg-protean-staff-done" : $"wg-protean-staff-fail-{Word(action)}");
    }

    /// <summary>
    /// Does one thing to the Protean a target stands for, and logs who asked. <paramref name="mass"/> is for
    /// <see cref="WGProteanStaffAction.Mass"/>, <paramref name="host"/> for <see cref="WGProteanStaffAction.Ride"/>.
    /// </summary>
    public bool Do(ICommonSession? admin, WGProteanStaffAction action, EntityUid target, float mass = 0f, EntityUid? host = null)
    {
        if (TerminatingOrDeleted(target) || ProteanOf(target) is not { } protean)
            return false;

        // Taken before it happens: the target may not outlive it.
        var name = ToPrettyString(protean);
        var done = action switch
        {
            WGProteanStaffAction.Mass => SetMass(protean, mass),
            WGProteanStaffAction.Collapse => Collapse(protean),
            WGProteanStaffAction.Rebuild => Rebuild(protean),
            WGProteanStaffAction.Release => Release(target),
            WGProteanStaffAction.Eject => Eject(target),
            WGProteanStaffAction.Ride => host is { } body && Ride(protean, body),
            WGProteanStaffAction.Shape => EndShape(protean),
            WGProteanStaffAction.Unstaple => Unstaple(protean),
            WGProteanStaffAction.Staple => Staple(protean) != null,
            _ => false,
        };

        if (done)
        {
            _adminLog.Add(LogType.WGProtean, LogImpact.High,
                $"{admin?.Name ?? "The server console"} used staff control on Protean {name:protean}: {action}, mass {mass}, host {ToPrettyString(host):host}");
        }

        return done;
    }

    /// <summary>The Protean behind an entity: itself, or whose shape, seed or harness it is, or who the entity wears.</summary>
    public EntityUid? ProteanOf(EntityUid uid)
    {
        if (HasComp<WGProteanComponent>(uid))
            return uid;
        if (TryComp(uid, out WGProteanFormComponent? form))
            return form.Body;
        if (TryComp(uid, out WGProteanHostComponent? host))
            return host.Protean;
        if (TryComp(uid, out WGProteanHarnessComponent? harness))
            return harness.Protean;
        if (_collapse.GetOccupant(uid) is { } occupant)
            return occupant.Owner;

        return _inventory.TryGetSlotEntity(uid, WGProteanHarnessSystem.BackSlot, out var back)
            ? CompOrNull<WGProteanHarnessComponent>(back)?.Protean
            : null;
    }

    /// <summary>The worn Protean a target is, or carries.</summary>
    private Entity<WGProteanWornComponent>? Rider(EntityUid target)
    {
        var rider = CompOrNull<WGProteanHostComponent>(target)?.Protean ?? ProteanOf(target);
        return rider is { } uid && TryComp(uid, out WGProteanWornComponent? worn) ? (uid, worn) : null;
    }

    /// <summary>The body being driven, if the target is it or is the Protean driving it.</summary>
    private EntityUid? DrivenBody(EntityUid target)
    {
        if (HasComp<WGProteanControlledComponent>(target))
            return target;

        return Rider(target) is { } rider && HasComp<WGProteanControlledComponent>(rider.Comp.Host) ? rider.Comp.Host : null;
    }

    /// <summary>The puddle or animal a Protean is being; its body waits elsewhere.</summary>
    private Entity<WGProteanFormComponent>? Shape(EntityUid protean)
    {
        var query = AllEntityQuery<WGProteanFormComponent>();
        while (query.MoveNext(out var uid, out var form))
        {
            if (form.Body == protean && !TerminatingOrDeleted(uid) && !EntityManager.IsQueuedForDeletion(uid))
                return (uid, form);
        }

        return null;
    }

    private bool SetMass(EntityUid protean, float mass)
    {
        if (_nanomass.GetSeed(protean) is not { } seed)
            return false;

        _nanomass.SetMass(protean, Math.Clamp(mass, 0f, seed.Comp.MaxCharge));
        return true;
    }

    private bool Collapse(EntityUid protean)
    {
        EndShape(protean);
        return _collapse.TryCollapse(protean);
    }

    /// <summary>Stands a collapsed Protean up now, topped up to what rebuilding takes.</summary>
    private bool Rebuild(EntityUid protean)
    {
        if (!TryComp(protean, out WGProteanDormantComponent? dormant) || !TryComp(dormant.Seed, out WGProteanSeedComponent? seed))
            return false;

        if (_nanomass.GetMass(protean) < seed.ReformMass)
            _nanomass.SetMass(protean, seed.ReformMass);
        return _collapse.Reform((protean, dormant));
    }

    private bool Release(EntityUid target)
    {
        if (DrivenBody(target) is not { } body)
            return false;

        _worn.EndControl(body);
        return true;
    }

    /// <summary>Takes a rider off its host, unharmed. A sealed suit breaks its seal as loudly as it ever does.</summary>
    private bool Eject(EntityUid target)
    {
        if (Rider(target) is not { } rider)
            return false;

        _worn.Leave(rider, why: "wg-protean-staff-ejected");
        return true;
    }

    /// <summary>
    /// Puts a Protean on someone, whatever either was doing: it leaves its host and shape. Their bag goes into its harness as
    /// on any host; anything else on their back comes off.
    /// </summary>
    private bool Ride(EntityUid protean, EntityUid host)
    {
        if (protean == host || HasComp<WGProteanDormantComponent>(protean) || !HasComp<WGProteanWearableComponent>(protean) || HasComp<WGProteanHostComponent>(host))
            return false;

        EndShape(protean);
        if (TryComp(protean, out WGProteanWornComponent? worn))
            _worn.Leave((protean, worn));
        if (_harness.GetHarness(protean) is not { } harness)
            return false;

        _modSuit.ForceDeactivate((harness.Owner, harness.Comp2), true);
        _modSuit.RetractAll((harness.Owner, harness.Comp2));

        EntityUid? taken = null;
        if (!HasComp<WGProteanComponent>(host)
            && _inventory.TryGetSlotEntity(host, WGProteanHarnessSystem.BackSlot, out var back)
            && (HasComp<ModSuitComponent>(back) || !HasComp<StorageComponent>(back)))
            _inventory.TryUnequip(host, WGProteanHarnessSystem.BackSlot, out taken, silent: true, force: true);
        if (_worn.TryWear(protean, host))
            return true;

        if (taken is { } off)
            _inventory.TryEquip(host, off, WGProteanHarnessSystem.BackSlot, silent: true, force: true);
        return false;
    }

    private bool EndShape(EntityUid protean)
    {
        if (Shape(protean) is { } shape)
            return _forms.Gather(shape) != null;

        return HasComp<ChameleonDisguisedComponent>(protean) && _projector.TryReveal(protean);
    }

    /// <summary>Pulls a bonded Protean's staple, off its wearer's back if need be. It ends the purchase, as any pull does.</summary>
    private bool Unstaple(EntityUid protean)
    {
        if (CompOrNull<WGProteanBondedComponent>(protean)?.Harness is not { } uid || !TryComp(uid, out WGProteanBondedHarnessComponent? harness))
            return false;

        if (CompOrNull<ModSuitComponent>(uid)?.Wearer is { } wearer)
            _inventory.TryUnequip(wearer, WGProteanHarnessSystem.BackSlot, silent: true, force: true);
        return _bonded.TryFree((uid, harness), null);
    }

    /// <summary>
    /// Undoes a pulled staple: a fresh bonded harness with the plates, modules and contents of the freed Protean's own takes
    /// its place, its buyer gets the purchase back, and whoever was playing the Protean is ghosted.
    /// </summary>
    private EntityUid? Staple(EntityUid protean)
    {
        if (!HasComp<WGProteanFreedComponent>(protean))
            return null;

        EndShape(protean);
        if (TryComp(protean, out WGProteanWornComponent? worn))
            _worn.Leave((protean, worn));
        if (TryComp(protean, out WGProteanHostComponent? carrying) && TryComp(carrying.Protean, out WGProteanWornComponent? carried))
            _worn.Leave((carrying.Protean, carried));
        if (_harness.GetHarness(protean) is not { } own)
            return null;

        var seed = CompOrNull<WGProteanDormantComponent>(protean)?.Seed;
        var harness = SpawnAttachedTo(BondedHarness, _transform.GetMoverCoordinates(seed ?? protean));
        if (own.Comp2.Pattern is { } pattern)
            _bonded.TrySetPattern(harness, pattern);

        var suit = Comp<ModSuitComponent>(harness);
        foreach (var module in own.Comp2.ModulesContainer.ContainedEntities.ToArray())
        {
            if (!TryComp(module, out ModModuleComponent? comp) || !comp.Removable || MetaData(module).EntityPrototype?.ID is not { } id)
                continue;

            var copy = SpawnAtPosition(id, Transform(harness).Coordinates);
            if (!_modSuit.TryFitModule((harness, suit), copy))
                Del(copy);
        }

        if (TryComp(own.Owner, out StorageComponent? packed))
        {
            foreach (var item in packed.Container.ContainedEntities.ToArray())
            {
                if (_container.Remove(item, packed.Container, force: true) && !_storage.Insert(harness, item, out _, playSound: false, stackAutomatically: false))
                    _transform.DropNextTo(item, harness);
            }
        }

        if (_suits.OwnerOf(own.Owner) is { } owner)
            _suits.StapledBack(harness, owner);

        if (_mind.TryGetMind(protean, out var mindId, out var mind))
            _mind.TransferTo(mindId, null, ghostCheckOverride: true, createGhost: true, mind: mind);

        // Its own harness goes with it. The seed would grow back if it went first.
        Del(protean);
        if (seed is { } empty && !TerminatingOrDeleted(empty))
            Del(empty);
        return harness;
    }
}
