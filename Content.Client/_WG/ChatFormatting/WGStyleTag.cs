using Content.Client.Stylesheets;
using Content.Shared._WG.ChatFormatting;
using Content.Shared.CCVar;
using Robust.Client.UserInterface.RichText;
using Robust.Shared.Configuration;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._WG.ChatFormatting;

/// <summary>
/// A tag's styles ready to draw: each character's style, and the colour it has while nothing moves, or null for one with
/// no colour of its own.
/// </summary>
public sealed record WGDrawnStyles(WGCharStyle[] Styles, Color?[] Colors);

/// <summary>
/// Draws the styling a player gave their words, as this client's settings allow. The settings are read as the text is
/// drawn, so changing one changes the lines already in the chat.
/// </summary>
public sealed partial class WGStyleTag : IMarkupTagHandler
{
    /// <summary>How many tags' styles are kept between frames.</summary>
    private const int CacheSize = 512;

    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;

    private readonly Dictionary<(string Runs, bool Brighten), WGDrawnStyles> _read = new();

    public string Name => WGChatStyleWire.TagName;

    public void PushDrawContext(MarkupNode node, MarkupDrawingContext context)
    {
        // Every push has its pop, so a tag that draws nothing pushes the font it found.
        var font = context.Font.Peek();
        var mode = (WGChatStyleMode) _cfg.GetCVar(WGChatStyleCVars.Shown);
        if (mode == WGChatStyleMode.Off || node.Value.StringValue is not { } runs)
        {
            context.Font.Push(font);
            return;
        }

        float? time = mode == WGChatStyleMode.ColorsOnly || _cfg.GetCVar(CCVars.ReducedMotion)
            ? null
            : (float) (_timing.RealTime.TotalSeconds % 3600);
        var brighten = _cfg.GetCVar(WGChatStyleCVars.Brighten);
        context.Font.Push(new WGStyleFont(font, Styles(runs, brighten), context.Color, time, brighten));
    }

    public void PopDrawContext(MarkupNode node, MarkupDrawingContext context)
    {
        context.Font.Pop();
    }

    private WGDrawnStyles Styles(string runs, bool brighten)
    {
        if (_read.TryGetValue((runs, brighten), out var styles))
            return styles;

        if (_read.Count >= CacheSize)
            _read.Clear();

        styles = Read(runs, brighten);
        _read[(runs, brighten)] = styles;
        return styles;
    }

    /// <summary>A tag's styles and still colours, the dark ones lightened when asked for.</summary>
    public static WGDrawnStyles Read(string runs, bool brighten)
    {
        var background = WGChatStyle.Pack(StyleNano.ChatBackgroundColor);
        var styles = WGChatStyleWire.Decode(runs);
        var colors = new Color?[styles.Length];
        for (var i = 0; i < styles.Length; i++)
        {
            var still = WGChatStyle.Still(styles[i], i);
            if (still.HasColor)
                colors[i] = WGChatStyle.Unpack(brighten ? WGChatContrast.Brighten(still.Color, background) : still.Color);
        }

        return new WGDrawnStyles(styles, colors);
    }
}
