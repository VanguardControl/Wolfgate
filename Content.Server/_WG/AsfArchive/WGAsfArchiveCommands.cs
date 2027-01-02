using Content.Server.Administration;
using Content.Shared.Administration;
using Robust.Shared.Console;

namespace Content.Server._WG.AsfArchive;

/// <summary>Prints every report a player filed for the ASF archive, those still waiting with a number below zero.</summary>
[AdminCommand(AdminFlags.Moderator)]
public sealed partial class WGAsfArchiveCommand : LocalizedEntityCommands
{
    [Dependency] private ILogManager _log = default!;
    [Dependency] private IPlayerLocator _locator = default!;
    [Dependency] private WGAsfArchiveSystem _archive = default!;

    public override string Command => "asfarchive";

    public override async void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length != 1)
        {
            shell.WriteError(Help);
            return;
        }

        // Nothing above an async void catches for it.
        try
        {
            if (await _locator.LookupIdByNameOrIdAsync(args[0]) is not { } located)
            {
                shell.WriteError(Loc.GetString("cmd-asfarchive-unknown", ("player", args[0])));
                return;
            }

            var reports = await _archive.GetStaffReports(located.UserId);
            shell.WriteLine(Loc.GetString("cmd-asfarchive-header", ("player", located.Username), ("count", reports.Count)));
            foreach (var report in reports)
            {
                shell.WriteLine(Loc.GetString("cmd-asfarchive-report",
                    ("id", report.Id), ("character", report.Author), ("round", report.Round), ("time", report.Time.ToString("u")),
                    ("title", report.Title), ("text", report.Text)));
            }
        }
        catch (Exception e)
        {
            _log.GetSawmill("wg.asf_archive").Error($"asfarchive {args[0]} failed: {e}");
            shell.WriteError(Loc.GetString("cmd-asfarchive-failed"));
        }
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return args.Length == 1
            ? CompletionResult.FromHintOptions(CompletionHelper.SessionNames(), Loc.GetString("cmd-asfarchive-hint-player"))
            : CompletionResult.Empty;
    }
}

/// <summary>Deletes one report by its number, which <c>asfarchive</c> and the admin log give.</summary>
[AdminCommand(AdminFlags.Moderator)]
public sealed partial class WGAsfArchiveRemoveCommand : LocalizedEntityCommands
{
    [Dependency] private ILogManager _log = default!;
    [Dependency] private WGAsfArchiveSystem _archive = default!;

    public override string Command => "asfarchiveremove";

    public override async void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length != 1 || !int.TryParse(args[0], out var id))
        {
            shell.WriteError(Help);
            return;
        }

        try
        {
            var removed = await _archive.Remove(id, shell.Player?.Name ?? "Server");
            shell.WriteLine(Loc.GetString(removed ? "cmd-asfarchiveremove-done" : "cmd-asfarchiveremove-unknown", ("id", id)));
        }
        catch (Exception e)
        {
            _log.GetSawmill("wg.asf_archive").Error($"asfarchiveremove {id} failed: {e}");
            shell.WriteError(Loc.GetString("cmd-asfarchive-failed"));
        }
    }
}
