using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.Timing;

namespace Content.Client._WG.TitleScreen;

/// <summary>Light behind the lobby's menu entries: the one under the pointer glows softly and breathes.</summary>
/// <remarks>
/// It sits behind the entries in their housing and follows the buttons it is given, so the buttons themselves stay as
/// they are. Each takes the colour its stylesheet gives it on hover. Under reduced motion the glow holds steady.
/// </remarks>
public sealed class WGMenuGlow : Control
{
    /// <summary>Seconds one breath takes.</summary>
    public const float Period = 2.6f;

    /// <summary>The dimmest point of a breath, as a share of the brightest.</summary>
    private const float Low = 0.5f;

    /// <summary>How fast the light comes up and goes down, in strength per second.</summary>
    private const float FadeIn = 8f;
    private const float FadeOut = 4f;

    /// <summary>How far the halo reaches past an entry, in UI units, and how strong it and the letters get.</summary>
    private const float Reach = 8f;
    private const float HaloStrength = 0.3f;
    private const float LetterStrength = 0.28f;

    [Dependency] private IConfigurationManager _cfg = default!;

    private readonly List<Entry> _entries = new();

    /// <summary>A light with nothing to follow yet, which never takes the pointer.</summary>
    public WGMenuGlow()
    {
        IoCManager.InjectDependencies(this);
        MouseFilter = MouseFilterMode.Ignore;
    }

    /// <summary>Follows every button under <paramref name="root"/>.</summary>
    public void Follow(Control root)
    {
        foreach (var child in root.Children)
        {
            if (child is Button button)
                _entries.Add(new Entry(button));
            else
                Follow(child);
        }
    }

    /// <summary>How brightly a followed button is lit now, from 0 to 1.</summary>
    public float StrengthOf(Button button)
    {
        foreach (var entry in _entries)
        {
            if (entry.Button == button)
                return entry.Strength * entry.Breath;
        }

        return 0f;
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        Advance(args.DeltaSeconds);
    }

    /// <summary>Brings the hovered entry's light up, lets the others go down and moves the breath on.</summary>
    public void Advance(float seconds)
    {
        var still = WGGlow.Still(_cfg);
        foreach (var entry in _entries)
        {
            var button = entry.Button;
            var lit = button.IsHovered && !button.Disabled && button.VisibleInTree;
            if (!lit && entry.Strength <= 0f)
                continue;

            if (lit)
            {
                // Each hover starts at the top of a breath, so the entry answers at once.
                if (entry.Strength <= 0f)
                    entry.Age = Period / 2f;
                entry.Colour = button.ActualModulateSelf.WithAlpha(1f);
            }

            entry.Age += seconds;
            entry.Strength = WGGlow.Approach(entry.Strength, lit ? 1f : 0f, lit ? FadeIn : FadeOut, seconds);
            entry.Breath = still ? 1f : WGGlow.Breath(entry.Age, Period, Low);
            WGGlow.Letters(button.Label, entry.Colour, LetterStrength * entry.Strength * entry.Breath);
        }
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        foreach (var entry in _entries)
        {
            if (entry.Strength <= 0f || !entry.Button.VisibleInTree)
                continue;

            var at = (Vector2) (entry.Button.GlobalPixelPosition - GlobalPixelPosition);
            WGGlow.Halo(handle, UIBox2.FromDimensions(at, entry.Button.PixelSize), entry.Colour,
                HaloStrength * entry.Strength * entry.Breath, Reach * UIScale);
        }
    }

    /// <summary>A followed button and its light.</summary>
    private sealed class Entry(Button button)
    {
        public readonly Button Button = button;
        public Color Colour = Color.White;
        public float Strength;
        public float Breath = 1f;
        public float Age;
    }
}
