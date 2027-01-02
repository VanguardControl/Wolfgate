using System.Numerics;
using Content.Shared._WG.Psionics.Lab;
using Content.Shared.Buckle.Components;
using Robust.Client.Animations;
using Robust.Client.GameObjects;
using Robust.Shared.Map;
using DrawDepth = Content.Shared.DrawDepth.DrawDepth;

namespace Content.Client._WG.Psionics.Lab;

/// <summary>What one client keeps to draw a chamber: the shell behind the occupant, and where the canopy last stood.</summary>
[RegisterComponent]
public sealed partial class WGMeditationChamberLookComponent : Component
{
    public EntityUid? Back;
    public bool? Closed;
    public int? Depth;
}

/// <summary>
/// Draws somebody inside the chamber. The whole pod is one sprite until the bed is taken; then the well is drawn behind
/// the occupant by a second sprite, and the rim, the straps and the canopy go over them.
/// </summary>
public sealed partial class WGMeditationChamberSystem : SharedWGMeditationChamberSystem
{
    [Dependency] private AnimationPlayerSystem _animations = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    private const string Slide = "wg-chamber-canopy";
    private const string Back = "WGMeditationChamberBack";
    private static readonly TimeSpan SlideTime = TimeSpan.FromSeconds(0.42);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGMeditationChamberComponent, AppearanceChangeEvent>(OnAppearance);
        SubscribeLocalEvent<WGMeditationChamberLookComponent, AnimationCompletedEvent>(OnSlid);
        SubscribeLocalEvent<WGMeditationChamberLookComponent, ComponentShutdown>(OnShutdown);
    }

    private void OnAppearance(Entity<WGMeditationChamberComponent> ent, ref AppearanceChangeEvent args)
    {
        if (args.Sprite is not { } sprite)
            return;

        var look = EnsureComp<WGMeditationChamberLookComponent>(ent);
        Appearance.TryGetData<bool>(ent, StrapVisuals.State, out var taken, args.Component);
        Taken((ent, look, sprite), taken);

        Appearance.TryGetData<bool>(ent, WGChamberVisuals.Closed, out var closed, args.Component);
        if (look.Closed == closed)
            return;

        var first = look.Closed == null;
        look.Closed = closed;
        _animations.Stop(ent.Owner, Slide);
        if (first)
        {
            Rest((ent, sprite), closed);
            return;
        }

        _sprite.LayerSetVisible((ent, sprite), WGChamberLayers.Canopy, true);
        _animations.Play(ent.Owner, new Animation
        {
            Length = SlideTime,
            AnimationTracks =
            {
                new AnimationTrackSpriteFlick
                {
                    LayerKey = WGChamberLayers.Canopy,
                    KeyFrames = { new AnimationTrackSpriteFlick.KeyFrame(closed ? "canopy-closing" : "canopy-opening", 0f) },
                },
            },
        }, Slide);
    }

    private void Taken(Entity<WGMeditationChamberLookComponent, SpriteComponent> ent, bool taken)
    {
        var (uid, look, sprite) = ent;
        _sprite.LayerSetRsiState((uid, sprite), WGChamberLayers.Pod, taken ? "shell" : "open");
        _sprite.LayerSetVisible((uid, sprite), WGChamberLayers.Strap, taken);
        if (taken == (look.Back != null))
            return;

        if (!taken)
        {
            QueueDel(look.Back);
            look.Back = null;
            _sprite.SetDrawDepth((uid, sprite), look.Depth ?? (int) DrawDepth.Objects);
            return;
        }

        // Between the two, whatever depth a body is drawn at: standing, crawling or dead.
        look.Depth = sprite.DrawDepth;
        _sprite.SetDrawDepth((uid, sprite), (int) DrawDepth.OverMobs);
        look.Back = SpawnAttachedTo(Back, new EntityCoordinates(uid, Vector2.Zero));
    }

    private void Rest(Entity<SpriteComponent?> ent, bool closed)
    {
        _sprite.LayerSetRsiState(ent, WGChamberLayers.Canopy, "canopy");
        _sprite.LayerSetVisible(ent, WGChamberLayers.Canopy, closed);
    }

    private void OnSlid(Entity<WGMeditationChamberLookComponent> ent, ref AnimationCompletedEvent args)
    {
        if (args.Key == Slide && TryComp<SpriteComponent>(ent, out var sprite))
            Rest((ent, sprite), ent.Comp.Closed == true);
    }

    private void OnShutdown(Entity<WGMeditationChamberLookComponent> ent, ref ComponentShutdown args)
    {
        QueueDel(ent.Comp.Back);
    }
}
