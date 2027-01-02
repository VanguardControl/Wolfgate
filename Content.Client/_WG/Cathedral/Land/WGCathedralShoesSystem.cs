using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Sight;
using Robust.Client.GameObjects;

namespace Content.Client._WG.Cathedral.Land;

/// <summary>Picks the shoes of each heap by the tile it stands on, so that no two are alike and each is the same to everybody.</summary>
public sealed partial class WGCathedralShoesSystem : EntitySystem
{
    /// <summary>How grey the oldest of them are.</summary>
    private const float Dusty = 0.55f;

    [Dependency] private SpriteSystem _sprites = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGCathedralShoesComponent, ComponentStartup>(OnStartup);
    }

    private void OnStartup(Entity<WGCathedralShoesComponent> ent, ref ComponentStartup args)
    {
        if (ent.Comp.Kinds.Count == 0 || !TryComp<SpriteComponent>(ent, out var sprite))
            return;

        var at = Transform(ent).LocalPosition.Floored();
        for (var i = 0; _sprites.LayerExists((ent.Owner, sprite), i); i++)
        {
            var kind = (int) (WGCathedralSight.Share(at.X * 31 + i, at.Y) * ent.Comp.Kinds.Count);
            _sprites.LayerSetRsi((ent.Owner, sprite), i, ent.Comp.Kinds[kind], ent.Comp.State);
            var tone = MathHelper.Lerp(Dusty, 1f, WGCathedralSight.Share(at.X, at.Y * 31 + i));
            _sprites.LayerSetColor((ent.Owner, sprite), i, new Color(tone, tone, tone));
        }
    }
}
