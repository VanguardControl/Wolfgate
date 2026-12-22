using System.Linq;
using Content.Server.Administration;
using Content.Shared._WG.Proteans;
using Content.Shared.Administration;
using Robust.Shared.Console;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Proteans;

/// <summary>Staff control over one Protean in the round, by the Protean, its shape, seed or harness, or whoever wears it.</summary>
[AdminCommand(AdminFlags.Admin)]
public sealed partial class WGProteanStaffCommand : LocalizedEntityCommands
{
    [Dependency] private WGProteanStaffSystem _staff = default!;

    public override string Command => WGProteanStaffSystem.BodyCommand;

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length < 2
            || !TryEntity(args[0], out var target)
            || !Enum.TryParse(args[1], true, out WGProteanStaffAction action)
            || !Enum.IsDefined(action))
        {
            shell.WriteError(Loc.GetString("cmd-protean-invalid"));
            shell.WriteLine(Help);
            return;
        }

        var mass = 0f;
        EntityUid? host = null;
        if (action == WGProteanStaffAction.Mass && (args.Length < 3 || !float.TryParse(args[2], out mass)))
        {
            shell.WriteError(Loc.GetString("cmd-protean-needs-mass"));
            return;
        }

        if (action == WGProteanStaffAction.Ride)
        {
            if (args.Length < 3 || !TryEntity(args[2], out var body))
            {
                shell.WriteError(Loc.GetString("cmd-protean-needs-host"));
                return;
            }

            host = body;
        }

        var done = _staff.Do(shell.Player, action, target, mass, host);
        if (done)
            shell.WriteLine(_staff.ResultLine(action, true));
        else
            shell.WriteError(_staff.ResultLine(action, false));
    }

    private bool TryEntity(string text, out EntityUid uid)
    {
        uid = default;
        if (!NetEntity.TryParse(text, out var net) || !EntityManager.TryGetEntity(net, out var found))
            return false;

        uid = found.Value;
        return true;
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return args.Length switch
        {
            1 => CompletionResult.FromHintOptions(CompletionHelper.NetEntities(args[0], EntityManager), Loc.GetString("cmd-protean-hint-target")),
            2 => CompletionResult.FromHintOptions(Enum.GetValues<WGProteanStaffAction>().Select(WGProteanStaffSystem.Word), Loc.GetString("cmd-protean-hint-action")),
            3 => CompletionResult.FromHint(Loc.GetString("cmd-protean-hint-extra")),
            _ => CompletionResult.Empty,
        };
    }
}

/// <summary>Staff control over the bonded suit a character owns, whether its player is online or not.</summary>
[AdminCommand(AdminFlags.Admin)]
public sealed partial class WGBondedSuitStaffCommand : LocalizedEntityCommands
{
    [Dependency] private IPlayerLocator _locator = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private WGBondedSuitSystem _suits = default!;

    private const string SlotPrefix = "slot=";

    public override string Command => WGProteanStaffSystem.SuitCommand;

    public override async void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length < 2 || !Enum.TryParse(args[1], true, out WGBondedSuitStaffAction action) || !Enum.IsDefined(action))
        {
            shell.WriteError(Loc.GetString("cmd-bondedsuit-invalid"));
            shell.WriteLine(Help);
            return;
        }

        int? slot = null;
        var names = new List<string>();
        foreach (var arg in args.Skip(2))
        {
            if (!arg.StartsWith(SlotPrefix, StringComparison.OrdinalIgnoreCase))
            {
                names.Add(arg);
                continue;
            }

            if (!int.TryParse(arg[SlotPrefix.Length..], out var number))
            {
                shell.WriteError(Loc.GetString("cmd-bondedsuit-invalid"));
                return;
            }

            slot = number;
        }

        var plates = _suits.ParsePlates(string.Join(' ', names), out var unknown);
        if (unknown.Count > 0)
        {
            shell.WriteError(Loc.GetString("wg-protean-staff-plates-unknown", ("plates", string.Join(", ", unknown))));
            return;
        }

        if (await _locator.LookupIdByNameOrIdAsync(args[0]) is not { } located
            || await _suits.FindOwner(located.UserId, slot) is not { } owner)
        {
            shell.WriteError(Loc.GetString("cmd-bondedsuit-no-character"));
            return;
        }

        if (action != WGBondedSuitStaffAction.Show)
        {
            var done = await _suits.Staff(owner, action, plates, shell.Player?.Name ?? "The server console");
            shell.WriteLine(Loc.GetString(done ? "wg-protean-staff-suit-done" : "wg-protean-staff-suit-nothing"));
        }

        if (await _suits.Describe(owner) is { } line)
            shell.WriteLine(line);
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        if (args.Length == 1)
            return CompletionResult.FromHintOptions(CompletionHelper.SessionNames(), Loc.GetString("cmd-bondedsuit-hint-player"));
        if (args.Length == 2)
        {
            return CompletionResult.FromHintOptions(Enum.GetNames<WGBondedSuitStaffAction>().Select(name => name.ToLowerInvariant()),
                Loc.GetString("cmd-bondedsuit-hint-action"));
        }

        return _proto.TryIndex(WGBondedSuitRules.Shop, out var shop)
            ? CompletionResult.FromHintOptions(shop.Plates.Select(offer => offer.Pattern.Id).Append("all"), Loc.GetString("cmd-bondedsuit-hint-plates"))
            : CompletionResult.Empty;
    }
}
