#nullable enable
using System.Linq;
using System.Numerics;
using Content.Client._WG.AsfWatch;
using Content.Server._WG.AsfWatch;
using Content.Server._WG.ShipPa;
using Content.Server.Shuttles.Components;
using Content.Shared._WG.AsfWatch;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.AsfWatch;

/// <summary>Every button of the register, the logbook and the handover, pressed at the desk and read from the station's book.</summary>
[TestFixture, TestOf(typeof(WGWatchWindow))]
public sealed class AsfWatchOfficerTest : AsfWatchDeskTest
{
    private WGWatchBook Book => SEntMan.GetComponent<WGWatchStationComponent>(Home).Book;
    private WGWatchBook.Traveller Who(string name) => Book.Active.Values.Single(p => p.Name == name);
    private WGWatchBook.Passage Ship(string name) => Book.Trips.Values.Single(p => p.Ship == name);

    private WGWatchOfficer Officer(EntityUid body, bool envoy = false)
    {
        var crew = SEntMan.GetComponent<WGWatchCrewComponent>(body);
        return new WGWatchOfficer(crew.Number, crew.Name, envoy);
    }

    /// <summary>Somebody else of Lantern Post's crew, in reach of the desk.</summary>
    private async Task<ICommonSession> Colleague(string job, string name)
    {
        var session = await Server.AddDummySession("WGWatchColleague");
        await Server.WaitPost(() =>
        {
            var body = SEntMan.SpawnAttachedTo(PlayerPrototype, SEntMan.GetCoordinates(PlayerCoords));
            Server.PlayerMan.SetAttachedEntity(session, body);
            Enlist(session, body, job, name);
        });
        return session;
    }

    /// <summary>An order straight into the book: a colleague's, or one of too many to press for.</summary>
    private async Task Enter(WGWatchOfficer who, WGWatchOrder order, WGWatchOfficer? to = null, string text = "", string names = "")
    {
        await Server.WaitAssertion(() =>
        {
            var request = new WGWatchRequest { Order = order, Revision = Book.Revision, Id = to?.Id ?? 0, Text = text, Names = names };
            Assert.That(Book.Apply(who, request, Server.ResolveDependency<IGameTiming>().CurTime, true, to), Is.Null, order.ToString());
            SEntMan.System<WGWatchSystem>().Refresh(Home);
        });
        await RunTicks(10);
    }

    private async Task TakeTheWatch()
    {
        await Until(() => Buttons(Words("duty")).Length > 0, "The desk never joined the register.");
        await RunTicks(20);
        await Press(Words("duty"));
        Assert.That(Desk.ShowingRegister, "Change of Watch opens its page.");
        await Press(Words("take"));
        await Until(() => Book.Holder?.Name == "Vale", "Take the Watch did nothing.");
        await RunTicks(10);
    }

    /// <summary>Opens a passage from the register page.</summary>
    private async Task File(string ship, string names)
    {
        await Press(Words("file"));
        await Type("ship", ship);
        await Type("names", names);
        await Press(Words("save"));
        await Until(() => Book.Trips.Values.Any(p => p.Ship == ship), $"New Passage never opened {ship}.");
        await RunTicks(10);
    }

    [Test]
    public async Task RegisterButtonsDoWhatTheySay()
    {
        await Open(Radar, "WGAsfColonist");
        await TakeTheWatch();
        await File("Porter", "Iri, Fen");
        await File("Lamplighter", "");

        await Press("Porter");
        await Press(Words("add"));
        await Type("names", "Nia");
        await Press(Words("cancel"));
        Assert.That(Book.Active, Has.Count.EqualTo(2), "Cancel adds nobody.");
        await Press(Words("add"));
        await Type("names", "Nia");
        await Press(Words("save"));
        await Until(() => Book.Active.Count == 3, "Add Crew did nothing.");
        await RunTicks(10);

        await Press(Words("report"));
        await Type("report-hint", "Aft deck");
        await Press(Words("save"));
        await Until(() => Ship("Porter").Report.Contains("Aft deck"), "Log Report did nothing.");
        await RunTicks(10);

        var lamplighter = Ship("Lamplighter").Id;
        await Press(Words("lift"));
        await Press(Words("cancel"));
        Assert.That(Who("Iri").Lift, Is.Zero, "Cancel leaves the choice of a lift.");
        await Press(Words("lift"));
        await Press("Lamplighter");
        await Until(() => Who("Iri").Lift == lamplighter, "Arrange Lift did nothing.");
        await RunTicks(10);
        await Press(Words("cancel"));
        await Until(() => Who("Iri").Lift == 0, "Cancel didn't call off the lift.");
        await RunTicks(10);
        await Press(Words("lift"));
        await Press("Lamplighter");
        await Until(() => Who("Iri").Lift == lamplighter, "The second lift wasn't arranged.");
        await RunTicks(10);
        await Press(Words("board"));
        await Until(() => Who("Iri").Aboard == lamplighter, "Confirm Aboard did nothing.");
        await RunTicks(10);

        await Press(Words("mark"));
        await Until(() => Who("Fen").Missing, "Report Missing did nothing.");
        await RunTicks(10);
        await Press(Words("sighted"));
        await Until(() => !Who("Fen").Missing, "Sighted did nothing.");
        await RunTicks(10);

        await Type("find", "Lampl");
        await Press(Words("search"));
        await Until(() => Buttons("Porter").Length == 0, "Search still shows the other ship.");
        await Press(Words("clear"));
        await Until(() => Buttons("Porter").Length > 0, "Clear doesn't bring every ship back.");
        await RunTicks(10);

        await Press("Porter");
        await Press(Words("home"));
        await Press(Words("home"));
        await Until(() => Book.Active.Count == 1, "Home didn't account for the two on Porter.");
        await RunTicks(10);
        await Press(Words("dock"));
        await Until(() => Ship("Porter").Docked, "Dock did nothing.");
        await RunTicks(10);
        await Press(Words("close"), 1);
        await Until(() => Book.Trips.Count == 1, "Close did nothing.");
        await RunTicks(10);

        await Press(Words("return-desk"));
        Assert.That(Desk.ShowingRegister, Is.False);
        await Press(Words("manage"));
        Assert.That(Desk.ShowingRegister, "Open Crew Register opens it from the wing.");
        await Press(Words("duty"), 1);
        await Press(Words("back"));
        await Press(Words("duty"), 1);
        await Press(Words("stand"));
        await Until(() => Book.Holder == null, "Stand Down did nothing.");
        await Until(() => !Desk.ShowingRegister, "The register stays open without the watch.");
    }

    /// <summary>The corner desk is as much a watch desk as the console.</summary>
    [Test]
    public async Task TheCornerDeskKeepsTheRegister()
    {
        await Open(Corner, "WGAsfColonist");
        await TakeTheWatch();
        await File("Porter", "Iri");
        await Press(Words("return-desk"));
        await Press(Words("book"));
        Assert.That(Desk.ShowingBook, "Logbook opens the journal.");
    }

    /// <summary>The Envoy takes and leaves the watch, offers it to whoever waits at the desk and relieves who holds it.</summary>
    [Test]
    public async Task EnvoyButtonsDoWhatTheySay()
    {
        await Open(Radar, "WGAsfEnvoy");
        var session = await Colleague("WGAsfColonist", "Dawn");
        var dawn = session.AttachedEntity!.Value;
        await TakeTheWatch();
        await Press(Words("duty"), 1);
        await Press(Words("stand"));
        await Until(() => Book.Holder == null, "Stand Down did nothing.");
        await RunTicks(10);
        await Press(Words("duty"), 1);
        var offer = Words("offer", ("name", "Dawn"));
        Assert.That(Buttons(offer), Is.Empty, "The watch is offered at the desk only.");
        await Server.WaitPost(() => SEntMan.System<WGWatchSystem>().Open(STarget!.Value, dawn, Home));
        await Until(() => Buttons(offer).Length == 1, "The Envoy can't offer the watch to somebody at the desk.");
        await RunTicks(10);

        await Press(offer);
        await Until(() => Book.Offered?.Name == "Dawn", "Offer the Watch did nothing.");
        await RunTicks(10);
        await Press(Words("duty"), 1);
        await Press(Words("withdraw", ("name", "Dawn")));
        await Until(() => Book.Offered == null, "Withdraw the Offer did nothing.");
        await RunTicks(10);
        await Press(Words("duty"), 1);
        await Press(offer);
        await Until(() => Book.Offered?.Name == "Dawn", "The second offer wasn't made.");
        await Enter(Officer(dawn), WGWatchOrder.Accept);
        Assert.That(Book.Holder?.Name, Is.EqualTo("Dawn"));
        await Press(Words("duty"), 1);
        await Press(Words("relieve", ("name", "Dawn")));
        await Until(() => Book.Holder == null, "Relieve did nothing.");
        await Server.RemoveDummySession(session);
    }

    /// <summary>Eight ships, and seven people on one of them, need a second page on the desk and in the register.</summary>
    [Test]
    public async Task PagesTurnAndTheDeskFindsShips()
    {
        await Open(Radar, "WGAsfColonist");
        await TakeTheWatch();
        await Press(Words("return-desk"));
        var vale = Officer(SPlayer);
        await Enter(vale, WGWatchOrder.File, text: "Ship 1", names: "Ada, Bo, Cy, Eli, Fay, Gil, Hal");
        for (var ship = 2; ship <= 8; ship++)
            await Enter(vale, WGWatchOrder.File, text: $"Ship {ship}");

        Assert.That(Buttons("Ship 8"), Is.Empty);
        await Press(Words("next"));
        await Until(() => Buttons("Ship 8").Length == 1, "Next on the desk doesn't turn the page.");
        await RunTicks(10);
        await Press(Words("prev"));
        await Until(() => Buttons("Ship 8").Length == 0, "Previous on the desk doesn't turn it back.");
        await RunTicks(10);
        await Type("find", "Ship 8");
        await Press(Words("search"));
        await Until(() => Buttons("Ship 8").Length == 1 && Buttons("Ship 1").Length == 0, "The desk's search doesn't find a ship.");
        await RunTicks(10);
        await Type("find", "");
        await Press(Words("search"));
        await Until(() => Buttons("Ship 1").Length == 1, "An empty search doesn't bring every ship back.");
        await RunTicks(10);
        await Press("Ship 1");
        Assert.That(Shows(Words("last-report")), "A row opens the ship's own page.");
        Assert.That(Shows("Ada"));

        // The desk's own page has no pager, so these are the register's: ships first, then people.
        await Press(Words("manage"));
        int Aboard() => Buttons(Words("home")).Length;
        Assert.That(Aboard(), Is.EqualTo(6));
        await Press(Words("next"), 1);
        await Until(() => Aboard() == 1, "Next in the register doesn't turn the page of people.");
        await RunTicks(10);
        await Press(Words("prev"));
        await Until(() => Aboard() == 6, "Previous in the register doesn't turn it back.");
        await RunTicks(10);
        await Press(Words("next"));
        await Until(() => Buttons("Ship 8").Length == 1, "Next in the register doesn't turn the page of ships.");
        await RunTicks(10);
        await Press(Words("prev"));
        await Until(() => Buttons("Ship 8").Length == 0, "Previous in the register doesn't turn that back.");
    }

    /// <summary>The register lies on the desk, so it goes when the desk does, and the next desk opens it again.</summary>
    [Test]
    public async Task TheRegisterGoesWithItsDesk()
    {
        await Open(Radar, "WGAsfColonist");
        await TakeTheWatch();
        Assert.That(Desk.ShowingRegister);
        await Press(Words("close"));
        await Until(() => !TryFindWindow<WGWatchWindow>(out _), "The desk didn't close.");
        await RunTicks(10);

        await SitDown();
        await Press(Words("roster"));
        Assert.That(Desk.ShowingRegister, "The register opens at the next visit.");
        await WalkAway();

        await SitDown();
        await Press(Words("roster"));
        Assert.That(Desk.ShowingRegister);
        var name = ServerSession.Name;
        await Pair.Disconnect();
        Client.SetConnectTarget(Server);
        await Client.WaitPost(() => Client.ResolveDependency<IClientNetManager>().ClientConnect(null!, 0, name));
        await Pair.RunTicksSync(10);
        await Server.WaitPost(() => Server.PlayerMan.SetAttachedEntity(Server.PlayerMan.Sessions.Single(), SPlayer));
        await Until(() => TryFindWindow<WGWatchWindow>(out _), "The desk isn't open any more after the connection was lost.");
        await Until(() => Shows("Vale"), "The open desk doesn't know its officer again after the connection was lost.");
        await Press(Words("roster"));
        Assert.That(Desk.ShowingRegister, "The register doesn't open after the connection was lost.");
    }

    [Test]
    public async Task LogbookButtonsDoWhatTheySay()
    {
        await Open(Radar, "WGAsfColonist");
        await TakeTheWatch();
        await Press(Words("return-desk"));
        for (var fix = 1; fix <= 9; fix++)
        {
            await ClickAt(Desk.Scanner!, new Vector2(60 * fix, 200));
            await Press(Words("plot-fix-tip"));
            await Until(() => Book.Log.Count == fix + 1, $"Fix {fix} never reached the log.");
            await RunTicks(5);
        }
        Assert.That(Shows(Words("fix", ("n", 9)) + "\n" + Words("origin") + "  " + Position(Desk.Cursor)), "The desk says which fix it logged.");

        // Fixes taken off the chart stay in the log.
        await Press(Words("chart"));
        await Press(Words("fix-delete", ("fix", Words("fix", ("n", 9)))));
        await Press(Words("fix-clear-tip"));
        Assert.That(Desk.Fixes, Is.Empty);
        Assert.That(Book.Log, Has.Count.EqualTo(10), "The log keeps what was signed into it.");

        await Press(Words("book"), 1);
        Assert.That(Desk.ShowingBook, "LOG opens the logbook.");
        Assert.That(Shows("03 - 04 / 04"));
        await Press("<");
        Assert.That(Shows("01 - 02 / 04"));
        await Press(Words("latest"));
        Assert.That(Shows("03 - 04 / 04"));
        await Press("<");
        await Press(">");
        Assert.That(Shows("03 - 04 / 04"));

        LineEdit Pen() => Seen<LineEdit>(Desk).Single();
        await Press(Words("sign"));
        Assert.That(Pen().Visible, "With nothing written, Sign & Enter hands over the pen.");
        await Client.WaitPost(() => Pen().SetText("Keep the lamp lit.", true));
        await Press(Words("sign"));
        await Until(() => Book.Log[^1].Detail == "Keep the lamp lit.", "Sign & Enter did nothing.");
        Assert.That(Book.Log[^1].Author, Is.EqualTo("Vale"));
        await RunTicks(10);
        await Press(Words("close"), 1);
        Assert.That(Desk.ShowingBook, Is.False, "The cross closes the book");
        Assert.That(TryFindWindow<WGWatchWindow>(out _), "and not the desk.");
    }

    private string Position(Vector2 at)
    {
        var bearing = (int) MathF.Round(MathF.Atan2(at.X, at.Y) * 180 / MathF.PI + 360) % 360;
        return Words("position", ("bearing", bearing.ToString("000")), ("km", (at.Length() / 1000).ToString("0.00")));
    }

    /// <summary>The Envoy's offer comes to the page the relief officer waits on, and an entry by one never stops the other's pen.</summary>
    [Test]
    public async Task ReliefKeepsThePageTheOfferComesTo()
    {
        await Open(Radar, "WGAsfColonist");
        var session = await Colleague("WGAsfEnvoy", "Lark");
        await Until(() => SEntMan.GetComponent<WGWatchStationComponent>(Home).EnvoyPresent, "The Envoy isn't on station.");
        await RunTicks(10);
        var envoy = Officer(session.AttachedEntity!.Value, true);
        var vale = Officer(SPlayer);

        await Press(Words("duty"));
        Assert.That(Buttons(Words("take")), Is.Empty, "With an Envoy about, nobody helps themselves to the watch.");
        await Enter(envoy, WGWatchOrder.TakeWatch);
        Assert.That(Desk.ShowingRegister, "Somebody else's entry closes the page the relief officer waits on.");
        await Enter(envoy, WGWatchOrder.Offer, vale);
        Assert.That(Desk.ShowingRegister, "The offer closes the page it is answered on.");
        await Press(Words("decline"));
        await Until(() => Book.Offered == null, "Decline Relief did nothing.");
        await RunTicks(10);
        await Press(Words("return-desk"));
        await Enter(envoy, WGWatchOrder.Offer, vale);
        Assert.That(Shows(Words("invited")), "The desk tells the officer that the watch is offered.");
        await Press(Words("duty"));
        await Press(Words("accept"));
        await Until(() => Book.Holder?.Name == "Vale", "Accept the Watch did nothing.");
        await RunTicks(10);

        var field = Seen<LineEdit>(Desk).Last(f => f.PlaceHolder == Words("find"));
        await Client.WaitPost(() =>
        {
            field.GrabKeyboardFocus();
            field.SetText("Por", true);
        });
        await Enter(envoy, WGWatchOrder.Sign, text: "Relief is at the desk.");
        var again = Seen<LineEdit>(Desk).Last(f => f.PlaceHolder == Words("find"));
        Assert.Multiple(() =>
        {
            Assert.That(again, Is.Not.SameAs(field), "Precondition: the entry drew the page again.");
            Assert.That(again.Text, Is.EqualTo("Por"));
            Assert.That(again.HasKeyboardFocus(), "Somebody else's entry took the pen out of the officer's hand.");
            Assert.That(again.CursorPosition, Is.EqualTo(3));
        });
        await Server.RemoveDummySession(session);
    }

    /// <summary>The Distress tab lists a calling ship, shows it on the chart and takes down who answers it.</summary>
    [Test]
    public async Task DistressCallsAreListedAndAnswered()
    {
        await Open(Table, "WGAsfConcord");
        await TakeTheWatch();
        await Press(Words("sos"));
        Assert.That(Shows(Words("sos-none")));

        EntityUid ship = default;
        await Server.WaitPost(() =>
        {
            ship = SEntMan.System<SharedMapSystem>().CreateGridEntity(MapData.MapId).Owner;
            SEntMan.System<SharedMapSystem>().SetTile(ship, SEntMan.GetComponent<MapGridComponent>(ship), Vector2i.Zero, MapData.Tile.Tile);
            SEntMan.EnsureComponent<ShuttleComponent>(ship);
            SEntMan.System<SharedTransformSystem>().SetWorldPosition(ship, new Vector2(6000, 2000));
            SEntMan.System<MetaDataSystem>().SetEntityName(ship, "Porter");
            SEntMan.System<ShipAlertSystem>().SetDistress(ship, true);
        });
        await Until(() => Shows("Porter"), "The call never reached the desk.");
        Assert.That(Shows(Words("sos-trouble-engines")), "A ship without engines is said to have none.");
        Assert.That(Shows(Words("sos-unanswered")));
        Assert.That(Buttons(Words("sos-collect")), Is.Empty, "There is nothing to collect.");

        await Press(Words("sos-answer"));
        await Type("sos-ship", "Lamplighter");
        await Press(Words("sos-save"));
        await Until(() => Shows(Words("sos-answered", ("ship", "Lamplighter"))), "Mark as Answering did nothing.");
        await Press(Words("sos-answer"));
        await Press(Words("sos-clear"));
        await Until(() => Shows(Words("sos-unanswered")), "Nobody Answers did nothing.");
        await Press(Words("sos-answer"));
        await Press(Words("cancel"));
        Assert.That(Buttons(Words("sos-answer")), Has.Length.EqualTo(1), "Cancel closes the form.");

        await Press(Words("sos-chart"));
        Assert.That(Desk.Cursor, Is.EqualTo(new Vector2(6000, 2000)), "Show on Chart picks the ship's position.");
        await Press(Words("sos"));
        await Server.WaitPost(() => SEntMan.System<ShipAlertSystem>().SetDistress(ship, false));
        await Until(() => Shows(Words("sos-none")), "A call that ended stayed on the list.");
    }
}
