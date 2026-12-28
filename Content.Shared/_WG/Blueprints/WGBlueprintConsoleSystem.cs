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
        SubscribeLocalEvent<WGBlueprintLocatorComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGBlueprintLocatorComponent, BeforeActivatableUIOpenEvent>(OnBeforeOpen);
        SubscribeLocalEvent<WGHuntingModeChangedEvent>(OnModeChanged);
    }

    private void OnStartup(Entity<WGBlueprintLocatorComponent> ent, ref ComponentStartup args)
    {
        SetWindow(ent);
    }

    private void OnMapInit(Entity<WGBlueprintLocatorComponent> ent, ref MapInitEvent args)
    {
        SetWindow(ent);
    }

    /// <summary>A console of a saved ship comes back with the window it was saved with, and past map init.</summary>
    private void OnBeforeOpen(Entity<WGBlueprintLocatorComponent> ent, ref BeforeActivatableUIOpenEvent args)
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
        // On a map that is being edited it would be saved into the map. A client saves nothing.
        if (_net.IsServer && LifeStage(console) < EntityLifeStage.MapInitialized)
            return;

        if (TryComp<ActivatableUIComponent>(console, out var window))
            window.Key = _research.WGHunting ? WGBlueprintLocatorUiKey.Key : ResearchConsoleUiKey.Key;
    }
}
