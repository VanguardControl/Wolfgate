using System.Linq;
using Content.Shared._WG.Proteans;
using Content.Shared.StatusEffectNew;
using Robust.Client.Player;
using Robust.Shared.Timing;

namespace Content.Client.UserInterface.Systems.Alerts.Controls;

public sealed partial class AlertControl
{
    /// <summary>What the traces alert says: each trace running on the player's body, what it does and for how long. Null for any other alert.</summary>
    private string? WgProteanTraces()
    {
        if (IoCManager.Resolve<IPlayerManager>().LocalEntity is not { } body
            || !_entityManager.TryGetComponent(body, out WGNanomassComponent? nanomass)
            || nanomass.TraceAlert.Id != Alert.ID)
            return null;

        var now = IoCManager.Resolve<IGameTiming>().CurTime;
        return string.Join("\n", _entityManager.System<StatusEffectsSystem>()
            .EnumerateStatusEffects<WGProteanTraceComponent>(body)
            .Where(trace => trace.Comp2 is { Name: not null, Description: not null })
            .Select(trace => Loc.GetString("wg-protean-traces-line",
                ("name", Loc.GetString(trace.Comp2.Name!.Value)),
                ("description", Loc.GetString(trace.Comp2.Description!.Value)),
                ("minutes", trace.Comp1.EndEffectTime is { } end ? (int) Math.Ceiling(Math.Max(0, (end - now).TotalMinutes)) : 0))));
    }
}
