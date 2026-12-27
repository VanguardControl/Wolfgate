using Content.Server.Chat.Systems;
using Content.Shared._Shitmed.Humanoid.Events;
using Content.Shared._WG.Proteans;
using Content.Shared.Chat.Prototypes;
using Content.Shared.Humanoid;
using Content.Shared.Interaction.Events;
using Content.Shared.Weapons.Melee.Events;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.Proteans;

/// <summary>
/// A Protean's looks: what its player picked in the creator, the same on everything split off it, the glitter of a shimmer
/// and which way the seed's light last went.
/// </summary>
public sealed partial class WGProteanLookSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;

    private static readonly ProtoId<EmotePrototype> ShimmerEmote = "WGShimmer";

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<WGProteanComponent, ProfileLoadFinishedEvent>(OnProfileLoaded);
        SubscribeLocalEvent<WGProteanComponent, EmoteEvent>(OnEmote);
        SubscribeLocalEvent<WGProteanComponent, ContactInteractionEvent>(OnContact);
        SubscribeLocalEvent<WGProteanComponent, MeleeAttackEvent>(OnMelee);
    }

    private void OnProfileLoaded(Entity<WGProteanComponent> ent, ref ProfileLoadFinishedEvent args)
    {
        if (args.Profile is not { } profile)
            return;

        if (profile.ProteanAccent is { } accent)
            ent.Comp.Accent = accent;
        ent.Comp.Puddle = profile.ProteanPuddle;
        ent.Comp.Look = profile.ProteanBody;
        Dirty(ent);
    }

    private void OnEmote(Entity<WGProteanComponent> ent, ref EmoteEvent args)
    {
        if (args.Emote.ID == ShimmerEmote)
            Shimmer(ent.AsNullable());
    }

    /// <summary>Touching something, or being touched, draws the light down the arm.</summary>
    private void OnContact(Entity<WGProteanComponent> ent, ref ContactInteractionEvent args)
    {
        Reach(ent);
    }

    private void OnMelee(Entity<WGProteanComponent> ent, ref MeleeAttackEvent args)
    {
        Reach(ent);
    }

    /// <summary>Sends the seed's light into the arm in use. Quick work is sent once each half of <see cref="WGProteanComponent.ReachTime"/>.</summary>
    private void Reach(Entity<WGProteanComponent> ent)
    {
        var until = _timing.CurTime + ent.Comp.ReachTime;
        if (until - ent.Comp.ReachUntil < ent.Comp.ReachTime / 2)
            return;

        ent.Comp.ReachUntil = until;
        Dirty(ent);
    }

    /// <summary>Draws something made of a Protean in its body colour, look and accent.</summary>
    public void Paint(EntityUid part, EntityUid protean)
    {
        var comp = EnsureComp<WGProteanPartComponent>(part);
        if (TryComp(protean, out HumanoidAppearanceComponent? humanoid))
            comp.Body = humanoid.SkinColor.WithAlpha(1f);

        if (TryComp(protean, out WGProteanComponent? look))
        {
            comp.Accent = look.Accent;
            comp.Look = look.Look;
        }

        Dirty(part, comp);
    }

    /// <summary>Makes the Protean glitter for a few seconds.</summary>
    public void Shimmer(Entity<WGProteanComponent?> ent)
    {
        if (!Resolve(ent, ref ent.Comp, false))
            return;

        ent.Comp.ShimmerUntil = _timing.CurTime + ent.Comp.ShimmerTime;
        Dirty(ent);
    }
}
