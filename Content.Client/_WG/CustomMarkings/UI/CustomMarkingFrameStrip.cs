using Content.Client._WG.Stylesheets;
using Content.Client.Stylesheets;
using Content.Shared._WG.CustomMarkings;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.CustomMarkings.UI;

/// <summary>
/// A marking's frames as a row of small previews with their times: clicking one picks it to draw on, and dragging
/// it along the row moves it there.
/// </summary>
public sealed class CustomMarkingFrameStrip : WGFrameStrip
{
    private readonly List<(ContainerButton Tile, CustomMarkingCanvas Preview, Label Time)> _tiles = new();

    /// <summary>Sets up a preview made for a new frame like the window's other previews.</summary>
    public Action<CustomMarkingCanvas>? SetUpPreview;

    public IEnumerable<CustomMarkingCanvas> Previews
    {
        get
        {
            foreach (var tile in _tiles)
            {
                yield return tile.Preview;
            }
        }
    }

    /// <summary>Shows a preview of each frame of the art on a facing, with the one drawn on picked out.</summary>
    public void Refresh(CustomMarkingArt art, int facing, int picked)
    {
        while (_tiles.Count < art.Frames)
        {
            AddTile();
        }

        while (_tiles.Count > art.Frames)
        {
            _tiles[^1].Tile.Orphan();
            _tiles.RemoveAt(_tiles.Count - 1);
            Tiles.RemoveAt(Tiles.Count - 1);
        }

        for (var i = 0; i < _tiles.Count; i++)
        {
            var (tile, preview, time) = _tiles[i];
            preview.Art = art;
            preview.ArtFrame = i;
            preview.Facing = facing;
            tile.Pressed = i == picked;
            time.Text = Loc.GetString("wg-custom-marking-editor-frame-seconds", ("seconds", Seconds(art.GetFrameTime(i))));
        }

        Reveal(picked);
    }

    /// <summary>A frame time in milliseconds as seconds to show, to two decimals: a float would show all its digits.</summary>
    public static double Seconds(int milliseconds)
    {
        return Math.Round(milliseconds / 1000.0, 2);
    }

    private void AddTile()
    {
        var preview = new CustomMarkingCanvas(1, false);
        SetUpPreview?.Invoke(preview);
        var time = new Label
        {
            Align = Label.AlignMode.Center,
            StyleClasses = { StyleNano.StyleClassLabelSmall },
        };

        // The strip takes the clicks, so a frame can be dragged from anywhere on it.
        var tile = new ContainerButton
        {
            StyleClasses = { ContainerButton.StyleClassButton, StyleWolfgate.StyleClassCreatorToggle },
            ToggleMode = true,
            MouseFilter = MouseFilterMode.Ignore,
            Children =
            {
                new BoxContainer
                {
                    Orientation = LayoutOrientation.Vertical,
                    SeparationOverride = 0,
                    Margin = new Thickness(0, -3),
                    Children = { preview, time },
                },
            },
        };

        _tiles.Add((tile, preview, time));
        Tiles.Add(tile);
        AddChild(tile);
    }
}
