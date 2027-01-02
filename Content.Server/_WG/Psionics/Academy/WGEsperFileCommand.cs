using System.Linq;
using Content.Server._WG.SideServer;
using Content.Server.Administration;
using Content.Server.Administration.Logs;
using Content.Shared._WG.Psionics.Academy;
using Content.Shared.Administration;
using Content.Shared.Database;
using Robust.Server.Player;
using Robust.Shared.Console;

namespace Content.Server._WG.Psionics.Academy;

/// <summary>Reads an Esper's file, or writes and clears it for a story or a test. Everybody else uses Lab Control.</summary>
[AdminCommand(AdminFlags.Fun)]
[AdminCommand(AdminFlags.Event)]
public sealed partial class WGEsperFileCommand : LocalizedEntityCommands
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private WGEsperRegisterSystem _register = default!;
    [Dependency] private WGSideServerManager _side = default!;

    private static readonly string[] Verbs = { "show", "see", "entry", "forget" };

    public override string Command => "wg_esper_file";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length < 2)
        {
            shell.WriteLine(Help);
            return;
        }

        if (!_players.TryGetSessionByUsername(args[1], out var session) || session.AttachedEntity is not { } mob
            || _register.Character(mob) is not { } character)
        {
            shell.WriteError(Loc.GetString("cmd-wg_esper_file-no-character", ("name", args[1])));
            return;
        }

        switch (args[0].ToLowerInvariant())
        {
            case "show":
                break;
            case var _ when _side.IsSide:
                shell.WriteError(Loc.GetString("wg-side-only-main"));
                return;
            case "see" when args.Length >= 3 && Enum.TryParse<WGEsperProof>(args[2], true, out var proof) && proof != WGEsperProof.Pin:
                _register.Saw(mob, proof);
                _adminLog.Add(LogType.WGPsionics, LogImpact.Medium, $"{shell.Player?.Name ?? "The console"} put {proof} on the Esper file of {EntityManager.ToPrettyString(mob):player}");
                break;
            case "entry":
                // It reads as though whoever signed had written it. Nobody signs for an Astral, so that one is from Arxum.
                var signer = _register.Find(character)?.Signer;
                var entry = WGEsperCertificates.Written(string.Join(' ', args[2..]));
                var by = entry == string.Empty ? string.Empty : string.IsNullOrEmpty(signer) ? Loc.GetString("cmd-wg_esper_file-arxum") : signer;
                if (_register.Write(character, entry, by))
                    _adminLog.Add(LogType.WGPsionics, LogImpact.Medium, $"{shell.Player?.Name ?? "The console"} wrote in the certificate of {EntityManager.ToPrettyString(mob):player}: {entry}");
                break;
            case "forget":
                _register.Forget(character);
                _adminLog.Add(LogType.WGPsionics, LogImpact.Medium, $"{shell.Player?.Name ?? "The console"} took {EntityManager.ToPrettyString(mob):player} off the Espers' register");
                break;
            default:
                shell.WriteLine(Help);
                return;
        }

        shell.WriteLine(_register.Find(character) is { } file
            ? Loc.GetString("cmd-wg_esper_file-file",
                ("number", WGEsperCertificates.Number(file.Number)), ("name", file.Name),
                ("certificate", Loc.GetString(WGEsperCertificates.Key(file.Certificate))),
                ("seen", file.Seen.Count == 0 ? "-" : string.Join(", ", file.Seen.Keys.Order())),
                ("entry", file.Entry == string.Empty ? "-" : file.Entry.Replace('\n', ' ')))
            : Loc.GetString("cmd-wg_esper_file-none", ("name", args[1])));
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return args.Length switch
        {
            1 => CompletionResult.FromOptions(Verbs),
            2 => CompletionResult.FromHintOptions(CompletionHelper.SessionNames(players: _players), Loc.GetString("cmd-wg_psion-hint-player")),
            >= 3 when args[0] == "entry" => CompletionResult.FromHint(Loc.GetString("cmd-wg_esper_file-hint-entry")),
            3 when args[0] == "see" => CompletionResult.FromOptions(Enum.GetNames<WGEsperProof>().Where(p => p != nameof(WGEsperProof.Pin))),
            _ => CompletionResult.Empty,
        };
    }
}
