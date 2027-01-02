using Content.Shared.DoAfter;
using Content.Shared.Movement.Systems;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Cathedral.Procession;

/// <summary>An icon of the Sultan's with a lamp before it, carried down the Shard's roads. While the lamp burns her hymn is sung.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGSultanIconComponent : Component
{
    /// <summary>Its lamp burns, and it sings.</summary>
    [DataField, AutoNetworkedField]
    public bool Lit;

    /// <summary>It has been broken, and never sings again.</summary>
    [DataField, AutoNetworkedField]
    public bool Broken;

    /// <summary>The hurt it takes to break it.</summary>
    [DataField]
    public float Breaks = 150f;

    /// <summary>Seconds it takes to light.</summary>
    [DataField]
    public float LightTime = 3f;
}

/// <summary>What an icon looks like.</summary>
[Serializable, NetSerializable]
public enum WGSultanIconVisuals : byte
{
    Lit,
}

/// <summary>Somebody has held a flame to the lamp for long enough.</summary>
[Serializable, NetSerializable]
public sealed partial class WGLightIconDoAfterEvent : SimpleDoAfterEvent;

/// <summary>On one of the Choir who is within the Sultan's hymn on the Shard: they walk through it as through water.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGHymnSlowedComponent : Component
{
    /// <summary>What is left of their speed.</summary>
    public const float Speed = 0.85f;
}

/// <summary>Slows those of the Choir who walk into the Sultan's hymn.</summary>
public sealed partial class WGHymnSlowedSystem : EntitySystem
{
    [Dependency] private MovementSpeedModifierSystem _speed = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGHymnSlowedComponent, ComponentStartup>((uid, _, _) => _speed.RefreshMovementSpeedModifiers(uid));
        SubscribeLocalEvent<WGHymnSlowedComponent, ComponentRemove>((uid, _, _) => _speed.RefreshMovementSpeedModifiers(uid));
        SubscribeLocalEvent<WGHymnSlowedComponent, RefreshMovementSpeedModifiersEvent>(OnRefresh);
    }

    private void OnRefresh(Entity<WGHymnSlowedComponent> ent, ref RefreshMovementSpeedModifiersEvent args)
    {
        // As it is taken away it no longer counts.
        if (ent.Comp.LifeStage <= ComponentLifeStage.Running)
            args.ModifySpeed(WGHymnSlowedComponent.Speed, WGHymnSlowedComponent.Speed);
    }
}
