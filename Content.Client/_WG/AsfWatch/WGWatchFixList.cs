using System.Linq;
using System.Numerics;
using Content.Client._WG.FontAwesome;
using Content.Client._WG.UserInterface.Controls;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Timing;
using static Content.Client._WG.AsfWatch.WGWatchSurface;
using static Robust.Client.UserInterface.StylesheetHelpers;
using static Robust.Client.UserInterface.Controls.Label.AlignMode;

namespace Content.Client._WG.AsfWatch;

/// <summary>
/// The fixes on this window's chart, each with a key of its own that deletes it. It lies over the wing rather than in it,
/// so a redraw there neither scrolls it back nor lets go of a half-pressed delete.
/// </summary>
internal sealed class WGWatchFixList : Control
{
    private const int Wide = 289, Pitch = 34, Shown = 3;
    private readonly string _idle, _picked, _hover;
    private readonly WGWatchPlot _plot;
    private readonly Action<string> _changed;
    private readonly WGWatchSurface _rows = new();
    private readonly ScrollContainer _view = new() { HScrollEnabled = false };
    private readonly List<(WGWatchFix Fix, WGWatchKey Key, Label Name)> _listed = new();
    private readonly WGWatchKey _homeKey;
    private readonly Label _homeName;
    private readonly Label _homePosition;
    private readonly Label _count;
    private readonly WGWarnButton _clear;
    private bool _toNewest;

    /// <param name="plot">The chart whose fixes these are.</param>
    /// <param name="changed">Called when a row was picked or deleted, with what to tell the officer, if anything.</param>
    internal WGWatchFixList(WGWatchPlot plot, Action<string> changed)
    {
        _plot = plot;
        _changed = changed;
        (_idle, _picked, _hover) = plot.Vanguard ? ("#3a2a20", "#684424", "#533b28") : ("#242531", "#493c34", "#48382a");
        var face = new WGWatchSurface();
        AddChild(face);
        face.Type(L("fixes"),0,0,112,24,plot.Vanguard ? Brass : Lilac,9,"Mono");
        _count = face.Type("",112,0,70,24,Grey,9,"Mono",Right);
        _clear = face.Put(Delete(L("fix-clear"), Face("PlexBold",9), L("fix-clear-tip"), () =>
        {
            _plot.Fixes.Clear();
            _changed(L("fix-cleared"));
        }),203,0,86,24);
        var home = L(plot.Vanguard ? "pdv-home" : "lantern");
        _homeKey = face.Key(0,29,Wide,32,()=>Pick(_plot.Home),home,_idle);
        _homeName = face.Type(home,10,29,121,32,White,10,"PlexBold");
        _homePosition = face.Type("",117,29,162,32,Grey,9,"Mono",Right);
        face.Put(_view,0,29+Pitch,Wide,Shown*Pitch-2);
        _view.AddChild(_rows);
        List();
    }

    private void Pick(Vector2 position)
    {
        _plot.Cursor = position;
        _changed("");
    }

    /// <summary>Follows the chart: new rows when its fixes changed, otherwise only which one the cursor is on.</summary>
    internal void Refresh()
    {
        if (!_listed.Select(row => row.Fix).SequenceEqual(_plot.Fixes))
            List();
        _count.Text = $"{_plot.Fixes.Count} / {WGWatchPlot.MaxFixes}";
        _homePosition.Text = WGWatchPlot.PositionText(_plot.Home);
        Mark(_homeKey,_homeName,_plot.Home);
        foreach (var (fix, key, name) in _listed)
            Mark(key,name,fix.Position);
    }

    private void Mark(WGWatchKey key, Label name, Vector2 position)
    {
        var picked = position == _plot.Cursor;
        key.Fill = C(picked ? _picked : _idle);
        name.FontColorOverride = C(picked ? Brass : White);
    }

    private void List()
    {
        var fixes = _plot.Fixes;
        _toNewest |= fixes.Count > 0 && (_listed.Count == 0 || fixes[^1].Number > _listed[^1].Fix.Number);
        _listed.Clear();
        _rows.RemoveAllChildren();
        // The scroll bar takes the right-hand edge once there is something to scroll.
        var wide = fixes.Count > Shown ? Wide-14 : Wide;
        var y = 0;
        foreach (var fix in fixes)
        {
            var key = _rows.Key(0,y,wide-34,32,()=>Pick(fix.Position),fix.Name,_idle);
            var name = _rows.Type(fix.Name,10,y,82,32,White,10,"PlexBold");
            _rows.Type(WGWatchPlot.PositionText(fix.Position),92,y,wide-134,32,Grey,9,"Mono",Right);
            var delete = _rows.Put(Delete("",WGFontAwesome.Font(WGFontAwesomeStyle.Solid,10),
                Loc.GetString("wg-watch-fix-delete",("fix",fix.Name)), () =>
                {
                    _plot.Fixes.Remove(fix);
                    _changed(Loc.GetString("wg-watch-fix-deleted",("fix",fix.Name)));
                }),wide-32,y,32,32);
            WGFontAwesome.SetIcon(delete.Label,"trash-can",10);
            delete.Warning = Loc.GetString(Warning("delete"),("fix",fix.Name));
            _listed.Add((fix,key,name));
            y += Pitch;
        }
        _rows.MinSize = new Vector2(wide,Math.Max(0,y-2));
        _clear.Visible = fixes.Count > 0;
        _clear.Warning = Loc.GetString(Warning("clear"),("count",fixes.Count));
    }

    /// <summary>Only the ASF's warnings speak of a watch log.</summary>
    private string Warning(string key) => (_plot.Vanguard ? "wg-watch-pdv-fix-" : "wg-watch-fix-") + key + "-warn";

    /// <summary>The usual delete, which asks for a second press, in this desk's colours.</summary>
    private WGWarnButton Delete(string text, Font font, string tip, Action act)
    {
        var button = new WGWarnButton
        {
            Text = text, ToolTip = tip, TextAlign = Center,
            Stylesheet = new Stylesheet(new StyleRule[]
            {
                Element<WGWarnButton>().Prop(ContainerButton.StylePropertyStyleBox,new StyleBoxFlat(C(_idle))),
                Element<WGWarnButton>().Pseudo(ContainerButton.StylePseudoClassHover)
                    .Prop(ContainerButton.StylePropertyStyleBox,new StyleBoxFlat(C(_hover))),
                Element<Label>().Prop(Label.StylePropertyFont,font).Prop(Label.StylePropertyFontColor,C(Grey)),
            }),
        };
        button.OnConfirmed += _ => act();
        return button;
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        // The scroll bar learns how long the list is only when it has been laid out.
        if (!_toNewest || !_view.IsArrangeValid || !_rows.IsArrangeValid)
            return;
        _toNewest = false;
        _view.VScrollTarget = float.MaxValue;
    }
}
