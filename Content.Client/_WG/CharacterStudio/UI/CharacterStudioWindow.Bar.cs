using Content.Client._WG.CustomMarkings.UI;
using Content.Client._WG.Stylesheets;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.CharacterStudio.UI;

// The bar beside what is picked on the canvas, with what is done to it most. All of it is in the panels or beside Add too.
public sealed partial class CharacterStudioWindow
{
    private PanelContainer _bar = default!;
    private Control _barLayer = default!;
    private Button _barReset = default!;
    private ContainerButton _barPaint = default!;
    private ContainerButton _barShape = default!;
    private BaseButton _barCopy = default!;
    private BaseButton _barMirror = default!;
    private BaseButton _barMerge = default!;
    private BaseButton _barRemove = default!;

    /// <summary>Whether the room has the bar: not where clicks draw, nor in Animate, where the body moves about under it.</summary>
    private bool ShowsBar => _room is StudioRoom.Build or StudioRoom.Dress or StudioRoom.Check && _mode != StudioMode.Frame;

    private void BuildBar()
    {
        _barPaint = GlyphButton("paintbrush", () => SetRoom(StudioRoom.Paint));
        _barPaint.ToolTip = Loc.GetString("wg-studio-bar-paint");
        _barShape = GlyphButton("person", () => SetRoom(StudioRoom.Build, StudioTab.Shape));
        _barShape.ToolTip = Loc.GetString("wg-studio-bar-shape");
        _barCopy = GlyphButton("clone", CopyPart);
        _barMirror = Command("mirror", "wg-character-studio-part-mirror", MirrorPart);
        _barMerge = GlyphButton("arrows-down-to-line", Merge);
        _barRemove = Command("trash", "wg-character-studio-part-remove", Remove);
        _barReset = TextButton("wg-studio-tool-item-reset", ResetAnchor);
        var layer = Row(_barPaint, _barShape, _barCopy, _barMirror, _barMerge, _barRemove);
        layer.SeparationOverride = 0;
        _barLayer = layer;
        // The heading over the canvas and the panel say what it is, and a short bar finds a place beside the art.
        var row = Row(_barLayer, _barReset);
        row.SeparationOverride = 0;
        _bar = new PanelContainer { StyleClasses = { StyleWolfgate.StyleClassCreatorFloat }, MouseFilter = MouseFilterMode.Stop, Visible = false, Children = { row } };
        _canvasHost.Bar = _bar;
    }

    /// <summary>Shows the bar for what is picked, beside where that is on the canvas, or hides it while there is nothing to put it beside.</summary>
    private void FillBar()
    {
        var beside = ShowsBar && _dragFrom == null && !_stroking && Selected is { } picked && ShapeOf(picked) is { } shape ? shape.Bounds : (UIBox2i?) null;
        // An item that is where it goes by itself has nothing to start over.
        if (Selected is { Item: not null } && _anchorReset.Disabled)
            beside = null;

        if (beside != null && Selected is { } target)
        {
            var item = target.Item != null;
            _barLayer.Visible = !item;
            _barReset.Visible = item;
            _barShape.Visible = _room != StudioRoom.Build && PickedPart != null;
            _barCopy.Visible = _barMirror.Visible = PickedPart != null;
            // They do what those beside Add do, and can't when those can't.
            foreach (var (here, there) in new[] { (_barCopy, _copyPart), (_barMirror, _mirrorPart), (_barMerge, _merge), (_barRemove, _remove), (_barReset, _anchorReset) })
            {
                here.Disabled = there.Disabled;
                here.ToolTip = there.ToolTip;
            }
        }

        _canvasHost.PlaceBar(beside, beside == null ? null : Drawn);
    }
}
