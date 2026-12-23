using Content.Shared._CE.ZLevels.Flight;
using Content.Shared._CE.ZLevels.Flight.Components;
using Content.Shared._WG.Perch;
using Content.Shared.Toggleable;
using Robust.Shared.GameStates;

namespace Content.Shared._WG.RaceHarpy.Perch;

/// <summary>Lands on tall things out of the air, and takes off from them without the usual wind-up.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGSkyPercherComponent : Component
{
    /// <summary>How close the perch has to be, in tiles.</summary>
    [DataField]
    public float Reach = 1.2f;
}

/// <summary>Raised on a perched Harpy that used its flight action.</summary>
[ByRefEvent]
public readonly record struct WGPerchTakeOffEvent;

/// <summary>Turns the flight action into a take-off at once for someone on a perch. Shared, so that no wind-up is predicted.</summary>
public sealed partial class WGSkyPercherSystem : EntitySystem
{
    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGSkyPercherComponent, ToggleActionEvent>(OnToggle, before: [typeof(CESharedZFlightSystem)]);
    }

    private void OnToggle(Entity<WGSkyPercherComponent> ent, ref ToggleActionEvent args)
    {
        if (args.Handled || !HasComp<WGPerchedComponent>(ent)
            || !TryComp<CEControllableFlightComponent>(ent, out var flight) || args.Action.Owner != flight.ZLevelToggleActionEntity)
            return;

        args.Handled = true;
        var ev = new WGPerchTakeOffEvent();
        RaiseLocalEvent(ent, ref ev);
    }
}