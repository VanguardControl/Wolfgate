using System.Linq;
using Content.Server.Administration;
using Content.Shared.Administration;
using Robust.Shared.Console;

namespace Content.Server._WG.EntityCensus;

/// <summary>Prints the last count of who is on and what runs without them, or takes one on the spot with <c>now</c>.</summary>
[AdminCommand(AdminFlags.Debug)]
public sealed partial class WGPresenceCensusCommand : LocalizedEntityCommands
{
    [Dependency] private WGPresenceCensusSystem _census = default!;

    public override string Command => "wg_presence";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        var census = args.Contains("now") ? _census.TakeNow() : _census.Last;
        if (census == null)
        {
            shell.WriteLine(Loc.GetString("cmd-wg_presence-none"));
            return;
        }

        shell.WriteLine(Loc.GetString("cmd-wg_presence-time", ("time", census.Taken.ToString(@"hh\:mm\:ss"))));
        foreach (var line in WGPresenceCensusSystem.Describe(census))
        {
            shell.WriteLine(line);
        }
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return args.Length == 1
            ? CompletionResult.FromHintOptions(["now"], Loc.GetString("cmd-wg_presence-hint"))
            : CompletionResult.Empty;
    }
}
