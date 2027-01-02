using Robust.Client.GameObjects;

namespace Content.Client._WG.Cathedral.Laws;

/// <summary>On a light of the Shard once anything has changed it: what it is by itself, and all that is asked of it now.</summary>
[RegisterComponent, Access(typeof(WGShardLightSystem))]
public sealed partial class WGShardLightComponent : Component
{
    /// <summary>Its own colour and strength, taken before anything changed them.</summary>
    public Color Color;
    public float Energy;

    /// <summary>The feast's colour for it; black puts it out.</summary>
    public Color? Feast;

    /// <summary>The share of its strength it burns at while the alarm holds, or 0 while it is out.</summary>
    public float? Red;

    /// <summary>Its colour as it is sung, and how far it has turned to that.</summary>
    public Color Sung;
    public float Turned;

    /// <summary>How far it has turned white, for whoever it shows the way.</summary>
    public float White;

    /// <summary>The share of its strength it has while the bell is struck.</summary>
    public float Dip = 1f;
}

/// <summary>Combines the feast's, the alarm's and the song's colour for each of the Shard's lights.</summary>
public sealed partial class WGShardLightSystem : EntitySystem
{
    /// <summary>Every lamp's light while the alarm holds.</summary>
    private static readonly Color Alarm = Color.FromHex("#C22A18");

    [Dependency] private PointLightSystem _lights = default!;

    /// <summary>Gives a light the feast's colour, puts it out with black, or takes that off it again.</summary>
    public void SetFeast(Entity<PointLightComponent> light, Color? color)
    {
        var own = Own(light);
        if (own.Comp1.Feast == color)
            return;

        own.Comp1.Feast = color;
        Show(own);
    }

    /// <summary>Turns a light red and to a share of its strength, or takes that off it again.</summary>
    public void SetRed(Entity<PointLightComponent> light, float? share)
    {
        var own = Own(light);
        if (own.Comp1.Red == share)
            return;

        own.Comp1.Red = share;
        Show(own);
    }

    /// <summary>Turns a light so far to its colour as it is sung.</summary>
    public void SetSung(Entity<PointLightComponent> light, Color color, float turned)
    {
        var own = Own(light);
        if (own.Comp1.Sung == color && own.Comp1.Turned.Equals(turned))
            return;

        (own.Comp1.Sung, own.Comp1.Turned) = (color, turned);
        Show(own);
    }

    /// <summary>Turns a light so far to white.</summary>
    public void SetWhite(Entity<PointLightComponent> light, float turned)
    {
        var own = Own(light);
        if (own.Comp1.White.Equals(turned))
            return;

        own.Comp1.White = turned;
        Show(own);
    }

    /// <summary>Has a light burn at a share of its strength, whatever else is asked of it.</summary>
    public void SetDip(Entity<PointLightComponent> light, float share)
    {
        var own = Own(light);
        if (own.Comp1.Dip.Equals(share))
            return;

        own.Comp1.Dip = share;
        Show(own);
    }

    private Entity<WGShardLightComponent, PointLightComponent> Own(Entity<PointLightComponent> light)
    {
        if (TryComp<WGShardLightComponent>(light, out var own))
            return (light, own, light);

        own = AddComp<WGShardLightComponent>(light);
        (own.Color, own.Energy) = (light.Comp.Color, light.Comp.Energy);
        return (light, own, light);
    }

    private void Show(Entity<WGShardLightComponent, PointLightComponent> light)
    {
        var (uid, own, comp) = light;
        var color = own.Feast is { } feast && feast != Color.Black ? feast : own.Color;
        if (own.Red != null)
            color = Alarm;
        else if (own.Turned > 0f)
            color = Color.InterpolateBetween(color, own.Sung, own.Turned);
        if (own.White > 0f && own.Red == null)
            color = Color.InterpolateBetween(color, Color.White, own.White);

        _lights.SetColor(uid, color, comp);
        _lights.SetEnergy(uid, own.Feast == Color.Black ? 0f : own.Energy * (own.Red ?? 1f) * own.Dip, comp);
    }
}
