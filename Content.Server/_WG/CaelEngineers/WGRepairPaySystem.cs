using System.Linq;
using Content.Server._Mono.ShipRepair;
using Content.Server._WG.StationRoles;
using Content.Server._WG.TradeGoods.Components;
using Content.Server.Administration.Logs;
using Content.Server.Popups;
using Content.Shared._Mono.ShipRepair;
using Content.Shared._Mono.ShipRepair.Components;
using Content.Shared._WG.CaelEngineers;
using Content.Shared.Charges.Components;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.CaelEngineers;

/// <summary>
/// Pays a job with a <see cref="WGRepairPayPrototype"/> for the charges its repair device spends on public stations: each
/// part of a blueprint once a round, up to an hourly limit per player.
/// </summary>
public sealed partial class WGRepairPaySystem : EntitySystem
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private WGStationSalarySystem _salaries = default!;

    private static readonly TimeSpan Hour = TimeSpan.FromHours(1);

    /// <summary>Repair pay by player, not body, so a respawn or a new character doesn't start a fresh limit.</summary>
    private readonly Dictionary<NetUserId, List<(TimeSpan At, int Amount)>> _earned = new();

    public override void Initialize()
    {
        base.Initialize();

        // The repair system holds the repair tool's own subscription. Every device that spends charges has this component.
        SubscribeLocalEvent<LimitedChargesComponent, ShipRepairDoAfterEvent>(OnRepaired, after: new[] { typeof(ShipRepairSystem) });
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _earned.Clear());
    }

    private void OnRepaired(Entity<LimitedChargesComponent> ent, ref ShipRepairDoAfterEvent args)
    {
        // The repair system marks it handled once the part stands and the charges are gone.
        if (args.Cancelled || !args.Handled || args.TargetGrid is not { } grid || PayOn(args.User, grid) is not { } pay
            || PartAt(grid, args.TargetGridIndices, args.RepairId) is not { } part)
            return;

        var paid = Pay(args.User, grid, part, args.Cost);
        if (paid == null)
            return;

        var message = paid == 0 ? "wg-repair-pay-full" : paid < args.Cost * pay.PerCharge ? "wg-repair-pay-capped" : "wg-repair-pay-paid";
        _popup.PopupEntity(Loc.GetString(message, ("amount", paid.Value), ("cap", pay.HourlyCap)), ent, args.User);
    }

    /// <summary>What a body earns for repairs on a grid, or null if its job isn't paid for them or the grid isn't a public station.</summary>
    public WGRepairPayPrototype? PayOn(EntityUid user, EntityUid grid)
    {
        return _salaries.PaidJob(user) is { } job && _prototypes.TryIndex<WGRepairPayPrototype>(job, out var pay)
               && TryComp<WGTradeStationComponent>(grid, out var station) && pay.Stations.Contains(station.Id)
            ? pay
            : null;
    }

    /// <summary>
    /// Pays for one rebuilt part: null if it earns nothing or was paid for before, 0 if the player is at the hourly limit.
    /// A part that brought no money can still pay later.
    /// </summary>
    public int? Pay(EntityUid user, EntityUid grid, WGRepairPart part, int charges)
    {
        if (charges <= 0 || PayOn(user, grid) is not { } pay)
            return null;

        var done = EnsureComp<WGRepairPaidComponent>(grid);
        if (done.Parts.Contains(part))
            return null;

        var player = Comp<ActorComponent>(user).PlayerSession.UserId;
        if (!_earned.TryGetValue(player, out var earned))
            _earned[player] = earned = new();

        var now = _timing.CurTime;
        earned.RemoveAll(entry => now - entry.At >= Hour);
        var amount = Math.Min(charges * pay.PerCharge, pay.HourlyCap - earned.Sum(entry => entry.Amount));
        if (amount <= 0)
            return 0;

        if (!_salaries.TryPayBonus(user, amount))
            return null;

        earned.Add((now, amount));
        done.Parts.Add(part);
        var what = part.Prototype ?? "floor";
        _adminLog.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(user):player} was paid {amount} for rebuilding {what} on {ToPrettyString(grid)}");
        return amount;
    }

    /// <summary>The part of a grid's blueprint a repair rebuilt; null where the blueprint has nothing, such as a tile somebody added.</summary>
    private WGRepairPart? PartAt(EntityUid grid, Vector2i tile, int? repair)
    {
        if (!TryComp<ShipRepairDataComponent>(grid, out var data)
            || !data.Chunks.TryGetValue(SharedMapSystem.GetChunkIndices(tile, data.ChunkSize), out var chunk))
            return null;

        if (repair is { } id)
        {
            return chunk.Entities.TryGetValue(id, out var spec)
                ? new WGRepairPart(data.EntityPalette[spec.ProtoIndex].Id, (Vector2i) (spec.LocalPosition * 100f).Rounded(), (int) Math.Round(spec.Rotation.Reduced().Degrees))
                : null;
        }

        var at = SharedMapSystem.GetChunkRelative(tile, data.ChunkSize);
        return chunk.Tiles[at.X + at.Y * data.ChunkSize] == Tile.Empty.TypeId ? null : new WGRepairPart(null, tile * 100, 0);
    }
}