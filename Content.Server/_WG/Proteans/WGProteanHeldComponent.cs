namespace Content.Server._WG.Proteans;

/// <summary>
/// How long a Protean's seed has been kept from gathering itself by being inside something. It stays on the Protean, so
/// standing up, collapsing again or growing another seed doesn't start the count over.
/// </summary>
[RegisterComponent]
public sealed partial class WGProteanHeldComponent : Component
{
    /// <summary>Most waiting that being held can add within any <see cref="Window"/>.</summary>
    [DataField]
    public TimeSpan Limit = TimeSpan.FromMinutes(5);

    [DataField]
    public TimeSpan Window = TimeSpan.FromMinutes(30);

    /// <summary>When it was held, oldest first; game time. Not saved.</summary>
    [ViewVariables]
    public List<(TimeSpan Start, TimeSpan End)> Stretches = new();
}
