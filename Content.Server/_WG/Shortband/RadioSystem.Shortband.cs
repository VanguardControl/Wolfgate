using Content.Shared._WG.Shortband;
using Content.Shared.Radio;
using Content.Shared.Shuttles.Components;
using Robust.Shared.Map.Components;

namespace Content.Server.Radio.EntitySystems;

public sealed partial class RadioSystem
{
    /// <summary>Captures the speaker's grid name before radio transforms can change the source.</summary>
    private string? WgShortbandLink(EntityUid speaker, RadioChannelPrototype channel)
    {
        if (channel.ID != "Traffic")
            return null;

        var grid = HasComp<MapGridComponent>(speaker) ? speaker : Transform(speaker).GridUid;
        var name = grid is { } uid &&
                   (!TryComp<IFFComponent>(uid, out var iff) ||
                    (iff.Flags & (IFFFlags.HideLabel | IFFFlags.Hide | IFFFlags.HideLabelAlways)) == 0)
            ? Name(uid)
            : null;
        return WGShortbandOrigin.Link(name);
    }

    /// <summary>Places the origin after the channel label in either language variant.</summary>
    private static string WgShortbandChannel(string channel, string? link) =>
        link == null ? channel : $"{channel} {link}";
}
