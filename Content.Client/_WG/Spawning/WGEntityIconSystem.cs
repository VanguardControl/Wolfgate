using System.Numerics;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Utility;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.Spawning;

/// <summary>
/// One sprite layer of an entity's icon. <paramref name="Offset"/> and <paramref name="Scale"/> are in tiles, from the
/// entity's middle; <paramref name="State"/> is null for a plain texture.
/// </summary>
public readonly record struct WGEntityIconLayer(
    Texture Texture,
    RSI.State? State,
    SpriteComponent.DirectionOffset DirOffset,
    Color Color,
    Vector2 Offset,
    Vector2 Scale,
    Angle Rotation)
{
    /// <summary>The layer's box in tiles, before it is turned.</summary>
    public Box2 Box => Box2.CenteredAround(Offset, Texture.Size * Scale / EyeManager.PixelsPerMeter);

    /// <summary>
    /// The frame an entity at this rotation shows, and what is left to turn it by: a state with directions has its own
    /// frame for each, any other is turned.
    /// </summary>
    public (Texture Texture, Angle Turn) Frame(Angle rotation)
    {
        if (State == null || State.RsiDirections == RsiDirectionType.Dir1)
            return (Texture, rotation);

        var direction = rotation.ToRsiDirection(State.RsiDirections);
        return (State.GetFrame(direction.OffsetRsiDir(DirOffset), 0), rotation - direction.Convert().ToAngle());
    }
}

/// <summary>Every visible sprite layer of an entity prototype, back to front.</summary>
public sealed class WGEntityIcon(List<WGEntityIconLayer> layers)
{
    public readonly List<WGEntityIconLayer> Layers = layers;

    /// <summary>The box round every layer, in tiles from the entity's middle.</summary>
    public readonly Box2 Bounds = BoundsOf(layers);

    /// <summary>Draws the entity as it would stand at a position, turned by <paramref name="rotation"/>.</summary>
    public void Draw(DrawingHandleWorld handle, Vector2 position, Angle rotation, Color modulate)
    {
        foreach (var layer in Layers)
        {
            var (texture, turn) = layer.Frame(rotation);
            var centre = position + rotation.RotateVec(layer.Offset);
            var box = Box2.CenteredAround(centre, texture.Size * layer.Scale / EyeManager.PixelsPerMeter);
            handle.DrawTextureRect(texture, new Box2Rotated(box, turn + layer.Rotation, centre), layer.Color * modulate);
        }
    }

    private static Box2 BoundsOf(List<WGEntityIconLayer> layers)
    {
        if (layers.Count == 0)
            return Box2.CenteredAround(Vector2.Zero, Vector2.One);

        var bounds = layers[0].Box;
        foreach (var layer in layers)
        {
            bounds = bounds.Union(new Box2Rotated(layer.Box, layer.Rotation, layer.Offset).CalcBoundingBox());
        }

        return bounds;
    }
}

/// <summary>
/// Builds the icons of entity prototypes from all their sprite layers and keeps them. The engine's prototype icon is
/// one layer, which for an atmos device is only its pipe stub.
/// </summary>
public sealed partial class WGEntityIconSystem : EntitySystem
{
    [Dependency] private AppearanceSystem _appearance = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    private readonly Dictionary<string, WGEntityIcon> _icons = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);
    }

    /// <summary>The icon of an entity prototype, or null when there is no such prototype.</summary>
    public WGEntityIcon? Get(string id)
    {
        if (_icons.TryGetValue(id, out var icon))
            return icon;

        if (!_prototypes.TryIndex<EntityPrototype>(id, out var prototype))
            return null;

        return _icons[id] = new WGEntityIcon(Build(prototype));
    }

    private List<WGEntityIconLayer> Build(EntityPrototype prototype)
    {
        // An entity with an icon of its own, such as a smoothed wall, looks wrong layer by layer.
        if (prototype.TryComp(out IconComponent? icon, Factory) || !prototype.Components.ContainsKey("Sprite"))
            return Single(icon != null ? _sprite.GetIcon(icon) : _sprite.GetPrototypeIcon(prototype).Default);

        var layers = new List<WGEntityIconLayer>();
        var dummy = Spawn(prototype.ID, MapCoordinates.Nullspace);
        if (TryComp(dummy, out SpriteComponent? sprite))
        {
            _appearance.OnChangeData(dummy, sprite);
            for (var i = 0; _sprite.TryGetLayer((dummy, sprite), i, out var layer, false); i++)
            {
                if (!layer.Visible || layer.Blank)
                    continue;

                var state = layer.Texture == null ? layer.ActualState : null;
                var texture = layer.Texture ?? state?.GetFrame(RsiDirection.South.OffsetRsiDir(layer.DirOffset), 0);
                if (texture == null)
                    continue;

                layers.Add(new WGEntityIconLayer(
                    texture,
                    state,
                    layer.DirOffset,
                    layer.Color * sprite.Color,
                    sprite.Offset + sprite.Rotation.RotateVec(layer.Offset * sprite.Scale),
                    layer.Scale * sprite.Scale,
                    sprite.Rotation + layer.Rotation));
            }
        }

        Del(dummy);
        return layers.Count > 0 ? layers : Single(_sprite.GetPrototypeIcon(prototype).Default);
    }

    private static List<WGEntityIconLayer> Single(Texture texture)
    {
        return new List<WGEntityIconLayer>
        {
            new(texture, null, SpriteComponent.DirectionOffset.None, Color.White, Vector2.Zero, Vector2.One, Angle.Zero),
        };
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (args.WasModified<EntityPrototype>())
            _icons.Clear();
    }
}
