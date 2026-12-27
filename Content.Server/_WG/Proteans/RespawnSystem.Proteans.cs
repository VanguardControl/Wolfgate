using Content.Server.Polymorph.Components;
using Content.Shared._WG.Proteans;
using Content.Shared.Mind;
using Robust.Shared.Network;

namespace Content.Server._Corvax.Respawn;

/// <summary>
/// The wait a Protean's collapse starts. It never dies, so collapsing into its seed starts the timer a death would,
/// and the player being back on their feet clears it. A timer something else set, running or not, is left alone.
/// </summary>
public sealed partial class RespawnSystem
{
    [Dependency] private SharedMindSystem _wgMind = default!;

    /// <summary>The wait each player's last collapse started, and the body that collapsed.</summary>
    private readonly Dictionary<NetUserId, (EntityUid Body, TimeSpan Until)> _wgCollapses = new();

    /// <summary>Starts the wait for whoever owns the body, unless they are waiting already or their last one was for cryosleep.</summary>
    public void WGCollapsed(EntityUid body)
    {
        if (!_wgMind.TryGetMind(body, out _, out var mind) || mind.UserId is not { } user)
            return;

        var data = GetRespawnData(user);
        if (data.LastCryoSleep != null || data.RespawnTime > _timing.CurTime)
            return;

        SetRespawnTime(user, ref data, _timing.CurTime + TimeSpan.FromSeconds(_respawnTime));
        _wgCollapses[user] = (body, data.RespawnTime);
    }

    /// <summary>
    /// Clears the wait the body's collapse started, once its player is in it: a ghost still looking around when the
    /// body stands up would otherwise respawn at once.
    /// </summary>
    public void WGStoodUp(EntityUid body)
    {
        if (!_player.TryGetSessionByEntity(body, out var session)
            || !_wgCollapses.TryGetValue(session.UserId, out var collapse)
            || collapse.Body != body)
            return;

        _wgCollapses.Remove(session.UserId);
        var data = GetRespawnData(session.UserId);
        if (data.RespawnTime == collapse.Until)
            SetRespawnTime(session.UserId, ref data, TimeSpan.Zero);
    }

    /// <summary>
    /// Whether a mind is only moving between a Protean and another shape of it. That started a wait each time, which a
    /// collapse soon after would then have been let off with.
    /// </summary>
    private bool WGChangesShape(EntityUid from, EntityUid? to)
    {
        return to is { } next
               && (HasComp<WGProteanComponent>(from) && TryComp(next, out PolymorphedEntityComponent? became) && became.Parent == from
                   || HasComp<WGProteanComponent>(next) && TryComp(from, out PolymorphedEntityComponent? was) && was.Parent == next);
    }

    /// <summary>Whether the wait this player is on, or has sat out, is the one this body's collapse started.</summary>
    private bool WGWaitsOnCollapse(NetUserId user, EntityUid body)
    {
        return _wgCollapses.TryGetValue(user, out var collapse)
               && collapse.Body == body
               && GetRespawnData(user).RespawnTime == collapse.Until;
    }
}
