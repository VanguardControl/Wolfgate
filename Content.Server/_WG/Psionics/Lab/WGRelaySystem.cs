using Content.Server._WG.Psionics.Progression;
using System.Numerics;
using Content.Server.Chat.Managers;
using Robust.Shared.Player;
using Content.Server._WG.Noise;
using Content.Server._WG.Psionics.Perception;
using Content.Server.Power.EntitySystems;
using Content.Shared._WG.Psionics.Lab;
using Content.Shared.Examine;
using Content.Shared.Clothing;
using Content.Shared.Clothing.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.Psionics.Lab;

/// <summary>The participant owns the sample and can withdraw by leaving the response pad.</summary>
[RegisterComponent]
public sealed partial class WGRelayFloorComponent : Component
{
    public int State;
    public int Baseline;
    public EntityUid? Volunteer;
    public EntityUid? Operator;
    public TimeSpan Start;
    public string? Result;
}

/// <summary>The smoked visor that folds the lining of its parent mantle away.</summary>
[RegisterComponent]
public sealed partial class WGRelayHoodComponent : Component;

/// <summary>Marks the mantle whose lining follows the hood.</summary>
[RegisterComponent]
public sealed partial class WGRelayMantleComponent : Component;

/// <summary>Portable form of the paired test mat.</summary>
[RegisterComponent]
public sealed partial class WGRelayRollComponent : Component;

/// <summary>Reads a local trace without identifying a person.</summary>
[RegisterComponent]
public sealed partial class WGRelayMeterComponent : Component
{
    public TimeSpan ClearAt;
}

/// <summary>A lab winding that can carry one short-lived magnetic fault.</summary>
[RegisterComponent]
public sealed partial class WGRelayNodeComponent : Component
{
    public TimeSpan? Started;
    public EntityUid? Operator;
}

/// <summary>Voluntary paired readings and the cooperative magnetic winding exercise.</summary>
public sealed partial class WGRelaySystem : EntitySystem
{
    [Dependency] private WGCoherencySystem _coherency = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private ExamineSystemShared _examine = default!;
    [Dependency] private IGameTiming _time = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private ClothingSystem _clothing = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private WGNoiseSystem _noise = default!;
    [Dependency] private WGEsperLabControlSystem _control = default!;
    [Dependency] private WGEsperLabSystem _lab = default!;
    [Dependency] private PowerReceiverSystem _power = default!;

    private readonly Queue<(EntityCoordinates At, TimeSpan Until)> _traces = new();
    private float _accumulator;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGRelayRollComponent, UseInHandEvent>(OnUnroll);
        SubscribeLocalEvent<WGRelayFloorComponent, InteractHandEvent>(OnTap);
        SubscribeLocalEvent<WGRelayFloorComponent, GetVerbsEvent<AlternativeVerb>>(OnPack);
        SubscribeLocalEvent<WGRelayFloorComponent, ExaminedEvent>(OnExamine);
        SubscribeLocalEvent<WGRelayMeterComponent, UseInHandEvent>(OnSweep);
        SubscribeLocalEvent<WGRelayMeterComponent, GetVerbsEvent<AlternativeVerb>>(OnHunt);
        SubscribeLocalEvent<WGPsionicPowerUsedEvent>(OnPower);
        SubscribeLocalEvent<WGRelayHoodComponent, ClothingGotEquippedEvent>(OnRaised);
        SubscribeLocalEvent<WGRelayHoodComponent, ClothingGotUnequippedEvent>(OnLowered);
        SubscribeLocalEvent<WGRelayMantleComponent, ClothingGotUnequippedEvent>(OnRemoved);
    }

    private void OnRaised(Entity<WGRelayHoodComponent> ent, ref ClothingGotEquippedEvent args)
        => Lining(args.Wearer, true);

    private void OnLowered(Entity<WGRelayHoodComponent> ent, ref ClothingGotUnequippedEvent args)
        => Lining(args.Wearer, false);

    private void OnRemoved(Entity<WGRelayMantleComponent> ent, ref ClothingGotUnequippedEvent args)
        => _clothing.SetEquippedPrefix(ent.Owner, null);

    private void Lining(EntityUid wearer, bool sealedUp)
    {
        if (_inventory.TryGetSlotEntity(wearer, "neck", out var item) && HasComp<WGRelayMantleComponent>(item))
            _clothing.SetEquippedPrefix(item.Value, sealedUp ? "sealed" : null);
    }

    private void OnUnroll(Entity<WGRelayRollComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = true;
        if (Deploy(args.User) == null)
        {
            Tell(args.User, Loc.GetString("wg-relay-space"));
            return;
        }
        QueueDel(ent.Owner);
    }

    /// <summary>Lay the mat flat on a three by two rectangle of unobstructed deck.</summary>
    public EntityUid? Deploy(EntityUid user)
    {
        if (Transform(user).GridUid is not { } grid || !TryComp<MapGridComponent>(grid, out var map))
            return null;

        var origin = _map.TileIndicesFor(grid, map, _transform.GetMapCoordinates(user));
        var mats = EntityQueryEnumerator<WGRelayFloorComponent, TransformComponent>();
        while (mats.MoveNext(out _, out _, out var other))
        {
            if (other.GridUid != grid)
                continue;
            var diff = _map.TileIndicesFor(grid, map, other.Coordinates) - origin;
            if (Math.Abs(diff.X) < 3 && Math.Abs(diff.Y) < 2)
                return null;
        }
        for (var i = -1; i <= 1; i++)
        for (var j = 0; j <= 1; j++)
        {
            var cell = origin + new Vector2i(i, j);
            if (!_map.TryGetTileRef(grid, map, cell, out var tile) || tile.Tile.IsEmpty)
                return null;
            var it = _map.GetAnchoredEntities(grid, map, cell);
            while (it.MoveNext(out var id))
            {
                if (id is { } obj && TryComp<PhysicsComponent>(obj, out var body) && body.CanCollide)
                    return null;
            }
        }
        return SpawnAtPosition("WGEsperTestFloor", _map.GridTileToLocal(grid, map, origin));
    }

    private void OnPack(Entity<WGRelayFloorComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || ent.Comp.Volunteer != null)
            return;

        var user = args.User;
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("wg-relay-pack"),
            Act = () =>
            {
                if (TerminatingOrDeleted(ent.Owner) || ent.Comp.Volunteer != null || !Nearby(user, ent.Owner, 2f))
                    return;
                SpawnAtPosition("WGEsperTestMat", Transform(ent).Coordinates);
                Del(ent.Owner);
            }
        });
    }

    private void OnTap(Entity<WGRelayFloorComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = true;
        Tap(ent, args.User);
    }

    private void Set(Entity<WGRelayFloorComponent> ent, int state)
    {
        ent.Comp.State = state;
        _appearance.SetData(ent, WGEsperLabVisuals.Level, state);
    }

    private void OnExamine(Entity<WGRelayFloorComponent> ent, ref ExaminedEvent args)
    {
        args.PushText(ent.Comp.Result ?? Loc.GetString(ent.Comp.State switch
        {
            1 => "wg-relay-waiting",
            2 => "wg-relay-recording",
            _ => "wg-relay-idle",
        }));
    }

    private bool OnPad(EntityUid mat, EntityUid user)
    {
        if (TerminatingOrDeleted(user) || Transform(mat).GridUid is not { } grid ||
            Transform(user).GridUid != grid || Transform(user).ParentUid != grid)
            return false;
        var pos = _transform.ToCoordinates(mat, _transform.GetMapCoordinates(user)).Position;
        return pos.X is > 0.10f and < 1.54f && pos.Y is > -0.49f and < 1.49f;
    }

    private int Band(EntityUid id) => _lab.Band(_noise.LoudnessAt(_transform.GetMapCoordinates(id)));

    /// <summary>First tap measures ambient noise. The response pad accepts an ordinary tap or a successful cast.</summary>
    public void Tap(Entity<WGRelayFloorComponent> ent, EntityUid user)
    {
        if (!Nearby(user, ent, 2.25f) || !_examine.InRangeUnOccluded(user, ent.Owner, 2.25f))
            return;
        var mat = ent.Comp;
        if (mat.State != 1 && mat.State != 2)
        {
            var people = EntityQueryEnumerator<MobStateComponent>();
            while (people.MoveNext(out var mob, out _))
            {
                if (!OnPad(ent, mob))
                    continue;
                Tell(user, Loc.GetString("wg-relay-busy"));
                return;
            }

            mat.Result = null;
            mat.Baseline = Band(ent);
            mat.Operator = user;
            Set(ent, 1);
            Tell(user, Loc.GetString("wg-relay-armed"));
            return;
        }

        if (mat.State == 1 && OnPad(ent, user))
        {
            mat.Volunteer = user;
            mat.Start = _time.CurTime;
            Set(ent, 2);
            Tell(user, Loc.GetString("wg-relay-join"));
            return;
        }

        if (mat.Volunteer == user && OnPad(ent, user))
            Finish(ent, user, null);
        else
            Tell(user, Loc.GetString(mat.State == 1 ? "wg-relay-waiting" : "wg-relay-recording"));
    }

    private void Finish(Entity<WGRelayFloorComponent> ent, EntityUid user, int? cost)
    {
        var mat = ent.Comp;
        var seconds = Math.Round((_time.CurTime - mat.Start).TotalSeconds, 1);
        mat.Result = cost is { } spent
            ? Loc.GetString("wg-relay-positive", ("time", seconds), ("cost", spent),
                ("before", mat.Baseline), ("after", Band(ent)))
            : Loc.GetString("wg-relay-control", ("time", seconds));
        mat.Volunteer = null;
        Set(ent, 0);
        // A successful power already has its own on-screen feedback.
        if (cost == null)
            Tell(user, mat.Result);
        else
            Reading(user, mat.Result);
        if (mat.Operator is { } other && other != user && Nearby(other, ent, 4f))
        {
            Reading(other, mat.Result);
            _coherency.Care(other, user);
        }

        mat.Operator = null;
    }

    private void OnPower(ref WGPsionicPowerUsedEvent args)
    {
        if (args.Cost > 0)
        {
            if (_traces.Count >= 32)
                _traces.Dequeue();
            // A discharge stays on the deck, even if its caster was riding a moving container.
            var at = _transform.ToCoordinates(_transform.GetMapCoordinates(args.Psion));
            _traces.Enqueue((at, _time.CurTime + TimeSpan.FromSeconds(8)));
        }

        var mats = EntityQueryEnumerator<WGRelayFloorComponent>();
        while (mats.MoveNext(out var uid, out var mat))
        {
            if (mat.Volunteer == args.Psion && OnPad(uid, args.Psion))
                Finish((uid, mat), args.Psion, args.Cost);
        }

        if (args.Power.ID != "WGPsionicResonance" || args.Target is not { } target ||
            !TryComp<WGRelayNodeComponent>(target, out var fault))
            return;
        if (fault.Started is not { } started || !Live(target))
        {
            Reading(args.Psion, Loc.GetString("wg-relay-wrong"));
            return;
        }
        var reply = Loc.GetString("wg-relay-solved", ("seconds", Math.Round((_time.CurTime - started).TotalSeconds, 1)));
        Reading(args.Psion, reply);
        if (fault.Operator is { } handler && handler != args.Psion && Nearby(handler, target, 12f))
        {
            Tell(handler, reply);
            _coherency.Care(handler, args.Psion);
        }

        Clear((target, fault));
    }

    private bool Nearby(EntityUid a, EntityUid b, float range)
    {
        if (TerminatingOrDeleted(a) || TerminatingOrDeleted(b) || Transform(a).GridUid != Transform(b).GridUid)
            return false;
        return _transform.GetMapCoordinates(a).InRange(_transform.GetMapCoordinates(b), range);
    }

    private void Reading(EntityUid user, string text)
    {
        if (TryComp<ActorComponent>(user, out var actor))
            _chat.DispatchServerMessage(actor.PlayerSession, text);
    }

    private void Tell(EntityUid user, string text) => _popup.PopupEntity(text, user, user);

    private void OnHunt(Entity<WGRelayMeterComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract)
            return;
        var user = args.User;
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("wg-relay-hunt"),
            Act = () =>
            {
                if (Nearby(user, ent, 2f) && _examine.InRangeUnOccluded(user, ent.Owner, 2f))
                    Tell(user, Loc.GetString(StartHunt(user) == null ? "wg-relay-none" : "wg-relay-running"));
            }
        });
    }

    private bool Live(EntityUid id) => Transform(id).Anchored && _power.IsPowered(id);

    /// <summary>A second invitation keeps the existing fault and its original timer.</summary>
    public EntityUid? StartHunt(EntityUid user)
    {
        var options = new List<EntityUid>();
        var nodes = EntityQueryEnumerator<WGRelayNodeComponent>();
        while (nodes.MoveNext(out var id, out var node))
        {
            if (!Live(id) || !Nearby(user, id, 12f))
                continue;
            if (node.Started != null)
                return id;
            options.Add(id);
        }
        if (options.Count == 0)
            return null;

        var chosen = _random.Pick(options);
        var winding = Comp<WGRelayNodeComponent>(chosen);
        winding.Started = _time.CurTime;
        winding.Operator = user;
        Comp<WGMagneticSignatureComponent>(chosen).Radius = 6f;
        _control.RecordHunt(chosen, true);
        return chosen;
    }

    private void Clear(Entity<WGRelayNodeComponent> ent)
    {
        _control.RecordHunt(ent.Owner, false);
        ent.Comp.Started = null;
        ent.Comp.Operator = null;
        Comp<WGMagneticSignatureComponent>(ent).Radius = 0;
    }

    private void OnSweep(Entity<WGRelayMeterComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = true;
        var closest = float.PositiveInfinity;
        var at = _transform.GetMapCoordinates(args.User);
        var nodes = EntityQueryEnumerator<WGRelayNodeComponent>();
        while (nodes.MoveNext(out var id, out var node))
        {
            if (node.Started != null && Live(id) && Nearby(args.User, id, 12f))
                closest = Math.Min(closest, Vector2.Distance(at.Position, _transform.GetMapCoordinates(id).Position));
        }
        var fault = float.IsFinite(closest);
        if (!fault)
        {
            foreach (var (where, until) in _traces)
            {
                if (until <= _time.CurTime || !Exists(where.EntityId) ||
                    (Transform(args.User).GridUid ?? Transform(args.User).MapUid) != where.EntityId)
                    continue;
                var source = _transform.ToMapCoordinates(where);
                if (source.InRange(at, 6f))
                    closest = Math.Min(closest, Vector2.Distance(at.Position, source.Position));
            }
        }
        var found = float.IsFinite(closest);
        var text = !found ? Loc.GetString("wg-relay-clean") :
            Loc.GetString(fault ? "wg-relay-meter" : "wg-relay-trace", ("range", Math.Max(1, (int) Math.Ceiling(closest))));
        Tell(args.User, text);
        _appearance.SetData(ent, WGEsperLabVisuals.Level, fault ? 1 : found ? 2 : 0);
        ent.Comp.ClearAt = _time.CurTime + TimeSpan.FromSeconds(4);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        _accumulator += frameTime;
        if (_accumulator < 0.2f)
            return;
        _accumulator = 0;
        var now = _time.CurTime;
        while (_traces.TryPeek(out var trace) && trace.Until <= now)
            _traces.Dequeue();

        var mats = EntityQueryEnumerator<WGRelayFloorComponent>();
        while (mats.MoveNext(out var id, out var mat))
        {
            if (mat.Volunteer is not { } user || OnPad(id, user) && now - mat.Start < TimeSpan.FromSeconds(60))
                continue;
            mat.Volunteer = null;
            mat.Result = null;
            mat.Operator = null;
            Set((id, mat), 3);
            if (Exists(user))
                Tell(user, Loc.GetString("wg-relay-withdraw"));
        }

        var nodes = EntityQueryEnumerator<WGRelayNodeComponent>();
        while (nodes.MoveNext(out var uid, out var node))
        {
            if (node.Started is not { } start || Live(uid) && now - start < TimeSpan.FromSeconds(90))
                continue;
            if (node.Operator is { } handler && Nearby(handler, uid, 12f))
                Tell(handler, Loc.GetString("wg-relay-expire"));
            Clear((uid, node));
        }

        var meters = EntityQueryEnumerator<WGRelayMeterComponent>();
        while (meters.MoveNext(out var uid, out var meter))
        {
            if (meter.ClearAt == TimeSpan.Zero || meter.ClearAt > now)
                continue;
            meter.ClearAt = TimeSpan.Zero;
            _appearance.SetData(uid, WGEsperLabVisuals.Level, 0);
        }
    }
}
