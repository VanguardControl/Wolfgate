using System.Numerics;
using Content.Client._WG.CustomMarkings.UI;
using Content.Client._WG.Stylesheets;
using Content.Client.Stylesheets;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Timing;

namespace Content.Client._WG.CharacterStudio.UI;

/// <summary>
/// The frames of a body's animation as a row of small pictures, with the standing body before them. The pictures are made one
/// for each time the screen is drawn, and only where something changed.
/// </summary>
public sealed class StudioFrameStrip : WGFrameStrip
{
    private const float Side = 32;

    private sealed class Tile
    {
        public Button Button = default!;
        public TextureRect Picture = default!;
        public OwnedTexture? Texture;
        public bool Stale = true;
    }

    private readonly List<Tile> _tiles = new();

    /// <summary>Makes the picture of a frame, or of the standing body for -1.</summary>
    private readonly Func<int, OwnedTexture?> _draw;

    /// <summary>The button of the standing body and then those of the frames.</summary>
    public readonly List<Button> Buttons = new();

    /// <summary>How many pictures were made so far, for the tests.</summary>
    public int Drawn { get; private set; }

    protected override int Before => 1;

    public StudioFrameStrip(Func<int, OwnedTexture?> draw)
    {
        _draw = draw;
    }

    /// <summary>Has a tile for the standing body and one for each frame.</summary>
    /// <param name="picked">The frame picked, or -1 for the standing body.</param>
    /// <param name="changed">Whether what the pictures show may have changed.</param>
    public void Refresh(int frames, int picked, bool changed)
    {
        while (_tiles.Count < frames + 1)
        {
            AddTile();
        }

        while (_tiles.Count > frames + 1)
        {
            var last = _tiles[^1];
            last.Button.Orphan();
            last.Texture?.Dispose();
            _tiles.RemoveAt(_tiles.Count - 1);
            Tiles.RemoveAt(Tiles.Count - 1);
            Buttons.RemoveAt(Buttons.Count - 1);
        }

        for (var i = 0; i < _tiles.Count; i++)
        {
            _tiles[i].Button.Pressed = i == picked + 1;
            _tiles[i].Stale |= changed;
        }

        Reveal(picked + 1);
    }

    private void AddTile()
    {
        var standing = _tiles.Count == 0;
        var tile = new Tile
        {
            Picture = new TextureRect
            {
                SetSize = new Vector2(Side, Side),
                HorizontalAlignment = HAlignment.Center,
                Stretch = TextureRect.StretchMode.KeepAspectCentered,
                CanShrink = true,
            },
        };
        tile.Button = new Button
        {
            Name = standing ? "FrameStanding" : $"Frame{_tiles.Count}",
            ToggleMode = true,
            MouseFilter = MouseFilterMode.Ignore,
            StyleClasses = { StyleWolfgate.StyleClassCreatorToggle },
            Children =
            {
                new BoxContainer
                {
                    Orientation = LayoutOrientation.Vertical,
                    SeparationOverride = 0,
                    Margin = new Thickness(-6, -3),
                    Children =
                    {
                        tile.Picture,
                        new Label
                        {
                            Text = standing ? Loc.GetString("wg-character-studio-motion-standing") : _tiles.Count.ToString(),
                            Align = Label.AlignMode.Center,
                            StyleClasses = { StyleNano.StyleClassLabelSmall },
                        },
                    },
                },
            },
        };
        _tiles.Add(tile);
        Tiles.Add(tile.Button);
        Buttons.Add(tile.Button);
        AddChild(tile.Button);
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (!VisibleInTree)
            return;

        for (var i = 0; i < _tiles.Count; i++)
        {
            if (!_tiles[i].Stale)
                continue;

            var tile = _tiles[i];
            tile.Stale = false;
            var before = tile.Texture;
            tile.Texture = _draw(i - 1);
            tile.Picture.Texture = tile.Texture;
            before?.Dispose();
            Drawn++;
            return;
        }
    }

    /// <summary>Lets go of the pictures. They are made again if the strip is shown again.</summary>
    public void Forget()
    {
        foreach (var tile in _tiles)
        {
            tile.Picture.Texture = null;
            tile.Texture?.Dispose();
            tile.Texture = null;
            tile.Stale = true;
        }
    }
}
