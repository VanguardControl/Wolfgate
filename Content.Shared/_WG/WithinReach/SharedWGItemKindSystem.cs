using System.Diagnostics.CodeAnalysis;
using Content.Shared._Onyx.Medical.Tourniquet;
using Content.Shared._WG.Modsuits.Components;
using Content.Shared._WG.Wolfmed.Medical;
using Content.Shared._WG.Wolfmed.Surgery;
using Content.Shared._WG.Wolfmed.Wounds;
using Content.Shared.Atmos.Components;
using Content.Shared.Cargo.Components;
using Content.Shared.Chemistry.Components;
using Content.Shared.Clothing.Components;
using Content.Shared.Explosion.Components;
using Content.Shared.Inventory;
using Content.Shared.Item.ItemToggle.Components;
using Content.Shared.Materials;
using Content.Shared.Medical;
using Content.Shared.NameModifier.Components;
using Content.Shared.Nutrition.Components;
using Content.Shared.Paper;
using Content.Shared.Storage;
using Content.Shared.Tag;
using Content.Shared.Tiles;
using Content.Shared.Item;
using Content.Shared.Tools.Components;
using Content.Shared.Tools.Systems;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.WithinReach;

/// <summary>What an item is to people, in the order a list sorts by. An item can be of several kinds.</summary>
[Flags]
public enum WGItemKinds : byte
{
    None = 0,
    Medical = 1 << 0,
    Tools = 1 << 1,
    Weapons = 1 << 2,
    Clothing = 1 << 3,
    Food = 1 << 4,
    Materials = 1 << 5,
    Trash = 1 << 6,
    /// <summary>None of the others, and papers.</summary>
    Other = 1 << 7,
}

/// <summary>What the kinds need to know and only the server's components say.</summary>
[Flags, Serializable, NetSerializable]
public enum WGItemFacts : byte
{
    None = 0,
    /// <summary>Food for people, and not only for moths and the like.</summary>
    Food = 1 << 0,
    /// <summary>A coil that is laid as cable.</summary>
    Cable = 1 << 1,
}

/// <summary>
/// Sorts items into kinds, by the same rules as the Tidy Magnet, with Medical added and papers under Other. Worked out
/// once for each prototype; only the Trash tag is asked of the item itself, as it comes and goes with use. An item goes by
/// its name and description: if several prototypes share them, such as a pen and the bomb that looks like one, it is only
/// of the kinds that all of them are.
/// </summary>
public abstract partial class SharedWGItemKindSystem : EntitySystem
{
    [Dependency] private IComponentFactory _components = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private TagSystem _tags = default!;

    /// <summary>How many prototypes are read in a tick, so that no tick is long.</summary>
    private const int ReadPerTick = 500;

    private static readonly ProtoId<TagPrototype> TrashTag = "Trash";
    private static readonly ProtoId<TagPrototype> SurgeryToolTag = "SurgeryTool";
    private static readonly ProtoId<TagPrototype> MedkitTag = "Medkit";
    private static readonly ProtoId<TagPrototype> PillCanisterTag = "PillCanister";

    /// <summary>Every kind but None, in order.</summary>
    public static readonly WGItemKinds[] All =
    {
        WGItemKinds.Medical, WGItemKinds.Tools, WGItemKinds.Weapons, WGItemKinds.Clothing, WGItemKinds.Food,
        WGItemKinds.Materials, WGItemKinds.Trash, WGItemKinds.Other,
    };

    /// <summary>Tool qualities that make an item a tool to people.</summary>
    private static readonly string[] WorkQualities =
    {
        "Anchoring", "Applicating", "Axing", "Cutting", "Digging", "Hammering", "Prying", "Pulsing", "Sawing", "Screwing",
        "Welding",
    };

    /// <summary>Slots things are carried in rather than worn.</summary>
    private const SlotFlags CarrySlots = SlotFlags.BACK | SlotFlags.BELT | SlotFlags.SUITSTORAGE | SlotFlags.POCKET |
                                         SlotFlags.IDCARD | SlotFlags.WALLET;

    /// <summary>Damage of a hit from which something that is no tool counts as a weapon.</summary>
    private const int WeaponDamage = 12;

    private readonly Dictionary<string, WGItemKinds> _kinds = new();
    private readonly Dictionary<(string Name, string Description), WGItemKinds> _byText = new();
    private readonly Dictionary<string, WGItemKinds> _byDescription = new();
    private IEnumerator<EntityPrototype>? _reading;

    /// <summary>Whether all prototypes are read. Until then every item is Other.</summary>
    public bool Known { get; private set; }

    /// <summary>Goes up when kinds that were given before may have changed.</summary>
    public int Version { get; private set; }

    /// <summary>Whether <see cref="FactsOf"/> has its answers.</summary>
    protected virtual bool FactsKnown => true;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);
    }

    protected virtual void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        ForgetKinds();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (!Known && FactsKnown)
            Read(ReadPerTick);
    }

    protected void ForgetKinds()
    {
        _kinds.Clear();
        _byText.Clear();
        _byDescription.Clear();
        _reading?.Dispose();
        _reading = null;
        Known = false;
        Version++;
    }

    /// <summary>Reads the texts and kinds of this many more prototypes.</summary>
    protected void Read(int count)
    {
        _reading ??= _prototypes.EnumeratePrototypes<EntityPrototype>().GetEnumerator();
        for (var i = 0; i < count; i++)
        {
            if (!_reading.MoveNext())
            {
                _reading.Dispose();
                _reading = null;
                Known = true;
                Version++;
                return;
            }

            var prototype = _reading.Current;
            if (prototype.Abstract || !Has<ItemComponent>(prototype))
                continue;

            var kinds = KindsOf(prototype);
            var text = TextOf(prototype);
            _byText[text] = _byText.TryGetValue(text, out var known) ? known & kinds : kinds;
            if (text.Description.Length > 0)
                _byDescription[text.Description] = _byDescription.TryGetValue(text.Description, out known) ? known & kinds : kinds;
        }
    }

    /// <summary>Called when kinds are asked for. The server can't answer later, so it reads the rest at once.</summary>
    protected virtual void EnsureKnown()
    {
    }

    /// <summary>What the server's components say of a prototype.</summary>
    protected abstract WGItemFacts FactsOf(EntityPrototype prototype);

    /// <summary>Every kind an item is as far as anybody can tell by looking, or Other if it is none of them.</summary>
    public WGItemKinds KindsOf(EntityUid item)
    {
        EnsureKnown();
        var kinds = KindsByText(item, MetaData(item));
        if (_tags.HasTag(item, TrashTag))
            kinds |= WGItemKinds.Trash;

        return kinds == WGItemKinds.None ? WGItemKinds.Other : kinds;
    }

    /// <summary>What an item is there for among its likes: the work a tool does, whatever its color, or else its name.</summary>
    public string UseOf(EntityUid item)
    {
        var use = string.Empty;
        if (TryComp<ToolComponent>(item, out var tool))
        {
            foreach (var quality in WorkQualities)
            {
                if (SharedToolSystem.WgHasQuality(tool, quality))
                    use += quality + " ";
            }
        }

        return use.Length > 0 ? use : Name(item);
    }

    /// <summary>
    /// The name and description a prototype is written with. The localized ones are the same for nearly all, and working
    /// them out for every item stalls the game for seconds.
    /// </summary>
    private static (string Name, string Description) TextOf(EntityPrototype prototype)
    {
        return (prototype.SetName ?? string.Empty, prototype.SetDesc ?? string.Empty);
    }

    /// <summary>
    /// The kinds of what an item says it is. One with a label or the like goes by the name that this is added to, one with
    /// another name by its description, and one with neither of a prototype by its own prototype's.
    /// </summary>
    private WGItemKinds KindsByText(EntityUid item, MetaDataComponent meta)
    {
        if (_byText.TryGetValue((meta.EntityName, meta.EntityDescription), out var kinds) ||
            TryComp<NameModifierComponent>(item, out var modifier) && meta.EntityName.Contains(modifier.BaseName) &&
            _byText.TryGetValue((modifier.BaseName, meta.EntityDescription), out kinds) ||
            _byDescription.TryGetValue(meta.EntityDescription, out kinds))
            return kinds;

        return meta.EntityPrototype is { } prototype && _byText.TryGetValue(TextOf(prototype), out kinds)
            ? kinds
            : WGItemKinds.None;
    }

    /// <summary>The kinds a prototype decides: all but Trash. None if it is none of them.</summary>
    public WGItemKinds KindsOf(EntityPrototype prototype)
    {
        if (!_kinds.TryGetValue(prototype.ID, out var kinds))
            _kinds[prototype.ID] = kinds = FixedKinds(prototype);

        return kinds;
    }

    /// <summary>The first kind in <see cref="All"/> that an item is, which it is sorted under.</summary>
    public static int Order(WGItemKinds kinds)
    {
        for (var i = 0; i < All.Length; i++)
        {
            if ((kinds & All[i]) != 0)
                return i;
        }

        return All.Length;
    }

    private WGItemKinds FixedKinds(EntityPrototype item)
    {
        var facts = FactsOf(item);
        var kinds = WGItemKinds.None;
        var paper = Has<PaperComponent>(item);
        if (paper)
            kinds |= WGItemKinds.Other;

        var food = Has<DrinkComponent>(item) || !paper && (facts & WGItemFacts.Food) != 0;
        if (food)
            kinds |= WGItemKinds.Food;

        var cable = (facts & WGItemFacts.Cable) != 0;
        if (!cable && IsMedical(item))
            kinds |= WGItemKinds.Medical;

        var tool = IsWorkTool(item);
        if (tool)
            kinds |= WGItemKinds.Tools;

        if (IsWeapon(item, food, tool))
            kinds |= WGItemKinds.Weapons;

        if (IsClothing(item))
            kinds |= WGItemKinds.Clothing;

        if (cable || Has<FloorTileComponent>(item) || !food && Has<MaterialComponent>(item) && !Has<CashComponent>(item))
            kinds |= WGItemKinds.Materials;

        return kinds;
    }

    /// <summary>Whether an item treats people, or is a kit of such things. A dropper only moves liquids.</summary>
    private bool IsMedical(EntityPrototype item)
    {
        return Has<WolfmedKitItemComponent>(item) || Has<HyposprayComponent>(item) || Has<PillComponent>(item) ||
               Has<DefibrillatorComponent>(item) || Has<TourniquetComponent>(item) || Has<WolfmedSplintComponent>(item) ||
               Has<WolfmedSkinGraftComponent>(item) ||
               TryGet<InjectorComponent>(item, out var injector) && !injector.IgnoreMobs ||
               HasTag(item, SurgeryToolTag) || HasTag(item, MedkitTag) || HasTag(item, PillCanisterTag);
    }

    /// <summary>Whether an item does a tool's or a surgeon's work. Slicing, rolling and honking alone don't count.</summary>
    private bool IsWorkTool(EntityPrototype item)
    {
        if (HasTag(item, SurgeryToolTag))
            return true;

        if (!TryGet<ToolComponent>(item, out var tool))
            return false;

        foreach (var quality in WorkQualities)
        {
            if (SharedToolSystem.WgHasQuality(tool, quality))
                return true;
        }

        return false;
    }

    /// <summary>Whether an item is a gun, ammunition, a grenade, or hits hard and is made for little else.</summary>
    private bool IsWeapon(EntityPrototype item, bool food, bool tool)
    {
        if (Has<GunComponent>(item) || Has<CartridgeAmmoComponent>(item) || Has<BallisticAmmoProviderComponent>(item) ||
            Has<OnUseTimerTriggerComponent>(item) || !food && Has<AmmoComponent>(item))
            return true;

        // A crowbar hurts, but it is a tool; so do toolboxes and gas tanks.
        if (tool || Has<StorageComponent>(item) || Has<GasTankComponent>(item))
            return false;

        return TryGet<MeleeWeaponComponent>(item, out var melee) && melee.Damage.GetTotal() >= WeaponDamage ||
               TryGet<ItemToggleMeleeWeaponComponent>(item, out var toggled) &&
               toggled.ActivatedDamage is { } hit && hit.GetTotal() >= WeaponDamage;
    }

    /// <summary>
    /// Whether an item is worn. What only goes on the back, belt or in a pocket counts if it is a bag or a suit, not if
    /// it is a gun, a gas tank or a PDA. Cigarettes don't count.
    /// </summary>
    private bool IsClothing(EntityPrototype item)
    {
        if (!TryGet<ClothingComponent>(item, out var clothing) || Has<SmokableComponent>(item))
            return false;

        return (clothing.Slots & ~CarrySlots) != SlotFlags.NONE || Has<ModSuitComponent>(item) ||
               Has<StorageComponent>(item) && !Has<GunComponent>(item);
    }

    protected bool Has<T>(EntityPrototype prototype) where T : IComponent, new()
    {
        return TryGet<T>(prototype, out _);
    }

    protected bool TryGet<T>(EntityPrototype prototype, [NotNullWhen(true)] out T? component) where T : IComponent, new()
    {
        return prototype.TryComp(out component, _components);
    }

    private bool HasTag(EntityPrototype prototype, ProtoId<TagPrototype> tag)
    {
        return TryGet<TagComponent>(prototype, out var tags) && _tags.HasTag(tags, tag);
    }
}
