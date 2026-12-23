using System.Linq;
using Content.Client._WG.BodyRig;
using Content.Client.Clickable;
using Content.Shared._WG.RaceProtogen.Visor;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.RaceProtogen;

/// <summary>A visor in one mood as two sprites: what is lit like the body, and what glows.</summary>
public sealed class WGVisorSprite(RSI lit, RSI glow)
{
    public readonly RSI Lit = lit;
    public readonly RSI Glow = glow;

    /// <summary>When it was last asked for, by the count of its owner.</summary>
    public long LastShown;
}

/// <summary>
/// Turns visors into sprites and keeps the ones shown last. They are loaded outside the resource cache, which never drops
/// anything, so one that is gone from here goes once no body wears it.
/// </summary>
public sealed class WGVisorSprites(IPrototypeManager prototypes, BodyRigResources resources, IClickMapManager clicks, ISawmill log)
{
    /// <summary>The one state of each sprite.</summary>
    public const string State = "visor";

    private const int MaxKept = 128;
    private const string FileName = "wg-visor";

    private readonly Dictionary<Key, WGVisorSprite?> _sprites = new();
    private long _clock;

    private readonly record struct Key(string Code, string Mood, string Head, bool Still);

    /// <summary>The sprite of a visor in a mood. Null for a line that isn't a visor.</summary>
    public WGVisorSprite? Get(string code, WGVisorMoodPrototype mood, WGVisorHeadPrototype head, bool still)
    {
        var key = new Key(code, mood.ID, head.ID, still);
        if (!_sprites.TryGetValue(key, out var sprite))
        {
            if (_sprites.Count >= MaxKept)
                Forget(MaxKept / 4);

            sprite = Make(code, mood, head, still);
            _sprites[key] = sprite;
        }

        if (sprite != null)
            sprite.LastShown = ++_clock;
        return sprite;
    }

    /// <summary>Forgets every sprite, for when the shapes changed.</summary>
    public void Clear()
    {
        Forget(_sprites.Count);
    }

    private WGVisorSprite? Make(string code, WGVisorMoodPrototype mood, WGVisorHeadPrototype head, bool still)
    {
        if (WGVisorCode.Read(code, prototypes) is not { } design)
            return null;

        var picture = WGVisorRaster.Draw(design, mood, head, prototypes, still);
        return Load(picture.Lit, picture.Delays) is { } lit && Load(picture.Glow, picture.Delays) is { } glow
            ? new WGVisorSprite(lit, glow)
            : null;
    }

    private RSI? Load(List<byte[]> frames, List<float> delays)
    {
        try
        {
            resources.Store(FileName, State, WGVisorRaster.Size, frames, delays);
            var resource = new RSIResource();
            resource.Load(IoCManager.Instance!, BodyRigResources.PathFor(FileName));
            return resource.RSI;
        }
        catch (Exception e)
        {
            log.Error($"A visor didn't load: {e.Message}");
            return null;
        }
        finally
        {
            resources.Remove(FileName);
        }
    }

    private void Forget(int count)
    {
        var old = _sprites.OrderBy(entry => entry.Value?.LastShown ?? 0).Take(count).ToList();
        foreach (var (key, sprite) in old)
        {
            _sprites.Remove(key);
            if (sprite == null)
                continue;

            // The click map keeps every sprite it was shown.
            (clicks as ClickMapManager)?.Forget(sprite.Lit);
            (clicks as ClickMapManager)?.Forget(sprite.Glow);
        }
    }
}
