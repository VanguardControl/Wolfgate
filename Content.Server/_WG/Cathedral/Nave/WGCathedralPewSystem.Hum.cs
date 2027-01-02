using Content.Server._WG.Cathedral.News;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.Nave;
using Content.Shared.Actions;
using Content.Shared.Chat.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Cathedral.Nave;

/// <summary>The button to come in with, for whoever is in the nave. It counts down to their turn, and is ready for as long as the tune is theirs.</summary>
public sealed partial class WGCathedralPewSystem
{
    private static readonly EntProtoId HumAction = "WGActionCathedralHum";
    private static readonly ProtoId<EmotePrototype> Hum = "WGHum";

    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private WGCathedralNewsSystem _news = default!;

    private void InitializeHum()
    {
        SubscribeLocalEvent<WGNaveVisitorComponent, WGCathedralHumActionEvent>(OnHum);
        SubscribeLocalEvent<WGNaveVisitorComponent, ComponentShutdown>((Entity<WGNaveVisitorComponent> ent, ref ComponentShutdown _) => _actions.RemoveAction(ent.Comp.Action));
    }

    /// <summary>It counts whether or not they have a voice that can be heard.</summary>
    private void OnHum(Entity<WGNaveVisitorComponent> ent, ref WGCathedralHumActionEvent args)
    {
        if (args.Handled || !TryComp<WGCathedralVisitorComponent>(ent, out var visitor))
            return;

        args.Handled = true;
        _chat.TryEmoteWithChat(ent, Hum);
        _news.ComesIn((ent, visitor));
    }

    /// <summary>Gives somebody the button, and has it count down to the next time that the tune is theirs.</summary>
    private void Ready(Entity<WGNaveVisitorComponent> visitor, TimeSpan now)
    {
        var comp = visitor.Comp;
        if (comp.Action == null)
            _actions.AddAction(visitor, ref comp.Action, HumAction);

        var (from, to) = WGCathedralBreath.NextTurn(comp.Part, now);
        // They have come in with this one already.
        if (from <= now && comp.Hummed == WGCathedralBreath.Count(now))
            from = WGCathedralBreath.NextTurn(comp.Part, to).From;

        if (comp.Ready == from)
            return;

        comp.Ready = from;
        if (from > now)
            _actions.SetCooldown(comp.Action, now, from);
    }
}
