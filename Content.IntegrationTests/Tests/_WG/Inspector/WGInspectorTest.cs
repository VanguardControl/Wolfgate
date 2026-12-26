#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Pair;
using Content.Server._WG.Inspector;
using Content.Server.Administration.Logs;
using Content.Server.Administration.Managers;
using Content.Shared._WG.Inspector;
using Content.Shared.Administration;
using Content.Shared.Administration.Logs;
using Content.Shared.Contraband;
using Content.Shared.Database;
using Content.Shared.Power.Components;
using Content.Shared.Tag;
using Robust.Shared.GameObjects;
using Robust.Shared.Player;
using ClientInspectorSystem = Content.Client._WG.Inspector.WGInspectorSystem;
using WGInspectorTextControl = Content.Client._WG.Inspector.Editors.WGInspectorTextControl;

namespace Content.IntegrationTests.Tests._WG.Inspector;

/// <summary>
/// The Inspector refuses what it can't read, asks for the flag on every request, logs and undoes what it changed, and
/// shows a card that only a class in another assembly declares.
/// </summary>
[TestFixture]
[TestOf(typeof(WGInspectorSystem))]
public sealed class WGInspectorTest
{
    private const string Thing = "WGInspectorTestThing";

    [TestPrototypes]
    private const string Prototypes = $@"
- type: entity
  id: {Thing}
  components:
  - type: Battery
    maxCharge: 100
    startingCharge: 50
    pricePerJoule: 1
  - type: Tag
    tags:
    - AirAlarm
  - type: Contraband
    allowedDepartments:
    - Medical
";

    private static readonly WGInspectorPath Price = new("Battery", nameof(BatteryComponent.PricePerJoule));
    private static readonly WGInspectorPath Departments = new("Contraband", nameof(ContrabandComponent.AllowedDepartments));

    /// <summary>Marked for View Variables as something to look at only.</summary>
    private static readonly WGInspectorPath Tags = new("Tag", nameof(TagComponent.Tags));

    /// <summary>Text that isn't a number, or not a real one, leaves the value alone and says why; a good one is written and undone.</summary>
    [Test]
    public async Task RefusedInputKeepsValueAndUndoRestores()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var (entMan, inspector, session, _) = await Setup(pair);
        var map = await pair.CreateTestMap();

        await pair.Server.WaitAssertion(() =>
        {
            var uid = entMan.SpawnAttachedTo(Thing, map.GridCoords);
            var net = entMan.GetNetEntity(uid);
            var battery = entMan.GetComponent<BatteryComponent>(uid);
            foreach (var bad in new[] { "abc", "", "NaN", "Infinity", "1,5" })
            {
                var refused = inspector.TryChange(session, new WGInspectorChangeRequest { Entity = net, Path = Price, Text = bad });
                Assert.Multiple(() =>
                {
                    Assert.That(refused.Ok, Is.False, $"\"{bad}\" was taken as a number.");
                    Assert.That(refused.Text, Is.Not.Empty);
                    Assert.That(battery.PricePerJoule, Is.EqualTo(1f));
                });
            }

            var none = inspector.TryChange(session, new WGInspectorChangeRequest { Entity = net, Path = Price, Null = true });
            Assert.That(none.Ok, Is.False, "A plain number took no value.");

            var changed = inspector.TryChange(session, new WGInspectorChangeRequest { Entity = net, Path = Price, Text = "2.5" });
            Assert.That(changed.Ok, Is.True, changed.Text);
            Assert.That(battery.PricePerJoule, Is.EqualTo(2.5f));

            var view = inspector.View(session, new WGInspectorViewRequest { Entity = net, Component = "Battery", OnlyDifferent = true })!;
            var row = view.Rows.Single(entry => entry.Path.Key == Price.Key);
            Assert.Multiple(() =>
            {
                Assert.That(row.Differs, Is.True, "The changed value should differ from the prototype.");
                Assert.That(row.Original.Text, Is.EqualTo("1"));
                Assert.That(view.Components.Single(component => component.Name == "Battery").Hit, Is.True);
                Assert.That(view.Components.Single(component => component.Name == "Tag").Hit, Is.False);
                Assert.That(view.History, Has.Count.EqualTo(1));
                Assert.That(view.Card, Is.Not.Null, "The battery should have its card.");
            });

            var undone = inspector.TryUndo(session, view.History[0].Id);
            Assert.That(undone.Ok, Is.True, undone.Text);
            Assert.That(battery.PricePerJoule, Is.EqualTo(1f));
            Assert.That(inspector.TryUndo(session, view.History[0].Id).Ok, Is.False, "The same change was undone twice.");

            entMan.DeleteEntity(uid);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Entries of a set are added and removed, checked against the prototypes there are, and put back.</summary>
    [Test]
    public async Task ListEntries()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var (entMan, inspector, session, _) = await Setup(pair);
        var map = await pair.CreateTestMap();

        await pair.Server.WaitAssertion(() =>
        {
            var uid = entMan.SpawnAttachedTo(Thing, map.GridCoords);
            var net = entMan.GetNetEntity(uid);
            void Check(string entries)
            {
                Assert.That(Entries(inspector, session, net), Is.EqualTo(entries));
            }

            Check("Medical");
            var looked = inspector.TryChange(session, new WGInspectorChangeRequest { Entity = net, Path = Tags, Op = WGInspectorOp.Add, Text = "AICoreElectronics" });
            Assert.That(looked.Ok, Is.False, "A list that is only there to look at was changed.");

            var unknown = inspector.TryChange(session, new WGInspectorChangeRequest { Entity = net, Path = Departments, Op = WGInspectorOp.Add, Text = "WGNoSuchDepartment" });
            Assert.That(unknown.Ok, Is.False, "A department that doesn't exist was added.");
            Assert.That(unknown.Text, Does.Contain("WGNoSuchDepartment"), "It was refused for another reason.");

            var added = inspector.TryChange(session, new WGInspectorChangeRequest { Entity = net, Path = Departments, Op = WGInspectorOp.Add, Text = "Security" });
            Assert.That(added.Ok, Is.True, added.Text);
            Check("Medical, Security");

            var entry = Departments.Below("=Medical");
            var stale = inspector.TryChange(session, new WGInspectorChangeRequest { Entity = net, Path = entry, Op = WGInspectorOp.Remove, Expected = "Security" });
            Assert.That(stale.Ok, Is.False, "An entry that reads differently by now was removed.");

            var removed = inspector.TryChange(session, new WGInspectorChangeRequest { Entity = net, Path = entry, Op = WGInspectorOp.Remove, Expected = "Medical" });
            Assert.That(removed.Ok, Is.True, removed.Text);
            Check("Security");

            Assert.That(inspector.TryUndo(session, inspector.LastChange(session)!.Value).Ok, Is.True);
            Assert.That(inspector.TryUndo(session, inspector.LastChange(session)!.Value).Ok, Is.True);
            Check("Medical");

            entMan.DeleteEntity(uid);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A transform is only looked at, malformed requests are refused, and an undo keeps what came after the change.</summary>
    [Test]
    public async Task GuardedAndMalformed()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var (entMan, inspector, session, _) = await Setup(pair);
        var map = await pair.CreateTestMap();

        await pair.Server.WaitAssertion(() =>
        {
            var uid = entMan.SpawnAttachedTo(Thing, map.GridCoords);
            var net = entMan.GetNetEntity(uid);
            var parent = entMan.GetComponent<TransformComponent>(uid).ParentUid;
            var loop = new WGInspectorChangeRequest { Entity = net, Path = new WGInspectorPath("Transform", "_parent"), Text = net.ToString() };
            Assert.That(inspector.TryChange(session, loop).Ok, Is.False, "An entity was made its own parent.");
            Assert.That(entMan.GetComponent<TransformComponent>(uid).ParentUid, Is.EqualTo(parent));
            var view = inspector.View(session, new WGInspectorViewRequest { Entity = net, Component = "Transform" })!;
            Assert.That(view.Rows.Any(row => row.Editable), Is.False);

            Assert.That(inspector.TryChange(session, new WGInspectorChangeRequest { Entity = net, Path = null! }).Ok, Is.False);
            var broken = new WGInspectorViewRequest { Entity = net, Component = "Tag", Search = null!, Open = null!, Pins = new List<WGInspectorPath> { null! } };
            Assert.That(inspector.View(session, broken)!.Rows, Is.Not.Empty);

            // An entry added after the change must survive its undo.
            var add = new WGInspectorChangeRequest { Entity = net, Path = Departments, Op = WGInspectorOp.Add, Text = "Security" };
            var added = inspector.TryChange(session, add);
            Assert.That(added.Ok, Is.True, added.Text);
            var first = inspector.LastChange(session)!.Value;
            add.Text = "Engineering";
            Assert.That(inspector.TryChange(session, add).Ok, Is.True);
            Assert.That(inspector.TryUndo(session, first).Ok, Is.False);
            Assert.That(Entries(inspector, session, net), Is.EqualTo("Engineering, Medical, Security"));

            entMan.DeleteEntity(uid);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>With Debug alone an admin sees values and changes none; without a flag there is no answer at all.</summary>
    [Test]
    public async Task FlagsAreCheckedOnEveryRequest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var (entMan, inspector, session, data) = await Setup(pair);
        var map = await pair.CreateTestMap();

        await pair.Server.WaitAssertion(() =>
        {
            var uid = entMan.SpawnAttachedTo(Thing, map.GridCoords);
            var net = entMan.GetNetEntity(uid);
            var battery = entMan.GetComponent<BatteryComponent>(uid);
            var change = new WGInspectorChangeRequest { Entity = net, Path = Price, Text = "7" };
            var card = new WGInspectorCardRequest { Entity = net, Component = "Battery", Action = "recharge" };
            var component = new WGInspectorComponentRequest { Entity = net, Component = "Tag" };
            var look = new WGInspectorViewRequest { Entity = net, Component = "Battery" };
            var many = new WGInspectorManyRequest { Entity = net, Path = Price };

            var flags = data.Flags;
            data.Flags = AdminFlags.Debug;
            var view = inspector.View(session, look);
            Assert.Multiple(() =>
            {
                Assert.That(view, Is.Not.Null);
                Assert.That(view!.CanChange, Is.False);
                Assert.That(view.Rows, Is.Not.Empty);
                Assert.That(view.Rows.All(row => !row.Editable && !row.CanAdd && !row.CanRemove), Is.True);
                Assert.That(inspector.TryChange(session, change).Ok, Is.False);
                Assert.That(inspector.TryCard(session, card).Ok, Is.False);
                Assert.That(inspector.TryChangeComponent(session, component).Ok, Is.False);
                Assert.That(inspector.Many(session, many), Is.Null);
            });

            data.Flags = AdminFlags.Admin;
            Assert.Multiple(() =>
            {
                Assert.That(inspector.View(session, look), Is.Null, "Someone without the flags was sent an entity.");
                Assert.That(inspector.TryChange(session, change), Is.EqualTo(new WGInspectorOutcome(false, string.Empty)));
                Assert.That(inspector.TryCard(session, card).Answer, Is.False);
                Assert.That(inspector.TryUndo(session, 1).Answer, Is.False);
            });

            data.Active = false;
            Assert.That(inspector.View(session, look), Is.Null, "A de-adminned viewer was sent an entity.");
            data.Active = true;
            data.Flags = flags;

            Assert.Multiple(() =>
            {
                Assert.That(battery.PricePerJoule, Is.EqualTo(1f));
                Assert.That(battery.CurrentCharge, Is.EqualTo(50f));
                Assert.That(entMan.HasComponent<TagComponent>(uid), Is.True);
            });

            entMan.DeleteEntity(uid);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>One value goes to every entity picked and to no other, over several ticks, and comes back in one step.</summary>
    [Test]
    public async Task ManyAtOnce()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var (entMan, inspector, session, _) = await Setup(pair);
        var map = await pair.CreateTestMap();
        var things = new List<EntityUid>();

        float[] Prices()
        {
            return things.Select(uid => entMan.GetComponent<BatteryComponent>(uid).PricePerJoule).ToArray();
        }

        await pair.Server.WaitAssertion(() =>
        {
            for (var i = 0; i < 50; i++)
            {
                things.Add(entMan.SpawnAttachedTo(Thing, map.GridCoords));
            }

            var net = entMan.GetNetEntity(things[0]);
            var many = inspector.Many(session, new WGInspectorManyRequest { Entity = net, Path = Price, Scope = WGInspectorScope.ShipPrototype })!;
            Assert.That(many.Total, Is.EqualTo(things.Count));

            // The last one isn't picked. An entity that was never listed is left out.
            var targets = things.Take(things.Count - 1).Select(uid => entMan.GetNetEntity(uid)).ToList();
            targets.Add(entMan.GetNetEntity(map.Grid.Owner));
            var request = new WGInspectorManyChangeRequest { Entity = net, Path = Price, Scope = WGInspectorScope.ShipPrototype, Text = "x", Targets = targets };
            Assert.That(inspector.TryChangeMany(session, request).Ok, Is.False, "A bad value was started on many entities.");

            request.Text = "3";
            var started = inspector.TryChangeMany(session, request);
            Assert.That(started.Ok, Is.True, started.Text);
            Assert.That(inspector.TryChangeMany(session, request).Ok, Is.False, "A second change started while one was being written.");
        });

        await pair.RunTicksSync(10);
        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(inspector.IsBusy(session), Is.False);
            Assert.That(Prices().Take(things.Count - 1), Is.All.EqualTo(3f));
            Assert.That(Prices()[^1], Is.EqualTo(1f));
            Assert.That(inspector.TryUndo(session, inspector.LastChange(session)!.Value).Ok, Is.True);
        });

        await pair.RunTicksSync(10);
        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(Prices(), Is.All.EqualTo(1f));
            foreach (var uid in things)
            {
                entMan.DeleteEntity(uid);
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A card declared here shows up and runs without the Inspector knowing of it, and a battery is charged by its system.</summary>
    [Test]
    public async Task Cards()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var (entMan, inspector, session, _) = await Setup(pair);
        var map = await pair.CreateTestMap();

        await pair.Server.WaitAssertion(() =>
        {
            var uid = entMan.SpawnAttachedTo(Thing, map.GridCoords);
            var net = entMan.GetNetEntity(uid);
            var view = inspector.View(session, new WGInspectorViewRequest { Entity = net, Component = "Tag" })!;
            Assert.That(view.Card?.Lines.Single().Text, Is.EqualTo(WGInspectorTestCard.Line));

            var pressed = inspector.TryCard(session, new WGInspectorCardRequest { Entity = net, Component = "Tag", Action = "press" });
            Assert.That(pressed.Text, Is.EqualTo(WGInspectorTestCard.Pressed));
            var unknown = inspector.TryCard(session, new WGInspectorCardRequest { Entity = net, Component = "Tag", Action = "other" });
            Assert.That(unknown.Ok, Is.False, "A button the card doesn't have was pressed.");

            var battery = entMan.GetComponent<BatteryComponent>(uid);
            var tooMuch = inspector.TryCard(session, new WGInspectorCardRequest { Entity = net, Component = "Battery", Action = "set", Number = "101" });
            Assert.That(tooMuch.Ok, Is.False);
            var charged = inspector.TryCard(session, new WGInspectorCardRequest { Entity = net, Component = "Battery", Action = "recharge" });
            Assert.That(charged.Ok, Is.True, charged.Text);
            Assert.That(battery.CurrentCharge, Is.EqualTo(100f));
            Assert.That(inspector.TryUndo(session, inspector.LastChange(session)!.Value).Ok, Is.True);
            Assert.That(battery.CurrentCharge, Is.EqualTo(50f));

            entMan.DeleteEntity(uid);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A component is added and that is undone; one taken off comes back with the prototype's values.</summary>
    [Test]
    public async Task Components()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var (entMan, inspector, session, _) = await Setup(pair);
        var map = await pair.CreateTestMap();

        await pair.Server.WaitAssertion(() =>
        {
            var uid = entMan.SpawnAttachedTo(Thing, map.GridCoords);
            var net = entMan.GetNetEntity(uid);
            Assert.That(inspector.TryChangeComponent(session, new WGInspectorComponentRequest { Entity = net, Component = "Transform" }).Ok, Is.False);

            Assert.That(inspector.TryChangeComponent(session, new WGInspectorComponentRequest { Entity = net, Component = "Battery" }).Ok, Is.True);
            Assert.That(entMan.HasComponent<BatteryComponent>(uid), Is.False);
            var view = inspector.View(session, new WGInspectorViewRequest { Entity = net })!;
            Assert.That(view.Components.Single(component => component.Name == "Battery").Origin, Is.EqualTo(WGInspectorOrigin.Missing));

            Assert.That(inspector.TryChangeComponent(session, new WGInspectorComponentRequest { Entity = net, Component = "Battery", Add = true }).Ok, Is.True);
            Assert.That(entMan.GetComponent<BatteryComponent>(uid).MaxCharge, Is.EqualTo(100f));
            Assert.That(inspector.TryUndo(session, inspector.LastChange(session)!.Value).Ok, Is.True);
            Assert.That(entMan.HasComponent<BatteryComponent>(uid), Is.False);

            entMan.DeleteEntity(uid);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Connections, sessions and addresses are left out wherever they stand.</summary>
    [Test]
    public void HiddenValues()
    {
        var members = new WGInspectorMembers();
        Assert.Multiple(() =>
        {
            Assert.That(members.IsHidden(typeof(ICommonSession)), Is.True);
            Assert.That(members.IsHidden(typeof(HashSet<ICommonSession>)), Is.True);
            Assert.That(members.IsHidden(typeof(Dictionary<string, System.Net.IPAddress[]>)), Is.True);
            Assert.That(members.IsHidden(typeof(Robust.Shared.Network.INetChannel)), Is.True);
            Assert.That(members.IsHidden(typeof(Robust.Shared.Configuration.IConfigurationManager)), Is.True);
            Assert.That(members.IsHidden(typeof(Robust.Shared.Network.NetUserId)), Is.False);
            Assert.That(members.IsHidden(typeof(List<string>)), Is.False);
            Assert.That(members.Of(typeof(ActorComponent)).Select(member => member.Name), Has.None.EqualTo(nameof(ActorComponent.PlayerSession)));
            Assert.That(WGInspectorMembers.IsAddress("203.0.113.7"), Is.True);
            Assert.That(WGInspectorMembers.IsAddress("2001:db8::1"), Is.True);
            Assert.That(WGInspectorMembers.IsAddress("Vera Holt: 12.5"), Is.False);
        });
    }

    /// <summary>A change is in the admin log with who, what, old and new.</summary>
    [Test]
    public async Task ChangeIsLogged()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings
        {
            AdminLogsEnabled = true,
            DummyTicker = false,
            Connected = true,
        });
        var (entMan, inspector, session, _) = await Setup(pair);
        var map = await pair.CreateTestMap();
        var adminLog = pair.Server.ResolveDependency<IAdminLogManager>();
        EntityUid uid = default;
        await pair.Server.WaitAssertion(() =>
        {
            uid = entMan.SpawnAttachedTo(Thing, map.GridCoords);
            var request = new WGInspectorChangeRequest { Entity = entMan.GetNetEntity(uid), Path = Price, Text = "4.25" };
            Assert.That(inspector.TryChange(session, request).Ok, Is.True);
        });

        var found = new List<SharedAdminLog>();
        await PoolManager.WaitUntil(pair.Server, async () =>
        {
            var logs = await adminLog.CurrentRoundLogs(new LogFilter { Types = new HashSet<LogType> { LogType.WGInspector } });
            found = logs.Where(log => log.Message.Contains($"({uid}/n")).ToList();
            return found.Count > 0;
        });

        Assert.That(found, Has.Count.EqualTo(1));
        var message = found[0].Message;
        Assert.Multiple(() =>
        {
            Assert.That(message, Does.Contain(session.Name));
            Assert.That(message, Does.Contain("Battery.PricePerJoule"));
            Assert.That(message, Does.Contain("from \"1\" to \"4.25\""));
        });

        await pair.Server.WaitPost(() => entMan.DeleteEntity(uid));
        await pair.CleanReturnAsync();
    }

    /// <summary>The window fills itself, and a refresh leaves half-typed text alone until it is dropped or taken.</summary>
    [Test]
    public async Task WindowKeepsTypedText()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var (entMan, inspector, session, _) = await Setup(pair);
        var map = await pair.CreateTestMap();
        EntityUid uid = default;
        NetEntity net = default;
        await pair.Server.WaitPost(() =>
        {
            uid = entMan.SpawnAttachedTo(Thing, map.GridCoords);
            net = entMan.GetNetEntity(uid);
        });
        await pair.RunTicksSync(10);

        var system = pair.Client.System<ClientInspectorSystem>();
        await pair.Client.WaitPost(() => system.Open(net));
        await pair.RunTicksSync(10);
        await pair.Client.WaitPost(() => system.Window(net)!.Pick("Battery"));
        await pair.RunTicksSync(10);

        await pair.Client.WaitAssertion(() =>
        {
            var window = system.Window(net)!;
            Assert.That(window.Rows.ContainsKey(Price.Key), Is.True);
            var editor = (WGInspectorTextControl) window.Rows[Price.Key].Editor!;
            Assert.That(editor.Field.Text, Is.EqualTo("1"));
            editor.Field.SetText("12", true);
            Assert.That(editor.Pending, Is.True);
        });

        await pair.Server.WaitAssertion(() =>
            Assert.That(inspector.TryChange(session, new WGInspectorChangeRequest { Entity = net, Path = Price, Text = "6" }).Ok, Is.True));
        await pair.Client.WaitPost(() => system.Window(net)!.Refresh());
        await pair.RunTicksSync(10);

        await pair.Client.WaitAssertion(() =>
        {
            var row = system.Window(net)!.Rows[Price.Key];
            Assert.That(row.Row.Value.Text, Is.EqualTo("6"), "The refresh should have brought the new value.");
            Assert.That(((WGInspectorTextControl) row.Editor!).Field.Text, Is.EqualTo("12"));
            system.Window(net)!.Close();
            Assert.That(system.Window(net), Is.Null);
        });

        await pair.Server.WaitPost(() => entMan.DeleteEntity(uid));
        await pair.CleanReturnAsync();
    }

    /// <summary>What the list of departments reads as in the window.</summary>
    private static string? Entries(WGInspectorSystem inspector, ICommonSession session, NetEntity net)
    {
        var view = inspector.View(session, new WGInspectorViewRequest { Entity = net, Component = Departments.Component })!;
        return view.Rows.Single(row => row.Path.Key == Departments.Key).Value.Text;
    }

    /// <summary>Makes the pair's player a host and gives what the tests work with.</summary>
    private static async Task<(IEntityManager Entities, WGInspectorSystem Inspector, ICommonSession Session, AdminData Data)> Setup(TestPair pair)
    {
        var server = pair.Server;
        var admins = server.ResolveDependency<IAdminManager>();
        var session = server.PlayerMan.GetSessionById(pair.Client.Session!.UserId);
        AdminData data = default!;
        await server.WaitPost(() =>
        {
            if (!admins.IsAdmin(session))
                admins.PromoteHost(session);

            data = admins.GetAdminData(session)!;
        });
        await pair.RunTicksSync(5);
        return (server.EntMan, server.System<WGInspectorSystem>(), session, data);
    }
}

/// <summary>A card as another module would add one: a class, and nothing else.</summary>
public sealed partial class WGInspectorTestCard : WGInspectorCard
{
    public const string Line = "wg-inspector-test-line";
    public const string Pressed = "wg-inspector-test-pressed";

    public override string Component => "Tag";
    public override string Title => "wg-inspector-card-door";

    public override void Fill(EntityUid uid, List<WGInspectorCardLine> lines)
    {
        lines.Add(new WGInspectorCardLine
        {
            Text = Line,
            Buttons = { Button("press", string.Empty, "wg-inspector-card-door-open", "check") },
        });
    }

    public override WGInspectorCardOutcome Act(EntityUid uid, WGInspectorCardRequest request)
    {
        return new WGInspectorCardOutcome(true, Pressed);
    }
}
