using Content.Server._WG.Lattice;
using Content.Server._WG.Psionics.Perception;
using Content.Server.Power.EntitySystems;
using Content.Shared._WG.Lattice;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Lantern;
using Content.Shared.Damage;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Research.Components;
using Content.Shared.Research.Systems;
using Content.Shared.Stacks;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Physics.Components;
using Robust.Shared.Timing;

namespace Content.Server._WG.Psionics.Lantern;

/// <summary>
/// The Lantern anchor: a Lattice well the ASF builds and only Espers can hold. Three Espers Still on its seals wake it;
/// each more widens it. A fault in research, supply or engineering drops it until fixed. It draws no power, and it holds
/// through the Unstringing like a mobile relay.
/// </summary>
public sealed partial class WGLanternAnchorSystem : EntitySystem
{
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedPointLightSystem _light = default!;
    [Dependency] private SharedStackSystem _stacks = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private SharedResearchSystem _research = default!;
    [Dependency] private WGFieldSignatureSystem _signature = default!;
    [Dependency] private WGLatticeSystem _lattice = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;

    private const string ExoticStack = "WGExoticMatter";
    private const float Interval = 0.5f;

    /// <summary>The crystal's light, and its warning colour when it fractures.</summary>
    private static readonly Color Light = Color.FromHex("#C8FAFF");
    private static readonly Color Fracture = Color.FromHex("#F28156");

    private readonly HashSet<Entity<WGPsionComponent>> _near = new();
    private readonly Dictionary<EntityUid, EntityUid> _occupied = new();
    private float _accumulator;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGLanternAnchorComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGLanternAnchorComponent, AnchorStateChangedEvent>(OnAnchorChanged);
        SubscribeLocalEvent<WGLanternAnchorComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGLanternAnchorComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<WGLanternAnchorComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<WGLanternSealComponent, ExaminedEvent>(OnSealExamined);
    }

    private void OnMapInit(Entity<WGLanternAnchorComponent> ent, ref MapInitEvent args)
    {
        Project(ent);
        if (ent.Comp.Attuned)
            Show(ent, WGLanternMode.Asleep);
    }

    private void OnAnchorChanged(Entity<WGLanternAnchorComponent> ent, ref AnchorStateChangedEvent args)
    {
        if (args.Anchored)
            Project(ent);
        else
            ClearSeals(ent);
    }

    private void OnShutdown(Entity<WGLanternAnchorComponent> ent, ref ComponentShutdown args)
    {
        ClearSeals(ent);
    }

    /// <summary>Lays out the six seals round an anchored anchor, if they aren't there yet.</summary>
    public void Project(Entity<WGLanternAnchorComponent> ent)
    {
        var xform = Transform(ent);
        if (ent.Comp.Seals.Count > 0 || !xform.Anchored || xform.GridUid is not { } grid)
            return;

        var centre = _transform.WithEntityId(xform.Coordinates, grid).Position;
        for (var i = 0; i < ent.Comp.SealOffsets.Count; i++)
        {
            var seal = SpawnAttachedTo(ent.Comp.SealPrototype, new EntityCoordinates(grid, centre + ent.Comp.SealOffsets[i]));
            var comp = EnsureComp<WGLanternSealComponent>(seal);
            comp.Anchor = ent;
            comp.Index = i;
            _appearance.SetData(seal, WGLanternVisuals.Built, ent.Comp.Attuned);
            ent.Comp.Seals.Add(seal);
        }
    }

    private void ClearSeals(Entity<WGLanternAnchorComponent> ent)
    {
        foreach (var seal in ent.Comp.Seals)
        {
            if (!TerminatingOrDeleted(seal))
                QueueDel(seal);
        }

        ent.Comp.Seals.Clear();
    }

    private void OnInteractUsing(Entity<WGLanternAnchorComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !ent.Comp.Attuned || !TryComp<StackComponent>(args.Used, out var stack) ||
            stack.StackTypeId != ExoticStack)
            return;

        args.Handled = true;
        var room = (int) ((ent.Comp.MaxShards * ent.Comp.FuelPerShard - ent.Comp.Fuel) / ent.Comp.FuelPerShard);
        var loaded = Math.Min(room, stack.Count);
        if (loaded <= 0)
        {
            _popup.PopupEntity(Loc.GetString("wg-lantern-full"), ent, args.User);
            return;
        }

        _stacks.Use(args.Used, loaded, stack);
        ent.Comp.Fuel += loaded * ent.Comp.FuelPerShard;
        _popup.PopupEntity(Loc.GetString("wg-lantern-loaded", ("count", loaded)), ent, args.User);
    }

    private void OnExamined(Entity<WGLanternAnchorComponent> ent, ref ExaminedEvent args)
    {
        if (!ent.Comp.Attuned)
        {
            args.PushMarkup(Loc.GetString("wg-lantern-unfinished"));
            return;
        }

        var comp = ent.Comp;
        args.PushMarkup(Loc.GetString("wg-lantern-held", ("held", comp.Held), ("wake", comp.Wake)));
        if (comp.Holding)
            args.PushMarkup(Loc.GetString("wg-lantern-holding", ("ward", (int) Ward(comp))));
        if ((comp.Faults & WGLanternFault.Research) != 0)
            args.PushMarkup(Loc.GetString("wg-lantern-fault-research"));
        if ((comp.Faults & WGLanternFault.Supply) != 0)
            args.PushMarkup(Loc.GetString("wg-lantern-fault-supply"));
        if ((comp.Faults & WGLanternFault.Engineering) != 0)
            args.PushMarkup(Loc.GetString("wg-lantern-fault-engineering"));

        var minutes = (int) MathF.Ceiling(comp.Fuel / 60f);
        if (minutes > 0)
            args.PushMarkup(Loc.GetString("wg-lantern-fuel", ("minutes", minutes)));
    }

    private void OnSealExamined(Entity<WGLanternSealComponent> ent, ref ExaminedEvent args)
    {
        var built = ent.Comp.Anchor is { } anchor && CompOrNull<WGLanternAnchorComponent>(anchor)?.Attuned == true;
        args.PushMarkup(Loc.GetString(built ? "wg-lantern-seal-built" : "wg-lantern-seal-mark"));
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        _accumulator += frameTime;
        if (_accumulator < Interval)
            return;

        var seconds = _accumulator;
        _accumulator = 0f;
        var now = _timing.CurTime;
        var enabled = _cfg.GetCVar(WGPsionicsCVars.Enabled);

        var query = EntityQueryEnumerator<WGLanternAnchorComponent, WGLatticeAnchorComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var lantern, out var well, out var xform))
        {
            if (!lantern.Attuned)
                continue;

            Tick((uid, lantern), well, xform, enabled, now, seconds);
        }
    }

    private void Tick(Entity<WGLanternAnchorComponent> ent, WGLatticeAnchorComponent well, TransformComponent xform,
        bool enabled, TimeSpan now, float seconds)
    {
        var comp = ent.Comp;
        // Resolve the occupied seals first. A change of station must cancel the old grace in either direction.
        _occupied.Clear();
        if (enabled)
        {
            foreach (var id in comp.Seals)
            {
                if (!TryComp<WGLanternSealComponent>(id, out var cell) ||
                    Holder(id, comp.SealRange, cell.Holder) is not { } psion)
                    continue;

                _occupied.Add(psion.Owner, id);
                cell.Holder = psion.Owner;
                cell.HeldUntil = now + TimeSpan.FromSeconds(comp.Grace);
                cell.Colour = psion.Comp.Colour;
            }
        }

        var held = 0;
        for (var i = 0; i < comp.Seals.Count; i++)
        {
            var sealUid = comp.Seals[i];
            if (!TryComp<WGLanternSealComponent>(sealUid, out var seal))
                continue;

            if (seal.Holder is { } previous &&
                (_occupied.TryGetValue(previous, out var current) ? current != sealUid : seal.HeldUntil <= now))
            {
                seal.Holder = null;
                seal.HeldUntil = default;
            }

            var on = seal.Holder != null;
            if (on)
                held++;

            var channel = (WGLanternChannel) Math.Min(i, (int) WGLanternChannel.Six);
            if (on)
            {
                _appearance.SetData(sealUid, WGLanternVisuals.Colour, seal.Colour);
                _appearance.SetData(ent, channel, seal.Colour);
            }
            else
            {
                _appearance.RemoveData(sealUid, WGLanternVisuals.Colour);
                _appearance.RemoveData(ent, channel);
            }
        }

        comp.Held = held;
        comp.Faults = Faults(ent, xform);
        var holding = held >= comp.Wake && comp.Faults == WGLanternFault.None;
        // After the Unstringing the crystal burns faster, as a relay's power draw climbs.
        if (holding)
            comp.Fuel = MathF.Max(0f, comp.Fuel - seconds * _lattice.HavenLoadFactor(xform.MapUid));

        var was = comp.Holding;
        comp.Holding = holding;
        well.Active = holding;
        well.Strength = Pick(comp.Strengths, held - comp.Wake);
        well.Ward = Ward(comp);
        _signature.SetSource(ent, holding ? comp.HoldingWatts : held * comp.SealWatts);

        if (holding != was)
        {
            _popup.PopupCoordinates(Loc.GetString(holding ? "wg-lantern-wakes" : "wg-lantern-falters"),
                xform.Coordinates, holding ? PopupType.Medium : PopupType.MediumCaution);
        }

        var faulted = comp.Faults != WGLanternFault.None && held > 0;
        var mode = faulted ? WGLanternMode.Failure : Mode(held, comp.Wake);
        if (mode != comp.Shown)
            Show(ent, mode);

        foreach (var seal in comp.Seals)
        {
            _appearance.SetData(seal, WGLanternVisuals.Warning, faulted);
        }
    }

    /// <summary>Sets what the anchor shows, and its light: none asleep, brighter with each seal held, ember when it fractures.</summary>
    private void Show(Entity<WGLanternAnchorComponent> ent, WGLanternMode mode)
    {
        ent.Comp.Shown = mode;
        _appearance.SetData(ent, WGLanternVisuals.Mode, mode);
        _light.SetEnabled(ent, mode != WGLanternMode.Asleep);
        _light.SetColor(ent, mode == WGLanternMode.Failure ? Fracture : Light);
        _light.SetRadius(ent, mode switch
        {
            WGLanternMode.Listening => 2f,
            WGLanternMode.Awake => 3.5f,
            WGLanternMode.Spin => 4.5f,
            WGLanternMode.Still => 6f,
            _ => 2.5f,
        });
    }

    /// <summary>A living Esper standing Still on the seal, if there is one.</summary>
    private Entity<WGPsionComponent>? Holder(EntityUid seal, float range, EntityUid? previous)
    {
        _near.Clear();
        var xform = Transform(seal);
        _lookup.GetEntitiesInRange(xform.Coordinates, range, _near);
        Entity<WGPsionComponent>? relief = null;
        foreach (var psion in _near)
        {
            if (!psion.Comp.Still || _occupied.ContainsKey(psion.Owner) ||
                Transform(psion).GridUid != xform.GridUid || !_mobState.IsAlive(psion))
                continue;

            if (psion.Owner == previous)
                return psion;
            relief ??= psion;
        }

        return relief;
    }

    /// <summary>What stops it holding: a lost research link, an empty crystal, or a damaged, loose or moving frame.</summary>
    private WGLanternFault Faults(Entity<WGLanternAnchorComponent> ent, TransformComponent xform)
    {
        var faults = WGLanternFault.None;
        if (ent.Comp.NeedsResearch && !Researched(ent.Comp, xform.GridUid))
            faults |= WGLanternFault.Research;
        if (ent.Comp.Fuel <= 0f)
            faults |= WGLanternFault.Supply;

        var damaged = TryComp<DamageableComponent>(ent, out var damage) && damage.TotalDamage.Float() >= ent.Comp.FaultDamage;
        var moving = xform.GridUid is { } grid && TryComp<PhysicsComponent>(grid, out var body) &&
                     body.LinearVelocity.Length() > ent.Comp.MaxSpeed;
        if (damaged || moving || !xform.Anchored)
            faults |= WGLanternFault.Engineering;

        return faults;
    }

    private bool Researched(WGLanternAnchorComponent comp, EntityUid? grid)
    {
        if (grid == null)
            return false;

        var servers = EntityQueryEnumerator<ResearchServerComponent, TechnologyDatabaseComponent, TransformComponent>();
        while (servers.MoveNext(out var server, out _, out var db, out var xform))
        {
            if (xform.GridUid == grid && _research.IsTechnologyUnlocked(server, comp.Technology, db) && _power.IsPowered(server))
                return true;
        }

        return false;
    }

    public static WGLanternMode Mode(int held, int wake)
    {
        if (held <= 0)
            return WGLanternMode.Asleep;
        if (held < wake)
            return WGLanternMode.Listening;
        if (held == wake)
            return WGLanternMode.Awake;
        return held >= 6 ? WGLanternMode.Still : WGLanternMode.Spin;
    }

    private static float Ward(WGLanternAnchorComponent comp)
    {
        return comp.Holding ? Pick(comp.Wards, comp.Held - comp.Wake) : 0f;
    }

    private static float Pick(List<float> values, int index)
    {
        if (values.Count == 0)
            return 0f;

        return values[Math.Clamp(index, 0, values.Count - 1)];
    }
}
