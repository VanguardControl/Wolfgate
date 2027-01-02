using System.Numerics;
using Content.Client.Stylesheets;
using Content.Shared._WG.Cathedral.Land;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Shared.Enums;

namespace Content.Client._WG.Cathedral.Land;

/// <summary>What the crypts' shelves are saying, in small grey letters at the shelf itself, as far as each has come.</summary>
public sealed class WGCryptVoicesOverlay : Overlay
{
    /// <summary>Letters in a row, letters said in a second, and seconds in which a line goes at its end.</summary>
    private const int Row = 20;
    private const float Letters = 30f, Goes = 0.35f;

    private static readonly Color Ink = Color.FromHex("#a9a2b4");

    private readonly WGCryptVoicesSystem _voices;
    private readonly IEyeManager _eyes;
    private readonly IUserInterfaceManager _ui;
    private readonly Font _font;
    private readonly Dictionary<int, string[]> _rows = new();

    public override OverlaySpace Space => OverlaySpace.ScreenSpace;

    public WGCryptVoicesOverlay(WGCryptVoicesSystem voices, IEyeManager eyes, IUserInterfaceManager ui, IResourceCache cache)
    {
        _voices = voices;
        _eyes = eyes;
        _ui = ui;
        _font = cache.NotoStack(variation: "Italic", size: 10);
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        return _voices.Said.Count > 0 && args.MapId == _eyes.CurrentEye.Position.MapId;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var scale = _ui.RootControl.UIScale;
        foreach (var voice in _voices.Said)
        {
            var rows = Rows(voice.Line);
            var tall = _font.GetLineHeight(scale);
            var middle = _eyes.WorldToScreen(voice.At);
            var top = middle.Y - tall * rows.Length / 2f;
            var alpha = voice.Alpha * Math.Clamp(((float) WGCryptVoices.Speaks - voice.Into) / Goes, 0f, 1f) * 0.9f;
            var left = (int) (voice.Into * Letters) + 1;
            foreach (var row in rows)
            {
                if (left <= 0)
                    break;

                // Set by the whole row, so that it doesn't shift as the rest of it is said.
                var wide = args.ScreenHandle.GetDimensions(_font, row, scale).X;
                var at = new Vector2(middle.X - wide / 2f, top).Rounded();
                var said = left >= row.Length ? row : row[..left];
                args.ScreenHandle.DrawString(_font, at + Vector2.One, said, scale, Color.Black.WithAlpha(alpha));
                args.ScreenHandle.DrawString(_font, at, said, scale, Ink.WithAlpha(alpha));
                left -= row.Length;
                top += tall;
            }
        }
    }

    /// <summary>A line of theirs, broken into rows between its words.</summary>
    private string[] Rows(int line)
    {
        if (_rows.TryGetValue(line, out var known))
            return known;

        var rows = new List<string>();
        foreach (var word in Loc.GetString($"wg-cathedral-shelf-{line}").Split(' '))
        {
            if (rows.Count > 0 && rows[^1].Length + word.Length < Row)
                rows[^1] = $"{rows[^1]} {word}";
            else
                rows.Add(word);
        }

        return _rows[line] = rows.ToArray();
    }
}
