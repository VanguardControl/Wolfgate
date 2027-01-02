using System.Linq;
using Content.Server._WG.Psionics.Lab;
using Content.Server.Administration;
using Content.Shared._WG.Psionics;
using Content.Shared.Administration;
using Robust.Shared.Console;

namespace Content.Server._WG.Psionics.Commands;

/// <summary>Has the sensor floor nearest the storyteller write a word, light under nobody, or burn out a cell.</summary>
[AdminCommand(AdminFlags.Fun)]
[AdminCommand(AdminFlags.Event)]
public sealed partial class WGFloorCommand : LocalizedEntityCommands
{
    [Dependency] private WGLivingFloorSystem _floor = default!;

    private const int Range = 14;
    private static readonly string[] Verbs = { "write", "visit", "burn" };

    public override string Command => "wg_floor";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length == 0 || !Verbs.Contains(args[0]) || args[0] == "write" && args.Length < 2)
        {
            shell.WriteLine(Help);
            return;
        }

        if (shell.Player?.AttachedEntity is not { } user || _floor.Nearest(user, Range) is not { } near)
        {
            shell.WriteError(Loc.GetString("cmd-wg_floor-no-floor"));
            return;
        }

        var (done, problem) = args[0] switch
        {
            "write" => (_floor.Write(near.Grid, near.At, string.Join(' ', args.Skip(1)), WGPsionics.FieldBlue), "cmd-wg_floor-no-room"),
            "visit" => (_floor.Visit(near.Grid, near.At) != null, "cmd-wg_floor-no-room"),
            _ => (_floor.Burn(user) != null, "cmd-wg_floor-no-cell"),
        };
        if (done)
            shell.WriteLine(Loc.GetString("cmd-wg_floor-done"));
        else
            shell.WriteError(Loc.GetString(problem));
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return args.Length == 1
            ? CompletionResult.FromHintOptions(Verbs, Loc.GetString("cmd-wg_floor-hint"))
            : CompletionResult.Empty;
    }
}
