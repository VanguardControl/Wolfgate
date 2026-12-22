using Content.Server.Popups;
using Content.Shared._WG.VerbHotkeys;
using Content.Shared.GameTicking;
using Content.Shared.Verbs;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.VerbHotkeys;

/// <summary>Holds verb hotkeys to their limits and runs the verb, logged as one picked from the menu.</summary>
public sealed partial class WGVerbHotkeySystem : SharedWGVerbHotkeySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private PopupSystem _popup = default!;

    /// <summary>How much sooner than the client's own wait a press may arrive, for uneven connections.</summary>
    private static readonly TimeSpan Slack = TimeSpan.FromSeconds(0.15);

    private readonly Dictionary<NetUserId, TimeSpan> _next = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _next.Clear());
    }

    protected override bool TryUse(ICommonSession session)
    {
        var now = _timing.RealTime;
        if (_next.TryGetValue(session.UserId, out var next) && now < next)
            return false;

        _next[session.UserId] = now + Cooldown - Slack;
        return true;
    }

    protected override void Run(EntityUid user, EntityUid target, Verb? verb, string name)
    {
        // The player's own client has run a client side verb already.
        if (verb is { ClientExclusive: true })
            return;

        if (verb == null)
        {
            _popup.PopupEntity(Loc.GetString("wg-verb-hotkey-none", ("verb", name)), target, user);
            return;
        }

        if (verb.ConfirmationPopup)
        {
            _popup.PopupEntity(Loc.GetString("wg-verb-hotkey-confirm", ("verb", verb.Text)), target, user);
            return;
        }

        Verbs.ExecuteVerb(verb, user, target);
    }
}
