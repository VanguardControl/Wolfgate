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

    /// <summary>What a sprite is of: a visor's line or none, its mood, and the head or the outline it is on.</summary>
    private readonly record struct Key(string Code, string Mood, string Screen, bool Still);

    /// <summary>The sprite of a visor in a mood on a Protogen's own head. Null for a line that isn't a visor.</summary>
    public WGVisorSprite? OnHead(string code, WGVisorMoodPrototype mood, WGVisorHeadPrototype head, bool still)
    {
        return Get(new Key(code, mood.ID, head.ID, still), () =>
            WGVisorCode.Read(code, prototypes) is { } design && prototypes.TryIndex<WGVisorOutlinePrototype>(design.Outline, out var outline)
                ? WGVisorRaster.Draw(design, mood, WGVisorScreen.OnHead(design, head, outline), prototypes, still)
                : null);
    }

    /// <summary>
    /// The sprite of a visor in a mood on a custom body. Without a visor of the player's making it is the art of the part in
    /// the color of the mood, and null when that is as it was drawn.
    /// </summary>
    /// <param name="moves">Whether something plays over it, which needs a sprite even of art as it was drawn.</param>
    public WGVisorSprite? OnBody(string code, WGVisorMoodPrototype mood, WGVisorCut cut, bool still, bool moves)
    {
        return code.Length > 0
            ? Get(new Key(code, mood.ID, cut.Screen.Key, still), () => WGVisorCode.Read(code, prototypes) is { } design
                ? WGVisorRaster.Draw(design, mood, cut.Screen, prototypes, still)
                : null)
            : Get(new Key(string.Empty, mood.ID, cut.ArtKey, !moves), () => WGVisorRaster.DrawArt(cut, mood, moves));
    }

    private WGVisorSprite? Get(Key key, Func<WGVisorPicture?> draw)
    {
        if (!_sprites.TryGetValue(key, out var sprite))
        {
            if (_sprites.Count >= MaxKept)
                Forget(MaxKept / 4);

            sprite = draw() is { } picture ? Load(picture) : null;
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

    private WGVisorSprite? Load(WGVisorPicture picture)
    {
        return Load(picture.Size, picture.Lit, picture.Delays) is { } lit && Load(picture.Size, picture.Glow, picture.Delays) is { } glow
            ? new WGVisorSprite(lit, glow)
            : null;
    }

    private RSI? Load(int size, List<byte[]> frames, List<float> delays)
    {
        try
        {
            resources.Store(FileName, State, size, frames, delays);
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
