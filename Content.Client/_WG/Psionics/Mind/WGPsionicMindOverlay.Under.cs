using System.Numerics;
using Content.Shared._WG.Psionics;
using Robust.Shared.Maths;

namespace Content.Client._WG.Psionics.Mind;

public sealed partial class WGPsionicMindOverlay
{
    private const int Drifting = 150;

    /// <summary>Six lights on the way down, a current for each discipline, what an Esper does in other minds overhead, and a shrine's pull.</summary>
    private void DrawUnder(WGPsionComponent psion, Vector2 size, float strength)
    {
        // Everything slowly rises past.
        for (var i = 0; i < Drifting; i++)
        {
            var weight = 0.3f + i * 0.618f % 1f;
            var x = i * 7919 % 1009 / 1009f * size.X + (_calm ? 0f : MathF.Sin(_time * 0.4f + i) * 3f);
            var y = i * 6101 % 1013 / 1013f * size.Y - (_calm ? 0f : _time * (3f * weight + 0.6f));
            y -= MathF.Floor(y / size.Y) * size.Y;
            _brush.Faint(x, y, weight > 1.1f ? _white : _own, 0.58f * weight * strength);
        }

        if (psion.Primary != null)
            Current(size, 1f, 5f + psion.PrimaryDepth * 3f, 24 + psion.PrimaryDepth * 34, strength);
        if (psion.Secondary != null && psion.SecondaryDepth > 0)
            Current(size, -1f, 4f + psion.SecondaryDepth * 2f, psion.SecondaryDepth * 34, strength);

        var standing = Math.Max(1, psion.Rank);
        for (var rank = 1; rank <= WGPsionicRanks.Max; rank++)
        {
            var y = _middle.Y + WGMindLayout.RankDrop(rank, psion.Rank, _half.Y);
            if (rank == standing && psion.Rank > 0)
            {
                Ring(new Vector2(_middle.X, y + 6f), 42f, 13f, 44, _calm ? 0f : _time * 0.15f, _own, 0.95f * strength, 6);
                continue;
            }

            if (y < 6f || y > size.Y - 6f)
                continue;

            var behind = rank <= psion.Rank;
            var hot = _system.Hot is { Kind: WGMindSpotKind.Rank } over && over.Index == rank;
            var glow = (behind ? 1f : hot ? 1f : 0.6f + (_calm ? 0f : 0.2f * MathF.Sin(_time * 1.4f + rank))) * strength;
            var reach = behind ? 2 : 3;
            for (var dx = -reach; dx <= reach; dx++)
            {
                for (var dy = -reach; dy <= reach; dy++)
                {
                    if (Math.Abs(dx) + Math.Abs(dy) <= reach)
                        _brush.Dot(_middle.X + dx, y + dy, dx == 0 && dy == 0 || hot ? _white : _own, glow);
                }
            }

            if (rank == psion.Rank + 1)
                Ring(new Vector2(_middle.X, y), 20f + (_calm ? 0f : 3f * MathF.Sin(_time)), 7f, 26, _calm ? 0f : -_time * 0.2f, _own, 0.65f * strength);
        }

        foreach (var glyph in _system.Glyphs)
        {
            if (glyph.Seat.Arch)
                DrawGlyph(glyph, strength);
        }

        if (_system.Shrine is not { } shrine)
            return;

        // Fainter while nothing waits for them there.
        if (!psion.Pulled && !psion.TrialReady)
            strength *= 0.6f;

        var offset = shrine - _middle;
        for (var i = 0; i < 34; i++)
        {
            var along = i / 34f + (_calm ? 0f : _time * 0.07f);
            along -= MathF.Floor(along);
            var at = _middle + new Vector2(0f, 6f) + offset * along;
            _brush.Dot(at.X, at.Y + MathF.Sin(along * 9f + i) * 4f * (1f - along), _outside, 0.75f * Math.Min(1f, along * 4f) * (1f - along * 0.4f) * strength);
        }

        for (var ring = 0; ring < 3; ring++)
        {
            var turn = _calm ? 0f : _time * 0.5f * (ring % 2 == 1 ? 1f : -1f);
            Ring(shrine, (16f - ring * 4f) * (_calm ? 1f : MathF.Cos(_time * 0.6f + ring * 0.5f)), 16f - ring * 4f, 30, turn, ring > 0 ? _outside : _white, (0.88f - ring * 0.1f) * strength);
        }
    }

    /// <summary>Bright grains carried up a discipline's current, more of them the deeper it runs.</summary>
    private void Current(Vector2 size, float side, float wide, int grains, float strength)
    {
        var time = _calm ? 0f : _time;
        for (var i = 0; i < grains; i++)
        {
            var along = i * 0.618f + time * 0.035f * (1f + i % 5 * 0.12f);
            along -= MathF.Floor(along);
            var y = size.Y * (1.04f - along * 1.08f);
            var x = _middle.X + side * (40f + size.X * 0.1f + MathF.Sin(y * 0.017f + time * 0.12f + side) * 24f + MathF.Sin(y * 0.041f - time * 0.2f) * 7f)
                    + (i * 7919 % 101 / 50f - 1f) * wide;
            var bright = i % 9 == 0;
            _brush.Faint(x, y, bright ? _white : _own, (bright ? 0.92f : 0.7f) * strength, i % 4 == 0 ? 2 : 1);
        }
    }

    /// <summary>The colours an Esper can be, burning round them.</summary>
    private void DrawHabits(WGPsionComponent psion, float strength)
    {
        var hues = WGPsionicMindSystem.Hues;
        for (var i = 0; i < hues.Length; i++)
        {
            var at = _middle + WGMindLayout.Flame(i, hues.Length, _half);
            var colour = WGMindBrush.Ink(hues[i].Colour);
            var chosen = psion.Colour.WithAlpha(1f) == hues[i].Colour;
            var big = chosen || _system.Hot is { Kind: WGMindSpotKind.Hue } over && over.Index == i;
            if (chosen)
                Thread(at, colour, 0.85f * strength, 0);

            var tall = big ? 22 : 14;
            var wide = big ? 6f : 4f;
            for (var row = 0; row < tall; row++)
            {
                var up = row / (float) tall;
                var half = wide * MathF.Sin(MathF.PI * MathF.Pow(1f - up, 1.7f) * 0.86f + 0.32f) * (1f - up * 0.35f);
                var sway = _calm ? 0f : MathF.Round(MathF.Sin(_time * 6f + i * 2f - up * 4f) * up * 2.4f);
                for (var x = -(int) MathF.Round(half); x <= (int) MathF.Round(half); x++)
                {
                    var edge = Math.Abs(x) / (half + 0.6f) + up * 0.75f;
                    _brush.Dot(at.X + x + sway, at.Y + 8f - row, edge < 0.42f ? _white : colour, (edge < 0.95f ? 0.97f : 0.68f) * strength);
                }
            }
        }
    }
}
