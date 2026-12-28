using Content.Shared.Research.Components;
using Content.Shared.Research.Systems;
using Content.Shared.UserInterface;
using Robust.Shared.Network;

namespace Content.Shared._WG.Blueprints;

/// <summary>
/// Has the R&amp;D console open the Codex window while hunts are in force, and the points research window otherwise. Both sides
/// keep the key, so opening the window is predicted right.
/// </summary>
public sealed partial class WGBlueprintConsoleSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedResearchSystem _research = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGBlueprintLocatorComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<WGHuntingModeChangedEvent>(OnModeChanged);
    }

    private void OnStartup(Entity<WGBlueprintLocatorComponent> ent, ref ComponentStartup args)
    {
        SetWindow(ent);
    }

    private void OnModeChanged(ref WGHuntingModeChangedEvent args)
    {
        var query = AllEntityQuery<WGBlueprintLocatorComponent>();
        while (query.MoveNext(out var uid, out _))
        {
            SetWindow(uid);
            // The server closes the window for everyone; a client only learns of it.
            if (_net.IsClient)
                continue;

            _ui.CloseUi(uid, WGBlueprintLocatorUiKey.Key);
            _ui.CloseUi(uid, ResearchConsoleUiKey.Key);
        }
    }

    private void SetWindow(EntityUid console)
    {
        if (TryComp<ActivatableUIComponent>(console, out var window))
            window.Key = _research.WGHunting ? WGBlueprintLocatorUiKey.Key : ResearchConsoleUiKey.Key;
    }
}
