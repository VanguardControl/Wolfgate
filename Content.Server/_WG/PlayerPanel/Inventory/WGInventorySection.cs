using Content.Shared._WG.PlayerPanel;
using Content.Shared._WG.PlayerPanel.Inventory;
using Content.Shared.Administration;
using Content.Shared.Database;

namespace Content.Server._WG.PlayerPanel.Inventory;

/// <summary>
/// The Inventory tab: what the character wears, holds and carries, and everything staff can do with it. The work is done
/// by <see cref="WGCarriedSystem"/>.
/// </summary>
public sealed partial class WGInventorySection : WGPlayerPanelSection
{
    [Dependency] private WGCarriedSystem _carried = default!;

    public override string Id => WGCarriedIds.Section;
    public override LocId Name => "wg-player-panel-section-inventory";
    public override string Icon => "shirt";
    public override AdminFlags Flags => AdminFlags.Admin;
    public override int Order => 200;

    // Each has the flag its tool in the right-click menu or the console has: things are made with Spawn, and deleted with
    // Spawn or Debug. Outfits need Admin, as the setoutfit command does.
    public override IReadOnlyList<WGPlayerPanelAction> Actions { get; } = new WGPlayerPanelAction[]
    {
        new(WGCarriedIds.Move, "wg-player-panel-inventory-move", AdminFlags.Admin),
        new(WGCarriedIds.ForceOff, "wg-player-panel-inventory-force", AdminFlags.Admin) { Warning = "wg-player-panel-inventory-force-warning" },
        new(WGCarriedIds.Take, "wg-player-panel-inventory-take", AdminFlags.Admin),
        new(WGCarriedIds.Give, "wg-player-panel-inventory-give", AdminFlags.Spawn),
        new(WGCarriedIds.Delete, "wg-player-panel-inventory-delete", AdminFlags.Spawn) { Or = AdminFlags.Debug, Warning = "wg-player-panel-inventory-delete-warning" },
        new(WGCarriedIds.Strip, "wg-player-panel-inventory-strip", AdminFlags.Admin),
        new(WGCarriedIds.Dress, "wg-player-panel-inventory-dress", AdminFlags.Admin),
        new(WGCarriedIds.SaveOutfit, "wg-player-panel-inventory-save", AdminFlags.Admin) { Impact = LogImpact.Low },
        new(WGCarriedIds.WearOutfit, "wg-player-panel-inventory-wear", AdminFlags.Admin),
        new(WGCarriedIds.Charge, "wg-player-panel-inventory-charge", AdminFlags.Admin),
    };

    /// <summary>Animals and other bodies without slots or hands have no such tab.</summary>
    public override bool Applies(WGPlayerPanelSubject subject)
    {
        return subject.Body is not { } body || _carried.Carries(body);
    }

    public override WGPlayerPanelData GetData(WGPlayerPanelRequest request, object? loaded)
    {
        return _carried.Read(request.Subject.User, request.Body, request.Look as WGCarriedLook);
    }

    public override WGPlayerPanelResult Run(WGPlayerPanelRequest request, string action, WGPlayerPanelArgs? args)
    {
        var body = request.Body;
        var user = request.Subject.User;
        return (action, args) switch
        {
            (WGCarriedIds.Move, WGCarriedMoveArgs { To: { } to } move) => _carried.Move(body, move.Item, to),
            (WGCarriedIds.ForceOff, WGCarriedItemArgs item) => _carried.ForceOff(body, item.Item),
            (WGCarriedIds.Take, WGCarriedItemArgs item) => _carried.Take(request.Viewer, body, item.Item),
            (WGCarriedIds.Give, WGCarriedGiveArgs { Prototype: { } prototype, To: { } to }) => _carried.Give(body, prototype, to),
            (WGCarriedIds.Delete, WGCarriedItemArgs item) => _carried.Delete(body, item.Item),
            (WGCarriedIds.Strip, _) => _carried.Strip(body),
            (WGCarriedIds.Dress, WGPlayerPanelTextArgs { Text: { } gear }) => _carried.Dress(body, gear),
            (WGCarriedIds.SaveOutfit, _) => _carried.SaveOutfit(user, body, request.Viewer.Name),
            (WGCarriedIds.WearOutfit, _) => _carried.WearOutfit(user, body),
            (WGCarriedIds.Charge, _) => _carried.Charge(body),
            _ => base.Run(request, action, args),
        };
    }
}
