using Content.Shared._WG.Modsuits.Components;
using Content.Shared._WG.Proteans;
using Content.Shared.Chat;
using Content.Shared.Verbs;
using Robust.Shared.Random;
using Robust.Shared.Utility;

namespace Content.Server._WG.Proteans;

/// <summary>
/// A bonded Protean's voice: it answers what happens to it mostly with sounding emotes (squish, bubble, pop, a sigh or a
/// gasp), and now and then one short fixed line. Each kind of reaction has its own cooldown, any two are a short gap
/// apart, and lines are rarer still. Neglect dulls it: starved twice, it only sighs or gasps to itself and hardly speaks.
/// Its wearer can hush it.
/// </summary>
public sealed partial class WGProteanBondedSystem
{
    /// <summary>How many recent reactions are kept for admins and tests.</summary>
    private const int RecentCount = 10;

    /// <summary>Starvations after which it answers only some of those who reach for it.</summary>
    private const int ShyNeglect = 1;

    /// <summary>Starvations after which it turns in on itself.</summary>
    private const int WithdrawnNeglect = 2;

    /// <summary>Times the Protean has starved, as its harness counts them.</summary>
    private int Neglect(Entity<WGProteanBondedComponent> ent)
    {
        return CompOrNull<WGProteanBondedHarnessComponent>(ent.Comp.Harness)?.NeglectCollapses ?? 0;
    }

    /// <summary>
    /// Reacts unless this kind fired recently or another just did; <paramref name="force"/> skips both, for collapsing.
    /// Hushed, it ignores idling, vacuum and hits, and answers a reach without a sound. Returns whether it reacted.
    /// </summary>
    public bool React(Entity<WGProteanBondedComponent> ent, WGProteanBondedReaction reaction, bool force = false)
    {
        if (ent.Comp.Hushed && reaction is WGProteanBondedReaction.Idle or WGProteanBondedReaction.Vacuum or WGProteanBondedReaction.WearerHurt)
            return false;

        var now = _timing.CurTime;
        if (!force
            && (now < ent.Comp.NextReaction
                || ent.Comp.NextOfKind.TryGetValue(reaction, out var next) && now < next))
            return false;

        ent.Comp.NextReaction = now + ent.Comp.ReactionGap;
        ent.Comp.NextOfKind[reaction] = now + ent.Comp.ReactionCooldown;
        ent.Comp.Recent.Add(reaction);
        if (ent.Comp.Recent.Count > RecentCount)
            ent.Comp.Recent.RemoveAt(0);

        var silent = ent.Comp.Hushed && reaction == WGProteanBondedReaction.Reached;
        var withdrawn = Neglect(ent) >= WithdrawnNeglect;
        ent.Comp.LastEmote = null;
        ent.Comp.LastBark = null;
        var emotes = withdrawn && reaction == WGProteanBondedReaction.Idle
            ? ent.Comp.WithdrawnIdle
            : ent.Comp.Emotes.GetValueOrDefault(reaction);
        if (!silent && emotes is { Count: > 0 })
        {
            var emote = _random.Pick(emotes);
            ent.Comp.LastEmote = emote;
            _chat.TryEmoteWithChat(ent, emote.Id, ChatTransmitRange.Normal,
                hideLog: true, ignoreActionBlocker: true, forceEmote: true);
        }

        // Collapsed, it has nothing to speak with.
        if (!silent
            && now >= ent.Comp.NextBark
            && !HasComp<WGProteanDormantComponent>(ent)
            && ent.Comp.Barks.TryGetValue(reaction, out var barks) && barks.Count > 0
            && _random.Prob(withdrawn ? ent.Comp.WithdrawnBarkChance : ent.Comp.BarkChance))
        {
            var bark = _random.Pick(barks);
            ent.Comp.NextBark = now + ent.Comp.BarkCooldown;
            ent.Comp.LastBark = bark;
            _chat.TrySendInGameICMessage(ent, Loc.GetString(bark), InGameICChatType.Speak,
                ChatTransmitRange.Normal, hideLog: true, ignoreActionBlocker: true);
        }

        var ev = new WGProteanBondedReactedEvent(reaction);
        RaiseLocalEvent(ent, ref ev);
        return true;
    }

    /// <summary>The wearer quiets it, or lets it speak again.</summary>
    private void AddHushVerb(Entity<WGProteanBondedHarnessComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        var user = args.User;
        if (CompOrNull<ModSuitComponent>(ent)?.Wearer != user || !CanReach(ent, user, out var mob))
            return;

        var hushed = mob.Comp.Hushed;
        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString(hushed ? "wg-protean-bonded-unhush-verb" : "wg-protean-bonded-hush-verb"),
            Icon = new SpriteSpecifier.Texture(new ResPath(hushed
                ? "/Textures/Interface/VerbIcons/unlock.svg.192dpi.png"
                : "/Textures/Interface/VerbIcons/lock.svg.192dpi.png")),
            Act = () =>
            {
                mob.Comp.Hushed = !hushed;
                _popup.PopupEntity(Loc.GetString(hushed ? "wg-protean-bonded-unhushed" : "wg-protean-bonded-hushed"), user, user);
            },
        });
    }
}
