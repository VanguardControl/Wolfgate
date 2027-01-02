using System.Globalization;
using Content.Server.Administration;
using Content.Shared.Administration;
using Robust.Shared.Console;

namespace Content.Server._WG.Noise;

/// <summary>Reads the noise ledger where the admin stands, or makes a noise there, for tuning.</summary>
[AdminCommand(AdminFlags.Debug)]
public sealed partial class WGNoiseCommand : LocalizedEntityCommands
{
    [Dependency] private WGNoiseSystem _noise = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    public override string Command => "wg_noise";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (shell.Player?.AttachedEntity is not { } mob)
        {
            shell.WriteError(Loc.GetString("cmd-wg_noise-no-body"));
            return;
        }

        var at = _transform.GetMapCoordinates(mob);
        if (args.Length == 0)
        {
            var (impulse, steady) = _noise.Read(at);
            shell.WriteLine(Loc.GetString("cmd-wg_noise-read",
                ("total", Math.Round(_noise.LoudnessAt(at), 2)),
                ("impulse", Math.Round(impulse, 2)),
                ("steady", Math.Round(steady, 2)),
                ("vacuum", _noise.InVacuum(mob))));
            return;
        }

        if (args.Length != 2
            || !float.TryParse(args[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var strength)
            || !float.TryParse(args[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var range)
            || !float.IsFinite(strength)
            || !float.IsFinite(range))
        {
            shell.WriteLine(Help);
            return;
        }

        _noise.Make(at, range, WGNoiseKind.Device, strength, mob);
        shell.WriteLine(Loc.GetString("cmd-wg_noise-made", ("strength", strength), ("range", range)));
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return args.Length switch
        {
            1 => CompletionResult.FromHint(Loc.GetString("cmd-wg_noise-hint-strength")),
            2 => CompletionResult.FromHint(Loc.GetString("cmd-wg_noise-hint-range")),
            _ => CompletionResult.Empty,
        };
    }
}
