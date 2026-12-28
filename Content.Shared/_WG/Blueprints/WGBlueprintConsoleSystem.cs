using Content.Shared.Research.Components;
using Content.Shared.UserInterface;
using Robust.Shared.Configuration;

namespace Content.Shared._WG.Blueprints;

/// <summary>Has the R&amp;D console open the Codex window while hunts are in force, and the points research window otherwise.</summary>
public sealed partial class WGBlueprintConsoleSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGBlueprintLocatorComponent, ComponentStartup>(OnStartup);
        Subs.CVar(_cfg, WGBlueprintCVars.Active, _ => SwitchAll());
    }

    private void OnStartup(Entity<WGBlueprintLocatorComponent> ent, ref ComponentStartup args)
    {
        SetWindow(ent);
    }

    private void SwitchAll()
    {
        var query = AllEntityQuery<WGBlueprintLocatorComponent>();
        while (query.MoveNext(out var uid, out _))
        {
            SetWindow(uid);
            _ui.CloseUi(uid, WGBlueprintLocatorUiKey.Key);
            _ui.CloseUi(uid, ResearchConsoleUiKey.Key);
        }
    }

    private void SetWindow(EntityUid console)
    {
        if (TryComp<ActivatableUIComponent>(console, out var window))
            window.Key = _cfg.GetCVar(WGBlueprintCVars.Active) ? WGBlueprintLocatorUiKey.Key : ResearchConsoleUiKey.Key;
    }
}
