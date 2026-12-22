using System.Linq;
using System.Numerics;
using Content.Client._WG.FontAwesome;
using Content.Client._WG.Modsuits;
using Content.Server._WG.Proteans;
using Content.Shared._WG.Modsuits.Components;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Modsuits;

/// <summary>Ensures the MODsuit window XAML loads and lays out without runtime errors.</summary>
[TestFixture]
public sealed class ModSuitWindowTest
{
    [Test]
    public async Task WindowLoads()
    {
        await using var pair = await PoolManager.GetServerClient();

        await pair.Client.WaitAssertion(() =>
        {
            var res = pair.Client.ResolveDependency<IResourceManager>();
            foreach (var name in new[]
                     {
                         "power-off", "lock", "lock-open", "wifi", "arrow-up", "arrow-down", "eject",
                         "plug", "lightbulb", "bolt", "floppy-disk", "gear", "thumbtack",
                     })
            {
                Assert.That(res.ContentFileExists(WGFontAwesome.TexturePath(name)), Is.True, $"missing MODsuit UI icon '{name}'");
            }

            foreach (var name in new[] { "square-check", "square" })
            {
                Assert.That(res.ContentFileExists(WGFontAwesome.TexturePath(name, WGFontAwesomeStyle.Regular)), Is.True,
                    $"missing MODsuit UI icon '{name}'");
            }

            using var window = new ModSuitWindow();
            Assert.Multiple(() =>
            {
                Assert.That(window.FindControl<ModSuitIconButton>("ActivateButton").Icon.Texture, Is.Not.Null);
                Assert.That(window.FindControl<ModSuitIconButton>("IdLockButton").Icon.Texture, Is.Not.Null);
                Assert.That(window.FindControl<ModSuitIconButton>("ModLinkButton").Icon.Texture, Is.Not.Null);
                Assert.That(window.FindControl<ModSuitIconButton>("ToggleAllButton").Icon.Texture, Is.Not.Null);
            });
            window.Measure(new Vector2(600, 600));
            window.Arrange(new UIBox2(0, 0, 600, 600));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A living suit's window goes by its Protean's name, prices modules in mass and leaves out what only a machine has.</summary>
    [Test]
    public async Task LivingSuitTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();
        EntityUid mob = default;
        NetEntity netSuit = default, netMachine = default;

        await server.WaitPost(() =>
        {
            mob = server.EntMan.SpawnAttachedTo("MobWGProtean", map.GridCoords);
            netMachine = server.EntMan.GetNetEntity(server.EntMan.SpawnAttachedTo("ClothingModsuitStandardPowerCell", map.GridCoords));
            server.EntMan.System<MetaDataSystem>().SetEntityName(mob, "Quill");
        });
        await pair.RunTicksSync(5);
        await server.WaitPost(() => netSuit = server.EntMan.GetNetEntity(server.EntMan.System<WGProteanHarnessSystem>().GetHarness(mob)!.Value.Owner));
        await pair.RunTicksSync(10);

        await client.WaitAssertion(() =>
        {
            var loc = client.ResolveDependency<ILocalizationManager>();
            using var living = new ModSuitWindow();
            living.SetSuit(client.EntMan.GetEntity(netSuit));
            using var machine = new ModSuitWindow();
            machine.SetSuit(client.EntMan.GetEntity(netMachine));

            string[] Rows(ModSuitWindow window) => window.FindControl<BoxContainer>("HardwareList").Children
                .Where(row => row.Visible).Select(row => ((Label) row.GetChild(0)).Text).ToArray();
            var core = loc.GetString("modsuit-ui-core-label");
            var ai = loc.GetString("modsuit-ui-ai-assistant");

            Assert.Multiple(() =>
            {
                Assert.That(living.Title, Does.Contain("Quill"));
                Assert.That(living.FindControl<BoxContainer>("ModLinkRow").Visible, Is.False);
                Assert.That(Rows(living), Does.Not.Contain(core).And.Not.Contain(ai));
                Assert.That(machine.Title, Is.EqualTo(loc.GetString("modsuit-ui-title")));
                Assert.That(machine.FindControl<BoxContainer>("ModLinkRow").Visible);
                Assert.That(Rows(machine), Does.Contain(core).And.Contain(ai));
                Assert.That(living.FindControl<ModSuitIconButton>("ActivateButton").Text, Is.EqualTo(loc.GetString("modsuit-ui-activate")));
                Assert.That(living.FindControl<ModSuitIconButton>("ToggleAllButton").Text, Is.EqualTo(loc.GetString("wg-modsuit-ui-deploy-all")));
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Long module names must not push the power columns out of line or out of the window.</summary>
    [Test]
    public async Task ModulePowerColumnsAlignWithHeader()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var client = pair.Client;

        var map = await pair.CreateTestMap();
        var netSuit = NetEntity.Invalid;
        await server.WaitPost(() =>
        {
            var suit = server.EntMan.SpawnAttachedTo("ClothingModsuitStandardPowerCell", map.GridCoords);
            netSuit = server.EntMan.GetNetEntity(suit);
            var modules = server.EntMan.GetComponent<ModSuitComponent>(suit).ModulesContainer.ContainedEntities;
            Assert.That(modules, Is.Not.Empty, "the suit should start with modules");
            // Force a name far wider than the column so the old layout pushes the values out of the window.
            server.EntMan.System<MetaDataSystem>().SetEntityName(modules[0], new string('W', 80));
        });
        await pair.RunTicksSync(10);

        await client.WaitAssertion(() =>
        {
            var suit = client.EntMan.GetEntity(netSuit);
            using var window = new ModSuitWindow();
            window.SetSuit(suit);
            window.Measure(new Vector2(600, 600));
            window.Arrange(new UIBox2(0, 0, 600, 600));

            var header = window.FindControl<BoxContainer>("ModulesHeader");
            var list = window.FindControl<BoxContainer>("ModulesList");
            var icons = header.Children.OfType<TextureRect>().ToList();
            Assert.That(icons, Has.Count.EqualTo(4), "the header should have four power columns");
            Assert.That(list.Children, Is.Not.Empty, "the suit should have modules");

            foreach (var child in list.Children)
            {
                var row = (BoxContainer) child;
                Assert.That(row.ChildCount, Is.EqualTo(8), "a module row has three actions, a name and four values");

                for (var i = 0; i < 4; i++)
                {
                    var value = row.GetChild(row.ChildCount - 4 + i);
                    Assert.Multiple(() =>
                    {
                        Assert.That(value.Position.X, Is.EqualTo(icons[i].Position.X).Within(0.5f),
                            "a power value is not under its header icon");
                        Assert.That(value.Size.X, Is.EqualTo(icons[i].Size.X).Within(0.5f),
                            "a power value column has a different width than its header icon");
                    });
                }

                var last = row.GetChild(row.ChildCount - 1);
                Assert.That(last.GlobalPosition.X + last.Width,
                    Is.LessThanOrEqualTo(window.GlobalPosition.X + window.Width + 0.5f),
                    "the power values run past the default window width");

                var nameBox = (BoxContainer) row.GetChild(3);
                var collapsible = (Collapsible) nameBox.GetChild(0);
                var heading = (CollapsibleHeading) collapsible.Heading!;
                Assert.That(heading.Label.Size.X, Is.GreaterThan(0f), "the clipped module name has no width");
            }
        });

        await pair.CleanReturnAsync();
    }
}
