using Content.Server.Destructible;
using Content.Shared._WG.RaceChitinid;
using Content.Shared.Destructible;
using Content.Shared.Humanoid;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Physics.Events;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceChitinid.Moult;

/// <summary>The shell left behind by a moult. It stands where it was left until anyone touches or walks into it.</summary>
public sealed partial class WGEmptyShellSystem : EntitySystem
{
    [Dependency] private DestructibleSystem _destructible = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    /// <summary>How much darker than the body the shell is.</summary>
    private const float Shade = 0.55f;

    private static readonly SoundSpecifier Break = new SoundPathSpecifier("/Audio/Effects/snap.ogg");

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGEmptyShellComponent, InteractHandEvent>(OnTouched);
        SubscribeLocalEvent<WGEmptyShellComponent, InteractUsingEvent>(OnProdded);
        SubscribeLocalEvent<WGEmptyShellComponent, StartCollideEvent>(OnWalkedInto);
        SubscribeLocalEvent<WGEmptyShellComponent, DestructionEventArgs>(OnBroken);
    }

    /// <summary>Leaves a body's shell where it stands, facing the way it faces.</summary>
    public EntityUid Leave(EntityUid maker, EntProtoId prototype)
    {
        var shell = SpawnAtPosition(prototype, Transform(maker).Coordinates);
        _transform.SetWorldRotation(shell, _transform.GetWorldRotation(maker));

        var empty = EnsureComp<WGEmptyShellComponent>(shell);
        empty.Maker = maker;
        if (TryComp<HumanoidAppearanceComponent>(maker, out var humanoid))
        {
            var skin = humanoid.SkinColor;
            empty.Color = new Color(skin.R * Shade, skin.G * Shade, skin.B * Shade);
            empty.Female = humanoid.Sex == Sex.Female;
        }

        Dirty(shell, empty);
        return shell;
    }

    private void OnTouched(Entity<WGEmptyShellComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        FallApart(ent);
    }

    private void OnProdded(Entity<WGEmptyShellComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        FallApart(ent);
    }

    private void OnWalkedInto(Entity<WGEmptyShellComponent> ent, ref StartCollideEvent args)
    {
        if (args.OtherEntity != ent.Comp.Maker && HasComp<MobStateComponent>(args.OtherEntity))
            FallApart(ent);
    }

    private void FallApart(EntityUid shell)
    {
        if (!TerminatingOrDeleted(shell) && !EntityManager.IsQueuedForDeletion(shell))
            _destructible.DestroyEntity(shell);
    }

    private void OnBroken(Entity<WGEmptyShellComponent> ent, ref DestructionEventArgs args)
    {
        var spot = Transform(ent).Coordinates;
        _audio.PlayPvs(Break, spot);
        _popup.PopupCoordinates(Loc.GetString("wg-chitinid-shell-breaks"), spot);
    }
}
