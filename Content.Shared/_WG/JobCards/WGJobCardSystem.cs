using System.Linq;
using Content.Shared.Access;
using Content.Shared.Access.Systems;
using Content.Shared.Station;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.JobCards;

/// <summary>Keeps a job card's own title, picture and doors, and answers which job a person's card is for.</summary>
public sealed partial class WGJobCardSystem : EntitySystem
{
    [Dependency] private AccessReaderSystem _reader = default!;
    [Dependency] private SharedAccessSystem _access = default!;
    [Dependency] private SharedIdCardSystem _idCard = default!;
    [Dependency] private IPrototypeManager _prototype = default!;
    [Dependency] private SharedStationSpawningSystem _spawning = default!;

    /// <summary>Lays the card's own title, icon and doors over the role's. Does nothing to an ordinary card.</summary>
    public void Apply(EntityUid cardId)
    {
        if (!TryComp<WGJobCardComponent>(cardId, out var comp) || !_prototype.TryIndex(comp.Card, out var card))
            return;

        _idCard.TryChangeJobTitle(cardId, Loc.GetString(card.Title));
        if (_prototype.TryIndex(card.Icon, out var icon))
            _idCard.TryChangeJobIcon(cardId, icon);

        if (_access.TryGetTags(cardId) is not { } tags)
            return;

        var doors = new HashSet<ProtoId<AccessLevelPrototype>>(tags);
        doors.UnionWith(card.Access);
        _access.TrySetTags(cardId, doors);
    }

    /// <summary>Hands out the tools that come with the card a freshly spawned body carries.</summary>
    public void EquipGear(EntityUid body)
    {
        if (GetCard(body) is { } id && _prototype.TryIndex(id, out var card))
            _spawning.EquipStartingGear(body, card.Gear, raiseEvent: false);
    }

    /// <summary>The job on the ID card a person holds or wears, or null.</summary>
    public ProtoId<WGJobCardPrototype>? GetCard(EntityUid user) =>
        _idCard.TryFindIdCard(user, out var id) ? CompOrNull<WGJobCardComponent>(id)?.Card : null;

    /// <summary>Whether a person has an ID card that was issued for this job, worn or in either hand, as a door would see it.</summary>
    public bool HasCard(EntityUid user, ProtoId<WGJobCardPrototype> card)
    {
        _reader.FindAccessItemsInventory(user, out var items);
        items.Add(user);
        return items.Any(item => _idCard.TryGetIdCard(item, out var id) && CompOrNull<WGJobCardComponent>(id)?.Card == card);
    }
}
