#nullable enable
using System.Linq;
using System.Numerics;
using Content.Client._WG.AsfWatch;
using Content.Client._WG.SectorControl;
using Content.Client._WG.UserInterface.Controls;
using Content.Client.Paper.UI;
using Content.Shared.Paper;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.AsfWatch;

/// <summary>Every key anybody can press on the chart and the radar does what its tooltip says.</summary>
[TestFixture, TestOf(typeof(WGWatchWindow))]
public sealed class AsfWatchKeysTest : AsfWatchDeskTest
{
    private async Task Toggles(params string[] keys)
    {
        foreach (var key in keys)
        {
            var lit = Desk.Lamp(key);
            await Press(Words(key + "-tip"));
            Assert.That(Desk.Lamp(key), Is.Not.EqualTo(lit), $"{key} didn't switch.");
            await Press(Words(key + "-tip"));
            Assert.That(Desk.Lamp(key), Is.EqualTo(lit), $"{key} didn't switch back.");
        }
    }

    /// <summary>Picks a point on the chart and logs it there.</summary>
    private async Task Fix(float x, float y)
    {
        await ClickAt(Part("WGWatchPlot"), new Vector2(x, y));
        await Press(Words("plot-fix-tip"));
    }

    [Test]
    public async Task ChartKeysDoWhatTheySay()
    {
        await Open(Table);
        var range = Desk.Range;
        await Press(Words("minus-tip"));
        Assert.That(Desk.Range, Is.LessThan(range), "RNG - shows less.");
        await Press(Words("plus-tip"));
        Assert.That(Desk.Range, Is.EqualTo(range).Within(1), "RNG + shows it again.");
        await Toggles("fan", "grid", "names-key");

        var chart = Part("WGWatchPlot");
        await ClickAt(chart, new Vector2(500, 120));
        var picked = Desk.Cursor;
        Assert.That(picked.X, Is.GreaterThan(Desk.Middle.X), "A click right of the middle picks a point to the east.");
        Assert.That(picked.Y, Is.GreaterThan(Desk.Middle.Y), "A click above the middle picks a point to the north.");
        await Press(Words("focus-tip"));
        Assert.That(Desk.Middle, Is.EqualTo(picked), "FOCUS brings the picked point to the middle.");
        await Press(Words("fit-tip"));
        Assert.That(Desk.Middle, Is.EqualTo(Vector2.Zero), "FIT goes back to the sector centre.");
        Assert.That(Desk.Range, Is.EqualTo(range).Within(1));
        await Press(Words("focus"));
        Assert.That(Desk.Middle, Is.EqualTo(picked), "The button in the plan does the same as the key.");
        await ClickAt(Part("WGWatchHandle"), new Vector2(42, 40));
        Assert.That(Desk.Middle, Is.EqualTo(Vector2.Zero), "A tap on the stick resets the view.");

        await Press(Words("leg-tip"));
        Assert.That(Desk.Legs, Is.EqualTo(1));
        await Press(Words("leg"));
        Assert.That(Desk.Legs, Is.EqualTo(1), "The same position twice is one leg.");
        Assert.That(Shows(Words("leg-repeat")));
        for (var leg = 2; leg <= 16; leg++)
        {
            await ClickAt(chart, new Vector2(20 * leg, 100));
            await Press(Words("leg"));
        }
        Assert.That(Desk.Legs, Is.EqualTo(16));
        await ClickAt(chart, new Vector2(100, 400));
        await Press(Words("leg"));
        Assert.That(Desk.Legs, Is.EqualTo(16));
        Assert.That(Shows(Words("route-full", ("max", 16))));
        for (var leg = 15; leg >= 0; leg--)
        {
            await Press(Words("undo-tip"));
            Assert.That(Desk.Legs, Is.EqualTo(leg));
        }
        await Press(Words("undo-tip"));
        Assert.That(Shows(Words("no-legs")), "UNDO says so when there is nothing to undo.");
    }

    /// <summary>Each fix is deleted by itself, asks first and leaves the others' numbers, the route and UNDO alone.</summary>
    [Test]
    public async Task FixesAreDeletedApartFromUndo()
    {
        await Open(Table);
        Assert.That(Buttons(Words("fix-clear-tip")), Is.Empty, "There is nothing to clear yet.");
        for (var fix = 1; fix <= 6; fix++)
            await Fix(90 * fix, 150);
        Assert.That(Desk.Fixes, Is.EqualTo(new[] { 1, 2, 3, 4, 5, 6 }));
        await Press(Words("plot-fix"));
        Assert.That(Desk.Fixes, Is.EqualTo(new[] { 1, 2, 3, 4, 5, 6 }), "The same position isn't marked twice.");
        await Press(Words("leg"));

        var bin = (WGWarnButton) Buttons(Words("fix-delete", ("fix", Words("fix", ("n", 2))))).Single();
        await Arm(bin);
        await RunTicks(5);
        Assert.That(Desk.Fixes, Is.EqualTo(new[] { 1, 2, 3, 4, 5, 6 }), "One press deletes nothing.");
        // Whatever the rest of the wing does, it doesn't let go of the half-pressed key.
        await Client.WaitPost(() => Desk.Select(true));
        Assert.That(bin.IsArmed);
        await ClickControl(bin);
        Assert.That(Desk.Fixes, Is.EqualTo(new[] { 1, 3, 4, 5, 6 }));
        Assert.That(Desk.Legs, Is.EqualTo(1), "The route stays.");
        await Press(Words("undo-tip"));
        await Press(Words("undo-tip"));
        Assert.That(Desk.Legs, Is.Zero);
        Assert.That(Desk.Fixes, Is.EqualTo(new[] { 1, 3, 4, 5, 6 }), "UNDO never touches a fix.");

        await Press(Words("fix", ("n", 4)));
        var fourth = Desk.Cursor;
        await Press(Words("leg"));
        Assert.That(Desk.Legs, Is.EqualTo(1), "A row picks the position of its fix.");
        await Press(Words("lantern"));
        Assert.That(Desk.Cursor, Is.Not.EqualTo(fourth));
        await Fix(300, 300);
        Assert.That(Desk.Fixes, Is.EqualTo(new[] { 1, 3, 4, 5, 6, 7 }), "A deleted number isn't given to another fix.");

        await Press(Words("fix-clear-tip"));
        Assert.That(Desk.Fixes, Is.Empty);
        Assert.That(Desk.Legs, Is.EqualTo(1), "Clear All leaves the route.");
        Assert.That(Buttons(Words("fix-clear-tip")), Is.Empty, "There is nothing left to clear.");
        await Press(Words("plot-fix"));
        Assert.That(Desk.Fixes, Is.EqualTo(new[] { 1 }), "An empty chart counts from one again.");
    }

    /// <summary>The list holds the last 32 fixes and shows the newest.</summary>
    [Test]
    public async Task AFullChartLosesItsOldestFix()
    {
        await Open(Table);
        for (var fix = 1; fix <= 33; fix++)
            await Fix(20 * fix, 200);
        Assert.That(Desk.Fixes, Is.EqualTo(Enumerable.Range(2, 32)));
        var list = Part("WGWatchFixList");
        var newest = Buttons(Words("fix", ("n", 33))).Single();
        await Until(() => newest.GlobalPosition.Y + newest.Height <= list.GlobalPosition.Y + list.Height + 1,
            "The newest fix is out of sight.");
    }

    [Test]
    public async Task RadarKeysDoWhatTheySay()
    {
        await Open(Radar);
        var radar = Desk.Scanner!;
        var range = Desk.Range;
        await Press(Words("minus-tip"));
        await Until(() => Desk.Range < range, "RNG - shows less.");
        await Press(Words("plus-tip"));
        await Until(() => MathF.Abs(Desk.Range - range) < 1, "RNG + shows it again.");
        await Toggles("iff", "tools", "sweep", "rings", "ebl", "vrm");

        var labels = radar.ShowIFF;
        await Press(Words("iff-tip"));
        Assert.That(radar.ShowIFF, Is.Not.EqualTo(labels), "IFF switches the labels.");
        await Press(Words("iff-tip"));
        var tools = GetControlFromField<Control>("_radarModeButtons", radar);
        Assert.That(tools.Visible, Is.False);
        await Press(Words("tools-tip"));
        Assert.That(tools.Visible, "TOOLS shows the radar's own buttons.");
        await Press(Words("tools-tip"));
        Assert.That(tools.Visible, Is.False);

        var post = Desk.Middle;
        await Client.WaitPost(() => radar.Offset = radar.TargetOffset = new Vector2(80, -40));
        Assert.That(Desk.Middle, Is.Not.EqualTo(post));
        await Press(Words("centre-tip"));
        Assert.That(Desk.Middle, Is.EqualTo(post), "CENTRE returns to the console.");

        await ClickAt(radar, new Vector2(400, 200));
        Assert.That(Desk.Cursor, Is.Not.EqualTo(post), "A click on the glass moves the cursor.");
        await Press(Words("plot-fix-tip"));
        await ClickAt(radar, new Vector2(300, 300));
        await ClickAt(Part("WGWatchHandle", 1), new Vector2(42, 40));
        Assert.That(Desk.Fixes, Is.EqualTo(new[] { 1, 2 }), "LOG FIX and a tap on the ball each mark the cursor.");
        await Press(Words("chart"));
        Assert.That(Buttons(Words("fix", ("n", 2))), Has.Length.EqualTo(1), "The chart lists the radar's fixes.");
    }

    [Test]
    public async Task TabsOpenTheirPages()
    {
        await Open(Radar);
        await Press(Words("chart"));
        Assert.That(Desk.IsChart);
        await Press(Words("radar"));
        Assert.That(Desk.IsChart, Is.False);
        await Press(Words("reports-tab"));
        await Press(Words("ship-tab"));
        Assert.That(Shows(Words("locked")), "The records stay closed to somebody without the watch.");
        foreach (var closed in new[] { "book", "roster", "duty" })
        {
            await Press(Words(closed));
            Assert.That(Desk.ShowingBook || Desk.ShowingRegister, Is.False, closed);
        }

        int Maps() => UiMan.WindowRoot.Children.OfType<WGSectorMapWindow>().Count();
        await Press(Words("public"));
        await Press(Words("public"));
        Assert.That(Maps(), Is.EqualTo(1), "SECTOR opens one map and keeps to it.");
        await Client.WaitPost(() => GetWindow<WGSectorMapWindow>().Close());
        await Press(Words("close"));
        await Until(() => !TryFindWindow<WGWatchWindow>(out _), "The desk didn't close.");
    }

    /// <summary>The Vanguard's desk keeps its course and its fixes beside both instruments, and nothing of the ASF's.</summary>
    [Test]
    public async Task PlotterKeysDoWhatTheySay()
    {
        await Open(Plotter, "WGAsfEnvoy");
        await RunTicks(30);
        foreach (var asf in new[] { "book", "roster", "sos", "duty", "reports-tab" })
            Assert.That(Buttons(Words(asf)), Is.Empty, $"Even the Envoy finds no {asf} at a Vanguard desk.");
        await Press(Words("pdv-chart"));
        Assert.That(Desk.IsChart);
        await Press(Words("radar"));
        Assert.That(Desk.IsChart, Is.False);

        var home = Desk.Middle;
        await ClickAt(Desk.Scanner!, new Vector2(400, 200));
        var first = Desk.Cursor;
        await Press(Words("pdv-mark-tip"));
        await Press(Words("leg"));
        await ClickAt(Desk.Scanner!, new Vector2(300, 300));
        var second = Desk.Cursor;
        await Press(Words("pdv-mark"));
        await Press(Words("leg"));
        Assert.That(Desk.Fixes, Is.EqualTo(new[] { 1, 2 }), "Both MARK keys mark the cursor.");
        await Press(Words("leg"));
        Assert.That(Desk.Legs, Is.EqualTo(2), "The same position twice is one leg.");
        Assert.That(Shows(Words("leg-repeat")));

        string Course(Vector2 run) => Words("position",
            ("bearing", ((int) MathF.Round(MathF.Atan2(run.X, run.Y) * 180 / MathF.PI + 360) % 360).ToString("000")),
            ("km", (run.Length() / 1000).ToString("0.00")));
        Assert.That(Shows(Course(second - first)), "A leg is measured from the turn before it.");
        await Press(Course(first - home));
        Assert.That(Desk.Cursor, Is.EqualTo(first), "A line on the strip picks its turn.");

        await Press(Words("focus"));
        Assert.That(Desk.IsChart, "FOCUS shows the point on the paper plot.");
        Assert.That(Desk.Middle, Is.EqualTo(first));
        await Press(Words("fix-delete", ("fix", Words("fix", ("n", 1)))));
        Assert.That(Desk.Fixes, Is.EqualTo(new[] { 2 }));
        await Press(Words("pdv-home"));
        Assert.That(Desk.Cursor, Is.EqualTo(home));
        await Press(Words("undo"));
        await Press(Words("undo-tip"));
        Assert.That(Desk.Legs, Is.Zero, "UNDO on the strip and on the deck each take one leg.");
        await Press(Words("undo"));
        Assert.That(Shows(Words("no-legs")));
        Assert.That(Desk.Fixes, Is.EqualTo(new[] { 2 }), "UNDO never touches a fix.");
        await Press(Words("fix-clear-tip"));
        Assert.That(Desk.Fixes, Is.Empty);
    }

    /// <summary>The portable book is written and stamped on the ordinary paper under its pages.</summary>
    [Test]
    public async Task TheLooseBookOpensItsPaper()
    {
        await SpawnTarget("WGAsfWatchLogbook");
        await Server.WaitPost(() => SEntMan.System<SharedUserInterfaceSystem>()
            .OpenUi(STarget!.Value, PaperComponent.PaperUiKey.Key, SPlayer));
        await Until(() => TryFindWindow<WGWatchPaperWindow>(out _), "The book never opened.");
        await RunTicks(10);
        async Task Turn(string key) =>
            await ClickControl(Seen<BaseButton>(GetWindow<WGWatchPaperWindow>()).First(b => b.ToolTip == Words(key)));

        Assert.That(TryFindWindow<PaperWindow>(out _), Is.False);
        await Turn("edit-paper");
        Assert.That(TryFindWindow<PaperWindow>(out _), "Paper and Stamps opens the paper.");
        await Turn("close");
        Assert.That(TryFindWindow<WGWatchPaperWindow>(out _) || TryFindWindow<PaperWindow>(out _), Is.False,
            "The cross closes the book and its paper.");
    }
}
