using System.Numerics;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Lab;

namespace Content.Client._WG.Psionics.Mind;

public sealed partial class WGPsionicMindOverlay
{
    /// <summary>The digits 1 to 4, three pixels wide and five tall.</summary>
    private static readonly string[] Digits = { "", " x xx  x  x xxx", "xx   x x x  xxx", "xx   x x   xxx ", "x xx xxxx  x  x" };

    private readonly List<(Vector2 At, bool Branch, float Along)> _cracks = new();

    /// <summary>The shells, the powers on them and the reflexes that reach them.</summary>
    private void DrawSelf(WGPsionComponent psion, float strength)
    {
        var jammed = psion.Interference >= WGEsperInterferenceLevel.Suppress;
        var shells = (int) WGMindLayout.Outermost;
        for (var shell = 0; shell <= shells; shell++)
        {
            var last = shell == shells;
            if (last && psion.Keystones.Count == 0)
                break;

            // Strain wears gaps in them, and suppression makes the outer ones crumble.
            Orbit(shell, jammed && shell > 1 ? _ash : last ? _white : _own, (last ? 0.62f : 0.76f) * strength,
                last ? 0.55f : psion.Strain * 0.14f, jammed && shell > 1);
        }

        foreach (var glyph in _system.Glyphs)
        {
            if (!glyph.Seat.Arch)
                DrawGlyph(glyph, strength);
        }
    }

    private void DrawGlyph(WGMindGlyph glyph, float strength)
    {
        var at = Place(glyph.Seat);
        if (glyph.Power == null)
        {
            Ring(at, 7f, 7f, 8, _calm ? 0f : _time * 0.2f, _own, 0.5f * strength);
            return;
        }

        var hot = _system.IsHot(glyph);
        if (glyph.Reflex > 0)
        {
            if (glyph.Usable)
                Thread(at, _own, (hot ? 0.9f : 0.55f) * strength, glyph.Reflex);
            else
                Digit(glyph.Reflex, at + new Vector2(11f, -14f), _ash, 0.75f * strength);
        }

        if (glyph.Sign is { } sign)
        {
            _brush.Sign(sign, at + Vector2.One, Color.FromHex("#030308"), 0.9f * strength);
            if (!glyph.Usable)
                _brush.Sign(sign, at + new Vector2(0f, _system.Crumbling ? 3f : 0f), Ash, 0.62f * strength);
            else
                _brush.Sign(sign, at, hot || glyph.Lit ? Color.White : _system.Tint, strength);
        }

        if (glyph.Cooling > 0f)
            Ring(at, 15f, 15f, (int) (40 * glyph.Cooling), -MathF.PI / 2f, _ash, 0.8f * strength);
        else if (glyph.Usable && (hot || glyph.Lit))
            Ring(at, 15f, 15f, 20, _calm ? 0f : _time * 0.8f, _own, strength, 5);
    }

    private void Orbit(int shell, Color colour, float strength, float gaps, bool crumbling)
    {
        var size = WGMindLayout.Shell(shell, _half) * WGMindState.Ease((_system.State.Born - shell * 0.09f) / 0.6f);
        var at = _middle - _system.Lean * (shell + 1f) * 0.45f;
        var dots = (int) ((size.X + size.Y) * 1.07f);
        var turn = _calm ? 0f : _time * (0.09f - 0.012f * shell) * (shell % 2 == 1 ? 1f : -1f);
        for (var i = 0; i < dots; i++)
        {
            if (gaps > 0f && i / 5 * 7919 % 97 / 97f < gaps)
                continue;

            var share = i / (float) dots;
            var along = share + turn;
            along -= MathF.Floor(along);
            var x = at.X + MathF.Cos(share * MathF.Tau) * size.X;
            var y = at.Y + MathF.Sin(share * MathF.Tau) * size.Y;
            if (crumbling)
            {
                y += i * 31 % 17 / 17f * 6f * (_calm ? 1f : Math.Abs(MathF.Sin(_time * 0.6f + i)));
                x += (i * 13 % 7 - 3) * 0.8f;
            }

            // One bright thing runs round each, with its trail behind it.
            var bright = along < 0.035f && !crumbling;
            _brush.Faint(x, y, bright ? _white : colour, bright ? Math.Min(1f, strength * 1.5f * (1f - along * 12f)) : strength);
        }
    }

    /// <summary>A dotted line that bends its way from the body to something, with light running along it.</summary>
    private void Thread(Vector2 to, Color colour, float strength, int digit)
    {
        var offset = to - _middle;
        var bend = _middle + offset / 2f + new Vector2(offset.Y, -offset.X) * 0.12f;
        var dots = (int) (offset.Length() / 2.4f);
        for (var i = 5; i < dots - 4; i++)
        {
            var t = i / (float) dots;
            var u = 1f - t;
            var at = _middle * (u * u) + bend * (2f * u * t) + to * (t * t);
            var run = _calm ? 1f : t * 3f - _time * 0.8f;
            run -= MathF.Floor(run);
            var bright = run < 0.12f && !_calm;
            _brush.Faint(at.X, at.Y, bright ? _white : colour, bright ? Math.Min(1f, strength * 1.3f) : strength);
        }

        if (digit > 0)
            Digit(digit, to + new Vector2(11f, -14f), _white, Math.Min(1f, strength * 1.8f));
    }

    private void Digit(int digit, Vector2 at, Color colour, float strength)
    {
        for (var i = 0; i < 15; i++)
        {
            if (Digits[digit][i] == 'x')
                _brush.Dot(at.X + i % 3, at.Y + i / 3, colour, strength);
        }
    }

    /// <summary>Focus, as lights round the body. The ones a power would take lean towards it, and what is owed is red and empty.</summary>
    private void DrawMotes(WGPsionComponent psion, float strength)
    {
        var worn = psion.BurnoutRemaining > 0f;
        var slots = worn ? WGPsionicHolds.Capacity(psion.PrimaryDepth) : psion.UsableCapacity;
        var turn = _calm ? 0f : _time * 0.45f;
        var hot = _system.Leaning;
        var towards = hot == null ? Vector2.Zero : Place(hot.Seat);
        var need = hot == null ? 0 : _system.Price(hot);
        for (var i = 0; i < slots; i++)
        {
            var angle = i / (float) slots * MathF.Tau + turn;
            var at = _middle + new Vector2(MathF.Cos(angle) * 25f, MathF.Sin(angle) * 30f);
            if (worn || i >= psion.Holds)
            {
                var owed = !worn && i >= slots - psion.Debt;
                var next = !worn && !owed && i == psion.Holds && psion.Debt == 0 && psion.DrawRate > 0f ? psion.Progress : 0f;
                var socket = worn ? _ash : owed ? _owed : _own;
                _brush.Dot(at.X, at.Y, socket, (0.55f + 0.45f * next) * strength);
                if (owed || next > 0.3f)
                    Ring(at, 2f, 2f, 6, 0f, socket, (owed ? 0.75f : next) * strength);
                continue;
            }

            if (hot != null && i >= psion.Holds - need)
                at = Lean(at, towards, i, _own, strength);
            Mote(at, _white, _own, strength);
        }

        if (!psion.OverdrawArmed || !WGEsperInterference.CanBorrow(psion.Interference))
            return;

        for (var i = 0; i < 2; i++)
        {
            var angle = (_calm ? 0f : _time * 1.1f) + i * MathF.PI;
            var at = _middle + new Vector2(MathF.Cos(angle) * 34f, MathF.Sin(angle) * 39f);
            if (hot != null && i < need - psion.Holds)
                at = Lean(at, towards, i, _owed, strength);
            Mote(at, _owed, _owed, strength);
        }
    }

    private Vector2 Lean(Vector2 from, Vector2 to, int index, Color colour, float strength)
    {
        var reach = 0.34f + (_calm ? 0f : 0.07f * MathF.Sin(_time * 5f + index));
        for (var i = 1; i < 7; i++)
        {
            var at = Vector2.Lerp(from, to, reach + (0.9f - reach) * i / 7f);
            _brush.Dot(at.X, at.Y, colour, 0.6f * strength);
        }

        return Vector2.Lerp(from, to, reach);
    }

    private void Mote(Vector2 at, Color heart, Color halo, float strength)
    {
        at = new Vector2(MathF.Floor(at.X), MathF.Floor(at.Y));
        _brush.Dot(at.X, at.Y, heart, strength);
        for (var i = 0; i < 4; i++)
        {
            var side = i switch { 0 => new Vector2(-1f, 0f), 1 => new Vector2(1f, 0f), 2 => new Vector2(0f, -1f), _ => new Vector2(0f, 1f) };
            _brush.Dot(at.X + side.X, at.Y + side.Y, heart, 0.95f * strength);
            _brush.Dot(at.X + side.X * 2f, at.Y + side.Y * 2f, halo, 0.78f * strength);
        }
    }

    /// <summary>Cracks run out from the middle: all the way while Overdraw is armed, and as far as strain has torn otherwise.</summary>
    private void DrawCracks(WGPsionComponent psion, float strength)
    {
        var reach = _system.State.Crack;
        if (reach <= 0f)
            return;

        if (_cracks.Count == 0)
            Crack();
        foreach (var (at, branch, along) in _cracks)
        {
            if (along > reach)
                continue;

            var flicker = _calm ? 0.9f : 0.75f + 0.25f * MathF.Sin(_time * 9f + along * 14f);
            if (branch)
            {
                _brush.Faint(_middle.X + at.X, _middle.Y + at.Y, _owed, 0.62f * flicker * strength);
                continue;
            }

            _brush.Faint(_middle.X + at.X, _middle.Y + at.Y, psion.OverdrawArmed ? _white : _owed, 0.92f * (1f - along * 0.4f) * flicker * strength);
            _brush.Faint(_middle.X + at.X + 1f, _middle.Y + at.Y + 1f, _owed, 0.7f * flicker * strength);
        }
    }

    /// <summary>Breaks eight jagged lines and their branches, always the same ones.</summary>
    private void Crack()
    {
        var random = new System.Random(0x515);

        void Line(float x, float y, float angle, int steps, float start, float stride, bool branch)
        {
            var straight = 0f;
            for (var i = 0; i < steps; i++)
            {
                if (straight-- <= 0f)
                {
                    straight = 9f + random.NextSingle() * 20f;
                    angle += (random.NextSingle() < 0.5f ? -1f : 1f) * (0.16f + random.NextSingle() * 0.42f);
                }

                x += MathF.Cos(angle);
                y += MathF.Sin(angle);
                _cracks.Add((new Vector2(x, y), branch, start + i * stride));
                if (!branch && i > 30 && random.NextSingle() < 0.028f)
                    Line(x, y, angle + (random.NextSingle() < 0.5f ? -1f : 1f) * (0.6f + random.NextSingle() * 0.5f), 18 + random.Next(46), start + i * stride, stride, true);
            }
        }

        for (var i = 0; i < 8; i++)
        {
            var angle = (i + 0.2f + random.NextSingle() * 0.5f) / 8f * MathF.Tau;
            var steps = 110 + random.Next(90);
            Line(MathF.Cos(angle) * 24f, MathF.Sin(angle) * 30f, angle, steps, 0f, 1f / steps, false);
        }
    }

    /// <summary>Focus on its way: out to a power that was reached for, or in from the dark.</summary>
    private void DrawFlights()
    {
        foreach (var flight in _system.Flights)
        {
            if (flight.Done < 0f)
                continue;

            var share = WGMindState.Ease(flight.Done);
            var at = Vector2.Lerp(flight.From, flight.To, share) - new Vector2(0f, MathF.Sin(share * MathF.PI) * 16f);
            _brush.Dot(at.X, at.Y, flight.Borrowed ? _owed : flight.Inward ? _outside : _white, 1f, 2);
        }
    }

    /// <summary>Now and then something is looking back.</summary>
    private void DrawCat()
    {
        if (_system.Cat is not { } at || !_calm && _time * 0.9f % 3.7f < 0.12f)
            return;

        var dark = WGMindBrush.Ink(Color.FromHex("#05050c"));
        for (var i = 0; i < 2; i++)
        {
            var eye = WGMindBrush.Ink(Color.FromHex(i == 0 ? "#8fd0ff" : "#ffe08a"));
            var x = at.X + i * 8f - 5f;
            _brush.Dot(x, at.Y - 1f, eye, 1f, 3);
            _brush.Dot(x - 1f, at.Y, eye, 0.95f);
            _brush.Dot(x + 3f, at.Y, eye, 0.95f);
            for (var y = 0; y < 3; y++)
            {
                _brush.Dot(x + 1f, at.Y - 1f + y, dark);
            }
        }
    }
}
