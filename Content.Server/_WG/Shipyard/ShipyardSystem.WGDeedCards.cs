using Content.Server._NF.Shipyard.Components;
using Content.Server._NF.SectorServices;
using Content.Server._NF.Station.Components;
using Content.Server._WG.Shipyard;
using Content.Server.StationRecords;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.ShipAi;
using Content.Shared._WG.Shipyard;
using Content.Shared.Access.Components;
using Content.Shared.Roles;
using Content.Shared.StationRecords;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._NF.Shipyard.Systems;

/// <summary>
/// Any number of ships per person: an ID card holds the deed of one, and each further ship comes with a deed card of its
/// own. Everything that reads a deed still reads one from one card.
/// </summary>
public sealed partial class ShipyardSystem
{
    private static readonly EntProtoId DeedCard = "WGShipDeedCard";
    private static readonly ProtoId<JobPrototype> DeedRecordJob = "Contractor";

    [Dependency] private SectorServiceSystem _wgSector = default!;

    /// <summary>
    /// Why a ship can't be bought with this card, or null. An ID always can; a voucher or an AI's card is good for one
    /// ship at a time, and a deed card isn't an ID.
    /// </summary>
    public string? DeedRefusal(EntityUid card)
    {
        if (HasComp<WGShipDeedCardComponent>(card))
            return Loc.GetString("wg-ship-deed-card-no-id");

        if (!HasDeed(card) || HasComp<IdCardComponent>(card) && !HasComp<ShipyardVoucherComponent>(card) && !HasComp<WGAiDeedCardComponent>(card))
            return null;

        return Loc.GetString("wg-ship-deed-card-one-ship");
    }

    /// <summary>
    /// The card a ship's deed goes on: the ID itself, or a new deed card when the ID holds the deed of another ship that
    /// still exists. Call it only once nothing can refuse the ship any more.
    /// </summary>
    private EntityUid DeedHolderFor(EntityUid idCard, EntityUid shuttle, EntityUid? owner)
    {
        if (!HasComp<IdCardComponent>(idCard) || HasComp<WGAiDeedCardComponent>(idCard)
            || !TryGetDeedShip(idCard, out var held) || held == shuttle)
            return idCard;

        return SpawnDeedCard(owner ?? idCard);
    }

    /// <summary>Makes a blank deed card next to something. It is finished by <see cref="IssueDeedCard"/> once it holds a deed.</summary>
    public EntityUid SpawnDeedCard(EntityUid near)
    {
        return SpawnNextToOrDrop(DeedCard, near);
    }

    /// <summary>
    /// Keys a deed card to a crew record on its own ship, so that it opens that ship's doors and no other's. A ship with no
    /// records of its own gets a new one in the sector's, as an AI's deed card does.
    /// </summary>
    /// <param name="name">Whom the record is for. One already on the ship under this name is used.</param>
    /// <param name="known">The record's key, if the caller has just filed it.</param>
    private void KeyDeedCard(EntityUid card, EntityUid shuttle, string name, StationRecordKey? known = null)
    {
        if (!TryComp<StationRecordKeyStorageComponent>(card, out var storage) || storage.Key != null)
            return;

        if (known is { } filed && filed.IsValid())
        {
            _wgKeyStorage.AssignKey(card, filed, storage);
            return;
        }

        var station = _station.GetOwningStation(shuttle) ?? EntityUid.Invalid;
        if (!TryComp<StationRecordsComponent>(station, out var records))
        {
            station = _wgSector.GetServiceEntity();
            if (!TryComp(station, out records))
                return;
        }

        // Only the ship's own station: a key from anyone else's would open more than this ship.
        if (HasComp<ExtraShuttleInformationComponent>(station))
        {
            foreach (var (id, record) in _records.GetRecordsOfType<GeneralStationRecord>(station, records))
            {
                if (record.Name != name)
                    continue;

                _wgKeyStorage.AssignKey(card, new StationRecordKey(id, station), storage);
                return;
            }
        }

        var job = _prototypeManager.Index(DeedRecordJob);
        var key = _records.AddRecordEntry(station, new GeneralStationRecord
        {
            Name = name,
            JobTitle = job.LocalizedName,
            JobIcon = job.Icon,
            JobPrototype = job.ID,
            DisplayPriority = job.RealDisplayWeight,
        }, records);

        if (key.IsValid())
            _wgKeyStorage.AssignKey(card, key, storage);
    }

    /// <summary>
    /// Finishes a deed card that holds a ship's deed: names it after the ship, registers the ship to its owner's account,
    /// so they fly it without the card too, and hands the card over. A trader hosting the shipyard puts it on the counter;
    /// otherwise it goes in the owner's hands, or on the floor when those are full.
    /// </summary>
    /// <param name="host">The console or trader the ship was bought from, if any.</param>
    public void IssueDeedCard(EntityUid card, EntityUid shuttle, string ownerName, EntityUid? owner, ICommonSession? session, EntityUid? host = null)
    {
        KeyDeedCard(card, shuttle, ownerName);
        var ship = GetDeedName(card) ?? Name(shuttle);
        NameDeedCard(card, ship);
        if (session != null)
            _wgShipAccess.AddOwnerUser(shuttle, session.UserId);

        if (owner is not { } buyer)
            return;

        if (host is { } seller)
        {
            var ev = new ShipDeedCardIssuedEvent(card, buyer);
            RaiseLocalEvent(seller, ref ev);
            if (ev.Handled)
                return;
        }

        _wgShiftEndHands.PickupOrDrop(buyer, card);
        _popup.PopupEntity(Loc.GetString("wg-ship-deed-card-issued", ("ship", ship)), buyer, buyer);
    }

    /// <summary>
    /// Puts a ship's deed on an ID, or on a new deed card handed to its owner when the ID holds another ship's. Returns the
    /// card that got it, or null.
    /// </summary>
    public EntityUid? GrantDeedOrCard(EntityUid shuttle, EntityUid idCard, string ownerName, EntityUid? owner, ICommonSession session)
    {
        if (!HasComp<IdCardComponent>(idCard))
            return null;

        var holder = DeedHolderFor(idCard, shuttle, owner);
        // The deed of a ship that is gone makes room.
        if (holder == idCard && !TryGetDeedShip(idCard, out _))
            RemComp<ShuttleDeedComponent>(idCard);

        if (!GrantDeed(shuttle, holder, ownerName))
        {
            if (holder != idCard)
                Del(holder);
            return null;
        }

        if (holder != idCard)
            IssueDeedCard(holder, shuttle, ownerName, owner, session);

        return holder;
    }

    /// <summary>
    /// Whether an order at a console was given for another ship than the one on the card in its slot now, as after a card was
    /// swapped. If so it is turned down.
    /// </summary>
    /// <param name="shown">The ship the window showed, or null when the order comes from the server itself.</param>
    private bool WGShipChanged(EntityUid console, EntityUid player, ShipyardConsoleComponent component, EntityUid shuttle, NetEntity? shown)
    {
        if (shown == null || TryGetNetEntity(shuttle, out var current) && current == shown)
            return false;

        ConsolePopup(player, Loc.GetString("wg-ship-deed-card-swapped"));
        PlayDenySound(player, console, component);
        return true;
    }

    /// <summary>The name and resale value a console shows for the ship on a card, or none.</summary>
    public (string? Name, int Value) ShownShip(EntityUid console, EntityUid card)
    {
        if (!TryGetDeedShip(card, out var ship))
            return (null, 0);

        var value = _wgShipServices.ResaleValue(ship, WGShownAppraisal(ship));
        return (GetDeedName(card), WGLessBroken(ship, CalculateShipResaleValue(new Entity<ShipyardConsoleComponent?>(console, null), value)));
    }

    /// <summary>Names every deed card of a ship after it.</summary>
    private void NameDeedCards(EntityUid shuttle, string ship)
    {
        foreach (var holder in DeedHolders(shuttle))
        {
            if (HasComp<WGShipDeedCardComponent>(holder))
                NameDeedCard(holder, ship);
        }
    }

    private void NameDeedCard(EntityUid card, string ship)
    {
        _metaData.SetEntityName(card, Loc.GetString("wg-ship-deed-card-name", ("ship", ship)));
    }
}
