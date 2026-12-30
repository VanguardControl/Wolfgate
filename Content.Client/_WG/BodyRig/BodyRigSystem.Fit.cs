using System.Linq;
using System.Numerics;
using System.Text;
using Content.Shared._WG.BodyRig;
using Content.Shared.Item;
using Content.Shared.Movement.Components;
using Content.Shared.Atmos.Components;
using Content.Shared.Storage;
using Content.Shared.Tag;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Wieldable.Components;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Utility;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Prototypes;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace Content.Client._WG.BodyRig;

// Items fitted to a body by what shows of them: which kind of its slot's items one is, the box it goes in, the side it is
// seen from and the parts it goes under. An item stays on its layer: what the parts over it hide is cut out of it by a mask
// in its own pixels, which a layer beside it hands to its shader, as clothing's maps are.
public sealed partial class BodyRigSystem
{
    [Dependency] private IClyde _clyde = default!;
    [Dependency] private SharedItemSystem _items = default!;
    [Dependency] private TagSystem _tags = default!;

    private const string MaskShader = "WGBodyRigMask";
    private const string UnshadedMaskShader = "WGBodyRigMaskUnshaded";

    /// <summary>
    /// The most masks kept for a body, and the most covers they are made from; over them all are made again. A walk and a
    /// wag of 8 frames each make 64 covers for each facing and order, though most are alike and are kept once.
    /// </summary>
    private const int MaxMasks = 512;

    private const int MaxCovers = 1024;

    /// <summary>The size from which a weapon in suit storage or in a hand is a long one.</summary>
    private static readonly ProtoId<ItemSizePrototype> LongSize = "Large";

    /// <summary>The size under which a tank in suit storage is a small one.</summary>
    private static readonly ProtoId<ItemSizePrototype> TankSize = "Normal";

    private static readonly ProtoId<TagPrototype> ScarfTag = "Scarf";

    /// <summary>What the folder of an item's worn art says it is.</summary>
    private static readonly (string Folder, BodyRigItemKind Kind)[] Folders =
    {
        ("/Satchels/", BodyRigItemKind.Satchel),
        ("/Duffels/", BodyRigItemKind.Duffel),
        ("/Scarfs/", BodyRigItemKind.Scarf),
    };

    /// <summary>The mask of an item that nothing hides.</summary>
    private Texture? _noMask;

    private Texture NoMask => _noMask ??= Texture.White;

    /// <summary>The pixels that show of worn art from a side, by RSI, state and direction.</summary>
    private readonly Dictionary<(RSI, RSI.StateId, RsiDirection), List<Vector2i>> _itemPixels = new();

    /// <summary>An item worn or held, with all the layers it is drawn on.</summary>
    private sealed class Item
    {
        public BodyRigItemKind Kind;

        /// <summary>What it would be in one hand.</summary>
        public BodyRigItemKind OneHanded;

        /// <summary>Whether it is a gun or a melee weapon.</summary>
        public bool IsWeapon;

        /// <summary>Whether things can be put in it: in a hand it hangs from its handle.</summary>
        public bool IsBag;

        /// <summary>Whether it is held, and drawn for the left hand.</summary>
        public bool IsHeld;

        public bool IsLeft;

        public readonly List<ItemLayer> Layers = new();

        /// <summary>What shows of it from each side, once that was asked for.</summary>
        public readonly Dictionary<int, BodyRigItemArt> Art = new();
    }

    /// <summary>A layer of an item: how it is drawn without an anchor, and its own art, whatever it shows instead.</summary>
    private sealed record ItemLayer(string Key, Rest Base, RSI? Rsi, RSI.StateId State)
    {
        /// <summary>What it shows instead of its own art with that art's gaps closed, if it does.</summary>
        public Whole? Whole;
    }

    /// <summary>The layers an item was just drawn on, as one thing to fit.</summary>
    private Item? ItemOf(Entity<SpriteComponent?> sprite, EntityUid? item, BodyRigAnchorSlot? slot, IEnumerable<string> keys)
    {
        if (slot is not { } on || !BodyRigFit.IsItem(on))
            return null;

        var found = new Item();
        var folders = new StringBuilder();
        foreach (var key in keys)
        {
            if (key.EndsWith(DisplacementSuffix)
                || IsOverlay(sprite, key)
                || !_sprite.LayerMapTryGet(sprite, key, out var index, false)
                || sprite.Comp![index] is not SpriteComponent.Layer layer)
            {
                continue;
            }

            found.Layers.Add(new ItemLayer(key, Rest.Of(layer), layer.ActualRsi, layer.State));
            folders.Append(layer.ActualRsi?.Path.ToString()).Append(' ');
        }

        if (item is { } uid && BodyRigFit.KindsOf(on) is { Length: > 0 } kinds)
        {
            found.IsWeapon = IsWeapon(uid);
            found.IsBag = HasComp<StorageComponent>(uid);
            var kind = on == BodyRigAnchorSlot.Neck && Hangs(found) ? BodyRigItemKind.Cloak : KindOf(uid, on, folders.ToString());
            found.Kind = Array.IndexOf(kinds, kind) >= 0 ? kind : BodyRigItemKind.Any;
            found.OneHanded = IsLong(uid) ? BodyRigItemKind.LongWeapon : BodyRigItemKind.ShortWeapon;
        }

        return found;
    }

    private BodyRigItemKind KindOf(EntityUid item, BodyRigAnchorSlot slot, string folders)
    {
        if (HasComp<GasTankComponent>(item) || HasComp<JetpackComponent>(item))
        {
            return slot == BodyRigAnchorSlot.SuitStorage
                   && TryComp<ItemComponent>(item, out var tank) && _items.GetItemSizeWeight(tank.Size) < _items.GetItemSizeWeight(TankSize)
                ? BodyRigItemKind.SmallTank
                : BodyRigItemKind.Tank;
        }

        if (_tags.HasTag(item, ScarfTag))
            return BodyRigItemKind.Scarf;

        foreach (var (folder, kind) in Folders)
        {
            if (folders.Contains(folder, StringComparison.OrdinalIgnoreCase))
                return kind;
        }

        var weapon = IsWeapon(item);
        if (weapon && slot == BodyRigAnchorSlot.Hand && IsWielded(item))
            return BodyRigItemKind.WieldedWeapon;

        if (!weapon)
            return BodyRigItemKind.Any;

        return slot == BodyRigAnchorSlot.Back || IsLong(item) ? BodyRigItemKind.LongWeapon : BodyRigItemKind.ShortWeapon;
    }

    private bool IsLong(EntityUid item)
    {
        return TryComp<ItemComponent>(item, out var size) && _items.GetItemSizeWeight(size.Size) >= _items.GetItemSizeWeight(LongSize);
    }

    /// <summary>Whether an item is a gun or a melee weapon. Many bags can be swung too, and aren't.</summary>
    private bool IsWeapon(EntityUid item)
    {
        return !HasComp<StorageComponent>(item) && (HasComp<GunComponent>(item) || HasComp<MeleeWeaponComponent>(item));
    }

    private bool IsWielded(EntityUid item)
    {
        return TryComp<WieldableComponent>(item, out var wieldable) && wieldable.Wielded;
    }

    /// <summary>
    /// Draws what is held anew once an item was taken in both hands or let go with one. Its art may have changed before
    /// it counts as that, or not at all.
    /// </summary>
    private void FollowWielding(EntityUid uid, Worn worn)
    {
        var changed = false;
        foreach (var (hand, (item, wielded)) in worn.Wielding)
        {
            if (!HasComp<WieldableComponent>(item))
            {
                worn.Wielding.Remove(hand);
            }
            else if (IsWielded(item) != wielded)
            {
                worn.Wielding[hand] = (item, !wielded);
                changed = true;
            }
        }

        if (changed)
            _handVisuals.WgRefreshHands(uid);
    }

    /// <summary>What shows of an item from a side, all its layers together.</summary>
    private BodyRigItemArt ArtOf(Item item, int side)
    {
        if (item.Art.TryGetValue(side, out var known))
            return known;

        var points = new List<Vector2>();
        var closing = new List<Vector2>();
        var min = new Vector2(float.MaxValue);
        var max = new Vector2(float.MinValue);
        foreach (var layer in item.Layers)
        {
            var (_, rest, art, id) = layer;
            if (art is not { } rsi || !rsi.TryGetState(id, out var state))
                continue;

            var direction = state.RsiDirections == RsiDirectionType.Dir1 ? RsiDirection.South : (RsiDirection) side;
            var shown = layer.Whole is { } whole ? PixelsOf(whole.Rsi, WholeState, direction) : PixelsOf(rsi, id, direction);
            foreach (var pixel in shown)
            {
                var point = FromLayer(pixel, rsi.Size, rest);
                if (layer.Whole?.Added[side]?[pixel.Y * rsi.Size.X + pixel.X] == true)
                {
                    closing.Add(point);
                    continue;
                }

                points.Add(point);
                min = Vector2.Min(min, point - new Vector2(0.5f, 0.5f));
                max = Vector2.Max(max, point + new Vector2(0.5f, 0.5f));
            }
        }

        if (item is { IsHeld: true, IsBag: true })
            return item.Art[side] = new BodyRigItemArt(min, max, points, points.Count > 0 ? BodyRigGrip.Handle(min, max) : null);

        var filled = closing.ToList();
        closing.AddRange(points);
        var grip = item.IsHeld && GetHuman() is { } human
            ? BodyRigGrip.Point(human, side, item.IsLeft, item.Kind == BodyRigItemKind.WieldedWeapon, closing)
            : null;
        var both = item.Kind == BodyRigItemKind.WieldedWeapon;
        var only = grip != null && both ? BodyRigGrip.OnlyHand(GetHuman()!, side, closing) : null;
        return item.Art[side] = new BodyRigItemArt(min, max, points, grip, BodyRigGrip.LongAxis(closing, both), filled, only);
    }

    private List<Vector2i> PixelsOf(RSI rsi, RSI.StateId state, RsiDirection direction)
    {
        if (_itemPixels.TryGetValue((rsi, state, direction), out var known))
            return known;

        var pixels = new List<Vector2i>();
        for (var y = 0; y < rsi.Size.Y; y++)
        {
            for (var x = 0; x < rsi.Size.X; x++)
            {
                if (_clickMaps.IsOpaque(rsi, state, direction, 0, new Vector2i(x, y)))
                    pixels.Add(new Vector2i(x, y));
            }
        }

        return _itemPixels[(rsi, state, direction)] = pixels;
    }

    /// <summary>Where the middle of a layer's pixel is from the middle of the human frame, down positive, without an anchor.</summary>
    private static Vector2 FromLayer(Vector2i pixel, Vector2i size, Rest rest)
    {
        var point = ((Vector2) pixel + new Vector2(0.5f, 0.5f) - (Vector2) size / 2) * rest.Scale;
        if (rest.Rotation != Angle.Zero)
            point = BodyRigPose.Turned(point, -(int) Math.Round(rest.Rotation.Degrees));

        return point + new Vector2(rest.Offset.X, -rest.Offset.Y) * EyeManager.PixelsPerMeter;
    }

    /// <summary>Whether a body has an item go over or under a part anywhere, standing or in a frame.</summary>
    private static bool Sorts(BodyRigData rig, BodyRigAnchor anchor, BodyRigItemKind kind)
    {
        static bool Does(BodyRigAnchor? anchor) =>
            anchor != null && Array.Exists(anchor.Orders, order => order is BodyRigOrder.Over or BodyRigOrder.Under);

        return Does(anchor) || rig.Animations.Exists(animation => animation.Frames.Exists(frame => Does(FrameAnchor(frame, anchor, kind))));
    }

    /// <summary>
    /// Readies a layer of an item to be drawn without what parts hide of it, if its anchor or a frame ever has it so. One
    /// that has a shader of its own can't be.
    /// </summary>
    /// <param name="added">Gets the layer that is added, to go when the item does.</param>
    private void AddMask(Entity<SpriteComponent?> sprite, Worn worn, string key, BodyRigAnchor anchor, Item? item, HashSet<string> added)
    {
        worn.Masked.Remove(key);
        var maskKey = $"{key}{DisplacementSuffix}";
        if (item == null
            || !Sorts(worn.Variant.Rig, anchor, item.Kind) && item.Layers.Find(known => known.Key == key)?.Whole == null
            || _sprite.LayerMapTryGet(sprite, maskKey, out _, false)
            || !_sprite.LayerMapTryGet(sprite, key, out var index, false)
            || sprite.Comp![index] is not SpriteComponent.Layer layer)
        {
            return;
        }

        var unshaded = layer.ShaderPrototype == SpriteSystem.UnshadedId;
        if (!unshaded && (layer.ShaderPrototype != null || layer.Shader != null))
            return;

        var mask = _sprite.AddBlankLayer((sprite.Owner, sprite.Comp), index);
        _sprite.LayerMapSet(sprite, maskKey, index);
        _sprite.LayerSetTexture(mask, NoMask);
        mask.CopyToShaderParameters = new SpriteComponent.CopyToShaderParameters(key)
        {
            ParameterTexture = "itemMask",
            ParameterUV = "itemMaskUV",
        };
        sprite.Comp.LayerSetShader(index + 1, unshaded ? UnshadedMaskShader : MaskShader);
        worn.Masked.Add(key);
        added.Add(maskKey);
    }

    /// <summary>Cuts out of a layer of an item what the parts it goes under hide, or nothing.</summary>
    private void ShowMask(
        Entity<SpriteComponent?> sprite,
        Worn worn,
        string key,
        SpriteComponent.Layer layer,
        BodyRigAnchor anchor,
        Item item,
        BodyRigPlace place,
        Rest rest)
    {
        if (!worn.Masked.Contains(key)
            || !_sprite.LayerMapTryGet(sprite, $"{key}{DisplacementSuffix}", out var index, false)
            || sprite.Comp![index] is not SpriteComponent.Layer mask)
        {
            return;
        }

        var size = layer.ActualRsi?.Size ?? new Vector2i(BodyRigRules.FrameSize, BodyRigRules.FrameSize);
        var texture = MaskOf(worn, key, anchor, item, place, rest, size) ?? NoMask;
        if (mask.Texture != texture)
            _sprite.LayerSetTexture(mask, texture);
    }

    /// <summary>The mask of a layer where its item is now; null when nothing hides any of the item, or too much would.</summary>
    private Texture? MaskOf(
        Worn worn,
        string layer,
        BodyRigAnchor anchor,
        Item item,
        BodyRigPlace place,
        Rest rest,
        Vector2i size)
    {
        var variant = worn.Variant;
        if (place.Hidden)
            return null;

        // An item that can be a weapon needs its own pixels counted, and others may share a mask.
        var side = SideOf(worn.Facing, place.View);
        var cover = CoverOf(worn, place.Order, place.Beside);
        if (cover != null && !BodyRigFit.MayGoUnder(variant.Rig, anchor.Slot, cover, place, ArtOf(item, side)))
            cover = null;

        // What closed its gaps goes under the hand that holds it.
        var added = item.Layers.Find(known => known.Key == layer)?.Whole?.Added[side];
        var holders = added != null ? HoldersOf(worn) : null;
        if (cover == null && holders == null)
            return null;

        var key = new BodyRigMaskKey(cover, holders, added, place.Move, BodyRigAnchor.CleanTurn(place.Turn), place.Flip, place.Size, rest.Offset, rest.Scale, rest.Rotation, size);
        if (variant.Masks.TryGetValue(key, out var known))
            return known;

        if (variant.Masks.Count >= MaxMasks)
            variant.Masks.Clear();

        using var image = new Image<Rgba32>(size.X, size.Y);
        for (var y = 0; y < size.Y; y++)
        {
            for (var x = 0; x < size.X; x++)
            {
                var point = FromLayer(new Vector2i(x, y), size, rest);
                var hidden = cover != null && BodyRigFit.IsCovered(variant.Rig, cover, place, point)
                             || holders != null && added![y * size.X + x] && BodyRigFit.IsCovered(variant.Rig, holders, place, point);
                image[x, y] = hidden ? new Rgba32(255, 255, 255, 0) : new Rgba32(255, 255, 255, 255);
            }
        }

        return variant.Masks[key] = _clyde.LoadTextureFromImage(image, "wg-body-rig-mask");
    }

    /// <summary>Where the parts over an item are in the facing, the frame and the steps shown.</summary>
    private bool[]? CoverOf(Worn worn, BodyRigOrder order, int beside)
    {
        if (order is not (BodyRigOrder.Over or BodyRigOrder.Under))
            return null;

        var variant = worn.Variant;
        var key = (worn.Facing, order, beside, worn.Posed, StepsOf(worn));
        if (variant.Covers.TryGetValue(key, out var known))
            return known;

        var cover = BodyRigFit.Cover(variant.Rig, BodyRigRules.Showing(variant.Rig, variant.Present),
            worn.Facing, order, beside, worn.Posed?.Frame, worn.Posed?.Moves, LoopsOf(worn));
        return cover == null ? variant.Covers[key] = null : KeepCover(variant, key, cover);
    }

    /// <summary>Keeps a cover, as the one like it if there is one: masks are shared by those.</summary>
    private static bool[] KeepCover(BodyRigVariant variant, (int, BodyRigOrder, int, BodyRigPosed?, string) key, bool[] cover)
    {
        if (variant.Covers.Count >= MaxCovers)
        {
            variant.Covers.Clear();
            variant.Shapes.Clear();
            variant.Masks.Clear();
        }

        var hash = 0;
        for (var i = 0; i < cover.Length; i++)
        {
            if (cover[i])
                hash = HashCode.Combine(hash, i);
        }

        if (!variant.Shapes.TryGetValue(hash, out var alike))
            variant.Shapes[hash] = alike = new List<bool[]>();

        if (alike.Find(known => known.AsSpan().SequenceEqual(cover)) is { } same)
            cover = same;
        else
            alike.Add(cover);

        variant.Covers[key] = cover;
        return cover;
    }

    /// <summary>The steps the loops show, as one.</summary>
    private static string StepsOf(Worn worn)
    {
        var steps = new StringBuilder();
        foreach (var step in worn.Steps)
        {
            steps.Append(step).Append('.');
        }

        return steps.ToString();
    }

    /// <summary>The frames of the loops that show one, and how far they move each part.</summary>
    private static List<(BodyRigFrame, Vector2i[][])> LoopsOf(Worn worn)
    {
        var loops = new List<(BodyRigFrame, Vector2i[][])>();
        var looped = worn.Variant.Baked.Looped;
        for (var i = 0; i < looped.Count; i++)
        {
            if (worn.Steps[i] > 0)
                loops.Add((looped[i].Frames[worn.Steps[i] - 1], looped[i].Moves[worn.Steps[i] - 1]));
        }

        return loops;
    }

    /// <summary>The side of an item's art seen in a facing.</summary>
    private static int SideOf(int facing, int view)
    {
        return view > 0 ? view - 1 : facing;
    }

    /// <summary>Has a layer show the side of its art that an anchor names, whichever way its wearer faces.</summary>
    private void ShowSide(Worn worn, string key, SpriteComponent.Layer layer, int view)
    {
        if (view == 0 && !worn.Viewed.Remove(key))
            return;

        var facing = (RsiDirection) worn.Facing;
        var side = (RsiDirection) SideOf(worn.Facing, view);
        foreach (var offset in Enum.GetValues<SpriteComponent.DirectionOffset>())
        {
            if (facing.OffsetRsiDir(offset) != side)
                continue;

            if (layer.DirOffset != offset)
                _sprite.LayerSetDirOffset(layer, offset);

            break;
        }

        if (view != 0)
            worn.Viewed.Add(key);
    }
}

/// <summary>What a mask is made for: where the parts over an item are, and where and how one of its layers lies there.</summary>
public readonly record struct BodyRigMaskKey(
    bool[]? Cover,
    bool[]? Holders,
    bool[]? Added,
    Vector2i Move,
    int Turn,
    bool Flip,
    Vector2 Scale,
    Vector2 LayerOffset,
    Vector2 LayerScale,
    Angle LayerRotation,
    Vector2i Size);
