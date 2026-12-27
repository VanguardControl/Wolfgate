using System.Numerics;
using Content.Client.Sprite;
using Content.Shared._WG.Proteans;
using Robust.Client.GameObjects;

namespace Content.Client._WG.Proteans;

/// <summary>Draws a hungry Protean a little smaller and a full one a little larger, on top of its own height and width.</summary>
public sealed partial class WGProteanSizeSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;

    public override void Initialize()
    {
        base.Initialize();

        // An appearance update may have put the character's own size back this frame.
        UpdatesAfter.Add(typeof(AppearanceSystem));
        UpdatesAfter.Add(typeof(ScaleVisualsSystem));
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        var query = EntityQueryEnumerator<WGNanomassComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out var nanomass, out var sprite))
        {
            var size = EnsureComp<WGProteanSizeComponent>(uid);

            // Anyone else who scales the sprite sets the size this one is worked out from.
            if (sprite.Scale != size.Drawn)
                size.Own = sprite.Scale;

            var scale = size.Own * WGProteanSystem.SizeAt(nanomass.Girth * WGNanomassComponent.GirthStep);
            if (sprite.Scale != scale)
                _sprite.SetScale((uid, sprite), scale);

            size.Drawn = sprite.Scale;
        }
    }
}

/// <summary>How large a Protean is without its mass counted, and how large it was last drawn.</summary>
[RegisterComponent]
public sealed partial class WGProteanSizeComponent : Component
{
    [ViewVariables]
    public Vector2 Own = Vector2.One;

    [ViewVariables]
    public Vector2 Drawn;
}
