using Content.Shared._WG.Proteans;
using Content.Shared.Chat;
using Robust.Shared.Random;

namespace Content.Server._WG.Proteans;

/// <summary>
/// A kept Protean's voice: it answers what happens to it mostly with sounding emotes (squish, bubble, pop, a sigh or a
/// gasp), and now and then one short fixed line. Each kind of reaction has its own cooldown, any two are a short gap
/// apart, and lines are rarer still.
/// </summary>
public sealed partial class WGProteanKeptSystem
{
    /// <summary>How many recent reactions are kept for admins and tests.</summary>
    private const int RecentCount = 10;

    /// <summary>
    /// Reacts unless this kind fired recently or another just did; <paramref name="force"/> skips both, for collapsing.
    /// </summary>
    public void React(Entity<WGProteanKeptComponent> ent, WGProteanKeptReaction reaction, bool force = false)
    {
        var now = _timing.CurTime;
        if (!force
            && (now < ent.Comp.NextReaction
                || ent.Comp.NextOfKind.TryGetValue(reaction, out var next) && now < next))
            return;

        ent.Comp.NextReaction = now + ent.Comp.ReactionGap;
        ent.Comp.NextOfKind[reaction] = now + ent.Comp.ReactionCooldown;
        ent.Comp.Recent.Add(reaction);
        if (ent.Comp.Recent.Count > RecentCount)
            ent.Comp.Recent.RemoveAt(0);

        if (ent.Comp.Emotes.TryGetValue(reaction, out var emotes) && emotes.Count > 0)
        {
            _chat.TryEmoteWithChat(ent, _random.Pick(emotes).Id, ChatTransmitRange.Normal,
                hideLog: true, ignoreActionBlocker: true, forceEmote: true);
        }

        // Collapsed, it has nothing to speak with.
        if (now >= ent.Comp.NextBark
            && !HasComp<WGProteanDormantComponent>(ent)
            && ent.Comp.Barks.TryGetValue(reaction, out var barks) && barks.Count > 0
            && _random.Prob(ent.Comp.BarkChance))
        {
            ent.Comp.NextBark = now + ent.Comp.BarkCooldown;
            _chat.TrySendInGameICMessage(ent, Loc.GetString(_random.Pick(barks)), InGameICChatType.Speak,
                ChatTransmitRange.Normal, hideLog: true, ignoreActionBlocker: true);
        }

        var ev = new WGProteanKeptReactedEvent(reaction);
        RaiseLocalEvent(ent, ref ev);
    }
}
