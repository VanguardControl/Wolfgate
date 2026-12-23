using Content.Shared._Impstation.Thaven;
using Content.Shared._WG.Traits.Effects;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.RaceThaven.Moods;

/// <summary>Gives a Thaven a Mood that was picked with the character.</summary>
public sealed partial class WGChosenMoodEffect : BaseTraitEffect
{
    [DataField(required: true)]
    public ProtoId<ThavenMoodPrototype> Mood;

    public override void Apply(TraitEffectContext ctx)
    {
        var ev = new WGMoodChosenEvent(Mood);
        ctx.EntMan.EventBus.RaiseLocalEvent(ctx.Player, ref ev);
    }
}

/// <summary>Raised on a body whose character chose this Mood.</summary>
[ByRefEvent]
public readonly record struct WGMoodChosenEvent(ProtoId<ThavenMoodPrototype> Mood);
