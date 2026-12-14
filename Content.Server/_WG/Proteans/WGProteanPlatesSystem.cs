using System.Linq;
using Content.Server._Mono.Persistence;
using Content.Shared._Shitmed.Humanoid.Events;
using Content.Shared._WG.Modsuits;
using Content.Shared._WG.Modsuits.Components;
using Content.Shared._WG.Modsuits.RadialSelector;
using Content.Shared._WG.Modsuits.Systems;
using Content.Shared._WG.Proteans;
using Content.Shared.Actions;
using Content.Shared.Administration.Logs;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.IdentityManagement;
using Content.Shared.Popups;
using Content.Shared.Storage;
using Content.Shared.Tag;
using Content.Shared.Verbs;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Server._WG.Proteans;

/// <summary>
/// Learning plates from platings and shifting between them. A civilian plate is also kept as a persistent flag on
/// the character, so it is known again next round.
/// </summary>
public sealed partial class WGProteanPlatesSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private ISharedAdminLogManager _adminLog = default!;
    [Dependency] private ModSuitSystem _modSuit = default!;
    [Dependency] private PersistentProfileSystem _persistence = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;
    [Dependency] private TagSystem _tags = default!;
    [Dependency] private WGNanomassSystem _nanomass = default!;
    [Dependency] private WGProteanFormsSystem _forms = default!;
    [Dependency] private WGProteanHarnessSystem _harness = default!;
    [Dependency] private WGProteanSoundSystem _sounds = default!;
    [Dependency] private WGProteanWheelSystem _wheels = default!;

    /// <summary>Prefix of the persistent flag that remembers a civilian plate.</summary>
    public const string FlagPrefix = "wg-protean-plate:";

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<WGProteanPatternsComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<WGProteanPatternsComponent, ProfileLoadFinishedEvent>(OnProfileLoaded);
        SubscribeLocalEvent<WGProteanPatternsComponent, WGProteanHarnessGrownEvent>(OnHarnessGrown);
        SubscribeLocalEvent<WGProteanPatternsComponent, GetVerbsEvent<InnateVerb>>(OnInnateVerbs);
        SubscribeLocalEvent<WGProteanPatternsComponent, WGProteanLearnDoAfterEvent>(OnLearned);
        SubscribeLocalEvent<WGProteanPatternsComponent, WGProteanShiftPlateActionEvent>(OnShiftAction);
        SubscribeLocalEvent<WGProteanPatternsComponent, WGProteanShiftDoAfterEvent>(OnShifted);
        SubscribeLocalEvent<WGProteanHarnessComponent, RadialSelectorSelectedMessage>(OnSelected);
    }

    private void OnStartup(Entity<WGProteanPatternsComponent> ent, ref ComponentStartup args)
    {
        _actions.AddAction(ent, ref ent.Comp.ShiftActionEntity, ent.Comp.ShiftAction);
    }

    private void OnProfileLoaded(Entity<WGProteanPatternsComponent> ent, ref ProfileLoadFinishedEvent args)
    {
        if (args.Profile is not { } profile)
            return;

        foreach (var flag in profile.Flags)
        {
            if (flag.StartsWith(FlagPrefix)
                && _proto.TryIndex<ModPatternPrototype>(flag[FlagPrefix.Length..], out var pattern)
                && pattern.Civilian)
                Learn(ent, pattern);
        }
    }

    /// <summary>A Protean learns every plating it spawns with, in its harness or in its hands.</summary>
    private void OnHarnessGrown(Entity<WGProteanPatternsComponent> ent, ref WGProteanHarnessGrownEvent args)
    {
        var carried = _hands.EnumerateHeld(ent.Owner).ToList();
        if (TryComp(args.Harness, out StorageComponent? storage))
            carried.AddRange(storage.Container.ContainedEntities);

        foreach (var item in carried)
        {
            TryLearn(ent, item);
        }
    }

    /// <summary>The pattern a plating teaches.</summary>
    public ModPatternPrototype? GetTaught(EntityUid plating)
    {
        return _proto.EnumeratePrototypes<ModPatternPrototype>()
            .FirstOrDefault(p => p.Plating is { } tag && _tags.HasTag(plating, tag));
    }

    private bool Learn(Entity<WGProteanPatternsComponent> ent, ModPatternPrototype pattern)
    {
        if (ent.Comp.Known.Contains(pattern.ID))
            return false;

        ent.Comp.Known.Add(pattern.ID);
        return true;
    }

    private void OnInnateVerbs(Entity<WGProteanPatternsComponent> ent, ref GetVerbsEvent<InnateVerb> args)
    {
        if (!args.CanInteract || !args.CanAccess || GetTaught(args.Target) is not { } pattern)
            return;

        var plating = args.Target;
        args.Verbs.Add(new InnateVerb
        {
            Text = Loc.GetString("wg-protean-learn-verb"),
            Icon = new SpriteSpecifier.Texture(new ResPath("/Textures/Interface/VerbIcons/plus.svg.192dpi.png")),
            Priority = 1,
            Act = () => StartLearning(ent, plating, pattern),
        });
    }

    private void StartLearning(Entity<WGProteanPatternsComponent> ent, EntityUid plating, ModPatternPrototype pattern)
    {
        if (ent.Comp.Known.Contains(pattern.ID))
        {
            _popup.PopupEntity(Loc.GetString("wg-protean-learn-known"), ent, ent);
            return;
        }

        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, ent, ent.Comp.LearnTime, new WGProteanLearnDoAfterEvent(), ent, target: plating)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
        });
    }

    private void OnLearned(Entity<WGProteanPatternsComponent> ent, ref WGProteanLearnDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Target is not { } plating)
            return;

        args.Handled = true;
        TryLearn(ent, plating);
    }

    /// <summary>Takes a plating apart and keeps its plate, past the round if it is a civilian one.</summary>
    public bool TryLearn(Entity<WGProteanPatternsComponent> ent, EntityUid plating)
    {
        if (TerminatingOrDeleted(plating) || GetTaught(plating) is not { } pattern || !Learn(ent, pattern))
            return false;

        if (pattern.Civilian)
            _persistence.AddFlag(ent, FlagPrefix + pattern.ID);

        _popup.PopupEntity(Loc.GetString("wg-protean-learn", ("plating", Identity.Entity(plating, EntityManager)), ("pattern", Loc.GetString(pattern.Name))), ent, ent);
        _adminLog.Add(LogType.WGProtean, LogImpact.Low, $"{ToPrettyString(ent.Owner):player} learned the {pattern.ID} plate from {ToPrettyString(plating):plating}");
        QueueDel(plating);
        return true;
    }

    private void OnShiftAction(Entity<WGProteanPatternsComponent> ent, ref WGProteanShiftPlateActionEvent args)
    {
        if (args.Handled || _harness.GetHarness(ent) is not { } harness)
            return;

        args.Handled = true;
        var entries = new List<RadialSelectorEntry>();
        foreach (var id in ent.Comp.Known)
        {
            // The menu shows an entry's id as its name, so the pattern's name stands in for it.
            if (_proto.TryIndex(id, out var pattern) && pattern.Parts.TryGetValue("outerClothing", out var chest))
                entries.Add(new RadialSelectorEntry { Prototype = pattern.Name, Icon = new SpriteSpecifier.EntityPrototype(chest) });
        }

        _ui.SetUiState(harness.Owner, RadialSelectorUiKey.Key, new RadialSelectorState(entries, true));
        _ui.OpenUi(harness.Owner, RadialSelectorUiKey.Key, ent);
    }

    private void OnSelected(Entity<WGProteanHarnessComponent> ent, ref RadialSelectorSelectedMessage args)
    {
        _ui.CloseUi(ent.Owner, RadialSelectorUiKey.Key, args.Actor);
        if (ent.Comp.Protean != args.Actor || !TryComp(args.Actor, out WGProteanPatternsComponent? patterns))
            return;

        // The harness's menu also lists the animals a Protean can become, and what its wheels hold.
        if (_wheels.TrySelect(args.Actor, args.SelectedItem) || _forms.TrySelectAnimal(args.Actor, args.SelectedItem))
            return;

        var name = args.SelectedItem;
        foreach (var id in patterns.Known)
        {
            if (!_proto.TryIndex(id, out var pattern) || pattern.Name != name)
                continue;

            StartShift((args.Actor, patterns), pattern);
            return;
        }
    }

    private void StartShift(Entity<WGProteanPatternsComponent> ent, ModPatternPrototype pattern)
    {
        if (ShiftRefusal(ent, pattern) is { } refusal)
        {
            _popup.PopupEntity(Loc.GetString(refusal), ent, ent);
            return;
        }

        var time = ent.Comp.ShiftTime * _nanomass.ShiftSpeed(ent);
        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, ent, time, new WGProteanShiftDoAfterEvent(pattern.ID), ent)
        {
            BreakOnDamage = true,
        });
    }

    /// <summary>Why the plates can't change right now, or null when they can.</summary>
    private LocId? ShiftRefusal(Entity<WGProteanPatternsComponent> ent, ModPatternPrototype pattern)
    {
        if (_harness.GetHarness(ent) is not { } harness
            || _modSuit.CanReplate((harness.Owner, harness.Comp2), pattern.ID) != ModReplateRefusal.None)
            return "wg-protean-shift-busy";

        return _nanomass.GetMass(ent) < pattern.ShiftCost ? "wg-protean-not-enough" : null;
    }

    private void OnShifted(Entity<WGProteanPatternsComponent> ent, ref WGProteanShiftDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        args.Handled = true;
        TryShift(ent, args.Pattern);
    }

    /// <summary>Regrows the Protean's plates as another one it knows, for its cost in mass.</summary>
    public bool TryShift(Entity<WGProteanPatternsComponent> ent, ProtoId<ModPatternPrototype> id)
    {
        if (!ent.Comp.Known.Contains(id) || !_proto.TryIndex(id, out var pattern))
            return false;

        if (ShiftRefusal(ent, pattern) is { } refusal)
        {
            _popup.PopupEntity(Loc.GetString(refusal), ent, ent);
            return false;
        }

        var harness = _harness.GetHarness(ent)!.Value;
        var old = harness.Comp2.Pattern?.Id ?? "none";
        var dropped = new List<EntityUid>();
        if (!_modSuit.TryReplate((harness.Owner, harness.Comp2), id, out _, dropped))
            return false;

        _nanomass.SpendMass(ent.Owner, pattern.ShiftCost);
        _adminLog.Add(LogType.WGProtean, LogImpact.Low, $"{ToPrettyString(ent.Owner):player} shifted their plates from {old} to {pattern.ID}");
        var done = Loc.GetString("wg-protean-shift-done", ("name", Identity.Entity(ent, EntityManager)), ("pattern", Loc.GetString(pattern.Name)));
        _popup.PopupEntity(done, ent, Filter.PvsExcept(ent), true);
        _sounds.Play(ent, WGProteanSound.Plates);

        // One popup for the Protean: two at once on the same entity draw over each other.
        foreach (var module in dropped)
        {
            done += "\n" + Loc.GetString("wg-protean-module-overflow", ("module", module));
        }

        _popup.PopupEntity(done, ent, ent);
        return true;
    }
}
