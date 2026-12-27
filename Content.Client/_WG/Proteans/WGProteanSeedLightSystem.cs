using System.Numerics;
using Content.Client._WG.BodyRig;
using Content.Client.UserInterface.Systems.Chat;
using Content.Shared._WG.Modsuits.Components;
using Content.Shared._WG.Proteans;
using Content.Shared.CCVar;
using Content.Shared.Chat;
using Content.Shared.Chat.TypingIndicator;
using Content.Shared.Hands.Components;
using Content.Shared.Inventory;
using Content.Shared.Stealth.Components;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._WG.Proteans;

/// <summary>
/// The seed's light, in the Protean's accent colour: in its chest at rest, in its head to speak and in the arm it uses. Worn,
/// it is on its host's back and faintly at their chest. Something split off a Protean has its own in one place.
/// </summary>
public sealed partial class WGProteanSeedLightSystem : EntitySystem
{
    [Dependency] private AppearanceSystem _appearance = default!;
    [Dependency] private BodyRigSystem _bodies = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;
    [Dependency] private PointLightSystem _lights = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    private static readonly SpriteSpecifier.Rsi Glow = new(new ResPath("/Textures/_WG/Proteans/light.rsi"), "glow");
    private static readonly SpriteSpecifier.Rsi Core = new(new ResPath("/Textures/_WG/Proteans/light.rsi"), "core");

    /// <summary>How long the light stays in the head after speaking or typing.</summary>
    private static readonly TimeSpan SpeakTime = TimeSpan.FromSeconds(2);

    /// <summary>How much of the light shows through clothes and plates.</summary>
    private const float Covered = 0.5f;

    /// <summary>How much larger it is on a host's back.</summary>
    private const float BackSize = 1.2f;

    /// <summary>How quickly it eases to its next place; higher is quicker.</summary>
    private const float Ease = 9f;

    private const float LightRadius = 1.3f;
    private const float LightEnergy = 0.6f;

    private readonly List<EntityUid> _gone = new();
    private bool _still;
    private uint _frame;

    private enum Spot : byte
    {
        Chest,
        Head,
        LeftArm,
        RightArm,
    }

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<WGProteanSeedLightComponent, ComponentShutdown>(OnShutdown);
        Subs.CVar(_cfg, CCVars.ReducedMotion, still => _still = still, true);
        _ui.GetUIController<ChatUIController>().MessageAdded += OnHeard;
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _ui.GetUIController<ChatUIController>().MessageAdded -= OnHeard;
    }

    private void OnHeard(ChatMessage message)
    {
        if (message.Channel is ChatChannel.Local or ChatChannel.Whisper
            && GetEntity(message.SenderEntity) is { Valid: true } uid
            && HasComp<WGProteanComponent>(uid))
            EnsureComp<WGProteanSeedLightComponent>(uid).HeadUntil = _timing.CurTime + SpeakTime;
    }

    private void OnShutdown(Entity<WGProteanSeedLightComponent> ent, ref ComponentShutdown args)
    {
        PutOut(ent.Comp);
        if (TerminatingOrDeleted(ent) || !TryComp(ent, out SpriteComponent? sprite))
            return;

        _sprite.RemoveLayer((ent, sprite), WGProteanSeedLightLayers.Glow, false);
        _sprite.RemoveLayer((ent, sprite), WGProteanSeedLightLayers.Core, false);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        _frame++;
        var bodies = EntityQueryEnumerator<WGProteanComponent, SpriteComponent>();
        while (bodies.MoveNext(out var uid, out var protean, out var sprite))
        {
            var light = EnsureComp<WGProteanSeedLightComponent>(uid);
            var facing = _bodies.FacingOf(uid, sprite);
            var spot = SpotOf(uid, protean, light);
            Show((uid, sprite), light, protean.Accent, Place(spot, facing), IsBare(uid, spot, facing) ? 1f : Covered, 1f, facing, frameTime);
        }

        var harnesses = EntityQueryEnumerator<WGProteanHarnessComponent, ModSuitComponent>();
        while (harnesses.MoveNext(out _, out var harness, out var suit))
        {
            if (suit.Wearer is { } wearer && harness.Protean is { } protean && wearer != protean)
                ShowWorn(wearer, protean, frameTime);
        }

        var plates = EntityQueryEnumerator<WGProteanPlateGrowthComponent>();
        while (plates.MoveNext(out _, out var plate))
        {
            if (plate.Preview)
                ShowWorn(plate.Wearer, plate.Protean, frameTime);
        }

        var parts = EntityQueryEnumerator<WGProteanPartComponent, SpriteComponent>();
        while (parts.MoveNext(out var uid, out var part, out var sprite))
        {
            if (part.Light is { } place)
                Show((uid, sprite), EnsureComp<WGProteanSeedLightComponent>(uid), part.Accent, place, 1f, 1f, Direction.South, frameTime);
        }

        _gone.Clear();
        var lights = EntityQueryEnumerator<WGProteanSeedLightComponent>();
        while (lights.MoveNext(out var uid, out var light))
        {
            if (light.Seen != _frame)
                _gone.Add(uid);
        }

        foreach (var uid in _gone)
        {
            RemComp<WGProteanSeedLightComponent>(uid);
        }
    }

    /// <summary>The light of a Protean on its host's back. One that has collapsed in its harness shows none.</summary>
    private void ShowWorn(EntityUid wearer, EntityUid protean, float frameTime)
    {
        if (!TryComp(protean, out WGProteanComponent? look) || HasComp<WGProteanDormantComponent>(protean) || !TryComp(wearer, out SpriteComponent? sprite))
            return;

        var light = EnsureComp<WGProteanSeedLightComponent>(wearer);
        if (light.Seen == _frame)
            return;

        var facing = _bodies.FacingOf(wearer, sprite);
        var back = facing == Direction.North;
        Show((wearer, sprite), light, look.Accent, Place(Spot.Chest, facing), back ? 1f : Covered, back ? BackSize : 1f, facing, frameTime);
    }

    private Spot SpotOf(EntityUid uid, WGProteanComponent protean, WGProteanSeedLightComponent light)
    {
        var now = _timing.CurTime;
        if (TryComp(uid, out AppearanceComponent? appearance)
            && _appearance.TryGetData<TypingIndicatorState>(uid, TypingIndicatorVisuals.State, out var typing, appearance)
            && typing == TypingIndicatorState.Typing)
            light.HeadUntil = now + SpeakTime;

        if (now < light.HeadUntil)
            return Spot.Head;

        if (now >= protean.ReachUntil)
            return Spot.Chest;

        return CompOrNull<HandsComponent>(uid)?.ActiveHand?.Location == HandLocation.Left ? Spot.LeftArm : Spot.RightArm;
    }

    /// <summary>
    /// Where a place on the body is in each facing, in pixels from the sprite's top left. Halves are the edges between pixels,
    /// which the middle of the light sits on.
    /// </summary>
    private static Vector2 Place(Spot spot, Direction facing)
    {
        return (spot, facing) switch
        {
            (Spot.Head, Direction.East) => new Vector2(16.5f, 6.5f),
            (Spot.Head, Direction.West) => new Vector2(14.5f, 6.5f),
            (Spot.Head, _) => new Vector2(15.5f, 6.5f),
            (Spot.LeftArm or Spot.RightArm, Direction.East) => new Vector2(17.5f, 17.5f),
            (Spot.LeftArm or Spot.RightArm, Direction.West) => new Vector2(13.5f, 17.5f),
            (Spot.LeftArm, Direction.North) or (Spot.RightArm, Direction.South) => new Vector2(9.5f, 17.5f),
            (Spot.LeftArm or Spot.RightArm, _) => new Vector2(21.5f, 17.5f),
            (_, Direction.East) => new Vector2(16.5f, 14.5f),
            (_, Direction.West) => new Vector2(14.5f, 14.5f),
            _ => new Vector2(15.5f, 14.5f),
        };
    }

    /// <summary>Whether nothing is worn over that place. The weave is the Protean's own skin.</summary>
    private bool IsBare(EntityUid uid, Spot spot, Direction facing)
    {
        if (spot == Spot.Head)
            return !_inventory.TryGetSlotEntity(uid, "head", out _) && !_inventory.TryGetSlotEntity(uid, "mask", out _);

        // Its harness is on its back.
        if (spot == Spot.Chest && facing == Direction.North && _inventory.TryGetSlotEntity(uid, "back", out _))
            return false;

        return !_inventory.TryGetSlotEntity(uid, "outerClothing", out _)
               && (!_inventory.TryGetSlotEntity(uid, "jumpsuit", out var suit) || HasComp<WGProteanWeaveComponent>(suit));
    }

    private void Show(Entity<SpriteComponent> ent, WGProteanSeedLightComponent light, Color accent, Vector2 place, float strength, float size, Direction facing, float frameTime)
    {
        // A turn or a first look has nowhere to ease from.
        if (_still || light.Seen == 0 || light.Facing != facing || (place - light.Place).LengthSquared() < 0.01f)
            light.Place = place;
        else
            light.Place += (place - light.Place) * (1f - MathF.Exp(-Ease * frameTime));

        light.Facing = facing;
        light.Seen = _frame;

        var pulse = _still ? 0.9f : 0.72f + 0.28f * MathF.Sin((float) (_timing.RealTime.TotalSeconds % 3600) * 1.7f);
        var sprite = new Entity<SpriteComponent?>(ent, ent.Comp);
        var offset = new Vector2(light.Place.X - 15.5f, 15.5f - light.Place.Y) / EyeManager.PixelsPerMeter;
        Draw(sprite, WGProteanSeedLightLayers.Glow, Glow, accent.WithAlpha(strength * pulse), offset, size);
        Draw(sprite, WGProteanSeedLightLayers.Core, Core, Color.InterpolateBetween(accent, Color.White, 0.75f).WithAlpha(strength * pulse), offset, size);
        Shine(ent, light, accent);
    }

    private void Draw(Entity<SpriteComponent?> sprite, WGProteanSeedLightLayers key, SpriteSpecifier.Rsi art, Color colour, Vector2 offset, float size)
    {
        if (!_sprite.LayerMapTryGet(sprite, key, out var index, false))
        {
            index = _sprite.AddLayer(sprite, art);
            _sprite.LayerMapSet(sprite, key, index);
            sprite.Comp!.LayerSetShader(index, SpriteSystem.UnshadedId.Id);
        }

        _sprite.LayerSetColor(sprite, index, colour);
        _sprite.LayerSetOffset(sprite, index, offset);
        _sprite.LayerSetScale(sprite, index, new Vector2(size));
    }

    /// <summary>A small light in the world, on an entity of this client's own. Whatever hides the body puts it out.</summary>
    private void Shine(Entity<SpriteComponent> ent, WGProteanSeedLightComponent light, Color accent)
    {
        if (IsClientSide(ent)
            || !ent.Comp.Visible
            || ent.Comp.ContainerOccluded
            || Transform(ent).MapID == MapId.Nullspace
            || HasComp<StealthComponent>(ent))
        {
            PutOut(light);
            return;
        }

        if (light.Light is not { } lamp || TerminatingOrDeleted(lamp))
        {
            lamp = SpawnAttachedTo(null, new EntityCoordinates(ent, Vector2.Zero));
            light.Light = lamp;
            var point = _lights.EnsureLight(lamp);
            _lights.SetCastShadows(lamp, false, point);
            _lights.SetRadius(lamp, LightRadius, point);
            _lights.SetEnergy(lamp, LightEnergy, point);
        }

        _lights.SetColor(lamp, accent);
    }

    private void PutOut(WGProteanSeedLightComponent light)
    {
        if (light.Light is { } lamp && !TerminatingOrDeleted(lamp))
            QueueDel(lamp);

        light.Light = null;
    }
}

/// <summary>On anything the seed's light is drawn on: where it is now, and the light it gives.</summary>
[RegisterComponent]
public sealed partial class WGProteanSeedLightComponent : Component
{
    /// <summary>Where it is, in pixels from the sprite's top left.</summary>
    [ViewVariables]
    public Vector2 Place;

    [ViewVariables]
    public Direction Facing;

    /// <summary>The light is in the head until then.</summary>
    [ViewVariables]
    public TimeSpan HeadUntil;

    /// <summary>The frame it was last drawn in; 0 before the first.</summary>
    [ViewVariables]
    public uint Seen;

    /// <summary>This client's own entity with the point light.</summary>
    [ViewVariables]
    public EntityUid? Light;
}

public enum WGProteanSeedLightLayers : byte
{
    Glow,
    Core,
}
