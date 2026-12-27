#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Content.Client._Onyx.Medical.HealthAnalyzer;
using Content.Client._WG.FontAwesome;
using Content.Client._WG.Stylesheets;
using Content.Client._WG.VerbMenu;
using Content.Client.ContextMenu.UI;
using Content.Client.Verbs.UI;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.Administration.Managers;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.VerbMenu;
using Content.Shared.Hands.Components;
using Content.Shared.Input;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Storage;
using Content.Shared.Verbs;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.VerbMenu;

/// <summary>The right-click menu: late verbs, search and keys, the quick row, and the staff block.</summary>
[TestOf(typeof(WGVerbMenuSystem))]
public sealed class WGVerbMenuTest : InteractionTest
{
    private VerbMenuUIController Verbs => UiMan.GetUIController<VerbMenuUIController>();
    private ContextMenuUIController Context => UiMan.GetUIController<ContextMenuUIController>();
    private WGVerbMenuTop Top => Verbs.OpenMenu!.Top.Children.OfType<WGVerbMenuTop>().Single();

    private const string Block = "WGVerbMenuTestBlock";

    /// <summary>
    /// How long a late row takes no press. Compare a deadline with the time before the verbs were added, and set it by hand
    /// for a press: on a busy machine the real wait can be over by the next line.
    /// </summary>
    private static readonly TimeSpan LateDelay = TimeSpan.FromSeconds(0.25);

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: WGVerbMenuTestBlock
  name: verb menu test block

- type: entity
  id: WGVerbMenuTestGhost
  name: verb menu test ghost
  components:
  - type: Ghost

- type: entity
  id: WGVerbMenuTestZebra
  name: late zebra

- type: entity
  id: WGVerbMenuTestYak
  name: late yak

- type: entity
  parent: BaseStorageItem
  id: WGVerbMenuTestBag
  name: late bag
  components:
  - type: Item
    size: Huge
  - type: Storage
    maxItemSize: Huge
    quickInsert: true
    grid:
    - 0,0,9,9
";

    /// <summary>Opens the menu on a human and waits for the server's verbs.</summary>
    private Task OpenOnHuman() => OpenOn("MobHuman");

    private async Task OpenOn(string prototype)
    {
        var target = await SpawnTarget(prototype);
        await Client.WaitPost(() => Verbs.OpenVerbMenu(target));
        await RunTicks(30);
        await Client.WaitAssertion(() => Assert.That(Verbs.OpenMenu is { Visible: true }, "The menu isn't open."));
    }

    private static Verb Late(string text, VerbCategory? category = null, Action? act = null)
    {
        return new Verb { Text = text, Category = category, ClientExclusive = true, Act = act };
    }

    private void Press(ContextMenuElement element)
    {
        Context.OnContextKeyEvent?.Invoke(element,
            new GUIBoundKeyEventArgs(EngineKeyFunctions.Use, BoundKeyState.Down, default, false, default, default));
    }

    /// <summary>Presses a quick button at once, where clicking it with the test helpers would take ticks.</summary>
    private static void Press(WGVerbQuickButton button)
    {
        typeof(Control).GetMethod("KeyBindDown", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(button,
            new object[] { new GUIBoundKeyEventArgs(EngineKeyFunctions.Use, BoundKeyState.Down, default, false, default, default) });
    }

    /// <summary>
    /// A quick button shows an icon and no text, its tooltip is there at once with the name or the reason it is greyed, and
    /// no two buttons of a row look the same, however many there are.
    /// </summary>
    [Test]
    public async Task QuickButtonsShowIcons()
    {
        var config = Client.ResolveDependency<IConfigurationManager>();
        try
        {
            await OpenOnHuman();
            await Client.WaitAssertion(() =>
            {
                var system = Client.System<WGVerbMenuSystem>();
                Assert.Multiple(() =>
                {
                    Assert.That(Top.Quick.Count(button => button.Visible), Is.EqualTo(4));
                    foreach (var button in Top.Quick.Where(button => button.Visible))
                    {
                        Assert.That(button.TooltipDelay, Is.Zero);
                        Assert.That(button.ToolTip, Is.Not.Empty);
                        Assert.That(Descendants(button).OfType<Label>().All(label => label.Text!.Length <= 2), "A button shows text.");
                        if (button.Verb == null)
                            Assert.That(button.Disabled && button.ToolTip!.Length > 20, "A greyed button doesn't say why.");
                    }
                });

                // Every action there is, eight at a time, with some that nobody made an icon for.
                var plain = Enumerable.Range(0, 7).Select(i => system.KeyOf(Late($"plain {i}"))).ToList();
                var keys = system.KnownActions().Select(action => action.Key).ToList();
                Assert.That(keys, Has.Count.GreaterThan(15));
                var rows = keys.Chunk(WGVerbMenuSystem.MaxQuick).Select(row => row.ToList()).Append(plain.Append("e:WGVerbExamine").ToList());
                Assert.Multiple(() =>
                {
                    foreach (var row in rows)
                    {
                        var looks = system.LooksOf(row);
                        Assert.That(looks, Has.Count.EqualTo(row.Count));
                        Assert.That(looks, Is.Unique, string.Join(", ", row));
                        Assert.That(looks.All(look => look.Picture != null || WGFontAwesome.TryGetGlyph(look.Glyph!, out _)), string.Join(", ", row));
                    }
                });

                config.SetCVar(WGVerbMenuCVars.QuickRows, "WGVerbTargetPerson=" + string.Join("|", plain));
            });

            // Seven don't fit side by side.
            await OpenOnHuman();
            await RunTicks(3);
            await Client.WaitAssertion(() =>
            {
                var shown = Top.Quick.Where(button => button.Visible).ToList();
                Assert.That(shown, Has.Count.EqualTo(7));
                Assert.That(shown.Select(button => button.Position.Y).Distinct().Count(), Is.EqualTo(2));
                Assert.That(shown.All(button => button.Width >= 40 && button.Position.X + button.Width <= button.Parent!.Width + 0.5f));
            });
        }
        finally
        {
            await Client.WaitPost(() =>
            {
                config.SetCVar(WGVerbMenuCVars.QuickRows, string.Empty);
                Context.Close();
            });
        }
    }

    /// <summary>
    /// No two actions of the menu have icons that look alike: not the same glyph under another name, and no two from a family
    /// that only differs in detail at the size of a button.
    /// </summary>
    [Test]
    public async Task ActionIconsDiffer()
    {
        var families = new[]
        {
            new[] { "hand-pointer", "hand-point-up", "hand-point-down", "hand-point-left", "hand-point-right", "arrow-pointer" },
            new[] { "hand", "hand-back-fist", "hand-fist", "hand-sparkles", "hand-holding" },
            new[] { "heart", "heart-pulse", "heart-crack", "gem" },
            new[] { "user", "user-gear", "user-shield", "user-tie", "user-secret", "user-pen" },
            new[] { "shirt", "vest", "vest-patches" },
            new[] { "list", "table-list", "list-ul", "list-check", "bars" },
            new[] { "circle-question", "circle-info", "circle-dot", "compass", "cookie" },
            new[] { "box-open", "box", "cube", "boxes-stacked" },
            new[] { "lock", "lock-open", "unlock" },
            new[] { "feather", "leaf" },
            new[] { "wrench", "screwdriver-wrench", "hammer" },
        };
        await Client.WaitAssertion(() =>
        {
            var prototypes = Client.ResolveDependency<IPrototypeManager>();
            var actions = prototypes.EnumeratePrototypes<WGVerbEntryPrototype>().Where(entry => entry.Icon != null).ToList();
            var groups = prototypes.EnumeratePrototypes<WGVerbGroupPrototype>().Select(group => group.Icon);
            Assert.Multiple(() =>
            {
                Assert.That(actions.Select(entry => WGFontAwesome.TryGetGlyph(entry.Icon!, out var glyph) ? glyph : entry.ID), Is.Unique);

                // An action without an icon can get any of the others.
                var used = actions.Select(entry => entry.Icon!).Concat(groups).Concat(WGVerbMenuSystem.SpareIcons).ToHashSet();
                foreach (var family in families)
                {
                    Assert.That(family.Count(used.Contains), Is.LessThanOrEqualTo(1), string.Join(", ", family.Where(used.Contains)));
                }
            });
        });
    }

    /// <summary>A button that stands for any use shows and runs the one on offer, and never looks like the button of that action.</summary>
    [Test]
    public async Task UseLooksLikeWhatItDoes()
    {
        var config = Client.ResolveDependency<IConfigurationManager>();
        var ran = 0;
        try
        {
            await Client.WaitPost(() => config.SetCVar(WGVerbMenuCVars.QuickRows, "WGVerbTargetOther=e:WGVerbPoint|e:WGVerbUse"));
            await OpenOn(Block);
            await Client.WaitAssertion(() =>
            {
                Assert.That(Top.Quick[1].Look.Glyph, Is.EqualTo("screwdriver-wrench"));
                Verbs.AddServerVerbs(new List<Verb> { Storage() }, Verbs.OpenMenu!);
                Assert.That(Top.Quick[1].Look.Glyph, Is.EqualTo("box-open"));
                Assert.That(Top.Quick[1].ToolTip, Does.StartWith(WGVerbMenuSystem.Title(Loc("comp-storage-verb-open-storage"))));
                Top.Quick[1].ReadyAt = default;
                Press(Top.Quick[1]);
                Assert.That(ran, Is.EqualTo(1), "The button ran something else.");
                config.SetCVar(WGVerbMenuCVars.QuickRows, "WGVerbTargetOther=e:WGVerbUse|e:WGVerbStorage");
            });

            await OpenOn(Block);
            await Client.WaitAssertion(() =>
            {
                Verbs.AddServerVerbs(new List<Verb> { Storage() }, Verbs.OpenMenu!);
                Assert.That(Top.Quick[1].Look.Glyph, Is.EqualTo("box-open"), "The action's own button lost its icon.");
                Assert.That(Top.Quick[0].Look, Is.Not.EqualTo(Top.Quick[1].Look));
            });
        }
        finally
        {
            await Client.WaitPost(() =>
            {
                config.SetCVar(WGVerbMenuCVars.QuickRows, string.Empty);
                Context.Close();
            });
        }

        Verb Storage() => new ActivationVerb { Text = Loc("comp-storage-verb-open-storage"), ClientExclusive = true, Act = () => ran++ };
    }

    /// <summary>The arrow keys reach the quick buttons, light them up with their tooltip, and Enter presses them.</summary>
    [Test]
    public async Task ArrowsReachTheQuickButtons()
    {
        var config = Client.ResolveDependency<IConfigurationManager>();
        var ran = 0;
        try
        {
            await Client.WaitPost(() =>
            {
                var system = Client.System<WGVerbMenuSystem>();
                config.SetCVar(WGVerbMenuCVars.QuickRows, $"WGVerbTargetPerson={system.KeyOf(Late("quick one"))}|{system.KeyOf(Late("quick two"))}");
            });
            await OpenOnHuman();
            await Client.WaitAssertion(() =>
            {
                Verbs.AddServerVerbs(new List<Verb> { Late("quick two", act: () => ran++) }, Verbs.OpenMenu!);
                Top.Quick[1].ReadyAt = default;
                Verbs.WgPressKey(Keyboard.Key.Down);
                Assert.That(Lit(), Is.Null, "The first Down didn't go to the first row.");
                Verbs.WgPressKey(Keyboard.Key.Up);
                Assert.That(Lit(), Is.SameAs(Top.Quick[0]), "Up from the first row didn't go to the quick buttons.");
                Assert.That(Top.KeyedTip, Does.Contain("Quick One"), "A greyed button has no tooltip.");

                Assert.That(Verbs.WgPressKey(Keyboard.Key.Right));
                Assert.That(Lit(), Is.SameAs(Top.Quick[1]));
                Assert.That(Top.KeyedTip, Does.Contain("Quick Two"));
                Assert.That(Verbs.WgPressKey(Keyboard.Key.Return));
                Assert.That(ran, Is.EqualTo(1));
                Assert.That(Verbs.OpenMenu, Is.Null);
            });
        }
        finally
        {
            await Client.WaitPost(() =>
            {
                config.SetCVar(WGVerbMenuCVars.QuickRows, string.Empty);
                Context.Close();
            });
        }

        WGVerbQuickButton? Lit() => Top.Quick.SingleOrDefault(button => button.HasStyleClass(WGVerbQuickButton.StyleClassPointed));
    }

    /// <summary>
    /// The window adds, reorders, removes and resets quick buttons, saves at once, and shows the same after it was closed.
    /// The gear in the menu opens it for what was clicked.
    /// </summary>
    [Test]
    public async Task TheWindowChangesTheQuickRow()
    {
        var config = Client.ResolveDependency<IConfigurationManager>();
        WGVerbMenuSystem system = default!;
        WGVerbTargetPrototype person = default!;
        WGVerbQuickWindow window = default!;
        var start = new List<string>();
        try
        {
            await OpenOnHuman();
            await Client.WaitPost(() =>
            {
                system = Client.System<WGVerbMenuSystem>();
                person = system.Targets.Single(target => target.ID == "WGVerbTargetPerson");
                start = system.QuickRow(person);
            });
            await ClickControl(Top.Gear);
            await Client.WaitAssertion(() =>
            {
                Assert.That(Verbs.OpenMenu, Is.Null, "The menu stayed open over the window.");
                window = UiMan.WindowRoot.Children.OfType<WGVerbQuickWindow>().Single();
                Assert.That(window.Target, Is.EqualTo(person));
                Assert.That(Shown(), Is.EqualTo(4));
            });
            await RunTicks(3);

            // Add one, which is picked then, and move it to the front of its neighbour.
            await ClickControl(window.Actions["e:WGVerbCarry"]);
            await CheckRow(start.Append("e:WGVerbCarry"));
            await ClickControl(window.Left);
            await CheckRow(start.Take(3).Append("e:WGVerbCarry").Append(start[3]));
            await ClickControl(window.Remove);
            await CheckRow(start);
            await Client.WaitAssertion(() => Assert.That(config.GetCVar(WGVerbMenuCVars.QuickRows), Is.Empty, "The row it came with was saved as the player's own."));

            await ClickControl(window.Actions["e:WGVerbLock"]);
            await Client.WaitPost(() => window.Close());
            await Client.WaitPost(() => window = system.OpenQuickWindow(person));
            await RunTicks(3);
            await CheckRow(start.Append("e:WGVerbLock"));

            // The menu has it too.
            await OpenOnHuman();
            await Client.WaitAssertion(() =>
            {
                Assert.That(Top.Quick.Count(button => button.Visible), Is.EqualTo(5));
                Context.Close();
            });

            // Up to eight, and then no more.
            await Client.WaitPost(() => system.SetQuickRow(person, system.KnownActions().Select(action => action.Key).Take(8).ToList()));
            await RunTicks(3);
            await Client.WaitAssertion(() =>
            {
                Assert.That(Shown(), Is.EqualTo(8), "The window doesn't follow a change made elsewhere.");
                Assert.That(window.Actions.Values.Count(action => !action.Disabled), Is.EqualTo(8));
            });

            await ClickControl(window.Reset);
            await CheckRow(start);

            // Reset All takes a second press, and every kind with it.
            await Client.WaitAssertion(() =>
            {
                foreach (var target in system.Targets)
                {
                    system.SetQuickRow(target, new List<string> { "e:WGVerbLock" });
                }
            });
            await ClickControl(window.ResetAll);
            await Client.WaitAssertion(() =>
            {
                Assert.That(window.ResetAll.IsArmed);
                Assert.That(config.GetCVar(WGVerbMenuCVars.QuickRows), Is.Not.Empty, "One press reset every row.");
                system.ResetQuickRows();
                Assert.That(system.Targets.All(target => !system.QuickRow(target).Contains("e:WGVerbLock")));
                Assert.That(Shown(), Is.EqualTo(4));
            });
        }
        finally
        {
            await Client.WaitPost(() =>
            {
                window?.Close();
                config.SetCVar(WGVerbMenuCVars.QuickRows, string.Empty);
                Context.Close();
            });
        }

        int Shown() => window.Row.Count(button => button.Visible);

        async Task CheckRow(IEnumerable<string> keys)
        {
            await RunTicks(1);
            await Client.WaitAssertion(() =>
            {
                Assert.That(system.QuickRow(person), Is.EqualTo(keys.ToList()));
                Assert.That(Shown(), Is.EqualTo(keys.Count()));
            });
        }
    }

    /// <summary>A ghost has a kind of its own, and for staff the player's panel comes first. Players are offered no staff actions.</summary>
    [Test]
    public async Task AGhostIsItsOwnKind()
    {
        var admins = Server.ResolveDependency<IAdminManager>();
        var wasAdmin = admins.IsAdmin(ServerSession);
        try
        {
            foreach (var staff in new[] { false, true })
            {
                await Server.WaitPost(() =>
                {
                    if (!staff && admins.IsAdmin(ServerSession))
                        admins.DeAdmin(ServerSession);
                    else if (staff && admins.IsAdmin(ServerSession, includeDeAdmin: true))
                        admins.ReAdmin(ServerSession);
                    else if (staff)
                        admins.PromoteHost(ServerSession);
                });
                await RunTicks(10);

                // Only on the client: the server doesn't show ghosts to the living.
                await Client.WaitAssertion(() =>
                {
                    var system = Client.System<WGVerbMenuSystem>();
                    var ghost = CEntMan.SpawnAtPosition("WGVerbMenuTestGhost", CEntMan.GetComponent<TransformComponent>(CPlayer).Coordinates);
                    var kind = system.TargetOf(ghost);
                    Assert.That(kind.ID, Is.EqualTo("WGVerbTargetGhost"));
                    Assert.That(system.QuickRow(kind).Contains("e:WGVerbPlayerPanel"), Is.EqualTo(staff));
                    Assert.That(system.KnownActions().Any(action => system.GroupOfKey(action.Key).Staff), Is.EqualTo(staff), "Staff actions are offered to the wrong people.");

                    Verbs.OpenVerbMenu(ghost);
                    var rows = Verbs.OpenMenu!.MenuBody.Children.ToList();
                    var heading = rows.FindIndex(row => row is WGVerbMenuHeading { Title: var title } && title == Loc("wg-verb-menu-group-staff"));
                    Assert.That(heading >= 0, Is.EqualTo(staff));
                    if (staff)
                    {
                        var first = Descendants(rows[heading + 1]).OfType<RichTextLabel>().Single();
                        Assert.That(first.GetMessage(), Does.Contain(Loc("wg-verb-menu-entry-player-panel")));
                    }

                    Context.Close();
                    CEntMan.DeleteEntity(ghost);
                });
            }
        }
        finally
        {
            await Server.WaitPost(() =>
            {
                if (wasAdmin && !admins.IsAdmin(ServerSession))
                    admins.ReAdmin(ServerSession);
                else if (!wasAdmin && admins.IsAdmin(ServerSession))
                    admins.DeAdmin(ServerSession);
            });
        }
    }

    /// <summary>
    /// The header's lines are whole in every skin and at every usual UI scale, with the staff number readable beside the
    /// longest username, and changing a quick button doesn't move what is below.
    /// </summary>
    [Test]
    public async Task HeaderLinesFit()
    {
        const string number = "#602150, ";
        var staff = number + new string('W', 32);
        var config = Client.ResolveDependency<IConfigurationManager>();
        var scale = config.GetCVar(CVars.DisplayUIScale);
        var style = config.GetCVar(WolfgateCVars.UiStyle);
        try
        {
            foreach (var skin in WolfgateSkins.All)
            foreach (var uiScale in new[] { 0.75f, 1f, 1.25f, 1.5f })
            foreach (var staffLine in new[] { null, staff })
            {
                var where = $"at scale {uiScale} in {skin.Id}";
                await Client.WaitPost(() =>
                {
                    config.SetCVar(WolfgateCVars.UiStyle, skin.Id);
                    config.SetCVar(CVars.DisplayUIScale, uiScale);
                });
                await OpenOnHuman();
                await Client.WaitPost(() => Top.SetTarget(CTarget, "Somebody With Quite A Long Name Indeed", "Person, 1 m away", staffLine));
                await RunTicks(3);

                var height = 0f;
                await Client.WaitAssertion(() =>
                {
                    var header = Top.GetChild(0);
                    height = header.Height;
                    var lines = Descendants(header).OfType<EllipsisLabel>().Where(line => line.Visible).ToList();
                    Assert.That(lines, Has.Count.EqualTo(staffLine == null ? 2 : 3));
                    Assert.Multiple(() =>
                    {
                        for (var i = 0; i < lines.Count; i++)
                        {
                            var top = lines[i].GlobalPosition.Y;
                            var above = i == 0 ? header.GlobalPosition.Y : lines[i - 1].GlobalPosition.Y + lines[i - 1].Height;
                            Assert.That(top, Is.GreaterThanOrEqualTo(above - 0.5f), $"Line {i} {where}");
                            Assert.That(top + lines[i].Height, Is.LessThanOrEqualTo(header.GlobalPosition.Y + height + 0.5f), $"Line {i} {where}");
                            Assert.That(lines[i].PixelSize.Y, Is.GreaterThanOrEqualTo(FontOf(lines[i]).GetHeight(lines[i].UIScale) - 1), $"Line {i} {where}");
                        }

                        Assert.That(TextWidth(lines[1], lines[1].Text), Is.LessThan(lines[1].PixelSize.X), "The distance is cut.");
                        if (staffLine == null)
                            return;

                        Assert.That(TextWidth(lines[2], number), Is.LessThan(lines[2].PixelSize.X / 2), "The number is cut.");
                        Assert.That(lines[2].ToolTip, Is.EqualTo(staff));
                    });
                    Top.SetEditing(0);
                });
                await RunTicks(3);
                await Client.WaitAssertion(() =>
                {
                    Assert.That(Top.GetChild(0).Height, Is.EqualTo(height).Within(0.5f), $"Changing a button moves the list {where}.");
                    Context.Close();
                });
            }
        }
        finally
        {
            await Client.WaitPost(() =>
            {
                config.SetCVar(WolfgateCVars.UiStyle, style);
                config.SetCVar(CVars.DisplayUIScale, scale);
                Context.Close();
            });
        }

        Font FontOf(Control label)
        {
            Assert.That(label.TryGetStyleProperty<Font>(Label.StylePropertyFont, out var font));
            return font!;
        }

        int TextWidth(Control label, string text)
        {
            var font = FontOf(label);
            return text.EnumerateRunes().Sum(rune => font.TryGetCharMetrics(rune, label.UIScale, out var metrics) ? metrics.Advance : 0);
        }
    }
    /// <summary>
    /// Every row reaches the right edge of its list, or the scrollbar, with its arrow there and its text on the left: in the
    /// menu, a submenu, the menu with only its search and the list of things.
    /// </summary>
    [Test]
    public async Task RowsFillTheMenu()
    {
        var config = Client.ResolveDependency<IConfigurationManager>();
        var scale = config.GetCVar(CVars.DisplayUIScale);
        var style = config.GetCVar(WolfgateCVars.UiStyle);
        var human = await SpawnTarget("MobHuman");
        var things = new List<NetEntity> { await SpawnTarget("WGVerbMenuTestZebra"), await SpawnTarget("WGVerbMenuTestZebra"), human };
        try
        {
            foreach (var skin in WolfgateSkins.All)
            foreach (var uiScale in new[] { 0.75f, 1f, 1.25f })
            {
                var where = $"at scale {uiScale} in {skin.Id}";
                await Client.WaitPost(() =>
                {
                    config.SetCVar(WolfgateCVars.UiStyle, skin.Id);
                    config.SetCVar(CVars.DisplayUIScale, uiScale);
                });

                foreach (var compact in new[] { false, true })
                {
                    await Client.WaitPost(() =>
                    {
                        SetParts(new WGVerbMenuParts(false, true, !compact, !compact));
                        Verbs.OpenVerbMenu(human);

                        // Enough to scroll, and a submenu with a short and a long row.
                        var verbs = Enumerable.Range(0, 14).Select(i => Late($"late {i}")).ToList();
                        verbs.Add(Late("a", VerbCategory.Insert));
                        verbs.Add(Late("a longer row in the submenu", VerbCategory.Insert));
                        Verbs.AddServerVerbs(verbs, Verbs.OpenMenu!);
                        Context.OpenSubMenu(Opener("a longer row in the submenu"));
                    });
                    await RunTicks(5);
                    await Client.WaitAssertion(() =>
                    {
                        Assert.Multiple(() =>
                        {
                            Check(Verbs.OpenMenu!, $"compact {compact} {where}");
                            Check(Opener("a longer row in the submenu").SubMenu!, $"submenu, compact {compact} {where}");
                        });
                        Context.Close();
                    });
                }

                await Client.WaitPost(() =>
                {
                    SetParts(AllParts);
                    List.OpenRootMenu(things.Select(thing => CEntMan.GetEntity(thing)).ToList());
                });
                await RunTicks(5);
                await Client.WaitAssertion(() =>
                {
                    Assert.Multiple(() => Check(Context.RootMenu, $"list {where}"));
                    Context.Close();
                });
            }
        }
        finally
        {
            await Client.WaitPost(() =>
            {
                SetParts(AllParts);
                config.SetCVar(WolfgateCVars.UiStyle, style);
                config.SetCVar(CVars.DisplayUIScale, scale);
                Context.Close();
            });
        }

        void Check(ContextMenuPopup menu, string where)
        {
            var area = menu.ListArea;
            var bar = area.Children.OfType<VScrollBar>().Single();
            var edge = area.GlobalPosition.X + area.Width - (bar.Visible ? bar.Width : 0);
            Assert.That(area.Width, Is.GreaterThan(50f), where);
            foreach (var row in menu.MenuBody.Children)
            {
                Assert.That(row.GlobalPosition.X + row.Width + row.Margin.Right, Is.EqualTo(edge).Within(2f), $"{row.GetType().Name} {where}");
                if (row is not ContextMenuElement element)
                    continue;

                var text = Descendants(element).OfType<RichTextLabel>().Single();
                Assert.That(text.Position.X, Is.LessThan(ContextMenuElement.ElementHeight + 8), $"The text isn't on the left {where}");
                var arrow = Descendants(element).OfType<TextureRect>().SingleOrDefault(rect => rect.HasStyleClass(ContextMenuElement.StyleClassContextMenuExpansionTexture));
                if (arrow is { Visible: true })
                    Assert.That(arrow.GlobalPosition.X + arrow.Width, Is.EqualTo(element.GlobalPosition.X + element.Width).Within(6f), $"The arrow isn't at the edge {where}");
            }
        }
    }

    private static readonly WGVerbMenuParts AllParts = new(false, true, true, true);

    /// <summary>Puts the menu's settings, on the client's thread. Put them back after: the client is pooled.</summary>
    private void SetParts(WGVerbMenuParts parts)
    {
        var config = Client.ResolveDependency<IConfigurationManager>();
        config.SetCVar(WGVerbMenuCVars.Classic, parts.Classic);
        config.SetCVar(WGVerbMenuCVars.Search, parts.Search);
        config.SetCVar(WGVerbMenuCVars.QuickButtons, parts.Quick);
        config.SetCVar(WGVerbMenuCVars.Header, parts.Header);
    }

    private Task ResetParts()
    {
        return Client.WaitPost(() =>
        {
            Context.Close();
            SetParts(AllParts);
        });
    }

    /// <summary>
    /// The classic menu has nothing of the new one: one row for each verb and top category in the verbs' own order, filled
    /// again with the server's verbs, and a click runs a verb at once.
    /// </summary>
    [Test]
    public async Task ClassicIsTheOldMenu()
    {
        var ran = 0;
        try
        {
            await Client.WaitPost(() => SetParts(AllParts with { Classic = true }));
            await OpenOnHuman();
            await Client.WaitAssertion(() =>
            {
                var menu = Verbs.OpenMenu!;
                CheckRows(menu);
                var before = menu.MenuBody.Children.First();
                Verbs.AddServerVerbs(new List<Verb>
                {
                    Late("late zebra", act: () => ran++),
                    new InteractionVerb { Text = "late interaction" },
                    Late("late insert", VerbCategory.Insert),
                    Late("other insert", VerbCategory.Insert),
                }, menu);
                Assert.That(before.Disposed, "The rows weren't made again.");
                CheckRows(menu);

                var insert = Opener("late insert");
                Assert.That(insert.SubMenu!.MenuBody.ChildCount, Is.EqualTo(2));
                Assert.That(insert.SubMenu.Top.ChildCount, Is.Zero);
                Assert.That(Verbs.WgPressKey(Keyboard.Key.Tab), Is.False, "Tab was taken.");
                Assert.That(Verbs.WgPressKey(Keyboard.Key.Down), Is.False, "An arrow key was taken.");
            });

            // Nothing is set wider or pinned once it is laid out.
            await RunTicks(5);
            await Client.WaitAssertion(() =>
            {
                var menu = Verbs.OpenMenu!;
                Assert.That(menu.MenuBody.Children.OfType<ContextMenuElement>().All(row => !row.HorizontalExpand && row.WgReadyAt == default));
                Press(Row(menu.MenuBody, "late zebra"));
                Assert.That(ran, Is.EqualTo(1));
                Assert.That(Verbs.OpenMenu, Is.Null);
            });

            // The new one is back with nothing left over.
            await Client.WaitPost(() => SetParts(AllParts));
            await OpenOnHuman();
            await Client.WaitAssertion(() =>
            {
                Assert.That(Top.Search.VisibleInTree && Top.Gear.VisibleInTree);
                Assert.That(Verbs.OpenMenu!.MenuBody.Children.OfType<WGVerbMenuHeading>(), Is.Not.Empty);
            });
        }
        finally
        {
            await ResetParts();
        }

        void CheckRows(ContextMenuPopup menu)
        {
            var extras = Verbs.ExtraCategories.Select(category => category.Text).ToList();
            var categories = new HashSet<string>();
            var expected = new List<string>();
            foreach (var verb in Verbs.CurrentVerbs)
            {
                if (verb.Category == null)
                {
                    expected.Add("verb " + verb.Text);
                    continue;
                }

                var root = verb.Category;
                while (root.Parent != null)
                    root = root.Parent;
                if (!extras.Contains(root.Text) && categories.Add(root.Text))
                    expected.Add("category");
            }

            expected.AddRange(extras.Where(categories.Add).Select(_ => "category"));
            Assert.That(menu.Top.ChildCount, Is.Zero, "Something stands above the list.");
            Assert.That(menu.MenuBody.Children.Select(row => row is VerbMenuElement element
                ? element.Verb is { } verb ? "verb " + verb.Text : "category"
                : row.GetType().Name), Is.EqualTo(expected));
        }
    }

    /// <summary>With the classic menu, the list of things has no search, and Ctrl and a click pulls an item and closes the list.</summary>
    [Test]
    public async Task ClassicPullsWithCtrl()
    {
        var bar = await SpawnTarget("Crowbar");
        var system = Client.System<Content.Client.Verbs.VerbSystem>();
        var visibility = system.Visibility;
        try
        {
            await Client.WaitAssertion(() =>
            {
                SetParts(AllParts with { Classic = true });
                system.Visibility = MenuVisibility.NoFov;
                List.OpenRootMenu(new List<EntityUid> { CEntMan.GetEntity(bar) });
                Type(Keyboard.Key.Tab);
                Assert.That(ListSearch, Is.Null, "The classic list has a search.");
                Pick(bar);
                Assert.That(Context.RootMenu.Visible, Is.False, "The list stayed open.");
            });
            await RunTicks(15);
            await Server.WaitAssertion(() =>
            {
                Assert.That(HandSys.IsHolding(SPlayer, SEntMan.GetEntity(bar)), Is.False, "The click picked it up.");
                Assert.That(SEntMan.GetComponent<PullerComponent>(SPlayer).Pulling, Is.EqualTo(SEntMan.GetEntity(bar)), "The click didn't pull it.");
            });
        }
        finally
        {
            await Client.WaitPost(() =>
            {
                InputManager.KeyUp(new KeyEventArgs(Keyboard.Key.Control, false, false, false, false, false, 0));
                system.Visibility = visibility;
            });
            await ResetParts();
        }
    }

    /// <summary>
    /// Search, quick buttons and header can each be left out alone or together, and take their room with them. What stood on
    /// the quick buttons is among the rows then.
    /// </summary>
    [Test]
    public async Task EachPartCanBeLeftOut()
    {
        var human = await SpawnTarget("MobHuman");
        var zebra = await SpawnTarget("WGVerbMenuTestZebra");
        try
        {
            foreach (var search in new[] { true, false })
            foreach (var quick in new[] { true, false })
            foreach (var header in new[] { true, false })
            {
                var where = $"search {search}, quick {quick}, header {header}";
                await Client.WaitPost(() =>
                {
                    SetParts(new WGVerbMenuParts(false, search, quick, header));
                    Verbs.OpenVerbMenu(human);
                });
                await RunTicks(15);
                await Client.WaitAssertion(() =>
                {
                    var menu = Verbs.OpenMenu!;
                    Assert.Multiple(() =>
                    {
                        Assert.That(Top.Search.VisibleInTree, Is.EqualTo(search), where);
                        Assert.That(Top.Quick[0].VisibleInTree, Is.EqualTo(quick), where);
                        Assert.That(Top.GetChild(header ? 0 : 1).VisibleInTree, Is.EqualTo(header), where);
                        Assert.That(Top.Gear.VisibleInTree, Is.EqualTo(header && quick), where);

                        // Nothing but the parts takes room.
                        var parts = Top.Children.Where(part => part.Visible).Sum(part => part.Height + part.Margin.SumVertical);
                        Assert.That(menu.Top.Height, Is.EqualTo(parts).Within(1f), where);
                        Assert.That(menu.Top.Height > 0, Is.EqualTo(search || quick || header), where);
                    });

                    // The first row is reached first, and up from there are the buttons or the last row.
                    Assert.That(Verbs.WgPressKey(Keyboard.Key.Tab), Is.EqualTo(search), where);
                    UiMan.ReleaseKeyboardFocus();
                    Verbs.WgPressKey(Keyboard.Key.Down);
                    Verbs.WgPressKey(Keyboard.Key.Up);
                    Assert.That(Top.KeyedTip != null, Is.EqualTo(quick), where);

                    // Every verb is somewhere.
                    var shown = Descendants(menu.MenuBody).OfType<VerbMenuElement>().Select(row => row.Verb).ToHashSet();
                    foreach (var verb in Verbs.CurrentVerbs.Where(verb => verb.Category == null))
                    {
                        Assert.That(shown.Contains(verb) || quick && Top.Quick.Any(button => button.Verb == verb), $"{verb.Text} is missing, {where}");
                    }

                    Verbs.AddServerVerbs(new List<Verb> { Late("late trick", VerbCategory.Tricks) }, menu);
                    Assert.That(Opener("late trick").SubMenu!.Top.ChildCount, Is.EqualTo(search ? 1 : 0), where);
                    Context.Close();
                });

                await Client.WaitAssertion(() =>
                {
                    List.OpenRootMenu(new List<EntityUid> { CEntMan.GetEntity(zebra), CEntMan.GetEntity(human) });
                    Type(Keyboard.Key.Tab);
                    Assert.That(ListSearch != null, Is.EqualTo(search), $"The list, {where}");
                    Context.Close();
                });
            }

            // Without a header, a right-click on a button still brings up its settings, and the button stays put.
            await Client.WaitPost(() =>
            {
                SetParts(AllParts with { Header = false });
                Verbs.OpenVerbMenu(human);
            });
            await RunTicks(15);
            var y = 0f;
            await Client.WaitPost(() => y = Top.Quick[0].Position.Y + Top.Quick[0].Parent!.Position.Y);
            await ClickControl(Top.Quick[0], EngineKeyFunctions.UIRightClick);
            await RunTicks(3);
            await Client.WaitAssertion(() =>
            {
                Assert.That(Descendants(Top).Any(control => control.VisibleInTree && control.ToolTip == Loc("wg-verb-menu-edit-reset")));
                Assert.That(Top.Quick[0].Position.Y + Top.Quick[0].Parent!.Position.Y, Is.EqualTo(y).Within(0.5f));
            });

            // The setting these took the place of.
            await Client.WaitAssertion(() =>
            {
                Context.Close();
                SetParts(AllParts);
                var config = Client.ResolveDependency<IConfigurationManager>();
                config.SetCVar(WGVerbMenuCVars.Compact, true);
                Client.System<WGVerbMenuSystem>().CarryOverCompact();
                Assert.That(WGVerbMenuParts.Read(config), Is.EqualTo(new WGVerbMenuParts(false, true, false, false)));
                Assert.That(config.GetCVar(WGVerbMenuCVars.Compact), Is.False, "It would be carried over again.");
            });
        }
        finally
        {
            await ResetParts();
        }
    }

    /// <summary>A setting changed while a menu is open leaves that menu as it is, and counts from the next one.</summary>
    [Test]
    public async Task SettingsCountFromTheNextMenu()
    {
        var human = await SpawnTarget("MobHuman");
        try
        {
            foreach (var classic in new[] { true, false })
            {
                await Client.WaitPost(() =>
                {
                    SetParts(AllParts with { Classic = !classic });
                    Verbs.OpenVerbMenu(human);
                });
                await RunTicks(15);
                await Client.WaitPost(() => SetParts(new WGVerbMenuParts(classic, false, false, false)));
                await RunTicks(3);
                await Client.WaitAssertion(() =>
                {
                    var menu = Verbs.OpenMenu!;
                    Verbs.AddServerVerbs(new List<Verb> { Late("late zebra"), Late("late insert", VerbCategory.Insert) }, menu);
                    Assert.That(menu.Top.ChildCount, Is.EqualTo(classic ? 1 : 0), "The open menu changed.");
                    if (classic)
                        Assert.That(Top.Search.VisibleInTree && Top.Quick[0].VisibleInTree);
                    Context.OpenSubMenu(Opener("late insert"));
                    Verbs.OpenVerbMenu(human);
                });
                await RunTicks(5);
                await Client.WaitAssertion(() =>
                {
                    Assert.That(Verbs.OpenMenu!.MenuBody.Children.OfType<WGVerbMenuHeading>().Any(), Is.EqualTo(!classic), "The next menu didn't change.");
                    Context.Close();
                });
            }
        }
        finally
        {
            await ResetParts();
        }
    }

    private EntityMenuUIController List => UiMan.GetUIController<EntityMenuUIController>();

    private LineEdit? ListSearch => Context.RootMenu.Top.Children.OfType<LineEdit>().SingleOrDefault();

    /// <summary>A key as the keyboard sends it, before any binding.</summary>
    private void Type(Keyboard.Key key, bool repeat = false)
    {
        InputManager.KeyDown(new KeyEventArgs(key, repeat, false, false, false, false, 0));
        InputManager.KeyUp(new KeyEventArgs(key, false, false, false, false, false, 0));
    }

    /// <summary>
    /// Letters go on walking until Tab starts the search. The search narrows the list of things, groups included, and Escape
    /// clears the text before it closes the list.
    /// </summary>
    [Test]
    public async Task TabSearchesTheList()
    {
        var zebras = new[] { await SpawnTarget("WGVerbMenuTestZebra"), await SpawnTarget("WGVerbMenuTestZebra") };
        var yak = await SpawnTarget("WGVerbMenuTestYak");
        await Client.WaitAssertion(() =>
        {
            var root = Context.RootMenu;
            List.OpenRootMenu(new List<EntityUid> { CEntMan.GetEntity(zebras[0]), CEntMan.GetEntity(zebras[1]), CEntMan.GetEntity(yak) });
            var group = root.MenuBody.Children.OfType<EntityMenuElement>().Single(row => row.Count == 2);
            var single = root.MenuBody.Children.OfType<EntityMenuElement>().Single(row => row.Entity == CEntMan.GetEntity(yak));
            Assert.That(ListSearch, Is.Null, "A short list shows the field before anybody asks for it.");

            foreach (var key in new[] { Keyboard.Key.W, Keyboard.Key.A, Keyboard.Key.S, Keyboard.Key.D, Keyboard.Key.E, Keyboard.Key.Z })
            {
                Type(key);
            }

            Assert.That(ListSearch, Is.Null, "A letter started the search.");
            Assert.That(UiMan.KeyboardFocused, Is.Null, "The list took the keyboard from walking.");

            Type(Keyboard.Key.Tab);
            var field = ListSearch!;
            Assert.That(UiMan.KeyboardFocused, Is.SameAs(field), "Tab didn't start the search.");
            field.SetText("z", true);
            Assert.That(group.Visible, "The search hid a group that fits.");
            Assert.That(single.Visible, Is.False, "The search left what doesn't fit.");

            // As after a click on a row, which takes the focus.
            UiMan.ReleaseKeyboardFocus();
            Type(Keyboard.Key.W);
            Assert.That(field.Text, Is.EqualTo("z"));
            Assert.That(UiMan.KeyboardFocused, Is.Null, "A letter took the keyboard again.");

            Type(Keyboard.Key.Escape);
            Assert.That(root.Visible, "Escape closed the list before the text was empty.");
            Assert.That(field.Text, Is.Empty);
            Assert.That(group.Visible && single.Visible, "Escape didn't bring the rows back.");

            Type(Keyboard.Key.Escape);
            Assert.That(root.Visible, Is.False, "The second Escape didn't close the list.");
            Assert.That(root.Top.ChildCount, Is.Zero, "The field stayed in the menu.");
            Assert.That(UiMan.KeyboardFocused, Is.Null);
        });
    }

    /// <summary>A list long enough to scroll shows the search from the start.</summary>
    [Test]
    public async Task ALongListShowsItsSearch()
    {
        var blocks = new List<NetEntity>();
        for (var i = 0; i <= ContextMenuPopup.MaxItemsBeforeScroll; i++)
        {
            blocks.Add(await SpawnTarget(Block));
        }

        await Client.WaitAssertion(() =>
        {
            List.OpenRootMenu(blocks.Select(block => CEntMan.GetEntity(block)).ToList());
            Assert.That(ListSearch, Is.Not.Null);
            Assert.That(UiMan.KeyboardFocused, Is.Null, "The field took the keyboard before anybody asked for it.");
            Context.Close();
        });
    }

    /// <summary>Ctrl and a click pick one thing after another out of a group; what was picked or is gone drops out.</summary>
    [Test]
    public async Task CtrlPicksWithoutClosing()
    {
        var bars = new List<NetEntity>();
        for (var i = 0; i < 3; i++)
        {
            bars.Add(await SpawnTarget("Crowbar"));
        }

        var block = await SpawnTarget(Block);
        var system = Client.System<Content.Client.Verbs.VerbSystem>();
        var visibility = system.Visibility;
        EntityMenuElement group = default!;
        try
        {
            await Client.WaitAssertion(() =>
            {
                // The test's player can't examine, so nothing would stay listed.
                system.Visibility = MenuVisibility.NoFov;
                List.OpenRootMenu(bars.Append(block).Select(entity => CEntMan.GetEntity(entity)).ToList());
                group = Context.RootMenu.MenuBody.Children.OfType<EntityMenuElement>().Single(row => row.Count == 3);
                Context.OpenSubMenu(group);
                Pick(bars[0]);
            });
            await RunTicks(15);
            await Server.WaitAssertion(() => Assert.That(HandSys.IsHolding(SPlayer, SEntMan.GetEntity(bars[0])), "The click picked nothing up."));
            await Client.WaitAssertion(() =>
            {
                Assert.That(Context.RootMenu.Visible, "The list closed.");
                Assert.That(group.SubMenu!.Visible, "The group closed.");
                Assert.That(Listed(bars[0]), Is.False, "What was picked is still listed.");
                Assert.That(Listed(bars[1]) && Listed(bars[2]));

                // The hand is full, so nothing happens and the row stays.
                Pick(bars[1]);
            });
            await RunTicks(15);
            await Client.WaitAssertion(() => Assert.That(Listed(bars[1]), "What wasn't picked up dropped out."));

            // Down to one the group stays open, and with the last it goes.
            await Server.WaitPost(() => SEntMan.DeleteEntity(SEntMan.GetEntity(bars[1])));
            await RunTicks(15);
            await Client.WaitAssertion(() =>
            {
                Assert.That(Listed(bars[2]));
                Assert.That(group.SubMenu!.Visible, "The group closed with one thing left in it.");
            });
            await Server.WaitPost(() => SEntMan.DeleteEntity(SEntMan.GetEntity(bars[2])));
            await RunTicks(15);
            await Client.WaitAssertion(() =>
            {
                Assert.That(group.Disposed);
                Assert.That(Context.RootMenu.Visible);
                Assert.That(Listed(block));
            });
        }
        finally
        {
            await Client.WaitPost(() =>
            {
                InputManager.KeyUp(new KeyEventArgs(Keyboard.Key.Control, false, false, false, false, false, 0));
                system.Visibility = visibility;
                Context.Close();
            });
        }
    }

    /// <summary>Clicks a listed thing with Ctrl held.</summary>
    private void Pick(NetEntity entity)
    {
        InputManager.KeyDown(new KeyEventArgs(Keyboard.Key.Control, false, false, true, false, false, 0));
        Context.OnContextKeyEvent?.Invoke(List.Elements[CEntMan.GetEntity(entity)],
            new GUIBoundKeyEventArgs(ContentKeyFunctions.TryPullObject, BoundKeyState.Down, default, false, default, default));
    }

    private bool Listed(NetEntity entity)
    {
        return CEntMan.TryGetEntity(entity, out var uid) && List.Elements.TryGetValue(uid.Value, out var row) && !row.Disposed;
    }

    /// <summary>Opens the list on three crowbars and Ctrl-clicks them one after another.</summary>
    private async Task PickThreeCrowbars(Func<List<NetEntity>, Task> check)
    {
        var bars = new List<NetEntity>();
        for (var i = 0; i < 3; i++)
        {
            bars.Add(await SpawnTarget("Crowbar"));
        }

        var system = Client.System<Content.Client.Verbs.VerbSystem>();
        var visibility = system.Visibility;
        try
        {
            await Client.WaitPost(() =>
            {
                system.Visibility = MenuVisibility.NoFov;
                List.OpenRootMenu(bars.Select(bar => CEntMan.GetEntity(bar)).ToList());
            });
            foreach (var bar in bars)
            {
                await Client.WaitPost(() => Pick(bar));
                await RunSeconds(1); // a bag takes one thing after another with a short delay
            }

            await check(bars);
        }
        finally
        {
            await Client.WaitPost(() =>
            {
                InputManager.KeyUp(new KeyEventArgs(Keyboard.Key.Control, false, false, false, false, false, 0));
                system.Visibility = visibility;
                Context.Close();
            });
        }
    }

    /// <summary>With the active hand full, the next thing goes to a free hand; without one nothing happens.</summary>
    [Test]
    public async Task CtrlFillsTheFreeHand()
    {
        await Server.WaitPost(() => HandSys.AddHand(SPlayer, "wg-test-hand", HandLocation.Left));
        await RunTicks(5);
        await PickThreeCrowbars(async bars =>
        {
            await Server.WaitAssertion(() => Assert.Multiple(() =>
            {
                Assert.That(HandSys.IsHolding(SPlayer, SEntMan.GetEntity(bars[0])), "The first hand is empty.");
                Assert.That(HandSys.IsHolding(SPlayer, SEntMan.GetEntity(bars[1])), "The free hand wasn't used.");
                Assert.That(HandSys.IsHolding(SPlayer, SEntMan.GetEntity(bars[2])), Is.False);
            }));
            await Client.WaitAssertion(() => Assert.Multiple(() =>
            {
                Assert.That(Context.RootMenu.Visible, "The list closed.");
                Assert.That(Listed(bars[0]) || Listed(bars[1]), Is.False, "What was picked is still listed.");
                Assert.That(Listed(bars[2]), "With no free hand the row has to stay.");
            }));
        });
    }

    /// <summary>A bag in the active hand takes the things up itself, although another hand is free.</summary>
    [Test]
    public async Task CtrlFillsABagInHand()
    {
        var bag = await SpawnTarget("WGVerbMenuTestBag");
        await Server.WaitPost(() =>
        {
            HandSys.AddHand(SPlayer, "wg-test-hand", HandLocation.Left);
            Assert.That(HandSys.TryPickup(SPlayer, SEntMan.GetEntity(bag), Hands.ActiveHand!.Name, checkActionBlocker: false));
        });
        await RunTicks(5);
        await PickThreeCrowbars(async bars =>
        {
            await Server.WaitAssertion(() =>
            {
                var storage = SEntMan.GetComponent<StorageComponent>(SEntMan.GetEntity(bag));
                Assert.That(storage.Container.ContainedEntities, Is.EquivalentTo(bars.Select(bar => SEntMan.GetEntity(bar))), "The bag didn't take them.");
                Assert.That(Hands.ActiveHandEntity, Is.EqualTo(SEntMan.GetEntity(bag)), "The hand was switched.");
            });
        });
    }

    /// <summary>However the server's answers come, headings and rows end up in the same order, which is the groups' own.</summary>
    [Test]
    public async Task LateRowsTakeTheirPlaces()
    {
        var target = await SpawnTarget(Block);
        var orders = new List<List<string>>();

        // One by one from the bottom up, all at once, and halves.
        foreach (var sizes in new[] { new[] { 1, 1, 1, 1, 1, 1, 1, 1 }, new[] { 8 }, new[] { 5, 3 } })
        {
            await Client.WaitPost(() => Verbs.OpenVerbMenu(target));
            await RunTicks(30);
            await Client.WaitAssertion(() =>
            {
                var menu = Verbs.OpenMenu!;
                var verbs = new List<Verb>
                {
                    Late("late b"),
                    Late("late a"),
                    new AlternativeVerb { Text = "late option", Category = VerbCategory.Rotate },
                    new AlternativeVerb { Text = "late option" },
                    new EquipmentVerb { Text = "late equipment" },
                    Late(Loc("cpr-verb")),
                    new InteractionVerb { Text = "late interaction b" },
                    new InteractionVerb { Text = "late interaction a", Priority = 5 },
                };
                var from = 0;
                foreach (var size in sizes)
                {
                    Verbs.AddServerVerbs(verbs.GetRange(from, size), menu);
                    from += size;
                }

                var headings = menu.MenuBody.Children.OfType<WGVerbMenuHeading>().Where(heading => heading.Shown).Select(heading => heading.Title).ToList();
                var groups = Client.System<WGVerbMenuSystem>().Groups.Select(group => Loc(group.Name)).ToList();
                Assert.That(headings, Is.EqualTo(groups.Where(headings.Contains)), "The headings aren't in their order.");
                Assert.That(headings, Has.Count.GreaterThanOrEqualTo(5));

                foreach (var verb in verbs.Where(verb => verb.Category == null))
                {
                    var shown = menu.MenuBody.Children.OfType<VerbMenuElement>().Count(row => row.Verb == verb) + Top.Quick.Count(button => button.Verb == verb);
                    Assert.That(shown, Is.EqualTo(1), verb.Text);
                }

                orders.Add(menu.MenuBody.Children.Where(row => row is not WGVerbMenuRoom)
                    .Select(row => row is WGVerbMenuHeading heading ? heading.Title : (row as VerbMenuElement)?.Verb?.Text ?? "a category").ToList());
                Context.Close();
            });
        }

        Assert.That(orders[1], Is.EqualTo(orders[0]));
        Assert.That(orders[2], Is.EqualTo(orders[0]));
    }

    /// <summary>The row under the pointer stays where it is on the screen while rows are added above it, and takes presses.</summary>
    [Test]
    public async Task TheRowUnderThePointerStays()
    {
        await OpenOn(Block);
        VerbMenuElement row = default!;
        await Client.WaitPost(() =>
        {
            var menu = Verbs.OpenMenu!;
            Verbs.AddServerVerbs(new List<Verb> { Late("late held") }, menu);
            row = Row(menu.MenuBody, "late held");

            // Low enough that the menu can move up.
            PopupContainer.SetPopupOrigin(menu, new Vector2(50, menu.Parent!.Height / 2));
        });
        await RunTicks(5);

        // A few rows, and then more than the list shows at once.
        try
        {
            foreach (var count in new[] { 3, 12 })
            {
                var y = 0f;
                await Client.WaitPost(() =>
                {
                    y = row.GlobalPosition.Y;
                    row.WgReadyAt = default;
                    UiMan.SetHovered(row);
                    Verbs.AddServerVerbs(Enumerable.Range(0, count).Select(i => (Verb) new InteractionVerb { Text = $"late {count} {i}" }).ToList(), Verbs.OpenMenu!);
                });
                await RunTicks(5);
                await Client.WaitAssertion(() =>
                {
                    Assert.That(row.GlobalPosition.Y, Is.EqualTo(y).Within(1.5f), $"{count} rows above moved it.");
                    Assert.That(row.WgReadyAt, Is.EqualTo(default(TimeSpan)), "A row that didn't move takes no press.");
                });
            }
        }
        finally
        {
            await Client.WaitPost(() =>
            {
                UiMan.SetHovered(null);
                Context.Close();
            });
        }
    }
    /// <summary>A quick button whose verb only just arrived runs nothing, and runs it once the wait is over.</summary>
    [Test]
    public async Task AQuickButtonWaitsForALateVerb()
    {
        var config = Client.ResolveDependency<IConfigurationManager>();
        var ran = 0;
        try
        {
            await Client.WaitPost(() =>
            {
                var key = Client.System<WGVerbMenuSystem>().KeyOf(Late("late quick"));
                config.SetCVar(WGVerbMenuCVars.QuickRows, $"WGVerbTargetPerson={key}");
            });
            await OpenOnHuman();

            await Client.WaitAssertion(() =>
            {
                var since = CTiming.RealTime;
                Verbs.AddServerVerbs(new List<Verb> { Late("late quick", act: () => ran++) }, Verbs.OpenMenu!);
                var button = Top.Quick[0];
                Assert.That(button.ReadyAt, Is.GreaterThanOrEqualTo(since + LateDelay), "The button got no wait.");

                button.ReadyAt = TimeSpan.MaxValue;
                Press(button);
                Assert.That(ran, Is.Zero, "A quick button took a press before its time.");
                Assert.That(Verbs.OpenMenu is { Visible: true }, "The press closed the menu.");

                button.ReadyAt = CTiming.RealTime;
                Press(button);
                Assert.That(ran, Is.EqualTo(1), "The quick button doesn't run its verb after the wait.");
            });
        }
        finally
        {
            await Client.WaitPost(() =>
            {
                config.SetCVar(WGVerbMenuCVars.QuickRows, string.Empty);
                Context.Close();
            });
        }
    }

    /// <summary>Verbs that arrive late replace no row that is on show, and go into an open submenu without closing it.</summary>
    [Test]
    public async Task LateVerbsKeepRowsAndAnOpenSubMenu()
    {
        await OpenOnHuman();
        await Client.WaitAssertion(() =>
        {
            var menu = Verbs.OpenMenu!;
            Verbs.AddServerVerbs(new List<Verb> { Late("late first", VerbCategory.Insert) }, menu);
            var opener = menu.MenuBody.Children.OfType<VerbMenuElement>()
                .Single(row => row.Verb == null && row.HasSubMenu
                    && row.SubMenu!.MenuBody.Children.OfType<VerbMenuElement>().Any(child => child.Verb?.Text == "late first"));
            Context.OpenSubMenu(opener);
            Assert.That(opener.SubMenu!.Visible, "The submenu didn't open.");

            var before = menu.MenuBody.Children.Where(child => child is not WGVerbMenuRoom).ToList();
            Verbs.AddServerVerbs(new List<Verb>
            {
                Late("late second", VerbCategory.Insert),
                Late("late plain"),
                new InteractionVerb { Text = "late interaction" },
            }, menu);

            Assert.Multiple(() =>
            {
                Assert.That(menu.MenuBody.Children.Where(before.Contains), Is.EqualTo(before), "Rows on show were replaced or changed places.");
                Assert.That(opener.SubMenu!.Visible, "The open submenu was closed.");
                Assert.That(opener.SubMenu.MenuBody.Children.OfType<VerbMenuElement>().Last().Verb?.Text, Is.EqualTo("late second"));
                var shown = menu.MenuBody.Children.OfType<VerbMenuElement>().Select(row => row.Verb?.Text).ToList();
                Assert.That(shown, Does.Contain("late plain"));
                Assert.That(shown, Does.Contain("late interaction"));
            });
            Context.Close();
        });
    }

    /// <summary>The next menu on the same kind of thing keeps room where the late rows were.</summary>
    [Test]
    public async Task TheNextMenuKeepsRoom()
    {
        await OpenOnHuman();
        await Client.WaitAssertion(() =>
        {
            Verbs.AddServerVerbs(new List<Verb> { new InteractionVerb { Text = "late interaction" } }, Verbs.OpenMenu!);
            var target = Verbs.CurrentTarget;
            Verbs.OpenVerbMenu(target);
            Assert.That(Verbs.OpenMenu!.MenuBody.Children.OfType<WGVerbMenuRoom>().Any(), "No room was kept.");

            var count = Verbs.OpenMenu.MenuBody.ChildCount;
            Verbs.AddServerVerbs(new List<Verb> { new InteractionVerb { Text = "late interaction" } }, Verbs.OpenMenu);
            Assert.That(Verbs.OpenMenu.MenuBody.ChildCount, Is.EqualTo(count), "The late row didn't take the room.");

            Verbs.AddServerVerbs(new List<Verb> { new InteractionVerb { Text = "late interaction" } }, Verbs.OpenMenu);
            Verbs.OpenVerbMenu(target);
            Assert.That(Verbs.OpenMenu!.MenuBody.Children.OfType<WGVerbMenuRoom>().Any(), "An answer with nothing new made it forget the room.");

            // Two answers count together, however small the second one is.
            Verbs.AddServerVerbs(new List<Verb> { new InteractionVerb { Text = "late interaction" }, new EquipmentVerb { Text = "late equipment" } }, Verbs.OpenMenu);
            Verbs.AddServerVerbs(new List<Verb> { Late("late plain") }, Verbs.OpenMenu);
            Verbs.OpenVerbMenu(target);
            Assert.That(Verbs.OpenMenu!.MenuBody.Children.OfType<WGVerbMenuRoom>().Count(), Is.EqualTo(3), "The second answer replaced what the first one taught.");
            Context.Close();
        });
    }

    /// <summary>Tab focuses the search, typing finds, Enter runs what was found, and Escape clears before it closes.</summary>
    [Test]
    public async Task SearchAndKeys()
    {
        var ran = 0;
        await OpenOnHuman();
        await Client.WaitAssertion(() =>
        {
            Verbs.AddServerVerbs(new List<Verb> { Late("late zebra", act: () => ran++), Late("other zebra", act: () => ran += 100) }, Verbs.OpenMenu!);
            Assert.That(Verbs.WgPressKey(Keyboard.Key.W), Is.False, "A walking key was taken.");
            Assert.That(UiMan.KeyboardFocused, Is.Null, "The menu took the focus by itself.");
            Assert.That(Verbs.WgPressKey(Keyboard.Key.Tab), "Tab wasn't taken.");
            var field = Top.Search;
            Assert.That(UiMan.KeyboardFocused, Is.SameAs(field));

            field.SetText("zebra", true);
            var menu = Verbs.OpenMenu!;
            Assert.That(menu.ShowsResults);
            Assert.That(menu.Results.Children.OfType<VerbMenuElement>().Select(row => row.Verb?.Text), Is.EquivalentTo(new[] { "late zebra", "other zebra" }));

            Assert.That(Verbs.WgPressKey(Keyboard.Key.Escape));
            Assert.That(menu.ShowsResults, Is.False, "Escape didn't clear the search.");
            Assert.That(menu.Visible, "Escape closed the menu before the search was empty.");

            field.SetText("late z", true);
            Assert.That(Verbs.WgPressKey(Keyboard.Key.Down));
            Assert.That(Verbs.WgPressKey(Keyboard.Key.Return));
            Assert.That(ran, Is.EqualTo(1), "Enter didn't run the action that was found.");
            Assert.That(Verbs.OpenMenu, Is.Null, "The menu stayed open.");
        });
    }

    /// <summary>Holding Enter opens what asks first but never confirms it, and neither does a second Enter.</summary>
    [Test]
    public async Task EnterDoesNotConfirmByItself()
    {
        var ran = 0;
        await OpenOnHuman();
        await Client.WaitAssertion(() =>
        {
            var menu = Verbs.OpenMenu!;
            var verb = Late("late zebra", act: () => ran++);
            Verbs.AddServerVerbs(new List<Verb> { verb }, menu);
            var row = menu.MenuBody.Children.OfType<VerbMenuElement>().Single(row => row.Verb?.Text == "late zebra");
            row.WgReadyAt = default;

            // Debug builds never ask, so the question is put there by hand.
            row.SubMenu = new ContextMenuPopup(Context, row);
            Context.AddElement(row.SubMenu, new ConfirmationMenuElement(verb, "Confirm"));
            for (var i = 0; i < 100 && !row.KeySelected; i++)
                Verbs.WgPressKey(Keyboard.Key.Down);
            Assert.That(row.KeySelected, "The row can't be reached with the arrows.");

            Assert.That(Verbs.WgPressKey(Keyboard.Key.Return, repeat: true), "A repeated Enter went on to the game.");
            Assert.That(ran, Is.Zero, "A repeated Enter pressed the row.");

            Assert.That(Verbs.WgPressKey(Keyboard.Key.Right));
            Assert.That(row.SubMenu!.Visible);
            Assert.That(Verbs.WgPressKey(Keyboard.Key.Return));
            Assert.That(Verbs.WgPressKey(Keyboard.Key.Return, repeat: true));
            Assert.That(ran, Is.Zero, "Enter confirmed without the confirming row being picked.");

            Assert.That(Verbs.WgPressKey(Keyboard.Key.Down));
            Assert.That(Verbs.WgPressKey(Keyboard.Key.Return));
            Assert.That(ran, Is.EqualTo(1));
        });
    }

    /// <summary>A submenu stays open when the pointer goes from its row to the search field in it.</summary>
    [Test]
    public async Task ASubMenuStaysOpenForItsSearch()
    {
        await OpenOnHuman();
        await Client.WaitAssertion(() =>
        {
            var menu = Verbs.OpenMenu!;
            Verbs.AddServerVerbs(new List<Verb> { Late("late trick", VerbCategory.Tricks) }, menu);
            var opener = menu.MenuBody.Children.OfType<VerbMenuElement>().Single(row => row.Verb == null && row.HasSubMenu
                && row.SubMenu!.MenuBody.Children.OfType<VerbMenuElement>().Any(child => child.Verb?.Text == "late trick"));
            Context.OpenSubMenu(opener);
            try
            {
                UiMan.SetHovered(opener);
                UiMan.SetHovered(opener.SubMenu!.Top.Children.OfType<LineEdit>().Single());
                Client.ResolveDependency<ITimerManager>().UpdateTimers(new FrameEventArgs(0.21f));
                Assert.That(opener.SubMenu.Visible, "The submenu closed under the pointer.");
            }
            finally
            {
                UiMan.SetHovered(null);
                Context.Close();
            }
        });
    }

    /// <summary>A long late verb doesn't widen an open submenu, which would move it near the edge of the screen.</summary>
    [Test]
    public async Task ALongLateVerbKeepsTheWidth()
    {
        await OpenOnHuman();
        VerbMenuElement opener = default!;
        await Client.WaitPost(() =>
        {
            Verbs.AddServerVerbs(new List<Verb> { Late("a", VerbCategory.Insert) }, Verbs.OpenMenu!);
            opener = Opener("a");
            Context.OpenSubMenu(opener);
        });
        await RunTicks(5);

        var width = 0f;
        await Client.WaitPost(() =>
        {
            width = opener.SubMenu!.Width;
            Verbs.AddServerVerbs(new List<Verb> { Late("a late verb with a name that is a good deal longer than the menu is wide", VerbCategory.Insert) }, Verbs.OpenMenu!);
        });
        await RunTicks(5);
        await Client.WaitAssertion(() =>
        {
            Assert.That(width, Is.GreaterThan(0f));
            Assert.That(opener.SubMenu!.Width, Is.EqualTo(width).Within(0.5f));
            Context.Close();
        });
    }

    /// <summary>Entering an open submenu with the keyboard calls off the closing that the pointer started.</summary>
    [Test]
    public async Task KeyboardKeepsASubMenuOpen()
    {
        await OpenOnHuman();
        await Client.WaitAssertion(() =>
        {
            Verbs.AddServerVerbs(new List<Verb> { Late("late zebra", VerbCategory.Insert) }, Verbs.OpenMenu!);
            var opener = Opener("late zebra");
            for (var i = 0; i < 100 && !opener.KeySelected; i++)
                Verbs.WgPressKey(Keyboard.Key.Down);
            Assert.That(opener.KeySelected, "The row can't be reached with the arrows.");

            Context.OpenSubMenu(opener);
            try
            {
                UiMan.SetHovered(opener);
                UiMan.SetHovered(null);
                Assert.That(Verbs.WgPressKey(Keyboard.Key.Right));
                Client.ResolveDependency<ITimerManager>().UpdateTimers(new FrameEventArgs(0.21f));
                Assert.That(opener.SubMenu!.Visible, "The submenu closed after the keyboard went into it.");
            }
            finally
            {
                UiMan.SetHovered(null);
                Context.Close();
            }
        });
    }

    /// <summary>However a late verb gets into the menu, it takes no press at first. What the player searches for does at once.</summary>
    [Test]
    public async Task EveryLateVerbWaits()
    {
        var config = Client.ResolveDependency<IConfigurationManager>();
        var ran = 0;
        try
        {
            await Client.WaitPost(() =>
            {
                var key = Client.System<WGVerbMenuSystem>().KeyOf(Late("late quick"));
                config.SetCVar(WGVerbMenuCVars.QuickRows, $"WGVerbTargetPerson={key}");
            });
            await OpenOnHuman();
            await Client.WaitAssertion(() =>
            {
                var menu = Verbs.OpenMenu!;
                Verbs.AddServerVerbs(new List<Verb> { Late("early insert", VerbCategory.Insert), Late("early trick", VerbCategory.Tricks) }, menu);
                var insert = Opener("early insert").SubMenu!;
                var tricks = Opener("early trick").SubMenu!;
                Top.Search.SetText("late", true);

                var since = CTiming.RealTime;
                Verbs.AddServerVerbs(new List<Verb>
                {
                    Late("late insert", VerbCategory.Insert),
                    Late("late trick", VerbCategory.Tricks),
                    Late("late plain", act: () => ran++),
                    Late("late quick"),
                }, menu);

                Assert.Multiple(() =>
                {
                    Assert.That(Waits(insert.MenuBody, "late insert", since), "A verb added to a submenu took a press at once.");
                    Assert.That(Waits(tricks.MenuBody, "late trick", since), "A verb added to the tricks took a press at once.");
                    Assert.That(Waits(menu.MenuBody, "late plain", since), "A verb added to the menu took a press at once.");
                    Assert.That(Waits(menu.Results, "late plain", since), "A verb added to a search took a press at once.");
                    Assert.That(Top.Quick[0].Verb?.Text, Is.EqualTo("late quick"));
                    Assert.That(Top.Quick[0].ReadyAt, Is.GreaterThanOrEqualTo(since + LateDelay), "A quick button took a press at once.");
                });

                // Filled again from nothing, as when the client knew no verbs.
                Context.WgClear(menu.MenuBody);
                since = CTiming.RealTime;
                Verbs.AddServerVerbs(new List<Verb> { Late("late refill") }, menu);
                Assert.That(Waits(menu.MenuBody, "late refill", since), "A menu filled from nothing took a press at once.");

                // Enter waits as well, and the player's own typing makes rows that don't.
                Top.Search.SetText("nothing has this", true);
                Verbs.AddServerVerbs(new List<Verb> { Late("nothing has this but one", act: () => ran += 100) }, menu);
                var row = Row(menu.Results, "nothing has this but one");
                row.WgReadyAt = TimeSpan.MaxValue;
                Verbs.WgPressKey(Keyboard.Key.Down);
                Assert.That(row.KeySelected, "The late result can't be reached with the arrows.");
                Verbs.WgPressKey(Keyboard.Key.Return);
                Assert.That(ran, Is.Zero, "Enter ran an action before its time.");

                Top.Search.SetText("late plain", true);
                Press(Row(menu.Results, "late plain"));
                Assert.That(ran, Is.EqualTo(1), "A search the player typed has to answer at once.");
            });
        }
        finally
        {
            await Client.WaitPost(() =>
            {
                config.SetCVar(WGVerbMenuCVars.QuickRows, string.Empty);
                Context.Close();
            });
        }

        bool Waits(Control list, string text, TimeSpan since) => Row(list, text).WgReadyAt >= since + LateDelay;
    }

    /// <summary>Only smites that hurt nobody and are easily undone run without a question.</summary>
    [Test]
    public async Task SmitesAsk()
    {
        await Client.WaitAssertion(() =>
        {
            var system = Client.System<WGVerbMenuSystem>();
            var entries = Client.ResolveDependency<IPrototypeManager>().EnumeratePrototypes<WGVerbEntryPrototype>();
            Assert.Multiple(() =>
            {
                Assert.That(entries.Where(entry => entry.Confirm == false).Select(entry => entry.ID), Is.EquivalentTo(new[]
                {
                    "WGVerbSmiteCreamPie", "WGVerbSmiteZoomIn", "WGVerbSmiteFlipEye", "WGVerbSmiteRunWalkSwap",
                }));
                Assert.That(system.Asks(Smite("admin-smite-caveman-name")));
                Assert.That(system.Asks(Smite("admin-smite-creampie-name")), Is.False);
            });
        });

        Verb Smite(string name) => new() { Text = Loc(name).ToLowerInvariant(), Category = VerbCategory.Smite };
    }

    /// <summary>The row that opens the submenu with a verb in it.</summary>
    private VerbMenuElement Opener(string text)
    {
        return Verbs.OpenMenu!.MenuBody.Children.OfType<VerbMenuElement>().Single(row => row.Verb == null && row.HasSubMenu
            && row.SubMenu!.MenuBody.Children.OfType<VerbMenuElement>().Any(child => child.Verb?.Text == text));
    }

    private static VerbMenuElement Row(Control list, string text)
    {
        return list.Children.OfType<VerbMenuElement>().Single(row => row.Verb?.Text == text);
    }

    /// <summary>Verbs that differ only by icon keep their own keys, and a key that fits several verbs fits none.</summary>
    [Test]
    public async Task VerbsWithoutTextNeverSwap()
    {
        await Client.WaitAssertion(() =>
        {
            var system = Client.System<WGVerbMenuSystem>();
            Verb Rotate(string icon, int priority) => new()
            {
                Category = VerbCategory.Rotate,
                Icon = new SpriteSpecifier.Texture(new ResPath($"/Textures/Interface/VerbIcons/{icon}")),
                Priority = priority,
            };

            // The first pair has entries, the second doesn't.
            foreach (var (one, other) in new[]
                     {
                         (Rotate("rotate_cw.svg.192dpi.png", -1), Rotate("rotate_ccw.svg.192dpi.png", 0)),
                         (Rotate("flip.svg.192dpi.png", -1), Rotate("refresh.svg.192dpi.png", 0)),
                     })
            {
                var both = new[] { other, one };
                Assert.Multiple(() =>
                {
                    Assert.That(system.KeyOf(one), Is.Not.EqualTo(system.KeyOf(other)));
                    Assert.That(system.Find(system.KeyOf(one), both, out _), Is.SameAs(one));
                    Assert.That(system.Find(system.KeyOf(other), both, out _), Is.SameAs(other));
                    Assert.That(system.Find(system.KeyOf(one), new[] { other }, out _), Is.Null);
                    Assert.That(system.Describe(system.KeyOf(one)).Name, Is.Not.Empty);
                });
            }

            var twins = new[] { new Verb { Text = "twin", Priority = 1 }, new Verb { Text = "twin" } };
            Assert.That(system.Find(system.KeyOf(twins[0]), twins, out var several), Is.Null);
            Assert.That(several);
        });
    }

    /// <summary>A row runs its verb when it is pressed, but not in the moment it appears.</summary>
    [Test]
    public async Task ARowRunsItsVerb()
    {
        var ran = 0;
        await OpenOnHuman();
        await Client.WaitAssertion(() =>
        {
            var menu = Verbs.OpenMenu!;
            var since = CTiming.RealTime;
            Verbs.AddServerVerbs(new List<Verb> { Late("late zebra", act: () => ran++) }, menu);
            var row = menu.MenuBody.Children.OfType<VerbMenuElement>().Single(row => row.Verb?.Text == "late zebra");
            Assert.That(row.WgReadyAt, Is.GreaterThanOrEqualTo(since + LateDelay), "The row got no wait.");
            row.WgReadyAt = TimeSpan.MaxValue;
            Press(row);
            Assert.That(ran, Is.Zero, "A row took a press before its time.");

            row.WgReadyAt = CTiming.RealTime;
            Press(row);
            Assert.That(ran, Is.EqualTo(1));
        });
    }

    /// <summary>A player's own quick button is kept for the next target of that kind, greyed where it doesn't apply, and can be reset.</summary>
    [Test]
    public async Task QuickRowIsKeptAndReset()
    {
        var config = Client.ResolveDependency<IConfigurationManager>();
        try
        {
            await OpenOnHuman();
            var button = default(WGVerbQuickButton)!;
            await Client.WaitPost(() => button = Top.Quick[1]);
            await ClickControl(button, EngineKeyFunctions.UIRightClick);
            await Client.WaitAssertion(() =>
            {
                var ran = false;
                Verbs.AddServerVerbs(new List<Verb> { Late("late zebra", act: () => ran = true) }, Verbs.OpenMenu!);
                Top.Search.SetText("zebra", true);
                Press(Verbs.OpenMenu!.Results.Children.OfType<VerbMenuElement>().Single());
                Assert.That(ran, Is.False, "Picking an action ran it.");
                Assert.That(Top.Quick[1].Verb?.Text, Is.EqualTo("late zebra"));
                Assert.That(config.GetCVar(WGVerbMenuCVars.QuickRows), Does.StartWith("WGVerbTargetPerson="));
                Context.Close();
            });

            await OpenOnHuman();
            await Client.WaitAssertion(() =>
            {
                Assert.That(Top.Quick[1].Verb, Is.Null);
                Assert.That(Top.Quick[1].Disabled, "An action that isn't on offer has to be greyed.");
                Verbs.AddServerVerbs(new List<Verb> { Late("late zebra") }, Verbs.OpenMenu!);
                Assert.That(Top.Quick[1].Verb?.Text, Is.EqualTo("late zebra"), "The button didn't get its verb when it arrived.");
                button = Top.Quick[1];
            });

            await ClickControl(button, EngineKeyFunctions.UIRightClick);
            var reset = default(Control)!;
            await Client.WaitPost(() => reset = Descendants(Top).First(control => control.ToolTip == Loc("wg-verb-menu-edit-reset")));
            await ClickControl(reset);
            await Client.WaitAssertion(() =>
            {
                Assert.That(config.GetCVar(WGVerbMenuCVars.QuickRows), Is.Empty);
                Context.Close();
            });
        }
        finally
        {
            await Client.WaitPost(() =>
            {
                config.SetCVar(WGVerbMenuCVars.QuickRows, string.Empty);
                Context.Close();
            });
        }
    }

    /// <summary>Only an active admin gets the staff block.</summary>
    [Test]
    public async Task NoStaffBlockForAPlayer()
    {
        var admins = Server.ResolveDependency<IAdminManager>();
        var wasAdmin = admins.IsAdmin(ServerSession);
        try
        {
            await Server.WaitPost(() =>
            {
                if (admins.IsAdmin(ServerSession))
                    admins.DeAdmin(ServerSession);
            });
            await RunTicks(10);
            await OpenOnHuman();
            await Client.WaitAssertion(() =>
            {
                Assert.That(HasStaffBlock(), Is.False, "A player got the staff block.");
                Context.Close();
            });

            await Server.WaitPost(() =>
            {
                if (admins.IsAdmin(ServerSession, includeDeAdmin: true))
                    admins.ReAdmin(ServerSession);
                else
                    admins.PromoteHost(ServerSession);
            });
            await RunTicks(10);
            await OpenOnHuman();
            await Client.WaitAssertion(() =>
            {
                Assert.That(HasStaffBlock(), "An admin got no staff block.");
                Context.Close();
            });
        }
        finally
        {
            await Server.WaitPost(() =>
            {
                if (!wasAdmin && admins.IsAdmin(ServerSession))
                    admins.DeAdmin(ServerSession);
            });
        }

        bool HasStaffBlock()
        {
            return Verbs.OpenMenu!.MenuBody.Children.OfType<WGVerbMenuHeading>()
                .Any(heading => heading.Title == Loc("wg-verb-menu-group-staff"));
        }
    }

    /// <summary>No smite shows a string key as its name, and no two tricks share one.</summary>
    [Test]
    public async Task SmitesHaveNames()
    {
        var target = await SpawnTarget("MobHuman");
        var admins = Server.ResolveDependency<IAdminManager>();
        var wasAdmin = admins.IsAdmin(ServerSession);
        var verbs = new SortedSet<Verb>();
        await Server.WaitPost(() =>
        {
            if (admins.IsAdmin(ServerSession, includeDeAdmin: true))
                admins.ReAdmin(ServerSession);
            else
                admins.PromoteHost(ServerSession);

            verbs = SEntMan.System<SharedVerbSystem>().GetLocalVerbs(SEntMan.GetEntity(target), SPlayer, typeof(Verb), force: true);
            if (!wasAdmin)
                admins.DeAdmin(ServerSession);
        });

        var smites = verbs.Where(verb => verb.Category?.Text == VerbCategory.Smite.Text).Select(verb => verb.Text).ToList();
        Assert.Multiple(() =>
        {
            Assert.That(smites, Is.Not.Empty);
            Assert.That(smites.Where(text => text.StartsWith("admin-")), Is.Empty);
            Assert.That(verbs.Count(verb => verb.Text == "Redescribe"), Is.EqualTo(1));
        });
    }

    /// <summary>What a prototype names exists: icons, components and verb classes. Each kind of target fills its quick row.</summary>
    [Test]
    public async Task PrototypesAreWhole()
    {
        await Client.WaitAssertion(() =>
        {
            var prototypes = Client.ResolveDependency<IPrototypeManager>();
            var types = Verb.VerbTypes.Select(type => type.Name).ToHashSet();
            Assert.Multiple(() =>
            {
                foreach (var group in prototypes.EnumeratePrototypes<WGVerbGroupPrototype>())
                {
                    Assert.That(WGFontAwesome.TryGetGlyph(group.Icon, out _), group.ID);
                    Assert.That(group.Types, Is.SubsetOf(types), group.ID);
                }

                var listed = prototypes.EnumeratePrototypes<WGVerbGroupPrototype>().SelectMany(group => group.Types);
                Assert.That(types, Is.EquivalentTo(listed), "Every verb class stands under one heading.");

                foreach (var entry in prototypes.EnumeratePrototypes<WGVerbEntryPrototype>())
                {
                    Assert.That(entry.Icon == null || WGFontAwesome.TryGetGlyph(entry.Icon, out _), entry.ID);
                    Assert.That(entry.VerbType == null || types.Contains(entry.VerbType), entry.ID);
                    Assert.That(entry.Texts.Count + entry.Literals.Count > 0 || entry.VerbType != null || entry.Picture != null, entry.ID);
                }

                foreach (var target in prototypes.EnumeratePrototypes<WGVerbTargetPrototype>())
                {
                    Assert.That(target.Quick, Has.Count.InRange(1, 4), target.ID);
                    Assert.That(target.StaffQuick, Has.Count.LessThanOrEqualTo(4), target.ID);
                    foreach (var component in target.Components)
                    {
                        Assert.That(CEntMan.ComponentFactory.TryGetRegistration(component, out _), $"{target.ID}: {component}");
                    }
                }

                Assert.That(prototypes.EnumeratePrototypes<WGVerbTargetPrototype>().Count(target => target.Components.Count == 0), Is.EqualTo(1));
            });
        });
    }

    /// <summary>A saved quick row reads back as it was written, whatever is in a verb's text.</summary>
    [Test]
    public void QuickRowsSurviveSaving()
    {
        var key = $"v:Verb::{WGVerbQuickRows.Escape("50% | a;b=c:d")}";
        var saved = WGVerbQuickRows.Write(new Dictionary<string, List<string>>
        {
            ["WGVerbTargetPerson"] = new() { "e:WGVerbExamine", key },
            ["WGVerbTargetItem"] = new() { "e:WGVerbUse" },
        });
        var read = WGVerbQuickRows.Read(saved);
        Assert.Multiple(() =>
        {
            Assert.That(read["WGVerbTargetPerson"], Is.EqualTo(new[] { "e:WGVerbExamine", key }));
            Assert.That(read["WGVerbTargetItem"], Is.EqualTo(new[] { "e:WGVerbUse" }));
            Assert.That(WGVerbQuickRows.Unescape(key.Split(':')[3]), Is.EqualTo("50% | a;b=c:d"));
            Assert.That(WGVerbQuickRows.Read("nonsense;=;x="), Is.Empty);
        });
    }

    private string Loc(string id) => Client.ResolveDependency<ILocalizationManager>().GetString(id);

    private static IEnumerable<Control> Descendants(Control control)
    {
        foreach (var child in control.Children)
        {
            yield return child;
            foreach (var below in Descendants(child))
            {
                yield return below;
            }
        }
    }
}
