using System.Linq;
using Content.Server._WG.Psionics.Hooks;
using Content.Server._WG.Psionics.Response;
using Content.Server._WG.Psionics.Progression;
using Content.Server._WG.Psionics.Undertow;
using Content.Server.Administration;
using Content.Server.Administration.Logs;
using Content.Shared._WG.Psionics;
using Content.Shared.Administration;
using Content.Shared.Database;
using Robust.Server.Player;
using Robust.Shared.Console;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Psionics.Commands;

/// <summary>Makes, changes and reads psions from the console. the Esper panel does the same with buttons.</summary>
[AdminCommand(AdminFlags.Fun)]
[AdminCommand(AdminFlags.Event)]
public sealed partial class WGPsionCommand : LocalizedEntityCommands
{
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private WGPsionicsSystem _psionics = default!;
    [Dependency] private WGPsionicProgressionSystem _progression = default!;
    [Dependency] private WGFieldResponseSystem _responses = default!;
    [Dependency] private WGPsionicChatHooks _chat = default!;
    [Dependency] private WGPsionicDeepSystem _deep = default!;
    [Dependency] private WGPsionicShrineSystem _shrines = default!;
    [Dependency] private WGCoherencySystem _coherency = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;

    /// <summary>The longest the console will leave someone in the Deep.</summary>
    private const float MaxDeepSeconds = 300f;

    private static readonly string[] Verbs = { "info", "make", "remove", "holds", "keystone", "experience", "attention", "response", "deep", "awaken", "astral", "coherency", "burn" };
    private const string BurntOut = "out";
    private static readonly string[] Answers = { "headache", "nosebleed", "whisper", "vision", "silence", "still", "release" };

    public override string Command => "wg_psion";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length < 2)
        {
            shell.WriteLine(Help);
            return;
        }

        if (!_players.TryGetSessionByUsername(args[1], out var session) || session.AttachedEntity is not { } mob)
        {
            shell.WriteError(Loc.GetString("cmd-wg_psion-no-player", ("name", args[1])));
            return;
        }

        var verb = args[0].ToLowerInvariant();
        if (verb == "make")
        {
            Make(shell, mob, args);
            return;
        }

        if (verb == "deep")
        {
            Deep(shell, mob, args);
            return;
        }

        if (verb == "awaken")
        {
            _shrines.Awaken(mob);
            if (_psionics.IsPsion(mob))
                shell.WriteLine(Loc.GetString("cmd-wg_psion-awakened", ("name", args[1])));
            else
                shell.WriteError(Loc.GetString("cmd-wg_psion-synthetic", ("name", args[1])));
            return;
        }

        if (verb == "coherency")
        {
            Coherency(shell, mob, args);
            return;
        }

        if (!EntityManager.TryGetComponent<WGPsionComponent>(mob, out var psion))
        {
            shell.WriteError(Loc.GetString("cmd-wg_psion-not-psion", ("name", args[1])));
            return;
        }

        var ent = new Entity<WGPsionComponent>(mob, psion);
        switch (verb)
        {
            case "info":
                Info(shell, ent);
                break;
            case "remove":
                _psionics.RemovePsion(mob);
                shell.WriteLine(Loc.GetString("cmd-wg_psion-removed", ("name", args[1])));
                break;
            case "holds" when args.Length >= 3 && int.TryParse(args[2], out var holds):
                var debt = args.Length >= 4 && int.TryParse(args[3], out var parsed) ? parsed : 0;
                _psionics.SetHolds(ent, holds, debt);
                Info(shell, ent);
                break;
            case "burn" when args.Length >= 3 && (args[2] == BurntOut || int.TryParse(args[2], out _)):
                _psionics.SetBurn(ent, args[2] == BurntOut ? int.MaxValue : Math.Max(0, int.Parse(args[2])));
                shell.WriteLine(Loc.GetString("cmd-wg_psion-burnt", ("name", args[1])));
                break;
            case "keystone" when args.Length >= 3:
                var revoke = args.Length >= 4 && args[3].Equals("revoke", StringComparison.OrdinalIgnoreCase);
                var done = revoke ? _psionics.RevokeKeystone(ent, args[2]) : _psionics.GrantKeystone(ent, args[2]);
                shell.WriteLine(Loc.GetString(done ? "cmd-wg_psion-keystone-done" : "cmd-wg_psion-keystone-failed", ("keystone", args[2])));
                break;
            case "experience" when args.Length >= 3 && float.TryParse(args[2], out var experience):
                _progression.Grant(ent, experience);
                Info(shell, ent);
                break;
            case "attention" when args.Length >= 3 && float.TryParse(args[2], out var attention):
                _responses.SetAttention(ent, attention);
                Info(shell, ent);
                break;
            case "astral":
                var astral = args.Length < 3 || !args[2].Equals("off", StringComparison.OrdinalIgnoreCase);
                _psionics.SetAstral(ent, astral);
                shell.WriteLine(Loc.GetString(astral ? "cmd-wg_psion-astral-on" : "cmd-wg_psion-astral-off", ("name", args[1])));
                break;
            case "response" when args.Length >= 3:
                Answer(shell, ent, args[2].ToLowerInvariant());
                break;
            default:
                shell.WriteLine(Help);
                break;
        }
    }

    private void Make(IConsoleShell shell, EntityUid mob, string[] args)
    {
        var rank = 0;
        if (args.Length >= 3 && !int.TryParse(args[2], out rank))
        {
            shell.WriteLine(Help);
            return;
        }

        ProtoId<WGPsionicDisciplinePrototype>? primary = args.Length >= 4 ? args[3] : null;
        ProtoId<WGPsionicDisciplinePrototype>? secondary = args.Length >= 5 ? args[4] : null;
        if (primary != null && !_proto.HasIndex(primary.Value) || secondary != null && !_proto.HasIndex(secondary.Value))
        {
            shell.WriteError(Loc.GetString("cmd-wg_psion-no-discipline"));
            return;
        }

        var fresh = !_psionics.IsPsion(mob);
        if (_psionics.MakePsion(mob, rank, primary, secondary) is not { } made)
        {
            shell.WriteError(Loc.GetString("cmd-wg_psion-synthetic", ("name", args[1])));
            return;
        }

        Info(shell, made);
        if (fresh)
            _chat.Private(mob, Loc.GetString("wg-psionics-ways-woken"));
    }

    /// <summary>Shows the Coherency between two players' characters, or sets it.</summary>
    private void Coherency(IConsoleShell shell, EntityUid mob, string[] args)
    {
        if (args.Length < 3 || args.Length >= 4 && !float.TryParse(args[3], out _))
        {
            shell.WriteLine(Help);
            return;
        }

        if (!_players.TryGetSessionByUsername(args[2], out var session) || session.AttachedEntity is not { } other)
        {
            shell.WriteError(Loc.GetString("cmd-wg_psion-no-player", ("name", args[2])));
            return;
        }

        if (args.Length >= 4 && !_coherency.Set(mob, other, float.Parse(args[3])))
        {
            shell.WriteError(Loc.GetString("cmd-wg_psion-coherency-failed"));
            return;
        }

        shell.WriteLine(Loc.GetString("cmd-wg_psion-coherency", ("one", args[1]), ("other", args[2]),
            ("strength", MathF.Round(_coherency.Strength(mob, other), 1))));
    }

    /// <summary>Sends anyone, psion or not, to the Deep for a while. With no time, brings them back now.</summary>
    private void Deep(IConsoleShell shell, EntityUid mob, string[] args)
    {
        if (args.Length < 3 || !float.TryParse(args[2], out var seconds) || seconds <= 0f)
        {
            _deep.Recall(mob);
            shell.WriteLine(Loc.GetString("cmd-wg_psion-deep-back", ("name", args[1])));
            return;
        }

        seconds = Math.Min(seconds, MaxDeepSeconds);
        if (!_deep.Exile(mob, TimeSpan.FromSeconds(seconds)))
        {
            shell.WriteError(Loc.GetString("cmd-wg_psion-deep-failed", ("name", args[1])));
            return;
        }

        var by = shell.Player?.Name ?? "The server";
        _adminLog.Add(LogType.WGPsionics, LogImpact.Medium, $"{by} sent {EntityManager.ToPrettyString(mob):player} to the Deep for {seconds} s");
        shell.WriteLine(Loc.GetString("cmd-wg_psion-deep-sent", ("name", args[1]), ("seconds", seconds)));
    }

    private void Answer(IConsoleShell shell, Entity<WGPsionComponent> ent, string answer)
    {
        switch (answer)
        {
            case "headache":
                _responses.Headache(ent);
                break;
            case "nosebleed":
                _responses.Nosebleed(ent);
                break;
            case "whisper":
                _responses.Whisper(ent);
                break;
            case "vision":
                _responses.Answer(ent, WGFieldResponseSystem.EyesRung);
                break;
            case "silence":
                _responses.BeSilent(ent);
                break;
            case "still":
                _responses.Answer(ent, WGFieldResponseSystem.StillingRung);
                break;
            case "release":
                _responses.Release(ent);
                break;
            default:
                shell.WriteLine(Help);
                return;
        }

        shell.WriteLine(Loc.GetString("cmd-wg_psion-answered", ("answer", answer)));
    }

    private void Info(IConsoleShell shell, Entity<WGPsionComponent> ent)
    {
        var psion = ent.Comp;
        shell.WriteLine(Loc.GetString("cmd-wg_psion-info",
            ("entity", EntityManager.ToPrettyString(ent.Owner)),
            ("rank", psion.Rank),
            ("primary", psion.Primary?.Id ?? "-"),
            ("primaryDepth", psion.PrimaryDepth),
            ("secondary", psion.Secondary?.Id ?? "-"),
            ("secondaryDepth", psion.SecondaryDepth),
            ("holds", psion.Holds),
            ("capacity", _psionics.Capacity(psion)),
            ("debt", psion.Debt),
            ("field", psion.Field),
            ("quiet", psion.Quiet.ToString()),
            ("attention", MathF.Round(psion.Attention, 1)),
            ("experience", MathF.Round(psion.Experience, 1)),
            ("needed", _progression.Needed(psion)),
            ("powers", string.Join(", ", psion.Powers.Select(p => p.Id)))));
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        if (args.Length == 1)
            return CompletionResult.FromOptions(Verbs);

        if (args.Length == 2)
            return CompletionResult.FromHintOptions(CompletionHelper.SessionNames(players: _players), Loc.GetString("cmd-wg_psion-hint-player"));

        return (args[0].ToLowerInvariant(), args.Length) switch
        {
            ("make", 3) => CompletionResult.FromHint(Loc.GetString("cmd-wg_psion-hint-rank")),
            ("make", 4 or 5) => CompletionResult.FromHintOptions(CompletionHelper.PrototypeIDs<WGPsionicDisciplinePrototype>(), Loc.GetString("cmd-wg_psion-hint-discipline")),
            ("holds", 3) => CompletionResult.FromHint(Loc.GetString("cmd-wg_psion-hint-holds")),
            ("holds", 4) => CompletionResult.FromHint(Loc.GetString("cmd-wg_psion-hint-debt")),
            ("burn", 3) => CompletionResult.FromHintOptions(new[] { "0", "1", "2", "3", BurntOut }, Loc.GetString("cmd-wg_psion-hint-burn")),
            ("keystone", 3) => CompletionResult.FromHintOptions(
                _proto.EnumeratePrototypes<WGPsionicPowerPrototype>().Where(p => p.Page == WGPsionicPage.Keystone).Select(p => p.ID),
                Loc.GetString("cmd-wg_psion-hint-keystone")),
            ("keystone", 4) => CompletionResult.FromOptions(new[] { "grant", "revoke" }),
            ("experience", 3) => CompletionResult.FromHint(Loc.GetString("cmd-wg_psion-hint-experience")),
            ("attention", 3) => CompletionResult.FromHint(Loc.GetString("cmd-wg_psion-hint-attention")),
            ("response", 3) => CompletionResult.FromOptions(Answers),
            ("astral", 3) => CompletionResult.FromOptions(new[] { "on", "off" }),
            ("coherency", 3) => CompletionResult.FromHintOptions(CompletionHelper.SessionNames(players: _players), Loc.GetString("cmd-wg_psion-hint-player")),
            ("coherency", 4) => CompletionResult.FromHint(Loc.GetString("cmd-wg_psion-hint-coherency")),
            ("deep", 3) => CompletionResult.FromHint(Loc.GetString("cmd-wg_psion-hint-deep")),
            _ => CompletionResult.Empty,
        };
    }
}
