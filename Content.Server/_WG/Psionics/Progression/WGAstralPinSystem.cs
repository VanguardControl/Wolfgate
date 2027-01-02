using Content.Server._WG.Psionics.Persistence;
using Content.Server._WG.SideServer;
using Content.Shared._WG.Psionics;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Inventory.Events;
using Content.Shared.Popups;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Psionics.Progression;

/// <summary>The Astral's pin, and the character it belongs to once it has been pinned on.</summary>
[RegisterComponent, Access(typeof(WGAstralPinSystem))]
public sealed partial class WGAstralPinComponent : Component
{
    /// <summary>The name it was pinned on under. Null while it is nobody's. Kept with the pin, or a deposit box would free it.</summary>
    [DataField]
    public string? Name;

    /// <summary>Their saved character, or 0 for a body without one.</summary>
    [DataField]
    public int ProfileId;

    [ViewVariables]
    public EntityUid? Body;
}

/// <summary>
/// Only a storyteller has a pin to give. Pinned on an Esper at the highest power level it makes them Astral and is
/// theirs from then on: nobody else can wear it, and they have it again every round.
/// </summary>
public sealed partial class WGAstralPinSystem : EntitySystem
{
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedStorageSystem _storage = default!;
    [Dependency] private WGPsionicsSystem _psionics = default!;
    [Dependency] private WGSideServerManager _side = default!;

    private static readonly EntProtoId Pin = "WGEsperAstralPin";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGAstralPinComponent, BeingEquippedAttemptEvent>(OnEquipAttempt);
        SubscribeLocalEvent<WGAstralPinComponent, GotEquippedEvent>(OnEquipped);
        SubscribeLocalEvent<WGAstralPinComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<WGPsionAstralEvent>(OnAstral);
    }

    private void OnEquipAttempt(Entity<WGAstralPinComponent> ent, ref BeingEquippedAttemptEvent args)
    {
        if (ent.Comp.Name == null || !args.SlotFlags.HasFlag(SlotFlags.NECK) || Theirs(ent, args.EquipTarget))
            return;

        args.Cancel();
        _popup.PopupEntity(Loc.GetString("wg-psionics-astral-pin-refuses"), args.EquipTarget, args.Equipee, PopupType.SmallCaution);
    }

    private void OnEquipped(Entity<WGAstralPinComponent> ent, ref GotEquippedEvent args)
    {
        if (ent.Comp.Name != null || !args.SlotFlags.HasFlag(SlotFlags.NECK)
            || !TryComp<WGPsionComponent>(args.Equipee, out var psion) || psion.Rank < WGPsionicRanks.Max)
            return;

        if (_side.IsSide)
        {
            _popup.PopupEntity(Loc.GetString("wg-side-only-main"), args.Equipee, args.Equipee, PopupType.SmallCaution);
            return;
        }

        Bind(ent, args.Equipee);
        _psionics.SetAstral((args.Equipee, psion), true);
        _popup.PopupEntity(Loc.GetString("wg-psionics-astral-pin-bound"), args.Equipee, args.Equipee, PopupType.Medium);
    }

    private void OnExamined(Entity<WGAstralPinComponent> ent, ref ExaminedEvent args)
    {
        if (ent.Comp.Name is { } name)
            args.PushText(Loc.GetString("wg-psionics-astral-pin-examine", ("name", name)));
    }

    /// <summary>However somebody came to be Astral, they have a pin. Once they aren't, it is gone.</summary>
    private void OnAstral(ref WGPsionAstralEvent args)
    {
        var psion = args.Psion;
        var theirs = new List<EntityUid>();
        var query = EntityQueryEnumerator<WGAstralPinComponent>();
        while (query.MoveNext(out var uid, out var pin))
        {
            if (pin.Name != null && Theirs((uid, pin), psion) && !TerminatingOrDeleted(uid))
                theirs.Add(uid);
        }

        if (!args.Astral)
        {
            foreach (var pin in theirs)
            {
                QueueDel(pin);
            }

            return;
        }

        if (theirs.Count > 0)
            return;

        var given = SpawnAtPosition(Pin, Transform(psion).Coordinates);
        Bind((given, EnsureComp<WGAstralPinComponent>(given)), psion);
        if (_inventory.TryEquip(psion, given, "neck", silent: true)
            || _inventory.TryGetSlotEntity(psion, "back", out var bag) && _storage.Insert(bag.Value, given, out _, playSound: false))
            return;

        _hands.TryPickupAnyHand(psion, given);
    }

    private void Bind(Entity<WGAstralPinComponent> ent, EntityUid psion)
    {
        ent.Comp.Name = Name(psion);
        ent.Comp.ProfileId = Profile(psion);
        ent.Comp.Body = psion;
    }

    private bool Theirs(Entity<WGAstralPinComponent> ent, EntityUid uid)
    {
        return ent.Comp.ProfileId != 0 ? ent.Comp.ProfileId == Profile(uid) : ent.Comp.Body == uid;
    }

    private int Profile(EntityUid uid)
    {
        return TryComp<WGPsionicCharacterComponent>(uid, out var character) ? character.ProfileId : 0;
    }
}
