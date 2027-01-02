using System.Globalization;
using Robust.Shared.Console;

namespace Content.Client._WG.Psionics.Breach;

/// <summary>Plays the overdraw flash on this screen only, to look at it. A number slows it down that many times.</summary>
public sealed partial class WGPsionicBreachCommand : LocalizedEntityCommands
{
    [Dependency] private WGPsionicBreachSystem _breach = default!;

    public override string Command => "wg_psion_flash";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        var slow = 1f;
        if (args.Length > 0 && float.TryParse(args[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var asked))
            slow = Math.Clamp(asked, 1f, 40f);
        _breach.Play(slow);
    }
}
