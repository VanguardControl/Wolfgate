using Content.Server._WG.Psionics.Response;
using Content.Server.Administration;
using Content.Server.EUI;
using Content.Shared._WG.Psionics.Response;
using Content.Shared.Administration;
using Robust.Shared.Console;

namespace Content.Server._WG.Psionics.Commands;

/// <summary>Opens the Esper panel for event staff.</summary>
[AdminCommand(AdminFlags.Fun)]
[AdminCommand(AdminFlags.Event)]
public sealed partial class WGFieldResponsePanelCommand : LocalizedEntityCommands
{
    [Dependency] private EuiManager _eui = default!;
    [Dependency] private WGFieldResponseSystem _responses = default!;

    public override string Command => WGFieldResponseCommands.Panel;

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (shell.Player is not { } player)
        {
            shell.WriteError(Loc.GetString("shell-cannot-run-command-from-server"));
            return;
        }

        _eui.OpenEui(new WGFieldResponseEui(_responses), player);
    }
}
