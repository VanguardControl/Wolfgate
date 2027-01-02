using System.Linq;
using Content.Client._WG.Psionics.Wheel;
using Content.Shared._WG.Psionics.Progression;
using Robust.Shared.Console;

namespace Content.Client._WG.Psionics.Awakening;

/// <summary>Plays the awakening on this screen only, or one part of it, to look at it while changing its words.</summary>
public sealed partial class WGAwakeningCommand : LocalizedEntityCommands
{
    [Dependency] private WGAwakeningSystem _awakening = default!;
    [Dependency] private WGPsionicWheelSystem _wheel = default!;

    private static readonly string[] Parts = { "all", "ask", "sky", "second", "own", "alone" };

    public override string Command => "wg_awakening";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        var part = args.Length > 0 ? args[0].ToLowerInvariant() : "all";
        if (!Parts.Contains(part))
        {
            shell.WriteLine(Help);
            return;
        }

        var state = new WGPsionicChoiceState();
        var psion = _wheel.LocalPsion();
        var primary = psion?.Primary?.Id ?? WGAwakeningSky.Order[WGAwakeningSky.Kinesis].Id;
        var secondary = psion?.Secondary?.Id;
        var question = -1;
        switch (part)
        {
            case "all":
            case "ask":
                state.Ask = true;
                if (part == "ask")
                    question = args.Length > 1 && int.TryParse(args[1], out var asked) ? Math.Max(0, asked - 1) : 0;
                break;
            case "sky":
                question = 0;
                break;
            case "second":
                state.Step = WGPsionicPathStep.Second;
                question = 0;
                break;
            default:
                state.Step = WGPsionicPathStep.Own;
                state.Price = part == "alone" ? WGPsionicPathPrice.Rank : WGPsionicPathPrice.Guided;
                // One path looks different from two, so this shows both of them.
                if (part == "own")
                    secondary ??= WGAwakeningSky.Order.First(id => id.Id != primary).Id;
                question = 0;
                break;
        }

        foreach (var id in WGAwakeningSky.Order)
        {
            var own = id.Id == primary || id.Id == secondary;
            if (state.Step switch { WGPsionicPathStep.Own => own, WGPsionicPathStep.Second => id.Id != primary, _ => true })
                state.Disciplines.Add(id);
        }

        if (!_awakening.Rehearse(state, question))
            shell.WriteError(Loc.GetString("cmd-wg_awakening-no"));
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return args.Length switch
        {
            1 => CompletionResult.FromOptions(Parts),
            2 when args[0] == "ask" => CompletionResult.FromHint(Loc.GetString("cmd-wg_awakening-hint-ask")),
            _ => CompletionResult.Empty,
        };
    }
}
