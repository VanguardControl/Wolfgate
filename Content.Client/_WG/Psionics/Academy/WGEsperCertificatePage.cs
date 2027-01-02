using System.Numerics;
using Content.Client._WG.AsfWatch;
using Content.Client._WG.FontAwesome;
using Content.Client.Resources;
using Content.Shared._WG.Psionics.Academy;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;

namespace Content.Client._WG.Psionics.Academy;

/// <summary>
/// What is printed in an open certificate. Places are in the units of Tools/_WG/Psionics/gen_certificate.py, which draws
/// the leather, the paper and the rules under it; lettering is placed by its baseline.
/// </summary>
public sealed class WGEsperCertificatePage : Control
{
    /// <summary>Pixels to a unit.</summary>
    private const float Zoom = 1.25f;

    private const float Left = 38, Right = 406, Column = 532, PageWidth = 316, ColumnWidth = 190;
    private const string Folder = "/Textures/_WG/Psionics/Academy/";

    /// <summary>The open book, in virtual pixels.</summary>
    public static readonly Vector2 Whole = new(950, 608);

    /// <summary>The place for the bearer's photograph, in virtual pixels.</summary>
    public static readonly UIBox2 Photograph = new(509, 156, 637, 299);

    private static readonly Color Title = Color.FromHex("#2D2340");
    private static readonly Color Ink = Color.FromHex("#323449");
    private static readonly Color Verse = Color.FromHex("#3B3350");
    private static readonly Color Plum = Color.FromHex("#685476");
    private static readonly Color Faint = Color.FromHex("#8F7865");
    private static readonly Color Reached = Color.FromHex("#5A4A34");
    private static readonly Color Ahead = Color.FromHex("#A8987C");
    private static readonly Color Tick = Color.FromHex("#5D4673");
    private static readonly Color Pen = Color.FromHex("#263D70");
    private static readonly Color Line = Color.FromHex("#E2D5B9");
    private static readonly Color Stamp = Color.FromHex("#A8322F").WithAlpha(0.86f);

    private readonly IResourceCache _resources = IoCManager.Resolve<IResourceCache>();

    /// <summary>The card being read.</summary>
    public WGEsperCertificateState? Certificate;

    /// <summary>Whether the reader has a pen to it.</summary>
    public bool Writing;

    public WGEsperCertificatePage()
    {
        SetSize = Whole;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        handle.DrawTextureRect(Art("book"), PixelSizeBox);
        if (Certificate is not { Certificate: not WGEsperCertificate.None } card)
            return;

        DrawPractice(handle, card);
        DrawBearer(handle, card);
        if (card.Withdrawn != string.Empty)
            DrawStamp(handle, card.Withdrawn);
    }

    /// <summary>The left page: which certificate it is, what it says about its bearer, and Arxum's seal.</summary>
    private void DrawPractice(DrawingHandleScreen handle, WGEsperCertificateState card)
    {
        var name = WGEsperCertificates.Key(card.Certificate);
        Write(handle, Caps(9), Loc.GetString("wg-esper-card-academy"), Left, 60, Plum, 1.7f);
        Write(handle, Serif(30), Loc.GetString(name), Left, 95, Title);

        // The stamp strikes this out.
        var verse = card.Withdrawn == string.Empty ? Verse : Verse.WithAlpha(0.4f);
        var baseline = 140f;
        foreach (var line in Wrap(Verses(15), Loc.GetString($"{name}-line"), PageWidth - 4))
        {
            Write(handle, Verses(15), line, Left, baseline, verse);
            baseline += 23;
        }

        DrawSteps(handle, card.Certificate);
        DrawEntry(handle, card);

        baseline = 353;
        foreach (var line in Loc.GetString("wg-esper-card-motto").Split('\n'))
        {
            Write(handle, Serif(12), line.Trim(), Left, baseline, Plum);
            baseline += 21;
        }

        var seal = card.Withdrawn == string.Empty ? $"seal_{card.Certificate.ToString().ToLowerInvariant()}" : "seal_cut";
        Print(handle, seal, new Vector2(214, 277.5f), new Vector2(152, 160));
        Write(handle, Caps(8), Loc.GetString("wg-esper-card-practice"), Left, 455, Plum, 1.4f);
    }

    /// <summary>The four certificates in a row, with a star for each one reached.</summary>
    private void DrawSteps(DrawingHandleScreen handle, WGEsperCertificate held)
    {
        var steps = new List<(string Name, bool Now, bool Reached, float Width)>();
        var free = PageWidth - 8;
        for (var step = WGEsperCertificate.Spark; step <= WGEsperCertificate.Astral; step++)
        {
            var name = Loc.GetString(WGEsperCertificates.Key(step));
            var width = LineWidth(step == held ? Caps(9) : Plain(9), name, 0.4f);
            steps.Add((name, step == held, step <= held, width));
            free -= width;
        }

        var x = Left + 4;
        foreach (var (name, now, reached, width) in steps)
        {
            Print(handle, reached ? "star" : "star_ahead", new Vector2(x + width / 2 - 9, 197.5f), new Vector2(18, 18));
            Write(handle, now ? Caps(9) : Plain(9), name, x, 229, now ? Title : reached ? Reached : Ahead, 0.4f);
            x += width + free / (steps.Count - 1);
        }
    }

    /// <summary>
    /// What stands over a Handler's own words, which <see cref="WGEsperCertificateEntry"/> shows. Their name is only there if
    /// it isn't the name under the certificate.
    /// </summary>
    private void DrawEntry(DrawingHandleScreen handle, WGEsperCertificateState card)
    {
        var heading = Loc.GetString("wg-esper-card-entry");
        Write(handle, Caps(8), heading, Left, 258, Faint, 1.4f);
        if (Writing || card.EntryBy == string.Empty || card.EntryBy == card.Signer)
            return;

        var width = LineWidth(Caps(8), heading, 1.4f) + 6;
        WriteFitted(handle, Signature, 12, 8, card.EntryBy, Left + width, 258, PageWidth - width, Pen);
    }

    /// <summary>The right page: who they are, what the lab has seen them do, and the Handler's name.</summary>
    private void DrawBearer(DrawingHandleScreen handle, WGEsperCertificateState card)
    {
        Write(handle, Caps(9), Loc.GetString("wg-esper-card-bearer"), Right, 60, Plum, 1.7f);
        WriteFitted(handle, Serif, 27, 13, card.Name, Right, 94, PageWidth, Title);

        Write(handle, Caps(8), Loc.GetString("wg-esper-card-species"), Column, 128, Faint, 1.4f);
        WriteFitted(handle, Plain, 14, 8, card.Species, Column, 146, ColumnWidth, Ink);
        Write(handle, Caps(8), Loc.GetString("wg-esper-card-number"), Column, 174, Faint, 1.4f);
        Write(handle, Typed(12), WGEsperCertificates.Number(card.Number), Column, 190, Ink);
        Write(handle, Caps(8), Loc.GetString("wg-esper-card-signed"), Column, 218, Faint, 1.4f);
        Write(handle, Typed(12), card.Signed, Column, 234, Ink);

        Write(handle, Caps(8), Loc.GetString("wg-esper-card-seen"), Right, 269, Plum, 1.5f);
        var height = card.Seen.Count > 5 ? 18 : 20;
        var baseline = 290f;
        foreach (var (proof, day) in card.Seen)
        {
            if (WGFontAwesome.TryGetGlyph("check", out var tick))
                Write(handle, WGFontAwesome.Font(WGFontAwesomeStyle.Solid, 9), tick, Right, baseline, Tick);
            Write(handle, Plain(11), Loc.GetString(WGEsperCertificates.Key(proof)), Right + 19, baseline, Ink);
            var date = WGEsperCertificates.Short(day);
            Write(handle, Typed(9), date, Right + PageWidth - LineWidth(Typed(9), date), baseline, Faint);
            Rule(handle, Right, baseline + 5.4f, PageWidth, Line);
            baseline += height;
        }

        if (card.Signer != string.Empty)
            WriteFitted(handle, Signature, 23, 12, card.Signer, Right + 4, 411, PageWidth - 8, Pen);
        Write(handle, Caps(8), Loc.GetString(card.Signer == string.Empty ? "wg-esper-card-unsigned" : "wg-esper-card-examiner"), Right, 428, Faint, 1.4f);
        Write(handle, Caps(8), Loc.GetString("wg-esper-card-press"), Right, 455, Plum, 1.4f);
    }

    /// <summary>Stamped across what Arxum used to say about its bearer when the desk cut the seal out.</summary>
    private void DrawStamp(DrawingHandleScreen handle, string by)
    {
        var before = handle.GetTransform();
        var middle = new Vector2(183, 153) * Zoom * UIScale;
        handle.SetTransform(Matrix3x2.CreateRotation(MathHelper.DegreesToRadians(-5)) * Matrix3x2.CreateTranslation(middle) * before);

        // From here places are measured from the middle of the stamp.
        Print(handle, "stamp", new Vector2(-138, -42), new Vector2(276, 84), Stamp);
        var word = Loc.GetString("wg-esper-card-withdrawn");
        Write(handle, Caps(24), word, (3.4f - LineWidth(Caps(24), word, 3.4f)) / 2, 5, Stamp, 3.4f);
        for (var size = 9; size > 5; size--)
        {
            var width = LineWidth(Typed(size), by);
            if (width > 244 && size > 6)
                continue;

            Write(handle, Typed(size), by, -width / 2, 22, Stamp);
            break;
        }

        handle.SetTransform(before);
    }

    #region Lettering

    private static Font Plain(int size) => WGWatchSurface.Face("Plex", size);
    private static Font Caps(int size) => WGWatchSurface.Face("PlexBold", size);
    private static Font Typed(int size) => WGWatchSurface.Face("Mono", size);
    private static Font Signature(int size) => WGWatchSurface.Face("CaveatBold", size);
    private Font Serif(int size) => Book("Gelasio", size);
    private Font Verses(int size) => Book("GelasioItalic", size);

    private Font Book(string file, int size)
    {
        return _resources.GetFont(new[] { $"/Fonts/_WG/Psionics/{file}.ttf", "/Fonts/NotoSans/NotoSans-Regular.ttf" }, size);
    }

    /// <summary>Writes a line from its left end, with extra space after each letter.</summary>
    private void Write(DrawingHandleScreen handle, Font font, string text, float x, float baseline, Color colour, float spacing = 0)
    {
        var at = new Vector2(x, baseline) * Zoom * UIScale;
        foreach (var rune in text.EnumerateRunes())
        {
            at.X += font.DrawChar(handle, rune, at, UIScale, colour) + spacing * Zoom * UIScale;
        }
    }

    /// <summary>Writes a line as large as it fits, and cuts it short if it doesn't fit at all.</summary>
    private void WriteFitted(DrawingHandleScreen handle, Func<int, Font> face, int size, int least, string text, float x, float baseline,
        float width, Color colour)
    {
        while (size > least && LineWidth(face(size), text) > width)
        {
            size--;
        }

        while (text.Length > 1 && LineWidth(face(size), text) > width)
        {
            text = $"{text[..^2].TrimEnd()}…";
        }

        Write(handle, face(size), text, x, baseline, colour);
    }

    /// <summary>How wide a line is, in units.</summary>
    private float LineWidth(Font font, string text, float spacing = 0)
    {
        var width = 0f;
        foreach (var rune in text.EnumerateRunes())
        {
            width += (font.GetCharMetrics(rune, UIScale)?.Advance ?? 0) / (Zoom * UIScale) + spacing;
        }

        return width;
    }

    private IEnumerable<string> Wrap(Font font, string text, float width)
    {
        var line = string.Empty;
        foreach (var word in text.Split(' '))
        {
            var longer = line == string.Empty ? word : $"{line} {word}";
            if (line != string.Empty && LineWidth(font, longer) > width)
            {
                yield return line;
                longer = word;
            }

            line = longer;
        }

        yield return line;
    }

    #endregion

    #region Pictures

    private Texture Art(string name)
    {
        return _resources.GetTexture($"{Folder}{name}.png");
    }

    private void Print(DrawingHandleScreen handle, string name, Vector2 at, Vector2 size, Color? colour = null)
    {
        handle.DrawTextureRect(Art(name), UIBox2.FromDimensions(at * Zoom * UIScale, size * Zoom * UIScale), colour);
    }

    private void Rule(DrawingHandleScreen handle, float x, float y, float width, Color colour)
    {
        var top = MathF.Round(y * Zoom * UIScale);
        handle.DrawRect(new UIBox2(x * Zoom * UIScale, top, (x + width) * Zoom * UIScale, top + MathF.Max(1, MathF.Floor(UIScale))), colour);
    }

    #endregion
}
