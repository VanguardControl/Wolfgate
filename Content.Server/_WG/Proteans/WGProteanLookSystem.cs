using Content.Server.Chat.Systems;
using Content.Shared._Shitmed.Humanoid.Events;
using Content.Shared._WG.Proteans;
using Content.Shared.Chat.Prototypes;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.Proteans;

/// <summary>A Protean's looks: the accent colour and puddle picked in the creator, and the glitter of a shimmer.</summary>
public sealed partial class WGProteanLookSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;

    private static readonly ProtoId<EmotePrototype> ShimmerEmote = "WGShimmer";

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<WGProteanComponent, ProfileLoadFinishedEvent>(OnProfileLoaded);
        SubscribeLocalEvent<WGProteanComponent, EmoteEvent>(OnEmote);
    }

    private void OnProfileLoaded(Entity<WGProteanComponent> ent, ref ProfileLoadFinishedEvent args)
    {
        if (args.Profile is not { } profile)
            return;

        if (profile.ProteanAccent is { } accent)
            ent.Comp.Accent = accent;
        ent.Comp.Puddle = profile.ProteanPuddle;
        ent.Comp.Body = profile.ProteanBody;
        Dirty(ent);
    }

    private void OnEmote(Entity<WGProteanComponent> ent, ref EmoteEvent args)
    {
        if (args.Emote.ID == ShimmerEmote)
            Shimmer(ent.AsNullable());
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
