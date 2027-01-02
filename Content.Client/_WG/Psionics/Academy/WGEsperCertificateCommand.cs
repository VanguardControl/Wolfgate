using System.Linq;
using Content.Client.Lobby;
using Content.Shared._WG.Psionics.Academy;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Preferences;
using Robust.Client.UserInterface;
using Robust.Shared.Console;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.Psionics.Academy;

/// <summary>Opens a certificate on this screen only, made out to the player's own character, to look at it while changing its words.</summary>
public sealed partial class WGEsperCertificateCommand : LocalizedCommands
{
    [Dependency] private IClientPreferencesManager _preferences = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IUserInterfaceManager _interface = default!;
    [Dependency] private MarkingManager _markings = default!;

    private const string Withdrawn = "withdrawn", Write = "write";

    private static readonly string[] Certificates = Enum.GetValues<WGEsperCertificate>()
        .Where(c => c != WGEsperCertificate.None)
        .Select(c => c.ToString().ToLowerInvariant())
        .ToArray();

    public override string Command => "wg_certificate";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        var asked = args.Length > 0 ? args[0].ToLowerInvariant() : Certificates[0];
        var state = args.Length > 1 ? args[1].ToLowerInvariant() : string.Empty;
        if (!Certificates.Contains(asked) || state is not ("" or Withdrawn or Write))
        {
            shell.WriteLine(Help);
            return;
        }

        var page = Sample(Enum.Parse<WGEsperCertificate>(asked, true), state == Withdrawn);
        var window = new WGEsperCertificateWindow();
        window.OnWritten += text =>
        {
            page.Entry = WGEsperCertificates.Written(text);
            window.Show(page, false);
        };
        window.OpenCentered();

        // The console it was typed in keeps the keyboard, or the key that closes it would be written in the card.
        var console = _interface.KeyboardFocused;
        window.Show(page, state == Write);
        console?.GrabKeyboardFocus();
    }

    /// <summary>A certificate as it would be printed today, for a certificate with everything the lab has to see for it.</summary>
    private WGEsperCertificateState Sample(WGEsperCertificate certificate, bool withdrawn)
    {
        var profile = _preferences.Preferences?.SelectedCharacter as HumanoidCharacterProfile;
        var today = WGEsperCertificates.Day(DateTime.UtcNow);
        var handler = Loc.GetString("cmd-wg_certificate-handler");
        return new WGEsperCertificateState
        {
            Name = profile?.Name ?? Loc.GetString("cmd-wg_certificate-name"),
            Species = profile != null && _prototypes.TryIndex<SpeciesPrototype>(profile.Species, out var species) ? Loc.GetString(species.Name) : string.Empty,
            Number = 1,
            Certificate = certificate,
            Seen = Enum.GetValues<WGEsperCertificate>()
                .Where(c => c <= certificate)
                .SelectMany(WGEsperCertificates.Needs)
                .Select(proof => new WGEsperSeen(proof, today))
                .ToList(),
            Signer = certificate == WGEsperCertificate.Astral ? string.Empty : handler,
            Signed = today,
            Entry = Loc.GetString("cmd-wg_certificate-entry"),
            EntryBy = handler,
            Withdrawn = withdrawn
                ? Loc.GetString("wg-esper-certificate-withdrawn-by", ("day", today), ("handler", handler), ("envoy", Loc.GetString("cmd-wg_certificate-envoy")))
                : string.Empty,
            Portrait = profile == null ? null : WGEsperPortrait.Of(profile, _markings),
        };
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return args.Length switch
        {
            1 => CompletionResult.FromOptions(Certificates),
            2 => CompletionResult.FromOptions(new[] { Withdrawn, Write }),
            _ => CompletionResult.Empty,
        };
    }
}
